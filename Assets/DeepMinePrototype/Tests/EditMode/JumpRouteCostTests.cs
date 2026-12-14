using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Two planner questions left open by WP5 (BACKLOG): a jump edge is priced as walking its length, not as its air time,
    /// and a "no jumps" route used to be searched flat. Times here are measured by walking the routes, not read from path costs.
    /// </summary>
    [BareGround]
    public class JumpRouteCostTests
    {
        /// <summary>Jumps left the game (dug space is climbed on its back wall); the jump code is kept, and tested, with them on.</summary>
        [SetUp]
        public void JumpEdgesOn()
        {
            JumpKit.EdgesOn(true);
        }

        [TearDown]
        public void JumpEdgesOff()
        {
            JumpKit.EdgesOn(false);
        }

        private const double F = JumpKit.F;
        private const int R = JumpKit.R;
        private const float Dt = JumpKit.Dt;

        private static int NodeAt(double footX)
        {
            return JumpKit.Col(footX) - 2;
        }

        private struct Trip
        {
            public bool Arrived;
            public double Seconds;
            public double Planned;
            public int Takeoffs;
            public int Replans;
            public int Fails;
            public double Waited;
            public double Air;
        }

        /// <summary>
        /// Walks from startX to the goal node with or without jumps, as an owner would (a new route when the motor reports
        /// Broken). Seconds is sim time; Planned is the first route's cost; Waited is time spent waiting at an edge.
        /// </summary>
        private static Trip Walk(GameWorld w, WorkerAgent a, double startX, int gx, int gy, bool jumps)
        {
            Trip t = new Trip();
            TestWorlds.PlaceAt(w, a, startX, F);
            a.Motor.LandDebt = 0.0;
            a.Motor.NoJumpUntil = jumps ? double.NegativeInfinity : double.PositiveInfinity;
            w.Paths.ClearCache();
            int takeoffs = a.Motor.Takeoffs;
            int fails = a.Motor.PlannedJumpFails;
            double t0 = w.Clock.SimTime;
            PathQuery q = JumpKit.Plan(w, a, gx, gy);
            if (q.Status != QueryStatus.Succeeded)
            { return t; }
            t.Planned = q.CostSeconds;
            a.Motor.SetPath(w, a, q.Steps);
            for (int i = 0; i < 3600; i++)
            {
                w.Tick(Dt);
                if (a.Motor.JumpWaiting)
                {
                    t.Waited += Dt;
                }
                if (a.Motor.Airborne)
                {
                    t.Air += Dt;
                    continue;
                }
                if (a.Motor.Broken)
                {
                    a.Motor.Broken = false;
                    t.Replans++;
                    q = JumpKit.Plan(w, a, gx, gy);
                    if (q.Status != QueryStatus.Succeeded)
                    { break; }
                    a.Motor.SetPath(w, a, q.Steps);
                    continue;
                }
                if (JumpKit.AtGoal(a, gx, gy))
                {
                    t.Arrived = true;
                    break;
                }
            }
            t.Seconds = w.Clock.SimTime - t0;
            t.Takeoffs = a.Motor.Takeoffs - takeoffs;
            t.Fails = a.Motor.PlannedJumpFails - fails;
            return t;
        }

        private static GameWorld CostMap(int map, out double goalX, out int goalY)
        {
            GameWorld w;
            goalY = R;
            if (map == 3)
            {
                // Floor raised by 0.4 m from x = 70 on.
                w = TestWorlds.NewWithoutCaves(4242);
                DebugWorldTools.Carve(w, 60.0, F, 70.0, F + 6.0);
                DebugWorldTools.Carve(w, 70.0, F + 0.4, 90.0, F + 6.0);
                goalX = 71.0;
                goalY = R + 4;
            }
            else
            {
                w = JumpKit.Hall(4242, 60.0, 90.0, 6.0);
                if (map == 2)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        DebugWorldTools.Carve(w, 70.0 + 1.6 * k, F - 0.4, 70.6 + 1.6 * k, F);
                    }
                    goalX = 70.0 + 3.2 + 0.6 + 1.0;
                }
                else
                {
                    double width = map == 0 ? 0.6 : 1.2;
                    DebugWorldTools.Carve(w, 70.0, F - 0.4, 70.0 + width, F);
                    goalX = 70.0 + width + 1.0;
                }
            }
            w.Nav.Refresh();
            return w;
        }

        [Test]
        public void TheRouteWithAJumpIsNeverMuchSlowerThanTheWalkAround()
        {
            // The acceptance test of the walk-equivalent jump price (a jump edge costs what walking its length costs):
            // accepted only if the planner never prefers a jump route more than 10 % slower in real time than walking round.
            // The cheapest walks around a jump the graph can offer (a jump edge exists only where there is no Walk move):
            //   0: one pit 0.4 m deep, 0.6 m wide      1: the same pit 1.2 m wide
            //   2: three 0.6 m pits one landing apart   3: a 0.4 m ledge up
            // each with the slowest, the fastest hired and the fastest geared walker (1.111, 2.5, 3.125 m/s; climbing 0.6 x)
            // and an empty, a 75 % and a full bag. Start 1 m before, goal 1 m behind: nothing dilutes the comparison.
            // Measured 12-06 (runs/wl3b_gp_1, wl3b_gp_2): 1 of 36 cases is over the limit (map 2, 3.125 m/s, 75 % bag:
            // 3.383 s against 3.033 s, x 1.115), so the price is NOT accepted as it is. Two causes were seen: a loaded
            // band's flight is shorter and slower than the edge's walking length (ledges, chained pits), and on map 2 the
            // cluster search returned jump routes that its own price puts above the flat no-jump route. A per-band flat
            // surcharge was tried and taken out again: it did not move the case and made a slow full-bag walker walk
            // round a pit it jumps faster (7.27 s -> 7.90 s). Open: BACKLOG WP5 jump price.
            float[] walk = { 1.1111111f, 2.5f, 3.125f };
            double[] load = { 0.0, 0.75, 1.0 };
            int jumped = 0;
            int cases = 0;
            int over = 0;
            int dearer = 0;
            double worst = 0.0;
            string worstCase = "none";
            string firstOver = null;
            for (int map = 0; map < 4; map++)
            {
                double goalX;
                int goalY;
                GameWorld w = CostMap(map, out goalX, out goalY);
                WorkerAgent a = JumpKit.Worker(w, 69.0, 0.0);
                for (int s = 0; s < walk.Length; s++)
                {
                    for (int l = 0; l < load.Length; l++)
                    {
                        a.WalkSpeed = walk[s];
                        a.ClimbSpeed = walk[s] * 0.6f;
                        a.Backpack.MassGrams = (long)Math.Round(a.Backpack.CapacityGrams * load[l]);
                        Trip with = Walk(w, a, 69.0, NodeAt(goalX), goalY, true);
                        Trip without = Walk(w, a, 69.0, NodeAt(goalX), goalY, false);
                        string name = "map " + map + ", walk " + walk[s].ToString("0.000") + " m/s, load " + load[l].ToString("0.00");
                        TestContext.WriteLine(name + ": with jumps " + with.Seconds.ToString("0.000") + " s (planned " + with.Planned.ToString("0.000") + ", take-offs " + with.Takeoffs + ", air " + with.Air.ToString("0.000") + ", waited " + with.Waited.ToString("0.000") + ", replans " + with.Replans + ", failed jumps " + with.Fails + "), without " + (without.Arrived ? without.Seconds.ToString("0.000") : "no route") + " s (planned " + without.Planned.ToString("0.000") + ")");
                        Assert.IsTrue(with.Arrived, "arrived with jumps allowed, " + name);
                        Assert.AreEqual(0, without.Takeoffs, "control: the no-jump route has no take-off, " + name);
                        cases++;
                        if (with.Takeoffs == 0)
                        { continue; }
                        jumped++;
                        if (!without.Arrived)
                        {
                            // No way round at all: the jump is the only route, nothing to compare.
                            continue;
                        }
                        if (with.Planned > without.Planned * 1.001 + 1e-3)
                        {
                            // The search with jumps returned a route its own price puts above the no-jump route.
                            dearer++;
                        }
                        double ratio = with.Seconds / without.Seconds;
                        if (ratio > worst)
                        {
                            worst = ratio;
                            worstCase = name;
                        }
                        if (with.Seconds > without.Seconds * 1.10 + Dt)
                        {
                            over++;
                            if (firstOver == null)
                            {
                                firstOver = name + ": " + with.Seconds.ToString("0.000") + " s against " + without.Seconds.ToString("0.000") + " s";
                            }
                        }
                    }
                }
            }
            string summary = "cases " + cases + ", with a jump " + jumped + ", more than 10 % slower than the walk round " + over + ", worst jump / walk time " + worst.ToString("0.000") + " (" + worstCase + "), jump routes priced above the no-jump route " + dearer;
            TestContext.WriteLine(summary);
            Assert.GreaterOrEqual(jumped, 12, "setup: the maps offer jumps to most walkers");
            Assert.AreEqual(0, over, "the planner chose a jump route more than 10 % slower than walking round: " + firstOver + " [" + summary + "]");
        }

        [Test]
        public void AFarGoalWithoutJumpsIsSearchedThroughTheClustersWithJumpsMasked()
        {
            // WP5 fallback. Two levels, 336 m apart: an upper hall (x 60..200, floor -14 m), 50 stairs of 0.2 m down over
            // 25 m, a lower hall (x 225..400, floor -24 m). A "no jumps" route used to be searched flat and ran into the node
            // limit on a far goal; it now goes through the cluster graph with every jump move masked.
            GameWorld w = TwoLevels();
            WorkerAgent a = JumpKit.Worker(w, 62.0, 0.0);
            int gx = NodeAt(398.0);
            int gy = R - 100;
            long fallbacks = w.Paths.JumpFallbacks;
            PathQuery warm = NoJumps(w, a, gx, gy, 2000000, true);
            Assert.AreEqual(QueryStatus.Succeeded, warm.Status, "reason " + warm.FailReason);
            warm = NoJumps(w, a, gx, gy, 2000000, true);
            Assert.AreEqual(QueryStatus.Succeeded, warm.Status);
            Assert.IsTrue(warm.UsedHierarchy, "a far no-jump route is a cluster search");
            int hier = warm.Expanded;
            // By hand: at least the 336 m walked at 1.111 m/s = 302.4 s; the stairs add at most a few seconds of steps.
            Assert.GreaterOrEqual(warm.CostSeconds, 302.0f);
            Assert.LessOrEqual(warm.CostSeconds, 1.2f * 302.4f);
            PathQuery flat = NoJumps(w, a, gx, gy, 2000000, false);
            Assert.AreEqual(QueryStatus.Succeeded, flat.Status);
            Assert.IsFalse(flat.UsedHierarchy);
            int flatNodes = flat.Expanded;
            TestContext.WriteLine("336 m, two levels, no jumps: flat " + flatNodes + " nodes, cluster search (warm) " + hier + " nodes");
            Assert.Greater(flatNodes, 2 * hier + 10, "setup: the flat search costs more than twice the cluster search");
            // A limit between the two: the flat search (the old way) would run out; the cluster search does not, and no
            // route with jumps is asked for.
            int limit = (flatNodes + hier) / 2;
            PathQuery q = NoJumps(w, a, gx, gy, limit, true);
            Assert.AreEqual(QueryStatus.Succeeded, q.Status, "the far goal does not fail (reason " + q.FailReason + ")");
            Assert.IsTrue(q.UsedHierarchy);
            Assert.IsFalse(q.JumpFallback, "no second search");
            Assert.IsFalse(q.AllowJumps);
            Assert.AreEqual(gx, q.EndNx);
            Assert.AreEqual(gy, q.EndNy);
            Assert.AreEqual(fallbacks, w.Paths.JumpFallbacks);
            // The same through the frame-sliced queue.
            PathQuery sliced = w.NewQuery(a, 0);
            sliced.Mode = GoalMode.Node;
            sliced.GoalNx = gx;
            sliced.GoalNy = gy;
            sliced.MaxNodes = limit;
            sliced.AllowJumps = false;
            w.Paths.ClearCache();
            w.Paths.Submit(sliced);
            for (int i = 0; i < 5000 && !sliced.IsDone; i++)
            {
                w.Paths.Tick();
            }
            Assert.AreEqual(QueryStatus.Succeeded, sliced.Status, "sliced (reason " + sliced.FailReason + ")");
            Assert.IsFalse(sliced.JumpFallback);
            Assert.AreEqual(q.Steps.Count, sliced.Steps.Count, "both ways give the same route");
            Assert.AreEqual(0, w.Paths.ActiveCount, "nothing is left in the queue");
            // Masked: a 1 m pit, 3 m deep, in the lower hall. With jumps the route jumps it; without, it climbs through it.
            DebugWorldTools.Carve(w, 300.0, F - 13.0, 301.0, F - 10.0);
            w.Nav.Refresh();
            PathQuery jumping = JumpKit.Plan(w, a, gx, gy, true);
            Assert.AreEqual(QueryStatus.Succeeded, jumping.Status);
            Assert.GreaterOrEqual(JumpKit.Jumps(jumping.Steps), 1, "setup: the ordinary route jumps the pit");
            PathQuery masked = NoJumps(w, a, gx, gy, 2000000, true);
            Assert.AreEqual(QueryStatus.Succeeded, masked.Status, "reason " + masked.FailReason);
            Assert.IsTrue(masked.UsedHierarchy);
            Assert.AreEqual(0, JumpKit.Jumps(masked.Steps), "no jump move in a no-jump route");
            Assert.Greater(masked.CostSeconds, jumping.CostSeconds, "the way through the pit costs more than the jump");
            // Bounded: a limit no search can meet fails once more with jumps, then with the reason; not a third time.
            PathQuery tiny = NoJumps(w, a, gx, gy, 3, true);
            Assert.AreEqual(QueryStatus.Failed, tiny.Status);
            Assert.AreEqual("search_limit", tiny.FailReason, "the failure names its reason");
            Assert.IsTrue(tiny.JumpFallback);
            Assert.AreEqual(fallbacks + 1, w.Paths.JumpFallbacks, "once per query");
        }

        private static PathQuery NoJumps(GameWorld w, Agent a, int gx, int gy, int maxNodes, bool hierarchy)
        {
            PathQuery q = w.NewQuery(a, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = maxNodes;
            q.AllowJumps = false;
            q.AllowHierarchy = hierarchy;
            w.Paths.HierarchyMinNav = 0;
            w.Paths.ClearCache();
            w.Paths.RunImmediate(q);
            return q;
        }

        private static GameWorld TwoLevels()
        {
            GameWorld w = JumpKit.Hall(4242, 60.0, 200.0, 3.0);
            for (int i = 0; i < 50; i++)
            {
                double floor = Math.Round(F - 0.2 * (i + 1), 1);
                DebugWorldTools.Carve(w, 200.0 + 0.5 * i, floor, 200.0 + 0.5 * (i + 1), floor + 3.0);
            }
            DebugWorldTools.Carve(w, 225.0, F - 10.0, 400.0, F - 7.0);
            w.Nav.Refresh();
            return w;
        }
    }
}
