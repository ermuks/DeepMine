using System;

namespace DeepMine
{
    /// <summary>What the follow camera is told about my miner and the view each frame. Metres and seconds; nothing here is written back.</summary>
    public struct FollowCameraInput
    {
        /// <summary>Foot centre.</summary>
        public double X;
        public double FootY;
        /// <summary>Half the body height: the view is anchored on the body centre (ledger D13, R3-M1).</summary>
        public double HalfBody;
        public double HalfWidth;
        /// <summary>Falling or in a jump.</summary>
        public bool Airborne;
        /// <summary>In a jump that is faster sideways than walking (the only "airborne" the lookahead rule knows, R2-L9).</summary>
        public bool FullJump;
        /// <summary>Downward speed while airborne (0 while rising or when it is not known).</summary>
        public double DownSpeed;
        /// <summary>The first floor under the feet within FallWindow, if there is one.</summary>
        public bool HasLanding;
        public double LandingY;
        public int Facing;
        public double ViewWidth;
        public double ViewHeight;
        public double CampMinX;
        public double CampMaxX;
        /// <summary>W/S while following: -1 down, +1 up, 0 none.</summary>
        public double Peek;
        /// <summary>Width of the view covered by an open panel at its left and right edge.</summary>
        public double CoveredLeft;
        public double CoveredRight;
        /// <summary>Follow strength per second (setting: 4, 8, 12).</summary>
        public double Damping;
        /// <summary>The camera as it was before the lookahead rule, bit for bit; peek and panel shift become cuts.</summary>
        public bool ReduceMotion;
        /// <summary>Carried by a lift: the ground itself moves, so the view follows it without the 0.3 m band.</summary>
        public bool Riding;
        /// <summary>His walking speed now (m/s), for the swing of the lookahead; 0 = not known.</summary>
        public double WalkSpeed;
    }

    /// <summary>
    /// The follow camera rule (storyboard section 10, revision 3; ledger D11 P2/P3/P7, D13 R3-M1), as a model with no
    /// scene: Step takes where my miner is and gives the camera centre. CameraController feeds it and copies OutX/OutY
    /// into its logical camera; pixel snapping stays in RenderView. A class with value fields only: Step allocates nothing.
    /// Sideways: lookahead 4 % of the view width on the side walked to (taken after 1 m one way, at once on a full jump,
    /// swung while walking at 0.3 x his speed or 5 % of the width a second, whichever is more, and not in a full jump),
    /// dead zone 1 %, exponential damping, speed never above max(17 % of the width a second, 1.3 x the miner's recent
    /// speed), miner kept within 30 % of the width.
    /// Up and down: the body centre of the ground stood on (changes under 0.3 m ignored, held through a jump, eased in
    /// after a landing on other ground); in a fall that ends more than 0.3 m lower the view leads by up to 20 % of its
    /// height (a jump only once it is 0.3 m under where it left); body kept within 25 % of the height.
    /// Every limit only stops an offset from growing, so nothing here can move the view by a jump.
    /// </summary>
    public sealed class FollowCamera
    {
        public const double LookShare = 0.04;
        public const double DeadShare = 0.01;
        public const double ClampShareX = 0.30;
        public const double ClampShareY = 0.25;
        public const double PeekClampShareY = 0.40;
        public const double CommitMeters = 1.0;
        public const double SwingPerMeter = 0.3;
        /// <summary>The swing is never slower on screen than this share of the view width a second (while he walks), so a turn costs the view ahead about as long at every zoom.</summary>
        public const double SwingShare = 0.05;
        /// <summary>With no walking speed given, the swing is reckoned on the speed of the piece, but no less than this (m/s): creeping does not swing by the clock.</summary>
        public const double SwingMinSpeed = 0.5;
        public const double CapShare = 0.17;
        public const double CapOfMiner = 1.3;
        public const double RefDecay = 4.0;
        public const double GroundBand = 0.3;
        public const double FallLookShare = 0.20;
        public const double FallLookSeconds = 0.35;
        public const double FallDamping = 12.0;
        public const double PeekShare = 0.35;
        public const double PeekSeconds = 0.25;
        public const double ShiftSharePerSecond = 0.6;
        public const double ShiftMinSeconds = 0.5;
        /// <summary>A panel this close to my miner (share of the view width) counts as over him: he keeps that much view ahead.</summary>
        public const double ShiftClearShare = 0.10;
        /// <summary>Landing on other ground: the view starts toward it no harder than this (view heights a second squared), in 0.3 to 0.8 s.</summary>
        public const double LandAccelShare = 5.0;
        public const double LandMinSeconds = 0.3;
        public const double LandMaxSeconds = 0.8;
        /// <summary>After a zoom step while moving, the lag (metres, so a new size on screen) is taken up over this long.</summary>
        public const double ZoomEaseSeconds = 0.4;
        public const double SnapMeters = 30.0;
        /// <summary>A float, as the old camera had it: the camp target must keep its bits.</summary>
        public const float GroundLineFraction = 0.34f;
        public const double CampBlendMeters = 3.0;
        /// <summary>Longest stretch integrated in one piece: a frame is cut into pieces no longer than this, so the path does not depend on the frame rate.</summary>
        public const double SubStep = 1.0 / 240.0;
        public const int MaxSubSteps = 32;

