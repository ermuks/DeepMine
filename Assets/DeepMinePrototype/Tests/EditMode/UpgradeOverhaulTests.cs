using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>WP6u: the sale cap, crew.moveSpeed and the upgrade data (design/wp6u_upgrades.md, U8, U10-U13, U20).</summary>
    public class UpgradeOverhaulTests
    {
        [Test]
        public void MaxBuyLevelStopsSalesKeepsLevels()
        {
            // U8. A cap of 2 on crew.power: level 9 stays level 9 with its value, nothing more is sold, the chip reads 9/9.
            GameWorld w = HardKit.World(708);
            UpgradeDef d = w.Defs.GetUpgrade("crew.power");
            long gear0 = w.Upgrades.GearCentsPerEarner;
            Assert.AreEqual(10, w.Upgrades.SaleCap(d), "no cap: the table's end");
            w.Upgrades.SetSaleCap("crew.power", 2);
            Assert.AreEqual(2, w.Upgrades.SaleCap(d));
            w.Upgrades.SetLevel("crew.power", 1);
            Assert.IsFalse(w.Upgrades.IsMaxed(d), "level 1 of 2");
            Assert.AreEqual(2, w.Upgrades.ShownMaxLevel(d));
            Assert.Greater(w.Upgrades.NextCost(d), 0);
            w.Upgrades.SetLevel("crew.power", 9);
            Assert.AreEqual(9, w.Upgrades.Level("crew.power"), "an owned level above the cap is kept");
            Assert.AreEqual(d.values[9], w.Upgrades.Value("crew.power"), 0f);
            Assert.AreEqual(12, w.CrewLegacyPower());
            Assert.IsTrue(w.Upgrades.IsMaxed(d));
            Assert.AreEqual(-1, w.Upgrades.NextCost(d));
            Assert.AreEqual(-1, w.Upgrades.UnitCost(d));
            Assert.IsFalse(w.Upgrades.ForSale(d));
            Assert.IsFalse(w.Upgrades.DepthLocked(d), "done, not depth-locked");
            Assert.IsFalse(w.Upgrades.TryBuy("crew.power"));
            Assert.AreEqual(9, w.Upgrades.ShownMaxLevel(d), "9/9, never 9/2");
            // The gear price still counts every owned level (wages of an old save do not drop).
            long gear = 0;
            for (int k = 0; k < 9; k++)
            {
                gear += d.costs[k];
            }
            Assert.AreEqual(gear0 + gear, w.Upgrades.GearCentsPerEarner);
            // At the cap exactly, and a cap beyond the table.
            w.Upgrades.SetLevel("crew.power", 2);
            Assert.IsTrue(w.Upgrades.IsMaxed(d));
            w.Upgrades.SetSaleCap("crew.power", 99);
            Assert.AreEqual(10, w.Upgrades.SaleCap(d));
            w.Upgrades.SetSaleCap("crew.power", -1);
            Assert.IsFalse(w.Upgrades.IsMaxed(d));
            // Other upgrades never had a cap.
            UpgradeDef pack = w.Defs.GetUpgrade("crew.backpack");
            Assert.AreEqual(UpgradeService.MaxLevel(pack), w.Upgrades.SaleCap(pack));
        }

        [Test]
        public void ForSaleIsTheOldRuleWithoutAGate()
        {
            // Every upgrade, fresh world: ForSale and CanBuy answer as the old three conditions did.
            GameWorld w = TestWorlds.NewWithoutCaves(709);
            w.Upgrades.EffectGate = null;
            w.Wallet.Earn(100000);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < w.Defs.Upgrades.Length; i++)
                {
                    UpgradeDef d = w.Defs.Upgrades[i];
                    long c = w.Upgrades.NextCost(d);
                    bool sale = !w.Upgrades.IsMaxed(d) && w.Upgrades.RequirementMet(d) && !w.Upgrades.DepthLocked(d);
                    Assert.AreEqual(sale, w.Upgrades.ForSale(d), d.id);
                    Assert.AreEqual(c >= 0 && sale && w.Wallet.CanAfford(c), w.Upgrades.CanBuy(d), d.id);
                }
                w.Upgrades.SetLevel("crew.recruit", 1);
                w.Upgrades.DepthMeters = 400.0;
            }
        }

        [Test]
        public void MoveSpeedDataIsATrackOfThree()
        {
            GameDefinitions defs = TestWorlds.Defs();
            UpgradeDef d = defs.GetUpgrade("crew.moveSpeed");
            Assert.IsNotNull(d);
            Assert.AreEqual("Crew", d.category);
            Assert.AreEqual(new float[] { 1000f, 1080f, 1160f, 1250f }, d.values, "level 0 is x1: an old save changes nothing");
            Assert.AreEqual(3, d.costs.Length);
            Assert.AreEqual(new int[] { 0, 1, 2 }, d.zones);
            Assert.IsTrue(d.gear && d.perEarner);
            Assert.AreEqual("crew.recruit", d.requires);
            // Sheet order: the new row sits between crew.power and crew.staminaRegen (existing rows keep their places).
            int at = Array.IndexOf(defs.Upgrades, d);
            Assert.AreEqual("crew.power", defs.Upgrades[at - 1].id);
            Assert.AreEqual("crew.staminaRegen", defs.Upgrades[at + 1].id);
            // crew.power keeps the values the save migration reads.
            Assert.AreEqual(new float[] { 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f, 12f, 13f }, defs.GetUpgrade("crew.power").values);
        }

        [Test]
        public void MoveSpeedIsGear()
        {
            // U12. L1 costs 45,000 per earner: wage +360 c/min (8 permille), hire price +11,250 c (25 %).
            GameWorld w = TestWorlds.NewWithoutCaves(712);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.Wallet.Earn(1000000);
            long hire0 = w.CurrentHireCost;
            Assert.AreEqual(0, w.Upgrades.GearCentsPerEarner);
            Assert.AreEqual(45000, w.Upgrades.NextCost(w.Defs.GetUpgrade("crew.moveSpeed")), "no workers: one earner");
            Assert.IsTrue(w.Upgrades.TryBuy("crew.moveSpeed"));
            Assert.AreEqual(45000, w.Upgrades.GearCentsPerEarner);
            Assert.AreEqual(8, w.Defs.Balance.economy.wageGearPermille, "hand value below assumes 8 permille");
            Assert.AreEqual(250, w.Defs.Recruitment.hireGearPermille, "hand value below assumes 25 %");
            Assert.AreEqual(360.0, 45000 * w.Defs.Balance.economy.wageGearPermille / 1000.0, 1e-9);
            Assert.AreEqual(hire0 + 11250, w.CurrentHireCost);
        }

        [Test]
        public void MoveSpeedScalesWalkAndClimb()
        {
            // U10. Resume speed x 1.00 / 1.08 / 1.16 / 1.25; climbing is walk x climbSpeedFactor.
            HardKit.NeedMoveSpeedPatch();
            GameWorld w = HardKit.World(710);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 1);
            float r = a.Resume.MoveSpeedMps;
            float k = w.Defs.Balance.climbSpeedFactor;
            float[] mult = { 1f, 1.08f, 1.16f, 1.25f };
            for (int l = 0; l < mult.Length; l++)
            {
                w.Upgrades.SetLevel("crew.moveSpeed", l);
                w.ApplyAllStats();
                Assert.AreEqual(r * mult[l], a.WalkSpeed, 1e-5f, "walk L" + l);
                Assert.AreEqual(r * mult[l] * k, a.ClimbSpeed, 1e-5f, "climb L" + l);
            }
            w.Upgrades.SetLevel("crew.moveSpeed", 0);
            w.ApplyAllStats();
            Assert.AreEqual(r, a.WalkSpeed, 0f, "level 0 is the resume's speed bit for bit");
        }

        [Test]
        public void PreviewEqualsHiredWithMoveSpeed()
        {
            // U20. The speed a resume shows is the hired worker's speed (spec 4, RC-4).
            HardKit.NeedMoveSpeedPatch();
            GameWorld w = HardKit.World(720);
            w.Upgrades.SetLevel("crew.moveSpeed", 1);
            w.ApplyAllStats();
            w.Recruitment.Serial++;
            Resume r = w.Recruitment.Generate(w.Recruitment.Serial, 0, w.Clock.SimTime);
            HirePreview p = w.PreviewHire(r);
            WorkerAgent a = w.Crew.Spawn(r, 0);
            Assert.AreEqual(p.WalkSpeedMps, a.WalkSpeed, 0f);
            Assert.AreEqual(p.ClimbSpeedMps, a.ClimbSpeed, 0f);
            Assert.AreEqual(r.MoveSpeedMps * 1.08f, a.WalkSpeed, 1e-5f);
        }

        [Test]
        public void OldSaveWithoutMoveSpeedLoadsAtLevelZero()
        {
            // U13. A save that never heard of crew.moveSpeed loads at level 0; a bought level survives a round trip.
            GameWorld a = HardKit.World(713);
            WorkerAgent wa = DebugWorldTools.SpawnWorker(a, 60.0, 0.0, 1);
            float resume = wa.Resume.MoveSpeedMps;
            string json = JsonUtility.ToJson(SaveSystem.Capture(a, new SettingsSave()));
            Assert.IsFalse(json.Contains("crew.moveSpeed"), "the save does not name the new upgrade");
            GameWorld b = TestWorlds.NewWithoutCaves(713);
            SaveSystem.Apply(b, JsonUtility.FromJson<SaveData>(json));
            Assert.AreEqual(0, b.Upgrades.Level("crew.moveSpeed"));
            Assert.AreEqual(1, b.Crew.Workers.Count);
            Assert.AreEqual(resume, b.Crew.Workers[0].WalkSpeed, 0f, "the loaded worker walks at the resume's speed");
            a.Upgrades.SetLevel("crew.moveSpeed", 3);
            json = JsonUtility.ToJson(SaveSystem.Capture(a, new SettingsSave()));
            GameWorld c = TestWorlds.NewWithoutCaves(713);
            SaveSystem.Apply(c, JsonUtility.FromJson<SaveData>(json));
            Assert.AreEqual(3, c.Upgrades.Level("crew.moveSpeed"));
            HardKit.NeedMoveSpeedPatch();
            Assert.AreEqual(resume * 1.25f, c.Crew.Workers[0].WalkSpeed, 1e-5f);
        }

        [Test]
        public void CrewMoveSpeedKeepsJumpPlansExact()
        {
            // U11. The fastest resume (talent 5) x the last level must not pass the jump's air speed, or a full-speed
            // jump would outrun the AI's plan. The air speed has to come from BalanceData (WP4a's jump config).
            GameWorld w = HardKit.World(711);
            float max = 0f;
            for (int serial = 1; serial <= 10000; serial++)
            {
                for (int stage = 1; stage <= 6; stage++)
                {
                    float v = w.Recruitment.Generate(serial, 5, 0.0, stage).MoveSpeedMps;
                    if (v > max)
                    {
                        max = v;
                    }
                }
            }
            float[] values = w.Defs.GetUpgrade("crew.moveSpeed").values;
            float top = max * values[values.Length - 1] / 1000f;
            Assert.LessOrEqual(max, 2.5f + 1e-4f, "the design's premise: no resume walks faster than 2.5 m/s");
            Assert.LessOrEqual(top, 3.125f + 1e-3f);
            // By hand (design wp4a 7.1): a flat jump is 2.0 m in 0.6388765650 s, so the air speed is 3.13050 m/s.
            double air = w.Defs.Balance.JumpCfg.AirSpeed;
            Assert.Greater(air, 0.0, "setup: the jump config is in BalanceData");
            Assert.AreEqual(3.1305, air, 1e-3, "air speed by hand");
            Assert.LessOrEqual(top, air + 1e-6, "fastest geared walk " + top.ToString("0.0000") + " m/s must not pass the jump's air speed " + air.ToString("0.0000") + " m/s");
        }
    }
}
