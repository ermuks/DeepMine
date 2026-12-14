using System;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// Loads saves from before worker levels (progression schema 0; D9 N3 policy (b)). Every old worker starts at the level
    /// of the highest material tier the old crew could really mine: hardness up to the crew's power (crew.power plus the
    /// crew tool), with each material's hardness raised where it only lies under harder rock (legacy.hardnessFloor), and
    /// never below the tier of the strata the save had already reached (ground the crew worked in stays minable).
    /// No XP is invented (XP 0, earned 0) and recruiting is left as saved. Saving again stores the levels, so it runs once.
    /// </summary>
    public static class ProgressionMigration
    {
        public const int Schema = 1;
        /// <summary>Last load, for the log and tests.</summary>
        public static int LastFromSchema;
        public static int LastLegacyPower;
        public static int LastStartLevel;
        public static long LastDeepestCells;

        /// <summary>Highest tier whose materials a crew of this power could mine (legacy hardness), at least 1.</summary>
        public static int TierForPower(ProgressionRules rules, int power)
        {
            int best = 1;
            for (int m = 1; m < rules.MaterialCount; m++)
            {
                byte t = rules.TierOf((byte)m);
                if (t == ProgressionRules.NeverTier || t <= best)
                { continue; }
                if (rules.LegacyHardnessOf((byte)m) <= power)
                {
                    best = t;
                }
            }
            return best;
        }

        /// <summary>The level that mines what a crew of this power mined (dev spawns and tests use it as their default).</summary>
        public static int LevelForPower(ProgressionRules rules, int power)
        {
            return rules.RequiredLevelOfTier(TierForPower(rules, power));
        }

        /// <summary>Start level of an old save's workers: the power rule, raised to the strata down to the deepest point reached.</summary>
        public static int LegacyStartLevel(GameWorld w, long deepestCells)
        {
            ProgressionRules rules = w.Defs.Progression;
            int tier = Math.Max(TierForPower(rules, w.CrewLegacyPower()), w.Rights.MaxStratumTierAbove(deepestCells));
            return rules.RequiredLevelOfTier(tier);
        }

        /// <summary>Deepest point an old save shows (cells): mined ground, the miner's deepest point, where anyone stands.</summary>
        public static long DeepestCells(SaveData d)
        {
            long deepest = Math.Max(d.maxMinedDepthCells, CellsBelow(d.maxReachedDepth));
            if (d.player != null)
            {
                deepest = Math.Max(deepest, CellsBelow(-d.player.y));
            }
            if (d.workers != null)
            {
                for (int i = 0; i < d.workers.Count; i++)
                {
                    WorkerSave s = d.workers[i];
                    if (s != null && s.agent != null)
                    {
                        deepest = Math.Max(deepest, CellsBelow(-s.agent.y));
                    }
                }
            }
            return deepest;
        }

        private static long CellsBelow(double depthMeters)
        {
            if (!(depthMeters > 0.0))
            { return 0; }
            return (long)Math.Ceiling(Math.Min(depthMeters, 1e12) * WorldConstants.CellsPerMeter);
        }

        /// <summary>
        /// Called by SaveSystem.Apply after the upgrades are restored and before the workers: restores or derives the
        /// first-sale markers and returns the start level for workers without a saved level (0 for a current save).
        /// </summary>
        public static int Begin(GameWorld w, SaveData d)
        {
            LastFromSchema = d.progression;
            LastLegacyPower = w.CrewLegacyPower();
            LastDeepestCells = 0;
            LastStartLevel = 0;
            if (d.progression >= 1)
            {
                w.Progression.RestoreMarkers(d.tierFirstSoldAt, d.tierFirstQualifiedAt);
                return 0;
            }
            LastDeepestCells = DeepestCells(d);
            int start = LegacyStartLevel(w, LastDeepestCells);
            LastStartLevel = start;
            // Tiers the old crew already worked count as sold before: no "first sale" news replays for them.
            w.Progression.ResetMarkers(w.Defs.Progression.TierOfLevel(start));
            return start;
        }

        /// <summary>Puts one loaded worker's level back, or migrates it (level 0 = written before levels).</summary>
        public static void RestoreWorker(GameWorld w, WorkerAgent a, WorkerSave s, int legacyStart)
        {
            if (s.level > 0)
            {
                w.Progression.Restore(a, s.level, s.xpMilli, s.startLevel, s.earnedXpMilli, s.soldGrams);
                return;
            }
            int start = legacyStart;
            if (start <= 0)
            {
                // A current save with a worker that lost its level (hand-edited or damaged): the same mapping, never Lv1.
                start = LegacyStartLevel(w, Math.Max(w.MaxMinedDepthCells, DeepestCellsOfWorker(s)));
                Debug.LogWarning("[DeepMine] Worker " + s.id + " had no level in a levelled save; migrated to Lv" + start + ".");
            }
            w.Progression.SetHired(a, start);
        }

        private static long DeepestCellsOfWorker(WorkerSave s)
        {
            return s.agent != null ? CellsBelow(-s.agent.y) : 0;
        }
    }
}
