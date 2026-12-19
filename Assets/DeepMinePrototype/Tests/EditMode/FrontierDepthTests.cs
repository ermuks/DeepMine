using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class FrontierDepthTests
    {
        [TestCase(0)]
        [TestCase(-16)]
        public void AStandAcrossAnImpassableNeckIsNotAnEntrance(int offset)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            var p=w.Player;
            // A 70cm neck joins two rooms optically. The body is 80cm high.
            DebugWorldTools.Carve(w,offset+7,-2.5,offset+10,-1);
            DebugWorldTools.Carve(w,offset+10,-2.5,offset+10.4,-1.8);
            DebugWorldTools.Carve(w,offset+10.4,-2.5,offset+11,-1);
            TestWorlds.PlaceAt(w,p,offset+8,-2.5);
            Assert.IsTrue(w.FindStandNodeNear(offset+10.6,-2.5,out _,out _));
            var cells=w.Terrain.TotalCellsRemoved;
            p.IssueMove(w,offset+10.6,-2.5);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.PendingCount==0,5));
            Assert.AreEqual(offset+9.9,p.Motor.X,.06);
            Assert.AreEqual(cells,w.Terrain.TotalCellsRemoved);
            // Once widened, the old negative result must disappear immediately.
            DebugWorldTools.Carve(w,offset+10,-1.8,offset+10.4,-1.5);
            p.IssueMove(w,offset+10.6,-2.5);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.PendingCount==0,5));
            Assert.AreEqual(offset+10.6,p.Motor.X,.06);
        }

        [Test]
        public void WalkAroundPillarWhenAnActualRouteExists()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(w,7,-2.5,10,-1);
            DebugWorldTools.Carve(w,10.4,-2.5,11,-1);
            DebugWorldTools.Carve(w,8,-1.9,11,-.5);
            var p=w.Player;
            TestWorlds.PlaceAt(w,p,8,-2.5);
            p.IssueMove(w,10.6,-2.5);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.PendingCount==0,5));
            Assert.AreEqual(10.6,p.Motor.X,.06);
            Assert.AreEqual(-2.5,p.Motor.Y,.06);
        }

        [Test]
        public void ANewHandDugLeadIsAnActualWorkerDestination()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(2,false,500,-300,0);
            w.StartStage();
            DebugWorldTools.Carve(w,5,-8,6,0);
            var a=DebugWorldTools.SpawnWorker(w,6.6,0);
            TestWorlds.PlaceAt(w,a,6.6,0);
            w.Crew.StageBegin(a);
            TestWorlds.PlaceAt(w,w.Player,5.4,-8);
            var hit=MiningShape.Make(MiningShapeType.Square,20,1,540,-802,0,-1);
            var result=w.Mining.Strike(hit,w.Player.Gate,w.Player.Backpack,new StrikeResult(w.Defs.Materials.Count),true,true);
            Assert.Positive(result.Removed);
            w.OnStrikeCompleted(w.Player,hit,result);
            Assert.AreEqual(0,a.Motor.Y,.11);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>a.Motor.Y < -6,20));
            Assert.Greater(w.StageDeepMeters,8);
        }
    }
}
