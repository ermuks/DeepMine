using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// WP3 recruit stages, resume levels, the hire price and the resume queue (Logs/Overhaul_v5/design/wp3_recruit.md 15).
    /// Expected values are written by hand from the design tables (4.2, 4.5, 5.3) and an offline .NET run of the code before
    /// WP3, never computed by the code under test. IDs (R01, R15b, ...) are the rows of those tables.
    /// </summary>
    [SpecData]
    public class RecruitTierTests
    {
        private const ulong SeedA = 12345;
        private const ulong SeedB = 20261127;
        private static GameDefinitions defs;

        // ------------------------------------------------------------------ helpers

        /// <summary>Definitions of our own: these tests never change them, and nobody else's changes reach them.</summary>
        private static GameDefinitions Defs()
        {
            if (defs == null)
            {
                defs = TestWorlds.Load();
            }
            return defs;
        }

        private static RecruitmentService Service(ulong seed)
        {
            return new RecruitmentService(Defs(), seed);
        }

        private static GameWorld World(ulong seed)
        {
            GameWorld w = TestWorlds.New(seed);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.ApplyAllStats();
            return w;
        }

        private static string SaveJson(GameWorld w)
        {
            return JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave()));
        }

        private static GameWorld LoadJson(string json)
        {
            SaveData d = JsonUtility.FromJson<SaveData>(json);
            GameWorld b = TestWorlds.New((ulong)d.seed);
            SaveSystem.Apply(b, d);
            return b;
        }

        /// <summary>Hires a resume through the real path, paying exactly its price.</summary>
        private static WorkerAgent HireResume(GameWorld w, Resume r)
        {
            w.Recruitment.Pending.Add(r);
            w.Wallet.Earn(w.HireCostOf(r));
            WorkerAgent a = w.Hire(r);
            Assert.IsNotNull(a, "hired (" + w.LastHireRefusal + ")");
            return a;
        }

        private static WorkerAgent HireLevelOne(GameWorld w)
        {
            WorkerAgent a = HireResume(w, w.Recruitment.Generate(900 + w.Crew.Count, 0, w.Clock.SimTime));
            Assert.AreEqual(1, a.Level);
            Assert.AreEqual(1, a.StartLevel);
            return a;
        }

        /// <summary>The real sale path: the cells go into the backpack and the agent sells at a camp.</summary>
        private static SaleReceipt Sell(GameWorld w, Agent a, string key, long count)
        {
            byte id = w.Defs.Materials.IdOf(key);
            a.Backpack.Add(id, count, w.Defs.Materials.Get(id).MassGrams);
            return w.SellBackpack(a, null);
        }

        private static Resume LevelResume(int level)
        {
            Resume r = new Resume();
            r.level = level;
            r.stage = level <= 1 ? 1 : 1 + (level / 10);
            r.mineRate = 1f;
            r.moveKmh = 4f;
            r.maxStamina = 100f;
            return r;
        }

        private static long Balance(GameWorld w)
        {
            return (long)w.Wallet.BalanceCents;
        }

        /// <summary>An unlocked service whose full queue holds these stages (serial = index + 1, receivedAt = serial x 10).</summary>
        private static RecruitmentService Queue(int[] stages)
        {
            RecruitmentService s = Service(SeedA);
            s.Unlock(0.0);
            for (int i = 0; i < stages.Length; i++)
            {
                s.Pending.Add(s.Generate(i + 1, 0, (i + 1) * 10.0, stages[i]));
            }
            s.Serial = stages.Length;
            s.NextResumeAt = 1000.0;
            return s;
        }

        private static int[] Stages(int count, int stage)
        {
            int[] a = new int[count];
            for (int i = 0; i < count; i++)
            {
                a[i] = stage;
            }
            return a;
        }

        private static Resume BySerial(RecruitmentService s, int serial)
        {
            for (int i = 0; i < s.Pending.Count; i++)
            {
                if (s.Pending[i].serial == serial)
                { return s.Pending[i]; }
            }
            return null;
        }

        private static string Serials(RecruitmentService s)
        {
            string t = "";
            for (int i = 0; i < s.Pending.Count; i++)
            {
                t += s.Pending[i].serial + " ";
            }
            return t;
        }

        // ------------------------------------------------------------------ generation

        [Test]
        public void R01_ThreeArgumentGenerateIsAStageOneLevelOneResume()
        {
            RecruitmentService s = Service(SeedA);
            for (int talent = 0; talent <= 3; talent += 3)
            {
                for (int serial = 1; serial <= 50; serial++)
                {
                    Resume a = s.Generate(serial, talent, 0.0);
                    Resume b = s.Generate(serial, talent, 0.0, 1);
                    Assert.AreEqual(JsonUtility.ToJson(b), JsonUtility.ToJson(a), "serial " + serial);
                    Assert.AreEqual(1, a.level);
                    Assert.AreEqual(1, a.stage);
                    Assert.IsFalse(a.seen);
                }
            }
        }

        private static ulong fnv;

        private static void Fnv(int v)
        {
            for (int i = 0; i < 4; i++)
            {
                fnv ^= (byte)(v >> (8 * i));
                fnv *= 1099511628211UL;
            }
        }

        private static int Bits(float f)
        {
            return BitConverter.ToInt32(BitConverter.GetBytes(f), 0);
        }

        private static void AssertFingerprint(ulong seed, int talent, int stage, ulong expected)
        {
            RecruitmentService s = Service(seed);
            fnv = 14695981039346656037UL;
            for (int serial = 1; serial <= 20; serial++)
            {
                Resume r = s.Generate(serial, talent, 0.0, stage);
                Fnv(r.serial);
                Fnv(r.surname);
                Fnv(r.givenName);
                Fnv(r.age);
                Fnv(r.variant);
                Fnv(Bits(r.hue));
                Fnv(r.school);
                Fnv(r.major);
                Fnv(r.hobby);
                Fnv(r.skill);
                Fnv(r.family);
                Fnv(r.previousJob);
                Fnv(r.motivation);
                Fnv(Bits(r.mineRate));
                Fnv(Bits(r.moveKmh));
                Fnv(Bits(r.maxStamina));
            }
            Assert.AreEqual(expected.ToString("X16"), fnv.ToString("X16"), "seed " + seed + " talent " + talent + " stage " + stage);
        }

        [Test]
        public void R01b_StatsAndFlavourAreTheBuildBeforeLevels()
        {
            // FNV-1a over every pre-WP3 field of serials 1..20, from Backups/Before_Overhaul_v5 Recruitment.cs compiled
            // with the real DMath.cs in a .NET console (scratchpad wp3impl/golden). The stage must change none of it.
            for (int stage = 1; stage <= 6; stage += 5)
            {
                AssertFingerprint(SeedA, 0, stage, 0x14C4156594141C17UL);
                AssertFingerprint(SeedA, 3, stage, 0x3727EB3FFE28F0C3UL);
                AssertFingerprint(SeedB, 0, stage, 0x539CBB98856FD929UL);
                AssertFingerprint(SeedB, 3, stage, 0xA573070C3C248024UL);
            }
            Resume r = Service(SeedA).Generate(1, 0, 0.0);
            Assert.AreEqual(22, r.surname);
            Assert.AreEqual(38, r.givenName);
            Assert.AreEqual(19, r.age);
            Assert.AreEqual(1, r.variant);
            Assert.AreEqual(0.53f, r.mineRate);
            Assert.AreEqual(4.2f, r.moveKmh);
            Assert.AreEqual(182f, r.maxStamina);
            Resume t = Service(SeedB).Generate(7, 3, 0.0);
            Assert.AreEqual(29, t.surname);
            Assert.AreEqual(4, t.givenName);
            Assert.AreEqual(48, t.age);
            Assert.AreEqual(1.8f, t.mineRate);
            Assert.AreEqual(5.3f, t.moveKmh);
            Assert.AreEqual(156f, t.maxStamina);
        }

        private static void AssertSpread(ulong seed, int[] expected)
        {
            RecruitmentService s = Service(seed);
            for (int stage = 2; stage <= 6; stage++)
            {
                int min = 10 * (stage - 1);
                int[] counts = new int[10];
                int outside = 0;
                for (int serial = 1; serial <= 10000; serial++)
                {
                    int level = s.Generate(serial, 0, 0.0, stage).level;
                    if (level < min || level > min + 9)
                    {
                        outside++;
                        continue;
                    }
                    counts[level - min]++;
                }
                Assert.AreEqual(0, outside, "seed " + seed + " stage " + stage + ": levels outside " + min + ".." + (min + 9));
                for (int i = 0; i < 10; i++)
                {
                    Assert.AreEqual(expected[i], counts[i], "seed " + seed + " stage " + stage + " offset " + i);
                    Assert.That(counts[i], Is.InRange(900, 1100));
                }
            }
        }

        [Test]
        public void R02_LevelsStayInTheStageRangeWithTheHandCountedSpread()
        {
            AssertSpread(SeedA, new[] { 1074, 953, 1024, 951, 1024, 958, 999, 982, 1013, 1022 });
            AssertSpread(SeedB, new[] { 1046, 1023, 988, 994, 970, 997, 979, 1008, 1032, 963 });
        }

        private static void AssertLevels(ulong seed, int stage, int[] expected)
        {
            RecruitmentService s = Service(seed);
            for (int i = 0; i < expected.Length; i++)
            {
                Resume r = s.Generate(i + 1, 0, 0.0, stage);
                Assert.AreEqual(expected[i], r.level, "seed " + seed + " stage " + stage + " serial " + (i + 1));
                Assert.AreEqual(stage, r.stage);
            }
        }

        [Test]
        public void R03_LevelsAreTheHandTable()
        {
            AssertLevels(SeedA, 2, new[] { 11, 11, 18, 18, 10, 12, 18, 10, 16, 19, 14, 14, 13, 16, 16, 17 });
            AssertLevels(SeedB, 2, new[] { 12, 18, 10, 16, 13, 11, 18, 13, 10, 17, 16, 17, 12, 10, 10, 14, 19, 19, 19, 19 });
            AssertLevels(1, 2, new[] { 18, 12, 12, 16, 16, 10, 16, 12, 11, 13 });
            AssertLevels(2, 2, new[] { 10, 16, 11, 18, 11, 19, 16, 18, 16, 18 });
            AssertLevels(9173, 2, new[] { 14, 13, 12, 16, 19, 10, 17, 12, 10, 12 });
            AssertLevels(SeedA, 3, new[] { 21, 21, 28, 28, 20, 22, 28, 20, 26, 29 });
            AssertLevels(SeedA, 6, new[] { 51, 51, 58, 58, 50, 52, 58, 50, 56, 59 });
            AssertLevels(SeedA, 1, new[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 });
        }

        [Test]
        public void R04_TheStageChangesOnlyLevelAndStage()
        {
            RecruitmentService s = Service(SeedB);
            for (int serial = 1; serial <= 200; serial++)
            {
                Resume a = s.Generate(serial, 2, 5.0, 1);
                string first = JsonUtility.ToJson(a);
                for (int stage = 2; stage <= 6; stage++)
                {
                    Resume b = s.Generate(serial, 2, 5.0, stage);
                    Assert.AreEqual(stage, b.stage);
                    b.level = a.level;
                    b.stage = a.stage;
                    Assert.AreEqual(first, JsonUtility.ToJson(b), "serial " + serial + " stage " + stage);
                }
            }
        }

        [Test]
        public void R05_ALevelIsFixedThroughSaveLoadRefusedHiresAndPreviews()
        {
            GameWorld w = World(SeedA);
            Resume r = w.Recruitment.Generate(10, 0, 0.0, 2);
            Assert.AreEqual(19, r.level);
            w.Recruitment.Pending.Add(r);
            string before = JsonUtility.ToJson(r);
            GameWorld b = LoadJson(SaveJson(w));
            Assert.AreEqual(1, b.Recruitment.Pending.Count);
            Resume loaded = b.Recruitment.Pending[0];
            Assert.AreEqual(before, JsonUtility.ToJson(loaded), "the load keeps every field");
            b.Wallet.Set(0, 0, 0);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsNull(b.Hire(loaded));
                Assert.AreEqual(HireRefusal.CannotAfford, b.LastHireRefusal);
            }
            Assert.AreEqual(before, JsonUtility.ToJson(loaded), "a refused hire changes nothing");
            Assert.IsTrue(b.Recruitment.Pending.Contains(loaded), "a refused hire keeps the resume");
            long cost = b.HireCostOf(loaded);
            for (int i = 0; i < 100; i++)
            {
                Assert.AreEqual(cost, b.HireCostOf(loaded));
                HirePreview p = b.PreviewHire(loaded);
                Assert.AreEqual(19, p.Level);
                Assert.AreEqual(2, p.Tier);
            }
            Assert.AreEqual(before, JsonUtility.ToJson(loaded), "previews change nothing");
        }

        // ------------------------------------------------------------------ stages

        [Test]
        public void R06_NewResumesComeFromTheUnlockedStageAndOldOnesStay()
        {
            RecruitmentService s = Service(SeedA);
            List<int> raised = new List<int>();
            s.StageUnlocked += (from, to) =>
            {
                raised.Add(from);
                raised.Add(to);
            };
            s.Unlock(0.0);
            s.Tick(0.0, 1f, 0);
            Assert.AreEqual(1, s.Pending.Count);
            Resume first = s.Pending[0];
            Assert.AreEqual(1, first.serial);
            Assert.AreEqual(1, first.level);
            Assert.AreEqual(1, first.stage);
            Assert.AreEqual(300.0, s.NextResumeAt, 1e-9);
            Assert.IsTrue(s.RaiseStage(2, 10.0));
            CollectionAssert.AreEqual(new[] { 1, 2 }, raised);
            Assert.AreEqual(2, s.UnlockedStage);
            // R06b (critique M2): the new range shows at once, then the schedule restarts from the unlock.
            Assert.AreEqual(10.0, s.NextResumeAt, 1e-9);
            s.Tick(10.0, 1f, 0);
            Assert.AreEqual(2, s.Pending.Count);
            Resume second = s.Pending[1];
            Assert.AreEqual(2, second.serial);
            Assert.AreEqual(11, second.level);
            Assert.AreEqual(2, second.stage);
            Assert.AreEqual(310.0, s.NextResumeAt, 1e-9);
            Assert.AreEqual(1, first.level, "the waiting resume keeps its level");
            Assert.AreEqual(1, first.stage);
            Assert.IsFalse(s.RaiseStage(2, 20.0), "the same stage again");
            Assert.IsFalse(s.RaiseStage(1, 20.0), "never lowered");
            Assert.AreEqual(310.0, s.NextResumeAt, 1e-9, "no raise, no early arrival");
            Assert.AreEqual(2, raised.Count);
            Assert.IsTrue(s.RaiseStage(99, 30.0), "clamped to the last stage");
            Assert.AreEqual(6, s.UnlockedStage);
            Assert.AreEqual(6, s.StageCount);
        }

        [Test]
        public void R07_R10_AWorkerWhoReachedTheTierWhileEmployedOpensTheStageOnce()
        {
            GameWorld w = World(701);
            WorkerAgent a = HireLevelOne(w);
            w.Progression.Restore(a, 10, 0, 1, 0, 0);
            List<int> raised = new List<int>();
            w.Recruitment.StageUnlocked += (from, to) =>
            {
                raised.Add(from);
                raised.Add(to);
            };
            Assert.AreEqual(-1.0, w.StageUnlockedAt(2));
            w.Clock.SimTime = 123.0;
            Sell(w, a, "Stone", 10);
            Assert.AreEqual(2, w.Progression.LastSale.MaxQualifiedTier);
            Assert.AreEqual(2, w.Recruitment.UnlockedStage);
            CollectionAssert.AreEqual(new[] { 1, 2 }, raised);
            Assert.AreEqual(123.0, w.Progression.TierFirstQualifiedAt[1]);
            Assert.AreEqual(123.0, w.StageUnlockedAt(2));
            Assert.AreEqual(-1.0, w.StageUnlockedAt(3));
            // R10: the same qualified sale again changes nothing.
            for (int i = 0; i < 3; i++)
            {
                w.Clock.SimTime = 200.0 + i;
                Sell(w, a, "Stone", 10);
                Assert.AreEqual(2, w.Progression.LastSale.MaxQualifiedTier);
            }
            Assert.AreEqual(2, w.Recruitment.UnlockedStage);
            Assert.AreEqual(2, raised.Count);
            Assert.AreEqual(123.0, w.StageUnlockedAt(2));
        }

        private static void AssertNoStage(GameWorld w, List<int> raised)
        {
            Assert.AreEqual(1, w.Recruitment.UnlockedStage);
            Assert.AreEqual(0, raised.Count);
            for (int t = 0; t < w.Progression.TierFirstQualifiedAt.Length; t++)
            {
                Assert.AreEqual(Progression.NotYet, w.Progression.TierFirstQualifiedAt[t], "tier " + (t + 1));
            }
        }

        private static List<int> Watch(GameWorld w)
        {
            List<int> raised = new List<int>();
            w.Recruitment.StageUnlocked += (from, to) => raised.Add(to);
            return raised;
        }

        [Test]
        public void R08a_ThePlayersSaleOpensNothing()
        {
            GameWorld w = World(801);
            List<int> raised = Watch(w);
            Sell(w, w.Player, "Stone", 10);
            Sell(w, w.Player, "Coal", 10);
            Sell(w, w.Player, "Obsidian", 10);
            AssertNoStage(w, raised);
        }

        [Test]
        public void R08b_AHireAlreadyQualifiedAtHireOpensNothing()
        {
            GameWorld w = World(SeedA);
            List<int> raised = Watch(w);
            Resume r = w.Recruitment.Generate(5, 0, 0.0, 2);
            Assert.AreEqual(10, r.level);
            WorkerAgent a = HireResume(w, r);
            Assert.AreEqual(10, a.Level);
            Assert.AreEqual(10, a.StartLevel);
            Sell(w, a, "Stone", 10);
            AssertNoStage(w, raised);
        }

        [Test]
        public void R08c_ALevel9WorkerWithStoneInItsBackpackOpensNothing()
        {
            GameWorld w = World(803);
            List<int> raised = Watch(w);
            WorkerAgent a = HireLevelOne(w);
            w.Progression.Restore(a, 9, 0, 1, 0, 0);
            Sell(w, a, "Stone", 10);
            AssertNoStage(w, raised);
        }

        [Test]
        public void R08d_AMigratedWorkerOpensNothing()
        {
            GameWorld w = World(804);
            List<int> raised = Watch(w);
            WorkerAgent a = HireLevelOne(w);
            w.Progression.SetHired(a, 50);
            Sell(w, a, "Obsidian", 10);
            Sell(w, a, "Stone", 10);
            AssertNoStage(w, raised);
        }

        [Test]
        public void R08e_WaitingHighLevelResumesOpenNothing()
        {
            GameWorld w = World(SeedA);
            List<int> raised = Watch(w);
            w.Recruitment.Pending.Clear();
            for (int i = 0; i < 12; i++)
            {
                w.Recruitment.Pending.Add(w.Recruitment.Generate(10, 0, 0.0, 2));
            }
            for (int i = 0; i < 3600; i++)
            {
                w.Recruitment.Tick(i, 1f, 0);
            }
            TestWorlds.Run(w, 5f);
            AssertNoStage(w, raised);
        }

        [Test]
        public void R08f_SoilOpensNothing()
        {
            GameWorld w = World(806);
            List<int> raised = Watch(w);
            WorkerAgent a = HireLevelOne(w);
            Sell(w, a, "Soil", 10);
            AssertNoStage(w, raised);
        }

        [Test]
        public void R09_ASkipOpensTheHigherStageOnceAndALowerSaleNothing()
        {
            GameWorld w = World(901);
            WorkerAgent a = HireLevelOne(w);
            w.Progression.Restore(a, 20, 0, 1, 0, 0);
            List<int> raised = new List<int>();
            w.Recruitment.StageUnlocked += (from, to) =>
            {
                raised.Add(from);
                raised.Add(to);
            };
            w.Clock.SimTime = 50.0;
            Sell(w, a, "Coal", 10);
            Assert.AreEqual(3, w.Recruitment.UnlockedStage);
            CollectionAssert.AreEqual(new[] { 1, 3 }, raised);
            w.Clock.SimTime = 60.0;
            Sell(w, a, "Stone", 10);
            Assert.AreEqual(2, w.Progression.LastSale.MaxQualifiedTier, "the stone sale qualifies too");
            Assert.AreEqual(3, w.Recruitment.UnlockedStage, "max, not assignment");
            Assert.AreEqual(2, raised.Count);
            Assert.AreEqual(50.0, w.StageUnlockedAt(2));
            Assert.AreEqual(50.0, w.StageUnlockedAt(3));
            Assert.AreEqual(-1.0, w.StageUnlockedAt(4));
        }

        private static void AssertLoadedStage(int savedStage, double tier2QualifiedAt, int schema, int expected)
        {
            GameWorld src = World(1101);
            SaveData d = JsonUtility.FromJson<SaveData>(SaveJson(src));
            d.recruitStage = savedStage;
            d.progression = schema;
            d.tierFirstQualifiedAt = new double[] { -1, tier2QualifiedAt, -1, -1, -1, -1 };
            GameWorld b = TestWorlds.New((ulong)d.seed);
            List<int> raised = Watch(b);
            SaveSystem.Apply(b, d);
            string what = "saved " + savedStage + ", tier-2 marker " + tier2QualifiedAt + ", schema " + schema;
            Assert.AreEqual(expected, b.Recruitment.UnlockedStage, what);
            Assert.AreEqual(0, raised.Count, "a load raises no event (" + what + ")");
        }

        [Test]
        public void R11_TheLoadKeepsTheStageAndRaisesItOnlyToWhatTheMarkersProve()
        {
            AssertLoadedStage(0, -1, 1, 1);
            AssertLoadedStage(0, 123, 1, 2);
            AssertLoadedStage(4, 123, 1, 4);
            AssertLoadedStage(9, -1, 1, 6);
            AssertLoadedStage(-3, -1, 1, 1);
            // A save from before levels: its markers are not read (D9 N3), so the stage stays 1.
            AssertLoadedStage(0, 123, 0, 1);
            // L4: a saved stage above the markers has no unlock time.
            GameWorld src = World(1102);
            SaveData d = JsonUtility.FromJson<SaveData>(SaveJson(src));
            d.recruitStage = 4;
            d.tierFirstQualifiedAt = new double[] { -1, 123, -1, -1, -1, -1 };
            GameWorld b = TestWorlds.New((ulong)d.seed);
            SaveSystem.Apply(b, d);
            Assert.AreEqual(123.0, b.StageUnlockedAt(2));
            Assert.AreEqual(RecruitmentService.UnlockTimeUnknown, b.StageUnlockedAt(3));
            Assert.AreEqual(RecruitmentService.UnlockTimeUnknown, b.StageUnlockedAt(4));
            Assert.AreEqual(-1.0, b.StageUnlockedAt(5));
            Assert.AreEqual(4, JsonUtility.FromJson<SaveData>(SaveJson(b)).recruitStage, "saved again as loaded");
        }

        [Test]
        public void R11b_NextStageRequirementNamesTheTierAndLevel()
        {
            GameWorld w = World(1103);
            int tier;
            int level;
            Assert.IsTrue(w.NextStageRequirement(out tier, out level));
            Assert.AreEqual(2, tier);
            Assert.AreEqual(10, level);
            w.Recruitment.RaiseStage(3, 0.0);
            Assert.IsTrue(w.NextStageRequirement(out tier, out level));
            Assert.AreEqual(4, tier);
            Assert.AreEqual(30, level);
            w.Recruitment.RaiseStage(6, 0.0);
            Assert.IsFalse(w.NextStageRequirement(out tier, out level));
            Assert.AreEqual(10, w.Recruitment.LevelMin(2));
            Assert.AreEqual(19, w.Recruitment.LevelMax(2));
            Assert.AreEqual(50, w.Recruitment.LevelMin(6));
            Assert.AreEqual(59, w.Recruitment.LevelMax(6));
            Assert.AreEqual(1, w.Recruitment.LevelMin(1));
            Assert.AreEqual(1, w.Recruitment.LevelMax(1));
        }

        // ------------------------------------------------------------------ hire level and price

        [Test]
        public void R12_AHireStartsAtTheResumeLevelWithNoXpOfItsOwn()
        {
            GameWorld w = World(SeedA);
            w.Recruitment.HireLevelCostWeightPermille = 1000;
            Resume r = w.Recruitment.Generate(11, 0, 0.0, 3);
            Assert.AreEqual(24, r.level);
            w.Recruitment.Pending.Add(r);
            w.Wallet.Set(1000000, 0, 0);
            Assert.AreEqual(0, w.Crew.Count);
            Assert.AreEqual(0, w.Upgrades.GearCentsPerEarner);
            Assert.AreEqual(195862L, w.HireCostOf(r));
            WorkerAgent a = w.Hire(r);
            Assert.IsNotNull(a);
            Assert.AreEqual(1000000L - 195862L, Balance(w), "charged the shown price");
            Assert.AreEqual(24, a.Level);
            Assert.AreEqual(24, a.StartLevel);
            Assert.AreEqual(0L, a.XpMilli);
            Assert.AreEqual(0L, a.EarnedXpMilli);
            Assert.AreEqual(3, a.Tier);
            Assert.AreEqual(9910000L, w.Defs.Progression.CumulativeXpMilli(24), "the start level's base XP (hand table)");
        }

        private static void AssertPrice(GameWorld w, int level, long expected)
        {
            Assert.AreEqual(expected, w.HireCostOf(LevelResume(level)), "level " + level + ", crew " + w.Crew.Count + ", weight " + w.Recruitment.HireLevelCostWeightPermille);
        }

        [Test]
        public void R13_ThePriceIsTheHandTable()
        {
            GameWorld w = World(1301);
            w.Recruitment.HireLevelCostWeightPermille = 1000;
            int[] levels = { 1, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 24, 26, 29, 30, 39, 40, 49, 50, 59 };
            long[] prices = { 25000, 45862, 50000, 54655, 59828, 65517, 71897, 79138, 87241, 96207, 106207, 117414, 129828, 195862, 241552, 331897, 369310, 975517, 1087586, 2906379, 3242759, 8698966 };
            for (int i = 0; i < levels.Length; i++)
            {
                AssertPrice(w, levels[i], prices[i]);
            }
            Assert.AreEqual(w.CurrentHireCost, w.HireCostOf(LevelResume(1)));
            DebugWorldTools.SpawnWorker(w, 2.0, 0.0);
            AssertPrice(w, 12, 62221);
            AssertPrice(w, 18, 110455);
            Assert.AreEqual(w.CurrentHireCost, w.HireCostOf(LevelResume(1)));
            DebugWorldTools.SpawnWorker(w, 2.5, 0.0);
            DebugWorldTools.SpawnWorker(w, 3.0, 0.0);
            AssertPrice(w, 10, 56244);
            DebugWorldTools.SpawnWorker(w, 3.5, 0.0);
            AssertPrice(w, 10, 58492);
            Assert.AreEqual(w.CurrentHireCost, w.HireCostOf(LevelResume(1)));
            // The gear part is added, not weighted.
            GameWorld g = World(1302);
            g.Recruitment.HireLevelCostWeightPermille = 1000;
            g.Upgrades.SetLevel("crew.backpack", 1);
            Assert.AreEqual(5858L, g.Upgrades.GearCentsPerEarner, "hand values below assume crew.backpack L1 = 5,858 (Upgrades.json)");
            AssertPrice(g, 1, 26464);
            Assert.AreEqual(g.CurrentHireCost, g.HireCostOf(LevelResume(1)));
            AssertPrice(g, 19, 118878);
            // The weight is data: 0 = level-blind, 500 = half.
            g.Upgrades.SetLevel("crew.backpack", 0);
            g.Recruitment.HireLevelCostWeightPermille = 0;
            AssertPrice(g, 19, 25000);
            g.Recruitment.HireLevelCostWeightPermille = 500;
            AssertPrice(g, 19, 71207);
            // The wallet loses exactly the price.
            g.Recruitment.HireLevelCostWeightPermille = 1000;
            Resume r = LevelResume(19);
            g.Recruitment.Pending.Add(r);
            g.Wallet.Set(500000, 0, 0);
            Assert.IsNotNull(g.Hire(r));
            Assert.AreEqual(500000L - 117414L, Balance(g));
            // L5: level 1 is CurrentHireCost even past the 4e18 cap of the weighted price (no gear).
            GameWorld big = TestWorlds.New(1303);
            big.Defs.Recruitment.hireBaseCostCents = 4500000000000000000L;
            big.Defs.Recruitment.hireGearPermille = 0;
            big.Recruitment.HireLevelCostWeightPermille = 1000;
            Assert.AreEqual(4500000000000000000L, big.CurrentHireCost);
            Assert.AreEqual(big.CurrentHireCost, big.HireCostOf(LevelResume(1)));
            Assert.AreEqual(4000000000000000000L, big.HireCostOf(LevelResume(19)), "capped");
        }

        [Test]
        public void R14_AHireAtAPriceNoLongerShownIsRefusedAndPaysNothing()
        {
            GameWorld w = World(SeedA);
            w.Recruitment.HireLevelCostWeightPermille = 1000;
            HireLevelOne(w);
            HireLevelOne(w);
            HireLevelOne(w);
            Assert.AreEqual(3, w.Crew.Count);
            Resume a = w.Recruitment.Generate(5, 0, 0.0, 2);
            Resume b = w.Recruitment.Generate(8, 0, 0.0, 2);
            Assert.AreEqual(10, a.level);
            Assert.AreEqual(10, b.level);
            w.Recruitment.Pending.Add(a);
            w.Recruitment.Pending.Add(b);
            w.Wallet.Set(1000000, 0, 0);
            long shownB = w.HireCostOf(b);
            Assert.AreEqual(56244L, shownB);
            Assert.IsNotNull(w.Hire(a, null, 56244));
            Assert.AreEqual(HireRefusal.None, w.LastHireRefusal);
            Assert.AreEqual(1000000L - 56244L, Balance(w));
            Assert.IsNull(w.Hire(b, null, shownB), "the crew grew: B's price changed after it was shown");
            Assert.AreEqual(HireRefusal.PriceChanged, w.LastHireRefusal);
            Assert.AreEqual(1000000L - 56244L, Balance(w), "nothing paid");
            Assert.IsTrue(w.Recruitment.Pending.Contains(b));
            Assert.AreEqual(58492L, w.HireCostOf(b));
            Assert.IsNotNull(w.Hire(b, null, 58492));
            Assert.AreEqual(1000000L - 56244L - 58492L, Balance(w));
            Assert.IsNull(w.Hire(b, null, 58492));
            Assert.AreEqual(HireRefusal.NotPending, w.LastHireRefusal);
        }

        [Test]
        public void RC4_ThePreviewIsTheHiredWorker()
        {
            GameWorld w = World(SeedB);
            w.Recruitment.HireLevelCostWeightPermille = 1000;
            w.Upgrades.SetLevel("crew.mineRate", 2);
            w.Upgrades.SetLevel("crew.backpack", 1);
            w.ApplyAllStats();
            for (int serial = 1; serial <= 12; serial++)
            {
                Resume r = w.Recruitment.Generate(serial, serial % 4, 0.0, 1 + serial % 6);
                w.Recruitment.Pending.Add(r);
                HirePreview p = w.PreviewHire(r);
                w.Wallet.Set(100000000, 0, 0);
                WorkerAgent a = w.Hire(r, null, p.CostCents);
                Assert.IsNotNull(a, "serial " + serial + " (" + w.LastHireRefusal + ")");
                string what = "serial " + serial + " level " + r.level;
                Assert.AreEqual(100000000L - p.CostCents, Balance(w), what);
                Assert.AreEqual(p.Level, a.Level, what);
                Assert.AreEqual(p.Tier, (int)a.Tier, what);
                Assert.AreEqual(p.MineRate, a.MineRate, what);
                Assert.AreEqual(p.WalkSpeedMps, a.WalkSpeed, what);
                Assert.AreEqual(p.ClimbSpeedMps, a.ClimbSpeed, what);
                Assert.AreEqual(p.MaxStamina, a.MaxStamina, what);
                Assert.AreEqual(p.BackpackGrams, a.Backpack.CapacityGrams, what);
            }
        }

        [Test]
        public void H2_TheShippedPriceIsTheLevelOnePriceTheRecruitPanelShows()
        {
            // Panels.Recruit.cs RefreshHire shows CurrentHireCost for every resume. Until the panel shows HireCostOf with a
            // screen-path test (critique H2, WP7b), the shipped weight must keep every price equal to it.
            GameWorld w = World(1401);
            Assert.AreEqual(0, w.Recruitment.HireLevelCostWeightPermille, "a weight above 0 needs the panel to show HireCostOf first (critique H1/H2)");
            for (int pass = 0; pass < 2; pass++)
            {
                for (int level = 1; level <= 59; level++)
                {
                    Assert.AreEqual(w.CurrentHireCost, w.HireCostOf(LevelResume(level)), "level " + level + ", crew " + w.Crew.Count);
                }
                DebugWorldTools.SpawnWorker(w, 2.0, 0.0);
                DebugWorldTools.SpawnWorker(w, 2.5, 0.0);
                w.Upgrades.SetLevel("crew.backpack", 1);
            }
            Resume r = w.Recruitment.Generate(10, 0, 0.0, 2);
            w.Recruitment.Pending.Add(r);
            w.Wallet.Set(10000000, 0, 0);
            long shown = w.CurrentHireCost;
            Assert.IsNotNull(w.Hire(r));
            Assert.AreEqual(10000000L - shown, Balance(w), "charged what the panel shows");
        }

        [Test]
        public void R21_AResumeFromBeforeLevelsReadsAsLevelOneAndStaysSo()
        {
            string legacy = "{\"serial\":7,\"surname\":3,\"givenName\":4,\"age\":30,\"variant\":2,\"hue\":0.01,\"school\":1,\"major\":1,\"hobby\":1,\"skill\":1,\"family\":1,\"previousJob\":1,\"motivation\":1,\"mineRate\":1.2,\"moveKmh\":5.0,\"maxStamina\":120.0,\"receivedAt\":5.0,\"onHold\":false}";
            Resume r = JsonUtility.FromJson<Resume>(legacy);
            Assert.AreEqual(0, r.level);
            Assert.AreEqual(1, r.Level);
            Assert.AreEqual(1, r.Stage);
            Assert.IsFalse(r.Seen);
            GameWorld w = World(2101);
            w.Recruitment.HireLevelCostWeightPermille = 1000;
            Assert.AreEqual(w.CurrentHireCost, w.HireCostOf(r));
            w.Recruitment.Pending.Add(JsonUtility.FromJson<Resume>(legacy));
            string saved = SaveJson(w);
            StringAssert.Contains("\"serial\":7,", saved);
            StringAssert.Contains("\"onHold\":false,\"level\":0,\"stage\":0,\"seen\":false}", saved, "not normalised");
            GameWorld b = LoadJson(saved);
            Assert.AreEqual(0, b.Recruitment.Pending[0].level);
            StringAssert.Contains("\"onHold\":false,\"level\":0,\"stage\":0,\"seen\":false}", SaveJson(b));
            WorkerAgent a = HireResume(w, r);
            Assert.AreEqual(1, a.Level);
            Assert.AreEqual(1, a.StartLevel);
        }

        [Test]
        public void R22_ATableThatCouldDeadlockIsRefused()
        {
            ProgressionRules rules = Defs().Progression;
            RecruitStageDef[] table = RecruitmentService.DefaultStages(rules);
            int[] min = { 1, 10, 20, 30, 40, 50 };
            int[] max = { 1, 19, 29, 39, 49, 59 };
            Assert.AreEqual(6, table.Length);
            for (int i = 0; i < 6; i++)
            {
                Assert.AreEqual(i + 1, table[i].stage);
                Assert.AreEqual(min[i], table[i].minLevel, "stage " + (i + 1));
                Assert.AreEqual(max[i], table[i].maxLevel, "stage " + (i + 1));
            }
            Assert.DoesNotThrow(() => new RecruitmentService(Defs(), 1, null, 0));
            Assert.DoesNotThrow(() => new RecruitmentService(Defs(), 1, Table(min, max), 1000));
            Assert.Throws<InvalidDataException>(() => new RecruitmentService(Defs(), 1, Table(new[] { 1, 10, 20, 30, 40, 50 }, new[] { 2, 19, 29, 39, 49, 59 }), 0), "stage 1 is one fixed level");
            Assert.Throws<InvalidDataException>(() => new RecruitmentService(Defs(), 1, Table(new[] { 1, 15, 25, 30, 40, 50 }, new[] { 1, 24, 29, 39, 49, 59 }), 0), "15..24 crosses into tier 3");
            Assert.Throws<InvalidDataException>(() => new RecruitmentService(Defs(), 1, Table(new[] { 10, 11, 20, 30, 40, 50 }, new[] { 10, 19, 29, 39, 49, 59 }), 0), "stage 1 at level 10 deadlocks stage 2");
            Assert.Throws<InvalidDataException>(() => new RecruitmentService(Defs(), 1, Table(new[] { 1, 10, 20, 30, 40 }, new[] { 1, 19, 29, 39, 49 }), 0), "stage 6 missing");
            RecruitStageDef[] gap = Table(min, max);
            gap[2].stage = 4;
            Assert.Throws<InvalidDataException>(() => new RecruitmentService(Defs(), 1, gap, 0), "stages out of order");
            Assert.Throws<InvalidDataException>(() => new RecruitmentService(Defs(), 1, null, -1), "negative weight");
            RecruitmentService s = Service(1);
            Assert.Throws<InvalidDataException>(() => s.HireLevelCostWeightPermille = -5);
            Assert.AreEqual(RecruitmentService.DefaultHireLevelCostWeightPermille, s.HireLevelCostWeightPermille);
        }

        private static RecruitStageDef[] Table(int[] min, int[] max)
        {
            RecruitStageDef[] t = new RecruitStageDef[min.Length];
            for (int i = 0; i < min.Length; i++)
            {
                t[i] = new RecruitStageDef();
                t[i].stage = i + 1;
                t[i].minLevel = min[i];
                t[i].maxLevel = max[i];
            }
            return t;
        }

        // ------------------------------------------------------------------ queue

        [Test]
        public void R15_AFullQueuePushesOutSeenUnkeptResumesLowestStageFirstThenStops()
        {
            RecruitmentService s = Queue(new[] { 1, 1, 1, 1, 2, 2, 2, 2, 2, 2, 2, 2 });
            Assert.IsTrue(s.MarkSeen(BySerial(s, 3)));
            Assert.IsTrue(s.MarkSeen(BySerial(s, 4)));
            Assert.IsTrue(s.MarkSeen(BySerial(s, 6)));
            BySerial(s, 3).onHold = true;
            List<int> evicted = new List<int>();
            List<int> arrived = new List<int>();
            List<bool> blocked = new List<bool>();
            s.ResumeEvicted += r => evicted.Add(r.serial);
            s.ResumeArrived += r => arrived.Add(r.serial);
            s.BlockedChanged += b => blocked.Add(b);
            Assert.AreEqual(ResumeQueueState.FullEvictable, s.QueueState());
            Assert.AreEqual(4, s.EvictionCandidate().serial);
            s.Tick(1000.0, 1f, 0);
            CollectionAssert.AreEqual(new[] { 4 }, evicted);
            CollectionAssert.AreEqual(new[] { 13 }, arrived);
            Assert.AreEqual(1300.0, s.NextResumeAt, 1e-9);
            s.Tick(1300.0, 1f, 0);
            CollectionAssert.AreEqual(new[] { 4, 6 }, evicted);
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState(), "only the kept resume is seen");
            s.Tick(1600.0, 1f, 0);
            s.Tick(1700.0, 1f, 0);
            CollectionAssert.AreEqual(new[] { 4, 6 }, evicted);
            CollectionAssert.AreEqual(new[] { 13, 14 }, arrived, "stopped: no arrival");
            Assert.IsTrue(s.Blocked);
            Assert.AreEqual(1600.0, s.NextResumeAt, 1e-9, "the due time stays (no 5 s retry)");
            Assert.AreEqual(12, s.Pending.Count);
            // Un-keeping is an explicit act: the place frees at once, one arrival, then the normal interval.
            BySerial(s, 3).onHold = false;
            s.Tick(1700.5, 1f, 0);
            CollectionAssert.AreEqual(new[] { 4, 6, 3 }, evicted);
            CollectionAssert.AreEqual(new[] { 13, 14, 15 }, arrived);
            Assert.IsFalse(s.Blocked);
            Assert.AreEqual(2000.5, s.NextResumeAt, 1e-9);
            CollectionAssert.AreEqual(new[] { true, false }, blocked);
            Assert.AreEqual(100.5, s.BlockedSeconds(3000.0), 1e-9);
            Assert.AreEqual(3, s.EvictedSinceAck);
            s.AcknowledgeEvictions();
            Assert.AreEqual(0, s.EvictedSinceAck);
        }

        [Test]
        public void R15b_UnseenResumesAreNeverPushedOut()
        {
            RecruitmentService s = Queue(Stages(12, 2));
            int evicted = 0;
            int arrived = 0;
            s.ResumeEvicted += r => evicted++;
            s.ResumeArrived += r => arrived++;
            string before = Serials(s);
            for (int i = 0; i < 10; i++)
            {
                s.Tick(1000.0 + i * 300.0, 1f, 0);
            }
            Assert.AreEqual(0, evicted);
            Assert.AreEqual(0, arrived);
            Assert.AreEqual(before, Serials(s));
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
            Assert.IsTrue(s.Blocked);
            Assert.AreEqual(12, s.UnseenCount());
            Assert.IsNull(s.EvictionCandidate());
            Assert.AreEqual(2700.0, s.BlockedSeconds(3700.0), 1e-9);
        }

        [Test]
        public void R15c_AResumeSeenWhileStoppedStaysOneMoreInterval()
        {
            RecruitmentService s = Queue(Stages(12, 2));
            List<int> evicted = new List<int>();
            s.ResumeEvicted += r => evicted.Add(r.serial);
            s.Tick(1000.0, 1f, 0);
            Assert.IsTrue(s.Blocked);
            Assert.IsTrue(s.MarkSeen(BySerial(s, 7)));
            Assert.AreEqual(ResumeQueueState.FullEvictable, s.QueueState());
            s.Tick(1000.5, 1f, 0);
            Assert.AreEqual(0, evicted.Count, "looking at a resume does not make it vanish at once (critique M1)");
            Assert.IsNotNull(BySerial(s, 7));
            Assert.IsFalse(s.Blocked);
            Assert.AreEqual(1300.5, s.NextResumeAt, 1e-9);
            s.Tick(1300.0, 1f, 0);
            Assert.AreEqual(0, evicted.Count);
            s.Tick(1300.5, 1f, 0);
            CollectionAssert.AreEqual(new[] { 7 }, evicted);
            Assert.AreEqual(12, s.Pending.Count);
            // A place freed by a hire or a rejection while stopped is filled at once, as before (a seen resume stays).
            RecruitmentService t = Queue(Stages(12, 2));
            t.Tick(1000.0, 1f, 0);
            Assert.IsTrue(t.Blocked);
            t.MarkSeen(BySerial(t, 4));
            t.Remove(BySerial(t, 1));
            t.Tick(1000.5, 1f, 0);
            Assert.AreEqual(12, t.Pending.Count, "an arrival into the freed place");
            Assert.AreEqual(13, t.Pending[11].serial);
            Assert.IsNotNull(BySerial(t, 4), "the seen resume stays");
            Assert.IsFalse(t.Blocked);
            Assert.AreEqual(1300.5, t.NextResumeAt, 1e-9);
        }

        [Test]
        public void R15d_TheStageComesBeforeTheAgeAndTiesKeepTheListOrder()
        {
            int[] stages = Stages(12, 2);
            stages[11] = 1;
            RecruitmentService s = Queue(stages);
            s.MarkSeen(BySerial(s, 1));
            s.MarkSeen(BySerial(s, 12));
            Assert.AreEqual(12, s.EvictionCandidate().serial, "a young stage-1 resume goes before an old stage-2 one");
            RecruitmentService t = Queue(Stages(12, 1));
            BySerial(t, 3).receivedAt = 50.0;
            BySerial(t, 5).receivedAt = 50.0;
            t.MarkSeen(BySerial(t, 5));
            t.MarkSeen(BySerial(t, 3));
            Assert.AreEqual(3, t.EvictionCandidate().serial, "same stage and age: the smaller serial");
            RecruitmentService u = Queue(Stages(12, 1));
            Resume twinA = u.Pending[2];
            Resume twinB = u.Generate(3, 0, twinA.receivedAt, 1);
            u.Pending[6] = twinB;
            u.MarkSeen(twinB);
            u.MarkSeen(twinA);
            Assert.AreSame(twinA, u.EvictionCandidate(), "equal keys: the earlier place in the list");
        }

        [Test]
        public void R16_KeptResumesAreNeverPushedOut()
        {
            RecruitmentService s = Queue(Stages(12, 1));
            for (int i = 0; i < 12; i++)
            {
                s.MarkSeen(s.Pending[i]);
                s.Pending[i].onHold = true;
            }
            int evicted = 0;
            s.ResumeEvicted += r => evicted++;
            s.Tick(1000.0, 1f, 0);
            s.Tick(1300.0, 1f, 0);
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
            Assert.AreEqual(0, evicted);
            Assert.AreEqual(0, s.UnseenCount());
        }

        [Test]
        public void R17_AnOpenSheetHoldsTheFullQueueThenOneArrivalOnClose()
        {
            RecruitmentService s = Queue(Stages(12, 2));
            s.MarkSeen(BySerial(s, 2));
            int evicted = 0;
            int arrived = 0;
            s.ResumeEvicted += r => evicted++;
            s.ResumeArrived += r => arrived++;
            string before = Serials(s);
            for (double t = 1000.0; t < 1900.0; t += 0.5)
            {
                s.HoldArrivals(t);
                s.Tick(t, 1f, 0);
            }
            Assert.AreEqual(0, evicted);
            Assert.AreEqual(0, arrived);
            Assert.AreEqual(before, Serials(s));
            Assert.LessOrEqual(s.NextResumeAt, 1900.0);
            Assert.IsFalse(s.Blocked, "a candidate exists: held, not stopped (critique L3)");
            Assert.AreEqual(ResumeQueueState.FullEvictable, s.QueueState());
            s.ReleaseArrivals();
            s.Tick(1900.0, 1f, 0);
            Assert.AreEqual(1, evicted);
            Assert.AreEqual(1, arrived);
            Assert.IsNull(BySerial(s, 2));
            s.Tick(1900.5, 1f, 0);
            s.Tick(1901.0, 1f, 0);
            Assert.AreEqual(1, evicted, "one, not a burst for the held time");
            Assert.AreEqual(1, arrived);
            Assert.AreEqual(2200.0, s.NextResumeAt, 1e-9);
        }

        [Test]
        public void R18_AHoldNotRenewedEndsAfterItsLease()
        {
            RecruitmentService s = Queue(Stages(12, 2));
            s.MarkSeen(BySerial(s, 2));
            int arrived = 0;
            s.ResumeArrived += r => arrived++;
            s.HoldArrivals(1000.0);
            Assert.IsTrue(s.ArrivalsHeld(1002.0));
            s.Tick(1000.0, 1f, 0);
            s.Tick(1001.0, 1f, 0);
            s.Tick(1002.0, 1f, 0);
            Assert.AreEqual(0, arrived);
            Assert.IsFalse(s.ArrivalsHeld(1002.001));
            s.Tick(1002.001, 1f, 0);
            Assert.AreEqual(1, arrived);
            Assert.IsNull(BySerial(s, 2));
        }

        [Test]
        public void R19_AHoldDoesNotStopArrivalsIntoAFreePlace()
        {
            RecruitmentService s = Queue(Stages(11, 2));
            s.HoldArrivals(1000.0);
            s.Tick(1000.0, 1f, 0);
            Assert.AreEqual(12, s.Pending.Count);
            Assert.AreEqual(12, s.Pending[11].serial);
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
        }

        [Test]
        public void R20_SeenMarksAndTheEvictedCountAreSaved()
        {
            GameWorld w = World(SeedA);
            w.Recruitment.Pending.Clear();
            for (int i = 1; i <= 5; i++)
            {
                w.Recruitment.Pending.Add(w.Recruitment.Generate(i, 0, i, 1));
            }
            int seenEvents = 0;
            w.Recruitment.ResumeSeen += r => seenEvents++;
            Assert.IsTrue(w.Recruitment.MarkSeen(w.Recruitment.Pending[1]));
            Assert.IsTrue(w.Recruitment.MarkSeen(w.Recruitment.Pending[3]));
            Assert.IsFalse(w.Recruitment.MarkSeen(w.Recruitment.Pending[1]), "idempotent");
            Assert.IsFalse(w.Recruitment.MarkSeen(w.Recruitment.Generate(77, 0, 0.0)), "not in the queue");
            Assert.IsFalse(w.Recruitment.MarkSeen(null));
            Assert.AreEqual(2, seenEvents);
            Assert.AreEqual(3, w.Recruitment.UnseenCount());
            w.Recruitment.EvictedSinceAck = 4;
            GameWorld b = LoadJson(SaveJson(w));
            Assert.AreEqual(5, b.Recruitment.Pending.Count);
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(i == 1 || i == 3, b.Recruitment.Pending[i].Seen, "resume " + i);
            }
            Assert.AreEqual(3, b.Recruitment.UnseenCount());
            Assert.AreEqual(4, b.Recruitment.EvictedSinceAck);
        }

        [Test]
        public void R20b_TheQueueStateFollowsTheStructure()
        {
            RecruitmentService s = Service(SeedA);
            Assert.AreEqual(ResumeQueueState.Locked, s.QueueState());
            s.Unlock(0.0);
            Assert.AreEqual(ResumeQueueState.Open, s.QueueState());
            for (int i = 1; i <= 12; i++)
            {
                s.Pending.Add(s.Generate(i, 0, i, 1));
            }
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
            s.MarkSeen(s.Pending[4]);
            Assert.AreEqual(ResumeQueueState.FullEvictable, s.QueueState());
            s.Pending[4].onHold = true;
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
        }

        // ------------------------------------------------------------------ allocation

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
        public void R23_PerStepAndUiPathsAllocateNothing()
        {
            GameWorld w = World(SeedA);
            w.Recruitment.HireLevelCostWeightPermille = 1000;
            Resume r19 = w.Recruitment.Generate(10, 0, 0.0, 2);
            RecruitmentService due = Queue(Stages(12, 2));
            due.MarkSeen(BySerial(due, 5));
            RecruitmentService stopped = Queue(Stages(12, 2));
            RecruitmentService held = Queue(Stages(12, 2));
            held.MarkSeen(BySerial(held, 5));
            held.HoldArrivals(1000.0);
            Resume seen = BySerial(due, 5);
            int tier;
            int level;
            double sink = 0.0;
            Action ui = () =>
            {
                sink += due.UnseenCount();
                sink += (int)due.QueueState();
                sink += due.EvictionCandidate().serial;
                sink += due.ArrivalsHeld(500.0) ? 1 : 0;
                sink += w.HireCostOf(r19);
                sink += w.PreviewHire(r19).CostCents;
                sink += w.StageUnlockedAt(2);
                sink += w.NextStageRequirement(out tier, out level) ? tier : 0;
                sink += due.LevelMin(2) + due.TierOf(r19);
                sink += due.RaiseStage(1, 0.0) ? 1 : 0;
                sink += due.MarkSeen(seen) ? 1 : 0;
            };
            for (int i = 0; i < 100; i++)
            {
                due.Tick(500.0, 1f, 0);
                stopped.Tick(1000.0, 1f, 0);
                held.Tick(1000.0, 1f, 0);
                ui();
            }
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
            Assert.AreEqual(0, GcAllocSamples(() =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    due.Tick(500.0, 1f, 0);
                }
            }), "Tick before the arrival time");
            Assert.AreEqual(0, GcAllocSamples(() =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    stopped.Tick(1000.0, 1f, 0);
                }
            }), "Tick of a stopped queue (critique L3)");
            Assert.AreEqual(0, GcAllocSamples(() =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    held.Tick(1000.0, 1f, 0);
                }
            }), "Tick of a held queue (critique L3)");
            Assert.AreEqual(0, GcAllocSamples(() =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    ui();
                }
            }), "UI queries, RaiseStage without change, MarkSeen of a seen resume");
            Assert.IsTrue(stopped.Blocked);
            Assert.AreEqual(12, held.Pending.Count);
            Assert.IsNotNull(keep[0]);
            Assert.Greater(sink, 0.0);
        }

        // ------------------------------------------------------------------ integration

        [Test]
        public void R26_TheSpecExampleALevel19HireOpensStageThreeOnlyAfterGrowing()
        {
            GameWorld w = World(SeedA);
            Resume r = w.Recruitment.Generate(10, 0, 0.0, 2);
            Assert.AreEqual(19, r.level);
            WorkerAgent a = HireResume(w, r);
            List<int> raised = Watch(w);
            Sell(w, a, "Stone", 1333);
            Assert.AreEqual(359910L, w.Progression.LastSale.Grams);
            Assert.AreEqual(19, a.Level);
            Assert.AreEqual(719820L, a.XpMilli);
            Sell(w, a, "Stone", 1);
            Assert.AreEqual(20, a.Level);
            Assert.AreEqual(360L, a.XpMilli);
            Assert.AreEqual(1, w.Recruitment.UnlockedStage, "stone was a tier the worker had at hire");
            Assert.AreEqual(0, raised.Count);
            Sell(w, a, "Coal", 1);
            Assert.AreEqual(3, w.Progression.LastSale.MaxQualifiedTier);
            Assert.AreEqual(3, w.Recruitment.UnlockedStage);
            CollectionAssert.AreEqual(new[] { 3 }, raised);
        }

        [Test]
        public void R25_ARealWorkerGrowsIntoStoneAndOpensStageTwo()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(2501);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.ApplyAllStats();
            WorkerAgent a = HireLevelOne(w);
            // One XP short of level 10: the first soil sale makes it 10.
            w.Progression.Restore(a, 9, w.Defs.Progression.RequiredXpMilli(9) - 1000, 1, 0, 0);
            bool grew = TestWorlds.RunUntil(w, () => a.Level >= 10, 900f, 1f / 30f);
            Assert.IsTrue(grew, "the worker sold soil and reached level 10 (sold " + a.SoldGrams + " g, mined " + a.LifetimeCellsMined + " cells, state " + a.State + ")");
            Assert.AreEqual(1, w.Recruitment.UnlockedStage, "soil opens nothing");
            // Stone right where it digs now: every solid cell around the dig front turns to stone.
            byte stone = w.Defs.Materials.IdOf("Stone");
            long cx = w.HasFront ? w.FrontCellX : (long)Math.Round(a.Motor.X * WorldConstants.CellsPerMeter);
            long top = -w.MaxMinedDepthCells + 60;
            int placed = 0;
            w.Terrain.BeginBatch();
            try
            {
                for (long y = top - 400; y <= top; y++)
                {
                    for (long x = cx - 400; x <= cx + 400; x++)
                    {
                        if (w.Terrain.IsSolid(x, y) && w.Terrain.GetMaterial(x, y) != stone)
                        {
                            w.Terrain.RemoveCell(x, y);
                            if (w.Terrain.SetCell(x, y, stone))
                            {
                                placed++;
                            }
                        }
                    }
                }
            }
            finally
            {
                w.Terrain.EndBatch();
            }
            Assert.Greater(placed, 1000);
            // The sale and the arrival can share one step (Crew.Tick runs before Recruitment.Tick), so both are timed by events.
            double unlockedAt = -1.0;
            double arrivedAt = -1.0;
            Resume next = null;
            w.Recruitment.StageUnlocked += (from, to) =>
            {
                unlockedAt = w.Clock.SimTime;
            };
            w.Recruitment.ResumeArrived += r =>
            {
                if (unlockedAt >= 0.0 && next == null)
                {
                    next = r;
                    arrivedAt = w.Clock.SimTime;
                }
            };
            long soldBefore = a.SoldGrams;
            bool opened = TestWorlds.RunUntil(w, () => w.Recruitment.UnlockedStage >= 2, 1800f, 1f / 30f);
            Assert.IsTrue(opened, "a stone sale by the grown worker (level " + a.Level + ", sold " + (a.SoldGrams - soldBefore) + " g since, stone in bag " + a.Backpack.Counts[stone] + ", state " + a.State + ")");
            Assert.AreEqual(2, w.Progression.LastSale.MaxQualifiedTier);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => next != null, 5f, 1f / 30f), "the next arrival comes at once (M2), not one interval later");
            Assert.LessOrEqual(arrivedAt - unlockedAt, 1.0, "arrival " + arrivedAt + " s, unlock " + unlockedAt + " s");
            Assert.AreEqual(2, next.stage);
            Assert.That(next.level, Is.InRange(10, 19));
        }
    }
}
