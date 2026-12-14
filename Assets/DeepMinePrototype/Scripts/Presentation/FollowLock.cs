using System;

namespace DeepMine
{
    /// <summary>
    /// One axis of the render camera (LOCK4, DESIGN.md 3.3 as revised by critique X3). Units are absolute screen pixels.
    /// Picks the whole-pixel render camera R from the smooth logical camera f and the followed body's position T:
    /// while the camera keeps pace with the body, R moves with the body's own pixel steps so the body stays still on
    /// screen; otherwise R is the nearest pixel to f. R never steps against f and holds while f holds.
    /// A value type with no references: copying it is how the per-frame state is kept and recomputed.
    /// </summary>
    public struct FollowLock
    {
        /// <summary>Camera and body move together when their per-frame steps differ by at most this share of the body's step.</summary>
        public const double MatchShare = 0.2;
        /// <summary>The share is taken of at least this many pixels, so very slow bodies still get a usable tolerance.</summary>
        public const double MatchFloor = 0.25;
        /// <summary>Frames in a row that must match before the lock is taken (entry hysteresis).</summary>
        public const int LockFrames = 3;
        /// <summary>Frames in a row that must fail before the lock is let go (exit hysteresis).</summary>
        public const int UnlockFrames = 2;
        /// <summary>A locked R further than this from f is dropped back to the nearest pixel (a pop, counted).</summary>
        public const double PopPixels = 2.0;
        /// <summary>
        /// Before the lock the followed body keeps its screen place while that is within half a pixel plus this of where an
        /// unrounded camera would show it (fix round 1, QA NEW-campexit: two roundings crossing flicked the miner +1, -1, +1 px).
        /// </summary>
        public const double ScreenHysteresis = 0.25;
        /// <summary>How far from f the hold may keep R (0.5 rounding + 0.5 + ScreenHysteresis).</summary>
        public const double HoldPixels = 1.25;
        /// <summary>A body moving less than this (pixels per frame) on an axis is still there: no hold on that axis.</summary>
        public const double StillPixels = 1e-6;

        public bool Primed;
        public bool Locked;
        public int Bad;
        public int Good;
        /// <summary>Body pixel minus render pixel while locked: the body's fixed place on screen.</summary>
        public double S;
        public double FPrev;
        public double TPrev;
        public double RPrev;
        public int Pops;
        public int Corrections;
        public int Acquires;
        public int Holds;

        /// <summary>
        /// One frame: f = logical camera, target = followed body (both pixels, unrounded). tracking is false when nothing is
        /// followed; reset drops the lock and starts from the nearest pixel (zoom change, cut, new target).
        /// </summary>
        public double Step(double f, double target, bool tracking, bool reset)
        {
            double t = PixelGrid.Round(target);
            double r;
            if (!Primed || reset)
            {
                r = PixelGrid.Round(f);
                Primed = true;
                Locked = false;
                Bad = 0;
                Good = 0;
            }
            else if (Math.Abs(f - FPrev) < 1e-9)
            {
                // The logical camera did not move (a dead zone, a pause): the picture holds.
                r = RPrev;
            }
            else
            {
                double df = f - FPrev;
                double dT = target - TPrev;
                bool match = tracking && Math.Abs(dT) > 1e-9 && Math.Sign(dT) == Math.Sign(df) && Math.Abs(df - dT) <= MatchShare * Math.Max(Math.Abs(dT), MatchFloor);
                if (match)
                {
                    Bad = 0;
                    Good = Math.Min(Good + 1, LockFrames);
                }
                else
                {
                    Bad = Math.Min(Bad + 1, UnlockFrames);
                    Good = 0;
                }
                if (Locked && Bad >= UnlockFrames)
                {
                    Locked = false;
                }
                double free = Locked ? 0 : Free(f, t, df, target, tracking);
                if (!Locked && Good >= LockFrames)
                {
                    Locked = true;
                    S = t - free;
                    Acquires++;
                }
                if (Locked)
                {
                    double cand = t - S;
                    double e = cand - f;
                    if (Math.Abs(e) > PopPixels)
                    {
                        Locked = false;
                        Pops++;
                        r = PixelGrid.Round(f);
                    }
                    else
                    {
                        if (Math.Abs(e) > 1.0)
                        {
                            // Drift back toward f by one pixel a frame instead of jumping.
                            cand -= Math.Sign(e);
                            S = t - cand;
                            Corrections++;
                        }
                        r = cand;
                    }
                }
                else
                {
                    r = free;
                }
                if ((r - RPrev) * Math.Sign(df) < 0)
                {
                    // Never step against the logical camera.
                    r = RPrev;
                    if (Locked)
                    {
                        S = t - r;
                    }
                }
            }
            FPrev = f;
            TPrev = target;
            RPrev = r;
            return r;
        }

        /// <summary>
        /// True when the camera and the body, each rounded on its own, cannot move the body a pixel against its drift this
        /// frame. A step of d shows as floor(d) or ceil(d) pixels, so the body's place on screen changes by something from
        /// floor(dT) - ceil(df) to ceil(dT) - floor(df): when that range does not reach past zero on the side away from
        /// the drift dT - df, there is nothing to flick.
        /// </summary>
        public static bool NoFlick(double df, double dT)
        {
            if (dT == df)
            { return false; }
            return dT > df ? Math.Floor(dT) >= Math.Ceiling(df) : Math.Ceiling(dT) <= Math.Floor(df);
        }

        /// <summary>
        /// R when not locked: the nearest pixel to f, except that a followed body keeps its screen place while that stays
        /// within 0.5 + ScreenHysteresis px of where the unrounded camera would show it (then it takes the nearest place).
        /// So the camera and the body rounding apart at nearly the same speed never flick it back and forth. R stays within
        /// HoldPixels of f and never steps against f. When the two speeds are a whole pixel apart (NoFlick) there is
        /// nothing to hold for and R is the nearest pixel, so the world scrolls in even steps (WP7e QA: 3, 6, 4, 6 px).
        /// A body that does not move on this axis has no rounding of its own to
        /// cross the camera's: R is the nearest pixel (fix round 2, QA C6-C7: the hold kept R a pixel off f while the
        /// camera settled vertically at a walk start, and that pixel became an extra step later).
        /// </summary>
        private double Free(double f, double t, double df, double target, bool tracking)
        {
            double r = PixelGrid.Round(f);
            if (!tracking || Math.Abs(target - TPrev) < StillPixels)
            { return r; }
            if (NoFlick(df, target - TPrev))
            { return r; }
            double was = PixelGrid.Round(TPrev) - RPrev;
            double ideal = target - f;
            double want = Math.Abs(ideal - was) <= 0.5 + ScreenHysteresis ? was : PixelGrid.Round(ideal);
            double hold = t - want;
            if (hold == r || Math.Abs(hold - f) > HoldPixels || (hold - RPrev) * Math.Sign(df) < 0)
            { return r; }
            Holds++;
            return hold;
        }
    }
}
