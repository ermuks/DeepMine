using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    public class AudioBankTests
    {
        [TestCase(99, 0, 0, 0, 0, 1, "earth")]
        [TestCase(3, 3, 5, 0, 0, 1, "earth")]
        [TestCase(4, 0, 3, 3, 0, 1, "stone")]
        [TestCase(0, 0, 5, 0, 3, 3, "ore")]
        [TestCase(1, 1, 2, 0, 1, 1, "earth")]
        [TestCase(0, 0, 1, 1, 1, 1, "stone")]
        [TestCase(0, 0, 0, 0, 0, 0, "blocked")]
        public void ImpactUsesCellTotalsAcrossEachSoundFamily(int soil, int sand, int stone,
            int coal, int copper, int gold, string expected)
        {
            MaterialDatabase materials = TestWorlds.Defs().Materials;
            var result = new StrikeResult(materials.Count);
            result.ByMaterial[materials.IdOf("Soil")] = soil;
            result.ByMaterial[materials.IdOf("Sand")] = sand;
            result.ByMaterial[materials.IdOf("Stone")] = stone;
            result.ByMaterial[materials.IdOf("Coal")] = coal;
            result.ByMaterial[materials.IdOf("CopperOre")] = copper;
            result.ByMaterial[materials.IdOf("GoldOre")] = gold;
            result.Removed = soil + sand + stone + coal + copper + gold;
            if (gold > 0) result.BestMaterial = materials.IdOf("GoldOre");

            Assert.AreEqual(expected, MineAudio.DominantImpact(result, materials));
        }

        [Test]
        public void AllGameplayAndUiClipsArePresent()
        {
            var names = new HashSet<string>();
            foreach (AudioClip c in Resources.LoadAll<AudioClip>("MineSound"))
            {
                Assert.IsTrue(names.Add(c.name), c.name);
                Assert.Greater(c.samples, 0, c.name);
                Assert.Greater(c.frequency, 22000, c.name);
                bool bed = c.name == "surface" || c.name == "cave" || c.name == "rain" ||
                    c.name == "roseKeys" || c.name == "roseMallet";
                Assert.AreEqual(bed ? 2 : 1, c.channels, c.name);
                if (bed) Assert.Greater(c.length, 12, c.name);
            }
            foreach (string id in new[] { "surface", "cave", "rain", "roseKeys", "roseMallet", "clear", "depart", "return", "tired",
                "full", "throw", "hire", "upgrade", "back", "reject", "open" })
                Assert.IsTrue(names.Contains(id), id);
            foreach (string id in new[] { "swing", "earth", "stone", "ore", "blocked", "step", "rung", "land", "collect",
                "sale", "blast", "paper", "click", "toggle" })
            {
                int takes = id == "earth" || id == "stone" || id == "ore" ? 6 : id == "swing" ? 3 : 2;
                for (int i = 1; i <= takes; i++) Assert.IsTrue(names.Contains(id + "_" + i), id);
            }
        }

        [Test]
        public void MusicLayersShareOneTimelineAndStreamFromDisk()
        {
            var keys = Resources.Load<AudioClip>("MineSound/roseKeys");
            var mallet = Resources.Load<AudioClip>("MineSound/roseMallet");
            Assert.AreEqual(keys.frequency, mallet.frequency);
            Assert.AreEqual(keys.samples, mallet.samples);
            Assert.AreEqual(AudioClipLoadType.Streaming, keys.loadType);
            Assert.AreEqual(AudioClipLoadType.Streaming, mallet.loadType);
        }
    }
}
