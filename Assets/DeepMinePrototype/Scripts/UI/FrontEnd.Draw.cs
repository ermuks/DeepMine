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
            public int Selected, Born, FinishedAt, Contacts;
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
            if (!w.TryDraw(drawTier,count,cost,out var rewards))
            {
                RefreshRegister();
                RefreshCounter();
                MineAudio.Cue("reject");
                return;
            }

            var p=parcel=new Parcel { Cards=rewards, Paid=cost, Born=Time.frameCount };
            SaveWorkshop();
            RefreshRegister();
            d.Shop.gameObject.SetActive(false);
            d.Tabs.gameObject.SetActive(false);
            p.Root=UiKit.Rect("Draw receipt",d.Frame);
            UiKit.Stretch(p.Root,0,0,0,0);
            p.Opening=UiKit.Rect("Parcel opening",p.Root);
            UiKit.Stretch(p.Opening,0,0,0,0);
            FieldText(p.Opening,DrawCatalog.Name(drawTier,DepotLanguage),232,14,760,58,Theme.F32,Theme.Amber,TextAnchor.MiddleCenter);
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
            // Spotlight the same newcomer as the receipt, keeping the ten
            // cards in draw order. The preview never shows unawarded items.
            p.Preview=UiKit.Rect("Featured reward",p.Opening);
            p.PreviewAlpha=p.Preview.gameObject.AddComponent<CanvasGroup>();
            p.PreviewAlpha.alpha=0;
            p.Selected=HighlightParcel(rewards);
            var first=rewards[p.Selected];
            var mark=UiKit.Icon(p.Preview,ParcelSprite(first),120,Color.white);
            UiKit.Stretch(mark.rectTransform,0,0,0,0);
            RankStars.Add(p.Preview,first.Stars,10,-25,100,20,true);

            BuildReceipt(p);
            if (DeviceSettings.ReduceMotion) FinishDraw();
            else if (count==1) TapParcel(p);
            else MineAudio.Cue("paper",.8f);
        }

        // Keep the actual order. Select the highest rank among new workers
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
            r.IsWorker ? r.Worker.Name(loc.IsKorean) : SupplyCatalog.Name(r.Item,DepotLanguage);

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
            if (!r.IsWorker) return SupplyCatalog.Effect(r.Item,DepotLanguage);
            var a=r.Worker;
            return ColonyText("채굴 위력 ","Mining power ","採掘力 ")+w.StaffValue(a,StaffStat.Stamina).ToString("0")+
                   ColonyText("   ·   채굴 속도 ","   ·   Mining ","   ·   採掘速度 ")+
                   w.StaffValue(a,StaffStat.Mining).ToString("0.##")+loc.T("unit.per_sec");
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
            FieldText(p.Goods,DrawCatalog.Name(drawTier,DepotLanguage)+"  ×"+p.Cards.Length,
                36,21,258,46,Theme.F18,Theme.Mid);
            var price=DepotPrice(p.Paid);
            FieldText(p.Goods,"−"+(price.Length>20 ? UiFmt.Money(p.Paid) : price),
                923,21,265,46,Theme.F18,Theme.Mid,TextAnchor.MiddleRight);
            if (single) SingleParcel(p);
            else ParcelGrid(p);
            p.Controls=UiKit.Rect("Receipt actions",p.Goods);
            UiKit.Stretch(p.Controls,0,0,0,0);
            var bag=UiKit.Button(p.Controls,UiKit.Ic("backpack"),ColonyText("보관함","Inventory","保管庫"),
                Theme.F18,ButtonKind.Secondary,()=>DismissDraw(true));
            bag.Rt.name="Draw loot bag";
            UiKit.TopLeft(bag.Rt,302,580,300,70);
            MineArt.ShiftButton(bag);
            bool bagUseful=hires<p.Cards.Length;
            bag.Rt.gameObject.SetActive(bagUseful);
            var done=UiKit.Button(p.Controls,UiKit.Ic("check"),ColonyText("확인","Done","確認"),
                Theme.F18,ButtonKind.Light,()=>DismissDraw(false));
            done.Rt.name="Draw done";
            UiKit.TopLeft(done.Rt,bagUseful ? 622 : 462,580,300,70);
            MineArt.ShiftButton(done);
            p.Goods.gameObject.SetActive(false);
        }

        private void SingleParcel(Parcel p)
        {
            var card=p.Cards[0];
            // Keep the open box at the left and use the right panel for the
            // item's benefit, or the new employee's individual stats.
            var art=p.SingleBay=FieldFrame(p.Goods,"Parcel bay",42,92,588,444);
            UiKit.TopLeft(UiKit.Icon(art,MineArt.DrawDepot(),432,Color.white).rectTransform,6,6,576,432);
            UiKit.TopLeft(UiKit.Icon(art,MineArt.DrawCrate(drawTier,true),288,Color.white).rectTransform,150,150,288,216);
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
            Row(card.IsWorker ? GradeTrack(card.Worker) : ParcelAmount(card),167,43,Theme.F24,Theme.Amber);
            string benefit=ParcelEffect(card);
            Row(benefit,215,52,Theme.F18,Theme.Positive);
            if (card.IsWorker)
            {
                Row(InductionResult(card.Worker),280,40,Theme.F15,Theme.Amber);
                Row(ColonyText("사무실에서 인부를 눌러 장비를 골라 보세요.","Choose their gear at the office.","事務所で作業員の装備を決めましょう。"),
                    338,48,Theme.F18,Theme.Bone);
            }
            else
            {
                Row(ColonyText("보유 수량  ","In stock  ","所持数  ")+UiFmt.Count(w.SupplyCount(card.Item)),312,42,Theme.F18,Theme.Bone);
                Row(SupplyCatalog.IsFood(card.Item)
                    ? ColonyText("보관함에서 경험치를 받을 인부를 선택하세요.","Choose a worker in Inventory to give them XP.","保管庫で経験値を渡す作業員を選びます。")
                    : ColonyText("보관함에서 공방 재료로 가공할 수 있어요.","Process into workshop parts in Inventory.","保管庫で工房の素材に加工できます。"),
                    355,48,Theme.F15,Theme.Mid);
            }
        }

        private void ParcelGrid(Parcel p)
        {
            int count=p.Cards.Length;
            p.Slots=new UiKit.UiButton[count];
            p.Faces=new CanvasGroup[count];
            p.Amounts=new Text[count];
            for (int i=0;i<count;i++)
            {
                int index=i;
                var reward=p.Cards[i];
                var slot=p.Slots[i]=UiKit.Blank(p.Goods,ButtonKind.Secondary,()=>FocusParcel(p,index));
                slot.Rt.name="Draw card "+i;
                UiKit.TopLeft(slot.Rt,36+(i%5)*234,82+(i/5)*190,216,178);
                MineArt.ShiftButton(slot);
                p.Faces[i]=slot.Rt.gameObject.AddComponent<CanvasGroup>();
                p.Faces[i].alpha=0;
                p.Faces[i].blocksRaycasts=false;

                var image=UiKit.Icon(slot.Rt,ParcelSprite(reward),96,Color.white);
                UiKit.TopLeft(image.rectTransform,60,35,96,96);
                RankStars.Add(slot.Rt,reward.Stars,12,12,80,16);
                p.Amounts[i]=FieldText(slot.Rt,ParcelAmount(reward),96,5,108,30,Theme.F15,UiKit.ActionDetail,TextAnchor.MiddleRight);
                if (reward.IsWorker)
                {
                    var accent=UiKit.Icon(slot.Rt,UiKit.Ic("relic_glint"),24,Color.white);
                    accent.canvasRenderer.SetColor(UiKit.ActionInk);
                    UiKit.TopLeft(accent.rectTransform,158,42,24,24);
                }
                slot.Label=FieldText(slot.Rt,ParcelName(reward),10,130,196,36,Theme.F18,Color.white,TextAnchor.MiddleCenter);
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
            for(int i=0;i<p.Slots.Length;i++)
            {
                var b=p.Slots[i];
                b.SetSelected(i==index,true);
                p.Amounts[i].color=p.Cards[i].IsWorker ? UiKit.ActionGain :
                    i==index ? UiKit.ActionInk : UiKit.ActionDetail;
            }
            p.Type.text=ParcelType(r)+"   ·   "+ParcelName(r)+(r.IsWorker ? "   ·   "+GradeTrack(r.Worker) : "  "+ParcelAmount(r));
            p.Details.text=ParcelEffect(r);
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
                var pos=p.Slots[i].Rt.anchoredPosition;
                float lift=p.Cards[i].IsWorker ? 8*Mathf.Sin(progress*Mathf.PI) : 0;
                pos.y=-82-i/5*190+Mathf.Round(lift-24*(1-progress)*(1-progress));
                p.Slots[i].Rt.anchoredPosition=pos;
            }
            if (age>=1.78f) FinishDraw();
        }

        private void OpenParcel(Parcel p)
        {
            p.Open=true;
            p.Glints.gameObject.SetActive(true);
            depot.Crate.sprite=MineArt.DrawCrate(drawTier,true);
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
                    UiKit.TopLeft(p.Slots[i].Rt,36+i%5*234,82+i/5*190,216,178);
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
            var selection=p.Cards[p.Selected];
            p.Root.gameObject.SetActive(false);
            Object.Destroy(p.Root.gameObject);
            parcel=null;
            var d=depot;
            UiKit.TopLeft(d.Bay,282,78,588,444);
            d.Crate.rectTransform.anchoredPosition=new Vector2(150,-150);
            d.Crate.sprite=MineArt.DrawCrate(drawTier,false);
            SelectDepot(supplies ? DepotPage.Supplies : DepotPage.Counter);
            if (supplies)
            {
                if (selection.IsWorker) selection=System.Array.Find(p.Cards,r=>!r.IsWorker);
                if (selection!=null) SelectSupply(selection.Item);
            }
        }
    }
}
