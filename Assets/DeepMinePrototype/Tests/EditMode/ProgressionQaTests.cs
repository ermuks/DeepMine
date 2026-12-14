using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;

namespace DeepMine.Tests
{
    /// <summary>
    /// Independent QA of WP2a: worker levels, XP from sold weight, mining rights on every path and the save migration
    /// (D9 policy (b)). Expected values are written by hand from the spec (01_MASTER_PROMPT 3.1, 3.2, 12, 13),
    /// pack/data/level_xp.json, MaterialCatalog.json grams per cell and the design tier table. The code under test is
    /// driven through its public game paths and never asked for an expected value.
    /// </summary>
    [SpecData]
    public class ProgressionQaTests
    {
        /// <summary>1 m: soil stratum (tier 1).</summary>
        private const long SoilY = -100;
        /// <summary>4 m: gravel stratum (tier 1) in every column (its boundaries jitter within 2..3 m and 6..8 m).</summary>
        private const long GravelY = -400;
        /// <summary>20 m: stone stratum (tier 2) in every column.</summary>
        private const long StoneY = -2000;
        /// <summary>400 m: basalt stratum (tier 4) in every column.</summary>
        private const long BasaltY = -40000;
        private const string WorkerLevelFields = ",\"level\":-?\\d+,\"xpMilli\":-?\\d+,\"startLevel\":-?\\d+,\"earnedXpMilli\":-?\\d+,\"soldGrams\":-?\\d+";
        // MaterialCatalog.json massGramsPerCell and each material's tier (spec 3.1 for the six named ores, design 2.6 for the rest).
        private static readonly string[] Keys = { "Soil", "Sand", "Gravel", "Stone", "Coal", "CopperOre", "IronOre", "Basalt", "OilShale", "CrudeOil", "SilverOre", "GoldOre", "Obsidian", "RubyOre", "EmeraldOre", "DiamondOre", "DeepCrystal", "AncientOre", "AbyssOre" };
        private static readonly long[] GramsPerCell = { 150, 160, 180, 270, 140, 350, 500, 290, 300, 90, 350, 400, 250, 400, 275, 350, 500, 700, 750 };
        private static readonly int[] TierOfKey = { 1, 1, 1, 2, 3, 3, 4, 4, 4, 4, 5, 5, 6, 6, 6, 6, 6, 6, 6 };
        // Spec 3.1 by tier (index = tier): XP per kg and the level that may mine it.
        private static readonly long[] XpPerKg = { 0, 1, 2, 4, 8, 16, 32 };
        private static readonly int[] RequiredLevel = { 0, 1, 10, 20, 30, 40, 50 };
        // level_xp.json cumulative_xp_at_level of Lv1..Lv60 (XP).
        private static readonly long[] CumulativeXp = { 0, 100, 210, 330, 470, 630, 800, 990, 1210, 1450, 1720, 2020, 2350, 2720, 3140, 3610, 4130, 4710, 5360, 6080, 6890, 7790, 8790, 9910, 11160, 12560, 14120, 15860, 17800, 19970, 22390, 25090, 28100, 31460, 35210, 39400, 44080, 49300, 55130, 61630, 68890, 76990, 86030, 96120, 107380, 119950, 133980, 149640, 167120, 186630, 208400, 232700, 259820, 290090, 323880, 361590, 403680, 450660, 503090, 561610 };

        // ------------------------------------------------------------------ hand oracle

        private static int KeyIndex(string key)
        {
            for (int i = 0; i < Keys.Length; i++)
            {
                if (string.Equals(Keys[i], key, StringComparison.OrdinalIgnoreCase))
                { return i; }
            }
            return -1;
        }

        /// <summary>Hand XP of whole cells (milli-XP): cells x grams per cell x XP per kg of the material's tier.</summary>
        private static long HandXp(string key, long cells)
        {
            int k = KeyIndex(key);
            Assert.GreaterOrEqual(k, 0, key);
            return cells * GramsPerCell[k] * XpPerKg[TierOfKey[k]];
        }

        private static long HandXp(GameWorld w, SaleReceipt r)
        {
            long xp = 0;
            for (int i = 0; i < r.Lines.Count; i++)
            {
                xp += HandXp(w.Defs.Materials.Get(r.Lines[i].Key).Key, r.Lines[i].Value);
            }
            return xp;
        }

        private static long HandGrams(GameWorld w, SaleReceipt r)
        {
            long g = 0;
            for (int i = 0; i < r.Lines.Count; i++)
            {
                int k = KeyIndex(w.Defs.Materials.Get(r.Lines[i].Key).Key);
                Assert.GreaterOrEqual(k, 0);
                g += r.Lines[i].Value * GramsPerCell[k];
            }
            return g;
        }

        private static long CumMilli(int level)
        {
            return CumulativeXp[level - 1] * 1000L;
        }

        /// <summary>Hand level after a gain: the highest level whose cumulative XP the total reaches (level_xp.json table).</summary>
        private static void HandLevel(int level, long xpMilli, long gainMilli, out int toLevel, out long toXpMilli)
        {
            long total = CumMilli(level) + xpMilli + gainMilli;
            Assert.Less(total, CumMilli(60), "the hand table ends at level 60");
            int l = level;
            while (CumMilli(l + 1) <= total)
            {
                l++;
            }
            toLevel = l;
            toXpMilli = total - CumMilli(l);
        }

        private static int HandTier(int level)
        {
            int t = 1;
            for (int k = 2; k < RequiredLevel.Length; k++)
            {
                if (RequiredLevel[k] <= level)
                {
                    t = k;
                }
            }
            return t;
        }

        // ------------------------------------------------------------------ fixtures

        private static GameWorld World(ulong seed)
        {
            return TestWorlds.NewWithoutCaves(seed);
        }

        private static byte Id(GameWorld w, string key)
        {
            return w.Defs.Materials.IdOf(key);
        }

        /// <summary>A worker of this level on the surface beside the camp, with room for any test load.</summary>
        private static WorkerAgent Hire(GameWorld w, int level)
        {
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 4.0 + (w.Crew.Workers.Count % 16) * 0.3, 0.0, level);
            a.Backpack.CapacityGrams = long.MaxValue / 4;
            return a;
        }

        private static void Stow(GameWorld w, Agent a, string key, long cells)
        {
            byte id = Id(w, key);
            a.Backpack.Add(id, cells, w.Defs.Materials.Get(id).MassGrams);
        }

        /// <summary>The game's sale path: cells in the agent's backpack, sold at a camp (GameWorld.SellBackpack).</summary>
        private static SaleReceipt SellCells(GameWorld w, Agent a, string key, long cells)
        {
            Stow(w, a, key, cells);
            return w.SellBackpack(a, null);
        }

        private static Backpack BigBag(GameWorld w)
        {
            return new Backpack(w.Defs.Materials.Count, long.MaxValue / 4);
        }

        /// <summary>Makes one cell this material (SetCell only fills air, so the cell is emptied first).</summary>
        private static void Put(GameWorld w, long x, long y, byte mat)
        {
            w.Terrain.RemoveCell(x, y);
            Assert.IsTrue(w.Terrain.SetCell(x, y, mat), "test cell placed");
        }

        private static void Fill(GameWorld w, long x0, long y0, long x1, long y1, byte mat)
        {
            w.Terrain.BeginBatch();
            try
            {
                for (long y = y0; y <= y1; y++)
                {
                    for (long x = x0; x <= x1; x++)
                    {
                        w.Terrain.RemoveCell(x, y);
                        w.Terrain.SetCell(x, y, mat);
                    }
                }
            }
            finally
            {
                w.Terrain.EndBatch();
            }
        }

