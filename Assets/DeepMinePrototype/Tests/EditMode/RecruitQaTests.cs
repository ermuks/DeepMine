using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine.Profiling;
using JsonUtility = UnityEngine.JsonUtility;

namespace DeepMine.Tests
{
    /// <summary>
    /// Independent QA of WP3 (staged resumes, hiring, recruit-stage unlocks, the resume queue). Expected values are written
    /// by hand from the spec (01_MASTER_PROMPT 4, 3.1), pack/data/level_xp.json, Data/Recruitment.json fee data,
    /// MaterialCatalog.json grams per cell and the ledger (D9 N3/N10/N11/N16, D11 L8). The code under test is driven through
    /// its public game paths (GameWorld.Hire, GameWorld.SellBackpack, SaveSystem, RecruitmentService) and never asked for an
    /// expected value.
    /// </summary>
    [SpecData]
    public class RecruitQaTests
    {
        // Spec 4: recruit stage k -> new resume level range (stage 1 = the fixed start level 1).
        private static readonly int[] StageMin = { 0, 1, 10, 20, 30, 40, 50 };
        private static readonly int[] StageMax = { 0, 1, 19, 29, 39, 49, 59 };
        // Spec 3.1: tier -> level that may mine it.
        private static readonly int[] RequiredLevel = { 0, 1, 10, 20, 30, 40, 50 };
        // pack/data/level_xp.json cumulative_xp_at_level of Lv1..Lv59 (XP).
        private static readonly long[] CumulativeXp = { 0, 100, 210, 330, 470, 630, 800, 990, 1210, 1450, 1720, 2020, 2350, 2720, 3140, 3610, 4130, 4710, 5360, 6080, 6890, 7790, 8790, 9910, 11160, 12560, 14120, 15860, 17800, 19970, 22390, 25090, 28100, 31460, 35210, 39400, 44080, 49300, 55130, 61630, 68890, 76990, 86030, 96120, 107380, 119950, 133980, 149640, 167120, 186630, 208400, 232700, 259820, 290090, 323880, 361590, 403680, 450660, 503090 };
        // Data/Recruitment.json: baseIntervalSeconds 300 at crew.resumeRate 1, maxPendingResumes 12.
        private const double Interval = 300.0;
        private const int QueueMax = 12;
        // Fee round(25000 x 1.04^n) for a crew of n (Recruitment.json hireBaseCostCents, hireCostGrowthPermille).
        private static readonly long[] Fee = { 25000, 26000, 27040, 28122, 29246 };

        // ------------------------------------------------------------------ hand oracle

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

        /// <summary>The crew.recruit purchase: hiring opens, the first resume is due now.</summary>
        private static void OpenHiring(GameWorld w)
        {
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.ApplyAllStats();
        }

        private static RecruitmentService Service(ulong seed)
        {
            return new RecruitmentService(TestWorlds.Defs(), seed);
        }

