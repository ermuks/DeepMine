using System;

namespace DeepMine
{
    /// <summary>Why the last Hire call returned null (None after a hire).</summary>
    public enum HireRefusal
    {
        None,
        NotPending,
        NoRoom,
        CannotAfford,
        /// <summary>The price the caller showed is no longer the price (the crew changed): nothing was paid.</summary>
        PriceChanged
    }

    /// <summary>What hiring a resume gives (value type): the same numbers the hired worker gets, and the price charged.</summary>
    public struct HirePreview
    {
        public int Level;
        public int Tier;
        public float MineRate;
        public float WalkSpeedMps;
        public float ClimbSpeedMps;
        public float MaxStamina;
        public long BackpackGrams;
        public long CostCents;
    }

    public sealed partial class GameWorld
    {
        /// <summary>Hiring fee (grows with the crew) plus the new worker's equipment: hireGearPermille of the crew gear's per-earner price.</summary>
        public long CurrentHireCost => HireCostAtLevel(1);

        /// <summary>Crew size limit (Balance maxWorkers).</summary>
        public int MaxWorkers
        {
            get { return Math.Max(1, Defs.Balance.maxWorkers); }
        }

        /// <summary>
        /// How many more workers may be hired now: room under MaxWorkers (replacing frees the replaced worker's place), and
        /// under stage rules no more than the hires left in this round.
        /// </summary>
        public int WorkerRoom(WorkerAgent replacing)
        {
            int active = Crew.ActiveCount;
            if (replacing != null && !replacing.Dismissing)
            {
                active--;
            }
            int room = Math.Max(0, MaxWorkers - active);
            return Math.Min(room, HiresLeftThisRound);
        }

        /// <summary>
        /// The one price of a resume, shown and charged (design 5.2): fee x (1 + w x Cum(level) / Cum(10)) + gear. Level 1
        /// (and weight 0) is exactly CurrentHireCost. The gear part is the new worker's kit, not experience: not weighted.
        /// </summary>
        public long HireCostOf(Resume r)
        {
            return HireCostAtLevel(r != null ? r.Level : RecruitmentService.FirstStageLevel);
        }

        /// <summary>What a resume of this level costs now (the investor keeps this much back while a lane waits for the level).</summary>
        public long HireCostAtLevel(int level)
        {
            return HireCostAtLevel(level, HiringIndex);
        }

        // A dismissal must not reset the increasing campaign price. Earlier saves
        // and scripted crews may have fewer recorded arrivals than actual miners.
        public int HiringIndex => StageRules ? Math.Max(Recruitment.HiredCount, Crew.Count) : Crew.Count;

        /// <summary>Use HiringIndex + the number already quoted in this batch.</summary>
        public long HireCostAtLevel(int level, int crewCount)
        {
            int weight = Recruitment.HireLevelCostWeightPermille;
            long fee = Recruitment.HireCost(crewCount);
            int gear = Defs.Recruitment.hireGearPermille;
            bool plain = level <= 1 || weight <= 0;
            if (plain && gear <= 0)
            { return HireAfterSeal(fee); }
            double c = fee + (gear > 0 ? (double)Upgrades.GearCentsPerEarner * gear / 1000.0 : 0.0);
            if (!plain)
            {
                ProgressionRules rules = Defs.Progression;
                double experience = (double)rules.CumulativeXpMilli(level) / rules.CumulativeXpMilli(RecruitmentService.HireCostReferenceLevel);
                c += fee * (weight / 1000.0) * experience;
            }
            return HireAfterSeal(EconomyPrice.RoundCents(c));
        }

        /// <summary>Level, tier, stats and price a hire of this resume gets now (no allocation).</summary>
        public HirePreview PreviewHire(Resume r)
        {
            HirePreview p = WorkerStatsOf(r);
            p.Level = Math.Max(1, Math.Min(Defs.Progression.MaxLevel, r.Level));
            p.Tier = Defs.Progression.TierOfLevel(p.Level);
            p.CostCents = HireCostOf(r);
            return p;
        }

        /// <summary>Why the last Hire returned null; None after a hire.</summary>
        public HireRefusal LastHireRefusal;

        public WorkerAgent Hire(Resume r)
        {
            return Hire(r, null);
        }

        /// <summary>Hires a pending resume at HireCostOf. replacing: the worker who will be dismissed for it (allowed at the crew limit).</summary>
        public WorkerAgent Hire(Resume r, WorkerAgent replacing)
        {
            return HireChecked(r, replacing, false, 0);
        }