        /// <summary>Camera centre to show (metres).</summary>
        public double OutX;
        public double OutY;
        /// <summary>The tracked centre before peek, panel shift and the return glide.</summary>
        public double CX;
        public double CY;
        /// <summary>Lookahead as a share of its full size, -1 (left) to +1 (right).</summary>
        public double Lambda = 1.0;
        public int Commit = 1;
        public int RunDir;
        public double RunDist;
        public double RefSpeed;
        /// <summary>Foot height of the ground the view rests on.</summary>
        public double PlatformY;
        public bool FallLead;
        /// <summary>Peek offset as a share of the view height.</summary>
        public double PeekNow;
        /// <summary>Panel shift as a share of the view width (the view centre is that much left of the tracked centre).</summary>
        public double ShiftNow;
        public bool ShiftEngaged;
        public bool Gliding;
        /// <summary>Frames in which a limit held the view (diagnostics).</summary>
        public int ClampFrames;
        public bool Primed;

        private double prevX;
        private double prevFootY;
        private double prevDown;
        private double prevTargetFoot;
        private bool wasAir;
        private bool wasFull;
        private double lastWidth;
        private double peekTime;
        private double shiftFrom;
        private double shiftTo;
        private double shiftTime;
        private double shiftDuration;
        private double shiftVelFrom;
        private bool wasRiding;
        private double landFrom;
        private double landTime;
        private double landDuration;
        private double takeOffY;
        private bool rose;
        private bool leadOn;
        private double leadBase;
        private double zoomFrom;
        private double zoomTime;
        private double glideFromX;
        private double glideFromY;
        private double glideTime;
        private double glideDuration;

        /// <summary>How deep under the feet a landing has to be looked for: the furthest the view ever leads a fall.</summary>
        public static double FallWindow(double viewHeight, double maxFallSpeed)
        {
            return Math.Min(FallLookShare * viewHeight, maxFallSpeed * FallLookSeconds);
        }

        /// <summary>
        /// Where the camera looked before this rule for a miner whose feet are at (px, footY): the camp picture while they
        /// are in it and it fits the view, the miner otherwise, blended in between. The arithmetic is the old
        /// CameraController.FollowTarget, unchanged (the reduced-motion path must give the same bits).
        /// </summary>
        public static void CampTarget(double px, double footY, double halfBody, double frameMinX, double frameMaxX, double viewWidth, double viewHeight, out double tx, out double ty)
        {
            tx = px;
            ty = footY + halfBody;
            double frameWidth = frameMaxX - frameMinX;
            if (frameWidth <= 0 || viewWidth < frameWidth)
            { return; }
            double outside = 0;
            if (px < frameMinX)
            {
                outside = (frameMinX - px) / CampBlendMeters;
            }
            else if (px > frameMaxX)
            {
                outside = (px - frameMaxX) / CampBlendMeters;
            }
            double depth = -0.3 - footY;
            if (depth > 0)
            {
                outside = Math.Max(outside, depth / CampBlendMeters);
            }
            double up = footY - 1.0;
            if (up > 0)
            {
                outside = Math.Max(outside, up / CampBlendMeters);
            }
            double t = outside >= 1 ? 1 : outside * outside * (3 - 2 * outside);
            double cx = (frameMinX + frameMaxX) * 0.5;
            double cy = (0.5 - GroundLineFraction) * viewHeight;
            tx = cx + (tx - cx) * t;
            ty = cy + (ty - cy) * t;
        }

