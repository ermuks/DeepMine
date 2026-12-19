using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class GuideBranchTests
    {
        // Retain the first seam at the surface for a deterministic impact.
        // Use the current stage's crew rules, without a station over the seam.
        private static GameWorld Shift(int count=3)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("crew.recruit",1);
            for(int i=0;i<count;++i)
                w.Crew.Spawn(w.Recruitment.Generate(++w.Recruitment.Serial,0,0),0);
            w.RestoreStage(2,false,540,-300,0);
            w.StartStage();
            return w;
        }

        private static void Open(GameWorld w,Agent a,int direction)
        {
            var hit=MiningShape.Make(MiningShapeType.Blob,16,2,556,-17,direction,0);
            w.PlanExploreStrike(a,hit);
            var result=w.Mining.Strike(hit,a.Gate,a.Backpack,
                new StrikeResult(w.Defs.Materials.Count),committed:true,directPickaxe:a.IsPlayer);
            w.OnStrikeCompleted(a,hit,result);
            Assert.Greater(result.Removed,0);
            Assert.IsFalse(w.Terrain.IsSolid(556,-17));
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void AHandCutDoesNotAssignAWorkerToFollowIt(int side)
        {
            var w=Shift();
            Open(w,w.Player,side);
            Assert.AreEqual(CrewOrder.Down,w.CrewOrderNow);
            foreach (var a in w.Crew.Workers)
            {
                Assert.IsTrue(JobEvaluator.DownFan(a));
                Assert.IsFalse(a.IsSwinging);
                Assert.IsTrue(a.Backpack.IsEmpty);
                Assert.Zero(a.LifetimeCellsMined);
            }
            Assert.Zero(w.CrewRallies);
            Assert.Zero(w.CrewVeinCuts);
            Assert.Zero(w.Crosscuts);
        }

        [Test]
        public void ExplicitOrdersAreNeverDivertedByAPlayerDiscovery()
        {
            var w=Shift(2);
            var assigned=w.Crew.Workers[0];
            w.Crew.SetOrder(assigned,WorkOrderMode.Nearby);
            Open(w,w.Player,1);
            Assert.AreEqual(WorkOrderMode.Nearby,assigned.Order);
            Assert.IsTrue(assigned.ManualOrder);
            Assert.IsTrue(JobEvaluator.DownFan(w.Crew.Workers[1]));
            var ore=Shift();
            Assert.IsTrue(ore.SetCrewOrder(CrewOrder.Ore));
            Open(ore,ore.Player,1);
            Assert.AreEqual(CrewOrder.Ore,ore.CrewOrderNow);
            Assert.Zero(ore.CrewVeinCuts);
        }

        [Test]
        public void OpeningASeamDoesNotStartSideWorkOnTheNextShift()
        {
            var w=Shift();
            Open(w,w.Player,1);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,20));
            Assert.Zero(w.LoadedBags);
            w.StartStage();
            foreach (var worker in w.Crew.Workers)
                Assert.IsTrue(JobEvaluator.DownFan(worker));
            Assert.Zero(w.CrewRallies);
        }
    }
}