        /// <summary>
        /// The player's hire: refused (PriceChanged, nothing paid) when shownCostCents is not the price any more, so the
        /// charge is always the number the player saw (N15-3: the crew can change between showing and clicking).
        /// </summary>
        public WorkerAgent Hire(Resume r, WorkerAgent replacing, long shownCostCents)
        {
            return HireChecked(r, replacing, true, shownCostCents);
        }

        private WorkerAgent HireChecked(Resume r, WorkerAgent replacing, bool checkShown, long shownCostCents)
        {
            if (!Recruitment.Pending.Contains(r))
            {
                LastHireRefusal = HireRefusal.NotPending;
                return null;
            }
            if (WorkerRoom(replacing) <= 0)
            {
                LastHireRefusal = HireRefusal.NoRoom;
                return null;
            }
            long cost = HireCostOf(r);
            if (checkShown && cost != shownCostCents)
            {
                LastHireRefusal = HireRefusal.PriceChanged;
                return null;
            }
            if (!Wallet.TrySpend(cost, SpendKind.Hire))
            {
                LastHireRefusal = HireRefusal.CannotAfford;
                return null;
            }
            LastHireRefusal = HireRefusal.None;
            Recruitment.Remove(r);
            return WelcomeHire(r);
        }

        // The same onboarding and save identity for legacy applicants and
        // depot workers. A crate has already been paid for, so no hire fee.
        private WorkerAgent WelcomeHire(Resume r)
        {
            Recruitment.HiredCount++;
            if (StageRules)
            {
                HiresThisRound++;
            }
            // Spawn starts the worker at the resume's level with no XP of its own (CrewManager.Spawn -> SetHired).
            WorkerAgent a = Crew.Spawn(r, 0);
            PlaceAtHQ(a);
            a.LastSurfaceTime = Clock.SimTime;
            // The lobby shows the hires beside the player. Do not also draw them
            // stacked at HQ until the next departure brings the whole crew out.
            if (ContinuousMining) StartNewEmployee(a);
            else if (StageRules && StagePhase == StagePhase.Hub) a.StageHidden = true;
            Dialogue.InjectEvent("new_hire", a);
            return a;
        }

        /// <summary>Highest recruit stage the qualified-sale markers prove (1 if none): the load check of the saved stage.</summary>
        public int StageOfQualifiedSales()
        {
            ProgressionRules rules = Defs.Progression;
            int stage = 1;
            for (int t = 1; t <= rules.MaxTier && t <= Progression.TierFirstQualifiedAt.Length; t++)
            {
                if (Progression.TierFirstQualifiedAt[t - 1] >= 0.0)
                {
                    stage = Math.Max(stage, rules.RecruitStageOfTier(t));
                }
            }
            return stage;
        }

        /// <summary>
        /// Game time this stage opened, derived from the qualified-sale markers (D11 L8: the one record of unlock times).
        /// Stage 1: 0. Not unlocked: -1. Unlocked by a saved stage without a marker: RecruitmentService.UnlockTimeUnknown.
        /// </summary>
        public double StageUnlockedAt(int stage)
        {
            if (stage <= 1)
            { return 0.0; }
            if (stage > Recruitment.UnlockedStage)
            { return Progression.NotYet; }
            ProgressionRules rules = Defs.Progression;
            double best = -1.0;
            for (int t = 1; t <= rules.MaxTier && t <= Progression.TierFirstQualifiedAt.Length; t++)
            {
                double q = Progression.TierFirstQualifiedAt[t - 1];
                if (q >= 0.0 && rules.RecruitStageOfTier(t) >= stage && (best < 0.0 || q < best))
                {
                    best = q;
                }
            }
            return best >= 0.0 ? best : RecruitmentService.UnlockTimeUnknown;
        }

        /// <summary>What opens the next recruit stage: a worker who reaches requiredLevel while employed sells tier ore. False at the last stage.</summary>
        public bool NextStageRequirement(out int tier, out int requiredLevel)
        {
            tier = 0;
            requiredLevel = 0;
            int next = Recruitment.UnlockedStage + 1;
            if (next > Recruitment.StageCount)
            { return false; }
            ProgressionRules rules = Defs.Progression;
            for (int t = 1; t <= rules.MaxTier; t++)
            {
                if (rules.RecruitStageOfTier(t) >= next)
                {
                    tier = t;
                    requiredLevel = rules.RequiredLevelOfTier(t);
                    return true;
                }
            }
            return false;
        }
    }
}
