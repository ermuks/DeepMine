using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    public class CrewTests
    {
        private static GameWorld WithMoney()
        {
            GameWorld w = TestWorlds.New();
            w.Wallet.Earn(1000000000);
            return w;
        }

        [Test]
        public void NoResumesBeforeHiringIsUnlocked()
        {
            GameWorld w = TestWorlds.New();
            for (int i = 0; i < 600; i++)
            {
                w.Tick(1f);
            }
            Assert.AreEqual(0, w.Recruitment.Pending.Count);
            w.Wallet.Earn(1000000);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.recruit"));
            w.Tick(0.1f);
            Assert.AreEqual(1, w.Recruitment.Pending.Count, "first resume right after unlocking");
        }

        [Test]
        public void ResumesAreDeterministicAndStatsInRange()
        {
            GameWorld w = TestWorlds.New();
            Resume a = w.Recruitment.Generate(7, 0, 0);
            Resume b = w.Recruitment.Generate(7, 0, 0);
            Assert.AreEqual(JsonUtility.ToJson(a), JsonUtility.ToJson(b));
            for (int i = 1; i < 200; i++)
            {
                Resume r = w.Recruitment.Generate(i, 0, 0);
                Assert.That(r.mineRate, Is.InRange(0.5f, 2.0f));
                Assert.That(r.moveKmh, Is.InRange(3f, 7f));
                Assert.That(r.maxStamina, Is.InRange(50f, 200f));
            }
        }

        [Test]
        public void MoreThanThreeWorkersCanBeHired()
        {
            GameWorld w = WithMoney();
            w.Upgrades.TryBuy("crew.recruit");
            for (int i = 0; i < 6; i++)
            {
                w.Recruitment.Pending.Add(w.Recruitment.Generate(100 + i, 0, 0));
            }
            int hired = 0;
            while (w.Recruitment.Pending.Count > 0)
            {
                Assert.IsNotNull(w.Hire(w.Recruitment.Pending[0]));
                hired++;
            }
            Assert.GreaterOrEqual(hired, 6);
            Assert.AreEqual(hired, w.Crew.Count);
        }

        [Test]
        public void CrewMinesSellsAndNoCellIsPaidTwice()
        {
            GameWorld w = WithMoney();
            w.Upgrades.TryBuy("crew.recruit");
            long soldCells = 0;
            w.Sold += (a, r, f) => soldCells += r.CellsSold;
            for (int i = 0; i < 4; i++)
            {
                DebugWorldTools.SpawnWorker(w, 4.0 + i * 0.2, 0.0);
            }
            long removedBefore = w.Terrain.TotalCellsRemoved;
            long vanishedBefore = w.Mining.TotalCellsVanished;
            TestWorlds.Run(w, 150f, 1f / 30f);
            long inBags = 0;
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                inBags += w.Crew.Workers[i].Backpack.TotalCells;
            }
            long removed = w.Terrain.TotalCellsRemoved - removedBefore;
            Assert.Greater(removed, 50, "workers dig on their own");
            Assert.Greater(soldCells, 0, "workers return and sell automatically");
            // Leftovers swept after a strike go into the backpack too (what does not fit stays in the ground).
            long vanished = w.Mining.TotalCellsVanished - vanishedBefore;
            Assert.AreEqual(removed, soldCells + inBags + vanished, "every removed cell is either sold once, still carried, or swept away unpaid");
        }

        [Test]
        public void DismissedWorkerSellsFirstThenLeaves()
        {
            GameWorld w = WithMoney();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 6.0, 0.0);
            byte coal = w.Defs.Materials.IdOf("Coal");
            a.Backpack.Add(coal, 5, w.Defs.Materials.Get(coal).MassGrams);
            System.Numerics.BigInteger expected = w.Wallet.BalanceCents + w.Sales.Quote(a.Backpack, w.SellMultiplierPermille);
            w.Crew.Dismiss(a);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.Dismissed, 60f));
            Assert.AreEqual(0, w.Crew.Count);
            Assert.AreEqual(expected, w.Wallet.BalanceCents);
        }

        [Test]
        public void SeveralWorkersCanBeCalledAtOnce()
        {
            GameWorld w = WithMoney();
            for (int i = 0; i < 3; i++)
            {
                DebugWorldTools.SpawnWorker(w, 8.0 + i, 0.0);
            }
            TestWorlds.Run(w, 5f);
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                w.Crew.Call(w.Crew.Workers[i]);
            }
            bool all = TestWorlds.RunUntil(w, () =>
            {
                for (int i = 0; i < w.Crew.Workers.Count; i++)
                {
                    if (w.Crew.Workers[i].State != WorkerState.WaitingNearPlayer)
                    { return false; }
                }
                return true;
            }, 60f);
            Assert.IsTrue(all);
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                Assert.Less(w.Crew.Workers[i].Foot.DistanceTo(w.Player.Foot), 3.0);
            }
        }

        [Test]
        public void MoodValuesNeverChangeWorkOutput()
        {
            long a = RunWithMood(0f);
            long b = RunWithMood(100f);
            Assert.Greater(a, 0);
            Assert.AreEqual(a, b, "hunger/fatigue 100 must not change efficiency");
        }

        private static long RunWithMood(float value)
        {
            GameWorld w = TestWorlds.New(21);
            w.Dialogue.Enabled = false;
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 5.0, 0.0);
            for (int i = 0; i < 1200; i++)
            {
                a.Mood.hunger = value;
                a.Mood.fatigue = value;
                a.Mood.thirst = value;
                a.Mood.mood = 100f - value;
                w.Tick(1f / 20f);
            }
            return a.LifetimeCellsMined;
        }
    }
}
