using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class PassageTests
    {
        private static GameWorld Galleries(out WorkerAgent miner, bool deadEnd = false)
        {
            var world = TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(world, 9, -2.5, 9.9, -1.7);
            if (!deadEnd) DebugWorldTools.Carve(world, 10.1, -2.5, 11, -1.7);
            miner = DebugWorldTools.SpawnWorker(world, 9.5, -2.5);
            return world;
        }

        private static void RemoveWall(GameWorld w, Agent a, int size = 80, bool direct = true, bool byChunk = false)
        {
            var shape = MiningShape.Make(MiningShapeType.Square, size, 1, 1000, -210, 1, 0);
            var result = new StrikeResult(w.Defs.Materials.Count);
            if (byChunk)
            {
                var job = w.Mining.BeginJob(shape, a.Gate, a.Backpack, result, true, direct);
                Assert.IsTrue(w.Mining.StepJob(job, int.MaxValue));
            }
            else w.Mining.Strike(shape, a.Gate, a.Backpack, result, true, direct);
            Assert.Positive(result.Removed);
        }

        private static void Sample(GameWorld w, Agent a, double x, double y = -2.5)
        {
            a.Motor.X = x; a.Motor.Y = y;
            w.TickColony(1f/60);
        }

        private static void Carry(GameWorld w, Agent a) => a.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1, 150);

        private static void Walk(GameWorld w, Agent a, bool reverse = false, double y = -2.5)
        {
            for (int i=0; i<=24; ++i)
                Sample(w, a, reverse ? 10.6-i*.05 : 9.4+i*.05, y);
        }

        [TestCase(false, false)]
        [TestCase(true, true)]
        public void RealFirstWorkerOnlyAndNoSaleCredit(bool byChunk, bool reverse)
        {
            var w = Galleries(out var a);
            RemoveWall(w, w.Player, byChunk:byChunk);
            Assert.AreEqual(1, w.PassageOpenings);
            Walk(w, a);
            Walk(w, w.Player);
            Assert.Zero(w.PassageCount);
            var before = w.Wallet.BalanceCents;
            Carry(w, a);
            Walk(w, a, reverse);
            Assert.AreEqual(1, w.PassageCount);
            var trip = w.LatestPassage;
            Assert.AreEqual(a.Id, trip.WorkerId);
            Assert.That(trip.X, Is.InRange(9.9, 10.1));
            Assert.That(trip.Y, Is.InRange(-2.5, -1.7));
            Assert.AreEqual(reverse, trip.Feet[0] > trip.Feet[trip.Feet.Length-2]);
            Walk(w, a, !reverse);
            Assert.AreSame(trip, w.LatestPassage);
            Assert.AreEqual(1, w.PassageCount);
            Assert.AreEqual(before, w.Wallet.BalanceCents);
            Assert.AreEqual(1,w.Crosscuts,"One real crossing earns exactly one cooperative strike.");
            Assert.Zero(w.ColonyHauls);
            Assert.AreEqual(1, a.Backpack.TotalCells);

            var save = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w, null)));
            var loaded = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(loaded, save);
            Assert.AreEqual(1, loaded.PassageCount);
            Assert.AreEqual(1,loaded.Crosscuts);
            CollectionAssert.AreEqual(trip.Feet, loaded.LatestPassage.Feet);
            loaded.RestoreColony(new ColonySave());
            Assert.Zero(loaded.PassageCount);
            Assert.IsNull(loaded.LatestPassage);
        }

        [Test]
        public void InvalidVisitDoesNotInvalidateTheRestOfTheColony()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var snapshot = new ColonySave
            {
                passageCount = 4,
                meters = 42,
                latestPassage = new PassageVisit { X=2, Y=-1, Feet=new[]{ 190, -120, int.MaxValue, -120 } }
            };
            w.RestoreColony(snapshot);
            Assert.IsNull(w.LatestPassage);
            Assert.AreEqual(4, w.PassageCount);
            Assert.AreEqual(42, w.ColonyMeters);
        }

        [Test]
        public void OnlyDirectFinalClearanceCounts()
        {
            var w = Galleries(out var a);
            RemoveWall(w, w.Player, 60);
            Assert.Zero(w.PassageOpenings, "Light fits through this gap, a loaded ant does not");
            RemoveWall(w, w.Player, direct:false);
            Carry(w, a);
            Walk(w, a);
            Assert.Zero(w.PassageOpenings, "An automatic final strike gives no manual credit");
            Assert.Zero(w.PassageCount);

            w = Galleries(out a);
            RemoveWall(w, a, direct:false);
            Walk(w, a);
            Assert.Zero(w.PassageCount);
            Assert.Zero(w.PassageOpenings);
        }

        [Test]
        public void DeadEndsAndWideningAreNotNewRoutes()
        {
            var w = Galleries(out var a, deadEnd:true);
            RemoveWall(w, w.Player);
            Assert.Zero(w.PassageOpenings);
            w = Galleries(out a);
            DebugWorldTools.Carve(w, 9, -2.5, 11, -1.7);
            RemoveWall(w, w.Player, 88);
            Assert.Zero(w.PassageOpenings);
        }

        [Test]
        public void ParallelTravelTeleportUnloadingAndReversalsCannotCompleteTheCrossing()
        {
            var w = Galleries(out var a);
            RemoveWall(w, w.Player);
            DebugWorldTools.Carve(w, 9, -1.5, 11, -.7);
            Carry(w, a);
            Walk(w, a, y:-1.5);
            TestWorlds.PlaceAt(w, a, 9.4, -2.5);
            w.TickColony(1f/60);
            TestWorlds.PlaceAt(w, a, 10.6, -2.5);
            w.TickColony(1f/60);
            for (int i=0; i<=12; i++) Sample(w, a, 10.6-i*.05);
            for (int i=1; i<=12; i++) Sample(w, a, 10+i*.05);
            Assert.Zero(w.PassageCount);
            for (int i=0; i<=12; i++) Sample(w, a, 10.6-i*.05);
            a.Backpack.Clear();
            Sample(w, a, 10);
            Carry(w, a);
            for (int i=1; i<=12; i++) Sample(w, a, 10-i*.05);
            Assert.Zero(w.PassageCount);
            Walk(w, a);
            Assert.AreEqual(1, w.PassageCount);
        }

        [Test]
        public void VerticalPassageAndNewTripBoundary()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(w, 9.9, -3, 10.1, -1.9);
            DebugWorldTools.Carve(w, 9.9, -1.7, 10.1, -.6);
            var a = DebugWorldTools.SpawnWorker(w, 10, -2.9);
            var cut = MiningShape.Make(MiningShapeType.Square,20,1,1000,-180,0,1);
            w.Mining.Strike(cut,w.Player.Gate,w.Player.Backpack,new StrikeResult(w.Defs.Materials.Count),true,true);
            Assert.AreEqual(1,w.PassageOpenings);
            Carry(w, a);
            for (int i=0;i<=28;i++) Sample(w,a,10,-2.9+.05*i);
            Assert.AreEqual(1,w.PassageCount);
            var visit = w.LatestPassage;
            w.StageRuns++;
            for (int i=0;i<=28;i++) Sample(w,a,10,-1.5-.05*i);
            Assert.AreSame(visit,w.LatestPassage);
        }
    }
}
