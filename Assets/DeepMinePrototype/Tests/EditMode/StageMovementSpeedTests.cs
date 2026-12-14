using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public class StageMovementSpeedTests
    {
        private static GameWorld NewMine(bool previous)
        {
            GameDefinitions defs = TestWorlds.Load();
            if (previous) defs.Balance.stage.movementSpeedFactor = 1f;
            var w = new GameWorld(defs, 777);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            return w;
        }

        // Measure only travel, from handing a solved route to the motor to arrival.
        private static double Travel(bool crew, bool climb, bool previous, int clockRate)
        {
            GameWorld w = NewMine(previous);
            DebugWorldTools.Carve(w, 39, -4, 50, -.3);
            Agent a = w.Player;
            if (crew)
            {
                WorkerAgent worker = DebugWorldTools.SpawnWorker(w, 40.1, -4);
                worker.Resume.moveKmh = w.Defs.Recruitment.moveKmhMin;
                w.ApplyWorkerStats(worker);
                a = worker;
            }
            TestWorlds.PlaceAt(w, a, 40.1, -4);
            PathQuery q = w.NewQuery(a, 6);
            q.Mode = GoalMode.Node;
            q.GoalNx = q.StartNx + (climb ? 0 : 80);
            q.GoalNy = q.StartNy + (climb ? 24 : 0);
            w.Paths.Submit(q);
            for (int i = 0; !q.IsDone && i < 1000; i++) w.Paths.Tick();
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            AgentMotor motor = a.Motor;
            motor.SetPath(w, a, q.Steps);
            // As in GameBootstrap.RunFixedSteps, game speed changes how many
            // fixed ticks are consumed per real frame, not the size of a tick.
            const float frame = GameBootstrap.SimStep;
            int frames = 0;
            while (!motor.Arrived && !motor.Broken && frames < 900)
            {
                for (int tick = 0; tick < clockRate && !motor.Arrived && !motor.Broken; tick++)
                {
                    w.Clock.AdvanceExact(frame);
                    motor.Update(w, a, frame);
                }
                frames++;
            }
            Assert.IsTrue(motor.Arrived);
            Assert.AreEqual(q.GoalNx, motor.Nx);
            Assert.AreEqual(q.GoalNy, motor.Ny);
            return frames * (double)frame;
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void OneTimesMatchesThePreviousFourTimes(bool crew, bool climb)
        {
            double oldOne = Travel(crew, climb, true, 1);
            double oldFour = Travel(crew, climb, true, 4);
            double newOne = Travel(crew, climb, false, 1);
            double newFour = Travel(crew, climb, false, 4);
            TestContext.WriteLine($"{(crew ? "Worker" : "Player")} {(climb ? "climb 2.4m" : "walk 8m")}: old x1 {oldOne:F3}s, old x4 {oldFour:F3}s, new x1 {newOne:F3}s, new x4 {newFour:F3}s");
            Assert.AreEqual(oldOne / 4, newOne, GameBootstrap.SimStep);
            Assert.AreEqual(oldFour, newOne, GameBootstrap.SimStep);
            Assert.AreEqual(newOne / 4, newFour, GameBootstrap.SimStep);
        }

        [Test]
        public void ApplyingStatsAndRestoringASavePreserveTheRollAndApplyPaceOnce()
        {
            GameWorld old = NewMine(true);
            WorkerAgent worker = DebugWorldTools.SpawnWorker(old, 2, 0);
            old.Upgrades.SetLevel("player.moveSpeed", 5);
            old.Upgrades.SetLevel("crew.moveSpeed", 4);
            old.ApplyAllStats();
            float roll = worker.Resume.moveKmh;
            GameWorld w = NewMine(false);
            Assert.AreEqual(1f, w.Clock.SpeedMultiplier);
            Assert.AreEqual(4.444f, w.Player.WalkSpeed, .0001f);
            SaveSystem.Apply(w, SaveSystem.Capture(old, null));
            w.ApplyAllStats();
            WorkerAgent current = w.Crew.Workers[0];
            Assert.AreEqual(roll, current.Resume.moveKmh);
            Assert.AreEqual(old.Player.WalkSpeed * 4, w.Player.WalkSpeed, .0001f);
            Assert.AreEqual(old.Player.ClimbSpeed * 4, w.Player.ClimbSpeed, .0001f);
            Assert.AreEqual(worker.WalkSpeed * 4, current.WalkSpeed, .0001f);
            Assert.AreEqual(worker.ClimbSpeed * 4, current.ClimbSpeed, .0001f);
            Assert.AreEqual(current.WalkSpeed, w.PreviewHire(current.Resume).WalkSpeedMps);
            Assert.AreEqual(old.Player.MineRate, w.Player.MineRate);
            Assert.AreEqual(worker.MineRate, current.MineRate);
        }
    }
}
