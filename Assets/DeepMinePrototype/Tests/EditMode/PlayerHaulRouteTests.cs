using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class PlayerHaulRouteTests
    {
        private static GameWorld LoadedField()
        {
            var w = new GameWorld(TestWorlds.Load(), 1318, continuousMining: true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            TestWorlds.AddEmployee(w);
            w.EnableTimedShifts();
            w.StartStage();
            w.Crew.StopWork(w.Crew.Workers[0]);
            var p = w.Player;
            p.CancelAll(w);
            TestWorlds.PlaceAt(w, p, 16.1, 0);
            byte soil = w.Defs.Materials.IdOf("Soil");
            long grams = w.Defs.Materials.Get(soil).MassGrams;
            p.Backpack.Add(soil, p.Backpack.CapacityGrams / grams + 1, grams);
            Assert.IsTrue(p.Backpack.IsFull);
            Assert.IsFalse(w.PlayerAtStageSalePoint);
            return w;
        }

        private static void VisitOffice(GameWorld w)
        {
            var cells = (long[])w.Player.Backpack.Counts.Clone();
            var cash = w.Wallet.BalanceCents;
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 2));
            w.StartStage();
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
            CollectionAssert.AreEqual(cells, w.Player.Backpack.Counts);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
        }

        [Test]
        public void OfficeDuringJumpKeepsTheLoadAtItsSafeTakeoffNode()
        {
            var w = LoadedField();
            var p = w.Player;
            int nx = p.Motor.Nx, ny = p.Motor.Ny;
            p.SetMoveInput(1, 1);
            for (int i = 0; i < 8; i++) w.Tick(1f / 60f);
            Assert.AreEqual(MotorMode.Jumping, p.Motor.Mode);
            VisitOffice(w);
            Assert.AreEqual(nx, p.Motor.Nx);
            Assert.AreEqual(ny, p.Motor.Ny);
            Assert.IsFalse(w.PlayerAtStageSalePoint);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SteeringReleasesEitherDeliveryLegWithoutHoldingTheNextOrder(bool sold)
        {
            var w = LoadedField();
            var p = w.Player;
            long grams = p.Backpack.MassGrams;
            int sales = 0;
            w.Sold += (a, r, f) => { if (a == p) sales++; };
            p.IssueSell(w, null);
            Assert.IsTrue(TestWorlds.RunUntil(w, () =>
                p.ReturningWithOre && p.Motor.Mode == MotorMode.Moving && p.Backpack.IsEmpty == sold, 20));
            double start = p.Motor.X;
            p.SetMoveInput(1, 0);
            for (int i = 0; i < 115; i++) w.Tick(1f / 60f);
            p.SetMoveInput(0, 0);
            Assert.Greater(p.Motor.X - start, w.Defs.Balance.playerResumeMaxMeters);
            for (int i = 0; i < 450; i++) w.Tick(1f / 60f);
            Assert.IsFalse(p.QueueHeld);
            Assert.IsFalse(p.ReturningWithOre);
            Assert.Zero(p.PendingCount);
            Assert.AreEqual(sold ? 1 : 0, sales);
            Assert.AreEqual(sold ? 0L : grams, p.Backpack.MassGrams);
            if (!sold)
            {
                p.IssueSell(w, null);
                Assert.IsTrue(TestWorlds.RunUntil(w, () => sales == 1, 20));
                Assert.IsTrue(p.Backpack.IsEmpty);
            }
        }

        [Test]
        public void JumpTakesOverAnActiveSaleRouteWithOnePress()
        {
            var w = LoadedField();
            var p = w.Player;
            var cells = (long[])p.Backpack.Counts.Clone();
            p.IssueSell(w, null);
            for (int i = 0; i < 25; i++) w.Tick(1f / 60f);
            Assert.IsTrue(p.ReturningWithOre);
            Assert.AreEqual(MotorMode.Moving, p.Motor.Mode);
            int takeoffs = p.Motor.Takeoffs;
            p.SetMoveInput(1, 1);
            for (int i = 0; i < 8; i++) w.Tick(1f / 60f);
            Assert.IsFalse(p.ReturningWithOre);
            Assert.AreEqual(takeoffs + 1, p.Motor.Takeoffs);
            Assert.AreEqual(MotorMode.Jumping, p.Motor.Mode);
            Assert.Greater(p.Motor.Y, 0);
            CollectionAssert.AreEqual(cells, p.Backpack.Counts);
        }

        [Test]
        public void BuriedMinerWithoutAnyValidNearbyGripRecoversAtThePostUnpaid()
        {
            var w = LoadedField();
            var p = w.Player;
            // Make the real support repair fail, without setting the flag by hand.
            p.Motor.Teleport(w.Nav, 160, -150);
            p.Motor.SnapToValid(w);
            Assert.IsTrue(p.Motor.Isolated);
            Assert.IsFalse(w.Nav.IsValidNode(p.Motor.Nx, p.Motor.Ny));
            VisitOffice(w);
            Assert.IsFalse(p.Motor.Isolated);
            Assert.IsTrue(w.Nav.IsValidNode(p.Motor.Nx, p.Motor.Ny));
            Assert.AreEqual(w.StageSalePoint.y, p.Motor.Y, .01);
            Assert.IsFalse(w.Magma.Reaches(p.Motor.X, p.Motor.Y));
            p.IssueSell(w, null);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Backpack.IsEmpty, 10));
            Assert.IsTrue(w.PlayerAtStageSalePoint);
        }

        [Test]
        public void BrokenReturnRetriesTheOriginalWorkNodeBeyondTheLocalTraverseRange()
        {
            var w = LoadedField();
            var p = w.Player;
            DebugWorldTools.Carve(w, 15.3, -5, 16.8, 0);
            DebugWorldTools.Carve(w, 16.8, -5, 22.8, -3);
            TestWorlds.PlaceAt(w, p, 22.1, -5);
            int nx = p.Motor.Nx, ny = p.Motor.Ny;
            int sales = 0, arrivals = 0;
            w.Sold += (a, r, f) => { if (a == p) sales++; };
            w.PlayerDeliveryEnded += () => arrivals++;
            p.IssueSell(w, null);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Current?.Type == PlayerCommandType.MoveToNode &&
                p.Motor.Mode == MotorMode.Moving && p.Motor.Ny == ny && nx - p.Motor.Nx > 40, 30));
            Assert.AreEqual(1, sales);
            Assert.Zero(arrivals);
            // Reproduce a broken path at the bottom of the shaft. A short
            // traverse can cover only 40 nodes, less than this return leg.
            p.Motor.Stop(w, p);
            p.Motor.Broken = true;
            Assert.IsTrue(TestWorlds.RunUntil(w, () => !p.ReturningWithOre, 10));
            Assert.AreEqual(nx, p.Motor.Nx);
            Assert.AreEqual(ny, p.Motor.Ny);
            Assert.AreEqual(1, arrivals);
            Assert.AreEqual(1, sales);
        }
    }
}
