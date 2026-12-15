using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;

namespace DeepMine.Tests
{
    [BareGround]
    public class HierarchyTests
    {
        private struct EdgeCheck : INavEdgeSink
        {
            public int Tx;
            public int Ty;
            public StepKind Kind;
            public byte Bit;
            public bool Found;

            public void OnEdge(ref NavEdge e)
            {
                if (e.Kind == StepKind.Jump && (e.JumpMask & Bit) == 0)
                { return; }
                if (e.Tx == Tx && e.Ty == Ty && e.Kind == Kind)
                {
                    Found = true;
                }
            }
        }

        /// <summary>Galleries, two shafts, a cavern, dead ends and a pit: lots of cluster borders and long falls.</summary>
        internal static GameWorld Maze()
        {
            GameWorld w = TestWorlds.New(404);
            DebugWorldTools.Carve(w, 10.0, -40.0, 12.0, 0.0);
            for (int k = 1; k <= 4; k++)
            {
                DebugWorldTools.Carve(w, -20.0, -8.0 * k, 40.0, -8.0 * k + 2.4);
            }
            DebugWorldTools.Carve(w, 30.0, -32.0, 31.2, -8.0);
            DebugWorldTools.Carve(w, -20.0, -30.0, -5.0, -22.0);
            DebugWorldTools.Carve(w, 18.0, -18.0, 19.5, -16.0);
            DebugWorldTools.Carve(w, 0.0, -26.0, 1.5, -24.0);
            w.Paths.HierarchyMinNav = 0;
            return w;
        }

