using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// D11 F-2 (WP2b T9a): an old save's crew keeps the ground it already reached. The start level is the higher of the
    /// old tool power's tier and the deepest stratum tier that can occur above the deepest dug depth. Hand values from
    /// Data/WorldGen.json: Stone's shallowest lower boundary is 35,000 - 800 - 1 = 34,199 cells, so basalt (tier 4,
    /// level 30) counts from 34,200 cells on.
    /// </summary>
    [SpecData]
    public class ProgressionMigrationDepthTests
    {
        [Test]
        public void LegacyDepthFloorBoundaries()
        {
            GameWorld w = TestWorlds.New(12345);
            // Preconditions: if the data change, the cause shows here and not as a wrong level below.
            Assert.AreEqual(3, w.CrewLegacyPower(), "crew.power 0 with the basic pickaxe is power 3");
            Assert.AreEqual(2, (int)w.Rights.MaxStratumTierAbove(34199), "34,199 cells: still above basalt's shallowest top");
            Assert.AreEqual(4, (int)w.Rights.MaxStratumTierAbove(34200), "34,200 cells: basalt may occur");
            Assert.AreEqual(20, ProgressionMigration.LegacyStartLevel(w, 2000), "power 3 (tier 3) over stone (tier 2): level 20");
            Assert.AreEqual(20, ProgressionMigration.LegacyStartLevel(w, 34199));
            Assert.AreEqual(30, ProgressionMigration.LegacyStartLevel(w, 34200), "basalt reached: level 30");
            Assert.AreEqual(30, ProgressionMigration.LegacyStartLevel(w, 40000), "Power 3 + 400 m: level 30 (D11 F-2)");
        }
    }
}
