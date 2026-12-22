using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using BigInteger = System.Numerics.BigInteger;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private const int MarketRows = 6;
        // Row IDs are bytes and 0 already means the whole warehouse.
        private const int AtParSale = byte.MaxValue + 1;
        private const string SaleUpgrade = "economy.sell";
        private UiKit.UiButton marketDoor;
        private Text marketSign, monitorWeight;
        private Image stockLight, monitorStock;
        private int monitorRevision;
        private MarketView market;
        public bool MarketOpen => market != null;

        private sealed class MarketRow
        {
            public RectTransform Root;
            public Image Icon, Fall;
            public Text Ore, Mass, Price, Change, Crash;
            public MarketSpark Chart;
            public UiKit.UiButton Sell;
            public byte Id;
            public long Grams, Tick;
            public decimal Multiplier;
            public BigInteger Premium;
        }

        private sealed class MarketView
        {
            public RectTransform Root;
            public Text Balance, Countdown, Heading, Total, Stock, Bonus, Receipt, Page, Effect, Requirement, Level;
            public UiKit.Bar Timer, Progress;
            public UiKit.UiButton All, AtPar, Upgrade, Previous, Next;
            public readonly MarketRow[] Rows = new MarketRow[MarketRows];
            public readonly List<byte> Listed = new List<byte>();
            public int Index, Seconds = -1, Revision = -1;
            public BigInteger Cash;
            public long Tick, PressTick;
            public decimal Multiplier, PressMultiplier;
            public int PressId = -1;
            public float ClearReceipt;
        }

        private void BuildMarketMonitor()
        {
            var art = UiKit.Rect("Market monitor", officeRoom);
            var pos = new Vector2(680, 408);
            var size = new Vector2(24,20) * MineArt.OfficeDot;
            UiKit.Place(art, Vector2.zero, Vector2.zero, Vector2.zero, pos, size);
            art.SetSiblingIndex(officeDetails.transform.GetSiblingIndex());
            var screen = UiKit.Icon(art, MineArt.MarketTerminal(), size.x, Color.white);
            UiKit.Stretch(screen.rectTransform, 0, 0, 0, 0);
            screen.raycastTarget = false;
            // Replace just the decorative chart when there is cargo. The desk
            // action stays visible and the whole screen remains a single target.
            monitorStock = UiKit.Flat("Monitor stock", art, MineArt.Paint(0x0c2933));
            UiKit.TopLeft(monitorStock.rectTransform, 16,32,160,48);
            monitorStock.raycastTarget = false;
            monitorWeight = FieldText(monitorStock.transform,"",4,0,152,48,Theme.F24,Theme.Positive,TextAnchor.MiddleCenter);
            monitorWeight.name = "Stored kg";
            marketSign = FieldText(art, ColonyText("광물 판매","Sell ore","鉱物売却"),
                19,77,154,34,Theme.F24,Theme.Bone,TextAnchor.MiddleCenter);
            marketSign.name = "Market sign";
            stockLight = UiKit.Icon(art, UiKit.Ic("coin"), 42, Color.white);
            UiKit.TopLeft(stockLight.rectTransform, 150, -10, 42,42);
            stockLight.name = "Stock ready";
            stockLight.raycastTarget = false;
            monitorRevision = -1;
            marketDoor = UiKit.Blank(officeTargets, ButtonKind.Secondary, OpenMarket, false);
            marketDoor.Rt.name = "Open market";
            UiKit.ClearHit(marketDoor);
            UiKit.Place(marketDoor.Rt, Vector2.zero, Vector2.zero, Vector2.zero, pos, size);
            TickMarketMonitor(false);
        }

        private void TickMarketMonitor(bool inspect)
        {
            if (monitorRevision != w.Market.Revision)
            {
                monitorRevision = w.Market.Revision;
                long grams = w.Market.Grams();
                bool ready = grams > 0;
                if (ready != monitorStock.gameObject.activeSelf) monitorStock.gameObject.SetActive(ready);
                if (ready)
                {
                    // Keep the exchange's precision for small loads. If the
                    // desk runs out of space, drop fractions before shrinking.
                    long whole = grams / (1000L * Math.Max(1,Fmt.MassDivisor));
                    string compact = whole < 1000 ? null :
                        (whole < 1000000 ? whole.ToString("N0",CultureInfo.InvariantCulture) : Fmt.Compact(whole))+" kg";
                    BathLine(monitorWeight,MarketKg(grams)+" kg",compact);
                }
                if (ready != stockLight.gameObject.activeSelf) stockLight.gameObject.SetActive(ready);
            }
            marketSign.color = inspect || marketDoor.Fx.Hover ? Theme.Info : stockLight.gameObject.activeSelf ? Theme.Amber : Theme.Bone;
        }

        private bool MarketReady => MarketOpen && StageHubOpen && !host.MenuOpen && !SystemOpen &&
            !ConfirmOpen && !stageBusy && w.StagePhase == StagePhase.Hub;

        private bool OfficeMarketLesson(int step)
        {
            if (!w.ContinuousMining || !StageHubOpen || (StagePageOpen && !MarketOpen) || w.Market.Grams() == 0)
                return false;
            if (step == TutorialController.Sell) return true;
            if (step == TutorialController.Upgrade)
                return !w.Wallet.CanAfford(w.TrainingCost(PlayerTraining.Nodes(PlayerPage.Backpack)[0]));
            return (step == TutorialController.Unlock || step == TutorialController.Hire) &&
                !w.Wallet.CanAfford(w.DrawCost(0,1));
        }

        private void OpenMarket()
        {
            if (!w.ContinuousMining || !StageHubOpen || StagePageOpen || stageBusy || host.MenuOpen ||
                SystemOpen || ConfirmOpen || ColonyMapOpen || officePan.Dragging || hud.Panels.Open != PanelId.None ||
                w.StagePhase != StagePhase.Hub) return;

            UiTooltip.Press();
            var v = market = new MarketView();
            v.Root = OfficeLayer("Market terminal", layer);
            UiKit.OwnCanvas(v.Root, true);
            var shade = UiKit.WindowShade("Market shade", v.Root);
            var panel = UiKit.Rect("Market panel", v.Root);
            UiKit.Center(panel, 0, 0, 1504, 804);
            MineArt.WindowPlate(panel, 80).raycastTarget = true;
            UiKit.TopLeft(UiKit.Icon(panel,MineArt.MarketTerminal(),56,Color.white).rectTransform,28,13,58,58);
            FieldText(panel,ColonyText("광물 거래소","Ore exchange","鉱物取引所"),100,12,404,56,Theme.F32,Theme.Bone);
            v.Countdown = FieldText(panel,"",525,23,236,36,Theme.F18,Theme.Info,TextAnchor.MiddleRight);
            v.Countdown.name = "Market countdown";
            v.Timer = UiKit.MakeBar(panel,Theme.Info);
            MineArt.ShiftGauge(v.Timer);
            UiKit.TopLeft(UiKit.BarRect(v.Timer),784,34,168,14);
            UiKit.TopLeft(UiKit.Icon(panel,UiKit.Ic("coin"),32,Color.white).rectTransform,1124,25,32,32);
            v.Balance = FieldText(panel,"",1164,14,230,52,Theme.F24,Theme.Amber,TextAnchor.MiddleRight);
            v.Balance.name = "Market balance";
            var close = WindowClose(panel,shade,50,()=>StageBack(),"Esc");
            close.Rt.name = "Market close";
            MineArt.ShiftButton(close);
            UiKit.TopLeft(close.Rt,1428,15,50,50);

            BuildMarketList(panel, v);
            BuildMarketSummary(panel, v);
            RefreshMarket();
            MineAudio.Cue("open");
        }

        private void BuildMarketList(RectTransform panel, MarketView v)
        {
            var list = FieldFrame(panel,"Mineral quotes",24,99,1002,681);
            Text Header(string label, int x, int width, TextAnchor align = TextAnchor.MiddleCenter) =>
                FieldText(list,label,x,9,width,43,Theme.F18,Theme.Info,align);

            Header(ColonyText("광물","Ore","鉱物"),22,190,TextAnchor.MiddleLeft);
            Header(ColonyText("재고 (kg)","Stock (kg)","在庫 (kg)"),214,175,TextAnchor.MiddleRight);
            Header(ColonyText("kg당 가격","Per kg","kg単価"),401,116,TextAnchor.MiddleRight);
            Header(ColonyText("시세","Trend","相場"),537,144);
            Header(ColonyText("기준가 대비","vs. base","基準比"),683,124);
            Header(ColonyText("개별 판매","Sell ore","個別売却"),812,172);
            for (int i=0; i<MarketRows; ++i)
            {
                var row = v.Rows[i] = new MarketRow();
                row.Root = UiKit.Rect("Market row "+(i+1),list);
                UiKit.TopLeft(row.Root,0,58+i*91,1002,90);
                var rule = UiKit.Flat("Divider",row.Root,MineArt.Paint(0x4b5165));
                rule.raycastTarget = false;
                UiKit.TopLeft(rule.rectTransform,17,0,968,2);
                row.Icon = UiKit.Icon(row.Root,null,44,Color.white);
                row.Icon.name = "Market mineral";
                UiKit.TopLeft(row.Icon.rectTransform,20,23,44,44);
                row.Ore = FieldText(row.Root,"",73,8,144,74,Theme.F24,Theme.Bone);
                row.Mass = FieldText(row.Root,"",218,8,171,74,Theme.F18,Theme.Bone,TextAnchor.MiddleRight);
                row.Mass.name = "Market kg";
                row.Price = FieldText(row.Root,"",397,8,120,74,Theme.F18,Theme.Info,TextAnchor.MiddleRight);
                row.Price.name = "Market unit price";
                row.Crash = FieldText(row.Root,"",419,49,98,30,Theme.F18,Theme.Danger,TextAnchor.MiddleRight);
                row.Crash.name = "Ceiling drop";
                row.Fall = UiKit.Icon(row.Crash.transform,UiKit.Ic("chevron_down"),18,Theme.Danger);
                row.Crash.gameObject.SetActive(false);
                var plot = UiKit.Rect("Market history",row.Root);
                UiKit.TopLeft(plot,537,14,144,62);
                row.Chart = plot.gameObject.AddComponent<MarketSpark>();
                row.Chart.raycastTarget = false;
                row.Change = FieldText(row.Root,"",690,8,110,74,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
                row.Change.name = "Market change";
                row.Sell = CareButton(row.Root,"Sell ore "+(i+1),"",()=>SellMarketOre(row),810,17,174,56);
                row.Sell.PressHeld = () => RememberPrice(row.Id);
                FitStaffLine(row.Sell.Label);
            }
            v.Receipt = FieldText(list,"",22,611,700,52,Theme.F18,Theme.Positive);
            v.Receipt.name = "Market receipt";
            v.Previous = StaffArrow(list,"Market previous",true,744,615,()=>TurnMarketPage(-1));
            v.Page = FieldText(list,"",798,615,132,50,Theme.F18,Theme.Bone,TextAnchor.MiddleCenter);
            v.Next = StaffArrow(list,"Market next",false,934,615,()=>TurnMarketPage(1));
        }

        private void BuildMarketSummary(RectTransform panel, MarketView v)
        {
            var total = FieldFrame(panel,"Cargo value",1042,99,438,380,true);
            v.Heading = FieldText(total,"",22,20,188,42,Theme.F24,Theme.Mid);
            v.Heading.name = "Market scope";
            v.Stock = FieldText(total,"",214,20,202,42,Theme.F18,Theme.Bone,TextAnchor.MiddleRight);
            v.Stock.name = "Market weight";
            v.Total = FieldText(total,"",14,69,410,84,48,Theme.Amber,TextAnchor.MiddleCenter);
            v.Total.name = "Market total";
            v.Bonus = FieldText(total,"",16,152,406,44,Theme.F18,Theme.Positive,TextAnchor.MiddleCenter);
            v.All = CareButton(total,"Sell all",ColonyText("전체 판매","Sell all","一括売却"),
                ()=>SellMarketOre(null),24,198,390,74);
            v.All.SetKind(ButtonKind.Primary);
            v.All.Label.fontSize = Theme.F32;
            v.All.PressHeld = () => RememberPrice(0);
            v.AtPar = CareButton(total,"Sell at base","",()=>SellMarketOre(null,true),24,284,390,72);
            v.AtPar.Label.fontSize = Theme.F24;
            FitStaffLine(v.AtPar.Label);
            v.AtPar.PressHeld = () => RememberPrice(AtParSale);

            var upgrade = FieldFrame(panel,"Sales contract",1042,497,438,283);
            UiKit.TopLeft(UiKit.Icon(upgrade,UiKit.Ic("sign_sell"),40,Color.white).rectTransform,22,17,40,40);
            FieldText(upgrade,ColonyText("판매 배율","Sale multiplier","売却倍率"),74,15,206,44,Theme.F24,Theme.Bone);
            v.Level = FieldText(upgrade,"",286,15,122,44,Theme.F18,Theme.Mid,TextAnchor.MiddleRight);
            v.Progress = UiKit.MakeBar(upgrade,Theme.Amber);
            MineArt.ShiftGauge(v.Progress);
            UiKit.TopLeft(UiKit.BarRect(v.Progress),26,65,386,16);
            v.Effect = FieldText(upgrade,"",24,88,390,52,Theme.F32,Theme.Positive,TextAnchor.MiddleCenter);
            v.Effect.name = "Market upgrade effect";
            v.Requirement = FieldText(upgrade,"",16,141,406,40,Theme.F18,Theme.Mid,TextAnchor.MiddleCenter);
            v.Requirement.name = "Market requirement";
            v.Upgrade = CareButton(upgrade,"Upgrade sale value","",BuyMarketUpgrade,24,187,390,74);
            FitStaffLine(v.Upgrade.Label);
        }

        private static string MarketKg(long grams)
        {
            decimal kg = grams / (1000m * Math.Max(1, Fmt.MassDivisor));
            if (kg > 0 && kg < .001m) return "<0.001";
            return kg.ToString("#,0.###",CultureInfo.InvariantCulture);
        }

        private void TickMarket()
        {
            if (host.MenuOpen || !StageHubOpen || w.StagePhase != StagePhase.Hub) { CloseMarket(); return; }
            var v = market;
            if (v.Revision != w.Market.Revision || v.Cash != w.Wallet.BalanceCents ||
                v.Multiplier != w.SellMultiplierPermille) RefreshMarket();
            if (v.ClearReceipt > 0 && UiTime.Now >= v.ClearReceipt)
            {
                v.ClearReceipt = 0;
                ShowHeldOre(v, w.Market.Grams());
            }
            TickMarketClock(v);
        }

        private void ShowHeldOre(MarketView v, long stock)
        {
            if (v.ClearReceipt > 0) return;
            if (stock > 0 || w.Player.Backpack.IsEmpty)
            {
                v.Receipt.text = "";
                return;
            }
            var mass = UiFmt.Mass(w.Player.Backpack.MassGrams);
            v.Receipt.color = Theme.Amber;
            v.Receipt.text = ColonyText($"배낭 {mass}  ·  현장에서 귀환 입고", $"Pack {mass}  ·  Use Deposit in the mine",
                $"リュック {mass}  ·  現場で帰還入庫");
        }

        private void TickMarketClock(MarketView v)
        {
            if (w.TimedShifts && !w.OnShift)
            {
                if (v.Seconds == -2) return;
                v.Seconds = -2;
                v.Countdown.text = w.ShiftDay == 1 && !w.ShiftPending ?
                    ColonyText("시작 시세", "Opening prices", "始値") :
                    ColonyText("마감 시세", "Closing prices", "終値");
                UiKit.BarRect(v.Timer).gameObject.SetActive(false);
                return;
            }
            int seconds = (int)Math.Ceiling(w.Market.SecondsLeft);
            if (seconds == v.Seconds) return;
            v.Seconds = seconds;
            v.Countdown.text = ColonyText("시세 갱신  ","Next quote  ","次の更新  ") + seconds + ColonyText("초","s","秒");
            v.Timer.Set((float)(w.Market.SecondsLeft / OreMarket.Interval));
            if (seconds <= OreMarket.Interval - 3)
                foreach (var row in v.Rows)
                    if (row.Crash.gameObject.activeSelf) ShowMarketCrash(row, false);
        }

        private void TurnMarketPage(int direction)
        {
            if (!MarketReady) return;
            market.Index += direction;
            RefreshMarket();
        }

        private void RefreshMarket()
        {
            var v = market;
            var stock = w.Market;
            v.Revision = stock.Revision;
            v.Tick = stock.TickIndex;
            v.Multiplier = w.SellMultiplierPermille;
            v.Cash = w.Wallet.BalanceCents;
            TickMarketClock(v);
            v.Balance.text = UiFmt.Money(v.Cash);
            v.Total.text = UiFmt.Money(w.MarketQuote());
            long grams = stock.Grams();
            ShowHeldOre(v, grams);
            BathLine(v.Stock,MarketKg(grams)+" kg");
            var premium = stock.Premium();
            v.Bonus.text = premium > 0 ? ColonyText("납품 보너스 +","Delivery bonus +","納品ボーナス +") +
                UiFmt.Money(premium)+ColonyText(" 포함"," included"," 込み") : "";
            SetSaleActive(v.All,grams > 0);
            int kinds = stock.KindsAtPar();
            BathLine(v.AtPar.Label,kinds > 0
                ? ColonyText($"기준가 이상 {kinds}종 판매",$"Sell at base or higher ({kinds})",$"基準価格以上 {kinds}種売却") +
                    "   " + UiFmt.Money(w.MarketQuoteAtPar())
                : ColonyText("기준가 이상 판매","Sell at base or higher","基準価格以上を売却"),width:366);
            SetSaleActive(v.AtPar,kinds > 0);
            // Cashing out and spending money must not compete for the same cue.
            v.Upgrade.SetKind(grams > 0 ? ButtonKind.Secondary : ButtonKind.Buy);

            // Put holdings first on open. Never re-sort while a player is pointing
            // at a sale, even if an outpost delivers another material mid-click.
            if (v.Listed.Count == 0)
            {
                for (int pass=0; pass<2; ++pass)
                    foreach (var ore in w.Defs.Materials.ById)
                        if (ore != null && ore.SellCents > 0 && (stock.Count(ore.Id)>0) == (pass==0))
                            v.Listed.Add(ore.Id);
            }
            int types = 0;
            foreach (byte id in v.Listed) if (stock.Count(id) > 0) ++types;
            BathLine(v.Heading, types > 0
                ? ColonyText($"전체 가치 ({types}종)",$"Total ({types} ores)",$"総額 ({types}種)")
                : ColonyText("전체 가치","Total value","総額"));
            int pages = Math.Max(1,(v.Listed.Count+MarketRows-1)/MarketRows);
            v.Index = Mathf.Clamp(v.Index,0,pages-1);
            v.Page.text = (v.Index+1)+" / "+pages;
            v.Previous.SetInteractable(v.Index>0);
            v.Next.SetInteractable(v.Index+1<pages);
            for (int i=0; i<MarketRows; ++i)
            {
                int index = v.Index*MarketRows+i;
                var row = v.Rows[i];
                bool visible = index < v.Listed.Count;
                if (row.Root.gameObject.activeSelf != visible) row.Root.gameObject.SetActive(visible);
                if (visible) ShowMarketRow(row,v.Listed[index]);
            }
            RefreshMarketUpgrade(v);
        }

        private void ShowMarketRow(MarketRow row, byte id)
        {
            var stock = w.Market;
            bool fresh = row.Id != id;
            if (fresh)
            {
                row.Id = id;
                var ore = w.Defs.Materials.Get(id);
                BathLine(row.Ore, PriorityOreName(ore));
                row.Icon.sprite = host.Catalog.Sprite(ore.IconPath) ?? MineArt.HaulChip(ore);
            }
            long grams = stock.Grams(id);
            var premium = stock.Premium(id);
            bool newQuote = fresh || row.Tick != market.Tick || row.Multiplier != market.Multiplier;
            if (!newQuote && row.Grams == grams && row.Premium == premium) return;
            row.Premium = premium;
            row.Grams = grams;
            if (newQuote)
            {
                row.Tick = market.Tick;
                row.Multiplier = market.Multiplier;
                row.Price.text = UiFmt.Money(w.MarketUnitPrice(id));
                row.Chart.Show(stock,id);
                int rate = stock.Rate(id), previous = stock.Rate(id,1);
                row.Change.text = ((rate - OreMarket.Par) / 100m).ToString("+0.##;-0.##;0",CultureInfo.InvariantCulture)+"%";
                row.Change.color = rate > OreMarket.Par ? Theme.Positive : rate < OreMarket.Par ? Theme.Danger : Theme.Mid;
                // A break can still be above par. Attach its short-lived, signed
                // change to the unit price, never to the vs-base column.
                bool crash = previous == OreMarket.Ceiling && rate < previous * .8f && stock.SecondsLeft > OreMarket.Interval - 3;
                if (crash)
                {
                    row.Crash.text = ((rate-previous)*100m/previous).ToString("0.##",CultureInfo.InvariantCulture)+"%";
                    UiKit.TopLeft(row.Fall.rectTransform,77-Mathf.Ceil(row.Crash.preferredWidth),6,18,18);
                }
                ShowMarketCrash(row,crash);
            }
            bool held = grams > 0;
            BathLine(row.Mass,held ? MarketKg(grams) : "–");
            row.Ore.color = held ? Theme.Bone : Theme.Low;
            row.Icon.color = held ? Color.white : new Color(1,1,1,.56f);
            string sell = ColonyText("판매","Sell","売却");
            row.Sell.SetText(held ? sell+"  "+UiFmt.Money(w.MarketQuote(id)) : sell);
            SetSaleActive(row.Sell,held);
        }

        private static void ShowMarketCrash(MarketRow row, bool visible)
        {
            if (row.Crash.gameObject.activeSelf == visible) return;
            row.Crash.gameObject.SetActive(visible);
            UiKit.TopLeft(row.Price.rectTransform,397,8,120,visible ? 44 : 74);
        }

        private void RefreshMarketUpgrade(MarketView v)
        {
            var d = w.Defs.GetUpgrade(SaleUpgrade);
            int level = w.Upgrades.Level(SaleUpgrade), cap = w.Upgrades.ShownMaxLevel(d);
            bool max = w.Upgrades.IsMaxed(d);
            v.Level.text = level+" / "+cap;
            v.Progress.Set(max ? 1f : level/(float)Math.Max(1,cap));
            v.Effect.text = SkillValue(d,level)+(max ? "" : "  →  "+SkillValue(d,level+1));
            string requirement = "";
            if (!max && w.Upgrades.FirstUnmet(d,out string need,out int count))
                requirement = loc.T(w.Defs.GetUpgrade(need).nameKey)+" "+count+ColonyText(" 필요"," required"," 必要");
            else if (!max && w.Upgrades.DepthLocked(d))
                requirement = Fmt.Depth(w.Upgrades.RequiredDepthMeters(d))+ColonyText(" 도달"," required"," 到達");
            v.Requirement.text = requirement;
            v.Upgrade.SetText(max ? ColonyText("최고 단계","Max level","最大レベル") :
                ColonyText("강화   ","Upgrade   ","強化   ")+UiFmt.Money(w.Upgrades.NextCost(d)));
            v.Upgrade.SetInteractable(w.Upgrades.CanBuy(d));
        }

        private void SetSaleActive(UiKit.UiButton button, bool active)
        {
            // A disabled button did not receive a quote at pointer-down.
            // Unlocking it under a held pointer must not authorize a sale.
            if (active && !button.Interactable && button.Fx.Down) market.PressId = int.MaxValue;
            button.SetInteractable(active);
        }

        private void RememberPrice(int id)
        {
            market.PressId = id;
            market.PressTick = market.Tick;
            market.PressMultiplier = market.Multiplier;
        }

        private void SellMarketOre(MarketRow row, bool atPar = false)
        {
            if (!MarketReady) return;
            var v = market;
            byte id = row == null ? (byte)0 : row.Id;
            int selection = atPar ? AtParSale : id;
            bool stale = v.Tick != w.Market.TickIndex || v.Multiplier != w.SellMultiplierPermille ||
                v.PressId >= 0 && (selection != v.PressId || v.PressTick != v.Tick || v.PressMultiplier != v.Multiplier);
            v.PressId = -1;
            long grams = atPar ? w.Market.GramsAtPar() : w.Market.Grams(id);
            var arrears = w.Wallet.ArrearsCents;
            var paid = stale ? BigInteger.Zero : atPar ? w.SellStockAtPar() : w.SellStock(id);
            if (paid > 0)
            {
                v.Receipt.color = Theme.Positive;
                var offset = arrears - w.Wallet.ArrearsCents;
                v.Receipt.text = offset > 0
                    ? UiFmt.Money(paid)+"  −  "+ColonyText("미납 유지비 ","Upkeep owed ","未払維持費 ")+
                      UiFmt.Money(offset)+"  →  +"+UiFmt.Money(paid-offset)
                    : (row == null ? "" : row.Ore.text+"  ")+MarketKg(grams)+" kg   →   +"+UiFmt.Money(paid);
                MineAudio.Cue("sale");
                SaveStaff();
            }
            else
            {
                v.Receipt.color = Theme.Amber;
                v.Receipt.text = stale ? ColonyText("시세 변경 · 새 가격을 확인하세요","Price changed · check the new quote","相場更新 · 新価格を確認") :
                    ColonyText("재고 없음","Out of stock","在庫なし");
                MineAudio.Cue("reject");
            }
            v.ClearReceipt = UiTime.Now + 2.5f;
            RefreshMarket();
        }

        private void BuyMarketUpgrade()
        {
            if (!MarketReady || !w.Upgrades.TryBuy(SaleUpgrade)) return;
            w.NoteIntervention(InterventionKind.Upgrade);
            MineAudio.Cue("upgrade");
            SaveStaff();
            RefreshMarket();
        }

        private void CloseMarket()
        {
            if (!MarketOpen) return;
            var root = market.Root;
            market = null;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