        private static string J(Resume r)
        {
            return JsonUtility.ToJson(r);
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

        private static long Balance(GameWorld w)
        {
            return (long)w.Wallet.BalanceCents;
        }

        private static void SetBalance(GameWorld w, long cents)
        {
            w.Wallet.Set(new BigInteger(cents), w.Wallet.LifetimeEarnedCents, w.Wallet.LifetimeSpentCents);
        }

        private static SaleReceipt SellCells(GameWorld w, Agent a, string key, long cells)
        {
            byte id = w.Defs.Materials.IdOf(key);
            a.Backpack.Add(id, cells, w.Defs.Materials.Get(id).MassGrams);
            return w.SellBackpack(a, null);
        }

        /// <summary>A generated resume of exactly this stage and level (searches serials; the level itself is the implementation's roll).</summary>
        private static Resume FindResume(RecruitmentService s, int stage, int level, int firstSerial)
        {
            for (int serial = firstSerial; serial < firstSerial + 20000; serial++)
            {
                Resume r = s.Generate(serial, 0, 0.0, stage);
                if (r.level == level)
                { return r; }
            }
            Assert.Fail("no serial gives a stage " + stage + " level " + level + " resume");
            return null;
        }

        /// <summary>Hires a generated stage-1 resume through the game's hire path (the worker starts at Lv1).</summary>
        private static WorkerAgent HireLevelOne(GameWorld w)
        {
            Resume r = w.Recruitment.Generate(9000 + w.Recruitment.HiredCount, 0, w.Clock.SimTime, 1);
            w.Recruitment.Pending.Add(r);
            w.Wallet.Earn(new BigInteger(w.HireCostOf(r)));
            WorkerAgent a = w.Hire(r);
            Assert.IsNotNull(a, "fixture hire");
            return a;
        }

        /// <summary>A Lv1 hire grown to Lv10 by selling soil only (9,667 cells x 150 g x 1 XP/kg = 1,450,050 mXP; Cum(10) = 1,450 XP).</summary>
        private static WorkerAgent GrownToTen(GameWorld w)
        {
            WorkerAgent a = HireLevelOne(w);
            SellCells(w, a, "Soil", 9667);
            Assert.AreEqual(10, a.Level, "hand: 1,450,050 mXP reaches Lv10");
            Assert.AreEqual(50, a.XpMilli, "hand: 50 mXP carried over");
            Assert.AreEqual(1, a.StartLevel);
            return a;
        }

        /// <summary>A Lv1 hire grown to Lv20 by selling soil only (40,534 cells = 6,080,100 mXP; Cum(20) = 6,080 XP).</summary>
        private static WorkerAgent GrownToTwenty(GameWorld w)
        {
            WorkerAgent a = HireLevelOne(w);
            SellCells(w, a, "Soil", 40534);
            Assert.AreEqual(20, a.Level, "hand: 6,080,100 mXP reaches Lv20");
            Assert.AreEqual(100, a.XpMilli);
            Assert.AreEqual(1, a.StartLevel);
            return a;
        }

        private sealed class StageLog
        {
            public readonly List<int> From = new List<int>();
            public readonly List<int> To = new List<int>();
        }

        private static StageLog Watch(GameWorld w)
        {
            StageLog log = new StageLog();
            w.Recruitment.StageUnlocked += (f, t) =>
            {
                log.From.Add(f);
                log.To.Add(t);
            };
            return log;
        }

        /// <summary>Unlocked service with the queue filled to 12 unseen arrivals at t = 0, 300 ... 3300 (serials 1..12).</summary>
        private static RecruitmentService FullUnseenQueue(ulong seed)
        {
            RecruitmentService s = Service(seed);
            s.Unlock(0.0);
            for (int i = 0; i < QueueMax; i++)
            {
                s.Tick(i * Interval, 1f, 0);
            }
            Assert.AreEqual(QueueMax, s.Pending.Count, "fixture: 12 arrivals");
            Assert.AreEqual(QueueMax * Interval, s.NextResumeAt, 1e-9, "fixture: the 13th arrival is due at 3600");
            return s;
        }

        private static int[] Serials(RecruitmentService s)
        {
            int[] a = new int[s.Pending.Count];
            for (int i = 0; i < a.Length; i++)
            {
                a[i] = s.Pending[i].serial;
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

        private static WorkerAgent ById(GameWorld w, int id)
        {
            WorkerAgent a = w.Crew.Get(id);
            Assert.IsNotNull(a, "worker " + id + " is back");
            return a;
        }

        // ------------------------------------------------------------------ generation

        [Test]
        public void Qr01_StageOneIsAlwaysLevelOne()
        {
            ulong[] seeds = { 12345, 20261127 };
            for (int si = 0; si < seeds.Length; si++)
            {
                RecruitmentService s = Service(seeds[si]);
                for (int serial = 1; serial <= 10000; serial++)
                {
                    for (int talent = 0; talent <= 5; talent += 5)
                    {
                        Resume a = s.Generate(serial, talent, 0.0, 1);
                        Resume b = s.Generate(serial, talent, 0.0);
                        if (a.level != 1 || a.stage != 1 || a.Level != 1 || b.level != 1 || b.stage != 1)
                        {
                            Assert.Fail("seed " + seeds[si] + " serial " + serial + " talent " + talent + ": stage 1 gave level " + a.level + "/" + b.level + " stage " + a.stage + "/" + b.stage);
                        }
                    }
                }
            }
            // The game's own arrivals before any unlock: twelve Lv1 stage-1 resumes.
            GameWorld w = World(77);
            OpenHiring(w);
            for (int i = 0; i < QueueMax; i++)
            {
                w.Recruitment.Tick(i * Interval, 1f, 0);
            }
            Assert.AreEqual(QueueMax, w.Recruitment.Pending.Count);
            for (int i = 0; i < w.Recruitment.Pending.Count; i++)
            {
                Assert.AreEqual(1, w.Recruitment.Pending[i].level, "arrival " + i);
                Assert.AreEqual(1, w.Recruitment.Pending[i].stage, "arrival " + i);
            }
        }

        [Test]
        public void Qr02_StageLevelsStayInTheSpecRangeAndEveryLevelAppears()
        {
            ulong[] seeds = { 12345, 20261127 };
            RecruitmentService probe = Service(1);
            Assert.AreEqual(6, probe.StageCount, "spec 4: six recruit stages");
            for (int k = 1; k <= 6; k++)
            {
                Assert.AreEqual(StageMin[k], probe.LevelMin(k), "stage " + k + " min");
                Assert.AreEqual(StageMax[k], probe.LevelMax(k), "stage " + k + " max");
            }
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            for (int si = 0; si < seeds.Length; si++)
            {
                RecruitmentService s = Service(seeds[si]);
                for (int k = 2; k <= 6; k++)
                {
                    int[] count = new int[10];
                    for (int serial = 1; serial <= 10000; serial++)
                    {
                        Resume r = s.Generate(serial, 0, 0.0, k);
                        if (r.stage != k || r.level < StageMin[k] || r.level > StageMax[k])
                        {
                            Assert.Fail("seed " + seeds[si] + " stage " + k + " serial " + serial + ": level " + r.level + " stage " + r.stage + " outside " + StageMin[k] + ".." + StageMax[k]);
                        }
                        count[r.level - StageMin[k]]++;
                        if (serial <= 200)
                        {
                            // The applicant-skill upgrade shifts stats only: it never moves the level.
                            Assert.AreEqual(r.level, s.Generate(serial, 5, 0.0, k).level, "talent does not change the level");
                        }
                    }
                    report.Append("seed ").Append(seeds[si]).Append(" stage ").Append(k).Append(':');
                    for (int i = 0; i < 10; i++)
                    {
                        report.Append(' ').Append(count[i]);
                        // Coverage: every level of the range appears; a sanity floor of half the uniform share (no chi-square).
                        Assert.Greater(count[i], 500, "seed " + seeds[si] + " stage " + k + " level " + (StageMin[k] + i) + " appears often enough");
                    }
                    report.Append('\n');
                }
            }
            TestContext.WriteLine("[QA-RC] level counts per stage (10,000 serials):\n" + report);
        }

        [Test]
        public void Qr03_GenerationIsDeterministicAndTheStageChangesOnlyTheLevel()
        {
            RecruitmentService a = Service(4242);
            RecruitmentService b = Service(4242);
            RecruitmentService c = Service(4243);
            int differ = 0;
            for (int serial = 1; serial <= 300; serial++)
            {
                for (int k = 1; k <= 6; k++)
                {
                    Assert.AreEqual(J(a.Generate(serial, 2, 50.0, k)), J(b.Generate(serial, 2, 50.0, k)), "same seed, serial, stage: same resume");
                }
                Resume one = a.Generate(serial, 0, 0.0, 1);
                for (int k = 2; k <= 6; k++)
                {
                    Resume r = a.Generate(serial, 0, 0.0, k);
                    r.level = one.level;
                    r.stage = one.stage;
                    Assert.AreEqual(J(one), J(r), "serial " + serial + " stage " + k + ": every field but level/stage equals stage 1");
                }
                if (J(one) != J(c.Generate(serial, 0, 0.0, 1)))
                {
                    differ++;
                }
            }
            Assert.Greater(differ, 250, "another world seed gives other applicants");
        }

        [Test]
        public void Qr04_ArrivalsAreTheSameWithOrWithoutASaveInBetween()
        {
            GameWorld a = World(31337);
            GameWorld c = World(31337);
            OpenHiring(a);
            OpenHiring(c);
            double[] before = { 0.0, 300.0, 600.0 };
            for (int i = 0; i < before.Length; i++)
            {
                a.Recruitment.Tick(before[i], 1f, 0);
                c.Recruitment.Tick(before[i], 1f, 0);
            }
            Assert.IsTrue(a.Recruitment.RaiseStage(4, 650.0));
            Assert.IsTrue(c.Recruitment.RaiseStage(4, 650.0));
            string[] early = new string[3];
            for (int i = 0; i < 3; i++)
            {
                early[i] = J(a.Recruitment.Pending[i]);
            }
            string saved = Json(a);
            GameWorld b = LoadJson(saved);
            Assert.AreEqual(3, b.Recruitment.Pending.Count);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(early[i], J(b.Recruitment.Pending[i]), "load keeps resume " + i + " verbatim");
            }
            Assert.AreEqual(4, b.Recruitment.UnlockedStage);
            Assert.AreEqual(650.0, b.Recruitment.NextResumeAt, 1e-9, "the due arrival survives the load");
            double[] after = { 650.0, 950.0, 1250.0 };
            for (int i = 0; i < after.Length; i++)
            {
                a.Recruitment.Tick(after[i], 1f, 0);
                b.Recruitment.Tick(after[i], 1f, 0);
                c.Recruitment.Tick(after[i], 1f, 0);
            }
            Assert.AreEqual(6, a.Recruitment.Pending.Count);
            for (int i = 0; i < 6; i++)
            {
                Resume r = a.Recruitment.Pending[i];
                Assert.AreEqual(J(r), J(b.Recruitment.Pending[i]), "saved-and-loaded world: arrival " + i);
                Assert.AreEqual(J(r), J(c.Recruitment.Pending[i]), "never-saved world: arrival " + i);
                int k = i < 3 ? 1 : 4;
                Assert.AreEqual(k, r.stage, "arrival " + i + " stage");
                Assert.That(r.level, Is.InRange(StageMin[k], StageMax[k]), "arrival " + i + " level");
            }
        }

        [Test]
        public void Qr05_RetriesLookupsUpgradesAndLoadsNeverRerollAResume()
        {
            GameWorld w = World(5150);
            OpenHiring(w);
            w.Recruitment.Tick(0.0, 1f, 0);
            w.Recruitment.RaiseStage(2, 10.0);
            w.Recruitment.Tick(10.0, 1f, 0);
            Resume r = w.Recruitment.Pending[1];
            Assert.AreEqual(2, r.stage);
            Assert.That(r.level, Is.InRange(10, 19));
            string shown = J(r);
            int level = r.level;
            int serial = w.Recruitment.Serial;
            double next = w.Recruitment.NextResumeAt;
            SetBalance(w, 0);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsNull(w.Hire(r), "no money: refused");
                Assert.AreEqual(HireRefusal.CannotAfford, w.LastHireRefusal);
            }
            SetBalance(w, 10000000);
            long price = w.HireCostOf(r);
            for (int i = 0; i < 2; i++)
            {
                Assert.IsNull(w.Hire(r, null, price + 1), "a stale shown price: refused");
                Assert.AreEqual(HireRefusal.PriceChanged, w.LastHireRefusal);
            }
            Assert.AreEqual(10000000, Balance(w), "refusals pay nothing");
            Assert.AreEqual(next, w.Recruitment.NextResumeAt, 1e-9, "refusals never bring the next arrival forward");
            for (int i = 0; i < 100; i++)
            {
                w.PreviewHire(r);
                w.HireCostOf(r);
                w.Recruitment.TierOf(r);
            }
            w.Recruitment.RaiseStage(6, 20.0);
            w.Upgrades.SetLevel("crew.talent", 3);
            w.ApplyAllStats();
            Assert.AreEqual(shown, J(r), "retries, lookups, a later stage and the talent upgrade leave the resume as generated");
            Assert.IsTrue(w.Recruitment.Pending.Contains(r), "still waiting");
            Assert.AreEqual(serial, w.Recruitment.Serial, "a retry is not an arrival");
            GameWorld b = LoadJson(Json(w));
            Resume back = b.Recruitment.Pending[1];
            Assert.AreEqual(shown, J(back), "the load reads the stored level, it does not roll again");
            Assert.AreEqual(serial, b.Recruitment.Serial);
            WorkerAgent hired = b.Hire(back);
            Assert.IsNotNull(hired);
            Assert.AreEqual(level, hired.Level, "the hire gets the level that was shown");
            Assert.AreEqual(level, hired.StartLevel);
        }

        // ------------------------------------------------------------------ hiring

        [Test]
        public void Qr06_ShippedPriceShownIsThePriceChargedExactly()
        {
            Assert.AreEqual(0, Service(1).HireLevelCostWeightPermille, "shipped level weight is 0 until the panel shows HireCostOf (design H1/H2)");
            // Each stage's resume at crew sizes 0..3, with and without the crew backpack L1 gear (5,858 x 250 / 1000 = 1,464.5).
            for (int gearLevel = 0; gearLevel <= 1; gearLevel++)
            {
                GameWorld w = World((ulong)(600 + gearLevel));
                OpenHiring(w);
                w.Upgrades.SetLevel("crew.backpack", gearLevel);
                w.ApplyAllStats();
                RecruitmentService gen = Service(600);
                for (int n = 0; n <= 3; n++)
                {
                    Assert.AreEqual(n, w.Crew.Count);
                    for (int k = 1; k <= 6; k++)
                    {
                        Resume r = gen.Generate(100 * n + k, 0, 0.0, k);
                        w.Recruitment.Pending.Add(r);
                        // Hand: fee round(25000 x 1.04^n) plus the gear part, banker's rounding (26,464.5 -> 26,464; 28,504.5 -> 28,504).
                        long hand = gearLevel == 0 ? Fee[n] : (long)Math.Round(Fee[n] + 1464.5);
                        Assert.AreEqual(hand, w.CurrentHireCost, "panel price (CurrentHireCost), crew " + n + " gear " + gearLevel);
                        Assert.AreEqual(hand, w.HireCostOf(r), "charged price, stage " + k + " level " + r.level + " crew " + n);
                        Assert.AreEqual(hand, w.PreviewHire(r).CostCents, "preview price");
                        w.Recruitment.Pending.Remove(r);
                    }
                    // Hire one stage-k resume (k = n + 1) with exactly its price in the wallet: the wallet ends at 0.
                    Resume h = gen.Generate(1000 + n, 0, 0.0, n + 1);
                    w.Recruitment.Pending.Add(h);
                    long shownPrice = w.CurrentHireCost;
                    SetBalance(w, shownPrice + 7);
                    WorkerAgent a = n % 2 == 0 ? w.Hire(h) : w.Hire(h, null, shownPrice);
                    Assert.IsNotNull(a, "hire at the shown price");
                    Assert.AreEqual(7, Balance(w), "deducted exactly the shown price " + shownPrice);
                    Assert.AreEqual(HireRefusal.None, w.LastHireRefusal);
                }
            }
        }

        [Test]
        public void Qr07_LevelWeightedPriceFollowsTheDesignRuleAndIsChargedExactly()
        {
            // Design 5.2 with w = 1000 (test-only property): round(fee + gear + fee x Cum(L) / Cum(10)), Cum from level_xp.json.
            int[] levels = { 1, 10, 14, 19, 24, 59, 14, 1, 19, 33 };
            int[] crew = { 0, 0, 0, 0, 0, 0, 2, 2, 1, 3 };
            int[] gear = { 0, 0, 0, 0, 0, 0, 1, 1, 0, 1 };
            long[] hand = { 25000, 50000, 71897, 117414, 195862, 8698966, 79228, 28504, 122110, 574571 };
            RecruitmentService gen = Service(700);
            for (int i = 0; i < levels.Length; i++)
            {
                int L = levels[i];
                double exact = Fee[crew[i]] + gear[i] * 1464.5 + (L <= 1 ? 0.0 : Fee[crew[i]] * (double)CumulativeXp[L - 1] / CumulativeXp[9]);
                Assert.AreEqual(hand[i], (long)Math.Round(exact), "hand table row " + i);
                GameWorld w = World((ulong)(700 + i));
                OpenHiring(w);
                w.Upgrades.SetLevel("crew.backpack", gear[i]);
                w.ApplyAllStats();
                for (int n = 0; n < crew[i]; n++)
                {
                    HireLevelOne(w);
                }
                w.Recruitment.HireLevelCostWeightPermille = 1000;
                int stage = HandTier(L);
                Resume r = FindResume(gen, stage, L, 1 + 50 * i);
                w.Recruitment.Pending.Add(r);
                Assert.AreEqual(hand[i], w.HireCostOf(r), "price of Lv" + L + " at crew " + crew[i] + " gear " + gear[i]);
                Assert.AreEqual(hand[i], w.PreviewHire(r).CostCents, "preview = price");
                SetBalance(w, hand[i] + 3);
                Assert.IsNotNull(w.Hire(r, null, hand[i]), "hire at the shown price");
                Assert.AreEqual(3, Balance(w), "deducted exactly " + hand[i]);
            }
        }

        [Test]
        public void Qr08_HiredWorkerStartsAtTheResumeLevelWithNoXpOfItsOwn()
        {
            GameWorld w = World(808);
            OpenHiring(w);
            w.Upgrades.SetLevel("crew.mineRate", 2);
            w.ApplyAllStats();
            RecruitmentService gen = Service(808);
            int[] levels = { 1, 14, 24, 37, 45, 59 };
            for (int i = 0; i < levels.Length; i++)
            {
                int L = levels[i];
                Resume r = FindResume(gen, HandTier(L), L, 1 + 1000 * i);
                w.Recruitment.Pending.Add(r);
                HirePreview p = w.PreviewHire(r);
                w.Wallet.Earn(new BigInteger(w.HireCostOf(r)));
                WorkerAgent a = w.Hire(r);
                Assert.IsNotNull(a);
                Assert.AreEqual(L, a.Level, "Lv" + L + " level");
                Assert.AreEqual(L, a.StartLevel, "Lv" + L + " start level");
                Assert.AreEqual(0, a.XpMilli, "Lv" + L + " starts at 0 XP in its level");
                Assert.AreEqual(0, a.EarnedXpMilli, "Lv" + L + " has earned nothing yet");
                Assert.AreEqual(0, a.SoldGrams);
                Assert.AreEqual(HandTier(L), a.Tier, "Lv" + L + " tier");
                Assert.AreEqual(CumulativeXp[L - 1] * 1000L, w.Defs.Progression.CumulativeXpMilli(L), "the start level's base XP is Cum(L)");
                // Shown = real (spec 4, RC-4): every previewed number is the hired worker's.
                Assert.AreEqual(L, p.Level);
                Assert.AreEqual(HandTier(L), p.Tier);
                Assert.AreEqual(a.WalkSpeed, p.WalkSpeedMps);
                Assert.AreEqual(a.ClimbSpeed, p.ClimbSpeedMps);
                Assert.AreEqual(a.MineRate, p.MineRate);
                Assert.AreEqual(r.mineRate * 1.5f, a.MineRate, 1e-5f, "hand: crew.mineRate L2 = 1500 permille");
                Assert.AreEqual(r.moveKmh / 3.6f, a.WalkSpeed, 1e-5f);
                Assert.AreEqual(a.MaxStamina, p.MaxStamina);
                Assert.AreEqual(a.Backpack.CapacityGrams, p.BackpackGrams);
            }
            // The first sale counts as earned XP only (no start-level XP in the statistics, spec 3.4).
            WorkerAgent first = w.Crew.Workers[2];
            Assert.AreEqual(24, first.Level);
            SellCells(w, first, "Stone", 10);
            Assert.AreEqual(5400, first.EarnedXpMilli, "hand: 10 x 270 g x 2 XP/kg");
            Assert.AreEqual(5400, first.XpMilli);
        }

        // ------------------------------------------------------------------ unlocks

        [Test]
        public void Qr09_AnInServiceWorkersQualifiedSaleOpensTheStageExactlyOnce()
        {
            GameWorld w = World(909);
            OpenHiring(w);
            w.Recruitment.Tick(0.0, 1f, 0);
            Resume old = w.Recruitment.Pending[0];
            string oldJson = J(old);
            StageLog log = Watch(w);
            WorkerAgent a = GrownToTen(w);
            Assert.AreEqual(1, w.Recruitment.UnlockedStage, "soil (tier 1) never opens a stage");
            Assert.AreEqual(0, log.To.Count);
            w.Clock.SimTime = 777.25;
            SaleReceipt first = SellCells(w, a, "Stone", 1);
            Assert.AreEqual(1, first.CellsSold);
            Assert.AreEqual(2, w.Recruitment.UnlockedStage, "a Lv10 reached while employed, selling stone: stage 2");
            CollectionAssert.AreEqual(new[] { 1 }, log.From);
            CollectionAssert.AreEqual(new[] { 2 }, log.To);
            Assert.AreEqual(777.25, w.StageUnlockedAt(2), 1e-9, "unlock time = the qualified sale");
            Assert.AreEqual(777.25, w.Progression.TierFirstQualifiedAt[1], 1e-9);
            w.Clock.SimTime = 800.0;
            for (int i = 0; i < 3; i++)
            {
                SellCells(w, a, "Stone", 5);
            }
            Assert.AreEqual(2, w.Recruitment.UnlockedStage);
            Assert.AreEqual(1, log.To.Count, "a second sale of the same tier changes nothing");
            Assert.AreEqual(777.25, w.StageUnlockedAt(2), 1e-9);
            // The next arrival is stage 2; the waiting stage-1 resume is not changed retroactively.
            w.Tick(1f / 60f);
            Resume fresh = w.Recruitment.Pending[w.Recruitment.Pending.Count - 1];
            Assert.AreEqual(2, w.Recruitment.Pending.Count, "the unlock brings the next arrival forward (one arrival)");
            Assert.AreEqual(2, fresh.stage);
            Assert.That(fresh.level, Is.InRange(10, 19));
            Assert.AreEqual(oldJson, J(old), "old resumes stay as they were");
        }

        [Test]
        public void Qr10_PlayerSalesNeverOpenAStage()
        {
            GameWorld w = World(1010);
            OpenHiring(w);
            StageLog log = Watch(w);
            PlayerAgent p = w.Player;
            p.Backpack.CapacityGrams = long.MaxValue / 4;
            string[] ores = { "Stone", "Coal", "IronOre", "GoldOre", "Obsidian" };
            for (int i = 0; i < ores.Length; i++)
            {
                SaleReceipt r = SellCells(w, p, ores[i], 50);
                Assert.AreEqual(50, r.CellsSold, ores[i] + " sold");
                Assert.AreEqual(1, w.Recruitment.UnlockedStage, "the player's " + ores[i] + " sale opens nothing");
            }
            // A worker at Lv10 that has not sold stone yet: the player's stone still opens nothing.
            WorkerAgent a = GrownToTen(w);
            SellCells(w, p, "Stone", 50);
            SellCells(w, p, "Obsidian", 50);
            Assert.AreEqual(1, w.Recruitment.UnlockedStage);
            Assert.AreEqual(0, log.To.Count, "no StageUnlocked from any player sale");
            // Control in the same world: the worker's own stone sale does open stage 2.
            SellCells(w, a, "Stone", 1);
            Assert.AreEqual(2, w.Recruitment.UnlockedStage);
            Assert.AreEqual(1, log.To.Count);
        }

        [Test]
        public void Qr11_ApplicantLevelsAndLevelsHeldAtHireNeverOpenAStage()
        {
            GameWorld w = World(1111);
            OpenHiring(w);
            StageLog log = Watch(w);
            RecruitmentService gen = Service(1111);
            // Unhired high-level applicants waiting through many intervals.
            for (int i = 0; i < 11; i++)
            {
                w.Recruitment.Pending.Add(gen.Generate(500 + i, 0, 0.0, 6));
            }
            for (int i = 0; i < 40; i++)
            {
                w.Recruitment.Tick(i * Interval, 1f, 0);
            }
            Assert.AreEqual(1, w.Recruitment.UnlockedStage, "waiting Lv50+ applicants open nothing");
            // Hired at Lv10..19 and Lv50..59: their own tier was theirs at hire, not reached while employed.
            Resume two = FindResume(gen, 2, 15, 2000);
            Resume six = FindResume(gen, 6, 55, 4000);
            w.Recruitment.Pending.Add(two);
            w.Recruitment.Pending.Add(six);
            w.Wallet.Earn(new BigInteger(10000000));
            WorkerAgent a = w.Hire(two);
            WorkerAgent b = w.Hire(six);
            Assert.IsNotNull(a);
            Assert.IsNotNull(b);
            SellCells(w, a, "Stone", 200);
            SellCells(w, b, "Obsidian", 200);
            SellCells(w, b, "GoldOre", 200);
            SellCells(w, b, "Stone", 200);
            Assert.AreEqual(1, w.Recruitment.UnlockedStage, "a level held at hire does not open its stage");
            // A Lv1 hire: soil opens nothing; stone forced into a Lv9 bag opens nothing (Lv10 not reached before the sale).
            WorkerAgent c = HireLevelOne(w);
            SellCells(w, c, "Soil", 8067);
            Assert.AreEqual(9, c.Level, "hand: 8,067 x 150 = 1,210,050 mXP >= Cum(9) 1,210 XP");
            Assert.AreEqual(50, c.XpMilli);
            SellCells(w, c, "Stone", 1);
            Assert.AreEqual(9, c.Level, "hand: +540 mXP stays below Req(9) 240 XP");
            Assert.AreEqual(590, c.XpMilli);
            Assert.AreEqual(1, w.Recruitment.UnlockedStage, "stone sold below Lv10 opens nothing");
            Assert.AreEqual(0, log.To.Count, "no StageUnlocked at all");
        }

        [Test]
        public void Qr12_MigratedWorkersNeverOpenAStageFromTheirLegacyLevel()
        {
            string json = TestWorlds.Read("Tests/EditMode/Fixtures/save_legacy_v1.json");
            // The old crew worked 450 m down: the depth floor (D11 F-2) migrates them at the strata's level, without XP.
            string deep = Regex.Replace(json, "\"maxMinedDepthCells\":\\d+", "\"maxMinedDepthCells\":45000");
            Assert.AreNotEqual(json, deep, "fixture edited");
            GameWorld w = LoadJson(deep);
            Assert.AreEqual(1, w.Recruitment.UnlockedStage, "a migration proves no stage (D9 N3)");
            Assert.AreEqual(3, w.Crew.Workers.Count);
            StageLog log = Watch(w);
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                Assert.GreaterOrEqual(a.StartLevel, 30, "precondition: migrated at the legacy level");
                Assert.AreEqual(a.StartLevel, a.Level);
                a.Backpack.CapacityGrams = long.MaxValue / 4;
                SellCells(w, a, "Stone", 100);
                SellCells(w, a, "Coal", 100);
                SellCells(w, a, "IronOre", 100);
            }
            Assert.AreEqual(1, w.Recruitment.UnlockedStage, "legacy-floor sales open nothing");
            Assert.AreEqual(0, log.To.Count);
            for (int t = 0; t < w.Progression.TierFirstQualifiedAt.Length; t++)
            {
                Assert.Less(w.Progression.TierFirstQualifiedAt[t], 0.0, "no qualified-sale marker for tier " + (t + 1));
            }
            // The save written after these sales still loads at stage 1.
            Assert.AreEqual(1, LoadJson(Json(w)).Recruitment.UnlockedStage);
        }

