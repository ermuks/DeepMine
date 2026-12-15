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
        public void TheCrewLeavesRibsBetweenSharedDownwardPassages()
        {
            WorkerAgent a = Begin(out GameWorld w);
            WorkerAgent b = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            w.Crew.StageBegin(b);
            DebugWorldTools.Carve(w, 1, -1.5, 10, 1);
            var rays = new JobRayCache.Rays();
            int passages = 0;
            bool inside = false;
            for (int x = 240; x < 900; x += 10)
            {
                rays.Count = 0;
                double fx = (x + 0.5) * WorldConstants.CellSize;
                rays.Hit[0] = TerrainQuery.Raycast(w.Terrain, fx, -0.9, fx, -1.7, 0.8,
                    out rays.HitX[0], out rays.HitY[0], out rays.Dist[0]);
                Assert.IsTrue(rays.Hit[0]);
                rays.Count = 1;
                bool selected = JobEvaluator.BestTargetFromRays(w, a, rays, fx, -1.5, out _, out _, out _);
                Assert.AreEqual(selected, JobEvaluator.BestTargetFromRays(w, b, rays, fx, -1.5, out _, out _, out _));
                if (selected && !inside) passages++;
                inside = selected;
            }
            Assert.GreaterOrEqual(passages, 2);
        }

        [Test]
        public void AResumedDigHeadsForThePreviousFaceBeforeCuttingAtTheEntrance()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(w, 6, -3.5, 8, 1);
            w.StageDeepCellX = 700;
            w.StageDeepCellY = -350;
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
