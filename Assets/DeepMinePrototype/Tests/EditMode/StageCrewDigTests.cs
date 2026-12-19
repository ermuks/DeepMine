using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public class StageCrewDigTests
    {
        // The two hits lie on separate reservation tiles within reach of the same worker.
        private const int Near = 540;
        private const int Side = 562;

        private static WorkerAgent Begin(out GameWorld w)
        {
            w = TestWorlds.NewWithoutCaves(611);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            TestWorlds.PlaceAt(w, a, 5.4, 0);
            w.Crew.StageBegin(a);
            Assert.AreEqual(WorkOrderMode.Downward, a.Order);
            Assert.IsFalse(a.ManualOrder || a.Directed);
            return a;
        }

        private static void AddHit(GameWorld w, WorkerAgent a, JobRayCache.Rays rays, long x, long y, string material)
        {
            byte mat = w.Defs.Materials.IdOf(material);
            w.Terrain.ReplaceCell(x, y, mat);
            Assert.AreEqual(mat, w.Terrain.GetMaterial(x, y));
            Assert.IsFalse(w.IsProtectedCell(x, y));
            int i = rays.Count++;
            rays.Hit[i] = TerrainQuery.Raycast(w.Terrain, a.Motor.X, a.Motor.Y + w.Defs.Balance.reachOriginHeight,
                (x + 0.5) * WorldConstants.CellSize, (y + 0.5) * WorldConstants.CellSize, w.Defs.Balance.reachMeters,
                out rays.HitX[i], out rays.HitY[i], out rays.Dist[i]);
            Assert.IsTrue(rays.Hit[i]);
            Assert.AreEqual(x, rays.HitX[i], "the seeded cell must be the first exposed hit");
            Assert.AreEqual(y, rays.HitY[i]);
        }

        private static void Expect(GameWorld w, WorkerAgent a, JobRayCache.Rays rays, long x, long y)
        {
            Assert.IsTrue(JobEvaluator.BestTargetFromRays(w, a, rays, a.Motor.X, a.Motor.Y,
                out long hitX, out long hitY, out _));
            Assert.AreEqual(x, hitX);
            Assert.AreEqual(y, hitY);
        }

        [Test]
        public void OneCentimetreOfDepthBeatsEvenTheMostValuableNearerOre()
        {
            WorkerAgent a = Begin(out GameWorld w);
            w.Terrain.RemoveCell(Side - 1, -1);
            w.Terrain.RemoveCell(Side, -1);
            var rays = new JobRayCache.Rays();
            AddHit(w, a, rays, Near, -1, "RedDiamond");
            AddHit(w, a, rays, Side, -2, "Soil");
            Expect(w, a, rays, Side, -2);
        }

        [Test]
        public void EqualDepthRanksPricePerGramThenDistanceRegardlessOfRayOrder()
        {
            WorkerAgent a = Begin(out GameWorld w);
            var rays = new JobRayCache.Rays();
            // Iron sells for more per cell, limestone for more per gram.
            AddHit(w, a, rays, Near, -1, "IronOre");
            AddHit(w, a, rays, Side, -1, "Limestone");
            Expect(w, a, rays, Side, -1);
            rays.Count = 0;
            AddHit(w, a, rays, Side, -1, "IronOre");
            AddHit(w, a, rays, Near, -1, "IronOre");
            Expect(w, a, rays, Near, -1);
        }

        [Test]
        public void ExplicitOrdersKeepTheirPriorityUntilTheNextDig()
        {
            WorkerAgent a = Begin(out GameWorld w);
            var rays = new JobRayCache.Rays();
            AddHit(w, a, rays, Near, -1, "Soil");
            AddHit(w, a, rays, Side, -1, "Coal");
            w.Crew.SetOrder(a, WorkOrderMode.Downward);
            Expect(w, a, rays, Near, -1);
            w.Crew.SetOrder(a, WorkOrderMode.HighValue);
            Expect(w, a, rays, Side, -1);
            w.Crew.SetZone(a, Near, -1, Near, -1);
            Expect(w, a, rays, Near, -1);
            w.Crew.StopWork(a);
            Assert.IsTrue(a.ManualOrder && a.HasZone && a.OrderStopped);
            w.Crew.StageBegin(a);
            Assert.IsFalse(a.ManualOrder || a.Directed || a.HasZone || a.OrderStopped);
            Expect(w, a, rays, Side, -1);
            w.Crew.SetZone(a, Near, -1, Near, -1, false);
            Assert.IsTrue(a.Directed);
            w.Crew.StageBegin(a);
            Assert.IsFalse(a.Directed || a.HasZone);
            Expect(w, a, rays, Side, -1);
        }

        [Test]
        public void MagmaCrossingAChunkCornerOnlyReportsTheWorkerOnce()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(w, 4.5, -256.5, 5.8, -254.5);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 5.1, -256.2);
            TestWorlds.PlaceAt(w, a, 5.1, -256.2);
            w.Crew.StageBegin(a);
            int fx = (int)System.Math.Floor(a.Motor.X * 100);
            int fy = (int)System.Math.Floor(a.Motor.Y * 100);
            Assert.IsTrue(w.Terrain.SetCell(fx + 15, fy + 28, w.Generator.MagmaMaterial));
            w.Magma.Rebuild(0);
            Assert.IsTrue(w.Magma.Reaches(a.Motor.X, a.Motor.Y));
            Assert.IsFalse(w.Magma.Reaches(a.Motor.X + 0.01, a.Motor.Y), "one cell off the five-cell sample grid");
            int down = 0, lost = 0;
            w.Toast += (key, arg) =>
            {
                if (key == "toast.stage_down") down++;
                if (key == "toast.magma_worker") lost++;
            };
            for (int i = 0; i < 5; i++) w.Magma.Tick(0);
            Assert.IsTrue(a.StageOut);
            Assert.AreEqual(1, down);
            Assert.AreEqual(0, lost);
        }

        [Test]
        public void WorkerCatchesAFrameIfTheLandingFloodsAfterTakeoff()
        {
            var w = TestWorlds.NewWithoutCaves(2165);
            w.RestoreStage(8, false, 840, -32900, 0);
            w.StartStage();
            DebugWorldTools.Carve(w, 38, -326, 43, -310);
            var a = DebugWorldTools.SpawnWorker(w, 40, -312);
            TestWorlds.PlaceAt(w, a, 40, -312);
            w.Crew.StageBegin(a);
            var m = a.Motor;
            m.SetPath(w, a, new System.Collections.Generic.List<PathStep> {
                new PathStep { Nx = m.Nx, Ny = NavGrid.NavOfMeters(-326), Kind = StepKind.Fall }
            });
            m.Update(w, a, .1f);
            m.Update(w, a, .5f);
            Assert.AreEqual(MotorMode.Falling, m.Mode);
            for (long x = 3950; x <= 4050; ++x)
                w.Terrain.ReplaceCell(x, -32601, w.Generator.MagmaMaterial);
            Assert.Greater(w.Magma.ActiveCount, 0);
            for (int i = 0; i < 30 && m.Mode == MotorMode.Falling; ++i) m.Update(w, a, .1f);
            Assert.IsTrue(m.Broken && !m.HasPath);
            Assert.Greater(m.Y, -325.8);
            Assert.Less(m.Y, -324);
            Assert.IsFalse(w.Magma.Reaches(m.X, m.Y));
            TestWorlds.PlaceAt(w, a, 40, -326);
            // The established body probe begins two cells below the boot
            // and samples every sixth cell. Put melt on a real sample.
            w.Terrain.SetCell(4015, -32572, w.Generator.MagmaMaterial);
            // Start a fresh liquid interval so gravity cannot move the
            // injected contact before the first body sample.
            w.Magma.Rebuild(0);
            Assert.IsTrue(w.Magma.Reaches(m.X, m.Y));
            w.Magma.Tick(0);
            Assert.IsTrue(w.Magma.Reaches(m.X, m.Y));
            Assert.IsTrue(a.StageOut, "Contact is still fatal after a successful catch.");
        }

        [Test]
        public void AWorkerRetreatsFromNewHeatDuringWindup()
        {
            var w = TestWorlds.NewWithoutCaves(2165);
            w.RestoreStage(8, false, 840, -32900, 0);
            w.StartStage();
            DebugWorldTools.Carve(w, 38, -326, 43, -322);
            var a = DebugWorldTools.SpawnWorker(w, 40, -326);
            TestWorlds.PlaceAt(w, a, 40, -326);
            w.Crew.StageBegin(a);
            w.Crew.SetState(a, WorkerState.Mining);
            a.BeginSwing(w, 4000, -32601);
            w.Terrain.ReplaceCell(4000, -32622, w.Generator.MagmaMaterial);
            w.Terrain.RemoveCell(4000, -32621);
            Assert.Greater(w.Magma.ActiveCount, 0);
            w.Crew.Tick(.05f);
            Assert.IsFalse(a.IsSwinging);
            Assert.Greater(a.Motor.Y, -326);
            Assert.Zero(a.LifetimeStrikes);
            Assert.IsTrue(w.Crew.ReservationCount == 0);
        }

        [Test]
        public void CleanupLeavesTheLastCellOverMeltForThePlayer()
        {
            var w = TestWorlds.NewWithoutCaves(2165);
            w.RestoreStage(8, false, 840, -32900, 0);
            w.StartStage();
            byte hot = w.Generator.MagmaMaterial;
            w.Terrain.ReplaceCell(4000, -32602, hot);
            w.Terrain.RemoveCell(3999, -32601);
            w.Terrain.RemoveCell(4001, -32601);
            var gate = w.Player.Gate;
            Assert.Zero(w.Magma.ActiveCount);
            w.Mining.Sweep(4000,-32601,4000,-32601,gate,null,preserveMelt:hot);
            Assert.IsTrue(w.Terrain.IsSolid(4000, -32601));
            Assert.Zero(w.Magma.ActiveCount);
            w.Mining.Sweep(4000,-32601,4000,-32601,gate,null);
            Assert.IsFalse(w.Terrain.IsSolid(4000, -32601));
            Assert.Greater(w.Magma.ActiveCount, 0);
        }

        [Test]
        public void AnOrdinaryFaceCanBeSafeForOnePickButUnsafeForAnother()
        {
            var w = TestWorlds.NewWithoutCaves(2165);
            w.RestoreStage(8, false, 840, -32900, 0);
            w.StartStage();
            DebugWorldTools.Carve(w, 38, -326, 43, -322);
            var small = DebugWorldTools.SpawnWorker(w, 40, -326);
            var large = DebugWorldTools.SpawnWorker(w, 40, -326);
            foreach (var miner in new[] { small, large })
            {
                TestWorlds.PlaceAt(w, miner, 40, -326);
                w.Crew.StageBegin(miner);
            }
            small.RangeLevel = 0;
            large.RangeLevel = 10;
            var rays = new JobRayCache.Rays();
            AddHit(w, small, rays, 4000, -32601, "Soil");
            Expect(w, large, rays, 4000, -32601);
            large.BeginSwing(w, 4000, -32601);
            float stamina = large.Stamina;
            w.Terrain.ReplaceCell(4013, -32617, w.Generator.MagmaMaterial);
            large.UpdateSwing(w, large.SwingDuration);
            Assert.AreEqual("no_target", large.LastStrikeIssue);
            Assert.Zero(large.LifetimeStrikes);
            Assert.AreEqual(stamina, large.Stamina);
            Assert.IsFalse(JobEvaluator.BestTargetFromRays(w, large, rays, 40, -326, out _, out _, out _));
            Expect(w, small, rays, 4000, -32601);
            small.BeginSwing(w, 4000, -32601);
            small.UpdateSwing(w, small.SwingDuration);
            Assert.AreEqual(1, small.LifetimeStrikes);
            Assert.Zero(w.Magma.ActiveCount);
        }

        [Test]
        public void ASharedFaceExposingMeltDuringTheSwingCancelsTheReplacementHit()
        {
            WorkerAgent a = Begin(out GameWorld w);
            w.Terrain.ReplaceCell(Near, -2, w.Generator.MagmaMaterial);
            float stamina = a.Stamina;
            a.BeginSwing(w, Near, -1);
            w.Terrain.RemoveCell(Near, -1);
            Assert.IsTrue(MiningTargeting.ResolveImpactCell(w, a, Near, -1, out long x, out long y));
            Assert.AreEqual(w.Generator.MagmaMaterial, w.Terrain.GetMaterial(x, y));
            a.UpdateSwing(w, a.SwingDuration);
            Assert.AreEqual("no_target", a.LastStrikeIssue);
            Assert.AreEqual(0, a.LifetimeStrikes);
            Assert.AreEqual(stamina, a.Stamina);
            Assert.AreEqual(w.Generator.MagmaMaterial, w.Terrain.GetMaterial(x, y));
        }

        [Test]
        public void TheCrewCanTakeObsidianButAvoidsAVisibleMeltOrAThinCrust()
        {
            WorkerAgent a = Begin(out GameWorld w);
            var rays = new JobRayCache.Rays();
            AddHit(w, a, rays, Near, -1, "Obsidian");
            AddHit(w, a, rays, Side, -1, "Soil");
            Expect(w, a, rays, Near, -1);
            int radius = (w.Stage.digSizes[a.RangeLevel] + 1) / 2;
            w.Terrain.ReplaceCell(Near, -1 - radius, w.Generator.MagmaMaterial);
            Expect(w, a, rays, Side, -1);
            w.Terrain.ReplaceCell(Near, -1, w.Generator.MagmaMaterial);
            w.Terrain.RemoveCell(Side, -1);
            Assert.IsFalse(JobEvaluator.BestTargetFromRays(w, a, rays, a.Motor.X, a.Motor.Y, out _, out _, out _));
        }

        [Test]
        public void AnOccupiedTileIsExcludedUntilItsOwnerReleasesIt()
        {
            WorkerAgent a = Begin(out GameWorld w);
            var rays = new JobRayCache.Rays();
            AddHit(w, a, rays, Near, -1, "Coal");
            AddHit(w, a, rays, Side, -1, "Soil");
            WorkerAgent owner = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            TestWorlds.PlaceAt(w, owner, 5.4, 0);
            w.Crew.StageBegin(owner);
            w.Crew.SetZone(owner, Near - 5, -1, Near + 5, -1);
            w.Crew.Tick(GameBootstrap.SimStep);
            Assert.AreEqual(owner.Id, w.Crew.TileOwner(Near, -1));
            Expect(w, a, rays, Side, -1);
            w.Crew.StopWork(owner);
            Expect(w, a, rays, Near, -1);
        }

        [Test]
        public void EveryReachablePartOfAnOpenFaceCanBeMined()
        {
            WorkerAgent a = Begin(out GameWorld w);
            WorkerAgent b = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            w.Crew.StageBegin(b);
            DebugWorldTools.Carve(w, 1, -1.5, 10, 1);
            var rays = new JobRayCache.Rays();
            // Walk the same unobstructed floor across several metres.
            // Being between two imagined shafts may not exclude a real hit.
            for (int x = 500; x < 900; x += 10)
            {
                rays.Count = 0;
                double fx = (x + 0.5) * WorldConstants.CellSize;
                rays.Hit[0] = TerrainQuery.Raycast(w.Terrain, fx, -0.9, fx, -1.7, 0.8,
                    out rays.HitX[0], out rays.HitY[0], out rays.Dist[0]);
                Assert.IsTrue(rays.Hit[0]);
                rays.Count = 1;
                Assert.IsTrue(JobEvaluator.BestTargetFromRays(w, a, rays, fx, -1.5, out var ax, out var ay, out _), "x=" + x);
                Assert.IsTrue(JobEvaluator.BestTargetFromRays(w, b, rays, fx, -1.5, out var bx, out var by, out _), "x=" + x);
                Assert.AreEqual(x, ax);
                Assert.AreEqual(ax, bx);
                Assert.AreEqual(ay, by);
            }
        }

        [Test]
        public void AResumedDigHeadsForThePreviousFaceBeforeCuttingAtTheEntrance()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(w, 6, -2.8, 8, 1);
            w.StageDeepCellX = 700;
            w.StageDeepCellY = -280;
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            TestWorlds.PlaceAt(w, a, 5.4, 0);
            w.Crew.StageBegin(a);
            a.DecisionTimer = 0;
            w.Crew.Tick(GameBootstrap.SimStep);
            Assert.AreEqual(WorkerState.ReturningToWork, a.State);
            Assert.Less(a.WorkNy, -24);
            Assert.IsTrue(w.Nav.IsValidNode(a.WorkNx, a.WorkNy));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.LifetimeCellsMined > 0, 20f));
            Assert.Less(a.Motor.Y, -2);
        }

        [Test]
        public void AnExposedCellBelowTheStageFloorIsNeverSelected()
        {
            WorkerAgent a = Begin(out GameWorld w);
            long floor = w.StageFloorCellY;
            DebugWorldTools.Carve(w, 4.5, (floor + 1) * WorldConstants.CellSize, 6.3, -2);
            TestWorlds.PlaceAt(w, a, 5.4, (floor + 10) * WorldConstants.CellSize);
            a.WideFan = true; // Recovery can widen the search but never cross a stage floor.
            w.Terrain.RemoveCell(Side - 1, floor);
            w.Terrain.RemoveCell(Side, floor);
            var rays = new JobRayCache.Rays();
            AddHit(w, a, rays, Side, floor - 1, "RedDiamond");
            AddHit(w, a, rays, Near, floor, "Soil");
            Expect(w, a, rays, Near, floor);
        }
    }
}