        [Test]
        public void Qr13_TheUnlockedStageNeverGoesDown()
        {
            GameWorld w = World(1313);
            OpenHiring(w);
            StageLog log = Watch(w);
            WorkerAgent a = GrownToTwenty(w);
            w.Clock.SimTime = 2000.0;
            SellCells(w, a, "Coal", 1);
            Assert.AreEqual(3, w.Recruitment.UnlockedStage, "Lv20 reached while employed, coal sold: stage 3 (stage 2 skipped)");
            CollectionAssert.AreEqual(new[] { 3 }, log.To);
            CollectionAssert.AreEqual(new[] { 1 }, log.From);
            w.Clock.SimTime = 2100.0;
            SellCells(w, a, "Stone", 1);
            Assert.AreEqual(3, w.Recruitment.UnlockedStage, "a lower tier's first qualified sale never lowers the stage");
            Assert.IsFalse(w.Recruitment.RaiseStage(1, 2200.0));
            Assert.IsFalse(w.Recruitment.RaiseStage(2, 2200.0));
            Assert.IsFalse(w.Recruitment.RaiseStage(3, 2200.0));
            Assert.AreEqual(3, w.Recruitment.UnlockedStage);
            Assert.AreEqual(1, log.To.Count, "one event for the whole climb");
            Assert.AreEqual(2000.0, w.StageUnlockedAt(2), 1e-9, "stage 2 opened with stage 3");
            Assert.AreEqual(2000.0, w.StageUnlockedAt(3), 1e-9);
            string saved = Json(w);
            StringAssert.Contains("\"recruitStage\":3", saved);
            Assert.AreEqual(3, LoadJson(saved).Recruitment.UnlockedStage);
            // A save that lost its stage (or holds a lower one) is raised to what the markers prove; a higher saved stage stays.
            Assert.AreEqual(3, LoadJson(saved.Replace("\"recruitStage\":3", "\"recruitStage\":1")).Recruitment.UnlockedStage);
            Assert.AreEqual(3, LoadJson(saved.Replace("\"recruitStage\":3", "\"recruitStage\":0")).Recruitment.UnlockedStage);
            Assert.AreEqual(5, LoadJson(saved.Replace("\"recruitStage\":3", "\"recruitStage\":5")).Recruitment.UnlockedStage);
            Assert.AreEqual(6, LoadJson(saved.Replace("\"recruitStage\":3", "\"recruitStage\":9")).Recruitment.UnlockedStage);
            GameWorld b = LoadJson(saved);
            StageLog after = Watch(b);
            WorkerAgent back = ById(b, a.Id);
            SellCells(b, back, "Coal", 3);
            SellCells(b, back, "Stone", 3);
            Assert.AreEqual(3, b.Recruitment.UnlockedStage);
            Assert.AreEqual(0, after.To.Count, "after a load the same tiers open nothing again");
        }

