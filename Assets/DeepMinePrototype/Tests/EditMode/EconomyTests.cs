using System.IO;
using System.Numerics;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>The economy pass (Logs/Economy/ECONOMY_SPEC.md): depth tiers, prices, hiring, upkeep floor, save migration.</summary>
    [SpecData]
    public class EconomyRedesignTests
    {
        private static WorkerAgent HireOne(GameWorld w)
        {
            w.Recruitment.Serial++;
            Resume r = w.Recruitment.Generate(w.Recruitment.Serial, 0, w.Clock.SimTime);
            w.Recruitment.Pending.Add(r);
            w.Wallet.Earn(w.CurrentHireCost);
            return w.Hire(r);
        }

        private static void SetDepth(GameWorld w, double meters)
        {
            w.MaxMinedDepthCells = (long)System.Math.Round(meters * WorldConstants.CellsPerMeter);
            w.SyncEconomy();
        }

        [Test]
        public void TierLevelWaitsForItsDepth()
        {
            GameWorld w = TestWorlds.New();
            UpgradeDef d = w.Defs.GetUpgrade("crew.backpack");
            w.Upgrades.SetLevel("crew.recruit", 1);
            int firstDeep = 0;
            while (firstDeep < d.zones.Length && d.zones[firstDeep] == 0)
            {
                firstDeep++;
            }
            Assert.Less(firstDeep, d.zones.Length, "the track has levels beyond the first zone");
            w.Upgrades.SetLevel(d.id, firstDeep);
            w.Wallet.Earn(new BigInteger(1e15));
            SetDepth(w, 10.0);
            double need = w.Defs.Zones[d.zones[firstDeep]].depth;
            Assert.AreEqual(need, w.Upgrades.RequiredDepthMeters(d), 1e-6);
            Assert.IsTrue(w.Upgrades.DepthLocked(d));
            Assert.IsFalse(w.Upgrades.CanBuy(d));
            Assert.IsFalse(w.Upgrades.TryBuy(d.id), "a deeper tier cannot be bought however rich the mine is");
            SetDepth(w, need - 0.05);
            Assert.IsTrue(w.Upgrades.DepthLocked(d));
            SetDepth(w, need);
            Assert.IsFalse(w.Upgrades.DepthLocked(d));
            Assert.IsTrue(w.Upgrades.TryBuy(d.id));
            Assert.AreEqual(firstDeep + 1, w.Upgrades.Level(d.id));
        }

        [Test]
        public void MinerReachingADepthAlsoOpensTheTier()
        {
            GameWorld w = TestWorlds.New();
            w.MaxReachedDepthMeters = 160.0;
            w.SyncEconomy();
            Assert.AreEqual(2, w.Upgrades.CurrentZone);
            Assert.AreEqual(160.0, w.Upgrades.DepthMeters, 1e-9);
        }

        [Test]
        public void EveryTrackHasATierPerLevelAndTiersNeverGoUp()
        {
            GameDefinitions defs = TestWorlds.Defs();
            Assert.Greater(defs.Zones.Length, 5);
            for (int z = 1; z < defs.Zones.Length; z++)
            {
                Assert.Greater(defs.Zones[z].depth, defs.Zones[z - 1].depth);
                Assert.GreaterOrEqual(defs.Zones[z].marketPermille, defs.Zones[z - 1].marketPermille);
            }
            for (int i = 0; i < defs.Upgrades.Length; i++)
            {
                UpgradeDef d = defs.Upgrades[i];
                Assert.AreEqual(d.values.Length - 1, d.costs.Length, d.id + " costs");
                Assert.AreEqual(d.costs.Length, d.zones.Length, d.id + " zones");
                for (int k = 1; k < d.zones.Length; k++)
                {
                    Assert.GreaterOrEqual(d.zones[k], d.zones[k - 1], d.id + " tier order");
                    Assert.Greater(d.costs[k], 0, d.id);
                }
            }
        }

        [Test]
        public void ToolPowerArrivesBeforeItIsNeeded()
        {
            // A tier must never stop the mine: the power for each zone's host rock is in the zone itself (or earlier).
            GameDefinitions defs = TestWorlds.Defs();
            UpgradeDef power = defs.GetUpgrade("crew.power");
            // Basalt (hardness 5) from 350 m: power 5 by zone 2 (150 m).
            int needed = -1;
            for (int k = 0; k < power.zones.Length; k++)
            {
                if (power.values[k + 1] >= 5f)
                {
                    needed = power.zones[k];
                    break;
                }
            }
            Assert.GreaterOrEqual(needed, 0);
            Assert.LessOrEqual(defs.Zones[needed].depth, 150f);
        }

        [Test]
        public void PerEarnerPriceFollowsTheCrewSize()
        {
            GameWorld w = TestWorlds.New();
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.SyncEconomy();
            UpgradeDef d = w.Defs.GetUpgrade("crew.backpack");
            Assert.IsTrue(d.perEarner);
            long unit = w.Upgrades.UnitCost(d);
            Assert.AreEqual(unit, w.Upgrades.NextCost(d), "the miner alone is one earner");
            for (int i = 0; i < 4; i++)
            {
                Assert.IsNotNull(HireOne(w));
            }
            w.SyncEconomy();
            Assert.AreEqual(5, w.Upgrades.Earners);
            Assert.AreEqual(unit * 5, w.Upgrades.NextCost(d));
            UpgradeDef own = w.Defs.GetUpgrade("player.backpack");
            Assert.IsFalse(own.perEarner);
            Assert.AreEqual(w.Upgrades.UnitCost(own), w.Upgrades.NextCost(own), "the miner's own kit is not per earner");
        }

        [Test]
        public void HireBringsTheCrewGear()
        {
            GameWorld w = TestWorlds.New();
            w.Upgrades.SetLevel("crew.recruit", 1);
            long fee = w.Recruitment.HireCost(0);
            Assert.AreEqual(0, w.Upgrades.GearCentsPerEarner);
            Assert.AreEqual(fee, w.CurrentHireCost);
            UpgradeDef d = w.Defs.GetUpgrade("crew.backpack");
            long unit = w.Upgrades.UnitCost(d);
            w.Wallet.Earn(w.Upgrades.NextCost(d));
            Assert.IsTrue(w.Upgrades.TryBuy(d.id));
            Assert.AreEqual(unit, w.Upgrades.GearCentsPerEarner);
            long expected = fee + (long)System.Math.Round((double)unit * w.Defs.Recruitment.hireGearPermille / 1000.0);
            Assert.AreEqual(expected, w.CurrentHireCost);
            Assert.Greater(w.Recruitment.HireCost(100), w.Recruitment.HireCost(10), "the fee grows with the crew");
        }

        [Test]
        public void MarketMultiplierFollowsTheZoneReached()
        {
            GameWorld w = TestWorlds.New();
            SetDepth(w, 0.0);
            Assert.AreEqual(1000, w.SellMultiplierPermille);
            SetDepth(w, 360.0);
            int market = w.Defs.Zones[3].marketPermille;
            Assert.Greater(market, 1000);
            Assert.AreEqual(market, w.SellMultiplierPermille);
            w.Upgrades.SetLevel("economy.sell", 2);
            Assert.AreEqual((long)w.Upgrades.Value("economy.sell") * market / 1000, w.SellMultiplierPermille);
        }

        [Test]
        public void UpkeepNeverPushesMoneyBelowZeroAndOwesAtMostItsCap()
        {
            GameWorld w = TestWorlds.New();
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.Upgrades.SetLevel("crew.backpack", 5);
            for (int i = 0; i < 8; i++)
            {
                Assert.IsNotNull(HireOne(w));
            }
            w.Wallet.Set(BigInteger.Zero, w.Wallet.LifetimeEarnedCents, w.Wallet.LifetimeSpentCents);
            w.SyncEconomy();
            w.Upkeep.Measure();
            long perMin = w.Upkeep.TotalPerMin;
            Assert.Greater(perMin, 0);
            Assert.AreEqual(8, w.Upkeep.Workers);
            // An hour of bills with no income at all.
            double t = 1000.0;
            for (int i = 0; i <= 360; i++)
            {
                w.Upkeep.Tick(t);
                t += 10.0;
                Assert.GreaterOrEqual(w.Wallet.BalanceCents, BigInteger.Zero);
                Assert.LessOrEqual(w.Wallet.ArrearsCents, new BigInteger(perMin * w.Defs.Balance.economy.arrearsCapMinutes) + 1);
            }
            Assert.Greater(w.Wallet.UpkeepWaivedCents, BigInteger.Zero, "what is over the cap is waived");
            // The next sales pay what is owed first, then the wallet fills again: no spiral.
            BigInteger owed = w.Wallet.ArrearsCents;
            w.Wallet.Earn(owed + 12345);
            Assert.AreEqual(BigInteger.Zero, w.Wallet.ArrearsCents);
            Assert.AreEqual(new BigInteger(12345), w.Wallet.BalanceCents);
        }

        [Test]
        public void BrokeMineWithIncomeAboveUpkeepRecovers()
        {
            // Income of a little more than the upkeep each minute, starting broke and owing the cap: money grows every minute.
            GameWorld w = TestWorlds.New();
            w.Upgrades.SetLevel("crew.recruit", 1);
            for (int i = 0; i < 5; i++)
            {
                Assert.IsNotNull(HireOne(w));
            }
            w.SyncEconomy();
            w.Upkeep.Measure();
            long perMin = w.Upkeep.TotalPerMin;
            w.Wallet.Set(BigInteger.Zero, w.Wallet.LifetimeEarnedCents, w.Wallet.LifetimeSpentCents);
            w.Wallet.ArrearsCents = new BigInteger(perMin);
            double t = 500.0;
            w.Upkeep.Tick(t);
            BigInteger last = -1;
            BigInteger lastOwed = w.Wallet.ArrearsCents;
            int clearedAt = -1;
            for (int minute = 0; minute < 30; minute++)
            {
                for (int k = 0; k < 6; k++)
                {
                    t += 10.0;
                    w.Wallet.Earn(perMin * 12 / 10 / 6);
                    w.Upkeep.Tick(t);
                }
                Assert.GreaterOrEqual(w.Wallet.BalanceCents, BigInteger.Zero);
                // What is owed shrinks every minute (paid first from sales) until it is gone; then the money grows.
                Assert.LessOrEqual(w.Wallet.ArrearsCents, lastOwed, "minute " + minute);
                if (clearedAt >= 0 && minute > clearedAt + 1)
                {
                    Assert.Greater(w.Wallet.BalanceCents, last, "minute " + minute);
                }
                if (clearedAt < 0 && w.Wallet.ArrearsCents.IsZero)
                {
                    clearedAt = minute;
                }
                lastOwed = w.Wallet.ArrearsCents;
                last = w.Wallet.BalanceCents;
            }
            Assert.That(clearedAt, Is.InRange(0, 10), "a minute of upkeep owed is paid off within ten minutes at +20 %");
            Assert.AreEqual(BigInteger.Zero, w.Wallet.ArrearsCents);
        }

        [Test]
        public void SpendingIsCountedByKind()
        {
            GameWorld w = TestWorlds.New();
            w.Wallet.Earn(100000000);
            Assert.IsTrue(w.Upgrades.TryBuy("player.range"));
            w.Upgrades.SetLevel("crew.recruit", 1);
            Assert.IsNotNull(HireOne(w));
            Assert.Greater(w.Wallet.SpentBy[(int)SpendKind.Upgrade], BigInteger.Zero);
            Assert.Greater(w.Wallet.SpentBy[(int)SpendKind.Hire], BigInteger.Zero);
            Assert.AreEqual(1, w.Upgrades.Purchases);
        }

        [Test]
        public void NewTracksExtendTheOldValueTables()
        {
            // Save migration relies on this: a level saved before the economy pass keeps exactly its value.
            UpgradeTable old = JsonUtility.FromJson<UpgradeTable>(File.ReadAllText("Assets/DeepMinePrototype/Tests/EditMode/Fixtures/Upgrades_v0.json"));
            GameDefinitions defs = TestWorlds.Defs();
            for (int i = 0; i < old.upgrades.Length; i++)
            {
                UpgradeDef o = old.upgrades[i];
                UpgradeDef n = defs.GetUpgrade(o.id);
                Assert.IsNotNull(n, o.id);
                Assert.GreaterOrEqual(n.values.Length, o.values.Length, o.id);
                for (int k = 0; k < o.values.Length; k++)
                {
                    Assert.AreEqual(o.values[k], n.values[k], 1e-4f, o.id + " level " + k);
                }
            }
        }

        [Test]
        public void OldSaveKeepsItsLevelsAboveTheTierAndOwesNothing()
        {
            GameWorld a = TestWorlds.New(91);
            a.Upgrades.SetLevel("crew.recruit", 1);
            a.Upgrades.SetLevel("crew.backpack", 9);
            a.Upgrades.SetLevel("crew.range", 10);
            a.Upgrades.SetLevel("economy.sell", 9);
            a.MaxMinedDepthCells = 3000;
            SaveData d = SaveSystem.Capture(a, new SettingsSave());
            // As written before the economy pass: no schema, no arrears field.
            d.economy = 0;
            d.arrears = null;
            string json = JsonUtility.ToJson(d).Replace("\"arrears\":\"\",", "");
            SaveData parsed = JsonUtility.FromJson<SaveData>(json);
            GameWorld b = new GameWorld(TestWorlds.Load(), (ulong)parsed.seed);
            b.Terrain.UseBackgroundThreads = false;
            b.NewGame();
            SaveSystem.Apply(b, parsed);
            Assert.AreEqual(9, b.Upgrades.Level("crew.backpack"));
            Assert.AreEqual(10, b.Upgrades.Level("crew.range"));
            Assert.AreEqual(9, b.Upgrades.Level("economy.sell"));
            Assert.AreEqual(a.Upgrades.Value("crew.backpack"), b.Upgrades.Value("crew.backpack"));
            Assert.AreEqual(0, EconomyMigration.LastFromSchema);
            Assert.Greater(EconomyMigration.LastAboveTier, 0, "levels above the 30 m tier are kept, not taken away");
            Assert.AreEqual(BigInteger.Zero, b.Wallet.ArrearsCents);
            Assert.IsTrue(b.Upgrades.DepthLocked(b.Defs.GetUpgrade("crew.backpack")), "only further levels wait for the depth");
            Assert.AreEqual(30.0, b.Upgrades.DepthMeters, 1e-6);
        }

        [Test]
        public void ArrearsSurviveASave()
        {
            GameWorld a = TestWorlds.New(92);
            a.Wallet.ArrearsCents = new BigInteger(4321);
            SaveData d = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(a, new SettingsSave())));
            Assert.AreEqual(EconomyMigration.Schema, d.economy);
            GameWorld b = new GameWorld(TestWorlds.Load(), (ulong)d.seed);
            b.Terrain.UseBackgroundThreads = false;
            b.NewGame();
            SaveSystem.Apply(b, d);
            Assert.AreEqual(new BigInteger(4321), b.Wallet.ArrearsCents);
        }
    }
}
