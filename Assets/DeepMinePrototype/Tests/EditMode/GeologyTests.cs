using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// The 22-stage geology (2026-12-10): which rock each stage digs, which resource it newly finds, that the pickaxe of a
    /// stage breaks its ground, and that old saves' material ids keep their meaning. Shares are sampled from the generator.
    /// </summary>
    [StageRules]
    public class GeologyTests
    {
        private static readonly string[] NewResource =
        {
            "Soil", "Stone", "Coal", "IronOre", "CopperOre", "Tin", "Zinc", "Nickel", "Obsidian", "SilverOre", "Amethyst", "Topaz",
            "Aquamarine", "GoldOre", "Platinum", "EmeraldOre", "Sapphire", "RubyOre", "Peridot", "DiamondOre", "BlueDiamond", "RedDiamond"
        };
        private static readonly string[] HostRock =
        {
            "Soil", "Stone", "Sandstone", "Sandstone", "Limestone", "Limestone", "Limestone", "Limestone", "Basalt", "Basalt", "Granite",
            "Granite", "Granite", "Granite", "Granite", "Gneiss", "Gneiss", "Gneiss", "Peridotite", "Peridotite", "Peridotite", "Peridotite"
        };

        /// <summary>Share of each material id in the stage's depth band (caves and other air left out).</summary>
        private static double[] Shares(GameWorld w, int stage)
        {
            long top = (long)Math.Round(w.StageDepthOf(stage - 1) * 100.0);
            long bottom = (long)Math.Round(w.StageDepthOf(stage) * 100.0);
            long[] count = new long[256];
            long total = 0;
            long stepY = Math.Max(3, (bottom - top) / 160);
            for (long d = top + 1; d < bottom; d += stepY)
            {
                for (long x = -3000; x < 3000; x += 11)
                {
                    byte m = w.Generator.MaterialAt(x, -d);
                    if (m == 0)
                    { continue; }
                    count[m]++;
                    total++;
                }
            }
            double[] share = new double[256];
            for (int i = 0; i < 256; i++)
            {
                share[i] = total > 0 ? count[i] / (double)total : 0.0;
            }
            return share;
        }

        [Test]
        public void EachStageDigsItsRockAndFindsItsNewResource()
        {
            GameWorld w = TestWorlds.New();
            Assert.AreEqual(22, NewResource.Length);
            string log = "";
            for (int s = 1; s <= 22; s++)
            {
                double[] share = Shares(w, s);
                byte rock = w.Defs.Materials.IdOf(HostRock[s - 1]);
                byte found = w.Defs.Materials.IdOf(NewResource[s - 1]);
                int most = 0;
                for (int i = 1; i < 256; i++)
                {
                    if (share[i] > share[most])
                    {
                        most = i;
                    }
                }
                log += "stage " + s + ": " + HostRock[s - 1] + " " + (share[rock] * 100).ToString("0") + "%, " + NewResource[s - 1] + " " + (share[found] * 100).ToString("0.0") + "% | mix";
                for (int i = 1; i < 256; i++)
                {
                    if (share[i] >= 0.0005)
                    {
                        log += " " + w.Defs.Materials.Get((byte)i).Key + "=" + share[i].ToString("0.0000");
                    }
                }
                log += "\n";
                Assert.AreEqual(rock, most, "stage " + s + " is mostly " + HostRock[s - 1] + "\n" + log);
                if (s >= 3)
                {
                    Assert.Greater(share[found], 0.02, "stage " + s + " finds " + NewResource[s - 1] + "\n" + log);
                    Assert.Less(share[found], 0.25, "stage " + s + ": " + NewResource[s - 1] + " stays a find, not the ground\n" + log);
                }
                if (s >= 3 && s < 22)
                {
                    byte next = w.Defs.Materials.IdOf(NewResource[s]);
                    Assert.Less(share[next], 0.002, "stage " + (s + 1) + "'s resource is not found earlier, in stage " + s + " (only where the vein's edge touches)");
                }
            }
            TestContext.WriteLine(log);
        }

        [Test]
        public void EachStagesPickaxeBreaksItsGroundAndEachFindIsWorthMore()
        {
            GameWorld w = TestWorlds.New();
            long last = 0;
            for (int s = 1; s <= 22; s++)
            {
                double[] share = Shares(w, s);
                int power = w.StagePower(s);
                double hardRock = 0.0;
                for (int i = 1; i < 256; i++)
                {
                    MaterialDef d = w.Defs.Materials.Get((byte)i);
                    if (share[i] <= 0.0 || d == null || d.Hardness >= 99 || d.Hardness <= power)
                    { continue; }
                    // The next layer's rough top may reach into the band (as the stone always did under the soil): rock only, and little.
                    Assert.IsTrue(d.IsRock, "stage " + s + " (power " + power + ") breaks every find, " + d.Key + " too");
                    hardRock += share[i];
                }
                Assert.Less(hardRock, 0.05, "stage " + s + ": rock too hard for its pickaxe");
                Assert.GreaterOrEqual(power, w.StagePower(Math.Max(1, s - 1)), "the strength never drops");
                long cents = w.Defs.Materials.Get(w.Defs.Materials.IdOf(NewResource[s - 1])).SellCents;
                if (s >= 3)
                {
                    Assert.Greater(cents, last, "stage " + s + "'s find sells for more than the one before");
                }
                last = cents;
            }
        }

        [Test]
        public void OldMaterialIdsKeepTheirMeaning()
        {
            GameWorld w = TestWorlds.New();
            string[] old =
            {
                "Soil", "Sand", "Gravel", "Stone", "Coal", "CopperOre", "IronOre", "Obsidian", "SilverOre", "GoldOre", "RubyOre", "EmeraldOre",
                "DiamondOre", "Basalt", "DeepCrystal", "AbyssOre", "AncientOre", "Bridge", "OilShale", "CrudeOil", "Granite", "Quartz", "Amethyst", "Magma"
            };
            for (int i = 0; i < old.Length; i++)
            {
                Assert.AreEqual(i + 1, w.Defs.Materials.IdOf(old[i]), old[i] + " keeps id " + (i + 1) + " (saves store ids)");
            }
            Assert.IsTrue(w.Defs.Materials.Get(w.Defs.Materials.IdOf("Gneiss")).IsRock);
            Assert.IsFalse(w.Defs.Materials.Get(w.Defs.Materials.IdOf("Gneiss")).IsRare, "a rock is never the rare find");
            Assert.IsTrue(w.Defs.Materials.Get(w.Defs.Materials.IdOf("RedDiamond")).IsRare);
        }
    }
}
