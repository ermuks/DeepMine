using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class CrewCadenceTests
    {
        private static GameWorld Office()
        {
            var w = new GameWorld(TestWorlds.Load(), 611, continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            TestWorlds.AddEmployee(w);
            return w;
        }

        [Test]
        public void ExistingRangePurchasesKeepWidthAndApplyTempoOnceAcrossSaves()
        {
            var w = Office();
            var a = w.Crew.Workers[0];
            float starter = a.MineRate;
            float player = w.Player.MineRate;
            Assert.AreEqual(0, w.Upgrades.Level("crew.range"));
            Assert.AreEqual(a.Resume.mineRate, starter, .0001f);
            foreach (int rank in new[] { 1, 6, 9, 20 })
            {
                w.Upgrades.SetLevel("crew.range", rank);
                w.ApplyAllStats();
                Assert.AreEqual(rank, a.RangeLevel);
                Assert.AreEqual(starter * (1f + rank / 10f), a.MineRate, .0001f);
                Assert.AreEqual(a.MineRate, w.PreviewHire(a.Resume).MineRate);
                Assert.AreEqual(a.MineRate, w.StaffValue(a, StaffStat.Mining), .0001);
                Assert.AreEqual(player, w.Player.MineRate);
            }
            var copy = Office();
            SaveSystem.Apply(copy, SaveSystem.Capture(w, null));
            Assert.AreEqual(20, copy.Upgrades.Level("crew.range"));
            Assert.AreEqual(a.MineRate, copy.Crew.Workers[0].MineRate, .0001f);
            Assert.AreEqual(a.RangeLevel, copy.Crew.Workers[0].RangeLevel);
        }

        [Test]
        public void VeryFastWorkersStillGainTempoWithoutTwoImpactsPerStep()
        {
            var w = Office();
            var a = w.Crew.Workers[0];
            a.MaxStamina = 50;
            float previous = float.PositiveInfinity;
            foreach (float rate in new[] { 1f, 10f, 30f, 31f, 45f, 60f, 90f, 120f, 500f })
            {
                float seconds = w.HardRock.PlanSwing(a, 1f / rate, 1050, 100);
                Assert.AreEqual(1d / seconds, w.StaffSwingRate(rate, a.MaxStamina), .0001d);
                if (rate <= 30) Assert.AreEqual(1f / rate, seconds, .00001f);
                Assert.Less(seconds, previous);
                Assert.GreaterOrEqual(seconds, GameBootstrap.SimStep);
                previous = seconds;
            }
            Assert.IsTrue(w.Terrain.ReplaceCell(1050, -1, w.Defs.Materials.IdOf("Peridotite")));
            Assert.Greater(w.HardRock.PlanSwing(a, .01f, 1050, -1), w.HardRock.PlanSwing(a, .01f, 1050, 100));
        }

        [Test]
        public void ConsecutiveCutsReaimOnTheFinishingStepAndDoNotDoubleHit()
        {
            var w = Office();
            w.Upgrades.SetLevel("crew.range", 1);
            w.Upgrades.SetLevel("crew.backpack", 10);
            w.ApplyAllStats();
            var a = w.Crew.Workers[0];
            a.MineRate = 95f;
            int consecutive = 0, hits = 0;
            w.Struck += (miner, _, result) => { if (miner == a && result.Removed > 0) ++hits; };
            for (int i = 0; i < 600 && consecutive < 3; ++i)
            {
                int before = hits;
                bool swinging = a.IsSwinging;
                w.Tick(GameBootstrap.SimStep);
                Assert.LessOrEqual(hits - before, 1);
                if (swinging && a.SwingFinishedThisFrame && a.IsSwinging) ++consecutive;
            }
            Assert.GreaterOrEqual(hits, 3);
            Assert.GreaterOrEqual(consecutive, 3);
        }

        [Test]
        public void FastForwardPickAdvancesEvenWhenSamplesLandOnTheSamePose()
        {
            foreach (int fps in new[] { 30, 60, 120 })
            {
                var frame = new CharacterViewManager.MotionFrame(1f / fps, 10f, .01f);
                float phase = .9f;
                for (int i = 0; i < fps; ++i)
                {
                    float next = frame.WorkerSwing(phase, .9f, 1f / 45);
                    float advance = next >= phase ? next - phase : next + 1f - phase;
                    Assert.Greater(advance, 0f);
                    Assert.LessOrEqual(advance, .20001f);
                    phase = next;
                }
            }
            var normal = new CharacterViewManager.MotionFrame(1f / 60, 1f, .01f);
            Assert.AreEqual(.55f, normal.WorkerSwing(.4f, .55f, .25f));
            var paused = new CharacterViewManager.MotionFrame(0f, 10f, .01f);
            Assert.AreEqual(.4f, paused.WorkerSwing(.4f, .55f, .02f));
        }
    }
}