        // ------------------------------------------------------------------ queue

        [Test]
        public void Qr14_AFullQueueOfUnseenResumesStopsStaticallyAndLosesNothing()
        {
            RecruitmentService s = FullUnseenQueue(1414);
            int[] serials = Serials(s);
            int arrived = 0;
            int evicted = 0;
            int blockedOn = 0;
            int blockedOff = 0;
            s.ResumeArrived += r => arrived++;
            s.ResumeEvicted += r => evicted++;
            s.BlockedChanged += on =>
            {
                if (on)
                {
                    blockedOn++;
                }
                else
                {
                    blockedOff++;
                }
            };
            for (int i = 0; i <= 50 * 60; i++)
            {
                s.Tick(3600.0 + i * 5.0, 1f, 0);
                if (s.NextResumeAt != 3600.0 || s.Pending.Count != QueueMax)
                {
                    Assert.Fail("step " + i + ": the stopped queue changed (next " + s.NextResumeAt + ", count " + s.Pending.Count + ")");
                }
            }
            Assert.AreEqual(0, evicted, "an unseen resume is never pushed out (D9 N10)");
            Assert.AreEqual(0, arrived, "no arrival while nothing may leave");
            CollectionAssert.AreEqual(serials, Serials(s));
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
            Assert.IsTrue(s.Blocked);
            Assert.AreEqual(1, blockedOn, "the stop is announced once, then stays still");
            Assert.AreEqual(0, blockedOff);
            Assert.AreEqual(QueueMax, s.UnseenCount());
            Assert.IsNull(s.EvictionCandidate());
            // Kept and seen resumes are no candidates either.
            for (int i = 0; i < s.Pending.Count; i++)
            {
                s.Pending[i].onHold = true;
                Assert.IsTrue(s.MarkSeen(s.Pending[i]));
            }
            for (int i = 0; i < 100; i++)
            {
                s.Tick(20000.0 + i * Interval, 1f, 0);
            }
            Assert.AreEqual(0, evicted, "all kept: nothing leaves");
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
        }

