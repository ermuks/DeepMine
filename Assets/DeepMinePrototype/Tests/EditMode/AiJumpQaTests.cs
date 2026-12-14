using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// Independent QA kit for WP5 (AI jump). Every expectation below is worked out from the jump model by hand, not read
    /// back from the product code or from the builder's JumpKit:
    ///   g = 9.8 m/s^2 (Balance.json, read as a float), apex 0.5 m, flat distance 2.0 m.
    ///   vy0 = sqrt(2 g 0.5) = sqrt(g) = 3.1304952 m/s; flat air time T0 = 2 vy0 / g = 0.6388766 s;
    ///   vx0 = 2.0 / T0 = g / vy0 = sqrt(g) = vy0. So vx0^2 = g and the empty-bag arc is y = x - x^2 / 2.
    ///   Load multiplier m = 1 - 0.2 clamp01((r - 0.5) / 0.5) scales vx and vy alike: y = x - x^2 / (2 m^2),
    ///   apex 0.5 m^2 at x = m^2, flat distance D = 2 m^2, air time m T0.
    ///   Body 0.4 m wide (4 nav columns of 0.1 m) and 1.2 m high; node n has its box on columns n..n+3, foot x = (n + 2) / 10.
    ///   A landing needs 0.05 m of floor under the box.
    /// </summary>
    internal static class JumpQa
    {
        public const float Dt = 1f / 60f;
        public const double F = -14.0;
        public const int R = -140;
        public const float Walk = 1.1111111f;
        public const float Climb = 0.6666667f;
        public static readonly double Grav = (double)9.8f;
        public static readonly double Vy0 = Math.Sqrt(2.0 * Grav * 0.5);
        public static readonly double T0 = 2.0 * Vy0 / Grav;
        public static readonly double Vx0 = 2.0 / T0;
        private static object sink;

        public static double Mul(double r)
        {
            if (r <= 0.5)
            { return 1.0; }
            double k = (r - 0.5) / 0.5;
            if (k > 1.0)
            {
                k = 1.0;
            }
            return 1.0 - 0.2 * k;
        }

        /// <summary>x at which the arc y = x - x^2 / (2 m^2) is at height h: m^2 (1 -/+ sqrt(1 - 2 h / m^2)).</summary>
        public static double ArcX(double m, double h, bool falling)
        {
            double s = Math.Sqrt(1.0 - 2.0 * h / (m * m));
            return m * m * (falling ? 1.0 + s : 1.0 - s);
        }

        public static int Col(double x)
        {
            return (int)Math.Round(x * 10.0);
        }

        public static GameWorld Hall(ulong seed, double x0, double x1, double height)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(seed);
            DebugWorldTools.Carve(w, x0, F, x1, F + height);
            w.Nav.Refresh();
            return w;
        }

        /// <summary>A pit 3 m deep: three times deeper than a route jump may land.</summary>
        public static void Pit(GameWorld w, double x, double width)
        {
            DebugWorldTools.Carve(w, x, F - 3.0, x + width, F);
            w.Nav.Refresh();
        }

        /// <summary>Solid stone in a rectangle (metres). The route cache is left alone on purpose: the game does not clear it either.</summary>
        public static void Fill(GameWorld w, double x0, double y0, double x1, double y1)
        {
            byte stone = w.Defs.Materials.IdOf("Stone");
            long cx0 = DMath.CellOfMeters(x0);
            long cx1 = DMath.CellOfMeters(x1) - 1;
            long cy0 = DMath.CellOfMeters(y0);
            long cy1 = DMath.CellOfMeters(y1) - 1;
            w.Terrain.BeginBatch();
            try
            {
                for (long y = cy0; y <= cy1; y++)
                {
                    for (long x = cx0; x <= cx1; x++)
                    {
                        w.Terrain.RemoveCell(x, y);
                        w.Terrain.SetCell(x, y, stone);
                    }
                }
            }
            finally
            {
                w.Terrain.EndBatch();
            }
            w.Nav.Refresh();
        }

        public static void Load(Agent a, double ratio)
        {
            a.Backpack.MassGrams = (long)Math.Round(a.Backpack.CapacityGrams * ratio);
        }

        public static double RatioOf(Agent a)
        {
            return a.Backpack.MassGrams / (double)a.Backpack.CapacityGrams;
        }

        public static WorkerAgent Worker(GameWorld w, double x, double y, double ratio)
        {
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, x, y);
            w.Crew.StopWork(a, true);
            a.WalkSpeed = Walk;
            a.ClimbSpeed = Climb;
            TestWorlds.PlaceAt(w, a, x, y);
            Load(a, ratio);
            Assert.AreEqual(x, a.Motor.X, 1e-9, "setup: foot x");
            Assert.AreEqual(y, a.Motor.Y, 1e-9, "setup: foot y");
            return a;
        }

        public static byte Mask(GameWorld w, int x, int y, int d, out int tx, out int ty)
        {
            return NavJumps.EdgeMask(w.Nav, w.Engine, x, y, d, out tx, out ty);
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

        public static PathQuery PlanWith(GameWorld w, Agent a, int gx, int gy, bool hierarchy)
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

        /// <summary>The owner's loop: a route, and a new one from where the agent stands whenever the motor reports Broken on the ground.</summary>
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

        /// <summary>A zero from a counter that cannot count proves nothing.</summary>
        public static void RequireCounter()
        {
            int seen = GcSamples(() => { sink = new int[24]; });
            if (seen < 1 || sink == null)
            {
                Assert.Inconclusive("BLOCKED: the GC.Alloc recorder did not see a 24-int array");
            }
        }

        public static long Mix(long h, double v)
        {
            unchecked
            {
                return (h ^ BitConverter.DoubleToInt64Bits(v)) * 1099511628211L;
            }
        }

        public static long Mix(long h, long v)
        {
            unchecked
            {
                return (h ^ v) * 1099511628211L;
            }
        }
    }

    /// <summary>Deep QA of WP5 (workers and my miner's auto-move jump). Written by a reviewer who did not build it.</summary>
    [BareGround]
    public class AiJumpQaTests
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

        private const float Dt = JumpQa.Dt;
        private const double F = JumpQa.F;
        private const int R = JumpQa.R;

        // ------------------------------------------------------------------ feasibility boundaries

        [Test]
        public void GapWidthBoundariesByExactLoad()
        {
            // Take-off node e = column(pit) - 1: the box keeps one column (0.1 m) of floor, foot at pit + 0.1.
            // Landing foot = pit + 0.1 + D, box = [pit - 0.1 + D, pit + 0.3 + D]; the far floor starts at pit + G.
            // Floor under the landing box = 0.3 + D - G, needed >= 0.05  ->  G <= D + 0.25.
            //   load r   m        D = 2 m^2   D + 0.25   widest gap on the 0.1 m grid
            //   0.000    1.0      2.00000     2.25000    2.2
            //   0.500    1.0      2.00000     2.25000    2.2
            //   0.625    0.95     1.80500     2.05500    2.0
            //   0.750    0.90     1.62000     1.87000    1.8
            //   0.871    0.8516   1.45045     1.70045    1.7   (0.45 mm inside)
            //   0.872    0.8512   1.44908     1.69908    1.6   (0.92 mm outside the 1.7 m gap)
            //   0.875    0.85     1.44500     1.69500    1.6
            //   1.000    0.80     1.28000     1.53000    1.5
            // Edge mask = bands at their lower bound (Light 1.0 -> bit 1, Medium 0.9 -> bit 2, Heavy 0.8 -> bit 4):
            //   G <= 1.5: 7;  1.6..1.8: 3;  1.9..2.2: 1;  2.3: 0. The edge ends on the empty-bag landing node e + 20.
            // A 0.3 m gap is walked (a 0.4 m box always keeps a column of floor): no edge at all.
            GameWorld w = JumpQa.Hall(5151, 60.0, 150.0, 6.0);
            double[] gap = { 0.4, 1.5, 1.6, 1.7, 1.8, 1.9, 2.0, 2.1, 2.2, 2.3 };
            byte[] mask = { 7, 7, 3, 3, 3, 1, 1, 1, 1, 0 };
            double[] ratio = { 0.0, 0.5, 0.625, 0.75, 0.871, 0.872, 0.875, 1.0 };
            double[] mulHand = { 1.0, 1.0, 0.95, 0.9, 0.8516, 0.8512, 0.85, 0.8 };
            int[] widestTenths = { 22, 22, 20, 18, 17, 16, 16, 15 };
            JumpQa.Pit(w, 62.0, 0.3);
            for (int i = 0; i < gap.Length; i++)
            {
                JumpQa.Pit(w, 66.0 + 8.0 * i, gap[i]);
            }
            JumpEdgeRules rules = w.Nav.Jumps;
            Assert.IsNotNull(rules, "the game world carries jump rules (aiJumpEdges on)");
            int tx;
            int ty;
            Assert.AreEqual(0, JumpQa.Mask(w, 619, R, 1, out tx, out ty), "0.3 m gap: walked, no jump edge");
            Assert.AreEqual(0, JumpQa.Mask(w, 620, R, -1, out tx, out ty), "0.3 m gap from the far side");
            for (int i = 0; i < gap.Length; i++)
            {
                double at = 66.0 + 8.0 * i;
                int e = JumpQa.Col(at) - 1;
                int f = JumpQa.Col(at + gap[i]);
                Assert.AreEqual(mask[i], JumpQa.Mask(w, e, R, 1, out tx, out ty), "edge mask to the right, gap " + gap[i]);
                if (mask[i] != 0)
                {
                    Assert.AreEqual(e + 20, tx, "edge ends on the empty-bag landing node, gap " + gap[i]);
                    Assert.AreEqual(R, ty);
                }
                Assert.AreEqual(mask[i], JumpQa.Mask(w, f - 3, R, -1, out tx, out ty), "edge mask to the left, gap " + gap[i]);
                if (mask[i] != 0)
                {
                    Assert.AreEqual(f - 3 - 20, tx, "mirror landing node, gap " + gap[i]);
                    Assert.AreEqual(R, ty);
                }
                for (int k = 0; k < ratio.Length; k++)
                {
                    double m = JumpQa.Mul(ratio[k]);
                    Assert.AreEqual(mulHand[k], m, 1e-12, "hand multiplier at load " + ratio[k]);
                    Assert.AreEqual(m, JumpPhysics.MultiplierOfRatio(ratio[k]), 1e-12, "product multiplier at load " + ratio[k]);
                    bool expected = (int)Math.Round(gap[i] * 10.0) <= widestTenths[k];
                    JumpResult r;
                    bool ok = NavJumps.Feasible(w.Nav, rules, e, R, 1, m, out r);
                    Assert.AreEqual(expected, ok, "load " + ratio[k] + " over a " + gap[i] + " m gap, to the right");
                    if (ok)
                    {
                        Assert.AreEqual(at + 0.1 + 2.0 * m * m, r.LandX, 1e-6, "landing foot, load " + ratio[k] + ", gap " + gap[i]);
                        Assert.AreEqual(F, r.LandY, 1e-9);
                        Assert.AreEqual(m * JumpQa.T0, r.AirTime, 1e-6, "air time m x T0");
                    }
                    ok = NavJumps.Feasible(w.Nav, rules, f - 3, R, -1, m, out r);
                    Assert.AreEqual(expected, ok, "load " + ratio[k] + " over a " + gap[i] + " m gap, to the left");
                    if (ok)
                    {
                        Assert.AreEqual(at + gap[i] - 0.1 - 2.0 * m * m, r.LandX, 1e-6, "mirror landing foot, load " + ratio[k] + ", gap " + gap[i]);
                    }
                }
                Assert.AreEqual(0, JumpQa.Mask(w, e - 1, R, 1, out tx, out ty), "one node before the rim there is floor ahead: no edge");
            }
        }

        /// <summary>Low floor s..s+3, pit s+3..s+3+G (3 m deep), far floor raised by rise (negative = lower) up to s+7. Rock between segments.</summary>
        private static int Segment(GameWorld w, double s, double g, double rise)
        {
            DebugWorldTools.Carve(w, s, F, s + 3.0, F + 6.0);
            DebugWorldTools.Carve(w, s + 3.0, F - 3.0, s + 3.0 + g, F + 6.0);
            DebugWorldTools.Carve(w, s + 3.0 + g, F + rise, s + 7.0, F + 6.0);
            return JumpQa.Col(s + 3.0) - 1;
        }

        [Test]
        public void GapThenLedgeAndGapThenDropTables()
        {
            // A. Pit of G metres, then a floor 0.4 m HIGHER. Arc y = x - x^2 / (2 m^2); the box's front lower corner is
            //    0.2 m ahead of the foot and the take-off foot is 0.1 m past the rim, so it meets the riser at dx = G - 0.3.
            //    m 1.0: y >= 0.4 for x in [1 - sqrt 0.2, 1 + sqrt 0.2] = [0.5528, 1.4472].
            //    m 0.9: y >= 0.4 for x in [0.72, 0.90].     m 0.8: apex 0.32 m, never.
            //    Riser met below 0.4 on the way up: the box waits against it and moves on once clear (jump.md 6.3), landing
            //    dx = (G - 0.3) + (xFall - xRise). Met on the way down below 0.4: it drops into the pit. Otherwise it comes
            //    down on the ledge at dx = xFall if the box keeps 0.05 m: 0.3 + xFall - G >= 0.05.
            //      G     m 1.0                               m 0.9                              mask
            //      0.5   wall at 0.2, lands 0.2 + 0.8944     wall at 0.2, lands 0.2 + 0.18      3
            //      1.0   clear (0.7), lands 1.4472           wall at 0.7 (y 0.3975), 0.88       3
            //      1.1   lands 1.4472                        clear (0.8), lands 0.90, 0.1 m     3
            //      1.3   lands 1.4472                        riser at 1.0: y 0.383, falls       1
            //      1.6   lands 1.4472, floor 0.147 m         falls                              1
            //      1.7   floor 0.047 m < 0.05: no            falls                              0
            // B. Pit of G metres, then a floor 0.5 m LOWER: lands at x = m^2 (1 + sqrt(1 + 1 / m^2)):
            //      m 1.0: 2.4142, m 0.9: 2.0208, m 0.8: 1.6645  ->  widest G = x + 0.25 -> 2.6 / 2.2 / 1.9
            //      G 1.9 -> 7; 2.0 -> 3; 2.2 -> 3; 2.3 -> 1; 2.6 -> 1; 2.7 -> 0.
            // C. Far floor 1.0 m lower (the planning limit): m 1.0 lands at 1 + sqrt 3 = 2.7321, m 0.8 at 1.9398 (widest 2.19):
            //      G 2.0 -> 7. Far floor 1.1 m lower: deeper than a route jump may land -> 0.
            GameWorld w = TestWorlds.NewWithoutCaves(5152);
            double[] ledgeGap = { 0.5, 1.0, 1.1, 1.3, 1.6, 1.7 };
            byte[] ledgeMask = { 3, 3, 3, 1, 1, 0 };
            double[] dropGap = { 1.9, 2.0, 2.2, 2.3, 2.6, 2.7 };
            byte[] dropMask = { 7, 3, 3, 1, 1, 0 };
            int[] ledgeNode = new int[ledgeGap.Length];
            int[] dropNode = new int[dropGap.Length];
            for (int i = 0; i < ledgeGap.Length; i++)
            {
                ledgeNode[i] = Segment(w, 60.0 + 8.0 * i, ledgeGap[i], 0.4);
            }
            for (int i = 0; i < dropGap.Length; i++)
            {
                dropNode[i] = Segment(w, 110.0 + 8.0 * i, dropGap[i], -0.5);
            }
            int limitNode = Segment(w, 160.0, 2.0, -1.0);
            int deepNode = Segment(w, 168.0, 2.0, -1.1);
            w.Nav.Refresh();
            JumpEdgeRules rules = w.Nav.Jumps;
            int tx;
            int ty;
            JumpResult r;
            for (int i = 0; i < ledgeGap.Length; i++)
            {
                double g = ledgeGap[i];
                double foot = 60.0 + 8.0 * i + 3.0 + 0.1;
                Assert.AreEqual(ledgeMask[i], JumpQa.Mask(w, ledgeNode[i], R, 1, out tx, out ty), "gap " + g + " m then a 0.4 m ledge: mask");
                if (ledgeMask[i] != 0)
                {
                    Assert.AreEqual(R + 4, ty, "the edge ends on the ledge, gap " + g);
                }
                for (int k = 0; k < 3; k++)
                {
                    double m = 1.0 - 0.1 * k;
                    bool expected = (ledgeMask[i] & (1 << k)) != 0;
                    bool ok = NavJumps.Feasible(w.Nav, rules, ledgeNode[i], R, 1, m, out r);
                    Assert.AreEqual(expected, ok, "gap " + g + " m + 0.4 m ledge at m " + m);
                    if (!ok)
                    { continue; }
                    double xRise = JumpQa.ArcX(m, 0.4, false);
                    double xFall = JumpQa.ArcX(m, 0.4, true);
                    double dx = g - 0.3 < xRise ? g - 0.3 + (xFall - xRise) : xFall;
                    Assert.AreEqual(foot + dx, r.LandX, 1e-5, "landing foot, gap " + g + " + ledge, m " + m);
                    Assert.AreEqual(F + 0.4, r.LandY, 1e-9);
                    Assert.AreEqual(g - 0.3 < xRise, r.HitWall, "riser touched on the way up, gap " + g + ", m " + m);
                }
            }
            for (int i = 0; i < dropGap.Length; i++)
            {
                double g = dropGap[i];
                double foot = 110.0 + 8.0 * i + 3.0 + 0.1;
                Assert.AreEqual(dropMask[i], JumpQa.Mask(w, dropNode[i], R, 1, out tx, out ty), "gap " + g + " m then a floor 0.5 m lower: mask");
                if (dropMask[i] != 0)
                {
                    Assert.AreEqual(R - 5, ty, "the edge ends on the lower floor, gap " + g);
                }
                for (int k = 0; k < 3; k++)
                {
                    double m = 1.0 - 0.1 * k;
                    bool expected = (dropMask[i] & (1 << k)) != 0;
                    bool ok = NavJumps.Feasible(w.Nav, rules, dropNode[i], R, 1, m, out r);
                    Assert.AreEqual(expected, ok, "gap " + g + " m + 0.5 m drop at m " + m);
                    if (ok)
                    {
                        Assert.AreEqual(foot + JumpQa.ArcX(m, -0.5, true), r.LandX, 1e-5, "landing foot, gap " + g + " + drop, m " + m);
                        Assert.AreEqual(F - 0.5, r.LandY, 1e-9);
                    }
                }
            }
            Assert.AreEqual(7, JumpQa.Mask(w, limitNode, R, 1, out tx, out ty), "a landing exactly 1.0 m lower is still a route jump");
            Assert.AreEqual(R - 10, ty);
            Assert.IsTrue(NavJumps.Feasible(w.Nav, rules, limitNode, R, 1, 1.0, out r));
            Assert.AreEqual(163.1 + 1.0 + Math.Sqrt(3.0), r.LandX, 1e-5, "1.0 m lower: 1 + sqrt 3 = 2.7321 m ahead");
            Assert.AreEqual(0, JumpQa.Mask(w, deepNode, R, 1, out tx, out ty), "a landing 1.1 m lower is not a route jump");
            for (int k = 0; k < 3; k++)
            {
                Assert.IsFalse(NavJumps.Feasible(w.Nav, rules, deepNode, R, 1, 1.0 - 0.1 * k, out r), "1.1 m lower at m " + (1.0 - 0.1 * k));
            }
        }

        [Test]
        public void FlightFollowsTheClosedFormArcOfTheRealLoad()
        {
            // 1.0 m pit at 70..71, take-off foot 70.1. Load 60 %: m = 1 - 0.2 x 0.2 = 0.96 (band Medium, planned at 0.9).
            //   x(t) = 70.1 + 0.96 vx0 t,  y(t) = -14 + 0.96 vy0 t - g t^2 / 2
            //   apex 0.5 x 0.9216 = 0.4608 m, lands after 0.96 T0 = 0.61332 s at 70.1 + 2 x 0.9216 = 71.9432,
            //   then walks to the edge's node 719 (foot 72.1) and on.
            GameWorld w = JumpQa.Hall(5153, 60.0, 100.0, 6.0);
            JumpQa.Pit(w, 70.0, 1.0);
            WorkerAgent a = JumpQa.Worker(w, 65.0, F, 0.6);
            double m = JumpQa.Mul(JumpQa.RatioOf(a));
            Assert.AreEqual(0.96, m, 1e-4, "setup: multiplier of a 60 % bag");
            PathQuery q = JumpQa.Plan(w, a, 758, R);
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            Assert.AreEqual(LoadClass.Medium, q.JumpClass);
            Assert.AreEqual(1, JumpQa.Jumps(q.Steps));
            int samples = 0;
            double top = double.NegativeInfinity;
            double worst = 0.0;
            int replans;
            bool there = JumpQa.Drive(w, a, 758, R, 40f, () =>
            {
                if (a.Motor.Mode != MotorMode.Jumping)
                { return; }
                double t = a.Motor.Jump.T;
                double ex = 70.1 + m * JumpQa.Vx0 * t;
                double ey = F + m * JumpQa.Vy0 * t - 0.5 * JumpQa.Grav * t * t;
                worst = Math.Max(worst, Math.Max(Math.Abs(a.Motor.X - ex), Math.Abs(a.Motor.Y - ey)));
                top = Math.Max(top, a.Motor.Y);
                samples++;
            }, out replans);
            Assert.IsTrue(there, "arrived");
            Assert.Greater(samples, 30, "the flight was sampled (0.613 s = 36 ticks)");
            Assert.Less(worst, 1e-6, "every in-flight sample is on the closed-form arc of m = 0.96");
            Assert.LessOrEqual(top, F + 0.5 * m * m + 1e-6, "never above the 0.4608 m apex");
            Assert.Greater(top, F + 0.5 * m * m - 0.003, "and it got there (within one tick of the apex)");
            Assert.AreEqual(70.1, a.Motor.Jump.StartX, 1e-9);
            Assert.AreEqual(70.1 + 2.0 * m * m, a.Motor.Jump.LandX, 1e-6, "landing foot = take-off + 2 m^2");
            Assert.AreEqual(m * JumpQa.T0, a.Motor.LandAt - a.Motor.TakeoffAt, 1e-6, "air time = m x T0");
            Assert.AreEqual(1, a.Motor.Takeoffs);
            Assert.AreEqual(0, a.Motor.PlannedJumpFails);
            Assert.AreEqual(0, replans);
        }

        // ------------------------------------------------------------------ plan and take-off disagree

        [Test]
        public void LoadChangedBetweenPlanAndTakeoff()
        {
            // 1.7 m pit at 70..71.7 (edge mask 3: Light and Medium).
            // a. Planned at 60 % (Medium), the bag is at 87.2 % at the edge: m 0.8512, D 1.44908, floor under the landing box
            //    0.3 + 1.44908 - 1.7 = 0.04908 m < 0.05 -> physically impossible. No take-off; the route breaks at the edge;
            //    the new route (band Heavy, no bit in the mask) has no jump; the worker goes down and up the pit.
            // b. The same at 87.1 %: m 0.8516, D 1.45045, floor 0.05045 m -> physically possible by 0.45 mm. Either answer is
            //    safe as long as a take-off really lands on the far floor at 70.1 + 1.45045.
            // c. 1.0 m pit, planned with a full bag (edge end = node 719, a full bag would land on 71.38 and walk), emptied
            //    before the edge: flies the whole 2.0 m and lands on 72.1, the edge's own node.
            // d. 2.0 m pit, planned empty (mask 1), 60 % at the edge: m 0.96, D 1.8432, floor 0.3 + 1.8432 - 2.0 = 0.1432 m
            //    -> possible; lands on 70.1 + 1.8432 = 71.9432 on the planned row and walks on. If it takes off it must land there.
            for (int scenario = 0; scenario < 4; scenario++)
            {
                double width = scenario <= 1 ? 1.7 : (scenario == 2 ? 1.0 : 2.0);
                double planned = scenario <= 1 ? 0.6 : (scenario == 2 ? 1.0 : 0.0);
                double atEdge = scenario == 0 ? 0.872 : (scenario == 1 ? 0.871 : (scenario == 2 ? 0.0 : 0.6));
                GameWorld w = JumpQa.Hall(5154, 60.0, 100.0, 6.0);
                JumpQa.Pit(w, 70.0, width);
                WorkerAgent a = JumpQa.Worker(w, 65.0, F, planned);
                PathQuery q = JumpQa.Plan(w, a, 858, R);
                Assert.AreEqual(QueryStatus.Succeeded, q.Status, "scenario " + scenario);
                Assert.AreEqual(1, JumpQa.Jumps(q.Steps), "the plan jumps the pit, scenario " + scenario);
                a.Motor.SetPath(w, a, q.Steps);
                JumpQa.Load(a, atEdge);
                double m = JumpQa.Mul(JumpQa.RatioOf(a));
                double floorUnderBox = 0.3 + 2.0 * m * m - width;
                if (scenario == 0)
                {
                    Assert.Less(floorUnderBox, 0.05, "setup a: just outside");
                    Assert.Greater(floorUnderBox, 0.048);
                }
                if (scenario == 1)
                {
                    Assert.GreaterOrEqual(floorUnderBox, 0.05, "setup b: just inside");
                    Assert.Less(floorUnderBox, 0.052);
                }
                double lowest = double.PositiveInfinity;
                double landY = double.NaN;
                double landX = double.NaN;
                int replans = 0;
                bool there = false;
                int jumpsInReplan = -1;
                for (int i = 0; i < 90 * 60 && !there; i++)
                {
                    w.Tick(Dt);
                    lowest = Math.Min(lowest, a.Motor.Y);
                    if (a.Motor.Landings == 1 && double.IsNaN(landY))
                    {
                        landY = a.Motor.Jump.LandY;
                        landX = a.Motor.Jump.LandX;
                    }
                    if (a.Motor.Airborne)
                    { continue; }
                    if (a.Motor.Broken)
                    {
                        a.Motor.Broken = false;
                        replans++;
                        PathQuery again = JumpQa.Plan(w, a, 858, R);
                        Assert.AreEqual(QueryStatus.Succeeded, again.Status, "a way remains, scenario " + scenario);
                        if (jumpsInReplan < 0)
                        {
                            jumpsInReplan = JumpQa.Jumps(again.Steps);
                        }
                        a.Motor.SetPath(w, a, again.Steps);
                        continue;
                    }
                    there = JumpQa.AtGoal(a, 858, R);
                }
                Debug.Log("WP5 QA load change scenario " + scenario + ": m " + m.ToString("F4") + ", floor under box " + floorUnderBox.ToString("F5") + " m, take-offs " + a.Motor.Takeoffs + ", landing " + landX.ToString("F5") + "," + landY.ToString("F3") + ", fails " + a.Motor.PlannedJumpFails + ", replans " + replans + ", lowest y " + lowest.ToString("F3"));
                Assert.IsTrue(there, "arrived, scenario " + scenario);
                Assert.AreEqual(0, a.Motor.EmbeddedCount);
                if (scenario == 0)
                {
                    Assert.AreEqual(0, a.Motor.Takeoffs, "a: no take-off for a jump the real load cannot land");
                    Assert.AreEqual(1, a.Motor.PlannedJumpFails);
                    Assert.AreEqual(1, replans);
                    Assert.AreEqual(0, jumpsInReplan, "a: the Heavy band has no edge over 1.7 m");
                    Assert.AreEqual(F - 3.0, lowest, 1e-6, "a: went through the pit on foot");
                }
                else
                {
                    if (a.Motor.Takeoffs > 0)
                    {
                        Assert.AreEqual(F, landY, 1e-9, "a take-off lands on the far floor, scenario " + scenario);
                        Assert.AreEqual(70.1 + 2.0 * m * m, landX, 1e-6, "at take-off + 2 m^2, scenario " + scenario);
                    }
                    if (scenario == 2)
                    {
                        Assert.AreEqual(1, a.Motor.Takeoffs, "c: an emptied bag still takes the planned jump");
                        Assert.AreEqual(72.1, landX, 1e-6);
                        Assert.AreEqual(0, a.Motor.PlannedJumpFails);
                        Assert.AreEqual(0, replans);
                        Assert.AreEqual(F, lowest, 1e-9, "c: never below the floor");
                    }
                }
            }
        }

        [Test]
        public void HeadroomChangedBetweenPlanAndTakeoff()
        {
            // Tunnel 1.8 m high (full 0.5 m apex + 0.1), 1.0 m pit at 70..71, planned: one jump from 70.1 to 72.1.
            // a. Before the worker gets there the ceiling over the take-off (x 69.5..70.6) comes down to 1.3 m: 0.1 m of
            //    head room -> the hop is cut to apex 0.1 m, distance 2 x sqrt(0.1 / 0.5)^2 = 0.4 m; the box would come down
            //    on [70.3, 70.7], all pit. No take-off.
            // b. A block hangs over the pit instead (x 70.8..71.2, down to 1.3 m). Take-off head room is whole; the box's
            //    front top corner reaches x 70.8 at dx 0.5, where y = 0.5 - 0.125 = 0.375 and the head is at 1.575 > 1.3:
            //    it hits the block and drops. No take-off. A second worker asking for the very same route (same start node,
            //    same goal) must not be handed the cached jump either.
            // c. Tunnel 1.3 m high, 0.5 m pit: planned as the 0.4 m hop (edge end = take-off node + 4). The ceiling is then
            //    raised to 1.8 m: the real jump flies 2.0 m. It lands on the same floor further on, so taking it is safe;
            //    the worker must still arrive.
            for (int scenario = 0; scenario < 3; scenario++)
            {
                GameWorld w = JumpQa.Hall(5155, 60.0, 100.0, scenario == 2 ? 1.3 : 1.8);
                JumpQa.Pit(w, 70.0, scenario == 2 ? 0.5 : 1.0);
                WorkerAgent a = JumpQa.Worker(w, 65.0, F, 0.0);
                PathQuery q = JumpQa.Plan(w, a, 858, R);
                Assert.AreEqual(QueryStatus.Succeeded, q.Status);
                Assert.AreEqual(1, JumpQa.Jumps(q.Steps), "planned with a jump, scenario " + scenario);
                int j = 0;
                while (q.Steps[j].Kind != StepKind.Jump)
                {
                    j++;
                }
                Assert.AreEqual(699, q.Steps[j - 1].Nx, "take-off node");
                Assert.AreEqual(scenario == 2 ? 703 : 719, q.Steps[j].Nx, "planned landing node, scenario " + scenario);
                a.Motor.SetPath(w, a, q.Steps);
                if (scenario == 0)
                {
                    JumpQa.Fill(w, 69.5, F + 1.3, 70.6, F + 1.8);
                }
                else if (scenario == 1)
                {
                    JumpQa.Fill(w, 70.8, F + 1.3, 71.2, F + 1.8);
                    WorkerAgent b = JumpQa.Worker(w, 65.0, F, 0.0);
                    PathQuery again = JumpQa.Plan(w, b, 858, R);
                    Assert.AreEqual(QueryStatus.Succeeded, again.Status);
                    Assert.AreEqual(0, JumpQa.Jumps(again.Steps), "b: the cached route with the blocked jump is not handed out again");
                }
                else
                {
                    DebugWorldTools.Carve(w, 60.0, F + 1.3, 100.0, F + 1.8);
                    w.Nav.Refresh();
                }
                int tx;
                int ty;
                byte mask = JumpQa.Mask(w, 699, R, 1, out tx, out ty);
                double landX = double.NaN;
                int replans = 0;
                bool there = false;
                for (int i = 0; i < 90 * 60 && !there; i++)
                {
                    w.Tick(Dt);
                    if (a.Motor.Landings == 1 && double.IsNaN(landX))
                    {
                        landX = a.Motor.Jump.LandX;
                        Assert.AreEqual(F, a.Motor.Jump.LandY, 1e-9, "a take-off lands on the floor, scenario " + scenario);
                    }
                    if (a.Motor.Airborne)
                    { continue; }
                    if (a.Motor.Broken)
                    {
                        a.Motor.Broken = false;
                        replans++;
                        PathQuery again = JumpQa.Plan(w, a, 858, R);
                        Assert.AreEqual(QueryStatus.Succeeded, again.Status, "a way remains, scenario " + scenario);
                        a.Motor.SetPath(w, a, again.Steps);
                        continue;
                    }
                    there = JumpQa.AtGoal(a, 858, R);
                }
                Debug.Log("WP5 QA head room scenario " + scenario + ": mask after the change " + mask + " (to node " + tx + "), take-offs " + a.Motor.Takeoffs + ", landing x " + landX.ToString("F4") + ", fails " + a.Motor.PlannedJumpFails + ", replans " + replans);
                Assert.IsTrue(there, "arrived, scenario " + scenario);
                Assert.AreEqual(0, a.Motor.EmbeddedCount);
                if (scenario <= 1)
                {
                    Assert.AreEqual(0, mask, "no jump edge under the lowered ceiling, scenario " + scenario);
                    Assert.AreEqual(0, a.Motor.Takeoffs, "no take-off into a ceiling, scenario " + scenario);
                    Assert.AreEqual(1, a.Motor.PlannedJumpFails);
                    Assert.AreEqual(1, replans);
                }
                else
                {
                    Assert.AreEqual(7, mask, "c: with the ceiling gone the 0.5 m pit is jumped at every load");
                    Assert.AreEqual(719, tx, "c: and the edge now ends 2.0 m on");
                    Assert.LessOrEqual(replans, 1);
                }
            }
        }

        [Test]
        public void LandingRemovedOrBlockedDuringFlight()
        {
            // 1.0 m pit at 70..71, empty worker, flight 70.1 -> 72.1 in 0.63888 s.
            // a. At t > 0.2 s the floor beyond the pit (71..74) is dug 3 m down: the flight goes on over live terrain and
            //    comes down on the pit floor at -17.0. That is not the plan: one planned-jump failure, Broken on landing,
            //    a new route from the pit floor, arrival.
            // b. At t > 0.2 s a pillar (x 71.9..72.6, 1.5 m high) is put on the landing. The box's front (foot + 0.2) meets
            //    it at dx 1.6, where y = 1.6 - 1.28 = 0.32 m: the flight stops against it at foot 71.7 and comes down on the
            //    floor there (the floor starts at 71.0). The planned node 719 is inside the pillar: failure, Broken, replan.
            for (int scenario = 0; scenario < 2; scenario++)
            {
                GameWorld w = JumpQa.Hall(5156, 60.0, 100.0, 6.0);
                JumpQa.Pit(w, 70.0, 1.0);
                WorkerAgent a = JumpQa.Worker(w, 65.0, F, 0.0);
                bool changed = false;
                bool judged = false;
                int replans;
                bool there = JumpQa.Drive(w, a, 858, R, 120f, () =>
                {
                    if (!changed && a.Motor.Mode == MotorMode.Jumping && a.Motor.Jump.T > 0.2)
                    {
                        Assert.Less(a.Motor.X + 0.2, 71.9, "setup: the box is not yet where the terrain changes");
                        if (scenario == 0)
                        {
                            DebugWorldTools.Carve(w, 71.0, F - 3.0, 74.0, F);
                        }
                        else
                        {
                            JumpQa.Fill(w, 71.9, F, 72.6, F + 1.5);
                        }
                        changed = true;
                    }
                    if (changed && !judged && a.Motor.Landings == 1)
                    {
                        judged = true;
                        Assert.AreNotEqual(MotorMode.Moving, a.Motor.Mode, "an off-plan landing does not walk on along the old route, scenario " + scenario);
                        Assert.IsTrue(a.Motor.Broken, "the owner is told at once, scenario " + scenario);
                        Assert.AreEqual(1, a.Motor.PlannedJumpFails, "counted as a failed planned jump, scenario " + scenario);
                        if (scenario == 0)
                        {
                            Assert.AreEqual(F - 3.0, a.Motor.Y, 1e-9, "a: stands on the pit floor");
                            Assert.AreEqual(F - 3.0, a.Motor.Jump.LandY, 1e-9);
                        }
                        else
                        {
                            Assert.AreEqual(F, a.Motor.Y, 1e-9, "b: stands on the floor before the pillar");
                            Assert.AreEqual(71.7, a.Motor.X, 1e-6, "b: stopped with the box against the pillar");
                        }
                        Assert.IsTrue(w.Nav.IsValidNode(a.Motor.Nx, a.Motor.Ny), "stands on a real node, scenario " + scenario);
                    }
                }, out replans);
                Assert.IsTrue(changed, "setup: terrain changed in flight, scenario " + scenario);
                Assert.IsTrue(judged, "the landing was seen, scenario " + scenario);
                Assert.AreEqual(0, a.Motor.EmbeddedCount, "scenario " + scenario);
                Assert.IsTrue(there, "not stuck: arrived at x 86, scenario " + scenario);
                Assert.GreaterOrEqual(replans, 1);
            }
        }

        [Test]
        public void SeveralAgentsOverTheSamePitDoNotDisturbEachOther()
        {
            // Agents do not collide: an empty worker lands on 72.1, a full one on 71.38 and walks to the same node 719,
            // a twin of the empty one flies the same flight bit for bit, and one coming the other way lands on
            // 70.9 - 2.0 = 68.9 at the same time.
            GameWorld w = JumpQa.Hall(5157, 60.0, 100.0, 6.0);
            JumpQa.Pit(w, 70.0, 1.0);
            WorkerAgent a = JumpQa.Worker(w, 65.0, F, 0.0);
            WorkerAgent twin = JumpQa.Worker(w, 65.0, F, 0.0);
            WorkerAgent full = JumpQa.Worker(w, 65.0, F, 1.0);
            WorkerAgent back = JumpQa.Worker(w, 76.0, F, 0.0);
            a.Motor.SetPath(w, a, JumpQa.Plan(w, a, 758, R).Steps);
            twin.Motor.SetPath(w, twin, JumpQa.Plan(w, twin, 758, R).Steps);
            full.Motor.SetPath(w, full, JumpQa.Plan(w, full, 758, R).Steps);
            back.Motor.SetPath(w, back, JumpQa.Plan(w, back, 628, R).Steps);
            for (int i = 0; i < 40 * 60; i++)
            {
                w.Tick(Dt);
                Assert.AreEqual(a.Motor.X, twin.Motor.X, 0.0, "twin x, tick " + i);
                Assert.AreEqual(a.Motor.Y, twin.Motor.Y, 0.0, "twin y, tick " + i);
                Assert.AreEqual(a.Motor.Mode, twin.Motor.Mode, "twin mode, tick " + i);
            }
            Assert.IsTrue(JumpQa.AtGoal(a, 758, R));
            Assert.IsTrue(JumpQa.AtGoal(twin, 758, R));
            Assert.IsTrue(JumpQa.AtGoal(full, 758, R));
            Assert.IsTrue(JumpQa.AtGoal(back, 628, R));
            Assert.AreEqual(72.1, a.Motor.Jump.LandX, 1e-6);
            Assert.AreEqual(71.38, full.Motor.Jump.LandX, 1e-6, "full bag: 70.1 + 1.28");
            Assert.AreEqual(68.9, back.Motor.Jump.LandX, 1e-6, "the other way: 70.9 - 2.0");
            Assert.AreEqual(0, a.Motor.PlannedJumpFails + twin.Motor.PlannedJumpFails + full.Motor.PlannedJumpFails + back.Motor.PlannedJumpFails);
            Assert.AreEqual(4, a.Motor.Takeoffs + twin.Motor.Takeoffs + full.Motor.Takeoffs + back.Motor.Takeoffs);
        }

        // ------------------------------------------------------------------ lift lanes

        // ------------------------------------------------------------------ orders while waiting

        [Test]
        public void OrderedElsewhereWhileWaitingAtTheEdge()
        {
            // Hop rule by hand (w = 1.1111111 m/s, empty bag): one full jump adds R = (2.0 - 1.3 w T0) / (0.3 w) =
            // (2.0 - 0.92282) / 0.33333 = 3.23153 s of debt; a full jump needs debt <= R (capacity 2). Walking pays 1 s per
            // second, standing 1.3 / 0.3 = 4.3333 s per second. The worker starts 1.1 m before the edge owing
            // 5.0 + 0.99 s: at the edge 5.0 s are left -> it stands for (5.0 - 3.23153) / 4.3333 = 0.408 s.
            // a. Ordered west during the wait: the wait is forgotten, it walks the 7.9 m to node 620 (foot 62.2) in
            //    7.9 / 1.1111111 = 7.11 s = 427 ticks, never takes off.
            // b. Stopped during the wait: idle on the take-off node, no path, and it stays there.
            //    Ordered east 5 s later (debt long paid): one take-off, arrives.
            for (int scenario = 0; scenario < 2; scenario++)
            {
                GameWorld w = JumpQa.Hall(5160, 60.0, 100.0, 6.0);
                JumpQa.Pit(w, 70.0, 1.0);
                WorkerAgent a = JumpQa.Worker(w, 69.0, F, 0.0);
                a.Motor.LandAt = w.Clock.SimTime;
                a.Motor.LandX = a.Motor.X;
                a.Motor.LandDebt = 5.0 + 1.1 / JumpQa.Walk;
                PathQuery q = JumpQa.Plan(w, a, 858, R);
                Assert.AreEqual(1, JumpQa.Jumps(q.Steps));
                a.Motor.SetPath(w, a, q.Steps);
                int waitTicks = 0;
                for (int i = 0; i < 300 && waitTicks < 6; i++)
                {
                    w.Tick(Dt);
                    if (a.Motor.JumpWaiting)
                    {
                        waitTicks++;
                    }
                }
                Assert.AreEqual(6, waitTicks, "setup: waiting at the edge (0.408 s = 24 ticks)");
                Assert.AreEqual(70.1, a.Motor.X, 1e-9, "waits on the take-off node");
                Assert.AreEqual(0, a.Motor.Takeoffs);
                if (scenario == 0)
                {
                    PathQuery west = JumpQa.Plan(w, a, 620, R);
                    Assert.AreEqual(QueryStatus.Succeeded, west.Status);
                    Assert.AreEqual(0, JumpQa.Jumps(west.Steps));
                    a.Motor.SetPath(w, a, west.Steps);
                    Assert.IsFalse(a.Motor.JumpWaiting, "a new order ends the wait at once");
                    int ticks = 0;
                    while (ticks < 1200 && !JumpQa.AtGoal(a, 620, R))
                    {
                        w.Tick(Dt);
                        ticks++;
                        Assert.IsFalse(a.Motor.JumpWaiting, "no wait on the way west, tick " + ticks);
                        Assert.AreNotEqual(MotorMode.Jumping, a.Motor.Mode);
                    }
                    Assert.IsTrue(JumpQa.AtGoal(a, 620, R), "arrived west");
                    Assert.That(ticks, Is.InRange(426, 429), "7.9 m at 1.1111111 m/s = 427 ticks, no time lost to the old wait");
                    Assert.AreEqual(0, a.Motor.Takeoffs);
                    Assert.AreEqual(0, a.Motor.PlannedJumpFails, "leaving a wait is not a failed jump");
                    Assert.IsFalse(a.Motor.Broken);
                }
                else
                {
                    a.Motor.Stop(w, a);
                    Assert.AreEqual(MotorMode.Idle, a.Motor.Mode);
                    Assert.IsFalse(a.Motor.JumpWaiting);
                    Assert.IsFalse(a.Motor.HasPath);
                    for (int i = 0; i < 300; i++)
                    {
                        w.Tick(Dt);
                    }
                    Assert.AreEqual(70.1, a.Motor.X, 1e-9, "stays where it was stopped");
                    Assert.AreEqual(F, a.Motor.Y, 1e-9);
                    Assert.AreEqual(0, a.Motor.Takeoffs);
                    Assert.IsFalse(a.Motor.Broken);
                    Assert.AreEqual(0, a.Motor.PlannedJumpFails);
                    int replans;
                    Assert.IsTrue(JumpQa.Drive(w, a, 758, R, 40f, null, out replans), "sent east again: arrives");
                    Assert.AreEqual(1, a.Motor.Takeoffs);
                    Assert.AreEqual(72.1, a.Motor.Jump.LandX, 1e-6);
                    Assert.AreEqual(0, replans);
                }
            }
        }

        // ------------------------------------------------------------------ save / load

        private static WorkerAgent FindWorker(GameWorld w, int id)
        {
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                if (w.Crew.Workers[i].Id == id)
                { return w.Crew.Workers[i]; }
            }
            return null;
        }

        private static long SaveSource(bool capture, string[] json, int[] nodeAt, out int id)
        {
            // Full bag (lands short, 71.38, and walks in), owing hop debt so that it waits at the edge.
            GameWorld w = JumpQa.Hall(5161, 60.0, 100.0, 6.0);
            JumpQa.Pit(w, 70.0, 1.0);
            WorkerAgent a = JumpQa.Worker(w, 68.0, F, 1.0);
            id = a.Id;
            a.Motor.LandAt = w.Clock.SimTime;
            a.Motor.LandX = a.Motor.X;
            a.Motor.LandDebt = 9.0;
            PathQuery q = JumpQa.Plan(w, a, 758, R);
            Assert.AreEqual(1, JumpQa.Jumps(q.Steps));
            a.Motor.SetPath(w, a, q.Steps);
            long h = 1469598103934665603L;
            for (int i = 0; i < 40 * 60; i++)
            {
                w.Tick(Dt);
                AgentMotor m = a.Motor;
                h = JumpQa.Mix(h, m.X);
                h = JumpQa.Mix(h, m.Y);
                h = JumpQa.Mix(h, (long)m.Mode);
                if (!capture)
                { continue; }
                int phase = -1;
                if (m.Mode == MotorMode.Moving && m.Takeoffs == 0 && !m.JumpWaiting && m.X < 69.5)
                {
                    phase = 0;
                }
                else if (m.JumpWaiting)
                {
                    phase = 1;
                }
                else if (m.Mode == MotorMode.Jumping && m.Jump.T < 0.2)
                {
                    phase = 2;
                }
                else if (m.Mode == MotorMode.Jumping && m.Jump.T > 0.35)
                {
                    phase = 3;
                }
                else if (m.Mode == MotorMode.Moving && m.Landings == 1 && m.X < 72.0)
                {
                    phase = 4;
                }
                else if (m.Mode == MotorMode.Idle && m.Landings == 1 && m.Arrived)
                {
                    phase = 5;
                }
                if (phase >= 0 && json[phase] == null)
                {
                    json[phase] = JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave()));
                    nodeAt[phase] = m.Nx;
                }
            }
            Assert.IsTrue(JumpQa.AtGoal(a, 758, R), "the source run arrived");
            Assert.AreEqual(1, a.Motor.Takeoffs);
            Assert.AreEqual(71.38, a.Motor.Jump.LandX, 1e-6, "full bag: 70.1 + 1.28");
            return h;
        }

        [Test]
        public void SaveAndLoadAtEveryMotorPhase()
        {
            // One crossing by a full-bag worker that owes hop debt, saved in six phases: walking to the edge, waiting at
            // the edge, rising, falling, walking in from the short landing (71.38 -> node 719), arrived.
            // 1. Taking the saves changes nothing: the trajectory hash equals a run without saves.
            // 2. Each save loads to a worker standing still on a real floor node at -14.0 (a flight is saved as its
            //    take-off node 699, a walk-in as the landing node 711 or 712: foot 71.38 is between them), with no path;
            //    sent again it arrives. Nothing loads in the air, in the pit or inside rock.
            string[] json = new string[6];
            int[] nodeAt = new int[6];
            int id;
            long plain = SaveSource(false, new string[6], new int[6], out id);
            long saved = SaveSource(true, json, nodeAt, out id);
            Assert.AreEqual(plain, saved, "capturing a save does not disturb the simulation");
            string[] name = { "walking to the edge", "waiting at the edge", "rising", "falling", "walking in from the landing", "arrived" };
            for (int p = 0; p < 6; p++)
            {
                Assert.IsNotNull(json[p], "setup: the phase was seen: " + name[p]);
                GameWorld b = TestWorlds.NewWithoutCaves(5161);
                SaveSystem.Apply(b, JsonUtility.FromJson<SaveData>(json[p]));
                WorkerAgent c = FindWorker(b, id);
                Assert.IsNotNull(c, "the worker is in the loaded world: " + name[p]);
                b.Crew.StopWork(c, true);
                Assert.AreEqual(MotorMode.Idle, c.Motor.Mode, name[p]);
                Assert.IsFalse(c.Motor.HasPath, name[p]);
                Assert.IsFalse(c.Motor.JumpWaiting, name[p]);
                Assert.IsFalse(c.Motor.PlannedJumpActive, name[p]);
                Assert.IsTrue(b.Nav.IsValidNode(c.Motor.Nx, c.Motor.Ny), "loaded on a real node: " + name[p]);
                Assert.AreEqual(R, c.Motor.Ny, "loaded on the floor row: " + name[p]);
                Assert.AreEqual(F, c.Motor.Y, 1e-9, name[p]);
                Assert.AreEqual((c.Motor.Nx + 2) * 0.1, c.Motor.X, 1e-9, "feet on the node: " + name[p]);
                if (p == 1 || p == 2 || p == 3)
                {
                    Assert.AreEqual(699, c.Motor.Nx, "loaded on the take-off node: " + name[p]);
                }
                else if (p == 4)
                {
                    Assert.That(c.Motor.Nx, Is.InRange(711, 719), "loaded between the short landing and the edge's node");
                    Assert.AreEqual(nodeAt[p], c.Motor.Nx, "the node saved is the node loaded");
                }
                else if (p == 5)
                {
                    Assert.AreEqual(758, c.Motor.Nx);
                }
                // A save keeps material counts, not the kit's bare mass: the test bag is filled again.
                JumpQa.Load(c, 1.0);
                c.WalkSpeed = JumpQa.Walk;
                c.ClimbSpeed = JumpQa.Climb;
                int takeoffs = c.Motor.Takeoffs;
                int replans;
                Assert.IsTrue(JumpQa.Drive(b, c, 858, R, 60f, null, out replans), "sent on after loading: arrives, " + name[p]);
                Assert.AreEqual(p <= 3 ? 1 : 0, c.Motor.Takeoffs - takeoffs, "take-offs after loading: " + name[p]);
                Assert.AreEqual(0, replans, name[p]);
                Assert.AreEqual(0, c.Motor.PlannedJumpFails, name[p]);
            }
        }

        [Test]
        public void SaveAndLoadWhileMyMinerAutoMovesThroughAJump()
        {
            // My miner's right-click route over the 1.0 m pit, saved in flight: loaded standing on the take-off node 699.
            GameWorld w = JumpQa.Hall(5162, 60.0, 100.0, 6.0);
            JumpQa.Pit(w, 70.0, 1.0);
            PlayerAgent p = w.Player;
            p.CancelAll(w);
            TestWorlds.PlaceAt(w, p, 66.0, F);
            p.SetMoveInput(0, 0);
            p.IssueMove(w, 76.0, F + 0.5);
            string json = null;
            for (int i = 0; i < 30 * 60 && json == null; i++)
            {
                p.SetMoveInput(0, 0);
                w.Tick(Dt);
                if (p.Motor.Mode == MotorMode.Jumping && p.Motor.Jump.T > 0.3)
                {
                    Assert.IsTrue(p.Motor.PlannedJumpActive, "setup: the route's jump");
                    Assert.Greater(p.Motor.Y, F + 0.2, "setup: in the air");
                    json = JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave()));
                }
            }
            Assert.IsNotNull(json, "setup: my miner jumped on its route");
            GameWorld b = TestWorlds.NewWithoutCaves(5162);
            SaveSystem.Apply(b, JsonUtility.FromJson<SaveData>(json));
            PlayerAgent c = b.Player;
            Assert.AreEqual(MotorMode.Idle, c.Motor.Mode);
            Assert.AreEqual(699, c.Motor.Nx, "on the take-off node");
            Assert.AreEqual(R, c.Motor.Ny);
            Assert.AreEqual(70.1, c.Motor.X, 1e-9);
            Assert.AreEqual(F, c.Motor.Y, 1e-9);
            Assert.IsFalse(c.Motor.HasPath);
            c.SetMoveInput(0, 0);
            c.IssueMove(b, 76.0, F + 0.5);
            bool crossed = false;
            for (int i = 0; i < 30 * 60 && !crossed; i++)
            {
                c.SetMoveInput(0, 0);
                b.Tick(Dt);
                crossed = c.Motor.Mode == MotorMode.Idle && c.Motor.X > 75.0;
            }
            Assert.IsTrue(crossed, "ordered again after loading: crosses the pit");
            Assert.AreEqual(1, c.Motor.Takeoffs);
            Assert.AreEqual(F, c.Motor.Y, 1e-9);
        }

        // ------------------------------------------------------------------ my miner = worker

        /// <summary>
        /// Hall 60..130: pits 1.0 m (70) and 1.5 m (80), a 0.4 m ledge up at 90, a 1.0 m pit on the ledge (100), back down
        /// 0.4 m at 110.
        /// </summary>
        private static GameWorld MixedMap(ulong seed)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(seed);
            DebugWorldTools.Carve(w, 60.0, F, 90.0, F + 6.0);
            DebugWorldTools.Carve(w, 90.0, F + 0.4, 110.0, F + 6.0);
            DebugWorldTools.Carve(w, 110.0, F, 130.0, F + 6.0);
            DebugWorldTools.Carve(w, 70.0, F - 3.0, 71.0, F);
            DebugWorldTools.Carve(w, 80.0, F - 3.0, 81.5, F);
            DebugWorldTools.Carve(w, 100.0, F - 3.0, 101.0, F + 0.4);
            w.Nav.Refresh();
            return w;
        }

        [Test]
        public void MyMinerAndAWorkerTakeTheSameJumpsOnAMixedMap()
        {
            // Same start node, same goal, same speeds, same 60 % bag (m 0.96): the right-click route of my miner and the
            // worker's route are equal step for step, and every take-off and landing is at the same place.
            // By hand, going east: pit 70 from foot 70.1 lands 70.1 + 1.8432 = 71.9432; pit 80 (1.5 m) from 80.1 lands
            // 81.9432; the 0.4 m ledge from foot 89.8: riser cleared at arc x 0.9216 (1 - sqrt(1 - 0.8 / 0.9216)) = 0.5871,
            // back at 0.4 m at 1.2561, lands 0.669 m ahead on the ledge.
            GameWorld w = MixedMap(5163);
            PlayerAgent p = w.Player;
            p.CancelAll(w);
            TestWorlds.PlaceAt(w, p, 65.0, F);
            JumpQa.Load(p, 0.6);
            WorkerAgent a = JumpQa.Worker(w, 65.0, F, 0.6);
            a.WalkSpeed = p.WalkSpeed;
            a.ClimbSpeed = p.ClimbSpeed;
            Assert.AreEqual(p.Motor.Nx, a.Motor.Nx);
            Assert.AreEqual(JumpQa.RatioOf(p), JumpQa.RatioOf(a), 1e-3, "setup: same load ratio");
            double m = JumpQa.Mul(JumpQa.RatioOf(a));
            double mp = JumpQa.Mul(JumpQa.RatioOf(p));
            w.Paths.ClearCache();
            p.SetMoveInput(0, 0);
            p.IssueMove(w, 120.0, F + 0.5);
            List<PathStep> mine = new List<PathStep>();
            for (int i = 0; i < 120 && mine.Count == 0; i++)
            {
                p.SetMoveInput(0, 0);
                w.Tick(Dt);
                mine.AddRange(p.Motor.Path);
            }
            Assert.Greater(mine.Count, 0, "my miner got a route");
            Assert.GreaterOrEqual(JumpQa.Jumps(mine), 4, "the route jumps the two pits, the ledge and the pit on the ledge");
            PathStep last = mine[mine.Count - 1];
            w.Paths.ClearCache();
            PathQuery q = w.NewQuery(a, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = last.Nx;
            q.GoalNy = last.Ny;
            q.MaxNodes = 2000000;
            w.Paths.RunImmediate(q);
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            Assert.AreEqual(mine.Count, q.Steps.Count, "same number of steps");
            for (int i = 0; i < mine.Count; i++)
            {
                Assert.AreEqual(mine[i].Kind, q.Steps[i].Kind, "step " + i);
                Assert.AreEqual(mine[i].Nx, q.Steps[i].Nx, "step " + i);
                Assert.AreEqual(mine[i].Ny, q.Steps[i].Ny, "step " + i);
            }
            a.Motor.SetPath(w, a, q.Steps);
            List<double> mineLog = new List<double>();
            List<double> workerLog = new List<double>();
            int pSeen = 0;
            int aSeen = 0;
            for (int i = 0; i < 200 * 60 && !(JumpQa.AtGoal(a, last.Nx, last.Ny) && JumpQa.AtGoal(p, last.Nx, last.Ny)); i++)
            {
                p.SetMoveInput(0, 0);
                w.Tick(Dt);
                if (p.Motor.Landings > pSeen)
                {
                    pSeen = p.Motor.Landings;
                    mineLog.Add(p.Motor.Jump.StartX);
                    mineLog.Add(p.Motor.Jump.LandX);
                    mineLog.Add(p.Motor.Jump.LandY);
                }
                if (a.Motor.Landings > aSeen)
                {
                    aSeen = a.Motor.Landings;
                    workerLog.Add(a.Motor.Jump.StartX);
                    workerLog.Add(a.Motor.Jump.LandX);
                    workerLog.Add(a.Motor.Jump.LandY);
                }
            }
            Assert.IsTrue(JumpQa.AtGoal(a, last.Nx, last.Ny), "the worker arrived");
            Assert.IsTrue(JumpQa.AtGoal(p, last.Nx, last.Ny), "my miner arrived");
            Assert.AreEqual(0, a.Motor.PlannedJumpFails);
            Assert.AreEqual(0, p.Motor.PlannedJumpFails);
            Assert.AreEqual(workerLog.Count, mineLog.Count, "same number of jumps");
            Assert.GreaterOrEqual(workerLog.Count, 12);
            for (int i = 0; i < workerLog.Count; i++)
            {
                Assert.AreEqual(workerLog[i], mineLog[i], Math.Abs(m - mp) * 4.0 + 1e-9, "jump " + (i / 3) + " value " + (i % 3) + " (take-off x, landing x, landing y)");
            }
            Assert.AreEqual(70.1, workerLog[0], 1e-9);
            Assert.AreEqual(70.1 + 2.0 * m * m, workerLog[1], 1e-6, "first pit: take-off + 2 m^2");
            Assert.AreEqual(80.1, workerLog[3], 1e-9);
            Assert.AreEqual(80.1 + 2.0 * m * m, workerLog[4], 1e-6, "1.5 m pit");
            Assert.AreEqual(89.8, workerLog[6], 1e-9, "against the riser");
            Assert.AreEqual(89.8 + JumpQa.ArcX(m, 0.4, true) - JumpQa.ArcX(m, 0.4, false), workerLog[7], 1e-5, "ledge: xFall - xRise ahead");
            Assert.AreEqual(F + 0.4, workerLog[8], 1e-9);
        }

        // ------------------------------------------------------------------ determinism

        private static long MixedTrajectory(ulong seed, out int jumps, out int arrivals, out int fails)
        {
            GameWorld w = MixedMap(seed);
            double[] ratio = { 0.0, 0.3, 0.6, 0.7, 0.8, 1.0 };
            const int N = 12;
            WorkerAgent[] crew = new WorkerAgent[N];
            bool[] east = new bool[N];
            int[] done = new int[N];
            for (int i = 0; i < N; i++)
            {
                crew[i] = JumpQa.Worker(w, 61.0 + 0.3 * i, F, ratio[i % ratio.Length]);
                east[i] = true;
            }
            long h = 1469598103934665603L;
            for (int t = 0; t < 150 * 60; t++)
            {
                w.Tick(Dt);
                if (t == 40 * 60)
                {
                    DebugWorldTools.Carve(w, 81.5, F - 3.0, 82.1, F);
                }
                if (t == 80 * 60)
                {
                    DebugWorldTools.Carve(w, 85.0, F - 3.0, 86.0, F);
                }
                for (int i = 0; i < N; i++)
                {
                    AgentMotor m = crew[i].Motor;
                    h = JumpQa.Mix(h, m.X);
                    h = JumpQa.Mix(h, m.Y);
                    h = JumpQa.Mix(h, (long)m.Mode);
                    if (m.Airborne || m.Mode != MotorMode.Idle)
                    { continue; }
                    int gx = east[i] ? 1230 + 4 * i : 606 + 4 * i;
                    if (m.Nx == gx && m.Ny == R)
                    {
                        done[i]++;
                        east[i] = !east[i];
                        gx = east[i] ? 1230 + 4 * i : 606 + 4 * i;
                    }
                    m.Broken = false;
                    PathQuery q = JumpQa.Plan(w, crew[i], gx, R);
                    if (q.Status == QueryStatus.Succeeded)
                    {
                        m.SetPath(w, crew[i], q.Steps);
                    }
                    h = JumpQa.Mix(h, (long)q.Steps.Count);
                }
            }
            jumps = 0;
            arrivals = int.MaxValue;
            fails = 0;
            for (int i = 0; i < N; i++)
            {
                jumps += crew[i].Motor.Takeoffs;
                fails += crew[i].Motor.PlannedJumpFails;
                arrivals = Math.Min(arrivals, done[i]);
                Assert.AreEqual(0, crew[i].Motor.EmbeddedCount);
            }
            return h;
        }

        [Test]
        public void SameSeedSameTrajectoriesOnAMixedMap()
        {
            // Twelve workers of six loads shuttle 150 s over pits, a ledge and a drop; the 1.5 m pit grows to 2.1 m at 40 s
            // and a new pit opens at 80 s. Position and mode of every worker at every tick, and the length of every
            // route handed out, go into one hash. Two fresh worlds from one seed must give the same hash.
            int j1;
            int j2;
            int a1;
            int a2;
            int f1;
            int f2;
            long h1 = MixedTrajectory(9102, out j1, out a1, out f1);
            long h2 = MixedTrajectory(9102, out j2, out a2, out f2);
            Debug.Log("WP5 QA determinism: hash " + h1 + " / " + h2 + ", take-offs " + j1 + " / " + j2 + ", fewest arrivals " + a1 + ", planned-jump failures " + f1);
            Assert.AreEqual(h1, h2, "same seed, same trajectories");
            Assert.AreEqual(j1, j2);
            Assert.Greater(j1, 40, "the compared run is about jumping");
            Assert.GreaterOrEqual(a1, 1, "every worker crossed the hall at least once (nobody stuck)");
        }

        // ------------------------------------------------------------------ maps without jumps

        private static long FlatRoundTrip(bool jumpRules, double load, out int ticksOut, out int ticksBack, out long traces)
        {
            GameWorld w = JumpQa.Hall(5164, 60.0, 100.0, 6.0);
            if (!jumpRules)
            {
                w.Nav.Jumps = null;
            }
            WorkerAgent a = JumpQa.Worker(w, 62.0, F, load);
            long h = 1469598103934665603L;
            ticksOut = 0;
            ticksBack = 0;
            for (int leg = 0; leg < 2; leg++)
            {
                int goal = leg == 0 ? 918 : 618;
                PathQuery q = JumpQa.Plan(w, a, goal, R);
                Assert.AreEqual(QueryStatus.Succeeded, q.Status);
                Assert.AreEqual(0, JumpQa.Jumps(q.Steps));
                h = JumpQa.Mix(h, (long)q.Steps.Count);
                h = JumpQa.Mix(h, (double)q.CostSeconds);
                a.Motor.SetPath(w, a, q.Steps);
                int n = 0;
                while (n < 4000 && !JumpQa.AtGoal(a, goal, R))
                {
                    w.Tick(Dt);
                    n++;
                    h = JumpQa.Mix(h, a.Motor.X);
                    h = JumpQa.Mix(h, a.Motor.Y);
                }
                if (leg == 0)
                {
                    ticksOut = n;
                }
                else
                {
                    ticksBack = n;
                }
            }
            Assert.AreEqual(0, a.Motor.Takeoffs);
            traces = w.Nav.Jumps != null ? w.Nav.Jumps.Traces + w.Nav.Jumps.Emitted : 0;
            return h;
        }

        [Test]
        public void RoundTripOnAMapWithoutJumpsIsThePreWp5Value()
        {
            // Flat hall, node 618 (foot 62.0) to node 918 (foot 92.0) and back: 30.0 m each way at 1.1111111 m/s =
            // 27.0 s = 1620 ticks of 1/60 s (the pre-WP5 walking value; one more tick allowed for float rounding of
            // speed x dt). A loaded worker walks at the same speed (workers are not slowed, DECISIONS RC-2).
            // The same world without jump rules (the pre-WP5 graph) gives the same route, cost and trajectory bit for bit.
            for (int k = 0; k < 2; k++)
            {
                double load = k == 0 ? 0.0 : 1.0;
                int outOn;
                int backOn;
                int outOff;
                int backOff;
                long tracesOn;
                long tracesOff;
                long on = FlatRoundTrip(true, load, out outOn, out backOn, out tracesOn);
                long off = FlatRoundTrip(false, load, out outOff, out backOff, out tracesOff);
                Debug.Log("WP5 QA flat round trip, load " + load + ": " + outOn + " + " + backOn + " ticks with jump rules, " + outOff + " + " + backOff + " without");
                Assert.That(outOn, Is.InRange(1620, 1621), "30 m out = 27.0 s, load " + load);
                Assert.That(backOn, Is.InRange(1620, 1621), "30 m back = 27.0 s, load " + load);
                Assert.AreEqual(outOff, outOn, "same as without jump rules, load " + load);
                Assert.AreEqual(backOff, backOn);
                Assert.AreEqual(off, on, "route, cost and every position equal with and without jump rules, load " + load);
                Assert.AreEqual(0L, tracesOn, "no flight traced and no edge emitted on a flat hall");
            }
        }

        // ------------------------------------------------------------------ caches against a fresh answer

        private struct StepSink : INavEdgeSink
        {
            public int Tx;
            public int Ty;
            public bool Jump;
            public byte Bit;
            public bool Found;

            public void OnEdge(ref NavEdge e)
            {
                if (e.Tx != Tx || e.Ty != Ty)
                { return; }
                if (Jump ? (e.Kind == StepKind.Jump && (e.JumpMask & Bit) != 0) : e.Kind != StepKind.Jump)
                {
                    Found = true;
                }
            }
        }

        private static void AssertRouteIsLegal(GameWorld w, PathQuery q, string what)
        {
            int px = q.StartNx;
            int py = q.StartNy;
            for (int i = 0; i < q.Steps.Count; i++)
            {
                PathStep st = q.Steps[i];
                StepSink s = new StepSink { Tx = st.Nx, Ty = st.Ny, Jump = st.Kind == StepKind.Jump, Bit = (byte)(1 << (int)q.JumpClass) };
                NavEdges.All(w.Nav, w.Engine, px, py, ref s);
                Assert.IsTrue(s.Found, what + ": step " + i + " " + st + " from (" + px + "," + py + ") is not a move of the live graph for band " + q.JumpClass);
                px = st.Nx;
                py = st.Ny;
            }
        }

        [Test]
        public void CachedEdgesAndClusterGraphMatchAFreshAnswerAfterRandomTerrainEdits()
        {
            // 50 random edits (pits, blocks on the floor, some off the 0.1 m grid by 3 cm) in a 4 m high hall. After each:
            // 1. every floor node's jump edge from the long-lived cache (dropped only around changes) equals the answer
            //    of a brand-new rule set that has never seen the map - mask and landing node;
            // 2. every 5th edit: for each load band the flat route and the hierarchical route cost the same and every
            //    step of both is a move of the live graph for that band (no stale jump in a cluster).
            GameWorld w = JumpQa.Hall(5165, 60.0, 110.0, 4.0);
            JumpEdgeRules live = w.Nav.Jumps;
            BalanceData bal = w.Defs.Balance;
            WorkerAgent[] band = { JumpQa.Worker(w, 61.0, F, 0.0), JumpQa.Worker(w, 61.0, F, 0.7), JumpQa.Worker(w, 61.0, F, 1.0) };
            System.Random rng = new System.Random(20261206);
            int compared = 0;
            int withEdge = 0;
            int routes = 0;
            int jumpSteps = 0;
            for (int op = 0; op < 50; op++)
            {
                double x = 63.0 + rng.Next(0, 400) * 0.1 + (rng.Next(0, 5) == 0 ? 0.03 : 0.0);
                double width = 0.1 * rng.Next(1, 27);
                if (x + width > 105.0)
                {
                    width = 105.0 - x;
                }
                if (rng.Next(0, 3) != 0)
                {
                    DebugWorldTools.Carve(w, x, F - 0.1 * rng.Next(1, 31), x + width, F + 0.1 * rng.Next(0, 3));
                }
                else
                {
                    JumpQa.Fill(w, x, F - 0.1 * rng.Next(0, 12), x + Math.Min(width, 1.2), F + 0.1 * rng.Next(1, 7));
                }
                w.Nav.Refresh();
                JumpEdgeRules fresh = new JumpEdgeRules(bal.JumpCfg, bal.jumpPlanMaxDropMeters, w.Nav.W, w.Nav.H);
                for (int ny = R - 31; ny <= R + 8; ny++)
                {
                    for (int nx = 596; nx <= 1096; nx++)
                    {
                        NavFlags f = w.Nav.Flags(nx, ny);
                        if ((f & NavFlags.Fit) == 0 || (f & NavFlags.Floor) == 0)
                        { continue; }
                        for (int d = -1; d <= 1; d += 2)
                        {
                            int tx;
                            int ty;
                            byte cached = NavJumps.EdgeMask(w.Nav, w.Engine, nx, ny, d, out tx, out ty);
                            w.Nav.Jumps = fresh;
                            int fx;
                            int fy;
                            byte now = NavJumps.EdgeMask(w.Nav, w.Engine, nx, ny, d, out fx, out fy);
                            w.Nav.Jumps = live;
                            compared++;
                            if (now != 0)
                            {
                                withEdge++;
                            }
                            if (cached != now || (now != 0 && (tx != fx || ty != fy)))
                            {
                                Assert.Fail("edit " + op + ": node (" + nx + "," + ny + ") side " + d + ": cached mask " + cached + " to (" + tx + "," + ty + "), fresh mask " + now + " to (" + fx + "," + fy + ")");
                            }
                        }
                    }
                }
                if (op % 5 != 4)
                { continue; }
                for (int k = 0; k < band.Length; k++)
                {
                    PathQuery flat = JumpQa.PlanWith(w, band[k], 1078, R, false);
                    PathQuery hier = JumpQa.PlanWith(w, band[k], 1078, R, true);
                    Assert.AreEqual(flat.Status, hier.Status, "edit " + op + " band " + k + ": both planners agree on reachability");
                    if (flat.Status != QueryStatus.Succeeded)
                    { continue; }
                    Assert.IsTrue(hier.UsedHierarchy, "edit " + op);
                    AssertRouteIsLegal(w, flat, "edit " + op + " flat band " + k);
                    AssertRouteIsLegal(w, hier, "edit " + op + " hierarchical band " + k);
                    Assert.AreEqual(flat.CostSeconds, hier.CostSeconds, 1e-3 + flat.CostSeconds * 1e-4, "edit " + op + " band " + k + ": same cost from both planners");
                    routes++;
                    jumpSteps += JumpQa.Jumps(flat.Steps);
                }
            }
            Debug.Log("WP5 QA differential: " + compared + " node sides compared, " + withEdge + " with a jump edge, " + routes + " route pairs, " + jumpSteps + " jump steps in the flat routes, cache drops " + live.CacheDrops);
            Assert.Greater(withEdge, 50, "the edits produced jump edges to compare");
            Assert.Greater(routes, 9);
            Assert.Greater(jumpSteps, 5, "the compared routes use jumps");
        }

        [Test]
        public void CentimetreTerrainNeverMakesPlanAndFlightDisagree()
        {
            // Pits whose rims are off the 0.1 m nav grid (terrain is 1 cm). Whatever the graph decides there, a worker
            // that is given a jump must land it: no failed planned jump on ground that did not change, never in the pit
            // after a take-off, and every worker arrives. Loads at both ends of each band.
            double[] start = { 70.03, 70.0, 70.07, 70.05, 70.0, 70.09 };
            double[] width = { 1.0, 1.47, 1.83, 2.21, 2.26, 0.44 };
            double[] ratio = { 0.0, 0.5, 0.51, 0.75, 0.76, 1.0 };
            int fails = 0;
            int takeoffs = 0;
            System.Text.StringBuilder log = new System.Text.StringBuilder();
            for (int i = 0; i < start.Length; i++)
            {
                GameWorld w = JumpQa.Hall(5166, 60.0, 100.0, 6.0);
                JumpQa.Pit(w, start[i], width[i]);
                for (int k = 0; k < ratio.Length; k++)
                {
                    WorkerAgent a = JumpQa.Worker(w, 65.0, F, ratio[k]);
                    bool fell = false;
                    int replans;
                    bool there = JumpQa.Drive(w, a, 858, R, 120f, () =>
                    {
                        if (a.Motor.Landings > 0 && a.Motor.Jump.LandY < F - 1e-6)
                        {
                            fell = true;
                        }
                    }, out replans);
                    fails += a.Motor.PlannedJumpFails;
                    takeoffs += a.Motor.Takeoffs;
                    log.Append("pit ").Append(start[i]).Append('+').Append(width[i]).Append(" load ").Append(ratio[k]).Append(": take-offs ").Append(a.Motor.Takeoffs).Append(" fails ").Append(a.Motor.PlannedJumpFails).Append(" replans ").Append(replans).Append((char)10);
                    Assert.IsTrue(there, "arrived: pit " + start[i] + " + " + width[i] + ", load " + ratio[k]);
                    Assert.IsFalse(fell, "a take-off came down in the pit: pit " + start[i] + " + " + width[i] + ", load " + ratio[k]);
                    Assert.AreEqual(0, a.Motor.EmbeddedCount);
                }
            }
            Debug.Log("WP5 QA centimetre pits: take-offs " + takeoffs + ", planned-jump failures " + fails + "\n" + log);
            Assert.Greater(takeoffs, 10, "the off-grid pits are jumped");
            Assert.AreEqual(0, fails, "plan and flight agree on unchanged ground");
        }

        // ------------------------------------------------------------------ allocation

        [Test]
        public void SteadyStateJumpingAllocatesNothing()
        {
            // The motor alone (clock + AgentMotor.Update) for three workers (0 %, 70 %, 100 %) going east and back west
            // over the mixed map: walking, waiting out hop debt, taking off, wall contact at the ledge, short landings
            // and the walk-in. Then a refused take-off (planned empty over a 2.0 m pit, full at the edge), and edge looks
            // from the cache. One warm-up pass, then GC.Alloc samples must be 0.
            GameWorld w = MixedMap(5167);
            double[] ratio = { 0.0, 0.7, 1.0 };
            WorkerAgent[] crew = new WorkerAgent[3];
            PathQuery[] east = new PathQuery[3];
            PathQuery[] west = new PathQuery[3];
            for (int i = 0; i < 3; i++)
            {
                crew[i] = JumpQa.Worker(w, 62.0, F, ratio[i]);
                east[i] = JumpQa.Plan(w, crew[i], 1250, R);
                Assert.AreEqual(QueryStatus.Succeeded, east[i].Status, "east route " + i);
                TestWorlds.PlaceAt(w, crew[i], 125.2, F);
                west[i] = JumpQa.Plan(w, crew[i], 618, R);
                Assert.AreEqual(QueryStatus.Succeeded, west[i].Status, "west route " + i);
            }
            Assert.GreaterOrEqual(JumpQa.Jumps(east[0].Steps), 4);
            Assert.GreaterOrEqual(JumpQa.Jumps(east[2].Steps), 3);
            int waits = 0;
            bool allThere = false;
            Action follow = () =>
            {
                for (int leg = 0; leg < 2; leg++)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        crew[i].Motor.SetPath(w, crew[i], leg == 0 ? east[i].Steps : west[i].Steps);
                    }
                    int gx = leg == 0 ? 1250 : 618;
                    allThere = false;
                    for (int t = 0; t < 12000 && !allThere; t++)
                    {
                        w.Clock.AdvanceExact(Dt);
                        allThere = true;
                        for (int i = 0; i < 3; i++)
                        {
                            crew[i].Motor.Update(w, crew[i], Dt);
                            waits += crew[i].Motor.JumpWaiting ? 1 : 0;
                            allThere &= JumpQa.AtGoal(crew[i], gx, R);
                        }
                    }
                    if (!allThere)
                    { return; }
                }
            };
            GameWorld w2 = JumpQa.Hall(5168, 60.0, 100.0, 6.0);
            JumpQa.Pit(w2, 70.0, 2.0);
            WorkerAgent refused = JumpQa.Worker(w2, 69.0, F, 0.0);
            PathQuery over = JumpQa.Plan(w2, refused, 758, R);
            Assert.AreEqual(1, JumpQa.Jumps(over.Steps));
            long sum = 0;
            Action refuse = () =>
            {
                refused.Motor.Broken = false;
                refused.Motor.SetPath(w2, refused, over.Steps);
                for (int t = 0; t < 600 && !refused.Motor.Broken; t++)
                {
                    w2.Clock.AdvanceExact(Dt);
                    refused.Motor.Update(w2, refused, Dt);
                }
                int tx;
                int ty;
                for (int i = 0; i < 2000; i++)
                {
                    sum += NavJumps.EdgeMask(w2.Nav, w2.Engine, 699, R, 1, out tx, out ty);
                    sum += NavJumps.EdgeExists(w2.Nav, w2.Engine, 699, R, 719, R, LoadClass.Light) ? 1 : 0;
                }
            };
            JumpQa.RequireCounter();
            for (int i = 0; i < 3; i++)
            {
                TestWorlds.PlaceAt(w, crew[i], 62.0, F);
            }
            follow();
            Assert.IsTrue(allThere, "warm-up pass arrived");
            int takeoffsWarm = crew[0].Motor.Takeoffs + crew[1].Motor.Takeoffs + crew[2].Motor.Takeoffs;
            int samples = JumpQa.GcSamples(follow);
            Assert.IsTrue(allThere, "measured pass arrived");
            int takeoffs = crew[0].Motor.Takeoffs + crew[1].Motor.Takeoffs + crew[2].Motor.Takeoffs - takeoffsWarm;
            Assert.AreEqual(0, crew[0].Motor.PlannedJumpFails + crew[1].Motor.PlannedJumpFails + crew[2].Motor.PlannedJumpFails);
            Assert.Greater(takeoffs, 12, "the measured pass is about jumping");
            Debug.Log("WP5 QA allocation: measured pass take-offs " + takeoffs + ", ticks spent waiting at an edge " + waits + ", GC.Alloc samples " + samples);
            Assert.AreEqual(0, samples, "GC.Alloc samples while three workers follow jump routes there and back");
            JumpQa.Load(refused, 1.0);
            refuse();
            Assert.IsTrue(refused.Motor.Broken, "setup: the take-off was refused");
            Assert.AreEqual(0, refused.Motor.Takeoffs);
            TestWorlds.PlaceAt(w2, refused, 69.0, F);
            int fails = refused.Motor.PlannedJumpFails;
            samples = JumpQa.GcSamples(refuse);
            Assert.AreEqual(fails + 1, refused.Motor.PlannedJumpFails, "the measured pass refused a take-off");
            Assert.Greater(sum, 0L);
            Assert.AreEqual(0, samples, "GC.Alloc samples for a refused take-off and 4,000 cached edge looks");
        }

        // ------------------------------------------------------------------ autonomous long run with caves
    }
}
