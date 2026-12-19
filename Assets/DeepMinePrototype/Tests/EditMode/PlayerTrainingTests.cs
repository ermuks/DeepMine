using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class PlayerTrainingTests
    {
        private static GameWorld Office()
        {
            var w = TestWorlds.NewWithoutCaves(817);
            w.RestoreStage(1, false, 540, 0, 0);
            w.Wallet.Earn(2_000_000_000_000_000L);
            return w;
        }

        private static GameWorld Reload(GameWorld w)
        {
            var fresh = TestWorlds.NewWithoutCaves(817);
            var json = JsonUtility.ToJson(SaveSystem.Capture(w, null));
            SaveSystem.Apply(fresh, JsonUtility.FromJson<SaveData>(json));
            return fresh;
        }

        private static void Return(GameWorld w)
        {
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,8));
        }

        [Test]
        public void ContinuousTrainingSpeedsRealCutsAndRetainsPaidLevelsOnLoad()
        {
            var w = new GameWorld(TestWorlds.Load(), 817, continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            w.Wallet.Earn(100_000_000);
            const long x = 1050;
            byte layer = w.Defs.Materials.IdOf("Peridotite");
            Assert.IsTrue(w.Terrain.ReplaceCell(x, -1, layer));
            var p = w.Player;
            float Seconds() => w.HardRock.PlanSwing(p, 1f, x, -1);
            float untrained = Seconds();
            Assert.Greater(untrained, 1f);
            Assert.IsTrue(w.BuyTraining(PlayerTraining.Nodes(PlayerPage.Backpack)[0]));
            float powered = Seconds();
            Assert.Less(powered, untrained);
            var pick = PlayerTraining.Nodes(PlayerPage.Pickaxe);
            Assert.IsTrue(w.BuyTraining(pick[0]));
            Assert.IsTrue(w.BuyTraining(pick[1]));
            float trained = Seconds();
            Assert.Less(trained, powered);
            Assert.Zero(w.PickCost(p));
            var coins = w.Wallet.BalanceCents;
            var save = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w, null)));
            var copy = new GameWorld(TestWorlds.Load(), 817, continuousMining:true);
            copy.Terrain.UseBackgroundThreads = false;
            copy.NewGame();
            SaveSystem.Apply(copy, save);
            Assert.AreEqual(coins, copy.Wallet.BalanceCents);
            Assert.AreEqual(1, copy.TrainingLevel(PlayerSkill.Stamina));
            Assert.AreEqual(1, copy.TrainingLevel(PlayerSkill.Efficiency));
            Assert.AreEqual(trained, copy.HardRock.PlanSwing(copy.Player, 1f, x, -1), .0001f);
        }

        [Test]
        public void ContinuousHaulBonusRequiresCargoAndNoRoad()
        {
            var w = new GameWorld(TestWorlds.Load(), 1318, continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            w.Wallet.Earn(100_000_000);
            var boots = PlayerTraining.Nodes(PlayerPage.Boots);
            Assert.IsTrue(w.BuyTraining(boots[0]));
            Assert.IsTrue(w.BuyTraining(boots[2]));
            Assert.AreEqual(PlayerSkill.Carry, boots[2].Skill);
            w.StartStage();
            var p = w.Player;
            Assert.AreEqual(1f, w.ColonyTravelFactor(p));
            byte stone = w.Defs.Materials.IdOf("Stone");
            p.Backpack.Add(stone, 1, w.Defs.Materials.Get(stone).MassGrams);
            Assert.Greater(w.ColonyTravelFactor(p), 1f);
            p.Backpack.Clear();
            Assert.AreEqual(1f, w.ColonyTravelFactor(p));
        }

        [Test]
        public void ContinuousPickAndWorkerPowerReduceRockDelayWhileOfficeStaysOpen()
        {
            var w = new GameWorld(TestWorlds.Load(), 611, continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            w.Wallet.Earn(100_000_000);
            var save = SaveSystem.Capture(w, null);
            save.workshop.iron = save.workshop.copper = save.workshop.crystal = 200;
            SaveSystem.Apply(w, save);
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            var worker = w.Crew.Workers[0];
            Assert.IsTrue(w.Terrain.ReplaceCell(1050, -1, w.Defs.Materials.IdOf("Peridotite")));
            float Seconds() => w.HardRock.PlanSwing(worker, 1f, 1050, -1);
            float initial = Seconds();
            Assert.Greater(initial, 0f);
            Assert.LessOrEqual(initial, 4f);
            long price = w.StaffPrice(worker, StaffStat.Stamina);
            Assert.IsTrue(w.TrainStaff(worker, StaffStat.Stamina, price));
            float trained = Seconds();
            Assert.Less(trained, initial);
            if (worker.EquippedGear == StaffGear.Pick)
                Assert.IsTrue(w.EquipGear(worker, StaffGear.None));
            float bare = Seconds();
            bool available = w.GearLevel(worker, StaffGear.Pick) > 0;
            Assert.IsTrue(available ? w.EquipGear(worker, StaffGear.Pick) : w.MakeGear(worker, StaffGear.Pick));
            Assert.Less(Seconds(), bare);
            Assert.Zero(w.PickCost(worker));
        }

        [Test]
        public void FreshOfficeUsesFixedQuotesAndAllowsConsecutivePurchases()
        {
            var w=TestWorlds.NewWithoutCaves(817);
            Return(w);
            var pick=PlayerTraining.Nodes(PlayerPage.Pickaxe);
            var pack=PlayerTraining.Nodes(PlayerPage.Backpack);
            var first=w.TrainingCost(pick[0]);
            var stamina=w.TrainingCost(pack[0]);
            // Observed first-shift budgets include the initial $20. Either
            // opener is in reach. Buying both requires more than $131.
            Assert.LessOrEqual(System.Math.Max(first,stamina),9700);
            Assert.Greater(first+stamina,13100);
            w.Wallet.Set(first,0,0);
            Assert.IsFalse(w.BuyTraining(pick[2]));
            Assert.IsTrue(w.BuyTraining(pick[0]));
            Assert.IsFalse(w.BuyTraining(pack[0]));
            Assert.IsTrue(w.Wallet.BalanceCents.IsZero);
            var speed=w.TrainingCost(pick[2]);
            w.Wallet.Earn(50000000);
            Assert.AreEqual(stamina,w.TrainingCost(pack[0]));
            Assert.AreEqual(speed,w.TrainingCost(pick[2]));
            var cash=w.Wallet.BalanceCents;
            Assert.IsTrue(w.BuyTraining(pick[2]));
            Assert.IsTrue(w.BuyTraining(pack[0]));
            Assert.AreEqual(cash-speed-stamina,w.Wallet.BalanceCents);
            Assert.IsFalse(w.BuyTraining(pick[2]));
            Assert.IsTrue(w.Upgrades.TryBuy("crew.recruit"));
            var worker=w.Crew.Workers[0];
            var fee=w.StaffPrice(worker,StaffStat.Mining);
            Assert.IsFalse(w.TrainStaff(worker,StaffStat.Mining,fee+1));
            Assert.IsTrue(w.TrainStaff(worker,StaffStat.Mining,fee));
            var sum=w.StaffBatchPrice(worker,StaffStat.Walk,out int n);
            Assert.Greater(n,1);
            Assert.IsTrue(w.TrainStaffBatch(worker,StaffStat.Walk,n,sum));
            var restored=Reload(w);
            Assert.AreEqual(w.Wallet.BalanceCents,restored.Wallet.BalanceCents);
            Assert.AreEqual(n,restored.StaffLevel(restored.Crew.Workers[0],StaffStat.Walk));
            Assert.IsTrue(restored.TrainingOwned(pick[2]));
            Assert.IsTrue(restored.BuyTraining(pick[1]));
        }

        [Test]
        public void ObsoleteTripLimitsNeverLockAnExistingSave()
        {
            var w=TestWorlds.NewWithoutCaves(817);
            Return(w);
            w.Wallet.Earn(5000000);
            var json=JsonUtility.ToJson(SaveSystem.Capture(w,null)).Insert(1,
                "\"trainingProgress\":{\"learning\":true,\"returns\":1,\"hits\":0,\"used\":1},");
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(json));
            Assert.IsTrue(w.BuyTraining(PlayerTraining.Nodes(PlayerPage.Boots)[0]));
            Assert.IsTrue(w.BuyTraining(PlayerTraining.Nodes(PlayerPage.Backpack)[0]));
            StringAssert.DoesNotContain("trainingProgress",JsonUtility.ToJson(SaveSystem.Capture(w,null)));
        }

        [TestCase(PlayerPage.Pickaxe)]
        [TestCase(PlayerPage.Boots)]
        [TestCase(PlayerPage.Backpack)]
        public void BothParentsAreMandatoryAndEitherCanBeBoughtFirst(PlayerPage page)
        {
            var nodes = PlayerTraining.Nodes(page);
            foreach (int first in new[] { 1, 2 })
            {
                var w = Office();
                Assert.IsTrue(w.BuyTraining(nodes[0]));
                Assert.IsTrue(w.TrainingOpen(nodes[1]) && w.TrainingOpen(nodes[2]));
                Assert.IsTrue(w.BuyTraining(nodes[first]));
                var balance = w.Wallet.BalanceCents;
                Assert.AreSame(nodes[3 - first], w.TrainingMissing(nodes[3]));
                Assert.IsFalse(w.BuyTraining(nodes[3]));
                Assert.IsFalse(w.BuyTraining(nodes[first]));
                Assert.AreEqual(balance, w.Wallet.BalanceCents);
                Assert.IsTrue(w.BuyTraining(nodes[3 - first]));
                Assert.IsTrue(w.BuyTraining(nodes[3]));
            }
        }

        [Test]
        public void EachOfNinetyNodesChargesOnceChangesARealStatAndSurvivesTheRoundTrip()
        {
            var w = Office();
            var counts = new int[9];
            foreach (PlayerPage page in Enum.GetValues(typeof(PlayerPage)))
            {
                var nodes = PlayerTraining.Nodes(page);
                Assert.AreEqual(30, nodes.Length);
                foreach (var n in nodes)
                {
                    string label = n.Skill + " " + n.Level;
                    Assert.AreEqual(++counts[(int)n.Skill], n.Level, label);
                    Assert.AreEqual(page, n.Page);
                    Assert.AreSame(n, nodes[n.Index]);
                    Assert.IsTrue(w.TrainingOpen(n), label);
                    Assert.IsFalse(w.TrainingOwned(n), label);
                    var price = w.TrainingCost(n);
                    Assert.Greater(price, 0, label);
                    var cash = w.Wallet.BalanceCents;
                    var stat = Stat(w, n.Skill);
                    var before = w.TrainingEffect(n);
                    Assert.IsTrue(w.BuyTraining(n), label);
                    Assert.AreEqual(cash - price, w.Wallet.BalanceCents, label);
                    Assert.AreNotEqual(stat, Stat(w, n.Skill), label);
                    Assert.IsTrue(w.TrainingOwned(n), label);
                    Assert.IsFalse(w.BuyTraining(n), label);
                    Assert.AreEqual(0, w.TrainingCost(n), label);
                    Assert.AreEqual(n.Level, w.TrainingLevel(n.Skill), label);
                    Assert.AreEqual(before, w.TrainingEffect(n), label);
                }
            }
            CollectionAssert.AreEqual(new[] { 10, 10, 10, 10, 10, 10, 10, 10, 10 }, counts);
            var saved = Reload(w);
            foreach (PlayerSkill skill in Enum.GetValues(typeof(PlayerSkill)))
            {
                Assert.AreEqual(10, saved.TrainingLevel(skill), skill.ToString());
                Assert.AreEqual(Stat(w, skill), Stat(saved, skill), skill.ToString());
            }
            saved.StartStage();
            Assert.AreEqual(saved.Player.MaxStamina, saved.Player.Stamina);
            Assert.AreEqual(60f, saved.AutoMiningTimeLeft);
            Assert.AreEqual(4f, saved.DynamiteIntervalSeconds);
            Assert.AreEqual(1.10f, saved.DynamiteRadiusMeters);
        }

        [Test]
        public void EveryAttachmentRankCutsMoreRockAndDetectsFartherWithoutGrantingTheRelic()
        {
            int lastCells = 0, lastRange = 0, lastSignal = 0, lastWidth = 0;
            for (int rank = 0; rank <= PlayerTraining.MaxRank; ++rank)
            {
                var w = Office();
                foreach (var node in PlayerTraining.Nodes(PlayerPage.Pickaxe))
                {
                    if (w.WedgeRank >= rank) break;
                    Assert.IsTrue(w.BuyTraining(node));
                }
                foreach (var node in PlayerTraining.Nodes(PlayerPage.Backpack))
                {
                    if (w.LanternRank >= rank) break;
                    Assert.IsTrue(w.BuyTraining(node));
                }
                w.StartStage();
                Assert.AreEqual(rank,w.WedgeRank);
                Assert.AreEqual(rank,w.LanternRank);
                Assert.AreEqual(240 * (100 + w.LanternScanPercent) / 100, w.FindRange);
                Assert.AreEqual(w.LanternSignalMeters,w.SurveyRadius);
                foreach (var r in w.Relics) r.BuriedY = w.StageFloorCellY - 1;
                var relic=w.Relics[0];
                relic.BuriedY=-50;
                relic.BuriedX=DMath.CellOfMeters(w.Player.Motor.X)+w.SurveyRadius*100+50;
                Assert.IsFalse(w.RelicBearing(out _,out _));
                if (rank > 0)
                {
                    relic.BuriedX -= 100;
                    Assert.IsTrue(w.RelicBearing(out int side,out _,out _,out int far));
                    Assert.AreEqual(1,side);
                    if (rank > 1) Assert.AreEqual(w.SurveyRadius-5,far);
                    Assert.IsFalse(relic.Revealed || relic.Owned);
                    Assert.Greater(w.FindRange,lastRange);
                    Assert.Greater(w.SurveyRadius,lastSignal);
                    Assert.Greater(w.WedgeDiameterCm,lastWidth);
                }
                // Hold the primary footprint fixed to isolate the two extra
                // cuts. Same generated seam, material and aim at every rank.
                w.Mining.SweepThinCells=0;
                var pick=MiningShape.Make(MiningShapeType.Blob,16,2,556,-17,0,-1);
                var p=w.Player;
                w.PlanExploreStrike(p,pick);
                Assert.AreEqual(FindKind.Seam,w.ExploreAimFind(pick).Kind);
                var balance=w.Wallet.BalanceCents;
                var hit=w.Mining.Strike(pick,p.Gate,p.Backpack,
                    new StrikeResult(w.Defs.Materials.Count),committed:true,directPickaxe:true);
                w.OnStrikeCompleted(p,pick,hit);
                TestContext.WriteLine($"Attachments L{rank}: wedge={w.WedgeDiameterCm} cm, cells={hit.Removed}, scan={w.FindRange} cm, relic={w.SurveyRadius} m");
                Assert.Greater(hit.Removed,lastCells,"Active side cuts at rank "+rank);
                Assert.AreEqual(hit.Removed,w.Mining.TotalCellsMined);
                Assert.IsTrue(hit.InstantPaid);
                Assert.AreEqual(balance + hit.InstantCents,w.Wallet.BalanceCents);
                Assert.IsTrue(p.Backpack.IsEmpty);
                lastCells=hit.Removed;
                lastRange=w.FindRange;
                lastSignal=w.SurveyRadius;
                lastWidth=w.WedgeDiameterCm;
            }
        }

        private static double Stat(GameWorld w, PlayerSkill skill)
        {
            switch (skill)
            {
                case PlayerSkill.Range: return w.Player.RangeLevel;
                case PlayerSkill.Efficiency: return w.Player.StaminaPerStrike;
                case PlayerSkill.MiningSpeed: return w.Player.MineRate;
                case PlayerSkill.MoveSpeed: return w.Player.WalkSpeed;
                case PlayerSkill.ClimbSpeed: return w.Player.ClimbSpeed;
                case PlayerSkill.Carry: return w.Upgrades.Value("player.carry");
                case PlayerSkill.Capacity: return w.Player.Backpack.CapacityGrams;
                case PlayerSkill.Stamina: return w.Player.MaxStamina;
                case PlayerSkill.Dynamite:
                    return w.AutoDynamiteUnlocked ? w.DynamiteRadiusMeters / w.DynamiteIntervalSeconds : 0;
                default: throw new ArgumentOutOfRangeException(nameof(skill));
            }
        }

        [Test]
        public void RunningAndBrokePurchasesCannotMutateThePlayer()
        {
            var w = Office();
            var node = PlayerTraining.Nodes(PlayerPage.Pickaxe)[0];
            w.StartStage();
            Assert.IsFalse(w.BuyTraining(node));
            w.RestoreStage(1, false, 540, 0, 0);
            w.Wallet.TrySpend((long)w.Wallet.BalanceCents);
            Assert.IsFalse(w.BuyTraining(node));
            Assert.IsFalse(w.TrainingOwned(node));
            Assert.IsTrue(w.Wallet.BalanceCents.IsZero);
        }

        [Test]
        public void SparseOldLevelsRetainTheirStatsAndOnlyTheUnpaidStepsAreCharged()
        {
            var w = Office();
            w.Upgrades.SetLevel("player.range", 2); // first notebook ranks end at 1 and 3
            w.Upgrades.SetLevel("player.mineRate", 4);
            w.Upgrades.SetLevel("player.dynamite", 1);
            w.Upgrades.SetLevel("player.dynamiteRadius", 7);
            w.ApplyAllStats();
            var restored = Reload(w);
            Assert.AreEqual(2, restored.Player.RangeLevel);
            Assert.AreEqual(4, restored.TrainingLevel(PlayerSkill.MiningSpeed));
            var pick = PlayerTraining.Nodes(PlayerPage.Pickaxe);
            Assert.IsTrue(restored.TrainingOwned(pick[0]));
            Assert.IsFalse(restored.TrainingOpen(pick[3]));
            Assert.IsTrue(restored.BuyTraining(pick[1]));
            Assert.IsTrue(restored.TrainingOpen(pick[3]));
            Assert.AreEqual(restored.Defs.GetUpgrade("player.range").costs[2], restored.TrainingCost(pick[3]));
            Assert.IsTrue(restored.BuyTraining(pick[3]));
            Assert.AreEqual(3, restored.Player.RangeLevel);
            Assert.AreEqual(4, restored.TrainingLevel(PlayerSkill.MiningSpeed));
            Assert.AreEqual(2, restored.TrainingLevel(PlayerSkill.Dynamite));
            foreach (var n in PlayerTraining.Nodes(PlayerPage.Backpack))
            {
                if (restored.TrainingOwned(n)) continue;
                Assert.IsTrue(restored.BuyTraining(n));
                Assert.AreEqual(7, restored.Upgrades.Level("player.dynamiteRadius"));
            }
            Assert.AreEqual(10, restored.TrainingLevel(PlayerSkill.Dynamite));
        }

        [Test]
        public void RushAtNineHundredMetersDoesNotSellALastRangeNodeWithZeroGain()
        {
            var w = Office();
            w.RestoreStage(14, false, 540, -90000, 0);
            w.ApplyAllStats();
            foreach (var n in PlayerTraining.Nodes(PlayerPage.Pickaxe))
            {
                int range = w.Player.RangeLevel;
                Assert.IsTrue(w.BuyTraining(n));
                if (n.Skill == PlayerSkill.Range) Assert.Greater(w.Player.RangeLevel, range);
            }
            Assert.Less(w.Player.RangeLevel, w.Stage.digSizes.Length);
        }
    }
}