        internal static PathQuery NodeQuery(GameWorld w, Agent a, double gx, double gy, bool hierarchy)
        {
            int nx;
            int ny;
            Assert.IsTrue(w.FindStandNodeNear(gx, gy, out nx, out ny), "goal node near " + gx + "," + gy);
            PathQuery q = w.NewQuery(a, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = nx;
            q.GoalNy = ny;
            q.MaxNodes = 2000000;
            q.AllowHierarchy = hierarchy;
            w.Paths.ClearCache();
            w.Paths.RunImmediate(q);
            return q;
        }

        internal static void AssertValidPath(GameWorld w, PathQuery q)
        {
            int px = q.StartNx;
            int py = q.StartNy;
            for (int i = 0; i < q.Steps.Count; i++)
            {
                PathStep s = q.Steps[i];
                // The whole graph (ground moves and jump edges of the query's load band), as both planners search it.
                EdgeCheck c = new EdgeCheck { Tx = s.Nx, Ty = s.Ny, Kind = s.Kind, Bit = NavJumps.BitOf(q.JumpClass) };
                NavEdges.All(w.Nav, w.Engine, px, py, ref c);
                Assert.IsTrue(c.Found, "step " + i + " " + s + " is not a legal move from (" + px + "," + py + ")");
                px = s.Nx;
                py = s.Ny;
            }
            Assert.AreEqual(q.EndNx, px);
            Assert.AreEqual(q.EndNy, py);
        }

        private static void AssertSameCost(PathQuery flat, PathQuery hier)
        {
            Assert.AreEqual(flat.Status, hier.Status);
            if (flat.Status != QueryStatus.Succeeded)
            { return; }
            Assert.IsTrue(hier.UsedHierarchy);
            Assert.IsFalse(flat.UsedHierarchy);
            Assert.AreEqual(flat.CostSeconds, hier.CostSeconds, 1e-3 + flat.CostSeconds * 1e-4, "hierarchical cost equals flat optimum");
        }

        [Test]
        public void MatchesFlatSearchOnManyRoutes()
        {
            // Climbing as in the game (the frame everywhere): bare walls are never climbed down since 2026-12-09.
            TestWorlds.Bare = false;
            GameWorld w = Maze();
            double[][] starts = { new[] { -1.0, 0.0 }, new[] { 39.0, -8.0 }, new[] { -18.0, -30.0 }, new[] { 25.0, -24.0 }, new[] { 0.7, -26.0 } };
            double[][] goals = { new[] { -15.0, -32.0 }, new[] { 38.0, -24.0 }, new[] { 11.0, -40.0 }, new[] { -3.0, 0.0 }, new[] { 18.7, -18.0 }, new[] { 30.6, -32.0 } };
            int compared = 0;
            for (int i = 0; i < starts.Length; i++)
            {
                TestWorlds.PlaceAt(w, w.Player, starts[i][0], starts[i][1]);
                for (int j = 0; j < goals.Length; j++)
                {
                    PathQuery flat = NodeQuery(w, w.Player, goals[j][0], goals[j][1], false);
                    PathQuery hier = NodeQuery(w, w.Player, goals[j][0], goals[j][1], true);
                    AssertSameCost(flat, hier);
                    if (hier.Status == QueryStatus.Succeeded)
                    {
                        AssertValidPath(w, hier);
                        compared++;
                    }
                }
            }
            Assert.Greater(compared, 20);
        }

        [Test]
        public void SalePointPredicateMatchesFlat()
        {
            // Climbing as in the game (the frame everywhere): bare walls are never climbed down since 2026-12-09.
            TestWorlds.Bare = false;
            GameWorld w = Maze();
            double[][] starts = { new[] { 39.0, -32.0 }, new[] { -18.0, -30.0 }, new[] { 30.6, -24.0 } };
            for (int i = 0; i < starts.Length; i++)
            {
                TestWorlds.PlaceAt(w, w.Player, starts[i][0], starts[i][1]);
                PathQuery flat = w.NewSalePointQuery(w.Player, null, 0);
                flat.AllowHierarchy = false;
                flat.MaxNodes = 2000000;
                w.Paths.RunImmediate(flat);
                PathQuery hier = w.NewSalePointQuery(w.Player, null, 0);
                hier.MaxNodes = 2000000;
                w.Paths.RunImmediate(hier);
                AssertSameCost(flat, hier);
                AssertValidPath(w, hier);
                WorldPoint end = w.Nav.FootOf(hier.EndNx, hier.EndNy);
                Assert.IsNotNull(w.Facilities.SalePointAtFoot(end.x, end.y));
            }
        }

        [Test]
        public void OtherAgentSpeedsStayNearOptimalAndValid()
        {
            // Climbing as in the game (the frame everywhere): bare walls are never climbed down since 2026-12-09.
            TestWorlds.Bare = false;
            GameWorld w = Maze();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 39.0, -32.0);
            a.WalkSpeed = 1.9f;
            a.ClimbSpeed = 1.9f * 0.6f;
            PathQuery flat = NodeQuery(w, a, -15.0, -32.0, false);
            PathQuery hier = NodeQuery(w, a, -15.0, -32.0, true);
            Assert.AreEqual(QueryStatus.Succeeded, hier.Status);
            Assert.GreaterOrEqual(hier.CostSeconds, flat.CostSeconds - 1e-3);
            Assert.LessOrEqual(hier.CostSeconds, flat.CostSeconds * 1.03 + 1e-3);
            AssertValidPath(w, hier);
        }

        private static PathQuery HallQuery(GameWorld w, int startX, int startY, int goalX, int goalY)
        {
            // Request exact nodes on the back wall. A stand-point query could snap to the floor.
            PathQuery q = w.NewQuery(w.Player, 0);
            q.Mode = GoalMode.Node;
            q.StartNx = startX;
            q.StartNy = startY;
            q.GoalNx = goalX;
            q.GoalNy = goalY;
            q.MaxNodes = 2000000;
            w.Paths.ClearCache();
            w.Paths.RunImmediate(q);
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            Assert.IsTrue(q.UsedHierarchy);
            Assert.AreEqual(goalX, q.EndNx);
            Assert.AreEqual(goalY, q.EndNy);
            return q;
        }

        private static void CompareHallRoute(GameWorld grid, GameWorld vectors, int sx, int sy, int gx, int gy)
        {
            PathQuery expected = HallQuery(grid, sx, sy, gx, gy);
            PathQuery actual = HallQuery(vectors, sx, sy, gx, gy);
            Assert.AreEqual(expected.CostSeconds, actual.CostSeconds);
            CollectionAssert.AreEqual(expected.Steps, actual.Steps, "same movement and tie breaking");
            Assert.AreEqual(expected.Expanded, actual.Expanded, "same work charged to the scheduler");
            Assert.AreEqual(grid.Hierarchy.AbstractExpansions, vectors.Hierarchy.AbstractExpansions);
            Assert.AreEqual(grid.Hierarchy.LocalExpansions, vectors.Hierarchy.LocalExpansions);
            Assert.AreEqual(grid.Nav.LandingRowsScanned, vectors.Nav.LandingRowsScanned);
            Assert.AreEqual(grid.Nav.LandingCacheHits, vectors.Nav.LandingCacheHits);
        }

