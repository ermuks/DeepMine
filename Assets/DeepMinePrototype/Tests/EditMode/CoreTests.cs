using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    public class CoordinateTests
    {
        [Test]
        public void FloorDivAndModHandleNegatives()
        {
            Assert.AreEqual(-1, DMath.FloorDiv(-1L, 256L));
            Assert.AreEqual(255, DMath.FloorMod(-1L, 256L));
            Assert.AreEqual(-1, DMath.FloorDiv(-256L, 256L));
            Assert.AreEqual(0, DMath.FloorMod(-256L, 256L));
            Assert.AreEqual(-2, DMath.FloorDiv(-257L, 256L));
            Assert.AreEqual(-1, DMath.FloorDiv(-1L, 10L));
            Assert.AreEqual(9, DMath.FloorMod(-1L, 10L));
            Assert.AreEqual(0, DMath.FloorDiv(9L, 10L));
        }

        [Test]
        public void ChunkCoordinatesAcrossNegativeBoundary()
        {
            Assert.AreEqual(new ChunkCoord(-1, -1), ChunkCoord.FromCell(-1, -1));
            Assert.AreEqual(new ChunkCoord(0, 0), ChunkCoord.FromCell(0, 0));
            Assert.AreEqual(new ChunkCoord(-1, 0), ChunkCoord.FromCell(-256, 255));
            Assert.AreEqual(new ChunkCoord(-2, 0), ChunkCoord.FromCell(-257, 0));
            CellCoord c = new CellCoord(-1, -1);
            Assert.AreEqual(255, c.LocalX);
            Assert.AreEqual(255, c.LocalY);
            ChunkCoord deep = ChunkCoord.FromCell(-3, -WorldConstants.TargetDepthCells);
            Assert.AreEqual(-39063, deep.y);
            Assert.AreEqual(DMath.FloorDiv(-WorldConstants.TargetDepthCells, WorldConstants.ChunkSize), deep.y);
        }

        [Test]
        public void FloatingOriginKeepsCentimetrePrecisionAt100Km()
        {
            WorldOrigin o = new WorldOrigin();
            double footX = 1234.567;
            double footY = -100000.0;
            Assert.IsTrue(o.NeedsRebase(footX, footY));
            Assert.IsTrue(o.RebaseTo(footX, footY));
            Vector3 a = o.CellToUnity(123456, -WorldConstants.TargetDepthCells, 0f);
            Vector3 b = o.CellToUnity(123457, -WorldConstants.TargetDepthCells + 1, 0f);
            Assert.AreEqual(0.01f, b.x - a.x, 1e-5f);
            Assert.AreEqual(0.01f, b.y - a.y, 1e-5f);
            WorldPoint back = o.ToWorld(o.ToUnity(footX, footY, 0f));
            Assert.AreEqual(footX, back.x, 1e-4);
            Assert.AreEqual(footY, back.y, 1e-4);
            Assert.Less(Math.Abs(a.y), 300f, "local coordinates stay small after rebase");
        }

        [Test]
        public void TerrainCellAccessAt100KmDepth()
        {
            GameWorld w = TestWorlds.New();
            long y = -WorldConstants.TargetDepthCells - 3;
            Assert.IsTrue(w.Terrain.IsSolid(-5, y));
            byte before = w.Terrain.GetMaterial(-5, y);
            Assert.AreNotEqual(WorldConstants.Air, before);
            Assert.AreEqual(before, w.Generator.MaterialAt(-5, y));
            Assert.AreEqual(before, w.Terrain.RemoveCell(-5, y));
            Assert.IsFalse(w.Terrain.IsSolid(-5, y));
            Assert.IsTrue(w.Terrain.IsSolid(-4, y));
            Assert.IsTrue(w.Terrain.IsSolid(-6, y));
            Assert.AreEqual(WorldConstants.Air, w.Terrain.RemoveCell(-5, y));
        }

        [Test]
        public void SplitMixRandomIsDeterministic()
        {
            DeterministicRandom a = new DeterministicRandom(42);
            DeterministicRandom b = new DeterministicRandom(42);
            for (int i = 0; i < 100; i++)
            {
                Assert.AreEqual(a.NextULong(), b.NextULong());
            }
        }
    }

    [SpecData]
    public class GeneratorTests
    {
        [Test]
        public void GenerationIsDeterministicPerSeed()
        {
            GameDefinitions d = TestWorlds.Defs();
            WorldGenerator g1 = new WorldGenerator(7, d.WorldGen, d.Materials);
            WorldGenerator g2 = new WorldGenerator(7, d.WorldGen, d.Materials);
            WorldGenerator g3 = new WorldGenerator(8, d.WorldGen, d.Materials);
            ChunkCoord c = new ChunkCoord(-3, -4);
            CollectionAssert.AreEqual(g1.Generate(c).Cells, g2.Generate(c).Cells);
            CollectionAssert.AreNotEqual(g1.Generate(c).Cells, g3.Generate(c).Cells);
        }

        [Test]
        public void SingleCellEvaluationMatchesChunkOutput()
        {
            GameDefinitions d = TestWorlds.Defs();
            WorldGenerator g = new WorldGenerator(99, d.WorldGen, d.Materials);
            ChunkCoord[] chunks = { new ChunkCoord(-1, -1), new ChunkCoord(0, -2), new ChunkCoord(-7, -20), new ChunkCoord(3, -400) };
            for (int k = 0; k < chunks.Length; k++)
            {
                ChunkGenResult r = g.Generate(chunks[k]);
                for (int i = 0; i < WorldConstants.ChunkCellCount; i += 97)
                {
                    long x = chunks[k].OriginCellX + (i & 255);
                    long y = chunks[k].OriginCellY + (i >> 8);
                    Assert.AreEqual(r.Cells[i], g.MaterialAt(x, y), "mismatch at " + x + "," + y);
                }
            }
        }

        [Test]
        public void SolidBelowSurfaceAirAbove()
        {
            GameDefinitions d = TestWorlds.Defs();
            WorldGenerator g = new WorldGenerator(5, d.WorldGen, d.Materials);
            ChunkGenResult below = g.Generate(new ChunkCoord(-2, -1));
            ChunkGenResult above = g.Generate(new ChunkCoord(-2, 0));
            Assert.AreEqual(0, below.AirCount);
            Assert.AreEqual(WorldConstants.ChunkCellCount, above.AirCount);
        }

        [Test]
        public void MaterialsChangeWithDepthAndVeinsAreConnected()
        {
            GameDefinitions d = TestWorlds.Defs();
            WorldGenerator g = new WorldGenerator(11, d.WorldGen, d.Materials);
            byte soil = d.Materials.IdOf("Soil");
            byte stone = d.Materials.IdOf("Stone");
            byte basalt = d.Materials.IdOf("Basalt");
            byte coal = d.Materials.IdOf("Coal");
            int[] shallow = g.Generate(new ChunkCoord(0, -1)).Histogram;
            int[] mid = g.Generate(new ChunkCoord(0, -20)).Histogram;
            int[] deep = g.Generate(new ChunkCoord(0, -400)).Histogram;
            Assert.Greater(shallow[soil], shallow[stone]);
            Assert.Greater(mid[stone], mid[soil]);
            Assert.Greater(deep[basalt], deep[stone]);
            long coalCells = 0;
            long connected = 0;
            for (int cx = -6; cx < 6; cx++)
            {
                ChunkGenResult r = g.Generate(new ChunkCoord(cx, -3));
                for (int y = 1; y < 255; y++)
                {
                    for (int x = 1; x < 255; x++)
                    {
                        int i = (y << 8) | x;
                        if (r.Cells[i] != coal)
                        { continue; }
                        coalCells++;
                        int same = (r.Cells[i + 1] == coal ? 1 : 0) + (r.Cells[i - 1] == coal ? 1 : 0) + (r.Cells[i + 256] == coal ? 1 : 0) + (r.Cells[i - 256] == coal ? 1 : 0);
                        if (same >= 2)
                        {
                            connected++;
                        }
                    }
                }
            }
            Assert.Greater(coalCells, 500, "coal veins exist around 5-7 m");
            Assert.Greater(connected / (double)coalCells, 0.9, "veins are connected blobs, not noise speckle");
        }
    }

    public class EnvironmentTests
    {
        [Test]
        public void OneGameDayIs288RealSeconds()
        {
            SimulationClock c = new SimulationClock();
            c.GameMinutes = 7 * 60;
            int day = c.Day;
            double minute = c.MinuteOfDay;
            c.AdvanceExact(288.0);
            Assert.AreEqual(day + 1, c.Day);
            Assert.AreEqual(minute, c.MinuteOfDay, 1e-6);
            Assert.AreEqual(288.0, c.RealSecondsPerGameDay, 1e-9);
            c.AdvanceExact(12.0);
            Assert.AreEqual(minute + 60.0, c.MinuteOfDay, 1e-6);
        }

        [Test]
        public void PauseStopsBothClocks()
        {
            SimulationClock c = new SimulationClock();
            c.Paused = true;
            Assert.AreEqual(0f, c.Advance(0.05f));
            Assert.AreEqual(0.0, c.SimTime);
            Assert.AreEqual(0.0, c.GameMinutes);
        }

        [Test]
        public void WeatherIsDeterministicFromSeedAndTime()
        {
            EnvironmentState a = new EnvironmentState(77);
            EnvironmentState b = new EnvironmentState(77);
            for (int i = 0; i < 50; i++)
            {
                double t = i * 97.0;
                a.Update(t);
                b.Update(t);
                Assert.AreEqual(a.Current, b.Current);
                Assert.AreEqual(a.RainIntensity, b.RainIntensity);
            }
        }

        [Test]
        public void TimeOfDayDoesNotChangeMiningResults()
        {
            long noon = MineFixedPattern(12 * 60);
            long midnight = MineFixedPattern(0);
            Assert.Greater(noon, 0);
            Assert.AreEqual(noon, midnight);
        }

        private static long MineFixedPattern(double gameMinutes)
        {
            GameWorld w = TestWorlds.New(3);
            w.Clock.GameMinutes = gameMinutes;
            w.Player.Backpack.CapacityGrams = 1000000;
            w.Upgrades.SetLevel("player.range", 3);
            w.ApplyPlayerStats();
            w.Player.Backpack.CapacityGrams = 1000000;
            for (int i = 0; i < 5; i++)
            {
                w.Player.EnqueueMine(600 + i * 8, -1);
            }
            TestWorlds.Run(w, 12f);
            return w.Player.Backpack.TotalCells;
        }
    }
}
