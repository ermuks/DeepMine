using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// A character held only by the ceiling over its head (right under a facility foundation, say) with an open shaft
    /// below must actually drop when its path says so. The planner counts the ceiling as a hold and plans a fall; the
    /// motor used to "land" on that same held node at once, give up the path and get the same path again, forever.
    /// </summary>
    public class CeilingDropTests
    {
        [Test]
        public void MyMinerUnderACeilingDropsToTheShaftFloor()
        {
            GameWorld w = TestWorlds.New();
            // A shaft 1 m wide with solid ground above it from y = -1.0 and a floor at y = -6.
            DebugWorldTools.Carve(w, 8.0, -6.0, 9.0, -1.0);
            PlayerAgent p = w.Player;
            TestWorlds.PlaceAt(w, p, 8.5, -2.2);
            NavFlags start = w.Nav.Flags(p.Motor.Nx, p.Motor.Ny);
            Assert.AreNotEqual(0, (int)(start & NavFlags.Support), "the start is held (the ceiling touches the head)");
            // The back wall of dug space holds every row below as well: my miner climbs down instead of dropping.
            Assert.AreNotEqual(0, (int)(w.Nav.Flags(p.Motor.Nx, p.Motor.Ny - 1) & NavFlags.Support), "the back wall holds the row below");
            p.IssueMove(w, 8.5, -6.0);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.Y < -5.5 && p.Motor.Mode == MotorMode.Idle, 8f, 1f / 30f), "my miner reached the shaft floor (at " + p.Motor.Y + ", " + p.Motor.Mode + ")");
        }

        [Test]
        public void AWorkerUnderTheCampFoundationKeepsWorking()
        {
            GameWorld w = TestWorlds.New();
            Facility hq = w.Facilities.HQ;
            // A shaft under the camp: the foundation (0.6 m of ground under the building) is its ceiling.
            DebugWorldTools.Carve(w, hq.x - 0.5, -8.0, hq.x + 0.5, -0.6);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, hq.x, -1.8);
            TestWorlds.PlaceAt(w, a, hq.x, -1.8);
            long cells = a.LifetimeCellsMined;
            TestWorlds.Run(w, 30f, 1f / 30f);
            // It may work the walls from where it hangs; what matters is that it keeps working instead of replanning in place.
            Assert.Greater(a.LifetimeCellsMined, cells + 10, "the worker kept mining (a base worker strikes about one cell a swing) (" + a.State + "/" + a.Motor.Mode + " at " + a.Motor.Y + ")");
        }
    }
}
