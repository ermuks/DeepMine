using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class CrewLifeTests
    {
        private static GameWorld Shift(int count)
        {
            var w = TestWorlds.NewWithoutCaves(611);
            if (count > 0) w.Upgrades.SetLevel("crew.recruit", 1);
            for (int i = 0; i < count; i++)
            {
                Resume r = w.Recruitment.Generate(++w.Recruitment.Serial, 0, 0);
                w.Crew.Spawn(r, 0);
            }
            w.RestoreStage(1, false, 540, 0, 0);
            w.StartStage();
            return w;
        }

        [Test]
        public void APostedWorkFaceSplitsTheCrewWithoutSendingThemBackToTheEntrance()
        {
            var w = Shift(2);
            w.RestoreStage(6, false, 700, -900, 0);
            w.Wallet.Earn(w.SignCostCents);
            Assert.IsTrue(w.BuySign());
            DebugWorldTools.Carve(w, 4, -9, 10, 1);
            w.StartStage();
            Assert.IsTrue(w.PlaceSign(700, -880));
            w.Crew.Tick(GameBootstrap.SimStep);
            var a = w.Crew.Workers[0];
            var b = w.Crew.Workers[1];
            Assert.IsTrue(a.HasWorkSpot && b.HasWorkSpot);
            var left = w.Nav.FootOf(a.WorkNx, a.WorkNy);
            var right = w.Nav.FootOf(b.WorkNx, b.WorkNy);
            Assert.Less((left.x - 7) * (right.x - 7), 0, "Two open shoulders");
            Assert.Less(System.Math.Max(left.y, right.y), -6);
            Assert.AreEqual(-900, w.StageDeepCellY, "Planning cannot award depth");
            Assert.IsTrue(TestWorlds.RunUntil(w, () =>
            {
                foreach (var miner in w.Crew.Workers)
                    Assert.IsFalse(w.CrewBarrier.Contains(miner.Motor.X, miner.Motor.Y));
                return a.LifetimeCellsMined > 0 && b.LifetimeCellsMined > 0;
            }, 25f));
            Assert.Less(System.Math.Max(a.Motor.Y, b.Motor.Y), -5);
        }

        [Test]
        public void LongDescentKeepsTheRealJobAfterAContactFreeApproachToTheSign()
        {
            var w = Shift(1);
            w.RestoreStage(6, false, 900, -6400, 0);
            w.Wallet.Earn(w.SignCostCents);
            Assert.IsTrue(w.BuySign());
            DebugWorldTools.Carve(w, 6, -64, 12, 1);
            w.StartStage();
            Assert.IsTrue(w.PlaceSign(900, -5850));
            var miner = w.Crew.Workers[0];
            w.Nav.NodeOfFoot(9, -63, out int gx, out int gy);
            w.Crew.SendToWork(miner, gx, gy);
            Assert.AreEqual(gy, miner.WorkNy);
            Assert.Greater(miner.Query.GoalNy, -w.Paths.FlatFallbackNav, "Bound the long approach");
            Assert.Less(miner.Query.GoalNy, -150, "Make progress down the shaft");
            double px = miner.Motor.X, py = miner.Motor.Y;
            Assert.IsTrue(TestWorlds.RunUntil(w, () =>
            {
                Assert.IsFalse(w.CrewBarrier.Blocks(px, py, miner.Motor.X, miner.Motor.Y));
                px = miner.Motor.X;
                py = miner.Motor.Y;
                return py < -62;
            }, 100f), "Finish the last leg around the sign");
        }

        [Test]
        public void RestartAfterAnUncommandedShaftBurnUsesTheRemainingPostFloor()
        {
            var w = Shift(0);
            var post = w.Facilities.Add(FacilityKind.Outpost, 10, -200, 1.2, 0, 0);
            w.RestoreStage(7, false, 1160, -24999, post.id);
            DebugWorldTools.Carve(w, 8, -250, 14, -198);
            w.RestoreFoundations();
            w.StartStage();
            var p = w.Player;
            Assert.IsFalse(w.Nav.HasGround(p.Motor.Nx, p.Motor.Ny));
            TestWorlds.PlaceAt(w, p, p.Motor.X, -250);
            long x = DMath.CellOfMeters(p.Motor.X);
            long y = DMath.CellOfMeters(p.Motor.Y);
            for (long i = x - 3; i <= x + 3; ++i)
                for (long j = y - 4; j < y; ++j)
                    w.Terrain.ReplaceCell(i, j, w.Generator.MagmaMaterial);
            Assert.IsTrue(w.Magma.Reaches(p.Motor.X, p.Motor.Y));
            w.CollapseInStage(p);
            Assert.AreEqual(StageEnd.Collapsed, w.LastStageEnd);
            w.StartStage();
            Assert.IsTrue(w.Nav.HasGround(p.Motor.Nx, p.Motor.Ny));
            TestWorlds.Run(w, 2f);
            Assert.AreEqual(-200, p.Motor.Y, .01);
            Assert.AreEqual(-24999, w.StageDeepCellY);
        }

        [Test]
        public void NarrowShaftStopsTheCrewOnTheApproachSideUntilTheSignMoves()
        {
            var w = Shift(1);
            w.RestoreStage(6, false, 700, -900, 0);
            w.Wallet.Earn(w.SignCostCents);
            Assert.IsTrue(w.BuySign());
            DebugWorldTools.Carve(w, 6.35, -9, 7.65, 1);
            w.StartStage();
            Assert.IsTrue(w.PlaceSign(700, -770));
            var miner = w.Crew.Workers[0];
            w.Crew.Tick(GameBootstrap.SimStep);
            Assert.IsTrue(miner.HasWorkSpot);
            var approach = w.Nav.FootOf(miner.WorkNx, miner.WorkNy);
            Assert.Greater(approach.y, -6.6);
            Assert.Less(approach.y, -4);
            Assert.IsTrue(w.RemoveSign());
            w.Crew.Tick(GameBootstrap.SimStep);
            Assert.IsTrue(miner.HasWorkSpot);
            Assert.Less(w.Nav.FootOf(miner.WorkNx, miner.WorkNy).y, -8);
        }

        [Test]
        public void OneSignKeepsItsLocationAndOwnershipAcrossSavesAndMovesWithTheOffice()
        {
            var w = Shift(1);
            w.Wallet.BalanceCents = w.SignCostCents;
            Assert.IsFalse(w.BuySign());
            w.RestoreStage(6,false,540,-10000,0);
            w.Wallet.BalanceCents--;
            Assert.IsFalse(w.BuySign());
            ++w.Wallet.BalanceCents;
            Assert.IsTrue(w.BuySign());
            Assert.IsTrue(w.Wallet.BalanceCents.IsZero);
            w.Wallet.Earn(w.SignCostCents);
            Assert.IsFalse(w.BuySign());
            w.StartStage();
            DebugWorldTools.Carve(w,6,-9,18,-1);
            var a=w.Crew.Workers[0];
            TestWorlds.PlaceAt(w,a,10,-8);
            a.Backpack.Add(w.Defs.Materials.IdOf("Soil"),1,150);
            long cargo=a.Backpack.MassGrams;
            Assert.Greater(cargo,0);
            Assert.IsFalse(w.PlaceSign(1200,-950),"Undug ground");
            Assert.IsTrue(w.PlaceSign(1200,-800));
            Assert.IsFalse(w.PlaceSign(1500,-800));
            Assert.IsFalse(w.NewQuery(w.Player,0).Barrier.Active);
            Assert.IsTrue(w.NewQuery(a,0).Barrier.Active);
            Assert.IsTrue(w.Crew.SignBlocksStrike(a,1400,-800));
            Assert.IsFalse(w.Crew.SignBlocksStrike(a,875,-800));
            Assert.AreEqual(cargo,a.Backpack.MassGrams);
            var restored = TestWorlds.NewWithoutCaves(611);
            var data = UnityEngine.JsonUtility.ToJson(SaveSystem.Capture(w,null));
            SaveSystem.Apply(restored,UnityEngine.JsonUtility.FromJson<SaveData>(data));
            Assert.IsTrue(restored.SignOwned && restored.SignPlaced);
            Assert.AreEqual(1200,restored.SignX);
            Assert.AreEqual(-800,restored.SignY);
            Assert.IsTrue(w.RemoveSign());
            Assert.IsFalse(w.Crew.SignBlocksStrike(a,1400,-800));
            Assert.AreEqual(cargo,a.Backpack.MassGrams);
            Assert.IsTrue(w.PlaceSign(1350,-800));
            Assert.AreEqual(w.SignCostCents,(long)w.Wallet.BalanceCents);
            w.RestoreStage(6,true,540,-20000,0);
            w.StartStage();
            Assert.AreEqual(7,w.StageNumber);
            Assert.IsTrue(w.SignOwned);
            Assert.IsFalse(w.SignPlaced);
        }

        [Test]
        public void WorkerAlreadyInsideWalksOutWithoutTeleportingOrDroppingCargo()
        {
            var w=Shift(1);
            w.RestoreStage(6,false,540,-10000,0);
            w.Wallet.Earn(w.SignCostCents);
            Assert.IsTrue(w.BuySign());
            w.StartStage();
            DebugWorldTools.Carve(w,6,-9,18,-1);
            var a=w.Crew.Workers[0];
            TestWorlds.PlaceAt(w,a,12,-8);
            var serial=a.Motor.PlacementSerial;
            Assert.IsTrue(w.PlaceSign(1200,-800));
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>!w.CrewBarrier.Contains(a.Motor.X,a.Motor.Y),8));
            for(int i=0;i<120;i++)
            {
                w.Tick(1f/60);
                Assert.IsFalse(w.CrewBarrier.Contains(a.Motor.X,a.Motor.Y));
            }
            Assert.AreEqual(serial,a.Motor.PlacementSerial);
        }

        private static void Sell(GameWorld w, WorkerAgent a)
        {
            byte soil = w.Defs.Materials.IdOf("Soil");
            a.Backpack.Add(soil, 50, w.Defs.Materials.Get(soil).MassGrams);
            w.SellBackpack(a, w.StageSalePoint);
        }

        [Test]
        public void ThreeMinersShareTheDownwardOrderWithoutForcedSideJobs()
        {
            var w = Shift(3);
            w.RestoreStage(1, true, 540, -300, 0);
            w.StartStage();
            Assert.AreEqual(2, w.StageNumber);
            foreach (var worker in w.Crew.Workers)
            {
                Assert.IsTrue(JobEvaluator.DownFan(worker));
                Assert.AreEqual(WorkOrderMode.Downward, worker.Order);
                Assert.Zero(worker.LifetimeCellsMined);
            }
            var a = w.Crew.Workers[1];
            var b = w.Crew.Workers[2];
            Assert.AreEqual(a.Motor.X, b.Motor.X);
            Assert.IsTrue(TestWorlds.RunUntil(w,
                () => a.LifetimeCellsMined > 0 && b.LifetimeCellsMined > 0 && w.StageDeepMeters > 3, 40f));
            Assert.AreEqual(CrewOrder.Down, w.CrewOrderNow);
            Assert.IsTrue(w.Crew.ReservationsConsistent(out _));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SeamCutUsesPhysicalRockAndPaysOnlyOnSale(bool ore)
        {
            var w = Shift(1);
            WorkerAgent a = w.Crew.Workers[0];
            if (ore) w.SetCrewOrder(CrewOrder.Ore);
            long x = 900, y = -70;
            var shape = MiningShape.Make(MiningShapeType.Blob, 24, 2, x, y, 0, -1);
            byte copper = w.Defs.Materials.IdOf("CopperOre");
            w.Terrain.BeginBatch();
            try
            {
                for (long i = x - 35; i <= x + 35; i++)
                    for (long j = y - 35; j <= y + 35; j++)
                        w.Terrain.ReplaceCell(i, j, copper);
            }
            finally { w.Terrain.EndBatch(); }
            var wallet = w.Wallet.BalanceCents;
            long before = w.Terrain.TotalCellsRemoved;
            var result = w.Mining.Strike(shape, a.Gate, a.Backpack,
                new StrikeResult(w.Defs.Materials.Count), committed:true);
            int original = result.Removed;
            w.OnStrikeCompleted(a, shape, result);
            Assert.Greater(original, 0);
            Assert.AreEqual(ore, result.Removed > original);
            Assert.AreEqual(ore ? 1 : 0, w.CrewVeinCuts);
            Assert.AreEqual((result.Removed-original)*w.Defs.Materials.Get(copper).MassGrams, w.CrewVeinGrams);
            Assert.AreEqual(w.Terrain.TotalCellsRemoved-before, a.Backpack.Counts[copper]);
            Assert.AreEqual(wallet, w.Wallet.BalanceCents);
            var quoted = w.Sales.Quote(a.Backpack,w.SellMultiplierPermille);
            w.SellBackpack(a,w.StageSalePoint);
            Assert.AreEqual(wallet+quoted, w.Wallet.BalanceCents);
            Assert.Zero(w.Exploration.Chains);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ARecordedHeatLossCoolsOnlyTheExposedSkinOnDeparture(bool thinCrust)
        {
            var w = Shift(2);
            w.RestoreStage(6, true, 540, -20000, 0);
            w.StartStage();
            w.Terrain.BeginBatch();
            try
            {
                for (int i = 735; i < 865; ++i)
                    for (int j = -25000; j < -24850; ++j)
                        w.Terrain.RemoveCell(i,j);
            }
            finally { w.Terrain.EndBatch(); }
            TestWorlds.PlaceAt(w,w.Player,8,-250);
            long x = DMath.CellOfMeters(w.Player.Motor.X);
            long y = DMath.CellOfMeters(w.Player.Motor.Y)-1;
            byte melt = w.Generator.MagmaMaterial;
            w.Terrain.BeginBatch();
            try
            {
                for (long i = x-3; i <= x+3; ++i)
                    for (long j = y-3; j <= y; ++j)
                        w.Terrain.ReplaceCell(i,j,melt);
                if (thinCrust) w.Terrain.ReplaceCell(x,y,w.Generator.MagmaShellMaterial);
            }
            finally { w.Terrain.EndBatch(); }
            Assert.IsTrue(w.Magma.Reaches(w.Player.Motor.X,w.Player.Motor.Y));
            double footX = w.Player.Motor.X, footY = w.Player.Motor.Y;
            w.CollapseInStage(w.Player);
            Assert.AreEqual(StageEnd.Collapsed,w.LastStageEnd);
            Assert.AreEqual(melt,w.Terrain.GetMaterial(x,y-1));
            var saved = w.CaptureCrewLife();
            w.RestoreCrewLife(null);
            w.RestoreCrewLife(saved);
            var money = w.Wallet.BalanceCents;
            long cells = w.Terrain.TotalCellsRemoved;
            w.StartStage();
            Assert.IsTrue(w.KnownCrewHazard(x,y));
            Assert.IsFalse(w.KnownCrewHazard(x+300,y));
            Assert.Greater(w.CrewCoolingCells,0);
            Assert.AreEqual(w.Generator.MagmaShellMaterial,w.Terrain.GetMaterial(x,y));
            Assert.IsFalse(w.Magma.Reaches(footX, footY), "Reusing the same foothold must not trigger a second burn");
            Assert.AreEqual(melt,w.Terrain.GetMaterial(x,y-2));
            Assert.AreEqual(cells,w.Terrain.TotalCellsRemoved);
            Assert.AreEqual(money,w.Wallet.BalanceCents);
            Assert.IsFalse(w.CaptureCrewLife().needsCooling);
        }

        [Test]
        public void CommandUnlocksAndRallyUseAnActualWalk()
        {
            var empty = Shift(0);
            Assert.IsFalse(empty.SetCrewOrder(CrewOrder.Down));
            var solo = Shift(1);
            Assert.IsTrue(solo.SetCrewOrder(CrewOrder.Ore));
            Assert.IsFalse(solo.SetCrewOrder(CrewOrder.Rally));
            Assert.Zero(solo.CrewCarrierCount);
            var w = Shift(2);
            var a = w.Crew.Workers[0];
            var b = w.Crew.Workers[1];
            w.Crew.StopWork(b);
            TestWorlds.PlaceAt(w, w.Player, 9, 0);
            double start = a.Motor.X;
            Assert.IsTrue(w.SetCrewOrder(CrewOrder.Rally));
            Assert.AreEqual(WorkerState.ReturningToWork, a.State);
            Assert.AreEqual(start, a.Motor.X);
            Assert.AreEqual(WorkerState.Stopped, b.State);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.Motor.X > start + 1, 4));
            Assert.IsTrue(w.SetCrewOrder(CrewOrder.Down));
            Assert.AreEqual(WorkOrderMode.Downward, a.Order);
            Assert.IsTrue(w.Crew.ReservationsConsistent(out string why), why);
        }

        [Test]
        public void RallyFinishesOnNearbyWorkAndRestoresThePreviousOrder()
        {
            var w = Shift(4);
            Assert.IsTrue(w.SetCrewOrder(CrewOrder.Ore));
            Assert.IsTrue(w.SetCrewOrder(CrewOrder.Rally));
            Assert.AreEqual(12, w.RallyCutsLeft);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.CrewOrderNow == CrewOrder.Ore, 40));
            Assert.Zero(w.RallyCutsLeft);
            Assert.AreEqual(1, w.CrewRallies);
            Assert.IsTrue(w.Crew.ReservationsConsistent(out string why), why);
        }

        [Test]
        public void OreOrderChoosesRichShallowsAndDownOrderChoosesDepth()
        {
            var w = Shift(1);
            var a = w.Crew.Workers[0];
            TestWorlds.PlaceAt(w, a, 5.4, 0);
            w.Terrain.ReplaceCell(540, -1, w.Defs.Materials.IdOf("RedDiamond"));
            w.Terrain.RemoveCell(561, -1);
            w.Terrain.RemoveCell(562, -1);
            w.Terrain.ReplaceCell(562, -2, w.Defs.Materials.IdOf("Soil"));
            var rays = new JobRayCache.Rays { Count = 2 };
            for (int i = 0; i < 2; i++)
            {
                rays.Hit[i] = TerrainQuery.Raycast(w.Terrain, a.Motor.X, a.Motor.Y + w.Defs.Balance.reachOriginHeight,
                    5.405 + i * .22, -.005 - i * .01, w.Defs.Balance.reachMeters,
                    out rays.HitX[i], out rays.HitY[i], out rays.Dist[i]);
                Assert.IsTrue(rays.Hit[i]);
            }
            foreach (CrewOrder order in new[] { CrewOrder.Down, CrewOrder.Ore, CrewOrder.Down })
            {
                Assert.IsTrue(w.SetCrewOrder(order));
                Assert.IsTrue(JobEvaluator.BestTargetFromRays(w, a, rays, a.Motor.X, a.Motor.Y,
                    out long x, out long y, out _));
                Assert.AreEqual(order == CrewOrder.Down ? 562 : 540, x);
                Assert.AreEqual(order == CrewOrder.Down ? -2 : -1, y);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HandoffConservesMaterialsAndCannotCrossSolidGround(bool wall)
        {
            var w = Shift(4);
            Assert.AreEqual(1, w.CrewCarrierCount);
            var miner = w.Crew.Workers.Find(a => !a.IsPorter);
            var carrier = w.Crew.Workers.Find(a => a.IsPorter);
            TestWorlds.PlaceAt(w, miner, 5.4, 0);
            TestWorlds.PlaceAt(w, carrier, 6.7, 0);
            foreach (var a in w.Crew.Workers) a.DecisionTimer = 3;
            miner.DecisionTimer = 0;
            byte soil = w.Defs.Materials.IdOf("Soil");
            byte coal = w.Defs.Materials.IdOf("Coal");
            if (wall) for (int y = 0; y < 120; y++) Assert.IsTrue(w.Terrain.SetCell(605, y, soil));
            long mass = w.Defs.Materials.Get(soil).MassGrams;
            long n = miner.Backpack.CapacityGrams / mass + 1;
            miner.Backpack.Add(soil, n, mass);
            miner.Backpack.Add(coal, 4, w.Defs.Materials.Get(coal).MassGrams);
            long total = miner.Backpack.MassGrams;
            var price = w.Sales.Quote(miner.Backpack, w.SellMultiplierPermille);
            var balance = w.Wallet.BalanceCents;
            w.Crew.Tick(1f / 60);
            Assert.AreEqual(wall ? 0 : 1, w.CrewRelayCount);
            Assert.AreEqual(wall, carrier.Backpack.IsEmpty);
            Assert.AreEqual(!wall, miner.Backpack.IsEmpty);
            var bag = wall ? miner.Backpack : carrier.Backpack;
            Assert.AreEqual(n, bag.Counts[soil]);
            Assert.AreEqual(4, bag.Counts[coal]);
            Assert.AreEqual(total, bag.MassGrams);
            Assert.AreEqual(balance, w.Wallet.BalanceCents);
            if (wall) return;
            foreach (var a in w.Crew.Workers) if (!a.IsPorter) w.Crew.StopWork(a);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.CrewSales == 1, 30));
            Assert.AreEqual(balance + price, w.Wallet.BalanceCents);
            Assert.IsTrue(carrier.Backpack.IsEmpty);
        }

        [Test]
        public void AllTwentySkillsApplyToTheOfferOrTheActualSale()
        {
            var w = Shift(1);
            WorkerAgent a = w.Crew.Workers[0];
            Resume r = a.Resume;
            w.Upgrades.SetLevel("crew.recruit", 0);
            HirePreview plain = w.PreviewHire(r);
            w.Upgrades.SetLevel("crew.recruit", 1);
            for (int id = 0; id < 20; id++)
            {
                r.skill = id;
                HirePreview offer = w.PreviewHire(r);
                w.ApplyWorkerStats(a);
                Assert.AreEqual(offer.MineRate, a.MineRate);
                Assert.AreEqual(offer.MaxStamina, a.MaxStamina);
                Assert.AreEqual(offer.ClimbSpeedMps, a.ClimbSpeed);
                Assert.AreEqual(offer.BackpackGrams * w.Stage.valueDivisor, a.Backpack.CapacityGrams);
                if (GameWorld.TraitOf(r) != CrewTrait.Unload)
                {
                    Assert.IsTrue(offer.MineRate > plain.MineRate || offer.BackpackGrams > plain.BackpackGrams ||
                        offer.MaxStamina > plain.MaxStamina || offer.ClimbSpeedMps > plain.ClimbSpeedMps);
                    continue;
                }
                TestWorlds.PlaceAt(w, a, w.StageSalePoint.x, w.StageSalePoint.y);
                w.Crew.StageBegin(a);
                a.Stamina = 0;
                a.DecisionTimer = 0;
                byte soil = w.Defs.Materials.IdOf("Soil");
                a.Backpack.Add(soil, 5, w.Defs.Materials.Get(soil).MassGrams);
                w.Crew.Tick(1f / 60);
                Assert.AreEqual(WorkerState.Selling, a.State);
                Assert.AreEqual(w.UnloadSeconds * .4f, a.UnloadTimer, .0001f);
            }
        }

        [Test]
        public void RealSalesGrantPersonalMasteryAndPersistByResume()
        {
            var w = Shift(2);
            var a = w.Crew.Workers[0];
            var other = w.Crew.Workers[1];
            var baseRate = a.MineRate;
            for (int i = 0; i < 3; i++) Sell(w, a);
            w.SellBackpack(a, w.StageSalePoint);
            Assert.AreEqual(3, w.CrewSales);
            Assert.AreEqual(1, w.CrewMastery(a.Resume));
            Assert.Zero(w.CrewMastery(other.Resume));
            Assert.AreEqual(baseRate * 1.08f, a.MineRate, .0001f);
            Assert.IsTrue(w.SetCrewOrder(CrewOrder.Ore));
            var data = w.CaptureCrewLife();
            w.RestoreCrewLife(null);
            Assert.Zero(w.CrewMastery(a.Resume));
            w.RestoreCrewLife(data);
            w.ApplyAllStats();
            Assert.AreEqual(CrewOrder.Ore, w.CrewOrderNow);
            Assert.AreEqual(1, w.CrewMastery(a.Resume));
            Assert.AreEqual(baseRate * 1.08f, a.MineRate, .0001f);
            Assert.AreEqual(a.MineRate, w.PreviewHire(a.Resume).MineRate);
        }

        [Test]
        public void ThreeDistinctSellersTriggerGlassAndSealHatchesOncePerStage()
        {
            var w = Shift(3);
            w.Relics[RelicCatalog.Seal].Owned = true;
            w.Relics[RelicCatalog.Glass].Owned = true;
            var crew = w.Crew.Workers;
            for (int i = 0; i < 16; ++i) Sell(w, crew[0]);
            Sell(w, crew[1]);
            Assert.Zero(w.CrewRushSeconds);
            float baseRate = crew[1].MineRate;
            Sell(w, crew[2]);
            Assert.AreEqual(12f, w.CrewRushSeconds);
            Assert.AreEqual(baseRate * 1.25f, crew[1].MineRate, .0001f);
            Assert.AreEqual(3, crew.Count);
            w.RestoreStage(1, false, 540, 0, 0);
            w.StartStage();
            Assert.AreEqual(4, crew.Count);
            Assert.AreEqual(1, w.CrewHatches);
            Assert.Zero(w.CrewRushSeconds);
            for (int i = 0; i < 18; ++i) Sell(w, crew[0]);
            w.RestoreStage(1, false, 540, 0, 0);
            w.StartStage();
            Assert.AreEqual(4, crew.Count);
        }
    }
}
