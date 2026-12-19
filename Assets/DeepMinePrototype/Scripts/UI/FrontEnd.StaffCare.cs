using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private RectTransform staffPromotion;
        private RankStars staffRank;
        private Image xpFill, xpPreview;
        private Text gradeHeading, xpAmount, xpHint, rankProgress;
        private UiKit.UiButton trainWithFood, reviewRank;
        private static readonly StaffStat[] RankStats = {StaffStat.Stamina, StaffStat.Mining, StaffStat.Capacity};

        private string JobTitle(int stars) => stars switch
        {
            1 => ColonyText("사원","Staff","社員"),
            2 => ColonyText("대리","Lead","主任"),
            3 => ColonyText("과장","Manager","課長"),
            4 => ColonyText("차장","Sr Manager","次長"),
            _ => ColonyText("부장","Director","部長")
        };

        private string GradeText(int grade) => ColonyText(grade+"등급","Grade "+grade,grade+"等級");
        private string StaffGrade(WorkerAgent a) => JobTitle(a.Stars)+"   ·   "+GradeText(w.Grade(a));
        private string GradeTrack(WorkerAgent a) =>
            JobTitle(a.Stars)+"   ·   "+ColonyText("등급 ","Grade ","等級 ")+w.Grade(a)+" / "+w.GradeCap(a);
        private string GradeAmount(int amount) => amount+" / "+GameWorld.XpPerGrade+" XP";

        // The bar always shows a single grade. A meal that crosses several
        // boundaries fills the preview and names the destination explicitly.
        private int ProjectedGrade(WorkerAgent a,int xp) =>
            Mathf.Min(w.GradeCap(a),xp/GameWorld.XpPerGrade);
        private int ProjectedRemainder(WorkerAgent a,int xp) =>
            xp>=w.PromotionXp(a) ? GameWorld.XpPerGrade : xp%GameWorld.XpPerGrade;

        private string ProjectedTraining(WorkerAgent a,int xp) =>
            GradeText(ProjectedGrade(a,xp))+"   ·   "+GradeAmount(ProjectedRemainder(a,xp));

        private string StatComparison(WorkerAgent a,int before,int after,StaffStat stat)
        {
            double old=w.GradeValue(a,stat,before), next=w.GradeValue(a,stat,after);
            // A late grade can change the rate by less than a hundredth.
            string format=System.Math.Abs(next-old)<.01 ? "#,0.####" : "#,0.##";
            string unit=stat==StaffStat.Mining ? loc.T("unit.per_sec") : "";
            string label=stat==StaffStat.Mining ? ColonyText("채굴 ","Mining ","採掘 ") :
                ColonyText("위력 ","Power ","採掘力 ");
            return label+old.ToString(format,CultureInfo.InvariantCulture)+" → "+
                next.ToString(format,CultureInfo.InvariantCulture)+unit;
        }

        private string TrainingSummary(WorkerAgent a,int before,int after) =>
            StatComparison(a,before,after,StaffStat.Mining)+"      ·      "+
            StatComparison(a,before,after,StaffStat.Stamina);

        // Never abbreviate a price, XP amount or the last few materials.
        private static string StaffAmount(int value) => value.ToString("#,0",CultureInfo.InvariantCulture);
        private static string PromotionAmount(long cents) =>
            "$"+(cents/100m).ToString("#,0.##",CultureInfo.InvariantCulture);

        private static Text FitStaffLine(Text line)
        {
            line.resizeTextMaxSize=line.fontSize;
            line.resizeTextMinSize=Mathf.Min(13,line.fontSize);
            line.resizeTextForBestFit=true;
            line.raycastTarget=false;
            return line;
        }

        private static UiKit.UiButton CareButton(RectTransform parent,string name,string text,
            UnityEngine.Events.UnityAction click,int x,int y,int width,int height)
        {
            var b=UiKit.Button(parent,null,text,Theme.F18,ButtonKind.Secondary,click,false);
            b.Rt.name=name;
            MineArt.ShiftButton(b);
            UiKit.TopLeft(b.Rt,x,y,width,height);
            return b;
        }

        private void BuildRankPanel(RectTransform card)
        {
            var panel=FieldFrame(card,"Staff rank",22,650,388,126);
            staffRank=RankStars.Add(panel,1,20,20,100,20);
            rankProgress=FitStaffLine(FieldText(panel,"",126,9,241,39,Theme.F18,Theme.Bone,TextAnchor.MiddleRight));
            rankProgress.name="Staff promotion quote";
            reviewRank=CareButton(panel,"Staff promotion","",ReviewRank,16,55,356,56);
        }

        private void BuildStaffExperience(RectTransform pane)
        {
            var panel=FieldFrame(pane,"Promotion progress",0,84,802,126);
            gradeHeading=FitStaffLine(FieldText(panel,"",22,10,290,39,Theme.F18,Theme.Bone));
            gradeHeading.name="Staff grade";
            xpAmount=FieldText(panel,"",316,10,208,39,Theme.F18,Theme.Bone,TextAnchor.MiddleRight);
            xpAmount.name="Staff xp";
            var track=UiKit.Flat("XP track",panel,Theme.Track);
            track.raycastTarget=false;
            UiKit.TopLeft(track.rectTransform,22,55,502,15);
            xpPreview=UiKit.Flat("XP preview",track.transform,Theme.Amber);
            xpFill=UiKit.Flat("XP earned",track.transform,Theme.Positive);
            xpPreview.raycastTarget=xpFill.raycastTarget=false;
            xpHint=FitStaffLine(FieldText(panel,"",22,78,502,36,Theme.F18,Theme.Mid));
            xpHint.name="Staff grade effect";
            trainWithFood=CareButton(panel,"Staff food","",ToggleWorkerFood,547,31,235,64);
        }

        private void RefreshStaffExperience()
        {
            var a=selectedStaff;
            staffRank.Set(a.Stars);
            bool finalRole=a.Stars>=GameWorld.TopStars, open=staffPromotion!=null;
            int grade=w.Grade(a), points=w.GradeXp(a);
            bool atCap=grade==w.GradeCap(a);
            bool max=finalRole && atCap, ready=atCap && !finalRole;
            gradeHeading.text=GradeTrack(a);
            UiKit.TopLeft(xpFill.rectTransform,0,0,Mathf.Round(502f*points/GameWorld.XpPerGrade),15);
            UiKit.TopLeft(xpPreview.rectTransform,0,0,0,15);
            xpAmount.text=max ? "MAX" : GradeAmount(points);
            xpAmount.color=atCap ? Theme.Positive : Theme.Bone;
            int carry=w.CarryXp(a);
            xpHint.text=max ? ColonyText("최고 등급에 도달했어요.","Highest grade reached.","最高等級に到達しました。") :
                carry>0 ? CarryMessage(carry) :
                ready ? (w.CanPromote(a) ? ColonyText("지금 승진할 수 있어요.","Ready for promotion.","昇進できます。") :
                    ColonyText("최대 등급  ·  승진 재료와 비용을 확인하세요.","Grade complete   ·   Check materials and funds.","等級達成   ·   素材と費用を確認")) :
                ColonyText("다음 등급   ·   ","Next grade   ·   ","次の等級   ·   ")+StatComparison(a,grade,grade+1,StaffStat.Mining);
            xpHint.color=ready ? Theme.Positive : Theme.Mid;
            trainWithFood.Rt.name=staffFood!=null ? "Staff food back" : "Staff food";
            trainWithFood.SetText(staffFood!=null ? ColonyText("개인 강화로 돌아가기","Back to training","個人強化に戻る") :
                ColonyText("음식으로 훈련","Train with food","食料で訓練"));
            trainWithFood.SetInteractable(staffFood!=null || (!max&&!ready));
            // Keep the exact price in view even on the food selection page.
            rankProgress.text=finalRole ? JobTitle(a.Stars)+"   ·   "+GradeText(grade) :
                ColonyText("승진비  ","Fee  ","昇進費  ")+PromotionAmount(w.PromotionCost(a));
            reviewRank.Rt.name=open ? "Staff promotion back" : "Staff promotion";
            string next=JobTitle(a.Stars+1);
            reviewRank.SetText(open ? ColonyText("개인 강화로 돌아가기","Back to training","個人強化に戻る") :
                max ? ColonyText("최고 등급 달성","Fully trained","最高等級達成") :
                finalRole ? ColonyText("최상위 직급","Top position","最上位職") :
                ready ? ColonyText(next+" 승진 심사","Review "+next,next+" 昇進審査") :
                ColonyText(next+" 승진 조건 보기",next+" requirements",next+" 昇進条件を見る"));
            reviewRank.SetInteractable(open||!finalRole);
            reviewRank.SetKind(!open&&ready&&w.CanPromote(a)?ButtonKind.Light:ButtonKind.Secondary);
        }

        private string RosterProgress(WorkerAgent a,out bool ready)
        {
            ready=false;
            if(w.Grade(a)==w.GradeCap(a))
            {
                if(a.Stars==GameWorld.TopStars) return "MAX";
                ready=w.CanPromote(a);
                if(ready) return ColonyText("승진 가능","Promote","昇進可能");
                long fee=w.PromotionCost(a);
                bool funded=w.Wallet.CanAfford(fee);
                for(int p=0;p<3;p++)
                    if(w.GearStock(p)<w.PromotionNeed(a,p))
                        return funded ? ColonyText("재료 부족","Need parts","素材不足") :
                            ColonyText("승진비·재료 부족","Need fee & parts","費用・素材不足");
                string gap=PromotionAmount((long)(fee-w.Wallet.BalanceCents));
                return ColonyText(gap+" 부족",gap+" short",gap+" 不足");
            }

            // A next-grade preview per visible card, only on page open.
            // Use the same low-star ingredients as the training screen.
            var plan=w.PlanMeal(a,false);
            string xp=w.GradeXp(a)+" XP  ·  ";
            int grades=plan==null ? 0 : ProjectedGrade(a,a.StarXp+plan.Gain)-w.Grade(a);
            if(grades>0)
            {
                ready=true;
                return xp+ColonyText($"조합 +{grades}등급",$"Mix +{grades} gr.",$"組合せ +{grades}級");
            }
            if(plan!=null) return GradeAmount(w.GradeXp(a));
            for(int i=0;i<SupplyCatalog.FoodCount;i++)
                if(w.SupplyCount(i)>0) return xp+ColonyText("직접 선택","Manual","直接選択");
            return xp+ColonyText("음식 없음","No food","食料なし");
        }

        private void RosterExperience(RectTransform panel,WorkerAgent a,bool selected)
        {
            string value=RosterProgress(a,out bool ready);
            var ink=selected ? UiKit.ActionInk : UiKit.ActionDetail;
            FitStaffLine(FieldText(panel,StaffGrade(a),79,51,139,25,Theme.F15,ink));
            FitStaffLine(FieldText(panel,value,222,51,158,25,Theme.F15,ready ? UiKit.ActionGain : ink,
                TextAnchor.MiddleRight)).name="Roster growth "+a.Id;
        }

        // Both subpages share the same back layer. They never coexist.
        private bool TryBackFromStaffPromotion()
        {
            var page=staffPromotion!=null ? staffPromotion : staffFood;
            if(page==null) return false;
            page.gameObject.SetActive(false);
            Object.Destroy(page.gameObject);
            staffPromotion=staffFood=null;
            staffMeal=null;
            staffStats.gameObject.SetActive(true);
            RefreshStaffExperience();
            return true;
        }

        private void ReviewRank()
        {
            if(!StaffOpen) return;
            CommitStaffName();
            bool back=staffPromotion!=null;
            TryBackFromStaffPromotion();
            if(back) { MineAudio.Cue("back"); return; }
            if(selectedStaff.Stars>=GameWorld.TopStars) return;
            HideStaffRoster();
            staffStats.gameObject.SetActive(false);
            BuildPromotion();
            RefreshStaffExperience();
            MineAudio.Cue("paper");
        }

        private static System.Collections.IEnumerator LiftPromotion(RectTransform badge)
        {
            var origin=badge.anchoredPosition;
            float start=Time.unscaledTime;
            while(Time.unscaledTime-start<.34f)
            {
                float t=(Time.unscaledTime-start)/.34f;
                badge.anchoredPosition=origin+Vector2.up*Mathf.Round(8f*Mathf.Sin(Mathf.PI*t));
                yield return null;
            }
            badge.anchoredPosition=origin;
        }

        private void BuildPromotion()
        {
            var a=selectedStaff;
            long cost=w.PromotionCost(a);
            int stars=a.Stars;
            var pane=staffPromotion=UiKit.Rect("Promotion review",staffStats.parent);
            UiKit.TopLeft(pane,0,StaffPageTop,802,530);
            var header=FieldFrame(pane,"Advancement",0,0,802,80);
            var heading=FitStaffLine(FieldText(header,JobTitle(stars)+"   →   "+JobTitle(stars+1),
                26,11,318,54,Theme.F24,Theme.Bone));
            RankStars.Add(header,stars,347,25,150,30,true);
            UiKit.TopLeft(UiKit.Icon(header,UiKit.Ic("chevron_right"),24,Theme.Mid).rectTransform,542,28,24,24);
            var newRank=RankStars.Add(header,stars+1,616,25,150,30,true);
            var currentLabel=FieldText(pane,ColonyText("현재","Current","現在"),248,89,209,32,Theme.F15,Theme.Mid,TextAnchor.MiddleRight);
            var nextLabel=FieldText(pane,ColonyText("승진 후","Promoted","昇進後"),502,89,185,32,Theme.F15,Theme.Mid,TextAnchor.MiddleRight);
            for(int i=0;i<RankStats.Length;i++)
            {
                var stat=RankStats[i];
                var row=UiKit.Flat("Rank "+stat,pane,MineArt.Paint(i%2==0?0x211627:0x342236)).rectTransform;
                UiKit.TopLeft(row,0,125+56*i,802,52);
                string title=i==0 ? ColonyText("채굴 위력","Dig power","採掘力") :
                    i==1 ? ColonyText("채굴 속도","Mining","採掘速度") : ColonyText("배낭 용량","Capacity","積載量");
                string icon=i==0?"dig_power":i==1?"dig_speed":"backpack";
                UiKit.TopLeft(UiKit.Icon(row,UiKit.Ic(icon),30,Color.white).rectTransform,18,11,30,30);
                FieldText(row,title,64,0,177,52,Theme.F18,Theme.Bone);
                double old=w.StaffValue(a,stat), raised=w.PromotedValue(a,stat);
                FieldText(row,FormatStaffValue(stat,old),248,0,209,52,Theme.F18,Theme.Bone,TextAnchor.MiddleRight);
                UiKit.TopLeft(UiKit.Icon(row,UiKit.Ic("chevron_right"),18,Theme.Low).rectTransform,475,17,18,18);
                FieldText(row,FormatStaffValue(stat,raised),502,0,185,52,Theme.F18,Theme.Positive,TextAnchor.MiddleRight);
                string gain=old>0 ? "+"+((raised/old-1)*100).ToString("0.#",CultureInfo.InvariantCulture)+"%" : "";
                FieldText(row,gain,690,0,99,52,Theme.F15,Theme.Positive,TextAnchor.MiddleRight);
            }

            var req=UiKit.Rect("Promotion requirements",pane);
            UiKit.TopLeft(req,0,302,802,228);
            int needXp=w.PromotionXp(a);
            bool enoughXp=a.StarXp>=needXp;
            FieldText(req,ColonyText("공방 재료   ·   보유 / 필요","Workshop materials   ·   Owned / Required","工房素材   ·   所持 / 必要"),
                14,0,474,38,Theme.F15,Theme.Mid);
            string tally=GradeTrack(a);
            FitStaffLine(FieldText(req,tally,488,0,300,38,Theme.F18,enoughXp?Theme.Positive:Theme.Danger,TextAnchor.MiddleRight));

            bool stocked=true;
            for(int i=0;i<3;i++)
            {
                var stock=w.GearStock(i);
                int need=w.PromotionNeed(a,i);
                string part=i==0 ? ColonyText("철재","Iron","鉄材") :
                    i==1 ? ColonyText("구리","Copper","銅") : ColonyText("수정","Crystal","水晶");
                var cell=FieldFrame(req,"Part "+i,i*270,45,262,64);
                FieldText(cell,part,12,8,78,48,Theme.F18,Theme.Bone);
                string amount=need==0 ? "–" : UiFmt.Count(stock)+" / "+need;
                FieldText(cell,amount,92,8,155,48,Theme.F18,need==0?Theme.Mid:stock>=need?Theme.Positive:Theme.Danger,TextAnchor.MiddleRight);
                stocked&=stock>=need;
            }
            bool ready=w.CanPromote(a);
            string hint=ready ? w.CarryXp(a)>0 ? CarryMessage(w.CarryXp(a)) :
                ColonyText("개인 강화와 장비는 그대로 유지됩니다.","Training and equipment will be kept.","個人強化と装備は維持されます。") : "";
            void Missing(string text) => hint+=(hint.Length>0 ? "   ·   " : "")+text;
            if(!enoughXp) Missing(ColonyText("훈련 필요  ","Train  ","訓練が必要  ")+StaffAmount(needXp-a.StarXp)+" XP");
            if(!stocked) Missing(ColonyText("공방 재료 부족","Missing materials","工房素材不足"));
            if(!w.Wallet.CanAfford(cost))
            {
                string gap=PromotionAmount((long)(cost-w.Wallet.BalanceCents));
                Missing(ColonyText(gap+" 부족","Need "+gap+" more",gap+" 不足"));
            }
            FitStaffLine(FieldText(req,hint,14,112,774,42,Theme.F15,ready?Theme.Mid:Theme.Amber,TextAnchor.MiddleCenter)).name="Staff promotion balance";
            string exact=PromotionAmount(cost);
            var purchase=CareButton(req,"Staff promote",ColonyText("승진","Promote","昇進")+"    "+exact,()=>
            {
                if(!StaffOpen || selectedStaff!=a || staffPromotion!=pane || a.Stars!=stars) return;
                CommitStaffName();
                if(!w.Promote(a,cost)) { MineAudio.Cue("reject"); return; }
                SaveStaff();
                MineAudio.Cue("upgrade");
                // Preserve the comparison after payment. No second purchase
                // can replace the confirmation under a double click.
                req.gameObject.SetActive(false);
                heading.text=ColonyText(JobTitle(a.Stars)+" 승진 완료","Promoted to "+JobTitle(a.Stars),JobTitle(a.Stars)+"に昇進");
                heading.color=Theme.Positive;
                currentLabel.text=ColonyText("승진 전","Before","昇進前");
                nextLabel.text=ColonyText("현재","Current","現在");
                FieldText(pane,ColonyText("개인 강화와 장비가 유지됐어요.","Training and equipment retained.","個人強化と装備を維持しました。"),
                    20,326,762,63,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
                CareButton(pane,"Staff promotion done",ColonyText("확인","Done","確認"),
                    ()=>TryBackFromStaffPromotion(),208,415,386,64).SetKind(ButtonKind.Light);
                UpdateTraining();
                RefreshStaffExperience();
                rankProgress.text=StaffGrade(a);
                reviewRank.SetText(ColonyText("이월 경험치   ","Carried over   ","繰り越し   ")+a.StarXp+" XP");
                reviewRank.SetInteractable(false);
                if(!DeviceSettings.ReduceMotion) newRank.StartCoroutine(LiftPromotion(newRank.rectTransform));
            },162,158,478,66);
            purchase.SetKind(ready?ButtonKind.Light:ButtonKind.Secondary);
            purchase.SetInteractable(ready);
            if(enoughXp && !stocked)
            {
                UiKit.TopLeft(purchase.Rt,14,158,368,66);
                CareButton(req,"Review materials",ColonyText("보관함에서 가공","Process materials","保管庫で加工"),()=>
                {
                    if(!StaffOpen || selectedStaff!=a || staffPromotion!=pane || stageBusy) return;
                    CloseStaff();
                    OpenResumes();
                    if(!ResumesOpen) return;
                    recipient=a;
                    SelectDepot(DepotPage.Supplies);
                    OpenSupplyGroup(SupplyPageSize);
                },396,158,392,66).SetKind(ButtonKind.Light);
            }
        }
    }
}
