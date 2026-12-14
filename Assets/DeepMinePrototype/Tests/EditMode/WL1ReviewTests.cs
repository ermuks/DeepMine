using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// W-L1 independent review (qa/wp6u_review.md, qa/wp2b_qa.md "W-L1 검토"): the two points the bundles' own tests did
    /// not reach. Expected values are worked out by hand in the comments.
    /// </summary>
    [SpecData]
    public class WL1ReviewTests
    {
        private const float Dt = 1f / 30f;

        /// <summary>A cave-free world whose crew.power stops selling at this level in the data (UpgradeDef.maxBuyLevel).</summary>
        private static GameWorld CappedWorld(ulong seed, int cap)
        {
            GameDefinitions d = TestWorlds.Load();
            if (d.WorldGen.caves == null)
            {
                d.WorldGen.caves = new CaveGenDef();
            }
            d.WorldGen.caves.enabled = false;
            UpgradeDef power = d.GetUpgrade("crew.power");
            Assert.AreEqual(-1, power.maxBuyLevel, "the shipped data has no cap (a missing json key must read -1, not 0)");
            power.maxBuyLevel = cap;
            GameWorld w = new GameWorld(d, seed);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            return w;
        }

        /// <summary>
        /// WP6u C-5 through the data and through a load (U8 only used SetSaleCap and SetLevel). crew.power has 11 values
        /// (levels 0..10, power 3..13). Cap 9: SaleCap = min(9, 10) = 9. A save at level 10 loads as level 10, value 13,
        /// chip 10/10, nothing sold. At level 8 one more level is sold (9), then nothing.
        /// </summary>
        [Test]
        public void R1_ADataSaleCapStopsSalesAndALoadKeepsTheLevelsAboveIt()
        {
            GameWorld a = TestWorlds.NewWithoutCaves(731);
            a.Upgrades.SetLevel("crew.power", 10);
            string json = JsonUtility.ToJson(SaveSystem.Capture(a, new SettingsSave()));
            GameWorld b = CappedWorld(731, 9);
            UpgradeDef d = b.Defs.GetUpgrade("crew.power");
            Assert.AreEqual(11, d.values.Length);
            Assert.AreEqual(9, b.Upgrades.SaleCap(d), "the cap comes from the data");
            SaveSystem.Apply(b, JsonUtility.FromJson<SaveData>(json));
            Assert.AreEqual(10, b.Upgrades.Level("crew.power"), "the load keeps the level above the cap");
            Assert.AreEqual(13f, b.Upgrades.Value("crew.power"), 0f, "and its effect");
            Assert.IsTrue(b.Upgrades.IsMaxed(d));
            Assert.AreEqual(10, b.Upgrades.ShownMaxLevel(d), "10/10, never 10/9");
            Assert.IsFalse(b.Upgrades.ForSale(d));
            Assert.AreEqual(-1, b.Upgrades.NextCost(d));
            b.Wallet.Earn(4000000000000000L);
            Assert.IsFalse(b.Upgrades.TryBuy("crew.power"));
            Assert.AreEqual(10, b.Upgrades.Level("crew.power"));
            // Below the cap: exactly one more level is sold. The effect rule and the depth tiers are taken out of the way.
            b.Upgrades.EffectGate = null;
            b.Upgrades.DepthMeters = 1e9;
            b.Upgrades.SetLevel("crew.recruit", 1);
            b.Upgrades.SetLevel("crew.power", 8);
            Assert.IsTrue(b.Upgrades.ForSale(d), "level 8 of 9 is on sale");
            Assert.IsTrue(b.Upgrades.TryBuy("crew.power"));
            Assert.AreEqual(9, b.Upgrades.Level("crew.power"));
            Assert.IsFalse(b.Upgrades.ForSale(d), "9 of 9: done");
            Assert.IsFalse(b.Upgrades.TryBuy("crew.power"));
            Assert.AreEqual(9, b.Upgrades.ShownMaxLevel(d));
            // No other upgrade got a cap.
            for (int i = 0; i < b.Defs.Upgrades.Length; i++)
            {
                UpgradeDef o = b.Defs.Upgrades[i];
                if (o.id != "crew.power")
                {
                    Assert.AreEqual(UpgradeService.MaxLevel(o), b.Upgrades.SaleCap(o), o.id);
                }
            }
        }
    }
}
