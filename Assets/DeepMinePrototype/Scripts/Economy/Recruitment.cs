using System;
using System.Collections.Generic;
using System.IO;

namespace DeepMine
{
    /// <summary>
    /// A received application. Stats and flavour fields are rolled once at arrival and stored (saved verbatim),
    /// so reloading never re-rolls. Flavour fields (name, age, school, family, look) are independent from stats and
    /// never affect performance or cost. The level and stage are fixed at generation too (design wp3_recruit.md 3.1).
    /// </summary>
    [Serializable]
    public sealed class Resume
    {
        public int serial;
        public int surname;
        public int givenName;
        public int age;
        public int variant;
        public float hue;
        public int school;
        public int major;
        public int hobby;
        public int skill;
        public int family;
        public int previousJob;
        public int motivation;
        public float mineRate;
        public float moveKmh;
        public float maxStamina;
        public double receivedAt;
        public bool onHold;
        /// <summary>Level fixed when the resume was generated; 0 = written before levels (reads as Lv1, never re-rolled).</summary>
        public int level;
        /// <summary>Recruit stage it was generated in; 0 = written before stages (stage 1).</summary>
        public int stage;
        /// <summary>The player has looked at it. Only seen, unkept resumes may be pushed out of a full queue (D9 N10).</summary>
        public bool seen;

        public string Name(ResumeTextData t, bool korean)
        {
            if (t == null || t.surnames == null || t.givenNames == null)
            { return "#" + serial; }
            string s = t.surnames.Get(surname, korean);
            string g = t.givenNames.Get(givenName, korean);
            return korean ? s + g : g + " " + s;
        }

        public float MoveSpeedMps
        {
            get { return moveKmh / 3.6f; }
        }

        /// <summary>The level a hire starts at. Old resumes read as level 1: what the old build really gave them.</summary>
        public int Level
        {
            get { return level > 0 ? level : RecruitmentService.FirstStageLevel; }
        }

        public int Stage
        {
            get { return stage > 0 ? stage : 1; }
        }

        public bool Seen
        {
            get { return seen; }
        }
    }

    /// <summary>Level range of one recruit stage (stage k = the tier whose qualified sale opens it).</summary>
    [Serializable]
    public sealed class RecruitStageDef
    {
        public int stage;
        public int minLevel;
        public int maxLevel;
    }

    /// <summary>Structural queue state for the rail badge (storyboard 4.2): independent of the arrival time.</summary>
    public enum ResumeQueueState
    {
        /// <summary>Hiring not bought yet.</summary>
        Locked,
        /// <summary>Fewer resumes than the queue holds.</summary>
        Open,
        /// <summary>Full, and a seen unkept resume will make room for the next arrival.</summary>
        FullEvictable,
        /// <summary>Full of unseen or kept resumes: arrivals stop until the player frees a place.</summary>
        Stopped
    }

    /// <summary>
    /// Resumes arrive only after the hiring feature is unlocked (first one immediately), then every interval.
    /// No fixed crew cap: the player decides with hire cost, available work and hauling efficiency.
    /// New resumes come from the highest recruit stage unlocked so far; a worker's qualified sale raises it (D9 N11).
    /// </summary>
    public sealed class RecruitmentService
    {
        /// <summary>Stage 1 hires start at this fixed level (spec 4: never a 1~9 roll that skips the first growth).</summary>
        public const int FirstStageLevel = 1;
        /// <summary>Width of the last stage's range: the last tier has no next required level to stop below.</summary>
        public const int LastStageWidth = 10;
        /// <summary>The level whose experience doubles the fee at weight 1000 (design 5.2).</summary>
        public const int HireCostReferenceLevel = 10;
        /// <summary>
        /// 0 until the director, the runners and the recruit panel price each resume with GameWorld.HireCostOf (critique H1/H2):
        /// every price is then the level-1 price they already show and budget. WP6 raises it after measuring.
        /// </summary>
        public const int DefaultHireLevelCostWeightPermille = 0;
        /// <summary>An open resume sheet holds arrivals this long after its last renewal (sim seconds).</summary>
        public const double HoldLeaseSeconds = 2.0;
        /// <summary>StageUnlockedAt of a stage that is unlocked without a qualified-sale marker (a saved stage).</summary>
        public const double UnlockTimeUnknown = -2.0;
        /// <summary>Hash stream of the level roll; stats use 1 and flavour 2, so a serial keeps its stats in every stage.</summary>
        private const long LevelStream = 3;