        [Test]
        public void Qr15_EvictionTakesOnlyTheLowestStageOldestSeenUnkeptResume()
        {
            RecruitmentService s = Service(1515);
            s.Unlock(0.0);
            // New arrivals get serials 101.. so they never share a serial with the hand-built queue.
            s.Serial = 100;
            // serial, stage, receivedAt, seen, kept (hand-built queue of 12).
            int[] stage = { 2, 1, 1, 1, 1, 3, 2, 2, 2, 2, 2, 2 };
            double[] at = { 10, 20, 30, 60, 50, 5, 70, 80, 90, 100, 110, 120 };
            bool[] seen = { true, true, false, true, true, true, false, false, false, false, false, false };
            bool[] kept = { false, true, false, false, false, false, false, false, false, false, false, false };
            for (int i = 0; i < QueueMax; i++)
            {
                s.Pending.Add(s.Generate(i + 1, 0, at[i], stage[i]));
            }
            for (int i = 0; i < QueueMax; i++)
            {
                if (seen[i])
                {
                    Assert.IsTrue(s.MarkSeen(s.Pending[i]));
                }
                s.Pending[i].onHold = kept[i];
            }
            Assert.IsFalse(s.MarkSeen(s.Pending[0]), "marking twice is a no-op");
            Assert.AreEqual(7, s.UnseenCount());
            List<int> gone = new List<int>();
            int arrived = 0;
            s.ResumeEvicted += r => gone.Add(r.serial);
            s.ResumeArrived += r => arrived++;
            // Hand order: stage 1 first (serial 5 at t50, then serial 4 at t60; 2 kept, 3 unseen), then stage 2 (serial 1),
            // then stage 3 (serial 6, the oldest of all but the highest stage). Then nothing is seen and unkept: stop.
            int[] expected = { 5, 4, 1, 6 };
            double t = 1000.0;
            s.NextResumeAt = t;
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(ResumeQueueState.FullEvictable, s.QueueState(), "before eviction " + i);
                Assert.AreEqual(expected[i], s.EvictionCandidate().serial, "candidate " + i);
                s.Tick(t, 1f, 0);
                Assert.AreEqual(i + 1, gone.Count, "one eviction per arrival");
                Assert.AreEqual(expected[i], gone[i], "eviction " + i);
                Assert.AreEqual(i + 1, arrived);
                Assert.AreEqual(QueueMax, s.Pending.Count);
                Assert.AreEqual(t + Interval, s.NextResumeAt, 1e-9);
                Assert.AreEqual(i + 1, s.EvictedSinceAck);
                s.Tick(t + Interval - 1.0, 1f, 0);
                Assert.AreEqual(i + 1, gone.Count, "nothing before the next interval");
                t += Interval;
            }
            s.Tick(t, 1f, 0);
            Assert.AreEqual(expected.Length, gone.Count, "nothing seen and unkept is left: no eviction");
            Assert.AreEqual(expected.Length, arrived, "and no arrival");
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
            Assert.IsNotNull(BySerial(s, 2), "the kept resume stays");
            Assert.IsNotNull(BySerial(s, 3), "the unseen resume stays");
            s.AcknowledgeEvictions();
            Assert.AreEqual(0, s.EvictedSinceAck);
            // Un-keeping a seen resume frees a place now (design 8.2): the due arrival pushes it out at the next tick.
            BySerial(s, 2).onHold = false;
            s.Tick(t + 1.0, 1f, 0);
            Assert.AreEqual(2, gone[gone.Count - 1], "the un-kept seen resume leaves");
            Assert.AreEqual(t + 1.0 + Interval, s.NextResumeAt, 1e-9);
            // A rejection frees a place: the next due arrival comes without an eviction.
            int before = gone.Count;
            s.Remove(BySerial(s, 3));
            s.Tick(t + 1.0 + Interval, 1f, 0);
            Assert.AreEqual(before, gone.Count, "a free place: no eviction");
            Assert.AreEqual(QueueMax, s.Pending.Count);
        }

