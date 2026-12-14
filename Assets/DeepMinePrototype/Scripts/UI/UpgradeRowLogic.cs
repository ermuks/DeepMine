using System;
using System.Globalization;

namespace DeepMine
{
    /// <summary>
    /// What one upgrade row shows, as numbers: the sheet compares two of these and writes texts only when they differ.
    /// Affordable is exactly UpgradeService.CanBuy, so a row never looks buyable when a click would buy nothing (RV-1).
    /// </summary>
    public struct UpgradeRowView
    {
        public const int Affordable = 0;
        public const int Short = 1;
        /// <summary>Another purchase comes first.</summary>
        public const int Requires = 2;
        public const int Done = 3;
        public const int DepthLocked = 4;
        /// <summary>crew.power: the ore it would speed up needs a worker of a higher level.</summary>
        public const int LevelLocked = 5;
        /// <summary>The next level would change next to nothing in the mine as it is worked now.</summary>
        public const int Marginal = 6;

        public int Level;
        public int State;
        public long Cost;
        /// <summary>HardRockService.PowerRowVersion for the crew.power row, 0 for every other row.</summary>
        public int Version;
        /// <summary>Depth the mine must reach (state DepthLocked).</summary>
        public double NeedDepthMeters;
        /// <summary>The crew.power row's numbers (default for other rows).</summary>
        public PowerRow Power;

        public bool Same(UpgradeRowView o)
        {
            return Level == o.Level && State == o.State && Cost == o.Cost && Version == o.Version;
        }

        /// <summary>A lock stands in for the glyph and the name goes quiet.</summary>
        public bool Locked
        {
            get { return State == Requires || State == DepthLocked || State == LevelLocked || State == Marginal; }
        }
    }

    public static class UpgradeRowLogic
    {
        /// <summary>Rows parted by this much where the data's group changes (variant B: room, no heading).</summary>
        public const float GroupGap = 12f;

        /// <summary>The row whose value is an efficiency on the crew's recent mining, not a table value.</summary>
        public static bool IsPowerRow(UpgradeDef d)
        {
            return d != null && (d.id == HardRockService.PowerId || d.unit == "hard");
        }

        public static UpgradeRowView Read(GameWorld w, UpgradeDef d)
        {
            UpgradeService u = w.Upgrades;
            UpgradeRowView v = new UpgradeRowView();
            v.Level = u.Level(d.id);
            bool maxed = u.IsMaxed(d);
            v.Cost = maxed ? 0 : u.NextCost(d);
            bool power = IsPowerRow(d) && w.HardRock != null;
            if (power)
            {
                v.Version = w.HardRock.PowerRowVersion;
                v.Power = w.HardRock.GetPowerRow();
            }
            if (maxed)
            {
                v.State = UpgradeRowView.Done;
            }
            else if (!u.RequirementMet(d))
            {
                v.State = UpgradeRowView.Requires;
            }
            else if (power && v.Power.State == PowerRow.Done && u.EffectLocked(d))
            {
                // No ore is harder than the tool: a depth to reach would promise a level that is never sold.
                v.State = UpgradeRowView.Done;
            }
            else if (u.DepthLocked(d))
            {
                v.State = UpgradeRowView.DepthLocked;
                v.NeedDepthMeters = u.RequiredDepthMeters(d);
            }
            else if (u.EffectLocked(d))
            {
                v.State = UpgradeRowView.Marginal;
                if (power && v.Power.State == PowerRow.Done)
                {
                    v.State = UpgradeRowView.Done;
                }
                else if (power && v.Power.State == PowerRow.LevelLocked)
                {
                    v.State = UpgradeRowView.LevelLocked;
                }
                else if (power && v.Power.State == PowerRow.DepthLocked)
                {
                    v.State = UpgradeRowView.DepthLocked;
                    v.NeedDepthMeters = v.Power.NeedDepthMeters;
                }
            }
            else
            {
                v.State = u.CanBuy(d) ? UpgradeRowView.Affordable : UpgradeRowView.Short;
            }
            return v;
        }

