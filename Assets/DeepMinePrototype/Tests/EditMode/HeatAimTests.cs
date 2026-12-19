using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class HeatAimTests
    {
        private static GameWorld OpenSeam()
        {
            var w = new GameWorld(TestWorlds.Load(),2165,continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            w.RestoreStage(8,false,4000,-32700,0);
            w.StartStage();
            DebugWorldTools.Carve(w,38,-327,42,-323);
            // A narrow rock lip between two patches of exposed melt.
            for (int x=3960; x<=4040; ++x)
            {
                if (x!=4000) w.Terrain.ReplaceCell(x,-32701,w.Generator.MagmaMaterial);
                w.Terrain.ReplaceCell(x,-32702,w.Generator.MagmaMaterial);
            }
            TestWorlds.PlaceAt(w,w.Player,40,-326.5);
            Assert.Greater(w.Magma.ActiveCount,0);
            Assert.IsFalse(w.Magma.Reaches(w.Player.Motor.X,w.Player.Motor.Y));
            return w;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BlockedMiningApproachUsesTheExposedRimInsteadOfWaitingAtThePool(bool queued)
        {
            var w=OpenSeam();
            var p=w.Player;
            Assert.IsTrue(StageDigAim.IsTarget(w,p,4000,-32701));
            var placement=p.Motor.PlacementSerial;
            long hits=p.LifetimeStrikes;
            // Include a queued target picked before the heat was observed.
            var cmd=queued ? p.EnqueueAimedMine(4000,-32701,40,-327.01) :
                p.ClickMine(w,40,-327.01,10);
            Assert.NotNull(cmd);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.PendingCount==0,6));
            Assert.AreEqual(0,w.Magma.PlayerLosses);
            Assert.AreEqual(placement,p.Motor.PlacementSerial);
            Assert.AreEqual(hits,p.LifetimeStrikes);
            Assert.GreaterOrEqual(p.Motor.Y,-326.51);
            Assert.Greater(System.Math.Abs(p.Motor.X-40),.7);
            Assert.IsTrue(w.Terrain.IsSolid(4000,-32701));
        }

        [Test]
        public void AirClickCannotProjectAnAutomaticWalkOntoTheHotFloor()
        {
            var w=OpenSeam();
            w.Player.IssueMove(w,40,-327);
            TestWorlds.Run(w,.5f);
            Assert.AreEqual(0,w.Player.PendingCount);
            Assert.AreEqual(0,w.Magma.PlayerLosses);
            Assert.GreaterOrEqual(w.Player.Motor.Y,-326.51);
        }

        [Test]
        public void ActualContactAtTheSameSeamStillForcesAnOfficeReturn()
        {
            var w=OpenSeam();
            TestWorlds.PlaceAt(w,w.Player,40,-327);
            Assert.IsTrue(w.Magma.Reaches(w.Player.Motor.X,w.Player.Motor.Y));
            w.Magma.Tick(w.Clock.SimTime);
            Assert.AreEqual(1,w.Magma.PlayerLosses);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.AreEqual(StageEnd.Collapsed,w.LastStageEnd);
        }
    }
}
