using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    public class CaveTests
    {
        private static WorldGenerator Gen(ulong seed)
        {
            GameDefinitions d = TestWorlds.Defs();
            return new WorldGenerator(seed, d.WorldGen, d.Materials);
        }

        private static TerrainStore Store(WorldGenerator g)
        {
            TerrainStore s = new TerrainStore(g, TestWorlds.Defs().Materials.Count);
            s.UseBackgroundThreads = false;
            return s;
        }

        /// <summary>First cave (scanning regions from x = 40 m outward, 25 m down) whose main chamber is at least minRadiusCells wide.</summary>
        private static CaveShape FindCave(WorldGenerator g, long minDepthCells, float minRadiusCells)
        {
            int ry0 = g.CaveRegionY(-minDepthCells);
            for (int ry = ry0; ry > ry0 - 40; ry--)
            {
                for (int rx = 2; rx < 12; rx++)
                {
                    CaveShape c;
                    if (g.CaveAt(rx, ry, out c) && 1f / c.Ix0 >= minRadiusCells)
                    { return c; }
                }
            }
            Assert.Fail("no cave found");
            return new CaveShape();
        }

        [Test]
        public void CavesAppearEveryFifteenToThirtyMetresOfDepth()
        {
            ulong[] seeds = { 12345UL, 777UL };
            for (int s = 0; s < seeds.Length; s++)
            {
                WorldGenerator g = Gen(seeds[s]);
                // A miner digging straight down sees a band about 1.6 m wide (shaft plus reveal distance).
                const long Band = 80;
                const long DepthCells = 30000;
                int columns = 0;
                int met = 0;
                HashSet<long> seen = new HashSet<long>();
                for (int k = 0; k < 40; k++)
                {
                    long x0 = 2500 + k * 9713;
                    columns++;
                    seen.Clear();
                    for (int ry = g.CaveRegionY(-600); ry >= g.CaveRegionY(-DepthCells); ry--)
                    {
                        for (int rx = g.CaveRegionX(x0 - Band); rx <= g.CaveRegionX(x0 + Band); rx++)
                        {
                            CaveShape c;
                            if (!g.CaveAt(rx, ry, out c) || c.MaxX < x0 - Band || c.MinX > x0 + Band || seen.Contains(c.Key))
                            { continue; }
                            bool hit = false;
                            for (long y = c.MinY; y <= c.MaxY && !hit; y += 5)
                            {
                                for (long x = System.Math.Max(c.MinX, x0 - Band); x <= System.Math.Min(c.MaxX, x0 + Band); x += 5)
                                {
                                    if (g.InCave(ref c, x, y))
                                    {
                                        hit = true;
                                        break;
                                    }
                                }
                            }
                            if (hit)
                            {
                                seen.Add(c.Key);
                                met++;
                            }
                        }
                    }
                }
                double spacing = DepthCells / 100.0 * columns / System.Math.Max(1, met);
                Debug.Log("[CaveTests] seed " + seeds[s] + ": " + met + " caves met by " + columns + " shafts of 300 m, one per " + spacing.ToString("0.0") + " m");
                Assert.GreaterOrEqual(spacing, 15.0, "caves are not too frequent");
                Assert.LessOrEqual(spacing, 30.0, "caves are met every 15-30 m of depth");
            }
        }

        [Test]
        public void NoCaveNearTheCampOrAboveSixMetres()
        {
            ulong[] seeds = { 12345UL, 777UL, 1UL };
            for (int s = 0; s < seeds.Length; s++)
            {
                WorldGenerator g = Gen(seeds[s]);
                int found = 0;
                for (int ry = -1; ry >= g.CaveRegionY(-20000); ry--)
                {
                    for (int rx = g.CaveRegionX(-50000); rx <= g.CaveRegionX(50000); rx++)
                    {
                        CaveShape c;
                        if (!g.CaveAt(rx, ry, out c))
                        { continue; }
                        found++;
                        Assert.LessOrEqual(c.MaxY, -600, "no cave above 6 m depth");
                        bool campColumns = c.MaxX >= -2000 && c.MinX <= 2000;
                        Assert.IsFalse(campColumns && c.MaxY >= -2000, "no cave within 20 m of the camp down to 20 m");
                        Assert.AreEqual(rx, g.CaveRegionX(c.MinX), "a cave stays inside its region");
                        Assert.AreEqual(rx, g.CaveRegionX(c.MaxX));
                        Assert.AreEqual(ry, g.CaveRegionY(c.MinY));
                        Assert.AreEqual(ry, g.CaveRegionY(c.MaxY));
                    }
                }
                Assert.Greater(found, 100);
                // Brute force on a coarse grid: the camp area and the first 6 m are solid rock everywhere.
                for (long y = -1; y > -2100; y -= 7)
                {
                    for (long x = -2100; x <= 2100; x += 7)
                    {
                        Assert.IsFalse(g.IsCaveCell(x, y), "camp area cell " + x + "," + y);
                    }
                }
                for (long y = -1; y > -600; y -= 3)
                {
                    for (long x = -60000; x <= 60000; x += 37)
                    {
                        Assert.IsFalse(g.IsCaveCell(x, y));
                    }
                }
            }
        }

        [Test]
        public void AnalyticOccupancyEqualsGeneratedCellsWithAndWithoutCaves()
        {
            GameDefinitions d = TestWorlds.Defs();
            WorldGenerator g = Gen(4242UL);
            CaveShape cave = FindCave(g, 2500, 250f);
            List<ChunkCoord> chunks = new List<ChunkCoord>();
            chunks.Add(ChunkCoord.FromCell(cave.Cx0, cave.Cy0));
            chunks.Add(ChunkCoord.FromCell(cave.MinX, cave.MinY));
            chunks.Add(ChunkCoord.FromCell(cave.MaxX, cave.MaxY));
            chunks.Add(ChunkCoord.FromCell(cave.MaxX + 300, cave.Cy0));
            chunks.Add(new ChunkCoord(-3, -1));
            int withCave = 0;
            int without = 0;
            TerrainStore unloaded = Store(g);
            TerrainStore restored = Store(g);
            NavGrid navA = new NavGrid(unloaded, 4, 12);
            NavGrid navB = new NavGrid(restored, 4, 12);
            for (int k = 0; k < chunks.Count; k++)
            {
                ChunkCoord c = chunks[k];
                ChunkGenResult r = g.Generate(c);
                if (r.AirCount > 0)
                {
                    withCave++;
                }
                else
                {
                    without++;
                }
                // Same cells read as stored (modified) data: the reference occupancy.
                restored.RestoreModified(c, (byte[])r.Cells.Clone());
                for (int i = 0; i < WorldConstants.ChunkCellCount; i++)
                {
                    long x = c.OriginCellX + (i & 255);
                    long y = c.OriginCellY + (i >> 8);
                    bool solid = r.Cells[i] != WorldConstants.Air;
                    Assert.AreEqual(solid, unloaded.IsSolid(x, y), "unloaded occupancy at " + x + "," + y);
                    Assert.AreEqual(r.Cells[i], g.MaterialAt(x, y), "single-cell material at " + x + "," + y);
                }
                long nx0 = DMath.FloorDiv(c.OriginCellX + 9, 10);
                long ny0 = DMath.FloorDiv(c.OriginCellY + 9, 10);
                for (long ny = ny0; (ny + 1) * 10 - 1 <= c.OriginCellY + 255; ny++)
                {
                    for (long nx = nx0; (nx + 1) * 10 - 1 <= c.OriginCellX + 255; nx++)
                    {
                        bool allAir = true;
                        for (int yy = 0; yy < 10 && allAir; yy++)
                        {
                            for (int xx = 0; xx < 10; xx++)
                            {
                                int lx = (int)(nx * 10 + xx - c.OriginCellX);
                                int ly = (int)(ny * 10 + yy - c.OriginCellY);
                                if (r.Cells[(ly << 8) | lx] != WorldConstants.Air)
                                {
                                    allAir = false;
                                    break;
                                }
                            }
                        }
                        Assert.AreEqual(allAir, unloaded.IsRegionAllAir(nx * 10, ny * 10, 10, 10), "nav cell " + nx + "," + ny);
                    }
                }
                Assert.IsNull(unloaded.GetChunkOrNull(c), "the analytic answers generated nothing");
            }
            Assert.Greater(withCave, 0, "some chunks hold cave cells");
            Assert.Greater(without, 0, "and some do not");
            // The nav grid built from the formula equals the one built from the stored cells.
            long fx0 = DMath.FloorDiv(cave.MinX, 10) - 8;
            long fx1 = DMath.FloorDiv(cave.MaxX, 10) + 8;
            long fy0 = DMath.FloorDiv(cave.MinY, 10) - 8;
            long fy1 = DMath.FloorDiv(cave.MaxY, 10) + 8;
            int valid = 0;
            for (long ny = fy0; ny <= fy1; ny++)
            {
                for (long nx = fx0; nx <= fx1; nx++)
                {
                    ChunkCoord cc = ChunkCoord.FromCell(nx * 10, ny * 10);
                    if (restored.GetChunkOrNull(cc) == null)
                    { continue; }
                    bool a = navA.IsValidNode((int)nx, (int)ny);
                    Assert.AreEqual(navB.IsValidNode((int)nx, (int)ny), a, "nav node " + nx + "," + ny);
                    if (a)
                    {
                        valid++;
                    }
                }
            }
            Assert.Greater(valid, 0, "the cave has standing places");
        }

        [Test]
        public void EvictedCaveChunkReloadsWithTheSameCells()
        {
            WorldGenerator g = Gen(99UL);
            CaveShape cave = FindCave(g, 2500, 200f);
            TerrainStore s = Store(g);
            ChunkCoord c = ChunkCoord.FromCell(cave.Cx0, cave.Cy0);
            TerrainChunk ch = s.EnsureLoaded(c);
            Assert.Greater(ch.AirCount, 0, "the chunk has cave air");
            byte[] before = (byte[])ch.Cells.Clone();
            s.MaxCachedPristineChunks = 0;
            s.Now = 100.0;
            Assert.AreEqual(1, s.EvictPristine(50.0, null));
            Assert.IsNull(s.GetChunkOrNull(c));
            for (int i = 0; i < WorldConstants.ChunkCellCount; i++)
            {
                Assert.AreEqual(before[i] != WorldConstants.Air, s.IsSolid(c.OriginCellX + (i & 255), c.OriginCellY + (i >> 8)), "evicted occupancy at " + i);
            }
            TerrainChunk again = s.EnsureLoaded(c);
            CollectionAssert.AreEqual(before, again.Cells);
        }

        /// <summary>A world with a 1.2 m shaft from the surface down to stopCells above the top of a cave.</summary>
        private static GameWorld WorldWithShaft(out CaveShape cave, out int goalNx, out int goalNy)
        {
            GameWorld w = TestWorlds.New(12345UL);
            cave = FindCave(w.Generator, 2500, 250f);
            double sx = cave.Cx0 / 100.0;
            DebugWorldTools.Carve(w, sx - 0.6, (cave.MaxY + 60) / 100.0, sx + 0.6, 0.0);
            // A standing place on the cave floor at least 1.2 m to the side of the shaft.
            float rx = 1f / cave.Ix0;
            goalNx = int.MinValue;
            goalNy = 0;
            for (long x = cave.Cx0 + 150; x < cave.Cx0 + (long)(rx * 0.8f) && goalNx == int.MinValue; x += 10)
            {
                long y = cave.Cy0;
                while (y > cave.MinY && w.Generator.IsCaveCell(x, y - 1))
                {
                    y--;
                }
                int nx;
                int ny;
                w.Nav.NodeOfFoot(x / 100.0, y / 100.0, out nx, out ny);
                if (w.Nav.IsValidNode(nx, ny))
                {
                    goalNx = nx;
                    goalNy = ny;
                }
            }
            if (goalNx == int.MinValue)
            {
                for (long x = cave.Cx0 - 150; x > cave.Cx0 - (long)(rx * 0.8f) && goalNx == int.MinValue; x -= 10)
                {
                    long y = cave.Cy0;
                    while (y > cave.MinY && w.Generator.IsCaveCell(x, y - 1))
                    {
                        y--;
                    }
                    int nx;
                    int ny;
                    w.Nav.NodeOfFoot(x / 100.0, y / 100.0, out nx, out ny);
                    if (w.Nav.IsValidNode(nx, ny))
                    {
                        goalNx = nx;
                        goalNy = ny;
                    }
                }
            }
            Assert.AreNotEqual(int.MinValue, goalNx, "the cave has a floor to stand on");
            TestWorlds.PlaceAt(w, w.Player, sx - 2.0, 0.0);
            return w;
        }

        [Test]
        public void ClosedCaveIsUnreachableAndOpenedCaveCanBeWalkedInto()
        {
            CaveShape cave;
            int gx;
            int gy;
            GameWorld w = WorldWithShaft(out cave, out gx, out gy);
            Assert.IsFalse(w.Terrain.IsCaveOpened(cave.Key), "the shaft stops in rock above the cave");
            PathQuery q = w.NewQuery(w.Player, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = 60000;
            w.Paths.RunImmediate(q);
            Assert.AreEqual(QueryStatus.Failed, q.Status, "nobody paths into a closed cave");
            double sx = cave.Cx0 / 100.0;
            long before = w.Terrain.TotalCellsRemoved;
            long removed = DebugWorldTools.Carve(w, sx - 0.6, cave.Cy0 / 100.0, sx + 0.6, (cave.MaxY + 61) / 100.0);
            Assert.IsTrue(w.Terrain.IsCaveOpened(cave.Key), "digging into it opens it");
            Assert.AreEqual(removed, w.Terrain.TotalCellsRemoved - before);
            Assert.Less(removed, 120L * (cave.MaxY + 61 - cave.Cy0), "cave cells were never rock: nothing to mine or pay for there");
            PathQuery q2 = w.NewQuery(w.Player, 0);
            q2.Mode = GoalMode.Node;
            q2.GoalNx = gx;
            q2.GoalNy = gy;
            q2.MaxNodes = 200000;
            w.Paths.RunImmediate(q2);
            Assert.AreEqual(QueryStatus.Succeeded, q2.Status, "the opened cave is reachable down the shaft");
            w.Player.Motor.SetPath(w, w.Player, q2.Steps);
            bool arrived = TestWorlds.RunUntil(w, () => w.Player.Motor.Arrived, 120f);
            Assert.IsTrue(arrived, "the miner walks and falls into the cave");
            Assert.IsTrue(w.Generator.IsCaveCell(DMath.CellOfMeters(w.Player.Motor.X), DMath.CellOfMeters(w.Player.Motor.Y) + 5), "standing in the cave");
        }

        [Test]
        public void PlannerStaysExactInADeepMineThatCutsThroughCaves()
        {
            GameWorld w = TestWorlds.New(9090);
            DebugWorldTools.BuildTestMine(w, 9.0, 12, false);
            w.Paths.HierarchyMinNav = 0;
            Assert.Greater(w.Terrain.OpenedCaveCount, 0, "the galleries cut into caves");
            w.SyncGoalField();
            w.Hierarchy.FieldRefreshNow(0);
            for (int i = 0; i < 12; i++)
            {
                int level = i + 1;
                double x = 9.0 + ((i % 2 == 0) ? 1 : -1) * (4.0 + (i * 1.9) % 20.0);
                Agent a = DebugWorldTools.SpawnWorker(w, x, -level * 6.0);
                PathQuery flat = w.NewSalePointQuery(a, null, 0);
                flat.AllowHierarchy = false;
                flat.UseGoalField = false;
                flat.MaxNodes = 5000000;
                w.Paths.RunImmediate(flat);
                PathQuery guided = w.NewSalePointQuery(a, null, 0);
                guided.AllowHierarchy = true;
                guided.UseGoalField = true;
                guided.MaxNodes = 5000000;
                w.Paths.RunImmediate(guided);
                Assert.AreEqual(flat.Status, guided.Status, "agent " + i);
                if (flat.Status != QueryStatus.Succeeded)
                { continue; }
                Assert.AreEqual(flat.CostSeconds, guided.CostSeconds, 1e-2 + flat.CostSeconds * 1e-4, "agent " + i + ": same cost as flat A*");
                HierarchyTests.AssertValidPath(w, guided);
            }
        }

        [Test]
        public void SaveLoadKeepsCavesAndCarvesThemIntoOldSaves()
        {
            CaveShape cave;
            int gx;
            int gy;
            GameWorld a = WorldWithShaft(out cave, out gx, out gy);
            double sx = cave.Cx0 / 100.0;
            DebugWorldTools.Carve(a, sx - 0.6, cave.Cy0 / 100.0, sx + 0.6, (cave.MaxY + 61) / 100.0);
            Assert.IsTrue(a.Terrain.IsCaveOpened(cave.Key));
            SaveData data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(a, new SettingsSave())));
            Assert.AreEqual(SaveData.CaveGeneration, data.caves);
            GameWorld b = new GameWorld(TestWorlds.Load(), (ulong)data.seed);
            b.Terrain.UseBackgroundThreads = false;
            b.NewGame();
            SaveSystem.Apply(b, data);
            Assert.IsTrue(b.Terrain.IsCaveOpened(cave.Key), "the opened cave stays opened after loading");
            for (long y = cave.MinY - 50; y <= cave.MaxY + 400; y += 3)
            {
                for (long x = cave.MinX - 50; x <= cave.MaxX + 50; x += 3)
                {
                    Assert.AreEqual(a.Terrain.IsSolid(x, y), b.Terrain.IsSolid(x, y), "cell " + x + "," + y);
                }
            }
            // A save from before caves: its stored chunks have rock where the cave now is. Loading carves the cave back in.
            SaveData old = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            old.caves = 0;
            byte stone = TestWorlds.Defs().Materials.IdOf("Stone");
            int filled = 0;
            for (int i = 0; i < old.chunks.Count; i++)
            {
                ChunkSave cs = old.chunks[i];
                if (cs.allAir)
                { continue; }
                byte[] cells = Rle.Decode(System.Convert.FromBase64String(cs.rle), WorldConstants.ChunkCellCount);
                ChunkCoord cc = new ChunkCoord(cs.x, cs.y);
                for (int k = 0; k < cells.Length; k++)
                {
                    if (a.Generator.IsCaveCell(cc.OriginCellX + (k & 255), cc.OriginCellY + (k >> 8)) && cells[k] == WorldConstants.Air)
                    {
                        cells[k] = stone;
                        filled++;
                    }
                }
                cs.rle = System.Convert.ToBase64String(Rle.Encode(cells));
            }
            Assert.Greater(filled, 0, "the shaft chunks overlap the cave");
            GameWorld c = new GameWorld(TestWorlds.Load(), (ulong)old.seed);
            c.Terrain.UseBackgroundThreads = false;
            c.NewGame();
            SaveSystem.Apply(c, old);
            for (long y = cave.MinY; y <= cave.MaxY; y += 3)
            {
                for (long x = cave.MinX; x <= cave.MaxX; x += 3)
                {
                    if (c.Generator.IsCaveCell(x, y))
                    {
                        Assert.IsFalse(c.Terrain.IsSolid(x, y), "old save: cave cell " + x + "," + y + " is air again");
                    }
                }
            }
            Assert.IsTrue(c.Terrain.IsCaveOpened(cave.Key));
        }
    }
}
