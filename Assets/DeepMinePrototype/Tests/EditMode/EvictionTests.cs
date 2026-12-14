using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    public class EvictionTests
    {
        private static readonly double[][] Starts = { new[] { -1.0, 0.0 }, new[] { 39.0, -8.0 }, new[] { -18.0, -30.0 }, new[] { 25.0, -24.0 } };
        private static readonly double[][] Goals = { new[] { -15.0, -32.0 }, new[] { 38.0, -24.0 }, new[] { 11.0, -40.0 }, new[] { 18.7, -18.0 } };

        private static void EvictEverything(GameWorld w)
        {
            w.Nav.ChunkSoftCap = 0;
            w.Nav.ChunkMinAge = 0;
            w.Hierarchy.ClusterSoftCap = 0;
            w.Hierarchy.ClusterMinAge = 0;
            for (int i = 0; i < 8; i++)
            {
                w.Nav.EvictChunks(1 << 20);
                w.Hierarchy.EvictClusters(1 << 20);
            }
        }

        private static List<float> Costs(GameWorld w, bool hierarchy)
        {
            List<float> costs = new List<float>();
            for (int i = 0; i < Starts.Length; i++)
            {
                TestWorlds.PlaceAt(w, w.Player, Starts[i][0], Starts[i][1]);
                for (int j = 0; j < Goals.Length; j++)
                {
                    PathQuery q = HierarchyTests.NodeQuery(w, w.Player, Goals[j][0], Goals[j][1], hierarchy);
                    costs.Add(q.Status == QueryStatus.Succeeded ? q.CostSeconds : -1f);
                    if (q.Status == QueryStatus.Succeeded)
                    {
                        HierarchyTests.AssertValidPath(w, q);
                    }
                }
            }
            return costs;
        }

        [Test]
        public void PathsStayExactWhenEverythingIsEvicted()
        {
            GameWorld w = HierarchyTests.Maze();
            List<float> flat = Costs(w, false);
            List<float> before = Costs(w, true);
            int chunks = w.Nav.ChunkCount;
            int clusters = w.Hierarchy.ClusterCount;
            EvictEverything(w);
            Assert.Less(w.Nav.ChunkCount, chunks / 4, "nav chunks were evicted");
            Assert.Less(w.Hierarchy.ClusterCount, clusters / 4, "clusters were evicted");
            List<float> after = Costs(w, true);
            for (int i = 0; i < flat.Count; i++)
            {
                Assert.AreEqual(flat[i], before[i], 1e-3f + flat[i] * 1e-4f, "route " + i + " before eviction");
                Assert.AreEqual(flat[i], after[i], 1e-3f + flat[i] * 1e-4f, "route " + i + " after eviction");
            }
        }

        [Test]
        public void DiggingInsideAnEvictedChunkReachesThePlanner()
        {
            GameWorld w = HierarchyTests.Maze();
            TestWorlds.PlaceAt(w, w.Player, 38.0, -32.0);
            PathQuery warm = HierarchyTests.NodeQuery(w, w.Player, 38.0, 0.0, true);
            Assert.AreEqual(QueryStatus.Succeeded, warm.Status);
            int clusters = w.Hierarchy.ClusterCount;
            // Drop the nav chunks only: the planner keeps its built clusters and cached trees.
            w.Nav.ChunkSoftCap = 0;
            w.Nav.ChunkMinAge = 0;
            w.Nav.EvictChunks(1 << 20);
            Assert.AreEqual(clusters, w.Hierarchy.ClusterCount);
            long dirtied = w.Hierarchy.ClustersDirtied;
            // A shortcut shaft dug where no nav chunk exists any more.
            DebugWorldTools.Carve(w, 36.5, -32.0, 38.5, 0.0);
            w.Nav.Refresh();
            Assert.Greater(w.Hierarchy.ClustersDirtied, dirtied, "edits in absent chunks still invalidate planner clusters");
            PathQuery hier = HierarchyTests.NodeQuery(w, w.Player, 38.0, 0.0, true);
            PathQuery flat = HierarchyTests.NodeQuery(w, w.Player, 38.0, 0.0, false);
            Assert.AreEqual(QueryStatus.Succeeded, hier.Status);
            Assert.AreEqual(flat.CostSeconds, hier.CostSeconds, 1e-3f + flat.CostSeconds * 1e-4f);
            Assert.Less(hier.CostSeconds, warm.CostSeconds - 1f, "the new shaft is used");
            HierarchyTests.AssertValidPath(w, hier);
        }

        [Test]
        public void TimeSlicedQuerySurvivesEvictionBetweenFrames()
        {
            GameWorld w = HierarchyTests.Maze();
            TestWorlds.PlaceAt(w, w.Player, -18.0, -30.0);
            PathQuery flat = HierarchyTests.NodeQuery(w, w.Player, 38.0, -24.0, false);
            int gx;
            int gy;
            Assert.IsTrue(w.FindStandNodeNear(38.0, -24.0, out gx, out gy));
            PathQuery q = w.NewQuery(w.Player, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = 2000000;
            w.Paths.ClearCache();
            w.Paths.BudgetPerFrame = 40;
            w.Paths.Submit(q);
            int frames = 0;
            while (!q.IsDone && frames < 100000)
            {
                w.Paths.Tick();
                EvictEverything(w);
                frames++;
            }
            Assert.IsTrue(q.UsedHierarchy);
            Assert.Greater(frames, 3, "the query really ran over several frames");
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            Assert.AreEqual(flat.CostSeconds, q.CostSeconds, 1e-3f + flat.CostSeconds * 1e-4f);
            HierarchyTests.AssertValidPath(w, q);
        }

        [Test]
        public void GoalFieldClustersAreNotEvicted()
        {
            GameWorld w = TestWorlds.New(9090);
            DebugWorldTools.BuildTestMine(w, 9.0, 12, false);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 9.0 + 20.0, -11 * 6.0);
            w.Paths.HierarchyMinNav = 0;
            w.SyncGoalField();
            w.Hierarchy.FieldRefreshNow(0);
            Assert.IsTrue(w.Hierarchy.FieldReady);
            int fieldClusters = w.Hierarchy.FieldClusterCount;
            EvictEverything(w);
            Assert.GreaterOrEqual(w.Hierarchy.ClusterCount, fieldClusters, "clusters the field references stay");
            Assert.IsTrue(w.Hierarchy.FieldReady);
            PathQuery flat = w.NewSalePointQuery(a, null, 0);
            flat.AllowHierarchy = false;
            flat.UseGoalField = false;
            flat.MaxNodes = 5000000;
            w.Paths.RunImmediate(flat);
            long fieldQueries = w.Hierarchy.FieldQueries;
            PathQuery guided = w.NewSalePointQuery(a, null, 0);
            guided.MaxNodes = 5000000;
            w.Paths.RunImmediate(guided);
            Assert.AreEqual(fieldQueries + 1, w.Hierarchy.FieldQueries);
            Assert.AreEqual(flat.CostSeconds, guided.CostSeconds, 1e-3f + flat.CostSeconds * 1e-4f);
            HierarchyTests.AssertValidPath(w, guided);
        }

        [Test]
        public void LongExplorationStaysWithinTheCaps()
        {
            GameWorld w = HierarchyTests.Maze();
            w.Nav.ChunkSoftCap = 3000;
            w.Nav.ChunkMinAge = 2;
            w.Hierarchy.ClusterSoftCap = 400;
            w.Hierarchy.ClusterMinAge = 2;
            int maxChunks = 0;
            int maxClusters = 0;
            for (int k = 0; k < 12; k++)
            {
                // Sealed pockets far apart: every query crawls a different stretch of open ground until its work limit.
                double px = -400.0 + k * 80.0;
                DebugWorldTools.Carve(w, px, -60.0, px + 3.0, -57.0);
                int gx;
                int gy;
                w.Nav.NodeOfFoot(px + 1.5, -60.0, out gx, out gy);
                TestWorlds.PlaceAt(w, w.Player, k % 2 == 0 ? -1.0 : 39.0, k % 2 == 0 ? 0.0 : -8.0);
                PathQuery q = w.NewQuery(w.Player, 0);
                q.Mode = GoalMode.Node;
                q.GoalNx = gx;
                q.GoalNy = gy;
                q.MaxNodes = w.Defs.Balance.workerPathMaxNodes;
                w.Paths.RunImmediate(q);
                Assert.AreEqual(QueryStatus.Failed, q.Status);
                for (int f = 0; f < 4; f++)
                {
                    w.Nav.Epoch++;
                    w.Hierarchy.AgeClock++;
                    w.Nav.EvictChunks(1 << 20);
                    w.Hierarchy.EvictClusters(1 << 20);
                }
                maxChunks = System.Math.Max(maxChunks, w.Nav.ChunkCount);
                maxClusters = System.Math.Max(maxClusters, w.Hierarchy.ClusterCount);
            }
            UnityEngine.Debug.Log("[DeepMine][Eviction] after sweeps: max nav chunks " + maxChunks + " (cap 3000, evicted " + w.Nav.ChunksEvicted + "), max clusters " + maxClusters + " (cap 400, evicted " + w.Hierarchy.ClustersEvicted + ")");
            Assert.LessOrEqual(maxChunks, 3000);
            Assert.LessOrEqual(maxClusters, 400);
            Assert.Greater(w.Nav.ChunksEvicted, 0);
            Assert.Greater(w.Hierarchy.ClustersEvicted, 0);
            List<float> flat = Costs(w, false);
            List<float> hier = Costs(w, true);
            for (int i = 0; i < flat.Count; i++)
            {
                Assert.AreEqual(flat[i], hier[i], 1e-3f + flat[i] * 1e-4f, "route " + i);
            }
        }

        [Test]
        public void SweepEvictsTheLeastRecentlyReadFirstAndReachesItsTarget()
        {
            GameWorld w = TestWorlds.New(808);
            w.Nav.Epoch = 0;
            for (int x = 0; x < 64 * 32; x += 32)
            {
                w.Nav.IsValidNode(x, -3000);
            }
            w.Nav.Epoch = 1000;
            for (int x = 0; x < 64 * 32; x += 32)
            {
                w.Nav.IsValidNode(x, -6000);
            }
            int count = w.Nav.ChunkCount;
            w.Nav.ChunkSoftCap = count - 40;
            w.Nav.ChunkMinAge = 0;
            int target = w.Nav.ChunkSoftCap - w.Nav.ChunkSoftCap / 8;
            for (int f = 0; f < 200; f++)
            {
                w.Nav.EvictChunks(8);
            }
            Assert.LessOrEqual(w.Nav.ChunkCount, target, "a small per-frame budget still reaches 7/8 of the cap");
            for (int x = 0; x < 64 * 32; x += 32)
            {
                Assert.IsTrue(w.Nav.IsChunkLoaded(x, -6000), "recently read chunks survive");
            }
            int version = w.Nav.Version;
            // An edit where no chunk was ever built has no dependents and costs nothing.
            DebugWorldTools.Carve(w, 5000.0, -900.0, 5001.0, -899.0);
            w.Nav.Refresh();
            Assert.AreEqual(version, w.Nav.Version);
        }
    }
}