        private readonly GameDefinitions defs;
        private readonly ulong worldSeed;
        private readonly int[] stageMin;
        private readonly int[] stageMax;
        private int unlockedStage = 1;
        private int weightPermille;
        private double heldUntil = double.NegativeInfinity;
        private bool blocked;
        private double blockedSince;
        private double blockedTotal;
        private bool seenWhileBlocked;
        public readonly List<Resume> Pending = new List<Resume>();
        public bool Unlocked;
        public double NextResumeAt = double.MaxValue;
        public int Serial;
        public int HiredCount;
        public float TestTimeScale = 1f;
        /// <summary>Recruit stages in the table (stage 1..StageCount).</summary>
        public readonly int StageCount;
        /// <summary>Resumes pushed out of the full queue since the player last acknowledged the count (saved).</summary>
        public int EvictedSinceAck;

        public event Action<Resume> ResumeArrived;
        /// <summary>The unlocked stage rose (from, to); once per raise, skips included.</summary>
        public event Action<int, int> StageUnlocked;
        public event Action<Resume> ResumeSeen;
        /// <summary>A seen, unkept resume left the full queue to make room for an arrival.</summary>
        public event Action<Resume> ResumeEvicted;
        /// <summary>An arrival came due with the queue stopped (true), or the stop ended (false).</summary>
        public event Action<bool> BlockedChanged;

        public RecruitmentService(GameDefinitions defs, ulong worldSeed)
            : this(defs, worldSeed, null, DefaultHireLevelCostWeightPermille)
        {
        }

        /// <summary>stages null = the table derived from the progression tiers (RecruitmentData has no table yet, design A1).</summary>
        public RecruitmentService(GameDefinitions defs, ulong worldSeed, RecruitStageDef[] stages, int hireLevelCostWeightPermille)
        {
            this.defs = defs;
            this.worldSeed = worldSeed;
            RecruitStageDef[] table = stages ?? DefaultStages(defs.Progression);
            StageCount = Validate(table, defs.Progression);
            stageMin = new int[StageCount + 1];
            stageMax = new int[StageCount + 1];
            for (int i = 0; i < table.Length; i++)
            {
                stageMin[table[i].stage] = table[i].minLevel;
                stageMax[table[i].stage] = table[i].maxLevel;
            }
            HireLevelCostWeightPermille = hireLevelCostWeightPermille;
        }

        /// <summary>Spec 4 table from the tiers: stage 1 = FirstStageLevel, stage k = its tier's levels below the next tier.</summary>
        public static RecruitStageDef[] DefaultStages(ProgressionRules rules)
        {
            int count = 1;
            for (int t = 1; t <= rules.MaxTier; t++)
            {
                count = Math.Max(count, rules.RecruitStageOfTier(t));
            }
            RecruitStageDef[] s = new RecruitStageDef[count];
            for (int k = 1; k <= count; k++)
            {
                RecruitStageDef d = new RecruitStageDef();
                d.stage = k;
                if (k == 1)
                {
                    d.minLevel = FirstStageLevel;
                    d.maxLevel = FirstStageLevel;
                }
                else
                {
                    int tier = 0;
                    for (int t = rules.MaxTier; t >= 1; t--)
                    {
                        if (rules.RecruitStageOfTier(t) == k)
                        {
                            tier = t;
                        }
                    }
                    // A stage no tier opens keeps an empty range: Validate rejects it.
                    d.minLevel = tier > 0 ? rules.RequiredLevelOfTier(tier) : 0;
                    d.maxLevel = tier <= 0 ? -1 : (tier < rules.MaxTier ? rules.RequiredLevelOfTier(tier + 1) - 1 : d.minLevel + LastStageWidth - 1);
                    d.maxLevel = Math.Min(d.maxLevel, rules.MaxLevel);
                }
                s[k - 1] = d;
            }
            return s;
        }

