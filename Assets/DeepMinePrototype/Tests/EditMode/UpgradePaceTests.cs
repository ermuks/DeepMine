using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public class UpgradePaceTests
    {
        [Test]
        public void CrewHiringUsesTheCampaignRateAndSaturatesSafely()
        {
            var w = TestWorlds.New();
            Assert.AreEqual(25000L, w.Recruitment.HireCost(0));
            Assert.AreEqual(56250L, w.Recruitment.HireCost(1));
            Assert.AreEqual(284766L, w.Recruitment.HireCost(3));
            Assert.AreEqual(long.MaxValue / 2, w.Recruitment.HireCost(1000));
        }

        [Test]
        public void ThreeThenTwoThenOneWithNoExtraOrMissingLevels()
        {
            int[] expected = { 3, 3, 3, 2, 2, 2, 1, 1, 1, 1, 1 };
            int level = 0;
            for (int tile = 0; tile < expected.Length; tile++)
            {
                Assert.AreEqual(level + 1, UpgradeService.FirstLevelOfTier(tile));
                for (int i = 0; i < expected[tile]; i++, level++)
                {
                    Assert.AreEqual(tile, UpgradeService.TierForNext(level));
                    Assert.AreEqual(tile + 1, UpgradeService.TierCount(level + 1));
                }
            }
            Assert.AreEqual(20, level);
        }

        [TestCase("crew.slots", 7)]
        [TestCase("economy.speed", 9)]
        [TestCase("player.dynamiteRadius", 7)]
        [TestCase("player.dynamiteInterval", 7)]
        public void UtilityPricesRiseSteeplyAndEveryPurchaseChangesTheStat(string id, int levels)
        {
            var w = TestWorlds.New();
            w.RestoreStage(1,false,540,0,0); // Compare the complete post-introduction price table.
            var d = w.Defs.GetUpgrade(id);
            Assert.AreEqual(levels, w.Upgrades.SaleCap(d));
            w.Wallet.Earn(400000000000000L);
            for (int n = 0; n < levels; n++)
            {
                float previous = w.Upgrades.Value(id);
                // From 300 m onward the ore mix plateaus. Keep a large early jump
                // and a rising price even for the last steps from 6x to 10x.
                if (n > 0 && id == "economy.speed" && n >= 5)
                    Assert.GreaterOrEqual(d.costs[n] * 10L, d.costs[n-1] * 13L);
                else if (n > 0)
                    Assert.Greater(d.costs[n], d.costs[n-1] * 5L);
                Assert.IsTrue(DebugWorldTools.BuyWithChain(w, id), id + " Lv" + (n + 1));
                float next = w.Upgrades.Value(id);
                if (id == "player.dynamiteInterval") Assert.Less(next, previous);
                else Assert.Greater(next, previous);
            }
            Assert.IsFalse(w.Upgrades.TryBuy(id));
            if (id == "crew.slots") Assert.AreEqual(w.Stage.resumeCount, w.HiresPerRound);
            if (id == "economy.speed") Assert.AreEqual(10, w.UnlockedSpeed);
        }

        [Test]
        public void BothBranchesStartFromOnePermanentUnlock()
        {
            var w = TestWorlds.New();
            w.RestoreStage(1,false,540,0,0);
            w.Wallet.Earn(100000000L);
            Assert.IsFalse(w.Upgrades.TryBuy("crew.dynamite"));
            Assert.IsFalse(w.Upgrades.TryBuy("player.dynamiteInterval"));
            Assert.IsFalse(w.Upgrades.TryBuy("player.dynamiteRadius"));
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.dynamite"));
            Assert.IsTrue(w.AutoDynamiteUnlocked);
            Assert.AreEqual(18f, w.DynamiteIntervalSeconds);
            Assert.AreEqual(.45f, w.DynamiteRadiusMeters);
            Assert.IsFalse(w.Upgrades.TryBuy("player.dynamite"));
            Assert.IsTrue(w.Upgrades.TryBuy("player.dynamiteRadius"));
            Assert.AreEqual(18f, w.DynamiteIntervalSeconds);
            Assert.AreEqual(.5f, w.DynamiteRadiusMeters);
            Assert.IsTrue(w.Upgrades.TryBuy("player.dynamiteInterval"));
            Assert.AreEqual(15f, w.DynamiteIntervalSeconds);
            Assert.AreEqual(.5f, w.DynamiteRadiusMeters);
        }
    }
}
