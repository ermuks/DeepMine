using System;

namespace DeepMine
{
    /// <summary>
    /// Development helpers for tests, benchmarks and screenshots. Anything that edits the world directly marks
    /// DevToolsUsed (shown on the goal screen). Normal play never calls these.
    /// </summary>
    public static class DebugWorldTools
    {
        /// <summary>Turns a rectangle (meters, inclusive-exclusive) into air without paying anything.</summary>
        public static long Carve(GameWorld w, double x0, double y0, double x1, double y1)
        {
            w.DevToolsUsed = true;
            long cx0 = DMath.CellOfMeters(Math.Min(x0, x1));
            long cx1 = DMath.CellOfMeters(Math.Max(x0, x1)) - 1;
            long cy0 = DMath.CellOfMeters(Math.Min(y0, y1));
            long cy1 = Math.Min(-1, DMath.CellOfMeters(Math.Max(y0, y1)) - 1);
            long removed = 0;
            w.Terrain.BeginBatch();
            try
            {
                for (int ccy = (int)(cy0 >> WorldConstants.ChunkShift); ccy <= (int)(cy1 >> WorldConstants.ChunkShift); ccy++)
                {
                    for (int ccx = (int)(cx0 >> WorldConstants.ChunkShift); ccx <= (int)(cx1 >> WorldConstants.ChunkShift); ccx++)
                    {
                        ChunkCoord c = new ChunkCoord(ccx, ccy);
                        long ox = c.OriginCellX;
                        long oy = c.OriginCellY;
                        if (cx0 <= ox && cx1 >= ox + WorldConstants.ChunkMask && cy0 <= oy && cy1 >= oy + WorldConstants.ChunkMask)
                        {
                            TerrainChunk ch = w.Terrain.EnsureLoaded(c);
                            removed += ch.SolidCount;
                            w.Terrain.ClearChunk(ch);
                            continue;
                        }
                        long sx0 = Math.Max(cx0, ox);
                        long sx1 = Math.Min(cx1, ox + WorldConstants.ChunkMask);
                        long sy0 = Math.Max(cy0, oy);
                        long sy1 = Math.Min(cy1, oy + WorldConstants.ChunkMask);
                        for (long y = sy0; y <= sy1; y++)
                        {
                            for (long x = sx0; x <= sx1; x++)
                            {
                                if (w.Terrain.RemoveCell(x, y) != WorldConstants.Air)
                                {
                                    removed++;
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                w.Terrain.EndBatch();
            }
            w.Paths.ClearCache();
            return removed;
        }

        public static void UnlockAll(GameWorld w, int level)
        {
            w.DevToolsUsed = true;
            for (int i = 0; i < w.Defs.Upgrades.Length; i++)
            {
                UpgradeDef d = w.Defs.Upgrades[i];
                if (d.category == "Automation")
                {
                    // Automation changes what the crew does: benchmarks and test mines keep the crew on its own rules.
                    continue;
                }
                w.Upgrades.SetLevel(d.id, Math.Min(level, UpgradeService.MaxLevel(d)));
            }
            w.ApplyAllStats();
        }

        /// <summary>
        /// Buys the next level of an upgrade for a script, after what the upgrade web asks for first (each bought and paid
        /// like the player would). False if the last purchase did not go through.
        /// </summary>
        public static bool BuyWithChain(GameWorld w, string id)
        {
            return BuyWithChain(w, id, 0);
        }

        private static bool BuyWithChain(GameWorld w, string id, int depth)
        {
            UpgradeDef d = w.Defs.GetUpgrade(id);
            if (d == null)
            { return false; }
            // What the web asks for first, one level at a time: "requires", a parent, the needs of the next level's tile.
            string need;
            int needLevel;
            int guard = 0;
            while (depth < 16 && guard++ < 512 && w.Upgrades.FirstUnmet(d, out need, out needLevel))
            {
                int before = w.Upgrades.Level(need);
                if (!BuyWithChain(w, need, depth + 1) || w.Upgrades.Level(need) == before)
                { break; }
            }
            return w.Upgrades.TryBuy(id);
        }

        /// <summary>
        /// Hires a worker from a freshly generated resume without cost (benchmarks / dev). Its level mines what the crew's
        /// tool power mined before levels: tests and benchmarks were written for a crew that shares one power.
        /// </summary>
        public static WorkerAgent SpawnWorker(GameWorld w, double footX, double footY)
        {
            return SpawnWorker(w, footX, footY, ProgressionMigration.LevelForPower(w.Defs.Progression, w.CrewLegacyPower()));
        }

        /// <summary>Hires a worker of this level without cost (benchmarks / dev / level tests).</summary>
        public static WorkerAgent SpawnWorker(GameWorld w, double footX, double footY, int level)
        {
            w.DevToolsUsed = true;
            w.Recruitment.Serial++;
            Resume r = w.Recruitment.Generate(w.Recruitment.Serial, 0, w.Clock.SimTime);
            WorkerAgent a = w.Crew.Spawn(r, 0);
            w.Progression.SetHired(a, level);
            int nx;
            int ny;
            if (!w.FindStandNodeNear(footX, footY + 0.5, out nx, out ny))
            {
                w.PlaceAtHQ(a);
                return a;
            }
            a.Motor.PlaceAt(w.Nav, nx, ny);
            return a;
        }

        /// <summary>Test mine used by benchmarks: a 4 m shaft and galleries every 6 m.</summary>
        public static void BuildTestMine(GameWorld w, double centerX, int levels)
        {
            BuildTestMine(w, centerX, levels, true);
        }

        public static void BuildTestMine(GameWorld w, double centerX, int levels, bool outposts)
        {
            w.DevToolsUsed = true;
            double shaftHalf = 1.7;
            double depth = levels * 6.0;
            Carve(w, centerX - shaftHalf, -depth, centerX + shaftHalf, 0.0);
            for (int i = 1; i <= levels; i++)
            {
                double floorY = -i * 6.0;
                Carve(w, centerX - 26.0, floorY, centerX + 26.0, floorY + 2.4);
            }
            w.Wallet.Earn(10000000);
            if (outposts && levels >= 2)
            {
                w.Facilities.Add(FacilityKind.Outpost, centerX + 14.0, -2 * 6.0, 1.2, 0, 0);
            }
            if (outposts && levels >= 5)
            {
                w.Facilities.Add(FacilityKind.Outpost, centerX - 14.0, -5 * 6.0, 1.2, 0, 0);
            }
        }
    }
}
