using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>What stands where the "next applicant" time is (storyboard 4.2).</summary>
    public enum RecruitHeaderKind
    {
        /// <summary>The countdown.</summary>
        Timer,
        /// <summary>Arrivals stopped: every resume is unseen or kept. The word, not a clock stuck at 00:00 (QA-3).</summary>
        Full,
        /// <summary>The open resume screen keeps its full list: 00:00 and a still pause glyph until it closes.</summary>
        HeldAtZero,
        /// <summary>No arrival scheduled.</summary>
        Unknown
    }

    public static class RecruitSheetLogic
    {
        /// <summary>A resume shown by itself (not clicked) counts as looked at after this long on the open screen.</summary>
        public const float SeenSeconds = 1.0f;

        public static RecruitHeaderKind Header(ResumeQueueState queue, bool screenOpen, double secondsLeft)
        {
            if (queue == ResumeQueueState.Stopped)
            { return RecruitHeaderKind.Full; }
            if (secondsLeft >= 86400.0)
            { return RecruitHeaderKind.Unknown; }
            if (queue == ResumeQueueState.FullEvictable && screenOpen && secondsLeft <= 0.0)
            { return RecruitHeaderKind.HeldAtZero; }
            return RecruitHeaderKind.Timer;
        }

        public static int Seconds(double left)
        {
            return (int)Math.Ceiling(Math.Max(0.0, left));
        }

        /// <summary>Changes when a card would read differently: who waits, in which order, kept, seen, and who is shown.</summary>
        public static int Signature(List<Resume> pending, Resume selected)
        {
            int s = pending.Count;
            for (int i = 0; i < pending.Count; i++)
            {
                Resume r = pending[i];
                s = s * 31 + r.serial * 4 + (r.onHold ? 1 : 0) + (r.seen ? 2 : 0);
            }
            return s * 31 + (selected != null ? selected.serial : -1);
        }

        /// <summary>The resume a click on "hire" or "reject" shows next: the one after the leaving one, else the one before.</summary>
        public static Resume Neighbour(List<Resume> pending, Resume leaving)
        {
            int at = pending.IndexOf(leaving);
            return at < 0 ? null : (at + 1 < pending.Count ? pending[at + 1] : (at > 0 ? pending[at - 1] : null));
        }
    }

    /// <summary>
    /// Reading time of the resume the sheet shows by itself (opened on the oldest, or the neighbour after a hire). It
    /// adds up only while the resume screen is open and nothing covers it; a second on screen in all makes it seen.
    /// A click on a card does not come here: that is seen at once.
    /// </summary>
    public sealed class ResumeReadTimer
    {
        private int serial = int.MinValue;
        private float seconds;

        public float Seconds
        {
            get { return seconds; }
        }

        /// <summary>True when the shown resume has now been readable for SeenSeconds (the caller marks it seen).</summary>
        public bool Tick(Resume shown, bool readable, float dt)
        {
            if (shown == null)
            { return false; }
            if (shown.serial != serial)
            {
                serial = shown.serial;
                seconds = 0f;
            }
            if (shown.seen || !readable)
            { return false; }
            seconds += dt;
            return seconds >= RecruitSheetLogic.SeenSeconds;
        }
    }

    /// <summary>The rail badge in two channels (storyboard 4.2): shape says whether applicants still come, fill whether one is unread.</summary>
    public struct RecruitBadgeView
    {
        /// <summary>Square: arrivals stopped (nothing may be pushed out). Round: applicants still come.</summary>
        public bool Square;
        /// <summary>Gold fill and a thin ring: at least one resume not looked at.</summary>
        public bool Unseen;

        public bool Same(RecruitBadgeView o)
        {
            return Square == o.Square && Unseen == o.Unseen;
        }
    }

    /// <summary>What the recruit glyph on the rail does this frame.</summary>
    public struct RecruitSignalPose
    {
        public float Scale;
        public float Degrees;
        public float Glow;
        /// <summary>False: at rest (scale 1, no turn, no glow); nothing needs writing after the first rest frame.</summary>
        public bool Moving;
    }

    /// <summary>
    /// The one "new applicant" signal (storyboard 4.1): the rail glyph swells, rocks and glows gold once over 0.85 s.
    /// While an unread resume waits it nods again 3, 6 and 12 s later, then stays still. Held back while the player is
    /// busy (airborne, dragging, a covering panel) and played once afterwards; never restarted by a second arrival.
    /// Reduced motion: a 0.2 s gold fade and nothing else. Pure arithmetic on the interface clock, no allocation.
    /// </summary>
    public sealed class RecruitSignalClock
    {
        /// <summary>
        /// The player's "reduce motion" choice as this bundle's motions read it (the settings owner sets it): the
        /// arrival is a short gold fade, the ladder's mark moves at once.
        /// </summary>
        public static bool ReduceMotion;
        public const float ArrivalSeconds = 0.85f;
        public const float ReducedSeconds = 0.2f;
        public const float ReminderSeconds = 0.6f;
        public const float ReminderScale = 1.05f;
        public const float ReminderDegrees = 3f;
        public const float ReminderGlow = 0.35f;
        private static readonly float[] ReminderAt = { 3f, 6f, 12f };
        private static readonly float[] ScaleT = { 0f, 0.2f, 0.55f, 0.85f };
        private static readonly float[] ScaleV = { 1f, 1.13f, 0.98f, 1f };
        private static readonly float[] TurnT = { 0f, 0.17f, 0.38f, 0.6f, 0.85f };
        private static readonly float[] TurnV = { 0f, -7f, 7f, -4f, 0f };
        private static readonly float[] GlowT = { 0f, 0.15f, 0.85f };
        private static readonly float[] GlowV = { 0f, 0.9f, 0f };

        private bool queued;
        private float playAt = float.NegativeInfinity;
        private bool played;

        /// <summary>Seconds since the arrival play began; negative infinity before the first.</summary>
        public float PlayAt
        {
            get { return playAt; }
        }

        public bool Queued
        {
            get { return queued; }
        }

        /// <summary>A resume arrived. quiet: the resume screen is open, the card's own dot says it (no flash later either).</summary>
        public void Arrived(bool quiet)
        {
            if (!quiet)
            {
                queued = true;
            }
        }

        public void Reset()
        {
            queued = false;
            played = false;
            playAt = float.NegativeInfinity;
        }

        /// <summary>Cosine interpolation between keys, as the storyboard table was computed.</summary>
        public static float Curve(float[] times, float[] values, float t)
        {
            if (t <= times[0])
            { return values[0]; }
            for (int i = 1; i < times.Length; i++)
            {
                if (t <= times[i])
                {
                    float u = (t - times[i - 1]) / (times[i] - times[i - 1]);
                    float k = (1f - (float)Math.Cos(Math.PI * u)) * 0.5f;
                    return values[i - 1] + (values[i] - values[i - 1]) * k;
                }
            }
            return values[values.Length - 1];
        }

        public static float ArrivalScale(float t)
        {
            return Curve(ScaleT, ScaleV, t);
        }

        public static float ArrivalDegrees(float t)
        {
            return Curve(TurnT, TurnV, t);
        }

        public static float ArrivalGlow(float t)
        {
            return Curve(GlowT, GlowV, t);
        }

        public RecruitSignalPose Step(float now, bool busy, bool unseen, bool reduceMotion)
        {
            RecruitSignalPose p = new RecruitSignalPose();
            p.Scale = 1f;
            float t = now - playAt;
            bool playing = played && t < (reduceMotion ? ReducedSeconds : ArrivalSeconds);
            if (queued && !busy && !playing)
            {
                queued = false;
                played = true;
                playAt = now;
                t = 0f;
                playing = true;
            }
            else if (queued && playing)
            {
                // Several arrivals inside one play: the number changes, the glyph does not start again.
                queued = false;
            }
            if (!played)
            { return p; }
            if (playing)
            {
                p.Moving = true;
                if (reduceMotion)
                {
                    p.Glow = 0.9f * (1f - t / ReducedSeconds);
                    return p;
                }
                p.Scale = ArrivalScale(t);
                p.Degrees = ArrivalDegrees(t);
                p.Glow = ArrivalGlow(t);
                return p;
            }
            if (!unseen || reduceMotion || busy)
            { return p; }
            for (int i = 0; i < ReminderAt.Length; i++)
            {
                float r = t - ReminderAt[i];
                if (r >= 0f && r < ReminderSeconds)
                {
                    // One slow nod: up and back, a turn there and back the other way.
                    float u = r / ReminderSeconds;
                    float swell = (float)Math.Sin(Math.PI * u);
                    p.Moving = true;
                    p.Scale = 1f + (ReminderScale - 1f) * swell;
                    p.Degrees = ReminderDegrees * (float)Math.Sin(2.0 * Math.PI * u);
                    p.Glow = ReminderGlow * swell;
                    return p;
                }
            }
            return p;
        }
    }

    /// <summary>Which word a block in the mine gets (storyboard 7.1 frame 3): the cause decides the shape, never one shared sentence.</summary>
    public enum BlockMessageKind
    {
        None,
        /// <summary>My miner's tool is too weak: pickaxe + "강도 N 필요". An upgrade answers it.</summary>
        NeedPower,
        /// <summary>A worker's level is too low: lock + ore + "Lv N". Growing (or hiring) answers it.</summary>
        NeedLevel,
        /// <summary>Stage rules: the ground under the stage's goal: pickaxe + "N스테이지 해금 필요". Unlocking stage N answers it.</summary>
        NeedStage
    }

    public struct BlockMessage
    {
        public BlockMessageKind Kind;
        /// <summary>Mining power or worker level needed.</summary>
        public int Need;
        /// <summary>Tier whose ore stands beside a level block (0 for NeedPower).</summary>
        public int Tier;
    }

    public static class BlockMessageLogic
    {
        /// <summary>
        /// The message for a strike that removed nothing. My miner: the cell's hardness against the tool. A worker: the
        /// level its cell needs (material tier or stratum tier, whichever is higher). Anything else: no message here.
        /// </summary>
        public static BlockMessage Select(GameWorld w, bool player, int hardBlocked, int levelBlocked, long cellX, long cellY)
        {
            BlockMessage m = new BlockMessage();
            byte mat = w.Terrain.GetMaterial(cellX, cellY);
            if (player)
            {
                if (hardBlocked <= 0)
                { return m; }
                if (cellY < w.Rights.FloorCellY && mat != WorldConstants.Air)
                {
                    m.Kind = BlockMessageKind.NeedStage;
                    m.Need = w.StageNumber + 1;
                    return m;
                }
                MaterialDef d = w.Defs.Materials.Get(mat);
                if (d == null || mat == WorldConstants.Air || d.Hardness <= w.Player.Power)
                { return m; }
                m.Kind = BlockMessageKind.NeedPower;
                m.Need = d.Hardness;
                return m;
            }
            if (levelBlocked <= 0 || mat == WorldConstants.Air)
            { return m; }
            ProgressionRules rules = w.Defs.Progression;
            int tier = w.Rights.TierOf(mat);
            if (tier == ProgressionRules.NeverTier)
            { return m; }
            int stratum = w.Rights.StratumTier(cellX, cellY);
            if (stratum != ProgressionRules.NeverTier && stratum > tier)
            {
                tier = stratum;
            }
            if (tier < 1 || tier > rules.MaxTier)
            { return m; }
            m.Kind = BlockMessageKind.NeedLevel;
            m.Tier = tier;
            m.Need = rules.RequiredLevelOfTier(tier);
            return m;
        }
    }
}
