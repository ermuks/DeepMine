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
            public readonly UiKit.UiButton[] Tier = new UiKit.UiButton[DrawCatalog.TierCount];
            public readonly Text[] Price = new Text[DrawCatalog.TierCount];
            public readonly Image[] PreviewLock = new Image[DrawCatalog.TierCount];
            public UiKit.UiButton Once, Ten;
            public Text Wallet, Staff, Title, Status, Rate, Other, Promise, Capacity, Bundle, Foods, Parts, Talent;
            public Image Crate;
            public Text Induction, RareWorkerRate;
            public DepotPage Page;
            public long OneCost, TenCost;
            public System.Numerics.BigInteger Balance;
            public int Crew, Remaining, Stage, Limit, PreviewCount;
            public float Poll;
            public Vector2 Size;
        }

        private RectTransform resumeRoot;
        private Depot depot;
        private int drawTier;
        private string DepotLanguage => ColonyText("ko","en","ja");
        public bool ResumesOpen => resumeRoot!=null;
        public RectTransform DrawTenRect => depot?.Ten?.Rt;

        private void OpenResumes()
        {
            if (ResumesOpen || !StageHubOpen || w.StagePhase!=StagePhase.Hub || stageBusy ||
                host.MenuOpen || SystemOpen || ConfirmOpen) return;
            MineAudio.Cue("resumes");
            CloseSkillWeb();
            hud.Panels.Close();

            if (!w.DrawUnlocked(drawTier)) drawTier=0;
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
            var shade=UiKit.Flat("Quiet depot",resumeRoot,new Color32(19,12,28,206));
            shade.raycastTarget=true;
            UiKit.Stretch(shade.rectTransform,0,0,0,0);

            var header=StageHeader(resumeRoot,ColonyText("광산 보급소","Mine depot","鉱山補給所"),out d.Wallet);
            UiKit.TopLeft(UiKit.Icon(header,UiKit.Ic("helmet"),32,Color.white).rectTransform,250,19,32,32);
            d.Staff=FieldText(header,CrewCountText(),292,12,166,46,Theme.F18,Theme.Bone);
            var back=UiKit.IconButton(header,UiKit.Ic("close"),48,ButtonKind.Secondary,()=>StageBack());
            back.Rt.name="Draw close";
            UiKit.Place(back.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-24,-11),48*Vector2.one);
            MineArt.ShiftButton(back);
            back.Tip(loc.T("tip.close"),"Esc");

            d.Frame=UiKit.Rect("Supply counter",resumeRoot);
            FitDepot(d);
            MineArt.ShiftPlate(d.Frame,true);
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
            else if (page==DepotPage.Odds) RefreshDrawOdds(drawTier);
            else RefreshCounter();
        }

        private void BuildDepot(Depot d)
        {
            FieldText(d.Shop,ColonyText("상자 등급","Crate tier","箱の等級"),24,22,252,48,
                Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
            for (int i=0;i<d.Tier.Length;i++)
            {
                int slot=i;
                var tier=d.Tier[i]=UiKit.Blank(d.Shop,ButtonKind.Secondary,()=>
                {
                    if (DrawShowing || depot!=d) return;
                    drawTier=slot;
                    RefreshCounter();
                });
                tier.Rt.name="Draw tier "+i;
                UiKit.TopLeft(tier.Rt,24,78+74*i,246,66);
                MineArt.ShiftButton(tier);
                var stamp=UiKit.Icon(tier.Rt,MineArt.DrawCrate(i,false),48,Color.white);
                UiKit.TopLeft(stamp.rectTransform,12,14,48,36);
                tier.Label=FieldText(tier.Rt,DrawCatalog.Name(i,DepotLanguage),70,3,134,34,
                    Theme.F18,Color.white);
                // Only the draw is locked. The tier itself still opens its preview.
                var badge=d.PreviewLock[i]=UiKit.Flat("Crate lock",tier.Rt,UiKit.ActionInk);
                badge.raycastTarget=false;
                UiKit.TopLeft(badge.rectTransform,210,7,24,24);
                var padlock=UiKit.Icon(badge.transform,UiKit.Ic("lock"),20,Color.white);
                UiKit.Center(padlock.rectTransform,0,0,20,20);
                d.Price[i]=FieldText(tier.Rt,"",70,34,164,26,Theme.F15,UiKit.ActionDetail);
                tier.Apply();
            }

            d.Title=FieldText(d.Shop,"",288,18,582,54,Theme.F32,Theme.Amber,TextAnchor.MiddleCenter);
            d.Bay=FieldFrame(d.Counter,"Depot bay",282,78,588,444);
            var scene=UiKit.Icon(d.Bay,MineArt.DrawDepot(),432,Color.white);
            UiKit.TopLeft(scene.rectTransform,6,6,576,432);
            d.Crate=UiKit.Icon(d.Bay,MineArt.DrawCrate(drawTier,false),288,Color.white);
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
            d.Status=FieldText(d.Shop,"",882,22,318,48,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);

            var info=FieldFrame(d.Shop,"Next draw",882,78,318,444);
            var miner=UiKit.Icon(info,UiKit.Ic("recruit"),38,Color.white);
            UiKit.TopLeft(miner.rectTransform,22,27,38,38);
            FieldText(info,ColonyText("인부 합류","Worker","作業員加入"),68,22,110,46,Theme.F18,Theme.Bone);
            d.Rate=FieldText(info,"",178,16,116,56,Theme.F32,Theme.Positive,TextAnchor.MiddleRight);
            // This is a subset of the worker chance, not a third category.
            var branch=UiKit.Flat("Included rate",info,Theme.Hairline);
            branch.raycastTarget=false;
            UiKit.TopLeft(branch.rectTransform,38,71,2,24);
            var hook=UiKit.Flat("Included rate",info,Theme.Hairline);
            hook.raycastTarget=false;
            UiKit.TopLeft(hook.rectTransform,38,94,11,2);
            RankStars.Add(info,5,56,87,80,16);
            FieldText(info,JobTitle(GameWorld.TopStars),139,75,68,40,Theme.F15,Theme.Mid);
            d.RareWorkerRate=FieldText(info,"",206,75,88,40,Theme.F18,Theme.Bone,TextAnchor.MiddleRight);
            d.RareWorkerRate.name="Next five star worker";
            FieldText(info,ColonyText("아이템","Items","アイテム"),24,126,128,42,Theme.F18,Theme.Bone);
            d.Other=FieldText(info,"",152,126,142,42,Theme.F18,Theme.Bone,TextAnchor.MiddleRight);
            var rule=UiKit.Flat("Divider",info,Theme.Hairline);
            rule.raycastTarget=false;
            UiKit.TopLeft(rule.rectTransform,24,184,270,2);
            d.Promise=FieldText(info,"",18,198,282,40,Theme.F18,Theme.Amber,TextAnchor.MiddleCenter);
            d.Capacity=FieldText(info,"",18,240,282,36,Theme.F15,Theme.Mid,TextAnchor.MiddleCenter);
            var line=UiKit.Flat("Divider",info,Theme.Hairline);
            line.raycastTarget=false;
            UiKit.TopLeft(line.rectTransform,24,286,270,2);
            d.Foods=FieldText(info,"",20,302,278,38,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            d.Parts=FieldText(info,"",20,341,278,38,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            d.Talent=FieldText(info,"",20,388,278,36,Theme.F15,Theme.Mid,TextAnchor.MiddleCenter);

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
            depot.Remaining=w.DrawRemaining(drawTier);
            depot.Staff.text=CrewCountText();
            depot.Wallet.text=depot.Balance<100000000 ? DepotPrice((long)depot.Balance) : UiFmt.Money(depot.Balance);
        }

        private static string DepotPrice(long cents) =>
            "$"+(cents/100m).ToString("#,0.##",System.Globalization.CultureInfo.InvariantCulture);

        private void RefreshCounter()
        {
            var d=depot;
            int t=drawTier;
            bool unlocked=w.DrawUnlocked(t);
            bool full=w.Crew.ActiveCount>=w.MaxWorkers;
            for(int i=0;i<d.Tier.Length;i++)
            {
                bool open=w.DrawUnlocked(i);
                // Introduce one upcoming crate, with its actual unlock condition.
                bool visible=open || (i>0 && w.DrawUnlocked(i-1));
                if (d.Tier[i].Rt.gameObject.activeSelf != visible) d.Tier[i].Rt.gameObject.SetActive(visible);
                if (!visible) continue;
                int stage=DrawCatalog.Stage(i);
                d.Tier[i].SetSelected(i==t,true);
                d.PreviewLock[i].gameObject.SetActive(!open);
                d.Price[i].color=open ? UiKit.ActionInk : UiKit.ActionDetail;
                long quote=w.DrawCost(i,1);
                d.Price[i].text=open ? (quote<100000000 ? DepotPrice(quote) : UiFmt.Money(quote))
                    : ColonyText("지층 "+stage+" 도달","Reach layer "+stage,"第"+stage+"層で解放");
            }
            d.Crate.sprite=MineArt.DrawCrate(t,false);
            d.Title.text=DrawCatalog.Name(t,DepotLanguage);
            int rate=w.DrawWorkerPercent(t), left=w.DrawRemaining(t);
            d.Remaining=left;
            d.Status.text=unlocked ? ColonyText("다음 1회 확률","Next draw odds","次の1回の確率")
                : ColonyText("상자 미리보기","Crate preview","箱のプレビュー");
            d.Rate.text=rate+"%";
            d.RareWorkerRate.text=DepotPercent(DrawCatalog.StarPercent(t,5,rate));
            d.Other.text=(100-rate)+"%";
            d.Promise.text=full ? ColonyText("인부 정원 도달","Crew full","定員に達しました")
                : left==1 ? ColonyText("다음 인부 확정","Worker guaranteed","次は作業員確定")
                : ColonyText(left+"회 안에 인부 확정","Worker within "+left+" draws",left+"回以内に加入確定");
            d.Capacity.text=full ? ColonyText("아이템만 나와요","Items only","アイテムのみ")
                : left==1 ? ColonyText("직급은 무작위","Random job title","役職は抽選です")
                : w.DrawHires==0 ? ColonyText("첫 합류는 모든 등급 합산","First hire across all tiers","初回は全等級を合算")
                : ColonyText("기본 합류 확률 ","Base worker rate ","基本加入率 ")+DrawCatalog.WorkerPercent(t)+"%";
            decimal foodRate=(100-rate)*DrawCatalog.FoodPercent(t)/100m;
            string Percent(decimal share) => share.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"%";
            d.Foods.text=ColonyText("음식","Food","食品")+" ×"+DrawCatalog.Quantity(t,0)+"   "+Percent(foodRate);
            d.Parts.text=ColonyText("재료","Materials","素材")+" ×"+DrawCatalog.Quantity(t,SupplyCatalog.FoodCount)+"   "+Percent(100-rate-foodRate);
            d.Talent.text=ColonyText("직급·훈련 적용 전 채굴 위력  ","Base mining power  ","役職・研修前の採掘力  ")+w.DrawStaminaRange(t);
            var training=w.DrawInduction(t);
            d.Induction.text=full || !training.Active ? "" : InductionText(training);
            d.Induction.transform.parent.gameObject.SetActive(training.Active && !full);
            d.OneCost=w.DrawCost(t,1);
            d.TenCost=w.DrawCost(t,10);
            string once=DepotPrice(d.OneCost), bundle=DepotPrice(d.TenCost);
            string separator=once.Length>19 || bundle.Length>19 ? "\n" : "   ";
            d.Once.SetText(ColonyText("1회 뽑기","Draw 1","1回引く")+separator+once);
            d.Ten.SetText(ColonyText("10회 뽑기","Draw 10","10回引く")+separator+bundle);
            bool one=w.CanDraw(t,1), ten=w.CanDraw(t,10);
            d.Once.SetInteractable(one);
            d.Ten.SetInteractable(ten);
            d.Once.SetKind(one ? ButtonKind.Light : ButtonKind.Secondary);
            d.Ten.SetKind(ten ? ButtonKind.Light : ButtonKind.Secondary);
            RefreshDrawBudget(true);
        }

        // Preview the selected bill using the same signed cent balance as the
        // register. A hover never rolls a draw or changes either price.
        private void RefreshDrawBudget(bool force)
        {
            var d=depot;
            int count=d.Ten.Fx.Hover ? 10 : d.Once.Fx.Hover ? 1 : 0;
            if (!force && count==d.PreviewCount) return;
            d.PreviewCount=count;
            if (!w.DrawUnlocked(drawTier))
            {
                int level=DrawCatalog.Stage(drawTier);
                d.Bundle.color=Theme.Amber;
                d.Bundle.text=ColonyText("지층 "+level+"에 도달하면 열립니다.",
                    "Available from layer "+level+".","第"+level+"層から開けられます。");
                return;
            }
            if (count==0 && d.Balance>=d.OneCost)
            {
                d.Bundle.color=Theme.Mid;
                d.Bundle.text=ColonyText("인부가 늘면 다음 가격이 올라요. 10회 비용은 결제 시 고정됩니다.",
                    "Prices increase with hires. All ten draws use the price shown.",
                    "加入で次の価格が上がります。10回分は購入時の価格に固定されます。");
                return;
            }
            if (count==0) count=1;
            var after=d.Balance-(count==1 ? d.OneCost : d.TenCost);
            if (after.Sign<0)
            {
                string gap=DepotPrice((long)-after);
                d.Bundle.color=Theme.Amber;
                d.Bundle.text=ColonyText(count+"회 뽑기까지 "+gap+" 부족",
                    "Draw "+count+"   ·   "+gap+" short",count+"回引くには "+gap+" 不足");
                return;
            }
            string balance=after<=long.MaxValue ? DepotPrice((long)after) : UiFmt.Money(after);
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
                string gap=DepotPrice((long)(fee-after));
                d.Bundle.color=Theme.Amber;
                d.Bundle.text+=ColonyText($"   ·   {name} 승진비 {gap} 부족",
                    $"   ·   {gap} short to promote {name}",$"   ·   {name}の昇進費が {gap} 不足");
                return;
            }
            if (d.Crew<d.Limit)
                d.Bundle.text+=ColonyText("   ·   인부가 합류하면 다음 뽑기 가격이 올라요.",
                    "   ·   A hire raises the next price.","   ·   加入で次の価格が上がります。");
        }

        private void TickResumes(float dt)
        {
            if (depot==null || host.MenuOpen || SystemOpen) return;
            if (depot.Size!=hud.LogicalSize) FitDepot(depot);
            if (DrawShowing) { TickDraw(); return; }
            if (depot.Page==DepotPage.Counter) RefreshDrawBudget(false);
            depot.Poll-=dt;
            if (depot.Poll>0) return;
            depot.Poll=.25f;
            if (depot.Balance==w.Wallet.BalanceCents && depot.Crew==w.Crew.ActiveCount &&
                depot.Stage==w.StageNumber && depot.Limit==w.MaxWorkers && depot.Remaining==w.DrawRemaining(drawTier) &&
                (depot.Page!=DepotPage.Counter || depot.OneCost==w.DrawCost(drawTier,1))) return;
            RefreshRegister();
            if (depot.Page==DepotPage.Counter) RefreshCounter();
            else if (depot.Page==DepotPage.Odds) RefreshDrawOdds(drawTier);
        }
    }
}
