using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// WP2a worker levels: XP from sold weight (exact milli-XP), the level curve, and the one mining eligibility rule
    /// (material tier, stratum tier, player hardness) on every mining path. Expected values are written by hand from the
    /// design tables (Logs/Overhaul_v5/design/wp2a_progression.md section 10), never computed by the code under test.
    /// IDs (P01, E05b, ...) are the rows of those tables.
    /// </summary>
    [SpecData]
    public class ProgressionTests
    {
        /// <summary>20 m: inside the stone stratum (tier 2) in every column.</summary>
        private const long StoneY = -2000;
        /// <summary>400 m: inside the basalt stratum (tier 4) in every column.</summary>
        private const long BasaltY = -40000;

        // level_xp.json Lv1..59 (xp_to_next and cumulative), copied by hand.
        private static readonly long[] XpToNext = { 100, 110, 120, 140, 160, 170, 190, 220, 240, 270, 300, 330, 370, 420, 470, 520, 580, 650, 720, 810, 900, 1000, 1120, 1250, 1400, 1560, 1740, 1940, 2170, 2420, 2700, 3010, 3360, 3750, 4190, 4680, 5220, 5830, 6500, 7260, 8100, 9040, 10090, 11260, 12570, 14030, 15660, 17480, 19510, 21770, 24300, 27120, 30270, 33790, 37710, 42090, 46980, 52430, 58520 };
        private static readonly long[] CumulativeXp = { 0, 100, 210, 330, 470, 630, 800, 990, 1210, 1450, 1720, 2020, 2350, 2720, 3140, 3610, 4130, 4710, 5360, 6080, 6890, 7790, 8790, 9910, 11160, 12560, 14120, 15860, 17800, 19970, 22390, 25090, 28100, 31460, 35210, 39400, 44080, 49300, 55130, 61630, 68890, 76990, 86030, 96120, 107380, 119950, 133980, 149640, 167120, 186630, 208400, 232700, 259820, 290090, 323880, 361590, 403680, 450660, 503090 };

        // ------------------------------------------------------------------ helpers

        private static GameWorld World(ulong seed)
        {
            return TestWorlds.NewWithoutCaves(seed);
        }

        private static byte Id(GameWorld w, string key)
        {
            return w.Defs.Materials.IdOf(key);
        }

        /// <summary>A worker of this level on the surface near the camp, with room for any test load.</summary>
        private static WorkerAgent Hire(GameWorld w, int level)
        {
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 4.0 + (w.Crew.Workers.Count % 20) * 0.3, 0.0, level);
            a.Backpack.CapacityGrams = long.MaxValue / 4;
            return a;
        }

        private static Backpack Bag(GameWorld w)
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

        private static SaleReceipt Receipt(GameWorld w, string key, long count)
        {
            SaleReceipt r = new SaleReceipt();
            AddLine(w, r, key, count);
            return r;
        }

        private static void AddLine(GameWorld w, SaleReceipt r, string key, long count)
        {
            byte id = Id(w, key);
            r.Lines.Add(new KeyValuePair<byte, long>(id, count));
            r.CellsSold += count;
            r.GramsSold += count * w.Defs.Materials.Get(id).MassGrams;
        }

        /// <summary>The real sale path: the cells go into the worker's backpack and it sells at a camp.</summary>
        private static SaleReceipt Sell(GameWorld w, Agent a, string key, long count)
        {
            byte id = Id(w, key);
            a.Backpack.Add(id, count, w.Defs.Materials.Get(id).MassGrams);
            return w.SellBackpack(a, null);
        }

        private static StrikeResult StrikeOne(GameWorld w, MineGate g, long x, long y, Backpack bag)
        {
            StrikeResult r = new StrikeResult(w.Defs.Materials.Count);
            return w.Mining.Strike(MiningShape.Make(MiningShapeType.Square, 1, 1, x, y, 1f, 0f), g, bag, r);
        }

        private static int Eligible(GameWorld w, int tier)
        {
            int n = 0;
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                if (!a.Dismissing && w.Defs.Progression.TierOfLevel(a.Level) >= tier)
                {
                    n++;
                }
            }
            return n;
        }

        // ------------------------------------------------------------------ 10.1 XP (P)

        [Test]
        public void P01_SoilSaleGivesExactMilliXp()
        {
            GameWorld w = World(101);
            WorkerAgent a = Hire(w, 1);
            SaleReceipt r = Sell(w, a, "Soil", 20);
            Assert.AreEqual(20, r.CellsSold);
            Assert.AreEqual(3000L, a.XpMilli, "20 x 150 g x 1 XP/kg = 3 XP");
            Assert.AreEqual(3000L, a.EarnedXpMilli);
            Assert.AreEqual(3000L, a.SoldGrams);
            Assert.AreEqual(1, a.Level);
        }

        [Test]
        public void P02_SpecExampleInGrams()
        {
            ProgressionRules rules = TestWorlds.Defs().Progression;
            long xp = rules.XpMilliForGrams(1, 10000) + rules.XpMilliForGrams(2, 5000) + rules.XpMilliForGrams(3, 2500);
            Assert.AreEqual(30000L, xp, "10 kg soil + 5 kg stone + 2.5 kg coal = 30 XP");
            GameWorld w = World(102);
            Assert.AreEqual(30000L, w.Progression.ApplySale(Hire(w, 1), Receipt(w, "Soil", 200)).XpMilli, "200 soil cells = 30 kg = 30 XP");
        }

        [Test]
        public void P03_MixedSale()
        {
            GameWorld w = World(103);
            WorkerAgent a = Hire(w, 1);
            string[] keys = { "Soil", "Stone", "Coal", "IronOre", "GoldOre", "Obsidian" };
            long[] counts = { 20, 10, 5, 2, 1, 1 };
            for (int i = 0; i < keys.Length; i++)
            {
                byte id = Id(w, keys[i]);
                a.Backpack.Add(id, counts[i], w.Defs.Materials.Get(id).MassGrams);
            }
            SaleReceipt r = w.SellBackpack(a, null);
            Assert.AreEqual(8050L, r.GramsSold);
            SaleXp s = w.Progression.LastSale;
            Assert.AreEqual(33600L, s.XpMilli, "3,000 + 5,400 + 2,800 + 8,000 + 6,400 + 8,000");
            Assert.AreEqual(8050L, s.Grams);
            Assert.AreEqual(6, s.MaxTierSold);
            Assert.AreEqual(0, s.MaxQualifiedTier);
            Assert.AreEqual(1, a.Level);
            Assert.AreEqual(33600L, a.XpMilli);
        }

        [Test]
        public void P04_OneCellOfEachMaterial()
        {
            GameWorld w = World(104);
            WorkerAgent a = Hire(w, 1);
            string[] keys = { "Soil", "Sand", "Gravel", "Stone", "Coal", "CopperOre", "IronOre", "Basalt", "OilShale", "CrudeOil", "SilverOre", "GoldOre", "Obsidian", "RubyOre", "EmeraldOre", "DiamondOre", "DeepCrystal", "AncientOre", "AbyssOre", "Bridge" };
            long[] milli = { 150, 160, 180, 540, 560, 1400, 4000, 2320, 2400, 720, 5600, 6400, 8000, 12800, 8800, 11200, 16000, 22400, 24000, 0 };
            for (int i = 0; i < keys.Length; i++)
            {
                SaleXp s = w.Progression.ApplySale(a, Receipt(w, keys[i], 1));
                Assert.AreEqual(milli[i], s.XpMilli, keys[i]);
            }
            Assert.AreEqual(ProgressionRules.NeverTier, w.Defs.Progression.TierOf(Id(w, "Bridge")));
            Assert.AreEqual(ProgressionRules.NeverTier, w.Defs.Progression.TierOf(WorldConstants.Air));
        }

        [Test]
        public void P05_CurveTable()
        {
            ProgressionRules rules = TestWorlds.Defs().Progression;
            Assert.AreEqual(59, XpToNext.Length);
            for (int l = 1; l <= 59; l++)
            {
                Assert.AreEqual(XpToNext[l - 1] * 1000, rules.RequiredXpMilli(l), "required, level " + l);
                Assert.AreEqual(CumulativeXp[l - 1] * 1000, rules.CumulativeXpMilli(l), "cumulative, level " + l);
            }
            Assert.AreEqual(561610L * 1000, rules.CumulativeXpMilli(60));
            Assert.AreEqual(5290550L * 1000, rules.RequiredXpMilli(100));
            Assert.AreEqual(45558950L * 1000, rules.CumulativeXpMilli(100));
            Assert.AreEqual(279898675560L * 1000, rules.RequiredXpMilli(199));
            Assert.AreEqual(2410360186860L * 1000, rules.CumulativeXpMilli(199));
            Assert.AreEqual(312401398170L * 1000, rules.RequiredXpMilli(200));
            Assert.AreEqual(2690258862420L * 1000, rules.CumulativeXpMilli(200));
            Assert.AreEqual(3002660260590L * 1000, rules.CumulativeXpMilli(201));
            Assert.AreEqual(200, rules.MaxLevel);
        }

        private static void AssertSale(GameWorld w, int fromLevel, string key, long cells, int level, long xp)
        {
            WorkerAgent a = Hire(w, fromLevel);
            w.Progression.ApplySale(a, Receipt(w, key, cells));
            Assert.AreEqual(level, a.Level, "Lv" + fromLevel + " + " + cells + " " + key + ": level");
            Assert.AreEqual(xp, a.XpMilli, "Lv" + fromLevel + " + " + cells + " " + key + ": milli-XP");
        }

        [Test]
        public void P06_TierBandsTakeTheSpecSales()
        {
            GameWorld w = World(106);
            AssertSale(w, 1, "Soil", 9667, 10, 50);
            AssertSale(w, 1, "Soil", 9666, 9, 239900);
            AssertSale(w, 10, "Stone", 8575, 20, 500);
            AssertSale(w, 10, "Stone", 8574, 19, 719960);
            AssertSale(w, 20, "Coal", 24804, 30, 240);
            AssertSale(w, 20, "Coal", 24803, 29, 2169680);
            AssertSale(w, 30, "IronOre", 10415, 40, 0);
            AssertSale(w, 30, "IronOre", 10414, 39, 6496000);
            AssertSale(w, 40, "GoldOre", 19532, 50, 4800);
            AssertSale(w, 40, "GoldOre", 19531, 49, 19508400);
            AssertSale(w, 50, "Obsidian", 46873, 60, 4000);
            AssertSale(w, 50, "Obsidian", 46872, 59, 58516000);
        }

        [Test]
        public void P07_SeveralLevelsAtOnceCarryTheRest()
        {
            GameWorld w = World(107);
            AssertSale(w, 1, "Soil", 10000, 10, 50000);
            AssertSale(w, 1, "Obsidian", 1000000, 84, 145090000);
            WorkerAgent a = Hire(w, 5);
            w.Progression.Restore(a, 5, 100000, 5, 0, 0);
            w.Progression.ApplySale(a, Receipt(w, "Soil", 20000));
            Assert.AreEqual(15, a.Level);
            Assert.AreEqual(430000L, a.XpMilli);
        }

        [Test]
        public void P08_ExactBoundaries()
        {
            GameWorld w = World(108);
            long[] start = { 239850, 239999, 239849 };
            int[] level = { 10, 10, 9 };
            long[] xp = { 0, 149, 239999 };
            for (int i = 0; i < start.Length; i++)
            {
                WorkerAgent a = Hire(w, 9);
                w.Progression.Restore(a, 9, start[i], 9, 0, 0);
                w.Progression.ApplySale(a, Receipt(w, "Soil", 1));
                Assert.AreEqual(level[i], a.Level, "Lv9/" + start[i] + " + 1 soil");
                Assert.AreEqual(xp[i], a.XpMilli, "Lv9/" + start[i] + " + 1 soil");
            }
        }

        [Test]
        public void P09_StoneFromLevel10()
        {
            GameWorld w = World(109);
            AssertSale(w, 10, "Stone", 10000, 20, 770000);
        }

        [Test]
        public void P10_SplitSalesEqualOneSale()
        {
            GameWorld w = World(110);
            WorkerAgent a = Hire(w, 1);
            WorkerAgent b = Hire(w, 1);
            int upsA = 0;
            int upsB = 0;
            w.Progression.LevelUp += (wa, from, to) =>
            {
                if (wa == a)
                {
                    upsA++;
                }
                if (wa == b)
                {
                    upsB++;
                }
            };
            w.Progression.ApplySale(a, Receipt(w, "Soil", 10000));
            SaleReceipt small = Receipt(w, "Soil", 20);
            for (int i = 0; i < 500; i++)
            {
                w.Progression.ApplySale(b, small);
            }
            WorkerAgent[] both = { a, b };
            for (int i = 0; i < both.Length; i++)
            {
                Assert.AreEqual(10, both[i].Level);
                Assert.AreEqual(50000L, both[i].XpMilli);
                Assert.AreEqual(1500000L, both[i].EarnedXpMilli);
                Assert.AreEqual(1500000L, both[i].SoldGrams);
            }
            Assert.AreEqual(1, upsA, "one sale, one level-up event");
            Assert.AreEqual(9, upsB, "one event per sale that crossed a level");
        }

        [Test]
        public void P11_EarnedXpMatchesTheCurveAfterRandomSales()
        {
            GameWorld w = World(111);
            ProgressionRules rules = w.Defs.Progression;
            WorkerAgent a = Hire(w, 7);
            string[] keys = { "Soil", "Sand", "Gravel", "Stone", "Coal", "CopperOre", "IronOre", "Basalt", "CrudeOil", "SilverOre", "GoldOre", "Obsidian", "DiamondOre", "AbyssOre", "Bridge" };
            System.Random rng = new System.Random(20261205);
            for (int i = 0; i < 1000; i++)
            {
                SaleReceipt r = new SaleReceipt();
                int lines = 1 + rng.Next(3);
                for (int k = 0; k < lines; k++)
                {
                    AddLine(w, r, keys[rng.Next(keys.Length)], 1 + rng.Next(500));
                }
                w.Progression.ApplySale(a, r);
                Assert.Less(a.Level, rules.MaxLevel, "the cap would end the identity");
                Assert.AreEqual(a.EarnedXpMilli, rules.CumulativeXpMilli(a.Level) + a.XpMilli - rules.CumulativeXpMilli(a.StartLevel), "sale " + i);
            }
            Assert.AreEqual(7, a.StartLevel);
            Assert.Greater(a.Level, 20);
        }

        [Test]
        public void P12_TheCapHoldsAFullBar()
        {
            GameWorld w = World(112);
            WorkerAgent a = Hire(w, 199);
            SaleXp s = w.Progression.ApplySale(a, Receipt(w, "Obsidian", 100000000000L));
            Assert.AreEqual(800000000000000L, s.XpMilli, "1e11 cells x 250 g x 32 XP/kg");
            Assert.AreEqual(200, a.Level);
            Assert.AreEqual(312401398170000L, a.XpMilli, "the bar stops full at the last level");
            Assert.AreEqual(6, a.Tier);
        }

        [Test]
        public void P13_PlayerSalesGiveWorkersNothing()
        {
            GameWorld w = World(113);
            WorkerAgent a = Hire(w, 1);
            int events = 0;
            w.Progression.LevelUp += (wa, from, to) => events++;
            w.Progression.FirstTierSale += (t, wa, q) => events++;
            SaleReceipt r = Sell(w, w.Player, "Soil", 20);
            Assert.AreEqual(20, r.CellsSold, "the player sold");
            Assert.AreEqual(0L, a.XpMilli);
            Assert.AreEqual(0L, a.EarnedXpMilli);
            Assert.AreEqual(0, events);
            Assert.AreEqual(0L, w.Progression.LastSale.XpMilli);
            Assert.AreEqual(0, w.Progression.LastSale.MaxQualifiedTier);
        }

        [Test]
        public void P14_EmptyAndRepeatedSalesGiveNothing()
        {
            GameWorld w = World(114);
            WorkerAgent a = Hire(w, 1);
            int events = 0;
            w.Progression.LevelUp += (wa, from, to) => events++;
            w.Progression.FirstTierSale += (t, wa, q) => events++;
            Assert.AreEqual(0, w.SellBackpack(a, null).CellsSold);
            Assert.AreEqual(0L, a.EarnedXpMilli);
            Sell(w, a, "Soil", 20);
            Assert.AreEqual(3000L, a.EarnedXpMilli);
            Assert.AreEqual(1, events, "first soil sale of the game");
            Assert.AreEqual(0, w.SellBackpack(a, null).CellsSold, "the backpack was emptied by the sale");
            Assert.AreEqual(3000L, a.EarnedXpMilli);
            Assert.AreEqual(1, events);
        }

        [Test]
        public void P15_ADismissedWorkersLastSaleCounts()
        {
            GameWorld w = World(115);
            WorkerAgent a = Hire(w, 20);
            w.Crew.Dismiss(a);
            Assert.IsTrue(a.Dismissing);
            Sell(w, a, "Coal", 5);
            Assert.AreEqual(2800L, a.EarnedXpMilli, "5 x 140 g x 4 XP/kg");
        }

        [Test]
        public void P16_OneLevelUpEventPerSale()
        {
            GameWorld w = World(116);
            WorkerAgent a = Hire(w, 1);
            int count = 0;
            int from = 0;
            int to = 0;
            WorkerAgent who = null;
            w.Progression.LevelUp += (wa, f, t) =>
            {
                count++;
                who = wa;
                from = f;
                to = t;
            };
            Sell(w, a, "Soil", 10000);
            Assert.AreEqual(1, count);
            Assert.AreSame(a, who);
            Assert.AreEqual(1, from);
            Assert.AreEqual(10, to);
        }

        [Test]
        public void P17_FirstTierSaleEvents()
        {
            GameWorld w = World(117);
            List<string> seen = new List<string>();
            w.Progression.FirstTierSale += (t, wa, q) => seen.Add(t + ":" + wa.Id + ":" + q);
            WorkerAgent w1 = Hire(w, 1);
            WorkerAgent w2 = Hire(w, 10);
            WorkerAgent w3 = Hire(w, 1);
            WorkerAgent w4 = Hire(w, 10);
            Sell(w, w1, "Soil", 20);
            Assert.AreEqual(new[] { "1:" + w1.Id + ":False" }, seen.ToArray());
            Sell(w, w2, "Stone", 5);
            Assert.AreEqual("2:" + w2.Id + ":False", seen[1], "hired at level 10: not reached while employed");
            Sell(w, w3, "Soil", 9667);
            Assert.AreEqual(10, w3.Level);
            Assert.AreEqual(2, seen.Count, "soil was already sold, and tier 1 needs no level");
            Sell(w, w3, "Stone", 5);
            Assert.AreEqual(3, seen.Count);
            Assert.AreEqual("2:" + w3.Id + ":True", seen[2], "reached level 10 while employed");
            Assert.AreEqual(2, w.Progression.LastSale.MaxQualifiedTier);
            Sell(w, w4, "Stone", 5);
            Assert.AreEqual(3, seen.Count, "another level-10 hire selling stone: nothing new");
            double soldAt = w.Progression.TierFirstSoldAt[1];
            double qualifiedAt = w.Progression.TierFirstQualifiedAt[1];
            Assert.GreaterOrEqual(soldAt, 0.0);
            Assert.GreaterOrEqual(qualifiedAt, 0.0);
            SaveData d = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave())));
            GameWorld b = TestWorlds.NewWithoutCaves(117);
            SaveSystem.Apply(b, d);
            int after = 0;
            b.Progression.FirstTierSale += (t, wa, q) => after++;
            WorkerAgent w3b = null;
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                if (b.Crew.Workers[i].Id == w3.Id)
                {
                    w3b = b.Crew.Workers[i];
                }
            }
            Assert.IsNotNull(w3b);
            Assert.AreEqual(soldAt, b.Progression.TierFirstSoldAt[1]);
            Assert.AreEqual(qualifiedAt, b.Progression.TierFirstQualifiedAt[1]);
            Sell(b, w3b, "Stone", 5);
            Sell(b, w3b, "Soil", 5);
            Assert.AreEqual(0, after, "markers came back with the save: nothing replays");
        }

        [Test]
        public void P18_ApplySaleAllocatesNothing()
        {
            GameWorld w = World(118);
            WorkerAgent a = Hire(w, 1);
            SaleReceipt r = Receipt(w, "Soil", 20);
            AddLine(w, r, "Stone", 3);
            AddLine(w, r, "Coal", 1);
            for (int i = 0; i < 100; i++)
            {
                w.Progression.ApplySale(a, r);
            }
            // Control first: in this editor GC.GetAllocatedBytesForCurrentThread reads 0 even for new arrays (run
            // wp2a_new_1), so a zero from it proves nothing. The profiler's GC.Alloc samples are used instead, and
            // only once they have seen a known allocation.
            object[] keep = new object[16];
            int control = GcAllocSamples(() =>
            {
                for (int i = 0; i < keep.Length; i++)
                {
                    keep[i] = new byte[1024];
                }
            });
            if (control <= 0)
            {
                Assert.Inconclusive("the GC.Alloc recorder did not see 16 new arrays");
            }
            int samples = GcAllocSamples(() =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    w.Progression.ApplySale(a, r);
                }
            });
            Assert.AreEqual(0, samples, "no allocation in 10,000 sales");
            Assert.Greater(a.Level, 10, "the sales did level the worker up (the level-up path ran)");
            Assert.IsNotNull(keep[0]);
        }

        /// <summary>GC.Alloc profiler samples on this thread while the action runs (as Is.Not.AllocatingGCMemory counts them).</summary>
        private static int GcAllocSamples(Action action)
        {
            UnityEngine.Profiling.Recorder rec = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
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
        public void P19_MiningAndSweepingGiveNoXp()
        {
            GameWorld w = World(119);
            WorkerAgent a = Hire(w, 20);
            byte stone = Id(w, "Stone");
            Fill(w, 5000, StoneY - 6, 5012, StoneY + 6, stone);
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 13, 1, 5006, StoneY, 1f, 0f);
            StrikeResult r = w.Mining.Strike(shape, a.Gate, a.Backpack, new StrikeResult(w.Defs.Materials.Count));
            w.OnStrikeCompleted(a, shape, r);
            Assert.GreaterOrEqual(a.LifetimeCellsMined, 100);
            Assert.AreEqual(0L, a.EarnedXpMilli);
            Assert.AreEqual(0L, a.XpMilli);
            Assert.AreEqual(20, a.Level);
        }

        // ------------------------------------------------------------------ 10.2 eligibility (E)

        [Test]
        public void E01_Level9CannotMineStoneLevel10Can()
        {
            GameWorld w = World(201);
            byte stone = Id(w, "Stone");
            WorkerAgent a = Hire(w, 9);
            Put(w, 6000, StoneY, stone);
            Backpack bag = Bag(w);
            StrikeResult r = StrikeOne(w, a.Gate, 6000, StoneY, bag);
            Assert.AreEqual(0, r.Removed);
            Assert.AreEqual(1, r.LevelBlocked);
            Assert.AreEqual(0, r.HardBlocked);
            Assert.AreEqual(stone, w.Terrain.GetMaterial(6000, StoneY), "the cell stays");
            Assert.IsTrue(bag.IsEmpty);
            w.Progression.SetHired(a, 10);
            r = StrikeOne(w, a.Gate, 6000, StoneY, bag);
            Assert.AreEqual(1, r.Removed);
            Assert.AreEqual(1L, bag.Counts[stone]);
            Assert.IsFalse(w.Terrain.IsSolid(6000, StoneY));
        }

        [Test]
        public void E02_TheStratumGatesSoftMaterial()
        {
            GameWorld w = World(202);
            byte soil = Id(w, "Soil");
            byte gravel = Id(w, "Gravel");
            WorkerAgent a = Hire(w, 9);
            Backpack bag = Bag(w);
            Put(w, 6100, StoneY, soil);
            StrikeResult r = StrikeOne(w, a.Gate, 6100, StoneY, bag);
            Assert.AreEqual(0, r.Removed, "soil inside the stone stratum: tier 2 ground");
            Assert.AreEqual(1, r.LevelBlocked);
            w.Progression.SetHired(a, 1);
            Put(w, 6110, -100, soil);
            Assert.AreEqual(1, StrikeOne(w, a.Gate, 6110, -100, bag).Removed, "soil at 1 m, level 1");
            Put(w, 6120, -400, gravel);
            Assert.AreEqual(1, StrikeOne(w, a.Gate, 6120, -400, bag).Removed, "gravel at 4 m, level 1");
            w.Progression.SetHired(a, 10);
            Assert.AreEqual(1, StrikeOne(w, a.Gate, 6100, StoneY, bag).Removed, "level 10 may mine the stone stratum");
        }

        [Test]
        public void E03_TierBoundaryPairs()
        {
            GameWorld w = World(203);
            WorkerAgent a = Hire(w, 1);
            Backpack bag = Bag(w);
            string[] keys = { "Stone", "Coal", "CopperOre", "IronOre", "Basalt", "Soil", "SilverOre", "GoldOre", "Obsidian", "DiamondOre" };
            long[] ys = { StoneY, StoneY, StoneY, StoneY, BasaltY, BasaltY, StoneY, StoneY, StoneY, StoneY };
            int[] req = { 10, 20, 20, 30, 30, 30, 40, 40, 50, 50 };
            for (int i = 0; i < keys.Length; i++)
            {
                long x = 7000 + i * 10;
                for (int d = -1; d <= 1; d++)
                {
                    int level = req[i] + d;
                    Put(w, x, ys[i], Id(w, keys[i]));
                    w.Progression.SetHired(a, level);
                    StrikeResult r = StrikeOne(w, a.Gate, x, ys[i], bag);
                    string what = keys[i] + " at " + (-ys[i] / 100) + " m, Lv" + level;
                    Assert.AreEqual(d < 0 ? 0 : 1, r.Removed, what);
                    Assert.AreEqual(d < 0 ? 1 : 0, r.LevelBlocked, what);
                }
            }
        }

        [Test]
        public void E04_FastStratumTierEqualsTheGenerator()
        {
            GameDefinitions d = TestWorlds.Defs();
            ulong[] seeds = { 12345UL, 777UL, 31337UL };
            long[] from = { 500, 33800, 98500 };
            long[] to = { 900, 36200, 102000 };
            long mismatches = 0;
            long samples = 0;
            bool[] seenTier = new bool[d.Progression.MaxTier + 1];
            for (int s = 0; s < seeds.Length; s++)
            {
                WorldGenerator gen = new WorldGenerator(seeds[s], d.WorldGen, d.Materials);
                MiningRights rights = new MiningRights(d.Progression, d.Materials, gen);
                for (int b = 0; b < from.Length; b++)
                {
                    for (long x = -5000; x < 5000; x += 7)
                    {
                        for (long depth = from[b]; depth <= to[b]; depth++)
                        {
                            byte expected = d.Progression.StratumTierAt(gen.StratumIndexAt(x, depth));
                            seenTier[expected] = true;
                            if (rights.StratumTier(x, -depth) != expected)
                            {
                                mismatches++;
                            }
                            samples++;
                        }
                    }
                }
            }
            Assert.AreEqual(0L, mismatches, "of " + samples + " cells");
            Assert.IsTrue(seenTier[1] && seenTier[2] && seenTier[4], "the samples cross every tier change of the strata");
        }

        [Test]
        public void E04b_MaxStratumTierAboveCoversEveryDepth()
        {
            GameDefinitions d = TestWorlds.Defs();
            WorldGenerator gen = new WorldGenerator(4242UL, d.WorldGen, d.Materials);
            MiningRights rights = new MiningRights(d.Progression, d.Materials, gen);
            long[] depths = { 1, 150, 199, 250, 301, 400, 599, 700, 801, 1000, 2000, 34199, 35000, 35801, 40000, 98699, 99000, 99301, 100000, 101399, 101600, 101801, 150000 };
            byte running = 0;
            long prev = 0;
            for (int i = 0; i < depths.Length; i++)
            {
                // Highest tier anywhere between the previous checkpoint and this one (columns sampled across 100 m).
                for (long depth = prev + 1; depth <= depths[i]; depth += depth < 2000 || depths[i] - depth < 2000 ? 1 : 97)
                {
                    for (long x = -5000; x < 5000; x += 211)
                    {
                        byte t = d.Progression.StratumTierAt(gen.StratumIndexAt(x, depth));
                        if (t > running)
                        {
                            running = t;
                        }
                    }
                }
                prev = depths[i];
                Assert.GreaterOrEqual(rights.MaxStratumTierAbove(depths[i]), running, "depth " + depths[i] + " cells");
            }
            Assert.AreEqual(0, rights.MaxStratumTierAbove(0));
            Assert.AreEqual(1, rights.MaxStratumTierAbove(150), "1.5 m: soil only");
            Assert.AreEqual(2, rights.MaxStratumTierAbove(2000), "20 m: stone");
            Assert.AreEqual(4, rights.MaxStratumTierAbove(40000), "400 m: basalt");
            Assert.AreEqual(4, rights.MaxStratumTier);
        }

        /// <summary>A pocket of air at 20 m with a thin wall of this material standing in it (32 cells).</summary>
        private static void ThinWallPocket(GameWorld w, long x0, long y0, byte mat)
        {
            w.Excavate(x0, y0, x0 + 40, y0 + 20);
            Fill(w, x0 + 20, y0 + 2, x0 + 21, y0 + 17, mat);
        }

        [Test]
        public void E05_SweepKeepsStoneALevelForbids()
        {
            GameWorld w = World(205);
            byte stone = Id(w, "Stone");
            long x0 = 10000;
            long y0 = StoneY - 10;
            ThinWallPocket(w, x0, y0, stone);
            WorkerAgent a = Hire(w, 9);
            Backpack bag = Bag(w);
            Assert.AreEqual(0, w.Mining.Sweep(x0 + 19, y0 + 1, x0 + 22, y0 + 18, a.Gate, bag), "level 9: the stone wall stays");
            Assert.IsTrue(bag.IsEmpty);
            Assert.IsTrue(w.Terrain.IsSolid(x0 + 20, y0 + 10));
            w.Progression.SetHired(a, 10);
            Assert.AreEqual(32, w.Mining.Sweep(x0 + 19, y0 + 1, x0 + 22, y0 + 18, a.Gate, bag), "level 10 sweeps the wall");
            Assert.AreEqual(32L, bag.Counts[stone]);
        }

        [Test]
        public void E05b_SweepKeepsSoftMaterialInADeeperStratum()
        {
            GameWorld w = World(206);
            byte soil = Id(w, "Soil");
            long x0 = 10100;
            long y0 = StoneY - 10;
            ThinWallPocket(w, x0, y0, soil);
            // And a loose 2 x 2 lump of soil.
            Fill(w, x0 + 30, y0 + 8, x0 + 31, y0 + 9, soil);
            WorkerAgent a = Hire(w, 9);
            Backpack bag = Bag(w);
            Assert.AreEqual(0, w.Mining.Sweep(x0 + 19, y0 + 1, x0 + 22, y0 + 18, a.Gate, bag), "soil in the stone stratum stays for level 9");
            Assert.IsTrue(bag.IsEmpty);
            w.Progression.SetHired(a, 10);
            Assert.AreEqual(36, w.Mining.Sweep(x0 + 19, y0 + 1, x0 + 22, y0 + 18, a.Gate, bag), "level 10: the wall and the lump");
            Assert.AreEqual(36L, bag.Counts[soil]);
        }

        [Test]
        public void E06_TierOfLevel()
        {
            ProgressionRules rules = TestWorlds.Defs().Progression;
            for (int l = 1; l <= 200; l++)
            {
                Assert.AreEqual(Math.Min(6, 1 + l / 10), rules.TierOfLevel(l), "level " + l);
            }
        }

        [Test]
        public void E07_StratumTiersMatchTheirMaterials()
        {
            GameDefinitions d = TestWorlds.Defs();
            WorldGenerator gen = new WorldGenerator(1UL, d.WorldGen, d.Materials);
            int[] expected = { 1, 1, 2, 4, 4, 4 };
            Assert.AreEqual(expected.Length, d.Progression.StratumCount);
            for (int k = 0; k < expected.Length; k++)
            {
                Assert.AreEqual(expected[k], d.Progression.StratumTierAt(k), "stratum " + k);
                Assert.AreEqual(d.Progression.TierOf(gen.StratumMaterial(k)), d.Progression.StratumTierAt(k), "stratum " + k + " is its material's tier");
            }
        }

        /// <summary>
        /// A large job (pickaxe 257) whose footprint holds the whole chunk (cx, cy), with the strip of cells it covers
        /// outside the chunk dug out first so only the chunk's cells count.
        /// </summary>
        private static StrikeResult RunChunkJob(GameWorld w, int cx, int cy, MineGate g, Backpack bag)
        {
            long ox = (long)cx << WorldConstants.ChunkShift;
            long oy = (long)cy << WorldConstants.ChunkShift;
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 257, 1, ox + 128, oy + 128, 1f, 0f);
            Assert.IsTrue(w.Mining.NeedsJob(shape));
            StrikeResult r = new StrikeResult(w.Defs.Materials.Count);
            MiningJob job = w.Mining.BeginJob(shape, g, bag, r);
            int guard = 0;
            while (!w.Mining.StepJob(job, 20000))
            {
                guard++;
                Assert.Less(guard, 1000);
            }
            return r;
        }

        private static void PrepareChunk(GameWorld w, int cx, int cy, byte mat)
        {
            long ox = (long)cx << WorldConstants.ChunkShift;
            long oy = (long)cy << WorldConstants.ChunkShift;
            Fill(w, ox, oy, ox + WorldConstants.ChunkMask, oy + WorldConstants.ChunkMask, mat);
            w.Excavate(ox + WorldConstants.ChunkSize, oy, ox + WorldConstants.ChunkSize, oy + WorldConstants.ChunkSize);
            w.Excavate(ox, oy + WorldConstants.ChunkSize, ox + WorldConstants.ChunkSize, oy + WorldConstants.ChunkSize);
        }

        [Test]
        public void E08_ALargeJobOverAStoneChunk()
        {
            GameWorld w = World(208);
            byte stone = Id(w, "Stone");
            PrepareChunk(w, 40, -8, stone);
            WorkerAgent a = Hire(w, 9);
            StrikeResult r = RunChunkJob(w, 40, -8, a.Gate, Bag(w));
            Assert.AreEqual(0, r.Removed, "level 9");
            Assert.AreEqual(WorldConstants.ChunkCellCount, r.LevelBlocked);
            w.Progression.SetHired(a, 10);
            r = RunChunkJob(w, 40, -8, a.Gate, Bag(w));
            Assert.AreEqual(WorldConstants.ChunkCellCount, r.Removed, "level 10 takes the whole chunk");
            Assert.AreEqual(0, w.Terrain.EnsureLoaded(new ChunkCoord(40, -8)).SolidCount);
        }

        [Test]
        public void E08b_ALargeJobOverAChunkAcrossAStratumBoundary()
        {
            GameWorld w = World(209);
            ProgressionRules rules = w.Defs.Progression;
            // Chunk row cy = -3 holds depths 513..768 cells, across the gravel (T1) / stone (T2) boundary (6..8 m). Find a
            // chunk whose origin cell (its deepest-left corner) is still gravel stratum while other columns are stone
            // stratum: a whole-chunk shortcut judged at the origin would take the stone-stratum cells too.
            const int cy = -3;
            long oy = (long)cy << WorldConstants.ChunkShift;
            int found = int.MinValue;
            for (int cx = 30; cx < 3000 && found == int.MinValue; cx++)
            {
                long ox = (long)cx << WorldConstants.ChunkShift;
                if (w.Generator.StratumBoundary(1, ox) <= -oy)
                { continue; }
                long minBoundary = long.MaxValue;
                for (long x = ox; x <= ox + WorldConstants.ChunkMask; x++)
                {
                    minBoundary = Math.Min(minBoundary, w.Generator.StratumBoundary(1, x));
                }
                if (minBoundary < -oy - 40)
                {
                    found = cx;
                }
            }
            Assert.AreNotEqual(int.MinValue, found, "a chunk across the boundary with its origin above it");
            byte soil = Id(w, "Soil");
            PrepareChunk(w, found, cy, soil);
            long ox0 = (long)found << WorldConstants.ChunkShift;
            int expected = 0;
            for (long y = oy; y <= oy + WorldConstants.ChunkMask; y++)
            {
                for (long x = ox0; x <= ox0 + WorldConstants.ChunkMask; x++)
                {
                    if (rules.StratumTierAt(w.Generator.StratumIndexAt(x, -y)) <= 1)
                    {
                        expected++;
                    }
                }
            }
            Assert.Greater(expected, 0);
            Assert.Less(expected, WorldConstants.ChunkCellCount);
            WorkerAgent a = Hire(w, 9);
            StrikeResult r = RunChunkJob(w, found, cy, a.Gate, Bag(w));
            Assert.AreEqual(expected, r.Removed, "only the gravel-stratum cells");
            Assert.AreEqual(WorldConstants.ChunkCellCount - expected, r.LevelBlocked);
        }

        [Test]
        public void E08c_TheWholeChunkShortcutChecksEveryMaterial()
        {
            GameWorld w = World(210);
            byte gold = Id(w, "GoldOre");
            PrepareChunk(w, 44, -8, gold);
            WorkerAgent a = Hire(w, 30);
            Assert.GreaterOrEqual(a.Tier, w.Rights.MaxStratumTier, "a tier that may use the whole-chunk shortcut");
            StrikeResult r = RunChunkJob(w, 44, -8, a.Gate, Bag(w));
            Assert.AreEqual(0, r.Removed, "gold needs level 40");
            Assert.AreEqual(WorldConstants.ChunkCellCount, r.LevelBlocked);
            w.Progression.SetHired(a, 40);
            r = RunChunkJob(w, 44, -8, a.Gate, Bag(w));
            Assert.AreEqual(WorldConstants.ChunkCellCount, r.Removed);
        }

        [Test]
        public void E09_ZoneScanAndCacheKeyPerGate()
        {
            GameWorld w = World(211);
            Fill(w, 9000, StoneY - 10, 9019, StoneY + 9, Id(w, "Stone"));
            long scans = w.Crew.ZoneScans;
            Assert.AreEqual(CrewManager.ZoneWork.OnlyLevelBlocked, w.Crew.ZoneWorkIn(9000, StoneY - 10, 9019, StoneY + 9, MineGate.Worker(1)));
            Assert.AreEqual(CrewManager.ZoneWork.Some, w.Crew.ZoneWorkIn(9000, StoneY - 10, 9019, StoneY + 9, MineGate.Worker(2)));
            Assert.AreEqual(CrewManager.ZoneWork.OnlyLevelBlocked, w.Crew.ZoneWorkIn(9000, StoneY - 10, 9019, StoneY + 9, MineGate.Worker(1)), "cached per gate");
            Assert.AreEqual(CrewManager.ZoneWork.Some, w.Crew.ZoneWorkIn(9000, StoneY - 10, 9019, StoneY + 9, MineGate.Worker(2)));
            Assert.AreEqual(2, w.Crew.ZoneScans - scans, "two gates, two scans");
            Assert.AreEqual(CrewManager.ZoneWork.Some, w.Crew.ZoneWorkIn(9000, StoneY - 10, 9019, StoneY + 9, 3), "the hardness rule is apart");
            Assert.AreEqual(CrewManager.ZoneWork.OnlyUnbreakable, w.Crew.ZoneWorkIn(9000, StoneY - 10, 9019, StoneY + 9, 2));
        }

        [Test]
        public void E09b_ZoneScanSeesTheStratum()
        {
            GameWorld w = World(212);
            ProgressionRules rules = w.Defs.Progression;
            byte soil = Id(w, "Soil");
            Fill(w, 9100, StoneY - 10, 9119, StoneY + 9, soil);
            Assert.AreEqual(CrewManager.ZoneWork.OnlyLevelBlocked, w.Crew.ZoneWorkIn(9100, StoneY - 10, 9119, StoneY + 9, MineGate.Worker(1)), "soil in the stone stratum");
            Assert.AreEqual(CrewManager.ZoneWork.Some, w.Crew.ZoneWorkIn(9100, StoneY - 10, 9119, StoneY + 9, MineGate.Worker(2)));
            // Small soil areas inside the 6..8 m boundary band: the scan agrees with a cell-by-cell reference.
            System.Random rng = new System.Random(9);
            int some = 0;
            int blocked = 0;
            for (int i = 0; i < 40; i++)
            {
                long x0 = 12000 + i * 300 + rng.Next(200);
                long y0 = -(590 + rng.Next(214));
                Fill(w, x0, y0, x0 + 7, y0 + 7, soil);
                bool any = false;
                for (long y = y0; y <= y0 + 7; y++)
                {
                    for (long x = x0; x <= x0 + 7; x++)
                    {
                        any |= rules.StratumTierAt(w.Generator.StratumIndexAt(x, -y)) <= 1;
                    }
                }
                CrewManager.ZoneWork z = w.Crew.ZoneWorkIn(x0, y0, x0 + 7, y0 + 7, MineGate.Worker(1));
                Assert.AreEqual(any ? CrewManager.ZoneWork.Some : CrewManager.ZoneWork.OnlyLevelBlocked, z, "area at " + x0 + ", " + y0);
                if (any)
                {
                    some++;
                }
                else
                {
                    blocked++;
                }
            }
            Assert.Greater(some, 0, "some areas reach the gravel stratum");
            Assert.Greater(blocked, 0, "some lie wholly in the stone stratum");
        }

        [Test]
        public void E10_ThePlayerKeepsTheHardnessRule()
        {
            GameWorld w = World(213);
            PlayerAgent p = w.Player;
            Assert.AreEqual(3, p.Power);
            Backpack bag = Bag(w);
            Put(w, 8000, StoneY, Id(w, "Coal"));
            Assert.AreEqual(1, StrikeOne(w, p.Gate, 8000, StoneY, bag).Removed, "coal, hardness 3");
            Put(w, 8010, StoneY, Id(w, "Stone"));
            Assert.AreEqual(1, StrikeOne(w, p.Gate, 8010, StoneY, bag).Removed, "stone, hardness 3");
            Put(w, 8020, StoneY, Id(w, "CopperOre"));
            StrikeResult r = StrikeOne(w, p.Gate, 8020, StoneY, bag);
            Assert.AreEqual(0, r.Removed, "copper, hardness 4");
            Assert.AreEqual(1, r.HardBlocked);
            Assert.AreEqual(0, r.LevelBlocked);
            Put(w, 8030, BasaltY, Id(w, "Soil"));
            Assert.AreEqual(1, StrikeOne(w, p.Gate, 8030, BasaltY, bag).Removed, "soil at 400 m: no stratum rule for the player");
            for (int m = 1; m < w.Defs.Materials.Count; m++)
            {
                MaterialDef def = w.Defs.Materials.Get((byte)m);
                if (def == null)
                { continue; }
                for (int power = 1; power <= 15; power++)
                {
                    MineVerdict expected = def.Hardness <= power ? MineVerdict.Allowed : MineVerdict.HardBlocked;
                    Assert.AreEqual(expected, w.Rights.Check(MineGate.Player(power), (byte)m, 8040, StoneY), def.Key + " power " + power);
                    Assert.AreEqual(expected, w.Rights.Check(MineGate.Player(power), (byte)m, 8040, BasaltY), def.Key + " power " + power + " at 400 m");
                }
            }
            // A blow into air is a miss, not "too hard" (M3).
            w.Excavate(8100, StoneY - 5, 8110, StoneY + 5);
            StrikeResult air = w.Mining.Strike(MiningShape.Make(MiningShapeType.Square, 5, 1, 8105, StoneY, 1f, 0f), p.Gate, bag, new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(0, air.HardBlocked);
            Assert.AreEqual(0, air.LevelBlocked);
            WorkerAgent a = Hire(w, 1);
            air = w.Mining.Strike(MiningShape.Make(MiningShapeType.Square, 5, 1, 8105, StoneY, 1f, 0f), a.Gate, bag, new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(0, air.HardBlocked);
            Assert.AreEqual(0, air.LevelBlocked);
        }

        [Test]
        public void E11_NobodyMinesABridge()
        {
            GameWorld w = World(214);
            byte bridge = Id(w, "Bridge");
            Put(w, 8500, StoneY, bridge);
            WorkerAgent a = Hire(w, 200);
            Backpack bag = Bag(w);
            Assert.AreEqual(MineVerdict.Never, w.Rights.Check(a.Gate, bridge, 8500, StoneY));
            StrikeResult r = StrikeOne(w, a.Gate, 8500, StoneY, bag);
            Assert.AreEqual(0, r.Removed);
            Assert.AreEqual(0, r.LevelBlocked, "not a level matter");
            r = StrikeOne(w, MineGate.Player(20), 8500, StoneY, bag);
            Assert.AreEqual(0, r.Removed);
            Assert.AreEqual(bridge, w.Terrain.GetMaterial(8500, StoneY));
        }

        [Test]
        public void E12_LevelBlocksAreCountedApartFromHardness()
        {
            GameWorld w = World(215);
            WorkerAgent a = Hire(w, 9);
            Put(w, 8600, StoneY, Id(w, "Stone"));
            long hard = w.CrewHardBlockedTotal;
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 1, 1, 8600, StoneY, 1f, 0f);
            StrikeResult r = w.Mining.Strike(shape, a.Gate, a.Backpack, new StrikeResult(w.Defs.Materials.Count));
            w.OnStrikeCompleted(a, shape, r);
            Assert.AreEqual(1L, w.CrewLevelBlockedTotal);
            Assert.AreEqual(1L, w.CrewLevelBlockedStrikes);
            Assert.AreEqual(hard, w.CrewHardBlockedTotal, "a level block is not 'too hard'");
        }

        [Test]
        public void E13_GroundChangedAfterTheChoiceIsLeftAfterOneBlow()
        {
            GameWorld w = World(216);
            // A gallery in the gravel stratum (3.6..6 m): tier 1 ground a level-9 worker may mine.
            DebugWorldTools.Carve(w, 140.0, -6.0, 148.0, -3.6);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 144.0, -6.0, 9);
            Assert.Less(a.Motor.Y, -3.0, "the worker stands in the gallery");
            bool swinging = TestWorlds.RunUntil(w, () => a.State == WorkerState.Mining && a.IsSwinging && !a.ImpactDone && a.Job == null, 30f, 1f / 30f);
            Assert.IsTrue(swinging, "the worker chose a cell and swings at it");
            long tx = a.SwingTargetX;
            long ty = a.SwingTargetY;
            Assert.AreEqual(a.JobCellX, tx);
            Assert.AreEqual(a.JobCellY, ty);
            byte stone = Id(w, "Stone");
            Put(w, tx, ty, stone);
            long strikes = a.LifetimeStrikes;
            long mass = a.Backpack.MassGrams;
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.LifetimeStrikes > strikes, 5f, 1f / 30f), "the blow lands");
            Assert.AreEqual(stone, w.Terrain.GetMaterial(tx, ty), "the stone stays");
            Assert.AreEqual(mass, a.Backpack.MassGrams, "nothing went into the backpack");
            Assert.AreEqual(1, a.LastStrike.LevelBlocked);
            Assert.AreEqual(0, a.LastStrike.Removed);
            bool avoided = TestWorlds.RunUntil(w, () => a.AvoidCellX == tx && a.AvoidCellY == ty && a.AvoidUntil > w.Clock.SimTime, 3f, 1f / 30f);
            Assert.IsTrue(avoided, "the cell is left alone");
            Assert.AreEqual(strikes + 1, a.LifetimeStrikes, "after a single blow");
        }

        [Test]
        public void E13b_ALevel9WorkerNeverSwingsAtStone()
        {
            GameWorld w = World(217);
            // A gallery at 20 m: every wall cell is in the stone stratum (tier 2) or harder.
            DebugWorldTools.Carve(w, 100.0, -20.0, 112.0, -17.6);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 106.0, -20.0, 9);
            Assert.Less(a.Motor.Y, -15.0, "the worker stands in the gallery");
            int rejects = 0;
            for (int i = 0; i < 900; i++)
            {
                w.Tick(1f / 30f);
                rejects = Math.Max(rejects, a.LevelRejects);
            }
            Assert.AreEqual(0L, a.LifetimeStrikes, "the choice already rules the stone out");
            Assert.AreEqual(0L, w.CrewLevelBlockedTotal);
            Assert.Greater(rejects, 0, "the worker did look at the walls and its level ruled them out");
            Assert.Greater(a.NoWorkStreak, 0, "no job was found");
            Assert.Less(a.Motor.Y, -15.0, "and stayed where it was");
        }

        [Test]
        public void E14_ALargeJobKeepsTheGateItStartedWith()
        {
            GameWorld w = World(218);
            WorkerAgent a = Hire(w, 9);
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 257, 1, 30000 + 128, -2048 + 128, 1f, 0f);
            StrikeResult r = new StrikeResult(w.Defs.Materials.Count);
            MiningJob job = w.Mining.BeginJob(shape, a.Gate, Bag(w), r);
            Assert.IsFalse(w.Mining.StepJob(job, 5000));
            w.Progression.SetHired(a, 10);
            Assert.AreEqual(2, a.Gate.Tier);
            Assert.AreEqual(1, job.Gate.Tier, "the job copied the gate at the impact");
            int guard = 0;
            while (!w.Mining.StepJob(job, 20000))
            {
                guard++;
                Assert.Less(guard, 1000);
            }
            Assert.AreEqual(0, r.Removed);
            Assert.Greater(r.LevelBlocked, 60000);
        }

        [Test]
        public void E15_InfrastructureDigsAreExemptAndGiveNoXp()
        {
            GameWorld w = World(219);
            WorkerAgent a = Hire(w, 1);
            Fill(w, 9500, StoneY, 9509, StoneY + 9, Id(w, "Stone"));
            Assert.AreEqual(100L, w.Excavate(9500, StoneY, 9509, StoneY + 9));
            Assert.AreEqual(0L, a.EarnedXpMilli);
            Assert.AreEqual(1, a.Level);
        }

        [Test]
        public void E16_AManualAreaGoesOnlyToWorkersWhoseLevelMayDigIt()
        {
            GameWorld w = World(220);
            Fill(w, 17000, StoneY - 20, 17030, StoneY, Id(w, "Stone"));
            WorkerAgent low = Hire(w, 5);
            WorkerAgent high = Hire(w, 15);
            long scans = w.Crew.ZoneScans;
            CrewManager.ZoneWork refusal;
            int excluded;
            int n = w.Crew.AssignManualZone(new List<WorkerAgent> { low, high }, 17000, StoneY - 20, 17030, StoneY, out refusal, out excluded);
            Assert.AreEqual(1, n);
            Assert.AreEqual(1, excluded);
            Assert.AreEqual(CrewManager.ZoneWork.Some, refusal);
            Assert.IsTrue(high.HasZone);
            Assert.IsTrue(high.ManualOrder);
            Assert.IsFalse(low.HasZone, "level 5 is not sent into stone");
            WorkerAgent low2 = Hire(w, 5);
            n = w.Crew.AssignManualZone(new List<WorkerAgent> { low2 }, 17000, StoneY - 20, 17030, StoneY, out refusal, out excluded);
            Assert.AreEqual(0, n);
            Assert.AreEqual(CrewManager.ZoneWork.OnlyLevelBlocked, refusal, "refused for the level");
            Assert.AreEqual(1, excluded);
            Assert.IsFalse(low2.HasZone);
            Assert.AreEqual(2, w.Crew.ZoneScans - scans, "one scan per tier, then the cache");
        }

        [Test]
        public void E16c_AnAreaLeftWithOnlyStoneIsReleasedForTheLevel()
        {
            GameWorld w = World(221);
            DebugWorldTools.Carve(w, 160.0, -20.0, 172.0, -17.6);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 166.0, -20.0, 5);
            Assert.Less(a.Motor.Y, -15.0, "the worker stands in the gallery");
            List<string> toasts = new List<string>();
            w.Toast += (key, arg) => toasts.Add(key);
            string released = null;
            w.Crew.ZoneReleased += (wa, reason) =>
            {
                if (wa == a)
                {
                    released = reason;
                }
            };
            // The rock under the gallery floor: stone stratum, nothing a level-5 worker may mine.
            w.Crew.SetZone(a, 16100, -2150, 16400, -2010, true);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => released != null, 60f, 1f / 30f), "the area was released");
            Assert.AreEqual("level", released);
            Assert.IsTrue(toasts.Contains("toast.zone_level"), "the player is told it is the level");
            Assert.IsFalse(toasts.Contains("toast.zone_blocked"), "not 'too hard'");
            Assert.IsFalse(toasts.Contains("toast.zone_unreachable"), "not 'no way in'");
            Assert.IsFalse(a.HasZone);
            Assert.AreEqual(0L, a.LifetimeStrikes);
        }

        [Test]
        public void E17_AHigherTierFindsWorkWhereALowerOneDoes()
        {
            GameWorld w = World(222);
            System.Random rng = new System.Random(17);
            long[] bandTop = { 1, 33000, 98000 };
            long[] bandBottom = { 1200, 37000, 103000 };
            int some = 0;
            int notSome = 0;
            for (int i = 0; i < 200; i++)
            {
                int b = rng.Next(bandTop.Length);
                long depth = bandTop[b] + rng.Next((int)(bandBottom[b] - bandTop[b]));
                long x0 = -30000 + rng.Next(60000);
                long y0 = -depth;
                long x1 = x0 + rng.Next(40);
                long y1 = y0 + rng.Next(40);
                bool prevSome = false;
                for (int t = 1; t <= 6; t++)
                {
                    bool s = w.Crew.ZoneWorkIn(x0, y0, x1, y1, MineGate.Worker(t)) == CrewManager.ZoneWork.Some;
                    if (prevSome)
                    {
                        Assert.IsTrue(s, "area " + i + ": tier " + (t - 1) + " has work, tier " + t + " must too");
                    }
                    if (s)
                    {
                        some++;
                    }
                    else
                    {
                        notSome++;
                    }
                    prevSome = s;
                }
            }
            Assert.Greater(some, 0);
            Assert.Greater(notSome, 0);
        }

        // ------------------------------------------------------------------ crew counts and data validation

        [Test]
        public void CountEligibleFollowsHiresDismissalsRemovalsAndLevelUps()
        {
            GameWorld w = World(230);
            WorkerAgent a1 = Hire(w, 1);
            WorkerAgent a10 = Hire(w, 10);
            WorkerAgent a25 = Hire(w, 25);
            WorkerAgent a50 = Hire(w, 50);
            for (int t = 1; t <= 6; t++)
            {
                Assert.AreEqual(Eligible(w, t), w.Progression.CountEligible(t), "hired, tier " + t);
            }
            Assert.AreEqual(4, w.Progression.CountEligible(1));
            Assert.AreEqual(2, w.Progression.CountEligible(3));
            w.Crew.Dismiss(a25);
            Assert.AreEqual(1, w.Progression.CountEligible(3), "a worker walking out does not count");
            w.Crew.Remove(a50);
            Assert.AreEqual(0, w.Progression.CountEligible(6));
            w.Progression.ApplySale(a1, Receipt(w, "Soil", 9667));
            Assert.AreEqual(10, a1.Level);
            Assert.AreEqual(2, w.Progression.CountEligible(2), "the level-up counts at once");
            for (int t = 1; t <= 6; t++)
            {
                Assert.AreEqual(Eligible(w, t), w.Progression.CountEligible(t), "tier " + t);
            }
            Assert.IsNotNull(a10);
        }

        [Test]
        public void InvalidProgressionDataIsRefused()
        {
            GameDefinitions d = TestWorlds.Defs();
            string json = TestWorlds.Read("Data/Progression.json");
            ProgressionData ok = JsonUtility.FromJson<ProgressionData>(json);
            Assert.IsNotNull(ProgressionRules.Build(ok, d.Materials, d.WorldGen));
            ProgressionData noStone = JsonUtility.FromJson<ProgressionData>(json.Replace("{ \"key\": \"Stone\", \"tier\": 2 },", ""));
            Assert.Throws<InvalidOperationException>(() => ProgressionRules.Build(noStone, d.Materials, d.WorldGen), "a sellable material without a tier");
            ProgressionData fewStrata = JsonUtility.FromJson<ProgressionData>(json);
            Array.Resize(ref fewStrata.strata, fewStrata.strata.Length - 1);
            Assert.Throws<InvalidOperationException>(() => ProgressionRules.Build(fewStrata, d.Materials, d.WorldGen), "strata must match WorldGen");
            ProgressionData rounding = JsonUtility.FromJson<ProgressionData>(json.Replace("\"halfUp\"", "\"even\""));
            Assert.Throws<InvalidOperationException>(() => ProgressionRules.Build(rounding, d.Materials, d.WorldGen));
            ProgressionData tooHigh = JsonUtility.FromJson<ProgressionData>(json.Replace("\"maxLevel\": 200", "\"maxLevel\": 400"));
            Assert.Throws<InvalidOperationException>(() => ProgressionRules.Build(tooHigh, d.Materials, d.WorldGen), "XP past 2^53 milli-XP");
            Assert.Throws<InvalidOperationException>(() => ProgressionRules.Build(null, d.Materials, d.WorldGen));
        }
    }
}
