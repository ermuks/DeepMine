using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>The pixel grid rules of DESIGN.md 3.2 and the terrain texel table of 5.3.</summary>
    public class PixelGridTests
    {
        [Test]
        public void HalvesRoundDownAndLeft()
        {
            Assert.AreEqual(0.0, PixelGrid.Round(0.5));
            Assert.AreEqual(1.0, PixelGrid.Round(1.5));
            Assert.AreEqual(-1.0, PixelGrid.Round(-0.5));
            Assert.AreEqual(2.0, PixelGrid.Round(2.5));
            Assert.AreEqual(3.0, PixelGrid.Round(2.5000001));
            Assert.AreEqual(-3.0, PixelGrid.Round(-2.6));
        }

        [Test]
        public void EveryLadderStepHasExactPixelsPerMeter()
        {
            float[] ladder = { 6f, 4f, 3f, 2f, 1.5f, 1f, 0.75f, 0.5f, 0.375f, 0.25f };
            double[] want = { 600, 400, 300, 200, 150, 100, 75, 50, 37.5, 25 };
            for (int i = 0; i < ladder.Length; i++)
            {
                Assert.AreEqual(want[i], PixelGrid.PixelsPerMeter(ladder[i]));
                // The floating-origin step (256 cells = 2.56 m) is a whole number of pixels at every step.
                double rebase = 2.56 * PixelGrid.PixelsPerMeter(ladder[i]);
                Assert.AreEqual(System.Math.Round(rebase), rebase, 1e-9, "step " + ladder[i]);
            }
        }

        [Test]
        public void OddViewsGetHalfAPixelPhase()
        {
            Assert.AreEqual(0.0, PixelGrid.Phase(1920));
            Assert.AreEqual(0.5, PixelGrid.Phase(1917));
            Assert.AreEqual(0.5, PixelGrid.Phase(1));
        }

        [Test]
        public void BiasKeepsCommonFractionsOffPixelCentres()
        {
            // Half, third and quarter pixel edges, shifted by the bias, stay at least 1/12 px from a pixel centre.
            double[] fractions = { 0.0, 0.5, 1.0 / 3.0, 2.0 / 3.0, 0.25, 0.75 };
            for (int i = 0; i < fractions.Length; i++)
            {
                double edge = fractions[i] - PixelGrid.Beta;
                double toCentre = System.Math.Abs(edge - System.Math.Floor(edge) - 0.5);
                Assert.GreaterOrEqual(toCentre, 1.0 / 12.0 - 1e-12, "fraction " + fractions[i]);
            }
        }

        [Test]
        public void ImportedWorldSpritesShareOneDotSizeAndRetainTheirSilhouettes()
        {
            var grid = Resources.Load<WorldArtGrid>("WorldArt");
            Assert.IsNotNull(grid);
            var catalog = AssetDatabase.LoadAssetAtPath<DeepMineCatalog>("Assets/DeepMinePrototype/Data/DeepMineCatalog.asset");
            Assert.AreEqual(1.0, WorldArtGrid.PixelsPerMeter * WorldArtGrid.CellsPerDot * WorldConstants.CellSize, 1e-8);
            var atlas = grid.entries[0].variants[0].texture;
            Assert.AreEqual(FilterMode.Point, atlas.filterMode);
            Assert.AreEqual(1, atlas.mipmapCount);
            var pixels = atlas.GetPixels32();
            foreach (var entry in grid.entries)
            {
                for (int v = 0; v < entry.variants.Length; ++v)
                {
                    Sprite s = WorldArtGrid.Sprite(catalog, entry.path, v);
                    Assert.AreSame(entry.variants[v], s);
                    Assert.AreSame(atlas, s.texture, entry.path);
                    Assert.AreEqual(WorldArtGrid.PixelsPerMeter, s.pixelsPerUnit, entry.path);
                    Rect rect = s.rect;
                    bool visible = false;
                    for (int y = (int)rect.y; y < rect.yMax && !visible; y++)
                        for (int x = (int)rect.x; x < rect.xMax; x++)
                            visible |= pixels[y * atlas.width + x].a > 0;
                    Assert.IsTrue(visible, s.name);
                }
            }
            foreach (var kind in new[] { FacilityKind.HQ, FacilityKind.Outpost, FacilityKind.UpgradeTerminal,
                                        FacilityKind.WorkLamp, FacilityKind.SupplyCrate })
            {
                string path = FacilityRenderer.SpriteOf(kind);
                Sprite source = catalog.Sprite(path);
                Sprite art = WorldArtGrid.Sprite(catalog, path);
                Assert.AreEqual(source.bounds.size.x, art.bounds.size.x, WorldArtGrid.DotMeters / 2, path);
                Assert.AreEqual(source.bounds.size.y, art.bounds.size.y, WorldArtGrid.DotMeters / 2, path);
            }
            var grass = WorldArtGrid.Sprite(catalog, "TerrainDecoration/GrassEdge.png").rect;
            Assert.AreEqual(13, grass.width);
            int tips = 0;
            for (int x = (int)grass.x; x < grass.xMax; x++)
            {
                int i = (int)grass.y * atlas.width + x;
                Assert.Greater(pixels[i].a, 0);
                if (pixels[i + atlas.width].a > 0) tips++;
            }
            Assert.That(tips, Is.InRange(1, 12));
            for (int i = 0; i < 3; i++)
                Assert.AreEqual(20, WorldArtGrid.Sprite(catalog, "WorldPolish/Cloud_Soft.png", i).pixelsPerUnit);
        }

        [TestCase(FacilityKind.HQ)]
        [TestCase(FacilityKind.Outpost)]
        public void SalePointAtlasMatchesThePixelArtMaster(FacilityKind kind)
        {
            string path = FacilityRenderer.SpriteOf(kind);
            var sprite = WorldArtGrid.Sprite(null, path);
            var master = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.IsTrue(master.LoadImage(System.IO.File.ReadAllBytes("ArtSource/" + path)));
                Assert.AreEqual(master.width, sprite.rect.width);
                Assert.AreEqual(master.height, sprite.rect.height);
                var source = master.GetPixels32();
                var atlas = sprite.texture.GetPixels32();
                for (int y = 0; y < master.height; y++)
                {
                    int row = ((int)sprite.rect.y + y) * sprite.texture.width + (int)sprite.rect.x;
                    for (int x = 0; x < master.width; x++)
                        Assert.AreEqual(source[y * master.width + x], atlas[row + x], $"{kind} dot ({x}, {y})");
                }
            }
            finally { Object.DestroyImmediate(master); }
        }

        [Test]
        public void DepositColoursFollowDotsWhileHolesAndBuiltSurfacesKeepTheirShape()
        {
            GameWorld world = TestWorlds.New();
            var materials = world.Defs.Materials;
            var catalog = AssetDatabase.LoadAssetAtPath<DeepMineCatalog>("Assets/DeepMinePrototype/Data/DeepMineCatalog.asset");
            var palette = new MaterialPalette(materials, catalog);
            byte soil = materials.IdOf("Soil"), stone = materials.IdOf("Stone");
            var cells = new byte[WorldConstants.ChunkCellCount];
            int row = WorldConstants.ChunkSize - 3;
            cells[row * WorldConstants.ChunkSize + 2] = stone;
            for (int x = 0; x < 5; x++)
                Assert.AreEqual(stone, palette.PaintedMaterial(soil, cells, 0, x, -3, world.Generator));
            foreach (byte precise in new byte[] { 0, world.BridgeMaterial, palette.SelfLit })
                Assert.AreEqual(precise, palette.PaintedMaterial(precise, cells, 0, 1, -3, world.Generator));
            // The dot at x=255..259 spans two chunks. Its centre is in the next chunk.
            byte across = world.Generator.BaseMaterialAt(257, -3);
            Assert.AreEqual(across, palette.PaintedMaterial(soil, cells, 0, 255, -3, world.Generator));
            cells[row * WorldConstants.ChunkSize + 1] = across;
            Assert.AreEqual(across, palette.PaintedMaterial(soil, cells, 0, 256, -3, world.Generator));
        }

        [Test]
        public void TerrainGrainAndBackWallShareOneDotAcrossChunkBoundaries()
        {
            DeepMineCatalog catalog = AssetDatabase.LoadAssetAtPath<DeepMineCatalog>("Assets/DeepMinePrototype/Data/DeepMineCatalog.asset");
            MaterialDatabase materials = TestWorlds.Defs().Materials;
            MaterialPalette palette = new MaterialPalette(materials, catalog);
            byte soil = materials.IdOf("Soil");
            bool previous = MaterialPalette.BumpyBack;
            try
            {
                MaterialPalette.BumpyBack = true;
                bool varied = false;
                // Include dots spanning the -512 and +256 cm chunk seams and the 64 cm tile seam.
                foreach (int start in new[] { -515, -5, 0, 60, 255 })
                {
                    Color32 rock = palette.Sample(soil, start, start);
                    Color32 wall = palette.SampleBack(soil, start, start);
                    Assert.AreEqual(255, rock.a);
                    Assert.AreEqual(MaterialPalette.BackAlpha, wall.a);
                    varied |= !rock.Equals(palette.Sample(soil, start + 5, start));
                    for (int y = start; y < start + 5; y++)
                    {
                        for (int x = start; x < start + 5; x++)
                        {
                            Assert.AreEqual(rock, palette.Sample(soil, x, y));
                            Assert.AreEqual(wall, palette.SampleBack(soil, x, y));
                        }
                    }
                }
                Assert.IsTrue(varied, "Adjacent dots should still show the material grain");
            }
            finally
            {
                MaterialPalette.BumpyBack = previous;
            }
        }

        [Test]
        public void TerrainTexelsFollowTheTable()
        {
            const double budget = 3.48e6;
            // Close zooms: every cell while the view holds at most the budget (DESIGN.md 5.3 table, cautious budget).
            Assert.AreEqual(0, PixelGrid.TerrainLod(2f, 1920, 1080, budget));
            Assert.AreEqual(0, PixelGrid.TerrainLod(1.5f, 1920, 1080, budget));
            Assert.AreEqual(0, PixelGrid.TerrainLod(1f, 1920, 1080, budget));
            Assert.AreEqual(0, PixelGrid.TerrainLod(1.5f, 2560, 1440, budget));
            Assert.AreEqual(1, PixelGrid.TerrainLod(1f, 2560, 1440, budget), "1440 p1: 2 cm, 2 px");
            Assert.AreEqual(1, PixelGrid.TerrainLod(1f, 3440, 1440, budget));
            Assert.AreEqual(1, PixelGrid.TerrainLod(1.5f, 3840, 2160, budget), "4K p1.5: 2 cm, 3 px");
            Assert.AreEqual(1, PixelGrid.TerrainLod(1f, 3840, 2160, budget));
            Assert.AreEqual(0, PixelGrid.TerrainLod(6f, 3840, 2160, budget));
            // Wide zooms: blocks of 2 or 3 whole pixels.
            Assert.AreEqual(2, PixelGrid.TerrainLod(0.75f, 1920, 1080, budget), "4 cm, 3 px");
            Assert.AreEqual(2, PixelGrid.TerrainLod(0.5f, 1920, 1080, budget), "4 cm, 2 px");
            Assert.AreEqual(3, PixelGrid.TerrainLod(0.375f, 1920, 1080, budget), "8 cm, 3 px");
            Assert.AreEqual(3, PixelGrid.TerrainLod(0.25f, 3840, 2160, budget), "8 cm, 2 px");
        }
    }
}