        private static long CountMat(GameWorld w, long x0, long y0, long x1, long y1, byte mat)
        {
            long n = 0;
            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    if (w.Terrain.GetMaterial(x, y) == mat)
                    {
                        n++;
                    }
                }
            }
            return n;
        }

        private static StrikeResult StrikeCell(GameWorld w, MineGate g, long x, long y, Backpack bag)
        {
            return w.Mining.Strike(MiningShape.Make(MiningShapeType.Square, 1, 1, x, y, 1f, 0f), g, bag, new StrikeResult(w.Defs.Materials.Count));
        }

        /// <summary>The first solid cell straight under the agent's feet.</summary>
        private static void FloorBelow(GameWorld w, Agent a, out long fx, out long fy)
        {
            fx = DMath.CellOfMeters(a.Motor.X);
            fy = DMath.CellOfMeters(a.Motor.Y + 0.05);
            for (int i = 0; i < 400 && !w.Terrain.IsSolid(fx, fy); i++)
            {
                fy--;
            }
            Assert.IsTrue(w.Terrain.IsSolid(fx, fy), "floor under the agent");
        }

        /// <summary>One swing through the agent's own path (BeginSwing, UpdateSwing, DoImpact, OnStrikeCompleted), no AI.</summary>
        private static void SwingOnce(GameWorld w, Agent a, long x, long y, Action beforeImpact)
        {
            long strikes = a.LifetimeStrikes;
            a.BeginSwing(w, x, y);
            if (beforeImpact != null)
            {
                beforeImpact();
            }
            for (int i = 0; i < 1200 && a.IsSwinging; i++)
            {
                a.UpdateSwing(w, 1f / 60f);
            }
            Assert.IsFalse(a.IsSwinging, "the swing ended");
            Assert.AreEqual(strikes + 1, a.LifetimeStrikes, "the blow landed");
        }

        private static StrikeResult RunJob(GameWorld w, MiningShape shape, MineGate g, Backpack bag, Action afterBegin)
        {
            StrikeResult r = new StrikeResult(w.Defs.Materials.Count);
            MiningJob job = w.Mining.BeginJob(shape, g, bag, r);
            if (afterBegin != null)
            {
                afterBegin();
            }
            int guard = 0;
            while (!w.Mining.StepJob(job, 20000))
            {
                guard++;
                Assert.Less(guard, 100000, "the job ends");
            }
            return r;
        }

        private static string Json(GameWorld w)
        {
            return JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave()));
        }

        private static string NoTime(string json)
        {
            return Regex.Replace(json, "\"savedAtUtc\":\"[^\"]*\"", "");
        }

        private static GameWorld LoadJson(string json)
        {
            SaveData d = JsonUtility.FromJson<SaveData>(json);
            GameWorld b = World((ulong)d.seed);
            SaveSystem.Apply(b, d);
            return b;
        }

        /// <summary>The same save as written by a build before levels: no schema, no markers, no worker level fields.</summary>
        private static string ToLegacy(string json, int workers)
        {
            Assert.AreEqual(workers, Regex.Matches(json, WorkerLevelFields).Count, "every worker carries its level fields");
            string s = Regex.Replace(json, WorkerLevelFields, "");
            s = Regex.Replace(s, ",\"progression\":\\d+", "");
            s = Regex.Replace(s, ",\"tierFirstSoldAt\":\\[[^\\]]*\\]", "");
            s = Regex.Replace(s, ",\"tierFirstQualifiedAt\":\\[[^\\]]*\\]", "");
            Assert.IsFalse(s.Contains("\"progression\""), "schema key gone");
            Assert.IsFalse(s.Contains("\"xpMilli\""), "worker XP gone");
            Assert.IsFalse(s.Contains("\"startLevel\""), "worker start level gone");
            Assert.IsFalse(s.Contains("tierFirst"), "markers gone");
            return s;
        }

        /// <summary>A crew from before levels: the crew.power level decides its legacy power; everyone on the surface.</summary>
        private static GameWorld LegacySource(ulong seed, int crewPowerLevel, int workers)
        {
            GameWorld a = World(seed);
            a.Upgrades.SetLevel("crew.recruit", 1);
            a.Upgrades.SetLevel("crew.power", crewPowerLevel);
            a.ApplyAllStats();
            for (int i = 0; i < workers; i++)
            {
                // The level is stripped from the save below: any value does.
                DebugWorldTools.SpawnWorker(a, 4.0 + i * 0.4, 0.0, 1 + i * 17);
            }
            return a;
        }

        private static WorkerAgent ById(GameWorld w, int id)
        {
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                if (w.Crew.Workers[i].Id == id)
                { return w.Crew.Workers[i]; }
            }
            return null;
        }

        private static void AssertProgress(WorkerAgent a, int level, long xpMilli, int startLevel, long earned, long grams, string who)
        {
            Assert.AreEqual(level, a.Level, who + " level");
            Assert.AreEqual(xpMilli, a.XpMilli, who + " xp");
            Assert.AreEqual(startLevel, a.StartLevel, who + " start level");
            Assert.AreEqual(earned, a.EarnedXpMilli, who + " earned xp");
            Assert.AreEqual(grams, a.SoldGrams, who + " sold grams");
            Assert.AreEqual(HandTier(level), (int)a.Tier, who + " tier");
        }

        // ------------------------------------------------------------------ oracle checks

        [Test]
        public void Qa00_HandTablesMatchTheCatalogAndTheCurveFormula()
        {
            GameWorld w = World(900);
            for (int i = 0; i < Keys.Length; i++)
            {
                Assert.AreEqual(GramsPerCell[i], w.Defs.Materials.Get(Id(w, Keys[i])).MassGrams, Keys[i] + " grams per cell");
            }
            // Spec 3.2 recomputed here: RoundToNearest10(100 x 3^((L-1)/10)), exact halves up.
            long cum = 0;
            for (int l = 1; l < 60; l++)
            {
                Assert.AreEqual(cum, CumulativeXp[l - 1], "cumulative XP of level " + l);
                cum += (long)(Math.Floor(100.0 * Math.Pow(3.0, (l - 1) / 10.0) / 10.0 + 0.5) * 10.0);
            }
            Assert.AreEqual(cum, CumulativeXp[59], "cumulative XP of level 60");
            // Spec 3.2 band sums.
            Assert.AreEqual(1450L, CumulativeXp[9] - CumulativeXp[0]);
            Assert.AreEqual(4630L, CumulativeXp[19] - CumulativeXp[9]);
            Assert.AreEqual(13890L, CumulativeXp[29] - CumulativeXp[19]);
            Assert.AreEqual(41660L, CumulativeXp[39] - CumulativeXp[29]);
            Assert.AreEqual(125000L, CumulativeXp[49] - CumulativeXp[39]);
            Assert.AreEqual(374980L, CumulativeXp[59] - CumulativeXp[49]);
        }

        // ------------------------------------------------------------------ PHASE1 5 WP2a expectations

        [Test]
        public void Qa01_TwentySoilCellsSellFor3000MilliXp()
        {
            GameWorld w = World(901);
            WorkerAgent a = Hire(w, 1);
            SaleReceipt r = SellCells(w, a, "Soil", 20);
            Assert.AreEqual(20L, r.CellsSold);
            // 20 cells x 150 g = 3 kg x 1 XP/kg = 3 XP.
            AssertProgress(a, 1, 3000, 1, 3000, 3000, "soil seller");
        }

        [Test]
        public void Qa02_MixedSpecExampleIs30000MilliXp()
        {
            GameWorld w = World(902);
            WorkerAgent a = Hire(w, 1);
            // Whole cells cannot make 10 kg / 5 kg / 2.5 kg; this mix is 30 XP too:
            // soil 108 x 150 g x 1 = 16,200; stone 10 x 270 g x 2 = 5,400; coal 15 x 140 g x 4 = 8,400.
            Stow(w, a, "Soil", 108);
            Stow(w, a, "Stone", 10);
            Stow(w, a, "Coal", 15);
            w.SellBackpack(a, null);
            AssertProgress(a, 1, 30000, 1, 30000, 21000, "mixed seller");
            ProgressionRules rules = w.Defs.Progression;
            Assert.AreEqual(30000L, rules.XpMilliForGrams(1, 10000) + rules.XpMilliForGrams(2, 5000) + rules.XpMilliForGrams(3, 2500), "spec 3.1: 10 kg soil + 5 kg stone + 2.5 kg coal = 30 XP");
            Assert.AreEqual(100000L, rules.XpMilliForGrams(1, 100000), "spec 12: soil 100 kg = 100 XP");
            Assert.AreEqual(100000L, rules.XpMilliForGrams(2, 50000), "spec 12: stone 50 kg = 100 XP");
            Assert.AreEqual(20000L, rules.XpMilliForGrams(1, 20000), "spec 3.1: a 20 kg bag of soil = 20 XP");
            Assert.AreEqual(40000L, rules.XpMilliForGrams(2, 20000), "spec 3.1: a 20 kg bag of stone = 40 XP");
            Assert.AreEqual(80000L, rules.XpMilliForGrams(3, 20000), "spec 3.1: a 20 kg bag of coal = 80 XP");
        }

        [Test]
        public void Qa03_Level9CannotStrikeStoneLevel10Can()
        {
            GameWorld w = World(903);
            byte stone = Id(w, "Stone");
            WorkerAgent a9 = Hire(w, 9);
            WorkerAgent a10 = Hire(w, 10);
            Put(w, 5000, StoneY, stone);
            Put(w, 5003, StoneY, stone);
            Backpack bag9 = BigBag(w);
            StrikeResult r9 = StrikeCell(w, a9.Gate, 5000, StoneY, bag9);
            Assert.AreEqual(0, r9.Removed);
            Assert.AreEqual(1, r9.LevelBlocked);
            Assert.AreEqual(0, r9.HardBlocked);
            Assert.AreEqual(stone, w.Terrain.GetMaterial(5000, StoneY), "the cell is unchanged");
            Assert.IsTrue(bag9.IsEmpty, "the backpack is unchanged");
            Backpack bag10 = BigBag(w);
            StrikeResult r10 = StrikeCell(w, a10.Gate, 5003, StoneY, bag10);
            Assert.AreEqual(1, r10.Removed);
            Assert.AreEqual(1L, bag10.Counts[stone]);
            Assert.IsFalse(w.Terrain.IsSolid(5003, StoneY));
        }

        [Test]
        public void Qa03b_TheWorkersOwnSwingObeysTheLevel()
        {
            GameWorld w = World(904);
            byte stone = Id(w, "Stone");
            DebugWorldTools.Carve(w, 200.0, -20.0, 204.0, -17.6);
            DebugWorldTools.Carve(w, 220.0, -20.0, 224.0, -17.6);
            WorkerAgent a9 = DebugWorldTools.SpawnWorker(w, 202.0, -20.0, 9);
            WorkerAgent a10 = DebugWorldTools.SpawnWorker(w, 222.0, -20.0, 10);
            Assert.Less(a9.Motor.Y, -19.0, "level 9 stands in its gallery");
            Assert.Less(a10.Motor.Y, -19.0, "level 10 stands in its gallery");
            long fx;
            long fy;
            FloorBelow(w, a9, out fx, out fy);
            Put(w, fx, fy, stone);
            SwingOnce(w, a9, fx, fy, null);
            Assert.AreEqual(stone, w.Terrain.GetMaterial(fx, fy), "level 9: the stone floor stays");
            Assert.AreEqual(0L, a9.Backpack.TotalCells, "level 9: nothing in the backpack");
            Assert.AreEqual(1, a9.LastStrike.LevelBlocked);
            Assert.AreEqual(0, a9.LastStrike.HardBlocked);
            FloorBelow(w, a10, out fx, out fy);
            Put(w, fx, fy, stone);
            SwingOnce(w, a10, fx, fy, null);
            Assert.IsFalse(w.Terrain.IsSolid(fx, fy), "level 10 breaks the stone");
            Assert.GreaterOrEqual(a10.Backpack.Counts[stone], 1L);
        }

        [TestCase("Stone", StoneY, 10)]
        [TestCase("Coal", StoneY, 20)]
        [TestCase("CopperOre", StoneY, 20)]
        [TestCase("IronOre", StoneY, 30)]
        [TestCase("SilverOre", StoneY, 40)]
        [TestCase("GoldOre", StoneY, 40)]
        [TestCase("Obsidian", StoneY, 50)]
        [TestCase("DiamondOre", StoneY, 50)]
        [TestCase("AbyssOre", StoneY, 50)]
        [TestCase("Soil", StoneY, 10)]
        [TestCase("Soil", BasaltY, 30)]
        [TestCase("Basalt", BasaltY, 30)]
        public void Qa04_TierBoundaryBeforeAtAfter(string key, long y, int required)
        {
            GameWorld w = World(905);
            byte mat = Id(w, key);
            for (int i = 0; i < 3; i++)
            {
                int level = required - 1 + i;
                WorkerAgent a = Hire(w, level);
                long x = 7000 + i * 5;
                Put(w, x, y, mat);
                Backpack bag = BigBag(w);
                StrikeResult r = StrikeCell(w, a.Gate, x, y, bag);
                string who = key + " at " + (-y / 100) + " m, level " + level;
                if (i == 0)
                {
                    Assert.AreEqual(0, r.Removed, who + " must not mine");
                    Assert.AreEqual(1, r.LevelBlocked, who);
                    Assert.AreEqual(0, r.HardBlocked, who);
                    Assert.AreEqual(mat, w.Terrain.GetMaterial(x, y), who + ": cell unchanged");
                    Assert.IsTrue(bag.IsEmpty, who + ": backpack unchanged");
                    continue;
                }
                Assert.AreEqual(1, r.Removed, who + " mines");
                Assert.AreEqual(1L, bag.Counts[mat], who);
            }
        }

        [Test]
        public void Qa05_SoftCellInsideTheStoneStratumNeedsLevel10()
        {
            GameWorld w = World(906);
            byte soil = Id(w, "Soil");
            byte gravel = Id(w, "Gravel");
            WorkerAgent a1 = Hire(w, 1);
            WorkerAgent a9 = Hire(w, 9);
            WorkerAgent a10 = Hire(w, 10);
            Put(w, 8000, StoneY, soil);
            StrikeResult r = StrikeCell(w, a9.Gate, 8000, StoneY, BigBag(w));
            Assert.AreEqual(0, r.Removed, "level 9: soil inside the stone stratum stays");
            Assert.AreEqual(1, r.LevelBlocked);
            Assert.AreEqual(soil, w.Terrain.GetMaterial(8000, StoneY));
            r = StrikeCell(w, a10.Gate, 8000, StoneY, BigBag(w));
            Assert.AreEqual(1, r.Removed, "level 10 may");
            Put(w, 8010, SoilY, soil);
            Put(w, 8020, GravelY, gravel);
            Assert.AreEqual(1, StrikeCell(w, a1.Gate, 8010, SoilY, BigBag(w)).Removed, "level 1: soil in the soil stratum");
            Assert.AreEqual(1, StrikeCell(w, a1.Gate, 8020, GravelY, BigBag(w)).Removed, "level 1: gravel in the gravel stratum");
        }

        [TestCase(1, "Soil", 2000, 3, 90000)]
        [TestCase(1, "Soil", 10000, 10, 50000)]
        [TestCase(12, "Stone", 5000, 18, 10000)]
        [TestCase(20, "Coal", 30000, 31, 490000)]
        [TestCase(50, "Obsidian", 10000, 53, 6810000)]
        public void Qa06_SeveralLevelsInOneSaleCarryTheRest(int start, string key, long cells, int toLevel, long toXp)
        {
            GameWorld w = World(907);
            WorkerAgent a = Hire(w, start);
            int events = 0;
            int from = 0;
            int to = 0;
            w.Progression.LevelUp += (wa, f, t) =>
            {
                events++;
                from = f;
                to = t;
            };
            SellCells(w, a, key, cells);
            long gain = HandXp(key, cells);
            int hl;
            long hx;
            HandLevel(start, 0, gain, out hl, out hx);
            Assert.AreEqual(toLevel, hl, "hand oracle agrees with the written value");
            Assert.AreEqual(toXp, hx, "hand oracle agrees with the written value");
            AssertProgress(a, toLevel, toXp, start, gain, cells * GramsPerCell[KeyIndex(key)], key);
            Assert.AreEqual(1, events, "one level-up event per sale");
            Assert.AreEqual(start, from);
            Assert.AreEqual(toLevel, to);
        }

        [Test]
        public void Qa06b_ExactThresholdsAndCarryAcrossSales()
        {
            GameWorld w = World(908);
            WorkerAgent a = Hire(w, 1);
            WorkerAgent b = Hire(w, 1);
            // 9,662 soil (1,449,300) + 1 sand (160) + 3 gravel (540) = 1,450,000 = cumulative XP of level 10.
            Stow(w, a, "Soil", 9662);
            Stow(w, a, "Sand", 1);
            Stow(w, a, "Gravel", 3);
            w.SellBackpack(a, null);
            AssertProgress(a, 10, 0, 1, 1450000, 1449300 + 160 + 540, "exactly level 10");
            SellCells(w, a, "Soil", 1);
            AssertProgress(a, 10, 150, 1, 1450150, 1450150, "one more soil cell");
            // 160 milli-XP short of level 10: level 9 with 1,449,840 - 1,210,000.
            Stow(w, b, "Soil", 9662);
            Stow(w, b, "Gravel", 3);
            w.SellBackpack(b, null);
            AssertProgress(b, 9, 239840, 1, 1449840, 1449840, "just short");
            SellCells(w, b, "Sand", 1);
            AssertProgress(b, 10, 0, 1, 1450000, 1450000, "the next sale completes the level");
        }

        [Test]
        public void Qa07_SplitSalesEqualOneSaleAsLongs()
        {
            GameWorld w = World(909);
            WorkerAgent batch = Hire(w, 1);
            WorkerAgent split = Hire(w, 1);
            int batchUps = 0;
            int splitUps = 0;
            w.Progression.LevelUp += (wa, f, t) =>
            {
                if (wa == batch)
                {
                    batchUps++;
                }
                if (wa == split)
                {
                    splitUps++;
                }
            };
            Stow(w, batch, "Soil", 2991);
            Stow(w, batch, "Stone", 1994);
            Stow(w, batch, "Coal", 997);
            w.SellBackpack(batch, null);
            for (int i = 0; i < 997; i++)
            {
                Stow(w, split, "Soil", 3);
                Stow(w, split, "Stone", 2);
                Stow(w, split, "Coal", 1);
                w.SellBackpack(split, null);
            }
            // Per small sale: 3 x 150 + 2 x 270 x 2 + 140 x 4 = 2,090 milli-XP and 1,130 g; x 997 = 2,083,730 and 1,126,610.
            // Cumulative 2,083.73 XP: level 12 (2,020) with 63.73 XP.
            AssertProgress(batch, 12, 63730, 1, 2083730, 1126610, "one sale");
            AssertProgress(split, 12, 63730, 1, 2083730, 1126610, "997 sales");
            Assert.AreEqual(batch.XpMilli, split.XpMilli);
            Assert.AreEqual(batch.EarnedXpMilli, split.EarnedXpMilli);
            Assert.AreEqual(batch.SoldGrams, split.SoldGrams);
            Assert.AreEqual(1, batchUps, "one event for eleven levels");
            Assert.AreEqual(11, splitUps, "each of the eleven levels came with its own sale");
        }

        [Test]
        public void Qa08_SaveLoadRoundTripKeepsEveryWorkerAndMarker()
        {
            GameWorld w = World(910);
            WorkerAgent a = Hire(w, 1);
            WorkerAgent b = Hire(w, 12);
            WorkerAgent c = Hire(w, 50);
            w.Clock.SimTime = 321.5;
            SellCells(w, a, "Soil", 2000);
            SellCells(w, b, "Stone", 5000);
            AssertProgress(a, 3, 90000, 1, 300000, 300000, "a before the save");
            AssertProgress(b, 18, 10000, 12, 2700000, 1350000, "b before the save");
            double[] sold = (double[])w.Progression.TierFirstSoldAt.Clone();
            double[] qualified = (double[])w.Progression.TierFirstQualifiedAt.Clone();
            string j1 = Json(w);
            StringAssert.Contains("\"progression\":1", j1);
            GameWorld w2 = LoadJson(j1);
            Assert.AreEqual(1, ProgressionMigration.LastFromSchema, "a levelled save is not migrated");
            AssertProgress(ById(w2, a.Id), 3, 90000, 1, 300000, 300000, "a after the load");
            AssertProgress(ById(w2, b.Id), 18, 10000, 12, 2700000, 1350000, "b after the load");
            AssertProgress(ById(w2, c.Id), 50, 0, 50, 0, 0, "c after the load");
            CollectionAssert.AreEqual(sold, w2.Progression.TierFirstSoldAt);
            CollectionAssert.AreEqual(qualified, w2.Progression.TierFirstQualifiedAt);
            string j2 = Json(w2);
            Assert.AreEqual(NoTime(j1), NoTime(j2), "save -> load -> save is the same file");
            GameWorld w3 = LoadJson(j2);
            Assert.AreEqual(NoTime(j2), NoTime(Json(w3)), "and once more");
        }

        // ------------------------------------------------------------------ migration (D9 N3 (b), N16)

        [TestCase(0, 20)]
        [TestCase(1, 30)]
        [TestCase(2, 50)]
        [TestCase(10, 50)]
        public void Qa09_LegacyWorkersStartAtTheLevelOfTheirLegacyPower(int crewPowerLevel, int expected)
        {
            GameWorld src = LegacySource((ulong)(930 + crewPowerLevel), crewPowerLevel, 3);
            // Upgrades.json crew.power values 3..13 by level.
            Assert.AreEqual(3 + crewPowerLevel, src.CrewLegacyPower(), "legacy power of the source crew");
            Assert.AreEqual(0L, src.MaxMinedDepthCells, "a surface save: no depth evidence on top of the power");
            GameWorld b = LoadJson(ToLegacy(Json(src), 3));
            Assert.AreEqual(0, ProgressionMigration.LastFromSchema, "read as a save from before levels");
            Assert.AreEqual(3, b.Crew.Workers.Count);
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                AssertProgress(b.Crew.Workers[i], expected, 0, expected, 0, 0, "migrated worker " + b.Crew.Workers[i].Id);
            }
        }

        [Test]
        public void Qa09b_MigrationKeepsRecruitingAndInventsNoUnlock()
        {
            GameWorld src = LegacySource(940, 0, 2);
            src.Recruitment.Serial++;
            src.Recruitment.Pending.Add(src.Recruitment.Generate(src.Recruitment.Serial, 0, 0.0));
            src.Recruitment.Serial++;
            src.Recruitment.Pending.Add(src.Recruitment.Generate(src.Recruitment.Serial, 0, 0.0));
            src.Recruitment.HiredCount = 4;
            src.Recruitment.NextResumeAt = 1234.5;
            Assert.IsTrue(src.Recruitment.Unlocked);
            GameWorld b = LoadJson(ToLegacy(Json(src), 2));
            Assert.IsTrue(b.Recruitment.Unlocked, "recruiting stays unlocked");
            Assert.AreEqual(src.Recruitment.Serial, b.Recruitment.Serial);
            Assert.AreEqual(4, b.Recruitment.HiredCount);
            Assert.AreEqual(1234.5, b.Recruitment.NextResumeAt, 1e-9);
            Assert.AreEqual(2, b.Recruitment.Pending.Count);
            Assert.AreEqual(src.Recruitment.Pending[0].serial, b.Recruitment.Pending[0].serial);
            Assert.AreEqual(src.Recruitment.Pending[1].serial, b.Recruitment.Pending[1].serial);
            Assert.AreEqual(1, b.Upgrades.Level("crew.recruit"));
            for (int t = 0; t < b.Progression.TierFirstQualifiedAt.Length; t++)
            {
                Assert.AreEqual(Progression.NotYet, b.Progression.TierFirstQualifiedAt[t], "no stage unlock comes from a migration (tier " + (t + 1) + ")");
            }
            // Above the migrated tier (power 3: tier 3) no sale is invented either.
            for (int t = 3; t < b.Progression.TierFirstSoldAt.Length; t++)
            {
                Assert.AreEqual(Progression.NotYet, b.Progression.TierFirstSoldAt[t], "tier " + (t + 1));
            }
            // A migrated level is not one reached while employed: its sales feed no recruit stage.
            WorkerAgent m = b.Crew.Workers[0];
            m.Backpack.CapacityGrams = long.MaxValue / 4;
            int qualifiedEvents = 0;
            b.Progression.FirstTierSale += (t, wa, q) =>
            {
                if (q)
                {
                    qualifiedEvents++;
                }
            };
            SellCells(b, m, "Coal", 10);
            SellCells(b, m, "Stone", 10);
            Assert.AreEqual(0, b.Progression.LastSale.MaxQualifiedTier);
            Assert.AreEqual(0, qualifiedEvents);
            // A pending resume is hired at level 1 (stage 1).
            b.Wallet.Earn(1000000000);
            WorkerAgent h = b.Hire(b.Recruitment.Pending[0]);
            Assert.IsNotNull(h, "hired");
            AssertProgress(h, 1, 0, 1, 0, 0, "hire from an old resume");
        }

        [Test]
        public void Qa09c_MigratedCrewInTheStoneStratumFindsWorkWithin60Seconds()
        {
            GameWorld src = World(941);
            DebugWorldTools.Carve(src, 300.0, -20.0, 312.0, -17.6);
            WorkerAgent s = DebugWorldTools.SpawnWorker(src, 306.0, -20.0, 1);
            Assert.Less(s.Motor.Y, -19.0, "the old worker stands in a 20 m gallery");
            GameWorld b = LoadJson(ToLegacy(Json(src), 1));
            WorkerAgent a = b.Crew.Workers[0];
            AssertProgress(a, 20, 0, 20, 0, 0, "migrated");
            long mined = a.LifetimeCellsMined;
            double t0 = b.Clock.SimTime;
            bool worked = TestWorlds.RunUntil(b, () => a.LifetimeCellsMined > mined, 60f, 1f / 30f);
            TestContext.WriteLine("[QA-09c] first cell after " + (b.Clock.SimTime - t0).ToString("0.00") + " s game time, worker at " + a.Motor.Y.ToString("0.00") + " m, state " + a.State);
            Assert.IsTrue(worked, "the migrated worker mines its stone gallery within 60 s of game time");
            Assert.Greater(a.Backpack.TotalCells, 0L);
        }

        [Test]
        public void Qa09d_LegacyLoadSaveLoadSaveTwiceIsIdentical()
        {
            GameWorld src = LegacySource(942, 1, 3);
            src.Recruitment.Serial++;
            src.Recruitment.Pending.Add(src.Recruitment.Generate(src.Recruitment.Serial, 0, 0.0));
            string legacy = ToLegacy(Json(src), 3);
            GameWorld b1 = LoadJson(legacy);
            Assert.AreEqual(0, ProgressionMigration.LastFromSchema);
            string j1 = Json(b1);
            GameWorld b2 = LoadJson(j1);
            Assert.AreEqual(1, ProgressionMigration.LastFromSchema, "the second load reads levels, it does not migrate");
            string j2 = Json(b2);
            GameWorld b3 = LoadJson(j2);
            string j3 = Json(b3);
            Assert.AreEqual(NoTime(j1), NoTime(j2), "load-save-load-save: same file");
            Assert.AreEqual(NoTime(j2), NoTime(j3), "and again");
            for (int i = 0; i < b3.Crew.Workers.Count; i++)
            {
                AssertProgress(b3.Crew.Workers[i], 30, 0, 30, 0, 0, "worker after three loads");
            }
        }

        [Test]
        public void Qa09e_ProgressEarnedAfterTheMigrationSurvivesTheNextLoads()
        {
            GameWorld src = LegacySource(943, 0, 2);
            GameWorld b = LoadJson(ToLegacy(Json(src), 2));
            WorkerAgent a = b.Crew.Workers[0];
            a.Backpack.CapacityGrams = long.MaxValue / 4;
            AssertProgress(a, 20, 0, 20, 0, 0, "migrated");
            // Coal 2,000 x 140 g x 4 = 1,120,000: 6,080 + 1,120 = 7,200 XP -> level 21 (6,890) with 310 XP.
            SellCells(b, a, "Coal", 2000);
            AssertProgress(a, 21, 310000, 20, 1120000, 280000, "after coal");
            // Iron 1 x 500 g x 8 = 4,000; first iron sale of this game at 500 s.
            b.Clock.SimTime = 500.0;
            SellCells(b, a, "IronOre", 1);
            AssertProgress(a, 21, 314000, 20, 1124000, 280500, "after iron");
            Assert.AreEqual(500.0, b.Progression.TierFirstSoldAt[3], 1e-9);
            // Crew power bought after the migration must not re-map the levels (power 5 would map to level 50).
            b.Upgrades.SetLevel("crew.power", 2);
            b.ApplyAllStats();
            GameWorld c = LoadJson(Json(b));
            Assert.AreEqual(1, ProgressionMigration.LastFromSchema);
            AssertProgress(ById(c, a.Id), 21, 314000, 20, 1124000, 280500, "after the next load");
            AssertProgress(ById(c, b.Crew.Workers[1].Id), 20, 0, 20, 0, 0, "the other migrated worker");
            Assert.AreEqual(500.0, c.Progression.TierFirstSoldAt[3], 1e-9, "the iron marker stays");
            GameWorld d = LoadJson(Json(c));
            AssertProgress(ById(d, a.Id), 21, 314000, 20, 1124000, 280500, "after a third load");
            Assert.AreEqual(500.0, d.Progression.TierFirstSoldAt[3], 1e-9);
        }

        [Test]
        public void Qa09f_TheSameOldFileLoadsTheSameTwice()
        {
            GameWorld src = LegacySource(944, 1, 3);
            string legacy = ToLegacy(Json(src), 3);
            GameWorld b1 = LoadJson(legacy);
            GameWorld b2 = LoadJson(legacy);
            Assert.AreEqual(NoTime(Json(b1)), NoTime(Json(b2)));
            for (int i = 0; i < b1.Crew.Workers.Count; i++)
            {
                AssertProgress(b1.Crew.Workers[i], 30, 0, 30, 0, 0, "first load");
                AssertProgress(b2.Crew.Workers[i], 30, 0, 30, 0, 0, "second load");
            }
        }

        private static string Sha(byte[] data)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                return Convert.ToBase64String(sha.ComputeHash(data));
            }
        }

        /// <summary>
        /// The project's copy of the user's pre-level save (Logs/Overhaul_v5/realsave_pristine, read only; the original in
        /// LocalLow is never opened). Hand: crew.power level 9 = 12, crew tool drill +1 (the laser is not crew-usable) = 13,
        /// Abyss hardness 12 is minable: tier 6, level 50. Depth evidence 122.8 m is the stone stratum (tier 2): no raise.
        /// </summary>
        [Test]
        public void QaR1_TheRealSaveCopyMigratesToLevel50AndStaysStable()
        {
            string path = "Logs/Overhaul_v5/realsave_pristine/slot0.json";
            if (!System.IO.File.Exists(path))
            {
                Assert.Inconclusive("no save copy at " + path);
            }
            byte[] raw = System.IO.File.ReadAllBytes(path);
            string before = Sha(raw);
            string json = System.Text.Encoding.UTF8.GetString(raw);
            Assert.IsFalse(json.Contains("\"progression\""), "the copy was written before levels");
            SaveData d = JsonUtility.FromJson<SaveData>(json);
            GameWorld b = TestWorlds.New((ulong)d.seed);
            SaveSystem.Apply(b, d);
            Assert.AreEqual(0, ProgressionMigration.LastFromSchema);
            Assert.AreEqual(12, b.CrewLegacyPower(), "crew.power 12 (the drill is gone, its +1 with it)");
            Assert.AreEqual(9, b.Upgrades.Level("crew.power"));
            Assert.AreEqual(1, b.Upgrades.Level("crew.recruit"));
            Assert.AreEqual(52, b.Crew.Workers.Count);
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                AssertProgress(b.Crew.Workers[i], 50, 0, 50, 0, 0, "real worker " + b.Crew.Workers[i].Id);
            }
            for (int t = 0; t < 6; t++)
            {
                Assert.AreEqual(Progression.Inherited, b.Progression.TierFirstSoldAt[t], "tier " + (t + 1) + " worked by the old crew");
                Assert.AreEqual(Progression.NotYet, b.Progression.TierFirstQualifiedAt[t], "no stage from the migration");
            }
            Assert.IsTrue(b.Recruitment.Unlocked);
            Assert.AreEqual(52, b.Recruitment.HiredCount);
            Assert.AreEqual(0, b.Recruitment.Pending.Count);
            string j1 = Json(b);
            SaveData d1 = JsonUtility.FromJson<SaveData>(j1);
            GameWorld c = TestWorlds.New((ulong)d1.seed);
            SaveSystem.Apply(c, d1);
            Assert.AreEqual(1, ProgressionMigration.LastFromSchema, "the second load reads levels");
            Assert.AreEqual(NoTime(j1), NoTime(Json(c)), "load-save-load-save of the real copy: same file");
            // Workers standing in the stone stratum (below 8 m) find work within 60 s of game time.
            List<WorkerAgent> deep = new List<WorkerAgent>();
            List<long> mined = new List<long>();
            for (int i = 0; i < c.Crew.Workers.Count; i++)
            {
                if (c.Crew.Workers[i].Motor.Y < -8.0)
                {
                    deep.Add(c.Crew.Workers[i]);
                    mined.Add(c.Crew.Workers[i].LifetimeCellsMined);
                }
            }
            TestWorlds.Run(c, 60f, 1f / 30f);
            int working = 0;
            for (int i = 0; i < deep.Count; i++)
            {
                if (deep[i].LifetimeCellsMined > mined[i])
                {
                    working++;
                }
            }
            TestContext.WriteLine("[QA-R1] workers below 8 m: " + deep.Count + ", mined within 60 s: " + working + ", level blocks " + c.CrewLevelBlockedTotal + ", hard blocks " + c.CrewHardBlockedTotal);
            Assert.Greater(working, 0, "a migrated worker in the stone stratum mines within 60 s");
            Assert.AreEqual(before, Sha(System.IO.File.ReadAllBytes(path)), "the copy was only read");
        }

        [Test]
        public void Qa09g_SchemaIsATopLevelIntAndTheVersionStaysOne()
        {
            GameWorld w = World(945);
            Hire(w, 7);
            string j = Json(w);
            StringAssert.Contains("\"version\":1,", j);
            StringAssert.Contains(",\"progression\":1,", j);
            StringAssert.Contains(",\"level\":7,\"xpMilli\":0,\"startLevel\":7,", j);
            Assert.AreEqual(1, SaveData.CurrentVersion, "D9 N16: the save version is not raised");
        }

        // ------------------------------------------------------------------ PHASE1 5 WP2a forbidden list

        [Test]
        public void QaF1_MiningPickupDropAndTeleportGiveNoXp()
        {
            GameWorld w = World(951);
            WorkerAgent a = Hire(w, 20);
            byte coal = Id(w, "Coal");
            byte stone = Id(w, "Stone");
            long x0 = 12500;
            long y0 = StoneY - 10;
            w.Excavate(x0, y0, x0 + 40, y0 + 20);
            Fill(w, x0 + 20, y0 + 2, x0 + 21, y0 + 17, coal);
            Put(w, x0 + 18, y0 + 10, stone);
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 1, 1, x0 + 18, y0 + 10, 1f, 0f);
            StrikeResult r = w.Mining.Strike(shape, a.Gate, a.Backpack, new StrikeResult(w.Defs.Materials.Count));
            w.OnStrikeCompleted(a, shape, r);
            Assert.AreEqual(1, r.Removed, "mined");
            Assert.AreEqual(32L, a.Backpack.Counts[coal], "the sweep picked the thin coal wall up");
            AssertProgress(a, 20, 0, 20, 0, 0, "after mining and pickup");
            a.Backpack.Clear();
            AssertProgress(a, 20, 0, 20, 0, 0, "after dropping the load");
            Stow(w, a, "Soil", 30);
            AssertProgress(a, 20, 0, 20, 0, 0, "after filling the backpack");
            w.PlaceAtHQ(a);
            int nx;
            int ny;
            Assert.IsTrue(w.FindStandNodeNear(9.0, 0.5, out nx, out ny));
            a.Motor.Teleport(w.Nav, nx, ny);
            AssertProgress(a, 20, 0, 20, 0, 0, "after teleports");
            GameWorld b = LoadJson(Json(w));
            WorkerAgent la = ById(b, a.Id);
            AssertProgress(la, 20, 0, 20, 0, 0, "after a save and load with a full backpack");
            la.Backpack.CapacityGrams = long.MaxValue / 4;
            b.SellBackpack(la, null);
            b.SellBackpack(la, null);
            // 30 soil x 150 g x 1 = 4,500, paid once.
            AssertProgress(la, 20, 4500, 20, 4500, 4500, "the load is paid once after the reload");
        }

        [Test]
        public void QaF2_PlayerSalesGiveNoXpAndNoUnlock()
        {
            GameWorld w = World(952);
            WorkerAgent a = Hire(w, 9);
            WorkerAgent b = Hire(w, 1);
            int events = 0;
            w.Progression.LevelUp += (wa, f, t) => events++;
            w.Progression.FirstTierSale += (t, wa, q) => events++;
            double[] sold = (double[])w.Progression.TierFirstSoldAt.Clone();
            double[] qualified = (double[])w.Progression.TierFirstQualifiedAt.Clone();
            PlayerAgent p = w.Player;
            p.Backpack.CapacityGrams = long.MaxValue / 4;
            // Enough to lift any worker several levels and to be a first stone sale, if it counted.
            Stow(w, p, "Soil", 4000);
            Stow(w, p, "Stone", 500);
            Stow(w, p, "Coal", 50);
            SaleReceipt r = w.SellBackpack(p, null);
            Assert.AreEqual(4550L, r.CellsSold, "the player's sale went through");
            AssertProgress(a, 9, 0, 9, 0, 0, "worker a");
            AssertProgress(b, 1, 0, 1, 0, 0, "worker b");
            Assert.AreEqual(0, events, "no level-up and no first-tier sale");
            CollectionAssert.AreEqual(sold, w.Progression.TierFirstSoldAt, "no first-sale marker");
            CollectionAssert.AreEqual(qualified, w.Progression.TierFirstQualifiedAt, "no unlock marker");
        }

        [Test]
        public void QaF3_EmptySalesGiveNothing()
        {
            GameWorld w = World(953);
            WorkerAgent a = Hire(w, 5);
            int events = 0;
            w.Progression.LevelUp += (wa, f, t) => events++;
            w.Progression.FirstTierSale += (t, wa, q) => events++;
            SaleReceipt r = w.SellBackpack(a, null);
            Assert.AreEqual(0L, r.CellsSold);
            AssertProgress(a, 5, 0, 5, 0, 0, "empty backpack sold");
            SaleXp s = w.Progression.ApplySale(a, new SaleReceipt());
            Assert.AreEqual(0L, s.XpMilli);
            Assert.AreEqual(5, s.LevelTo);
            s = w.Progression.ApplySale(a, null);
            Assert.AreEqual(0L, s.XpMilli);
            SaleReceipt zero = new SaleReceipt();
            zero.Lines.Add(new KeyValuePair<byte, long>(Id(w, "Soil"), 0));
            s = w.Progression.ApplySale(a, zero);
            Assert.AreEqual(0L, s.XpMilli, "a receipt without sold cells");
            AssertProgress(a, 5, 0, 5, 0, 0, "empty receipts");
            Assert.AreEqual(0, events);
            SellCells(w, a, "Soil", 20);
            w.SellBackpack(a, null);
            w.SellBackpack(a, null);
            AssertProgress(a, 5, 3000, 5, 3000, 3000, "a repeated sale of the same backpack pays once");
        }

        /// <summary>A pocket at 20 m with a 2-cell coal wall (air both sides) and a stone cell beside it to strike.</summary>
        private static void CoalWallPocket(GameWorld w, long x0, long y0)
        {
            w.Excavate(x0, y0, x0 + 40, y0 + 20);
            Fill(w, x0 + 20, y0 + 2, x0 + 21, y0 + 17, Id(w, "Coal"));
            Put(w, x0 + 18, y0 + 10, Id(w, "Stone"));
        }

        [Test]
        public void QaF4_TheSweepAfterAStrikeNeverTakesACellTheLevelForbids()
        {
            GameWorld w = World(954);
            byte coal = Id(w, "Coal");
            long x0 = 13000;
            long y0 = StoneY - 10;
            CoalWallPocket(w, x0, y0);
            WorkerAgent a = Hire(w, 10);
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 1, 1, x0 + 18, y0 + 10, 1f, 0f);
            StrikeResult r = w.Mining.Strike(shape, a.Gate, a.Backpack, new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(1, r.Removed, "level 10 breaks the stone");
            w.OnStrikeCompleted(a, shape, r);
            Assert.AreEqual(32L, CountMat(w, x0 + 20, y0 + 2, x0 + 21, y0 + 17, coal), "level 10: the coal wall stays");
            Assert.AreEqual(0L, a.Backpack.Counts[coal], "level 10: no coal picked up");
            // Control: the same pocket with a level-20 worker is swept (the sweep did reach the wall).
            long x1 = 13100;
            CoalWallPocket(w, x1, y0);
            WorkerAgent b = Hire(w, 20);
            shape = MiningShape.Make(MiningShapeType.Square, 1, 1, x1 + 18, y0 + 10, 1f, 0f);
            r = w.Mining.Strike(shape, b.Gate, b.Backpack, new StrikeResult(w.Defs.Materials.Count));
            w.OnStrikeCompleted(b, shape, r);
            Assert.AreEqual(0L, CountMat(w, x1 + 20, y0 + 2, x1 + 21, y0 + 17, coal), "level 20 sweeps the wall");
            Assert.AreEqual(32L, b.Backpack.Counts[coal]);
        }

        [Test]
        public void QaF4b_SweepKeepsSoftCellsOfADeeperStratum()
        {
            GameWorld w = World(955);
            byte soil = Id(w, "Soil");
            long x0 = 14000;
            long y0 = BasaltY - 10;
            w.Excavate(x0, y0, x0 + 40, y0 + 20);
            Fill(w, x0 + 20, y0 + 2, x0 + 21, y0 + 17, soil);
            WorkerAgent a29 = Hire(w, 29);
            WorkerAgent a30 = Hire(w, 30);
            Backpack bag = BigBag(w);
            Assert.AreEqual(0, w.Mining.Sweep(x0 + 19, y0 + 1, x0 + 22, y0 + 18, a29.Gate, bag), "level 29: soil in the basalt stratum stays");
            Assert.IsTrue(bag.IsEmpty);
            Assert.AreEqual(32L, CountMat(w, x0 + 20, y0 + 2, x0 + 21, y0 + 17, soil));
            Assert.AreEqual(32, w.Mining.Sweep(x0 + 19, y0 + 1, x0 + 22, y0 + 18, a30.Gate, bag), "level 30 sweeps it");
            Assert.AreEqual(32L, bag.Counts[soil]);
        }

        private static void FillChunk(GameWorld w, int cx, int cy, byte mat)
        {
            long ox = (long)cx << WorldConstants.ChunkShift;
            long oy = (long)cy << WorldConstants.ChunkShift;
            Fill(w, ox, oy, ox + WorldConstants.ChunkMask, oy + WorldConstants.ChunkMask, mat);
        }

        private static long CountInChunk(GameWorld w, int cx, int cy, byte mat)
        {
            long ox = (long)cx << WorldConstants.ChunkShift;
            long oy = (long)cy << WorldConstants.ChunkShift;
            return CountMat(w, ox, oy, ox + WorldConstants.ChunkMask, oy + WorldConstants.ChunkMask, mat);
        }

        private static MiningShape OverChunk(int cx, int cy)
        {
            // 257 cells square: the whole chunk is inside it, so the whole-chunk shortcut is offered.
            long ox = (long)cx << WorldConstants.ChunkShift;
            long oy = (long)cy << WorldConstants.ChunkShift;
            return MiningShape.Make(MiningShapeType.Square, WorldConstants.ChunkSize + 1, 1, ox + WorldConstants.ChunkSize / 2, oy + WorldConstants.ChunkSize / 2, 1f, 0f);
        }

        [Test]
        public void QaF5_TheWholeChunkShortcutNeverTakesACellTheLevelForbids()
        {
            GameWorld w = World(956);
            byte gold = Id(w, "GoldOre");
            byte soil = Id(w, "Soil");
            long cells = WorldConstants.ChunkCellCount;
            // Chunk row -8 = 17.9..20.5 m: stone stratum. Level 30 (tier 4) may use the shortcut, gold needs level 40.
            FillChunk(w, 60, -8, gold);
            WorkerAgent a30 = Hire(w, 30);
            Backpack bag = BigBag(w);
            Assert.IsTrue(w.Mining.NeedsJob(OverChunk(60, -8)), "a large job");
            StrikeResult r = RunJob(w, OverChunk(60, -8), a30.Gate, bag, null);
            Assert.AreEqual(cells, CountInChunk(w, 60, -8, gold), "level 30: every gold cell stays");
            Assert.AreEqual(0L, bag.Counts[gold]);
            Assert.GreaterOrEqual((long)r.LevelBlocked, cells);
            WorkerAgent a40 = Hire(w, 40);
            RunJob(w, OverChunk(60, -8), a40.Gate, bag, null);
            Assert.AreEqual(0L, CountInChunk(w, 60, -8, gold), "level 40 takes the chunk");
            Assert.AreEqual(cells, bag.Counts[gold]);
            // Level 9: soil (tier 1) in the stone stratum (tier 2), a whole chunk of it.
            FillChunk(w, 64, -8, soil);
            WorkerAgent a9 = Hire(w, 9);
            Backpack bag9 = BigBag(w);
            RunJob(w, OverChunk(64, -8), a9.Gate, bag9, null);
            Assert.AreEqual(cells, CountInChunk(w, 64, -8, soil), "level 9: the soil chunk in the stone stratum stays");
            Assert.AreEqual(0L, bag9.Counts[soil]);
        }

        [Test]
        public void QaF6_AManualAreaNeverGetsAWorkerIntoGroundItsLevelForbids()
        {
            GameWorld w = World(957);
            Fill(w, 17000, StoneY - 20, 17030, StoneY, Id(w, "Stone"));
            WorkerAgent lo = Hire(w, 5);
            WorkerAgent hi = Hire(w, 15);
            CrewManager.ZoneWork refusal;
            int excluded;
            int n = w.Crew.AssignManualZone(new List<WorkerAgent> { lo, hi }, 17000, StoneY - 20, 17030, StoneY, out refusal, out excluded);
            Assert.AreEqual(1, n, "only the level-15 worker gets the stone area");
            Assert.AreEqual(1, excluded);
            Assert.IsFalse(lo.HasZone);
            Assert.IsTrue(hi.HasZone);
            WorkerAgent lo2 = Hire(w, 5);
            n = w.Crew.AssignManualZone(new List<WorkerAgent> { lo2 }, 17000, StoneY - 20, 17030, StoneY, out refusal, out excluded);
            Assert.AreEqual(0, n);
            Assert.AreEqual(CrewManager.ZoneWork.OnlyLevelBlocked, refusal, "refused for the level");
            Assert.IsFalse(lo2.HasZone);
        }

        /// <summary>A worker in a 20 m gallery with a manual area forced on it (bypassing the assignment check), run 30 s.</summary>
        private static void ForcedAreaRun(int level, out long solidBefore, out long solidAfter, out long stoneCarried)
        {
            GameWorld w = World(958);
            DebugWorldTools.Carve(w, 300.0, -20.0, 304.0, -17.6);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 302.0, -20.0, level);
            Assert.Less(a.Motor.Y, -19.0, "in the gallery");
            long zx0 = 29800;
            long zy0 = -2200;
            long zx1 = 30600;
            long zy1 = -1600;
            solidBefore = TestWorlds.SolidCount(w, zx0, zy0, zx1, zy1);
            w.Crew.SetZone(a, zx0, zy0, zx1, zy1, true);
            TestWorlds.Run(w, 30f, 1f / 30f);
            solidAfter = TestWorlds.SolidCount(w, zx0, zy0, zx1, zy1);
            stoneCarried = a.Backpack.Counts[Id(w, "Stone")];
            TestContext.WriteLine("[QA-F6b] level " + level + ": solid " + solidBefore + " -> " + solidAfter + ", stone carried " + stoneCarried + ", mined " + a.LifetimeCellsMined + ", level blocks " + w.CrewLevelBlockedTotal + ", state " + a.State);
        }

        [Test]
        public void QaF6b_AManualAreaForcedOnALowLevelStillDigsNothingForbidden()
        {
            long before;
            long after;
            long stone;
            ForcedAreaRun(5, out before, out after, out stone);
            Assert.AreEqual(before, after, "level 5 in a stone-stratum area: not one cell dug");
            Assert.AreEqual(0L, stone);
            // Control: the same area and time with level 15 does get dug.
            ForcedAreaRun(15, out before, out after, out stone);
            Assert.Less(after, before, "level 15 digs there");
        }

        [Test]
        public void QaF7_LevelBlocksAreNotCountedAsHardBlocks()
        {
            GameWorld w = World(959);
            WorkerAgent a = Hire(w, 9);
            Put(w, 9000, StoneY, Id(w, "Stone"));
            long hard = w.CrewHardBlockedTotal;
            long level = w.CrewLevelBlockedTotal;
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 1, 1, 9000, StoneY, 1f, 0f);
            StrikeResult r = w.Mining.Strike(shape, a.Gate, a.Backpack, new StrikeResult(w.Defs.Materials.Count));
            w.OnStrikeCompleted(a, shape, r);
            Assert.AreEqual(1, r.LevelBlocked);
            Assert.AreEqual(0, r.HardBlocked);
            Assert.AreEqual(hard, w.CrewHardBlockedTotal, "not a hardness block");
            Assert.AreEqual(level + 1, w.CrewLevelBlockedTotal);
        }

        private static void LoadSaleBag(GameWorld w, Agent a, byte soil, byte stone, byte coal)
        {
            a.Backpack.Add(soil, 20, 150);
            a.Backpack.Add(stone, 3, 270);
            a.Backpack.Add(coal, 1, 140);
        }

        private static int GcSamples(Action action)
        {
            Recorder rec = Recorder.Get("GC.Alloc");
            rec.enabled = false;
            rec.FilterToCurrentThread();
            rec.enabled = true;
            try
            {
                action();
            }
            finally
            {
                rec.enabled = false;
                rec.CollectFromAllThreads();
            }
            return rec.sampleBlockCount;
        }

        [Test]
        public void QaF8_OneSellBackpackCallAllocatesNothingForXp()
        {
            GameWorld w = World(960);
            WorkerAgent a = Hire(w, 1);
            PlayerAgent p = w.Player;
            p.Backpack.CapacityGrams = long.MaxValue / 4;
            byte soil = Id(w, "Soil");
            byte stone = Id(w, "Stone");
            byte coal = Id(w, "Coal");
            SaleReceipt fixedReceipt = new SaleReceipt();
            fixedReceipt.Lines.Add(new KeyValuePair<byte, long>(soil, 20));
            fixedReceipt.CellsSold = 20;
            fixedReceipt.GramsSold = 3000;
            for (int i = 0; i < 300; i++)
            {
                LoadSaleBag(w, a, soil, stone, coal);
                w.SellBackpack(a, null);
                LoadSaleBag(w, p, soil, stone, coal);
                w.SellBackpack(p, null);
                w.Progression.ApplySale(a, fixedReceipt);
            }
            // 1) GC.GetAllocatedBytesForCurrentThread around exactly one call, with a 4 KB control first.
            object keep;
            long c0 = GC.GetAllocatedBytesForCurrentThread();
            keep = new byte[4096];
            long c1 = GC.GetAllocatedBytesForCurrentThread();
            LoadSaleBag(w, a, soil, stone, coal);
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            w.SellBackpack(a, null);
            long a1 = GC.GetAllocatedBytesForCurrentThread();
            LoadSaleBag(w, p, soil, stone, coal);
            long p0 = GC.GetAllocatedBytesForCurrentThread();
            w.SellBackpack(p, null);
            long p1 = GC.GetAllocatedBytesForCurrentThread();
            long s0 = GC.GetAllocatedBytesForCurrentThread();
            w.Progression.ApplySale(a, fixedReceipt);
            long s1 = GC.GetAllocatedBytesForCurrentThread();
            // 2) Profiler GC.Alloc samples around one call (allocation count), with a control.
            object[] holder = new object[1];
            Action control = () => holder[0] = new byte[4096];
            Action workerSale = () => w.SellBackpack(a, null);
            Action playerSale = () => w.SellBackpack(p, null);
            Action applyOnly = () => w.Progression.ApplySale(a, fixedReceipt);
            int ctlSamples = GcSamples(control);
            LoadSaleBag(w, a, soil, stone, coal);
            int workerSamples = GcSamples(workerSale);
            LoadSaleBag(w, p, soil, stone, coal);
            int playerSamples = GcSamples(playerSale);
            int applySamples = GcSamples(applyOnly);
            // 3) GC.GetTotalMemory over 1,000 calls each (coarse: heap block granularity), with a control.
            GC.Collect();
            long m0 = GC.GetTotalMemory(false);
            object[] many = new object[1000];
            for (int i = 0; i < many.Length; i++)
            {
                many[i] = new byte[64];
            }
            long m1 = GC.GetTotalMemory(false);
            GC.Collect();
            long m2 = GC.GetTotalMemory(false);
            for (int i = 0; i < 1000; i++)
            {
                LoadSaleBag(w, a, soil, stone, coal);
                w.SellBackpack(a, null);
            }
            long m3 = GC.GetTotalMemory(false);
            GC.Collect();
            long m4 = GC.GetTotalMemory(false);
            for (int i = 0; i < 1000; i++)
            {
                LoadSaleBag(w, p, soil, stone, coal);
                w.SellBackpack(p, null);
            }
            long m5 = GC.GetTotalMemory(false);
            string report = "[QA-GC] GetAllocatedBytesForCurrentThread: control(new byte[4096])=" + (c1 - c0) + " B, worker SellBackpack=" + (a1 - a0) + " B, player SellBackpack=" + (p1 - p0) + " B, ApplySale=" + (s1 - s0) + " B"
                + " | GC.Alloc samples: control=" + ctlSamples + ", worker sale=" + workerSamples + ", player sale=" + playerSamples + ", ApplySale=" + applySamples
                + " | GetTotalMemory x1000: control(1000 x byte[64])=" + (m1 - m0) + " B, worker sales=" + (m3 - m2) + " B, player sales=" + (m5 - m4) + " B";
            TestContext.WriteLine(report);
            Debug.Log(report);
            Assert.IsNotNull(keep);
            Assert.IsNotNull(many[999]);
            bool bytesWork = c1 - c0 >= 4096;
            bool samplesWork = ctlSamples > 0;
            if (bytesWork)
            {
                Assert.AreEqual(p1 - p0, a1 - a0, "a worker's sale allocates exactly what a player's (no XP hook allocation)");
                Assert.AreEqual(0L, s1 - s0, "ApplySale allocates nothing");
            }
            if (samplesWork)
            {
                Assert.AreEqual(playerSamples, workerSamples, "same allocation count for a worker's and a player's sale");
                Assert.AreEqual(0, applySamples, "ApplySale allocates nothing");
            }
            if (!bytesWork && !samplesWork)
            {
                Assert.Inconclusive("no allocation measure saw its control: " + report);
            }
        }

        // ------------------------------------------------------------------ D9

        [Test]
        public void QaD1_WorkersHaveNoPowerGate()
        {
            GameWorld w = World(961);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.Upgrades.SetLevel("crew.power", 10);
            w.ApplyAllStats();
            WorkerAgent lo = Hire(w, 1);
            Assert.AreEqual(13, lo.Power, "the most crew power there is");
            Assert.IsFalse(lo.Gate.IsPlayer);
            Put(w, 10000, StoneY, Id(w, "Stone"));
            StrikeResult r = StrikeCell(w, lo.Gate, 10000, StoneY, BigBag(w));
            Assert.AreEqual(0, r.Removed, "power 13 does not let a level-1 worker mine stone");
            Assert.AreEqual(1, r.LevelBlocked);
            Put(w, 10005, SoilY, Id(w, "Soil"));
            Assert.AreEqual(1, StrikeCell(w, lo.Gate, 10005, SoilY, BigBag(w)).Removed);
            GameWorld w2 = World(962);
            WorkerAgent hi = Hire(w2, 50);
            Assert.AreEqual(3, hi.Power, "the least crew power there is");
            string[] hard = { "RubyOre", "DiamondOre", "DeepCrystal", "AncientOre", "AbyssOre" };
            for (int i = 0; i < hard.Length; i++)
            {
                byte m = Id(w2, hard[i]);
                Assert.Greater(w2.Defs.Materials.Get(m).Hardness, 3, hard[i] + " is harder than power 3");
                Put(w2, 10100 + i * 5, StoneY, m);
                Backpack bag = BigBag(w2);
                Assert.AreEqual(1, StrikeCell(w2, hi.Gate, 10100 + i * 5, StoneY, bag).Removed, "level 50 mines " + hard[i] + " with power 3");
                Assert.AreEqual(1L, bag.Counts[m]);
            }
        }

        [Test]
        public void QaD2_ThePlayerKeepsTheHardnessRuleAndNoLevelRule()
        {
            GameWorld w = World(963);
            PlayerAgent p = w.Player;
            Assert.AreEqual(3, p.Power, "player.power 3 with the pickaxe");
            Assert.IsTrue(p.Gate.IsPlayer);
            string[] mineable = { "Stone", "Coal", "Soil" };
            long[] ys = { StoneY, StoneY, BasaltY };
            for (int i = 0; i < mineable.Length; i++)
            {
                byte m = Id(w, mineable[i]);
                Put(w, 11000 + i * 5, ys[i], m);
                StrikeResult r = StrikeCell(w, p.Gate, 11000 + i * 5, ys[i], BigBag(w));
                Assert.AreEqual(1, r.Removed, "player mines " + mineable[i] + " at " + (-ys[i] / 100) + " m (no level, no stratum rule)");
                Assert.AreEqual(0, r.LevelBlocked);
            }
            string[] tooHard = { "CopperOre", "IronOre", "Basalt" };
            for (int i = 0; i < tooHard.Length; i++)
            {
                byte m = Id(w, tooHard[i]);
                Put(w, 11100 + i * 5, StoneY, m);
                StrikeResult r = StrikeCell(w, p.Gate, 11100 + i * 5, StoneY, BigBag(w));
                Assert.AreEqual(0, r.Removed, tooHard[i] + " is harder than power 3");
                Assert.AreEqual(1, r.HardBlocked);
                Assert.AreEqual(0, r.LevelBlocked);
                Assert.AreEqual(m, w.Terrain.GetMaterial(11100 + i * 5, StoneY));
            }
        }

        [Test]
        public void QaD3_ACellEligibleAtTheChoiceButChangedBeforeTheBlowIsNotTaken()
        {
            GameWorld w = World(964);
            byte gravel = Id(w, "Gravel");
            byte stone = Id(w, "Stone");
            // Galleries 2.6..5 m deep: gravel stratum (tier 1) all round.
            DebugWorldTools.Carve(w, 120.0, -5.0, 124.0, -2.6);
            DebugWorldTools.Carve(w, 130.0, -5.0, 134.0, -2.6);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 122.0, -5.0, 1);
            WorkerAgent c = DebugWorldTools.SpawnWorker(w, 132.0, -5.0, 1);
            Assert.Less(a.Motor.Y, -4.5);
            Assert.Less(c.Motor.Y, -4.5);
            long fx;
            long fy;
            FloorBelow(w, a, out fx, out fy);
            Put(w, fx, fy, gravel);
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(a.Gate, gravel, fx, fy), "eligible when chosen");
            long tx = fx;
            long ty = fy;
            SwingOnce(w, a, fx, fy, () => Put(w, tx, ty, stone));
            Assert.AreEqual(stone, w.Terrain.GetMaterial(fx, fy), "the cell became stone before the blow: it stays");
            Assert.AreEqual(0L, a.Backpack.Counts[stone]);
            Assert.AreEqual(1, a.LastStrike.LevelBlocked);
            // Control: the same swing on an unchanged gravel floor takes it.
            FloorBelow(w, c, out fx, out fy);
            Put(w, fx, fy, gravel);
            SwingOnce(w, c, fx, fy, null);
            Assert.IsFalse(w.Terrain.IsSolid(fx, fy), "the unchanged cell is mined");
        }

        [Test]
        public void QaD3b_ACellTheAiChoseThatChangedBeforeTheBlowIsNotTaken()
        {
            GameWorld w = World(965);
            byte coal = Id(w, "Coal");
            DebugWorldTools.Carve(w, 150.0, -5.0, 158.0, -2.6);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 154.0, -5.0, 1);
            Assert.Less(a.Motor.Y, -4.5, "in the gallery");
            bool swinging = TestWorlds.RunUntil(w, () => a.State == WorkerState.Mining && a.IsSwinging && !a.ImpactDone && a.Job == null, 30f, 1f / 30f);
            Assert.IsTrue(swinging, "the worker chose a cell itself");
            long tx = a.SwingTargetX;
            long ty = a.SwingTargetY;
            byte chosen = w.Terrain.GetMaterial(tx, ty);
            TestContext.WriteLine("[QA-D3b] the AI chose (" + tx + ", " + ty + ") " + w.Defs.Materials.Get(chosen).Key + " at " + w.Clock.SimTime.ToString("0.00") + " s");
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(a.Gate, chosen, tx, ty), "its choice was eligible");
            Put(w, tx, ty, coal);
            long strikes = a.LifetimeStrikes;
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.LifetimeStrikes > strikes, 5f, 1f / 30f), "the blow lands");
            Assert.AreEqual(coal, w.Terrain.GetMaterial(tx, ty), "coal (level 20) stays");
            Assert.AreEqual(0L, a.Backpack.Counts[coal]);
            Assert.Greater(a.LastStrike.LevelBlocked, 0);
        }

        [Test]
        public void QaD3c_CellsChangedInsideARunningLargeJobAreNotTaken()
        {
            GameWorld w = World(966);
            byte soil = Id(w, "Soil");
            byte stone = Id(w, "Stone");
            // 201 x 201 cells at 3..5 m: tier-1 strata only, filled with soil.
            Fill(w, 20000, -500, 20200, -300, soil);
            WorkerAgent a = Hire(w, 9);
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 201, 1, 20100, -400, 1f, 0f);
            Assert.IsTrue(w.Mining.NeedsJob(shape));
            Backpack bag = BigBag(w);
            StrikeResult r = RunJob(w, shape, a.Gate, bag, () => Fill(w, 20095, -405, 20104, -396, stone));
            Assert.AreEqual(100L, CountMat(w, 20095, -405, 20104, -396, stone), "the 100 cells that became stone stay");
            Assert.AreEqual(0L, bag.Counts[stone]);
            Assert.AreEqual(40401L - 100L, bag.Counts[soil], "the rest of the soil is taken");
            Assert.AreEqual(100, r.LevelBlocked);
        }

        [Test]
        public void QaD4_OnlyLevelsReachedWhileEmployedFeedTheRecruitStage()
        {
            GameWorld w = World(967);
            WorkerAgent a = Hire(w, 1);
            List<int> qualified = new List<int>();
            w.Progression.FirstTierSale += (t, wa, q) =>
            {
                if (q)
                {
                    qualified.Add(t);
                }
            };
            Stow(w, a, "Soil", 9662);
            Stow(w, a, "Sand", 1);
            Stow(w, a, "Gravel", 3);
            w.SellBackpack(a, null);
            Assert.AreEqual(10, a.Level);
            Assert.AreEqual(0, w.Progression.LastSale.MaxQualifiedTier, "tier 1 is no new stage");
            SellCells(w, a, "Stone", 1);
            Assert.AreEqual(2, w.Progression.LastSale.MaxQualifiedTier, "hired at 1, reached 10 at work, sold stone");
            CollectionAssert.AreEqual(new List<int> { 2 }, qualified);
            WorkerAgent b = Hire(w, 10);
            SellCells(w, b, "Stone", 1);
            Assert.AreEqual(0, w.Progression.LastSale.MaxQualifiedTier, "hired at level 10: not reached while employed");
            WorkerAgent c = Hire(w, 15);
            SellCells(w, c, "Coal", 1);
            Assert.AreEqual(0, w.Progression.LastSale.MaxQualifiedTier, "level 15 is below coal's level 20");
            CollectionAssert.AreEqual(new List<int> { 2 }, qualified, "one qualified first sale in all");
        }

        // ------------------------------------------------------------------ diagnosis of a suite regression

        // ------------------------------------------------------------------ end to end

        [Test]
        public void QaE1_ARealCrewEarnsXpOnlyFromItsOwnSales()
        {
            GameWorld w = World(990);
            WorkerAgent[] crew = new WorkerAgent[3];
            long[] handXp = new long[3];
            long[] handGrams = new long[3];
            int[] sales = new int[3];
            for (int i = 0; i < crew.Length; i++)
            {
                crew[i] = DebugWorldTools.SpawnWorker(w, 4.0 + i * 0.4, 0.0, 1);
            }
            w.Sold += (ag, r, f) =>
            {
                for (int i = 0; i < crew.Length; i++)
                {
                    if (ag == crew[i] && r.CellsSold > 0)
                    {
                        sales[i]++;
                        handXp[i] += HandXp(w, r);
                        handGrams[i] += HandGrams(w, r);
                    }
                }
            };
            long[] lastEarned = new long[3];
            int[] lastSales = new int[3];
            int offSale = 0;
            int total = 0;
            for (int step = 0; step < 240 * 30 && total < 4; step++)
            {
                w.Tick(1f / 30f);
                total = 0;
                for (int i = 0; i < crew.Length; i++)
                {
                    if (crew[i].EarnedXpMilli != lastEarned[i] && sales[i] == lastSales[i])
                    {
                        offSale++;
                    }
                    lastEarned[i] = crew[i].EarnedXpMilli;
                    lastSales[i] = sales[i];
                    total += sales[i];
                }
            }
            TestContext.WriteLine("[QA-E1] sim " + w.Clock.SimTime.ToString("0.0") + " s, sales " + sales[0] + "/" + sales[1] + "/" + sales[2] + ", earned mXP " + crew[0].EarnedXpMilli + "/" + crew[1].EarnedXpMilli + "/" + crew[2].EarnedXpMilli + ", levels " + crew[0].Level + "/" + crew[1].Level + "/" + crew[2].Level);
            Assert.GreaterOrEqual(total, 2, "the crew mined and sold on its own");
            Assert.AreEqual(0, offSale, "XP moved only on a tick where that worker sold");
            for (int i = 0; i < crew.Length; i++)
            {
                int hl;
                long hx;
                HandLevel(1, 0, handXp[i], out hl, out hx);
                AssertProgress(crew[i], hl, hx, 1, handXp[i], handGrams[i], "worker " + i + " (" + sales[i] + " sales)");
            }
        }
    }
}