        [Test]
        public void OpenHallVectorsPreserveRoutesAndWorkAfterTheFloorMoves()
        {
            TestWorlds.Bare = false;
            GameWorld grid = TestWorlds.NewWithoutCaves(609);
            GameWorld vectors = TestWorlds.NewWithoutCaves(609);
            Assert.IsTrue(vectors.Hierarchy.VectorRoutesEnabled);
            grid.Hierarchy.VectorRoutesEnabled = false;
            foreach (GameWorld w in new[] { grid, vectors })
            {
                // Several identical 3.2 m clusters, with spare room around the route on all sides.
                DebugWorldTools.Carve(w, -12.8, -20, 12.8, -3.2);
            }

            CompareHallRoute(grid, vectors, -96, -128, 96, -128);
            CompareHallRoute(grid, vectors, 96, -128, -96, -96);
            CompareHallRoute(grid, vectors, -96, -128, 0, -200);
            Assert.AreEqual(0, grid.Hierarchy.VectorSearches);
            Assert.Greater(vectors.Hierarchy.VectorSearches, 0);
            Assert.Greater(vectors.Hierarchy.VectorNodesSkipped, 0);
            Assert.Greater(vectors.Hierarchy.VectorSegments, 0);

            // The landing changed several clusters below the cached horizontal crossing.
            DebugWorldTools.Carve(grid, -2.56, -24, 2.56, -20);
            DebugWorldTools.Carve(vectors, -2.56, -24, 2.56, -20);
            CompareHallRoute(grid, vectors, -96, -128, 96, -128);
            CompareHallRoute(grid, vectors, -96, -128, 0, -240);
        }

        [Test]
        public void DeepShaftVectorsDetourWhenAFoundationCutsTheRoute()
        {
            TestWorlds.Bare = false;
            GameWorld grid = TestWorlds.NewWithoutCaves(610);
            GameWorld vectors = TestWorlds.NewWithoutCaves(610);
            grid.Hierarchy.VectorRoutesEnabled = false;
            foreach (GameWorld w in new[] { grid, vectors })
            {
                DebugWorldTools.Carve(w, -2.56, -204.8, 5.12, 0.0);
            }
            CompareHallRoute(grid, vectors, 16, -1984, 16, -64);
            Assert.Greater(vectors.Hierarchy.VectorSegments, 0);

            // A new obstacle in the middle of a previously clear vertical span
            // must invalidate that room, even when the entrance hasn't moved.
            foreach (GameWorld w in new[] { grid, vectors })
            {
                byte stone = w.Defs.Materials.IdOf("Stone");
                for (int x = 100; x < 240; x++)
                    Assert.IsTrue(w.Terrain.SetCell(x, -9500, stone));
            }
            CompareHallRoute(grid, vectors, 16, -1984, 16, -64);
            PathQuery detour = HallQuery(vectors, 16, -1984, 16, -64);
            AssertValidPath(vectors, detour);
            Assert.IsTrue(detour.Steps.Exists(step => step.Nx < 10 || step.Nx >= 24));
        }

        [Test]
        public void NewShortcutIsSeenAfterMining()
        {
            GameWorld w = Maze();
            TestWorlds.PlaceAt(w, w.Player, 38.0, -32.0);
            PathQuery before = NodeQuery(w, w.Player, 38.0, 0.0, true);
            Assert.AreEqual(QueryStatus.Succeeded, before.Status);
            DebugWorldTools.Carve(w, 36.5, -32.0, 38.5, 0.0);
            PathQuery after = NodeQuery(w, w.Player, 38.0, 0.0, true);
            PathQuery flat = NodeQuery(w, w.Player, 38.0, 0.0, false);
            AssertSameCost(flat, after);
            Assert.Less(after.CostSeconds, before.CostSeconds - 1f, "the new shaft is used");
            AssertValidPath(w, after);
        }