        /// <summary>
        /// Throws on a table that could deadlock or mislead: every range lies inside the tier that opens its stage, so no
        /// resume starts already qualified for the next stage and every hire can still open it by growing (design 4.1).
        /// </summary>
        public static int Validate(RecruitStageDef[] table, ProgressionRules rules)
        {
            if (table == null || table.Length == 0)
            {
                throw new InvalidDataException("Recruit stages: the table is empty.");
            }
            int needed = 1;
            for (int t = 1; t <= rules.MaxTier; t++)
            {
                needed = Math.Max(needed, rules.RecruitStageOfTier(t));
            }
            if (table.Length < needed)
            {
                throw new InvalidDataException("Recruit stages: " + table.Length + " stages, the tiers open up to stage " + needed + ".");
            }
            int lastMin = 0;
            for (int i = 0; i < table.Length; i++)
            {
                RecruitStageDef d = table[i];
                if (d == null || d.stage != i + 1)
                {
                    throw new InvalidDataException("Recruit stages: entry " + i + " must be stage " + (i + 1) + ".");
                }
                if (d.minLevel < 1 || d.maxLevel < d.minLevel || d.maxLevel > rules.MaxLevel)
                {
                    throw new InvalidDataException("Recruit stage " + d.stage + ": bad range " + d.minLevel + ".." + d.maxLevel + ".");
                }
                if (d.stage == 1 && d.minLevel != d.maxLevel)
                {
                    throw new InvalidDataException("Recruit stage 1 starts at one fixed level (spec 4), not " + d.minLevel + ".." + d.maxLevel + ".");
                }
                if (d.minLevel <= lastMin)
                {
                    throw new InvalidDataException("Recruit stage " + d.stage + ": ranges must rise with the stage.");
                }
                lastMin = d.minLevel;
                int tier = rules.TierOfLevel(d.minLevel);
                if (rules.TierOfLevel(d.maxLevel) != tier || rules.RecruitStageOfTier(tier) != d.stage)
                {
                    throw new InvalidDataException("Recruit stage " + d.stage + ": " + d.minLevel + ".." + d.maxLevel + " must lie inside the tier that opens this stage.");
                }
            }
            return table.Length;
        }

        /// <summary>Fee weight of the resume level (permille of the fee per Cum(level)/Cum(10)); never negative.</summary>
        public int HireLevelCostWeightPermille
        {
            get { return weightPermille; }
            set
            {
                if (value < 0)
                {
                    throw new InvalidDataException("Hire level cost weight must not be negative (a higher level would cost less).");
                }
                weightPermille = value;
            }
        }

        /// <summary>Highest recruit stage unlocked (1..StageCount); never goes down.</summary>
        public int UnlockedStage
        {
            get { return unlockedStage; }
        }

        /// <summary>An arrival is due and nothing may be pushed out (metric queue_blocked; not saved).</summary>
        public bool Blocked
        {
            get { return blocked; }
        }

        public float IntervalSeconds(float rateMultiplier)
        {
            return Math.Max(5f, defs.Recruitment.baseIntervalSeconds * Math.Max(0.05f, rateMultiplier));
        }

        public void Unlock(double now)
        {
            if (Unlocked)
            { return; }
            Unlocked = true;
            NextResumeAt = defs.Recruitment.firstResumeImmediately ? now : now + IntervalSeconds(1f);
        }

        /// <summary>
        /// At most one arrival per call, never a burst for the time the queue was stopped. A full queue pushes out the lowest
        /// seen unkept resume, or stops (no silent loss of unseen resumes, D9 N10). O(1) until an arrival is due, then O(queue).
        /// </summary>
        public void Tick(double now, float rateMultiplier, int talentLevel)
        {
            if (!Unlocked)
            { return; }
            if (now < NextResumeAt)
            { return; }
            if (Pending.Count >= defs.Recruitment.maxPendingResumes)
            {
                int victim = EvictionIndex();
                if (victim < 0)
                {
                    // Every resume is unseen or kept: the due arrival waits (NextResumeAt stays past) until a place frees.
                    SetBlocked(true, now);
                    return;
                }
                if (blocked && seenWhileBlocked)
                {
                    // Freed only because the player looked at a resume: it stays one more interval (critique M1).
                    SetBlocked(false, now);
                    NextResumeAt = now + IntervalSeconds(rateMultiplier) / Math.Max(0.01f, TestTimeScale);
                    return;
                }
                SetBlocked(false, now);
                if (ArrivalsHeld(now))
                {
                    // The open sheet keeps its list (R1-M2): the arrival waits at 00:00 for the sheet to close.
                    return;
                }
                Resume gone = Pending[victim];
                Pending.RemoveAt(victim);
                EvictedSinceAck++;
                if (ResumeEvicted != null)
                {
                    ResumeEvicted(gone);
                }
            }
            SetBlocked(false, now);
            Resume r = Generate(++Serial, talentLevel, now, unlockedStage);
            Pending.Add(r);
            NextResumeAt = now + IntervalSeconds(rateMultiplier) / Math.Max(0.01f, TestTimeScale);
            if (ResumeArrived != null)
            {
                ResumeArrived(r);
            }
        }

        private void SetBlocked(bool on, double now)
        {
            if (on == blocked)
            { return; }
            blocked = on;
            if (on)
            {
                blockedSince = now;
            }
            else
            {
                blockedTotal += Math.Max(0.0, now - blockedSince);
                seenWhileBlocked = false;
            }
            if (BlockedChanged != null)
            {
                BlockedChanged(on);
            }
        }

