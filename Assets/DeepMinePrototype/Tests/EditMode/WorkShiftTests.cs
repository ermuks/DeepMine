using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class WorkShiftTests
    {
        private static GameWorld Mine(bool timed = true)
        {
            var w = new GameWorld(TestWorlds.Load(), 611, continuousMining: true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            if (timed) w.EnableTimedShifts(180);
            return w;
        }

        private static GameWorld Reload(GameWorld w)
        {
            var json = JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave()));
            var copy = Mine(false);
            SaveSystem.Apply(copy, JsonUtility.FromJson<SaveData>(json));
            return copy;
        }

        private static long Put(GameWorld w, Agent a, long units, byte id = 1)
        {
            long mass = w.Defs.Materials.Get(id).MassGrams;
            a.Backpack.Add(id, units, mass);
            return mass * units;
        }

        private static void CheckStopped(GameWorld w)
        {
            Assert.IsFalse(w.MineRunning);
            var t = w.Clock.SimTime;
            var money = w.Wallet.BalanceCents;
            var mass = w.Market.Grams();
            var bath = w.BathhouseSecondsLeft;
            var xp = w.BathReserveXp;
            var remaining = w.ShiftRemaining;
            var miner = w.Crew.Workers[0];
            double x = miner.Motor.X, y = miner.Motor.Y;
            for (int i = 0; i < 60; ++i) w.Tick(1f / 60);
            w.AdvanceBathhouse(602);
            w.AdvanceShiftClock(602);
            Assert.AreEqual(t, w.Clock.SimTime);
            Assert.AreEqual(x, miner.Motor.X);
            Assert.AreEqual(y, miner.Motor.Y);
            Assert.AreEqual(remaining, w.ShiftRemaining);
            Assert.AreEqual(money, w.Wallet.BalanceCents);
            Assert.AreEqual(mass, w.Market.Grams());
            Assert.AreEqual(bath, w.BathhouseSecondsLeft);
            Assert.AreEqual(xp, w.BathReserveXp);
        }

        [Test]
        public void DispatchCountsLooseOreOnceAndExcludesThePreviousBag()
        {
            var w = Mine(false);
            w.EnableTimedShifts();
            Assert.AreEqual(1, w.Crew.Count);
            var worker = w.Crew.Workers[0];
            Assert.IsTrue(worker.Backpack.IsEmpty);
            for (int day = 1; day <= 2; day++)
            {
                long openingStock = w.Market.Grams();
                long openingBag = worker.Backpack.MassGrams;
                Assert.IsTrue(w.StartDispatch());
                for (int tick = 0; tick < w.ShiftLength * 60; tick++)
                {
                    w.Tick(1f / 60);
                    w.Market.Advance(1d / 60);
                    w.AdvanceBathhouse(1d / 60);
                    w.AdvanceShiftClock(1d / 60);
                }
                Assert.IsTrue(w.ShiftPending);
                var row = w.ShiftLedger.workers[0];
                Assert.Greater(row.depositedGrams, 0);
                Assert.AreEqual(w.Market.Grams() - openingStock, row.depositedGrams);
                Assert.AreEqual(row.depositedGrams + worker.Backpack.MassGrams - openingBag, row.minedGrams);
                w.DismissShiftReport();
            }
        }

        [Test]
        public void DefaultCalendarUsesOneMinuteOnceThenTwoMinutesEvenAfterReload()
        {
            var w = Mine(false);
            w.EnableTimedShifts();
            for (int day = 1; day <= 3; ++day)
            {
                Assert.AreEqual(day, w.ShiftDay);
                Assert.IsTrue(w.BeginWorkShift());
                int seconds = day == 1 ? 60 : 120;
                Assert.AreEqual(seconds, w.ShiftLength);
                w.AdvanceShiftClock(seconds - .25);
                if (day == 2) w = Reload(w);
                Assert.IsTrue(w.OnShift);
                Assert.AreEqual(.25d, w.ShiftRemaining);
                w.AdvanceShiftClock(.25);
                Assert.IsTrue(w.ShiftPending);
                w.DismissShiftReport();
            }
        }

        [Test]
        public void PreCalendarJsonKeepsStockCareerAndUnloadedCargoWithoutInventingAReport()
        {
            var old = Mine(false);
            var setup = SaveSystem.Capture(old, null);
            setup.workshop.iron = setup.workshop.copper = setup.workshop.crystal = 20;
            setup.workers[0].stars = 2;
            setup.workers[0].starXp = 75;
            SaveSystem.Apply(old, setup);
            var driver = old.Crew.Workers[0];
            old.Wallet.Earn(old.GearPrice(driver, StaffGear.Cart) + 123456);
            Assert.IsTrue(old.MakeGear(driver, StaffGear.Cart));
            old.StartStage();
            long stock = Put(old, old.Player, 17);
            old.SellBackpack(old.Player, old.StageSalePoint);
            long bag = Put(old, old.Player, 3);
            long cargo = Put(old, driver, 11, 2);
            var cash = old.Wallet.BalanceCents;

            // Unity can serialize null inline objects as empty objects. Recreate
            // the pre-calendar file by omitting the entire member instead.
            string json = JsonUtility.ToJson(SaveSystem.Capture(old, new SettingsSave()));
            int start = json.IndexOf("\"workShift\":", StringComparison.Ordinal);
            int next = json.IndexOf("\"stageDeepX\":", start, StringComparison.Ordinal);
            json = json.Remove(start, next - start);
            StringAssert.DoesNotContain("\"workShift\":", json);
            var w = Mine(false);
            w.EnableTimedShifts(); // Same order as GameBootstrap when loading a slot.
            SaveSystem.Apply(w, JsonUtility.FromJson<SaveData>(json));
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.IsTrue(w.TimedShifts);
            Assert.IsNull(w.ShiftLedger);
            Assert.AreEqual(1, w.ShiftDay);
            Assert.AreEqual(60d, w.ShiftRemaining);
            CheckStopped(w);
            Assert.IsTrue(w.BeginWorkShift());
            Assert.Zero(w.ShiftLedger.depositedGrams);
            Assert.AreEqual(1, w.Crew.Count);
            var restored = w.Crew.Workers[0];
            Assert.AreEqual(driver.Resume.serial, restored.Resume.serial);
            Assert.AreEqual(2, restored.Stars);
            Assert.AreEqual(75, restored.StarXp);
            Assert.AreSame(restored, w.Crew.CartDriver);
            Assert.AreEqual(cargo, restored.Backpack.MassGrams);
            Assert.AreEqual(bag, w.Player.Backpack.MassGrams);
            Assert.AreEqual(stock, w.Market.Grams());
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            w.AdvanceShiftClock(60);
            Assert.IsTrue(w.ShiftPending);
            Assert.Zero(w.ShiftLedger.ClosingCents.Sign);
            w.DismissShiftReport();
            Assert.AreEqual(120d, w.ShiftRemaining);
        }

        [Test]
        public void OnlyActiveSecondsCountAndOneBellCannotStartAnotherDay()
        {
            var w = Mine();
            Assert.AreEqual(1, w.ShiftDay);
            Assert.AreEqual(60, w.ShiftLength);
            CheckStopped(w);
            Assert.IsTrue(w.BeginWorkShift());
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.IsTrue(w.MineRunning);
            w.Clock.SpeedMultiplier = 10;
            w.Clock.Paused = true;
            w.AdvanceShiftClock(61);
            w.Clock.Paused = false;
            w.AdvanceShiftClock(double.NaN);
            w.AdvanceShiftClock(double.PositiveInfinity);
            w.AdvanceShiftClock(-2);
            Assert.AreEqual(60d, w.ShiftRemaining);
            w.AdvanceShiftClock(59.875);
            Assert.That(w.ShiftRemaining, Is.EqualTo(.125).Within(1e-9));
            Assert.IsFalse(w.BeginWorkShift());
            w.AdvanceShiftClock(20);
            Assert.IsTrue(w.ShiftPending);
            Assert.IsFalse(w.OnShift);
            Assert.Zero(w.ShiftRemaining);
            var closed = w.ShiftLedger;
            Assert.IsFalse(w.BeginWorkShift());
            Assert.IsFalse(w.StartDispatch());
            w.StartStage();
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            CheckStopped(w);
            Assert.AreSame(closed, w.ShiftLedger);
            w.DismissShiftReport();
            w.DismissShiftReport();
            Assert.AreEqual(2, w.ShiftDay);
            Assert.AreEqual(180, w.ShiftLength);
            CheckStopped(w);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FieldBellPreservesEveryUnloadedBagAcrossSaveAndNextDay(bool dispatch)
        {
            var w = Mine();
            if (dispatch)
            {
                Assert.IsTrue(w.StartDispatch());
                w.AdvanceShiftClock(12);
                Assert.IsTrue(w.JoinDispatch());
                Assert.AreEqual(48d, w.ShiftRemaining);
            }
            else w.StartStage();
            Assert.IsTrue(w.OnShift);
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
            var cash = w.Wallet.BalanceCents;
            long player = Put(w, w.Player, 7);
            long miner = Put(w, w.Crew.Workers[0], 11);
            w.AdvanceShiftClock(w.ShiftRemaining);
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.IsTrue(w.ShiftPending);
            Assert.Zero(w.ShiftLedger.depositedGrams);
            Assert.Zero(w.ShiftLedger.ClosingCents.Sign);
            w = Reload(w);
            Assert.IsTrue(w.ShiftPending);
            w.DismissShiftReport();
            Assert.IsTrue(w.BeginWorkShift());
            Assert.AreEqual(player, w.Player.Backpack.MassGrams);
            Assert.AreEqual(miner, w.Crew.Workers[0].Backpack.MassGrams);
            Assert.Zero(w.Market.Grams());
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            w.SellBackpack(w.Crew.Workers[0], w.StageSalePoint);
            Assert.AreEqual(miner, w.ShiftLedger.depositedGrams);
            Assert.AreEqual(miner, w.Market.Grams());
        }

        [Test]
        public void ClockAndLedgerResumeWithoutCountingOpeningStockOrSellingAtClose()
        {
            var w = Mine();
            var initial = w.Wallet.BalanceCents;
            Assert.IsTrue(w.BeginWorkShift());
            long yesterday = Put(w, w.Player, 700, 1);
            w.SellBackpack(w.Player, w.StageSalePoint);
            w.AdvanceShiftClock(60);
            Assert.AreEqual(yesterday, w.ShiftLedger.depositedGrams);
            w.DismissShiftReport();
            Assert.IsTrue(w.BeginWorkShift());
            long today = Put(w, w.Crew.Workers[0], 53, 2);
            w.SellBackpack(w.Crew.Workers[0], w.StageSalePoint);
            w.AdvanceShiftClock(30.125);
            var snapshot = SaveSystem.Capture(w, null);
            Put(w, w.Player, 99, 1);
            w.SellBackpack(w.Player, w.StageSalePoint);
            Assert.AreEqual(today, snapshot.workShift.ledger.depositedGrams);
            Assert.Zero(snapshot.workShift.ledger.cells[1]);
            w = Mine(false);
            SaveSystem.Apply(w, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(snapshot)));
            Assert.IsTrue(w.OnShift);
            Assert.AreEqual(2, w.ShiftDay);
            Assert.AreEqual(180, w.ShiftLength);
            Assert.AreEqual(149.875d, w.ShiftRemaining, 1e-8);
            today += Put(w, w.Crew.Workers[0], 37, 2);
            w.SellBackpack(w.Crew.Workers[0], w.StageSalePoint);
            w.Market.Advance(20);
            var closing = w.MarketQuote(2);
            var total = w.MarketQuote();
            Assert.Positive(closing.Sign);
            Assert.IsTrue(total > closing);
            w.AdvanceShiftClock(w.ShiftRemaining);
            Assert.AreEqual(initial, w.Wallet.BalanceCents);
            Assert.AreEqual(yesterday + today, w.Market.Grams());
            Assert.AreEqual(today, w.ShiftLedger.depositedGrams);
            Assert.AreEqual(closing, w.ShiftLedger.ClosingCents);
            Assert.Zero(w.Market.Trades);
            w = Reload(w);
            Assert.IsTrue(w.ShiftPending);
            Assert.AreEqual(today, w.ShiftLedger.depositedGrams);
            Assert.AreEqual(closing, w.ShiftLedger.ClosingCents);
            Assert.AreEqual(2, w.ShiftLedger.workers[0].deliveries);
            w.DismissShiftReport();
            Assert.AreEqual(3, w.ShiftDay);
            Assert.AreEqual(total, w.SellStock());
            Assert.Zero(w.SellStock().Sign);
            Assert.AreEqual(initial + total, w.Wallet.BalanceCents);
            Assert.AreEqual(1, w.Market.Trades);
            Assert.IsTrue(w.BeginWorkShift());
            Assert.Zero(w.ShiftLedger.depositedGrams);
            Assert.Zero(w.ShiftLedger.workers[0].deliveries);
        }

        [Test]
        public void ARealRelayCreditsTheDonorButOnlyTheCarriersArrivalAddsStock()
        {
            var w = Mine();
            for (int i = w.Crew.Count; i < 4; ++i)
                w.Crew.Spawn(w.Recruitment.Generate(++w.Recruitment.Serial, 0, 0), 0);
            w = Reload(w); // Assemble the quartet using normal crew restoration.
            Assert.AreEqual(1, w.CrewCarrierCount);
            Assert.IsTrue(w.BeginWorkShift());
            var donor = w.Crew.Workers.Find(a => !a.IsPorter);
            var porter = w.Crew.Workers.Find(a => a.IsPorter);
            long prior = 0;
            for (int i = 0; i < 2; ++i)
            {
                prior += Put(w, donor, 5);
                w.SellBackpack(donor, w.StageSalePoint);
            }
            TestWorlds.PlaceAt(w, donor, 5.4, 0);
            TestWorlds.PlaceAt(w, porter, 6.7, 0);
            foreach (var a in w.Crew.Workers) a.DecisionTimer = 3;
            donor.DecisionTimer = 0;
            long load = Put(w, donor, donor.Backpack.CapacityGrams / w.Defs.Materials.Get(1).MassGrams + 1);
            Assert.IsTrue(porter.Backpack.CanFit(load), "Restored porter must have the existing crew hauling capacity");
            w.Crew.Tick(1f / 60);
            Assert.AreEqual(1, w.CrewRelayCount);
            Assert.IsTrue(donor.Backpack.IsEmpty);
            Assert.AreEqual(load, porter.Backpack.MassGrams);
            Assert.AreEqual(prior, w.Market.Grams());
            Assert.AreEqual(prior, w.ShiftLedger.depositedGrams);
            Assert.AreEqual(1, w.CrewMastery(donor.Resume));
            Assert.Zero(donor.StarXp);
            w.SellBackpack(porter, w.StageSalePoint);
            w.SellBackpack(porter, w.StageSalePoint);
            w.AdvanceShiftClock(w.ShiftRemaining);
            var ledger = w.ShiftLedger;
            Assert.AreEqual(prior + load, ledger.depositedGrams);
            Assert.AreEqual(w.Market.Grams(), ledger.depositedGrams);
            var changed = ledger.workers[0];
            Assert.AreEqual(donor.Resume.serial, changed.serial);
            Assert.AreEqual(2, changed.deliveries);
            Assert.AreEqual(1, changed.handoffs);
            Assert.Zero(changed.masteryBefore);
            Assert.AreEqual(1, changed.masteryAfter);
            var other = Array.Find(ledger.workers, a => a.serial == porter.Resume.serial);
            Assert.AreEqual(1, other.deliveries);
            Assert.AreEqual(load, other.depositedGrams);
            Assert.Zero(other.cartGrams);
            Assert.Zero(other.masteryAfter);
            w = Reload(w);
            Assert.AreEqual(1, w.ShiftLedger.workers[0].masteryAfter);
            w.DismissShiftReport();
            Assert.IsTrue(w.BeginWorkShift());
            var next = Array.Find(w.ShiftLedger.workers, a => a.serial == changed.serial);
            Assert.AreEqual(1, next.masteryBefore);
            Assert.AreEqual(1, next.masteryAfter);
            Assert.Zero(next.handoffs);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ACartFittedOffDutyKeepsItsDriverAndCargoUntilTheNextRealArrival(bool reload)
        {
            var w = Mine();
            var setup = SaveSystem.Capture(w, null);
            setup.workshop.iron = setup.workshop.copper = setup.workshop.crystal = 20;
            SaveSystem.Apply(w, setup);
            Assert.IsTrue(w.BeginWorkShift());
            w.AdvanceShiftClock(w.ShiftRemaining);
            Assert.IsTrue(w.ShiftPending);
            w.DismissShiftReport();
            var driver = w.Crew.Workers[0];
            int serial = driver.Resume.serial;
            long capacity = driver.Backpack.CapacityGrams;
            Assert.IsFalse(w.MineRunning);
            Assert.Zero(w.Crew.ActiveCarts);
            w.Wallet.Earn(w.GearPrice(driver, StaffGear.Cart));
            Assert.IsTrue(w.MakeGear(driver, StaffGear.Cart));
            Assert.IsTrue(driver.IsCartDriver, "Equipping a parked worker must assign the cart immediately");
            Assert.AreSame(driver, w.Crew.CartDriver);
            Assert.AreEqual(1, w.Crew.DriverRank(driver));
            Assert.AreEqual(2 * capacity, driver.Backpack.CapacityGrams);
            Assert.IsTrue(w.StartDispatch());
            Assert.IsTrue(w.ShiftLedger.workers[0].cartDriver);
            long cargo = Put(w, driver, 17);
            w.AdvanceShiftClock(w.ShiftRemaining);
            Assert.IsTrue(w.ShiftPending);
            Assert.Zero(w.ShiftLedger.depositedGrams);
            Assert.Zero(w.ShiftLedger.workers[0].cartGrams);
            Assert.Zero(w.CartTrips);
            w.DismissShiftReport();
            if (reload) w = Reload(w);
            Assert.IsFalse(w.MineRunning);
            driver = w.Crew.Workers.Find(a => a.Resume.serial == serial);
            Assert.IsNotNull(driver);
            Assert.AreSame(driver, w.Crew.CartDriver);
            Assert.AreEqual(cargo, driver.Backpack.MassGrams);
            Assert.IsTrue(w.BeginWorkShift());
            Assert.AreEqual(3, w.ShiftDay);
            Assert.AreEqual(1, w.Crew.ActiveCarts);
            Assert.IsTrue(driver.IsCartDriver);
            Assert.AreEqual(StaffGear.Cart, driver.EquippedGear);
            Assert.AreEqual(2 * capacity, driver.Backpack.CapacityGrams);
            TestWorlds.PlaceAt(w, driver, w.StageSalePoint.x, w.StageSalePoint.y);
            Assert.NotNull(w.Facilities.SalePointAtFoot(driver.Motor.X, driver.Motor.Y));
            w.SellBackpack(driver, w.StageSalePoint);
            w.SellBackpack(driver, w.StageSalePoint);
            w.AdvanceShiftClock(w.ShiftRemaining);
            Assert.AreEqual(1, w.CartTrips);
            Assert.AreEqual(1, driver.CartHauls);
            Assert.AreEqual(cargo, w.ShiftLedger.workers[0].cartGrams);
            Assert.AreEqual(cargo, w.ShiftLedger.depositedGrams);
            Assert.AreEqual(cargo, w.Market.Grams());
            Assert.Zero(w.Market.Trades);
        }

        [Test]
        public void ClosingQuoteIncludesActualBulkPremiumOnce()
        {
            var w = Mine();
            w.RestoreStage(14, false, 0, -90000, 0);
            Assert.IsTrue(w.BeginWorkShift());
            var driver = w.Crew.Workers[0];
            for (byte i = 1; i <= 12; ++i) Put(w, driver, 20000000, i);
            w.SellBackpack(driver, w.StageSalePoint);
            Assert.Positive(w.Market.Premium().Sign);
            var quote = w.MarketQuote();
            w.AdvanceShiftClock(w.ShiftRemaining);
            Assert.AreEqual(quote, w.ShiftLedger.ClosingCents);
            w.DismissShiftReport();
            Assert.IsTrue(w.BeginWorkShift());
            w.AdvanceShiftClock(w.ShiftRemaining);
            Assert.Zero(w.ShiftLedger.ClosingCents.Sign);
            Assert.AreEqual(quote, w.MarketQuote());
        }
    }
}