        /// <summary>Share of the miner in the picture: 0 = the camp picture, 1 = the miner (the same blend as CampTarget).</summary>
        public static double MinerWeight(double px, double footY, double frameMinX, double frameMaxX, double viewWidth)
        {
            double frameWidth = frameMaxX - frameMinX;
            if (frameWidth <= 0 || viewWidth < frameWidth)
            { return 1.0; }
            double outside = 0;
            if (px < frameMinX)
            {
                outside = (frameMinX - px) / CampBlendMeters;
            }
            else if (px > frameMaxX)
            {
                outside = (px - frameMaxX) / CampBlendMeters;
            }
            outside = Math.Max(outside, Math.Max(-0.3 - footY, footY - 1.0) / CampBlendMeters);
            if (outside <= 0)
            { return 0.0; }
            return outside >= 1 ? 1 : outside * outside * (3 - 2 * outside);
        }

        /// <summary>The camera before this rule: one exponential step (8 a second) on both axes, a cut beyond 30 m. Kept callable as it was.</summary>
        public static void LegacyStep(ref double focusX, ref double focusY, double tx, double ty, float dt)
        {
            double k = 1.0 - Math.Exp(-dt * 8.0);
            focusX += (tx - focusX) * k;
            focusY += (ty - focusY) * k;
            if (Math.Abs(tx - focusX) > 30 || Math.Abs(ty - focusY) > 30)
            {
                focusX = tx;
                focusY = ty;
            }
        }

        /// <summary>
        /// One axis for h seconds, exactly: the target goes from t0 to t1 at a steady speed, the camera closes the part of
        /// the gap outside the dead zone (+-dead) at k a second and rests while the target is inside it. Exact for a
        /// target at steady speed whatever h is, which is what makes the path the same at every frame rate.
        /// </summary>
        public static double Track(double c, double t0, double t1, double dead, double k, double h)
        {
            double v = (t1 - t0) / h;
            double d0 = t0 - c;
            int side = d0 > dead ? 1 : (d0 < -dead ? -1 : 0);
            if (side == 0)
            {
                // Resting: nothing moves until the target leaves the dead zone, then the excess starts from zero.
                return Leave(c, t1, dead, k, v);
            }
            double u0 = d0 - side * dead;
            double a = v / k;
            double u1 = a + (u0 - a) * Math.Exp(-k * h);
            if (u1 * side > 0)
            { return t1 - side * dead - u1; }
            // The camera caught the edge of the dead zone part-way through and stopped there.
            double stopAt = Math.Log((u0 - a) / -a) / k;
            return Leave(t0 + v * stopAt - side * dead, t1, dead, k, v);
        }

        private static double Leave(double c, double t1, double dead, double k, double v)
        {
            double d1 = t1 - c;
            int side = d1 > dead ? 1 : (d1 < -dead ? -1 : 0);
            if (side == 0)
            { return c; }
            double past = Math.Abs(d1) - dead;
            return t1 - side * dead - (v / k) * (1.0 - Math.Exp(-k * past / Math.Abs(v)));
        }

        /// <summary>Forget everything; the next Step starts on the miner.</summary>
        public void Reset()
        {
            Primed = false;
            Lambda = 1.0;
            Commit = 1;
            RunDir = 0;
            RunDist = 0;
            PeekNow = 0;
            peekTime = 0;
            ShiftNow = 0;
            ShiftEngaged = false;
            shiftTo = 0;
            shiftFrom = 0;
            shiftDuration = 0;
            Gliding = false;
            FallLead = false;
            ClampFrames = 0;
            lastWidth = 0;
            shiftVelFrom = 0;
            landFrom = 0;
            zoomFrom = 0;
            rose = false;
            leadOn = false;
        }