        [Test]
        public void ReusedMovesMatchFreshRoutesWhenMiningThroughClusterBorders()
        {
            // A shaft straddles x=3.2 m. Its landing moves through row boundaries
            // and the side branch opens after the vertical route is already cached.
            TestWorlds.Bare = false;
            GameWorld w = TestWorlds.NewWithoutCaves(607);
            w.Paths.HierarchyMinNav = 0;
            TestWorlds.PlaceAt(w, w.Player, -2.0, 0.0);
            for (int i = 1; i <= 4; i++)
            {
                double y = -6.4 * i;
                DebugWorldTools.Carve(w, 2.0, y, 4.6, 0.0);
                DebugWorldTools.Carve(w, 2.0, y, 9.8, y + 2.4);
                PathQuery warm = NodeQuery(w, w.Player, 8.6, y, true);
                Assert.AreEqual(QueryStatus.Succeeded, warm.Status);
                Assert.IsTrue(warm.UsedHierarchy);
                AssertValidPath(w, warm);
                w.Hierarchy.Clear();
                w.Nav.Clear();
                PathQuery fresh = NodeQuery(w, w.Player, 8.6, y, true);
                Assert.AreEqual(warm.Status, fresh.Status);
                Assert.AreEqual(warm.CostSeconds, fresh.CostSeconds);
                Assert.AreEqual(warm.Steps.Count, fresh.Steps.Count);
                for (int j = 0; j < warm.Steps.Count; j++)
                {
                    Assert.AreEqual(warm.Steps[j].Nx, fresh.Steps[j].Nx);
                    Assert.AreEqual(warm.Steps[j].Ny, fresh.Steps[j].Ny);
                    Assert.AreEqual(warm.Steps[j].Kind, fresh.Steps[j].Kind);
                }
            }
        }

        [Test]
        public void RemovedFloorAndDeepenedShaftUpdateLongFalls()
        {
            GameWorld w = Maze();
            TestWorlds.PlaceAt(w, w.Player, -1.0, 0.0);
            PathQuery warm = NodeQuery(w, w.Player, 11.0, -40.0, true);
            Assert.AreEqual(QueryStatus.Succeeded, warm.Status);
            DebugWorldTools.Carve(w, 10.0, -46.0, 12.0, -40.0);
            DebugWorldTools.Carve(w, 2.0, -10.0, 3.4, -8.0);
            PathQuery hier = NodeQuery(w, w.Player, 11.0, -46.0, true);
            PathQuery flat = NodeQuery(w, w.Player, 11.0, -46.0, false);
            AssertSameCost(flat, hier);
            AssertValidPath(w, hier);
            Assert.Less(w.Nav.FootOf(hier.EndNx, hier.EndNy).y, -45.0);
            PathQuery side = NodeQuery(w, w.Player, 25.0, -8.0, true);
            PathQuery sideFlat = NodeQuery(w, w.Player, 25.0, -8.0, false);
            AssertSameCost(sideFlat, side);
            AssertValidPath(w, side);
        }

