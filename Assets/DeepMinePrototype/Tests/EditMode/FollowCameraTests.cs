using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// The follow camera rule (storyboard section 10 revision 3, ledger D11 P2/P3/P7, D13 R3-M1) stepped without a scene.
    /// Every expectation is worked out by hand in the comment above it. Unless said otherwise the view is 1920 x 1080 at
    /// 2 px per cm: 9.6 x 5.4 m, 200 px per metre, lookahead 4 % = 0.384 m, dead zone 1 % = 0.096 m, damping 8 a second,
    /// walking speed 10/9 m/s (4 km/h), so the walking lag is v / k = 0.138889 m.
    /// </summary>
    public class FollowCameraTests
    {
        private const double Walk = 10.0 / 9.0;
        private const double Look = 0.384;
        private const double Dead = 0.096;
        private const double Lag = Walk / 8.0;
        private const double Ppm = 200.0;

        /// <summary>What the frame-rate test measured (for the report).</summary>
        public static double WorstRateDifferencePx;

        private sealed class Rig
        {
            public readonly FollowCamera Cam = new FollowCamera();
            public FollowCameraInput In;
            public double MaxSpeed;
            public int Turns;
            private int lastSign;

            public Rig(double pxPerCm)
            {
                In.ViewWidth = 1920.0 / (pxPerCm * 100.0);
                In.ViewHeight = 1080.0 / (pxPerCm * 100.0);
                In.HalfBody = 0.6;
                In.HalfWidth = 0.2;
                In.Facing = 1;
                In.Damping = 8.0;
                Cam.Snap(in In);
            }

            /// <summary>One frame: my miner moves by (dx, dy) and the camera steps. Counts the camera's own turns and top speed sideways.</summary>
            public void Frame(double dx, double dy, double hz)
            {
                double before = Cam.OutX;
                In.X += dx;
                In.FootY += dy;
                Cam.Step(in In, (float)(1.0 / hz));
                double v = (Cam.OutX - before) * hz;
                MaxSpeed = Math.Max(MaxSpeed, Math.Abs(v));
                int sign = v > 1e-9 ? 1 : (v < -1e-9 ? -1 : 0);
                if (sign != 0)
                {
                    if (lastSign != 0 && sign != lastSign)
                    {
                        Turns++;
                    }
                    lastSign = sign;
                }
            }

            public void Go(double seconds, double vx, double hz)
            {
                int n = (int)Math.Round(seconds * hz);
                for (int f = 0; f < n; f++)
                {
                    Frame(vx / hz, 0.0, hz);
                }
            }
        }

        [Test]
        public void OneAxisIsExactForASteadyTarget()
        {
            // Camera at 0, target leaves 0 at 1 m/s, dead zone 0.1, k = 8, for 0.5 s. The target is inside the zone for
            // 0.1 s, then the excess grows from 0 for 0.4 s: u = (1/8)(1 - e^-3.2) = 0.125 x 0.959237796 = 0.119904725.
            // Camera = 0.5 - 0.1 - 0.119904725 = 0.280095275.
            Assert.AreEqual(0.280095275, FollowCamera.Track(0.0, 0.0, 0.5, 0.1, 8.0, 0.5), 1e-8);
            // The same half second in 2, 7 and 30 pieces ends at the same place: the pieces are exact, not an approximation.
            int[] pieces = { 2, 7, 30 };
            for (int p = 0; p < pieces.Length; p++)
            {
                double c = 0.0;
                for (int s = 0; s < pieces[p]; s++)
                {
                    c = FollowCamera.Track(c, 0.5 * s / pieces[p], 0.5 * (s + 1) / pieces[p], 0.1, 8.0, 0.5 / pieces[p]);
                }
                Assert.AreEqual(0.280095275, c, 1e-8, pieces[p] + " pieces");
            }
            // A target that turns back: 0.3 s out at 1 m/s (camera at 0.3 - 0.1 - 0.125(1 - e^-1.6) = 0.100237065), then
            // back at 1 m/s. The excess 0.099762935 falls as u' = -1 - 8u and is gone after ln((u + 1/8) / (1/8)) / 8 =
            // ln(1.79810348) / 8 = 0.073341 s, the camera having gone on to 0.3 - 0.073341 - 0.1 = 0.126659; then it rests
            // while the target crosses the zone: after 0.2 s back the target is at 0.1, inside it.
            double out1 = FollowCamera.Track(0.0, 0.0, 0.3, 0.1, 8.0, 0.3);
            Assert.AreEqual(0.100237065, out1, 1e-8);
            double back = FollowCamera.Track(out1, 0.3, 0.1, 0.1, 8.0, 0.2);
            Assert.AreEqual(0.126659, back, 1e-5);
            // 0.2 s more: the target is at -0.1, past the far edge (0.126659 - 0.1 = 0.026659) by 0.126659, 0.126659 s ago:
            // u = -(1/8)(1 - e^(-8 x 0.126659)) = -0.079620, camera = -0.1 + 0.1 + 0.079620 = 0.079620.
            Assert.AreEqual(0.079620, FollowCamera.Track(back, 0.1, -0.1, 0.1, 8.0, 0.2), 1e-5);
        }

        [Test]
        public void StepResponseSettlesWithoutOvershoot()
        {
            // The target stands 1 m from the camera: the excess outside the dead zone is 0.904 m and falls as e^(-8t).
            // After 0.5 s it is 0.904 x e^-4 = 0.904 x 0.018315639 = 0.016557338, so the camera is at 1 - 0.096 - 0.016557338.
            // It is within 1 px (0.005 m) of its resting place after ln(0.904 / 0.005) / 8 = ln(180.8) / 8 = 0.6497 s
            // = 39 frames at 60 Hz (38 frames = 0.6333 s is too early), and it never goes past 1 - 0.096 (overshoot 0).
            double c = 0.0;
            double rest = 1.0 - Dead;
            int settled = -1;
            for (int f = 1; f <= 120; f++)
            {
                double next = FollowCamera.Track(c, 1.0, 1.0, Dead, 8.0, 1.0 / 60.0);
                Assert.GreaterOrEqual(next, c, "never backwards");
                Assert.LessOrEqual(next, rest, "never past the edge of the dead zone");
                c = next;
                if (f == 30)
                {
                    Assert.AreEqual(rest - 0.016557338, c, 1e-8);
                }
                if (settled < 0 && rest - c <= 0.005)
                {
                    settled = f;
                }
            }
            Assert.AreEqual(39, settled);
        }

        [Test]
        public void WalkingShowsMoreOfTheWayAhead()
        {
            // Steady walk to the right: the camera centre is the miner + lookahead - dead zone - lag =
            // + 0.384 - 0.096 - 0.138889 = + 0.149111 m (29.8 px). View ahead = 4.8 + 0.149111 = 4.949 m; the storyboard
            // table says 4.95 m for this zoom, the old camera gave 4.8 - 0.138889 = 4.661 m.
            int[] rates = { 30, 60, 144 };
            for (int r = 0; r < rates.Length; r++)
            {
                Rig rig = new Rig(2.0);
                rig.Go(6.0, Walk, rates[r]);
                Assert.AreEqual(Look - Dead - Lag, rig.Cam.OutX - rig.In.X, 1e-6, rates[r] + " Hz");
                // And it moves at the miner's speed, to the left the same.
                Assert.AreEqual(Walk, rig.MaxSpeed, 1e-6);
                Assert.AreEqual(0, rig.Cam.ClampFrames);
            }
            // Stopping: the lag (0.138889 m) is closed as e^(-8t) and nothing more: the camera ends dead zone short of the
            // lookahead point, never beyond it, and is within half a pixel (0.0025 m) after ln(0.138889 / 0.0025) / 8 = 0.502 s.
            Rig stop = new Rig(2.0);
            stop.Go(6.0, Walk, 60);
            double rest = stop.In.X + Look - Dead;
            for (int f = 1; f <= 60; f++)
            {
                double was = stop.Cam.OutX;
                stop.Frame(0.0, 0.0, 60);
                Assert.GreaterOrEqual(stop.Cam.OutX, was);
                Assert.LessOrEqual(stop.Cam.OutX, rest + 1e-12, "no overshoot");
                if (f == 31)
                {
                    Assert.LessOrEqual(rest - stop.Cam.OutX, 0.0025, "half a pixel after 31 frames (0.517 s)");
                }
            }
            Assert.AreEqual(0, stop.Turns, "the camera never turned");
        }

        [Test]
        public void DeadZoneHoldsTheViewStill()
        {
            // At rest on the lookahead point. 0.09 m to the left (less than the 0.096 m zone, and far less than the metre
            // that would turn the lookahead): the view does not move by a bit.
            Rig rig = new Rig(2.0);
            double rest = rig.Cam.OutX;
            Assert.AreEqual(rig.In.X + Look, rest, 1e-12);
            rig.Go(0.09, -1.0, 60);
            Assert.AreEqual(rest, rig.Cam.OutX, "inside the dead zone: not one bit");
            // 0.2 m in all: the target is 0.104 m past the edge. Standing there the camera closes that and stops at the
            // edge: 0.104 m to the left of where it was, the target still 0.096 m further.
            rig.Go(0.11, -1.0, 60);
            Assert.Less(rig.Cam.OutX, rest);
            rig.Go(3.0, 0.0, 60);
            Assert.AreEqual(rest - 0.104, rig.Cam.OutX, 1e-6);
            // Back to the right by 0.19 m: still inside the zone (2 x 0.096 = 0.192 wide), nothing moves.
            double edge = rig.Cam.OutX;
            rig.Go(0.19, 1.0, 60);
            Assert.AreEqual(edge, rig.Cam.OutX);
            Assert.AreEqual(1.0, rig.Cam.Lambda, "0.2 m of walking never turns the lookahead");
        }

        [Test]
        public void LookaheadTurnsAfterOneMetreAndNotBefore()
        {
            // The swing at 2 px/cm for a miner walking 1 m/s: 0.3 x 1 = 0.3 m/s is less than 5 % of 9.6 m = 0.48 m/s, and
            // the speed limit leaves 0.17 x 9.6 - 1 = 0.632 m/s, so the lookahead moves 0.48 m per metre walked.
            Rig rig = new Rig(2.0);
            rig.In.WalkSpeed = 1.0;
            rig.Go(6.0, Walk, 60);
            // 0.99 m to the left: still looking right.
            rig.Go(0.99, -1.0, 100);
            Assert.AreEqual(1, rig.Cam.Commit);
            Assert.AreEqual(1.0, rig.Cam.Lambda);
            // At the metre the side is taken and the swing has not begun.
            rig.Go(0.01, -1.0, 100);
            Assert.AreEqual(1.0, rig.Cam.Lambda, 1e-9);
            // Half a metre on: 0.24 m of the 0.384 m lookahead: 1 - 0.24 / 0.384 = 0.375.
            rig.Go(0.5, -1.0, 100);
            Assert.AreEqual(-1, rig.Cam.Commit);
            Assert.AreEqual(0.375, rig.Cam.Lambda, 1e-9);
            // A tap back to the right (0.15 s of walking, 0.1667 m) changes nothing: the side stays taken, the swing waits.
            rig.Go(0.15, Walk, 60);
            Assert.AreEqual(-1, rig.Cam.Commit);
            Assert.AreEqual(0.375, rig.Cam.Lambda, 1e-9);
            // The same at 30 Hz, where the metre is passed in the middle of a frame (1.5 m in 45 frames of 1/30 m): only
            // the part walked after the metre swings.
            Rig slow = new Rig(2.0);
            slow.In.WalkSpeed = 1.0;
            slow.Go(6.0, Walk, 60);
            slow.Go(1.5, -1.0, 30);
            Assert.AreEqual(0.375, slow.Cam.Lambda, 1e-9);
            // A frame he walks only half of (0.5 m/s over the frame, his walking speed still 1 m/s) swings by the way
            // walked, not by the clock: 60 such frames = 0.5 m = the same 0.24 m.
            Rig half = new Rig(2.0);
            half.In.WalkSpeed = 1.0;
            half.Go(6.0, Walk, 60);
            half.Go(1.0, -1.0, 100);
            half.Go(1.0, -0.5, 60);
            Assert.AreEqual(0.375, half.Cam.Lambda, 1e-9);
            // At 6 px/cm (3.2 m wide, lookahead 0.128 m) 5 % of the width is 0.16 m/s, less than 0.3 x walking: the swing
            // is 0.3 m per metre as before. 0.2 m past the metre: 1 - 0.06 / 0.128 = 0.53125.
            Rig close = new Rig(6.0);
            close.In.WalkSpeed = 1.0;
            close.Go(6.0, Walk, 60);
            close.Go(1.2, -1.0, 100);
            Assert.AreEqual(0.53125, close.Cam.Lambda, 1e-9);
            // At 1 px/cm (19.2 m wide, lookahead 0.768 m) it is 0.96 m per metre: half a metre past the metre,
            // 1 - 0.48 / 0.768 = 0.375, the same share of the swing in the same time as at 2 px/cm.
            Rig far = new Rig(1.0);
            far.In.WalkSpeed = 1.0;
            far.Go(6.0, Walk, 60);
            far.Go(1.5, -1.0, 100);
            Assert.AreEqual(0.375, far.Cam.Lambda, 1e-9);
        }

        [Test]
        public void RapidTapsNeverMoveTheLookaheadAndTheCameraTurnsNoMoreThanTheMiner()
        {
            // Ten reversals 0.3 s apart (0.333 m each way, under the metre): the lookahead keeps its value to the bit and
            // the camera turns at most once for each turn of the miner. Then 0.15 s taps (0.167 m) from a stand, left and
            // back: the target goes from the right edge of the 0.192 m dead zone into it and back to the edge, so the
            // camera does not move at all.
            Rig rig = new Rig(2.0);
            rig.In.WalkSpeed = Walk;
            rig.Go(3.0, Walk, 60);
            int turnsBefore = rig.Turns;
            for (int r = 0; r < 10; r++)
            {
                rig.Go(0.3, r % 2 == 0 ? -Walk : Walk, 60);
                Assert.AreEqual(1.0, rig.Cam.Lambda, "reversal " + r);
                Assert.AreEqual(1, rig.Cam.Commit);
            }
            Assert.LessOrEqual(rig.Turns - turnsBefore, 10);
            Rig tap = new Rig(2.0);
            tap.In.WalkSpeed = Walk;
            tap.Go(3.0, Walk, 60);
            tap.Go(2.0, 0.0, 60);
            double rest = tap.Cam.OutX;
            for (int r = 0; r < 10; r++)
            {
                tap.Go(0.15, r % 2 == 0 ? -Walk : Walk, 60);
                Assert.AreEqual(rest, tap.Cam.OutX, 1e-9, "tap " + r);
                Assert.AreEqual(1.0, tap.Cam.Lambda);
            }
        }

        [Test]
        public void FullJumpTakesTheSideAtOnceAndDoesNotSwingInTheAir()
        {
            // Walking right, then a full jump to the left (3 m/s for 2/3 s). The side is taken in the first frame of the
            // flight, the lookahead itself does not move until the landing.
            Rig rig = new Rig(2.0);
            rig.Go(6.0, Walk, 60);
            rig.In.Airborne = true;
            rig.In.FullJump = true;
            rig.In.HasLanding = true;
            rig.In.LandingY = 0.0;
            rig.Frame(-3.0 / 60.0, 0.0, 60);
            Assert.AreEqual(-1, rig.Cam.Commit);
            for (int f = 1; f < 40; f++)
            {
                rig.Frame(-3.0 / 60.0, 0.0, 60);
                Assert.AreEqual(1.0, rig.Cam.Lambda, "frame " + f);
            }
            // Landed: the frame that ends the flight still belongs to it; walking 0.384 m at 0.96 m/s then swings
            // 0.48 / 0.96 = 0.5 m per metre: 0.192 m, half the lookahead: 1 - 0.5 = 0.5.
            rig.In.Airborne = false;
            rig.In.FullJump = false;
            rig.In.WalkSpeed = 0.96;
            rig.Frame(-3.0 / 60.0, 0.0, 60);
            Assert.AreEqual(1.0, rig.Cam.Lambda);
            rig.Go(0.4, -0.96, 100);
            Assert.AreEqual(0.5, rig.Cam.Lambda, 1e-9);
            // A jump the way he was already looking changes nothing at all.
            Rig same = new Rig(2.0);
            same.Go(6.0, Walk, 60);
            same.In.Airborne = true;
            same.In.FullJump = true;
            same.In.HasLanding = true;
            same.Go(2.0 / 3.0, 3.0, 60);
            Assert.AreEqual(1, same.Cam.Commit);
            Assert.AreEqual(1.0, same.Cam.Lambda);
            // A hop no faster than walking is ground to this rule (R2-L9): it counts toward the metre and swings.
            Rig hop = new Rig(2.0);
            hop.Go(6.0, Walk, 60);
            hop.In.WalkSpeed = 1.0;
            hop.In.Airborne = true;
            hop.In.HasLanding = true;
            hop.Go(1.5, -1.0, 100);
            Assert.AreEqual(0.375, hop.Cam.Lambda, 1e-9);
        }

        [Test]
        public void TurningRoundCostsViewForAWhileAndTheCameraTurnsOnce()
        {
            // Walk right, then left. First metre (0.9 s): the lookahead still points right, the camera comes to rest, the
            // miner crosses the dead zone and the camera follows him left: centre = miner + 0.384 + 0.096 + lag, so the
            // view ahead (to the left) is 4.8 - 0.384 - 0.096 - 0.138889 = 4.181 m. Storyboard: 4.18 m (old camera 4.66).
            // Then the lookahead swings 2 x 0.384 m at 0.48 m/s (5 % of the width; 0.3 x walking would be 0.333) = 1.6 s,
            // the target and so the camera moving at up to 1.1111 + 0.48 = 1.5911 m/s, under the limit of 17 % = 1.632.
            // After that the mirror of the right-hand walk: centre = miner - 0.149111.
            // Against the old camera (miner 0.138889 m ahead of the centre once it has turned): the view ahead is narrower
            // until lookahead x share + dead zone + (1.5911 - 1.1111) / 8 = 0, share = -(0.096 + 0.06) / 0.384 = -0.40625,
            // that is 1.40625 x 0.384 = 0.54 m of swing = 1.125 s after the metre: 0.9 + 1.125 = 2.025 s (it was
            // 0.9 + (0.384 + 0.096 + 0.041667) / 0.33333 = 2.465 s at 0.3 m per metre).
            Rig rig = new Rig(2.0);
            rig.In.WalkSpeed = Walk;
            rig.Go(6.0, Walk, 60);
            rig.MaxSpeed = 0;
            double oldX = rig.In.X - Lag;
            double oldY = 0.6;
            double least = double.MaxValue;
            int narrower = 0;
            int n = (int)Math.Round(6.0 * 60);
            for (int f = 0; f < n; f++)
            {
                rig.Frame(-Walk / 60.0, 0.0, 60);
                FollowCamera.LegacyStep(ref oldX, ref oldY, rig.In.X, 0.6, 1f / 60f);
                least = Math.Min(least, 4.8 + (rig.In.X - rig.Cam.OutX));
                if (rig.In.X - rig.Cam.OutX < rig.In.X - oldX - 0.005)
                {
                    narrower++;
                }
            }
            Assert.AreEqual(4.181, least, 0.004, "least view ahead after the turn");
            Assert.AreEqual(2.025, narrower / 60.0, 0.05, "seconds with less view ahead than the old camera (1 px and more)");
            Assert.AreEqual(-(Look - Dead - Lag), rig.Cam.OutX - rig.In.X, 1e-6, "settled looking left");
            Assert.AreEqual(-1.0, rig.Cam.Lambda);
            Assert.LessOrEqual(rig.MaxSpeed, Walk + 0.48 + 1e-6, "the picture never flows faster than walking + 5 % of the width a second");
            Assert.Greater(rig.MaxSpeed, Walk + 0.479);
            Assert.LessOrEqual(rig.MaxSpeed, 0.17 * 9.6);
            Assert.AreEqual(1, rig.Turns, "one turn of the camera for one turn of the miner");
            Assert.AreEqual(0, rig.Cam.ClampFrames);
            // At 6 px/cm nothing changed: 0.3 m per metre, the camera at 1.3 x walking.
            Rig close = new Rig(6.0);
            close.In.WalkSpeed = Walk;
            close.Go(6.0, Walk, 60);
            close.MaxSpeed = 0;
            close.Go(4.0, -Walk, 60);
            Assert.LessOrEqual(close.MaxSpeed, 1.3 * Walk + 1e-6);
            Assert.Greater(close.MaxSpeed, 1.29 * Walk);
        }

        /// <summary>
        /// A fixed route as a function of time, every change on a multiple of 1/6 s (a frame boundary at 30, 60 and 144 Hz):
        /// walk right 3 s, left 4 s, a full jump left (3 m/s, 2/3 s, 1 m high), walk left 1 s, stand 0.5 s, step off an
        /// edge and fall 1 s (4.9 m), stand 1.5 s. Flags describe the frame that ends at t.
        /// </summary>
        private static void Route(double t, ref FollowCameraInput i)
        {
            const double G = 9.8;
            const double Air = 2.0 / 3.0;
            double x;
            double y = 0.0;
            i.Airborne = false;
            i.FullJump = false;
            i.DownSpeed = 0.0;
            i.HasLanding = false;
            if (t <= 3.0)
            {
                x = Walk * t;
            }
            else if (t <= 7.0)
            {
                x = Walk * 3.0 - Walk * (t - 3.0);
            }
            else if (t <= 7.0 + Air)
            {
                double s = t - 7.0;
                x = -Walk - 3.0 * s;
                // Up at 6 m/s under 18 m/s^2 for 1/3 s (1 m high), down the same: lands where it left.
                y = 6.0 * s - 9.0 * s * s;
                i.Airborne = true;
                i.FullJump = true;
                i.DownSpeed = s > 1.0 / 3.0 ? 18.0 * (s - 1.0 / 3.0) : 0.0;
                i.HasLanding = true;
                i.LandingY = 0.0;
            }
            else if (t <= 8.0 + Air)
            {
                x = -Walk - 2.0 - Walk * (t - 7.0 - Air);
            }
            else
            {
                x = -Walk - 2.0 - Walk;
                double s = t - (8.5 + Air);
                if (s > 0 && s <= 1.0)
                {
                    y = -0.5 * G * s * s;
                    i.Airborne = true;
                    i.DownSpeed = G * s;
                    // The floor 4.9 m down is found once it is within the look window (20 % of 5.4 m = 1.08 m).
                    i.HasLanding = y - 1.08 <= -4.9;
                    i.LandingY = -4.9;
                }
                else if (s > 1.0)
                {
                    y = -4.9;
                }
            }
            i.X = x;
            i.FootY = y;
        }

        [Test]
        public void ThePathIsTheSameAtEveryFrameRate()
        {
            // The same route at 30, 60 and 144 Hz, compared every 1/6 s (frames 5, 10 and 24 apart): the camera centre must
            // agree within half a screen pixel = 0.0025 m at this zoom, on both axes.
            int[] rates = { 30, 60, 144 };
            const int Samples = 72;
            double[,] xs = new double[rates.Length, Samples + 1];
            double[,] ys = new double[rates.Length, Samples + 1];
            for (int r = 0; r < rates.Length; r++)
            {
                Rig rig = new Rig(2.0);
                int per = rates[r] / 6;
                for (int f = 1; f <= Samples * per; f++)
                {
                    Route((double)f / rates[r], ref rig.In);
                    rig.Cam.Step(in rig.In, 1f / rates[r]);
                    if (f % per == 0)
                    {
                        xs[r, f / per] = rig.Cam.OutX;
                        ys[r, f / per] = rig.Cam.OutY;
                    }
                }
                Assert.AreEqual(0, rig.Cam.ClampFrames, rates[r] + " Hz: no limit was reached");
            }
            double worst = 0.0;
            for (int s = 1; s <= Samples; s++)
            {
                for (int r = 1; r < rates.Length; r++)
                {
                    worst = Math.Max(worst, Math.Abs(xs[r, s] - xs[0, s]) * Ppm);
                    worst = Math.Max(worst, Math.Abs(ys[r, s] - ys[0, s]) * Ppm);
                }
            }
            WorstRateDifferencePx = worst;
            Assert.LessOrEqual(worst, 0.5, "worst difference between 30, 60 and 144 Hz, px");
        }

        [Test]
        public void AJumpOrALedgeDoesNotMoveTheViewUpOrDown()
        {
            // A jump that lands where it left (1 m high, well inside 25 % of 5.4 m = 1.35 m): the view does not move.
            Rig rig = new Rig(2.0);
            double restY = rig.Cam.OutY;
            Assert.AreEqual(0.6, restY, 1e-12, "the body centre, 0.6 m above the feet");
            rig.In.Airborne = true;
            rig.In.HasLanding = true;
            rig.In.LandingY = 0.0;
            for (int f = 1; f <= 40; f++)
            {
                double s = f / 60.0;
                double y = 6.0 * s - 9.0 * s * s;
                rig.In.DownSpeed = s > 1.0 / 3.0 ? 18.0 * (s - 1.0 / 3.0) : 0.0;
                rig.Frame(0.0, y - rig.In.FootY, 60);
                Assert.AreEqual(restY, rig.Cam.OutY, "frame " + f);
            }
            rig.In.Airborne = false;
            rig.In.DownSpeed = 0.0;
            rig.Go(0.5, 0.0, 60);
            Assert.AreEqual(restY, rig.Cam.OutY);
            // A 0.1 m ledge walked up and a 0.25 m one after it (0.35 m in all): the first is ignored, the second takes
            // the ground 0.05 m past the 0.3 m band, so the view rises 0.05 m and no more.
            rig.Frame(0.1, 0.1, 60);
            rig.Go(1.0, 0.0, 60);
            Assert.AreEqual(restY, rig.Cam.OutY);
            rig.Frame(0.1, 0.25, 60);
            rig.Go(2.0, 0.0, 60);
            Assert.AreEqual(restY + 0.05, rig.Cam.OutY, 1e-6);
            // A jump onto ground 0.5 m higher: the view rests on the new ground (its body centre), reached from below
            // without passing it.
            Rig up = new Rig(2.0);
            up.In.Airborne = true;
            up.In.HasLanding = true;
            up.Frame(0.5, 0.5, 60);
            up.In.Airborne = false;
            double top = 0.0;
            for (int f = 0; f < 120; f++)
            {
                double was = up.Cam.OutY;
                up.Frame(0.0, 0.0, 60);
                Assert.GreaterOrEqual(up.Cam.OutY, was);
                top = Math.Max(top, up.Cam.OutY);
            }
            Assert.AreEqual(1.1, up.Cam.OutY, 1e-6);
            Assert.LessOrEqual(top, 1.1 + 1e-12, "no overshoot");
        }

        [Test]
        public void LandingOnOtherGroundStartsTheViewGently()
        {
            // A jump onto ground 0.5 m higher at 2 px/cm (view 5.4 m high). The aim is let go of the old ground along a
            // smooth step of T = sqrt(6 x 0.5 / (5 x 5.4)) = 1/3 s, whose acceleration peaks at 6 x 0.5 / T^2 = 27 m/s^2.
            // The camera follows the aim through its own damping (k = 8 a second), which only smooths that further: its
            // acceleration is the aim's a0 (1 - 2t/T) passed through the damping,
            //   a(t) = a0 [(1 - 2t/T) + 2/(kT)] - a0 (1 + 2/(kT)) e^(-kt),
            // which rises to 9.84 m/s^2 at t = 0.106 s (e^(-kt) = (2/T) / (k + 2/T) = 6/14) and is greatest in size where
            // the step ends: a(T) = 27 x (-1 + 0.75) - 27 x 1.75 x e^(-8/3) = -6.75 - 3.28 = -10.03 m/s^2. So no frame
            // changes the view's speed by more than 10.03 / 3600 = 0.002787 m = 0.56 px a frame, the first frame included
            // (QA measured 0 -> 13 px a frame in one frame with the aim stepped at once: 0.5 x (1 - e^(-8/60)) = 0.0624 m
            // = 12.5 px).
            // At 6 px/cm (1.8 m high) a 0.4 m ledge: T = sqrt(2.4 / 9) = 0.5164 s, a0 = 6 x 0.4 / T^2 = 9 m/s^2,
            // a(T) = 9 x (-1 + 0.48412) - 9 x 1.48412 x e^(-4.131) = -4.643 - 0.215 = -4.857 m/s^2 = 0.001349 m = 0.81 px
            // a frame (QA: 34 px). Sampled once a frame the sharp end of the curve reads a little under its peak.
            double[] zooms = { 2.0, 6.0 };
            double[] ledge = { 0.5, 0.4 };
            double[] bound = { 0.002787, 0.001349 };
            for (int z = 0; z < zooms.Length; z++)
            {
                Rig up = new Rig(zooms[z]);
                up.In.Airborne = true;
                up.In.HasLanding = true;
                up.In.LandingY = ledge[z];
                up.Frame(0.5, ledge[z], 60);
                Assert.AreEqual(0.6, up.Cam.OutY, "held through the jump");
                up.In.Airborne = false;
                double lastStep = 0.0;
                double worst = 0.0;
                for (int f = 0; f < 120; f++)
                {
                    double was = up.Cam.OutY;
                    up.Frame(0.0, 0.0, 60);
                    double step = up.Cam.OutY - was;
                    Assert.GreaterOrEqual(step, 0.0, "only up");
                    worst = Math.Max(worst, Math.Abs(step - lastStep));
                    lastStep = step;
                }
                Assert.LessOrEqual(worst, bound[z], "zoom " + zooms[z] + ": greatest change of speed in one frame, m");
                Assert.Greater(worst, bound[z] * 0.9, "zoom " + zooms[z] + ": and the curve is the one worked out");
                Assert.AreEqual(0.6 + ledge[z], up.Cam.OutY, 1e-6, "zoom " + zooms[z]);
            }
            // The jump itself still does not move the view: a second jump from the new ground, landing back on it.
            Rig again = new Rig(2.0);
            again.In.Airborne = true;
            again.In.HasLanding = true;
            again.Frame(0.5, 0.5, 60);
            again.In.Airborne = false;
            again.Go(3.0, 0.0, 60);
            double rest = again.Cam.OutY;
            again.In.Airborne = true;
            for (int f = 1; f <= 40; f++)
            {
                double s = f / 60.0;
                again.In.DownSpeed = s > 1.0 / 3.0 ? 18.0 * (s - 1.0 / 3.0) : 0.0;
                again.In.LandingY = 0.5;
                again.Frame(0.0, 0.5 + 6.0 * s - 9.0 * s * s - again.In.FootY, 60);
                Assert.AreEqual(rest, again.Cam.OutY, 1e-6, "frame " + f);
            }
        }

        [Test]
        public void AJumpOverAPitIsNotAFall()
        {
            // The jump of the test above (1 m high, 2/3 s) over a pit with no floor in reach from 0.25 s to 0.6 s: he
            // comes down to where he left, never 0.3 m under it, so the view does not lead and does not move (QA: it
            // dipped up to 13 px and came back).
            Rig rig = new Rig(2.0);
            double restY = rig.Cam.OutY;
            rig.In.Airborne = true;
            for (int f = 1; f <= 40; f++)
            {
                double s = f / 60.0;
                rig.In.DownSpeed = s > 1.0 / 3.0 ? 18.0 * (s - 1.0 / 3.0) : 0.0;
                rig.In.HasLanding = !(s > 0.25 && s < 0.6);
                rig.In.LandingY = 0.0;
                rig.Frame(3.0 / 60.0, 6.0 * s - 9.0 * s * s - rig.In.FootY, 60);
                Assert.IsFalse(rig.Cam.FallLead, "frame " + f);
                Assert.AreEqual(restY, rig.Cam.OutY, "frame " + f);
            }
            // The same jump into the pit: y = 6 s - 9 s^2 passes -0.3 m at s = (6 + sqrt(46.8)) / 18 = 0.71339 s, falling
            // at 18 x (0.71339 - 1/3) = 6.841 m/s. Until then nothing moves; from there it is a fall whose lead starts
            // from nothing (speed above 6.841 only) and whose aim is carried over from the ground, so the first frame of
            // it moves the view by less than the 0.0107 m a walked-off edge is allowed (test above), and it only goes down.
            Rig pit = new Rig(2.0);
            pit.In.Airborne = true;
            pit.In.HasLanding = false;
            bool led = false;
            for (int f = 1; f <= 70; f++)
            {
                double s = f / 60.0;
                double y = 6.0 * s - 9.0 * s * s;
                pit.In.DownSpeed = s > 1.0 / 3.0 ? 18.0 * (s - 1.0 / 3.0) : 0.0;
                double was = pit.Cam.OutY;
                pit.Frame(3.0 / 60.0, y - pit.In.FootY, 60);
                if (s < 0.7133)
                {
                    Assert.IsFalse(pit.Cam.FallLead, "frame " + f);
                    Assert.AreEqual(restY, pit.Cam.OutY, "frame " + f);
                }
                else
                {
                    Assert.IsTrue(pit.Cam.FallLead, "frame " + f);
                    Assert.LessOrEqual(pit.Cam.OutY, was);
                    if (!led)
                    {
                        Assert.LessOrEqual(was - pit.Cam.OutY, 0.0107, "the first frame of the fall");
                        led = true;
                    }
                }
            }
            Assert.IsTrue(led);
            Assert.Less(pit.Cam.OutY, restY - 1.0, "and it does follow him down");
        }

        [Test]
        public void ALiftCarriesTheViewWithoutTheGroundBand()
        {
            // Riding up at 2 m/s for 3 s: the view follows the deck itself, behind only by its damping, 2 / 8 = 0.25 m,
            // as the old camera was (with the 0.3 m band it was 0.55 m behind and showed 64 px less of the way up).
            Rig rig = new Rig(2.0);
            rig.In.Riding = true;
            for (int f = 0; f < 180; f++)
            {
                rig.Frame(0.0, 2.0 / 60.0, 60);
            }
            Assert.AreEqual(rig.In.FootY + 0.6 - 0.25, rig.Cam.OutY, 1e-6);
            // Boarding from 0.2 m above the ground the view rests on (inside the band, so the view is 0.2 m low): the lift
            // does not step the view. The 0.2 m is let go over max(0.3 s, sqrt(6 x 0.2 / 27) = 0.21 s) = 0.3 s, at most
            // 6 x 0.2 / 0.09 = 13.33 m/s^2 = 0.0037 m of speed change a frame.
            Rig board = new Rig(2.0);
            board.Frame(0.1, 0.2, 60);
            board.Go(1.0, 0.0, 60);
            Assert.AreEqual(0.6, board.Cam.OutY, "inside the band");
            board.In.Riding = true;
            double last = 0.0;
            for (int f = 0; f < 90; f++)
            {
                double was = board.Cam.OutY;
                board.Frame(0.0, 0.0, 60);
                double step = board.Cam.OutY - was;
                Assert.LessOrEqual(Math.Abs(step - last), 0.0037 + 1e-9, "frame " + f);
                last = step;
            }
            Assert.AreEqual(0.8, board.Cam.OutY, 1e-5);
        }

        [Test]
        public void AFallStartsWithoutAJumpOfTheViewAtAnyZoom()
        {
            // Stepping off an edge into a 4.9 m drop (1 s at 9.8 m/s^2), at 2 px/cm and at 6 px/cm, where the old proposal
            // snapped 90 px (QA R3-M1). First frame at 60 Hz: the feet drop 0.00136 m and the view leads by speed x 0.35 s
            // = 0.1633 x 0.35 = 0.0572 m, so the target is 0.0585 m lower; at 12 a second the camera closes at most
            // (1 - e^-0.2) = 18.1 % of that: 0.0106 m. Its speed can change by at most damping x target speed x frame:
            // the target falls at (0.35 x 9.8 + 9.8 t) m/s, so in the first 0.3 s the change per frame stays under
            // 12 x (3.43 + 2.94) / 60 = 1.27 m/s. At 6 px/cm the lead is at most 20 % of 1.8 m = 0.36 m.
            double[] zooms = { 2.0, 6.0 };
            for (int z = 0; z < zooms.Length; z++)
            {
                Rig rig = new Rig(zooms[z]);
                double viewH = rig.In.ViewHeight;
                double window = FollowCamera.FallWindow(viewH, 14.0);
                rig.Go(1.0, 0.0, 60);
                rig.In.Airborne = true;
                double lastV = 0.0;
                double lowest = double.MaxValue;
                for (int f = 1; f <= 60; f++)
                {
                    double s = f / 60.0;
                    double y = -4.9 * s * s;
                    rig.In.DownSpeed = 9.8 * s;
                    rig.In.HasLanding = y - window <= -4.9;
                    rig.In.LandingY = -4.9;
                    double was = rig.Cam.OutY;
                    rig.Frame(0.0, y - rig.In.FootY, 60);
                    double v = (rig.Cam.OutY - was) * 60.0;
                    if (f == 1)
                    {
                        Assert.LessOrEqual(Math.Abs(rig.Cam.OutY - was), 0.0107, "zoom " + zooms[z] + ": first frame");
                    }
                    if (f <= 18)
                    {
                        Assert.LessOrEqual(Math.Abs(v - lastV), 1.27, "zoom " + zooms[z] + ": speed change in frame " + f);
                    }
                    Assert.LessOrEqual(v, 1e-9, "the view only goes down");
                    Assert.LessOrEqual(Math.Abs(rig.In.FootY + 0.6 - rig.Cam.OutY), 0.25 * viewH + 1e-9, "body within 25 % of the height");
                    lastV = v;
                    lowest = Math.Min(lowest, rig.Cam.OutY);
                }
                Assert.IsTrue(rig.Cam.FallLead);
                rig.In.Airborne = false;
                rig.In.DownSpeed = 0.0;
                for (int f = 0; f < 90; f++)
                {
                    rig.Frame(0.0, 0.0, 60);
                    lowest = Math.Min(lowest, rig.Cam.OutY);
                }
                // The landing: body centre at -4.9 + 0.6 = -4.3, and the view was never lower than that (no bounce back up).
                Assert.AreEqual(-4.3, rig.Cam.OutY, 1e-4, "zoom " + zooms[z]);
                Assert.GreaterOrEqual(lowest, -4.3 - 1e-9, "zoom " + zooms[z] + ": no overshoot below the landing");
            }
        }

        [Test]
        public void TheLimitKeepsTheMinerInThePictureAndNeverSnaps()
        {
            // 6 px/cm: the view is 3.2 m wide, the limit 30 % = 0.96 m. Something carries the miner at 20 m/s for half a
            // second: the lag would be 20 / 8 = 2.5 m, the limit holds him at 0.96 m.
            Rig rig = new Rig(6.0);
            double worst = 0.0;
            for (int f = 0; f < 30; f++)
            {
                rig.Frame(20.0 / 60.0, 0.0, 60);
                worst = Math.Max(worst, Math.Abs(rig.In.X - rig.Cam.OutX));
            }
            Assert.AreEqual(0.96, worst, 1e-9);
            Assert.Greater(rig.Cam.ClampFrames, 0);
            // A view that is already further away than the limit (a cut, a change of rule) is not thrown onto it: it
            // comes in at the speed limit, max(17 % of 3.2 m, 1.3 x 0) = 0.544 m/s = 0.009067 m a frame.
            Rig far = new Rig(6.0);
            far.Go(1.0, 0.0, 60);
            far.Cam.CX = far.In.X - 2.0;
            double was = far.Cam.CX;
            far.Frame(0.0, 0.0, 60);
            Assert.AreEqual(0.544 / 60.0, far.Cam.OutX - was, 1e-6);
            // Up and down: 25 % of 1.8 m = 0.45 m. A lift that carries him up at 5 m/s lags 0.3 m (ground band) + 5 / 8.
            Rig lift = new Rig(6.0);
            for (int f = 0; f < 60; f++)
            {
                lift.Frame(0.0, 5.0 / 60.0, 60);
                Assert.LessOrEqual(Math.Abs(lift.In.FootY + 0.6 - lift.Cam.OutY), 0.45 + 1e-9);
            }
        }

        [Test]
        public void AZoomWhileTheViewCatchesUpDoesNotPushHimToTheEdge()
        {
            // Walking, the view is 0.138889 m behind its target. He is then put 2 m further on within one frame (120 m/s):
            // the lag of a ramp after one frame is 0.138889 x e^(-8/60) + 120/8 x (1 - e^(-8/60)) = 0.121552 + 1.872404
            // = 1.993956 m, so centre = miner + 0.384 - 0.096 - 1.993956: he is 1.705956 m = 341.19 px right of the centre.
            // A zoom step in to 6 px/cm on the next frame: only the walking lag (0.138889 m) is a distance that stays in
            // metres. Kept whole, the 1.99 m would put him 0.128 - 0.032 - 1.994 = 1.898 m = 1139 px from the centre of a
            // picture 960 px to each side (held at the 30 % limit, 576 px). Scaled, he stays where he was and comes in.
            Rig rig = new Rig(2.0);
            rig.In.WalkSpeed = Walk;
            rig.Go(6.0, Walk, 60);
            rig.Frame(2.0, 0.0, 60);
            double before = (rig.In.X - rig.Cam.OutX) * 200.0;
            Assert.AreEqual(341.19, before, 0.01);
            rig.In.ViewWidth = 3.2;
            rig.In.ViewHeight = 1.8;
            double last = before;
            for (int f = 0; f < 120; f++)
            {
                rig.Frame(Walk / 60.0, 0.0, 60);
                double now = (rig.In.X - rig.Cam.OutX) * 600.0;
                Assert.LessOrEqual(now, last + 1e-6, "frame " + f + ": toward the centre only");
                last = now;
            }
            // Two seconds on (e^-16 of the gap is left) he walks where a walk at 6 px/cm keeps him: 0.128 - 0.032 - 0.138889
            // = -0.042889 m, 25.73 px right of the centre.
            Assert.AreEqual(25.73, last, 0.01);
        }

        [Test]
        public void AZoomStepLeavesTheMinerWhereHeIsOnScreen()
        {
            // Standing after a walk: the miner is 0.288 m (57.6 px) left of the centre, on the edge of the dead zone. One
            // zoom step in (2 -> 3 px/cm, 9.6 -> 6.4 m): every distance scales by 2/3, 0.192 m x 300 = 57.6 px again, and
            // he is still exactly on the edge of the new zone, so nothing settles afterwards (QA R3-L1 measured up to
            // 46.6 px of sliding without this).
            Rig rig = new Rig(2.0);
            rig.Go(6.0, Walk, 60);
            rig.Go(2.0, 0.0, 60);
            double px = (rig.In.X - rig.Cam.OutX) * 200.0;
            Assert.AreEqual(-57.6, px, 1e-3);
            rig.In.ViewWidth = 6.4;
            rig.In.ViewHeight = 3.6;
            for (int f = 0; f < 60; f++)
            {
                rig.Frame(0.0, 0.0, 60);
                Assert.AreEqual(px, (rig.In.X - rig.Cam.OutX) * 300.0, 1e-3, "frame " + f + " after the zoom");
                Assert.AreEqual(0.0, (rig.In.FootY + 0.6 - rig.Cam.OutY) * 300.0, 1e-9);
            }
            // And out again, two steps (3 -> 1.5 px/cm).
            rig.In.ViewWidth = 12.8;
            rig.In.ViewHeight = 7.2;
            rig.Frame(0.0, 0.0, 60);
            Assert.AreEqual(px, (rig.In.X - rig.Cam.OutX) * 150.0, 1e-3);
            // Walking: 29.82 px left of the centre at 2 px/cm. The lag 0.138889 m does not scale with the view: it stays
            // the camera's distance from its target, so the tracking goes on at walking speed, and the 0.138889 x (1 - 2/3)
            // = 0.046296 m = 13.89 px by which his place on screen has to change is let go along a smooth step of 0.4 s.
            // On the frame of the zoom that is smooth(1/24) = 3/576 - 2/13824 = 0.005064 of it: 0.07 px (it was 1.85 px,
            // the scaled lag made the camera catch up at once). He then settles on the new place: centre = miner + 0.256
            // - 0.064 - 0.138889 = miner + 0.053111 m, the miner 15.93 px left of the centre, without passing it.
            Rig walk = new Rig(2.0);
            walk.Go(6.0, Walk, 60);
            double before = (walk.In.X - walk.Cam.OutX) * 200.0;
            Assert.AreEqual(-29.82, before, 0.01);
            walk.In.ViewWidth = 6.4;
            walk.In.ViewHeight = 3.6;
            walk.Frame(Walk / 60.0, 0.0, 60);
            Assert.AreEqual(before + 0.0703, (walk.In.X - walk.Cam.OutX) * 300.0, 0.002, "the zoom frame");
            double lastPx = (walk.In.X - walk.Cam.OutX) * 300.0;
            double fastest = 0.0;
            for (int f = 0; f < 60; f++)
            {
                walk.Frame(Walk / 60.0, 0.0, 60);
                double now = (walk.In.X - walk.Cam.OutX) * 300.0;
                Assert.GreaterOrEqual(now, lastPx - 1e-9, "toward the new place only");
                fastest = Math.Max(fastest, now - lastPx);
                lastPx = now;
            }
            // The smooth step is fastest half-way: 1.5 x 13.89 px / 0.4 s = 52.1 px/s = 0.868 px a frame.
            Assert.AreEqual(0.868, fastest, 0.01);
            Assert.AreEqual(-15.93, lastPx, 0.01);
            // 6 -> 2 px/cm in one step (3.2 -> 9.6 m), the worst the QA found (7.4 px in the zoom frame): the lag keeps
            // its 0.138889 m, his place has 0.138889 x (1 - 3) = -0.27778 m = 55.56 px to give, 0.28 px of it in this frame.
            // Before: centre = miner + 0.128 - 0.032 - 0.138889, the miner 0.042889 m = 25.73 px right of the centre.
            Rig wide = new Rig(6.0);
            wide.Go(6.0, Walk, 60);
            double beforeWide = (wide.In.X - wide.Cam.OutX) * 600.0;
            Assert.AreEqual(25.73, beforeWide, 0.01);
            wide.In.ViewWidth = 9.6;
            wide.In.ViewHeight = 5.4;
            wide.Frame(Walk / 60.0, 0.0, 60);
            Assert.AreEqual(beforeWide - 0.2814, (wide.In.X - wide.Cam.OutX) * 200.0, 0.005, "the zoom frame");
            wide.Go(3.0, Walk, 60);
            Assert.AreEqual(-29.82, (wide.In.X - wide.Cam.OutX) * 200.0, 0.01);
        }

        [Test]
        public void TheCampPictureHoldsAndBlendsOut()
        {
            // 1.5 px/cm: 12.8 x 7.2 m. Camp picture from -2 to 9 (11 m, fits). Inside it the view rests on its centre,
            // x = 3.5, with the ground line 34 % up: y = (0.5 - 0.34) x 7.2 = 1.152; walking about in it moves nothing.
            Rig rig = new Rig(1.5);
            rig.In.CampMinX = -2.0;
            rig.In.CampMaxX = 9.0;
            rig.In.X = 5.4;
            rig.Cam.Snap(in rig.In);
            Assert.AreEqual(3.5, rig.Cam.OutX, 1e-12);
            Assert.AreEqual((0.5 - FollowCamera.GroundLineFraction) * 7.2, rig.Cam.OutY, 1e-12);
            rig.Go(2.0, Walk, 60);
            rig.Go(3.0, -Walk, 60);
            Assert.AreEqual(3.5, rig.Cam.OutX, 1e-12);
            Assert.AreEqual(0, rig.Turns);
            // Out to the right: the blend ends 3 m past the edge (x = 12). 6 m past it the view is the walking view:
            // centre = miner + 0.512 - 0.128 - 0.138889 = miner + 0.245111, body centre at 0.6.
            rig.MaxSpeed = 0;
            while (rig.In.X < 15.0)
            {
                double was = rig.Cam.OutX;
                rig.Frame(Walk / 60.0, 0.0, 60);
                Assert.GreaterOrEqual(rig.Cam.OutX, was - 1e-12, "the view only moves the way he walks");
            }
            Assert.AreEqual(0.512 - 0.128 - Lag, rig.Cam.OutX - rig.In.X, 1e-4);
            Assert.AreEqual(0.6, rig.Cam.OutY, 1e-4);
            Assert.AreEqual(0, rig.Turns);
            Assert.AreEqual(0, rig.Cam.ClampFrames, "the limit was never needed");
            // The blend moves the target from 3.5 to the miner over 3 m of walking (2.7 s): the steepest part of the
            // smoothstep is 1.5 x (12 + 0.512 - 3.5) / 2.7 = 5.0 m/s plus the walk; the camera stays under that.
            Assert.Less(rig.MaxSpeed, 6.2);
        }

        /// <summary>The camera before this change, copied from CameraController as it was (FollowTarget and the follow block of Tick).</summary>
        private static void OldTarget(double px, double footY, double halfBody, double frameMinX, double frameMaxX, double viewWidth, double viewHeight, out double tx, out double ty)
        {
            tx = px;
            ty = footY + halfBody;
            double frameWidth = frameMaxX - frameMinX;
            if (frameWidth <= 0 || viewWidth < frameWidth)
            { return; }
            double outside = 0;
            if (px < frameMinX)
            {
                outside = (frameMinX - px) / 3.0;
            }
            else if (px > frameMaxX)
            {
                outside = (px - frameMaxX) / 3.0;
            }
            double depth = -0.3 - footY;
            if (depth > 0)
            {
                outside = Math.Max(outside, depth / 3.0);
            }
            double up = footY - 1.0;
            if (up > 0)
            {
                outside = Math.Max(outside, up / 3.0);
            }
            double t = outside >= 1 ? 1 : outside * outside * (3 - 2 * outside);
            double cx = (frameMinX + frameMaxX) * 0.5;
            double cy = (0.5 - 0.34f) * viewHeight;
            tx = cx + (tx - cx) * t;
            ty = cy + (ty - cy) * t;
        }

        [Test]
        public void ReducedMotionIsTheOldCameraBitForBit()
        {
            // The old follow block, run beside the model on the same route with uneven frame times, in and out of the camp
            // picture, through a jump, a fall and a 40 m teleport (the old cut beyond 30 m). Every frame the same bits.
            Rig rig = new Rig(1.5);
            rig.In.ReduceMotion = true;
            rig.In.CampMinX = -2.0;
            rig.In.CampMaxX = 9.0;
            rig.In.X = 5.4;
            double focusX = 1.25;
            double focusY = -0.75;
            rig.Cam.Reacquire(focusX, focusY, in rig.In);
            Assert.AreEqual(focusX, rig.Cam.OutX);
            Assert.AreEqual(focusY, rig.Cam.OutY);
            float[] dts = { 1f / 60f, 1f / 144f, 1f / 30f, 0.0123f, 1f / 60f, 0.05f };
            for (int f = 0; f < 900; f++)
            {
                float dt = dts[f % dts.Length];
                if (f < 400)
                {
                    rig.In.X += Walk * dt;
                }
                else if (f < 500)
                {
                    rig.In.Airborne = true;
                    rig.In.FullJump = f < 450;
                    rig.In.DownSpeed = f - 400;
                    rig.In.X -= 3.0 * dt;
                    rig.In.FootY -= 4.0 * dt;
                }
                else if (f == 500)
                {
                    rig.In.Airborne = false;
                    rig.In.X += 40.0;
                }
                else
                {
                    rig.In.X -= Walk * dt;
                    rig.In.Peek = 0.0;
                }
                if (f == 700)
                {
                    rig.In.ViewWidth = 9.6;
                    rig.In.ViewHeight = 5.4;
                }
                double tx;
                double ty;
                OldTarget(rig.In.X, rig.In.FootY, rig.In.HalfBody, rig.In.CampMinX, rig.In.CampMaxX, rig.In.ViewWidth, rig.In.ViewHeight, out tx, out ty);
                double k = 1.0 - Math.Exp(-dt * 8.0);
                focusX += (tx - focusX) * k;
                focusY += (ty - focusY) * k;
                if (Math.Abs(tx - focusX) > 30 || Math.Abs(ty - focusY) > 30)
                {
                    focusX = tx;
                    focusY = ty;
                }
                rig.Cam.Step(in rig.In, dt);
                Assert.AreEqual(BitConverter.DoubleToInt64Bits(focusX), BitConverter.DoubleToInt64Bits(rig.Cam.OutX), "x, frame " + f);
                Assert.AreEqual(BitConverter.DoubleToInt64Bits(focusY), BitConverter.DoubleToInt64Bits(rig.Cam.OutY), "y, frame " + f);
                // The functions the controller still offers give the old bits too.
                double mx;
                double my;
                CameraController.FollowTarget(rig.In.X, rig.In.FootY, rig.In.HalfBody, rig.In.CampMinX, rig.In.CampMaxX, rig.In.ViewWidth, rig.In.ViewHeight, out mx, out my);
                Assert.AreEqual(BitConverter.DoubleToInt64Bits(tx), BitConverter.DoubleToInt64Bits(mx));
                Assert.AreEqual(BitConverter.DoubleToInt64Bits(ty), BitConverter.DoubleToInt64Bits(my));
            }
            // And the same weight the new rule blends with: 0 inside the picture, 1 from 3 m outside, the old smoothstep between.
            Assert.AreEqual(0.0, FollowCamera.MinerWeight(5.4, 0.0, -2.0, 9.0, 12.8));
            Assert.AreEqual(1.0, FollowCamera.MinerWeight(12.0, 0.0, -2.0, 9.0, 12.8));
            Assert.AreEqual(0.5, FollowCamera.MinerWeight(10.5, 0.0, -2.0, 9.0, 12.8), 1e-12);
            Assert.AreEqual(1.0, FollowCamera.MinerWeight(5.4, 0.0, -2.0, 9.0, 9.6), "the picture does not fit a 9.6 m view");
        }

        [Test]
        public void PeekGoesAThirdOfTheViewAndComesBack()
        {
            // W held while following: 35 % of the view height (0.35 x 5.4 = 1.89 m) in 0.25 s = 15 frames at 60 Hz, eased
            // at both ends (t^2 (3 - 2t)): a fifth of the time gives 0.04 x 2.6 = 0.104 of the way, half the time half
            // the way; let go, back in the same time. The tracked centre itself does not move.
            Rig rig = new Rig(2.0);
            rig.In.Peek = 1.0;
            for (int f = 1; f <= 15; f++)
            {
                double was = rig.Cam.OutY;
                rig.Frame(0.0, 0.0, 60);
                Assert.Greater(rig.Cam.OutY, was);
                if (f == 3)
                {
                    Assert.AreEqual(0.6 + 1.89 * 0.104, rig.Cam.OutY, 1e-6);
                }
            }
            Assert.AreEqual(0.6 + 1.89, rig.Cam.OutY, 1e-6);
            // The fastest frame is in the middle: 1.5 x 1.89 / 0.25 = 11.34 m/s; the first frame moves 1.89 x smooth(1/15)
            // = 1.89 x 0.012741 = 0.02408 m (a steady ramp would have started at 0.126 m a frame).
            Rig first = new Rig(2.0);
            first.In.Peek = 1.0;
            first.Frame(0.0, 0.0, 60);
            Assert.AreEqual(0.6 + 0.02408, first.Cam.OutY, 1e-5);
            rig.Go(0.5, 0.0, 60);
            Assert.AreEqual(0.6 + 1.89, rig.Cam.OutY, 1e-6);
            Assert.AreEqual(0.6, rig.Cam.CY, 1e-12);
            rig.In.Peek = 0.0;
            rig.Go(0.25, 0.0, 60);
            Assert.AreEqual(0.6, rig.Cam.OutY, 1e-6);
            // S looks down the same way. At 6 px/cm (1.8 m high) the peek is 0.63 m; the body may be up to 40 % = 0.72 m
            // from the centre while peeking, so it is not cut short.
            Rig near = new Rig(6.0);
            near.In.Peek = -1.0;
            near.Go(0.5, 0.0, 60);
            Assert.AreEqual(0.6 - 0.63, near.Cam.OutY, 1e-6);
            // Reduced motion: at once, and back at once.
            Rig cut = new Rig(2.0);
            cut.In.ReduceMotion = true;
            cut.In.Peek = 1.0;
            cut.Frame(0.0, 0.0, 60);
            Assert.AreEqual(0.6 + 1.89, cut.Cam.OutY, 1e-9);
            cut.In.Peek = 0.0;
            cut.Frame(0.0, 0.0, 60);
            Assert.AreEqual(0.6, cut.Cam.OutY, 1e-9);
        }

        [Test]
        public void AnOpenPanelOverTheMinerMovesHimIntoWhatIsLeft()
        {
            // At rest the miner is 0.384 m left of the centre: 4.416 m from the left edge of a 9.6 m view. A panel over
            // the left 30 % (2.88 m) does not cover him: nothing moves.
            Rig rig = new Rig(2.0);
            double rest = rig.Cam.OutX;
            rig.In.CoveredLeft = 2.88;
            rig.Go(1.0, 0.0, 60);
            Assert.AreEqual(rest, rig.Cam.OutX);
            Assert.IsFalse(rig.Cam.ShiftEngaged);
            rig.In.CoveredLeft = 0.0;
            rig.Frame(0.0, 0.0, 60);
            // A sheet over the right 60 % (5.76 m) leaves 3.84 m: he is under it. The view moves right by half the covered
            // width, 2.88 m = 30 % of the view, in max(0.5 s, 0.30 / 0.6 per second) = 0.5 s, eased at both ends: half-way
            // after 0.25 s, there after 0.5 s, never beyond.
            rig.In.CoveredRight = 5.76;
            for (int f = 1; f <= 60; f++)
            {
                double was = rig.Cam.OutX;
                rig.Frame(0.0, 0.0, 60);
                Assert.GreaterOrEqual(rig.Cam.OutX, was);
                Assert.LessOrEqual(rig.Cam.OutX, rest + 2.88 + 1e-9);
                if (f == 15)
                {
                    Assert.AreEqual(rest + 1.44, rig.Cam.OutX, 1e-6);
                }
            }
            Assert.AreEqual(rest + 2.88, rig.Cam.OutX, 1e-9);
            // Now he is 4.416 - 2.88 = 1.536 m from the left edge: the tracked centre is in the middle of the 3.84 m left.
            Assert.AreEqual(1.536, rig.In.X - (rig.Cam.OutX - 4.8), 1e-9);
            // Closing it: the shift is let go along the same smooth step, in a time that keeps its peak at the speed limit
            // of the tracking, 17 % of the width a second: T = 1.5 x 0.30 / 0.17 = 2.647 s, peak 1.5 x 2.88 / T = 1.632 m/s.
            // The frame it closes moves smooth(1/60 / T) = 0.0001184 of 2.88 m = 0.00034 m (0.07 px); no frame changes the
            // speed by more than 6 x 2.88 / T^2 / 3600 = 0.000685 m (0.14 px; the hand-over to the tracking it replaces
            // went from rest to 1.632 m/s in one frame, 5.44 px). It ends where it began, to the bit.
            rig.In.CoveredRight = 0.0;
            rig.MaxSpeed = 0;
            rig.Frame(0.0, 0.0, 60);
            Assert.AreEqual(rest + 2.88 - 0.000341, rig.Cam.OutX, 1e-6, "the frame it closes");
            double lastStep = rig.Cam.OutX - (rest + 2.88);
            double worstChange = Math.Abs(lastStep);
            for (int f = 0; f < 240; f++)
            {
                double was = rig.Cam.OutX;
                rig.Frame(0.0, 0.0, 60);
                double step = rig.Cam.OutX - was;
                Assert.LessOrEqual(step, 0.0, "only back");
                worstChange = Math.Max(worstChange, Math.Abs(step - lastStep));
                lastStep = step;
            }
            Assert.LessOrEqual(worstChange, 0.000685 + 1e-6, "change of speed in one frame, m");
            Assert.AreEqual(rest, rig.Cam.OutX, "back where it was");
            Assert.LessOrEqual(rig.MaxSpeed, 1.632 + 1e-6);
            Assert.Greater(rig.MaxSpeed, 1.62);
            // Closed half-way through opening (0.25 s: the shift is at 15 % and moving at its fastest, 0.9 of the width a
            // second = 8.64 m/s = 0.144 m a frame): the path bends instead of breaking. The way back is a cubic from that
            // speed to rest at 0 in max(0.5, 1.5 x 0.15 / 0.17) = 1.3235 s; it starts with (6 x 0.15 + 4 x 0.9 x 1.3235)
            // / 1.3235^2 = 3.234 widths/s^2 = 0.00862 m of speed change a frame (the hand-over dropped 8.64 -> 1.632 m/s
            // in one frame, 0.117 m).
            Rig half = new Rig(2.0);
            half.In.CoveredRight = 5.76;
            double stepBefore = 0.0;
            for (int f = 1; f <= 15; f++)
            {
                double was = half.Cam.OutX;
                half.Frame(0.0, 0.0, 60);
                stepBefore = half.Cam.OutX - was;
            }
            Assert.AreEqual(0.144, stepBefore, 0.001);
            half.In.CoveredRight = 0.0;
            double at = half.Cam.OutX;
            half.Frame(0.0, 0.0, 60);
            Assert.LessOrEqual(Math.Abs(half.Cam.OutX - at - stepBefore), 0.00862 + 1e-4, "the frame it closes keeps the speed");
            half.Go(2.0, 0.0, 60);
            Assert.AreEqual(rest, half.Cam.OutX, 1e-12);
            // A panel that does not cover him but leaves him less than 10 % of the width (0.96 m) to it also moves the
            // view: his right edge is 0.384 - 0.2 = 0.184 m left of the centre; a panel over the right 45 % (4.32 m) ends
            // 0.48 m right of the centre, 0.664 m from him. The view moves by 4.32 / 2 = 2.16 m in 0.5 s (QA: with the
            // panel 9 to 24 px from him nothing moved and 44 to 49 px of view ahead were left). A panel over the right
            // 40 % ends 0.96 m right of the centre, 1.144 m from him: nothing moves.
            Rig near = new Rig(2.0);
            near.In.CoveredRight = 3.84;
            near.Go(1.0, 0.0, 60);
            Assert.IsFalse(near.Cam.ShiftEngaged);
            Assert.AreEqual(rest, near.Cam.OutX);
            near.In.CoveredRight = 4.32;
            near.Go(0.5, 0.0, 60);
            Assert.IsTrue(near.Cam.ShiftEngaged);
            Assert.AreEqual(rest + 2.16, near.Cam.OutX, 1e-9);
            // The tracked centre is in the middle of the 5.28 m left; he is the lookahead (0.384 m) left of it: 2.256 m
            // from the left edge, 2.64 + 0.384 - 0.2 = 2.824 m of clear view to the panel.
            Assert.AreEqual(2.256, near.In.X - (near.Cam.OutX - 4.8), 1e-9);
            // Reduced motion: a cut.
            Rig cut = new Rig(2.0);
            cut.In.ReduceMotion = true;
            cut.In.X = 3.0;
            cut.Cam.Reacquire(0.0, 0.6, in cut.In);
            cut.In.CoveredRight = 5.76;
            double centre = cut.Cam.CX;
            cut.Frame(0.0, 0.0, 60);
            Assert.AreEqual(cut.Cam.CX + 2.88, cut.Cam.OutX, 1e-9);
            Assert.Greater(cut.Cam.CX, centre, "the old camera goes on closing on the miner underneath");
        }

        [Test]
        public void ComingBackToTheMinerIsAGlide()
        {
            // The view is 10 m right of where it will rest: 0.25 + 0.05 x 10 = 0.75 s, eased at both ends: half-way at
            // 0.375 s, fastest there at 1.5 x 10 / 0.75 = 20 m/s (the old camera started at 8 x 10 = 80 m/s).
            Rig rig = new Rig(2.0);
            double rest = rig.Cam.OutX;
            rig.Cam.Reacquire(rest + 10.0, 0.6, in rig.In);
            Assert.AreEqual(rest + 10.0, rig.Cam.OutX);
            rig.MaxSpeed = 0;
            for (int f = 1; f <= 90; f++)
            {
                rig.Frame(0.0, 0.0, 120);
                if (f == 45)
                {
                    Assert.AreEqual(rest + 5.0, rig.Cam.OutX, 1e-5);
                }
            }
            Assert.AreEqual(rest, rig.Cam.OutX, 1e-9);
            Assert.IsFalse(rig.Cam.Gliding);
            Assert.AreEqual(20.0, rig.MaxSpeed, 0.01);
            Assert.AreEqual(0, rig.Turns);
            // 3 m: 0.4 s. 0.5 m: 0.3 s at least. 20 m: 0.8 s at most. Beyond 30 m: a cut, as before.
            rig.Cam.Reacquire(rest, 3.6, in rig.In);
            rig.Go(0.4, 0.0, 120);
            Assert.IsFalse(rig.Cam.Gliding);
            rig.Cam.Reacquire(rest + 0.5, 0.6, in rig.In);
            rig.Go(0.28, 0.0, 120);
            Assert.IsTrue(rig.Cam.Gliding);
            rig.Go(0.03, 0.0, 120);
            Assert.IsFalse(rig.Cam.Gliding);
            rig.Cam.Reacquire(rest + 20.0, 0.6, in rig.In);
            rig.Go(0.8, 0.0, 120);
            Assert.IsFalse(rig.Cam.Gliding);
            rig.Cam.Reacquire(rest + 31.0, 0.6, in rig.In);
            Assert.AreEqual(rest, rig.Cam.OutX);
            // He walks on while the view comes back: it ends on the walking view, not where he was.
            Rig walk = new Rig(2.0);
            walk.Go(6.0, Walk, 60);
            walk.Cam.Reacquire(walk.Cam.OutX - 6.0, 2.0, in walk.In);
            walk.Go(3.0, Walk, 60);
            Assert.AreEqual(Look - Dead - Lag, walk.Cam.OutX - walk.In.X, 1e-6);
            Assert.AreEqual(0.6, walk.Cam.OutY, 1e-9);
        }
    }
}
