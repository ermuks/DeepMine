using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        // One purchase, one reveal. All paths, including reduced motion, use
        // the same immutable receipt. Revealing or inspecting it never pays.
        private sealed class Parcel
        {
            public DrawReward[] Cards;
            public int Selected, Born, FinishedAt, Contacts, Rolls;
            public UiKit.UiButton Watch, Bag;
            public long Paid;
            public float Age;
            public bool Open, Finished;
            public RectTransform Root, Opening, Goods, Preview, Glints, Controls, Skip, Detail;
            public RectTransform SingleBay;
            public CanvasGroup PreviewAlpha, SingleInfo;
            public readonly RectTransform[] Stars = new RectTransform[8];
            public Text Details, Type;
            public Text[] Amounts;
            public UiKit.UiButton[] Slots;
            public CanvasGroup[] Faces;
        }
        private Parcel parcel;
        private float lastReceiptClosed=-1;
        public bool DrawShowing => parcel!=null;
        public bool DrawFinished => parcel!=null && parcel.Finished;

        private void BuyParcel(int count)
        {
            var d=depot;
            if (Time.unscaledTime-lastReceiptClosed<.22f || d==null || d.Page!=DepotPage.Counter || DrawShowing || host.MenuOpen || SystemOpen) return;
            long cost=count==1 ? d.OneCost : d.TenCost;
            if (d.Stage!=w.StageNumber || !w.TryDraw(0,count,cost,out var rewards))
            {
                RefreshRegister();
                RefreshCounter();
                MineAudio.Cue("reject");
                return;
            }

            var p=parcel=new Parcel { Cards=GroupRewards(rewards), Rolls=count, Paid=cost, Born=Time.frameCount };
            SaveWorkshop();
            RefreshRegister();
            d.Shop.gameObject.SetActive(false);
            d.Tabs.gameObject.SetActive(false);
            p.Root=UiKit.Rect("Draw receipt",d.Frame);
            UiKit.Stretch(p.Root,0,0,0,0);
            p.Opening=UiKit.Rect("Parcel opening",p.Root);
            UiKit.Stretch(p.Opening,0,0,0,0);
            FieldText(p.Opening,OrderTitle,232,14,760,58,Theme.F32,Theme.Amber,TextAnchor.MiddleCenter);
            var skip=UiKit.Button(p.Opening,null,ColonyText("건너뛰기  [Space]","Skip  [Space]","スキップ  [Space]"),
                Theme.F18,ButtonKind.Secondary,FinishDraw,false);
            p.Skip=skip.Rt;
            skip.Rt.name="Draw skip";
            UiKit.TopLeft(skip.Rt,459,571,306,64);
            MineArt.ShiftButton(skip);

            p.Glints=UiKit.Rect("Dust in lamplight",p.Opening);
            UiKit.TopLeft(p.Glints,318,78,588,444);
            for (int i=0;i<p.Stars.Length;i++)
            {
                var glow=UiKit.Icon(p.Glints,UiKit.Ic("relic_glint"),24,i%2==0?Theme.Amber:Theme.Bone);
                p.Stars[i]=glow.rectTransform;
            }
            p.Glints.gameObject.SetActive(false);
            // Spotlight the same newcomer as the receipt.
            p.Preview=UiKit.Rect("Featured reward",p.Opening);
            p.PreviewAlpha=p.Preview.gameObject.AddComponent<CanvasGroup>();
            p.PreviewAlpha.alpha=0;
            p.Selected=HighlightParcel(p.Cards);
            var first=p.Cards[p.Selected];
            var mark=UiKit.Icon(p.Preview,ParcelSprite(first),120,Color.white);
            UiKit.Stretch(mark.rectTransform,0,0,0,0);
            RankStars.Add(p.Preview,first.Stars,10,-25,100,20,true);

            BuildReceipt(p);
            if (DeviceSettings.ReduceMotion) FinishDraw();
            else if (count==1) TapParcel(p);
            else MineAudio.Cue("paper",.8f);
        }

        // Preserve first appearance and individual hires. Only the receipt
        // folds identical supplies; never mutate the paid rewards or stock.
        internal static DrawReward[] GroupRewards(DrawReward[] cards)
        {
            if(cards.Length<2) return cards;
            var rows=new System.Collections.Generic.List<DrawReward>(cards.Length);
            foreach(var card in cards)
            {
                if(card.IsWorker) { rows.Add(card); continue; }
                var item=rows.Find(r=>r.Item==card.Item && !r.IsWorker);
                if(item==null) rows.Add(new DrawReward { Item=card.Item, Quantity=card.Quantity });
                else item.Quantity+=card.Quantity;
            }
            return rows.ToArray();
        }

        // Select the highest rank among new workers
        // first, or among the items if no worker has arrived.
        private static int HighlightParcel(DrawReward[] cards)
        {
            int best=0;
            for(int i=1;i<cards.Length;i++)
            {
                if(cards[i].IsWorker!=cards[best].IsWorker)
                {
                    if(cards[i].IsWorker) best=i;
                }
                else if(cards[i].Stars>cards[best].Stars) best=i;
            }
            return best;
        }

        private Sprite ParcelSprite(DrawReward r) => r.IsWorker
            ? MinerPortrait.Standing(r.Worker.Variant,r.Stars) : MineArt.DrawItem(r.Item,r.Stars);

        private string ParcelName(DrawReward r) =>
            r.IsWorker ? r.Worker.Name(loc.IsKorean) : SupplyCatalog.Name(r.Item,CatalogLanguage);

        private string ParcelType(DrawReward r) => r.IsWorker ?
            (r.Guaranteed ? ColonyText("인부 확정","Guaranteed","確定加入") :
             ColonyText("인부 합류","New worker","作業員加入")) :
            SupplyCatalog.IsFood(r.Item) ? ColonyText("음식","Food","食料") :
                ColonyText("강화 재료","Material","強化素材");

        private string ParcelAmount(DrawReward r) => r.IsWorker ? JobTitle(r.Stars) : "×"+r.Quantity;
        private string InductionText(CrewInduction c) =>
            ColonyText($"신입 훈련   속도 +{c.Mining}   배낭 +{c.Capacity}   위력 +{c.Stamina}",
                $"Training   Speed +{c.Mining}   Pack +{c.Capacity}   Power +{c.Stamina}",
                $"新人研修   速度 +{c.Mining}   バッグ +{c.Capacity}   採掘力 +{c.Stamina}");

        private string InductionResult(WorkerAgent a)
        {
            var c=new CrewInduction(w.StaffLevel(a,StaffStat.Mining),w.StaffLevel(a,StaffStat.Capacity),w.StaffLevel(a,StaffStat.Stamina));
            return c.Active ? InductionText(c) : "";
        }

        private string ParcelEffect(DrawReward r)
        {
            if (!r.IsWorker) return SupplyYield(r);
            var a=r.Worker;
            return ColonyText("채굴 위력 ","Mining power ","採掘力 ")+w.StaffValue(a,StaffStat.Stamina).ToString("0")+
                   ColonyText("   ·   채굴 속도 ","   ·   Mining ","   ·   採掘速度 ")+
                   w.StaffSwingRate(w.StaffValue(a,StaffStat.Mining),a.MaxStamina).ToString("0.##")+loc.T("unit.per_sec");
        }

        private string SupplyYield(DrawReward r,bool compact=false)
        {
            if(SupplyCatalog.IsFood(r.Item))
                return "+"+(r.Quantity*SupplyCatalog.FoodXp(r.Item))+" XP";
            string value="";
            for(int part=0;part<3;part++)
            {
                int n=SupplyCatalog.Part(r.Item,part)*r.Quantity;
                if(n==0) continue;
                if(value.Length>0) value+="  ";
                value+=(part==0 ? ColonyText("철재","Iron","鉄材") :
                    part==1 ? ColonyText("구리","Copper","銅") : ColonyText("수정","Crystal","水晶"))+
                    (compact ? "+" : " +")+n;
            }
            return value;
        }

        private string ParcelSummary(DrawReward[] rows)
        {
            int xp=0;
            var parts=new int[3];
            foreach(var r in rows)
            {
                if(r.IsWorker) continue;
                xp+=SupplyCatalog.FoodXp(r.Item)*r.Quantity;
                for(int i=0;i<parts.Length;i++) parts[i]+=SupplyCatalog.Part(r.Item,i)*r.Quantity;
            }
            string line=xp>0 ? ColonyText("음식 ","Food ","食料 ")+xp+" XP" : "";
            if(parts[0]+parts[1]+parts[2]>0)
            {
                if(line.Length>0) line+="     ·     ";
                line+=ColonyText("가공 시","If processed","加工後");
                for(int i=0;i<3;i++)
                    if(parts[i]>0) line+="   "+(i==0 ? ColonyText("철재","Iron","鉄材") :
                        i==1 ? ColonyText("구리","Copper","銅") : ColonyText("수정","Crystal","水晶"))+" +"+parts[i];
            }
            return line;
        }

        private static DrawReward BagSelection(Parcel p)
        {
            var card=p.Cards[p.Selected];
            return card.IsWorker ? System.Array.Find(p.Cards,r=>!r.IsWorker) : card;
        }

        private string BagAction(Parcel p)
        {
            var card=BagSelection(p);
            if(card==null) return "";
            return SupplyCatalog.IsFood(card.Item)
                ? ColonyText("보관함 · 인부 훈련","Inventory · Train","保管庫・訓練")
                : ColonyText("보관함 · 재료 가공","Inventory · Process","保管庫・加工");
        }

        private void BuildReceipt(Parcel p)
        {
            p.Goods=UiKit.Rect("Draw results",p.Root);
            UiKit.Stretch(p.Goods,0,0,0,0);
            int hires=0;
            foreach (var card in p.Cards) if (card.IsWorker) ++hires;
            bool single=p.Cards.Length==1;
            string title=hires>0 ? ColonyText("신입 인부 "+hires+"명 합류",
                hires==1 ? "1 new worker" : hires+" new workers","新しい作業員 "+hires+"人") :
                ColonyText("보급품 도착","Supplies received","補給品到着");
            FieldText(p.Goods,title,305,16,614,58,Theme.F32,Theme.Amber,TextAnchor.MiddleCenter);
            UiKit.TopLeft(UiKit.Icon(p.Goods,MineArt.DrawCrate(0,false),48,Color.white).rectTransform,36,25,56,42);
            FieldText(p.Goods,"×"+p.Rolls,104,21,140,46,Theme.F18,Theme.Mid);
            var price=UiFmt.Money(p.Paid);
            FieldText(p.Goods,"−"+price,
                923,21,265,46,Theme.F18,Theme.Mid,TextAnchor.MiddleRight);
            if (single) SingleParcel(p);
            else ParcelGrid(p);
            p.Controls=UiKit.Rect("Receipt actions",p.Goods);
            UiKit.Stretch(p.Controls,0,0,0,0);
            var bag=p.Bag=UiKit.Button(p.Controls,UiKit.Ic("backpack"),BagAction(p),
                Theme.F18,ButtonKind.Secondary,()=>DismissDraw(true));
            bag.Rt.name="Draw loot bag";
            bool watch=w.ContinuousMining && w.DispatchOnly && hires>0;
            UiKit.TopLeft(bag.Rt,watch ? 142 : 302,580,300,70);
            MineArt.ShiftButton(bag);
            bool bagUseful=hires<p.Cards.Length;
            bag.Rt.gameObject.SetActive(bagUseful);
            bag.SetKind(watch ? ButtonKind.Secondary : ButtonKind.Light);
            var done=UiKit.Button(p.Controls,UiKit.Ic("check"),ColonyText("보급소로","Back to depot","補給所へ"),
                Theme.F18,watch || bagUseful ? ButtonKind.Secondary : ButtonKind.Light,()=>DismissDraw(false));
            done.Rt.name="Draw done";
            UiKit.TopLeft(done.Rt,watch && bagUseful ? 782 : bagUseful || watch ? 622 : 462,580,300,70);
            MineArt.ShiftButton(done);
            if(watch)
            {
                p.Watch=UiKit.Button(p.Controls,UiKit.Ic("helmet"),ReadyForShift ?
                    ColonyText("파견 후 신입 관찰","Send crew & watch hire","派遣して新人を追う") : ColonyText("신입 관찰","Watch new hire","新人を追う"),
                    Theme.F18,ButtonKind.Light,()=>WatchNewHire(p));
                p.Watch.Rt.name="Watch new hire";
                UiKit.TopLeft(p.Watch.Rt,bagUseful ? 462 : 302,580,300,70);
                MineArt.ShiftButton(p.Watch);
            }
            p.Goods.gameObject.SetActive(false);
        }

        private WorkerAgent FeaturedHire(Parcel p)
        {
            var selected=p.Cards[p.Selected];
            return selected.IsWorker ? selected.Worker : p.Cards[HighlightParcel(p.Cards)].Worker;
        }

        private void WatchNewHire(Parcel p)
        {
            if(parcel!=p || !p.Finished || w.ShiftPending || w.ReturningToPost || stageBusy || host.MenuOpen || SystemOpen || ConfirmOpen) return;
            var hire=FeaturedHire(p);
            if(!CanWatchWorker(hire) || w.Crew.Get(hire.Id)!=hire) return;
            CloseResumes();
            WatchHaul(hire.Id);
        }

        private void SingleParcel(Parcel p)
        {
            var card=p.Cards[0];
            // Keep the open box at the left and use the right panel for the
            // item's benefit, or the new employee's individual stats.
            var art=p.SingleBay=FieldFrame(p.Goods,"Parcel bay",42,92,588,444);
            UiKit.TopLeft(UiKit.Icon(art,MineArt.DrawDepot(),432,Color.white).rectTransform,6,6,576,432);
            UiKit.TopLeft(UiKit.Icon(art,MineArt.DrawCrate(0,true),288,Color.white).rectTransform,150,150,288,216);
            UiKit.TopLeft(UiKit.Icon(art,ParcelSprite(card),144,Color.white).rectTransform,222,30,144,144);

            var info=FieldFrame(p.Goods,"Supply details",650,92,532,444);
            p.SingleInfo=info.gameObject.AddComponent<CanvasGroup>();
            void Row(string value,int top,int height,int font,Color tint)
            {
                var label=FieldText(info,value,16,top,500,height,font,tint,TextAnchor.MiddleCenter);
                label.supportRichText=false;
            }
            Row(ParcelType(card),18,42,Theme.F18,Theme.Mid);
            RankStars.Add(info,card.Stars,191,67,150,30,true);
            Row(ParcelName(card),106,58,Theme.F32,Theme.Bone);
            Row(card.IsWorker ? JobTitle(card.Stars)+"   "+GradeFraction(card.Worker) : ParcelAmount(card),167,43,Theme.F24,Theme.Amber);
            string benefit=ParcelEffect(card);
            if(!card.IsWorker && !SupplyCatalog.IsFood(card.Item))
                benefit=ColonyText("가공 시   ","If processed   ","加工後   ")+benefit;
            Row(benefit,215,52,Theme.F18,Theme.Positive);
            if (card.IsWorker)
            {
                Row(InductionResult(card.Worker),280,40,Theme.F15,Theme.Amber);
                Row(CrewTraitLabel(card.Worker.Resume),
                    338,48,Theme.F18,Theme.Bone);
            }
            else
            {
                Row(ColonyText("보유  ","In stock  ","所持  ")+UiFmt.Count(w.SupplyCount(card.Item)),312,42,Theme.F18,Theme.Bone);
            }
        }

        private static void PositionReward(Parcel p,int i,float offset=0)
        {
            int count=p.Cards.Length;
            int perRow=count<=5 ? count : (count+1)/2;
            int row=i/perRow;
            int width=Mathf.Min(perRow,count-row*perRow);
            UiKit.TopLeft(p.Slots[i].Rt,612-117*width+9+(i%perRow)*234,
                (count<=5 ? 188 : 110+row*176)+offset,216,166);
        }

        // Only the three-part recipes need icons. Keep their order identical
        // to the names in the shipment total and the selected item's detail.
        private void ParcelBenefit(RectTransform slot,DrawReward reward)
        {
            int count=0;
            for(int i=0;i<3;++i) if(SupplyCatalog.Part(reward.Item,i)>0) ++count;
            if(count<3)
            {
                string value=reward.IsWorker ? CrewTraitLabel(reward.Worker.Resume) : SupplyYield(reward,count==2);
                FitStaffLine(FieldText(slot,value,9,127,198,29,Theme.F15,UiKit.ActionGain,TextAnchor.MiddleCenter));
                return;
            }
            for(int i=0;i<3;++i)
            {
                int amount=SupplyCatalog.Part(reward.Item,i)*reward.Quantity;
                int left=9+66*i;
                var icon=UiKit.Icon(slot,MineArt.WorkshopGood(i),24,Color.white);
                UiKit.TopLeft(icon.rectTransform,left,129,24,24);
                FieldText(slot,"+"+amount,left+25,127,40,29,Theme.F15,UiKit.ActionGain);
            }
        }

        private void ParcelGrid(Parcel p)
        {
            int count=p.Cards.Length;
            var summary=FitStaffLine(FieldText(p.Goods,ParcelSummary(p.Cards),40,63,1144,40,
                Theme.F18,Theme.Positive,TextAnchor.MiddleCenter));
            summary.name="Shipment total";
            p.Slots=new UiKit.UiButton[count];
            p.Faces=new CanvasGroup[count];
            p.Amounts=new Text[count];
            for (int i=0;i<count;i++)
            {
                int index=i;
                var reward=p.Cards[i];
                var slot=p.Slots[i]=UiKit.Blank(p.Goods,ButtonKind.Secondary,()=>FocusParcel(p,index));
                slot.Rt.name="Draw card "+i;
                PositionReward(p,i);
                MineArt.ShiftButton(slot);
                p.Faces[i]=slot.Rt.gameObject.AddComponent<CanvasGroup>();
                p.Faces[i].alpha=0;
                p.Faces[i].blocksRaycasts=false;

                var image=UiKit.Icon(slot.Rt,ParcelSprite(reward),72,Color.white);
                UiKit.TopLeft(image.rectTransform,72,29,72,72);
                if(reward.IsWorker) RankStars.Add(slot.Rt,reward.Stars,12,12,80,16);
                p.Amounts[i]=FieldText(slot.Rt,ParcelAmount(reward),96,5,108,30,Theme.F15,UiKit.ActionDetail,TextAnchor.MiddleRight);
                if (reward.IsWorker)
                {
                    var accent=UiKit.Icon(slot.Rt,UiKit.Ic("relic_glint"),24,Color.white);
                    accent.canvasRenderer.SetColor(UiKit.ActionInk);
                    UiKit.TopLeft(accent.rectTransform,158,42,24,24);
                }
                ParcelBenefit(slot.Rt,reward);
                slot.Label=FitStaffLine(FieldText(slot.Rt,ParcelName(reward),10,95,196,36,Theme.F18,Color.white,TextAnchor.MiddleCenter));
                slot.Label.supportRichText=false;
                slot.Apply();
            }
            var details=p.Detail=FieldFrame(p.Goods,"Receipt detail",36,466,1152,86);
            p.Type=FieldText(details,"",14,5,1124,38,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            p.Type.supportRichText=false;
            p.Details=FieldText(details,"",14,42,1124,36,Theme.F15,Theme.Positive,TextAnchor.MiddleCenter);
            p.Details.supportRichText=false;
            FocusParcel(p,p.Selected);
        }

        private void FocusParcel(Parcel p,int index)
        {
            if (p!=parcel) return;
            var r=p.Cards[index];
            p.Selected=index;
            p.Bag?.SetText(BagAction(p));
            for(int i=0;i<p.Slots.Length;i++)
            {
                var b=p.Slots[i];
                b.SetSelected(i==index,true);
                p.Amounts[i].color=p.Cards[i].IsWorker ? UiKit.ActionGain :
                    i==index ? UiKit.ActionInk : UiKit.ActionDetail;
            }
            p.Type.text=(r.IsWorker && r.Guaranteed ? ParcelType(r)+"   ·   " : "")+ParcelName(r)+
                (r.IsWorker ? "   ·   "+GradeFraction(r.Worker) : "  "+ParcelAmount(r));
            p.Details.text=r.IsWorker ? ParcelEffect(r) :
                (r.Quantity>1 ? ColonyText("개당 ","Each  ","1個あたり  ") : "")+SupplyCatalog.Effect(r.Item,CatalogLanguage)+
                ColonyText("    ·    보유 ","    ·    In stock ","    ·    所持 ")+UiFmt.Count(w.SupplyCount(r.Item));
            if(r.IsWorker)
            {
                string course=InductionResult(r.Worker);
                if(course.Length>0) p.Details.text+="    ·    "+course;
            }
        }

        private const float CardsStart=.92f, CardSpacing=.075f;

        // One roll while a single crate settles, or one muted click per
        // visible card. Do not queue missed clicks after a hitch or a skip.
        private static void TapParcel(Parcel p)
        {
            bool single=p.Cards.Length==1;
            float elapsed=p.Age-(single?0:CardsStart);
            if(elapsed<0) return;
            int count=single ? 4 : p.Cards.Length;
            int hit=Mathf.FloorToInt(elapsed/CardSpacing);
            if(hit>=count || hit<p.Contacts) return;
            p.Contacts=hit+1;
            float strength=hit==count-1 ? 1 : hit%5==0 ? .94f : hit%2==0 ? .81f : .7f;
            MineAudio.Cue("draw",strength);
        }

        private void TickDraw()
        {
            var p=parcel;
            if (p.Born==Time.frameCount) return;
            var kb=Keyboard.current;
            bool accept=kb?.spaceKey.wasPressedThisFrame==true || kb?.enterKey.wasPressedThisFrame==true ||
                kb?.numpadEnterKey.wasPressedThisFrame==true || Gamepad.current?.buttonSouth.wasPressedThisFrame==true;
            if (p.Finished)
            {
                if(p.Watch!=null)
                {
                    var hire=FeaturedHire(p);
                    bool ready=!w.ShiftPending && CanWatchWorker(hire) && !w.ReturningToPost && w.Crew.Get(hire.Id)==hire;
                    if(p.Watch.Button.interactable!=ready) p.Watch.SetInteractable(ready);
                }
                if (accept && p.FinishedAt!=Time.frameCount) DismissDraw(false);
                return;
            }
            if (accept || DeviceSettings.ReduceMotion) { FinishDraw(); return; }

            p.Age+=UiTime.Delta;
            float age=p.Age;
            TapParcel(p);
            if (!p.Open && age>=.32f) OpenParcel(p);
            if (age<CardsStart)
            {
                // Seat the box, open the lid, then raise the featured reward.
                float settle= Mathf.Clamp01(age/.32f);
                float lift=Mathf.Clamp01((age-.32f)/.45f);
                lift=1-(1-lift)*(1-lift);
                float bump=8*Mathf.Sin(settle*Mathf.PI);
                float x=Mathf.SmoothStep(282,318,settle);
                depot.Bay.anchoredPosition=new Vector2(Mathf.Round(x),-78);
                depot.Crate.rectTransform.anchoredPosition=new Vector2(150,-150-Mathf.Round(bump));
                p.PreviewAlpha.alpha=Mathf.Clamp01((age-.32f)*8);
                UiKit.TopLeft(p.Preview,552,Mathf.Round(246-145*lift),120,120);
                if (p.Open)
                {
                    float burst=Mathf.Clamp01((age-.32f)/.6f);
                    for (int i=0;i<p.Stars.Length;i++)
                    {
                        float angle=(i+1)*Mathf.PI/(p.Stars.Length+1);
                        float radius=44+burst*(i%2==0 ? 148 : 180);
                        float size=6*Mathf.Round((1-burst)*4);
                        UiKit.Center(p.Stars[i],Mathf.Round(radius*Mathf.Cos(angle)),
                            Mathf.Round(6+radius*.76f*Mathf.Sin(angle)),size,size);
                    }
                }
                return;
            }
            if (!p.Goods.gameObject.activeSelf) ShowReceipt(p,false);
            if (p.SingleBay!=null)
            {
                float slide=Mathf.SmoothStep(0,1,(age-CardsStart)/.3f);
                p.SingleBay.anchoredPosition=new Vector2(Mathf.Round(318-276*slide),-Mathf.Round(78+14*slide));
                p.SingleInfo.alpha=Mathf.Clamp01((slide-.65f)/.35f);
                if (slide>=1) FinishDraw();
                return;
            }
            for(int i=0;i<p.Faces.Length;i++)
            {
                float progress=Mathf.Clamp01((age-CardsStart-CardSpacing*i)/.18f);
                p.Faces[i].alpha=progress;
                float lift=p.Cards[i].IsWorker ? 8*Mathf.Sin(progress*Mathf.PI) : 0;
                PositionReward(p,i,Mathf.Round(24*(1-progress)*(1-progress)-lift));
            }
            if (age>=CardsStart+CardSpacing*(p.Faces.Length-1)+.18f) FinishDraw();
        }

        private void OpenParcel(Parcel p)
        {
            p.Open=true;
            p.Glints.gameObject.SetActive(true);
            depot.Crate.sprite=MineArt.DrawCrate(0,true);
            MineAudio.Cue("open",.54f);
        }

        private void ShowReceipt(Parcel p,bool ready)
        {
            depot.Counter.gameObject.SetActive(false);
            p.Goods.gameObject.SetActive(true);
            p.Controls.gameObject.SetActive(ready);
            if (ready && p.SingleBay!=null)
            {
                p.SingleBay.anchoredPosition=new Vector2(42,-92);
                p.SingleInfo.alpha=1;
            }
            if (p.Detail!=null) p.Detail.gameObject.SetActive(ready);
            if (!ready) p.Skip.SetParent(p.Root,false);
            else p.Skip.gameObject.SetActive(false);
            p.Opening.gameObject.SetActive(false);
        }

        private void FinishDraw()
        {
            var p=parcel;
            if (p==null || p.Finished) return;
            p.Finished=true;
            p.FinishedAt=Time.frameCount;
            ShowReceipt(p,true);
            if (p.Faces!=null)
            {
                for(int i=0;i<p.Faces.Length;i++)
                {
                    p.Faces[i].alpha=1;
                    p.Faces[i].blocksRaycasts=true;
                    PositionReward(p,i);
                }
            }
            if(System.Array.Exists(p.Cards,r=>r.IsWorker)) MineAudio.Cue("hire",.84f);
            else if(p.Contacts==0) MineAudio.Cue("paper",.62f);
        }

        private void DismissDraw(bool supplies)
        {
            var p=parcel;
            if (p==null || !p.Finished) return;
            lastReceiptClosed=Time.unscaledTime;
            var selection=supplies ? BagSelection(p) : null;
            p.Root.gameObject.SetActive(false);
            Object.Destroy(p.Root.gameObject);
            parcel=null;
            var d=depot;
            UiKit.TopLeft(d.Bay,282,78,588,444);
            d.Crate.rectTransform.anchoredPosition=new Vector2(150,-150);
            d.Crate.sprite=MineArt.DrawCrate(0,false);
            SelectDepot(supplies ? DepotPage.Supplies : DepotPage.Counter);
            if (selection!=null) SelectSupply(selection.Item);
        }
    }
}
