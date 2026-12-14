using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>Amethyst geodes: a near-round hollow between 500 and 800 m, lined with amethyst inside a quartz shell.</summary>
    public class GeodeTests
    {
        private static bool FindGeode(WorldGenerator g, out CaveShape found)
        {
            int ryTop = g.CaveRegionY(-50000);
            int ryBottom = g.CaveRegionY(-80000);
            for (int ry = ryTop; ry >= ryBottom; ry--)
            {
                for (int rx = -40; rx <= 40; rx++)
                {
                    CaveShape c;
                    if (g.CaveAt(rx, ry, out c) && c.Geode)
                    {
                        found = c;
                        return true;
                    }
                }
            }
            found = new CaveShape();
            return false;
        }

        [Test]
        public void AGeodeIsAHollowInsideAmethystInsideQuartz()
        {
            GameWorld w = TestWorlds.New();
            WorldGenerator g = w.Generator;
            byte quartz = w.Defs.Materials.IdOf("Quartz");
            byte amethyst = w.Defs.Materials.IdOf("Amethyst");
            CaveShape c;
            Assert.IsTrue(FindGeode(g, out c), "81 x 27 regions at a 35 % chance hold a geode");
            Assert.AreEqual(1, c.Count, "one chamber");
            float rx = 1f / c.Ix0;
            float ru = 1f / c.Iu0;
            Assert.LessOrEqual(System.Math.Abs(rx - ru) / System.Math.Max(rx, ru), 0.3f, "close to a circle");
            // Walking right from the centre: air, then amethyst, then quartz, then other rock. The lining's outer edge is
            // jagged (crystal and shell may alternate there), but air never comes back and ordinary rock comes last.
            int stage = 0;
            int first = -1;
            int lastGeode = -1;
            int air = 0;
            int crystal = 0;
            int shell = 0;
            for (long x = c.Cx0; x <= c.MaxX + c.Pad + 20; x++)
            {
                byte m = g.MaterialAt(x, c.Cy0);
                int s = m == WorldConstants.Air ? 0 : m == amethyst ? 1 : m == quartz ? 2 : 3;
                Assert.IsFalse(s == 0 && stage > 0, "air again at x " + (x - c.Cx0));
                Assert.IsFalse(s < 3 && stage == 3, "geode rock again after ordinary rock at x " + (x - c.Cx0));
                if (s > 0 && first < 0) { first = s; }
                if (s == 1 || s == 2) { lastGeode = s; }
                stage = s;
                if (s == 0) { air++; }
                if (s == 1) { crystal++; }
                if (s == 2) { shell++; }
            }
            Assert.AreEqual(3, stage, "the walk ends in ordinary rock");
            Assert.AreEqual(1, first, "the wall of the hollow is amethyst");
            Assert.AreEqual(2, lastGeode, "the outside of the geode is quartz");
            Assert.Greater(air, 100, "a hollow more than a metre across from its centre");
            Assert.Greater(crystal, 10);
            Assert.Greater(shell, 20);
            Assert.AreEqual(amethyst, g.BaseMaterialAt(c.Cx0, c.Cy0), "the hollow's back wall is the crystal");
        }

        [Test]
        public void AChunkThroughAGeodeEqualsTheSingleCellRule()
        {
            GameWorld w = TestWorlds.New();
            WorldGenerator g = w.Generator;
            CaveShape c;
            Assert.IsTrue(FindGeode(g, out c));
            ChunkCoord coord = ChunkCoord.FromCell(c.MaxX, c.Cy0);
            ChunkGenResult r = g.Generate(coord);
            int n = WorldConstants.ChunkSize;
            for (int ly = 0; ly < n; ly += 3)
            {
                for (int lx = 0; lx < n; lx += 3)
                {
                    Assert.AreEqual(g.MaterialAt(coord.OriginCellX + lx, coord.OriginCellY + ly), r.Cells[ly * n + lx], "cell " + lx + "," + ly);
                }
            }
        }

        [Test]
        public void NoGeodeRockOutsideTheGeodeDepths()
        {
            GameWorld w = TestWorlds.New();
            WorldGenerator g = w.Generator;
            byte m;
            for (long x = -20000; x <= 20000; x += 37)
            {
                Assert.IsFalse(g.GeodeAt(x, -48000, out m), "480 m is above every geode and its shell");
                Assert.IsFalse(g.GeodeAt(x, -82000, out m), "820 m is below");
            }
        }
    }
}
