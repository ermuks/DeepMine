using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// The tables the game ships with today (the [SpecData] classes run on fixed ones): they load, and the strata of
    /// Progression.json line up with the strata of WorldGen.json. No balance number is asked for here.
    /// </summary>
    public class LiveDataTests
    {
        [Test]
        public void TheShippedTablesLoadAndTheStrataLineUp()
        {
            Assert.IsFalse(TestWorlds.Spec, "this class reads the game's own data");
            GameWorld w = TestWorlds.New(4242);
            ProgressionRules r = w.Progression.Rules;
            Assert.AreEqual(w.Generator.StratumCount, r.StratumCount, "one progression stratum per generated stratum");
            for (int k = 0; k < r.StratumCount; k++)
            {
                Assert.AreEqual(r.TierOf(w.Generator.StratumMaterial(k)), r.StratumTierAt(k), "stratum " + k + " is its material's tier");
                Assert.GreaterOrEqual((int)r.StratumTierAt(k), 1, "stratum " + k + " can be mined by some worker");
                Assert.LessOrEqual((int)r.StratumTierAt(k), r.MaxTier);
            }
        }

        [Test]
        public void ANewGameStartsOnTheShippedTables()
        {
            GameWorld w = TestWorlds.New(4242);
            TestWorlds.Run(w, 2f);
            Assert.IsNotNull(w.Player);
            Assert.AreEqual(1, (int)w.Progression.StratumTier(0, -10), "the ground under the camp is first-stage ground");
        }
    }
}