        [Test]
        public void HierarchyDoesFarLessWorkOnLongRoutesAndReusesTrees()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(5150);
            DebugWorldTools.BuildTestMine(w, 9.0, 20, false);
            List<Agent> agents = new List<Agent>();
            for (int i = 0; i < 40; i++)
            {
                int level = i % 20 + 1;
                double x = 9.0 + ((i % 2 == 0) ? 1 : -1) * (3.0 + (i * 1.37) % 21.0);
                agents.Add(DebugWorldTools.SpawnWorker(w, x, -level * 6.0));
            }
            long flatWork = 0;
            Stopwatch sw = Stopwatch.StartNew();
            List<float> flatCosts = new List<float>();
            for (int i = 0; i < agents.Count; i++)
            {
                PathQuery q = w.NewSalePointQuery(agents[i], null, 0);
                q.AllowHierarchy = false;
                q.MaxNodes = 5000000;
                long e0 = w.Engine.TotalExpanded;
                w.Paths.RunImmediate(q);
                flatWork += w.Engine.TotalExpanded - e0;
                Assert.AreEqual(QueryStatus.Succeeded, q.Status);
                flatCosts.Add(q.CostSeconds);
            }
            double flatMs = sw.Elapsed.TotalMilliseconds;
            long[] passWork = new long[2];
            double[] passMs = new double[2];
            for (int pass = 0; pass < 2; pass++)
            {
                long a0 = w.Hierarchy.AbstractExpansions + w.Hierarchy.LocalExpansions;
                sw.Reset();
                sw.Start();
                for (int i = 0; i < agents.Count; i++)
                {
                    PathQuery q = w.NewSalePointQuery(agents[i], null, 0);
                    q.MaxNodes = 5000000;
                    w.Paths.RunImmediate(q);
                    Assert.AreEqual(QueryStatus.Succeeded, q.Status);
                    Assert.IsTrue(q.UsedHierarchy);
                    Assert.AreEqual(flatCosts[i], q.CostSeconds, 1e-2 + flatCosts[i] * 1e-3);
                }
                passMs[pass] = sw.Elapsed.TotalMilliseconds;
                passWork[pass] = w.Hierarchy.AbstractExpansions + w.Hierarchy.LocalExpansions - a0;
            }
            UnityEngine.Debug.Log(string.Format("[DeepMine][PathBench] 40 sale-point queries in a 120 m mine: flat {0} expansions {1:0.0} ms | hierarchical cold {2} work {3:0.0} ms | warm {4} work {5:0.0} ms | tree hits {6} misses {7} clusters {8}",
                flatWork, flatMs, passWork[0], passMs[0], passWork[1], passMs[1], w.Hierarchy.TreeHits, w.Hierarchy.TreeMisses, w.Hierarchy.ClusterCount));
            Assert.Less(passWork[0], flatWork / 2, "even with cold caches the abstract search is cheaper");
            // The ratio depends on the body size (smaller body = more standing spots per cluster): about 6x with 0.4 x 1.2 m.
            Assert.Less(passWork[1], flatWork / 5, "warm caches make long queries much cheaper");
            Assert.Less(passWork[1], passWork[0] / 2, "second pass reuses cluster trees");
        }

