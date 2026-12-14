using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// Shared set-up for the route-jump tests (WP5, design Logs/Overhaul_v5/design/wp5_ai_jump.md).
    /// Numbers worked out by hand from the jump model (design jump.md sections 5 and 6), not read back from the code:
    ///   body 0.4 m wide (4 nav columns), node = left column of the box, foot x = (node + 2) x 0.1 m;
    ///   empty-bag flat jump D = 2.0 m in T = 0.6388766 s, apex 0.5 m; with load multiplier m: D = 2.0 m^2
    ///   (m 0.9 -> 1.62 m, m 0.8 -> 1.28 m); load 0 % and 50 % -> m 1.0, 75 % -> 0.9, 100 % -> 0.8;
    ///   a gap of G columns is crossed from the last edge node when the landing box keeps 0.05 m of floor:
    ///   10 D + 2.5 >= G  ->  widest gap 2.2 m (m 1.0), 1.8 m (m 0.9), 1.5 m (m 0.8);
    ///   h metres of head room (h below the apex) scale speed and time by sqrt(h / apex): every load then flies the same
    ///   0.1 m -> 0.4 m and (m 1.0, 0.9) 0.4 m -> 1.6 m;
    ///   one full jump is R = (2.0 - 1.3 w T) / (0.3 w) = 3.2315349 s of hop debt at w = 1.1111111 m/s, two fit.
    /// </summary>
    internal static class JumpKit
    {
        /// <summary>Route jumps for the worlds made from now on (off in the game, Balance.aiJumpEdges).</summary>
        public static void EdgesOn(bool on)
        {
            TestWorlds.JumpEdges = on;
        }

        public const float Dt = 1f / 60f;
        public const double F = -14.0;
        public const int R = -140;
        public const double Walk = 1.1111111;
        public const double FlatT = 0.6388765650;
        public const double RFull = 3.2315349;

        /// <summary>A hall from x0 to x1, floor at -14 m, this high. Everything in it is cut on 0.1 m boundaries.</summary>
        public static GameWorld Hall(ulong seed, double x0, double x1, double height)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(seed);
            DebugWorldTools.Carve(w, x0, F, x1, F + height);
            w.Nav.Refresh();
            return w;
        }

        /// <summary>A pit 3 m deep in the hall floor: deeper than a route jump may land (1 m), so it is a gap, not a step.</summary>
        public static void Gap(GameWorld w, double x, double width)
        {
            DebugWorldTools.Carve(w, x, F - 3.0, x + width, F);
            w.Nav.Refresh();
        }

        public static int Col(double x)
        {
            return (int)Math.Round(x * 10.0);
        }

        /// <summary>A zero from a counter that does not count proves nothing: such a run is reported as inconclusive.</summary>
        private static object gcSink;

        /// <summary>GC.Alloc samples on this thread while the action runs (the byte counter of the runtime reads 0 in the editor).</summary>
        public static int GcSamples(Action action)
        {
            UnityEngine.Profiling.Recorder rec = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            rec.enabled = false;
            rec.FilterToCurrentThread();
            rec.enabled = true;
            try
            {
                action();
            }
            finally
            {
                rec.enabled = false;
                rec.CollectFromAllThreads();
            }
            return rec.sampleBlockCount;
        }

        /// <summary>A zero only counts when the same counter sees one small object.</summary>
        public static void RequireAllocationCounter()
        {
            int seen = GcSamples(() => { gcSink = new byte[64]; });
            if (seen < 1 || gcSink == null)
            {
                Assert.Inconclusive("BLOCKED: the GC.Alloc recorder did not see a 64-byte array");
            }
        }

        public static WorkerAgent Worker(GameWorld w, double x, double loadRatio)
        {
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, x, F);
            w.Crew.StopWork(a, true);
            a.WalkSpeed = 1.1111111f;
            a.ClimbSpeed = 0.6666667f;
            TestWorlds.PlaceAt(w, a, x, F);
            a.Backpack.MassGrams = (long)Math.Round(a.Backpack.CapacityGrams * loadRatio);
            Assert.AreEqual(x, a.Motor.X, 1e-9, "setup: worker foot x");
            Assert.AreEqual(F, a.Motor.Y, 1e-9, "setup: worker foot y");
            return a;
        }

        public static PathQuery Plan(GameWorld w, Agent a, int gx, int gy)
        {
            PathQuery q = w.NewQuery(a, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = 2000000;
            w.Paths.RunImmediate(q);
            return q;
        }

        public static PathQuery Plan(GameWorld w, Agent a, int gx, int gy, bool hierarchy)
        {
            PathQuery q = w.NewQuery(a, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = 2000000;
            q.AllowHierarchy = hierarchy;
            w.Paths.HierarchyMinNav = 0;
            w.Paths.ClearCache();
            w.Paths.RunImmediate(q);
            return q;
        }

        public static int Jumps(List<PathStep> steps)
        {
            int n = 0;
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].Kind == StepKind.Jump)
                {
                    n++;
                }
            }
            return n;
        }

        public static bool AtGoal(Agent a, int gx, int gy)
        {
            return a.Motor.Mode == MotorMode.Idle && a.Motor.Nx == gx && a.Motor.Ny == gy;
        }

        /// <summary>
        /// What an owner does (CrewManager, PlayerAgent): hand over a route, and when the motor reports Broken on the
        /// ground, ask for a new one from where the agent stands. Returns true once the agent stands on the goal node.
        /// </summary>
        public static bool Drive(GameWorld w, Agent a, int gx, int gy, float maxSeconds, Action tick, out int replans)
        {
            replans = 0;
            PathQuery q = Plan(w, a, gx, gy);
            if (q.Status != QueryStatus.Succeeded)
            { return false; }
            a.Motor.SetPath(w, a, q.Steps);
            int steps = (int)Math.Ceiling(maxSeconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                w.Tick(Dt);
                if (tick != null)
                {
                    tick();
                }
                if (a.Motor.Airborne)
                { continue; }
                if (a.Motor.Broken)
                {
                    a.Motor.Broken = false;
                    replans++;
                    q = Plan(w, a, gx, gy);
                    if (q.Status != QueryStatus.Succeeded)
                    { return false; }
                    a.Motor.SetPath(w, a, q.Steps);
                    continue;
                }
                if (AtGoal(a, gx, gy))
                { return true; }
            }
            return false;
        }
    }

    /// <summary>Where the path graph offers a jump, for which load bands, and what it costs the planners (WP5 requirements 1, 2, 7).</summary>
    [BareGround]
    public class AiJumpEdgeTests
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

        private static byte Mask(GameWorld w, int x, int y, int d, out int tx, out int ty)
        {
            return NavJumps.EdgeMask(w.Nav, w.Engine, x, y, d, out tx, out ty);
        }

        [Test]
        public void GapTableByLoad()
        {
            // Six pits in one hall. From the last edge node e (box: one column on the rim) the landing box of an empty
            // agent is columns e+20..e+23; the far floor starts at column e+1+G. By hand (kit comment):
            //   G (m)   0.5  1.0  1.5  2.0  2.3  2.5
            //   m 1.0    Y    Y    Y    Y    N    N     (2.0 m: box keeps 3 columns; 2.3 m: 0 columns)
            //   m 0.9    Y    Y    Y    N    N    N     (1.62 m flight, widest 1.8 m)
            //   m 0.8    Y    Y    Y    N    N    N     (1.28 m flight, 1.5 m keeps 0.08 m of floor)
            // Edge mask = bands that land (Light 1, Medium 2, Heavy 4): 7 7 7 1 0 0. The edge ends on the empty-bag
            // landing node e+20.
            GameWorld w = JumpKit.Hall(4242, 60.0, 140.0, 6.0);
            double[] gap = { 0.5, 1.0, 1.5, 2.0, 2.3, 2.5 };
            double[] at = { 70.0, 80.0, 90.0, 100.0, 110.0, 120.0 };
            byte[] mask = { 7, 7, 7, 1, 0, 0 };
            double[] ratio = { 0.0, 0.5, 0.75, 1.0 };
            double[] mul = { 1.0, 1.0, 0.9, 0.8 };
            bool[,] can =
            {
                { true, true, true, true, false, false },
                { true, true, true, true, false, false },
                { true, true, true, false, false, false },
                { true, true, true, false, false, false }
            };
            for (int i = 0; i < gap.Length; i++)
            {
                JumpKit.Gap(w, at[i], gap[i]);
            }
            for (int i = 0; i < gap.Length; i++)
            {
                int e = JumpKit.Col(at[i]) - 1;
                int tx;
                int ty;
                Assert.AreEqual(mask[i], Mask(w, e, R, 1, out tx, out ty), "edge mask, " + gap[i] + " m gap to the right");
                if (mask[i] != 0)
                {
                    Assert.AreEqual(e + 20, tx, "the edge ends on the empty-bag landing node, " + gap[i] + " m");
                    Assert.AreEqual(R, ty);
                }
                // The same gap from its far side, jumping left: the last edge node there has its box on columns f-3..f.
                int f = JumpKit.Col(at[i] + gap[i]);
                Assert.AreEqual(mask[i], Mask(w, f - 3, R, -1, out tx, out ty), "edge mask, " + gap[i] + " m gap to the left");
                if (mask[i] != 0)
                {
                    Assert.AreEqual(f - 3 - 20, tx, "mirror landing node, " + gap[i] + " m");
                    Assert.AreEqual(R, ty);
                }
                for (int k = 0; k < ratio.Length; k++)
                {
                    double m = JumpPhysics.MultiplierOfRatio(ratio[k]);
                    Assert.AreEqual(mul[k], m, 1e-12, "multiplier at load " + ratio[k]);
                    JumpResult r;
                    bool ok = NavJumps.Feasible(w.Nav, w.Nav.Jumps, e, R, 1, m, out r);
                    Assert.AreEqual(can[k, i], ok, "load " + ratio[k] + " over " + gap[i] + " m");
                    if (ok)
                    {
                        Assert.AreEqual(at[i] + 0.1 + 2.0 * m * m, r.LandX, 1e-6, "landing foot: take-off foot + 2.0 m^2, load " + ratio[k] + ", gap " + gap[i]);
                        Assert.AreEqual(F, r.LandY, 1e-9);
                    }
                }
                // One node back from the rim the floor goes on: no jump is even looked at there.
                Assert.AreEqual(0, Mask(w, e - 1, R, 1, out tx, out ty), "a node with a Walk move ahead has no jump edge");
            }
        }

        [Test]
        public void LedgeTable()
        {
            // Floors raised by 0.4 m, 0.3 m and 0.5 m at x = 70, 100, 130; the agent stands against the riser
            // (node = riser column - 4). Design jump.md 6.3, "adjacent" column:
            //   0.4 m: m 1.0 lands 0.894 m ahead, m 0.9 lands 0.180 m ahead, m 0.8 comes down where it stood -> mask 3
            //   0.3 m: walked (step-up move) -> no jump edge, not even looked at
            //   0.5 m: equals the apex, never reached -> no edge
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, F, 70.0, F + 6.0);
            DebugWorldTools.Carve(w, 70.0, F + 0.4, 80.0, F + 6.0);
            DebugWorldTools.Carve(w, 90.0, F, 100.0, F + 6.0);
            DebugWorldTools.Carve(w, 100.0, F + 0.3, 110.0, F + 6.0);
            DebugWorldTools.Carve(w, 120.0, F, 130.0, F + 6.0);
            DebugWorldTools.Carve(w, 130.0, F + 0.5, 140.0, F + 6.0);
            w.Nav.Refresh();
            JumpEdgeRules rules = w.Nav.Jumps;
            int tx;
            int ty;
            Assert.AreEqual(3, Mask(w, 696, R, 1, out tx, out ty), "0.4 m ledge: empty and 75 % bags, not a full one");
            Assert.AreEqual(R + 4, ty, "the edge ends on the ledge");
            JumpResult r;
            Assert.IsTrue(NavJumps.Feasible(w.Nav, rules, 696, R, 1, 1.0, out r), "0.4 m ledge, m 1.0");
            Assert.AreEqual(69.8 + 0.894, r.LandX, 2e-3, "0.4 m ledge, m 1.0: 0.894 m ahead");
            Assert.AreEqual(F + 0.4, r.LandY, 1e-9);
            Assert.AreEqual(r.LandNx, tx, "the edge ends on the empty-bag landing node");
            Assert.IsTrue(NavJumps.Feasible(w.Nav, rules, 696, R, 1, 0.9, out r), "0.4 m ledge, m 0.9");
            Assert.AreEqual(69.8 + 0.180, r.LandX, 2e-3, "0.4 m ledge, m 0.9: 0.180 m ahead");
            Assert.IsFalse(NavJumps.Feasible(w.Nav, rules, 696, R, 1, 0.8, out r), "0.4 m ledge, m 0.8: not reached");
            long looked = rules.Looked;
            Assert.AreEqual(0, Mask(w, 996, R, 1, out tx, out ty), "0.3 m step is walked");
            Assert.AreEqual(looked, rules.Looked, "a side with a Walk move is not looked at for jumps");
            Assert.AreEqual(0, Mask(w, 1296, R, 1, out tx, out ty), "0.5 m ledge: no edge");
            for (int k = 0; k < 3; k++)
            {
                Assert.IsFalse(NavJumps.Feasible(w.Nav, rules, 1296, R, 1, 1.0 - 0.1 * k, out r), "0.5 m ledge is out of reach at any load");
            }
        }

        [Test]
        public void HeadroomTable()
        {
            // Tunnels of height C with pits in the floor (kit comment for the scaling):
            //   C 1.2 m: no open row above the head                       -> no jump at all (0.5 m gap: mask 0)
            //   C 1.3 m: 0.1 m of head room, every load flies 0.4 m       -> 0.5 m gap: mask 7, landing node e+4; 1.0 m gap: 0
            //   C 1.6 m: 0.4 m of head room, m 1.0 and 0.9 fly 1.6 m,
            //            m 0.8 its own 1.28 m (apex 0.32 m fits)          -> 1.0 m gap: mask 7, landing node e+16; 2.0 m gap: 0
            //   C 1.8 m: full jump                                        -> 2.0 m gap: mask 1 (empty bag only)
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, F, 76.0, F + 1.2);
            DebugWorldTools.Carve(w, 80.0, F, 96.0, F + 1.3);
            DebugWorldTools.Carve(w, 100.0, F, 118.0, F + 1.6);
            DebugWorldTools.Carve(w, 120.0, F, 138.0, F + 1.8);
            JumpKit.Gap(w, 66.0, 0.5);
            JumpKit.Gap(w, 85.0, 0.5);
            JumpKit.Gap(w, 90.0, 1.0);
            JumpKit.Gap(w, 105.0, 1.0);
            JumpKit.Gap(w, 111.0, 2.0);
            JumpKit.Gap(w, 127.0, 2.0);
            JumpEdgeRules rules = w.Nav.Jumps;
            int tx;
            int ty;
            JumpResult r;
            Assert.AreEqual(0, Mask(w, 659, R, 1, out tx, out ty), "1.2 m tunnel: no jump edge");
            for (int k = 0; k < 3; k++)
            {
                Assert.IsFalse(NavJumps.Feasible(w.Nav, rules, 659, R, 1, 1.0 - 0.1 * k, out r), "1.2 m tunnel: no jump at any load");
            }
            Assert.AreEqual(7, Mask(w, 849, R, 1, out tx, out ty), "1.3 m tunnel, 0.5 m gap: the 0.4 m hop crosses it at every load");
            Assert.AreEqual(849 + 4, tx);
            Assert.AreEqual(R, ty);
            Assert.IsTrue(NavJumps.Feasible(w.Nav, rules, 849, R, 1, 0.8, out r));
            Assert.AreEqual(85.1 + 0.4, r.LandX, 1e-4, "1.3 m tunnel: a full bag hops the same 0.4 m");
            Assert.IsFalse(r.HitCeiling, "the hop is cut to the head room, it does not bump");
            Assert.AreEqual(0, Mask(w, 899, R, 1, out tx, out ty), "1.3 m tunnel, 1.0 m gap: out of reach");
            Assert.AreEqual(7, Mask(w, 1049, R, 1, out tx, out ty), "1.6 m tunnel, 1.0 m gap");
            Assert.AreEqual(1049 + 16, tx);
            Assert.IsTrue(NavJumps.Feasible(w.Nav, rules, 1049, R, 1, 1.0, out r));
            Assert.AreEqual(105.1 + 1.6, r.LandX, 1e-4, "1.6 m tunnel: an empty bag flies 1.6 m");
            Assert.IsTrue(NavJumps.Feasible(w.Nav, rules, 1049, R, 1, 0.8, out r));
            Assert.AreEqual(105.1 + 1.28, r.LandX, 1e-6, "1.6 m tunnel: a full bag's 0.32 m apex is not cut");
            Assert.AreEqual(0, Mask(w, 1109, R, 1, out tx, out ty), "1.6 m tunnel, 2.0 m gap: 1.6 m is not enough");
            Assert.AreEqual(1, Mask(w, 1269, R, 1, out tx, out ty), "1.8 m tunnel, 2.0 m gap: empty bag only");
            Assert.AreEqual(1269 + 20, tx);
        }

        private static PathQuery OnFoot(GameWorld w, Agent a, int gx, int gy, bool hierarchy)
        {
            PathQuery q = w.NewQuery(a, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = 2000000;
            q.AllowHierarchy = hierarchy;
            w.Paths.HierarchyMinNav = 0;
            w.Paths.ClearCache();
            w.Paths.RunImmediate(q);
            return q;
        }

        [Test]
        public void BothPlannersUseTheSameEdgesPerLoadBand()
        {
            // Pits of 2.0 m (x 70) and 1.0 m (x 90). An empty agent jumps both, a full one only the second; whichever
            // planner runs, the route costs the same and every step is a legal move of that band's graph.
            GameWorld w = JumpKit.Hall(4242, 60.0, 140.0, 6.0);
            JumpKit.Gap(w, 70.0, 2.0);
            JumpKit.Gap(w, 90.0, 1.0);
            WorkerAgent light = JumpKit.Worker(w, 62.0, 0.0);
            WorkerAgent heavy = JumpKit.Worker(w, 62.0, 1.0);
            int goal = 1300;
            for (int pass = 0; pass < 2; pass++)
            {
                WorkerAgent a = pass == 0 ? light : heavy;
                PathQuery flat = JumpKit.Plan(w, a, goal, R, false);
                PathQuery hier = JumpKit.Plan(w, a, goal, R, true);
                Assert.AreEqual(QueryStatus.Succeeded, flat.Status);
                Assert.AreEqual(QueryStatus.Succeeded, hier.Status);
                Assert.IsTrue(hier.UsedHierarchy);
                Assert.IsFalse(flat.UsedHierarchy);
                Assert.AreEqual(pass == 0 ? LoadClass.Light : LoadClass.Heavy, flat.JumpClass);
                Assert.AreEqual(pass == 0 ? 2 : 1, JumpKit.Jumps(flat.Steps), "jumps on the flat route, pass " + pass);
                Assert.AreEqual(pass == 0 ? 2 : 1, JumpKit.Jumps(hier.Steps), "jumps on the hierarchical route, pass " + pass);
                Assert.AreEqual(flat.CostSeconds, hier.CostSeconds, 1e-3 + flat.CostSeconds * 1e-4, "same cost from both planners, pass " + pass);
                HierarchyTests.AssertValidPath(w, flat);
                HierarchyTests.AssertValidPath(w, hier);
            }
            // A jump costs what walking its length would: the empty route is node 618 to node 1300 = 682 columns =
            // 68.2 m at 1.1111111 m/s = 61.38 s, exactly as if the pits were not there.
            PathQuery cost = JumpKit.Plan(w, light, goal, R, false);
            Assert.AreEqual(68.2 / JumpKit.Walk, cost.CostSeconds, 0.05, "walk-equivalent jump cost");
        }

        [Test]
        public void EdgesFollowTerrainChangesInAnotherCluster()
        {
            // The take-off node 699 is in cluster columns 672..703; the pit is widened from 1.0 m to 2.5 m by digging
            // columns 710..724, which lie in the next cluster (704..735). The take-off cluster is not touched by the
            // ordinary "one column aside" rule: only the jump read registry can tell it to rebuild.
            GameWorld w = JumpKit.Hall(4242, 60.0, 140.0, 6.0);
            JumpKit.Gap(w, 70.0, 1.0);
            WorkerAgent a = JumpKit.Worker(w, 65.0, 0.0);
            w.Paths.HierarchyMinNav = 0;
            PathQuery q = JumpKit.Plan(w, a, 858, R);
            Assert.IsTrue(q.UsedHierarchy);
            Assert.AreEqual(1, JumpKit.Jumps(q.Steps), "1.0 m pit is jumped");
            long builds = w.Hierarchy.ClusterBuilds;
            DebugWorldTools.Carve(w, 71.0, F - 3.0, 72.5, F);
            w.Nav.Refresh();
            PathQuery hier = JumpKit.Plan(w, a, 858, R);
            Assert.IsTrue(hier.UsedHierarchy);
            Assert.AreEqual(QueryStatus.Succeeded, hier.Status);
            Assert.AreEqual(0, JumpKit.Jumps(hier.Steps), "2.5 m pit: the cached cluster no longer offers the jump");
            Assert.Greater(w.Hierarchy.ClusterBuilds, builds, "clusters were rebuilt, not the whole graph thrown away");
            PathQuery flat = JumpKit.Plan(w, a, 858, R, false);
            Assert.AreEqual(flat.CostSeconds, hier.CostSeconds, 1e-3 + flat.CostSeconds * 1e-4);
            HierarchyTests.AssertValidPath(w, hier);
        }

        /// <summary>A 30 m corridor going down in steps of 0.1 / 0.2 / 0.3 m every 2 m, with a hall at each end. No pit, no ledge above 0.3 m.</summary>
        private static GameWorld Stairs(ulong seed, out int topNode, out int topRow, out int bottomNode, out int bottomRow)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(seed);
            double floor = F;
            int tenths = 0;
            DebugWorldTools.Carve(w, 50.0, floor, 60.0, F + 6.0);
            for (int i = 0; i < 15; i++)
            {
                tenths += i % 3 + 1;
                floor = (R - tenths) / 10.0;
                DebugWorldTools.Carve(w, 60.0 + 2.0 * i, floor, 62.0 + 2.0 * i, F + 6.0);
            }
            DebugWorldTools.Carve(w, 90.0, floor, 100.0, F + 6.0);
            w.Nav.Refresh();
            topNode = 520;
            topRow = R;
            bottomNode = 980;
            // 5 rounds of 0.1 + 0.2 + 0.3 m = 3.0 m below the top floor.
            bottomRow = R - 30;
            return w;
        }

        private static string Text(PathQuery q)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(q.Status).Append(' ').Append(BitConverter.DoubleToInt64Bits(q.CostSeconds)).Append(' ').Append(q.Expanded).Append(':');
            for (int i = 0; i < q.Steps.Count; i++)
            {
                PathStep s = q.Steps[i];
                sb.Append((int)s.Kind).Append(',').Append(s.Nx).Append(',').Append(s.Ny).Append(';');
            }
            return sb.ToString();
        }

        [Test]
        public void StairsHaveNoJumpEdgesAndRoutesAreByteIdentical()
        {
            // Requirement: on a map without jump edges the routes are exactly the old ones. Two worlds from one seed, one
            // with the jump rules, one without (the graph of before WP5): every route, cost and expansion count is equal
            // bit for bit, down and up the stairs, flat and hierarchical. Design jump.md R.3: 0.1-0.3 m steps down are
            // never jumped.
            int tn;
            int tr;
            int bn;
            int br;
            GameWorld on = Stairs(777, out tn, out tr, out bn, out br);
            GameWorld off = Stairs(777, out tn, out tr, out bn, out br);
            off.Nav.Jumps = null;
            Assert.IsNotNull(on.Nav.Jumps, "the game world carries jump rules");
            WorkerAgent a = DebugWorldTools.SpawnWorker(on, 52.2, F);
            WorkerAgent b = DebugWorldTools.SpawnWorker(off, 52.2, F);
            int routes = 0;
            for (int dir = 0; dir < 2; dir++)
            {
                for (int h = 0; h < 2; h++)
                {
                    for (int load = 0; load < 2; load++)
                    {
                        a.Backpack.MassGrams = load == 0 ? 0 : a.Backpack.CapacityGrams;
                        b.Backpack.MassGrams = a.Backpack.MassGrams;
                        TestWorlds.PlaceAt(on, a, dir == 0 ? 52.2 : 98.2, dir == 0 ? F : F - 3.0);
                        TestWorlds.PlaceAt(off, b, dir == 0 ? 52.2 : 98.2, dir == 0 ? F : F - 3.0);
                        Assert.AreEqual(a.Motor.Nx, b.Motor.Nx);
                        Assert.AreEqual(a.Motor.Ny, b.Motor.Ny);
                        Assert.AreEqual(dir == 0 ? tr : br, a.Motor.Ny, "setup: start row");
                        PathQuery qa = JumpKit.Plan(on, a, dir == 0 ? bn : tn, dir == 0 ? br : tr, h == 1);
                        PathQuery qb = JumpKit.Plan(off, b, dir == 0 ? bn : tn, dir == 0 ? br : tr, h == 1);
                        Assert.AreEqual(QueryStatus.Succeeded, qa.Status, "route " + dir + "/" + h);
                        Assert.AreEqual(h == 1, qa.UsedHierarchy);
                        Assert.AreEqual(0, JumpKit.Jumps(qa.Steps), "no Jump step on stairs");
                        Assert.AreEqual(Text(qb), Text(qa), "route, cost bits and expansions, dir " + dir + " hierarchy " + h + " load " + load);
                        routes++;
                    }
                }
            }
            Assert.AreEqual(8, routes);
            Assert.AreEqual(0L, on.Nav.Jumps.Emitted, "no jump edge anywhere on this map");
            Assert.AreEqual(0L, on.Nav.Jumps.Traces, "and not one flight was traced to find that out");
        }

        private static double Workload(GameWorld w, WorkerAgent a, int tn, int tr, int bn, int br, out long expanded)
        {
            w.Hierarchy.Clear();
            w.Paths.ClearCache();
            expanded = 0;
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < 24; i++)
            {
                bool down = (i & 1) == 0;
                TestWorlds.PlaceAt(w, a, down ? 52.2 : 98.2, down ? F : F - 3.0);
                PathQuery q = w.NewQuery(a, 0);
                q.Mode = GoalMode.Node;
                q.GoalNx = down ? bn : tn;
                q.GoalNy = down ? br : tr;
                q.MaxNodes = 2000000;
                q.AllowHierarchy = i % 4 >= 2;
                w.Paths.ClearCache();
                w.Paths.RunImmediate(q);
                expanded += q.Expanded;
            }
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds;
        }

        [Test]
        public void PathCostWithoutJumpEdgesIsUnchanged()
        {
            // Micro-measurement (not an A-B-B-A frame benchmark): 24 end-to-end routes on the stairs, half flat and half
            // hierarchical with the cluster cache cleared first, with the jump rules on and off, 7 rounds each in
            // on-off-off-on order, best round compared. The work itself must be identical (same expansions); the time
            // bound is generous because this PC is noisy.
            int tn;
            int tr;
            int bn;
            int br;
            GameWorld w = Stairs(778, out tn, out tr, out bn, out br);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 52.2, F);
            JumpEdgeRules rules = w.Nav.Jumps;
            long expOn = 0;
            long expOff = 0;
            double bestOn = double.MaxValue;
            double bestOff = double.MaxValue;
            Workload(w, a, tn, tr, bn, br, out expOn);
            for (int round = 0; round < 7; round++)
            {
                bool onFirst = (round & 1) == 0;
                for (int k = 0; k < 2; k++)
                {
                    bool on = (k == 0) == onFirst;
                    rules.Enabled = on;
                    long exp;
                    double ms = Workload(w, a, tn, tr, bn, br, out exp);
                    if (on)
                    {
                        bestOn = Math.Min(bestOn, ms);
                        expOn = exp;
                    }
                    else
                    {
                        bestOff = Math.Min(bestOff, ms);
                        expOff = exp;
                    }
                }
            }
            rules.Enabled = true;
            UnityEngine.Debug.Log("WP5 path micro-measurement (stairs, 24 routes): jump rules on " + bestOn.ToString("F3") + " ms, off " + bestOff.ToString("F3") + " ms, ratio " + (bestOn / bestOff).ToString("F3") + ", expansions " + expOn + " / " + expOff + ", jump looks " + rules.Looked + ", traces " + rules.Traces);
            Assert.AreEqual(expOff, expOn, "the searches do exactly the same work with and without the jump rules");
            Assert.AreEqual(0L, rules.Traces, "no flight is traced on a map without gaps or ledges");
            Assert.LessOrEqual(bestOn, bestOff * 1.5 + 1.0, "path time with the jump rules on, against off (generous bound)");
        }

        [Test]
        public void JumpEdgeLooksAllocateNothing()
        {
            GameWorld w = JumpKit.Hall(4242, 60.0, 140.0, 6.0);
            JumpKit.Gap(w, 70.0, 1.0);
            JumpKit.Gap(w, 80.0, 2.0);
            JumpKit.Gap(w, 90.0, 2.5);
            int[] nodes = { 699, 799, 899, 707, 650, 602 };
            int tx;
            int ty;
            long sum = 0;
            for (int i = 0; i < 200; i++)
            {
                sum += Mask(w, nodes[i % nodes.Length], R, (i & 1) == 0 ? 1 : -1, out tx, out ty);
                sum += NavJumps.EdgeExists(w.Nav, w.Engine, 699, R, 719, R, LoadClass.Heavy) ? 1 : 0;
            }
            long traces = w.Nav.Jumps.Traces;
            Action looks = () =>
            {
                int ax;
                int ay;
                for (int i = 0; i < 6000; i++)
                {
                    sum += Mask(w, nodes[i % nodes.Length], R, (i & 1) == 0 ? 1 : -1, out ax, out ay);
                    sum += NavJumps.EdgeExists(w.Nav, w.Engine, 699, R, 719, R, LoadClass.Heavy) ? 1 : 0;
                }
            };
            Action again = () =>
            {
                int ax;
                int ay;
                sum += Mask(w, 707, R, -1, out ax, out ay);
                sum += Mask(w, 799, R, 1, out ax, out ay);
            };
            JumpKit.RequireAllocationCounter();
            int samples = JumpKit.GcSamples(looks);
            Assert.Greater(sum, 0L);
            Assert.AreEqual(traces, w.Nav.Jumps.Traces, "traced answers are kept: the measured loop flew nothing again");
            Assert.AreEqual(0, samples, "GC.Alloc samples in 12,000 edge looks");
            // The traces themselves (the cache dropped by a terrain change, flown again) allocate nothing either.
            DebugWorldTools.Carve(w, 95.0, F - 1.0, 95.5, F);
            w.Nav.Refresh();
            sum += Mask(w, 899, R, 1, out tx, out ty);
            DebugWorldTools.Carve(w, 69.0, F - 0.1, 69.5, F);
            DebugWorldTools.Carve(w, 79.0, F - 0.1, 79.5, F);
            w.Nav.Refresh();
            long drops = w.Nav.Jumps.CacheDrops;
            Assert.Greater(drops, 0L, "digging near the pits dropped the traced answers there");
            samples = JumpKit.GcSamples(again);
            Assert.Greater(w.Nav.Jumps.Traces, traces, "flown again after the change");
            Assert.AreEqual(0, samples, "GC.Alloc samples when re-tracing after a terrain change");
        }
    }

    /// <summary>Following a route with Jump steps: workers and my miner's right-click route (WP5 requirements 3, 4, 5, 6, 8).</summary>
    [BareGround]
    public class AiJumpRouteTests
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

        private const float Dt = JumpKit.Dt;
        private const double F = JumpKit.F;
        private const int R = JumpKit.R;

        private static GameWorld OnePit(double width)
        {
            GameWorld w = JumpKit.Hall(4242, 60.0, 100.0, 6.0);
            JumpKit.Gap(w, 70.0, width);
            return w;
        }

        [Test]
        public void WorkerJumpsThePitWithItsRealLoad()
        {
            // 1.0 m pit at x 70..71, take-off node 699 (foot 70.1), route edge to node 719 (foot 72.1).
            //   empty bag: lands on 72.1 = 70.1 + 2.0
            //   full bag (m 0.8): lands on 71.38 = 70.1 + 1.28, then walks the 0.72 m to node 719 and on to the goal
            // Both arrive, one take-off each, nothing breaks.
            double[] ratio = { 0.0, 1.0 };
            double[] land = { 72.1, 71.38 };
            for (int k = 0; k < 2; k++)
            {
                GameWorld w = OnePit(1.0);
                WorkerAgent a = JumpKit.Worker(w, 65.0, ratio[k]);
                PathQuery q = JumpKit.Plan(w, a, 758, R);
                Assert.AreEqual(QueryStatus.Succeeded, q.Status);
                Assert.AreEqual(1, JumpKit.Jumps(q.Steps));
                int j = 0;
                while (q.Steps[j].Kind != StepKind.Jump)
                {
                    j++;
                }
                Assert.AreEqual(699, q.Steps[j - 1].Nx, "the step before the jump is the take-off node");
                Assert.AreEqual(719, q.Steps[j].Nx, "the jump step names the landing node");
                Assert.AreEqual(R, q.Steps[j].Ny);
                bool sawPlanned = false;
                bool sawHasPath = true;
                int replans;
                bool there = JumpKit.Drive(w, a, 758, R, 40f, () =>
                {
                    if (a.Motor.Mode == MotorMode.Jumping)
                    {
                        sawPlanned |= a.Motor.PlannedJumpActive;
                        sawHasPath &= a.Motor.HasPath;
                        Assert.AreEqual(699, a.Motor.Nx, "in flight the node is the take-off node");
                    }
                }, out replans);
                Assert.IsTrue(there, "arrived, load " + ratio[k]);
                Assert.IsTrue(sawPlanned, "the jump was the route's");
                Assert.IsTrue(sawHasPath, "a route jump counts as having a path (the owner does not replan in flight)");
                Assert.AreEqual(0, replans);
                Assert.AreEqual(1, a.Motor.Takeoffs);
                Assert.AreEqual(1, a.Motor.Landings);
                Assert.AreEqual(0, a.Motor.PlannedJumpFails);
                Assert.AreEqual(70.1, a.Motor.Jump.StartX, 1e-9, "take-off from the node's foot");
                Assert.AreEqual(land[k], a.Motor.Jump.LandX, 1e-6, "landing foot, load " + ratio[k]);
                Assert.AreEqual(75.8 + 0.2, a.Motor.X, 1e-9, "stands on the goal node");
            }
        }

        [Test]
        public void HopDebtAppliesToRouteJumps()
        {
            // Three 1.0 m pits at x 70, 73, 76: every landing (take-off foot + 2.0) is 1.0 m of floor before the next
            // take-off foot, 0.9 s of walking at 1.1111111 m/s. Hop rule (capacity 2): jumps 1 and 2 are full at once.
            // At the third edge the debt is 2 R - 0.9 - 0.9 = 4.66307 s, a full jump needs it at R = 3.23153 or less:
            // 1.43154 s to pay, standing pays 1.3 / 0.3 = 4.3333 s per second -> 0.33036 s of waiting. A sub-step is
            // 1/60 s, so the take-off comes 0.3304..0.3471 s after reaching the edge.
            //   t2 - t1 = T + 0.9 = 1.53888 s;  t3 - t2 = T + 0.9 + wait = 1.8692..1.8859 s
            GameWorld w = JumpKit.Hall(4242, 60.0, 100.0, 6.0);
            JumpKit.Gap(w, 70.0, 1.0);
            JumpKit.Gap(w, 73.0, 1.0);
            JumpKit.Gap(w, 76.0, 1.0);
            WorkerAgent a = JumpKit.Worker(w, 66.0, 0.0);
            double[] takeoff = new double[4];
            double[] landX = new double[4];
            double[] landAt = new double[4];
            double[] startX = new double[4];
            int seen = 0;
            bool waited = false;
            int replans;
            bool there = JumpKit.Drive(w, a, 858, R, 40f, () =>
            {
                waited |= a.Motor.JumpWaiting;
                if (a.Motor.Takeoffs > seen && seen < 3)
                {
                    takeoff[seen] = a.Motor.TakeoffAt;
                    startX[seen] = a.Motor.Jump.StartX;
                    seen = a.Motor.Takeoffs;
                }
                if (a.Motor.Landings > 0 && a.Motor.Landings <= 3 && a.Motor.Mode != MotorMode.Jumping)
                {
                    landX[a.Motor.Landings - 1] = a.Motor.Jump.LandX;
                    landAt[a.Motor.Landings - 1] = a.Motor.LandAt;
                }
            }, out replans);
            Assert.IsTrue(there);
            UnityEngine.Debug.Log("WP5 hop debt: take-offs " + takeoff[0].ToString("F5") + " / " + takeoff[1].ToString("F5") + " / " + takeoff[2].ToString("F5")
                + ", landings " + landAt[0].ToString("F5") + " / " + landAt[1].ToString("F5") + " / " + landAt[2].ToString("F5")
                + ", take-off x " + startX[0].ToString("F5") + " / " + startX[1].ToString("F5") + " / " + startX[2].ToString("F5")
                + ", landing x " + landX[0].ToString("F5") + " / " + landX[1].ToString("F5") + " / " + landX[2].ToString("F5"));
            Assert.AreEqual(1.1111111f, a.WalkSpeed, "setup: the worker kept the walking speed the numbers assume");
            Assert.AreEqual(3, a.Motor.Takeoffs);
            Assert.AreEqual(0, replans, "two pits in a row and a wait: never Broken");
            Assert.AreEqual(0, a.Motor.PlannedJumpFails);
            Assert.AreEqual(72.1, landX[0], 1e-6, "three full jumps: none is a 0.71 m hop into the pit");
            Assert.AreEqual(75.1, landX[1], 1e-6);
            Assert.AreEqual(78.1, landX[2], 1e-6);
            // Take-off and landing instants are exact inside a sub-step (the rest of the sub-step is flown or walked on).
            Assert.AreEqual(JumpKit.FlatT + 0.9, takeoff[1] - takeoff[0], 2e-3, "second jump at once");
            Assert.AreEqual(takeoff[0] + JumpKit.FlatT, landAt[0], 1e-6, "LandAt is take-off + flight time");
            double third = takeoff[2] - takeoff[1] - JumpKit.FlatT - 0.9;
            Assert.GreaterOrEqual(third, 0.3303, "third jump waits for the hop rule");
            Assert.LessOrEqual(third, 0.3304 + 1.0 / 60.0 + 2e-3, "and not longer than the rule plus one sub-step");
            Assert.IsTrue(waited, "the wait is visible to the view (JumpWaiting)");
        }

        [Test]
        public void NewRouteInMidAirWaitsForTheLanding()
        {
            // Requirement 3: a route handed over in flight changes nothing until the feet are down. Twin worlds; in one the
            // owner sets a new route (from the node the motor reports in flight = the take-off node) halfway through the
            // jump. The flight is the same to the last bit, the landing is where the first route planned it, the new
            // route does not start there -> Broken on the ground -> planned again from the landing -> arrives.
            GameWorld w1 = OnePit(1.0);
            GameWorld w2 = OnePit(1.0);
            WorkerAgent a1 = JumpKit.Worker(w1, 65.0, 0.0);
            WorkerAgent a2 = JumpKit.Worker(w2, 65.0, 0.0);
            PathQuery q1 = JumpKit.Plan(w1, a1, 758, R);
            PathQuery q2 = JumpKit.Plan(w2, a2, 758, R);
            a1.Motor.SetPath(w1, a1, q1.Steps);
            a2.Motor.SetPath(w2, a2, q2.Steps);
            bool handed = false;
            int flying = 0;
            for (int i = 0; i < 1200 && a1.Motor.Landings == 0; i++)
            {
                w1.Tick(Dt);
                w2.Tick(Dt);
                if (a2.Motor.Mode == MotorMode.Jumping)
                {
                    flying++;
                    if (flying == 10 && !handed)
                    {
                        PathQuery other = JumpKit.Plan(w2, a2, 620, R);
                        Assert.AreEqual(QueryStatus.Succeeded, other.Status);
                        a2.Motor.SetPath(w2, a2, other.Steps);
                        handed = true;
                        Assert.AreEqual(MotorMode.Jumping, a2.Motor.Mode, "still in the air");
                        Assert.IsFalse(a2.Motor.PlannedJumpActive, "the old plan no longer owns the flight");
                    }
                }
                if (a1.Motor.Mode == MotorMode.Jumping || a2.Motor.Mode == MotorMode.Jumping)
                {
                    Assert.AreEqual(a1.Motor.Mode, a2.Motor.Mode, "both in the air, tick " + i);
                    Assert.AreEqual(a1.Motor.X, a2.Motor.X, 0.0, "same flight, tick " + i);
                    Assert.AreEqual(a1.Motor.Y, a2.Motor.Y, 0.0, "same flight, tick " + i);
                }
            }
            Assert.AreEqual(a1.Motor.Jump.LandX, a2.Motor.Jump.LandX, 0.0, "same landing");
            Assert.AreEqual(a1.Motor.LandAt, a2.Motor.LandAt, 0.0, "at the same instant");
            Assert.IsTrue(handed);
            Assert.AreEqual(1, a2.Motor.Landings);
            Assert.AreEqual(72.1, a2.Motor.X, 1e-6, "landed where the jump was going");
            Assert.AreEqual(719, a2.Motor.Nx);
            Assert.IsTrue(a2.Motor.Broken, "the route handed over in flight does not start at the landing: Broken, not followed");
            Assert.AreEqual(MotorMode.Idle, a2.Motor.Mode);
            a2.Motor.Broken = false;
            int replans;
            Assert.IsTrue(JumpKit.Drive(w2, a2, 620, R, 40f, null, out replans), "planned again from the landing: back over the pit to x 62");
            Assert.AreEqual(2, a2.Motor.Takeoffs);
        }

        [Test]
        public void TerrainRemovedUnderTheLandingDuringFlight()
        {
            // While the worker is in the air the floor beyond the pit (x 71..74) is dug 0.5 m down. The flight goes on
            // over live terrain: it comes down on the new floor at -14.5 m, not on the planned row -> the route ends with
            // Broken (never a pretend landing), the owner plans again and the worker walks/climbs out and arrives.
            GameWorld w = OnePit(1.0);
            WorkerAgent a = JumpKit.Worker(w, 65.0, 0.0);
            bool dug = false;
            double landY = double.NaN;
            int replans;
            bool there = JumpKit.Drive(w, a, 858, R, 60f, () =>
            {
                if (!dug && a.Motor.Mode == MotorMode.Jumping && a.Motor.Jump.T > 0.2)
                {
                    DebugWorldTools.Carve(w, 71.0, F - 0.5, 74.0, F);
                    dug = true;
                }
                if (dug && double.IsNaN(landY) && a.Motor.Landings == 1)
                {
                    landY = a.Motor.Jump.LandY;
                }
            }, out replans);
            Assert.IsTrue(dug);
            Assert.AreEqual(F - 0.5, landY, 1e-9, "landed on the floor that is there now");
            Assert.AreEqual(1, a.Motor.PlannedJumpFails, "the landing was off the plan");
            Assert.AreEqual(1, replans, "one new route from the landing");
            Assert.AreEqual(0, a.Motor.EmbeddedCount);
            Assert.IsTrue(there, "not stuck: arrived at x 86");
        }

        [Test]
        public void TerrainChangedWhileWaitingAtTheEdge()
        {
            // The worker reaches the edge owing hop debt (5.0 s at arrival: a full jump needs 3.2315 or less -> 0.408 s
            // of waiting). During the wait the pit is widened to 2.5 m. When the wait is over the flight is traced again
            // from the real foot: it no longer lands -> no take-off, Broken, new route (down and up the pit), arrival.
            GameWorld w = OnePit(1.0);
            WorkerAgent a = JumpKit.Worker(w, 69.0, 0.0);
            a.Motor.LandAt = w.Clock.SimTime;
            a.Motor.LandX = a.Motor.X;
            a.Motor.LandDebt = 5.0 + 1.1 / JumpKit.Walk;
            bool widened = false;
            int replans;
            bool there = JumpKit.Drive(w, a, 858, R, 90f, () =>
            {
                if (!widened && a.Motor.JumpWaiting)
                {
                    DebugWorldTools.Carve(w, 71.0, F - 3.0, 72.5, F);
                    widened = true;
                }
            }, out replans);
            Assert.IsTrue(widened, "the worker waited at the edge");
            Assert.AreEqual(0, a.Motor.Takeoffs, "no jump into a pit that grew");
            Assert.AreEqual(1, a.Motor.PlannedJumpFails);
            Assert.AreEqual(1, replans);
            Assert.IsTrue(there, "arrived the long way");
            Assert.IsTrue(double.IsNegativeInfinity(a.Motor.NoJumpUntil), "one failure on changed ground does not switch jumps off");
        }

        [Test]
        public void WaitAtTheEdgeTimesOut()
        {
            // Bad data guard: a debt that never runs down in time (1000 s). The worker waits 8 s (aiJumpWaitTimeoutSeconds)
            // at the edge, gives the route up, is planned the same jump again, waits 8 s again; the second failure at
            // the same node within 30 s switches jumps off for 30 s, and the third route goes down and up the pit.
            GameWorld w = OnePit(1.0);
            Assert.AreEqual(8f, w.Defs.Balance.aiJumpWaitTimeoutSeconds);
            WorkerAgent a = JumpKit.Worker(w, 69.0, 0.0);
            a.Motor.LandAt = w.Clock.SimTime;
            a.Motor.LandX = a.Motor.X;
            a.Motor.LandDebt = 1000.0;
            double start = w.Clock.SimTime;
            double firstFail = -1.0;
            int replans;
            bool there = JumpKit.Drive(w, a, 858, R, 120f, () =>
            {
                if (firstFail < 0.0 && a.Motor.PlannedJumpFails == 1)
                {
                    firstFail = w.Clock.SimTime;
                }
            }, out replans);
            Assert.IsTrue(there, "arrived without jumping");
            Assert.AreEqual(2, a.Motor.PlannedJumpFails);
            Assert.AreEqual(2, replans);
            Assert.AreEqual(0, a.Motor.Takeoffs);
            // 1.1 m to the edge = 0.99 s, then 8 s of waiting.
            Assert.AreEqual(0.99 + 8.0, firstFail - start, 0.1, "first give-up after the walk and the timeout");
            Assert.IsFalse(double.IsNegativeInfinity(a.Motor.NoJumpUntil), "jumps were switched off for this worker");
            PathQuery q = JumpKit.Plan(w, a, 620, R);
            Assert.AreEqual(w.Clock.SimTime >= a.Motor.NoJumpUntil, q.AllowJumps, "routes follow the switch");
        }

        [Test]
        public void WorkerAndMyMinerTakeTheSameRoute()
        {
            // Ledger D11 M8: my miner's right-click route uses the same Jump edges and the same take-off rule.
            // Same start node, same goal, same speeds, both empty: the routes are equal step for step, and both fly
            // from foot 70.1 to foot 72.1.
            GameWorld w = OnePit(1.0);
            PlayerAgent p = w.Player;
            p.CancelAll(w);
            TestWorlds.PlaceAt(w, p, 65.0, F);
            WorkerAgent a = JumpKit.Worker(w, 65.0, 0.0);
            a.WalkSpeed = p.WalkSpeed;
            a.ClimbSpeed = p.ClimbSpeed;
            Assert.AreEqual(p.Motor.Nx, a.Motor.Nx);
            w.Paths.ClearCache();
            p.SetMoveInput(0, 0);
            p.IssueMove(w, 76.0, F + 0.5);
            List<PathStep> mine = new List<PathStep>();
            for (int i = 0; i < 30 && mine.Count == 0; i++)
            {
                w.Tick(Dt);
                mine.AddRange(p.Motor.Path);
            }
            Assert.Greater(mine.Count, 0, "my miner got a route");
            Assert.AreEqual(1, JumpKit.Jumps(mine), "my miner's route jumps the pit");
            PathStep last = mine[mine.Count - 1];
            w.Paths.ClearCache();
            PathQuery q = JumpKit.Plan(w, a, last.Nx, last.Ny);
            Assert.AreEqual(mine.Count, q.Steps.Count, "same number of steps");
            for (int i = 0; i < mine.Count; i++)
            {
                Assert.AreEqual(mine[i].Kind, q.Steps[i].Kind, "step " + i);
                Assert.AreEqual(mine[i].Nx, q.Steps[i].Nx, "step " + i);
                Assert.AreEqual(mine[i].Ny, q.Steps[i].Ny, "step " + i);
            }
            a.Motor.SetPath(w, a, q.Steps);
            for (int i = 0; i < 1800 && !(JumpKit.AtGoal(a, last.Nx, last.Ny) && JumpKit.AtGoal(p, last.Nx, last.Ny)); i++)
            {
                p.SetMoveInput(0, 0);
                w.Tick(Dt);
            }
            Assert.IsTrue(JumpKit.AtGoal(a, last.Nx, last.Ny), "the worker arrived");
            Assert.IsTrue(JumpKit.AtGoal(p, last.Nx, last.Ny), "my miner arrived");
            Assert.AreEqual(1, p.Motor.Takeoffs);
            Assert.AreEqual(1, a.Motor.Takeoffs);
            Assert.AreEqual(70.1, p.Motor.Jump.StartX, 1e-9);
            Assert.AreEqual(a.Motor.Jump.StartX, p.Motor.Jump.StartX, 0.0, "same take-off foot");
            Assert.AreEqual(72.1, p.Motor.Jump.LandX, 1e-6);
            Assert.AreEqual(a.Motor.Jump.LandX, p.Motor.Jump.LandX, 0.0, "same landing foot");
            Assert.AreEqual(a.Motor.LandDebt, p.Motor.LandDebt, 1e-9, "same hop debt from the same jump");
            Assert.AreEqual(JumpKit.RFull, p.Motor.LandDebt, 1e-4, "one full jump = R of debt");
        }

        [Test]
        public void SaveAndLoadInMidJump()
        {
            // A save taken in flight records the take-off node (the flight itself is not saved); the loaded worker stands
            // on that node, on its feet, and gets across when sent again.
            GameWorld w = OnePit(1.0);
            WorkerAgent a = JumpKit.Worker(w, 65.0, 1.0);
            PathQuery q = JumpKit.Plan(w, a, 758, R);
            a.Motor.SetPath(w, a, q.Steps);
            int flying = 0;
            for (int i = 0; i < 1200 && flying < 12; i++)
            {
                w.Tick(Dt);
                if (a.Motor.Mode == MotorMode.Jumping)
                {
                    flying++;
                }
            }
            Assert.AreEqual(12, flying, "setup: in the air");
            Assert.IsTrue(a.Motor.PlannedJumpActive);
            Assert.Greater(a.Motor.Y, F + 0.05, "setup: off the ground");
            SaveData data = SaveSystem.Capture(w, new SettingsSave());
            SaveData parsed = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            GameWorld b = TestWorlds.NewWithoutCaves(4242);
            SaveSystem.Apply(b, parsed);
            WorkerAgent c = null;
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                if (b.Crew.Workers[i].Id == a.Id)
                {
                    c = b.Crew.Workers[i];
                }
            }
            Assert.IsNotNull(c, "the worker is in the loaded world");
            b.Crew.StopWork(c, true);
            Assert.AreEqual(MotorMode.Idle, c.Motor.Mode, "loaded on the ground");
            Assert.AreEqual(699, c.Motor.Nx, "on the take-off node");
            Assert.AreEqual(R, c.Motor.Ny);
            Assert.AreEqual(70.1, c.Motor.X, 1e-9);
            Assert.AreEqual(F, c.Motor.Y, 1e-9);
            Assert.IsTrue(b.Nav.IsValidNode(c.Motor.Nx, c.Motor.Ny));
            Assert.IsFalse(c.Motor.HasPath);
            // The kit sets the bag's mass alone and a save keeps material counts, so the test bag is filled again here.
            c.Backpack.MassGrams = a.Backpack.MassGrams;
            c.WalkSpeed = 1.1111111f;
            c.ClimbSpeed = 0.6666667f;
            int replans;
            Assert.IsTrue(JumpKit.Drive(b, c, 758, R, 40f, null, out replans), "sent again after loading: arrives");
            Assert.AreEqual(1, c.Motor.Takeoffs);
            Assert.AreEqual(71.38, c.Motor.Jump.LandX, 1e-6, "full bag: 70.1 + 1.28");
            Assert.AreEqual(0, replans);
        }

        private static long Trajectory(ulong seed)
        {
            GameWorld w = JumpKit.Hall(seed, 60.0, 100.0, 6.0);
            JumpKit.Gap(w, 70.0, 1.0);
            JumpKit.Gap(w, 74.0, 1.5);
            JumpKit.Gap(w, 80.0, 2.0);
            double[] ratio = { 0.0, 0.6, 0.8, 1.0, 0.0, 1.0 };
            WorkerAgent[] crew = new WorkerAgent[ratio.Length];
            int[] goal = new int[ratio.Length];
            for (int i = 0; i < crew.Length; i++)
            {
                crew[i] = JumpKit.Worker(w, 62.0 + i, ratio[i]);
                goal[i] = 900 + 10 * i;
                PathQuery q = JumpKit.Plan(w, crew[i], goal[i], R);
                crew[i].Motor.SetPath(w, crew[i], q.Steps);
            }
            long h = 1469598103934665603L;
            int jumps = 0;
            for (int t = 0; t < 60 * 60; t++)
            {
                w.Tick(Dt);
                for (int i = 0; i < crew.Length; i++)
                {
                    AgentMotor m = crew[i].Motor;
                    if (!m.Airborne && (m.Broken || (m.Mode == MotorMode.Idle && m.Arrived)))
                    {
                        m.Broken = false;
                        goal[i] = goal[i] > 800 ? 620 + 10 * i : 900 + 10 * i;
                        PathQuery q = JumpKit.Plan(w, crew[i], goal[i], R);
                        m.SetPath(w, crew[i], q.Steps);
                    }
                    unchecked
                    {
                        h = (h ^ BitConverter.DoubleToInt64Bits(m.X)) * 1099511628211L;
                        h = (h ^ BitConverter.DoubleToInt64Bits(m.Y)) * 1099511628211L;
                        h = (h ^ (long)m.Mode) * 1099511628211L;
                    }
                }
            }
            for (int i = 0; i < crew.Length; i++)
            {
                jumps += crew[i].Motor.Takeoffs;
            }
            Assert.Greater(jumps, 6, "the trajectory under comparison contains jumps");
            return h;
        }

        [Test]
        public void SameSeedSameTrajectories()
        {
            // Six workers with different loads go back and forth over three pits for 60 s; every position and mode of
            // every tick goes into a hash. Two fresh worlds from one seed give the same hash.
            long a = Trajectory(9001);
            long b = Trajectory(9001);
            Assert.AreEqual(a, b, "same seed, same trajectories");
        }

        [Test]
        public void FollowingAJumpRouteAllocatesNothing()
        {
            // The motor alone (clock + AgentMotor.Update), one worker over two 1.0 m pits, after one warm-up run.
            GameWorld w = JumpKit.Hall(4242, 60.0, 100.0, 6.0);
            JumpKit.Gap(w, 70.0, 1.0);
            JumpKit.Gap(w, 75.0, 1.0);
            WorkerAgent a = JumpKit.Worker(w, 66.0, 0.6);
            PathQuery q = JumpKit.Plan(w, a, 838, R);
            Assert.AreEqual(2, JumpKit.Jumps(q.Steps));
            Action follow = () =>
            {
                for (int i = 0; i < 3000 && !JumpKit.AtGoal(a, 838, R); i++)
                {
                    w.Clock.AdvanceExact(Dt);
                    a.Motor.Update(w, a, Dt);
                }
            };
            JumpKit.RequireAllocationCounter();
            int samples = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                TestWorlds.PlaceAt(w, a, 66.0, F);
                a.Motor.SetPath(w, a, q.Steps);
                samples = JumpKit.GcSamples(follow);
                Assert.IsTrue(JumpKit.AtGoal(a, 838, R), "arrived, pass " + pass);
                Assert.IsFalse(a.Motor.Broken);
            }
            Assert.AreEqual(4, a.Motor.Takeoffs);
            Assert.AreEqual(0, samples, "GC.Alloc samples while walking, waiting, taking off, flying and landing along a route");
        }
    }

    /// <summary>200 workers, 10 simulated minutes, pits and a ledge, terrain changing under them: nobody is left stuck.</summary>
    [BareGround]
    public class AiJumpSoakTests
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

        [Test]
        public void TwoHundredWorkersTenMinutesNobodyStuck()
        {
            // Hall x 60..140 with pits of 0.5 / 1.0 / 1.5 / 2.0 m (x 70, 80, 90, 100), a 0.4 m ledge up at x 110 and a
            // 1.0 m pit on the ledge at x 120. 200 workers with loads 0 / 60 / 80 / 100 % walk end to end and back for
            // 600 s; the owner loop is the one of JumpKit.Drive (new route on arrival and on Broken).
            // At 200 s the 1.5 m pit is widened to 2.5 m, at 400 s a new 1.0 m pit is dug at x 85.
            // Stuck = no arrival for 240 s (one crossing is 76 m: 68 s of walking; with the widened pit about 80 s).
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, F, 110.0, F + 6.0);
            DebugWorldTools.Carve(w, 110.0, F + 0.4, 140.0, F + 6.0);
            JumpKit.Gap(w, 70.0, 0.5);
            JumpKit.Gap(w, 80.0, 1.0);
            JumpKit.Gap(w, 90.0, 1.5);
            JumpKit.Gap(w, 100.0, 2.0);
            DebugWorldTools.Carve(w, 120.0, F - 3.0, 121.0, F + 0.4);
            w.Nav.Refresh();
            const int N = 200;
            double[] ratio = { 0.0, 0.6, 0.8, 1.0 };
            WorkerAgent[] crew = new WorkerAgent[N];
            bool[] east = new bool[N];
            double[] lastArrival = new double[N];
            int[] arrivals = new int[N];
            int westNode = 618;
            int eastNode = 1378;
            int eastRow = R + 4;
            for (int i = 0; i < N; i++)
            {
                double x = 61.0 + 0.2 * (i % 40);
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, x, F);
                w.Crew.StopWork(a, true);
                a.WalkSpeed = 1.1111111f;
                a.ClimbSpeed = 0.6666667f;
                TestWorlds.PlaceAt(w, a, x, F);
                a.Backpack.MassGrams = (long)Math.Round(a.Backpack.CapacityGrams * ratio[i % 4]);
                crew[i] = a;
                east[i] = true;
                PathQuery q = JumpKit.Plan(w, a, eastNode, eastRow);
                Assert.AreEqual(QueryStatus.Succeeded, q.Status, "setup route " + i);
                a.Motor.SetPath(w, a, q.Steps);
            }
            int failedPlans = 0;
            int replans = 0;
            double worstGap = 0.0;
            bool widened = false;
            bool dug = false;
            int ticks = 600 * 60;
            for (int t = 0; t < ticks; t++)
            {
                w.Tick(JumpKit.Dt);
                double now = w.Clock.SimTime;
                if (!widened && t >= 200 * 60)
                {
                    DebugWorldTools.Carve(w, 91.5, F - 3.0, 92.5, F);
                    widened = true;
                }
                if (!dug && t >= 400 * 60)
                {
                    DebugWorldTools.Carve(w, 85.0, F - 3.0, 86.0, F);
                    dug = true;
                }
                for (int i = 0; i < N; i++)
                {
                    AgentMotor m = crew[i].Motor;
                    if (m.Airborne || m.Mode != MotorMode.Idle)
                    { continue; }
                    int gx = east[i] ? eastNode : westNode;
                    int gy = east[i] ? eastRow : R;
                    if (m.Nx == gx && m.Ny == gy)
                    {
                        arrivals[i]++;
                        worstGap = Math.Max(worstGap, now - lastArrival[i]);
                        lastArrival[i] = now;
                        east[i] = !east[i];
                        gx = east[i] ? eastNode : westNode;
                        gy = east[i] ? eastRow : R;
                    }
                    else if (m.Broken)
                    {
                        replans++;
                    }
                    m.Broken = false;
                    PathQuery q = JumpKit.Plan(w, crew[i], gx, gy);
                    if (q.Status != QueryStatus.Succeeded)
                    {
                        failedPlans++;
                        continue;
                    }
                    m.SetPath(w, crew[i], q.Steps);
                }
            }
            double end = w.Clock.SimTime;
            int takeoffs = 0;
            int landings = 0;
            int fails = 0;
            int embedded = 0;
            int isolated = 0;
            int stuck = 0;
            int fewest = int.MaxValue;
            for (int i = 0; i < N; i++)
            {
                AgentMotor m = crew[i].Motor;
                takeoffs += m.Takeoffs;
                landings += m.Landings;
                fails += m.PlannedJumpFails;
                embedded += m.EmbeddedCount;
                isolated += m.Isolated ? 1 : 0;
                fewest = Math.Min(fewest, arrivals[i]);
                double quiet = Math.Max(worstGap, end - lastArrival[i]);
                worstGap = quiet;
                if (end - lastArrival[i] > 240.0)
                {
                    stuck++;
                }
            }
            UnityEngine.Debug.Log("WP5 soak: 200 workers, 600 s: take-offs " + takeoffs + ", landings " + landings + ", planned-jump failures " + fails + ", replans after Broken " + replans + ", failed plans " + failedPlans + ", fewest arrivals " + fewest + ", longest time between arrivals " + worstGap.ToString("F1") + " s, embedded " + embedded + ", isolated " + isolated);
            Assert.AreEqual(0, stuck, "workers without an arrival in the last 240 s");
            Assert.Less(worstGap, 240.0, "longest time any worker went without arriving");
            Assert.AreEqual(0, isolated);
            Assert.AreEqual(0, failedPlans, "every route request found a way");
            Assert.GreaterOrEqual(fewest, 4, "every worker crossed the hall at least four times in 600 s");
            Assert.Greater(takeoffs, 2000, "the soak is about jumping");
            Assert.GreaterOrEqual(takeoffs - landings, 0);
            Assert.LessOrEqual(takeoffs - landings, N, "every take-off landed (but for those in the air at the end)");
        }
    }
}
