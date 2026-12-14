using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Routes answered from older routes (the rest of an agent's own broken walk, a route another agent was given to or
    /// from the sale point): every step is a move of the graph as it is now, the route ends on the goal, and what no
    /// longer stands is not used.
    /// </summary>
    [StageRules]
    public class RouteReuseTests
    {
        private static GameWorld Mine()
        {
            GameWorld w = TestWorlds.New(777);
            DebugWorldTools.BuildTestMine(w, 9.0, 3);
            w.Nav.Refresh();
            return w;
        }

        private static WorkerAgent WorkerAt(GameWorld w, double x, double y)
        {
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, x, y);
            TestWorlds.PlaceAt(w, a, x, y);
            return a;
        }

        /// <summary>Solid ground in a rectangle (metres).</summary>
        private static void Fill(GameWorld w, double x0, double y0, double x1, double y1)
        {
            byte stone = w.Defs.Materials.IdOf("Stone");
            w.Terrain.BeginBatch();
            for (long y = DMath.CellOfMeters(y0); y < DMath.CellOfMeters(y1); y++)
            {
                for (long x = DMath.CellOfMeters(x0); x < DMath.CellOfMeters(x1); x++)
                {
                    w.Terrain.SetCell(x, y, stone);
                }
            }
            w.Terrain.EndBatch();
        }

        private static void Solve(GameWorld w, PathQuery q)
        {
            w.Paths.Submit(q);
            int guard = 0;
            while (!q.IsDone && guard++ < 100000)
            {
                w.Paths.Tick();
            }
            Assert.IsTrue(q.IsDone, "the query ends");
        }

        private static PathQuery NodeQuery(GameWorld w, Agent a, double gx, double gy)
        {
            int nx;
            int ny;
            Assert.IsTrue(w.FindStandNodeNear(gx, gy, out nx, out ny), "goal node near " + gx + "," + gy);
            PathQuery q = w.NewQuery(a, 6);
            q.Mode = GoalMode.Node;
            q.GoalNx = nx;
            q.GoalNy = ny;
            q.MaxNodes = 2000000;
            return q;
        }

        /// <summary>Every step of the answer is a move of the graph as it is now, from the query's start on.</summary>
        private static void AssertWalkable(GameWorld w, PathQuery q, string what)
        {
            Assert.AreEqual(QueryStatus.Succeeded, q.Status, what + " status " + q.FailReason);
            int fx = q.StartNx;
            int fy = q.StartNy;
            for (int i = 0; i < q.Steps.Count; i++)
            {
                PathStep st = q.Steps[i];
                Assert.IsTrue(w.Paths.StepExistsNow(q, fx, fy, st), what + " step " + i + " " + st + " from " + fx + "," + fy);
                fx = st.Nx;
                fy = st.Ny;
            }
            Assert.AreEqual(fx, q.EndNx, what + " end x");
            Assert.AreEqual(fy, q.EndNy, what + " end y");
        }

        // A floor step spans 10 cm and a back-wall step can span 20 cm.
        // Measure the actual broken gallery route rather than counting waypoints.
        private static double GalleryDistance(PathQuery q)
        {
            int x = q.StartNx, y = q.StartNy;
            double cells = 0;
            foreach (PathStep step in q.Steps)
            {
                int dx = step.Nx - x, dy = step.Ny - y;
                // The motor walks to the edge before it falls straight down.
                cells += step.Kind == StepKind.Fall
                    ? System.Math.Abs(dx) + System.Math.Abs(dy)
                    : System.Math.Sqrt(dx * dx + dy * dy);
                x = step.Nx;
                y = step.Ny;
            }
            return cells * WorldConstants.NavCellMeters;
        }

        [Test]
        public void TheRestOfABrokenWalkIsWalkedAgainAfterAShortWayBackOntoIt()
        {
            GameWorld w = Mine();
            WorkerAgent a = WorkerAt(w, -10.0, -6.0);
            PathQuery whole = NodeQuery(w, a, 30.0, -6.0);
            w.Paths.ClearCache();
            Solve(w, whole);
            AssertWalkable(w, whole, "whole");
            Assert.Greater(whole.Steps.Count, 100);
            // The agent walked 20 steps; then rock comes down on the next few.
            PathStep stood = whole.Steps[19];
            TestWorlds.PlaceAt(w, a, w.Nav.FootOf(stood.Nx, stood.Ny).x, w.Nav.FootOf(stood.Nx, stood.Ny).y);
            List<PathStep> rest = new List<PathStep>();
            for (int i = 20; i < whole.Steps.Count; i++)
            {
                rest.Add(whole.Steps[i]);
            }
            WorldPoint at = w.Nav.FootOf(whole.Steps[26].Nx, whole.Steps[26].Ny);
            Fill(w, at.x - 0.5, at.y, at.x + 0.5, at.y + 0.8);
            w.Nav.Refresh();
            Assert.IsFalse(w.Nav.IsValidNode(whole.Steps[26].Nx, whole.Steps[26].Ny), "the fall of rock took a node of the route");
            w.Paths.ClearCache();
            PathQuery again = NodeQuery(w, a, 30.0, -6.0);
            again.Join = rest;
            Solve(w, again);
            AssertWalkable(w, again, "joined");
            Assert.IsTrue(again.Joined, "answered from the rest of the walk");
            Assert.AreEqual(whole.EndNx, again.EndNx);
            Assert.AreEqual(whole.EndNy, again.EndNy);
            Assert.Less(again.Expanded, 400, "a short search, not a whole one");
            // The same request without the rest: a whole search, the same goal.
            w.Paths.ClearCache();
            PathQuery fresh = NodeQuery(w, a, 30.0, -6.0);
            Solve(w, fresh);
            AssertWalkable(w, fresh, "fresh");
            Assert.IsFalse(fresh.Joined);
            double joinedMeters = GalleryDistance(again), freshMeters = GalleryDistance(fresh);
            TestContext.WriteLine($"Repaired {joinedMeters:F3} m, fresh {freshMeters:F3} m");
            Assert.LessOrEqual(joinedMeters, freshMeters + 0.4, "the repaired route adds at most 40 cm");
        }

        [Test]
        public void AFastSpeedSlowsDownWhileRoutesWaitAndNeverBelowSpeedOne()
        {
            GameWorld w = Mine();
            WorkerAgent a = WorkerAt(w, -10.0, -6.0);
            Assert.AreEqual(1f, w.Paths.SpeedThrottle(10f), "nothing waits: the asked speed");
            PathQuery q = NodeQuery(w, a, 30.0, -6.0);
            w.Paths.ClearCache();
            w.Paths.Submit(q);
            Assert.IsFalse(q.IsDone);
            w.Paths.Now += 1.0;
            Assert.AreEqual(1f, w.Paths.SpeedThrottle(1f), "speed 1 is never slowed");
            float share = 1f;
            for (int i = 0; i < 40; i++)
            {
                float next = w.Paths.SpeedThrottle(10f);
                Assert.LessOrEqual(next, share, "slower while the query waits");
                share = next;
            }
            Assert.AreEqual(0.1f, share, 1e-4f, "never slower than speed 1");
            int guard = 0;
            while (!q.IsDone && guard++ < 100000)
            {
                w.Paths.Tick();
            }
            for (int i = 0; i < 60; i++)
            {
                share = w.Paths.SpeedThrottle(10f);
            }
            Assert.AreEqual(1f, share, "served: the asked speed again");
            w.Paths.SpeedThrottleOn = false;
            w.Paths.Submit(NodeQuery(w, a, 20.0, -6.0));
            w.Paths.Now += 5.0;
            Assert.AreEqual(1f, w.Paths.SpeedThrottle(10f), "switched off");
        }

        [Test]
        public void ARestThatNoLongerStandsIsNotUsed()
        {
            GameWorld w = Mine();
            WorkerAgent a = WorkerAt(w, -10.0, -6.0);
            PathQuery whole = NodeQuery(w, a, 30.0, -6.0);
            w.Paths.ClearCache();
            Solve(w, whole);
            List<PathStep> rest = new List<PathStep>(whole.Steps);
            // The gallery floor goes down by 60 cm from the agent to beyond the goal: no node of the old route stands.
            DebugWorldTools.Carve(w, -9.6, -6.6, 34.9, -6.0);
            w.Nav.Refresh();
            w.Paths.ClearCache();
            PathQuery again = NodeQuery(w, a, 30.0, -6.6);
            again.Join = rest;
            Solve(w, again);
            AssertWalkable(w, again, "after the floor went");
            Assert.IsFalse(again.Joined, "nothing of the old route was used");
        }

        [Test]
        public void ARouteToTheSalePointServesTheNextWorkerNearItsStart()
        {
            GameWorld w = Mine();
            WorkerAgent a = WorkerAt(w, -10.0, -18.0);
            WorkerAgent b = WorkerAt(w, -9.2, -18.0);
            w.Paths.ClearCache();
            PathQuery first = w.NewSalePointQuery(a, null, 7);
            first.MaxNodes = 2000000;
            Solve(w, first);
            AssertWalkable(w, first, "first");
            Assert.IsFalse(first.Joined, "nothing to share yet");
            PathQuery second = w.NewSalePointQuery(b, null, 7);
            second.MaxNodes = 2000000;
            Solve(w, second);
            AssertWalkable(w, second, "second");
            Assert.IsTrue(second.Joined, "the second worker walks the first one's route");
            Assert.IsTrue(second.GoalTest(second.EndNx, second.EndNy), "it ends on a sale point");
            Assert.Less(second.Expanded, 400);
            // Past its lifetime the route is not handed on: the next worker searches afresh.
            w.Paths.Now += w.Paths.MemoLifetime + 1.0;
            PathQuery late = w.NewSalePointQuery(b, null, 7);
            late.MaxNodes = 2000000;
            Solve(w, late);
            AssertWalkable(w, late, "late");
            Assert.IsFalse(late.Joined);
            // Switched off: no sharing.
            w.Paths.UseRouteMemo = false;
            PathQuery off = w.NewSalePointQuery(a, null, 7);
            off.MaxNodes = 2000000;
            Solve(w, off);
            Assert.IsFalse(off.Joined);
        }

        [Test]
        public void ARouteFromTheSalePointServesAWorkerGoingToAPlaceNearItsEnd()
        {
            GameWorld w = Mine();
            WorkerAgent a = WorkerAt(w, 23.0, -12.0);
            WorkerAgent b = WorkerAt(w, 23.4, -12.0);
            w.Paths.ClearCache();
            PathQuery first = NodeQuery(w, a, -10.0, -18.0);
            first.FromSale = true;
            Solve(w, first);
            AssertWalkable(w, first, "first");
            Assert.IsFalse(first.Joined);
            PathQuery second = NodeQuery(w, b, -8.6, -18.0);
            second.FromSale = true;
            Solve(w, second);
            AssertWalkable(w, second, "second");
            Assert.IsTrue(second.Joined, "most of the way is the first worker's route");
            Assert.AreEqual(second.GoalNx, second.EndNx, "it ends on its own goal, not the first worker's");
            Assert.AreEqual(second.GoalNy, second.EndNy);
            Assert.LessOrEqual(second.Steps.Count, first.Steps.Count + 10, "no long way round");
            // A worker that is not coming from the sale point is not given such a route.
            PathQuery other = NodeQuery(w, b, -8.6, -18.0);
            w.Paths.ClearCache();
            Solve(w, other);
            Assert.IsFalse(other.Joined);
        }
    }
}