        [Test]
        public void Qr16_LookingAtAResumeInAStoppedQueueKeepsItOneMoreInterval()
        {
            RecruitmentService s = FullUnseenQueue(1616);
            s.Tick(3600.0, 1f, 0);
            Assert.IsTrue(s.Blocked, "stopped");
            List<int> gone = new List<int>();
            s.ResumeEvicted += r => gone.Add(r.serial);
            Resume looked = BySerial(s, 7);
            Assert.IsTrue(s.MarkSeen(looked));
            Assert.AreEqual(ResumeQueueState.FullEvictable, s.QueueState());
            s.Tick(3700.0, 1f, 0);
            Assert.AreEqual(0, gone.Count, "critique M1 (a): seen in a stopped queue, it is not pushed out at once");
            Assert.AreEqual(3700.0 + Interval, s.NextResumeAt, 1e-9);
            Assert.IsFalse(s.Blocked);
            s.Tick(3999.0, 1f, 0);
            Assert.AreEqual(0, gone.Count);
            s.Tick(4000.0, 1f, 0);
            CollectionAssert.AreEqual(new[] { 7 }, gone, "one interval later it makes room");
            Assert.AreEqual(QueueMax, s.Pending.Count);
        }

        [Test]
        public void Qr17_HoldDefersTheFullQueueAndReleaseProcessesExactlyOne()
        {
            RecruitmentService s = FullUnseenQueue(1717);
            Assert.IsTrue(s.MarkSeen(BySerial(s, 1)));
            Assert.IsTrue(s.MarkSeen(BySerial(s, 2)));
            int[] serials = Serials(s);
            List<int> gone = new List<int>();
            int arrived = 0;
            s.ResumeEvicted += r => gone.Add(r.serial);
            s.ResumeArrived += r => arrived++;
            // The sheet stays open for three intervals (UI renews the lease every frame, 0.5 s here).
            double t = 3600.0;
            for (; t < 3600.0 + 3 * Interval; t += 0.5)
            {
                s.HoldArrivals(t);
                s.Tick(t, 1f, 0);
            }
            Assert.AreEqual(0, gone.Count, "no eviction while held");
            Assert.AreEqual(0, arrived, "no arrival into a full held queue");
            CollectionAssert.AreEqual(serials, Serials(s), "the open sheet keeps its list");
            Assert.LessOrEqual(s.NextResumeAt, 3600.0, "the arrival waits at 00:00");
            Assert.IsFalse(s.Blocked, "held is not stopped (a candidate exists)");
            s.ReleaseArrivals();
            s.Tick(t, 1f, 0);
            CollectionAssert.AreEqual(new[] { 1 }, gone, "release: exactly one eviction (the oldest seen)");
            Assert.AreEqual(1, arrived, "and exactly one arrival, not one per missed interval");
            Assert.AreEqual(t + Interval, s.NextResumeAt, 1e-9);
            for (double u = t + 0.5; u < t + Interval; u += 0.5)
            {
                s.Tick(u, 1f, 0);
            }
            Assert.AreEqual(1, gone.Count, "nothing more until the next interval");
            Assert.AreEqual(1, arrived);
            // A missed release ends by itself: one renewal at t0 holds through t0 + 2 s, not after.
            double t0 = t + Interval;
            s.HoldArrivals(t0);
            s.Tick(t0, 1f, 0);
            s.Tick(t0 + 1.0, 1f, 0);
            s.Tick(t0 + 2.0, 1f, 0);
            Assert.AreEqual(1, gone.Count, "held through the 2 s lease");
            s.Tick(t0 + 2.01, 1f, 0);
            CollectionAssert.AreEqual(new[] { 1, 2 }, gone, "the lease ran out: the due arrival is processed");
            Assert.AreEqual(2, arrived);
            // Unseen-only full queue: a release does not push out anything either.
            Assert.IsNull(s.EvictionCandidate());
            double t1 = t0 + 2.01 + Interval;
            s.HoldArrivals(t1);
            s.Tick(t1, 1f, 0);
            s.ReleaseArrivals();
            s.Tick(t1 + 0.1, 1f, 0);
            Assert.AreEqual(2, gone.Count);
            Assert.AreEqual(ResumeQueueState.Stopped, s.QueueState());
            // Below 12 the hold does not stop arrivals (storyboard: only 12/12 is held).
            s.Remove(s.Pending[0]);
            s.HoldArrivals(t1 + 0.2);
            s.Tick(t1 + 0.2, 1f, 0);
            Assert.AreEqual(3, arrived, "a free place still fills while the sheet is open");
            Assert.AreEqual(QueueMax, s.Pending.Count);
        }

