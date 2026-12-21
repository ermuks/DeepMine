using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class OilMineSurveyTests
    {
        private static OilMineSurvey ReadWithoutStreaming(GameWorld world)
        {
            var t = world.Terrain;
            int chunks = t.ChunkCount, loaded = t.LoadedChunkCount, modified = t.ModifiedChunkCount;
            int pending = t.InFlightCount, epoch = t.ContentEpoch, opened = t.OpenedCaveCount;
            long removed = t.TotalCellsRemoved;
            var survey = new OilMineSurvey(world);
            Assert.AreEqual(chunks, t.ChunkCount);
            Assert.AreEqual(loaded, t.LoadedChunkCount);
            Assert.AreEqual(modified, t.ModifiedChunkCount);
            Assert.AreEqual(pending, t.InFlightCount);
            Assert.AreEqual(epoch, t.ContentEpoch);
            Assert.AreEqual(opened, t.OpenedCaveCount);
            Assert.AreEqual(removed, t.TotalCellsRemoved);
            return survey;
        }

        [Test]
        public void AsymmetricCutsKeepSignedColumnsEmptyGapsAndTheLastCentimetre()
        {
            var defs = TestWorlds.Load();
            defs.WorldGen.caves.enabled = false;
            var world = new GameWorld(defs, 611, continuousMining: true);
            var t = world.Terrain;
            t.UseBackgroundThreads = false;
            Assert.AreEqual(0L, ReadWithoutStreaming(world).OpenCells);

            t.RemoveCell(31, -32001);
            t.RemoveCell(-15, -32001);
            t.RemoveCell(-16, -32001);
            t.RemoveCell(-17, -32001);
            t.RemoveCell(16, -100000);
            t.RemoveCell(16, -100001);
            t.RemoveCell(-1, -1);
            t.RestoreModified(new ChunkCoord(-3, -17), null); // Cleared chunks have no cell array.

            var survey = ReadWithoutStreaming(world);
            Assert.AreEqual(65536L + 6, survey.OpenCells);
            Assert.AreEqual(1, survey.TryGet(-1, 0));
            Assert.AreEqual(-48, survey.MinX);
            Assert.AreEqual(1, survey.MaxX);
            Assert.AreEqual(256, survey.TryGet(-48, 256));
            Assert.AreEqual(256, survey.TryGet(-33, 271));
            Assert.AreEqual(0, survey.Rows[272].Count);
            Assert.AreEqual(-2, survey.Left(2000));
            Assert.AreEqual(1, survey.Right(2000));
            Assert.AreEqual(1, survey.TryGet(-2, 2000));
            Assert.AreEqual(2, survey.TryGet(-1, 2000));
            Assert.AreEqual(0, survey.TryGet(0, 2000));
            Assert.AreEqual(1, survey.TryGet(1, 2000));
            Assert.AreEqual(1, survey.TryGet(1, 6249));
            Assert.AreEqual(0, survey.TryGet(1, 6250));
        }

        [Test]
        public void SealedAirInAMinedChunkStaysHiddenUntilTheRoofIsBreached()
        {
            var world = new GameWorld(TestWorlds.Load(), 1318, continuousMining: true);
            var t = world.Terrain;
            t.UseBackgroundThreads = false;
            var g = world.Generator;
            // Find a roof with space for a separate cut in its chunk and a chamber
            // centre in a different chunk. The centre must stay unloaded throughout.
            for (int ry = -5; ry > -40; --ry)
            {
                if (!g.CaveAt(3, ry, out var c)) continue;
                long x = c.Cx0, roof = c.MaxY;
                while (roof > c.Cy0 && !g.InCave(ref c, x, roof)) --roof;
                var centre = ChunkCoord.FromCell(x, c.Cy0);
                if ((roof & WorldConstants.ChunkMask) > WorldConstants.ChunkMask - 16 ||
                    centre.Equals(ChunkCoord.FromCell(x, roof)) ||
                    g.IsCaveCell(x - 1, roof + 16) || g.IsCaveCell(x + 1, roof + 16)) continue;

                t.RemoveCell(x, roof + 16);
                Assert.IsFalse(t.IsCaveOpened(c.Key));
                var sealedSurvey = ReadWithoutStreaming(world);
                Assert.AreEqual(1L, sealedSurvey.OpenCells, "Only the separate cut should be visible");
                Assert.AreEqual(1, sealedSurvey.TryGet((int)(x >> 4), (int)(-(roof + 16) - 1) >> 4));

                t.RemoveCell(x, roof + 1);
                Assert.IsTrue(t.IsCaveOpened(c.Key));
                Assert.IsNull(t.GetChunkOrNull(centre));
                var opened = ReadWithoutStreaming(world);
                int col = (int)(x >> 4), row = (int)(-c.Cy0 - 1) >> 4;
                Assert.IsTrue(opened.Rows[row].Exists(b => b.X == col && b.Cave && b.Air > 0));
                Assert.IsNull(t.GetChunkOrNull(centre));
                return;
            }
            Assert.Fail("No suitable chamber found for this seed");
        }
    }
}
