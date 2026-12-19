using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Sample the shipped generator across the stage bands. Multiple veins can start in one stage,
    /// and existing veins continue in the deep stages. Saves store the original material ids.
    /// </summary>
    [StageRules]
    public class GeologyTests
    {
        private static readonly string[][] NewFinds =
        {
            Array.Empty<string>(),
            new[] { "Coal", "IronOre" },
            new[] { "CopperOre", "Tin", "Zinc" },
            new[] { "Nickel", "Obsidian" },
            new[] { "SilverOre", "Amethyst", "Topaz" },
            new[] { "Aquamarine", "GoldOre", "Platinum", "EmeraldOre", "Sapphire" },
            new[] { "RubyOre", "Peridot", "DiamondOre", "BlueDiamond", "RedDiamond" }
        };
        private static readonly string[] Persistent = { "Peridot", "DiamondOre", "BlueDiamond", "RedDiamond" };
        private static readonly string[] HostRock =
        {
            "Stone", "Sandstone", "Limestone", "Limestone", "Granite", "Granite",
            "Peridotite", "Peridotite", "Peridotite", "Peridotite",
            "Peridotite", "Peridotite", "Peridotite", "Peridotite"
        };

        private static DepositDef FirstVein(GameWorld w, string key)
        {
            DepositDef first = null;
            foreach (var vein in w.Defs.WorldGen.deposits)
                if (vein.material == key && (first == null || vein.minDepth < first.minDepth))
                    first = vein;
            return first;
        }

        /// <summary>Share of each material id in the stage's depth band (caves and other air left out).</summary>
        private static double[] Shares(GameWorld w, int stage, out long[] shallowest)
        {
            long top = (long)Math.Round(w.StageDepthOf(stage - 1) * 100.0);
            long bottom = (long)Math.Round(w.StageDepthOf(stage) * 100.0);
            long[] count = new long[256];
            shallowest = new long[count.Length];
            long total = 0;
            long stepY = Math.Max(3, (bottom - top) / 160);
            for (long d = top + 1; d < bottom; d += stepY)
            {
                for (long x = -3000; x < 3000; x += 11)
                {
                    byte m = w.Generator.MaterialAt(x, -d);
                    if (m == 0)
                    { continue; }
                    if (count[m] == 0) shallowest[m] = d;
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
        public void StageBandsContainTheirHostRocksAndVeinsInDepthOrder()
        {
            GameWorld w = TestWorlds.New();
            double[] goals = { 3, 10, 25, 50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000 };
            Assert.AreEqual(goals.Length, HostRock.Length);
            Assert.AreEqual(goals.Length, w.FinalStageNumber);
            double lastStart = 0;
            for (int s = 1; s <= goals.Length; s++)
            {
                double top = w.StageDepthOf(s - 1), bottom = w.StageDepthOf(s);
                Assert.AreEqual(goals[s - 1], bottom, "stage " + s);
                double[] share = Shares(w, s, out long[] shallowest);
                byte rock = w.Defs.Materials.IdOf(HostRock[s - 1]);
                int most = 0;
                for (int i = 1; i < 256; i++)
                {
                    if (s == 1 && share[i] > 0)
                    {
                        MaterialDef ground = w.Defs.Materials.Get((byte)i);
                        Assert.IsTrue(ground.IsRock, "stage 1 must not contain " + ground.Key);
                    }
                    if (share[i] > share[most])
                    {
                        most = i;
                    }
                }
                Assert.AreEqual(rock, most, "stage " + s + " is mostly " + HostRock[s - 1]);
                // The wider bands now cross the basalt and gneiss strata without either being dominant.
                if (s == 4 || s == 5)
                    Assert.Greater(share[w.Defs.Materials.IdOf("Basalt")], 0.1, "stage " + s + " lacks basalt");
                if (s == 6 || s == 7)
                    Assert.Greater(share[w.Defs.Materials.IdOf("Gneiss")], 0.1, "stage " + s + " lacks gneiss");
                foreach (string key in s <= NewFinds.Length ? NewFinds[s - 1] : Persistent)
                {
                    var vein = FirstVein(w, key);
                    Assert.IsNotNull(vein, key);
                    if (s <= NewFinds.Length)
                    {
                        Assert.Greater(vein.minDepth, lastStart, key);
                        Assert.GreaterOrEqual(vein.minDepth, top, key);
                        Assert.Less(vein.minDepth, bottom, key);
                        lastStart = vein.minDepth;
                    }
                    // Some new veins cover only the last few metres of a long stage.
                    double fraction = (bottom - Math.Max(top, vein.minDepth)) / (bottom - top);
                    double found = share[w.Defs.Materials.IdOf(key)];
                    Assert.Greater(found, 0.02 * fraction, "stage " + s + " lacks " + key);
                    Assert.Less(found, 0.25, "stage " + s + " is overfilled with " + key);
                }
                // Check the upper fringe too, including veins starting just below a stage boundary.
                for (int future = s; future < NewFinds.Length; ++future)
                {
                    foreach (string key in NewFinds[future])
                    {
                        long first = shallowest[w.Defs.Materials.IdOf(key)];
                        if (first == 0) continue;
                        var vein = FirstVein(w, key);
                        Assert.IsNotNull(vein, key);
                        Assert.GreaterOrEqual(first, (long)Math.Round((vein.minDepth - vein.fadeMeters) * 100),
                            "stage " + s + " contains " + key + " before its upper edge");
                    }
                }
            }
        }

        [Test]
        public void EachStagesPickaxeBreaksItsGroundAndEachFindIsWorthMore()
        {
            GameWorld w = TestWorlds.New();
            long last = w.Defs.Materials.Get(w.Defs.Materials.IdOf("Stone")).SellCents;
            for (int s = 1; s <= HostRock.Length; s++)
            {
                double[] share = Shares(w, s, out long[] shallowest);
                int power = w.StagePower(s);
                w.StageNumber = s;
                w.Rights.FloorCellY = w.StageFloorCellY;
                double hardRock = 0.0;
                for (int i = 1; i < share.Length; i++)
                {
                    if (share[i] <= 0.0) continue;
                    MaterialDef d = w.Defs.Materials.Get((byte)i);
                    Assert.IsNotNull(d);
                    if (d.Hardness >= 99) continue;
                    Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(w.Player.Gate, (byte)i, 0, -shallowest[i]),
                        "stage " + s + " must allow mining " + d.Key);
                    if (d.Hardness <= power) continue;
                    // Nominal power excludes a harder layer's jitter or the fringe of a deeper vein.
                    if (!d.IsRock)
                    {
                        var vein = FirstVein(w, d.Key);
                        Assert.IsNotNull(vein, d.Key);
                        Assert.GreaterOrEqual(vein.minDepth, w.StageGoalDepth, d.Key);
                    }
                    hardRock += share[i];
                }
                Assert.Less(hardRock, 0.05, "stage " + s + ": rock too hard for its pickaxe");
                Assert.GreaterOrEqual(power, w.StagePower(Math.Max(1, s - 1)), "the strength never drops");
                if (s > NewFinds.Length) continue;
                foreach (string key in NewFinds[s - 1])
                {
                    MaterialDef find = w.Defs.Materials.Get(w.Defs.Materials.IdOf(key));
                    Assert.LessOrEqual(find.Hardness, power, "stage " + s + " " + key);
                    Assert.Greater(find.SellCents, last, "stage " + s + " " + key);
                    last = find.SellCents;
                }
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
