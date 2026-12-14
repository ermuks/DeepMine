using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>Shared set-up of the WP6u tests. Hub patches are detected from the source, so a missing patch is an Ignore with its name.</summary>
    public static class HardKit
    {
        private static readonly ConditionalWeakTable<GameWorld, HardRockService> Own = new ConditionalWeakTable<GameWorld, HardRockService>();

        /// <summary>The world's service; before the GameWorld patch, one made here and set as the world's effect gate.</summary>
        public static HardRockService Of(GameWorld w)
        {
            FieldInfo f = typeof(GameWorld).GetField("HardRock");
            if (f != null)
            { return (HardRockService)f.GetValue(w); }
            HardRockService s;
            if (!Own.TryGetValue(w, out s))
            {
                s = new HardRockService(w);
                Own.Add(w, s);
                w.Upgrades.EffectGate = s;
            }
            return s;
        }

        public static bool Has(string relative, string text)
        {
            return File.ReadAllText(Path.Combine("Assets/DeepMinePrototype", relative)).Contains(text);
        }

        public static void NeedSwingPatch()
        {
            if (typeof(GameWorld).GetField("HardRock") == null)
            {
                Assert.Ignore("needs patch WP6u_to_WP2b 1-a/1-b (GameWorld.HardRock)");
            }
            if (!Has("Scripts/Characters/Agent.cs", "HardRock.PlanSwing"))
            {
                Assert.Ignore("needs patch WP6u_to_WP4a 2-a (Agent.BeginSwing calls HardRock.PlanSwing)");
            }
        }

        public static void NeedMoveSpeedPatch()
        {
            if (!Has("Scripts/Core/GameWorld.cs", "UpgradeOr(\"crew.moveSpeed\""))
            {
                Assert.Ignore("needs patch WP6u_to_WP2b 1-c (WorkerStatsOf multiplies crew.moveSpeed)");
            }
        }

        public static GameWorld World(ulong seed)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(seed);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.Wallet.Earn(4000000000000000L);
            w.ApplyAllStats();
            return w;
        }

        /// <summary>A worker of this level on the surface, swinging once a second, who never tires or fills up.</summary>
        public static WorkerAgent Hire(GameWorld w, int level)
        {
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 60.0, 0.0, level);
            Tune(a);
            return a;
        }

        public static void Tune(WorkerAgent a)
        {
            a.MineRate = 1f;
            a.MaxStamina = 1e6f;
            a.Stamina = 1e6f;
            a.Backpack.CapacityGrams = long.MaxValue / 4;
        }

        public static byte Mat(GameWorld w, string key)
        {
            return w.Defs.Materials.IdOf(key);
        }

        public static void Floor(GameWorld w, Agent a, out long fx, out long fy)
        {
            fx = DMath.CellOfMeters(a.Motor.X);
            fy = DMath.CellOfMeters(a.Motor.Y + 0.05);
            for (int i = 0; i < 400 && !w.Terrain.IsSolid(fx, fy); i++)
            {
                fy--;
            }
            Assert.IsTrue(w.Terrain.IsSolid(fx, fy), "floor under the worker");
        }

        public static void Fill(GameWorld w, long x0, long y0, long x1, long y1, byte mat)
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

        /// <summary>One swing through the agent's own path; returns the sim time it took and the time of the blow.</summary>
        public static float Swing(GameWorld w, Agent a, long x, long y, out float impactAt, out bool usedJob)
        {
            const float dt = 1f / 60f;
            impactAt = -1f;
            usedJob = false;
            a.BeginSwing(w, x, y);
            float t = 0f;
            for (int i = 0; i < 6000 && a.IsSwinging; i++)
            {
                bool before = a.ImpactDone;
                a.UpdateSwing(w, dt);
                t += dt;
                if (!before && a.ImpactDone && impactAt < 0f)
                {
                    impactAt = t;
                }
                if (a.Job != null)
                {
                    usedJob = true;
                }
            }
            Assert.IsFalse(a.IsSwinging, "the swing ended");
            return t;
        }
    }

    /// <summary>WP6u: crew.power as hard-rock efficiency (design/wp6u_upgrades.md, U1-U8, U15-U18, U21).</summary>
    [SpecData]
    public class HardRockTests
    {
        private const float Dt = 1f / 60f;

        [TearDown]
        public void Reset()
        {
            HardRockService.Bypass = false;
        }

        [Test]
        public void HardPermilleTable()
        {
            // U1. step 500, cap 4000. P3: H1,3 -> 1000, H4 -> 1500, H5 -> 2000, H6 -> 2500, H7 -> 3000, H9 -> 4000, H12 -> 4000.
            GameWorld w = HardKit.World(601);
            HardRockService s = HardKit.Of(w);
            Assert.AreEqual(3, s.CrewPower);
            Assert.AreEqual(1000, s.PermilleOf(HardKit.Mat(w, "Soil")));
            Assert.AreEqual(1000, s.PermilleOf(HardKit.Mat(w, "Stone")));
            Assert.AreEqual(1500, s.PermilleOf(HardKit.Mat(w, "CopperOre")));
            Assert.AreEqual(1500, s.PermilleOf(HardKit.Mat(w, "IronOre")));
            Assert.AreEqual(2000, s.PermilleOf(HardKit.Mat(w, "Basalt")));
            Assert.AreEqual(2500, s.PermilleOf(HardKit.Mat(w, "RubyOre")));
            Assert.AreEqual(3000, s.PermilleOf(HardKit.Mat(w, "DiamondOre")));
            Assert.AreEqual(4000, s.PermilleOf(HardKit.Mat(w, "DeepCrystal")));
            Assert.AreEqual(4000, s.PermilleOf(HardKit.Mat(w, "AbyssOre")), "1000 + 4500 is cut at the cap");
            // Crude oil is hardness 2 here (the migration's floor of 5 is not a swing rule).
            Assert.AreEqual(1000, s.PermilleOf(HardKit.Mat(w, "CrudeOil")));
            Assert.AreEqual(1000, s.PermilleOf(0), "air");
            w.Upgrades.SetLevel("crew.power", 1);
            Assert.AreEqual(1500, s.PermilleOf(HardKit.Mat(w, "Basalt")), "P4");
            w.Upgrades.SetLevel("crew.power", 10);
            Assert.AreEqual(13, s.CrewPower);
            Assert.AreEqual(1000, s.PermilleOf(HardKit.Mat(w, "AbyssOre")), "P13");
            // step 0 = the state before WP6u (the M0 control arm).
            s.Configure(0, 4000, 500, 4000, 10, 500);
            Assert.AreEqual(1000, s.PermilleOf(HardKit.Mat(w, "AbyssOre")));
        }

        [Test]
        public void StrikeMeanIsCellWeighted()
        {
            // U2. Basalt 6 + stone 4 at P3 -> (6 x 2000 + 4 x 1000) / 10 = 1600.
            GameWorld w = HardKit.World(602);
            HardRockService s = HardKit.Of(w);
            long[] by = new long[w.Defs.Materials.Count];
            Assert.AreEqual(1000, s.MeanPermille(by, 3), "nothing removed");
            by[HardKit.Mat(w, "Basalt")] = 6;
            by[HardKit.Mat(w, "Stone")] = 4;
            Assert.AreEqual(1600, s.MeanPermille(by, 3));
            Array.Clear(by, 0, by.Length);
            by[HardKit.Mat(w, "DiamondOre")] = 1;
            Assert.AreEqual(3000, s.MeanPermille(by, 3));
            Array.Clear(by, 0, by.Length);
            by[HardKit.Mat(w, "AbyssOre")] = 1;
            Assert.AreEqual(4000, s.MeanPermille(by, 3));
        }

        [Test]
        public void SwingTimeFollowsPredictedHardness()
        {
            // U3. Lv30, first swing at basalt. P3: 2.0 s, blow at 1.10 s. P5: 1.0 s, blow at 0.55 s.
            HardKit.NeedSwingPatch();
            GameWorld w = HardKit.World(603);
            WorkerAgent a = HardKit.Hire(w, 30);
            long fx;
            long fy;
            HardKit.Floor(w, a, out fx, out fy);
            HardKit.Fill(w, fx - 20, fy - 40, fx + 20, fy, HardKit.Mat(w, "Basalt"));
            float impact;
            bool job;
            float t = HardKit.Swing(w, a, fx, fy, out impact, out job);
            Assert.AreEqual(2f, a.SwingDuration, 1e-4f);
            Assert.GreaterOrEqual(impact, 1.10f - 1e-4f);
            Assert.Less(impact, 1.10f + 2f * Dt);
            Assert.GreaterOrEqual(t, 2f - 1e-3f);
            Assert.Less(t, 2f + 2f * Dt);
            Assert.AreEqual(1, a.LastStrike.Removed, "range 0 takes the one cell");

            GameWorld w5 = HardKit.World(603);
            w5.Upgrades.SetLevel("crew.power", 2);
            w5.ApplyAllStats();
            WorkerAgent b = HardKit.Hire(w5, 30);
            HardKit.Floor(w5, b, out fx, out fy);
            HardKit.Fill(w5, fx - 20, fy - 40, fx + 20, fy, HardKit.Mat(w5, "Basalt"));
            t = HardKit.Swing(w5, b, fx, fy, out impact, out job);
            Assert.AreEqual(1f, b.SwingDuration, 0f, "P5: basalt is not hard, the swing is the old one bit for bit");
            Assert.GreaterOrEqual(impact, 0.55f - 1e-4f);
            Assert.Less(impact, 0.55f + 2f * Dt);
        }

        [Test]
        public void IronSwingIsOneAndAHalf()
        {
            // U18. Lv30, P3, iron (hardness 4): 1.5 x base.
            HardKit.NeedSwingPatch();
            GameWorld w = HardKit.World(618);
            WorkerAgent a = HardKit.Hire(w, 30);
            long fx;
            long fy;
            HardKit.Floor(w, a, out fx, out fy);
            HardKit.Fill(w, fx - 20, fy - 40, fx + 20, fy, HardKit.Mat(w, "IronOre"));
            a.BeginSwing(w, fx, fy);
            Assert.AreEqual(1.5f, a.SwingDuration, 1e-4f);
        }

        [Test]
        public void PlayerSwingHasNoHardFactor()
        {
            // U21. The player's swing has no hard factor, and its power gate is as before.
            GameWorld w = HardKit.World(621);
            HardRockService s = HardKit.Of(w);
            PlayerAgent p = w.Player;
            // Away from the camp: its foundations are protected cells.
            TestWorlds.PlaceAt(w, p, 60.0, 0.0);
            long fx;
            long fy;
            HardKit.Floor(w, p, out fx, out fy);
            byte basalt = HardKit.Mat(w, "Basalt");
            HardKit.Fill(w, fx - 20, fy - 40, fx + 20, fy, basalt);
            ToolDef tool = w.Defs.GetTool(p.ToolId);
            float baseDur = 1f / Math.Max(0.05f, p.MineRate * (tool != null ? tool.rateMultiplier : 1f));
            Assert.AreEqual(baseDur, s.PlanSwing(p, baseDur, fx, fy), 0f);
            Assert.AreEqual(0, s.PlannedSwings, "the player is not counted");
            float impact;
            bool job;
            HardKit.Swing(w, p, fx, fy, out impact, out job);
            Assert.AreEqual(baseDur, p.SwingDuration, 0f, "power 3 at basalt: the swing is the plain one");
            Assert.AreEqual(0, p.LastStrike.Removed, "power 3 does not break hardness 5");
            Assert.Greater(p.LastStrike.HardBlocked, 0);
            w.Upgrades.SetLevel("player.power", 2);
            w.ApplyAllStats();
            HardKit.Swing(w, p, fx, fy, out impact, out job);
            Assert.AreEqual(baseDur, p.SwingDuration, 0f);
            Assert.Greater(p.LastStrike.Removed, 0, "power 5 breaks basalt");
            s.ForceSnapshot();
            Assert.AreEqual(0, s.SnapshotCells(basalt), "the player's digging is not the crew's mix");
        }

        [Test]
        public void HardDebtCarriesAndConserves()
        {
            // U4, base 1.0 s, same work spot unless stated.
            GameWorld w = HardKit.World(604);
            HardRockService s = HardKit.Of(w);
            byte stone = HardKit.Mat(w, "Stone");
            WorkerAgent a = HardKit.Hire(w, 50);
            long fx;
            long fy;
            HardKit.Floor(w, a, out fx, out fy);
            HardKit.Fill(w, fx - 5, fy - 5, fx + 5, fy, stone);
            // (a) predicted 1000 (stone), real 1600 -> 0.6 s owed; the next swing predicts 1600 and pays it all: 2.2 s.
            Assert.AreEqual(1f, s.PlanSwing(a, 1f, fx, fy), 0f);
            s.SettleStrike(a, 1600);
            Assert.AreEqual(0.6f, s.StateOf(a).Debt, 1e-5f);
            Assert.AreEqual(2.2f, s.PlanSwing(a, 1f, fx, fy), 1e-5f);
            Assert.AreEqual(0f, s.StateOf(a).Debt, 1e-5f);
            s.SettleStrike(a, 1600);
            Assert.AreEqual(0f, s.StateOf(a).Debt, 1e-5f);
            // (d) 0.6 s owed, a swing predicted at 1000 pays 0.5 (half its plan), is cancelled, and the 0.5 comes back.
            s.PlanSwing(a, 1f, fx, fy);
            s.SettleStrike(a, 2200);
            Assert.AreEqual(0.6f, s.StateOf(a).Debt, 1e-5f);
            a.WorkNx += 7;
            Assert.AreEqual(1.5f, s.PlanSwing(a, 1f, fx, fy), 1e-5f, "another spot: the aimed stone predicts 1000");
            Assert.AreEqual(0.1f, s.StateOf(a).Debt, 1e-5f);
            Assert.AreEqual(1.5f, s.PlanSwing(a, 1f, fx, fy), 1e-5f, "the cancelled swing's 0.5 s was handed back");
            Assert.AreEqual(0.1f, s.StateOf(a).Debt, 1e-5f);

            // (b) predicted 4000 (abyss ore aimed at P3), real 1000 -> 3.0 s to give back: six swings of 0.5 s.
            WorkerAgent b = HardKit.Hire(w, 50);
            HardKit.Fill(w, fx, fy, fx, fy, HardKit.Mat(w, "AbyssOre"));
            Assert.AreEqual(4f, s.PlanSwing(b, 1f, fx, fy), 1e-5f);
            s.SettleStrike(b, 1000);
            Assert.AreEqual(-3f, s.StateOf(b).Debt, 1e-5f);
            float sum = 0f;
            for (int i = 0; i < 6; i++)
            {
                float d = s.PlanSwing(b, 1f, fx, fy);
                Assert.AreEqual(0.5f, d, 1e-5f, "swing " + i);
                sum += d;
                s.SettleStrike(b, 1000);
            }
            Assert.AreEqual(3f, sum, 1e-4f);
            Assert.AreEqual(0f, s.StateOf(b).Debt, 1e-4f);
            Assert.AreEqual(1f, s.PlanSwing(b, 1f, fx, fy), 1e-4f, "paid off: the plain swing again");
            s.SettleStrike(b, 1000);

            // (c) the blow found nothing: settled as 1000, and the spot's last real value is not touched.
            WorkerAgent c = HardKit.Hire(w, 50);
            HardKit.Fill(w, fx, fy, fx, fy, HardKit.Mat(w, "Basalt"));
            Assert.AreEqual(2f, s.PlanSwing(c, 1f, fx, fy), 1e-5f);
            s.SettleNoStrike(c);
            Assert.AreEqual(-1f, s.StateOf(c).Debt, 1e-5f);
            Assert.AreEqual(0, s.StateOf(c).LastActual);

            // (e) ten blows in a row 3 s dearer than predicted: the account stops at 4 x base and the cut is counted.
            WorkerAgent e = HardKit.Hire(w, 50);
            HardKit.Fill(w, fx, fy, fx, fy, stone);
            Assert.AreEqual(0.0, s.ClippedSeconds, 0.0, "nothing was cut so far");
            for (int i = 0; i < 10; i++)
            {
                e.WorkNx += 1;
                s.PlanSwing(e, 1f, fx, fy);
                s.SettleStrike(e, 4000);
                Assert.LessOrEqual(s.StateOf(e).Debt, 4f + 1e-5f);
            }
            Assert.AreEqual(4f, s.StateOf(e).Debt, 1e-4f);
            Assert.Greater(s.ClippedSeconds, 1.0);
        }

        [Test]
        public void JobSwingKeepsItsEnd()
        {
            // U5. Range L14 (257 x 257): the large-job path. Stone: as before. Basalt at P3: blow at 1.10 x base, the
            // swing ends the frame the job completes (no extra wait on top of the predicted length).
            HardKit.NeedSwingPatch();
            GameWorld w = HardKit.World(605);
            w.Upgrades.SetLevel("crew.range", 14);
            w.ApplyAllStats();
            WorkerAgent a = HardKit.Hire(w, 30);
            long fx;
            long fy;
            HardKit.Floor(w, a, out fx, out fy);
            HardKit.Fill(w, fx - 135, fy - 135, fx + 135, fy, HardKit.Mat(w, "Stone"));
            float impact;
            bool job;
            float t = HardKit.Swing(w, a, fx, fy, out impact, out job);
            if (!job)
            {
                Assert.Inconclusive("the strike did not take the large-job path");
            }
            Assert.AreEqual(1f, a.SwingDuration, 0f);
            Assert.Less(t, 0.55f + 4f * Dt, "stone: ends with the job, as before");
            Assert.Greater(a.LastStrike.Removed, 20000);

            GameWorld w2 = HardKit.World(605);
            HardRockService s2 = HardKit.Of(w2);
            w2.Upgrades.SetLevel("crew.range", 14);
            w2.ApplyAllStats();
            WorkerAgent b = HardKit.Hire(w2, 30);
            HardKit.Floor(w2, b, out fx, out fy);
            HardKit.Fill(w2, fx - 135, fy - 135, fx + 135, fy, HardKit.Mat(w2, "Basalt"));
            t = HardKit.Swing(w2, b, fx, fy, out impact, out job);
            Assert.IsTrue(job);
            Assert.AreEqual(2f, b.SwingDuration, 1e-4f);
            Assert.GreaterOrEqual(impact, 1.10f - 1e-4f);
            Assert.Less(t, 1.10f + 4f * Dt, "no wait beyond the job");
            Assert.IsFalse(s2.StateOf(b).Open, "the job's completion settled the swing");
            Assert.AreEqual(0f, s2.StateOf(b).Debt, 1e-4f, "all basalt: the prediction was right");
        }

        [Test]
        public void PowerNeverGrantsEligibility()
        {
            // U6. crew.power L10 (P13) and range L14 give a Lv1 or Lv9 worker no stone; Lv10 mines it.
            GameWorld w = HardKit.World(606);
            HardRockService s = HardKit.Of(w);
            w.Upgrades.SetLevel("crew.power", 10);
            w.Upgrades.SetLevel("crew.range", 14);
            w.ApplyAllStats();
            Assert.AreEqual(13, s.CrewPower);
            byte stone = HardKit.Mat(w, "Stone");
            long ineligible = 0;
            w.Struck += (ag, shape, r) =>
            {
                WorkerAgent wa = ag as WorkerAgent;
                if (wa == null)
                { return; }
                for (int m = 1; m < r.ByMaterial.Length; m++)
                {
                    if (r.ByMaterial[m] > 0 && w.Defs.Progression.TierOf((byte)m) > wa.Tier)
                    {
                        ineligible += r.ByMaterial[m];
                    }
                }
            };
            int[] levels = { 1, 9, 10 };
            for (int i = 0; i < levels.Length; i++)
            {
                WorkerAgent a = HardKit.Hire(w, levels[i]);
                Assert.AreEqual("pickaxe", a.ToolId);
                Assert.AreEqual(13, a.Power);
                long fx;
                long fy;
                HardKit.Floor(w, a, out fx, out fy);
                HardKit.Fill(w, fx - 145, fy - 145, fx + 145, fy, stone);
                float impact;
                bool job;
                HardKit.Swing(w, a, fx, fy, out impact, out job);
                if (levels[i] < 10)
                {
                    Assert.AreEqual(0, a.LastStrike.Removed, "Lv" + levels[i] + " removes nothing");
                    Assert.Greater(a.LastStrike.LevelBlocked, 0, "Lv" + levels[i] + " is level-blocked");
                }
                else
                {
                    Assert.Greater(a.LastStrike.ByMaterial[stone], 0, "Lv10 mines stone");
                }
            }
            Assert.AreEqual(0, ineligible, "no cell above its worker's tier was ever removed");

            // Lv20 at P3: copper goes (at 1500 permille), basalt stays level-blocked.
            GameWorld w2 = HardKit.World(606);
            HardRockService s2 = HardKit.Of(w2);
            w2.Upgrades.SetLevel("crew.range", 2);
            w2.ApplyAllStats();
            WorkerAgent c = HardKit.Hire(w2, 20);
            long cx;
            long cy;
            HardKit.Floor(w2, c, out cx, out cy);
            byte copper = HardKit.Mat(w2, "CopperOre");
            byte basalt = HardKit.Mat(w2, "Basalt");
            HardKit.Fill(w2, cx - 10, cy - 10, cx + 10, cy - 1, basalt);
            HardKit.Fill(w2, cx - 10, cy, cx + 10, cy, copper);
            float imp;
            bool jb;
            HardKit.Swing(w2, c, cx, cy, out imp, out jb);
            Assert.AreEqual(5, c.LastStrike.ByMaterial[copper], "5 x 5 at the floor: one row of copper");
            Assert.AreEqual(0, c.LastStrike.ByMaterial[basalt]);
            Assert.AreEqual(10, c.LastStrike.LevelBlocked, "two rows of basalt stay");
            Assert.AreEqual(1500, s2.MeanPermille(c.LastStrike.ByMaterial, 3));
        }

        [Test]
        public void PowerSellsOnlyWhereItSpeedsRealWork()
        {
            // U7.
            GameWorld w = HardKit.World(607);
            HardRockService s = HardKit.Of(w);
            UpgradeDef power = w.Defs.GetUpgrade("crew.power");
            byte stone = HardKit.Mat(w, "Stone");
            byte basalt = HardKit.Mat(w, "Basalt");
            byte copper = HardKit.Mat(w, "CopperOre");
            // (a) no sample.
            Assert.IsFalse(w.Upgrades.ForSale(power), "(a) nothing mined yet");
            Assert.IsTrue(w.Upgrades.EffectLocked(power));
            Assert.IsFalse(w.Upgrades.CanBuy(power));
            Assert.IsFalse(w.Upgrades.TryBuy("crew.power"), "(j) not sold while locked, money or not");
            Assert.AreEqual(0, w.Upgrades.Level("crew.power"));
            Assert.Greater(w.Upgrades.NextCost(power), 0, "a locked row still shows its price");
            // Other upgrades are not gated.
            Assert.IsFalse(w.Upgrades.EffectLocked(w.Defs.GetUpgrade("crew.mineRate")));
            // (c) stone 990 + copper 10, P3: 1005 -> 1000, g = 4.98 permille: not sold, "marginal", copper shown.
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 20);
            w.MaxMinedDepthCells = 2000;
            s.AddMined(stone, 990);
            s.AddMined(copper, 10);
            s.ForceSnapshot();
            Assert.AreEqual(4.975, s.NextLevelGainPermille, 0.01);
            Assert.IsFalse(w.Upgrades.ForSale(power), "(c)");
            PowerRow row = s.GetPowerRow();
            Assert.AreEqual(PowerRow.Marginal, row.State);
            Assert.AreEqual(copper, row.Material);
            Assert.AreEqual(995, row.SpeedNowPermille);
            Assert.AreEqual(1000, row.SpeedNextPermille);
            // (i) one ruby cell in a thousand: 1001.5 -> 1001, g = 0.5 permille.
            s.ClearMix();
            s.AddMined(stone, 999);
            s.AddMined(HardKit.Mat(w, "RubyOre"), 1);
            s.ForceSnapshot();
            Assert.AreEqual(0.499, s.NextLevelGainPermille, 0.01);
            Assert.IsFalse(w.Upgrades.ForSale(power), "(i)");
            // Abyss ore only: capped at 4000 with or without the level, g = 0.
            s.ClearMix();
            s.AddMined(HardKit.Mat(w, "AbyssOre"), 600);
            s.ForceSnapshot();
            Assert.AreEqual(0.0, s.NextLevelGainPermille, 1e-9);
            Assert.IsFalse(w.Upgrades.ForSale(power), "the cap plateau");
            // (b) basalt only, P3: 2000 -> 1500, g = 250 permille: sold, x0.5 -> x0.67.
            s.ClearMix();
            s.AddMined(basalt, 600);
            s.ForceSnapshot();
            Assert.AreEqual(250.0, s.NextLevelGainPermille, 1e-6);
            Assert.IsTrue(s.PowerForSale, "(b)");
            Assert.IsTrue(w.Upgrades.ForSale(power));
            row = s.GetPowerRow();
            Assert.AreEqual(PowerRow.Sale, row.State);
            Assert.AreEqual(basalt, row.Material);
            Assert.AreEqual(500, row.SpeedNowPermille);
            Assert.AreEqual(667, row.SpeedNextPermille);
            Assert.AreEqual(2000, s.MixPermille(0));
            Assert.AreEqual(1500, s.MixPermille(1));
            // Stone 70 %, basalt 30 %: 1300 -> 1150, g = 115 permille.
            s.ClearMix();
            s.AddMined(stone, 700);
            s.AddMined(basalt, 300);
            s.ForceSnapshot();
            Assert.AreEqual(1300, s.MixPermille(0));
            Assert.AreEqual(1150, s.MixPermille(1));
            Assert.AreEqual(115.38, s.NextLevelGainPermille, 0.01);
            Assert.IsTrue(w.Upgrades.ForSale(power));
            // (g) hysteresis on one level: 12 opens, 7 stays open, 4 closes; 7 does not open again.
            // Stone s and basalt b at P3: g = 500 b / (1000 s + 2000 b).
            s.ClearMix();
            s.AddMined(stone, 9754);
            s.AddMined(basalt, 246);
            s.ForceSnapshot();
            Assert.AreEqual(12.0, s.NextLevelGainPermille, 0.05);
            Assert.IsTrue(s.PowerForSale, "12 permille opens");
            s.ClearMix();
            s.AddMined(stone, 9858);
            s.AddMined(basalt, 142);
            s.ForceSnapshot();
            Assert.AreEqual(7.0, s.NextLevelGainPermille, 0.05);
            Assert.IsTrue(s.PowerForSale, "7 permille keeps an open sale open");
            s.ClearMix();
            s.AddMined(stone, 9919);
            s.AddMined(basalt, 81);
            s.ForceSnapshot();
            Assert.AreEqual(4.0, s.NextLevelGainPermille, 0.05);
            Assert.IsFalse(s.PowerForSale, "4 permille closes it");
            s.ClearMix();
            s.AddMined(stone, 9858);
            s.AddMined(basalt, 142);
            s.ForceSnapshot();
            Assert.IsFalse(s.PowerForSale, "7 permille does not open a closed sale");
            // Buying while on sale works, and the new level has to open on its own.
            s.ClearMix();
            s.AddMined(basalt, 600);
            s.ForceSnapshot();
            Assert.IsTrue(w.Upgrades.TryBuy("crew.power"));
            Assert.AreEqual(4, s.CrewPower);
            Assert.AreEqual(333.33, s.NextLevelGainPermille, 0.01, "P4 on basalt: 1500 -> 1000");
            Assert.IsTrue(s.PowerForSale);
        }

        [Test]
        public void PowerRowSaysWhyItIsClosed()
        {
            // U7 (d), (e), (f), (h): the reason shown, never the sale rule.
            GameWorld w = HardKit.World(617);
            HardRockService s = HardKit.Of(w);
            UpgradeDef power = w.Defs.GetUpgrade("crew.power");
            byte stone = HardKit.Mat(w, "Stone");
            byte basalt = HardKit.Mat(w, "Basalt");
            // (e) Lv30 crew, 200 m, P4, stone + copper + iron: nothing harder than 4 is theirs yet -> "Lv 40", silver.
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 30);
            w.Upgrades.SetLevel("crew.power", 1);
            w.MaxMinedDepthCells = 20000;
            s.AddMined(stone, 400);
            s.AddMined(HardKit.Mat(w, "CopperOre"), 100);
            s.AddMined(HardKit.Mat(w, "IronOre"), 100);
            s.ForceSnapshot();
            Assert.IsTrue(w.Upgrades.EffectLocked(power), "(e)");
            PowerRow row = s.GetPowerRow();
            Assert.AreEqual(PowerRow.LevelLocked, row.State);
            Assert.AreEqual(40, row.NeedLevel);
            Assert.AreEqual(HardKit.Mat(w, "SilverOre"), row.Material);
            int v = s.PowerRowVersion;
            Assert.AreEqual(v, s.PowerRowVersion, "nothing changed: the same version");
            // (f) the same crew at 360 m with 500 basalt cells mined, P3: sold.
            w.Upgrades.SetLevel("crew.power", 0);
            w.MaxMinedDepthCells = 36000;
            s.ClearMix();
            s.AddMined(basalt, 500);
            s.ForceSnapshot();
            Assert.IsFalse(w.Upgrades.EffectLocked(power), "(f)");
            Assert.AreNotEqual(v, s.PowerRowVersion, "the row changed: a new version");
            // (d) Lv50 crew, 400 m, P6, basalt + stone: the next harder ore is diamond at 1,000 m -> depth lock, no icon.
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 50);
            w.Upgrades.SetLevel("crew.power", 3);
            w.MaxMinedDepthCells = 40000;
            s.ClearMix();
            s.AddMined(basalt, 400);
            s.AddMined(stone, 200);
            s.ForceSnapshot();
            Assert.IsTrue(w.Upgrades.EffectLocked(power), "(d)");
            row = s.GetPowerRow();
            Assert.AreEqual(PowerRow.DepthLocked, row.State);
            Assert.AreEqual(1000f, row.NeedDepthMeters, 1e-3f);
            Assert.AreEqual(0, row.Material, "an ore the mine has not met is not shown");
            Assert.AreEqual(1000, row.SpeedNowPermille);
            // (h) L9 without the drill (P12): no ore is harder -> done.
            w.Upgrades.SetLevel("crew.power", 9);
            Assert.IsTrue(w.Upgrades.EffectLocked(power), "(h)");
            Assert.AreEqual(PowerRow.Done, s.GetPowerRow().State);
            Assert.IsFalse(w.Upgrades.TryBuy("crew.power"), "L10 is never sold without the drill");
        }

        [Test]
        public void PowerRowFollowsRecentMining()
        {
            // U16. The icon is the hard ore that costs the mix the most time; old digging fades x0.9 a snapshot.
            GameWorld w = HardKit.World(616);
            HardRockService s = HardKit.Of(w);
            byte basalt = HardKit.Mat(w, "Basalt");
            byte copper = HardKit.Mat(w, "CopperOre");
            s.AddMined(basalt, 100);
            s.AddMined(copper, 10);
            s.ForceSnapshot();
            Assert.AreEqual(basalt, s.GetPowerRow().Material, "100 x 2000 beats 10 x 1500");
            Assert.AreEqual(100, s.SnapshotCells(basalt));
            s.ForceSnapshot();
            Assert.AreEqual(90, s.SnapshotCells(basalt), "x0.9 after a snapshot");
            Assert.AreEqual(9, s.SnapshotCells(copper));
            // No hard cell in the mix: x1 -> x1 and locked.
            s.ClearMix();
            s.AddMined(HardKit.Mat(w, "Stone"), 600);
            s.ForceSnapshot();
            PowerRow row = s.GetPowerRow();
            Assert.AreEqual(1000, row.SpeedNowPermille);
            Assert.AreEqual(1000, row.SpeedNextPermille);
            Assert.AreNotEqual(PowerRow.Sale, row.State);
        }

        [Test]
        public void MixComesFromRealStrikesAndTheFirstSnapshotWaitsForASample()
        {
            // The Struck path: worker cells enter the mix, and the first snapshot is taken at 500 cells, not before.
            GameWorld w = HardKit.World(619);
            HardRockService s = HardKit.Of(w);
            byte basalt = HardKit.Mat(w, "Basalt");
            WorkerAgent a = HardKit.Hire(w, 30);
            StrikeResult r = new StrikeResult(w.Defs.Materials.Count);
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 1, 1, 0, -100, 1f, 0f);
            r.ByMaterial[basalt] = 499;
            w.OnStrikeCompleted(a, shape, r);
            Assert.AreEqual(0, s.SnapshotCells(basalt), "499 cells: no snapshot yet");
            Assert.IsFalse(s.PowerForSale);
            r.ByMaterial[basalt] = 1;
            w.OnStrikeCompleted(a, shape, r);
            Assert.AreEqual(500, s.SnapshotCells(basalt), "the 500th cell takes the first snapshot");
            Assert.IsTrue(s.PowerForSale);
            Assert.GreaterOrEqual(s.LastOpenedAt, 0.0);
            // The next one waits 60 s of sim time.
            r.ByMaterial[basalt] = 1000;
            w.OnStrikeCompleted(a, shape, r);
            Assert.AreEqual(500, s.SnapshotCells(basalt));
        }

        [Test]
        public void HardRockEndToEnd()
        {
            // U17 (a): Lv30 in basalt, range 0. Swing time per removed cell at P3 is twice that at P5.
            HardKit.NeedSwingPatch();
            float perCell3 = TimePerCell(0);
            float perCell5 = TimePerCell(2);
            Assert.AreEqual(2.0f, perCell3 / perCell5, 0.1f);
            // (b): 5 x 5 blows on a face that flips between stone and basalt, so the same-spot prediction is wrong every
            // time. Sum of swing lengths = base x sum of the real means - the account left over.
            GameWorld w = HardKit.World(627);
            HardRockService s = HardKit.Of(w);
            w.Upgrades.SetLevel("crew.range", 2);
            w.ApplyAllStats();
            WorkerAgent a = HardKit.Hire(w, 30);
            long fx;
            long fy;
            HardKit.Floor(w, a, out fx, out fy);
            byte stone = HardKit.Mat(w, "Stone");
            byte basalt = HardKit.Mat(w, "Basalt");
            double planned = 0.0;
            double real = 0.0;
            for (int i = 0; i < 12; i++)
            {
                HardKit.Fill(w, fx - 10, fy - 10, fx + 10, fy, (i & 1) == 0 ? stone : basalt);
                float impact;
                bool job;
                HardKit.Swing(w, a, fx, fy, out impact, out job);
                planned += a.SwingDuration;
                Assert.AreEqual(15, a.LastStrike.Removed, "three rows of five");
                real += s.MeanPermille(a.LastStrike.ByMaterial, 3) * 0.001;
            }
            Assert.AreEqual(0.0, s.ClippedSeconds, 0.0);
            Assert.AreEqual(real - s.StateOf(a).Debt, planned, 1e-3, "time per cell is conserved across wrong predictions");
            Assert.AreEqual(18.0, real, 1e-6, "6 stone blows x 1.0 + 6 basalt blows x 2.0");
        }

        private static float TimePerCell(int powerLevel)
        {
            GameWorld w = HardKit.World(617);
            w.Upgrades.SetLevel("crew.power", powerLevel);
            w.ApplyAllStats();
            WorkerAgent a = HardKit.Hire(w, 30);
            long fx;
            long fy;
            HardKit.Floor(w, a, out fx, out fy);
            byte basalt = HardKit.Mat(w, "Basalt");
            float time = 0f;
            long cells = 0;
            for (int i = 0; i < 20; i++)
            {
                HardKit.Fill(w, fx - 5, fy - 5, fx + 5, fy, basalt);
                float impact;
                bool job;
                time += HardKit.Swing(w, a, fx, fy, out impact, out job);
                cells += a.LastStrike.Removed;
            }
            Assert.AreEqual(20, cells);
            return time / cells;
        }

        [Test]
        public void HardTimingAllocatesNothing()
        {
            // U15 at the service: planning and settling 200,000 swings of 50 workers allocates nothing, with the
            // hard factor on or bypassed. (The 5,000-worker frame A/B is WP8's.)
            GameWorld w = HardKit.World(615);
            HardRockService s = HardKit.Of(w);
            byte basalt = HardKit.Mat(w, "Basalt");
            WorkerAgent[] crew = new WorkerAgent[50];
            for (int i = 0; i < crew.Length; i++)
            {
                crew[i] = HardKit.Hire(w, 30);
            }
            long fx;
            long fy;
            HardKit.Floor(w, crew[0], out fx, out fy);
            HardKit.Fill(w, fx, fy, fx, fy, basalt);
            StrikeResult r = new StrikeResult(w.Defs.Materials.Count);
            r.ByMaterial[basalt] = 9;
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 1, 1, fx, fy, 1f, 0f);
            Action run = () =>
            {
                for (int k = 0; k < 4000; k++)
                {
                    for (int i = 0; i < crew.Length; i++)
                    {
                        s.PlanSwing(crew[i], 1f, fx, fy);
                        w.OnStrikeCompleted(crew[i], shape, r);
                    }
                }
            };
            // Warm-up: the per-worker accounts and the first snapshot exist before counting.
            run();
            bool sale = w.Upgrades.ForSale(w.Defs.GetUpgrade("crew.power"));
            int version = s.PowerRowVersion;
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
            int on = GcAllocSamples(run);
            Action query = () =>
            {
                for (int i = 0; i < 10000; i++)
                {
                    sale ^= w.Upgrades.ForSale(w.Defs.GetUpgrade("crew.power"));
                    version += s.PowerRowVersion;
                    version += s.GetPowerRow().State;
                    version += s.MixPermille(1);
                }
            };
            // Warm-up: the first call of this delegate costs one runtime allocation (seen once; its JIT is the likely source), not one
            // per query. It is logged, and the 10,000 queries after it are the ones counted.
            int cold = GcAllocSamples(query);
            TestContext.WriteLine("sale gate first call: " + cold + " allocation(s)");
            int gate = GcAllocSamples(query);
            HardRockService.Bypass = true;
            int off = GcAllocSamples(run);
            HardRockService.Bypass = false;
            Assert.AreEqual(0, on, "hard timing on");
            Assert.AreEqual(0, off, "bypassed");
            Assert.AreEqual(0, gate, "sale gate and row queries");
            Assert.Greater(s.PlannedSwings, 200000);
            Assert.IsNotNull(keep[0]);
        }

        [Test]
        public void DismissedWorkerLeavesNoSwingAccount()
        {
            // The account table would otherwise grow by one entry per worker ever hired (Ids only go up).
            GameWorld w = HardKit.World(617);
            HardRockService s = HardKit.Of(w);
            WorkerAgent stay = HardKit.Hire(w, 30);
            WorkerAgent leave = HardKit.Hire(w, 30);
            long fx;
            long fy;
            HardKit.Floor(w, stay, out fx, out fy);
            s.PlanSwing(stay, 1f, fx, fy);
            s.PlanSwing(leave, 1f, fx, fy);
            Assert.AreEqual(2, s.Accounts);
            w.Crew.Dismiss(leave);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => leave.Dismissed, 120f), "setup: the dismissed worker leaves");
            Assert.AreEqual(1, s.Accounts, "the leaver's account is gone");
            Assert.IsTrue(s.StateOf(stay).Open, "the other worker's account is untouched");
        }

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
    }
}
