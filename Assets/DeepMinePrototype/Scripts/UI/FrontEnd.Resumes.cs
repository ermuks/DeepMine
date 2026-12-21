using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        // The old board remains the entry point. The register and all three
        // pages share the same wallet, crew counter and close target.
        private enum DepotPage { Counter, Supplies, Odds }
        private sealed class Depot
        {
            public RectTransform Frame, Tabs, Counter, Shop, Bay, Supplies, Odds;
            public readonly UiKit.UiButton[] Tab = new UiKit.UiButton[3];
            public readonly Text[] BalanceRows=new Text[4];
            public UiKit.UiButton Once, Ten;
            public Text Wallet, Staff, Promise, Capacity, Bundle, Induction;
            public readonly Text[] Rates=new Text[3];
            public readonly UiKit.Bar[] Chances=new UiKit.Bar[3];
            public Image Crate;
            public DepotPage Page;
            public long OneCost, TenCost;
            public System.Numerics.BigInteger Balance;
            public int Crew, Remaining, Stage, Limit, PreviewCount;
            public float Poll;
            public Vector2 Size;
        }

        private RectTransform resumeRoot;
        private Depot depot;
        private string OrderTitle => ColonyText("광산 보급 상자","Mine supplies","鉱山補給箱");
        public bool ResumesOpen => resumeRoot!=null;
        public RectTransform DrawTenRect => depot?.Ten?.Rt;

        private void OpenResumes()
        {
            if (ResumesOpen || !StageHubOpen || w.StagePhase!=StagePhase.Hub || stageBusy ||
                host.MenuOpen || SystemOpen || ConfirmOpen) return;
            MineAudio.Cue("resumes");
            CloseSkillWeb();
            hud.Panels.Close();

            var d=depot=new Depot();
            resumeRoot=UiKit.Rect("Supply depot",layer);
            UiKit.Stretch(resumeRoot,0,0,0,0);
            UiKit.OwnCanvas(resumeRoot,true);
            var room=UiKit.Rect("Office",resumeRoot).gameObject.AddComponent<RawImage>();
            room.texture=MineArt.Office();
            room.raycastTarget=false;
            var fit=room.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio=(float)room.texture.width/room.texture.height;
            fit.aspectMode=AspectRatioFitter.AspectMode.EnvelopeParent;
            var shade = UiKit.WindowShade("Quiet depot", resumeRoot);

            var header=StageHeader(resumeRoot,ColonyText("광산 보급소","Mine depot","鉱山補給所"),out d.Wallet);
            UiKit.TopLeft(UiKit.Icon(header,UiKit.Ic("helmet"),32,Color.white).rectTransform,250,19,32,32);
            d.Staff=FieldText(header,CrewCountText(),292,12,166,46,Theme.F18,Theme.Bone);
            var back = WindowClose(header, shade, 48, () => StageBack(), "Esc", back: true);
            back.Rt.name="Draw close";
            UiKit.Place(back.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-24,-11),48*Vector2.one);
            MineArt.ShiftButton(back);

            d.Frame=UiKit.Rect("Supply counter",resumeRoot);
            FitDepot(d);
            MineArt.WindowPlate(d.Frame).raycastTarget = true;
            for(int i=0;i<4;i++) MineArt.Rivet(d.Frame,12+i%2*1194,12+i/2*660);
            d.Tabs=UiKit.Rect("Depot pages",d.Frame);
            UiKit.TopLeft(d.Tabs,0,-68,1224,60);
            void Tab(DepotPage page,string name,string icon,string text)
            {
                int i=(int)page;
                var key=UiKit.Button(d.Tabs,UiKit.Ic(icon),text,Theme.F18,ButtonKind.Secondary,()=>SelectDepot(page));
                key.Rt.name=name;
                MineArt.ShiftButton(key);
                UiKit.TopLeft(key.Rt,186+i*288,0,276,58);
                d.Tab[i]=key;
            }
            Tab(DepotPage.Counter,"Draw home","recruit",ColonyText("보급 뽑기","Draw supplies","補給抽選"));
            Tab(DepotPage.Supplies,"Draw supplies","backpack",ColonyText("보관함","Inventory","保管庫"));
            Tab(DepotPage.Odds,"Draw rates","map",ColonyText("상세 확률","Drop rates","提供割合"));

            RectTransform Page(string name)
            {
                var panel=UiKit.Rect(name,d.Frame);
                UiKit.TopLeft(panel,0,0,1224,690);
                return panel;
            }
            d.Counter=Page("Draw counter");
            d.Shop=Page("Supply selection");
            d.Supplies=Page("Supply inventory");
            d.Odds=Page("Supply odds");
            BuildSupplies(d.Supplies);
            BuildDrawOdds(d.Odds);
            BuildDepot(d);
            SelectDepot(DepotPage.Counter);
        }

        private void FitDepot(Depot d)
        {
            d.Size=hud.LogicalSize;
            // Keep the tabs below the global wallet on short windows.
            float scale=Mathf.Clamp01(Mathf.Min((d.Size.x-28)/1224,(d.Size.y-116)/758));
            UiKit.Center(d.Frame,0,-Mathf.Round(46+34*scale),1224,690);
            d.Frame.localScale=Vector3.one*scale;
        }

        private void CloseResumes()
        {
            if (!ResumesOpen) return;
            resumeRoot.gameObject.SetActive(false);
            Object.Destroy(resumeRoot.gameObject);
            resumeRoot=null;
            recipientList=null;
            recipient=null;
            recipients.Clear();
            depot=null;
            parcel=null;
            RefreshHubUnlock();
        }

        private bool HandleDrawBack()
        {
            if (!ResumesOpen) return false;
            if (DrawShowing)
            {
                if (DrawFinished) DismissDraw(false);
                else FinishDraw();
                return true;
            }
            if (depot.Page==DepotPage.Counter) return false;
            if (depot.Page==DepotPage.Supplies && ChoosingRecipient)
            {
                HideRecipientList();
                return true;
            }
            SelectDepot(DepotPage.Counter);
            return true;
        }

        private void SelectDepot(DepotPage page)
        {
            if (DrawShowing || depot==null) return;
            var d=depot;
            d.Page=page;
            d.Tabs.gameObject.SetActive(true);
            d.Shop.gameObject.SetActive(page==DepotPage.Counter);
            d.Counter.gameObject.SetActive(page==DepotPage.Counter);
            d.Supplies.gameObject.SetActive(page==DepotPage.Supplies);
            d.Odds.gameObject.SetActive(page==DepotPage.Odds);
            for (int i=0;i<d.Tab.Length;i++)
                d.Tab[i].SetSelected(i==(int)page,true);
            RefreshRegister();
            if (page==DepotPage.Supplies) RefreshSupplies();
            else if (page==DepotPage.Odds) RefreshDrawOdds(w.DrawBand);
            else RefreshCounter();
        }

        private void BuildDepot(Depot d)
        {
            FieldText(d.Shop,ColonyText("보유 현황","On hand","現在の在庫"),24,22,246,48,
                Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
            var stores=FieldFrame(d.Shop,"Office stores",24,78,246,444);
            for(int row=0;row<4;row++)
            {
                int top=14+row*106;
                if(row>0)
                {
                    var divider=UiKit.Flat("Divider",stores,Theme.Hairline);
                    divider.raycastTarget=false;
                    UiKit.TopLeft(divider.rectTransform,20,top-4,206,2);
                }
                var sprite=row==0 ? MineArt.DrawItem(0) : MineArt.WorkshopGood(row-1);
                UiKit.TopLeft(UiKit.Icon(stores,sprite,48,Color.white).rectTransform,17,top+25,48,48);
                string title=row==0 ? ColonyText("훈련 음식","Food","訓練用の食料") :
                    row==1 ? ColonyText("철재","Iron","鉄材") : row==2 ? ColonyText("구리","Copper","銅") :
                    ColonyText("수정","Crystal","水晶");
                FieldText(stores,title,79,top+13,150,31,Theme.F18,Theme.Mid);
                d.BalanceRows[row]=FitStaffLine(FieldText(stores,"",79,top+45,150,40,Theme.F18,Theme.Bone));
            }
            FieldText(d.Shop,OrderTitle,288,18,582,54,Theme.F32,Theme.Bone,TextAnchor.MiddleCenter);
            d.Bay=FieldFrame(d.Counter,"Depot bay",282,78,588,444);
            var scene=UiKit.Icon(d.Bay,MineArt.DrawDepot(),432,Color.white);
            UiKit.TopLeft(scene.rectTransform,6,6,576,432);
            d.Crate=UiKit.Icon(d.Bay,MineArt.DrawCrate(0,false),288,Color.white);
            UiKit.TopLeft(d.Crate.rectTransform,150,150,288,216);
            var trainingBadge=FieldFrame(d.Shop,"Training preview",300,461,552,44,true);
            d.Induction=FieldText(trainingBadge,"",6,2,540,40,Theme.F18,Theme.Positive,TextAnchor.MiddleCenter);
            if(w.BulkTargetTonnes>0)
            {
                var contract=FieldFrame(d.Shop,"Bulk order",300,88,552,48,true);
                int t=w.BulkTargetTonnes;
                FieldText(contract,ColonyText($"인부 납품 {t}t 초과분 보너스  ·  최대 +50%",
                    $"Crew deliveries above {t}t   ·   Up to +50%",$"仲間の納品 {t}t 超過分   ·   最大 +50%"),
                    6,4,540,40,Theme.F18,Theme.Amber,TextAnchor.MiddleCenter);
            }
            FieldText(d.Shop,ColonyText("다음 1회 확률","Next draw odds","次の1回の確率"),
                882,22,318,48,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);

            var info=FieldFrame(d.Shop,"Next draw",882,78,318,444);
            // Each outcome appears once, on the same 0–100% scale.
            for(int i=0;i<3;i++)
            {
                int y=20+96*i;
                var sprite=i==0 ? UiKit.Ic("recruit") : i==1 ? MineArt.DrawItem(0) : UiKit.Ic("upgrade");
                string label=i==0 ? ColonyText("인부 합류","Worker","作業員加入") :
                    i==1 ? ColonyText("훈련 음식","Food","訓練食") : ColonyText("강화 재료","Materials","強化素材");
                UiKit.TopLeft(UiKit.Icon(info,sprite,36,Color.white).rectTransform,23,y+6,36,36);
                FieldText(info,label,69,y,108,48,Theme.F18,Theme.Bone);
                var value=d.Rates[i]=FieldText(info,"",179,y,116,48,Theme.F24,Theme.Bone,TextAnchor.MiddleRight);
                value.name="Draw chance "+i;
                var bar=d.Chances[i]=UiKit.MakeBar(info,Theme.Positive);
                MineArt.ShiftGauge(bar);
                UiKit.TopLeft(UiKit.BarRect(bar),24,y+54,270,10);
            }
            var rule=UiKit.Flat("Divider",info,Theme.Hairline);
            rule.raycastTarget=false;
            UiKit.TopLeft(rule.rectTransform,24,306,270,2);
            d.Promise=FieldText(info,"",18,322,282,48,Theme.F18,Theme.Amber,TextAnchor.MiddleCenter);
            d.Capacity=FieldText(info,"",18,374,282,42,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);

            d.Bundle=FitStaffLine(FieldText(d.Shop,"",282,527,918,42,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter));
            d.Bundle.supportRichText=false;
            d.Bundle.name="Draw budget";
            UiKit.UiButton Buy(bool ten)
            {
                var button=UiKit.Button(d.Shop,UiKit.Ic("coin"),"",Theme.F18,ButtonKind.Secondary,
                    ()=>BuyParcel(ten ? 10 : 1),false);
                button.Rt.name=ten ? "Draw ten" : "Draw once";
                UiKit.TopLeft(button.Rt,ten ? 747 : 282,578,453,82);
                MineArt.ShiftButton(button);
                return button;
            }
            d.Once=Buy(false);
            d.Ten=Buy(true);
        }

        private void RefreshRegister()
        {
            depot.Balance=w.Wallet.BalanceCents;
            depot.Crew=w.Crew.ActiveCount;
            depot.Limit=w.MaxWorkers;
            depot.Stage=w.StageNumber;
            depot.Remaining=w.DrawRemaining(0);
            depot.Staff.text=CrewCountText();
            depot.Wallet.text=UiFmt.Money(depot.Balance);
        }

        private void RefreshCounter()
        {
            var d=depot;
            int t=w.DrawBand;
            bool full=w.Crew.ActiveCount>=w.MaxWorkers;
            long xp=0;
            for(int i=0;i<SupplyCatalog.FoodCount;i++) xp+=(long)w.SupplyCount(i)*SupplyCatalog.FoodXp(i);
            d.BalanceRows[0].text=xp.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)+" XP";
            for(int i=0;i<3;i++) d.BalanceRows[i+1].text=UiFmt.Count(w.GearStock(i));
            int rate=w.DrawWorkerPercent(0), left=w.DrawRemaining(0);
            d.Remaining=left;
            d.Promise.text=full ? ColonyText("인부 정원 도달","Crew full","定員に達しました")
                : left==1 ? ColonyText("다음 인부 확정","Worker guaranteed","次は作業員確定")
                : ColonyText(left+"회 안에 인부 확정","Worker within "+left+" draws",left+"回以内に加入確定");
            d.Capacity.text=full ? ColonyText("아이템만 나와요","Items only","アイテムのみ")
                : left==1 ? ColonyText("직급은 무작위","Random job title","役職は抽選です")
                : w.DrawHires==0 ? ColonyText("첫 채용 보장","First hire","初回の加入保証")
                : ColonyText($"뽑기로 채용 {w.DrawHires}명",$"Hires from draws   {w.DrawHires}",$"抽選で加入   {w.DrawHires}人");
            decimal foodRate=(100-rate)*DrawCatalog.FoodPercent(t)/100m;
            void Chance(int row,decimal share)
            {
                d.Rates[row].text=share.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"%";
                d.Chances[row].Set((float)(share/100m));
            }
            Chance(0,rate);
            Chance(1,foodRate);
            Chance(2,100-rate-foodRate);
            var training=w.DrawInduction(t);
            d.Induction.text=full || !training.Active ? "" : InductionText(training);
            d.Induction.transform.parent.gameObject.SetActive(training.Active && !full);
            d.OneCost=w.DrawCost(0,1);
            d.TenCost=w.DrawCost(0,10);
            string once=OrderPrice(d.OneCost), bundle=OrderPrice(d.TenCost);
            string separator=once.Length>19 || bundle.Length>19 ? "\n" : "   ";
            d.Once.SetText(ColonyText("1회 뽑기","Draw 1","1回引く")+separator+once);
            d.Ten.SetText(ColonyText("10회 뽑기","Draw 10","10回引く")+separator+bundle);
            bool one=w.CanDraw(0,1), ten=w.CanDraw(0,10);
            d.Once.SetInteractable(one);
            d.Ten.SetInteractable(ten);
            d.Once.SetKind(one ? ButtonKind.Light : ButtonKind.Secondary);
            d.Ten.SetKind(ButtonKind.Secondary);
            RefreshDrawBudget(true);
        }

        private static string OrderPrice(long cost) => cost>0 ? UiFmt.Money(cost) : "—";

        // Preview the selected bill using the same signed cent balance as the
        // register. A hover never rolls a draw or changes either price.
        private void RefreshDrawBudget(bool force)
        {
            var d=depot;
            int count=d.Ten.Fx.Hover ? 10 : d.Once.Fx.Hover ? 1 : 0;
            if (!force && count==d.PreviewCount) return;
            d.PreviewCount=count;
            if ((count==10 ? d.TenCost : d.OneCost)<=0)
            {
                d.Bundle.text=ColonyText("주문할 수 없습니다.","Order unavailable.","注文できません。");
                d.Bundle.color=Theme.Mid;
                return;
            }
            if (count==0 && d.Balance>=d.OneCost)
            {
                d.Bundle.color=Theme.Mid;
                string next=OrderPrice(w.DrawUnitAfter(1));
                d.Bundle.text=ColonyText($"1회 후 {next}로 인상    ·    10회 가격에 인상분 포함",
                    $"Next price {next}    ·    Ten includes each increase",
                    $"1回後 {next} に値上げ    ·    10回は値上げ分込み");
                return;
            }
            if (count==0) count=1;
            var after=d.Balance-(count==1 ? d.OneCost : d.TenCost);
            if (after.Sign<0)
            {
                string gap=UiFmt.Money((long)-after);
                d.Bundle.color=Theme.Amber;
                d.Bundle.text=ColonyText(count+"회 뽑기까지 "+gap+" 부족",
                    "Draw "+count+"   ·   "+gap+" short",count+"回引くには "+gap+" 不足");
                return;
            }
            string balance=UiFmt.Money(after);
            d.Bundle.color=Theme.Bone;
            d.Bundle.text=ColonyText(count+"회 뽑기 후 잔액   "+balance,
                "Balance after "+count+"   "+balance,count+"回引いた後の残高   "+balance);
            // Replace the generic hint only when this quote alone would put
            // an otherwise ready promotion out of reach. Never reserve funds.
            foreach(var worker in w.Crew.Workers)
            {
                long fee=w.PromotionCost(worker);
                if(after>=fee || !w.CanPromote(worker)) continue;
                string name=worker.Name(loc.IsKorean);
                string gap=UiFmt.Money((long)(fee-after));
                d.Bundle.color=Theme.Amber;
                d.Bundle.text+=ColonyText($"   ·   {name} 승진비 {gap} 부족",
                    $"   ·   {gap} short to promote {name}",$"   ·   {name}の昇進費が {gap} 不足");
                return;
            }
            string nextUnit=OrderPrice(w.DrawUnitAfter(count));
            d.Bundle.text+=ColonyText("   ·   이후 1회 "+nextUnit,"   ·   Next draw "+nextUnit,"   ·   その次の1回 "+nextUnit);
        }

        private void TickResumes(float dt)
        {
            if (depot==null || host.MenuOpen || SystemOpen) return;
            if (depot.Size!=hud.LogicalSize) FitDepot(depot);
            if (DrawShowing) { TickDraw(); return; }
            if (depot.Page==DepotPage.Supplies) RefreshSupplyStock();
            if (depot.Page==DepotPage.Counter) RefreshDrawBudget(false);
            depot.Poll-=dt;
            if (depot.Poll>0) return;
            depot.Poll=.25f;
            if (depot.Balance==w.Wallet.BalanceCents && depot.Crew==w.Crew.ActiveCount &&
                depot.Stage==w.StageNumber && depot.Limit==w.MaxWorkers && depot.Remaining==w.DrawRemaining(0) &&
                (depot.Page!=DepotPage.Counter || depot.OneCost==w.DrawCost(0,1))) return;
            RefreshRegister();
            if (depot.Page==DepotPage.Counter) RefreshCounter();
            else if (depot.Page==DepotPage.Odds) RefreshDrawOdds(w.DrawBand);
        }
    }
}
