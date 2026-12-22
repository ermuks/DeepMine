using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class SoloStartTests
    {
        // Identical terrain across saves. Normal new games randomize the mine's
        // persisted discovery seed without changing the terrain.
        private static GameWorld Mine(ulong saveSeed)
        {
            var w = new GameWorld(TestWorlds.Load(), 611, continuousMining: true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame(saveSeed);
            w.EnableTimedShifts();
            return w;
        }

        private static GameWorld Reload(GameWorld w)
        {
            string json = JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave()));
            var restored = Mine(1);
            SaveSystem.Apply(restored, JsonUtility.FromJson<SaveData>(json));
            return restored;
        }

        [Test]
        public void SoloMineStaysEmptyThroughTheBellAndReloadUntilThePlayerHires()
        {
            var w = Mine(611);
            Assert.AreEqual(0, w.Crew.Count);
            Assert.Zero(w.Wallet.BalanceCents.Sign);
            Assert.Zero(w.Recruitment.HiredCount);
            Assert.Zero(w.DrawHires);
            Assert.IsFalse(w.StartDispatch());
            Assert.IsFalse(w.TryDraw(0, 1, w.DrawCost(0, 1), out _));
            Assert.IsFalse(w.OnShift);
            w = Reload(w);
            Assert.Zero(w.Crew.Count);
            Assert.Zero(w.Wallet.BalanceCents.Sign);
            w.StartStage();
            Assert.IsTrue(w.OnShift);
            Assert.IsFalse(w.DispatchOnly);
            var bag = w.Player.Backpack;
            Assert.AreEqual(5000L * w.Stage.valueDivisor, bag.CapacityGrams);
            long mass = w.Defs.Materials.Get(1).MassGrams;
            bag.Add(1, bag.CapacityGrams / mass + 1, mass);
            long carried = bag.MassGrams;
            TestWorlds.Run(w, 12);
            Assert.Zero(w.Wallet.ArrearsCents.Sign);
            Assert.IsFalse(w.Crew.TryPlayerHandoff());
            Assert.IsFalse(w.Crew.TryPlayerCartPickup());
            Assert.AreEqual(carried, bag.MassGrams);
            w.AdvanceShiftClock(60);
            Assert.IsTrue(w.ShiftPending);
            Assert.Zero(w.ShiftLedger.workers.Length);
            Assert.Zero(w.ShiftLedger.depositedGrams);
            w = Reload(w);
            Assert.IsTrue(w.ShiftPending);
            Assert.Zero(w.Crew.Count);
            Assert.AreEqual(carried, w.Player.Backpack.MassGrams);
            w.DismissShiftReport();
            w.StartStage();
            Assert.AreEqual(120, w.ShiftLength);
            w.Player.IssueSell(w, null);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.Player.Backpack.IsEmpty, 20));
            Assert.AreEqual(carried, w.Market.Grams());
            Assert.AreEqual(carried, w.ShiftLedger.depositedGrams);
            Assert.Zero(w.Market.Trades);
            Assert.Zero(w.Wallet.BalanceCents.Sign);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 3));
            var due = w.MarketQuote();
            Assert.Positive(due.Sign);
            Assert.AreEqual(due, w.SellStock());
            Assert.AreEqual(due, w.Wallet.BalanceCents);
            Assert.Zero(w.SellStock().Sign);
        }

        [Test]
        public void SavedMineReplaysTheSameDrawAndKeepsTheHiredName()
        {
            var names = new HashSet<string>();
            foreach (ulong seed in new ulong[] { 611, 1318, 2165, 34265, 974316 })
            {
                var w = Mine(seed);
                long price = w.DrawCost(0, 10);
                w.Wallet.Earn(price);
                var retry = Reload(w);
                Assert.IsTrue(w.TryDraw(0, 10, price, out var first));
                Assert.IsTrue(retry.TryDraw(0, 10, price, out var second));
                Assert.Positive(w.Crew.Count);
                Assert.AreEqual(w.DrawHires, w.Crew.Count);
                Assert.Zero(w.Wallet.BalanceCents.Sign);
                names.Add(w.Crew.Workers[0].NameKo);
                var saved = Reload(w);
                var teamNames = new HashSet<string>();
                Assert.AreEqual(w.Crew.Count, saved.Crew.Count);
                for (int i = 0; i < first.Length; ++i)
                {
                    Assert.AreEqual(first[i].Item, second[i].Item);
                    Assert.AreEqual(first[i].Stars, second[i].Stars);
                    if (!first[i].IsWorker) continue;
                    var a = first[i].Worker;
                    Assert.IsNotEmpty(a.NameKo);
                    Assert.IsTrue(teamNames.Add(a.NameKo));
                    Assert.AreEqual(a.NameKo, second[i].Worker.NameKo);
                    Assert.AreEqual(a.NameKo, saved.Crew.Get(a.Id).NameKo);
                    Assert.AreEqual(a.NameEn, saved.Crew.Get(a.Id).NameEn);
                    var baseline = w.Recruitment.Generate(a.Resume.serial, DrawCatalog.Talent(0), 0, 1);
                    Assert.AreEqual(baseline.mineRate, a.Resume.mineRate);
                    Assert.AreEqual(baseline.moveKmh, a.Resume.moveKmh);
                    Assert.AreEqual(baseline.maxStamina, a.Resume.maxStamina);
                }
            }
            Assert.Greater(names.Count, 1, "The first hire must not be fixed by terrain and serial.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PickDiscoveryPacksEveryCutOnceWithoutAnAutomaticDeposit(bool sliced)
        {
            var w = Mine(611);
            w.StartStage();
            var p = w.Player;
            var bag = p.Backpack;
            var soil = w.Defs.Materials.IdOf("Soil");
            bag.Add(soil, 17, w.Defs.Materials.Get(soil).MassGrams);
            long grams = bag.MassGrams;
            var starting = (long[])bag.Counts.Clone();
            var shape = MiningShape.Make(MiningShapeType.Blob, 16, 2, 556, -17, 0, -1);
            w.PlanExploreStrike(p, shape);
            Assert.AreEqual(FindKind.Seam, w.ExploreAimFind(shape).Kind);
            var hit = new StrikeResult(w.Defs.Materials.Count);
            if (sliced)
            {
                var job = w.Mining.BeginJob(shape, p.Gate, bag, hit, true, true);
                int steps = 0;
                while (!w.Mining.StepJob(job, 16))
                {
                    Assert.Less(++steps, 200);
                    CollectionAssert.AreEqual(starting, bag.Counts);
                }
                Assert.Positive(steps);
            }
            else w.Mining.Strike(shape, p.Gate, bag, hit, true, true);
            w.OnStrikeCompleted(p, shape, hit);
            Assert.IsTrue(hit.PackedFind);
            Assert.IsFalse(hit.InstantPaid);
            Assert.Positive(hit.MassAdded);
            w.OnStrikeCompleted(p, shape, hit);
            Assert.AreEqual(grams + hit.MassAdded, bag.MassGrams);
            for (int i = 1; i < starting.Length; ++i)
                Assert.AreEqual(starting[i] + hit.ByMaterial[i], bag.Counts[i]);
            Assert.Zero(w.Wallet.LifetimeEarnedCents.Sign);
            Assert.Zero(w.Market.Grams());
            Assert.Zero(w.ShiftLedger.depositedGrams);
        }
    }
}