        /// <summary>Puts the view at rest on the miner as he is now (a cut).</summary>
        public void Snap(in FollowCameraInput i)
        {
            if (!Primed)
            {
                Commit = i.Facing < 0 ? -1 : 1;
                Lambda = Commit;
            }
            Primed = true;
            RunDir = 0;
            RunDist = 0;
            RefSpeed = 0;
            PlatformY = i.FootY;
            FallLead = false;
            Gliding = false;
            landFrom = 0;
            zoomFrom = 0;
            rose = false;
            leadOn = false;
            Remember(in i, i.FootY);
            if (i.ReduceMotion)
            {
                CampTarget(i.X, i.FootY, i.HalfBody, i.CampMinX, i.CampMaxX, i.ViewWidth, i.ViewHeight, out CX, out CY);
            }
            else
            {
                double w = MinerWeight(i.X, i.FootY, i.CampMinX, i.CampMaxX, i.ViewWidth);
                CX = TargetX(i.X, w, in i);
                CY = TargetY(i.FootY, w, in i);
            }
            Compose(in i, 0f);
        }

        /// <summary>
        /// Following starts again from a view at (fromX, fromY): the tracked centre starts at rest on the miner and the
        /// picture glides to it, 0.25 s plus 0.05 s per metre (0.3 to 0.8 s), eased at both ends; beyond 30 m it cuts, as
        /// the old camera did. With reduced motion the old camera simply carries on from where the view is.
        /// </summary>
        public void Reacquire(double fromX, double fromY, in FollowCameraInput i)
        {
            if (i.ReduceMotion)
            {
                Primed = true;
                Gliding = false;
                PlatformY = i.FootY;
                FallLead = false;
                landFrom = 0;
                zoomFrom = 0;
                Remember(in i, i.FootY);
                CX = fromX + ShiftNow * i.ViewWidth;
                CY = fromY - PeekNow * i.ViewHeight;
                Compose(in i, 0f);
                return;
            }
            Snap(in i);
            double dx = OutX - fromX;
            double dy = OutY - fromY;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 1e-9 || d > SnapMeters)
            { return; }
            Gliding = true;
            glideFromX = fromX;
            glideFromY = fromY;
            glideTime = 0;
            glideDuration = Math.Min(0.8, Math.Max(0.3, 0.25 + 0.05 * d));
            OutX = fromX;
            OutY = fromY;
        }

        public void Step(in FollowCameraInput i, float dt)
        {
            if (!Primed)
            {
                Snap(in i);
                return;
            }
            if (i.ReduceMotion)
            {
                double tx;
                double ty;
                CampTarget(i.X, i.FootY, i.HalfBody, i.CampMinX, i.CampMaxX, i.ViewWidth, i.ViewHeight, out tx, out ty);
                LegacyStep(ref CX, ref CY, tx, ty, dt);
                PlatformY = i.FootY;
                Remember(in i, i.FootY);
                Compose(in i, dt);
                return;
            }
            if (Math.Abs(i.X - prevX) > SnapMeters || Math.Abs(i.FootY - prevFootY) > SnapMeters)
            {
                // A teleport: cut, as the old camera did beyond 30 m.
                Snap(in i);
                return;
            }
            Rescale(in i);
            if (!(dt > 0f))
            {
                Compose(in i, 0f);
                return;
            }
            if (!i.Airborne && wasAir && Math.Abs(i.FootY - PlatformY) >= GroundBand)
            {
                // Landed on other ground: that is where the view rests now.
                Rest(i.FootY, i.ViewHeight);
            }
            else if (i.Riding && !wasRiding && !i.Airborne)
            {
                // A lift takes him: the band he stood in is given up without a step of the view.
                Rest(prevFootY, i.ViewHeight);
            }
            if (i.Airborne && !wasAir)
            {
                takeOffY = prevFootY;
                rose = false;
                leadOn = false;
            }
            int n = (int)Math.Ceiling(dt / SubStep - 1e-6);
            n = n < 1 ? 1 : (n > MaxSubSteps ? MaxSubSteps : n);
            double h = (double)dt / n;
            double x0 = prevX;
            double y0 = prevFootY;
            double dxAll = i.X - prevX;
            double dyAll = i.FootY - prevFootY;
            // A fall is a curve: with the speed known at both ends the pieces follow it instead of cutting the corner.
            bool curve = i.Airborne && wasAir && prevDown > 0 && i.DownSpeed > 0;
            bool held = false;
            for (int s = 1; s <= n; s++)
            {
                double f = (double)s / n;
                double x1 = s == n ? i.X : prevX + dxAll * f;
                double y1 = s == n ? i.FootY : prevFootY + dyAll * f;
                double down = prevDown + (i.DownSpeed - prevDown) * f;
                if (curve && s < n)
                {
                    double f2 = f * f;
                    double f3 = f2 * f;
                    y1 = prevFootY * (2 * f3 - 3 * f2 + 1) - prevDown * dt * (f3 - 2 * f2 + f) + i.FootY * (3 * f2 - 2 * f3) - i.DownSpeed * dt * (f3 - f2);
                }
                held |= StepX(x0, x1, y0, y1, h, in i);
                held |= StepY(x0, x1, y0, y1, down, h, in i);
                x0 = x1;
                y0 = y1;
            }
            if (held)
            {
                ClampFrames++;
            }
            Remember(in i, prevTargetFoot);
            Compose(in i, dt);
        }

