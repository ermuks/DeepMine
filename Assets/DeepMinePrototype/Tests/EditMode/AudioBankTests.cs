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
        public void OfficeAndFieldEffectsAreShortMonoTakesWithHeadroom()
        {
            var names = new HashSet<string>();
            foreach (string name in new[] { "join", "forge", "winch", "passage", "reservoir", "promote" })
                names.Add(name);
            foreach (string group in new[] { "chip", "cart", "train", "meal", "bathe" })
                for (int i = 1; i <= (group is "meal" or "bathe" ? 2 : 3); i++)
                    names.Add(group + "_" + i);
            foreach (var clip in Resources.LoadAll<AudioClip>("ShiftSound"))
            {
                Assert.IsTrue(names.Remove(clip.name), clip.name);
                Assert.AreEqual(1, clip.channels, clip.name);
                Assert.AreEqual(48000, clip.frequency, clip.name);
                Assert.That(clip.length, Is.InRange(.1f, 1.6f), clip.name);
                var samples = new float[clip.samples];
                Assert.IsTrue(clip.GetData(samples, 0), clip.name);
                float peak = 0;
                foreach (float sample in samples) peak = Mathf.Max(peak, Mathf.Abs(sample));
                Assert.That(peak, Is.InRange(.1f, .631f), clip.name);
                Assert.Less(Mathf.Abs(samples[samples.Length-1]), .001f, clip.name);
            }
            CollectionAssert.IsEmpty(names, string.Join(", ", names));
        }

        [Test]
        public void FirstOilStereoPartsCoverTheJourneyAndMedal()
        {
            foreach (string part in new[] { "Score", "Foley", "Steady", "Pressure" })
            {
                var clip = Resources.Load<AudioClip>("FirstOil/FirstOil" + part);
                Assert.NotNull(clip, part);
                Assert.AreEqual(2, clip.channels, part);
                Assert.AreEqual(48000, clip.frequency, part);
                Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, clip.loadType, part);
                Assert.AreEqual(part == "Score" || part == "Foley" ? 17.6f : 3.6f, clip.length, .005f, part);
                var samples = new float[clip.channels * clip.frequency / 10];
                // Check 100 ms of decoded audio at each sync point, not just the file name.
                float[] markers = part switch
                {
                    "Foley" => new[] { 0f, 2.3f, 4.4f, 6.4f, 8.35f, 10.24f, 11.5f,
                        12.4f, 12.74f, 13.08f, 13.42f, 13.76f, 15.2f },
                    "Score" => new[] { .2f, 5.2f, 12.4f, 15.2f, 16f },
                    "Steady" => new[] { .35f, 1.03f, 1.71f, 2.39f, 2.5f },
                    _ => new[] { .4f, .54f, .9f, 1.2f, 1.85f, 2.66f }
                };
                void ReadWindow(float at) =>
                    Assert.IsTrue(clip.GetData(samples, Mathf.RoundToInt(at * clip.frequency)), part);
                float PowerAt(float at)
                {
                    ReadWindow(at);
                    float power = 0;
                    foreach (float sample in samples) power += sample * sample;
                    return power / samples.Length;
                }
                foreach (float at in markers)
                    Assert.Greater(PowerAt(at), .0001f, $"{part} at {at}s");
                // Pressure has a lull before its last release, unlike the regular pump.
                if (part == "Pressure")
                    Assert.Greater(PowerAt(2.66f), 4 * PowerAt(2.5f));
                if (part == "Foley")
                {
                    // OilAnimation.Print lights section 4 on the right first,
                    // then travels through the centre to section 0 on the left.
                    float previous = float.PositiveInfinity;
                    for (int i = 0; i < 5; i++)
                    {
                        ReadWindow(12.4f + .34f * i);
                        float left = 0, right = 0;
                        for (int j = 0; j < samples.Length; j += 2)
                        {
                            left += samples[j] * samples[j];
                            right += samples[j+1] * samples[j+1];
                        }
                        float balance = right / left;
                        Assert.Less(balance, previous, $"Light {i}");
                        if (i == 0) Assert.Greater(balance, 1f);
                        if (i == 4) Assert.Less(balance, 1f);
                        previous = balance;
                    }
                }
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
