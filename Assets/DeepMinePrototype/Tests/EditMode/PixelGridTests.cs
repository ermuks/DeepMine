using NUnit.Framework;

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
