#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;

namespace DeepMine.Tests
{
    // The continuation is run by the console with the very same game sources.
    // Check the complete ledger against the shipped data, and replay the opening
    // natively in Unity to catch differences in loading, fixed steps or starting stats.
    [StageRules]
    public class CampaignProbe
    {
        static string[] ReadRows(string dir)
        {
            // The opening can be checked while the console is still recording later shifts.
            using var stream = new FileStream(Path.Combine(dir, "shifts.csv"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().TrimEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }

        [Test, Timeout(240000)]
        public void Compare() => CheckCampaign(true);

        // A previous build can still have a valid money trail. Replay and
        // compare timings only in the full Compare test with matching sources.
        [Test]
        public void CompareLedger() => CheckCampaign(false);

        static void CheckCampaign(bool replay)
        {
            var w = TestWorlds.New(20261127);
            Assert.AreEqual(14, w.FinalStageNumber);
            var dir = Environment.GetEnvironmentVariable("DEEP_MINE_TEAM_RESULT");
            Assert.IsTrue(File.Exists(Path.Combine(dir, "result.json")));
            var rows = ReadRows(dir);
            var header = rows[0].Split(',');
            bool autoPickup = Array.IndexOf(header, "preHeartCents") >= 0;
            Assert.AreEqual(autoPickup, Array.IndexOf(header, "fieldSales") >= 0);
            if (!autoPickup) TestContext.WriteLine("Legacy ledger with office pickup and manual bag returns.");
            int expected = 1, lastSpeed = 1, lastCrew = 0, owned = 0, free = 0;
            long hatches = 0, lastHatchStage = 0;
            bool hadHeart = false;
            double last300 = 0;
            long balance = w.Defs.Balance.startingMoneyCents, team = 0, automatic = 0, veins = 0;
            double time = 0;
            long leftPicks=0, rightPicks=0, leftVeins=0, rightVeins=0, veinCells=0;
            long picks = 0, tiles = 0, roads = 0, stations = 0, finds = 0, hauls = 0, relays = 0;
            for (int i = 1; i < rows.Length; i++)
            {
                var row = rows[i].Split(',');
                long Amount(string col) => long.Parse(row[Array.IndexOf(header, col)], CultureInfo.InvariantCulture);
                double Number(string col) => double.Parse(row[Array.IndexOf(header, col)], CultureInfo.InvariantCulture);
                Assert.AreEqual(expected, Amount("stage"));
                Assert.AreEqual(w.StageDepthOf(expected), Number("goal"));
                Assert.AreEqual(lastSpeed, Amount("speed"));
                long born = Amount("hatches") - hatches;
                Assert.IsTrue(born == 0 || (born == 1 && expected != lastHatchStage && lastCrew > 0));
                if (born > 0) lastHatchStage = expected;
                hatches += born;
                Assert.AreEqual(lastCrew + born, Amount("crew"));
                int starter = Amount("crew") == 0 && Amount("nextCrew") > 0 ? 1 : 0;
                Assert.AreEqual(Amount("crew") + Amount("hires") + starter, Amount("nextCrew"));
                Assert.AreEqual(Number("simSec")/lastSpeed, Number("playSec"), 1e-6);
                long veinCash = Amount("veinCents"), payouts = Amount("veinPayouts");
                Assert.GreaterOrEqual(veinCash, 0);
                Assert.That(payouts, Is.InRange(0L, Amount("picks")));
                Assert.GreaterOrEqual(Amount("paidVeinCells"), payouts);
                if (payouts == 0)
                {
                    Assert.Zero(veinCash);
                    Assert.Zero(Amount("paidVeinCells"));
                }
                veins += veinCash;
                long salesThisShift = Amount("playerCents") + veinCash + Amount("autoCents") + Amount("crewCents");
                long bonus = Amount("heartCents");
                bool hasHeart = Amount("heartOwned") == 1;
                Assert.IsFalse(hadHeart && !hasHeart);
                // Legacy runs collected in the office. On new runs only the
                // receipts preceding discovery qualify for the retroactive credit.
                long eligible = autoPickup ? Amount("preHeartCents") : salesThisShift;
                if (autoPickup)
                {
                    Assert.That(eligible, Is.InRange(0L, salesThisShift));
                    if (hadHeart) Assert.Zero(eligible);
                    if (!hasHeart) Assert.AreEqual(salesThisShift, eligible);
                    Assert.That(Amount("fieldSales"), Is.InRange(0L, Amount("sales")));
                }
                Assert.AreEqual(hasHeart && !hadHeart ? eligible : 0, bonus);
                if (hasHeart && !hadHeart) Assert.Greater(Amount("relics"), (long)owned);
                hadHeart = hasHeart;
                balance += salesThisShift + bonus
                    - Amount("feeCents") - Amount("shopCents") - Amount("upkeepCents");
                Assert.AreEqual(balance, Amount("balanceCents"), "wallet at shift " + i);
                Assert.GreaterOrEqual(balance, 0);
                automatic += Amount("autoCents");
                team += Amount("crewCents");
                time += Number("playSec");
                Assert.That(Amount("leftPicks"), Is.InRange(0L, Amount("leftAims")));
                Assert.That(Amount("rightPicks"), Is.InRange(0L, Amount("rightAims")));
                Assert.LessOrEqual(Amount("leftPicks") + Amount("rightPicks"), Amount("picks"));
                leftPicks += Amount("leftPicks"); rightPicks += Amount("rightPicks");
                Assert.GreaterOrEqual(Amount("leftVeins"), leftVeins);
                Assert.GreaterOrEqual(Amount("rightVeins"), rightVeins);
                Assert.GreaterOrEqual(Amount("veinCells"), veinCells);
                leftVeins = Amount("leftVeins"); rightVeins = Amount("rightVeins"); veinCells = Amount("veinCells");
                Assert.Less(Number("startDepth"), Number("goal"), "No repeat trips for an open post");
                picks += Amount("picks");
                Assert.GreaterOrEqual(Amount("tiles"), tiles);
                Assert.GreaterOrEqual(Amount("roads"), roads);
                Assert.GreaterOrEqual(Amount("stations"), stations);
                Assert.GreaterOrEqual(Amount("finds"), finds);
                Assert.AreEqual(hauls + Amount("sales") + Amount("crewSales"), Amount("hauls"));
                Assert.GreaterOrEqual(Amount("relays"), relays);
                tiles = Amount("tiles"); roads = Amount("roads"); stations = Amount("stations");
                finds = Amount("finds"); hauls = Amount("hauls"); relays = Amount("relays");
                if (w.StageDepthOf(expected - 1) >= GameWorld.BreakthroughDepth) last300 += Number("playSec");
                Assert.That(Amount("relics"), Is.InRange((long)owned, (long)RelicCatalog.Count));
                owned = (int)Amount("relics");
                lastSpeed = (int)Amount("nextSpeed");
                lastCrew = (int)Amount("nextCrew");
                if (Amount("entered") > 0)
                {
                    Assert.AreEqual(expected+1, Amount("entered"));
                    Assert.AreEqual(w.StageUnlockCost(expected+1), Amount("feeCents"));
                    Assert.AreEqual(Number("goal"), Number("depth"));
                    Assert.Zero(Amount("feeCents"));
                    free++;
                    expected++;
                }
                else Assert.Zero(Amount("feeCents"));
            }
            Assert.AreEqual(w.FinalStageNumber, expected);
            var final = rows[rows.Length-1].Split(',');
            Assert.AreEqual("installed", final[Array.IndexOf(header, "reason")]);
            Assert.AreEqual(1000, double.Parse(final[Array.IndexOf(header, "depth")], CultureInfo.InvariantCulture));
            Assert.Greater(automatic,0);
            Assert.Greater(veins,0);
            Assert.Greater(team,0);
            Assert.AreEqual(w.FinalStageNumber - 1, free);
            Assert.Greater(owned, 0);
            Assert.Less(last300, 240, "Final 300 m should take under four minutes at the reference pace");
            Assert.Greater(picks,0);
            Assert.Greater(finds,0);
            Assert.Greater(tiles,roads);
            Assert.Greater(roads,0);
            Assert.Greater(stations,1);
            Assert.Greater(hauls,0);
            Assert.Greater(relays,0);
            Assert.Greater(time,last300);
            TestContext.WriteLine($"Exploratory player strikes L/R {leftPicks}/{rightPicks}, discoveries {leftVeins}/{rightVeins}, cells {veinCells}.");
            TestContext.WriteLine($"1 km in {time:F1}s, {picks} strikes, {finds} finds, {hauls} hauls, {relays} relays.");
            if (replay) Replay(w, rows);
        }

        [Test, Timeout(240000)]
        public void ReplayOpening()
        {
            var dir = Environment.GetEnvironmentVariable("DEEP_MINE_TEAM_RESULT");
            Replay(TestWorlds.New(20261127), ReadRows(dir));
        }

        // End-to-end test in two independent editor sessions. The boundary is a
        // normal save at the post, after purchases, with no pilot or path caches.
        [Serializable]
        public sealed class Checkpoint
        {
            public SaveData state;
            public int shifts, workers, relics, speed;
            public long wallet;
            public double mine;
            public int leftVeins, rightVeins, veinCells;
        }

        [Test, Timeout(240000)]
        public void ReplayToBreakthrough()
        {
            var dir = Environment.GetEnvironmentVariable("DEEP_MINE_TEAM_RESULT");
            Replay(TestWorlds.New(20261127), ReadRows(dir), true);
        }

        [Test, Timeout(240000)]
        public void ReplayOil()
        {
            var dir = Environment.GetEnvironmentVariable("DEEP_MINE_TEAM_RESULT");
            string source=Environment.GetEnvironmentVariable("DEEP_MINE_POST_SAVE");
            Assert.IsTrue(File.Exists(source),"Use the 700 m checkpoint exported by ReplayToBreakthrough");
            var post=UnityEngine.JsonUtility.FromJson<Checkpoint>(File.ReadAllText(source));
            var w=TestWorlds.New(20261127);
            SaveSystem.Apply(w,post.state);
            Assert.AreEqual(11,w.StageNumber);
            Assert.AreEqual(GameWorld.BreakthroughDepth,w.StageDeepMeters,.01);
            Assert.IsTrue(w.StageCleared && w.NextStageUnlocked && !w.GoalReached);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.AreEqual(post.workers,w.Crew.Count);
            Assert.AreEqual(post.speed,w.UnlockedSpeed);
            Assert.AreEqual(post.relics,w.RelicCount);
            Assert.AreEqual(post.wallet,(long)w.Wallet.BalanceCents);
            Assert.AreEqual(post.leftVeins, w.LeftVeinFinds);
            Assert.AreEqual(post.rightVeins, w.RightVeinFinds);
            Assert.AreEqual(post.veinCells, w.SideVeinCells);
            w.StartStage();
            Assert.AreEqual(12,w.StageNumber);
            Replay(w,ReadRows(dir),true,post);
        }

        // Opt-in capture at a settled hub: no extra orders, saves or target queries in normal play.
        static void Observe(GameWorld w, string dir, int frame)
        {
            var p = w.Player;
            var c = p.Current;
            string file=Path.Combine(dir,"face.txt");
            using var output = new StreamWriter(file,true);
            output.WriteLine(FormattableString.Invariant(
                $"{frame} deep={w.StageDeepCellX},{w.StageDeepCellY} pos={p.Motor.X:F2},{p.Motor.Y:F2} state={c?.Type}/{c?.Phase} dst={c?.WorldX:F2},{c?.WorldY:F2} strike={p.LifetimeStrikes} fail={p.LastFailKey}@{p.LastFailTime:F1} now={w.Clock.SimTime:F1} route={c?.Query?.Status}/{c?.Query?.FailReason}/{c?.Query?.Expanded}"));
            if (frame % 300==0)
                foreach (var a in w.Crew.Workers)
                    output.WriteLine(FormattableString.Invariant(
                        $"  {a.Id} {a.Motor.X:F2},{a.Motor.Y:F2} {a.State} job={a.JobCellX},{a.JobCellY} strikes={a.LifetimeStrikes} path={a.Query?.Status}/{a.Query?.FailReason}/{a.Query?.Expanded}"));
        }

        [Test]
        public void ResumeFrontier()
        {
            var source=Environment.GetEnvironmentVariable("DEEP_MINE_DEPTH_SAVE");
            if(string.IsNullOrEmpty(source)) Assert.Ignore("No saved shift supplied.");
            var w=TestWorlds.New(20261127);
            SaveSystem.Apply(w,UnityEngine.JsonUtility.FromJson<SaveData>(File.ReadAllText(source)));
            Assert.AreEqual(5,w.StageNumber);
            Assert.AreEqual(85.17,w.StageDeepMeters,.001);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.GreaterOrEqual(w.LanternSignalMeters,25,"The old lantern benefit must survive migration");
            var folder=Path.GetDirectoryName(Environment.GetEnvironmentVariable("DEEP_MINE_TEAM_PROGRESS"));
            w.Paths.StepBudget = PathScheduler.GameStepBudget;
            w.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
            var shop=new ShopPilot(w);
            var speed=w.UnlockedSpeed;
            Assert.AreEqual(3,speed);
            for(int trip=1;trip<=5;trip++)
            {
                w.StartStage();
                var pilot=new DigPilot(w,0,true);
                int last=0, sold=0, sales=0, clear=-1;
                long mined=w.Terrain.TotalCellsRemoved;
                var balance=w.Wallet.BalanceCents;
                var upkeep=w.Wallet.SpentBy[(int)SpendKind.Upkeep];
                System.Numerics.BigInteger gross=0;
                void Sold(Agent a,SaleReceipt r,Facility f) {if(r.CellsSold>0){sales++;gross+=r.TotalCents;}}
                void Paid(double x,double y,SaleReceipt r) => gross+=r.TotalCents;
                void Bonus(System.Numerics.BigInteger credit)
                {
                    Assert.AreEqual(gross, credit);
                    gross+=credit;
                }
                w.RelicBonusPaid+=Bonus;
                w.Sold+=Sold;
                w.AutoMiningPaid+=Paid;
                w.VeinPaid+=Paid;
                var start=w.StageDeepMeters;
                int t=0;
                while(w.StagePhase==StagePhase.Running)
                {
                    if(t%120==0) Observe(w,folder,t);
                    if(t==5400 && trip==1 && Environment.GetEnvironmentVariable("DEEP_MINE_DEPTH_CONTROL")=="1")
                    {
                        TestContext.WriteLine($"Control at 90 seconds: {w.StageDeepMeters:F2} m, {sales} sales.");
                        Assert.AreEqual(85.17,w.StageDeepMeters,.001);
                        Assert.Positive(sales);
                        return;
                    }
                    if(t%(8*speed)==0) pilot.Step();
                    w.Tick(1f/60);
                    if(++t>83000) Assert.Fail("Unfinished return");
                    if(t%12!=0 || w.StagePhase!=StagePhase.Running || w.ReturningToPost)continue;
                    if(mined!=w.Terrain.TotalCellsRemoved || sold!=sales) {last=t; sold=sales; mined=w.Terrain.TotalCellsRemoved;}
                    if(w.StageCleared)
                    {
                        if(clear<0)clear=t;
                        if((t-clear>=180 && !pilot.PursuingRelic && !w.Player.IsSwinging)||t-clear>5400)w.RequestStageEnd();
                    }
                    if((last>0 && t-last>720 && w.Player.PendingCount==0)||t-last>3600||t>=72000)w.RequestStageEnd();
                }
                w.RelicBonusPaid-=Bonus;
                w.Sold-=Sold;
                w.AutoMiningPaid-=Paid;
                w.VeinPaid-=Paid;
                TestContext.WriteLine($"trip={trip} from={start} to={w.StageDeepMeters} wedge={w.WedgeRank} lamp={w.LanternRank} speed={speed} sales={sales} paid={gross} seconds={t/(60.0*speed):F2}");
                Assert.AreEqual(balance+gross-(w.Wallet.SpentBy[(int)SpendKind.Upkeep]-upkeep),w.Wallet.BalanceCents);
                if(w.StageCleared)break;
                shop.BuySpeed(); shop.Shop(); speed=w.UnlockedSpeed;
            }
            Assert.AreEqual(100,w.StageDeepMeters,.01);
            Assert.IsTrue(w.NextStageUnlocked);
        }

        static bool Combined(int blasts, long automatic, long player, long vein, long crew, int speed) =>
            blasts > 0 && automatic > 0 && (player > 0 || vein > 0) && crew > 0 && speed > 1;

        [Test]
        public void CombinedShiftMayHaveNoPlayerUnloading()
        {
            Assert.IsTrue(Combined(1, 120, 0, 80, 40, 2));
            Assert.IsFalse(Combined(1, 120, 0, 0, 40, 2));
            Assert.IsFalse(Combined(0, 0, 0, 80, 40, 2));
        }

        static void Replay(GameWorld w, string[] rows, bool full=false, Checkpoint post=null)
        {
            // Keep the 50 m checkpoint and compare through 100 m as well.
            // The first automatic tool may now follow the introductory trips. Once
            // workers join, a different return trip can change the next purchase.
            w.Paths.StepBudget = PathScheduler.GameStepBudget;
            w.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
            var shop = new ShopPilot(w);
            int blasts = 0, sales = 0, exact = 0;
            long playerReceipts = 0, crewReceipts = 0, instantReceipts = 0;
            long heartCredit = 0;
            int fieldSales = 0;
            long veinReceipts = 0, paidCells = 0, payouts = 0;
            w.RelicBonusPaid += bonus =>
            {
                Assert.Zero(heartCredit);
                heartCredit = (long)bonus;
                Assert.AreEqual(playerReceipts + crewReceipts + instantReceipts + veinReceipts, heartCredit);
            };
            w.VeinPaid += (x, y, receipt) =>
            {
                veinReceipts += (long)receipt.TotalCents;
                paidCells += receipt.CellsSold;
                payouts++;
            };
            w.AutoMiningPaid += (x, y, receipt) => instantReceipts += (long)receipt.TotalCents;
            w.Sold += (agent, receipt, facility) =>
            {
                if (receipt.CellsSold == 0) return;
                if (agent.IsPlayer)
                {
                    if (facility == null) fieldSales++;
                    playerReceipts += (long)receipt.TotalCents;
                }
                else crewReceipts += (long)receipt.TotalCents;
                sales++;
            };
            var header = rows[0].Split(',');
            w.DynamiteBlast += (x, y, radius) => blasts++;
            double reference = 0, seconds = 0, reference50 = 0;
            bool checked50 = false, combinedBy50 = false;
            bool combined = false, identical = true;
            int lastStage=full?(post==null?11:w.FinalStageNumber):5;
            var capture=Environment.GetEnvironmentVariable("DEEP_MINE_RECORD_FRONTIER");
            bool snapshotRun=full && !string.IsNullOrEmpty(capture);
            string progress=Environment.GetEnvironmentVariable("DEEP_MINE_TEAM_PROGRESS");
            void Report(int shift,int frame,string action)
            {
                if (string.IsNullOrEmpty(progress)) return;
                File.AppendAllText(progress,FormattableString.Invariant(
                    $"{DateTime.UtcNow:HH:mm:ss} goal={lastStage} stage={w.StageNumber} shift={shift} frame={frame} depth={w.StageDeepMeters:F2} {action}\n"));
            }
            // Opt-in, separate from the fixed-policy benchmark. A miner seeing the same
            // depth for two game minutes can go back, then try a different exposed side.
            bool trySide = full && Environment.GetEnvironmentVariable("DEEP_MINE_TRY_SIDE") == "1";
            int flatShifts=0;
            int losses=0, completed=0;
            double afterRush=0;
            if(post!=null)
            {
                identical=false;
                seconds=post.mine;
                completed=11;
            }
            for (int i = 1; i < rows.Length; i++)
            {
                var row = rows[i].Split(',');
                int stage = int.Parse(row[Array.IndexOf(header, "stage")]);
                if (stage > lastStage) break;
                reference += double.Parse(row[Array.IndexOf(header, "playSec")], CultureInfo.InvariantCulture);
                if (stage<=4)
                {
                    reference50=reference;
                    long Read(string key) => long.Parse(row[Array.IndexOf(header,key)],CultureInfo.InvariantCulture);
                    combinedBy50 |= Combined((int)Read("blasts"),Read("autoCents"),Read("playerCents"),
                        Read("veinCents"),Read("crewCents"),(int)Read("speed"));
                }
            }
            for (int i = (post?.shifts??0)+1; i <= 90 && w.StageNumber <= lastStage; i++)
            {
                double departureDepth=w.StageDeepMeters;
                int detour = trySide && flatShifts>0 ? 1+(flatShifts-1)%2 : 0;
                // Reuse the pilot's ordinary left/right recovery orders. Do not award
                // progress, fake a collapse, or move a miner outside a regular order.
                if (detour!=0) w.SetCrewOrder(CrewOrder.Down);
                var pilot = detour==0 ? new DigPilot(w,full?losses:0)
                    : new DigPilot(w,detour,false);
                w.Struck += pilot.ObserveStrike;
                if(trySide) Report(i,0,$"start speed={w.UnlockedSpeed} detour={detour} wedge={w.WedgeRank} lamp={w.LanternRank}");
                var fee = w.FinalStage ? 0L : w.StageUnlockCost(w.StageNumber + 1);
                int speed = w.UnlockedSpeed;
                blasts = sales = fieldSales = 0;
                heartCredit = 0;
                playerReceipts = crewReceipts = instantReceipts = 0;
                veinReceipts = paidCells = payouts = 0;
                long opening = (long)w.Wallet.BalanceCents;
                long paid = (long)w.Wallet.SpentBy[(int)SpendKind.Upkeep];
                int t = 0, clearAt = -1, lastActivity = 0, soldCount = 0;
                long mined = w.Terrain.TotalCellsRemoved;
                while (w.StagePhase == StagePhase.Running)
                {
                    if (t % 1800 == 0 && !string.IsNullOrEmpty(progress))
                        Report(i,t,FormattableString.Invariant($"{(w.ReturningToPost?"return":"mining")} x={w.Player.Motor.X:F1} y={w.Player.Motor.Y:F1} stamina={w.Player.Stamina:F1} orders={w.Player.PendingCount} loads={w.LoadedBags} sales={sales}"));
                    if(snapshotRun && i==15 && (t<1200 ? t%24==0 : t%120==0))
                        Observe(w,Path.GetDirectoryName(capture),t);
                    if(snapshotRun && i==15 && t==5400)
                    {
                        TestContext.WriteLine($"Baseline observation at 90s: {w.StageDeepMeters:F2} m, sales={sales}.");
                        Assert.IsTrue(File.Exists(capture));
                        Assert.AreEqual(85.17,w.StageDeepMeters,.001);
                        return;
                    }
                    if (t % (8 * speed) == 0) pilot.Step();
                    w.Tick(1f/60f);
                    ++t;
                    if (t > 83000) Assert.Fail($"Stage {w.StageNumber} stalled with {w.LoadedBags} loads");
                    if (t % 12 != 0 || w.StagePhase != StagePhase.Running || w.ReturningToPost) continue;
                    if (mined != w.Terrain.TotalCellsRemoved || sales != soldCount)
                    {
                        lastActivity = t;
                        mined = w.Terrain.TotalCellsRemoved;
                        soldCount = sales;
                    }
                    if (w.StageCleared && w.Wallet.CanAfford(fee))
                    {
                        if (clearAt < 0) clearAt = t;
                        if ((t - clearAt >= 180 && !pilot.PursuingRelic && !w.Player.IsSwinging)
                            || t - clearAt > 5400) w.RequestStageEnd();
                    }
                    if (trySide && !w.StageCleared && t >= (detour==0 ? 7200 : 14400)
                        && w.StageDeepMeters-departureDepth<.05) w.RequestStageEnd();
                    if ((lastActivity > 0 && t - lastActivity > 720 && w.Player.PendingCount == 0)
                        || t - lastActivity > 3600 || t >= 72000) w.RequestStageEnd();
                }
                w.Struck -= pilot.ObserveStrike;
                flatShifts=!w.StageCleared && w.StageDeepMeters-departureDepth<.05 ? flatShifts+1 : 0;
                Report(i,t,$"shop end={w.LastStageEnd} dry={flatShifts} sales={sales}");
                if (trySide && flatShifts>=5) Assert.Fail($"No gain after alternate routes in stage {w.StageNumber}");
                if(w.LastStageEnd==StageEnd.Collapsed)losses++;
                if(w.StageNumber>11)afterRush+=t/(60.0*speed);
                seconds += t / (60.0 * speed);
                long net = (long)w.Wallet.BalanceCents - opening;
                long upkeep = (long)w.Wallet.SpentBy[(int)SpendKind.Upkeep] - paid;
                Assert.AreEqual(playerReceipts + veinReceipts + crewReceipts + instantReceipts + heartCredit - upkeep, net, "Unity receipts in shift " + i);
                combined |= Combined(blasts, instantReceipts, playerReceipts, veinReceipts, crewReceipts, speed);
                if(w.StageCleared)
                {
                    Assert.AreEqual(++completed,w.StageNumber);
                    Assert.AreEqual(0L,(long)fee);
                    losses=0;
                    TestContext.WriteLine($"Cleared stage {completed} in {i} shifts, mine {seconds:F2}s, veins {w.LeftVeinFinds}/{w.RightVeinFinds}, cells {w.SideVeinCells}, {w.Crew.Count} workers.");
                }
                if(full && w.FinalStage && w.StageCleared)
                {
                    w.SelectWell(w.FirstOilLitres(1)>w.FirstOilLitres(0)?1:0);
                    Assert.IsTrue(w.OilFieldReached && !w.GoalReached);
                    Assert.IsTrue(w.InstallOilPipe());
                    break;
                }
                shop.BuySpeed();
                if (w.StageCleared) Assert.IsTrue(w.NextStageUnlocked);
                shop.Shop();
                Report(i,t,$"lateral={pilot.LeftPicks}/{pilot.RightPicks} veins={w.LeftVeinFinds}/{w.RightVeinFinds} cells={w.SideVeinCells}");
                if (identical && i < rows.Length)
                {
                    var row = rows[i].Split(',');
                    string Field(string key) => row[Array.IndexOf(header,key)];
                    identical = t == (int)Math.Round(double.Parse(Field("simSec"), CultureInfo.InvariantCulture)*60)
                        && long.Parse(Field("balanceCents")) == w.Wallet.BalanceCents
                        && long.Parse(Field("heartCents")) == heartCredit
                        && (Array.IndexOf(header,"fieldSales") < 0 || int.Parse(Field("fieldSales")) == fieldSales)
                        && long.Parse(Field("veinCents")) == veinReceipts && long.Parse(Field("veinPayouts")) == payouts
                        && long.Parse(Field("paidVeinCells")) == paidCells
                        && int.Parse(Field("relics")) == w.RelicCount && int.Parse(Field("blasts")) == blasts
                        && int.Parse(Field("leftAims")) == pilot.LeftAims && int.Parse(Field("rightAims")) == pilot.RightAims
                        && int.Parse(Field("leftPicks")) == pilot.LeftPicks && int.Parse(Field("rightPicks")) == pilot.RightPicks
                        && int.Parse(Field("leftVeins")) == w.LeftVeinFinds && int.Parse(Field("rightVeins")) == w.RightVeinFinds
                        && int.Parse(Field("veinCells")) == w.SideVeinCells
                        && int.Parse(Field("nextCrew")) == w.Crew.Count && int.Parse(Field("nextSpeed")) == w.UnlockedSpeed;
                    if (identical) ++exact;
                    else TestContext.WriteLine($"First difference at shift {i} ({t} ticks, net {net}).");
                    if (w.StageNumber <= 2) Assert.IsTrue(identical, "opening through 10 m");
                }
                if(snapshotRun && i==14)
                {
                    Assert.AreEqual(85.17,w.StageDeepMeters,.001);
                    Assert.IsFalse(trySide);
                    using var snap=new StreamWriter(new FileStream(capture,FileMode.CreateNew,FileAccess.Write));
                    snap.Write(UnityEngine.JsonUtility.ToJson(SaveSystem.Capture(w,new SettingsSave())));
                }
                if(full && post==null && completed==11)
                {
                    Assert.IsTrue(combined && w.NextStageUnlocked);
                    var snapshot=new Checkpoint
                    {
                        state=SaveSystem.Capture(w,new SettingsSave()),
                        shifts=i, workers=w.Crew.Count, speed=w.UnlockedSpeed,
                        relics=w.RelicCount, wallet=(long)w.Wallet.BalanceCents, mine=seconds,
                        leftVeins=w.LeftVeinFinds, rightVeins=w.RightVeinFinds, veinCells=w.SideVeinCells
                    };
                    var file=Environment.GetEnvironmentVariable("DEEP_MINE_POST_SAVE");
                    Assert.IsFalse(string.IsNullOrEmpty(file),"Set an unused path for the 700 m checkpoint");
                    using(var stream=File.Open(file,FileMode.CreateNew,FileAccess.Write))
                    using(var writer=new StreamWriter(stream))writer.Write(UnityEngine.JsonUtility.ToJson(snapshot));
                    TestContext.WriteLine($"Saved 700 m at {seconds:F2}s, veins {w.LeftVeinFinds}/{w.RightVeinFinds}, crew {w.Crew.Count}, relics {w.RelicCount}.");
                    return;
                }
                w.StartStage();
                if (!full && !checked50 && w.StageNumber==5)
                {
                    Assert.AreEqual(4,completed);
                    TestContext.WriteLine($"50 m Unity {seconds:F2}s vs console {reference50:F2}s, {exact} identical initial shifts.");
                    Assert.Less(Math.Abs(seconds-reference50),reference50*.15,"50 m cumulative time");
                    if (combinedBy50) Assert.IsTrue(combined,"Combined income at the 50 m checkpoint");
                    foreach (var site in w.Relics)
                        Assert.AreEqual(site.Revealed,site.Owned,"Every discovery must be owned before leaving the mine");
                    checked50=true;
                }
            }
            if(full)
            {
                Assert.AreEqual(14,completed);
                Assert.IsTrue(combined && w.GoalReached && w.OilPipeInstalled);
                Assert.GreaterOrEqual(w.LeftVeinFinds, post.leftVeins);
                Assert.GreaterOrEqual(w.RightVeinFinds, post.rightVeins);
                Assert.GreaterOrEqual(w.SideVeinCells, post.veinCells);
                Assert.Greater(w.RelicCount,0);
                Assert.Greater(afterRush,0);
                Assert.Less(afterRush,240);
                TestContext.WriteLine($"Unity 1000 m installed. Main {seconds:F2}s vs console {reference:F2}s, veins {w.LeftVeinFinds}/{w.RightVeinFinds}, cells {w.SideVeinCells}, last 300 m {afterRush:F2}s, crew {w.Crew.Count}, relics {w.RelicCount}, speed {w.UnlockedSpeed}.");
                return;
            }
            Assert.IsTrue(checked50);
            TestContext.WriteLine($"100 m Unity {seconds:F2}s vs console {reference:F2}s, {exact} identical initial shifts. Crew {w.Crew.Count}, relics {w.RelicCount}.");
            Assert.AreEqual(6, w.StageNumber);
            Assert.IsTrue(combined);
            // No minimum number of finds in the opening. All sites can lie deeper.
            foreach (var site in w.Relics)
                Assert.AreEqual(site.Revealed, site.Owned, "Every discovery must be owned before leaving the mine");
            Assert.Less(Math.Abs(seconds - reference), reference * .15, "100 m cumulative time");
        }
    }
}
#endif
