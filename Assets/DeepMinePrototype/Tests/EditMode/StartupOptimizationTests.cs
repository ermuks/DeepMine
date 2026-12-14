using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>Optimizations made from the startup profile must not change results.</summary>
    public class StartupOptimizationTests
    {
        /// <summary>Compares cached and uncached evaluation at a node. Returns false when the node is not cacheable (nothing compared).</summary>
        private static bool AssertSameEvaluation(GameWorld w, WorkerAgent a, int nx, int ny, string label)
        {
            WorldPoint foot = w.Nav.FootOf(nx, ny);
            long ux;
            long uy;
            double us;
            bool uncached = JobEvaluator.BestTargetFrom(w, a, foot.x, foot.y, out ux, out uy, out us);
            bool down = a.Order == WorkOrderMode.Downward;
            float[] angles = JobEvaluator.AnglesFor(a.Order);
            JobRayCache.Rays rays = w.JobRays.Get(nx, ny, foot.x, foot.y, angles, down ? 1 : 0, w.Defs.Balance.reachOriginHeight, w.Defs.Balance.reachMeters);
            if (rays == null)
            {
                // Not cacheable (an underground chunk within reach is not loaded): the evaluator runs the uncached search itself.
                return false;
            }
            long cx;
            long cy;
            double cs;
            bool cached = JobEvaluator.BestTargetFromRays(w, a, rays, foot.x, foot.y, out cx, out cy, out cs);
            Assert.AreEqual(uncached, cached, label + " found");
            if (!uncached)
            { return true; }
            Assert.AreEqual(ux, cx, label + " x");
            Assert.AreEqual(uy, cy, label + " y");
            Assert.AreEqual(us, cs, 0.0, label + " score");
            return true;
        }

        [Test]
        public void CachedJobEvaluationMatchesUncachedBeforeAndAfterDigging()
        {
            GameWorld w = TestWorlds.New(4242);
            DebugWorldTools.BuildTestMine(w, 9.0, 4, false);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 12.0, -6.0);
            WorkOrderMode[] orders = { WorkOrderMode.Auto, WorkOrderMode.Nearby, WorkOrderMode.Downward, WorkOrderMode.HighValue };
            int compared = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int level = 1; level <= 4; level++)
                {
                    for (double x = -15.0; x <= 33.0; x += 1.7)
                    {
                        int nx;
                        int ny;
                        if (!w.FindStandNodeNear(x, -level * 6.0, out nx, out ny))
                        { continue; }
                        foreach (WorkOrderMode o in orders)
                        {
                            a.Order = o;
                            if (AssertSameEvaluation(w, a, nx, ny, "pass " + pass + " " + o + " at " + nx + "," + ny))
                            {
                                compared++;
                            }
                        }
                    }
                }
                // Dig next to many cached nodes: the cache must drop them, not return stale hits.
                for (int level = 1; level <= 4; level++)
                {
                    DebugWorldTools.Carve(w, -18.0, -level * 6.0 + 2.4, 36.0, -level * 6.0 + 2.9);
                    DebugWorldTools.Carve(w, 5.0, -level * 6.0 - 0.4, 13.0, -level * 6.0);
                }
                w.Nav.Refresh();
            }
            // The rays kept for the last order saw the last dig: read again, they must match an uncached evaluation.
            a.Order = orders[orders.Length - 1];
            for (int level = 1; level <= 4; level++)
            {
                for (double x = -15.0; x <= 33.0; x += 0.4)
                {
                    int nx;
                    int ny;
                    if (!w.FindStandNodeNear(x, -level * 6.0, out nx, out ny))
                    { continue; }
                    AssertSameEvaluation(w, a, nx, ny, "after the last dig at " + nx + "," + ny);
                }
            }
            Assert.Greater(compared, 200);
            Assert.Greater(w.JobRays.Hits + w.JobRays.Misses, 0);
            // Kept rays are now checked when read, not dropped by region: a dig that changes a hit is covered by the next test and by WorkerSearchTests.
        }

        [Test]
        public void DigThatChangesACachedRayHitDropsTheEntry()
        {
            GameWorld w = TestWorlds.New(4646);
            // Galleries run from x = -17 to 35 m; a node near the east wall has a horizontal (0 degree) ray that hits the wall.
            DebugWorldTools.BuildTestMine(w, 9.0, 2, false);
            int nx;
            int ny;
            Assert.IsTrue(w.FindStandNodeNear(34.5, -6.0, out nx, out ny));
            WorldPoint foot = w.Nav.FootOf(nx, ny);
            float[] angles = JobEvaluator.AnglesFor(WorkOrderMode.Auto);
            int Horizontal = System.Array.IndexOf(angles, 0f);
            Assert.GreaterOrEqual(Horizontal, 0, "the evaluator casts a horizontal ray");
            double origin = w.Defs.Balance.reachOriginHeight;
            double reach = w.Defs.Balance.reachMeters;
            JobRayCache.Rays before = w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach);
            Assert.IsNotNull(before, "all chunks around the node are loaded");
            Assert.IsTrue(before.Hit[Horizontal], "the horizontal ray reaches the end wall");
            long wallX = before.HitX[Horizontal];
            long wallY = before.HitY[Horizontal];
            Assert.AreSame(before, w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach), "cached");

            // A 3 cm notch where that ray hits, 0.9 m above the floor: the node and its support stay as they were.
            double cs = WorldConstants.CellSize;
            DebugWorldTools.Carve(w, wallX * cs, (wallY - 1) * cs, (wallX + 3) * cs, (wallY + 2) * cs);
            w.Nav.Refresh();
            int nx2;
            int ny2;
            Assert.IsTrue(w.FindStandNodeNear(34.5, -6.0, out nx2, out ny2));
            Assert.AreEqual(nx, nx2, "same node key after the dig");
            Assert.AreEqual(ny, ny2, "same node key after the dig");

            long fx;
            long fy;
            double fd;
            double oy = foot.y + origin;
            Assert.IsTrue(TerrainQuery.Raycast(w.Terrain, foot.x, oy, foot.x + reach, oy, reach, out fx, out fy, out fd));
            Assert.AreNotEqual(wallX, fx, "a fresh ray now passes the notch");
            JobRayCache.Rays after = w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach);
            Assert.IsNotNull(after);
            Assert.AreEqual(fx, after.HitX[Horizontal], "the cache returns the new hit, not the stale one");
            Assert.AreEqual(fy, after.HitY[Horizontal]);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, foot.x - 2.0, foot.y);
            foreach (WorkOrderMode o in new[] { WorkOrderMode.Auto, WorkOrderMode.Nearby, WorkOrderMode.HighValue })
            {
                a.Order = o;
                Assert.IsTrue(AssertSameEvaluation(w, a, nx, ny, "after the dig " + o));
            }
        }

        [Test]
        public void CacheIsReusedAcrossWorkersAtTheSameNodes()
        {
            GameWorld w = TestWorlds.New(4343);
            DebugWorldTools.BuildTestMine(w, 9.0, 2, false);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 12.0, -6.0);
            WorkerAgent b = DebugWorldTools.SpawnWorker(w, 13.0, -6.0);
            int nx;
            int ny;
            Assert.IsTrue(w.FindStandNodeNear(14.0, -6.0, out nx, out ny));
            AssertSameEvaluation(w, a, nx, ny, "first worker");
            long misses = w.JobRays.Misses;
            AssertSameEvaluation(w, b, nx, ny, "second worker");
            Assert.AreEqual(misses, w.JobRays.Misses, "the second worker reuses the cached rays");
        }

        [Test]
        public void CacheIsNotUsedAcrossUnloadedChunksAndDropsEntriesOnEviction()
        {
            GameWorld w = TestWorlds.New(4545);
            // Eviction normally waits for hundreds of pristine chunks; this test needs it to run on one.
            w.Terrain.MaxCachedPristineChunks = 0;
            // A pocket ending just left of the chunk column boundary at x = 7.68 m: rays reaching right cross into chunk (3, -2).
            DebugWorldTools.Carve(w, 5.4, -5.0, 7.6, -2.7);
            w.Nav.Refresh();
            ChunkCoord neighbor = new ChunkCoord(3, -2);
            // Rays from the pocket floor also reach just below y = -5.12 m (the next chunk row): those chunks are loaded.
            w.Terrain.EnsureLoaded(new ChunkCoord(2, -3));
            w.Terrain.EnsureLoaded(new ChunkCoord(3, -3));
            Assert.IsFalse(w.Terrain.IsModified(neighbor), "the neighbour chunk is pristine");
            w.Terrain.EvictPristine(double.MaxValue, c => !c.Equals(neighbor));
            TerrainChunk n0 = w.Terrain.GetChunkOrNull(neighbor);
            Assert.IsTrue(n0 == null || !n0.Loaded, "neighbour starts unloaded");
            int nx;
            int ny;
            Assert.IsTrue(w.FindStandNodeNear(7.2, -5.0, out nx, out ny));
            WorldPoint foot = w.Nav.FootOf(nx, ny);
            Assert.That(foot.x, Is.InRange(6.7, 7.6), "node stands in the pocket, within reach of the boundary");
            float[] angles = JobEvaluator.AnglesFor(WorkOrderMode.Auto);
            double origin = w.Defs.Balance.reachOriginHeight;
            double reach = w.Defs.Balance.reachMeters;

            Assert.IsNull(w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach), "unloaded chunk within reach: not cached");
            Assert.Greater(w.JobRays.Uncacheable, 0);

            w.Terrain.EnsureLoaded(neighbor);
            JobRayCache.Rays first = w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach);
            Assert.IsNotNull(first, "every chunk within reach is loaded: cached");
            Assert.AreSame(first, w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach));
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, foot.x, foot.y);
            a.Order = WorkOrderMode.Auto;
            Assert.IsTrue(AssertSameEvaluation(w, a, nx, ny, "loaded"), "loaded: compared through the cache");

            // Evicting the neighbour makes its cells read as solid again; the cached rays must not survive that.
            long invalidated = w.JobRays.Invalidated;
            Assert.Greater(w.Terrain.EvictPristine(double.MaxValue, c => !c.Equals(neighbor)), 0, "neighbour evicted");
            Assert.IsNull(w.Terrain.GetChunkOrNull(neighbor), "evicted");
            Assert.Greater(w.JobRays.Invalidated, invalidated, "eviction dropped the entry");
            Assert.IsNull(w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach));
            AssertSameEvaluation(w, a, nx, ny, "evicted");

            w.Terrain.EnsureLoaded(neighbor);
            Assert.IsNotNull(w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach));
            Assert.IsTrue(AssertSameEvaluation(w, a, nx, ny, "reloaded"), "reloaded: compared through the cache");

            // Wholesale content replacement (save load) clears the cache.
            float[] down = JobEvaluator.AnglesFor(WorkOrderMode.Downward);
            Assert.IsNotNull(w.JobRays.Get(nx, ny, foot.x, foot.y, down, 1, origin, reach));
            Assert.AreEqual(2, w.JobRays.Count);
            w.Terrain.RestoreModified(new ChunkCoord(40, -40), null);
            w.JobRays.Get(nx, ny, foot.x, foot.y, angles, 0, origin, reach);
            Assert.AreEqual(1, w.JobRays.Count, "epoch change cleared the old entries");
        }

        [Test]
        public void InPlaceRetargetMatchesUncachedOnNodesAndMidMove()
        {
            GameWorld w = TestWorlds.New(4444);
            DebugWorldTools.BuildTestMine(w, 9.0, 3, false);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 12.0, -6.0);
            WorkOrderMode[] orders = { WorkOrderMode.Auto, WorkOrderMode.Nearby, WorkOrderMode.Downward, WorkOrderMode.HighValue };
            int onNode = 0;
            for (int level = 1; level <= 3; level++)
            {
                for (double x = -12.0; x <= 30.0; x += 2.3)
                {
                    int nx;
                    int ny;
                    if (!w.FindStandNodeNear(x, -level * 6.0, out nx, out ny))
                    { continue; }
                    a.Motor.PlaceAt(w.Nav, nx, ny);
                    for (int k = 0; k < 2; k++)
                    {
                        if (k == 1)
                        {
                            // Mid-move: off the node's foot, so the uncached raycast must be used.
                            a.Motor.X += 0.037;
                        }
                        else
                        {
                            onNode++;
                        }
                        foreach (WorkOrderMode o in orders)
                        {
                            a.Order = o;
                            long ux;
                            long uy;
                            double us;
                            bool u = JobEvaluator.BestTargetFrom(w, a, a.Motor.X, a.Motor.Y, out ux, out uy, out us);
                            long cx;
                            long cy;
                            double cs;
                            bool c = JobEvaluator.BestTargetHere(w, a, out cx, out cy, out cs);
                            Assert.AreEqual(u, c);
                            if (u)
                            {
                                Assert.AreEqual(ux, cx);
                                Assert.AreEqual(uy, cy);
                                Assert.AreEqual(us, cs, 0.0);
                            }
                        }
                    }
                }
            }
            Assert.Greater(onNode, 20);
        }

        [Test]
        public void AdaptiveFrameBudgetUsesTheHeadroomOfTheLastFrame()
        {
            GameWorld w = TestWorlds.New(4747);
            PathScheduler p = w.Paths;
            p.FrameBudgetMs = 4f;
            p.MaxFrameBudgetMs = 12f;
            p.TargetFrameMs = 16.67f;
            p.BeginFrame(1, 0f);
            Assert.AreEqual(4.0, p.LastFrameBudgetMs, 1e-9, "unknown last frame: the minimum");
            p.FrameMarginMs = 1.5f;
            p.BeginFrame(1, 10f);
            Assert.AreEqual(16.67 - 1.5 - 10.0, p.LastFrameBudgetMs, 1e-3, "headroom below the target minus the margin (no path work last frame)");
            p.BeginFrame(1, 30f);
            Assert.AreEqual(4.0, p.LastFrameBudgetMs, 1e-9, "slow frame: never below the minimum");
            p.BeginFrame(1, 2f);
            Assert.AreEqual(12.0, p.LastFrameBudgetMs, 1e-9, "fast frame: capped");
            p.MaxFrameBudgetMs = 4f;
            p.BeginFrame(1, 2f);
            Assert.AreEqual(4.0, p.LastFrameBudgetMs, 1e-9, "fixed budget when max == min");
        }

        [Test]
        public void FrameTimeBudgetBoundsWorkAndKeepsPathsExact()
        {
            GameWorld w = HierarchyTests.Maze();
            w.Paths.HierarchyMinNav = 1 << 20;
            double[][] goals = { new[] { -15.0, -32.0 }, new[] { 38.0, -24.0 }, new[] { 11.0, -40.0 }, new[] { 18.7, -18.0 }, new[] { 30.6, -32.0 } };
            TestWorlds.PlaceAt(w, w.Player, -1.0, 0.0);
            float[] expected = new float[goals.Length];
            PathQuery[] queries = new PathQuery[goals.Length];
            for (int i = 0; i < goals.Length; i++)
            {
                expected[i] = HierarchyTests.NodeQuery(w, w.Player, goals[i][0], goals[i][1], false).CostSeconds;
            }
            w.Paths.ClearCache();
            for (int i = 0; i < goals.Length; i++)
            {
                int gx;
                int gy;
                Assert.IsTrue(w.FindStandNodeNear(goals[i][0], goals[i][1], out gx, out gy));
                PathQuery q = w.NewQuery(w.Player, 0);
                q.Mode = GoalMode.Node;
                q.GoalNx = gx;
                q.GoalNy = gy;
                q.MaxNodes = 2000000;
                queries[i] = q;
                w.Paths.Submit(q);
            }
            // A zero time budget still allows exactly one slice per frame, so work per frame is bounded by TimeSliceUnits.
            w.Paths.FrameBudgetMs = 0f;
            w.Paths.TimeSliceUnits = 300;
            int frames = 0;
            bool allDone = false;
            while (!allDone && frames < 100000)
            {
                w.Paths.BeginFrame();
                for (int step = 0; step < 3; step++)
                {
                    w.Paths.Tick();
                }
                // With the frame budget active the per-frame counters add up over the frame's sub-steps.
                int frameWork = w.Paths.LastFrameExpansions;
                Assert.LessOrEqual(frameWork, 300 + 1, "sub-steps share one bounded slice per frame");
                frames++;
                allDone = true;
                for (int i = 0; i < queries.Length; i++)
                {
                    allDone &= queries[i].IsDone;
                }
            }
            Assert.IsTrue(allDone);
            Assert.Greater(frames, 10, "the work was spread over many frames");
            for (int i = 0; i < queries.Length; i++)
            {
                Assert.AreEqual(QueryStatus.Succeeded, queries[i].Status);
                Assert.AreEqual(expected[i], queries[i].CostSeconds, 1e-3f + expected[i] * 1e-4f, "same path cost as an immediate search");
            }
        }
    }
}
