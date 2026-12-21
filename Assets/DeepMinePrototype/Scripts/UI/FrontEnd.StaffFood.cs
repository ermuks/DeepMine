using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private sealed class TrainingFood
        {
            public UiKit.UiButton Cell;
            public Text Name, Gain, Stock;
            public Image Art;
            public RankStars Stars;
        }

        private RectTransform staffFood, foodControls;
        private readonly TrainingFood[] trainingFoods=new TrainingFood[SupplyCatalog.FoodCount];
        private UiKit.UiButton foodLess,foodMore,foodGrade,foodMax,foodMix,foodApply;
        private GameWorld.MealPlan staffMeal;
        private Text foodUnits,foodPreview,foodNotice,foodEmpty;
        private int trainingFoodId,trainingFoodCount,shownFoodGain,shownFoodStock;
        private bool confirmingFoodLoss,showingFoodReceipt;

        private string CarryMessage(int xp) => ColonyText($"승진 후 {xp} XP 이월",
            $"{xp} XP carried over after promotion",$"昇進後に {xp} XP 繰り越し");

        private string MixLabel(bool mixed) => mixed ? ColonyText("직접 선택","Manual","直接選択") :
            ColonyText("음식 조합","Mix food","食料を組む");
        private string MealRange => ColonyText("1~3성만","1–3 stars","1～3星のみ");
        private string MealGoal(bool max) => max ? ColonyText("최대","Max","最大") :
            ColonyText("다음 등급","Next grade","次の等級");

        private bool CanMixFood(WorkerAgent a)
        {
            if(a==null) return false;
            int room=w.PromotionXp(a)-a.StarXp;
            for(int i=0;i<SupplyCatalog.FoodCount;i++)
                if(GameWorld.IsMealIngredient(i) && w.FeedLimit(a,i)>0 &&
                    (a.Stars<GameWorld.TopStars || SupplyCatalog.FoodXp(i)<=room)) return true;
            return false;
        }

        private string MealSummary(GameWorld.MealPlan meal) => ColonyText(
            $"조합에 총 {meal.Quantity}개 사용",$"Mix uses {meal.Quantity} items",
            $"組み合わせに計{meal.Quantity}個使用");

        // Keep the item indivisible. A large portion can grant several grades.
        private int ToNextGrade(WorkerAgent a,int id)
        {
            int gain=SupplyCatalog.FoodXp(id);
            int gap=GameWorld.XpPerGrade-w.GradeXp(a);
            return gain>0 && gap>0 ? (gap+gain-1)/gain : 0;
        }

        private void ToggleWorkerFood()
        {
            if(!StaffOpen) return;
            CommitStaffName();
            bool back=staffFood!=null;
            TryBackFromStaffPromotion();
            if(back) { MineAudio.Cue("back"); return; }
            var a=selectedStaff;
            if(a.StarXp>=w.PromotionXp(a)) return;
            HideStaffRoster();
            staffStats.gameObject.SetActive(false);
            var page=staffFood=UiKit.Rect("Food training",staffStats.parent);
            UiKit.TopLeft(page,0,StaffPageTop,802,530);

            string lang=ColonyText("ko","en","ja");
            foodEmpty=FieldText(page,ColonyText("훈련 음식은 사무실의 보급 뽑기에서 획득","Get training food at the office supply board","訓練用の食料は事務所の補給抽選で入手"),
                0,237,802,76,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            UiKit.Center(UiKit.Icon(foodEmpty.rectTransform,MineArt.DrawItem(0),80,Color.white).rectTransform,0,82,80,80);
            int first=-1;
            for(int i=0;i<trainingFoods.Length;i++)
            {
                int id=i,stars=SupplyCatalog.Stars(id);
                if(first<0 && w.FeedLimit(a,id)>0) first=id;
                var tile=trainingFoods[i]=new TrainingFood();
                tile.Cell=UiKit.Blank(page,ButtonKind.Secondary,()=>
                {
                    if(staffFood==page && selectedStaff==a) ChooseTrainingFood(id,1);
                });
                tile.Cell.Rt.name="Staff food "+id;
                var rt=tile.Cell.Rt;
                MineArt.ShiftButton(tile.Cell);
                tile.Art=UiKit.Icon(rt,MineArt.DrawItem(id,stars),48,Color.white);
                tile.Name=FitStaffLine(FieldText(rt,SupplyCatalog.Name(id,lang),62,6,104,34,Theme.F15,UiKit.ActionInk));
                tile.Name.supportRichText=false;
                tile.Stars=RankStars.Add(rt,stars,170,15,80,16);
                tile.Gain=FieldText(rt,"+"+SupplyCatalog.FoodXp(id)+" XP",62,40,98,34,Theme.F15,UiKit.ActionGain);
                tile.Stock=FitStaffLine(FieldText(rt,"",160,40,90,34,Theme.F15,UiKit.ActionDetail,TextAnchor.MiddleRight));
            }

            var controls=foodControls=FieldFrame(page,"Food amount",0,354,802,176);
            foodLess=CareButton(controls,"Staff food less","−",()=>ChangeFoodCount(-1),14,16,50,60);
            foodUnits=FieldText(controls,"",64,16,76,60,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            foodUnits.name="Staff food count";
            foodMore=CareButton(controls,"Staff food more","+",()=>ChangeFoodCount(1),140,16,50,60);
            foodGrade=CareButton(controls,"Staff food grade",MealGoal(false),()=>ChoosePortion(false),200,16,132,60);
            foodMax=CareButton(controls,"Staff food max",MealGoal(true),()=>ChoosePortion(true),340,16,80,60);
            foodMix=CareButton(controls,"Staff food mix",MixLabel(false),ToggleMeal,430,16,128,60);
            foodMix.Tip(ColonyText("1~3성 음식 조합 미리보기","Preview a mix of 1–3 star food","星1～3の組み合わせを確認"));
            foodApply=CareButton(controls,"Staff feed","",()=>ApplyTrainingFood(a,page),568,16,220,60);
            FitStaffLine(foodApply.Label);
            foodPreview=FitStaffLine(FieldText(controls,"",16,82,770,41,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter));
            foodPreview.name="Staff food preview";
            foodNotice=FitStaffLine(FieldText(controls,"",16,122,770,40,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter));
            foodNotice.name="Staff food notice";
            ChooseTrainingFood(Mathf.Max(first,0),1);
            MineAudio.Cue("paper");
        }

        private void ChangeFoodCount(int delta)
        {
            if (staffFood == null) return;
            int before = trainingFoodCount;
            ChooseTrainingFood(trainingFoodId,trainingFoodCount+delta);
            if (before != trainingFoodCount) MineAudio.Cue("click", .58f);
        }

        private void ChooseTrainingFood(int id,int count)
        {
            if(staffFood==null) return;
            staffMeal=null;
            int limit=w.FeedLimit(selectedStaff,id);
            trainingFoodId=id;
            trainingFoodCount=limit>0 ? Mathf.Clamp(count,1,limit) : 0;
            confirmingFoodLoss=showingFoodReceipt=false;
            UpdateTrainingFood();
        }

        private void ToggleMeal()
        {
            if(staffFood==null) return;
            MineAudio.Cue("toggle", .64f);
            if(staffMeal!=null) { ChooseTrainingFood(trainingFoodId,trainingFoodCount); return; }
            staffMeal=w.PlanMeal(selectedStaff,false);
            showingFoodReceipt=confirmingFoodLoss=false;
            UpdateTrainingFood();
        }

        private void ChoosePortion(bool max)
        {
            if(staffFood==null) return;
            if(staffMeal==null)
            {
                int before = trainingFoodCount;
                ChooseTrainingFood(trainingFoodId,max ? w.FeedLimit(selectedStaff,trainingFoodId) :
                    ToNextGrade(selectedStaff,trainingFoodId));
                if (before != trainingFoodCount) MineAudio.Cue("click", .58f);
                return;
            }
            if (staffMeal.ToPromotion != max) MineAudio.Cue("toggle", .64f);
            staffMeal=w.PlanMeal(selectedStaff,max);
            showingFoodReceipt=false;
            UpdateTrainingFood();
        }

        private string FoodDetail(int id) => SupplyCatalog.Name(id,ColonyText("ko","en","ja"));

        private void PlaceTrainingFood(TrainingFood tile,int slot,int visible)
        {
            int columns=visible<=4 ? 1 : visible<=8 ? 2 : 3;
            int width=810/columns-8;
            int rows=(visible+columns-1)/columns;
            int step=Mathf.Min(136,348/rows);
            int top=(348-rows*step)/2;
            UiKit.TopLeft(tile.Cell.Rt,(width+8)*(slot%columns),top+step*(slot/columns),width,step-5);
            int mid=(step-5)/2;
            int size=step>100 ? 72 : 48;
            int x=size+14;
            UiKit.TopLeft(tile.Art.rectTransform,8,mid-size/2,size,size);
            UiKit.TopLeft(tile.Name.rectTransform,x,mid-35,width-x-96,34);
            UiKit.TopLeft(tile.Stars.rectTransform,width-92,mid-26,80,16);
            UiKit.TopLeft(tile.Gain.rectTransform,x,mid-1,98,34);
            UiKit.TopLeft(tile.Stock.rectTransform,x+98,mid-1,width-x-110,34);
        }

        private void UpdateTrainingFood()
        {
            RefreshStaffExperience();
            var a=selectedStaff;
            bool mixed=staffMeal!=null;
            int id=trainingFoodId, count=staffMeal?.Quantity ?? trainingFoodCount;
            int need=w.PromotionXp(a);
            bool anyFood=false;
            int visible=0,slot=0;
            for(int i=0;i<trainingFoods.Length;i++)
                if(w.SupplyCount(i)>0) ++visible;
            bool empty=visible==0 && !showingFoodReceipt;
            foodEmpty.gameObject.SetActive(empty);
            foodControls.gameObject.SetActive(!empty);
            for(int i=0;i<trainingFoods.Length;i++)
            {
                var tile=trainingFoods[i];
                int owned=w.SupplyCount(i);
                tile.Cell.Rt.gameObject.SetActive(owned>0);
                if(owned==0) continue;
                PlaceTrainingFood(tile,slot++,visible);
                int used=staffMeal?.Count(i) ?? 0;
                bool on=(mixed ? used>0 : i==id && count>0) && !showingFoodReceipt;
                tile.Cell.SetCardSelected(on);
                bool available=w.FeedLimit(a,i)>0;
                anyFood|=available;
                tile.Cell.SetInteractable(available);
                tile.Name.color=available ? UiKit.ActionInk : UiKit.MutedInk;
                tile.Gain.color=available ? UiKit.ActionGain : UiKit.MutedInk;
                tile.Stock.color=available ? UiKit.ActionDetail : UiKit.MutedInk;
                tile.Stock.text=mixed && on ? UiFmt.Count(owned)+" → "+UiFmt.Count(owned-used) : "×"+UiFmt.Count(owned);
                tile.Art.color=available ? Color.white : UiKit.MutedIcon;
                tile.Stars.canvasRenderer.SetAlpha(available ? 1f : UiKit.MutedIcon.a);
            }

            if(empty) return;
            int limit=w.FeedLimit(a,id);
            bool canMix=CanMixFood(a);
            foodLess.Rt.gameObject.SetActive(!mixed);
            foodMore.Rt.gameObject.SetActive(!mixed);
            UiKit.TopLeft(foodUnits.rectTransform,mixed?14:64,16,mixed?176:76,60);
            foodMix.SetText(MixLabel(mixed));
            foodMix.SetInteractable(mixed ? anyFood : canMix);
            foodGrade.SetSelection(mixed ? (bool?)!staffMeal.ToPromotion : null,true);
            foodMax.SetSelection(mixed ? (bool?)staffMeal.ToPromotion : null,true);
            foodLess.SetInteractable(count>1 && !showingFoodReceipt);
            foodMore.SetInteractable(count<limit && !showingFoodReceipt);
            int step=ToNextGrade(a,id);
            foodGrade.SetInteractable(mixed ? canMix : step>0 && step<=limit && count!=step && !showingFoodReceipt);
            foodMax.SetInteractable(mixed ? canMix : limit>1 && count<limit && !showingFoodReceipt);
            foodApply.SetInteractable(count>0 && !showingFoodReceipt);
            foodApply.SetKind(count>0 && !showingFoodReceipt ? ButtonKind.Light : ButtonKind.Secondary);
            foodApply.Rt.name=confirmingFoodLoss ? "Staff feed confirm" : "Staff feed";
            foodUnits.text=mixed ? MealRange : count==0 && anyFood ? "–" : "×"+count;
            if(showingFoodReceipt)
            {
                foodApply.SetText(ColonyText("훈련 완료","Trained","訓練完了"));
                int before=ProjectedGrade(a,a.StarXp-shownFoodGain);
                int reached=w.Grade(a);
                string result=before==reached ? "" : "   ·   "+GradeText(before)+" → "+GradeText(reached);
                foodPreview.text=(mixed ? ColonyText("조합 훈련","Meal mix","組み合わせ")+ "  ×"+count :
                    FoodDetail(id)+"  ×"+count)+"   ·   +"+shownFoodGain+" XP"+result;
                foodNotice.text=reached>before ? TrainingSummary(a,before,reached) :
                    a.StarXp>=need && a.Stars==GameWorld.TopStars ? ColonyText("최고 등급 달성","Fully trained","最高等級達成") :
                    a.StarXp>=need ? ColonyText("승진 심사 가능","Ready for review","昇進審査へ") : "";
                foodNotice.color=Theme.Positive;
                return;
            }
            shownFoodStock=w.SupplyCount(id);
            shownFoodGain=staffMeal?.Gain ?? w.PreviewFoodXp(a,id,count);
            if(count==0)
            {
                // Never switch an exhausted manual choice to a rarer item.
                foodApply.SetText(anyFood ? ColonyText("음식 선택","Select food","食料を選択") :
                    ColonyText("사용할 음식 없음","No food available","食料なし"));
                foodPreview.text=anyFood ? ColonyText("훈련에 쓸 음식을 선택하세요.","Choose food for training.","訓練に使う食料を選んでください。") :
                    ColonyText("사무실 게시판에서 음식을 뽑을 수 있어요.","Draw food at the office board.","掲示板の抽選で食料を入手できます。");
                foodNotice.text="";
                return;
            }

            int after=a.StarXp+shownFoodGain;
            int loss=mixed ? 0 : SupplyCatalog.FoodXp(id)*count-shownFoodGain;
            int carry=Mathf.Max(0,after-need);
            int prior=w.Grade(a);
            int next=ProjectedGrade(a,after);
            float fill=Mathf.Clamp01((w.GradeXp(a)+shownFoodGain)/(float)GameWorld.XpPerGrade);
            UiKit.TopLeft(xpPreview.rectTransform,0,0,Mathf.Round(XpWidth*fill),10);
            UiKit.TopLeft(gradePreview.rectTransform,0,0,Mathf.Round((float)GradeWidth*next/w.GradeCap(a)),18);
            xpHint.text=ColonyText("훈련 후   ","After training   ","訓練後   ")+ProjectedTraining(a,after);
            xpHint.color=Theme.Amber;
            string xp="   +"+shownFoodGain+" XP";
            foodApply.SetText((confirmingFoodLoss ? ColonyText("그래도 사용","Use anyway","そのまま使用") :
                ColonyText("훈련하기","Train","訓練する"))+xp);
            string stock=StaffAmount(shownFoodStock)+" → "+StaffAmount(shownFoodStock-count);
            foodPreview.text=mixed ? MealSummary(staffMeal) :
                FoodDetail(id)+"  ×"+count+ColonyText("    ·    보유  ","    ·    Stock  ","    ·    所持  ")+stock;
            if(next>prior) foodPreview.text+="    ·    "+GradeText(prior)+" → "+GradeText(next);
            foodNotice.color=loss>0 ? Theme.Danger : next>prior ? Theme.Positive : Theme.Mid;
            if(loss>0)
                foodNotice.text=ColonyText($"최고 등급 도달 시 초과 {loss} XP 소멸  ·  더 작은 음식을 선택할 수 있어요.",
                    $"{loss} XP will be lost at the grade cap. You can choose a smaller item.",$"最高等級で超過 {loss} XP が消滅します。");
            else if(next>prior)
            {
                foodNotice.text=TrainingSummary(a,prior,next);
                if(carry>0) foodNotice.text+="    ·    "+CarryMessage(carry);
            }
            else foodNotice.text=ColonyText("다음 등급까지  ","To next grade  ","次の等級まで  ")+
                (GameWorld.XpPerGrade-ProjectedRemainder(a,after))+" XP";
        }

        private void ApplyTrainingFood(WorkerAgent a,RectTransform page)
        {
            if(!StaffOpen || staffFood!=page || selectedStaff!=a || showingFoodReceipt ||
                (staffMeal==null && trainingFoodCount<=0)) return;
            CommitStaffName();
            int id=trainingFoodId,count=trainingFoodCount;
            if(staffMeal==null && (w.SupplyCount(id)!=shownFoodStock || w.PreviewFoodXp(a,id,count)!=shownFoodGain ||
                count>w.FeedLimit(a,id)))
            {
                ChooseTrainingFood(id,1);
                MineAudio.Cue("reject");
                return;
            }
            if(staffMeal==null && !confirmingFoodLoss && shownFoodGain<SupplyCatalog.FoodXp(id)*count)
            {
                confirmingFoodLoss=true;
                UpdateTrainingFood();
                MineAudio.Cue("paper");
                return;
            }
            if(!(staffMeal!=null ? w.FeedMeal(a,staffMeal) : w.FeedWorker(a,id,count)))
            {
                ChooseTrainingFood(id,1);
                MineAudio.Cue("reject");
                return;
            }
            showingFoodReceipt=true;
            confirmingFoodLoss=false;
            SaveStaff();
            MineAudio.Cue("meal");
            UpdateTraining();
            UpdateTrainingFood();
        }
    }
}