        private void Remember(in FollowCameraInput i, double targetFoot)
        {
            prevX = i.X;
            prevFootY = i.FootY;
            prevDown = i.Airborne ? i.DownSpeed : 0.0;
            prevTargetFoot = targetFoot;
            wasAir = i.Airborne;
            wasFull = i.Airborne && i.FullJump;
            wasRiding = i.Riding;
            lastWidth = i.ViewWidth;
        }

        /// <summary>
        /// The ground the view rests on is now at foot. What the view was aimed at stays where it is on that frame and is
        /// let go along an eased curve (no speed at either end), in a time that keeps the start under LandAccelShare:
        /// d(t) = d0 (1 - smooth(t / T)) peaks at 6 d0 / T^2, so T = sqrt(6 d0 / (LandAccelShare x view height)).
        /// </summary>
        private void Rest(double foot, double viewHeight)
        {
            Aim(foot, viewHeight);
            PlatformY = foot;
        }

        /// <summary>The view is to aim at foot from now on: the distance from what it aimed at is taken as the eased offset.</summary>
        private void Aim(double foot, double viewHeight)
        {
            landFrom = prevTargetFoot - foot;
            landTime = 0;
            landDuration = Math.Sqrt(6.0 * Math.Abs(landFrom) / (LandAccelShare * viewHeight));
            landDuration = landDuration < LandMinSeconds ? LandMinSeconds : (landDuration > LandMaxSeconds ? LandMaxSeconds : landDuration);
        }

        /// <summary>
        /// A zoom step is part of the zoom, not a tracking move (QA R3-L1): the miner keeps his place on screen, so every
        /// distance from him scales with the view. In the camp picture the view centre is what stays.
        /// </summary>
        private void Rescale(in FollowCameraInput i)
        {
            if (lastWidth <= 0 || i.ViewWidth == lastWidth)
            { return; }
            double w = MinerWeight(prevX, prevFootY, i.CampMinX, i.CampMaxX, i.ViewWidth);
            double r = 1.0 + (i.ViewWidth / lastWidth - 1.0) * w;
            double anchor = prevFootY + i.HalfBody;
            // The part of the gap to the target beyond the dead zone is the lag of a moving view: metres that do not
            // scale. Scaled with the rest it made the view catch up or fall back at once (up to 7.4 px in the zoom frame);
            // kept as it is, the tracking goes on at the speed it had, and the place on screen is handed to zoomFrom,
            // which lets it go over ZoomEaseSeconds.
            double lag = 0.0;
            if (w >= 1.0)
            {
                double gap = prevX + Lambda * LookShare * lastWidth - CX;
                double dead = DeadShare * lastWidth;
                lag = gap > dead ? gap - dead : (gap < -dead ? gap + dead : 0.0);
                // Only the lag of following a walk (speed / damping) is such a distance. A view still catching up from
                // further away scales with the rest, or a step in would leave him at the edge of the picture.
                double steady = i.Damping > 0 ? (i.WalkSpeed > 0 ? i.WalkSpeed : RefSpeed) / i.Damping : 0.0;
                lag = lag > steady ? steady : (lag < -steady ? -steady : lag);
            }
            double keep = lag * (1.0 - r);
            zoomFrom = ZoomNow() * r + keep;
            zoomTime = 0;
            CX = prevX + (CX - prevX) * r - keep;
            CY = anchor + (CY - anchor) * r;
            double p = (PlatformY - prevFootY) * r;
            PlatformY = prevFootY + (p > GroundBand ? GroundBand : (p < -GroundBand ? -GroundBand : p));
            prevTargetFoot = prevFootY + (prevTargetFoot - prevFootY) * r;
            lastWidth = i.ViewWidth;
        }

