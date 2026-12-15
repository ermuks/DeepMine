using System;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// The render view (DESIGN.md 3): turns the smooth logical camera (CameraController.FocusX/Y, never written here) into a
    /// render camera on whole screen pixels, and gives every renderer the same absolute pixel snap. Render only: nothing in
    /// the simulation reads it, and every decision that used to follow the camera (what is visible, which chunks are asked
    /// for, which effects spawn) reads CullCentre, the old camera centre to the bit, so it does not change.
    /// Static value state only: no allocation per frame.
    /// </summary>
    public static class RenderView
    {
        private static FollowLock baseX;
        private static FollowLock baseY;
        private static FollowLock lockX;
        private static FollowLock lockY;
        private static bool resolved;
        private static int token;
        private static bool baseValid;
        private static double basePpm;
        private static int baseW;
        private static int baseH;
        private static int baseTrack;
        private static bool markPending;
        private static bool markValid;
        private static int markToken;
        private static WorldOrigin origin;
        private static double ppm = WorldConstants.PixelsPerUnit;
        private static double rx;
        private static double ry;
        private static double phaseX;
        private static double phaseY;
        private static int viewW = 1;
        private static int viewH = 1;
        private static int trackId = -1;
        private static int absoluteReads;
        private static int relativeReads;

        /// <summary>Old camera centre (world metres, as the camera Transform used to hold it): visibility, terrain range, spawns.</summary>
        public static double CullX;
        public static double CullY;
        /// <summary>The same centre in Unity coordinates (z = -10), for code that worked from the camera Transform.</summary>
        public static Vector3 CullUnity;
        /// <summary>Same-frame resolves that moved the grid after a renderer had already placed something on it (must stay 0).</summary>
        public static int LateResolves;
        /// <summary>Hook for a reduced-motion setting: when true the far bands and clouds stay put on screen.</summary>
        public static bool ReduceParallax;
        /// <summary>Capture A/B only: far bands step on whole pixels instead of moving smoothly (decision D-07).</summary>
        public static bool BandsOnPixels;

        public static double PixelsPerMeter
        {
            get { return ppm; }
        }

        /// <summary>Render camera, whole absolute screen pixels.</summary>
        public static double Rx
        {
            get { return rx; }
        }

        public static double Ry
        {
            get { return ry; }
        }

        public static double PhaseX
        {
            get { return phaseX; }
        }

        public static double PhaseY
        {
            get { return phaseY; }
        }

        public static bool LockedX
        {
            get { return lockX.Locked; }
        }

        public static bool LockedY
        {
            get { return lockY.Locked; }
        }

        public static int Pops
        {
            get { return lockX.Pops + lockY.Pops; }
        }

        /// <summary>Frames (summed over both axes) the pre-lock screen hysteresis kept the followed body's place.</summary>
        public static int Holds
        {
            get { return lockX.Holds + lockY.Holds; }
        }

        public static bool Ready
        {
            get { return origin != null; }
        }

        /// <summary>Forget everything (a new scene, a test).</summary>
        public static void Reset()
        {
            ResetMotion();
            baseX = default(FollowLock);
            baseY = default(FollowLock);
            lockX = default(FollowLock);
            lockY = default(FollowLock);
            resolved = false;
            baseValid = false;
            markPending = false;
            markValid = false;
            origin = null;
            ppm = WorldConstants.PixelsPerUnit;
            rx = 0;
            ry = 0;
            LateResolves = 0;
            absoluteReads = 0;
            relativeReads = 0;
            trackId = -1;
        }

        /// <summary>The next resolve starts afresh (a cut: LookAt, a teleport).</summary>
        public static void MarkDiscontinuity()
        {
            markPending = true;
        }

        /// <summary>
        /// Settles the render camera for this frame and returns its Unity position. Called again in the same frame (a zoom step,
        /// a drag), it recomputes from the state the previous frame left, so the result depends only on the last call.
        /// frameToken is the frame (Time.frameCount); trackedId the followed body (-1 none) at (targetX, targetY) metres.
        /// </summary>
        public static Vector3 Resolve(int frameToken, WorldOrigin o, double focusX, double focusY, float pixelsPerCell, int width, int height, int trackedId, double targetX, double targetY)
        {
            bool again = resolved && frameToken == token;
            double oldRx = rx;
            double oldRy = ry;
            double oldPpm = ppm;
            if (!again)
            {
                if (resolved)
                {
                    baseX = lockX;
                    baseY = lockY;
                    basePpm = ppm;
                    baseW = viewW;
                    baseH = viewH;
                    baseTrack = trackId;
                    baseValid = true;
                }
                token = frameToken;
                resolved = true;
            }
            if (markPending)
            {
                markPending = false;
                markValid = true;
                markToken = frameToken;
            }
            origin = o;
            ppm = PixelGrid.PixelsPerMeter(pixelsPerCell);
            viewW = Math.Max(1, width);
            viewH = Math.Max(1, height);
            trackId = trackedId;
            phaseX = PixelGrid.Phase(viewW);
            phaseY = PixelGrid.Phase(viewH);
            double f = focusX * ppm;
            double g = focusY * ppm;
            bool tracking = trackedId >= 0;
            bool reset = !baseValid || ppm != basePpm || viewW != baseW || viewH != baseH || trackedId != baseTrack || (markValid && markToken == frameToken);
            if (!reset && baseX.Primed && (Math.Abs(f - baseX.FPrev) > 30.0 * ppm || Math.Abs(g - baseY.FPrev) > 30.0 * ppm))
            {
                reset = true;
            }
            lockX = baseX;
            lockY = baseY;
            rx = lockX.Step(f, targetX * ppm, tracking, reset);
            ry = lockY.Step(g, targetY * ppm, tracking, reset);
            if (again && ((relativeReads > 0 && (rx != oldRx || ry != oldRy || ppm != oldPpm)) || (absoluteReads > 0 && ppm != oldPpm)))
            {
                LateResolves++;
            }
            absoluteReads = 0;
            relativeReads = 0;
            // The old camera centre, to the bit: on whole pixels (even ties) from 1 px per cell up, unsnapped below, then the
            // same float round trip the Transform made.
            double cx = focusX;
            double cy = focusY;
            if (pixelsPerCell >= 1f)
            {
                cx = Math.Round(cx * ppm) / ppm;
                cy = Math.Round(cy * ppm) / ppm;
            }
            CullUnity = o.ToUnity(cx, cy, -10f);
            WorldPoint c = o.ToWorld(CullUnity);
            CullX = c.x;
            CullY = c.y;
            return o.ToUnity((rx + phaseX + PixelGrid.Beta) / ppm, (ry + phaseY + PixelGrid.Beta) / ppm, -10f);
        }

        /// <summary>Absolute world pixel column of x metres.</summary>
        public static double PxX(double x)
        {
            absoluteReads++;
            return PixelGrid.Round(x * ppm);
        }

        public static double PxY(double y)
        {
            absoluteReads++;
            return PixelGrid.Round(y * ppm);
        }

        /// <summary>x metres moved onto the nearest pixel edge (metres).</summary>
        public static double SnapMeters(double x)
        {
            absoluteReads++;
            return PixelGrid.Round(x * ppm) / ppm;
        }

        /// <summary>A length in whole pixels (attachment offsets).</summary>
        public static double SnapLength(double meters)
        {
            absoluteReads++;
            return PixelGrid.Round(meters * ppm);
        }

        /// <summary>(x, y) metres moved onto the nearest pixel edge, in Unity coordinates.</summary>
        public static Vector3 Snap(double x, double y, float z)
        {
            absoluteReads++;
            return origin.ToUnity(PixelGrid.Round(x * ppm) / ppm, PixelGrid.Round(y * ppm) / ppm, z);
        }

        /// <summary>Absolute world pixel (px, py) in Unity coordinates.</summary>
        public static Vector3 FromPixels(double px, double py, float z)
        {
            absoluteReads++;
            return origin.ToUnity(px / ppm, py / ppm, z);
        }

        /// <summary>Where (x, y) metres lands on screen this frame (pixels from the bottom left, a pixel edge minus 1/12).</summary>
        public static Vector2 ScreenPoint(double x, double y)
        {
            relativeReads++;
            return new Vector2((float)(PixelGrid.Round(x * ppm) - rx + (viewW >> 1) - PixelGrid.Beta), (float)(PixelGrid.Round(y * ppm) - ry + (viewH >> 1) - PixelGrid.Beta));
        }

        /// <summary>The render camera position in absolute world metres (what the camera Transform shows).</summary>
        public static double CameraX
        {
            get { return (rx + phaseX + PixelGrid.Beta) / ppm; }
        }

        public static double CameraY
        {
            get { return (ry + phaseY + PixelGrid.Beta) / ppm; }
        }

        // The simulation may deliver a different number of ticks on successive
        // frames. Filter the time at which the whole scene is viewed, rather
        // than dragging each miner towards a different screen-space position.
        public struct TravelClock
        {
            private double lag, rate, previousRemainder;
            public double Advance(int ticks, double alpha, float seconds, float speed)
            {
                if (seconds <= 0f || seconds >= .067f || speed <= 1f)
                {
                    this = default;
                    return 0;
                }
                // On activation the previous frame already showed its latest
                // completed step. Do not manufacture an extra interpolation tick.
                double remainder = 1 - alpha;
                double advance = Math.Max(0, ticks + previousRemainder - remainder);
                previousRemainder = remainder;
                // Keep a small reserve for a frame that completes fewer ticks.
                // Match the measured rate gradually, catching up when the reserve
                // grows. Neither predict a future tick nor rewind a displayed one.
                double limit = Math.Min(10.0, speed);
                double available = lag + advance;
                double expected = rate * seconds;
                double blend = 1.0 - Math.Exp(-17.0 * seconds);
                double next = expected + (advance - expected) * blend + (lag - .2 * limit) * blend * blend;
                double last = lag;
                lag = Math.Min(limit, Math.Max(0.0, available - Math.Max(0, next)));
                rate = (last + advance - lag) / seconds;
                return lag + remainder;
            }
        }

        private static TravelClock travelClock;
        private static double travelAge;
        private static GameWorld travelWorld;

        internal static void AdvanceMotion(GameWorld world, int ticks, float dt, float speed)
        {
            if (travelWorld != world) ResetMotion();
            travelWorld = world;
            travelAge = travelClock.Advance(ticks, StepAlpha, dt, speed);
        }

        internal static void ResetMotion()
        {
            travelClock = default;
            travelWorld = null;
            travelAge = 0;
        }

        /// <summary>Camera, player marker and rig all follow the same point.</summary>
        public static void RootOf(Agent a, GameWorld w, out double x, out double y)
        {
            PoseOf(a, w, out x, out y, out _, out _);
        }

        internal static bool PoseOf(Agent a, GameWorld w, out double x, out double y, out double distance, out int facing)
        {
            if (travelAge > 0 && travelWorld == w && a.SampleTravel(travelAge, out x, out y, out distance, out facing))
                return true;
            AgentMotor m = a.Motor;
            x = m.X;
            y = m.Y;
            distance = m.DistanceTravelled;
            facing = m.Facing;
            // The world moves in steps of 1/60 s whatever the display rate: between two steps a body is drawn part of the
            // way (a frame that ran no step still shows movement). A jump of more than a metre in one step is a placement.
            double t = StepAlpha;
            if (t < 1.0 && !double.IsNaN(a.DrawFromDistance))
                distance = a.DrawFromDistance + (distance - a.DrawFromDistance) * t;
            if (t < 1.0 && !double.IsNaN(m.DrawFromX))
            {
                double dx = x - m.DrawFromX;
                double dy = y - m.DrawFromY;
                if (dx * dx + dy * dy < 1.0)
                {
                    x = m.DrawFromX + dx * t;
                    y = m.DrawFromY + dy * t;
                }
            }
            return false;
        }

        /// <summary>How far the drawn picture is from the last sim step but one (0) to the last one (1). 1: the last step as it is.</summary>
        public static double StepAlpha = 1.0;
    }
}