        // ------------------------------------------------------------------ saves

        [Test]
        public void Qr18_LegacyResumesReadAsLevelOneAndAreNeverRerolled()
        {
            string json = TestWorlds.Read("Tests/EditMode/Fixtures/save_legacy_v1.json");
            // Fixture written before levels: no resume level/stage/seen, no recruit stage ("level" there is an upgrade level).
            StringAssert.DoesNotContain("\"onHold\":false,\"level\"", json, "fixture resumes have no level");
            StringAssert.DoesNotContain("\"stage\"", json);
            StringAssert.DoesNotContain("\"seen\"", json);
            StringAssert.DoesNotContain("\"recruitStage\"", json);
            GameWorld w = LoadJson(json);
            Assert.AreEqual(1, w.Recruitment.Pending.Count);
            Resume r = w.Recruitment.Pending[0];
            Assert.AreEqual(4, r.serial);
            Assert.AreEqual(0, r.level, "stored as written (0)");
            Assert.AreEqual(0, r.stage);
            Assert.IsFalse(r.seen, "legacy = unseen (never pushed out)");
            Assert.AreEqual(1, r.Level, "reads as Lv1, what the old build hired");
            Assert.AreEqual(1, r.Stage);
            Assert.AreEqual(1f, r.mineRate);
            Assert.AreEqual(4f, r.moveKmh);
            Assert.AreEqual(100f, r.maxStamina);
            Assert.AreEqual(1500.0, r.receivedAt, 1e-9);
            Assert.AreEqual(w.CurrentHireCost, w.HireCostOf(r));
            string j1 = Json(w);
            StringAssert.Contains("\"serial\":4,\"surname\":1,\"givenName\":2,\"age\":38,\"variant\":3,\"hue\":0.10000000149011612,\"school\":1,\"major\":1,\"hobby\":1,\"skill\":1,\"family\":1,\"previousJob\":1,\"motivation\":1,\"mineRate\":1.0,\"moveKmh\":4.0,\"maxStamina\":100.0,\"receivedAt\":1500.0,\"onHold\":false,\"level\":0,\"stage\":0,\"seen\":false", j1, "the legacy resume is written back as it was (0 = legacy)");
            GameWorld b = LoadJson(j1);
            Assert.AreEqual(J(r), J(b.Recruitment.Pending[0]), "and read back again unchanged");
            Assert.AreEqual(NoTime(j1), NoTime(Json(b)));
            // The next arrival (due 1900) is a stage-1 Lv1 resume; hiring the legacy one gives Lv1.
            b.Recruitment.Tick(1900.0, 1f, 0);
            Assert.AreEqual(5, b.Recruitment.Pending[1].serial);
            Assert.AreEqual(1, b.Recruitment.Pending[1].level);
            b.Wallet.Earn(new BigInteger(10000000));
            WorkerAgent a = b.Hire(b.Recruitment.Pending[0]);
            Assert.IsNotNull(a);
            Assert.AreEqual(1, a.Level);
            Assert.AreEqual(1, a.StartLevel);
        }

        [Test]
        public void Qr19_SaveLoadTwiceIsIdentical()
        {
            GameWorld w = World(1919);
            OpenHiring(w);
            WorkerAgent a = GrownToTen(w);
            w.Clock.SimTime = 50.0;
            SellCells(w, a, "Stone", 2);
            Assert.AreEqual(2, w.Recruitment.UnlockedStage);
            for (int i = 0; i < QueueMax; i++)
            {
                w.Recruitment.Tick(60.0 + i * Interval, 1f, 0);
            }
            Assert.AreEqual(QueueMax, w.Recruitment.Pending.Count);
            w.Recruitment.MarkSeen(w.Recruitment.Pending[0]);
            w.Recruitment.MarkSeen(w.Recruitment.Pending[3]);
            w.Recruitment.MarkSeen(w.Recruitment.Pending[5]);
            w.Recruitment.Pending[3].onHold = true;
            w.Recruitment.Tick(60.0 + QueueMax * Interval, 1f, 0);
            Assert.AreEqual(1, w.Recruitment.EvictedSinceAck, "one seen unkept resume made room");
            Resume hired = FindResume(Service(1919), 3, 25, 3000);
            w.Recruitment.Pending.Add(hired);
            w.Wallet.Earn(new BigInteger(10000000));
            WorkerAgent b = w.Hire(hired);
            Assert.IsNotNull(b);
            string j1 = Json(w);
            StringAssert.Contains("\"recruitStage\":2", j1);
            StringAssert.Contains("\"resumeEvictedSinceAck\":1", j1);
            GameWorld w2 = LoadJson(j1);
            string j2 = Json(w2);
            GameWorld w3 = LoadJson(j2);
            string j3 = Json(w3);
            Assert.AreEqual(NoTime(j1), NoTime(j2), "save -> load -> save is the same file");
            Assert.AreEqual(NoTime(j2), NoTime(j3), "and once more");
            Assert.AreEqual(2, w3.Recruitment.UnlockedStage);
            Assert.AreEqual(1, w3.Recruitment.EvictedSinceAck);
            Assert.AreEqual(w.Recruitment.UnseenCount(), w3.Recruitment.UnseenCount());
            Assert.AreEqual(w.Recruitment.NextResumeAt, w3.Recruitment.NextResumeAt, 1e-9);
            Assert.AreEqual(w.Recruitment.Serial, w3.Recruitment.Serial);
            for (int i = 0; i < w.Recruitment.Pending.Count; i++)
            {
                Assert.AreEqual(J(w.Recruitment.Pending[i]), J(w3.Recruitment.Pending[i]), "resume " + i);
            }
            WorkerAgent b3 = ById(w3, b.Id);
            Assert.AreEqual(25, b3.Level);
            Assert.AreEqual(25, b3.StartLevel);
            WorkerAgent a3 = ById(w3, a.Id);
            Assert.AreEqual(1, a3.StartLevel);
            Assert.AreEqual(10, a3.Level);
            // The loaded game goes on identically: the next arrival matches the never-saved world's.
            w.Recruitment.Tick(w.Recruitment.NextResumeAt, 1f, 0);
            w3.Recruitment.Tick(w3.Recruitment.NextResumeAt, 1f, 0);
            Assert.AreEqual(J(w.Recruitment.Pending[w.Recruitment.Pending.Count - 1]), J(w3.Recruitment.Pending[w3.Recruitment.Pending.Count - 1]));
        }