        [Test]
        public void UnreachableGoalCannotCrawlTheGround()
        {
            GameWorld w = Maze();
            // A sealed pocket deep in the rock: nothing can reach it, and the open ground above is endless.
            DebugWorldTools.Carve(w, 60.0, -60.0, 63.0, -57.0);
            TestWorlds.PlaceAt(w, w.Player, -1.0, 0.0);
            long builds0 = w.Hierarchy.ClusterBuilds;
            long local0 = w.Hierarchy.LocalExpansions;
            int gx;
            int gy;
            w.Nav.NodeOfFoot(61.5, -60.0, out gx, out gy);
            PathQuery q = w.NewQuery(w.Player, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = w.Defs.Balance.workerPathMaxNodes;
            w.Paths.RunImmediate(q);
            Assert.IsTrue(q.UsedHierarchy);
            Assert.AreEqual(QueryStatus.Failed, q.Status);
            long builds = w.Hierarchy.ClusterBuilds - builds0;
            long local = w.Hierarchy.LocalExpansions - local0;
            UnityEngine.Debug.Log("[DeepMine][Runaway] unreachable goal: " + q.FailReason + ", cluster builds " + builds + ", local pops " + local + ", work limit " + q.MaxNodes);
            Assert.LessOrEqual(local, q.MaxNodes + 2000, "the node limit bounds local work too");
            Assert.Less(builds, 3000, "no crawl over thousands of clusters of open ground");
        }

        [Test]
        public void LandingColumnsKeepTheirOwnFloorsAndScanCostsOnSlotReuse()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(608);
            const double spacing = 1024 * WorldConstants.NavCellMeters;
            DebugWorldTools.Carve(w, 0.0, -10.0, 3.0, 0.0);
            DebugWorldTools.Carve(w, spacing, -20.0, spacing + 3.0, 0.0);
            w.Nav.NodeOfFoot(1.5, -1.0, out int x, out int y);
            int other = x + 1024;
            Assert.IsTrue(w.Nav.FindLanding(x, y, PathEngine.MaxDropNav, out int first));
            Assert.IsTrue(w.Nav.FindLanding(other, y, PathEngine.MaxDropNav, out int second));
            Assert.Less(second, first);
            long before = w.Nav.LandingRowsScanned;
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(w.Nav.FindLanding(x, y, PathEngine.MaxDropNav, out int a));
                Assert.IsTrue(w.Nav.FindLanding(other, y, PathEngine.MaxDropNav, out int b));
                Assert.AreEqual(first, a);
                Assert.AreEqual(second, b);
            }
            Assert.AreEqual(6, w.Nav.LandingRowsScanned - before, "one row per cache hit, even after a slot conflict");
            DebugWorldTools.Carve(w, spacing, -24.0, spacing + 3.0, -20.0);
            Assert.IsTrue(w.Nav.FindLanding(other, y, PathEngine.MaxDropNav, out int lower));
            Assert.Less(lower, second);
            Assert.IsTrue(w.Nav.FindLanding(x, y, PathEngine.MaxDropNav, out int unchanged));
            Assert.AreEqual(first, unchanged);
        }

        [Test]
        public void FallRunCacheFollowsTerrainChanges()
        {
            GameWorld w = TestWorlds.New(606);
            DebugWorldTools.Carve(w, 0.0, -20.0, 3.0, 0.0);
            w.Nav.Refresh();
            int nx;
            int ny;
            w.Nav.NodeOfFoot(1.5, -1.0, out nx, out ny);
            int land0;
            Assert.IsTrue(w.Nav.FindLanding(nx, ny, PathEngine.MaxDropNav, out land0));
            long hits0 = w.Nav.LandingCacheHits;
            for (int k = 1; k < 50; k++)
            {
                int land;
                Assert.IsTrue(w.Nav.FindLanding(nx, ny - k, PathEngine.MaxDropNav, out land));
                Assert.AreEqual(land0, land, "every start in the open shaft lands on the same floor");
            }
            Assert.Greater(w.Nav.LandingCacheHits, hits0, "later scans reuse the cached run");
            DebugWorldTools.Carve(w, 0.0, -35.0, 3.0, -20.0);
            w.Nav.Refresh();
            int land1;
            Assert.IsTrue(w.Nav.FindLanding(nx, ny, PathEngine.MaxDropNav, out land1));
            Assert.Less(land1, land0 - 100, "digging the floor away moves the landing down");
            int fresh;
            Assert.IsTrue(w.Nav.FindLanding(nx, ny - 7, PathEngine.MaxDropNav, out fresh));
            Assert.AreEqual(land1, fresh);
        }

        [Test]
        public void FallRunCacheRemembersRunsWithoutLanding()
        {
            GameWorld w = TestWorlds.New(607);
            DebugWorldTools.Carve(w, 0.0, -20.0, 3.0, 0.0);
            w.Nav.Refresh();
            int nx;
            int ny;
            w.Nav.NodeOfFoot(1.5, -1.0, out nx, out ny);
            int land;
            // Shorter limits than the shaft: no landing, but the open rows are remembered (deeper than MaxDropNav in play).
            Assert.IsFalse(w.Nav.FindLanding(nx, ny, 40, out land));
            long hits = w.Nav.LandingCacheHits;
            Assert.IsFalse(w.Nav.FindLanding(nx, ny - 1, 40, out land));
            Assert.IsFalse(w.Nav.FindLanding(nx, ny + 3, 40, out land));
            Assert.Greater(w.Nav.LandingCacheHits, hits, "later starts reuse the open run");
            int full;
            Assert.IsTrue(w.Nav.FindLanding(nx, ny, PathEngine.MaxDropNav, out full), "a longer scan continues below the cached run");
            Assert.Less(full, ny - 150);
            int again;
            Assert.IsTrue(w.Nav.FindLanding(nx, ny - 20, PathEngine.MaxDropNav, out again));
            Assert.AreEqual(full, again);
            Assert.IsFalse(w.Nav.FindLanding(nx, ny - 20, 30, out land), "the row limit still applies to cached runs");
        }
    }
}
