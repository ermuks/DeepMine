using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// A crew left alone (free work, no orders from the player) keeps selling and takes one pit down around the dig front
    /// instead of scraping the whole surface a few centimetres deep.
    /// </summary>
    public class FreeWorkTests
    {
        [Test]
        public void ACrewLeftAloneTakesOnePitDown()
        {
            GameWorld w = TestWorlds.New();
            // The crew a player has after the first purchases; nothing else is bought and no order is given below.
            w.Upgrades.SetLevel("crew.range", 2);
            w.Upgrades.SetLevel("crew.backpack", 3);
            w.ApplyAllStats();
            List<WorkerAgent> crew = new List<WorkerAgent>();
            for (int i = 0; i < 6; i++)
            {
                crew.Add(DebugWorldTools.SpawnWorker(w, -0.9 + i * 0.3, 0.0));
            }
            double playerX = w.Player.Motor.X;
            long playerSwings = w.Player.SwingsExecuted;
            TestWorlds.Run(w, 300f, 1f / 30f);
            long depthAt5 = w.MaxMinedDepthCells;
            long salesAt5 = w.Sales.SalesCount;
            Assert.Greater(salesAt5, 20, "the crew sells on its own");
            Assert.IsTrue(w.HasFront, "the mine has a dig front");
            TestWorlds.Run(w, 300f, 1f / 30f);
            Assert.Greater(w.MaxMinedDepthCells, depthAt5, "five minutes later the mine is deeper");
            Assert.GreaterOrEqual(w.MaxMinedDepthCells, 120, "after ten minutes the pit is more than a metre deep (it was 30 cm when the crew only took the nearest ground)");
            Assert.Greater(w.Sales.SalesCount, salesAt5, "and the selling goes on");
            int atFront = 0;
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                Assert.Greater(a.LifetimeCellsMined, 0, "worker " + i + " mined");
                Assert.IsFalse(a.HasZone, "nobody was given an area");
                if (a.HasWorkSpot && System.Math.Abs(a.WorkNx * WorldConstants.NavCellMeters - w.FrontCellX * WorldConstants.CellSize) <= w.FrontHalfMeters + 1.5)
                {
                    atFront++;
                }
            }
            Assert.GreaterOrEqual(atFront, 4, "most of the crew works around the dig front");
            Assert.AreEqual(playerX, w.Player.Motor.X, 1e-9, "my miner was never moved");
            Assert.AreEqual(playerSwings, w.Player.SwingsExecuted, "and never swung");
        }

        [Test]
        public void TheDigFrontIsKeptInTheSave()
        {
            GameWorld w = TestWorlds.New();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, -3.0, 0.0);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.HasFront, 60f, 1f / 30f), "the first cells mined set the front");
            SaveData d = SaveSystem.Capture(w, new SettingsSave());
            GameWorld w2 = TestWorlds.New();
            SaveSystem.Apply(w2, d);
            Assert.IsTrue(w2.HasFront);
            Assert.AreEqual(w.FrontCellX, w2.FrontCellX);
            Assert.AreEqual(w.MaxMinedDepthCells, w2.MaxMinedDepthCells);
            Assert.IsNotNull(a);
        }
    }
}
