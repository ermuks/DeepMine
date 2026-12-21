using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class StaffTrainingTests
    {
        private static GameWorld Office()
        {
            var w = TestWorlds.NewWithoutCaves(709);
            // Exercise unrestricted ranks and Shift quotes in an established office.
            w.RestoreStage(1,false,540,0,0);
            w.Wallet.Earn(1_000_000_000_000L);
            return w;
        }

        private static GameWorld Reload(SaveData data)
        {
            var loaded = TestWorlds.NewWithoutCaves(709);
            SaveSystem.Apply(loaded, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)));
            return loaded;
        }

        private static double Actual(GameWorld w, WorkerAgent a, StaffStat stat)
        {
            switch (stat)
            {
                case StaffStat.Stamina: return a.MaxStamina;
                case StaffStat.Mining: return a.MineRate;
                case StaffStat.Walk: return a.WalkSpeed;
                case StaffStat.Climb: return a.ClimbSpeed;
                default: return a.Backpack.CapacityGrams / (1000d * w.Stage.valueDivisor);
            }
        }

        [TestCase(StaffStat.Walk)]
        [TestCase(StaffStat.Climb)]
        public void TeamBootsDoNotMultiplyThePersonalSpeedGain(StaffStat stat)
        {
            var w = Office();
            var a = DebugWorldTools.SpawnWorker(w, 6, 0);
            double baseline = w.StaffValue(a, stat);
            double gain = w.StaffValue(a, stat, true) - baseline;
            Assert.Greater(gain, 0);
            w.Upgrades.SetLevel("crew.moveSpeed", 15);
            w.ApplyAllStats();
            double equipped = Actual(w, a, stat);
            Assert.Greater(equipped, baseline);
            Assert.IsTrue(w.TrainStaff(a, stat, w.StaffPrice(a, stat)));
            Assert.AreEqual(gain, Actual(w, a, stat) - equipped, 1e-5);
        }

        [Test]
        public void EachPurchaseAffectsOnlyTheSelectedEmployeeAndMatchesTheQuotedStat()
        {
            var w = Office();
            var a = DebugWorldTools.SpawnWorker(w, 6, 0);
            var other = DebugWorldTools.SpawnWorker(w, 6, 0);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.Upgrades.SetLevel("crew.backpack", 1);
            w.ApplyAllStats();
            float own = w.Player.MineRate;
            foreach (StaffStat stat in Enum.GetValues(typeof(StaffStat)))
            {
                double baseline = Actual(w, a, stat), untouched = Actual(w, other, stat);
                double quote = w.StaffValue(a, stat, true);
                Assert.Greater(quote, baseline);
                long cost = w.StaffPrice(a, stat);
                var balance = w.Wallet.BalanceCents;
                Assert.IsTrue(w.TrainStaff(a, stat, cost));
                Assert.IsFalse(w.TrainStaff(a, stat, cost), "stale price");
                Assert.AreEqual(balance - cost, w.Wallet.BalanceCents);
                Assert.AreEqual(1, w.StaffLevel(a, stat));
                Assert.AreEqual(0, w.StaffLevel(other, stat));
                w.ApplyAllStats();
                w.ApplyAllStats();
                Assert.AreEqual(quote, Actual(w, a, stat), 1e-5);
                Assert.AreEqual(untouched, Actual(w, other, stat), 1e-5);
                Assert.AreEqual(own, w.Player.MineRate);
            }
            float trained = a.MaxStamina;
            w.StartStage();
            Assert.AreEqual(trained, a.Stamina);
            Assert.IsFalse(w.TrainStaff(a, StaffStat.Stamina, w.StaffPrice(a, StaffStat.Stamina)));
            a.Stamina = 17f;
            w.Relics[RelicCatalog.Lunch].Revealed = true;
            Assert.IsTrue(w.CollectRelic(RelicCatalog.Lunch));
            Assert.AreEqual(trained * 1.25f, a.MaxStamina, .001);
            Assert.AreEqual(17f + a.MaxStamina - trained, a.Stamina, .001);
        }

        [Test]
        public void NameAndRanksAreSavedByWorkerIdAndOldSavesKeepTheirOriginalRoll()
        {
            var w = Office();
            var a = DebugWorldTools.SpawnWorker(w, 6, 0);
            var b = DebugWorldTools.SpawnWorker(w, 6, 0);
            string prior = a.Name(true);
            float roll = a.Resume.mineRate;
            var before = SaveSystem.Capture(w, null);
            Assert.IsTrue(w.RenameStaff(a, "  단팥빵  "));
            Assert.IsFalse(w.RenameStaff(a, "  "));
            Assert.IsFalse(w.RenameStaff(a, "A\nB"));
            Assert.IsFalse(w.RenameStaff(a, "<b>광부</b>"));
            Assert.IsFalse(w.RenameStaff(a, new string('a', GameWorld.StaffNameLimit + 1)));
            Assert.IsTrue(w.TrainStaff(a, StaffStat.Mining, w.StaffPrice(a, StaffStat.Mining)));
            var captured = SaveSystem.Capture(w, null);
            float rate = a.MineRate;
            Assert.IsTrue(w.TrainStaff(a, StaffStat.Mining, w.StaffPrice(a, StaffStat.Mining)));
            var reloaded = Reload(captured);
            var worker = reloaded.Crew.Get(a.Id);
            Assert.AreEqual("단팥빵", worker.Name(true));
            Assert.AreEqual("단팥빵", worker.Name(false));
            Assert.AreEqual(1, reloaded.StaffLevel(worker, StaffStat.Mining));
            Assert.AreEqual(rate, worker.MineRate);
            Assert.AreEqual(roll, worker.Resume.mineRate);
            Assert.AreEqual(b.Name(true), reloaded.Crew.Get(b.Id).Name(true));
            Assert.IsFalse(reloaded.RenameStaff(a, "다른 저장의 인부"));
            var original = Reload(before);
            Assert.AreEqual(prior, original.Crew.Get(a.Id).Name(true));
            Assert.AreEqual(0, original.StaffLevel(original.Crew.Get(a.Id), StaffStat.Mining));
        }

        [Test]
        public void FavoritesFollowWorkerIdsAcrossRenamesRosterChangesAndSaveLoad()
        {
            var office = Office();
            var a = DebugWorldTools.SpawnWorker(office, 6, 0);
            var b = DebugWorldTools.SpawnWorker(office, 6, 0);
            var c = DebugWorldTools.SpawnWorker(office, 6, 0);
            var money = office.Wallet.BalanceCents;
            int purchases = office.Upgrades.Purchases;
            Assert.IsTrue(office.SetStaffFavorite(a, true));
            Assert.IsTrue(office.SetStaffFavorite(b, true));
            Assert.IsFalse(office.SetStaffFavorite(a, true));
            Assert.IsTrue(office.RenameStaff(a, "동명이인"));
            Assert.IsTrue(office.RenameStaff(c, "동명이인"));
            Assert.AreEqual(money, office.Wallet.BalanceCents);
            Assert.AreEqual(purchases, office.Upgrades.Purchases);

            var save = SaveSystem.Capture(office, null);
            save.workers.Reverse();
            var restored = Reload(save);
            Assert.IsTrue(restored.Crew.Get(a.Id).Favorite);
            Assert.IsTrue(restored.Crew.Get(b.Id).Favorite);
            Assert.IsFalse(restored.Crew.Get(c.Id).Favorite);
            Assert.IsFalse(restored.SetStaffFavorite(a, false), "Stale worker from another game");
            Assert.IsTrue(restored.SetStaffFavorite(restored.Crew.Get(b.Id), false));
            restored.StartStage();
            Assert.IsFalse(restored.SetStaffFavorite(restored.Crew.Get(a.Id), false));
            var running = Reload(SaveSystem.Capture(restored, null));
            Assert.IsTrue(running.Crew.Get(a.Id).Favorite);
            Assert.IsFalse(running.Crew.Get(b.Id).Favorite);
            Assert.IsFalse(running.Crew.Get(c.Id).Favorite);
        }

        [Test]
        public void OldWorkersAreUnmarkedAndDepartingWorkersCannotBeAdded()
        {
            Assert.IsFalse(JsonUtility.FromJson<WorkerSave>("{\"id\":1001}").favorite);
            var w = Office();
            var a = DebugWorldTools.SpawnWorker(w, 6, 0);
            Assert.IsFalse(a.Favorite);
            Assert.IsFalse(w.SetStaffFavorite(null, true));
            w.Crew.Dismiss(a);
            Assert.IsFalse(w.SetStaffFavorite(a, true));
            Assert.IsFalse(a.Favorite);
        }

        [Test]
        public void NoOverdraftOrChargePastCap()
        {
            var w = Office();
            var a = DebugWorldTools.SpawnWorker(w, 6, 0);
            long price = w.StaffPrice(a, StaffStat.Mining);
            w.Wallet.BalanceCents = price - 1;
            Assert.IsFalse(w.TrainStaff(a, StaffStat.Mining, price));
            Assert.AreEqual(0, w.StaffLevel(a, StaffStat.Mining));
            w.Wallet.Earn(1_000_000_000_000L);
            for (int i = 0; i < GameWorld.StaffMaxLevel; i++)
            {
                long cost = w.StaffPrice(a, StaffStat.Mining);
                Assert.IsTrue(w.TrainStaff(a, StaffStat.Mining, cost));
            }
            var balance = w.Wallet.BalanceCents;
            Assert.AreEqual(-1, w.StaffPrice(a, StaffStat.Mining));
            Assert.IsFalse(w.TrainStaff(a, StaffStat.Mining, -1));
            Assert.AreEqual(w.StaffValue(a, StaffStat.Mining), w.StaffValue(a, StaffStat.Mining, true));
            Assert.AreEqual(balance, w.Wallet.BalanceCents);
        }

        [Test]
        public void BatchUsesExactlyTheAffordableRanksAndSameRoundedPricesAsSingleClicks()
        {
            var w = Office();
            var single = DebugWorldTools.SpawnWorker(w, 6, 0);
            var bulk = DebugWorldTools.SpawnWorker(w, 6, 0);
            const StaffStat stat = StaffStat.Stamina;
            long sum = 0;
            for (int i = 0; i < 4; i++)
            {
                long price = w.StaffPrice(single, stat);
                sum += price;
                Assert.IsTrue(w.TrainStaff(single, stat, price));
            }
            w.Wallet.BalanceCents = sum;
            Assert.AreEqual(sum, w.StaffBatchPrice(bulk, stat, out int count));
            Assert.AreEqual(4, count);
            double projection = w.StaffValue(bulk, stat, count);
            w.Wallet.BalanceCents--;
            Assert.IsFalse(w.TrainStaffBatch(bulk, stat, count, sum));
            Assert.AreEqual(sum - 1, (long)w.Wallet.BalanceCents);
            w.Wallet.BalanceCents++;
            Assert.IsFalse(w.TrainStaffBatch(bulk, stat, count - 1, sum));
            Assert.IsTrue(w.TrainStaffBatch(bulk, stat, count, sum));
            Assert.IsTrue(w.Wallet.BalanceCents.IsZero);
            Assert.AreEqual(projection, bulk.MaxStamina, 1e-5);
            Assert.AreEqual(4, w.StaffLevel(bulk, stat));
            Assert.AreEqual(0, w.StaffLevel(bulk, StaffStat.Mining));
            Assert.AreEqual(-1, w.StaffBatchPrice(bulk, stat, out int none));
            Assert.Zero(none);
            Assert.IsFalse(w.TrainStaffBatch(bulk, stat, 0, -1));
            w.Wallet.Earn(1_000_000_000_000L);
            long priceToCap = w.StaffBatchPrice(bulk, stat, out int remaining);
            Assert.AreEqual(GameWorld.StaffMaxLevel - 4, remaining);
            Assert.IsTrue(w.TrainStaffBatch(bulk, stat, remaining, priceToCap));
            Assert.AreEqual(GameWorld.StaffMaxLevel, w.StaffLevel(bulk, stat));
            Assert.AreEqual(-1, w.StaffBatchPrice(bulk, stat, out _));
        }

        [Test]
        public void RecruitmentStartsCheaperThenTrainingWinsEvenPerUnitOfMiningRate()
        {
            var w = Office();
            var a = DebugWorldTools.SpawnWorker(w, 6, 0);
            long training = w.StaffPrice(a, StaffStat.Mining);
            Assert.Less(w.HireCostAtLevel(1, 3), training);
            Assert.Greater(w.HireCostAtLevel(1, 4), training);
            // A first mining lesson adds 20% of a base worker's rate, before hauling.
            Assert.Less(w.HireCostAtLevel(1, 5), 5 * training);
            Assert.Greater(w.HireCostAtLevel(1, 6), 5 * training);
            Assert.Greater(w.HireCostAtLevel(1, 4), 2.25 * w.HireCostAtLevel(1, 3));
            Assert.Greater(w.HireCostAtLevel(1, 1000), 0);
        }

        [Test]
        public void BatchQuotesFollowHiringHistoryAndSealDiscount()
        {
            var w = Office();
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.Upgrades.SetLevel("crew.slots", 7);
            w.ApplyAllStats();
            w.Recruitment.HiredCount = 5; // Some miners have already left.
            w.Recruitment.FillStage(5, 0, w.Clock.SimTime);
            long plain = w.CurrentHireCost;
            w.Relics[RelicCatalog.Seal].Revealed = true;
            Assert.IsTrue(w.CollectRelic(RelicCatalog.Seal));
            Assert.AreEqual(plain - plain / 5, w.CurrentHireCost);
            long total = 0;
            int first = w.HiringIndex;
            for (int i = 0; i < 5; i++) total += w.HireCostAtLevel(1, first + i);
            var balance = w.Wallet.BalanceCents;
            for (int i = 0; i < 5; i++)
            {
                var r = w.Recruitment.Pending[0];
                Assert.AreEqual(w.HireCostAtLevel(1, first + i), w.HireCostOf(r));
                Assert.IsNotNull(w.Hire(r, null, w.HireCostOf(r)));
            }
            Assert.AreEqual(balance - total, w.Wallet.BalanceCents);
            Assert.AreEqual(w.CurrentHireCost, Reload(SaveSystem.Capture(w, null)).CurrentHireCost);
        }
    }
}