        // ------------------------------------------------------------------ performance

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
        public void Qr20_PerStepAndPerQueryPathsAllocateNothing()
        {
            RecruitmentService idle = Service(2020);
            idle.Unlock(0.0);
            idle.Tick(0.0, 1f, 0);
            RecruitmentService stopped = FullUnseenQueue(2021);
            stopped.Tick(3600.0, 1f, 0);
            RecruitmentService held = FullUnseenQueue(2022);
            held.MarkSeen(held.Pending[0]);
            Resume seenOne = held.Pending[0];
            GameWorld w = World(2023);
            OpenHiring(w);
            Resume r = Service(2023).Generate(1, 0, 0.0, 3);
            w.Recruitment.Pending.Add(r);
            WorkerAgent worker = GrownToTen(w);
            PlayerAgent player = w.Player;
            player.Backpack.CapacityGrams = long.MaxValue / 4;
            SellCells(w, worker, "Stone", 1);
            Assert.AreEqual(2, w.Recruitment.UnlockedStage);
            byte stone = w.Defs.Materials.IdOf("Stone");
            long mass = w.Defs.Materials.Get(stone).MassGrams;
            double now = 3600.0;
            Action tickIdle = () =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    idle.Tick(1.0 + i * 0.001, 1f, 0);
                }
            };
            Action tickStopped = () =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    stopped.Tick(3600.0 + i * 0.01, 1f, 0);
                }
            };
            Action tickHeld = () =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    now += 0.01;
                    held.HoldArrivals(now);
                    held.Tick(now, 1f, 0);
                }
            };
            Action queries = () =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    held.UnseenCount();
                    held.QueueState();
                    held.EvictionCandidate();
                    held.ArrivalsHeld(now);
                    held.MarkSeen(seenOne);
                    held.RaiseStage(1, now);
                    w.HireCostOf(r);
                    w.PreviewHire(r);
                }
            };
            Action workerSale = () => w.SellBackpack(worker, null);
            Action playerSale = () => w.SellBackpack(player, null);
            object[] holder = new object[1];
            Action control = () => holder[0] = new byte[4096];
            for (int i = 0; i < 50; i++)
            {
                tickIdle();
                tickStopped();
                tickHeld();
                queries();
                worker.Backpack.Add(stone, 3, mass);
                workerSale();
                player.Backpack.Add(stone, 3, mass);
                playerSale();
            }
            Assert.AreEqual(QueueMax, held.Pending.Count, "precondition: still held, nothing left");
            int ctl = GcSamples(control);
            if (ctl < 1)
            {
                Assert.Inconclusive("GC.Alloc recorder saw no control allocation: the measurement does not work here");
            }
            int idleN = GcSamples(tickIdle);
            int stoppedN = GcSamples(tickStopped);
            int heldN = GcSamples(tickHeld);
            int queryN = GcSamples(queries);
            w.Recruitment.HireLevelCostWeightPermille = 1000;
            int weightedN = GcSamples(queries);
            worker.Backpack.Add(stone, 3, mass);
            int workerN = GcSamples(workerSale);
            player.Backpack.Add(stone, 3, mass);
            int playerN = GcSamples(playerSale);
            TestContext.WriteLine("[QA-GC] samples: control=" + ctl + " idle Tick x10000=" + idleN + " stopped Tick x10000=" + stoppedN + " held Tick x10000=" + heldN + " queries x10000=" + queryN + " (w=1000: " + weightedN + ") worker stone sale=" + workerN + " player stone sale=" + playerN);
            Assert.AreEqual(0, idleN, "idle Tick");
            Assert.AreEqual(0, stoppedN, "stopped Tick");
            Assert.AreEqual(0, heldN, "held Tick");
            Assert.AreEqual(0, queryN, "UI queries, RaiseStage no-op, MarkSeen no-op, HireCostOf, PreviewHire");
            Assert.AreEqual(0, weightedN, "the same with the level weight on");
            Assert.AreEqual(playerN, workerN, "the stage hook adds nothing to a worker sale (the player sale has no hook)");
        }
    }

    /// <summary>QA diagnostics for WP3 (explicit: run by name only). They print what happens, they do not judge.</summary>
    public class RecruitQaDiag
    {
        private const double Interval = 300.0;

        private static GameWorld StoppedWorld(ulong seed)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(seed);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.ApplyAllStats();
            for (int i = 0; i < 12; i++)
            {
                w.Recruitment.Tick(i * Interval, 1f, 0);
            }
            w.Recruitment.Tick(3600.0, 1f, 0);
            return w;
        }

        private static bool HasSerial(GameWorld w, int serial)
        {
            for (int i = 0; i < w.Recruitment.Pending.Count; i++)
            {
                if (w.Recruitment.Pending[i].serial == serial)
                { return true; }
            }
            return false;
        }

        [Test, Explicit]
        public void DiagSeenWhileStoppedAcrossALoad()
        {
            // Critique M1 (a): a resume looked at in a stopped queue stays one more interval. Does a load in between keep that?
            GameWorld w = StoppedWorld(2424);
            Resume x = w.Recruitment.Pending[6];
            int serial = x.serial;
            bool blocked = w.Recruitment.Blocked;
            w.Recruitment.MarkSeen(x);
            string json = JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave()));
            w.Recruitment.Tick(3700.0, 1f, 0);
            bool stayedNoLoad = HasSerial(w, serial);
            double nextNoLoad = w.Recruitment.NextResumeAt;
            SaveData d = JsonUtility.FromJson<SaveData>(json);
            GameWorld b = TestWorlds.NewWithoutCaves((ulong)d.seed);
            SaveSystem.Apply(b, d);
            b.Recruitment.Tick(3700.0, 1f, 0);
            bool stayedAfterLoad = HasSerial(b, serial);
            double nextAfterLoad = b.Recruitment.NextResumeAt;
            TestContext.WriteLine("[QA-DIAG] stopped=" + blocked + " seen serial " + serial + " | no load: stays=" + stayedNoLoad + " next=" + nextNoLoad + " | save+load before the tick: stays=" + stayedAfterLoad + " next=" + nextAfterLoad + " evictedSinceAck=" + b.Recruitment.EvictedSinceAck);
        }

        [Test, Explicit]
        public void DiagDismissedWorkersLastSaleOpensTheStage()
        {
            // A worker that reached Lv10 while employed is dismissed with stone in its bag: does its farewell sale open stage 2?
            GameWorld w = TestWorlds.NewWithoutCaves(2626);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.ApplyAllStats();
            Resume r = w.Recruitment.Generate(900, 0, 0.0, 1);
            w.Recruitment.Pending.Add(r);
            w.Wallet.Earn(new System.Numerics.BigInteger(1000000));
            WorkerAgent a = w.Hire(r);
            byte soil = w.Defs.Materials.IdOf("Soil");
            byte stone = w.Defs.Materials.IdOf("Stone");
            a.Backpack.Add(soil, 9667, w.Defs.Materials.Get(soil).MassGrams);
            w.SellBackpack(a, null);
            a.Backpack.Add(stone, 2, w.Defs.Materials.Get(stone).MassGrams);
            w.Crew.Dismiss(a);
            int crewBefore = w.Crew.Count;
            for (int i = 0; i < 60 * 120 && w.Crew.Count == crewBefore; i++)
            {
                w.Tick(1f / 60f);
            }
            TestContext.WriteLine("[QA-DIAG] level=" + a.Level + " start=" + a.StartLevel + " dismissing=" + a.Dismissing + " left=" + (w.Crew.Count < crewBefore) + " bag empty=" + a.Backpack.IsEmpty + " stage=" + w.Recruitment.UnlockedStage);
        }
    }
}