        private double ZoomNow()
        {
            return zoomFrom == 0 ? 0.0 : zoomFrom * (1.0 - Smooth(zoomTime / ZoomEaseSeconds));
        }

        private double TargetX(double x, double weight, in FollowCameraInput i)
        {
            double cx = (i.CampMinX + i.CampMaxX) * 0.5;
            return cx + (x + Lambda * LookShare * i.ViewWidth - cx) * weight;
        }

        private static double TargetY(double foot, double weight, in FollowCameraInput i)
        {
            double cy = (0.5 - GroundLineFraction) * i.ViewHeight;
            return cy + (foot + i.HalfBody - cy) * weight;
        }

        private bool StepX(double x0, double x1, double y0, double y1, double h, in FollowCameraInput i)
        {
            double view = i.ViewWidth;
            double w0 = MinerWeight(x0, y0, i.CampMinX, i.CampMaxX, view);
            double t0 = TargetX(x0, w0, in i);
            double dx = x1 - x0;
            int dir = dx > 1e-12 ? 1 : (dx < -1e-12 ? -1 : 0);
            if (dir != 0)
            {
                if (dir != RunDir)
                {
                    RunDir = dir;
                    RunDist = 0;
                }
                double before = RunDist;
                RunDist += Math.Abs(dx);
                double swing = Math.Abs(dx);
                if (dir != Commit)
                {
                    swing = 0;
                    if (i.FullJump)
                    {
                        // A full jump is meant: the side is taken at once, the swing waits for the landing.
                        Commit = dir;
                    }
                    else if (RunDist >= CommitMeters)
                    {
                        Commit = dir;
                        swing = RunDist - Math.Max(before, CommitMeters);
                    }
                }
                // The frame that ends a flight is still flight: its way is not walked, so it does not swing.
                if (!i.FullJump && !wasFull && swing > 0)
                {
                    // Metres of lookahead per metre walked: 0.3, or what makes the swing SwingShare of the width a second
                    // at this walking speed, as far as the speed limit leaves room for it.
                    // Reckoned on his walking speed, not on this piece's own: a frame he walks only part of swings by
                    // the way walked, the same at every frame rate.
                    double v = i.WalkSpeed > 0 ? i.WalkSpeed : Math.Max(Math.Abs(dx) / h, SwingMinSpeed);
                    double perMeter = Math.Max(SwingPerMeter, Math.Min(SwingShare * view, CapShare * view - v) / v);
                    double step = perMeter * swing / (LookShare * view);
                    Lambda = Commit > 0 ? Math.Min(1.0, Lambda + step) : Math.Max(-1.0, Lambda - step);
                }
            }
            double w1 = MinerWeight(x1, y1, i.CampMinX, i.CampMaxX, view);
            double t1 = TargetX(x1, w1, in i);
            double speed = Math.Abs(dx) / h;
            if (w1 < 1.0)
            {
                // Leaving the camp picture the target itself outruns the miner; the limit must not hold the view back from it.
                speed = Math.Max(speed, Math.Abs(t1 - t0) / h);
            }
            RefSpeed = Math.Max(speed, RefSpeed - RefDecay * h);
            double cap = Math.Max(CapShare * view, CapOfMiner * RefSpeed) * h;
            double was = x0 - CX;
            double c = Track(CX, t0, t1, DeadShare * view * w1, i.Damping, h);
            CX = c > CX + cap ? CX + cap : (c < CX - cap ? CX - cap : c);
            double bound = ClampShareX * view;
            if (ShiftEngaged)
            {
                bound = Math.Min(bound, 0.45 * (view - i.CoveredLeft - i.CoveredRight));
            }
            return Limit(ref CX, x1, Math.Max(bound + (1.0 - w1) * view, Math.Abs(was)));
        }

