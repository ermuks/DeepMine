using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>The crew stops at Balance.maxWorkers; crews grow through swing speed and mining area upgrades instead.</summary>
    public class CrewLimitTests
    {
        private static Resume PendingResume(GameWorld w)
        {
            w.Recruitment.Serial++;
            Resume r = w.Recruitment.Generate(w.Recruitment.Serial, 0, w.Clock.SimTime);
            w.Recruitment.Pending.Add(r);
            return r;
        }

        [Test]
        public void DefaultLimitIsOneThousand()
        {
            GameWorld w = TestWorlds.New(5151);
            Assert.AreEqual(1000, w.MaxWorkers);
        }

        [Test]
        public void HiringStopsAtTheLimitButReplacingStillWorks()
        {
            GameWorld w = TestWorlds.New(5252);
            int saved = w.Defs.Balance.maxWorkers;
            try
            {
                w.Defs.Balance.maxWorkers = 3;
                w.Wallet.Earn(new System.Numerics.BigInteger(1000000000000L));
                WorkerAgent first = DebugWorldTools.SpawnWorker(w, 2.0, 0.0);
                DebugWorldTools.SpawnWorker(w, 3.0, 0.0);
                Assert.AreEqual(1, w.WorkerRoom(null));
                Assert.IsNotNull(w.Hire(PendingResume(w)), "the third worker fits");
                Assert.AreEqual(0, w.WorkerRoom(null));
                Resume extra = PendingResume(w);
                Assert.IsNull(w.Hire(extra), "a fourth worker does not");
                Assert.AreEqual(3, w.Crew.Count);
                Assert.IsTrue(w.Recruitment.Pending.Contains(extra), "a refused hire keeps the resume");
                WorkerAgent replacement = w.Hire(extra, first);
                Assert.IsNotNull(replacement, "replacing a worker is allowed at the limit");
                w.Crew.Dismiss(first);
                Assert.AreEqual(3, w.Crew.ActiveCount, "the dismissed worker no longer counts");
                Assert.AreEqual(0, w.WorkerRoom(null));
            }
            finally
            {
                w.Defs.Balance.maxWorkers = saved;
            }
        }

        [Test]
        public void CrewSwingSpeedUpgradeMultipliesEveryWorker()
        {
            GameWorld w = TestWorlds.New(5353);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 2.0, 0.0);
            WorkerAgent b = DebugWorldTools.SpawnWorker(w, 3.0, 0.0);
            w.ApplyAllStats();
            Assert.AreEqual(a.Resume.mineRate, a.MineRate, 1e-5f, "level 0: the resume's own speed");
            w.Upgrades.SetLevel("crew.mineRate", 3);
            w.ApplyAllStats();
            Assert.AreEqual(a.Resume.mineRate * 1.8f, a.MineRate, 1e-4f);
            Assert.AreEqual(b.Resume.mineRate * 1.8f, b.MineRate, 1e-4f);
        }
    }
}
