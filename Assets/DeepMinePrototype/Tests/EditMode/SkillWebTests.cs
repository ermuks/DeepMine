using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// The skill web as shipped: skills open only through the web (a parent, a level of
    /// another skill, the tile before), never through a stage. Places, prices, needs, no dead end, and the moment a deep
    /// node opens.
    /// </summary>
    [StageRules]
    public class SkillWebTests
    {
        private static bool InWeb(UpgradeDef d)
        {
            return !d.retired && d.web != null && d.web.Length >= 2;
        }

        private static int Tiles(UpgradeDef d)
        {
            return UpgradeService.TierCount(d.costs.Length);
        }

        private static Vector2 Spot(UpgradeDef d, int tier)
        {
            return tier == 0 ? new Vector2(d.web[0], d.web[1]) : new Vector2(d.webMore[2 * tier - 2], d.webMore[2 * tier - 1]);
        }

        [Test]
        public void EveryTileHasRoomAndEveryPriceHasATile()
        {
            GameWorld w = TestWorlds.New();
            UpgradeDef[] defs = w.Defs.Upgrades;
            for (int i = 0; i < defs.Length; i++)
            {
                UpgradeDef d = defs[i];
                if (!InWeb(d))
                { continue; }
                int more = d.webMore != null ? d.webMore.Length / 2 : 0;
                Assert.AreEqual(w.Upgrades.SaleCap(d), d.costs.Length, d.id + ": one price per level sold");
                Assert.AreEqual(Tiles(d), 1 + more, d.id + ": one place per visible tile");
                for (int k = 1; k < d.costs.Length; k++)
                {
                    Assert.GreaterOrEqual(d.costs[k], d.costs[k - 1], d.id + " level " + (k + 1) + " is not cheaper than the one before");
                }
                for (int t = 0; t < Tiles(d); t++)
                {
                    for (int j = 0; j <= i; j++)
                    {
                        if (!InWeb(defs[j]))
                        { continue; }
                        int last = j == i ? t : Tiles(defs[j]);
                        for (int u = 0; u < last; u++)
                        {
                            float gap = Vector2.Distance(Spot(d, t), Spot(defs[j], u));
                            Assert.GreaterOrEqual(gap, 0.87f, d.id + " tile " + (t + 1) + " is too close to " + defs[j].id + " tile " + (u + 1));
                        }
                    }
                }
            }
        }

        [Test]
        public void EveryNeedNamesALaterTileAndALevelThatIsSold()
        {
            GameWorld w = TestWorlds.New();
            UpgradeDef[] defs = w.Defs.Upgrades;
            int count = 0;
            for (int i = 0; i < defs.Length; i++)
            {
                UpgradeDef d = defs[i];
                if (d.needs == null)
                { continue; }
                for (int k = 0; k < d.needs.Length; k++)
                {
                    SkillNeed n = d.needs[k];
                    Assert.IsTrue(InWeb(d), d.id + " has needs, so it is in the web");
                    Assert.GreaterOrEqual(n.tier, 1, d.id + ": the first tile's condition is \"requires\"");
                    Assert.Less(n.tier, Tiles(d), d.id + ": a need of a tile that exists");
                    UpgradeDef other = w.Defs.GetUpgrade(n.id);
                    Assert.IsNotNull(other, d.id + " needs " + n.id);
                    Assert.IsTrue(InWeb(other), d.id + " needs " + n.id + ", which is in the web");
                    Assert.AreNotEqual(d.id, n.id, d.id + " does not wait for itself");
                    Assert.LessOrEqual(n.level, w.Upgrades.SaleCap(other), d.id + " needs a level of " + n.id + " that is sold");
                    count++;
                }
            }
            Assert.AreEqual(22, count, "all needs in the paced skill web");
        }

        [Test]
        public void BuyingWhatIsOpenReachesEveryLevelOfEverySkill()
        {
            // Money aside: whatever the web lets be bought, one level at a time, until nothing changes. A cycle of needs
            // or a level nobody can reach stops it short.
            GameWorld w = TestWorlds.New();
            w.Upgrades.EffectGate = null;
            UpgradeDef[] defs = w.Defs.Upgrades;
            bool grew = true;
            int rounds = 0;
            while (grew && rounds++ < 10000)
            {
                grew = false;
                for (int i = 0; i < defs.Length; i++)
                {
                    UpgradeDef d = defs[i];
                    if (!InWeb(d) || !w.Upgrades.ForSale(d))
                    { continue; }
                    w.Upgrades.SetLevel(d.id, w.Upgrades.Level(d.id) + 1);
                    grew = true;
                }
            }
            for (int i = 0; i < defs.Length; i++)
            {
                if (InWeb(defs[i]))
                {
                    Assert.AreEqual(w.Upgrades.SaleCap(defs[i]), w.Upgrades.Level(defs[i].id), defs[i].id + " reaches its last level");
                }
            }
        }

        [Test]
        public void ANewGameShowsOneSkillAndNoStageOpensOne()
        {
            GameWorld w = TestWorlds.New();
            w.Wallet.Earn(4000000000000000000L);
            UpgradeDef[] defs = w.Defs.Upgrades;
            for (int i = 0; i < defs.Length; i++)
            {
                if (InWeb(defs[i]))
                {
                    Assert.AreEqual(defs[i].id == "player.range", w.Upgrades.RequirementMet(defs[i]), defs[i].id + " on a new game");
                }
            }
            // Stage 5 paid for: nothing else is open. Only skills open skills.
            w.StageUnlocked = 5;
            for (int i = 0; i < defs.Length; i++)
            {
                if (InWeb(defs[i]))
                {
                    Assert.AreEqual(defs[i].id == "player.range", w.Upgrades.RequirementMet(defs[i]), defs[i].id + " after stages were paid for");
                }
            }
        }

        [Test]
        public void ADeepNodeOpensExactlyWhenItsParentReachesTheLevel()
        {
            // crew.moveSpeed hangs from crew.backpack and waits for it at 12: at 11 it is not sold, the purchase of the
            // 12th level opens it.
            GameWorld w = TestWorlds.New();
            w.Wallet.Earn(4000000000000000000L);
            UpgradeDef walk = w.Defs.GetUpgrade("crew.moveSpeed");
            Assert.AreEqual("crew.backpack", walk.requires);
            Assert.AreEqual(12, walk.requiresLevel);
            OpenTheCrewBackpackTo(w, 11);
            Assert.IsFalse(w.Upgrades.ForSale(walk), "the crew's backpack at 11");
            string id;
            int level;
            Assert.IsTrue(w.Upgrades.FirstUnmet(walk, out id, out level));
            Assert.AreEqual("crew.backpack", id, "the card names the skill it waits for");
            Assert.AreEqual(12, level, "and the level");
            Assert.IsFalse(w.Upgrades.TryBuy("crew.moveSpeed"));
            // Level 12 now begins another tile, so it also needs crew range 12.
            Assert.IsTrue(w.Upgrades.FirstUnmet(w.Defs.GetUpgrade("crew.backpack"), out id, out level));
            Assert.AreEqual("crew.range", id);
            Assert.AreEqual(12, level);
            while (w.Upgrades.Level("crew.range") < level)
                Assert.IsTrue(w.Upgrades.TryBuy("crew.range"));
            Assert.IsTrue(w.Upgrades.TryBuy("crew.backpack"), "the 12th level of the crew's backpack");
            Assert.IsTrue(w.Upgrades.ForSale(walk), "opens it at once");
            Assert.IsTrue(w.Upgrades.TryBuy("crew.moveSpeed"));
            Assert.AreEqual(1, w.Upgrades.Level("crew.moveSpeed"));
        }

        [Test]
        public void ALaterTileOfAChainWaitsForItsNeedAndOnlyForIt()
        {
            // Levels 1-6 open with the backpack. Level 7 (third tile) waits for haggling level 3,
            // whatever money and stages say.
            GameWorld w = TestWorlds.New();
            w.Wallet.Earn(4000000000000000000L);
            UpgradeDef sell = w.Defs.GetUpgrade("economy.sell");
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.backpack"));
            for (int k = 0; k < 6; k++)
            {
                Assert.IsTrue(w.Upgrades.TryBuy("economy.sell"), "level " + (k + 1));
            }
            Assert.IsFalse(w.Upgrades.ForSale(sell), "the third tile waits");
            string id;
            int level;
            Assert.IsTrue(w.Upgrades.FirstUnmet(sell, out id, out level));
            Assert.AreEqual("player.haggle", id);
            Assert.AreEqual(3, level);
            w.StageUnlocked = 20;
            Assert.IsFalse(w.Upgrades.ForSale(sell), "a stage does not open it");
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.haggle"), "the way to haggling is bought");
            while (w.Upgrades.Level("player.haggle") < 2)
            {
                Assert.IsTrue(w.Upgrades.TryBuy("player.haggle"));
            }
            Assert.IsFalse(w.Upgrades.ForSale(sell), "at 2 not yet");
            Assert.IsTrue(w.Upgrades.TryBuy("player.haggle"));
            Assert.IsTrue(w.Upgrades.ForSale(sell), "at 3 it opens");
            Assert.IsTrue(w.Upgrades.TryBuy("economy.sell"));
            Assert.AreEqual(7, w.Upgrades.Level("economy.sell"));
        }

        [Test]
        public void ASaveFromTheOldWebConvertsExcessPurchasesOnceAndNeverLocksForGood()
        {
            // Before: crew.talent hung from crew.slots, dynamite went to 10 levels and crew.power to 10.
            GameWorld a = TestWorlds.New();
            a.Upgrades.SetLevel("crew.recruit", 1);
            a.Upgrades.SetLevel("crew.slots", 7);
            a.Upgrades.SetLevel("crew.talent", 3);
            a.Upgrades.SetLevel("player.dynamite", 1);
            a.Upgrades.SetLevel("crew.dynamite", 1);
            a.Upgrades.SetLevel("crew.power", 10);
            SaveData old = SaveSystem.Capture(a, null);
            old.upgrades.Find(e => e.id == "player.dynamite").level = 8;
            old.upgrades.Find(e => e.id == "crew.slots").level = 8;
            string json = JsonUtility.ToJson(old);
            GameWorld b = TestWorlds.New();
            SaveSystem.Apply(b, JsonUtility.FromJson<SaveData>(json));
            Assert.AreEqual(3, b.Upgrades.Level("crew.talent"), "owned levels stay");
            Assert.AreEqual(1, b.Upgrades.Level("player.dynamite"));
            Assert.AreEqual(4, b.Upgrades.Level("player.dynamiteInterval"));
            Assert.AreEqual(3, b.Upgrades.Level("player.dynamiteRadius"));
            Assert.AreEqual(0, b.Upgrades.Level("crew.dynamite"));
            Assert.AreEqual(7, b.Upgrades.Level("crew.slots"));
            Assert.AreEqual(a.Wallet.BalanceCents + 1850000, b.Wallet.BalanceCents);
            var c = TestWorlds.New();
            SaveSystem.Apply(c, SaveSystem.Capture(b, null));
            Assert.AreEqual(b.Wallet.BalanceCents, c.Wallet.BalanceCents);
            Assert.AreEqual(4, c.Upgrades.Level("player.dynamiteInterval"));
            Assert.AreEqual(10, b.Upgrades.Level("crew.power"));
            Assert.IsTrue(b.Upgrades.IsMaxed(b.Defs.GetUpgrade("player.dynamite")), "nothing more is sold");
            Assert.IsTrue(b.Upgrades.IsMaxed(b.Defs.GetUpgrade("crew.power")));
            UpgradeDef talent = b.Defs.GetUpgrade("crew.talent");
            Assert.IsFalse(b.Upgrades.RequirementMet(talent), "its new parent (the crew's reach) is not owned");
            b.Wallet.Earn(4000000000000000000L);
            Assert.IsTrue(b.Upgrades.TryBuy("crew.range"), "the parent can be bought");
            Assert.IsTrue(b.Upgrades.TryBuy("crew.talent"), "and then the skill again");
            Assert.AreEqual(4, b.Upgrades.Level("crew.talent"));
        }

        [Test]
        public void HagglingMultipliesTheSalePriceOnTopOfTheSaleMultiplier()
        {
            GameWorld w = TestWorlds.New();
            UpgradeDef haggle = w.Defs.GetUpgrade("player.haggle");
            Assert.IsNotNull(haggle);
            Assert.IsTrue(InWeb(haggle));
            w.Upgrades.SetLevel("economy.sell", 5);
            double before = (double)w.SellMultiplierPermille;
            w.Upgrades.SetLevel("player.haggle", 5);
            double after = (double)w.SellMultiplierPermille;
            Assert.AreEqual(before * haggle.values[5] / 1000.0, after, before * 0.002 + 2.0, "x" + haggle.values[5] / 1000.0);
        }

        [Test]
        public void AllPostsOpenForDepthAndLeaveMoneyForSkills()
        {
            GameWorld w = TestWorlds.New();
            long[] p = w.Stage.unlockCents;
            Assert.AreEqual(w.FinalStageNumber - 1, p.Length, "one entry fee up to the oil field");
            for (int i = 0; i < p.Length; i++)
                Assert.Zero(p[i], "Depth alone opens stage " + (i + 2));
        }

        /// <summary>The crew's backpack to a level, each level bought with what the web asks for first.</summary>
        private static void OpenTheCrewBackpackTo(GameWorld w, int level)
        {
            while (w.Upgrades.Level("crew.backpack") < level)
            {
                int before = w.Upgrades.Level("crew.backpack");
                Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.backpack"), "crew.backpack level " + (before + 1));
                Assert.AreEqual(before + 1, w.Upgrades.Level("crew.backpack"));
            }
        }
    }
}
