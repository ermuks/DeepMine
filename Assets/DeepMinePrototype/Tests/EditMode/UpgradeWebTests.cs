using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// The upgrade web of the shipped tables: every upgrade has a place of its own, every node can be reached from the
    /// one a new game starts with, and a node is not for sale before a node it hangs from is owned.
    /// </summary>
    public class UpgradeWebTests
    {
        [Test]
        public void EveryUpgradeHasItsOwnPlaceInTheWeb()
        {
            GameWorld w = TestWorlds.New(4242);
            UpgradeDef[] defs = w.Defs.Upgrades;
            for (int i = 0; i < defs.Length; i++)
            {
                Assert.IsTrue(defs[i].web != null && defs[i].web.Length == 2, defs[i].id + " has a place");
                for (int k = 0; k < i; k++)
                {
                    Assert.IsFalse(defs[k].web[0] == defs[i].web[0] && defs[k].web[1] == defs[i].web[1], defs[i].id + " sits on " + defs[k].id);
                }
            }
        }

        [Test]
        public void EveryNodeIsReachedFromTheFirstOne()
        {
            GameWorld w = TestWorlds.New(4242);
            UpgradeDef[] defs = w.Defs.Upgrades;
            bool[] reached = new bool[defs.Length];
            int roots = 0;
            for (int i = 0; i < defs.Length; i++)
            {
                bool root = (defs[i].from == null || defs[i].from.Length == 0) && string.IsNullOrEmpty(defs[i].requires);
                reached[i] = root;
                roots += root ? 1 : 0;
            }
            Assert.AreEqual(1, roots, "a new game shows one node");
            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int i = 0; i < defs.Length; i++)
                {
                    if (reached[i])
                    { continue; }
                    bool ok = string.IsNullOrEmpty(defs[i].requires) || reached[IndexOf(defs, defs[i].requires)];
                    if (ok && defs[i].from != null && defs[i].from.Length > 0)
                    {
                        ok = false;
                        for (int k = 0; k < defs[i].from.Length; k++)
                        {
                            ok |= reached[IndexOf(defs, defs[i].from[k])];
                        }
                    }
                    if (ok)
                    {
                        reached[i] = true;
                        grew = true;
                    }
                }
            }
            for (int i = 0; i < defs.Length; i++)
            {
                Assert.IsTrue(reached[i], defs[i].id + " can be reached");
            }
        }

        [Test]
        public void ANodeIsNotForSaleBeforeWhatItHangsFrom()
        {
            GameWorld w = TestWorlds.New(4242);
            w.Wallet.Earn(100000000L);
            Assert.IsFalse(w.Upgrades.TryBuy("crew.recruit"), "hiring hangs from the backpack");
            Assert.IsFalse(w.Upgrades.TryBuy("player.backpack"), "the backpack hangs from the reach");
            Assert.IsTrue(w.Upgrades.TryBuy("player.range"));
            Assert.IsTrue(w.Upgrades.TryBuy("player.backpack"));
            Assert.IsTrue(w.Upgrades.TryBuy("crew.recruit"));
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "lift.speed"), "a script's purchase buys the way there");
            Assert.AreEqual(1, w.Upgrades.Level("lift.unlock"));
        }

        private static int IndexOf(UpgradeDef[] defs, string id)
        {
            for (int i = 0; i < defs.Length; i++)
            {
                if (defs[i].id == id)
                { return i; }
            }
            Assert.Fail("no upgrade " + id);
            return -1;
        }
    }
}
