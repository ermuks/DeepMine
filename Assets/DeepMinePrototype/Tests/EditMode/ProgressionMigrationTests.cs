using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    /// <summary>
    /// WP2a save schema and the migration of saves written before worker levels (D9 N3 policy (b)): every old worker
    /// starts at the level of the highest tier the old crew could mine, without invented XP, once. IDs (M01, ...) are the
    /// rows of Logs/Overhaul_v5/design/wp2a_progression.md section 10.3. The legacy fixture is synthetic: it copies only the
    /// key set of a real save written by the current release (no economy, automation, caves, bridges or oil keys; 18 keys
    /// per worker), never its values.
    /// </summary>
    [SpecData]
    public class ProgressionMigrationTests
    {
        private const string WorkerFields = ",\"level\":-?\\d+,\"xpMilli\":-?\\d+,\"startLevel\":-?\\d+,\"earnedXpMilli\":-?\\d+,\"soldGrams\":-?\\d+";

        private static string Fixture()
        {
            return TestWorlds.Read("Tests/EditMode/Fixtures/save_legacy_v1.json");
        }

        private static string Json(GameWorld w)
        {
            return JsonUtility.ToJson(SaveSystem.Capture(w, new SettingsSave()));
        }

        private static GameWorld Load(SaveData d, bool caves)
        {
            GameWorld b = caves ? TestWorlds.New((ulong)d.seed) : TestWorlds.NewWithoutCaves((ulong)d.seed);
            SaveSystem.Apply(b, d);
            return b;
        }

        private static GameWorld Load(string json, bool caves)
        {
            return Load(JsonUtility.FromJson<SaveData>(json), caves);
        }

        /// <summary>What the same save looks like written before levels: no schema, no markers, no worker level fields.</summary>
        private static string StripProgression(string json, int workers)
        {
            Assert.AreEqual(workers, Regex.Matches(json, WorkerFields).Count, "every worker has its level fields");
            string s = Regex.Replace(json, WorkerFields, "");
            s = Regex.Replace(s, "\"progression\":\\d+,", "");
            s = Regex.Replace(s, "\"tierFirstSoldAt\":\\[[^\\]]*\\],", "");
            s = Regex.Replace(s, "\"tierFirstQualifiedAt\":\\[[^\\]]*\\],", "");
            Assert.IsFalse(s.Contains("\"progression\""));
            Assert.IsFalse(s.Contains("startLevel"));
            Assert.IsFalse(s.Contains("tierFirst"));
            return s;
        }

        private static GameWorld LegacyCrewWorld(ulong seed, int workers)
        {
            GameWorld a = TestWorlds.NewWithoutCaves(seed);
            for (int i = 0; i < workers; i++)
            {
                // Levels here are arbitrary: the stripped save no longer has them.
                DebugWorldTools.SpawnWorker(a, 4.0 + i * 0.4, 0.0, 1 + i * 7);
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

        private static void AssertMigrated(GameWorld b, int level)
        {
            Assert.Greater(b.Crew.Workers.Count, 0);
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                WorkerAgent a = b.Crew.Workers[i];
                string who = "worker " + a.Id;
                Assert.AreEqual(level, a.Level, who);
                Assert.AreEqual(level, a.StartLevel, who + " starts where it was migrated");
                Assert.AreEqual(0L, a.XpMilli, who + ": no XP invented");
                Assert.AreEqual(0L, a.EarnedXpMilli, who);
                Assert.AreEqual(0L, a.SoldGrams, who);
                Assert.AreEqual(b.Defs.Progression.TierOfLevel(level), (int)a.Tier, who);
            }
        }

        // ------------------------------------------------------------------ legacy fixture (H3)

        [Test]
        public void FixtureLoadsAsALegacyCrew()
        {
            string json = Fixture();
            Assert.IsFalse(json.Contains("\"progression\""), "the fixture is a save from before levels");
            Assert.IsFalse(json.Contains("buildSiteId"), "and from before construction sites and areas (18 worker keys)");
            GameWorld b = Load(json, true);
            Assert.AreEqual(0, ProgressionMigration.LastFromSchema);
            Assert.AreEqual(3, ProgressionMigration.LastLegacyPower, "crew.power absent = power 3, pickaxe");
            Assert.AreEqual(150L, ProgressionMigration.LastDeepestCells);
            Assert.AreEqual(20, ProgressionMigration.LastStartLevel);
            Assert.AreEqual(3, b.Crew.Workers.Count);
            AssertMigrated(b, 20);
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                WorkerAgent a = b.Crew.Workers[i];
                // List elements missing these keys must keep their -1 defaults (CRS-08 / I-8), or a worker would be tied
                // to site 0 or area 0.
                Assert.AreEqual(-1, a.AreaId, "worker " + a.Id);
                Assert.AreEqual(-1, a.PendingAreaId, "worker " + a.Id);
                Assert.AreEqual(-1.0, a.TripStartAt, "worker " + a.Id);
            }
            Assert.IsTrue(b.Recruitment.Unlocked);
            Assert.AreEqual(1, b.Recruitment.Pending.Count);
            Assert.AreEqual(4, b.Recruitment.Pending[0].serial);
            Assert.AreEqual(3, b.Recruitment.HiredCount);
            Assert.AreEqual(4, b.Recruitment.Serial);
            Assert.GreaterOrEqual(b.Crew.NextId, 1003);
            Assert.AreEqual(new System.Numerics.BigInteger(123456), b.Wallet.BalanceCents);
            Assert.AreEqual(1, b.Upgrades.Level("crew.recruit"));
            Assert.AreEqual(2, b.Upgrades.Level("crew.mineRate"));
            Assert.AreEqual(1, b.Upgrades.Level("player.backpack"));
            Assert.AreEqual(3, b.Progression.CountEligible(3));
            Assert.AreEqual(0, b.Progression.CountEligible(4));
        }

        [Test]
        public void FixtureMigrationIsIdempotent()
        {
            GameWorld b1 = Load(Fixture(), true);
            GameWorld b2 = Load(Fixture(), true);
            Assert.AreEqual(b1.Crew.Workers.Count, b2.Crew.Workers.Count);
            for (int i = 0; i < b1.Crew.Workers.Count; i++)
            {
                Assert.AreEqual(b1.Crew.Workers[i].Level, b2.Crew.Workers[i].Level);
            }
            string resaved = Json(b1);
            Assert.IsTrue(resaved.Contains("\"progression\":1"));
            GameWorld b3 = Load(resaved, true);
            Assert.AreEqual(1, ProgressionMigration.LastFromSchema, "the second load reads the stored levels");
            AssertMigrated(b3, 20);
            for (int t = 0; t < 6; t++)
            {
                Assert.AreEqual(b1.Progression.TierFirstSoldAt[t], b3.Progression.TierFirstSoldAt[t], "tier " + (t + 1));
            }
        }

        [Test]
        public void FixturePendingResumeIsHiredAtLevel1()
        {
            GameWorld b = Load(Fixture(), true);
            b.Wallet.Earn(new System.Numerics.BigInteger(1000000000000L));
            WorkerAgent h = b.Hire(b.Recruitment.Pending[0]);
            Assert.IsNotNull(h, "the pending resume can be hired");
            Assert.AreEqual(1, h.Level);
            Assert.AreEqual(1, h.StartLevel);
            Assert.AreEqual(1, (int)h.Tier);
            Assert.AreEqual(4, b.Recruitment.HiredCount);
            Assert.AreEqual(20, ById(b, 1000).Level, "the migrated crew keeps its level");
        }

        [Test]
        public void FixtureMarkersAndAQualifiedSale()
        {
            GameWorld b = Load(Fixture(), true);
            double[] expected = { -2, -2, -2, -1, -1, -1 };
            for (int t = 0; t < 6; t++)
            {
                Assert.AreEqual(expected[t], b.Progression.TierFirstSoldAt[t], "sold, tier " + (t + 1));
                Assert.AreEqual(-1.0, b.Progression.TierFirstQualifiedAt[t], "qualified, tier " + (t + 1));
            }
            int events = 0;
            int lastTier = 0;
            bool lastQualified = false;
            b.Progression.FirstTierSale += (t, wa, q) =>
            {
                events++;
                lastTier = t;
                lastQualified = q;
            };
            // The fixture's worker 1000 carries 10 soil: its sale is plain XP, tier 1 was reached by the old crew.
            WorkerAgent old = ById(b, 1000);
            Assert.AreEqual(10L, old.Backpack.Counts[b.Defs.Materials.IdOf("Soil")]);
            b.SellBackpack(old, null);
            Assert.AreEqual(1500L, old.EarnedXpMilli, "10 x 150 g x 1 XP/kg");
            Assert.AreEqual(0, events);
            WorkerAgent fresh = DebugWorldTools.SpawnWorker(b, 6.0, 0.0, 1);
            byte soil = b.Defs.Materials.IdOf("Soil");
            byte stone = b.Defs.Materials.IdOf("Stone");
            fresh.Backpack.Add(soil, 9667, 150);
            b.SellBackpack(fresh, null);
            Assert.AreEqual(10, fresh.Level);
            Assert.AreEqual(0, events, "tier 1 needs no level");
            fresh.Backpack.Add(stone, 5, 270);
            b.SellBackpack(fresh, null);
            Assert.AreEqual(1, events, "the first stone sale by a worker who reached level 10 while employed");
            Assert.AreEqual(2, lastTier);
            Assert.IsTrue(lastQualified);
            Assert.AreEqual(-2.0, b.Progression.TierFirstSoldAt[1], "the old crew's tier stays inherited");
            Assert.GreaterOrEqual(b.Progression.TierFirstQualifiedAt[1], 0.0);
        }

        // ------------------------------------------------------------------ 10.3 (M)

        [Test]
        public void M01_RoundTripKeepsLevelsXpAndMarkers()
        {
            GameWorld a = TestWorlds.NewWithoutCaves(301);
            WorkerAgent x = DebugWorldTools.SpawnWorker(a, 4.0, 0.0, 1);
            WorkerAgent y = DebugWorldTools.SpawnWorker(a, 4.5, 0.0, 1);
            WorkerAgent z = DebugWorldTools.SpawnWorker(a, 5.0, 0.0, 1);
            a.Progression.Restore(x, 12, 34567, 3, 1234567, 98765);
            a.Progression.Restore(y, 47, 1000001, 30, 77000000, 5000000);
            z.Backpack.Add(a.Defs.Materials.IdOf("Soil"), 20, 150);
            a.SellBackpack(z, null);
            a.Progression.TierFirstSoldAt[0] = 12.5;
            a.Progression.TierFirstSoldAt[1] = Progression.Inherited;
            a.Progression.TierFirstQualifiedAt[0] = 30.25;
            a.Progression.TierFirstQualifiedAt[4] = 99.0;
            string ja = Json(a);
            GameWorld b = Load(ja, false);
            string jb = Json(b);
            GameWorld c = Load(jb, false);
            string jc = Json(c);
            GameWorld[] worlds = { b, c };
            WorkerAgent[] mine = { x, y, z };
            for (int k = 0; k < worlds.Length; k++)
            {
                for (int i = 0; i < mine.Length; i++)
                {
                    WorkerAgent o = mine[i];
                    WorkerAgent l = ById(worlds[k], o.Id);
                    Assert.IsNotNull(l);
                    string who = "load " + (k + 1) + ", worker " + o.Id;
                    Assert.AreEqual(o.Level, l.Level, who);
                    Assert.AreEqual(o.XpMilli, l.XpMilli, who);
                    Assert.AreEqual(o.StartLevel, l.StartLevel, who);
                    Assert.AreEqual(o.EarnedXpMilli, l.EarnedXpMilli, who);
                    Assert.AreEqual(o.SoldGrams, l.SoldGrams, who);
                    Assert.AreEqual(o.Tier, l.Tier, who);
                }
                for (int t = 0; t < 6; t++)
                {
                    Assert.AreEqual(a.Progression.TierFirstSoldAt[t], worlds[k].Progression.TierFirstSoldAt[t], "sold marker " + (t + 1));
                    Assert.AreEqual(a.Progression.TierFirstQualifiedAt[t], worlds[k].Progression.TierFirstQualifiedAt[t], "qualified marker " + (t + 1));
                }
            }
            Assert.AreEqual(12, x.Level);
            Assert.AreEqual(3000L, z.XpMilli);
            // The stored progression text is the same each time (savedAtUtc and everything else aside).
            string[] texts = { ja, jb, jc };
            string first = null;
            for (int k = 0; k < texts.Length; k++)
            {
                StringBuilder sb = new StringBuilder();
                MatchCollection m = Regex.Matches(texts[k], WorkerFields + "|\"progression\":\\d+|\"tierFirst\\w+\":\\[[^\\]]*\\]");
                for (int i = 0; i < m.Count; i++)
                {
                    sb.Append(m[i].Value).Append('|');
                }
                if (first == null)
                {
                    first = sb.ToString();
                    continue;
                }
                Assert.AreEqual(first, sb.ToString(), "save " + (k + 1));
            }
        }

        [Test]
        public void M02_CaptureWritesTheSchema()
        {
            GameWorld a = LegacyCrewWorld(302, 1);
            string json = Json(a);
            Assert.IsTrue(json.Contains("\"progression\":1"));
            Assert.IsTrue(json.Contains("\"tierFirstSoldAt\":["));
            Assert.AreEqual(1, Regex.Matches(json, WorkerFields).Count);
            Assert.IsTrue(json.Contains("\"version\":1"), "the save version is not bumped (D9 N16)");
        }

        [Test]
        public void M03_LegacyPowerMapsToTheStartLevel()
        {
            // The drill is gone: crew.power alone makes the legacy power.
            int[] powerLevel = { 0, 1, 2, 10 };
            int[] power = { 3, 4, 5, 13 };
            int[] level = { 20, 30, 50, 50 };
            for (int i = 0; i < powerLevel.Length; i++)
            {
                GameWorld a = LegacyCrewWorld((ulong)(310 + i), 2);
                a.Upgrades.SetLevel("crew.recruit", 1);
                a.Upgrades.SetLevel("crew.power", powerLevel[i]);
                a.ApplyAllStats();
                Assert.AreEqual(power[i], a.CrewLegacyPower(), "row " + i);
                GameWorld b = Load(StripProgression(Json(a), 2), false);
                Assert.AreEqual(0, ProgressionMigration.LastFromSchema, "row " + i);
                Assert.AreEqual(power[i], ProgressionMigration.LastLegacyPower, "row " + i);
                AssertMigrated(b, level[i]);
            }
        }

        [Test]
        public void M03b_GroundTheOldCrewReachedStaysMinable()
        {
            // Power 3 alone maps to Lv20 (tier 3), but a save that reached the basalt stratum (tier 4) gets Lv30 so the
            // ground the crew worked in stays minable (critique M1, option b; provisional until the lead decides).
            string legacy = StripProgression(Json(LegacyCrewWorld(320, 2)), 2);
            SaveData mined = JsonUtility.FromJson<SaveData>(legacy);
            mined.maxMinedDepthCells = 40000;
            AssertMigrated(Load(mined, false), 30);
            Assert.AreEqual(40000L, ProgressionMigration.LastDeepestCells);
            SaveData standing = JsonUtility.FromJson<SaveData>(legacy);
            standing.workers[1].agent.y = -400.0;
            AssertMigrated(Load(standing, false), 30);
            SaveData reached = JsonUtility.FromJson<SaveData>(legacy);
            reached.maxReachedDepth = 400.0;
            AssertMigrated(Load(reached, false), 30);
            SaveData stone = JsonUtility.FromJson<SaveData>(legacy);
            stone.maxMinedDepthCells = 2000;
            AssertMigrated(Load(stone, false), 20);
        }

        [Test]
        public void M04_LegacyLoadIsIdempotent()
        {
            GameWorld a = LegacyCrewWorld(304, 3);
            a.Upgrades.SetLevel("crew.power", 1);
            a.ApplyAllStats();
            string legacy = StripProgression(Json(a), 3);
            GameWorld b1 = Load(legacy, false);
            GameWorld b2 = Load(legacy, false);
            AssertMigrated(b1, 30);
            AssertMigrated(b2, 30);
            GameWorld b3 = Load(Json(b1), false);
            Assert.AreEqual(1, ProgressionMigration.LastFromSchema);
            AssertMigrated(b3, 30);
        }

        [Test]
        public void M06_AMigratedCrewKeepsMiningItsGround()
        {
            GameWorld a = TestWorlds.NewWithoutCaves(306);
            DebugWorldTools.Carve(a, 200.0, -20.0, 214.0, -17.6);
            for (int i = 0; i < 4; i++)
            {
                WorkerAgent s = DebugWorldTools.SpawnWorker(a, 202.0 + i * 3.0, -20.0, 1);
                Assert.Less(s.Motor.Y, -15.0, "worker " + i + " stands in the 20 m gallery");
            }
            GameWorld b = Load(StripProgression(Json(a), 4), false);
            AssertMigrated(b, 20);
            long before = 0;
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                before += b.Crew.Workers[i].LifetimeCellsMined;
            }
            TestWorlds.Run(b, 60f, 1f / 30f);
            long after = 0;
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                after += b.Crew.Workers[i].LifetimeCellsMined;
            }
            Assert.Greater(after, before, "the migrated crew mines the stone it mined before");
            Assert.AreEqual(0L, b.CrewLevelBlockedTotal, "no blow on ground its level forbids");
        }

        [Test]
        [Category("KnownLimitation")]
        public void M07_AnOldBuildDropsLevelsAndTheMappingTakesOver()
        {
            // Known limitation (design 7.6): an old build that loads and saves again drops the level keys it does not
            // know. The next load falls back to the mapping. Asserted as a safe lower bound only, so a later fix of the
            // loss does not break this test.
            GameWorld a = LegacyCrewWorld(307, 2);
            a.Progression.Restore(a.Crew.Workers[0], 35, 500000, 20, 9000000, 100000);
            GameWorld b = null;
            Assert.DoesNotThrow(() => b = Load(StripProgression(Json(a), 2), false));
            int floor = ProgressionMigration.LevelForPower(b.Defs.Progression, 3);
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                WorkerAgent w = b.Crew.Workers[i];
                Assert.GreaterOrEqual(w.Level, floor);
                Assert.AreEqual(0L, w.EarnedXpMilli);
            }
        }

        [Test]
        public void M09_CrudeOilHardnessFloorMatchesWorldGen()
        {
            GameDefinitions d = TestWorlds.Defs();
            DepositDef crude = null;
            for (int i = 0; i < d.WorldGen.deposits.Length; i++)
            {
                if (d.WorldGen.deposits[i].material == "CrudeOil")
                {
                    crude = d.WorldGen.deposits[i];
                }
            }
            Assert.IsNotNull(crude);
            double lo = crude.minDepth - crude.fadeMeters;
            double hi = crude.maxDepth + crude.fadeMeters;
            int floor = 0;
            StratumDef[] strata = d.WorldGen.strata;
            for (int k = 0; k < strata.Length; k++)
            {
                double top = k == 0 ? 0.0 : strata[k - 1].maxDepth - strata[k - 1].jitterMeters;
                double bottom = strata[k].maxDepth + strata[k].jitterMeters;
                if (bottom > lo && top < hi)
                {
                    floor = Math.Max(floor, d.Materials.Get(d.Materials.IdOf(strata[k].material)).Hardness);
                }
            }
            byte id = d.Materials.IdOf("CrudeOil");
            Assert.AreEqual(5, floor, "crude oil only lies in hardness-5 strata");
            Assert.AreEqual(floor, d.Progression.LegacyHardnessOf(id));
            Assert.AreEqual(2, d.Materials.Get(id).Hardness, "its own hardness is lower");
        }

        [Test]
        public void M10_TotalXpStaysJsonSafe()
        {
            ProgressionRules rules = TestWorlds.Defs().Progression;
            Assert.AreEqual(9007199254740992L, ProgressionRules.JsonSafeLimit);
            Assert.Less(rules.CumulativeXpMilli(rules.MaxLevel + 1), ProgressionRules.JsonSafeLimit);
        }

        [Test]
        public void AWorkerWithoutALevelInALevelledSaveIsMigratedNotReset()
        {
            GameWorld a = LegacyCrewWorld(311, 2);
            a.Progression.SetHired(a.Crew.Workers[0], 33);
            SaveData d = JsonUtility.FromJson<SaveData>(Json(a));
            d.workers[1].level = 0;
            LogAssert.Expect(LogType.Warning, new Regex("had no level"));
            GameWorld b = Load(d, false);
            Assert.AreEqual(33, ById(b, a.Crew.Workers[0].Id).Level);
            WorkerAgent lost = ById(b, a.Crew.Workers[1].Id);
            Assert.AreEqual(20, lost.Level, "the power mapping, never level 1");
            Assert.AreEqual(0L, lost.EarnedXpMilli);
        }

        // ------------------------------------------------------------------ real save copy (explicit)

        private static string Sha256(byte[] data)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                return Convert.ToBase64String(sha.ComputeHash(data));
            }
        }

        [Test]
        [Explicit("Reads the copy of the user's save in Logs/Overhaul_v5/realsave_pristine (never the original): run by name only")]
        public void RealSaveCopyMigratesEveryWorkerToLevel50()
        {
            string path = Path.Combine("Logs", Path.Combine("Overhaul_v5", Path.Combine("realsave_pristine", "slot0.json")));
            if (!File.Exists(path))
            {
                Assert.Inconclusive("no save copy at " + path);
            }
            byte[] raw = File.ReadAllBytes(path);
            string hash = Sha256(raw);
            SaveData d = JsonUtility.FromJson<SaveData>(Encoding.UTF8.GetString(raw));
            Assert.AreEqual(0, d.progression, "the copy was written before levels");
            GameWorld b = null;
            Assert.DoesNotThrow(() => b = Load(d, true));
            Assert.AreEqual(13, ProgressionMigration.LastLegacyPower, "crew.power level 9 (12) + drill (1)");
            Assert.AreEqual(52, b.Crew.Workers.Count);
            AssertMigrated(b, 50);
            for (int i = 0; i < b.Crew.Workers.Count; i++)
            {
                WorkerAgent a = b.Crew.Workers[i];
                Assert.AreEqual(-1, a.AreaId, "worker " + a.Id);
                Assert.AreEqual(-1, a.PendingAreaId, "worker " + a.Id);
            }
            Assert.AreEqual(System.Numerics.BigInteger.Parse(d.wallet), b.Wallet.BalanceCents);
            for (int i = 0; i < d.upgrades.Count; i++)
            {
                Assert.AreEqual(d.upgrades[i].level, b.Upgrades.Level(d.upgrades[i].id), d.upgrades[i].id);
            }
            Assert.AreEqual(d.recruitUnlocked, b.Recruitment.Unlocked);
            Assert.AreEqual(d.hiredCount, b.Recruitment.HiredCount);
            Assert.AreEqual(d.resumes.Count, b.Recruitment.Pending.Count);
            Assert.AreEqual(hash, Sha256(File.ReadAllBytes(path)), "the copy was only read");
        }
    }
}