        private bool StepY(double x0, double x1, double y0, double y1, double down, double h, in FollowCameraInput i)
        {
            double k = i.Damping;
            if (!i.Airborne)
            {
                // Ground changes under 0.3 m (a ledge, a step) do not move the view; beyond that it follows at that distance.
                double band = i.Riding ? 0.0 : GroundBand;
                if (y1 - PlatformY > band)
                {
                    PlatformY = y1 - band;
                }
                else if (y1 - PlatformY < -band)
                {
                    PlatformY = y1 + band;
                }
            }
            else if (y1 > takeOffY + 1e-9)
            {
                rose = true;
            }
            double ease = 0.0;
            if (landFrom != 0)
            {
                landTime += h;
                if (landTime >= landDuration)
                {
                    landFrom = 0;
                }
                else
                {
                    ease = landFrom * (1.0 - Smooth(landTime / landDuration));
                }
            }
            // A flight that went up first is a jump: coming down is part of it, not a fall, until he is a band under
            // where he left (a pit jumped over made the view dip and come back). From there the lead grows from nothing.
            bool falling = i.Airborne && down > 0 && (!rose || y1 < takeOffY - GroundBand);
            if (falling && !leadOn)
            {
                leadOn = true;
                leadBase = rose ? down : 0.0;
            }
            bool leading = false;
            double lead = 0.0;
            if (falling)
            {
                lead = y1 - Math.Min(FallLookShare * i.ViewHeight, Math.Max(0.0, down - leadBase) * FallLookSeconds);
                bool deep = !i.HasLanding || i.LandingY < PlatformY - GroundBand;
                if (i.HasLanding && lead < i.LandingY)
                {
                    lead = i.LandingY;
                }
                leading = deep && lead < PlatformY;
            }
            if (leading != FallLead && (rose || !leading))
            {
                // The aim passes between the ground and the fall (a jump that goes on down, a lead given up): it is
                // carried over from where it was, not stepped.
                Aim(leading ? lead : PlatformY, i.ViewHeight);
                ease = landFrom;
            }
            FallLead = leading;
            double foot = (leading ? lead : PlatformY) + ease;
            if (leading)
            {
                k = Math.Max(FallDamping, k);
            }
            double w0 = MinerWeight(x0, y0, i.CampMinX, i.CampMaxX, i.ViewWidth);
            double w1 = MinerWeight(x1, y1, i.CampMinX, i.CampMaxX, i.ViewWidth);
            double t0 = TargetY(prevTargetFoot, w0, in i);
            double t1 = TargetY(foot, w1, in i);
            prevTargetFoot = foot;
            double was = y0 + i.HalfBody - CY;
            CY = Track(CY, t0, t1, 0.0, k, h);
            return Limit(ref CY, y1 + i.HalfBody, Math.Max(ClampShareY * i.ViewHeight + (1.0 - w1) * i.ViewHeight, Math.Abs(was)));
        }

        /// <summary>Keeps the body within limit of c. limit is never less than the distance it already had, so this only stops it growing.</summary>
        private static bool Limit(ref double c, double body, double limit)
        {
            double off = body - c;
            if (off > limit)
            {
                c = body - limit;
                return true;
            }
            if (off < -limit)
            {
                c = body + limit;
                return true;
            }
            return false;
        }

        private static double Smooth(double t)
        {
            return t >= 1 ? 1 : (t <= 0 ? 0 : t * t * (3 - 2 * t));
        }

        /// <summary>Peek, panel shift and the return glide on top of the tracked centre.</summary>
        private void Compose(in FollowCameraInput i, float dt)
        {
            double goal = i.Peek > 0.01 ? 1.0 : (i.Peek < -0.01 ? -1.0 : 0.0);
            if (i.ReduceMotion)
            {
                peekTime = goal;
            }
            else
            {
                double step = dt / PeekSeconds;
                peekTime = goal > peekTime ? Math.Min(goal, peekTime + step) : Math.Max(goal, peekTime - step);
            }
            // Eased at both ends: a steady ramp would start and stop at full speed.
            PeekNow = (peekTime < 0 ? -1.0 : 1.0) * Smooth(Math.Abs(peekTime)) * PeekShare;
            Shift(in i, dt);
            double x = ShiftNow == 0 ? CX : CX - ShiftNow * i.ViewWidth;
            if (zoomFrom != 0)
            {
                zoomTime += dt;
                if (zoomTime >= ZoomEaseSeconds)
                {
                    zoomFrom = 0;
                }
                else
                {
                    x += ZoomNow();
                }
            }
            double y = CY;
            if (PeekNow != 0)
            {
                y = CY + PeekNow * i.ViewHeight;
                // While peeking the body may sit further from the centre, but it stays in the picture.
                double w = MinerWeight(i.X, i.FootY, i.CampMinX, i.CampMaxX, i.ViewWidth);
                double limit = Math.Max(PeekClampShareY * i.ViewHeight + (1.0 - w) * i.ViewHeight, Math.Abs(i.FootY + i.HalfBody - CY));
                Limit(ref y, i.FootY + i.HalfBody, limit);
            }
            if (Gliding)
            {
                glideTime += dt;
                double e = Smooth(glideTime / glideDuration);
                x = glideFromX + (x - glideFromX) * e;
                y = glideFromY + (y - glideFromY) * e;
                Gliding = e < 1;
            }
            OutX = x;
            OutY = y;
        }

