using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Workers given a work area must never end up standing in it for ever: an area with nothing left goes back to free
    /// work, a buried area is dug toward, a load is sold, and a called worker returns to work.
    /// </summary>
    public class ZoneWorkTests
    {
        /// <summary>A shaft beside the camp and a cavity under its foundation, as dug by a crew told to work "under the camp".</summary>
        private static GameWorld WorldWithCavityUnderTheCamp()
        {
            GameWorld w = TestWorlds.New();
            DebugWorldTools.Carve(w, 4.8, -1.9, 5.6, 0.0);
            DebugWorldTools.Carve(w, -2.0, -1.9, 4.8, -0.6);
            return w;
        }

        private static List<WorkerAgent> WorkersAt(GameWorld w, double y, params double[] xs)
        {
            List<WorkerAgent> list = new List<WorkerAgent>();
            for (int i = 0; i < xs.Length; i++)
            {
                list.Add(DebugWorldTools.SpawnWorker(w, xs[i], y));
            }
            return list;
        }

        [Test]
        public void WorkersInAnAreaWithNothingLeftToDigGoBackToFreeWork()
        {
            GameWorld w = WorldWithCavityUnderTheCamp();
            long foundation = TestWorlds.SolidCount(w, -240, -60, 469, -1);
            List<WorkerAgent> crew = WorkersAt(w, -1.9, 0.5, 1.5, 2.4);
            for (int i = 0; i < crew.Count; i++)
            {
                // The area holds only the open cavity and the camp foundation above it: nothing a worker may dig.
                w.Crew.SetZone(crew[i], -200, -190, 460, -5);
            }
            TestWorlds.Run(w, 40f, 1f / 30f);
            for (int i = 0; i < crew.Count; i++)
            {
                Assert.IsFalse(crew[i].HasZone, "worker " + i + ": the area has nothing to dig, so the order ends by itself");
            }
            TestWorlds.Run(w, 80f, 1f / 30f);
            for (int i = 0; i < crew.Count; i++)
            {
                Assert.Greater(crew[i].LifetimeStrikes, 0, "worker " + i + " found other ground to dig instead of standing in the cavity");
            }
            Assert.AreEqual(foundation, TestWorlds.SolidCount(w, -240, -60, 469, -1), "the camp foundation is untouched");
        }

        [Test]
        public void AWorkerWithNoWorkLeftSellsWhatItCarries()
        {
            GameWorld w = WorldWithCavityUnderTheCamp();
            List<WorkerAgent> crew = WorkersAt(w, -1.9, 1.0);
            WorkerAgent a = crew[0];
            byte soil = w.Terrain.GetMaterial(1200, -30);
            MaterialDef def = w.Defs.Materials.Get(soil);
            a.Backpack.Add(soil, 8, def.MassGrams);
            Assert.IsFalse(a.Backpack.IsEmpty);
            w.Crew.SetZone(a, -200, -190, 460, -5);
            long sales = w.Sales.SalesCount;
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.Sales.SalesCount > sales, 90f, 1f / 30f), "the half-full backpack is brought to the sale point instead of being carried about for ever");
        }

        [Test]
        public void WorkersDigTowardAnAreaThatIsBuried()
        {
            GameWorld w = TestWorlds.New();
            // Bigger picks and backpacks only so that the test is over in minutes of game time: every cell dug is carried out.
            w.Upgrades.SetLevel("crew.range", 3);
            w.Upgrades.SetLevel("crew.backpack", 6);
            w.ApplyAllStats();
            List<WorkerAgent> crew = WorkersAt(w, 0.0, 6.4, 7.4, 8.3);
            for (int i = 0; i < crew.Count; i++)
            {
                // 30 cm of soil lies over the area: nothing of it can be struck from the surface (reach ends 20 cm below the feet).
                w.Crew.SetZone(crew[i], 600, -240, 850, -31);
            }
            long before = TestWorlds.SolidCount(w, 600, -240, 850, -31);
            long above = TestWorlds.SolidCount(w, 600, -30, 850, -1);
            TestWorlds.Run(w, 30f, 1f / 30f);
            Assert.Less(TestWorlds.SolidCount(w, 600, -30, 850, -1), above, "within half a minute the crew is digging the ground over the area");
            bool reached = false;
            for (int t = 0; t < 90 && !reached; t++)
            {
                TestWorlds.Run(w, 10f, 1f / 30f);
                reached = TestWorlds.SolidCount(w, 600, -240, 850, -31) < before;
            }
            Assert.IsTrue(reached, "the crew dug its way down to the area and started on it");
            for (int i = 0; i < crew.Count; i++)
            {
                Assert.IsTrue(crew[i].HasZone, "worker " + i + " keeps the area while there is work in it");
            }
        }

        [Test]
        public void ACalledWorkerGoesBackToWorkWhenNothingIsAsked()
        {
            GameWorld w = TestWorlds.New();
            List<WorkerAgent> crew = WorkersAt(w, 0.0, 7.5);
            WorkerAgent a = crew[0];
            w.Crew.Call(a);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.State == WorkerState.WaitingNearPlayer, 20f, 1f / 30f), "the called worker comes and waits");
            TestWorlds.Run(w, 60f, 1f / 30f);
            Assert.AreNotEqual(WorkerState.WaitingNearPlayer, a.State, "but does not wait for ever");
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.LifetimeStrikes > 0, 60f, 1f / 30f), "it goes back to digging");
        }
    }
}
