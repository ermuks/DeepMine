using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    public class PortraitTests
    {
        private const int Width = 20;
        private const int Height = 28;
        private const int Ink = 0x23212b;

        // Unity stores the bottom row first. Leave the transparent cells out of the palette.
        private static int Colour(Color32[] pixels, int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return -1;
            Color32 c = pixels[y * Width + x];
            return c.a == 0 ? -1 : (c.r << 16) | (c.g << 8) | c.b;
        }

        private static bool Filled(Color32[] pixels, int x, int y)
        {
            int c = Colour(pixels, x, y);
            return c != -1 && c != Ink;
        }

        [TestCase(0), TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5), TestCase(6)]
        public void RimIsExactlyOneDotAroundTheCombinedSilhouette(int variant)
        {
            Color32[] p = MinerPortrait.Raster(variant);
            Assert.AreEqual(Width * Height, p.Length);
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                byte alpha = p[y * Width + x].a;
                if (alpha != 0 && alpha != 255) Assert.Fail($"Soft edge at {x},{y}");
                if (Filled(p, x, y))
                {
                    if (x == 0 || y == 0 || x == Width - 1 || y == Height - 1)
                        Assert.Fail($"Clipped rim at {x},{y}");
                    continue;
                }
                bool adjacent = Filled(p, x - 1, y) || Filled(p, x + 1, y) ||
                                Filled(p, x, y - 1) || Filled(p, x, y + 1);
                if ((Colour(p, x, y) == Ink) != adjacent)
                    Assert.Fail($"Missing or extra outline dot at {x},{y}");
            }
        }

        // Require two separate runs in at least one row, without fixing the width of either feature.
        private static bool PairInBand(int low, int high, System.Func<int, int, bool> matches)
        {
            for (int y = low; y <= high; y++)
            {
                int runs = 0;
                bool previous = false;
                for (int x = 0; x < Width; x++)
                {
                    bool present = matches(x, y);
                    if (present && !previous) runs++;
                    previous = present;
                }
                if (runs == 2) return true;
            }
            return false;
        }

        private static bool Glove(Color32[] pixels, int left)
        {
            for (int y = 4; y <= 6; y++)
            for (int x = left; x < left + 3; x++)
            {
                int c = Colour(pixels, x, y);
                if (c == 0xc47742 || c == 0xffba63) return true;
            }
            return false;
        }

        [TestCase(0), TestCase(1), TestCase(2), TestCase(3), TestCase(4), TestCase(5), TestCase(6)]
        public void EyesGlovesAndBootsAreDistinctAtNativeSize(int variant)
        {
            Color32[] p = MinerPortrait.Raster(variant);
            Assert.IsTrue(PairInBand(11, 16, (x, y) => Colour(p, x, y) == 0xfff1c9), "eyes");
            Assert.IsTrue(Glove(p, 4), "right glove in front of the pack");
            Assert.IsTrue(Glove(p, 13), "left glove beside the bib");
            Assert.IsTrue(PairInBand(1, 3, (x, y) => Filled(p, x, y)), "boots");
        }

        [Test]
        public void AllSevenOverallsUseDistinctPalettes()
        {
            var palettes = new List<HashSet<int>>();
            for (int id = 0; id < 7; id++)
            {
                Color32[] p = MinerPortrait.Raster(id);
                var bib = new HashSet<int>();
                for (int y = 4; y <= 8; y++)
                for (int x = 7; x <= 12; x++)
                    if (Filled(p, x, y)) bib.Add(Colour(p, x, y));
                Assert.IsNotEmpty(bib);
                for (int other = 0; other < id; other++)
                    Assert.IsFalse(bib.SetEquals(palettes[other]), $"Matching bib colours on {other} and {id}");
                palettes.Add(bib);
            }
        }
    }
}
