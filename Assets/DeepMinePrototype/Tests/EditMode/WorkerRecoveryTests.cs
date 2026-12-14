using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Stage rules, the crew: path queries are served fairly (W-01), a worker with nothing in reach of its own search walks
    /// to the crew's front or looks all round (W-02), and a dig closes by itself when the workers left have no work (W-03).
    /// </summary>
    [StageRules]
    public class WorkerRecoveryTests
    {
        private const double CorridorX0 = 30.0;
        private const double CorridorX1 = 50.0;

        /// <summary>
        /// A closed corridor on the floor of stage 1 (nothing under it may be dug), 20 m long and 1 m high, far from the sale
        /// point. From its middle the "dig down" fan sees only the floor; its end walls are 10 m away.
        /// </summary>
        private static GameWorld CorridorWorld(out double floorY)
        {
            GameWorld w = TestWorlds.New();
            Assert.AreEqual(1, w.StageNumber);
            floorY = w.StageFloorCellY * 0.01;
            DebugWorldTools.Carve(w, CorridorX0, floorY, CorridorX1, floorY + 1.0);
            w.Player.Stamina = 0f;
            return w;
        }

        private static WorkerAgent WorkerAt(GameWorld w, double x, double y)
        {
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, x, y);
            a.Stamina = a.MaxStamina;
            TestWorlds.PlaceAt(w, a, x, y);
            w.Crew.StageBegin(a);
            return a;
        }

        private static PathQuery NodeQuery(GameWorld w, int priority, double goalX)
        {
            PathQuery q = w.NewQuery(w.Player, priority);
            q.Mode = GoalMode.Node;
            int nx;
            int ny;
            w.Nav.NodeOfFoot(goalX, 0.0, out nx, out ny);
            int rx;
            int ry;
            Assert.IsTrue(w.Nav.FindNearestValid(nx, ny, 40, out rx, out ry));
            q.GoalNx = rx;
            q.GoalNy = ry;
            return q;
        }

        private static void TickPaths(GameWorld w, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                w.Paths.Tick();
            }
        }

        [Test]
        public void ABackgroundQueryThatHasWaitedLongerIsServedBeforeAYoungerOneOfABetterPriority()
        {
            GameWorld w = TestWorlds.New();
            w.Paths.BudgetPerFrame = 8;
            w.Paths.Now = 100.0;
            PathQuery sale = NodeQuery(w, 7, w.Player.Motor.X + 9.0);
            w.Paths.Submit(sale);
            w.Paths.Now = 110.0;
            PathQuery search = NodeQuery(w, 5, w.Player.Motor.X - 9.0);
            w.Paths.Submit(search);
            Assert.IsFalse(sale.IsDone);
            int guard = 0;
            while (!sale.IsDone && !search.IsDone && guard++ < 100000)
            {
                w.Paths.Tick();
            }
            Assert.IsTrue(sale.IsDone, "the query asked for 10 s earlier is answered first, whatever its priority number");
            Assert.IsFalse(search.IsDone);
        }

        [Test]
        public void AskedAtTheSameMomentTheBetterPriorityGoesFirstAndThePlayerBeforeEveryone()
        {
            GameWorld w = TestWorlds.New();
            w.Paths.BudgetPerFrame = 8;
            w.Paths.Now = 100.0;
            PathQuery sale = NodeQuery(w, 7, w.Player.Motor.X + 9.0);
            PathQuery search = NodeQuery(w, 5, w.Player.Motor.X - 9.0);
            w.Paths.Submit(sale);
            w.Paths.Submit(search);
            w.Paths.Now = 130.0;
            PathQuery mine = NodeQuery(w, 0, w.Player.Motor.X + 12.0);
            w.Paths.Submit(mine);
            int guard = 0;
            while (!mine.IsDone && guard++ < 100000)
            {
                w.Paths.Tick();
            }
            Assert.IsTrue(mine.IsDone);
            Assert.IsFalse(sale.IsDone, "the player's route is ahead of background queries however long they have waited");
            Assert.IsFalse(search.IsDone);
            while (!sale.IsDone && !search.IsDone && guard++ < 200000)
            {
                w.Paths.Tick();
            }
            Assert.IsTrue(search.IsDone, "same moment: priority 5 before priority 7");
            Assert.IsFalse(sale.IsDone);
        }

        [Test]
        public void ARouteThatFailedIsNotSearchedAgainUntilTheGroundChanges()
        {
            double floorY;
            GameWorld w = CorridorWorld(out floorY);
            // A second closed room, not joined to the corridor.
            DebugWorldTools.Carve(w, 60.0, floorY, 62.0, floorY + 1.0);
            WorkerAgent a = WorkerAt(w, 40.0, floorY);
            int gx;
            int gy;
            w.Nav.NodeOfFoot(61.0, floorY, out gx, out gy);
            int rx;
            int ry;
            Assert.IsTrue(w.Nav.FindNearestValid(gx, gy, 10, out rx, out ry));
            PathQuery first = w.NewQuery(a, 6);
            first.Mode = GoalMode.Node;
            first.GoalNx = rx;
            first.GoalNy = ry;
            w.Paths.RunImmediate(first);
            Assert.AreEqual(QueryStatus.Failed, first.Status);
            long hits = w.Paths.FailedCacheHits;
            PathQuery again = w.NewQuery(a, 6);
            again.Mode = GoalMode.Node;
            again.GoalNx = rx;
            again.GoalNy = ry;
            w.Paths.Submit(again);
            Assert.AreEqual(QueryStatus.Failed, again.Status, "the same route on the same ground fails at once");
            Assert.AreEqual(hits + 1, w.Paths.FailedCacheHits);
            Assert.AreEqual(0, w.Paths.ActiveCount);
            // The wall between the rooms goes: the route is searched again and found.
            DebugWorldTools.Carve(w, CorridorX1 - 0.5, floorY, 60.5, floorY + 1.0);
            PathQuery after = w.NewQuery(a, 6);
            after.Mode = GoalMode.Node;
            after.GoalNx = rx;
            after.GoalNy = ry;
            w.Paths.RunImmediate(after);
            Assert.AreEqual(QueryStatus.Succeeded, after.Status);
            Assert.AreEqual(hits + 1, w.Paths.FailedCacheHits);
        }

        [Test]
        public void AWorkerWithNothingUnderItWalksToTheCrewsFrontAndDigsThere()
        {
            double floorY;
            GameWorld w = CorridorWorld(out floorY);
            int keep = w.Defs.Balance.workerJobSearchNodes;
            try
            {
                // The corridor is the pit of a stage dug many times, in small: the search ends long before the end walls.
                w.Defs.Balance.workerJobSearchNodes = 40;
                WorkerAgent a = WorkerAt(w, 40.0, floorY);
                int fx;
                int fy;
                w.Nav.NodeOfFoot(CorridorX1 - 0.3, floorY, out fx, out fy);
                int rx;
                int ry;
                Assert.IsTrue(w.Nav.FindNearestValid(fx, fy, 6, out rx, out ry));
                w.Crew.NoteWorkFront(rx, ry);
                long mined = a.LifetimeCellsMined;
                bool dug = TestWorlds.RunUntil(w, () => a.LifetimeCellsMined > mined, 90f);
                Assert.IsTrue(dug, "state " + a.State + " at " + a.Motor.X + " wide " + a.WideFan + " tries " + a.FrontTries);
                Assert.AreEqual(1, w.Crew.FrontSends);
                Assert.IsFalse(a.WideFan, "at the front the worker digs with its order's own fan");
                Assert.Greater(a.Motor.X, 45.0);
                Assert.Less(a.NoWorkSince, 0.0);
            }
            finally
            {
                w.Defs.Balance.workerJobSearchNodes = keep;
            }
        }

        [Test]
        public void WithNoFrontOneWorkerLooksFarForTheWholeCrew()
        {
            double floorY;
            GameWorld w = CorridorWorld(out floorY);
            int keep = w.Defs.Balance.workerJobSearchNodes;
            try
            {
                // A loaded game: nobody has struck yet, so the front has no place. Three workers, one far look.
                w.Defs.Balance.workerJobSearchNodes = 40;
                WorkerAgent a = WorkerAt(w, 40.0, floorY);
                WorkerAgent b = WorkerAt(w, 40.0, floorY);
                WorkerAgent c = WorkerAt(w, 40.0, floorY);
                Assert.AreEqual(0, w.Crew.FrontCount);
                bool found = TestWorlds.RunUntil(w, () => w.Crew.FrontCount > 0, 60f);
                Assert.IsTrue(found, "states " + a.State + " " + b.State + " " + c.State + " scouts " + w.Crew.Scouts);
                Assert.AreEqual(1, w.Crew.Scouts, "one far search for the crew, not one each");
                Assert.AreEqual(0, w.Crew.FrontSends);
                // The others walk to what it found; the one that looked digs there with its order's own fan.
                bool sent = TestWorlds.RunUntil(w, () => w.Crew.FrontSends >= 2 && a.LifetimeCellsMined + b.LifetimeCellsMined + c.LifetimeCellsMined > 0, 90f);
                Assert.IsTrue(sent, "sends " + w.Crew.FrontSends + " states " + a.State + " " + b.State + " " + c.State);
                WorkerAgent first = a.LifetimeCellsMined > 0 ? a : (b.LifetimeCellsMined > 0 ? b : c);
                Assert.Greater(Math.Abs(first.Motor.X - 40.0), 5.0);
            }
            finally
            {
                w.Defs.Balance.workerJobSearchNodes = keep;
            }
        }

        [Test]
        public void WithNoFrontAndNothingFarTheWorkerLooksAllRoundAndTakesTheCeiling()
        {
            double floorY;
            GameWorld w = CorridorWorld(out floorY);
            int keep = w.Defs.Balance.workerJobSearchNodes;
            int keepFar = w.Defs.Balance.workerPathMaxNodes;
            try
            {
                // The far look ends before the end walls too: nothing to dig down anywhere it can see.
                w.Defs.Balance.workerJobSearchNodes = 40;
                w.Defs.Balance.workerPathMaxNodes = 40;
                WorkerAgent a = WorkerAt(w, 40.0, floorY);
                Assert.AreEqual(0, w.Crew.FrontCount);
                long mined = a.LifetimeCellsMined;
                bool dug = TestWorlds.RunUntil(w, () => a.LifetimeCellsMined > mined, 30f);
                Assert.IsTrue(dug, "state " + a.State + " wide " + a.WideFan);
                Assert.IsTrue(a.WideFan);
                Assert.AreEqual(1, w.Crew.Scouts);
                Assert.AreEqual(0, w.Crew.FrontSends);
            }
            finally
            {
                w.Defs.Balance.workerJobSearchNodes = keep;
                w.Defs.Balance.workerPathMaxNodes = keepFar;
            }
        }

        [Test]
        public void ACrewOnOneNodeRunsAFailingSearchOnceNotOnceEach()
        {
            double floorY;
            GameWorld w = SealedRoom(out floorY);
            for (int i = 0; i < 12; i++)
            {
                WorkerAt(w, 40.0, floorY);
            }
            long before = w.Paths.TotalQueries;
            TestWorlds.Run(w, 3f);
            long asked = w.Paths.TotalQueries - before;
            Assert.Greater(w.Crew.SharedNoWork, 0);
            Assert.Less(asked, 12, "12 workers on one node, two fans: far fewer searches than 24 (was " + asked + ")");
        }

        /// <summary>A closed room under the floor of stage 1: nothing round it may be dug, nothing can be reached.</summary>
        private static GameWorld SealedRoom(out double floorY)
        {
            GameWorld w = TestWorlds.New();
            floorY = w.StageFloorCellY * 0.01 - 3.0;
            DebugWorldTools.Carve(w, 39.0, floorY, 41.0, floorY + 1.0);
            w.Player.Stamina = 0f;
            return w;
        }

        [Test]
        public void ADigClosesByItselfWhenTheOnlyWorkerLeftHasStaminaButNoWork()
        {
            double floorY;
            GameWorld w = SealedRoom(out floorY);
            WorkerAgent a = WorkerAt(w, 40.0, floorY);
            float wait = w.Defs.Balance.stage.noWorkEndSeconds;
            Assert.AreEqual(60f, wait, 1e-3);
            TestWorlds.Run(w, wait - 5f);
            Assert.AreEqual(StagePhase.Running, w.StagePhase, "a worker out of work is given noWorkEndSeconds to find some");
            Assert.IsTrue(a.HasStaminaForStrike);
            Assert.GreaterOrEqual(a.NoWorkSince, 0.0);
            bool ended = TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 30f);
            Assert.IsTrue(ended, "state " + a.State + " since " + a.NoWorkSince);
            Assert.AreEqual(StageEnd.Exhausted, w.LastStageEnd);
            Assert.AreEqual(1, w.LastStageEndIdleWorkers);
        }

        [Test]
        public void TheDigStaysOpenWhileMyMinerHasStaminaWhateverTheCrewDoes()
        {
            double floorY;
            GameWorld w = SealedRoom(out floorY);
            WorkerAt(w, 40.0, floorY);
            w.Player.Stamina = 10f;
            TestWorlds.Run(w, w.Defs.Balance.stage.noWorkEndSeconds + 60f);
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
        }

        [Test]
        public void AWorkerThatCarriesSomethingIsNeverCountedOut()
        {
            double floorY;
            GameWorld w = SealedRoom(out floorY);
            WorkerAgent idle = WorkerAt(w, 40.0, floorY);
            WorkerAgent loaded = WorkerAt(w, 40.0, floorY);
            byte mat = w.Terrain.GetMaterial(4000, (long)System.Math.Round(floorY * 100.0) - 5);
            MaterialDef def = w.Defs.Materials.Get(mat);
            Assert.IsNotNull(def);
            loaded.Backpack.Add(mat, 3, def.MassGrams);
            float keep = w.Defs.Balance.stage.noWorkEndSeconds;
            try
            {
                // Shorter than the rescue (45 s): the loaded worker is still looking for a way to the sale point.
                w.Defs.Balance.stage.noWorkEndSeconds = 5f;
                TestWorlds.Run(w, 30f);
                Assert.IsTrue(w.Crew.OutOfWork(idle, 5f));
                Assert.IsFalse(loaded.Backpack.IsEmpty);
                Assert.IsFalse(w.Crew.OutOfWork(loaded, 0f));
                Assert.AreEqual(StagePhase.Running, w.StagePhase, "a load not yet sold keeps the dig open");
            }
            finally
            {
                w.Defs.Balance.stage.noWorkEndSeconds = keep;
            }
        }

        [Test]
        public void AWorkerOutOfWorkGoesBackToWorkWhenGroundOpensUp()
        {
            double floorY;
            GameWorld w = CorridorWorld(out floorY);
            int keep = w.Defs.Balance.workerJobSearchNodes;
            int keepFar = w.Defs.Balance.workerPathMaxNodes;
            try
            {
                // Nothing in reach of either fan: the corridor's ceiling is out of reach once it is 3 m high.
                // The far look ends before the end walls as well.
                w.Defs.Balance.workerJobSearchNodes = 60;
                w.Defs.Balance.workerPathMaxNodes = 60;
                DebugWorldTools.Carve(w, CorridorX0, floorY, CorridorX1, floorY + 3.0);
                WorkerAgent a = WorkerAt(w, 40.0, floorY);
                TestWorlds.Run(w, 20f);
                Assert.GreaterOrEqual(a.NoWorkSince, 0.0, "state " + a.State + " wide " + a.WideFan + " mined " + a.LifetimeCellsMined);
                w.Defs.Balance.workerPathMaxNodes = keepFar;
                // Someone takes ground at the far end: a new place at the front.
                int fx;
                int fy;
                w.Nav.NodeOfFoot(CorridorX1 - 0.3, floorY, out fx, out fy);
                int rx;
                int ry;
                Assert.IsTrue(w.Nav.FindNearestValid(fx, fy, 6, out rx, out ry));
                w.Crew.NoteWorkFront(rx, ry);
                long mined = a.LifetimeCellsMined;
                bool dug = TestWorlds.RunUntil(w, () => a.LifetimeCellsMined > mined, 90f);
                Assert.IsTrue(dug, "state " + a.State + " at " + a.Motor.X);
                Assert.Less(a.NoWorkSince, 0.0);
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
            }
            finally
            {
                w.Defs.Balance.workerJobSearchNodes = keep;
                w.Defs.Balance.workerPathMaxNodes = keepFar;
            }
        }
    }
}