        /// <summary>
        /// An open panel over my miner, or closer to him than ShiftClearShare of the view, moves the view so that he stands
        /// in the middle of what is left (storyboard S8b): in a time that grows with the distance (0.5 s at least), a cut
        /// with reduced motion. When the panel closes the shift is let go the same way, no faster at its peak than the
        /// view ever tracks (CapShare). Both ways the move starts from the speed it has, so a panel closed or opened
        /// half-way through bends the path instead of breaking it.
        /// </summary>
        private void Shift(in FollowCameraInput i, float dt)
        {
            double view = i.ViewWidth;
            bool open = i.CoveredLeft > 0 || i.CoveredRight > 0;
            if (!open && i.ReduceMotion)
            {
                // The old camera carries on from where the view is.
                if (ShiftNow != 0)
                {
                    CX -= ShiftNow * view;
                    ShiftNow = 0;
                }
                ShiftEngaged = false;
                shiftTo = 0;
                shiftDuration = 0;
                shiftVelFrom = 0;
                return;
            }
            if (!open)
            {
                ShiftEngaged = false;
                if (ShiftNow == 0 && shiftTo == 0)
                {
                    shiftDuration = 0;
                    return;
                }
            }
            else if (!ShiftEngaged)
            {
                double centre = CX - ShiftNow * view;
                double clear = ShiftClearShare * view;
                bool left = i.CoveredLeft > 0 && i.X - i.HalfWidth < centre - view * 0.5 + i.CoveredLeft + clear;
                bool right = i.CoveredRight > 0 && i.X + i.HalfWidth > centre + view * 0.5 - i.CoveredRight - clear;
                ShiftEngaged = left || right;
            }
            double goal = ShiftEngaged ? (i.CoveredLeft - i.CoveredRight) / (2.0 * view) : 0.0;
            if (goal != shiftTo)
            {
                double vel = ShiftVelocity();
                double way = Math.Abs(goal - ShiftNow);
                shiftFrom = ShiftNow;
                shiftVelFrom = vel;
                shiftTo = goal;
                shiftTime = 0;
                shiftDuration = open ? Math.Max(ShiftMinSeconds, way / ShiftSharePerSecond) : Math.Max(ShiftMinSeconds, 1.5 * way / CapShare);
                if (vel * (goal - ShiftNow) > 0 && Math.Abs(vel) * shiftDuration > 3.0 * way)
                {
                    // Already on its way faster than the curve can stop from: a shorter time, or it would pass the goal.
                    shiftDuration = 3.0 * way / Math.Abs(vel);
                }
            }
            if (i.ReduceMotion || shiftDuration <= 0)
            {
                ShiftNow = shiftTo;
                shiftVelFrom = 0;
                shiftDuration = 0;
                return;
            }
            shiftTime += dt;
            if (shiftTime >= shiftDuration)
            {
                ShiftNow = shiftTo;
                shiftVelFrom = 0;
                shiftDuration = 0;
                return;
            }
            // Cubic from (shiftFrom, shiftVelFrom) to (shiftTo, at rest); with no speed at the start it is the smooth step.
            double s = shiftTime / shiftDuration;
            double s2 = s * s;
            double s3 = s2 * s;
            ShiftNow = shiftFrom * (2 * s3 - 3 * s2 + 1) + shiftVelFrom * shiftDuration * (s3 - 2 * s2 + s) + shiftTo * (3 * s2 - 2 * s3);
        }

        /// <summary>Speed of the panel shift now (shares of the view width a second).</summary>
        private double ShiftVelocity()
        {
            if (shiftDuration <= 0 || shiftTime >= shiftDuration)
            { return 0.0; }
            double s = shiftTime / shiftDuration;
            return (shiftTo - shiftFrom) * (6 * s - 6 * s * s) / shiftDuration + shiftVelFrom * (3 * s * s - 4 * s + 1);
        }
    }
}
