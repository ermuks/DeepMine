using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    public class AudioBankTests
    {
        [TestCase(99, 0, 0, 0, 0, 1, "earth")]
        [TestCase(3, 3, 5, 0, 0, 1, "stone")]
        [TestCase(4, 0, 3, 3, 0, 1, "earth")]
        [TestCase(1, 4, 2, 3, 1, 1, "sand")]
        [TestCase(1, 0, 2, 4, 1, 1, "softrock")]
        [TestCase(0, 0, 5, 0, 3, 3, "ore")]
        [TestCase(2, 2, 2, 2, 1, 1, "earth")]
        [TestCase(0, 2, 2, 2, 1, 1, "sand")]
        [TestCase(0, 0, 2, 2, 1, 1, "softrock")]
        [TestCase(0, 0, 2, 0, 1, 1, "stone")]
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

        [TestCase("Soil", "earth")]
        [TestCase("CrudeOil", "earth")]
        [TestCase("Sand", "sand")]
        [TestCase("Gravel", "sand")]
        [TestCase("Sandstone", "softrock")]
        [TestCase("Limestone", "softrock")]
        [TestCase("Coal", "softrock")]
        [TestCase("OilShale", "softrock")]
        [TestCase("Stone", "stone")]
        [TestCase("Granite", "stone")]
        [TestCase("Basalt", "stone")]
        [TestCase("Obsidian", "ore")]
        [TestCase("Peridotite", "ore")]
        [TestCase("Gneiss", "ore")]
        [TestCase("IronOre", "ore")]
        [TestCase("BlueDiamond", "ore")]
        public void SingleMaterialSelectsItsRecording(string key, string expected)
        {
            MaterialDatabase materials = TestWorlds.Defs().Materials;
            var result = new StrikeResult(materials.Count) { Removed = 1 };
            result.ByMaterial[materials.IdOf(key)] = 1;
            Assert.AreEqual(expected, MineAudio.DominantImpact(result, materials), key);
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
                    c.name == "music";
                Assert.AreEqual(bed ? 2 : 1, c.channels, c.name);
                if (bed) Assert.Greater(c.length, 12, c.name);
            }
            foreach (string id in new[] { "surface", "cave", "rain", "music", "skills", "resumes", "crew", "atlas", "journal",
                "spring", "cavern", "fossil", "crystal", "oil", "partition", "relic", "magma", "install", "clear", "depart", "return", "tired",
                "full", "throw", "hire", "upgrade", "back", "reject", "open" })
                Assert.IsTrue(names.Contains(id), id);
            foreach (string id in new[] { "swing", "earth", "sand", "softrock", "stone", "ore", "blocked", "step", "rung", "land", "collect",
                "sale", "blast", "paper", "click", "hover", "toggle", "vein", "seam", "wet" })
            {
                int takes = id switch
                {
                    "earth" or "sand" or "softrock" or "stone" or "ore" => 6,
                    "step" => 5,
                    "swing" or "click" or "hover" or "collect" or "rung" or "vein" or "seam" => 3,
                    _ => 2
                };
                for (int i = 1; i <= takes; i++) Assert.IsTrue(names.Contains(id + "_" + i), id);
            }
        }

        [Test]
        public void OneTwoMinuteTrackStreamsFromDisk()
        {
            var song = Resources.Load<AudioClip>("MineSound/music");
            Assert.IsNotNull(song);
            Assert.AreEqual(120f, song.length, .05f);
            Assert.AreEqual(AudioClipLoadType.Streaming, song.loadType);
            Assert.IsNull(Resources.Load<AudioClip>("MineSound/roseKeys"));
            Assert.IsNull(Resources.Load<AudioClip>("MineSound/roseMallet"));
        }

        [TestCase(FindKind.Seam, false, "seam")]
        [TestCase(FindKind.Seam, true, "wet")]
        [TestCase(FindKind.Spring, true, "spring")]
        [TestCase(FindKind.Vein, false, "vein")]
        [TestCase(FindKind.Cavern, false, "cavern")]
        [TestCase(FindKind.Partition, false, "partition")]
        [TestCase(FindKind.Oil, false, "oil")]
        [TestCase(FindKind.Crystal, false, "crystal")]
        [TestCase(FindKind.Fossil, false, "fossil")]
        [TestCase(FindKind.None, false, null)]
        public void DiscoveryUsesOneMatchingFamily(FindKind kind, bool wet, string cue)
        {
            var find = new DigFind(2, -3, kind) { Side = new SideTrace { Wet = wet } };
            Assert.AreEqual(cue, MineAudio.Discovery(find));
        }
    }
}
