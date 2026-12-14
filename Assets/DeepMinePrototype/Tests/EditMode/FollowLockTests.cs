using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// The render camera lock (LOCK4, DESIGN.md 3.3 and critique X3). Same rule as Tools/Overhaul/pxreplay.js; the numbers
    /// in the asserts come from that replay. These check the rule itself; what the build drew is checked from captures.
    /// </summary>
    public class FollowLockTests
    {
        private struct Run
        {
            public int TailRange;
            public int TailReversals;
            public int BackSteps;
            public double MaxErr;
            public int Pops;
            public int Acquires;
            public bool AllWhole;
            /// <summary>Screen steps undone on the very next frame (A, B, A): a one-frame flick.</summary>
            public int Flicks;
        }

        /// <summary>Feeds (focus, target) metres at ppm through one axis; screen place of the body = q(T) - R.</summary>
        private static Run Replay(double[] focus, double[] target, double ppm, int tail)
        {
            FollowLock l = new FollowLock();
            int n = focus.Length;
            double[] scr = new double[n];
            double[] r = new double[n];
            Run run = new Run();
            run.AllWhole = true;
            for (int i = 0; i < n; i++)
            {
                double f = focus[i] * ppm;
                double t = target[i] * ppm;
                r[i] = l.Step(f, t, true, false);
                scr[i] = PixelGrid.Round(t) - r[i];
                run.MaxErr = Math.Max(run.MaxErr, Math.Abs(scr[i] - (t - f)));
                if (i > 1 && scr[i - 1] != scr[i - 2] && scr[i] == scr[i - 2])
                {
                    run.Flicks++;
                }
                if (r[i] != Math.Floor(r[i]))
                {
                    run.AllWhole = false;
                }
                if (i > 0 && (r[i] - r[i - 1]) * Math.Sign(f - focus[i - 1] * ppm) < 0)
                {
                    run.BackSteps++;
                }
            }
            double lo = double.MaxValue;
            double hi = double.MinValue;
            int last = 0;
            for (int i = Math.Max(0, n - tail); i < n; i++)
            {
                lo = Math.Min(lo, scr[i]);
                hi = Math.Max(hi, scr[i]);
                if (i > Math.Max(0, n - tail))
                {
                    int d = Math.Sign(scr[i] - scr[i - 1]);
                    if (d != 0)
                    {
                        if (last != 0 && d != last)
                        {
                            run.TailReversals++;
                        }
                        last = d;
                    }
                }
            }
            run.TailRange = (int)(hi - lo);
            run.Pops = l.Pops;
            run.Acquires = l.Acquires;
            return run;
        }

        /// <summary>The follow camera of CameraController.Tick (k = 1 - exp(-8 dt)) after a body walking at speed m/s.</summary>
        private static void Follow(double hz, double speed, double seconds, double x0, bool camp, double frameMin, double frameMax, double viewWidth, out double[] focus, out double[] target)
        {
            int n = (int)Math.Round(seconds * hz);
            focus = new double[n];
            target = new double[n];
            double t = x0;
            double f = camp ? Blend(t, frameMin, frameMax, viewWidth) : t;
            double dt = 1.0 / hz;
            for (int i = 0; i < n; i++)
            {
                if (i >= 5)
                {
                    t += speed * dt;
                }
                double goal = camp ? Blend(t, frameMin, frameMax, viewWidth) : t;
                f += (goal - f) * (1.0 - Math.Exp(-dt * 8.0));
                focus[i] = f;
                target[i] = t;
            }
        }

        private static double Blend(double px, double frameMin, double frameMax, double viewWidth)
        {
            double tx;
            double ty;
            CameraController.FollowTarget(px, 0.0, 0.6, frameMin, frameMax, viewWidth, 10.0, out tx, out ty);
            return tx;
        }

        [Test]
        public void RecordedWalkHoldsTheMinerStillOnScreen()
        {
            Run run = Replay(WalkFocus, WalkTarget, 200.0, 20);
            Assert.IsTrue(run.AllWhole, "render camera on whole pixels");
            Assert.AreEqual(0, run.TailRange, "miner still on screen over the last 20 frames");
            Assert.AreEqual(0, run.BackSteps, "never steps against the logical camera");
            Assert.LessOrEqual(run.MaxErr, 0.8, "within 0.8 px of the unrounded place");
            Assert.AreEqual(0, run.Pops, "no pop");
        }

        [Test]
        public void SlowBodyAtHighRefreshStaysLocked()
        {
            // 144 Hz at 0.5 px per cell: the miner moves 0.39 px a frame (critique X3: LOCK3 re-acquired 130 times here).
            double[] focus;
            double[] target;
            Follow(144.0, 1.1111111, 4.0, 20.0, false, 0, 0, 0, out focus, out target);
            Run run = Replay(focus, target, 50.0, 48);
            Assert.LessOrEqual(run.Acquires, 2, "acquired once, not over and over");
            Assert.AreEqual(0, run.TailReversals, "no back-and-forth in the last third of a second");
            Assert.AreEqual(0, run.TailRange, "still on screen at the end");
            Assert.LessOrEqual(run.MaxErr, FollowLock.HoldPixels, "within the hold allowance (DESIGN C8 5: 1.25 px)");
            Assert.AreEqual(0, run.BackSteps);
            Assert.AreEqual(0, run.Flicks);
        }

        [Test]
        public void LeavingTheCampFramingDoesNotPop()
        {
            // 1080 lines at 0.375 px per cell, 60 Hz: the camp picture (11.6 m) fits, the camera blends to the miner.
            double[] focus;
            double[] target;
            Follow(60.0, 1.1111111, 8.0, 3.0, true, -5.8, 5.8, 1920.0 / 37.5, out focus, out target);
            Run run = Replay(focus, target, 37.5, 20);
            Assert.LessOrEqual(run.Pops, 1, "LOCK3 popped 6 times here");
            Assert.AreEqual(0, run.TailRange);
            Assert.AreEqual(0, run.BackSteps);
            Assert.AreEqual(0, run.Flicks, "px1 flicked here before the lock");
        }

        [Test]
        public void RecordedCampExitNeverFlicksBeforeTheLock()
        {
            // px1 build, 1080 walk_campexit_z0p375 (QA NEW-campexit): the miner went 225, 226, 225, 226 px on screen before
            // the lock took hold, because the camera and the miner were rounded apart at nearly the same speed.
            Run run = Replay(CampExitFocus, CampExitTarget, 37.5, 20);
            Assert.AreEqual(0, run.Flicks, "no one-frame back-and-forth");
            Assert.AreEqual(0, run.BackSteps);
            Assert.LessOrEqual(run.MaxErr, FollowLock.HoldPixels);
            Assert.AreEqual(0, run.Pops);
        }

        [Test]
        public void ScreenPlaceKeepsBetweenRoundingsBeforeTheLock()
        {
            // Not locked yet (f and the body far apart in speed for one frame): a step of the body's screen place that its
            // motion relative to f does not ask for is held while R stays close to f.
            FollowLock l = new FollowLock();
            l.Step(100.4, 300.0, true, false);
            double r = l.Step(100.6, 300.1, true, false);
            Assert.AreEqual(100.0, r, "f crossed a half pixel, the body did not: the body keeps its place on screen");
            Assert.AreEqual(1, l.Holds);
            r = l.Step(101.3, 300.9, true, false);
            Assert.AreEqual(101.0, r);
            Assert.AreEqual(200.0, PixelGrid.Round(300.9) - r, "both stepped: the same place");
        }

        [Test]
        public void StillBodyAxisTakesTheNearestPixel()
        {
            // Fix round 2 (QA C6-C7): at a walk start the camera settles vertically while the miner's height stays the same.
            // The hold kept R a pixel off f and that pixel became an extra step later. With the body still, R = q(f).
            FollowLock l = new FollowLock();
            double t = 1240.3;
            double f = 1250.0;
            double prevR = l.Step(f, t, true, false);
            double prevQ = PixelGrid.Round(f);
            int steps = 0;
            int nearest = 0;
            for (int i = 0; i < 60; i++)
            {
                f += (1238.6 - f) * 0.12;
                double r = l.Step(f, t, true, false);
                double q = PixelGrid.Round(f);
                Assert.AreEqual(q, r, "frame " + i);
                if (r != prevR)
                {
                    steps++;
                }
                if (q != prevQ)
                {
                    nearest++;
                }
                prevR = r;
                prevQ = q;
            }
            Assert.AreEqual(nearest, steps, "no step beyond those of the nearest pixel");
            Assert.AreEqual(0, l.Holds);
            Assert.IsFalse(l.Locked);
        }

        [Test]
        public void LockNeedsThreeMatchingFramesAndLetsGoAfterTwo()
        {
            FollowLock l = new FollowLock();
            l.Step(0.0, 0.0, true, false);
            l.Step(2.0, 2.0, true, false);
            l.Step(4.0, 4.0, true, false);
            Assert.IsFalse(l.Locked, "two matches are not enough");
            l.Step(6.0, 6.0, true, false);
            Assert.IsTrue(l.Locked, "three matches lock");
            l.Step(8.0, 8.9, true, false);
            Assert.IsTrue(l.Locked, "one mismatch keeps the lock");
            l.Step(10.0, 12.5, true, false);
            Assert.IsFalse(l.Locked, "two mismatches let go");
        }

        [Test]
        public void NotTrackingNeverLocks()
        {
            FollowLock l = new FollowLock();
            for (int i = 0; i < 20; i++)
            {
                l.Step(i * 1.7, i * 1.7, false, false);
            }
            Assert.IsFalse(l.Locked);
            Assert.AreEqual(PixelGrid.Round(19 * 1.7), l.RPrev, "free camera = nearest pixel");
        }

        [Test]
        public void ResetStartsFromTheNearestPixel()
        {
            FollowLock l = new FollowLock();
            for (int i = 0; i < 10; i++)
            {
                l.Step(i * 2.3, i * 2.3 + 0.4, true, false);
            }
            Assert.IsTrue(l.Locked);
            double r = l.Step(500.6, 500.6, true, true);
            Assert.IsFalse(l.Locked);
            Assert.AreEqual(501.0, r);
        }

        [Test]
        public void HoldsWhileTheLogicalCameraHolds()
        {
            FollowLock l = new FollowLock();
            l.Step(10.2, 10.2, true, false);
            double r = l.Step(10.2, 13.9, true, false);
            Assert.AreEqual(10.0, r);
            r = l.Step(10.2, 17.0, true, false);
            Assert.AreEqual(10.0, r, "a still logical camera keeps the picture still");
        }

        [Test]
        public void NeverStepsAgainstTheLogicalCamera()
        {
            FollowLock l = new FollowLock();
            double prevF = 0;
            double prevR = l.Step(0, 0, true, false);
            uint seed = 12345u;
            for (int i = 1; i < 5000; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                double df = ((seed >> 8) % 1000) / 250.0 - 1.5;
                seed = seed * 1664525u + 1013904223u;
                double jitter = ((seed >> 8) % 1000) / 2000.0 - 0.25;
                double f = prevF + df;
                double r = l.Step(f, f + jitter + Math.Sin(i * 0.05) * 3.0, true, false);
                Assert.IsFalse((r - prevR) * Math.Sign(f - prevF) < 0, "frame " + i);
                Assert.LessOrEqual(Math.Abs(r - f), FollowLock.PopPixels + 1.0, "frame " + i);
                prevF = f;
                prevR = r;
            }
        }

        [Test]
        public void SpeedsAWholePixelApartCannotFlick()
        {
            // A step of d pixels shows as floor(d) or ceil(d). Walking 3.70 px a frame with the camera swinging past at
            // 4.81: the body steps 3 or 4, the camera 4 or 5, the body's place changes by -2, -1 or 0, never forward.
            Assert.IsTrue(FollowLock.NoFlick(4.81, 3.70));
            Assert.IsTrue(FollowLock.NoFlick(-4.81, -3.70));
            // Camera 3.8, body 3.3: both step 3 or 4, so the place can go +1 one frame and -1 the next.
            Assert.IsFalse(FollowLock.NoFlick(3.8, 3.3));
            Assert.IsFalse(FollowLock.NoFlick(3.7, 3.7));
            // Camera slower: 2.5 (2 or 3) against 3.7 (3 or 4): 0, +1 or +2.
            Assert.IsTrue(FollowLock.NoFlick(2.5, 3.7));
            // Opposite ways (a panel shift coming back while he walks on): -4 or -3 against 3 or 4: +6 to +8.
            Assert.IsTrue(FollowLock.NoFlick(-3.3, 3.7));
            // A camera creeping the other way under a slow body: -1 or 0 against 0 or 1: 0, +1 or +2, one way only.
            Assert.IsTrue(FollowLock.NoFlick(-0.4, 0.3));
            // Both under a pixel the same way: 0 or 1 against 0 or 1 can go +1 and -1.
            Assert.IsFalse(FollowLock.NoFlick(0.4, 0.7));
        }

        /// <summary>Body at bodyStep px a frame, camera at camStep px a frame from camStart: the world scroll (render steps) and the body's steps on screen.</summary>
        private static void Drift(double bodyStep, double camStep, double camStart, int frames, out int minScroll, out int maxScroll, out int unevenPairs, out int minPlace, out int maxPlace)
        {
            FollowLock l = new FollowLock();
            double prevR = l.Step(camStart, 0.0, true, false);
            double prevPlace = PixelGrid.Round(0.0) - prevR;
            minScroll = int.MaxValue;
            maxScroll = int.MinValue;
            minPlace = int.MaxValue;
            maxPlace = int.MinValue;
            unevenPairs = 0;
            int lastScroll = 0;
            for (int i = 1; i <= frames; i++)
            {
                double t = bodyStep * i;
                double r = l.Step(camStart + camStep * i, t, true, false);
                int scroll = (int)(r - prevR);
                int place = (int)(PixelGrid.Round(t) - r - prevPlace);
                minScroll = Math.Min(minScroll, scroll);
                maxScroll = Math.Max(maxScroll, scroll);
                minPlace = Math.Min(minPlace, place);
                maxPlace = Math.Max(maxPlace, place);
                if (i > 1 && Math.Abs(scroll - lastScroll) >= 2)
                {
                    unevenPairs++;
                }
                lastScroll = scroll;
                prevR = r;
                prevPlace = PixelGrid.Round(t) - r;
            }
        }

        [Test]
        public void TheWorldScrollsEvenlyWhileTheLookaheadSwingsPast()
        {
            // WP7e QA: with the lookahead swinging (camera 4.81 px a frame, body 3.70) the hold kept the body's place for a
            // frame and then let go two pixels: the world scrolled 3, 6, 4, 6 (35 uneven pairs in 240 frames). The two
            // speeds are more than a pixel apart, so the nearest pixel cannot flick him: the scroll is floor or ceil of
            // 4.81, 4 or 5 every frame, and his place only goes back (-2, -1 or 0).
            int minScroll;
            int maxScroll;
            int uneven;
            int minPlace;
            int maxPlace;
            Drift(3.70, 4.81, 10.3, 150, out minScroll, out maxScroll, out uneven, out minPlace, out maxPlace);
            Assert.AreEqual(4, minScroll);
            Assert.AreEqual(5, maxScroll);
            Assert.AreEqual(0, uneven);
            Assert.AreEqual(-2, minPlace);
            Assert.AreEqual(0, maxPlace);
            // The swing at the new rate (5 % of the width a second: 5.30 px a frame), to the left, and at 6 px/cm
            // (body 11.11, camera 14.44).
            Drift(-3.70, -5.30, -7.6, 150, out minScroll, out maxScroll, out uneven, out minPlace, out maxPlace);
            Assert.AreEqual(-6, minScroll);
            Assert.AreEqual(-5, maxScroll);
            Assert.AreEqual(0, uneven);
            // Body -4 or -3, camera -6 or -5: his place moves +1 to +3, never back.
            Assert.AreEqual(1, minPlace);
            Assert.LessOrEqual(maxPlace, 3);
            Drift(11.11, 14.44, 0.2, 150, out minScroll, out maxScroll, out uneven, out minPlace, out maxPlace);
            Assert.AreEqual(14, minScroll);
            Assert.AreEqual(15, maxScroll);
            Assert.AreEqual(0, uneven);
            Assert.LessOrEqual(maxPlace, 0);
            // A panel shift coming back at 7 px a frame against the walk: camera -3.3, scroll -4 or -3.
            Drift(3.70, -3.30, 0.4, 150, out minScroll, out maxScroll, out uneven, out minPlace, out maxPlace);
            Assert.AreEqual(-4, minScroll);
            Assert.AreEqual(-3, maxScroll);
            Assert.AreEqual(0, uneven);
            Assert.GreaterOrEqual(minPlace, 6);
            // Speeds under a pixel apart (camera 4.0, body 3.70) can flick, so the hold stays: his place never steps
            // forward and back again.
            Drift(3.70, 4.00, 0.4, 150, out minScroll, out maxScroll, out uneven, out minPlace, out maxPlace);
            Assert.LessOrEqual(maxPlace, 0, "his place only drifts back");
        }

        // before/pixel_1080 frames.csv, walk_right_z2 at 2 px per cell: image i shows focus[i] and the miner of the frame before.
        private static readonly double[] WalkFocus =
        {
            5.26951658261396, 5.2858043953202953, 5.30237065962571, 5.3191806173395895, 5.3362038490211, 5.3534137323874305,
            5.3707869683271339, 5.3883031660693224, 5.4059444801761511, 5.423695292786328, 5.4415419355644437, 5.4594724463481157,
            5.477476356161727, 5.4955445028578733, 5.51366886795932, 5.5318424339087846, 5.5500590591274079, 5.5683133686692745,
            5.5866006585148273, 5.6049168118523527, 5.6232582257477715, 5.64162174700933, 5.6600046160477522, 5.6784044177338178,
            5.6968190384315518, 5.7152466283328218, 5.7336855685349182, 5.7521344422173906, 5.7705920094167942, 5.7890571849398764,
            5.8075290190751332, 5.8260066806500665, 5.8444894422446874, 5.8629766672404351, 5.8814677984753994, 5.8999623483570138,
            5.9184598901469432, 5.9369600503751849, 5.955462502190759, 5.9739669595320768, 5.9924731720663376, 6.0109809206986213,
            6.0294900136829, 6.048000283208169, 6.0665115824107145, 6.0850237827489986, 6.1035367717475673, 6.1220504509605691,
            6.1405647342308232, 6.1590795461558638, 6.1775948207351323, 6.196110500227368, 6.2146265340886258, 6.2331428780841955,
            6.2516594935010374, 6.2701763464585341, 6.2886934072949385, 6.30721065007175, 6.3257280520779489
        };

        private static readonly double[] WalkTarget =
        {
            5.4, 5.4, 5.4185185183805453, 5.43703703676109, 5.4555555551416353, 5.47407407352218,
            5.4925925919027252, 5.5111111102004848, 5.52962962858103, 5.5481481469615748, 5.56666666534212, 5.5851851837226647,
            5.6037037020204252, 5.62222222040097, 5.6407407387815152, 5.65925925716206, 5.6777777755426051, 5.69629629392315,
            5.71481481222091, 5.7333333306014547, 5.751851848982, 5.7703703673625446, 5.78888888574309, 5.80740740404085,
            5.8259259224213951, 5.84444444080194, 5.862962959182485, 5.88148147756303, 5.8999999959435749, 5.9185185142413337,
            5.9370370326218787, 5.9555555510024236, 5.9740740693829686, 5.9925925877635136, 6.0111111060612732, 6.0296296244418182,
            6.0481481428223631, 6.0666666612029081, 6.0851851795834531, 6.1037036978812136, 6.1222222162617586, 6.1407407346423035,
            6.1592592530228485, 6.1777777714033935, 6.1962962897839384, 6.2148148080816981, 6.233333326462243, 6.251851844842788,
            6.270370363223333, 6.2888888816038779, 6.3074073999016385, 6.3259259182821834, 6.3444444366627284, 6.3629629550432734,
            6.3814814734238183, 6.3999999918043633, 6.4185185101021229, 6.4370370284826679, 6.4555555468632129
        };

        // px1 motion_1920x1080 frames.csv, walk_campexit_z0p375 at 0.375 px per cell (pxreplay.js arrays): image i shows focus[i]
        // and the miner of the frame before.
        private static readonly double[] CampExitFocus =
        {
            2.0005066766910313, 2.000443429918288, 2.000388078030652, 2.000339635535772, 2.0002972399570393,
            2.0002601364779453, 2.000227664503224, 2.0001992458975293, 2.000174374692234, 2.0001526080770984,
            2.0001335585164184, 2.0001168868492876, 2.000102296251132, 2.000089526949006, 2.0000783515965606,
            2.0000685712263375, 2.0000600117073275, 2.000052520644718, 2.0000459646666364, 2.000040227049579,
            2.0000352056402506, 2.000030811036813, 2.000026964997163, 2.000023599045901, 2.000020653255184,
            2.0000180751777625, 2.0000158189132047, 2.0000138442906765, 2.0000121161537368, 2.000010603734406,
            2.00000928010537, 2.0000081217005614, 2.000007107895587, 2.0000062206405294, 2.000005444138581,
            2.000004764564798, 2.000004169819959, 2.000003649315148, 2.000003193783228, 2.000002795113849,
            2.0000024462090473, 2.000002140856876, 2.0000018736208047, 2.0000016397429268, 2.0000014350592497,
            2.0000012559255578, 2.000001099152531, 2.0000009619489623, 2.00000084187206, 2.00000073678396,
            2.0000006448136594, 2.0000005643237064, 2.0000004938810476, 2.000000432231513, 2.000000378277485,
            2.0000830147366653, 2.000403068745793, 2.001095456195821, 2.002277728605934, 2.004052214562391,
            2.0065078938442515, 2.009722037625068, 2.0137616439094184, 2.0186846938040666, 2.0245412509692864,
            2.0313744238213283, 2.03922120765759, 2.0481132216162843, 2.0580773536736965, 2.069136325121297,
            2.081309184581043, 2.094611740342202, 2.109056938779062, 2.124655195460953, 2.141414684977585,
            2.1593415945749515, 2.1784403461151256, 2.1987137903911917, 2.22016337709503, 2.242789303628886,
            2.2665906453263784, 2.2915654694184497, 2.317710934753838, 2.3450233791490867, 2.373498395719928,
            2.4031308997605056, 2.43391518725544, 2.4658449860654232, 2.498913500813291, 2.533113452033322,
            2.5684371105222397, 2.6048763273803037, 2.642422560276899, 2.6810668965391895, 2.720800073206995,
            2.761612494684828, 2.8034942481655034, 2.846435117128461, 2.8904245931242265, 2.9354518862029897,
            2.981505933869523, 3.0285754090343406, 3.076648726943965, 3.1257140512146018, 3.175759299238191,
            3.22677214672608, 3.2787400318100595, 3.331650158600472, 3.3854895003001766, 3.4402448018954424,
            3.4959025826479557, 3.552449138070924, 3.609870541794607, 3.668152647165071, 3.7272810886068686,
            3.787241282961251, 3.8480184304395, 3.9095975156020675, 3.9719633081793955
        };

        private static readonly double[] CampExitTarget =
        {
            6.800000000000001, 6.818518518380546, 6.837037036761091, 6.855555555141636, 6.874074073522181,
            6.8925925919027256, 6.911111110200485, 6.92962962858103, 6.948148146961575, 6.96666666534212,
            6.985185183722665, 7.003703702020425, 7.02222222040097, 7.040740738781515, 7.05925925716206,
            7.077777775542605, 7.0962962939231495, 7.11481481222091, 7.133333330601455, 7.151851848982,
            7.170370367362545, 7.18888888574309, 7.207407404040849, 7.225925922421394, 7.244444440801939,
            7.262962959182484, 7.2814814775630285, 7.2999999959435735, 7.318518514241334, 7.337037032621879,
            7.355555551002424, 7.374074069382969, 7.392592587763514, 7.4111111060612735, 7.4296296244418185,
            7.4481481428223635, 7.4666666612029085, 7.485185179583453, 7.503703697881213, 7.522222216261758,
            7.540740734642303, 7.559259253022848, 7.577777771403393, 7.596296289783938, 7.614814808081698,
            7.633333326462243, 7.651851844842788, 7.670370363223333, 7.688888881603878, 7.707407399901638,
            7.725925918282183, 7.744444436662728, 7.762962955043273, 7.781481473423818, 7.799999991804363,
            7.818518510102123, 7.837037028482668, 7.855555546863213, 7.874074065243758, 7.892592583624303,
            7.911111101922063, 7.929629620302608, 7.948148138683153, 7.966666657063698, 7.985185175444243,
            8.003703693742002, 8.022222212122546, 8.04074073050309, 8.059259248883635, 8.077777767264179,
            8.096296285644723, 8.114814803942487, 8.13333332232303, 8.151851840703575, 8.170370359084119,
            8.188888877464663, 8.207407395762427, 8.225925914142971, 8.244444432523515, 8.26296295090406,
            8.281481469284603, 8.299999987665148, 8.318518505962912, 8.337037024343456, 8.355555542724,
            8.374074061104544, 8.392592579485088, 8.411111097782852, 8.429629616163396, 8.44814813454394,
            8.466666652924484, 8.485185171305028, 8.50370368960279, 8.522222207983335, 8.540740726363879,
            8.559259244744423, 8.577777763124967, 8.596296281505511, 8.614814799803275, 8.63333331818382,
            8.651851836564363, 8.670370354944907, 8.688888873325451, 8.707407391623217, 8.725925910003761,
            8.744444428384305, 8.76296294676485, 8.781481465145394, 8.799999983525938, 8.8185185018237,
            8.837037020204244, 8.855555538584788, 8.874074056965332, 8.892592575345876, 8.91111109364364,
            8.929629612024184, 8.948148130404729, 8.966666648785273, 8.985185167165817
        };
    }
}
