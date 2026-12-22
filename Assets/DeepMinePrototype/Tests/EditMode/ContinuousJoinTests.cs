using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class ContinuousJoinTests
    {
        private static GameWorld Shaft(bool open = true)
        {
            var w = new GameWorld(TestWorlds.Load(), 611, continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            TestWorlds.AddEmployee(w);
            w.StageNumber = 12;
            w.Rights.FloorCellY = w.StageFloorCellY;
            w.StageDeepCellX = 4000;
            w.StageDeepCellY = -76800;
            DebugWorldTools.Carve(w,39,-768.4,41,open ? -698 : -708);
            if (!open) DebugWorldTools.Carve(w,39,-702,41,-698);
            w.StagePostId = w.Facilities.Add(FacilityKind.Outpost,38.4,-700,1,0,0).id;
            for (int depth=712;depth<=768;depth+=4)
            {
                w.Nav.NodeOfFoot(40,-depth,out int x,out int y);
                Assert.IsTrue(w.Nav.IsValidNode(x,y));
                w.Crew.NoteWorkFront(x,y);
            }
            return w;
        }

        [Test]
        public void WalksTheRecordedShaftWithoutRelocatingOrDigging()
        {
            var w = Shaft();
            w.StartStage();
            var m = w.Player.Motor;
            Assert.AreEqual(-700,m.Y,.01);
            int placement = m.PlacementSerial;
            double walked = m.DistanceTravelled;
            Assert.AreEqual(1,w.Player.PendingCount);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.Player.PendingCount==0,65));
            Assert.LessOrEqual(m.Y,-767.9);
            Assert.Greater(m.DistanceTravelled-walked,67);
            Assert.AreEqual(placement,m.PlacementSerial);
            Assert.Zero(w.Player.LifetimeStrikes);
        }

        [Test]
        public void SolidSeparatorLeavesThePlayerAtThePost()
        {
            var w = Shaft(false);
            w.StartStage();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.Player.PendingCount==0,5));
            Assert.GreaterOrEqual(w.Player.Motor.Y,-702);
            Assert.Zero(w.Player.LifetimeStrikes);
        }

        [Test]
        public void GripAboveLiveMeltIsExcludedWithoutRemovingTheMelt()
        {
            var w = Shaft();
            // At most 25.6 m on the first leg. The deepest grip in that
            // range is still open, but the space just below it is hot.
            Assert.IsTrue(w.Terrain.SetCell(4000,-72450,w.Generator.MagmaMaterial));
            Assert.Greater(w.Magma.ActiveCount,0);
            w.Nav.NodeOfFoot(40,-724,out int x,out int y);
            Assert.IsTrue(w.Nav.IsValidNode(x,y));
            w.StartStage();
            Assert.NotNull(w.Player.Current);
            Assert.Greater(w.Player.Current.NodeY,y);
            Assert.AreEqual(w.Generator.MagmaMaterial,w.Terrain.GetMaterial(4000,-72450));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void KeysOrAnUpwardOrderTakeOverTheDescent(bool keys)
        {
            var w = Shaft();
            Assert.IsTrue(w.StartDispatch());
            Assert.IsTrue(w.JoinDispatch());
            var p = w.Player;
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.Motor.Y < -705,10));
            if (keys) p.SetClimbInput(1);
            else p.IssueMove(w,40,-702);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.Motor.Y > -703,8));
            if (keys) p.SetClimbInput(0);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.PendingCount==0,2));
        }

        [Test]
        public void FirstClickOverridesTheJoinAndANewPostDoesNotMoveThePlayer()
        {
            var w = Shaft();
            w.StartStage();
            var p = w.Player;
            var placement = p.Motor.PlacementSerial;
            Assert.IsTrue(p.Current.Automatic);
            Assert.NotNull(p.ClickMine(w,41.01,-699.8));
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.LifetimeStrikes>0,5));
            Assert.Greater(p.Motor.Y,-702);
            w.StageDeepCellY = w.StageFloorCellY;
            w.StageCleared = true;
            w.Tick(1f/60);
            Assert.AreEqual(13,w.StageNumber);
            Assert.AreEqual(placement,p.Motor.PlacementSerial);
            Assert.Greater(p.Motor.Y,-702);
        }

        [TestCase(-620,-700)]
        [TestCase(-750,-750)]
        public void OfficeReentryOnlyRestoresWorkingPositionsWithinTheNewStratum(int parked, int expected)
        {
            var w = Shaft();
            w.StartStage();
            w.Player.CancelAll(w);
            DebugWorldTools.Carve(w,39,parked-1,41,parked+1);
            TestWorlds.PlaceAt(w,w.Player,40,parked);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,2));
            var save = SaveSystem.Capture(w,new SettingsSave());
            w.StartStage();
            Assert.AreEqual(expected,w.Player.Motor.Y,.11);

            // Old saves could label a location high in the previous shaft
            // with the current depot's id even after leaving the office.
            if (parked != expected)
            {
                save.cargoRun.parkedPost = save.stagePost;
                save.cargoRun.hasParking = true;
            }
            var restored = new GameWorld(TestWorlds.Load(),611,continuousMining:true);
            restored.Terrain.UseBackgroundThreads = false;
            restored.NewGame();
            SaveSystem.Apply(restored,save);
            restored.StartStage();
            Assert.AreEqual(expected,restored.Player.Motor.Y,.11);
        }
    }
}
