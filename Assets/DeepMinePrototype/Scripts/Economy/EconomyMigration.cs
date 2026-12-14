using System;

namespace DeepMine
{
    /// <summary>
    /// Loads upgrade levels saved before the depth tiers (economy schema 0) into the tiered tracks. Every old value table is
    /// the start of its new, longer table (EconomyTests.NewTracksExtendTheOldValueTables), so a saved level keeps exactly the
    /// value it had: the level number carries over. A level that now belongs to a deeper tier than the save has reached is
    /// kept (it was paid for; only further levels wait for the depth) and counted. Old saves owe no upkeep.
    /// </summary>
    public static class EconomyMigration
    {
        public const int Schema = 1;
        /// <summary>Levels kept above the tier of the depth reached in the last migrated save (for the log and tests).</summary>
        public static int LastAboveTier;
        public static int LastFromSchema;

        public static void Apply(GameWorld w, int fromSchema)
        {
            LastFromSchema = fromSchema;
            LastAboveTier = CountAboveTier(w);
        }

        /// <summary>Levels owned beyond what the reached depth's tiers allow (tracks with depth zones only).</summary>
        public static int CountAboveTier(GameWorld w)
        {
            int zone = UpgradeService.ZoneIndexAt(w.Defs.Zones, w.ReachedDepthMeters);
            int n = 0;
            for (int i = 0; i < w.Defs.Upgrades.Length; i++)
            {
                UpgradeDef d = w.Defs.Upgrades[i];
                if (d.zones == null)
                { continue; }
                int l = Math.Min(w.Upgrades.Level(d.id), d.zones.Length);
                for (int k = 0; k < l; k++)
                {
                    if (d.zones[k] > zone)
                    {
                        n++;
                    }
                }
            }
            return n;
        }
    }
}
