using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class CrewBreakthroughTests
    {
        // Controlled late-game stress case. Setup is never included in the
        // campaign clock. No player orders, auto throwing or relic collection.
        [TestCase(11), TestCase(12), TestCase(13), TestCase(14)]
        [Explicit("Full 100 m crew performance run, see also Playthrough --crew")]
        [Timeout(360000)]
        public void FullyEquippedCrewCutsOneBand(int next)
        {
            var w = TestWorlds.New(20261127);
            w.Paths.StepBudget = PathScheduler.GameStepBudget;
            w.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
            foreach (var d in w.Defs.Upgrades)
            {
                if (d.retired || (!d.id.StartsWith("crew.", System.StringComparison.Ordinal) && d.id != "economy.speed")) continue;
                w.Upgrades.SetLevel(d.id,w.Upgrades.SaleCap(d));
            }
            Assert.Zero(w.Upgrades.Level("crew.mineRate"));
            for (int i=0; i<22; ++i)
            {
                var resume = w.Recruitment.Generate(++w.Recruitment.Serial, w.Upgrades.Level("crew.talent"), 0);
                w.Crew.Spawn(resume, 0);
            }
            double from = w.StageDepthOf(next - 1);
            w.RestoreStage(next - 1, true, 540, -(long)(from * WorldConstants.CellsPerMeter), 0);
            w.StageUnlocked = next;
            w.StartStage();
            Assert.AreEqual(next, w.StageNumber);
            Assert.AreEqual(22,w.Crew.Count);
            Assert.AreEqual(20,w.Crew.Workers[0].RangeLevel);
            Assert.AreEqual(10,w.UnlockedSpeed);
            Assert.AreEqual(from, w.StageDeepMeters);
            int ticks = 0;
            while (ticks < 60*600 && !w.StageCleared && w.StagePhase == StagePhase.Running)
            {
                w.Tick(1f/60f);
                ++ticks;
            }
            TestContext.WriteLine($"Crew only {from} to {w.StageDeepMeters} m, {ticks} ticks, {ticks/60.0:F2} sim seconds, {ticks/600.0:F2} at 10x");
            Assert.Zero(w.Player.LifetimeStrikes);
            Assert.Zero(w.DynamiteBlasts);
            Assert.IsTrue(w.StageCleared);
            Assert.AreEqual(from + 100, w.StageDeepMeters);
        }
    }
}
