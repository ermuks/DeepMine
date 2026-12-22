using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class PlayerHaulTests
    {
        private static GameWorld Office()
        {
            var w = new GameWorld(TestWorlds.Load(), 1318, continuousMining: true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            TestWorlds.AddEmployee(w);
            w.EnableTimedShifts();
            return w;
        }

        private static GameWorld Reload(GameWorld source)
        {
            var json = JsonUtility.ToJson(SaveSystem.Capture(source, new SettingsSave()));
            var w = Office();
            SaveSystem.Apply(w, JsonUtility.FromJson<SaveData>(json));
            return w;
        }

        private static GameWorld Field(bool cart = false)
        {
            var w = Office();
            if (cart)
            {
                w.Wallet.Earn(200000000);
                var save = SaveSystem.Capture(w, null);
                save.workshop.iron = save.workshop.copper = save.workshop.crystal = 200;
                SaveSystem.Apply(w, save);
                Assert.IsTrue(w.MakeGear(w.Crew.Workers[0], StaffGear.Cart));
            }
            w.StartStage();
            w.Player.CancelAll(w);
            TestWorlds.PlaceAt(w, w.Player, 10, 0);
            var worker = w.Crew.Workers[0];
            TestWorlds.PlaceAt(w, worker, 11, 0);
            w.Crew.StageBegin(worker);
            Assert.AreEqual(cart, worker.IsCartDriver);
            Assert.IsFalse(w.PlayerAtStageSalePoint);
            return w;
        }

        // Capacities use game storage units. Keep the final strike's overshoot
        // and a second, independently valued material in every full bag.
        private static void Fill(GameWorld w)
        {
            var bag = w.Player.Backpack;
            byte soil = w.Defs.Materials.IdOf("Soil");
            byte ore = w.Defs.Materials.IdOf("GoldOre");
            long grams = w.Defs.Materials.Get(soil).MassGrams;
            bag.Add(soil, bag.CapacityGrams / grams + 1, grams);
            bag.Add(ore, 1, w.Defs.Materials.Get(ore).MassGrams);
            Assert.IsTrue(bag.IsFull);
        }

        [Test]
        public void FullBagStaysUnpaidAcrossIdleOfficeSaveAndReentry()
        {
            var w = Field();
            w.Crew.StopWork(w.Crew.Workers[0]);
            Fill(w);
            var contents = (long[])w.Player.Backpack.Counts.Clone();
            var cash = w.Wallet.BalanceCents;
            int sales = 0;
            w.Sold += (actor, receipt, post) => sales++;
            Assert.Zero(w.SellBackpack(w.Player, null).CellsSold);
            Assert.Zero(w.SellBackpack(w.Player, w.StageSalePoint).CellsSold);
            TestWorlds.Run(w, 2);
            Assert.IsFalse(w.PlayerAtStageSalePoint);
            Assert.Zero(w.Player.PendingCount);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 2));
            Assert.Zero(sales);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            CollectionAssert.AreEqual(contents, w.Player.Backpack.Counts);
            var restored = Reload(w);
            Assert.IsTrue(restored.Player.StageHidden);
            Assert.IsFalse(restored.Crew.TryPlayerHandoff());
            restored.StartStage();
            Assert.IsFalse(restored.PlayerAtStageSalePoint);
            Assert.AreEqual(cash, restored.Wallet.BalanceCents);
            CollectionAssert.AreEqual(contents, restored.Player.Backpack.Counts);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReturnDepositsOnceAtActualPostAndOnlyOfficeSalePays(bool explicitDestination)
        {
            var w = Field();
            w.Crew.StopWork(w.Crew.Workers[0]);
            Fill(w);
            var p = w.Player;
            var cash = w.Wallet.BalanceCents;
            var expected = w.Sales.Quote(p.Backpack, w.SellMultiplierPermille);
            long grams = p.Backpack.MassGrams;
            double start = p.Motor.X;
            int sales = 0;
            w.Sold += (actor, receipt, post) =>
            {
                Assert.AreSame(p, actor);
                Assert.NotNull(post);
                Assert.AreSame(w.Facilities.SalePointAtFoot(p.Motor.X, p.Motor.Y), post);
                Assert.AreEqual(grams, receipt.GramsSold);
                Assert.AreEqual(expected, receipt.DeliveredValueCents);
                Assert.Zero(receipt.TotalCents.Sign);
                sales++;
            };
            p.IssueSell(w, explicitDestination ? w.StageSalePoint : null);
            Assert.Zero(sales);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => System.Math.Abs(start - p.Motor.X) > .1, 4));
            Assert.IsFalse(w.PlayerAtStageSalePoint);
            Assert.AreEqual(grams, p.Backpack.MassGrams);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => sales > 0, 30), p.LastFailKey);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => !p.ReturningWithOre, 30), p.LastFailKey);
            Assert.AreEqual(start, p.Motor.X, .1);
            Assert.AreEqual(0, p.Motor.Y, .1);
            Assert.AreEqual(1, sales);
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            Assert.AreEqual(grams, w.Market.Grams());
            Assert.AreEqual(grams, w.ShiftLedger.depositedGrams);
            Assert.Zero(w.Market.Trades);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 2));
            var price = w.MarketQuote();
            Assert.Positive(price.Sign);
            Assert.AreEqual(price, w.SellStock());
            Assert.Zero(w.SellStock().Sign);
            Assert.AreEqual(cash + price, w.Wallet.BalanceCents);
        }

        [Test]
        public void ExplicitDeliveryExcludesCartInterceptionAndMayBeCancelled()
        {
            var w = Field(true);
            Fill(w);
            var p = w.Player;
            var contents = (long[])p.Backpack.Counts.Clone();
            var cash = w.Wallet.BalanceCents;
            p.IssueSell(w, null);
            p.IssueSell(w, null);
            Assert.IsTrue(p.ReturningWithOre);
            Assert.AreEqual(1, p.PendingCount);
            Assert.IsFalse(w.Crew.TryPlayerCartPickup());
            p.CancelAll(w);
            Assert.IsFalse(p.ReturningWithOre);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            CollectionAssert.AreEqual(contents, p.Backpack.Counts);
            Assert.IsTrue(w.Crew.TryPlayerCartPickup());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TransferIsNotPaymentAndOnlyOneCopySurvivesReload(bool cart)
        {
            var w = Field(cart);
            Fill(w);
            var a = w.Crew.Workers[0];
            // This case exercises a mixed, complete handoff. A starter pack
            // and a worker pack can have equal limits but strikes overshoot.
            if (!cart && w.Player.Backpack.MassGrams > a.Backpack.FreeGrams)
            {
                w.Upgrades.SetLevel("crew.backpack", 1);
                w.ApplyWorkerStats(a);
            }
            Assert.GreaterOrEqual(a.Backpack.FreeGrams, w.Player.Backpack.MassGrams);
            var cash = w.Wallet.BalanceCents;
            var contents = (long[])w.Player.Backpack.Counts.Clone();
            long grams = w.Player.Backpack.MassGrams;
            Assert.IsTrue(cart ? w.Crew.TryPlayerCartPickup() : w.Crew.TryPlayerHandoff());
            Assert.IsTrue(w.Player.Backpack.IsEmpty);
            Assert.IsFalse(w.Crew.TryPlayerCartPickup());
            Assert.IsFalse(w.Crew.TryPlayerHandoff());
            CollectionAssert.AreEqual(contents, a.Backpack.Counts);
            Assert.AreEqual(grams, a.Backpack.MassGrams);
            Assert.Zero(w.CrewSales);
            Assert.Zero(w.CartTrips);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            var restored = Reload(w);
            Assert.IsTrue(restored.Player.Backpack.IsEmpty);
            Assert.AreEqual(1, restored.LoadedBags);
            CollectionAssert.AreEqual(contents, restored.Crew.Get(a.Id).Backpack.Counts);
            Assert.AreEqual(cash, restored.Wallet.BalanceCents);
        }

        [Test]
        public void PartialHandoffLeavesEveryExcessCellWithThePlayer()
        {
            var w = Field();
            Fill(w);
            var bag = w.Player.Backpack;
            var other = w.Crew.Workers[0].Backpack;
            byte soil = w.Defs.Materials.IdOf("Soil");
            long grams = w.Defs.Materials.Get(soil).MassGrams;
            other.Add(soil, (other.CapacityGrams - bag.MassGrams / 2) / grams, grams);
            long mass = bag.MassGrams + other.MassGrams;
            long before = bag.MassGrams;
            var counts = (long[])bag.Counts.Clone();
            counts[soil] += other.Counts[soil];
            Assert.IsTrue(w.Crew.TryPlayerHandoff());
            Assert.Greater(bag.MassGrams, 0);
            Assert.Less(bag.MassGrams, before);
            Assert.LessOrEqual(other.MassGrams, other.CapacityGrams);
            Assert.AreEqual(mass, bag.MassGrams + other.MassGrams);
            for (int i = 0; i < counts.Length; i++)
                Assert.AreEqual(counts[i], bag.Counts[i] + other.Counts[i], "material " + i);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HandoffRejectsSliversThatCannotFreeUsefulSpace(bool oversized)
        {
            var w = Field();
            Fill(w);
            var bag = w.Player.Backpack;
            var other = w.Crew.Workers[0].Backpack;
            byte soil = w.Defs.Materials.IdOf("Soil");
            long unit = w.Defs.Materials.Get(soil).MassGrams;
            long room = bag.CapacityGrams / (oversized ? 4 : 10);
            other.Add(soil, (other.CapacityGrams - room) / unit, unit);
            if (oversized) bag.Add(soil, bag.CapacityGrams / 5 / unit, unit);
            long mass = bag.MassGrams;
            long workerMass = other.MassGrams;
            Assert.IsNull(w.Crew.PlayerHandoffTarget());
            Assert.IsFalse(w.Crew.TryPlayerHandoff());
            Assert.AreEqual(mass, bag.MassGrams);
            Assert.AreEqual(workerMass, other.MassGrams);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NoTransferAtDistanceThroughRockOrToStoppedWorker(bool cart)
        {
            var w = Field(cart);
            var a = w.Crew.Workers[0];
            Fill(w);
            var contents = (long[])w.Player.Backpack.Counts.Clone();
            bool Transfer() => cart ? w.Crew.TryPlayerCartPickup() : w.Crew.TryPlayerHandoff();
            TestWorlds.PlaceAt(w, a, 15, 0);
            Assert.IsFalse(Transfer());
            DebugWorldTools.Carve(w, 19.6, -2, 20.4, 0);
            DebugWorldTools.Carve(w, 20.6, -2, 21.4, 0);
            TestWorlds.PlaceAt(w, w.Player, 20, -2);
            TestWorlds.PlaceAt(w, a, 21, -2);
            Assert.IsTrue(w.Terrain.IsSolid(2050, -140));
            Assert.Less(System.Math.Abs(a.Motor.X - w.Player.Motor.X), 1.5);
            Assert.IsFalse(Transfer());
            TestWorlds.PlaceAt(w, w.Player, 10, 0);
            TestWorlds.PlaceAt(w, a, 11, 0);
            w.Crew.StopWork(a);
            Assert.IsFalse(Transfer());
            Assert.IsTrue(a.Backpack.IsEmpty);
            CollectionAssert.AreEqual(contents, w.Player.Backpack.Counts);
        }

        [Test]
        public void PassingDriverKeepsTheSameGroundRouteAndNoOneTransfersMidair()
        {
            var w = Field(true);
            Fill(w);
            var driver = w.Crew.Workers[0];
            var motor = driver.Motor;
            var initial = w.Player.Backpack.MassGrams;
            w.Player.Motor.Mode = MotorMode.Falling;
            Assert.IsFalse(w.Crew.TryPlayerCartPickup());
            w.Player.Motor.Mode = MotorMode.Idle;
            motor.Mode = MotorMode.Jumping;
            Assert.IsFalse(w.Crew.TryPlayerCartPickup());
            motor.Mode = MotorMode.Idle;
            Assert.AreEqual(initial, w.Player.Backpack.MassGrams);
            Assert.IsTrue(driver.Backpack.IsEmpty);
            var route = new System.Collections.Generic.List<PathStep>();
            for (int i = 1; i <= 8; ++i)
                route.Add(new PathStep { Nx = motor.Nx - i, Ny = motor.Ny, Kind = StepKind.Walk });
            w.Crew.SetState(driver, WorkerState.ReturningToCamp);
            motor.SetPath(w, driver, route);
            int placement = motor.PlacementSerial;
            Assert.IsTrue(w.Crew.TryPlayerCartPickup());
            Assert.IsTrue(w.Player.Backpack.IsEmpty);
            Assert.AreEqual(initial, driver.Backpack.MassGrams);
            Assert.AreEqual(WorkerState.ReturningToCamp, driver.State);
            Assert.AreEqual(MotorMode.Moving, motor.Mode);
            CollectionAssert.AreEqual(route, motor.Path);
            for (int tick = 0; tick < 600 && motor.Mode == MotorMode.Moving; ++tick)
                motor.Update(w, driver, 1f / 60);
            Assert.AreEqual(placement, motor.PlacementSerial);
            Assert.AreEqual(route[route.Count - 1].Nx, motor.Nx);
            Assert.Zero(w.CrewSales);
        }

        [Test]
        public void AutomaticCollectionRequiresAnActualCartAndALoadThenPaysAtThePost()
        {
            var w = Field(true);
            var driver = w.Crew.Workers[0];
            byte soil = w.Defs.Materials.IdOf("Soil");
            long grams = w.Defs.Materials.Get(soil).MassGrams;
            var bag = w.Player.Backpack;
            long firstEligibleCount = (bag.CapacityGrams + 2 * grams - 1) / (2 * grams);
            bag.Add(soil, firstEligibleCount - 1, grams);
            Assert.Less(bag.Fill01, .5f);
            Assert.IsFalse(w.Crew.TryPlayerCartPickup());
            bag.Add(soil, 1, grams);
            Assert.GreaterOrEqual(bag.Fill01, .5f);
            long load = bag.MassGrams;
            int sales = 0;
            w.Sold += (actor, receipt, post) =>
            {
                Assert.AreSame(driver, actor);
                Assert.NotNull(post);
                Assert.AreSame(w.Facilities.SalePointAtFoot(driver.Motor.X, driver.Motor.Y), post);
                Assert.GreaterOrEqual(receipt.GramsSold, load);
                sales++;
            };
            Assert.IsTrue(TestWorlds.RunUntil(w, () => bag.IsEmpty, 1));
            Assert.AreEqual(load, driver.Backpack.MassGrams);
            Assert.Zero(sales);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => sales > 0, 30));
            Assert.AreEqual(1, sales);
            Assert.AreEqual(1, w.CartTrips);
        }
    }
}
