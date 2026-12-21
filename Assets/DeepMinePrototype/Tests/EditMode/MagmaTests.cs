using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>Magma bodies: sealed in obsidian when made, flowing and crusting over once opened, deadly to whoever they reach.</summary>
    public class MagmaTests
    {
        [Test, StageRules]
        public void LoadingAMeltSeamRebuildsExposedCellsAcrossAnUnsavedNeighbour()
        {
            GameWorld Fresh()
            {
                var world = new GameWorld(TestWorlds.Load(), 1318, continuousMining: true);
                world.Terrain.UseBackgroundThreads = false;
                world.NewGame();
                return world;
            }

            // This natural seam crosses chunks (2,-108) and (3,-108).
            // Open one cell in the shell of the first chunk only.
            var w = Fresh();
            const int x = 766, y = -27507;
            byte magma = w.Generator.MagmaMaterial;
            Assert.AreEqual(magma, w.Generator.MaterialAt(767, -27648));
            Assert.AreEqual(magma, w.Generator.MaterialAt(768, -27648));
            Assert.AreEqual(w.Generator.MagmaShellMaterial, w.Terrain.RemoveCell(x, y));
            Assert.AreEqual(1, w.Magma.ActiveCount);
            var save = SaveSystem.Capture(w, null);
            Assert.IsTrue(save.chunks.Exists(c => c.x == 2 && c.y == -108));
            Assert.IsFalse(save.chunks.Exists(c => c.x == 3 && c.y == -108));

            var loaded = Fresh();
            SaveSystem.Apply(loaded, save);
            Assert.AreEqual(WorldConstants.Air, loaded.Terrain.GetMaterial(x, y));
            Assert.AreEqual(magma, loaded.Terrain.GetMaterial(x, y - 1));
            Assert.AreEqual(1, loaded.Magma.ActiveCount, "Only the exposed melt should be active");
            Assert.IsFalse(loaded.Terrain.IsModified(new ChunkCoord(3, -108)));
            loaded.Magma.Rebuild(loaded.Clock.SimTime);
            Assert.AreEqual(1, loaded.Magma.ActiveCount, "A second scan cannot duplicate the flow");
        }

        private static bool FindBody(WorldGenerator g, out MagmaBody found)
        {
            for (long ry = -11; ry >= -40; ry--)
            {
                for (long rx = -6; rx <= 6; rx++)
                {
                    MagmaBody b;
                    if (g.MagmaBodyAt(rx, ry, out b))
                    {
                        found = b;
                        return true;
                    }
                }
            }
            found = new MagmaBody();
            return false;
        }

        /// <summary>The lowest melt cell of the body's middle column.</summary>
        private static long MeltBottom(GameWorld w, MagmaBody b)
        {
            byte magma = w.Generator.MagmaMaterial;
            long y = b.Cy;
            while (w.Generator.MaterialAt(b.Cx, y - 1) == magma)
            {
                y--;
            }
            return y;
        }

        /// <summary>A room under the body and a 6-cell wide cut from it up to the melt.</summary>
        private static void Open(GameWorld w, MagmaBody b, long bottom)
        {
            w.Terrain.BeginBatch();
            for (long y = bottom - 200; y < bottom - 110; y++)
            {
                for (long x = b.Cx - 30; x <= b.Cx + 30; x++)
                {
                    w.Terrain.RemoveCell(x, y);
                }
            }
            for (long y = bottom - 110; y < bottom; y++)
            {
                for (long x = b.Cx - 3; x <= b.Cx + 2; x++)
                {
                    w.Terrain.RemoveCell(x, y);
                }
            }
            w.Terrain.EndBatch();
        }

        [Test]
        public void ABodyIsMeltInsideObsidianWithNoAir()
        {
            GameWorld w = TestWorlds.New();
            WorldGenerator g = w.Generator;
            MagmaBody b;
            Assert.IsTrue(FindBody(g, out b), "13 x 30 regions at a 45 % chance hold a body");
            Assert.Greater(1f / b.Ix, 3f / b.Iy, "much wider than high");
            Assert.LessOrEqual(b.MaxY, -g.MagmaMinDepthCells, "nothing above the least depth");
            Assert.AreEqual(g.MagmaMaterial, g.MaterialAt(b.Cx, b.Cy));
            int shell = 0;
            long y = b.Cy;
            while (g.MaterialAt(b.Cx, y) == g.MagmaMaterial)
            {
                y++;
            }
            while (g.MaterialAt(b.Cx, y) == g.MagmaShellMaterial)
            {
                y++;
                shell++;
            }
            Assert.GreaterOrEqual(shell, 40, "a shell of obsidian over the melt");
            for (long sy = b.MinY; sy <= b.MaxY; sy += 7)
            {
                for (long sx = b.MinX; sx <= b.MaxX; sx += 11)
                {
                    Assert.AreNotEqual(WorldConstants.Air, g.MaterialAt(sx, sy), "air inside the body's box at " + sx + "," + sy);
                }
            }
        }

        [Test]
        public void AChunkThroughABodyEqualsTheSingleCellRule()
        {
            GameWorld w = TestWorlds.New();
            WorldGenerator g = w.Generator;
            MagmaBody b;
            Assert.IsTrue(FindBody(g, out b));
            ChunkCoord coord = ChunkCoord.FromCell(b.Cx, MeltBottom(w, b));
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
        public void TheCrewNeverCutsTheCellInFrontOfMelt()
        {
            GameWorld w = TestWorlds.New();
            MagmaBody b;
            Assert.IsTrue(FindBody(w.Generator, out b));
            long bottom = MeltBottom(w, b);
            byte shell = w.Generator.MaterialAt(b.Cx, bottom - 1);
            Assert.AreEqual(w.Generator.MagmaShellMaterial, shell);
            Assert.AreEqual(MineVerdict.Never, w.Rights.Check(MineGate.Worker(6), shell, b.Cx, bottom - 1), "one cell under the melt");
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(MineGate.Worker(6), shell, b.Cx, bottom - 3), "two cells further it is ordinary obsidian");
            Assert.AreEqual(MineVerdict.Never, w.Rights.Check(MineGate.Worker(6), w.Generator.MagmaMaterial, b.Cx, bottom), "melt itself is never mined");
        }

        [Test]
        public void OpenedMeltFlowsDownThenCrustsOverAndStops()
        {
            GameWorld w = TestWorlds.New();
            MagmaBody b;
            Assert.IsTrue(FindBody(w.Generator, out b));
            long bottom = MeltBottom(w, b);
            byte magma = w.Generator.MagmaMaterial;
            Assert.AreEqual(0, w.Magma.ActiveCount, "sealed: nothing is simulated");
            Open(w, b, bottom);
            Assert.Greater(w.Magma.ActiveCount, 0, "the cut exposed melt");
            double now = w.Clock.SimTime;
            for (int i = 0; i < 400; i++)
            {
                now += MagmaSim.StepSeconds;
                w.Magma.Tick(now);
            }
            Assert.Greater(w.Magma.CellsMoved, 100, "20 s of flow");
            // The melt comes down the 1.1 m cut at the pace the step budget gives a wide body (about 20 s for the first
            // metre): it is given the time it takes, well before the first cell crusts over (40 s at the earliest).
            int inRoom = 0;
            for (int round = 0; round < 6 && inRoom <= 50; round++)
            {
                for (int i = 0; i < 50 && round > 0; i++)
                {
                    now += MagmaSim.StepSeconds;
                    w.Magma.Tick(now);
                }
                inRoom = 0;
                for (long y = bottom - 200; y < bottom - 110; y++)
                {
                    for (long x = b.Cx - 30; x <= b.Cx + 30; x++)
                    {
                        if (w.Terrain.GetMaterial(x, y) == magma)
                        {
                            inRoom++;
                        }
                    }
                }
            }
            Assert.Greater(inRoom, 50, "melt came down into the room");
            Assert.IsTrue(w.Magma.Reaches((b.Cx + 0.5) / 100.0, (bottom - 200) / 100.0), "someone standing on the room floor under the cut is reached");
            // Long after: the body has drained through the cut at the pace of the step budget (about 22 minutes here),
            // every cell left touching air has crusted over and nothing moves.
            for (int i = 0; i < 60000 && w.Magma.ActiveCount > 0; i++)
            {
                now += MagmaSim.StepSeconds;
                w.Magma.Tick(now);
            }
            Assert.AreEqual(0, w.Magma.ActiveCount, "the flow ended");
            Assert.Greater(w.Magma.CellsCrusted, 0);
            for (long y = bottom - 200; y <= bottom + 40; y++)
            {
                for (long x = b.Cx - 40; x <= b.Cx + 40; x++)
                {
                    if (w.Terrain.GetMaterial(x, y) != magma)
                    { continue; }
                    bool air = w.Terrain.GetMaterial(x, y - 1) == 0 || w.Terrain.GetMaterial(x - 1, y) == 0 || w.Terrain.GetMaterial(x + 1, y) == 0 || w.Terrain.GetMaterial(x, y + 1) == 0;
                    Assert.IsFalse(air, "melt still touching air at " + x + "," + y);
                }
            }
        }

        [Test]
        public void TheSameOpeningGivesTheSameFlow()
        {
            long[] moved = new long[2];
            long[] crusted = new long[2];
            for (int run = 0; run < 2; run++)
            {
                GameWorld w = TestWorlds.New();
                MagmaBody b;
                Assert.IsTrue(FindBody(w.Generator, out b));
                Open(w, b, MeltBottom(w, b));
                double now = w.Clock.SimTime;
                for (int i = 0; i < 1500; i++)
                {
                    now += MagmaSim.StepSeconds;
                    w.Magma.Tick(now);
                }
                moved[run] = w.Magma.CellsMoved;
                crusted[run] = w.Magma.CellsCrusted;
            }
            Assert.AreEqual(moved[0], moved[1]);
            Assert.AreEqual(crusted[0], crusted[1]);
        }
    }
}
