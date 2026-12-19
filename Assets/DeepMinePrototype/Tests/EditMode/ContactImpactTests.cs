using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    public class ContactImpactTests
    {
        // One cell at the lip of a shallow mixed face, on a chunk boundary.
        private const int X = 5 * WorldConstants.ChunkSize, Y = -2;

        private static GameWorld Face(string key, int dx = 0)
        {
            var w = TestWorlds.New();
            var db = w.Defs.Materials;
            w.Terrain.BeginBatch();
            try
            {
                for (int y = Y - 3; y <= -1; y++)
                    for (int x = X - 3; x <= X + 3; x++)
                        w.Terrain.ReplaceCell(x, y, db.IdOf("Soil"));
                w.Terrain.ReplaceCell(X + dx, Y, db.IdOf(key));
            }
            finally { w.Terrain.EndBatch(); }
            return w;
        }

        [TestCase("CopperOre", "ore", false)]
        [TestCase("IronOre", "ore", true)]
        [TestCase("Granite", "stone", true)]
        [TestCase("Coal", "softrock", false)]
        [TestCase("Sand", "sand", false)]
        public void DirectContactWinsOverSurroundingSoil(string key, string sound, bool sliced)
        {
            var w = Face(key);
            var db = w.Defs.Materials;
            var bag = new Backpack(db.Count, 1000000);
            var result = new StrikeResult(db.Count);
            var shape = MiningShape.Make(MiningShapeType.Square, 7, 1, X, Y, 0, -1);
            if (sliced)
            {
                var job = w.Mining.BeginJob(shape, 20, bag, result);
                for (int i = 0; i < 20 && !job.Done; ++i) w.Mining.StepJob(job, 1);
                Assert.IsTrue(job.Done);
            }
            else w.Mining.Strike(shape, 20, bag, result);
            Assert.AreEqual(1, bag.Counts[db.IdOf(key)]);
            Assert.Greater(bag.Counts[db.IdOf("Soil")], 20);
            Assert.AreEqual(sound, MineAudio.DominantImpact(result, db));

            w.Mining.Strike(shape, 20, bag, result);
            Assert.AreEqual(WorldConstants.Air, result.ImpactMaterial, "Reused result leaked the previous hit");
            Assert.AreEqual("blocked", MineAudio.DominantImpact(result, db));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IncidentalOrProtectedGoldDoesNotChangeASoilImpact(bool protect)
        {
            var w = Face("GoldOre", protect ? 0 : 2);
            var db = w.Defs.Materials;
            if (protect) w.Mining.SetProtected(new List<long> { X, Y, X, Y });
            var result = new StrikeResult(db.Count);
            var shape = MiningShape.Make(MiningShapeType.Square, 7, 1, X, Y, 0, -1);
            w.Mining.Strike(shape, 20, new Backpack(db.Count, 1000000), result);
            Assert.AreEqual(protect ? 0 : 1, result.ByMaterial[db.IdOf("GoldOre")]);
            Assert.AreEqual("earth", MineAudio.DominantImpact(result, db));
        }

        [Test]
        public void WholeChunkKeepsTheMaterialThatWasPresentAtRemoval()
        {
            var w = TestWorlds.New();
            var db = w.Defs.Materials;
            w.Mining.SetProtected(new List<long>());
            int size = WorldConstants.ChunkSize, x = X + size / 2, y = -size / 2;
            var shape = MiningShape.Make(MiningShapeType.Square, size, 1, x, y, 0, -1);
            var result = new StrikeResult(db.Count);
            var job = w.Mining.BeginJob(shape, 20, new Backpack(db.Count, long.MaxValue / 4), result);
            w.Terrain.ReplaceCell(x, y, db.IdOf("BlueDiamond"));
            Assert.IsTrue(w.Mining.StepJob(job, 512), "Expected the histogram fast path");
            Assert.AreEqual(db.IdOf("BlueDiamond"), result.ImpactMaterial);
            Assert.AreEqual("ore", MineAudio.DominantImpact(result, db));
        }
    }
}