        /// <summary>Time the queue has spent blocked (this run only; not saved).</summary>
        public double BlockedSeconds(double now)
        {
            return blockedTotal + (blocked ? Math.Max(0.0, now - blockedSince) : 0.0);
        }

        public long HireCost(int crewCount)
        {
            var data = defs.Recruitment;
            var stage = defs.Balance.stage;
            bool campaign = stage != null && stage.enabled;
            int growth = campaign ? data.stageHireCostGrowthPermille : data.hireCostGrowthPermille;
            double c = data.hireBaseCostCents * Math.Pow(growth / 1000.0, Math.Max(0, crewCount));
            // Keep the opening team affordable. Starting with the fifth miner
            // each further contract raises the base fee by another 6% compounded.
            if (campaign && crewCount >= 4) c *= Math.Pow(1.06, crewCount - 3);
            if (c > long.MaxValue / 2)
            { return long.MaxValue / 2; }
            return (long)Math.Round(c);
        }

        private static float Shifted(float min, float max, float shift, DeterministicRandom rng)
        {
            float span = max - min;
            float lo = min + span * shift;
            float hi = max + span * shift;
            return rng.Range(lo, hi);
        }

        /// <summary>A stage-1 resume (level 1): deterministic from (world seed, serial, talent level).</summary>
        public Resume Generate(int serial, int talentLevel, double now)
        {
            return Generate(serial, talentLevel, now, 1);
        }

        /// <summary>
        /// Deterministic from (world seed, serial, talent level, stage). Stats are rolled independently of flavour, and the
        /// level from a third stream, so the stage changes nothing but the level.
        /// </summary>
        public Resume Generate(int serial, int talentLevel, double now, int stage)
        {
            RecruitmentData rd = defs.Recruitment;
            DeterministicRandom stats = new DeterministicRandom(DMath.Hash2(serial, 1, worldSeed));
            DeterministicRandom flavor = new DeterministicRandom(DMath.Hash2(serial, 2, worldSeed));
            float shift = rd.talentShiftPerLevel * Math.Max(0, talentLevel);
            Resume r = new Resume();
            r.serial = serial;
            r.receivedAt = now;
            r.mineRate = (float)Math.Round(Shifted(rd.mineRateMin, rd.mineRateMax, shift, stats), 2);
            r.moveKmh = (float)Math.Round(Shifted(rd.moveKmhMin, rd.moveKmhMax, shift, stats), 1);
            r.maxStamina = (float)Math.Round(Shifted(rd.staminaMin, rd.staminaMax, shift, stats));
            ResumeTextData t = defs.ResumeText;
            r.surname = flavor.Range(0, Math.Max(1, t.surnames != null ? t.surnames.Count : 1));
            r.givenName = flavor.Range(0, Math.Max(1, t.givenNames != null ? t.givenNames.Count : 1));
            r.age = flavor.Range(rd.ageMin, rd.ageMax + 1);
            r.variant = flavor.Range(1, 7);
            r.hue = flavor.Range(-0.08f, 0.08f);
            r.school = flavor.Range(0, Math.Max(1, t.schools != null ? t.schools.Count : 1));
            r.major = flavor.Range(0, Math.Max(1, t.majors != null ? t.majors.Count : 1));
            r.hobby = flavor.Range(0, Math.Max(1, t.hobbies != null ? t.hobbies.Count : 1));
            r.skill = flavor.Range(0, Math.Max(1, t.skills != null ? t.skills.Count : 1));
            r.family = flavor.Range(0, Math.Max(1, t.families != null ? t.families.Count : 1));
            r.previousJob = flavor.Range(0, Math.Max(1, t.previousJobs != null ? t.previousJobs.Count : 1));
            r.motivation = flavor.Range(0, Math.Max(1, t.motivations != null ? t.motivations.Count : 1));
            int k = ClampStage(stage);
            r.stage = k;
            r.level = RollLevel(serial, k);
            return r;
        }

        private int RollLevel(int serial, int stage)
        {
            int min = stageMin[stage];
            int max = stageMax[stage];
            if (max <= min)
            { return min; }
            DeterministicRandom rng = new DeterministicRandom(DMath.Hash2(serial, LevelStream, worldSeed));
            return rng.Range(min, max + 1);
        }

        /// <summary>Stage rules: a fresh pile of exactly count resumes for the screen between digs (the old pile is gone).</summary>
        public void FillStage(int count, int talentLevel, double now)
        {
            Unlocked = true;
            Pending.Clear();
            for (int i = 0; i < count; i++)
            {
                Pending.Add(Generate(++Serial, talentLevel, now, 1));
            }
        }