        /// <summary>"×0.67": a speed on the crew's recent mix (permille, 1000 = ×1).</summary>
        public static string Speed(int permille)
        {
            return "×" + (permille / 1000f).ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>"3/9": the level over the last level sold, never under the level owned.</summary>
        public static string LevelChip(UpgradeService u, UpgradeDef d)
        {
            return u.Level(d.id).ToString(CultureInfo.InvariantCulture) + "/" + u.ShownMaxLevel(d).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>True when a gap goes above this row: its group differs from the row before it in the same list.</summary>
        public static bool GapBefore(UpgradeDef previous, UpgradeDef d)
        {
            if (previous == null || d == null)
            { return false; }
            return !string.Equals(previous.group ?? "", d.group ?? "", StringComparison.Ordinal);
        }

        /// <summary>Gaps in one tab's list: rows of the folded category first (tab 0), then the tab's own, in data order.</summary>
        public static int GapsIn(UpgradeDef[] defs, string category, string folded)
        {
            int gaps = 0;
            UpgradeDef previous = null;
            for (int pass = folded != null ? 0 : 1; pass < 2; pass++)
            {
                string wanted = pass == 0 ? folded : category;
                for (int i = 0; i < defs.Length; i++)
                {
                    if (defs[i].category != wanted)
                    { continue; }
                    if (GapBefore(previous, defs[i]))
                    {
                        gaps++;
                    }
                    previous = defs[i];
                }
            }
            return gaps;
        }
    }

    /// <summary>
    /// The crew ladder of the upgrade sheet (storyboard 7): the six ore tiers, where the crew's best worker stands, which
    /// tier new applicants come from, and what opens the next one. Numbers only; the sheet draws them.
    /// </summary>
    public struct CrewLadderView
    {
        /// <summary>Highest tier a worker on the payroll may mine (0 = nobody hired).</summary>
        public int CrewTier;
        public int CrewBestLevel;
        /// <summary>Tier whose ore the applicants of the unlocked stage may mine.</summary>
        public int RecruitTier;
        /// <summary>Tier that opens the next recruit stage (0 = the last stage is open).</summary>
        public int NextTier;
        public int NextLevel;
        /// <summary>A worker reached NextLevel while employed.</summary>
        public bool Leveled;
        /// <summary>Such a worker carries ore of NextTier now: selling it opens the stage.</summary>
        public bool Carrying;
        /// <summary>The best worker's way from its tier's level to the next tier's (0..100).</summary>
        public int ProgressPercent;

        public bool Same(CrewLadderView o)
        {
            return CrewTier == o.CrewTier && RecruitTier == o.RecruitTier && NextTier == o.NextTier && NextLevel == o.NextLevel
                && Leveled == o.Leveled && Carrying == o.Carrying && ProgressPercent == o.ProgressPercent;
        }
    }

    public static class CrewLadderLogic
    {
        /// <summary>The ore that stands for a tier on the ladder and on a resume (display only).</summary>
        private static readonly string[] TierOre = { "Soil", "Stone", "Coal", "IronOre", "GoldOre", "Obsidian" };

        public static string OreKeyOfTier(int tier)
        {
            return tier >= 1 && tier <= TierOre.Length ? TierOre[tier - 1] : TierOre[0];
        }

        public static MaterialDef OreOfTier(GameDefinitions defs, int tier)
        {
            byte id;
            return defs.Materials.TryIdOf(OreKeyOfTier(tier), out id) ? defs.Materials.Get(id) : null;
        }

        /// <summary>Lowest tier whose sale opens this recruit stage: the ore its applicants start qualified for.</summary>
        public static int TierOfStage(ProgressionRules rules, int stage)
        {
            for (int t = 1; t <= rules.MaxTier; t++)
            {
                if (rules.RecruitStageOfTier(t) >= stage)
                { return t; }
            }
            return rules.MaxTier;
        }

        /// <summary>One pass over the crew, no allocation. Dismissed workers do not count.</summary>
        public static CrewLadderView Read(GameWorld w)
        {
            ProgressionRules rules = w.Defs.Progression;
            CrewLadderView v = new CrewLadderView();
            v.RecruitTier = TierOfStage(rules, w.Recruitment.UnlockedStage);
            int nextTier;
            int nextLevel;
            if (w.NextStageRequirement(out nextTier, out nextLevel))
            {
                v.NextTier = nextTier;
                v.NextLevel = nextLevel;
            }
            System.Collections.Generic.List<WorkerAgent> crew = w.Crew.Workers;
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                if (a.Dismissing)
                { continue; }
                if (a.Level > v.CrewBestLevel)
                {
                    v.CrewBestLevel = a.Level;
                }
                if (v.NextTier <= 0 || a.StartLevel >= v.NextLevel || a.Level < v.NextLevel)
                { continue; }
                v.Leveled = true;
                if (!v.Carrying && Carries(a, rules, v.NextTier))
                {
                    v.Carrying = true;
                }
            }
            v.CrewTier = v.CrewBestLevel > 0 ? rules.TierOfLevel(v.CrewBestLevel) : 0;
            if (v.CrewTier > 0 && v.CrewTier < rules.MaxTier)
            {
                int from = rules.RequiredLevelOfTier(v.CrewTier);
                int to = rules.RequiredLevelOfTier(v.CrewTier + 1);
                v.ProgressPercent = to > from ? Math.Max(0, Math.Min(100, (v.CrewBestLevel - from) * 100 / (to - from))) : 0;
            }
            return v;
        }

        /// <summary>Ore of that tier or a higher one in the backpack: every such sale opens the stage (D9 N11, max rule).</summary>
        private static bool Carries(WorkerAgent a, ProgressionRules rules, int tier)
        {
            long[] counts = a.Backpack != null ? a.Backpack.Counts : null;
            if (counts == null)
            { return false; }
            for (int m = 1; m < counts.Length; m++)
            {
                if (counts[m] <= 0)
                { continue; }
                byte t = rules.TierOf((byte)m);
                if (t != ProgressionRules.NeverTier && t >= tier)
                { return true; }
            }
            return false;
        }
    }
}
