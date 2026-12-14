using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// WP4j pure jump/load model (design Logs/Overhaul_v5/design/jump.md section 9). Expected values are closed forms written
    /// here from the design formulas, never read back from JumpPhysics. Maps are nav-cell predicates (0.1 m cells, body 4 x 12).
    /// </summary>
    public class JumpPhysicsTests
    {
        private const double Walk = 1.1111111;
        private const double G = 9.8;
        private const double Tight = 1e-9;
        private static readonly double Sq = Math.Sqrt(G);
        private static readonly double T0 = 2.0 / Math.Sqrt(G);

        private static JumpConfig Cfg()
        {
            return JumpConfig.Create(0.5, 2.0, G, G, 14.0, HopRecovery.Binary, 2.0);
        }

        private static JumpConfig Cfg(HopRecovery recovery, double capacity)
        {
            return JumpConfig.Create(0.5, 2.0, G, G, 14.0, recovery, capacity);
        }

        // ------------------------------------------------------------------ maps (nav cells; solid = true)

        private struct FlatMap : ISolidCells
        {
            public bool Solid(int x, int y)
            {
                return y < 0;
            }
        }

        private struct CorrMap : ISolidCells
        {
            public int C;

            public bool Solid(int x, int y)
            {
                return y < 0 || y >= C;
            }
        }

        /// <summary>Same-height gap of Cols columns after the take-off edge column 0, pit floor 4 m down.</summary>
        private struct GapMap : ISolidCells
        {
            public int Cols;

            public bool Solid(int x, int y)
            {
                return (y < 0 && (x <= 0 || x >= Cols + 1)) || y < -40;
            }
        }

        /// <summary>Ledge S rows high starting D columns after the front edge (column 12) of take-off node 8.</summary>
        private struct StepMap : ISolidCells
        {
            public int S;
            public int D;

            public bool Solid(int x, int y)
            {
                return y < 0 || (x >= 12 + D && y < S);
            }
        }

        private struct WallMap : ISolidCells
        {
            public bool Solid(int x, int y)
            {
                return y < 0 || x >= 22;
            }
        }

        private struct CornerMap : ISolidCells
        {
            public bool Solid(int x, int y)
            {
                return y < 0 || (x == 12 && y == 12);
            }
        }

        /// <summary>Editable map; outside the rectangle is solid.</summary>
        private struct GridMap : ISolidCells
        {
            public bool[] Cells;
            public int X0;
            public int Y0;
            public int Width;
            public int Height;

            public bool Solid(int x, int y)
            {
                int ix = x - X0;
                int iy = y - Y0;
                if (ix < 0 || iy < 0 || ix >= Width || iy >= Height)
                { return true; }
                return Cells[iy * Width + ix];
            }

            public void Set(int x, int y, bool solid)
            {
                Cells[(y - Y0) * Width + (x - X0)] = solid;
            }
        }

        private static GridMap NewGrid(int x0, int y0, int width, int height)
        {
            GridMap g = new GridMap();
            g.Cells = new bool[width * height];
            g.X0 = x0;
            g.Y0 = y0;
            g.Width = width;
            g.Height = height;
            return g;
        }

        private struct CountingProbe<TProbe> : IJumpProbe where TProbe : struct, IJumpProbe
        {
            public TProbe Inner;
            public int Calls;

            public int BodyW
            {
                get { return Inner.BodyW; }
            }

            public int BodyH
            {
                get { return Inner.BodyH; }
            }

            public NavFlags Flags(int nx, int ny)
            {
                Calls++;
                return Inner.Flags(nx, ny);
            }
        }

        private static CellProbe<T> Probe<T>(T cells) where T : struct, ISolidCells
        {
            return new CellProbe<T>(cells, 4, 12);
        }

        private static JumpResult Trace<T>(T cells, double footX, JumpParams p) where T : struct, ISolidCells
        {
            CellProbe<T> probe = Probe(cells);
            JumpResult r;
            JumpPhysics.Trace(ref probe, footX, 0.0, in p, 10.0, out r);
            return r;
        }

        // ------------------------------------------------------------------ T1-T7 load and free flight

        [Test]
        public void LoadMultiplierMatchesSpecTable()
        {
            long[] grams = { 0, 1250, 2450, 2500, 3000, 3500, 3750, 4000, 4500, 5000 };
            double[] want = { 1.0, 1.0, 1.0, 1.0, 0.96, 0.92, 0.90, 0.88, 0.84, 0.80 };
            for (int i = 0; i < grams.Length; i++)
            {
                Assert.AreEqual(want[i], JumpPhysics.LoadMultiplier(grams[i], 5000), 1e-6, "r = " + grams[i] / 5000.0);
            }
            Assert.AreEqual(0.88, JumpPhysics.LoadMultiplier(65536000, 81920000), 1e-6, "80 % of a large upgraded bag");
        }

        [Test]
        public void LoadMultiplierClampsBadInput()
        {
            Assert.AreEqual(0.8, JumpPhysics.LoadMultiplier(3000, 0), 1e-12, "mass in a zero-capacity bag reads as full (formula limit), never NaN");
            Assert.AreEqual(0.8, JumpPhysics.LoadMultiplier(3000, -1), 1e-12);
            Assert.AreEqual(1.0, JumpPhysics.LoadMultiplier(0, 0), 1e-12, "an empty zero-capacity bag is not slowed (unlike Backpack.Fill01)");
            Assert.AreEqual(1.0, JumpPhysics.LoadMultiplier(-500, 5000), 1e-12);
            Assert.AreEqual(0.8, JumpPhysics.LoadMultiplier(7000, 5000), 1e-12, "overweight clamps to r = 1");
            Assert.AreEqual(0.8, JumpPhysics.LoadMultiplier(long.MaxValue, 1), 1e-12);
            Assert.AreEqual(1.0, JumpPhysics.LoadMultiplier(1, long.MaxValue), 1e-12);
            Assert.AreEqual(1.0 - 0.2 * (0.5002 - 0.5) / 0.5, JumpPhysics.LoadMultiplier(2501, 5000), 1e-12);
            Assert.AreEqual(LoadClass.Light, JumpPhysics.ClassOf(2500, 5000));
            Assert.AreEqual(LoadClass.Medium, JumpPhysics.ClassOf(2501, 5000));
            Assert.AreEqual(LoadClass.Medium, JumpPhysics.ClassOf(3750, 5000));
            Assert.AreEqual(LoadClass.Heavy, JumpPhysics.ClassOf(3751, 5000));
            Assert.AreEqual(LoadClass.Light, JumpPhysics.ClassOf(0, 0));
            Assert.AreEqual(LoadClass.Heavy, JumpPhysics.ClassOf(1, 0));
            Assert.AreEqual(1.0, JumpPhysics.ClassMultiplier(LoadClass.Light), 1e-12);
            Assert.AreEqual(0.9, JumpPhysics.ClassMultiplier(LoadClass.Medium), 1e-12);
            Assert.AreEqual(0.8, JumpPhysics.ClassMultiplier(LoadClass.Heavy), 1e-12);
        }

        [Test]
        public void SetAEmptyMatchesClosedForm()
        {
            JumpConfig cfg = Cfg();
            JumpParams p = JumpPhysics.Make(Walk, 1.0, in cfg);
            Assert.AreEqual(Sq, p.Vy, Tight);
            Assert.AreEqual(1.0 / Sq, p.ApexTime, Tight);
            Assert.AreEqual(2.0 / Sq, p.AirTime, Tight);
            Assert.AreEqual(0.5, p.Apex, Tight);
            Assert.AreEqual(Sq, p.Vx, Tight, "air speed = 2 m / air time");
            Assert.AreEqual(2.0, p.Distance, Tight);
            Assert.IsTrue(p.Full);
            // Set G (rise gravity 4.9, fall 9.8): same apex and distance, slower rise.
            JumpConfig g = JumpConfig.Create(0.5, 2.0, 4.9, G, 14.0, HopRecovery.Binary, 2.0);
            double vy = Math.Sqrt(2.0 * 4.9 * 0.5);
            double t = vy / 4.9 + Math.Sqrt(2.0 * 0.5 / G);
            JumpParams q = JumpPhysics.Make(Walk, 1.0, in g);
            Assert.AreEqual(vy, q.Vy, Tight);
            Assert.AreEqual(t, q.AirTime, Tight);
            Assert.AreEqual(2.0 / t, q.Vx, Tight);
            Assert.AreEqual(2.0, q.Distance, Tight);
            Assert.AreEqual(0.5, q.Apex, Tight);
        }

        [Test]
        public void LoadScalesDistanceApexAndTimeOnce()
        {
            JumpConfig cfg = Cfg();
            double[] ms = { 0.96, 0.92, 0.90, 0.88, 0.84, 0.80 };
            for (int i = 0; i < ms.Length; i++)
            {
                double m = ms[i];
                JumpParams p = JumpPhysics.Make(Walk, m, 1, true, in cfg);
                Assert.AreEqual(2.0 * m * m, p.Distance, Tight, "D = 2 m^2 at m " + m);
                Assert.AreEqual(0.5 * m * m, p.Apex, Tight, "apex = 0.5 m^2 at m " + m);
                Assert.AreEqual(T0 * m, p.AirTime, Tight, "T = T0 m at m " + m);
            }
            Assert.AreEqual(1.28, JumpPhysics.Make(Walk, 0.8, 1, true, in cfg).Distance, 1e-9, "spec 7.3 example 2 m -> 1.28 m");
        }

        [Test]
        public void AirSpeedIsMaxOfWalkAndBase()
        {
            JumpConfig cfg = Cfg();
            Assert.AreEqual(2.0, JumpPhysics.Make(0.8333333, 1.0, 1, true, in cfg).Distance, Tight);
            Assert.AreEqual(2.0, JumpPhysics.Make(2.5, 1.0, 1, true, in cfg).Distance, Tight);
            Assert.AreEqual(3.6 * T0, JumpPhysics.Make(3.6, 1.0, 1, true, in cfg).Distance, Tight);
            Assert.AreEqual(4.2 * T0, JumpPhysics.Make(4.2, 1.0, 1, true, in cfg).Distance, Tight);
            Assert.AreEqual(2.6832816, JumpPhysics.Make(4.2, 1.0, 1, true, in cfg).Distance, 1e-6);
        }

        [Test]
        public void ShortJumpUsesWalkAndNoDoubleLoad()
        {
            JumpConfig cfg = Cfg();
            JumpParams heavy = JumpPhysics.Make(Walk, 0.8, 1, false, in cfg);
            Assert.AreEqual(0.8 * Walk, heavy.Vx, Tight, "m once: 0.8889, not 0.7111");
            Assert.AreEqual(0.8 * Walk, heavy.WalkEff, Tight);
            JumpParams empty = JumpPhysics.Make(Walk, 1.0, 1, false, in cfg);
            Assert.AreEqual(Walk * T0, empty.Distance, Tight);
            Assert.AreEqual(0.7098628, empty.Distance, 1e-6);
            Assert.IsFalse(empty.Full);
        }

        [Test]
        public void PositionAtIncludesFallCap()
        {
            JumpConfig cfg = Cfg();
            JumpParams p = JumpPhysics.Make(Walk, 1.0, in cfg);
            double dx;
            double dy;
            JumpPhysics.PositionAt(in p, 0.1, out dx, out dy);
            Assert.AreEqual(Sq * 0.1, dx, Tight);
            Assert.AreEqual(Sq * 0.1 - 0.5 * G * 0.01, dy, Tight);
            JumpPhysics.PositionAt(in p, 1.0 / Sq, out dx, out dy);
            Assert.AreEqual(1.0, dx, Tight);
            Assert.AreEqual(0.5, dy, Tight);
            JumpPhysics.PositionAt(in p, 2.0 / Sq, out dx, out dy);
            Assert.AreEqual(2.0, dx, Tight);
            Assert.AreEqual(0.0, dy, Tight);
            double t = 1.0 / Sq + 14.0 / G + 1.0;
            JumpPhysics.PositionAt(in p, t, out dx, out dy);
            Assert.AreEqual(Sq * t, dx, Tight);
            Assert.AreEqual(8.6026311, dx, 1e-6);
            Assert.AreEqual(0.5 - 10.0 - 14.0, dy, 1e-9, "10 m to reach 14 m/s, then 14 m in the next second");
            Assert.AreEqual(1.0 / Sq - Math.Sqrt(2.0 * 0.1 / G), JumpPhysics.RiseTimeTo(in p, 0.4), Tight);
            Assert.AreEqual(1.0 / Sq + Math.Sqrt(2.0 * 0.1 / G), JumpPhysics.FallTimeTo(in p, 0.4), Tight);
            Assert.IsTrue(double.IsPositiveInfinity(JumpPhysics.RiseTimeTo(in p, 0.6)));
        }

        // ------------------------------------------------------------------ T8-T14 grid rules

        [Test]
        public void FlatJumpIsTwoMetresBothWays()
        {
            JumpConfig cfg = Cfg();
            JumpResult r = Trace(new FlatMap(), 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.AreEqual(JumpStart.Started, r.Start);
            Assert.IsTrue(r.Landed);
            Assert.AreEqual(2.0 / Sq, r.AirTime, Tight);
            Assert.AreEqual(3.0, r.LandX, Tight);
            Assert.AreEqual(0.0, r.LandY, Tight);
            Assert.AreEqual(28, r.LandNx);
            Assert.IsFalse(r.HitWall);
            Assert.IsFalse(r.HitCeiling);
            JumpResult l = Trace(new FlatMap(), 1.0, JumpPhysics.Make(Walk, 1.0, -1, true, in cfg));
            Assert.AreEqual(-1.0, l.LandX, Tight, "left = right");
            Assert.AreEqual(-12, l.LandNx);
            Assert.AreEqual(2.0 / Sq, l.AirTime, Tight);
            JumpResult off = Trace(new FlatMap(), 1.037, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.AreEqual(3.037, off.LandX, Tight, "landing X is continuous, not snapped (N4)");
            Assert.AreEqual(28, off.LandNx);
        }

        [Test]
        public void GapLimitsPerLoad()
        {
            JumpConfig cfg = Cfg();
            AssertGap(22, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg), true, 0);
            JumpResult r22 = Trace(new GapMap { Cols = 22 }, 0.2, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.AreEqual(2.2, r22.LandX, Tight);
            Assert.AreEqual(20, r22.LandNx);
            Assert.AreEqual(0.1, r22.LandSupport, Tight);
            AssertGap(23, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg), false, -1);
            AssertGap(18, JumpPhysics.Make(Walk, 0.9, 1, true, in cfg), true, 0);
            AssertGap(19, JumpPhysics.Make(Walk, 0.9, 1, true, in cfg), false, 1);
            AssertGap(15, JumpPhysics.Make(Walk, 0.8, 1, true, in cfg), true, 0);
            JumpResult r15 = Trace(new GapMap { Cols = 15 }, 0.2, JumpPhysics.Make(Walk, 0.8, 1, true, in cfg));
            Assert.AreEqual(0.08, r15.LandSupport, 1e-9, "1.28 m lands 8 cm over the far edge");
            AssertGap(16, JumpPhysics.Make(Walk, 0.8, 1, true, in cfg), false, -1);
            AssertGap(9, JumpPhysics.Make(Walk, 1.0, 1, false, in cfg), true, 0);
            AssertGap(10, JumpPhysics.Make(Walk, 1.0, 1, false, in cfg), false, 1);
        }

        /// <summary>slides: -1 = do not check, otherwise the expected slide count.</summary>
        private static void AssertGap(int gap, JumpParams p, bool sameHeight, int slides)
        {
            JumpResult r = Trace(new GapMap { Cols = gap }, 0.2, p);
            Assert.AreEqual(JumpStart.Started, r.Start);
            string ctx = "gap " + gap + " cells, m " + p.LoadMul + (p.Full ? " full" : " short");
            Assert.AreEqual(sameHeight, r.Landed && r.LandNy == 0, ctx);
            if (!sameHeight)
            {
                Assert.IsTrue(r.Landed, ctx + ": falls to the pit floor");
                Assert.AreEqual(-40, r.LandNy, ctx);
            }
            if (slides >= 0)
            {
                Assert.AreEqual(slides, r.Slides, ctx);
            }
        }

        [Test]
        public void CeilingContactPassesOverlapBumps()
        {
            JumpConfig cfg = Cfg();
            JumpResult touch = Trace(new CorrMap { C = 17 }, 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.IsFalse(touch.HitCeiling, "head exactly at the ceiling is contact, not a bump");
            Assert.AreEqual(3.0, touch.LandX, Tight);
            JumpResult bump = Trace(new CorrMap { C = 16 }, 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.IsTrue(bump.HitCeiling);
            Assert.AreEqual((Sq + 1.4) / G, bump.AirTime, Tight);
            Assert.AreEqual(2.0 + 1.4 / Sq, bump.LandX, Tight);
            Assert.AreEqual(22, bump.LandNx);
            JumpResult heavy = Trace(new CorrMap { C = 16 }, 1.0, JumpPhysics.Make(Walk, 0.8, 1, true, in cfg));
            Assert.IsFalse(heavy.HitCeiling, "0.32 m apex clears a 1.6 m corridor");
            Assert.AreEqual(2.28, heavy.LandX, Tight);
            CellProbe<CorrMap> low = Probe(new CorrMap { C = 12 });
            JumpParams p = JumpPhysics.Make(Walk, 1.0, 1, true, in cfg);
            JumpState s;
            Assert.AreEqual(JumpStart.NoHeadroom, JumpPhysics.Begin(ref low, 1.0, 0.0, in p, out s));
            Assert.IsFalse(s.Landed);
            Assert.AreEqual(0, s.Events);
        }

        [Test]
        public void WallStopsHorizontalOnly()
        {
            JumpConfig cfg = Cfg();
            JumpResult r = Trace(new WallMap(), 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.IsTrue(r.HitWall);
            Assert.IsFalse(r.HitCeiling);
            Assert.AreEqual(2.0 / Sq, r.AirTime, Tight, "the wall does not change the vertical motion");
            Assert.AreEqual(2.0, r.LandX, Tight, "body face stops at the wall 1.0 m ahead");
            Assert.AreEqual(18, r.LandNx);
        }

        [Test]
        public void StepUpRules()
        {
            JumpConfig cfg = Cfg();
            JumpResult up = Trace(new StepMap { S = 4, D = 0 }, 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.IsTrue(up.Landed);
            Assert.AreEqual(0.4, up.LandY, Tight, "jumping against a 0.4 m ledge climbs it");
            Assert.AreEqual((Sq + 1.4) / G, up.AirTime, Tight);
            Assert.AreEqual(1.0 + 2.8 / Sq, up.LandX, Tight);
            Assert.AreEqual(17, up.LandNx);
            Assert.IsTrue(up.HitWall);
            JumpResult tall = Trace(new StepMap { S = 5, D = 0 }, 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.AreEqual(0.0, tall.LandY, Tight, "a 0.5 m ledge equals the apex: no time to step on");
            Assert.AreEqual(1.0, tall.LandX, Tight);
            Assert.AreEqual(2.0 / Sq, tall.AirTime, Tight);
            JumpResult medium = Trace(new StepMap { S = 4, D = 0 }, 1.0, JumpPhysics.Make(Walk, 0.9, 1, true, in cfg));
            Assert.AreEqual(0.4, medium.LandY, Tight);
            Assert.AreEqual(1.18, medium.LandX, Tight);
            Assert.AreEqual(1.0 / Sq, medium.AirTime, Tight);
            Assert.AreEqual(10, medium.LandNx);
            JumpResult heavy = Trace(new StepMap { S = 4, D = 0 }, 1.0, JumpPhysics.Make(Walk, 0.88, 1, true, in cfg));
            Assert.AreEqual(0.0, heavy.LandY, Tight, "apex 0.387 m stays under a 0.4 m ledge");
            JumpResult hop = Trace(new StepMap { S = 4, D = 0 }, 1.0, JumpPhysics.Make(Walk, 1.0, 1, false, in cfg));
            Assert.AreEqual(0.4, hop.LandY, Tight);
            Assert.AreEqual(1.0 + Walk * 2.0 / 7.0, hop.LandX, Tight);
        }

        [Test]
        public void SlideOffBelowMinSupport()
        {
            JumpConfig cfg = Cfg();
            JumpResult r = Trace(new StepMap { S = 4, D = 10 }, 1.0, JumpPhysics.Make(Walk, 0.92, 1, true, in cfg));
            Assert.AreEqual(1, r.Slides, "4.5 cm over the ledge is under the 5 cm minimum");
            Assert.AreEqual(0.0, r.LandY, Tight);
            Assert.AreEqual(2.0, r.LandX, Tight);
            Assert.AreEqual(0.92 * 2.0 / Sq, r.AirTime, Tight);
            Assert.IsTrue(r.HitWall);
        }

        [Test]
        public void SimultaneousEventsResolveVerticalFirst()
        {
            JumpConfig cfg = Cfg();
            JumpResult r = Trace(new CornerMap(), 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            Assert.AreEqual(JumpStart.Started, r.Start, "a corner cell ahead does not refuse the jump");
            Assert.IsTrue(r.HitWall);
            Assert.IsFalse(r.HitCeiling);
            Assert.AreEqual(1.0, r.LandX, Tight);
            Assert.AreEqual(2.0 / Sq, r.AirTime, Tight);
        }

        // ------------------------------------------------------------------ T15 dt independence

        [Test]
        public void AdvanceIsDtIndependent()
        {
            JumpConfig cfg = Cfg();
            CheckDt(new FlatMap(), 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            CheckDt(new FlatMap(), 1.037, JumpPhysics.Make(Walk, 1.0, -1, true, in cfg));
            CheckDt(new GapMap { Cols = 22 }, 0.2, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            CheckDt(new GapMap { Cols = 23 }, 0.2, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            CheckDt(new GapMap { Cols = 19 }, 0.2, JumpPhysics.Make(Walk, 0.9, 1, true, in cfg));
            CheckDt(new CorrMap { C = 16 }, 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            CheckDt(new WallMap(), 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            CheckDt(new StepMap { S = 4, D = 0 }, 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            CheckDt(new StepMap { S = 4, D = 0 }, 1.0, JumpPhysics.Make(Walk, 0.9, 1, true, in cfg));
            CheckDt(new StepMap { S = 5, D = 0 }, 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
            CheckDt(new StepMap { S = 4, D = 10 }, 1.0, JumpPhysics.Make(Walk, 0.92, 1, true, in cfg));
            CheckDt(new CornerMap(), 1.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg));
        }

        private static void CheckDt<T>(T cells, double footX, JumpParams p) where T : struct, ISolidCells
        {
            JumpResult want = Trace(cells, footX, p);
            Assert.IsTrue(want.Landed);
            double[] fixedDt = { 1.0 / 30.0, 1.0 / 60.0, 1.0 / 120.0, 0.034 };
            for (int k = 0; k <= fixedDt.Length; k++)
            {
                ulong seed = 0x9E3779B97F4A7C15UL + (ulong)k;
                CellProbe<T> probe = Probe(cells);
                JumpState s;
                Assert.AreEqual(JumpStart.Started, JumpPhysics.Begin(ref probe, footX, 0.0, in p, out s));
                JumpStatus st = JumpStatus.Flying;
                for (int step = 0; step < 100000 && st == JumpStatus.Flying; step++)
                {
                    double dt = k < fixedDt.Length ? fixedDt[k] : 0.001 + 0.033 * Next01(ref seed);
                    double before = s.T;
                    st = JumpPhysics.Advance(ref probe, ref s, dt);
                    if (st == JumpStatus.Flying)
                    {
                        // Any sub-step end equals one big step to the same time: positions never depend on the split.
                        CellProbe<T> one = Probe(cells);
                        JumpState single;
                        JumpPhysics.Begin(ref one, footX, 0.0, in p, out single);
                        Assert.AreEqual(JumpStatus.Flying, JumpPhysics.Advance(ref one, ref single, s.T));
                        Assert.AreEqual(single.X, s.X, Tight);
                        Assert.AreEqual(single.Y, s.Y, Tight);
                    }
                    else
                    {
                        Assert.LessOrEqual(s.Leftover, dt + 1e-12);
                        Assert.AreEqual(before + dt - s.LandTime, s.Leftover, 1e-9);
                    }
                }
                string ctx = "schedule " + k + " at x " + footX;
                Assert.AreEqual(JumpStatus.Landed, st, ctx);
                Assert.AreEqual(want.AirTime, s.LandTime, Tight, ctx);
                Assert.AreEqual(want.LandX, s.LandX, Tight, ctx);
                Assert.AreEqual(want.LandY, s.LandY, Tight, ctx);
                Assert.AreEqual(want.LandNx, s.LandNx, ctx);
                Assert.AreEqual(want.LandNy, s.LandNy, ctx);
                Assert.AreEqual(want.Debt, s.LandDebt, Tight, ctx);
                Assert.AreEqual(want.Slides, s.Slides, ctx);
                Assert.AreEqual(want.HitWall, s.HitWall, ctx);
                Assert.AreEqual(want.HitCeiling, s.HitCeiling, ctx);
            }
        }

        private static double Next01(ref ulong state)
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            return (state >> 11) * (1.0 / 9007199254740992.0);
        }

        // ------------------------------------------------------------------ T16-T17, T22 hop recovery (N17)

        [Test]
        public void HopDebtCapsSustainedAverageAt1_3()
        {
            HopRecovery[] modes = { HopRecovery.Binary, HopRecovery.Continuous };
            double[] caps = { 1.0, 2.0, 3.5 };
            double[] walks = { 0.8333333, 1.1111111, 2.0 };
            double[] loads = { 1.0, 0.8 };
            for (int a = 0; a < modes.Length; a++)
            {
                for (int b = 0; b < caps.Length; b++)
                {
                    JumpConfig cfg = Cfg(modes[a], caps[b]);
                    for (int c = 0; c < walks.Length; c++)
                    {
                        for (int d = 0; d < loads.Length; d++)
                        {
                            double w = walks[c] * loads[d];
                            string ctx = modes[a] + " cap " + caps[b] + " walk " + walks[c] + " load " + loads[d];
                            for (int k = 0; k <= 800; k++)
                            {
                                double avg = HopPolicy(in cfg, walks[c], loads[d], k * 0.01, 50, ctx);
                                if (avg > 1.3 * w * (1.0 + 1e-12))
                                {
                                    Assert.Fail(ctx + " wait " + k * 0.01 + ": average " + avg + " > 1.3 x walk " + 1.3 * w);
                                }
                            }
                            double tight = TightPolicy(in cfg, walks[c], loads[d], 50);
                            Assert.AreEqual(1.3 * w, tight, 1e-9 * w, ctx + ": the cap is reachable, so it is not over-conservative");
                        }
                    }
                }
            }
        }

        /// <summary>Flat ground: jump, land, walk "wait" seconds, repeat; finally walk until the debt is paid. Returns the average speed.</summary>
        private static double HopPolicy(in JumpConfig cfg, double walkBase, double load, double wait, int jumps, string ctx)
        {
            double w = walkBase * load;
            double t = 0.0;
            double x = 0.0;
            double debt = 0.0;
            for (int j = 0; j < jumps; j++)
            {
                JumpParams p = JumpPhysics.MakeForDebt(walkBase, load, 1, debt, in cfg);
                debt = JumpPhysics.DebtAfterLanding(in p, p.Distance, p.AirTime);
                t += p.AirTime;
                x += p.Distance;
                // Invariant behind the 1.3 x bound: distance <= 1.3 w t + 0.3 w debt at every landing and every walk end.
                if (x > 1.3 * w * t + 0.3 * w * debt + 1e-9)
                {
                    Assert.Fail(ctx + ": distance bound broken after landing " + j);
                }
                x += w * wait;
                t += wait;
                debt = Math.Max(0.0, debt - wait);
                if (x > 1.3 * w * t + 0.3 * w * debt + 1e-9)
                {
                    Assert.Fail(ctx + ": distance bound broken after walking " + j);
                }
            }
            x += w * debt;
            t += debt;
            return x / t;
        }

        /// <summary>Walks only while a full jump is refused, jumps the moment it is allowed, ends when the debt is paid.</summary>
        private static double TightPolicy(in JumpConfig cfg, double walkBase, double load, int jumps)
        {
            double w = walkBase * load;
            double t = 0.0;
            double x = 0.0;
            double debt = 0.0;
            double rFull = (load * Math.Max(walkBase, 2.0 / T0) * load * T0 - 1.3 * w * load * T0) / (0.3 * w);
            double allowance = (cfg.HopCapacityJumps - 1.0) * rFull;
            for (int j = 0; j < jumps; j++)
            {
                double wait = Math.Max(0.0, debt - allowance);
                x += w * wait;
                t += wait;
                debt -= wait;
                JumpParams p = JumpPhysics.MakeForDebt(walkBase, load, 1, debt, in cfg);
                Assert.IsTrue(p.Full);
                debt = JumpPhysics.DebtAfterLanding(in p, p.Distance, p.AirTime);
                t += p.AirTime;
                x += p.Distance;
            }
            x += w * debt;
            t += debt;
            return x / t;
        }

        [Test]
        public void RecoveryConstants()
        {
            Assert.AreEqual(3.2315349, JumpPhysics.RecoverySeconds(2.0, T0, 1.1111111), 1e-6);
            Assert.AreEqual(2.5852280, JumpPhysics.RecoverySeconds(1.28, 0.8 * T0, 0.8888889), 1e-6);
            Assert.AreEqual(5.2315352, JumpPhysics.RecoverySeconds(2.0, T0, 0.8333333), 1e-6);
            Assert.AreEqual(0.0, JumpPhysics.RecoverySeconds(2.0, T0, 2.5), 1e-12);
            Assert.AreEqual(0.0, JumpPhysics.RecoverySeconds(0.7098628, T0, 1.1111111), 1e-12, "a walking-speed jump owes nothing");
            Assert.AreEqual(-T0, JumpPhysics.ExcessSeconds(Walk * T0, T0, Walk), 1e-9, "a walking-speed jump pays back like walking");
            JumpConfig cfg = Cfg();
            Assert.AreEqual((2.0 - 1.3 * Walk * T0) / (0.3 * Walk), JumpPhysics.FullJumpRecoverySeconds(Walk, 1.0, in cfg), 1e-9);
            Assert.AreEqual(0.8 * (2.0 - 1.3 * Walk * T0) / (0.3 * Walk), JumpPhysics.FullJumpRecoverySeconds(Walk, 0.8, in cfg), 1e-9, "R scales with m");
        }

        [Test]
        public void HopRuleDefaultsAllowTwoFullJumps()
        {
            double r = (2.0 - 1.3 * Walk * T0) / (0.3 * Walk);
            double shortD = Walk * T0;
            double capD = 1.3 * Walk * T0;
            // Default (binary, capacity 2): right then straight back left is 2.0 / 2.0 m; the third in a row is a walking-speed hop.
            JumpConfig def = Cfg();
            JumpParams a = JumpPhysics.MakeForDebt(Walk, 1.0, 1, 0.0, in def);
            double debt = JumpPhysics.DebtAfterLanding(in a, a.Distance, a.AirTime);
            Assert.AreEqual(r, debt, 1e-9);
            JumpParams b = JumpPhysics.MakeForDebt(Walk, 1.0, -1, debt, in def);
            Assert.IsTrue(b.Full);
            Assert.AreEqual(2.0, b.Distance, Tight, "left after right: equal");
            debt = JumpPhysics.DebtAfterLanding(in b, -b.Distance, b.AirTime);
            Assert.AreEqual(2.0 * r, debt, 1e-9);
            JumpParams c = JumpPhysics.MakeForDebt(Walk, 1.0, 1, debt, in def);
            Assert.IsFalse(c.Full);
            Assert.AreEqual(shortD, c.Distance, Tight);
            JumpParams again = JumpPhysics.MakeForDebt(Walk, 1.0, 1, 2.0 * r - r, in def);
            Assert.IsTrue(again.Full, "one full recovery later a full jump is back");
            // Strict ledger reading (capacity 1): the second jump is already short.
            JumpConfig strict = Cfg(HopRecovery.Binary, 1.0);
            Assert.AreEqual(shortD, JumpPhysics.MakeForDebt(Walk, 1.0, -1, r, in strict).Distance, Tight);
            // Continuous recovery: 1.3 x walk right after, then linear in the budget.
            JumpConfig cont = Cfg(HopRecovery.Continuous, 1.0);
            Assert.AreEqual(capD, JumpPhysics.MakeForDebt(Walk, 1.0, -1, r, in cont).Distance, Tight);
            double q = 1.0 - (r - 1.6) / r;
            double vx = 1.3 * Walk + (Sq - 1.3 * Walk) * q;
            Assert.AreEqual(vx * T0, JumpPhysics.MakeForDebt(Walk, 1.0, -1, r - 1.6, in cont).Distance, Tight);
            Assert.AreEqual(1.456, vx * T0, 1e-3, "design critique H5 figure");
            Assert.AreEqual(2.0, JumpPhysics.MakeForDebt(Walk, 1.0, -1, 0.0, in cont).Distance, Tight);
            JumpConfig cont2 = Cfg(HopRecovery.Continuous, 2.0);
            Assert.AreEqual(2.0, JumpPhysics.MakeForDebt(Walk, 1.0, -1, r, in cont2).Distance, Tight);
            Assert.AreEqual(capD, JumpPhysics.MakeForDebt(Walk, 1.0, -1, 2.0 * r, in cont2).Distance, Tight);
            // A walker at 1.3 x walk >= full speed never owes anything.
            Assert.IsTrue(JumpPhysics.MakeForDebt(2.5, 1.0, 1, 100.0, in strict).Full);
            Assert.AreEqual(0.0, JumpPhysics.FullJumpRecoverySeconds(2.5, 1.0, in strict), 1e-12);
        }

        // ------------------------------------------------------------------ T19 independent brute-force sweep

        private struct Outcome
        {
            public JumpStart Start;
            public bool Landed;
            public double X;
            public double T;
            public int LandNx;
            public int LandNy;
            public bool HitWall;
            public bool HitCeiling;
            public int Slides;
        }

        /// <summary>
        /// Structured random maps (floors, pits, ceilings, floating blocks) plus a family aimed at near-edge contacts, traced by
        /// JumpPhysics and by an independent fixed-step simulator written here from the design rules (direct cell overlap, no NavFlags, no events).
        /// Cases where the simulator itself changes its discrete result between two step sizes are knife edges and are skipped.
        /// </summary>
        [Test]
        public void FullTraceMatchesBruteForceSampling()
        {
            JumpConfig cfg = Cfg();
            ulong seed = 0xD1B54A32D192ED03UL;
            Tally all = new Tally();
            const int Cases = 400;
            for (int i = 0; i < Cases; i++)
            {
                int[] floors;
                GridMap map = RandomMap(ref seed, out floors);
                int nx = -3 + (int)(Next01(ref seed) * 7.0);
                double u = nx + (Next01(ref seed) < 0.5 ? 0.0 : Next01(ref seed));
                double footX = (u + 2.0) * 0.1;
                double footY = floors[nx + 70] * 0.1;
                double m = 0.8 + 0.2 * Next01(ref seed);
                double walk = 0.3 + 2.2 * Next01(ref seed);
                double roll = Next01(ref seed);
                int dir = roll < 0.1 ? 0 : (roll < 0.55 ? 1 : -1);
                bool full = Next01(ref seed) < 0.7;
                JumpParams p = JumpPhysics.Make(walk, m, dir, full, in cfg);
                string ctx = "case " + i + " x " + footX + " y " + footY + " m " + m + " dir " + dir + (full ? " full" : " short");
                CompareWithBrute(map, footX, footY, in p, ctx, ref all);
            }
            TestContext.WriteLine("random cases " + Cases + " " + Describe(all));
            Assert.LessOrEqual(all.Skipped, Cases / 20, "knife edges stay rare");
            Assert.GreaterOrEqual(all.Landed, 60);
            Assert.GreaterOrEqual(all.NotLanded, 3);
            Assert.GreaterOrEqual(all.Ceilings, 15);
            Assert.GreaterOrEqual(all.Walls, 15);
            Assert.GreaterOrEqual(all.Refused, 5);
            // Edge family: geometry aimed so the first contact falls within one cell of a column edge, behind the box (leaving a ledge)
            // or ahead of it (catching a step), which is where the 5 cm support rule and the slide/wall split decide the outcome.
            Tally edge = new Tally();
            const int EdgeCases = 160;
            for (int i = 0; i < EdgeCases; i++)
            {
                double m = 0.8 + 0.2 * Next01(ref seed);
                int dir = Next01(ref seed) < 0.5 ? 1 : -1;
                bool ahead = Next01(ref seed) < 0.5;
                // Overlap at contact in cells; the band around the 0.5 cell threshold is left out because the sampler cannot resolve it.
                double ov = Next01(ref seed) < 0.6 ? 0.02 + 0.43 * Next01(ref seed) : 0.55 + 0.43 * Next01(ref seed);
                GridMap map = NewGrid(-70, -40, 140, 90);
                JumpParams p;
                double u;
                double dx;
                double dy;
                if (ahead)
                {
                    p = JumpPhysics.Make(0.8 + 1.7 * Next01(ref seed), m, dir, Next01(ref seed) < 0.6, in cfg);
                    int h = 1 + (int)(Next01(ref seed) * Math.Floor(p.Apex * 10.0 - 0.1));
                    JumpPhysics.PositionAt(in p, JumpPhysics.FallTimeTo(in p, h * 0.1), out dx, out dy);
                    double dxc = Math.Abs(dx) * 10.0;
                    int k = (int)Math.Ceiling(dxc);
                    int edgeX = dir > 0 ? 4 + k : -k;
                    u = dir > 0 ? k - dxc + ov : dxc - k - ov;
                    for (int x = -70; x < 70; x++)
                    {
                        bool step = dir > 0 ? x >= edgeX : x < edgeX;
                        for (int y = -40; y < 50; y++)
                        {
                            map.Set(x, y, y < (step ? h : 0));
                        }
                    }
                }
                else
                {
                    p = JumpPhysics.Make(0.1 + 0.4 * Next01(ref seed), m, dir, false, in cfg);
                    JumpPhysics.PositionAt(in p, p.AirTime, out dx, out dy);
                    double dxc = Math.Abs(dx) * 10.0;
                    int low = Next01(ref seed) < 0.5 ? -38 : -10;
                    u = dir > 0 ? -dxc - ov : ov + dxc - 4.0;
                    for (int x = -70; x < 70; x++)
                    {
                        bool ledge = dir > 0 ? x < 0 : x >= 0;
                        for (int y = -40; y < 50; y++)
                        {
                            map.Set(x, y, y < (ledge ? 0 : low));
                        }
                    }
                }
                double footX = (u + 2.0) * 0.1;
                string ctx = "edge " + i + (ahead ? " ahead" : " behind") + " x " + footX + " m " + m + " dir " + dir + " ov " + ov;
                CompareWithBrute(map, footX, 0.0, in p, ctx, ref edge);
            }
            TestContext.WriteLine("edge cases " + EdgeCases + " " + Describe(edge));
            Assert.LessOrEqual(edge.Skipped, EdgeCases / 20, "knife edges stay rare");
            Assert.GreaterOrEqual(edge.Slides, 20, "slides are exercised");
            Assert.GreaterOrEqual(edge.Landed, 60);
            Assert.GreaterOrEqual(edge.Walls, 10, "front-side slides become wall stops");
        }

        private struct Tally
        {
            public int Started;
            public int Landed;
            public int NotLanded;
            public int Ceilings;
            public int Walls;
            public int Slides;
            public int Refused;
            public int Skipped;
        }

        private static string Describe(Tally t)
        {
            return "started " + t.Started + " landed " + t.Landed + " notLanded " + t.NotLanded + " ceilings " + t.Ceilings + " walls " + t.Walls + " slides " + t.Slides + " refused " + t.Refused + " skipped " + t.Skipped;
        }

        private static void CompareWithBrute(GridMap map, double footX, double footY, in JumpParams p, string ctx, ref Tally t)
        {
            Outcome b1 = Brute(map, footX, footY, in p, 1.5, 2e-5);
            Outcome b2 = Brute(map, footX, footY, in p, 1.5, 1.3e-5);
            if (!SameDiscrete(b1, b2))
            {
                t.Skipped++;
                return;
            }
            CellProbe<GridMap> probe = Probe(map);
            JumpResult r;
            JumpPhysics.Trace(ref probe, footX, footY, in p, 1.5, out r);
            Assert.AreEqual(b1.Start, r.Start, ctx);
            if (r.Start != JumpStart.Started)
            {
                t.Refused++;
                return;
            }
            t.Started++;
            Assert.AreEqual(b1.Landed, r.Landed, ctx);
            Assert.AreEqual(b1.HitWall, r.HitWall, ctx);
            Assert.AreEqual(b1.HitCeiling, r.HitCeiling, ctx);
            Assert.AreEqual(b1.Slides, r.Slides, ctx);
            if (r.HitCeiling)
            {
                t.Ceilings++;
            }
            if (r.HitWall)
            {
                t.Walls++;
            }
            t.Slides += r.Slides;
            if (!r.Landed)
            {
                t.NotLanded++;
                return;
            }
            t.Landed++;
            Assert.AreEqual(b1.LandNy, r.LandNy, ctx);
            Assert.AreEqual(b1.LandNx, r.LandNx, ctx);
            Assert.AreEqual(b1.T, r.AirTime, 1e-6, ctx);
            Assert.AreEqual(b1.X, r.LandX, 3e-4, ctx);
        }

        private static bool SameDiscrete(Outcome a, Outcome b)
        {
            return a.Start == b.Start && a.Landed == b.Landed && a.LandNx == b.LandNx && a.LandNy == b.LandNy && a.HitWall == b.HitWall && a.HitCeiling == b.HitCeiling && a.Slides == b.Slides;
        }

        private static GridMap RandomMap(ref ulong seed, out int[] floors)
        {
            GridMap g = NewGrid(-70, -40, 140, 90);
            floors = new int[140];
            int x = -70;
            while (x < 70)
            {
                int width = 1 + (int)(Next01(ref seed) * 10.0);
                int floor = Next01(ref seed) < 0.25 ? -38 : -10 + (int)(Next01(ref seed) * 16.0);
                int ceil = Next01(ref seed) < 0.45 ? floor + 12 + (int)(Next01(ref seed) * 12.0) : 1000;
                for (int i = 0; i < width && x < 70; i++)
                {
                    floors[x + 70] = floor;
                    for (int y = -40; y < 50; y++)
                    {
                        g.Set(x, y, y < floor || y >= ceil);
                    }
                    x++;
                }
            }
            // Most cases get a flat takeoff pad so the random terrain beyond it is actually exercised.
            if (Next01(ref seed) < 0.6)
            {
                for (int xx = -6; xx <= 8; xx++)
                {
                    floors[xx + 70] = floors[70];
                    for (int y = -40; y < 50; y++)
                    {
                        g.Set(xx, y, g.Solid(0, y));
                    }
                }
            }
            int blocks = (int)(Next01(ref seed) * 10.0);
            for (int k = 0; k < blocks; k++)
            {
                int bx = -25 + (int)(Next01(ref seed) * 50.0);
                int by = -8 + (int)(Next01(ref seed) * 26.0);
                int bw = 1 + (int)(Next01(ref seed) * 3.0);
                int bh = 1 + (int)(Next01(ref seed) * 4.0);
                for (int yy = by; yy < by + bh; yy++)
                {
                    for (int xx = bx; xx < bx + bw; xx++)
                    {
                        g.Set(xx, yy, true);
                    }
                }
            }
            return g;
        }

        /// <summary>
        /// Fixed-step reference: samples the closed-form flight every dt and applies the design 5.3 rules by direct cell overlap
        /// (vertical before horizontal, 5 cm support, slide off an end column, wall stop and resume, head bump restarts the fall).
        /// </summary>
        private static Outcome Brute(GridMap g, double footX, double footY, in JumpParams p, double maxDropMeters, double dt)
        {
            const int W = 4;
            const int H = 12;
            const double C = 0.1;
            const double Tau = 1e-5;
            const double Eps = 1e-9;
            Outcome o = new Outcome();
            double v = footY / C;
            double rv = Math.Round(v);
            if (Math.Abs(v - rv) > Tau)
            {
                o.Start = JumpStart.NotGrounded;
                return o;
            }
            v = rv;
            double u = footX / C - W * 0.5;
            if (Math.Abs(u - Math.Round(u)) <= Tau)
            {
                u = Math.Round(u);
            }
            int row = (int)v;
            int cLo = (int)Math.Floor(u + Tau);
            int cHi = (int)Math.Ceiling(u + W - Tau) - 1;
            if (AnySolid(g, cLo, cHi, row, row + H - 1))
            {
                o.Start = JumpStart.NoFit;
                return o;
            }
            if (Support(g, u, cLo, cHi, row - 1) < 0.5 - 1e-9)
            {
                o.Start = JumpStart.NotGrounded;
                return o;
            }
            if (AnySolid(g, cLo, cHi, row + H, row + H))
            {
                o.Start = JumpStart.NoHeadroom;
                return o;
            }
            o.Start = JumpStart.Started;
            double gu = p.RiseGravity / C;
            double gd = p.FallGravity / C;
            double cap = p.MaxFall / C;
            double vy = p.Vy / C;
            double vx = p.Vx / C;
            int dir = p.Dir;
            double ta = vy / gu;
            double va = v + vy * vy / (2.0 * gu);
            bool moving = dir != 0 && vx > 0.0;
            bool blocked = false;
            double hu = u;
            double ht = 0.0;
            double minRow = v - maxDropMeters / C;
            int rLo = row;
            int rHi = row + H - 1;
            double t = 0.0;
            for (int step = 0; step < 10000000; step++)
            {
                double tn = t + dt;
                if (t < ta)
                {
                    // Highest head position inside this step (the apex may fall between samples).
                    double peak = BV(ta, va, gu, gd, cap, Math.Min(tn, ta));
                    int newHi = (int)Math.Ceiling(peak + H - Eps) - 1;
                    for (int r = rHi + 1; r <= newHi; r++)
                    {
                        if (!AnySolid(g, cLo, cHi, r, r))
                        { continue; }
                        o.HitCeiling = true;
                        double tc = Bisect(ta, va, gu, gd, cap, t, Math.Min(tn, ta), r - H);
                        ta = tc;
                        va = r - H;
                        break;
                    }
                }
                double vn = BV(ta, va, gu, gd, cap, tn);
                bool rising = tn < ta;
                int nLo = rising ? (int)Math.Floor(vn + Eps) : (int)Math.Ceiling(vn - Eps) - 1;
                int nHi = (int)Math.Ceiling(vn + H - Eps) - 1;
                for (int r = rLo - 1; r >= nLo; r--)
                {
                    int b = r + 1;
                    if (b < minRow - 1e-9)
                    { return o; }
                    if (!AnySolid(g, cLo, cHi, r, r))
                    { continue; }
                    double tc = Bisect(ta, va, gu, gd, cap, Math.Max(t, ta), tn, b);
                    double uc = moving ? hu + dir * vx * Math.Max(0.0, tc - ht) : hu;
                    double sup = Support(g, uc, cLo, cHi, r);
                    if (sup >= 0.5 - 1e-9)
                    {
                        o.Landed = true;
                        o.T = tc;
                        o.X = (uc + W * 0.5) * C;
                        o.LandNy = b;
                        o.LandNx = BruteNode(g, uc, b, dir);
                        return o;
                    }
                    bool solidLeft = g.Solid(cLo, r);
                    bool solidRight = g.Solid(cHi, r);
                    Assert.IsTrue(solidLeft != solidRight, "under 5 cm of support only one end column can be solid");
                    u = solidLeft ? cLo + 1 : cHi - W;
                    o.Slides++;
                    hu = u;
                    ht = tc;
                    bool front = (dir > 0 && solidRight) || (dir < 0 && solidLeft);
                    if (front && moving)
                    {
                        moving = false;
                        blocked = true;
                        o.HitWall = true;
                    }
                    cLo = (int)Math.Floor(u + Eps);
                    cHi = (int)Math.Ceiling(u + W - Eps) - 1;
                }
                rLo = nLo;
                rHi = nHi;
                if (moving)
                {
                    double un = hu + dir * vx * (tn - ht);
                    if (dir > 0)
                    {
                        int newHi = (int)Math.Ceiling(un + W - Eps) - 1;
                        for (int col = cHi + 1; col <= newHi; col++)
                        {
                            if (!AnySolid(g, col, col, rLo, rHi))
                            { continue; }
                            un = col - W;
                            moving = false;
                            blocked = true;
                            o.HitWall = true;
                            hu = un;
                            break;
                        }
                    }
                    else
                    {
                        int newLo = (int)Math.Floor(un + Eps);
                        for (int col = cLo - 1; col >= newLo; col--)
                        {
                            if (!AnySolid(g, col, col, rLo, rHi))
                            { continue; }
                            un = col + 1;
                            moving = false;
                            blocked = true;
                            o.HitWall = true;
                            hu = un;
                            break;
                        }
                    }
                    u = un;
                    cLo = (int)Math.Floor(u + Eps);
                    cHi = (int)Math.Ceiling(u + W - Eps) - 1;
                }
                else if (blocked)
                {
                    int col = dir > 0 ? cHi + 1 : cLo - 1;
                    if (!AnySolid(g, col, col, rLo, rHi))
                    {
                        blocked = false;
                        moving = true;
                        hu = u;
                        ht = tn;
                    }
                }
                t = tn;
            }
            Assert.Fail("brute force did not finish");
            return o;
        }

        private static double BV(double ta, double va, double gu, double gd, double cap, double t)
        {
            if (t <= ta)
            {
                return va - 0.5 * gu * (ta - t) * (ta - t);
            }
            double d = t - ta;
            double tcap = cap / gd;
            if (d <= tcap)
            {
                return va - 0.5 * gd * d * d;
            }
            return va - 0.5 * cap * tcap - cap * (d - tcap);
        }

        /// <summary>Time in [lo, hi] where the monotonic flight segment reaches height target.</summary>
        private static double Bisect(double ta, double va, double gu, double gd, double cap, double lo, double hi, double target)
        {
            bool up = BV(ta, va, gu, gd, cap, hi) > BV(ta, va, gu, gd, cap, lo);
            for (int i = 0; i < 80; i++)
            {
                double mid = 0.5 * (lo + hi);
                bool below = BV(ta, va, gu, gd, cap, mid) < target;
                if (below == up)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }
            return 0.5 * (lo + hi);
        }

        private static bool AnySolid(GridMap g, int x0, int x1, int y0, int y1)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (g.Solid(x, y))
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>Summed overlap (cells) of the box [u, u + 4] with solid cells of one row.</summary>
        private static double Support(GridMap g, double u, int cLo, int cHi, int row)
        {
            double s = 0.0;
            for (int c = cLo; c <= cHi; c++)
            {
                if (g.Solid(c, row))
                {
                    s += Math.Max(0.0, Math.Min(u + 4.0, c + 1.0) - Math.Max(u, c));
                }
            }
            return s;
        }

        private static int BruteNode(GridMap g, double u, int b, int dir)
        {
            int a = (int)Math.Floor(u + 1e-9);
            if (Math.Abs(u - Math.Round(u)) < 1e-9)
            { return (int)Math.Round(u); }
            bool fa = AnySolid(g, a, a + 3, b - 1, b - 1);
            bool fb = AnySolid(g, a + 1, a + 4, b - 1, b - 1);
            if (fa && !fb)
            { return a; }
            if (fb && !fa)
            { return a + 1; }
            double da = u - a;
            double db = a + 1 - u;
            if (da < db)
            { return a; }
            if (db < da)
            { return a + 1; }
            return dir > 0 ? a + 1 : a;
        }

        // ------------------------------------------------------------------ M3, H3 helpers, config, cost

        [Test]
        public void EmbeddedWhenTerrainFillsTheBox()
        {
            JumpConfig cfg = Cfg();
            GridMap map = NewGrid(-40, -10, 120, 60);
            for (int x = -40; x < 80; x++)
            {
                for (int y = -10; y < 0; y++)
                {
                    map.Set(x, y, true);
                }
            }
            CellProbe<GridMap> probe = Probe(map);
            JumpParams p = JumpPhysics.Make(Walk, 1.0, in cfg);
            JumpState s;
            Assert.AreEqual(JumpStart.Started, JumpPhysics.Begin(ref probe, 1.0, 0.0, in p, out s));
            Assert.AreEqual(JumpStatus.Flying, JumpPhysics.Advance(ref probe, ref s, 0.1));
            // A cell far ahead changing is just future terrain; a cell inside the box is an embedding.
            map.Set(60, 2, true);
            Assert.AreEqual(JumpStatus.Flying, JumpPhysics.Advance(ref probe, ref s, 1.0 / 60.0));
            int inside = (int)Math.Floor(s.X / 0.1);
            int row = (int)Math.Floor(s.Y / 0.1) + 6;
            map.Set(inside, row, true);
            JumpState before = s;
            Assert.AreEqual(JumpStatus.Embedded, JumpPhysics.Advance(ref probe, ref s, 1.0 / 60.0));
            Assert.AreEqual(before.T, s.T, 0.0, "an embedded flight is left to the motor unchanged");
            Assert.AreEqual(before.X, s.X, 0.0);
        }

        [Test]
        public void LandingMatchesPlanAcceptsSameRowWalkOnly()
        {
            JumpConfig cfg = Cfg();
            CellProbe<GapMap> gap = Probe(new GapMap { Cols = 10 });
            JumpResult plan;
            JumpParams planned = JumpPhysics.MakePlanned(LoadClass.Medium, 1, in cfg);
            Assert.AreEqual(0.9 * Sq, planned.Vx, Tight, "planned at the band's lower bound, independent of walking speed");
            JumpPhysics.Trace(ref gap, 0.2, 0.0, in planned, 1.0, out plan);
            Assert.IsTrue(plan.Landed);
            Assert.AreEqual(16, plan.LandNx);
            JumpParams real = JumpPhysics.Make(Walk, 0.99, 1, true, in cfg);
            JumpResult actual;
            JumpPhysics.Trace(ref gap, 0.2, 0.0, in real, 1.0, out actual);
            Assert.AreEqual(20, actual.LandNx, "the real load (r 0.525) jumps further than the band bound");
            Assert.IsTrue(JumpPhysics.LandingMatchesPlan(ref gap, in actual, plan.LandNx, plan.LandNy), "same row, plain walk back to the plan");
            Assert.IsFalse(JumpPhysics.SameRowWalkable(ref gap, 0, 0, 16), "the gap nodes have no floor");
            CellProbe<StepMap> step = Probe(new StepMap { S = 4, D = 0 });
            JumpResult low;
            JumpPhysics.Trace(ref step, 1.0, 0.0, JumpPhysics.Make(Walk, 0.88, 1, true, in cfg), 1.0, out low);
            JumpResult high;
            JumpPhysics.Trace(ref step, 1.0, 0.0, JumpPhysics.Make(Walk, 1.0, 1, true, in cfg), 1.0, out high);
            Assert.IsFalse(JumpPhysics.LandingMatchesPlan(ref step, in high, low.LandNx, low.LandNy), "another row is a different route");
        }

        [Test]
        public void ConfigRejectsBadInput()
        {
            JumpConfig c;
            string e;
            Assert.IsFalse(JumpConfig.TryCreate(0.0, 2.0, G, G, 14.0, HopRecovery.Binary, 2.0, out c, out e));
            Assert.IsNotNull(e);
            Assert.IsFalse(JumpConfig.TryCreate(double.NaN, 2.0, G, G, 14.0, HopRecovery.Binary, 2.0, out c, out e));
            Assert.IsFalse(JumpConfig.TryCreate(0.5, double.PositiveInfinity, G, G, 14.0, HopRecovery.Binary, 2.0, out c, out e));
            Assert.IsFalse(JumpConfig.TryCreate(0.5, 2.0, G, 0.0, 14.0, HopRecovery.Binary, 2.0, out c, out e));
            Assert.IsFalse(JumpConfig.TryCreate(0.5, 2.0, -1.0, G, 14.0, HopRecovery.Binary, 2.0, out c, out e));
            Assert.IsFalse(JumpConfig.TryCreate(0.5, 2.0, G, G, 0.0, HopRecovery.Binary, 2.0, out c, out e));
            Assert.IsFalse(JumpConfig.TryCreate(0.5, 2.0, G, G, 14.0, HopRecovery.Binary, 0.5, out c, out e));
            Assert.IsFalse(JumpConfig.TryCreate(0.5, 2.0, G, G, 14.0, HopRecovery.Binary, double.NaN, out c, out e));
            Assert.IsTrue(JumpConfig.TryCreate(0.5, 2.0, 0.0, G, 14.0, HopRecovery.Binary, 1.0, out c, out e));
            Assert.IsNull(e);
            Assert.AreEqual(G, c.RiseGravity, 0.0, "rise gravity 0 = same as the world gravity");
            Assert.Throws<ArgumentException>(() => JumpConfig.Create(-1.0, 2.0, G, G, 14.0, HopRecovery.Binary, 2.0));
            JumpParams nan = JumpPhysics.Make(double.NaN, double.NaN, 1, true, in c);
            Assert.AreEqual(1.0, nan.LoadMul, 0.0, "NaN load reads as an empty bag");
            Assert.AreEqual(Sq, nan.Vx, Tight, "NaN walk falls back to the air speed for a full jump");
        }

        [Test]
        public void ProbeCallsPerJumpStaySmall()
        {
            JumpConfig cfg = Cfg();
            CountingProbe<CellProbe<FlatMap>> probe = new CountingProbe<CellProbe<FlatMap>>();
            probe.Inner = Probe(new FlatMap());
            JumpParams p = JumpPhysics.Make(Walk, 1.0, in cfg);
            JumpResult r;
            JumpPhysics.Trace(ref probe, 1.0, 0.0, in p, 1.0, out r);
            int traceCalls = probe.Calls;
            int events = r.Events;
            probe.Calls = 0;
            JumpState s;
            JumpPhysics.Begin(ref probe, 1.0, 0.0, in p, out s);
            int frames = 0;
            while (JumpPhysics.Advance(ref probe, ref s, 1.0 / 60.0) == JumpStatus.Flying)
            {
                frames++;
            }
            TestContext.WriteLine("flat 2 m jump: Trace " + traceCalls + " Flags calls, " + events + " events; Advance at 60 Hz " + probe.Calls + " calls over " + (frames + 1) + " frames");
            Assert.LessOrEqual(traceCalls, 100);
            Assert.LessOrEqual(probe.Calls, 260);
        }

        [Test]
        public void JumpCodeAllocatesNothing()
        {
            JumpConfig cfg = Cfg();
            CellProbe<StepMap> probe = Probe(new StepMap { S = 4, D = 3 });
            JumpParams p = JumpPhysics.Make(Walk, 1.0, in cfg);
            long sink = 0;
            for (int i = 0; i < 50; i++)
            {
                sink += AllocLoop(ref probe, in p, in cfg);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                sink += AllocLoop(ref probe, in p, in cfg);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Greater(sink, 0);
            Assert.AreEqual(0L, bytes, "Trace, Begin/Advance and the hop rule allocate nothing");
        }

        private static long AllocLoop<TProbe>(ref TProbe probe, in JumpParams p, in JumpConfig cfg) where TProbe : struct, IJumpProbe
        {
            JumpResult r;
            JumpPhysics.Trace(ref probe, 1.0, 0.0, in p, 1.0, out r);
            long n = r.Events;
            JumpState s;
            JumpParams q = JumpPhysics.MakeForDebt(Walk, 0.9, 1, 1.0, in cfg);
            JumpPhysics.Begin(ref probe, 1.0, 0.0, in q, out s);
            for (int k = 0; k < 10 && JumpPhysics.Advance(ref probe, ref s, 1.0 / 60.0) == JumpStatus.Flying; k++)
            {
                n++;
            }
            n += JumpPhysics.LoadMultiplier(3000, 5000) > 0.0 ? 1 : 0;
            return n;
        }
    }

    // ---- world-backed tests (need a GameWorld) ----

    /// <summary>WP4j T18 and T20 on the live NavGrid: the game probe sees the same cells and allocates nothing.</summary>
    [BareGround]
    public class JumpPhysicsWorldTests
    {
        private struct NavCells : ISolidCells
        {
            public NavGrid Nav;

            public bool Solid(int x, int y)
            {
                return !Nav.IsOpenCell(x, y);
            }
        }

        [Test]
        public void ProbeOverRealNavGridMatchesCellMap()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            NavGrid nav = w.Nav;
            Assert.AreEqual(4, nav.W, "body is 4 nav cells wide");
            Assert.AreEqual(12, nav.H, "body is 12 nav cells tall");
            // Gaps cut on 0.1 m boundaries (a misaligned edge would close a partly solid nav cell): 2.2 m and 2.3 m, 3 m deep.
            DebugWorldTools.Carve(w, 30.0, -3.0, 32.2, 0.0);
            DebugWorldTools.Carve(w, 40.0, -3.0, 42.3, 0.0);
            NavJumpProbe live = new NavJumpProbe(nav);
            CellProbe<NavCells> cells = new CellProbe<NavCells>(new NavCells { Nav = nav }, nav.W, nav.H);
            NavFlags mask = NavFlags.Fit | NavFlags.Floor;
            for (int y = -35; y <= 20; y++)
            {
                for (int x = 280; x <= 440; x++)
                {
                    Assert.AreEqual(live.Flags(x, y) & mask, cells.Flags(x, y) & mask, "node " + x + "," + y);
                }
            }
            Assert.IsTrue(nav.IsOpenCell(300, -1) && nav.IsOpenCell(321, -1) && !nav.IsOpenCell(299, -1) && !nav.IsOpenCell(322, -1), "2.2 m gap is columns 300..321");
            JumpConfig cfg = JumpConfig.Create(0.5, 2.0, 9.8, 9.8, 14.0, HopRecovery.Binary, 2.0);
            JumpParams p = JumpPhysics.Make(1.1111111, 1.0, in cfg);
            JumpResult a;
            JumpPhysics.Trace(ref live, 30.1, 0.0, in p, 1.0, out a);
            JumpResult b;
            JumpPhysics.Trace(ref cells, 30.1, 0.0, in p, 1.0, out b);
            Assert.AreEqual(JumpStart.Started, a.Start);
            Assert.IsTrue(a.Landed, "2.2 m gap is crossed");
            Assert.AreEqual(0, a.LandNy);
            Assert.AreEqual(32.1, a.LandX, 1e-9);
            Assert.AreEqual(0.1, a.LandSupport, 1e-9);
            AssertSame(a, b);
            JumpPhysics.Trace(ref live, 40.1, 0.0, in p, 1.0, out a);
            JumpPhysics.Trace(ref cells, 40.1, 0.0, in p, 1.0, out b);
            Assert.AreEqual(JumpStart.Started, a.Start);
            Assert.IsFalse(a.Landed, "2.3 m gap is not crossed (falls more than 1 m)");
            AssertSame(a, b);
        }

        private static void AssertSame(JumpResult a, JumpResult b)
        {
            Assert.AreEqual(a.Start, b.Start);
            Assert.AreEqual(a.Landed, b.Landed);
            Assert.AreEqual(a.LandX, b.LandX, 0.0);
            Assert.AreEqual(a.LandY, b.LandY, 0.0);
            Assert.AreEqual(a.LandNx, b.LandNx);
            Assert.AreEqual(a.LandNy, b.LandNy);
            Assert.AreEqual(a.AirTime, b.AirTime, 0.0);
            Assert.AreEqual(a.HitWall, b.HitWall);
            Assert.AreEqual(a.HitCeiling, b.HitCeiling);
            Assert.AreEqual(a.Slides, b.Slides);
            Assert.AreEqual(a.Events, b.Events);
        }

        [Test]
        public void LiveProbeJumpAllocatesNothing()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4243);
            DebugWorldTools.Carve(w, 30.0, -3.0, 31.5, 0.0);
            NavJumpProbe live = new NavJumpProbe(w.Nav);
            JumpConfig cfg = JumpConfig.Create(0.5, 2.0, 9.8, 9.8, 14.0, HopRecovery.Binary, 2.0);
            JumpParams p = JumpPhysics.Make(1.1111111, 1.0, in cfg);
            long sink = 0;
            for (int i = 0; i < 50; i++)
            {
                sink += Loop(ref live, in p);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                sink += Loop(ref live, in p);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Greater(sink, 0);
            Assert.AreEqual(0L, bytes, "1,000 traces and 10,000 sub-steps over the live NavGrid allocate nothing");
        }

        private static long Loop(ref NavJumpProbe probe, in JumpParams p)
        {
            JumpResult r;
            JumpPhysics.Trace(ref probe, 30.1, 0.0, in p, 1.0, out r);
            long n = r.Landed ? 1 : 0;
            JumpState s;
            JumpPhysics.Begin(ref probe, 30.1, 0.0, in p, out s);
            for (int k = 0; k < 10 && JumpPhysics.Advance(ref probe, ref s, 1.0 / 60.0) == JumpStatus.Flying; k++)
            {
                n++;
            }
            return n;
        }
    }
}