        public void Remove(Resume r)
        {
            Pending.Remove(r);
        }

        private int ClampStage(int stage)
        {
            return stage < 1 ? 1 : (stage > StageCount ? StageCount : stage);
        }

        public int LevelMin(int stage)
        {
            return stageMin[ClampStage(stage)];
        }

        public int LevelMax(int stage)
        {
            return stageMax[ClampStage(stage)];
        }

        /// <summary>Mining tier a hire of this resume gets: computed from the level, never stored (shown = real).</summary>
        public int TierOf(Resume r)
        {
            return defs.Progression.TierOfLevel(r != null ? r.Level : FirstStageLevel);
        }

        /// <summary>
        /// Raises the unlocked stage to this one (D9 N11: max, skips allowed, never lowered). Returns true and raises
        /// StageUnlocked once when it rose. The next arrival comes now, so the new range shows without waiting out the
        /// current interval (critique M2; at most once per stage).
        /// </summary>
        public bool RaiseStage(int stage, double now)
        {
            int k = ClampStage(stage);
            if (k <= unlockedStage)
            { return false; }
            int from = unlockedStage;
            unlockedStage = k;
            if (Unlocked && NextResumeAt > now)
            {
                NextResumeAt = now;
            }
            if (StageUnlocked != null)
            {
                StageUnlocked(from, k);
            }
            return true;
        }

        /// <summary>
        /// Load only: the saved stage, raised to what the qualified-sale markers prove; no event. Clears the per-run queue
        /// state (stop, hold), which is not saved.
        /// </summary>
        public void RestoreStage(int savedStage, int markerStage)
        {
            unlockedStage = Math.Max(ClampStage(savedStage), ClampStage(markerStage));
            blocked = false;
            blockedTotal = 0.0;
            seenWhileBlocked = false;
            heldUntil = double.NegativeInfinity;
        }

        /// <summary>The player looked at a pending resume: true the first time (raises ResumeSeen), false after (idempotent).</summary>
        public bool MarkSeen(Resume r)
        {
            if (r == null || r.seen)
            { return false; }
            if (!Pending.Contains(r))
            { return false; }
            r.seen = true;
            if (blocked)
            {
                seenWhileBlocked = true;
            }
            if (ResumeSeen != null)
            {
                ResumeSeen(r);
            }
            return true;
        }

        public int UnseenCount()
        {
            int n = 0;
            for (int i = 0; i < Pending.Count; i++)
            {
                if (Pending[i] != null && !Pending[i].seen)
                {
                    n++;
                }
            }
            return n;
        }

        /// <summary>The resume the next arrival into a full queue pushes out, or null (nothing seen and unkept).</summary>
        public Resume EvictionCandidate()
        {
            int i = EvictionIndex();
            return i < 0 ? null : Pending[i];
        }

        /// <summary>Lowest stage, then oldest, then smallest serial; equal keys keep the earlier list position (critique L1).</summary>
        private int EvictionIndex()
        {
            int best = -1;
            for (int i = 0; i < Pending.Count; i++)
            {
                Resume r = Pending[i];
                if (r == null || !r.seen || r.onHold)
                { continue; }
                if (best < 0 || EvictsBefore(r, Pending[best]))
                {
                    best = i;
                }
            }
            return best;
        }

        private static bool EvictsBefore(Resume a, Resume b)
        {
            if (a.Stage != b.Stage)
            { return a.Stage < b.Stage; }
            if (a.receivedAt != b.receivedAt)
            { return a.receivedAt < b.receivedAt; }
            return a.serial < b.serial;
        }

        public void AcknowledgeEvictions()
        {
            EvictedSinceAck = 0;
        }

        public ResumeQueueState QueueState()
        {
            if (!Unlocked)
            { return ResumeQueueState.Locked; }
            if (Pending.Count < defs.Recruitment.maxPendingResumes)
            { return ResumeQueueState.Open; }
            return EvictionIndex() >= 0 ? ResumeQueueState.FullEvictable : ResumeQueueState.Stopped;
        }

        /// <summary>The open resume sheet renews this every frame: a missed close call ends the hold by itself after the lease.</summary>
        public void HoldArrivals(double now)
        {
            heldUntil = now + HoldLeaseSeconds;
        }

        public void ReleaseArrivals()
        {
            heldUntil = double.NegativeInfinity;
        }

        /// <summary>A full queue does not change while the sheet is open (arrivals into free places still come).</summary>
        public bool ArrivalsHeld(double now)
        {
            return now <= heldUntil;
        }
    }
}
