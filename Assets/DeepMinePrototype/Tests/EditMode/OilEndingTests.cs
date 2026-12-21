using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class OilEndingTests
    {
        private static GameWorld LastShift()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            Assert.AreEqual(14, w.FinalStageNumber);
            Assert.IsFalse(w.InstallOilPipe());
            w.RestoreStage(14, false, 800, -90000, 0);
            w.StageUnlocked = 14;
            Assert.IsTrue(w.FinalStage);
            Assert.AreEqual(1000, w.StageGoalDepth);
            Assert.IsFalse(w.InstallOilPipe());
            w.StartStage();
            return w;
        }

        private static void MineOneCell(GameWorld w, Agent a, long x, long y)
        {
            w.Terrain.BeginBatch();
            try { w.Terrain.SetCell(x, y, w.Defs.Materials.IdOf("Soil")); }
            finally { w.Terrain.EndBatch(); }
            var shape = MiningShape.Make(MiningShapeType.Square, 1, 1, x, y, 0, -1);
            var hit = w.Mining.Strike(shape, a.Gate, a.Backpack, new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(1, hit.Removed);
            w.OnStrikeCompleted(a, shape, hit);
        }

        private static GameWorld Reload(GameWorld original)
        {
            var json = JsonUtility.ToJson(SaveSystem.Capture(original, null));
            var restored = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(restored, JsonUtility.FromJson<SaveData>(json));
            return restored;
        }

        [TestCase(0, 0, 0, 720, 420)]
        [TestCase(5, 0, 0, 1000, 1120)]
        [TestCase(5, 35, 124, 1245, 1244)]
        [TestCase(5, 35, 125, 1245, 1245)]
        [TestCase(5, 35, 126, 1245, 1246)]
        [TestCase(5, 50, 180, 1350, 1300)]
        [TestCase(8, 92, 250, 1350, 1300)]
        public void LoadedRoutesAndManualChainsCanChangeTheChoiceAtFullSurvey(
            int samples, int routes, int chains, int steady, int pressure)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(14,true,540,-100000,0);
            w.Exploration.OilSamples=samples;
            w.Exploration.Chains=chains;
            w.RestoreColony(new ColonySave {passageCount=routes, passageOpenings=routes+100});
            Assert.Zero(w.OilLegacyYield);
            Assert.AreEqual(steady,w.FirstOilLitres(0));
            Assert.AreEqual(pressure,w.FirstOilLitres(1));
            var before=w.Wallet.BalanceCents;
            Assert.IsTrue(w.SelectWell(0));
            Assert.IsTrue(w.SelectWell(1));
            Assert.AreEqual(before,w.Wallet.BalanceCents);
            Assert.AreEqual(steady,Reload(w).FirstOilLitres(0));
            Assert.AreEqual(pressure,Reload(w).FirstOilLitres(1));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void LanternStyleAndFirstDrawSurviveLaterRouteChangesAndLegacyRecords(int pump)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(14,true,540,-100000,0);
            w.Exploration.OilSamples=5;
            w.Exploration.Chains=150;
            w.RestoreColony(new ColonySave {passageCount=42});
            int selected=w.FirstOilLitres(pump);
            Assert.IsTrue(w.SelectWell(pump) && w.InstallOilPipe());
            w.Exploration.Chains=180;
            w.RestoreColony(new ColonySave {passageCount=50});
            var saved=Reload(w);
            Assert.AreNotEqual(selected,saved.FirstOilLitres(pump));
            Assert.AreEqual(selected,saved.CaptureMineLamp().litres);
            Assert.AreEqual(pump==1,saved.PressureLamp);
            var old=saved.CaptureMineLamp();
            old.pressureLamp=false;
            old.litres=1291;
            saved.RestoreMineLamp(old);
            var legacy=Reload(saved);
            Assert.IsFalse(legacy.PressureLamp);
            Assert.AreEqual(1291,legacy.CaptureMineLamp().litres);
            Assert.AreEqual(pump,legacy.CaptureMineLamp().well);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FindingOilAndInstallingThePipeAreSeparatePermanentMilestones(bool crew)
        {
            var w = LastShift();
            Agent miner = w.Player;
            if (crew)
            {
                var worker = DebugWorldTools.SpawnWorker(w, 5.4, 0);
                w.Crew.StageBegin(worker);
                miner = worker;
            }
            int discoveries = 0, oldGoalPanels = 0;
            w.OilFieldReachedEvent += () => discoveries++;
            w.GoalReachedEvent += () => oldGoalPanels++;
            MineOneCell(w, miner, 800, -99999);
            Assert.IsFalse(w.OilFieldReached);
            MineOneCell(w, miner, 800, -100000);
            MineOneCell(w, miner, 900, -100000);
            Assert.AreEqual(1, discoveries);
            Assert.IsTrue(w.StageCleared);
            Assert.IsTrue(w.OilFieldReached);
            Assert.IsFalse(w.GoalReached);
            Assert.IsFalse(w.InstallOilPipe(), "finish the shift before installing");
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,30f));
            Assert.Zero(w.LoadedBags);
            Assert.IsTrue(w.CanInstallOilPipe);
            Assert.IsFalse(w.CanUnlockNextStage);
            Assert.IsFalse(w.UnlockNextStage());
            var found = Reload(w);
            Assert.IsTrue(found.CanInstallOilPipe);
            Assert.IsFalse(found.GoalReached);
            var balance = w.Wallet.BalanceCents;
            var earned = w.Wallet.LifetimeEarnedCents;
            Assert.IsTrue(w.InstallOilPipe());
            Assert.IsTrue(w.OilPipeInstalled);
            Assert.IsTrue(w.GoalReached);
            Assert.IsFalse(w.InstallOilPipe());
            Assert.AreEqual(0, oldGoalPanels);
            Assert.AreEqual(balance, w.Wallet.BalanceCents);
            Assert.AreEqual(earned, w.Wallet.LifetimeEarnedCents);
            Assert.AreEqual(0, w.OilCellsSold);
            var ended = Reload(w);
            Assert.IsTrue(ended.OilPipeInstalled);
            Assert.IsTrue(ended.GoalReached);
            Assert.IsFalse(ended.CanInstallOilPipe);
            ended.StartStage();
            Assert.AreEqual(14, ended.StageNumber);
            Assert.AreEqual(StagePhase.Running, ended.StagePhase);
            Assert.IsTrue(ended.OilPipeInstalled);
        }

        // Historical shifts settle remaining cargo via SettleShiftBags. Keep
        // the one-cart assertion separate from the live office's warehouse.
        [Test]
        public void LastShiftReturnsTheFinalLoadInExactlyOneCart()
        {
            var w = LastShift();
            Assert.IsFalse(w.ContinuousMining);
            DebugWorldTools.Carve(w, 3, -999.9, 13, -996);
            TestWorlds.PlaceAt(w, w.Player, 8, -999.9);
            w.Tick(1f / 60f);
            Assert.IsFalse(w.PlayerAtStageSalePoint || w.OilFieldReached);
            MineOneCell(w, w.Player, 800, w.StageFloorCellY);
            Assert.IsTrue(w.OilFieldReached && w.StageCleared);
            Assert.IsFalse(w.CanInstallOilPipe);
            Assert.AreEqual(1, w.LoadedBags);
            Assert.IsFalse(w.Player.Backpack.IsEmpty);
            Assert.Zero(w.CartLoads);
            var quote = w.UnsoldCents;
            Assert.IsTrue(quote.Sign > 0);
            Assert.AreEqual(w.Sales.Quote(w.Player.Backpack, w.SellMultiplierPermille), quote);
            // The synthetic strike skips from the last post to the wellhead in one tick.
            // Both sale relics are granted before the legacy cart settles on the next tick.
            Assert.IsFalse(w.HasRelic(RelicCatalog.Scales));
            Assert.IsFalse(w.HasRelic(RelicCatalog.Heart));
            decimal settlementRate = w.SellMultiplierPermille * 1.2m * 1.2m;
            var settlement = w.Sales.Quote(w.Player.Backpack, settlementRate);
            var expectedBalance = w.Wallet.BalanceCents + settlement;
            var expectedIncome = w.Wallet.LifetimeEarnedCents + settlement;
            long sales = w.Sales.SalesCount;
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 30f));
            Assert.AreEqual(StageEnd.Returned, w.LastStageEnd);
            Assert.AreEqual(1, w.CartLoads);
            Assert.IsTrue(w.HasRelic(RelicCatalog.Scales));
            Assert.IsTrue(w.HasRelic(RelicCatalog.Heart));
            Assert.AreEqual(settlementRate, w.SellMultiplierPermille);
            Assert.AreEqual(sales + 1, w.Sales.SalesCount);
            Assert.Zero(w.LoadedBags);
            Assert.AreEqual(expectedBalance, w.Wallet.BalanceCents);
            Assert.AreEqual(expectedIncome, w.Wallet.LifetimeEarnedCents);
            Assert.IsTrue(w.CanInstallOilPipe);
        }

        [Test]
        public void AutomaticMiningCanFindTheWellheadWithoutAPickStrike()
        {
            var w = LastShift();
            // The final 10 cm above the boundary are still solid.
            DebugWorldTools.Carve(w, 4, -999.9, 12, -997);
            TestWorlds.PlaceAt(w, w.Player, 8, -999.9);
            w.Upgrades.SetLevel("player.dynamite", 1);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.DynamiteBlasts > 0, w.DynamiteIntervalSeconds + 3f));
            Assert.AreEqual(0, w.Player.LifetimeStrikes);
            Assert.IsTrue(w.OilFieldReached);
            Assert.AreEqual(100000L, w.MaxMinedDepthCells);
            Assert.AreEqual(1000, w.StageDeepMeters);
            Assert.IsTrue(w.StageCleared);
            Assert.IsFalse(w.GoalReached);
            w.RequestStageEnd();
            w.Tick(1f / 60f);
            Assert.IsTrue(w.CanInstallOilPipe);
        }

        [Test]
        public void PreviousDeeperMineKeepsRecordsAndBalanceButMustInstallThePipe()
        {
            var w = LastShift();
            w.Wallet.Earn(123456789L);
            w.Facilities.Add(FacilityKind.Outpost, 10, -900, 1, 0, 0);
            var deeper = w.Facilities.Add(FacilityKind.Outpost, 12, -1100, 1, 0, 0);
            var old = SaveSystem.Capture(w, null);
            old.stageNumber = old.stageUnlocked = 16;
            old.stagePost = deeper.id;
            old.stageDeepY = -115000;
            old.oilFieldReachedAt = -1;
            old.goalReached = true;
            var fresh = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(fresh, old);
            Assert.AreEqual(w.Wallet.BalanceCents, fresh.Wallet.BalanceCents);
            Assert.AreEqual(14, fresh.StageNumber);
            Assert.AreEqual(14, fresh.StageUnlocked);
            Assert.AreEqual(-900, fresh.StageSalePoint.y);
            Assert.AreEqual(1150, fresh.StageDeepMeters);
            Assert.IsFalse(fresh.GoalReached);
            Assert.IsTrue(fresh.CanInstallOilPipe);
            Assert.IsFalse(fresh.NextStageUnlocked);
            Assert.IsFalse(fresh.UnlockNextStage());
            Assert.IsTrue(fresh.InstallOilPipe());
        }
    }
}
