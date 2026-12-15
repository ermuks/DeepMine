using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    public class GoalFieldTests
    {
        private const double CenterX = 9.0;

        /// <summary>12-level mine (72 m), one lift, HQ is the only sale point; workers spread over the galleries.</summary>
        private static GameWorld DeepMine(out List<Agent> agents)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(9090);
            DebugWorldTools.BuildTestMine(w, CenterX, 12, false);
            w.Paths.HierarchyMinNav = 0;
            agents = new List<Agent>();
            for (int i = 0; i < 12; i++)
            {
                int level = i + 1;
                double x = CenterX + ((i % 2 == 0) ? 1 : -1) * (4.0 + (i * 1.9) % 20.0);
                agents.Add(DebugWorldTools.SpawnWorker(w, x, -level * 6.0));
            }
            return w;
        }

        private static void Refresh(GameWorld w, double now)
        {
            w.SyncGoalField();
            w.Hierarchy.FieldRefreshNow(now);
        }

        private static PathQuery Sale(GameWorld w, Agent a, bool hierarchy, bool field)
        {
            PathQuery q = w.NewSalePointQuery(a, null, 0);
            q.AllowHierarchy = hierarchy;
            q.UseGoalField = field;
            q.MaxNodes = 5000000;
            w.Paths.RunImmediate(q);
            return q;
        }

        /// <summary>
        /// How far a planned cost may sit from flat A*. The clusters' trees are best at reference speeds; in the climbing
        /// frame a cluster offers walk and climb routes side by side, so an agent with other speeds may be handed one
        /// that is a hair slower (seen: up to 0.25 %). Without the frame the answer is the same.
        /// </summary>
        private static double Tol(GameWorld w, double cost)
        {
            return 1e-3 + cost * (w.Nav.OpenIsFrame ? 5e-3 : 1e-4);
        }

        private static void AssertExact(GameWorld w, Agent a, string label)
        {
            AssertExact(w, a, label, true);
        }

        private static void AssertExact(GameWorld w, Agent a, string label, bool fieldExpected)
        {
            PathQuery flat = Sale(w, a, false, false);
            long fieldQueries = w.Hierarchy.FieldQueries;
            PathQuery guided = Sale(w, a, true, true);
            Assert.AreEqual(flat.Status, guided.Status, label);
            if (flat.Status != QueryStatus.Succeeded)
            { return; }
            // A start right next to a sale point stays on flat A* (no hierarchy, no field); every other start uses the field.
            if (guided.UsedHierarchy && fieldExpected)
            {
                Assert.AreEqual(fieldQueries + 1, w.Hierarchy.FieldQueries, label + ": the field guided the query (ready " + w.Hierarchy.FieldReady + ", stale clusters " + w.Hierarchy.FieldBoundCount + ")");
            }
            Assert.AreEqual(flat.CostSeconds, guided.CostSeconds, Tol(w, flat.CostSeconds), label + ": same cost as flat A*");
            HierarchyTests.AssertValidPath(w, guided);
        }

        [Test]
        public void FieldIsExactAndCutsSearchWork()
        {
            List<Agent> agents;
            GameWorld w = DeepMine(out agents);
            Refresh(w, 0);
            Assert.IsTrue(w.Hierarchy.FieldReady);
            Assert.Greater(w.Hierarchy.FieldNodeCount, 50);
            long plainWork = 0;
            long fieldWork = 0;
            for (int i = 0; i < agents.Count; i++)
            {
                PathQuery flat = Sale(w, agents[i], false, false);
                Assert.AreEqual(QueryStatus.Succeeded, flat.Status);
                long a0 = w.Hierarchy.AbstractExpansions + w.Hierarchy.LocalExpansions;
                PathQuery plain = Sale(w, agents[i], true, false);
                long a1 = w.Hierarchy.AbstractExpansions + w.Hierarchy.LocalExpansions;
                PathQuery guided = Sale(w, agents[i], true, true);
                long a2 = w.Hierarchy.AbstractExpansions + w.Hierarchy.LocalExpansions;
                plainWork += a1 - a0;
                fieldWork += a2 - a1;
                Assert.AreEqual(flat.CostSeconds, plain.CostSeconds, Tol(w, flat.CostSeconds));
                Assert.AreEqual(flat.CostSeconds, guided.CostSeconds, Tol(w, flat.CostSeconds), "agent " + i);
                HierarchyTests.AssertValidPath(w, guided);
            }
            UnityEngine.Debug.Log(string.Format("[DeepMine][FieldBench] 12 sale queries in a 72 m mine: hierarchical without field {0} work | with field {1} work | field nodes {2} clusters {3} build work {4}",
                plainWork, fieldWork, w.Hierarchy.FieldNodeCount, w.Hierarchy.FieldClusterCount, w.Hierarchy.FieldSyncWork + w.Hierarchy.FieldSearchWork));
            Assert.Less(fieldWork * 5, plainWork, "the field makes sale queries much cheaper");
        }

        [Test]
        public void StaleFieldStaysExactAfterMining()
        {
            List<Agent> agents;
            GameWorld w = DeepMine(out agents);
            w.Hierarchy.FieldMaxBound = 1000;
            Refresh(w, 0);
            Assert.IsTrue(w.Hierarchy.FieldReady);
            // A new shortcut shaft from gallery 6 to the surface, a removed floor between galleries 3 and 4, a fresh dead end.
            DebugWorldTools.Carve(w, CenterX + 20.0, -36.0, CenterX + 21.6, 0.0);
            DebugWorldTools.Carve(w, CenterX - 18.0, -24.0, CenterX - 16.0, -18.0);
            DebugWorldTools.Carve(w, CenterX + 26.0, -48.0, CenterX + 31.0, -45.6);
            for (int i = 0; i < agents.Count; i++)
            {
                AssertExact(w, agents[i], "stale agent " + i);
            }
            Assert.Greater(w.Hierarchy.FieldBoundCount, 0, "changes since the snapshot are bounded, not ignored");
            Refresh(w, 1);
            Assert.AreEqual(0, w.Hierarchy.FieldBoundCount);
            for (int i = 0; i < agents.Count; i++)
            {
                AssertExact(w, agents[i], "refreshed agent " + i);
            }
        }

        [Test]
        public void FieldFollowsNewSalePoints()
        {
            List<Agent> agents;
            GameWorld w = DeepMine(out agents);
            Refresh(w, 0);
            Assert.IsTrue(w.Hierarchy.FieldReady);
            w.Facilities.Add(FacilityKind.Outpost, CenterX - 14.0, -8 * 6.0, 1.2, 0, 0);
            PathQuery afterOutpost = Sale(w, agents[9], true, true);
            Assert.AreEqual(QueryStatus.Succeeded, afterOutpost.Status);
            Assert.IsFalse(w.Hierarchy.FieldReady, "a new sale point resets the field");
            Refresh(w, 1);
            for (int i = 0; i < agents.Count; i++)
            {
                AssertExact(w, agents[i], "outpost agent " + i);
            }
        }

        [Test]
        public void FasterAgentsStayNearOptimal()
        {
            List<Agent> agents;
            GameWorld w = DeepMine(out agents);
            Refresh(w, 0);
            for (int i = 0; i < agents.Count; i += 3)
            {
                agents[i].WalkSpeed = 1.9f;
                agents[i].ClimbSpeed = 1.9f * 0.6f;
                PathQuery flat = Sale(w, agents[i], false, false);
                PathQuery guided = Sale(w, agents[i], true, true);
                Assert.AreEqual(QueryStatus.Succeeded, guided.Status);
                Assert.GreaterOrEqual(guided.CostSeconds, flat.CostSeconds - 1e-3);
                Assert.LessOrEqual(guided.CostSeconds, flat.CostSeconds * 1.03 + 1e-3);
                HierarchyTests.AssertValidPath(w, guided);
            }
        }

        private static void AskForSalePoints(GameWorld w, Agent a, int count)
        {
            for (int i = 0; i < count; i++)
            {
                PathQuery q = w.NewSalePointQuery(a, null, 0);
                w.Paths.Submit(q);
                TestWorlds.Run(w, 0.1f);
            }
        }

        [Test]
        public void ShallowMinesDoNotPayForTheField()
        {
            GameWorld w = TestWorlds.New(31);
            DebugWorldTools.BuildTestMine(w, CenterX, 1, false);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, CenterX + 8.0, -6.0);
            AskForSalePoints(w, a, 20);
            UnityEngine.Debug.Log("[DeepMine][FieldGate] shallow mine: sale query abstract expansions (avg) " + w.Hierarchy.SaleQueryWorkAvg);
            Assert.Less(w.Hierarchy.SaleQueryWorkAvg, w.Hierarchy.FieldMinQueryWork);
            Assert.AreEqual(0, w.Hierarchy.FieldNodeCount, "cheap sale queries never start field maintenance");
        }

        [Test]
        public void DeepMinesBuildTheFieldOnTheirOwn()
        {
            List<Agent> agents;
            GameWorld w = DeepMine(out agents);
            AskForSalePoints(w, agents[11], 10);
            UnityEngine.Debug.Log("[DeepMine][FieldGate] 72 m mine: sale query abstract expansions (avg) " + w.Hierarchy.SaleQueryWorkAvg);
            Assert.GreaterOrEqual(w.Hierarchy.SaleQueryWorkAvg, w.Hierarchy.FieldMinQueryWork);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.Hierarchy.FieldReady, 30f), "time-sliced field maintenance publishes a field");
            long before = w.Hierarchy.FieldQueries;
            AskForSalePoints(w, agents[10], 3);
            Assert.Greater(w.Hierarchy.FieldQueries, before, "later sale queries use it");
        }

        [Test]
        public void ARefreshInvalidatedBeforePublicationBacksOffAndSaleRoutesStayExact()
        {
            GameWorld w = DeepMine(out List<Agent> agents);
            Refresh(w, 0);
            HierarchicalPlanner h = w.Hierarchy;
            Assert.IsTrue(h.FieldReady);
            h.FieldMaxBound = 0;
            h.FieldRefreshDirty = 1;
            DebugWorldTools.Carve(w, CenterX + 20.0, -36.0, CenterX + 21.6, 0.0);
            w.Nav.Refresh();
            Assert.Greater(h.FieldBoundCount, 0);
            h.FieldTick(1, 1);
            DebugWorldTools.Carve(w, CenterX - 18.0, -24.0, CenterX - 16.0, -18.0);
            w.Nav.Refresh();
            Assert.AreEqual(0, h.FieldTick(2, 1));
            Assert.IsFalse(h.FieldReady);
            Assert.AreEqual(0, h.FieldTick(3, 1000));
            AssertExact(w, agents[11], "between refreshes", false);
            h.FieldMaxBound = 96;
            Refresh(w, 40);
            Assert.IsTrue(h.FieldReady);
            AssertExact(w, agents[11], "after retry");
        }

        [Test]
        public void DiggingUnderTheShaftKeepsTheFieldUsable()
        {
            List<Agent> agents;
            GameWorld w = DeepMine(out agents);
            Refresh(w, 0);
            for (int k = 0; k < 6; k++)
            {
                DebugWorldTools.Carve(w, CenterX - 1.7, -72.0 - (k + 1) * 0.5, CenterX + 1.7, -72.0 - k * 0.5);
                w.Nav.Refresh();
            }
            Assert.LessOrEqual(w.Hierarchy.FieldBoundCount, 12, "a fall fan-out is one bound, not one per wall cluster");
            for (int i = 0; i < agents.Count; i++)
            {
                AssertExact(w, agents[i], "dug shaft agent " + i);
            }
        }
    }
}
