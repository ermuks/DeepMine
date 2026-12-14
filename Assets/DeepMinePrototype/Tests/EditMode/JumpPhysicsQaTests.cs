using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Independent QA of WP4j JumpPhysics (report Logs/Overhaul_v5/qa/wp4j_qa.md). Every expected value is a literal worked out
    /// by hand from spec 7.2/7.3 and PHASE1 4.3 (g 9.8, apex 0.5 m, flat 2 m, m = 1 - 0.2 clamp01((r - 0.5) / 0.5) applied once
    /// to vx and once to vy) and ledger N17; nothing is read back from the model. Maps are nav-cell predicates: 0.1 m cells,
    /// body 4 x 12 cells, solid = true, node = body lower-left, foot X = (nx + 2) x 0.1.
    /// </summary>
    [BareGround]
    public class JumpPhysicsQaTests
    {
        private const double Walk = 1.1111111;
        private const double Eps = 1e-9;
        // sqrt(9.8), 1/sqrt(9.8), 2/sqrt(9.8): empty-bag take-off vy (= base air vx), apex time and flat air time.
        private const double Vy0 = 3.1304951684997;
        private const double T0 = 0.6388765649999;
        // 1.6 m ceiling: the head meets it with the feet at 0.4 m, then the fall restarts from rest there.
        private const double BumpT1 = 0.1765811396428;
        private const double BumpT = 0.4622954253571;
        private const double BumpDx = 1.4472135955000;
        // Ledge right at the front edge: x is stopped until the feet clear it, landing on it on the way down.
        private const double Step3T = 0.5214687914104;
        private const double Step3Dx = 1.2649110640674;
        private const double Step4T1 = 0.1765811396428;
        private const double Step4T = 0.4622954253571;
        private const double Step4Dx = 0.8944271909999;
        // Fall from the 0.5 m apex to a floor 4.0 m (cell map pit) or 3.0 m (carved live gap) below take-off.
        private const double Pit4T = 1.2777531299999;
        private const double Pit3T = 1.1645925372285;
        // w x T0 and 1.3 w x T0: a walking-speed hop and the continuous mode at zero budget, empty bag.
        private const double HopWalk = 0.7098628429013;
        private const double HopCont = 0.9228216957717;
        private const int SceneCount = 6;
        // Spec 7.3 / PHASE1 4.3 table, capacity 5,000 g (player backpack): 0/25/49/50/60/70/75/80/90/100 %.
        private static readonly long[] TableGrams = { 0, 1250, 2450, 2500, 3000, 3500, 3750, 4000, 4500, 5000 };
        private static readonly double[] TableM = { 1.0, 1.0, 1.0, 1.0, 0.96, 0.92, 0.90, 0.88, 0.84, 0.80 };
        private static readonly double[] TableVy = { 3.1304951684997, 3.1304951684997, 3.1304951684997, 3.1304951684997, 3.0052753617597, 2.8800555550197, 2.8174456516497, 2.7548357482797, 2.6296159415398, 2.5043961347998 };
        private static readonly double[] TableTa = { 0.3194382825000, 0.3194382825000, 0.3194382825000, 0.3194382825000, 0.3066607512000, 0.2938832199000, 0.2874944542500, 0.2811056886000, 0.2683281573000, 0.2555506260000 };
        private static readonly double[] TableT = { 0.6388765649999, 0.6388765649999, 0.6388765649999, 0.6388765649999, 0.6133215023999, 0.5877664397999, 0.5749889084999, 0.5622113771999, 0.5366563145999, 0.5111012520000 };
        private static readonly double[] TableApex = { 0.5, 0.5, 0.5, 0.5, 0.4608, 0.4232, 0.405, 0.3872, 0.3528, 0.32 };
        private static readonly double[] TableD = { 2.0, 2.0, 2.0, 2.0, 1.8432, 1.6928, 1.62, 1.5488, 1.4112, 1.28 };

        /// <summary>Flat ground (rows below 0) with an optional gap, pit floor, ceiling and ledge.</summary>
        private struct QaCells : ISolidCells
        {
            public int GapLo;
            public int GapHi;
            public int PitTop;
            public int Ceil;
            public int StepLo;
            public int StepHi;
            public int StepRows;

            public bool Solid(int nx, int ny)
            {
                if (ny >= Ceil || ny < PitTop)
                { return true; }
                if (ny < 0 && (nx < GapLo || nx > GapHi))
                { return true; }
                return ny < StepRows && nx >= StepLo && nx <= StepHi;
            }
        }

        private struct Landing
        {
            public double X;
            public double Y;
            public int Nx;
            public int Ny;
            public double T;
            public bool Wall;
            public bool Ceiling;

            public Landing(double x, double y, int nx, int ny, double t, bool wall, bool ceiling)
            {
                X = x;
                Y = y;
                Nx = nx;
                Ny = ny;
                T = t;
                Wall = wall;
                Ceiling = ceiling;
            }
        }

        private static QaCells Flat()
        {
            QaCells c = new QaCells();
            c.GapLo = 1;
            c.GapHi = 0;
            c.PitTop = int.MinValue;
            c.Ceil = int.MaxValue;
            c.StepLo = 1;
            c.StepHi = 0;
            c.StepRows = 0;
            return c;
        }

        /// <summary>g open columns beside node 0 (foot X 0.2) on the jump side, so one body column stands on the edge; floor 4 m down.</summary>
        private static QaCells Gap(int g, int dir)
        {
            QaCells c = Flat();
            c.GapLo = dir > 0 ? 1 : 3 - g;
            c.GapHi = dir > 0 ? g : 2;
            c.PitTop = -40;
            return c;
        }

        private static QaCells Corridor(int ceilRows)
        {
            QaCells c = Flat();
            c.Ceil = ceilRows;
            return c;
        }

        /// <summary>Ledge `rows` cells high starting `ahead` cells beyond the front edge of node 8 (foot X 1.0).</summary>
        private static QaCells Step(int rows, int ahead, int dir)
        {
            QaCells c = Flat();
            c.StepRows = rows;
            c.StepLo = dir > 0 ? 12 + ahead : int.MinValue;
            c.StepHi = dir > 0 ? int.MaxValue : 7 - ahead;
            return c;
        }

        private static CellProbe<QaCells> Probe(QaCells c)
        {
            return new CellProbe<QaCells>(c, 4, 12);
        }

        private static JumpConfig Cfg(HopRecovery mode, double capacity)
        {
            return JumpConfig.Create(0.5, 2.0, 9.8, 9.8, 14.0, mode, capacity);
        }

        private static JumpResult Jump(QaCells cells, double footX, double m, int dir, double maxDrop)
        {
            JumpConfig cfg = Cfg(HopRecovery.Binary, 2.0);
            JumpParams p = JumpPhysics.Make(Walk, m, dir, true, in cfg);
            CellProbe<QaCells> probe = Probe(cells);
            JumpResult r;
            JumpPhysics.Trace(ref probe, footX, 0.0, in p, maxDrop, out r);
            return r;
        }

        private static void Expect(JumpResult r, Landing e, string what)
        {
            Assert.AreEqual(JumpStart.Started, r.Start, what + ": take-off");
            Assert.IsTrue(r.Landed, what + ": lands");
            Assert.AreEqual(e.X, r.LandX, Eps, what + ": landing X");
            Assert.AreEqual(e.Y, r.LandY, Eps, what + ": landing Y");
            Assert.AreEqual(e.Nx, r.LandNx, what + ": landing node X");
            Assert.AreEqual(e.Ny, r.LandNy, what + ": landing node Y");
            Assert.AreEqual(e.T, r.AirTime, Eps, what + ": air time");
            Assert.AreEqual(e.Wall, r.HitWall, what + ": wall contact");
            Assert.AreEqual(e.Ceiling, r.HitCeiling, what + ": ceiling contact");
        }

        // ------------------------------------------------------------------ load table and clamps

        [Test]
        public void LoadTableRowsByHand()
        {
            JumpConfig cfg = Cfg(HopRecovery.Binary, 2.0);
            CellProbe<QaCells> flat = Probe(Flat());
            for (int i = 0; i < TableGrams.Length; i++)
            {
                string row = (TableGrams[i] / 50) + " % load";
                double m = JumpPhysics.LoadMultiplier(TableGrams[i], 5000);
                Assert.AreEqual(TableM[i], m, Eps, row + ": multiplier");
                JumpParams p = JumpPhysics.Make(Walk, m, 1, true, in cfg);
                Assert.AreEqual(TableM[i] * Vy0, p.Vx, Eps, row + ": air vx = m x max(walk, 2 m / T0)");
                Assert.AreEqual(TableVy[i], p.Vy, Eps, row + ": vy = m x sqrt(2 g 0.5)");
                Assert.AreEqual(TableTa[i], p.ApexTime, Eps, row + ": apex time");
                Assert.AreEqual(TableT[i], p.AirTime, Eps, row + ": flat air time = m x T0");
                Assert.AreEqual(TableApex[i], p.Apex, Eps, row + ": apex = 0.5 m^2");
                Assert.AreEqual(TableD[i], p.Distance, Eps, row + ": distance = 2 m^2");
                // The grid sweep, not only the closed form: flat ground lands exactly at T and D.
                JumpResult r;
                JumpPhysics.Trace(ref flat, 1.0, 0.0, in p, 1.0, out r);
                Assert.IsTrue(r.Landed, row + ": lands on flat ground");
                Assert.AreEqual(TableT[i], r.AirTime, Eps, row + ": swept air time");
                Assert.AreEqual(TableD[i], r.Dx, Eps, row + ": swept distance");
                Assert.AreEqual(0.0, r.LandY, Eps, row + ": lands at take-off height");
                JumpState s;
                Assert.AreEqual(JumpStart.Started, JumpPhysics.Begin(ref flat, 1.0, 0.0, in p, out s), row + ": take-off");
                Assert.AreEqual(JumpStatus.Flying, JumpPhysics.Advance(ref flat, ref s, TableTa[i]), row + ": still flying at the apex");
                Assert.AreEqual(TableApex[i], s.Y, Eps, row + ": swept apex height");
            }
            Assert.AreEqual(0.88, JumpPhysics.LoadMultiplier(65536000L, 81920000L), Eps, "80 % of a large capacity");
        }

        [Test]
        public void LoadClampsBadInput()
        {
            // Zero capacity with mass is the formula's limit r -> 1 (design R.10 L8); no or negative mass is an empty bag.
            Assert.AreEqual(0.8, JumpPhysics.LoadMultiplier(3000, 0), Eps, "capacity 0 with 3 kg");
            Assert.AreEqual(1.0, JumpPhysics.LoadMultiplier(0, 0), Eps, "capacity 0, empty");
            Assert.AreEqual(0.8, JumpPhysics.LoadMultiplier(3000, -1), Eps, "negative capacity with mass");
            Assert.AreEqual(1.0, JumpPhysics.LoadMultiplier(-500, 5000), Eps, "negative mass");
            Assert.AreEqual(1.0, JumpPhysics.LoadMultiplier(long.MinValue, 5000), Eps, "most negative mass");
            Assert.AreEqual(0.8, JumpPhysics.LoadMultiplier(7000, 5000), Eps, "140 % is clamped to 100 %");
            Assert.AreEqual(0.8, JumpPhysics.LoadMultiplier(long.MaxValue, 1), Eps, "huge overload");
            Assert.AreEqual(1.0, JumpPhysics.LoadMultiplier(1, long.MaxValue), Eps, "1 g in a huge bag");
            Assert.AreEqual(0.99992, JumpPhysics.LoadMultiplier(2501, 5000), Eps, "50.02 %: linear from just over half");
            JumpConfig cfg = Cfg(HopRecovery.Binary, 2.0);
            // Make clamps the multiplier to [0.8, 1.0]: below is the 100 % row, above or NaN is the empty bag.
            double[] badM = { 0.5, -3.0, 0.0 };
            for (int i = 0; i < badM.Length; i++)
            {
                JumpParams low = JumpPhysics.Make(Walk, badM[i], 1, true, in cfg);
                Assert.AreEqual(2.5043961347998, low.Vx, Eps, "m " + badM[i] + " clamps to 0.8 (vx)");
                Assert.AreEqual(2.5043961347998, low.Vy, Eps, "m " + badM[i] + " clamps to 0.8 (vy)");
                Assert.AreEqual(1.28, low.Distance, Eps, "m " + badM[i] + " clamps to 0.8 (distance)");
            }
            double[] highM = { 1.7, double.PositiveInfinity };
            for (int i = 0; i < highM.Length; i++)
            {
                JumpParams high = JumpPhysics.Make(Walk, highM[i], 1, true, in cfg);
                Assert.AreEqual(Vy0, high.Vy, Eps, "m " + highM[i] + " clamps to 1.0 (vy)");
                Assert.AreEqual(2.0, high.Distance, Eps, "m " + highM[i] + " clamps to 1.0 (distance)");
            }
            // NaN must still give a finite jump inside the table range (spec 7.3 "safe decimal handling").
            JumpParams nan = JumpPhysics.Make(Walk, double.NaN, 1, true, in cfg);
            Assert.That(nan.Distance, Is.InRange(1.28, 2.0), "NaN multiplier gives a jump inside the table range");
            Assert.That(nan.Vy, Is.InRange(2.5043961347998 - Eps, Vy0 + Eps), "NaN multiplier gives a finite vy");
            CellProbe<QaCells> flat = Probe(Flat());
            JumpParams clamped = JumpPhysics.Make(Walk, 0.5, -1, true, in cfg);
            JumpResult r;
            JumpPhysics.Trace(ref flat, 1.0, 0.0, in clamped, 1.0, out r);
            Assert.AreEqual(-1.28, r.Dx, Eps, "the swept jump uses the clamped multiplier");
            // Load is applied once: a walking-speed hop at 100 % is 0.8 x walk, not 0.8 x 0.8 x walk.
            JumpParams walkHop = JumpPhysics.Make(Walk, 0.8, 1, false, in cfg);
            Assert.AreEqual(0.88888888, walkHop.Vx, Eps, "short hop vx = m x walk");
            Assert.AreEqual(0.4543122194568, walkHop.Distance, Eps, "short hop distance = m walk x m T0");
            // Upgraded walk above the base air speed: air vx = m x walk (spec: upgraded base x multiplier).
            JumpParams fast = JumpPhysics.Make(4.2, 0.8, 1, true, in cfg);
            Assert.AreEqual(3.36, fast.Vx, Eps, "4.2 m/s walk at 100 %");
            Assert.AreEqual(1.7173002067198, fast.Distance, Eps, "4.2 m/s walk at 100 %: 3.36 x 0.8 T0");
        }

        // ------------------------------------------------------------------ sweep on hand-built maps

        [Test]
        public void FlatJumpIsTwoMetresBothWays()
        {
            Landing right = new Landing(3.0, 0.0, 28, 0, T0, false, false);
            Landing left = new Landing(-1.0, 0.0, -12, 0, T0, false, false);
            JumpResult r = Jump(Flat(), 1.0, 1.0, 1, 1.0);
            Expect(r, right, "flat right");
            Assert.That(r.Dx, Is.InRange(1.9, 2.1), "spec 7.2 acceptance band");
            JumpResult l = Jump(Flat(), 1.0, 1.0, -1, 1.0);
            Expect(l, left, "flat left");
            Assert.AreEqual(r.Dx, -l.Dx, Eps, "left and right distances are equal");
            // Off-node take-off: the landing X is continuous, not snapped (N4).
            Expect(Jump(Flat(), 1.037, 1.0, 1, 1.0), new Landing(3.037, 0.0, 28, 0, T0, false, false), "flat right from 1.037");
            Expect(Jump(Flat(), 1.037, 1.0, -1, 1.0), new Landing(-0.963, 0.0, -12, 0, T0, false, false), "flat left from 1.037");
        }

        [Test]
        public void GapsAtEmptyLoad()
        {
            // 1.0 / 1.5 / 1.9 m and the 2.2 m limit: the box lands 2.0 m on, columns 20..23, all on the far side or one cell on it.
            int[] gaps = { 10, 15, 19, 22 };
            for (int i = 0; i < gaps.Length; i++)
            {
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    string what = (gaps[i] / 10.0) + " m gap, dir " + dir;
                    JumpResult r = Jump(Gap(gaps[i], dir), 0.2, 1.0, dir, 1.0);
                    Expect(r, new Landing(0.2 + dir * 2.0, 0.0, dir * 20, 0, T0, false, false), what);
                    Assert.AreEqual(0.1, r.LandSupport, Eps, what + ": support (capped at one cell)");
                    Assert.AreEqual(0, r.Slides, what + ": no slide");
                }
            }
            // 2.3 m: the box arrives one cell short, meets the far face and drops into the 4 m pit.
            for (int dir = -1; dir <= 1; dir += 2)
            {
                JumpResult miss = Jump(Gap(23, dir), 0.2, 1.0, dir, 1.0);
                Assert.AreEqual(JumpStart.Started, miss.Start, "2.3 m gap: take-off");
                Assert.IsFalse(miss.Landed, "2.3 m gap, dir " + dir + ": no landing within 1 m of take-off height");
                Expect(Jump(Gap(23, dir), 0.2, 1.0, dir, 10.0), new Landing(0.2 + dir * 2.0, -4.0, dir * 20, -40, Pit4T, true, false), "2.3 m gap, dir " + dir + ", into the pit");
            }
        }

        [Test]
        public void GapsUnderLoad()
        {
            // 100 %: D 1.28 m, the box ends at 1.68 m; a 1.5 m gap leaves 0.08 m on the far edge (>= 0.05 m), 1.6 m leaves none.
            JumpResult r = Jump(Gap(15, 1), 0.2, 0.8, 1, 1.0);
            Expect(r, new Landing(1.48, 0.0, 13, 0, 0.5111012520000, false, false), "1.5 m gap at 100 %");
            Assert.AreEqual(0.08, r.LandSupport, Eps, "1.5 m gap at 100 %: support");
            Assert.IsFalse(Jump(Gap(16, 1), 0.2, 0.8, 1, 1.0).Landed, "1.6 m gap at 100 % is not crossed");
            // 75 %: D 1.62 m; 1.8 m gap lands, 1.9 m leaves 0.02 m (< 0.05 m) and slides off into the pit.
            Expect(Jump(Gap(18, 1), 0.2, 0.9, 1, 1.0), new Landing(1.82, 0.0, 16, 0, 0.5749889084999, false, false), "1.8 m gap at 75 %");
            Assert.IsFalse(Jump(Gap(19, 1), 0.2, 0.9, 1, 1.0).Landed, "1.9 m gap at 75 % is not crossed");
            JumpResult slide = Jump(Gap(19, 1), 0.2, 0.9, 1, 10.0);
            Expect(slide, new Landing(1.8, -4.0, 16, -40, 1.2356397974526, true, false), "1.9 m gap at 75 %, into the pit");
            Assert.AreEqual(1, slide.Slides, "1.9 m gap at 75 %: pushed off a 0.02 m edge");
            // Mirror: the solid cell is now on the box's left (front) end.
            Assert.IsFalse(Jump(Gap(19, -1), 0.2, 0.9, -1, 1.0).Landed, "1.9 m gap at 75 % leftward is not crossed");
            JumpResult mirror = Jump(Gap(19, -1), 0.2, 0.9, -1, 10.0);
            Expect(mirror, new Landing(-1.4, -4.0, -16, -40, 1.2356397974526, true, false), "1.9 m gap at 75 % leftward, into the pit");
            Assert.AreEqual(1, mirror.Slides, "1.9 m gap at 75 % leftward: pushed off a 0.02 m edge");
        }

        [Test]
        public void CeilingClearanceAtEmptyLoad()
        {
            // The head reaches exactly 1.7 m: contact is not overlap, so 1.7 m and 1.9 m corridors give the full 2 m jump.
            int[] clear = { 17, 19 };
            for (int i = 0; i < clear.Length; i++)
            {
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    Expect(Jump(Corridor(clear[i]), 1.0, 1.0, dir, 1.0), new Landing(1.0 + dir * 2.0, 0.0, dir > 0 ? 28 : -12, 0, T0, false, false), (clear[i] / 10.0) + " m ceiling, dir " + dir);
                }
            }
            // 1.6 m: bump at 0.4 m, fall from rest; x keeps going.
            Expect(Jump(Corridor(16), 1.0, 1.0, 1, 1.0), new Landing(1.0 + BumpDx, 0.0, 22, 0, BumpT, false, true), "1.6 m ceiling right");
            Expect(Jump(Corridor(16), 1.0, 1.0, -1, 1.0), new Landing(1.0 - BumpDx, 0.0, -6, 0, BumpT, false, true), "1.6 m ceiling left");
            // 100 % load: apex 0.32 m, head 1.52 m, so 1.6 m is clear.
            Expect(Jump(Corridor(16), 1.0, 0.8, 1, 1.0), new Landing(2.28, 0.0, 21, 0, 0.5111012520000, false, false), "1.6 m ceiling at 100 %");
            // 1.2 m: the row above the head is solid, the jump is refused.
            JumpResult none = Jump(Corridor(12), 1.0, 1.0, 1, 1.0);
            Assert.AreEqual(JumpStart.NoHeadroom, none.Start, "1.2 m ceiling refuses the take-off");
            Assert.IsFalse(none.Landed, "1.2 m ceiling: nothing happens");
        }

        [Test]
        public void StepUpAtEmptyLoad()
        {
            Expect(Jump(Step(3, 0, 1), 1.0, 1.0, 1, 1.0), new Landing(1.0 + Step3Dx, 0.3, 21, 3, Step3T, true, false), "0.3 m ledge right");
            Expect(Jump(Step(3, 0, -1), 1.0, 1.0, -1, 1.0), new Landing(1.0 - Step3Dx, 0.3, -5, 3, Step3T, true, false), "0.3 m ledge left");
            Expect(Jump(Step(4, 0, 1), 1.0, 1.0, 1, 1.0), new Landing(1.0 + Step4Dx, 0.4, 17, 4, Step4T, true, false), "0.4 m ledge right");
            Expect(Jump(Step(4, 0, -1), 1.0, 1.0, -1, 1.0), new Landing(1.0 - Step4Dx, 0.4, -1, 4, Step4T, true, false), "0.4 m ledge left");
            // 0.5 m equals the apex: no time to move over it, back on the ground under the take-off.
            Expect(Jump(Step(5, 0, 1), 1.0, 1.0, 1, 1.0), new Landing(1.0, 0.0, 8, 0, T0, true, false), "0.5 m ledge right");
            Expect(Jump(Step(5, 0, -1), 1.0, 1.0, -1, 1.0), new Landing(1.0, 0.0, 8, 0, T0, true, false), "0.5 m ledge left");
            // 0.4 m ledge 0.5 m ahead: wall at 0.16 s (feet at 0.375 m), resume at 0.4 m.
            Expect(Jump(Step(4, 5, 1), 1.0, 1.0, 1, 1.0), new Landing(1.5 + Step4Dx, 0.4, 22, 4, Step4T, true, false), "0.4 m ledge 0.5 m ahead");
        }

        [Test]
        public void StepUpUnderLoad()
        {
            // 80 %: apex 0.3872 m never clears 0.4 m.
            Expect(Jump(Step(4, 0, 1), 1.0, 0.88, 1, 1.0), new Landing(1.0, 0.0, 8, 0, 0.5622113771999, true, false), "0.4 m ledge at 80 %");
            // 100 %: apex 0.32 m clears 0.3 m for 2 x sqrt(0.04 / 9.8) s at 0.8 sqrt(9.8) m/s = 0.32 m.
            Expect(Jump(Step(3, 0, 1), 1.0, 0.8, 1, 1.0), new Landing(1.32, 0.3, 11, 3, 0.3194382825000, true, false), "0.3 m ledge at 100 %");
        }

        [Test]
        public void NoTakeOffWithoutGround()
        {
            JumpConfig cfg = Cfg(HopRecovery.Binary, 2.0);
            JumpParams p = JumpPhysics.Make(Walk, 1.0, 1, true, in cfg);
            CellProbe<QaCells> flat = Probe(Flat());
            JumpState s;
            // Spec 7.1 "no endless air jumps": mid-air feet (row-aligned or not) cannot take off.
            Assert.AreEqual(JumpStart.NotGrounded, JumpPhysics.Begin(ref flat, 1.0, 0.3, in p, out s), "feet 0.3 m above flat ground");
            Assert.AreEqual(JumpStart.NotGrounded, JumpPhysics.Begin(ref flat, 1.0, 0.25, in p, out s), "feet between rows");
            Assert.AreEqual(JumpStart.Started, JumpPhysics.Begin(ref flat, 1.0, 0.0, in p, out s), "on the ground");
            Assert.AreEqual(JumpStatus.Flying, JumpPhysics.Advance(ref flat, ref s, 0.3194382825000), "at the apex");
            JumpState again;
            Assert.AreEqual(JumpStart.NotGrounded, JumpPhysics.Begin(ref flat, s.X, s.Y, in p, out again), "a second take-off from the apex");
            // Edge of a gap: 0.06 m of the body over the edge may jump, 0.04 m may not (N4 minimum support 0.05 m).
            CellProbe<QaCells> edge = Probe(Gap(10, 1));
            Assert.AreEqual(0.06, JumpPhysics.GroundSupport(ref edge, 0.24, 0.0), Eps, "support with 0.06 m on the edge");
            Assert.AreEqual(0.04, JumpPhysics.GroundSupport(ref edge, 0.26, 0.0), Eps, "support with 0.04 m on the edge");
            Assert.AreEqual(JumpStart.Started, JumpPhysics.Begin(ref edge, 0.24, 0.0, in p, out s), "0.06 m on the edge");
            Assert.AreEqual(JumpStart.NotGrounded, JumpPhysics.Begin(ref edge, 0.26, 0.0, in p, out s), "0.04 m on the edge");
        }

        // ------------------------------------------------------------------ dt independence of the landing

        [Test]
        public void LandingDetectionIsDtIndependent()
        {
            double[] rates = { 30.0, 60.0, 120.0 };
            for (int scene = 0; scene < SceneCount; scene++)
            {
                for (int k = 0; k < rates.Length; k++)
                {
                    SampleScene(scene, 1.0 / rates[k], 0, rates[k] + " Hz");
                }
                SampleScene(scene, 0.0, 20261205 + scene, "random 1..34 ms");
            }
        }

        private static void SceneOf(int scene, out QaCells cells, out double footX, out int dir, out Landing e)
        {
            footX = 1.0;
            dir = 1;
            if (scene == 0)
            {
                cells = Flat();
                e = new Landing(3.0, 0.0, 28, 0, T0, false, false);
            }
            else if (scene == 1)
            {
                cells = Flat();
                dir = -1;
                e = new Landing(-1.0, 0.0, -12, 0, T0, false, false);
            }
            else if (scene == 2)
            {
                cells = Corridor(16);
                e = new Landing(1.0 + BumpDx, 0.0, 22, 0, BumpT, false, true);
            }
            else if (scene == 3)
            {
                cells = Step(4, 0, 1);
                e = new Landing(1.0 + Step4Dx, 0.4, 17, 4, Step4T, true, false);
            }
            else if (scene == 4)
            {
                cells = Step(4, 0, -1);
                dir = -1;
                e = new Landing(1.0 - Step4Dx, 0.4, -1, 4, Step4T, true, false);
            }
            else
            {
                cells = Gap(23, 1);
                footX = 0.2;
                e = new Landing(2.2, -4.0, 20, -40, Pit4T, true, false);
            }
        }

        /// <summary>Hand trajectory of each scene: free parabola, bump restart, wall stop until the ledge is cleared, wall in the pit.</summary>
        private static void ExpectedPosition(int scene, double t, out double x, out double y)
        {
            double free = Vy0 * t;
            y = Vy0 * t - 4.9 * t * t;
            if (scene == 0)
            {
                x = 1.0 + free;
            }
            else if (scene == 1)
            {
                x = 1.0 - free;
            }
            else if (scene == 2)
            {
                x = 1.0 + free;
                if (t > BumpT1)
                {
                    double d = t - BumpT1;
                    y = 0.4 - 4.9 * d * d;
                }
            }
            else if (scene == 3 || scene == 4)
            {
                double moved = t > Step4T1 ? Vy0 * (t - Step4T1) : 0.0;
                x = scene == 3 ? 1.0 + moved : 1.0 - moved;
            }
            else
            {
                x = t < T0 ? 0.2 + free : 2.2;
            }
        }

        private static void SampleScene(int scene, double dt, int seed, string label)
        {
            QaCells cells;
            double footX;
            int dir;
            Landing e;
            SceneOf(scene, out cells, out footX, out dir, out e);
            string what = "scene " + scene + ", " + label;
            JumpConfig cfg = Cfg(HopRecovery.Binary, 2.0);
            JumpParams p = JumpPhysics.Make(Walk, 1.0, dir, true, in cfg);
            CellProbe<QaCells> probe = Probe(cells);
            JumpState s;
            Assert.AreEqual(JumpStart.Started, JumpPhysics.Begin(ref probe, footX, 0.0, in p, out s), what + ": take-off");
            Random rng = seed != 0 ? new Random(seed) : null;
            double t = 0.0;
            double h = dt;
            int steps = 0;
            JumpStatus st = JumpStatus.Flying;
            while (steps < 5000)
            {
                h = rng != null ? 0.001 + 0.033 * rng.NextDouble() : dt;
                st = JumpPhysics.Advance(ref probe, ref s, h);
                t += h;
                steps++;
                if (st != JumpStatus.Flying)
                { break; }
                double x;
                double y;
                ExpectedPosition(scene, t, out x, out y);
                if (Math.Abs(s.X - x) > Eps || Math.Abs(s.Y - y) > Eps)
                {
                    Assert.Fail(what + ": sample " + steps + " at t " + t + " is (" + s.X + ", " + s.Y + "), hand (" + x + ", " + y + ")");
                }
            }
            Assert.AreEqual(JumpStatus.Landed, st, what + ": lands");
            Assert.AreEqual(e.T, s.LandTime, Eps, what + ": landing time is the analytic instant, not a step end");
            Assert.AreEqual(e.X, s.LandX, Eps, what + ": landing X");
            Assert.AreEqual(e.Y, s.LandY, Eps, what + ": landing Y");
            Assert.AreEqual(e.Nx, s.LandNx, what + ": landing node X");
            Assert.AreEqual(e.Ny, s.LandNy, what + ": landing node Y");
            Assert.AreEqual(e.Wall, s.HitWall, what + ": wall");
            Assert.AreEqual(e.Ceiling, s.HitCeiling, what + ": ceiling");
            Assert.AreEqual(e.X, s.X, Eps, what + ": motor X at landing");
            Assert.AreEqual(e.Y, s.Y, Eps, what + ": motor Y at landing");
            Assert.AreEqual(t - e.T, s.Leftover, Eps, what + ": unused part of the landing step");
            Assert.That(s.Leftover, Is.InRange(0.0, h), what + ": leftover lies inside the last step");
            if (rng == null)
            {
                Assert.AreEqual((int)Math.Ceiling(e.T / dt), steps, what + ": landing reported in the step that contains it");
            }
            Assert.AreEqual(JumpStatus.Landed, JumpPhysics.Advance(ref probe, ref s, 0.02), what + ": stays landed");
            Assert.AreEqual(e.X, s.X, Eps, what + ": no motion after landing");
        }

        // ------------------------------------------------------------------ hop recovery (ledger N17)

        [Test]
        public void ImmediateRehopFollowsRecoveryRule()
        {
            // Binary capacity 2 (code default): two full jumps, then walking-speed hops (vx = w) until one recovery is paid.
            ExpectRehops(HopRecovery.Binary, 2.0, 1.0, new double[] { 2.0, 2.0, HopWalk, HopWalk, HopWalk, HopWalk, HopWalk, HopWalk, 2.0, HopWalk }, "binary, capacity 2");
            // Capacity 1 is the strict N17 reading: the first re-take-off already runs at walking speed.
            ExpectRehops(HopRecovery.Binary, 1.0, 1.0, new double[] { 2.0, HopWalk, HopWalk, HopWalk, HopWalk, HopWalk, HopWalk, 2.0, HopWalk, HopWalk }, "binary, capacity 1");
            ExpectRehops(HopRecovery.Continuous, 2.0, 1.0, new double[] { 2.0, 2.0, HopCont, HopCont, HopCont, HopCont, HopCont, HopCont, HopCont, HopCont }, "continuous, capacity 2");
            // 100 %: 1.28 m full jumps, hops at 0.8 x walk for 0.8 T0 (load applied once).
            ExpectRehops(HopRecovery.Binary, 2.0, 0.8, new double[] { 1.28, 1.28, 0.4543122194568, 0.4543122194568, 0.4543122194568, 0.4543122194568, 0.4543122194568, 0.4543122194568, 1.28 }, "binary, capacity 2, 100 %");
            // After two full jumps the debt is 2 R (R = 3.2315349 s); full power needs the debt back to R.
            ExpectAfterRest(3.1, HopWalk);
            ExpectAfterRest(3.3, 2.0);
        }

        private static void ExpectRehops(HopRecovery mode, double capacity, double m, double[] expected, string what)
        {
            JumpConfig cfg = Cfg(mode, capacity);
            CellProbe<QaCells> flat = Probe(Flat());
            double now = 0.0;
            double readyAt = 0.0;
            for (int i = 0; i < expected.Length; i++)
            {
                double debt = readyAt > now ? readyAt - now : 0.0;
                JumpParams p = JumpPhysics.MakeForDebt(Walk, m, 1, debt, in cfg);
                JumpResult r;
                JumpPhysics.Trace(ref flat, 1.0, 0.0, in p, 1.0, out r);
                Assert.IsTrue(r.Landed, what + ": hop " + (i + 1) + " lands");
                Assert.AreEqual(expected[i], r.Dx, Eps, what + ": hop " + (i + 1) + " distance");
                Assert.AreEqual(m * T0, r.AirTime, Eps, what + ": hop " + (i + 1) + " keeps its vy");
                if (mode == HopRecovery.Binary && expected[i] < 1.0)
                {
                    Assert.AreEqual(m * Walk, p.Vx, Eps, what + ": hop " + (i + 1) + " re-takes off at walking speed");
                }
                now += r.AirTime;
                readyAt = now + r.Debt;
            }
        }

        private static void ExpectAfterRest(double rest, double expectedDx)
        {
            JumpConfig cfg = Cfg(HopRecovery.Binary, 2.0);
            CellProbe<QaCells> flat = Probe(Flat());
            double now = 0.0;
            double readyAt = 0.0;
            JumpResult r = new JumpResult();
            for (int i = 0; i < 3; i++)
            {
                double debt = readyAt > now ? readyAt - now : 0.0;
                JumpParams p = JumpPhysics.MakeForDebt(Walk, 1.0, 1, debt, in cfg);
                JumpPhysics.Trace(ref flat, 1.0, 0.0, in p, 1.0, out r);
                now += r.AirTime;
                readyAt = now + r.Debt;
                if (i == 1)
                {
                    Assert.AreEqual(6.4630698900006, r.Debt, 1e-7, "debt after two full jumps = 2 R");
                    now += rest;
                }
            }
            Assert.AreEqual(expectedDx, r.Dx, Eps, "third jump after resting " + rest + " s");
        }

        [Test]
        public void SustainedHopSpeedStaysWithin1_3Walk()
        {
            // Bound = 0.3 w x capacity x R_full, R_full = (vFull - 1.3 w) T / (0.3 w): the most a hop budget can run ahead.
            double best = HopPolicies(Walk, 1.0, Walk, HopRecovery.Binary, 2.0, 2.1543566084566, "empty, binary, capacity 2");
            Assert.GreaterOrEqual(best, 1.29 * Walk, "the 1.3 x walk ceiling is reachable (rule is not over-conservative)");
            HopPolicies(Walk, 1.0, Walk, HopRecovery.Binary, 1.0, 1.0771783042283, "empty, binary, capacity 1");
            HopPolicies(Walk, 0.8, 0.88888888, HopRecovery.Binary, 2.0, 1.3787882294122, "100 %, binary, capacity 2");
            HopPolicies(0.8333333, 1.0, 0.8333333, HopRecovery.Binary, 2.0, 2.6157674978694, "3 km/h worker, binary, capacity 2");
            HopPolicies(Walk, 1.0, Walk, HopRecovery.Continuous, 2.0, 2.1543566084566, "empty, continuous, capacity 2");
        }

        /// <summary>
        /// Every "jump, then rest r s (standing or walking at w), repeat" policy for 300 s. Checks: distance never runs more
        /// than the bound ahead of 1.3 w t, and at every debt-free take-off it is not ahead at all.
        /// </summary>
        private static double HopPolicies(double walkBase, double m, double w, HopRecovery mode, double capacity, double bound, string what)
        {
            JumpConfig cfg = Cfg(mode, capacity);
            CellProbe<QaCells> flat = Probe(Flat());
            double best = 0.0;
            double worstExcess = double.NegativeInfinity;
            double worstLongAverage = 0.0;
            for (int k = 0; k <= 70; k++)
            {
                for (int walking = 0; walking < 2; walking++)
                {
                    double rest = k * 0.1;
                    double now = 0.0;
                    double x = 0.0;
                    double readyAt = 0.0;
                    while (now < 300.0)
                    {
                        double debt = readyAt > now ? readyAt - now : 0.0;
                        if (debt == 0.0 && x > 1.3 * w * now + 1e-9)
                        {
                            Assert.Fail(what + ": debt-free at " + now + " s but " + x + " m is ahead of 1.3 x walk, rest " + rest);
                        }
                        JumpParams p = JumpPhysics.MakeForDebt(walkBase, m, 1, debt, in cfg);
                        JumpResult r;
                        JumpPhysics.Trace(ref flat, 1.0, 0.0, in p, 1.0, out r);
                        if (!r.Landed)
                        {
                            Assert.Fail(what + ": a flat hop did not land");
                        }
                        now += r.AirTime;
                        x += r.Dx;
                        readyAt = now + r.Debt;
                        double excess = x - 1.3 * w * now;
                        if (excess > worstExcess)
                        {
                            worstExcess = excess;
                        }
                        now += rest;
                        if (walking == 1)
                        {
                            x += w * rest;
                        }
                    }
                    double average = x / now;
                    if (average > best)
                    {
                        best = average;
                    }
                    if (average / w > worstLongAverage)
                    {
                        worstLongAverage = average / w;
                    }
                }
            }
            TestContext.WriteLine(what + ": max distance ahead of 1.3 w t = " + worstExcess.ToString("F6") + " m (bound " + bound.ToString("F6") + "), best 300 s average = " + worstLongAverage.ToString("F4") + " x walk");
            Assert.LessOrEqual(worstExcess, bound + 1e-9, what + ": distance ahead of 1.3 x walk stays within 0.3 w cap R_full");
            Assert.LessOrEqual(worstLongAverage, 1.3 + bound / (300.0 * w) + 1e-9, what + ": 300 s average");
            return best;
        }

        // ------------------------------------------------------------------ allocation and the live grid

        [Test]
        public void SweepCallsAllocateNothing()
        {
            JumpConfig cfg = Cfg(HopRecovery.Binary, 2.0);
            CellProbe<QaCells> flat = Probe(Flat());
            CellProbe<QaCells> pit = Probe(Gap(23, 1));
            CellProbe<QaCells> corr = Probe(Corridor(16));
            CellProbe<QaCells> step = Probe(Step(4, 0, -1));
            CellProbe<QaCells> slide = Probe(Gap(19, 1));
            JumpParams right = JumpPhysics.Make(Walk, 1.0, 1, true, in cfg);
            JumpParams left = JumpPhysics.Make(Walk, 1.0, -1, true, in cfg);
            JumpParams medium = JumpPhysics.Make(Walk, 0.9, 1, true, in cfg);
            long sink = 0;
            for (int i = 0; i < 20; i++)
            {
                sink += Sweep(ref flat, 1.0, in right, in cfg) + Sweep(ref pit, 0.2, in right, in cfg) + Sweep(ref corr, 1.0, in left, in cfg) + Sweep(ref step, 1.0, in left, in cfg) + Sweep(ref slide, 0.2, in medium, in cfg);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            JumpResult one;
            JumpPhysics.Trace(ref pit, 0.2, 0.0, in right, 10.0, out one);
            long single = GC.GetAllocatedBytesForCurrentThread() - before;
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++)
            {
                sink += Sweep(ref flat, 1.0, in right, in cfg) + Sweep(ref pit, 0.2, in right, in cfg) + Sweep(ref corr, 1.0, in left, in cfg) + Sweep(ref step, 1.0, in left, in cfg) + Sweep(ref slide, 0.2, in medium, in cfg);
            }
            long many = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.IsTrue(one.Landed, "the measured single call did its work");
            Assert.Greater(sink, 0L);
            Assert.AreEqual(0L, single, "one Trace call allocates nothing");
            Assert.AreEqual(0L, many, "2,500 Trace + Begin/Advance(1/60) + hop calls over five maps allocate nothing");
        }

        private static long Sweep(ref CellProbe<QaCells> probe, double footX, in JumpParams p, in JumpConfig cfg)
        {
            JumpResult r;
            JumpPhysics.Trace(ref probe, footX, 0.0, in p, 10.0, out r);
            long n = r.Events;
            JumpState s;
            if (JumpPhysics.Begin(ref probe, footX, 0.0, in p, out s) != JumpStart.Started)
            { return n; }
            while (n < 100000 && JumpPhysics.Advance(ref probe, ref s, 1.0 / 60.0) == JumpStatus.Flying)
            {
                n++;
            }
            JumpParams q = JumpPhysics.MakeForDebt(Walk, 0.9, 1, s.LandDebt, in cfg);
            n += q.Full ? 1 : 2;
            n += (long)(JumpPhysics.GroundSupport(ref probe, footX, 0.0) * 10.0);
            return n;
        }

        [Test]
        public void LiveNavGridGapsLeftward()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4711);
            // 1.9 m gap = columns 500..518 and 2.3 m gap = columns 600..622, 3 m deep, cut on 0.1 m boundaries.
            DebugWorldTools.Carve(w, 50.0, -3.0, 51.9, 0.0);
            DebugWorldTools.Carve(w, 60.0, -3.0, 62.3, 0.0);
            NavGrid nav = w.Nav;
            Assert.AreEqual(4, nav.W, "body width in nav cells");
            Assert.AreEqual(12, nav.H, "body height in nav cells");
            Assert.IsTrue(!nav.IsOpenCell(499, -1) && nav.IsOpenCell(500, -1) && nav.IsOpenCell(518, -1) && !nav.IsOpenCell(519, -1), "1.9 m gap columns");
            Assert.IsTrue(!nav.IsOpenCell(599, -1) && nav.IsOpenCell(600, -1) && nav.IsOpenCell(622, -1) && !nav.IsOpenCell(623, -1), "2.3 m gap columns");
            Assert.IsTrue(nav.IsOpenCell(600, -30) && !nav.IsOpenCell(600, -31), "2.3 m gap floor at -3.0 m");
            NavJumpProbe live = new NavJumpProbe(nav);
            JumpConfig cfg = Cfg(HopRecovery.Binary, 2.0);
            JumpParams p = JumpPhysics.Make(Walk, 1.0, -1, true, in cfg);
            JumpResult r;
            // Body columns 516..519, only 519 on the right edge (foot X 51.8); lands on columns 496..499.
            JumpPhysics.Trace(ref live, 51.8, 0.0, in p, 1.0, out r);
            Expect(r, new Landing(49.8, 0.0, 496, 0, T0, false, false), "live 1.9 m gap leftward");
            // Body columns 620..623 (foot X 62.2): arrives at columns 600..603, meets the face of column 599 and drops 3 m.
            JumpPhysics.Trace(ref live, 62.2, 0.0, in p, 1.0, out r);
            Assert.AreEqual(JumpStart.Started, r.Start, "live 2.3 m gap: take-off");
            Assert.IsFalse(r.Landed, "live 2.3 m gap: no landing within 1 m");
            JumpPhysics.Trace(ref live, 62.2, 0.0, in p, 10.0, out r);
            Expect(r, new Landing(60.2, -3.0, 600, -30, Pit3T, true, false), "live 2.3 m gap leftward, into the gap");
            long sink = 0;
            for (int i = 0; i < 20; i++)
            {
                sink += LiveSweep(ref live, in p);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++)
            {
                sink += LiveSweep(ref live, in p);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Greater(sink, 0L);
            Assert.AreEqual(0L, bytes, "1,000 live traces and their 1/60 s sub-steps allocate nothing");
        }

        private static long LiveSweep(ref NavJumpProbe probe, in JumpParams p)
        {
            JumpResult r;
            JumpPhysics.Trace(ref probe, 51.8, 0.0, in p, 1.0, out r);
            long n = r.Events;
            JumpPhysics.Trace(ref probe, 62.2, 0.0, in p, 10.0, out r);
            n += r.Events;
            JumpState s;
            if (JumpPhysics.Begin(ref probe, 62.2, 0.0, in p, out s) != JumpStart.Started)
            { return n; }
            while (n < 100000 && JumpPhysics.Advance(ref probe, ref s, 1.0 / 60.0) == JumpStatus.Flying)
            {
                n++;
            }
            return n;
        }
    }
}
