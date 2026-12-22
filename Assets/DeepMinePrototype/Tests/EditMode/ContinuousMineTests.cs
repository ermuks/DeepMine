using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class ContinuousMineTests
    {
        private static GameWorld Start(bool continuous = true, bool staffed = true)
        {
            var w = new GameWorld(TestWorlds.Load(),611,continuousMining:continuous);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            if (continuous && staffed) TestWorlds.AddEmployee(w);
            return w;
        }

        private static GameWorld Reload(GameWorld old)
        {
            var data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(old,new SettingsSave())));
            var w = Start(staffed: false);
            SaveSystem.Apply(w, data);
            return w;
        }

        [Test]
        public void StarterCrewClearsItsWidthAndEveryRangeUpgradeStillGrows()
        {
            var w = Start();
            var miner = w.Crew.Workers[0];
            int Size(GameWorld world, Agent actor) =>
                MiningTargeting.BuildShape(world, actor, world.Defs.GetTool(actor.ToolId), 540, -1).Size;
            int[] early = { 30, 32, 35, 38, 41, 45, 49, 54, 60, 67, 75 };
            Assert.AreEqual(14, Size(w, w.Player));
            int previous = 0;
            for (int level = 0; level <= 20; ++level)
            {
                w.Upgrades.SetLevel("crew.range", level);
                w.ApplyWorkerStats(miner);
                int size = Size(w, miner);
                Assert.AreEqual(level < early.Length ? early[level] : w.Stage.digSizes[level], size);
                Assert.Greater(size, previous);
                previous = size;
            }
            Assert.AreEqual(240, previous);
            var legacy = Start(false);
            Assert.AreEqual(14, Size(legacy, DebugWorldTools.SpawnWorker(legacy, 5.4, 0)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OpenBottomCrossingStartsWithinOnePathBudget(bool posted)
        {
            var w = Start();
            w.RestoreStage(14, true, 540, -100000, 0);
            DebugWorldTools.Carve(w, 2, -20, 32, -5);
            if (posted)
            {
                w.Wallet.Earn(w.SignCostCents);
                Assert.IsTrue(w.BuySign());
                w.StartStage();
                Assert.IsTrue(w.PlaceSign(1600, -1990));
            }
            var a = DebugWorldTools.SpawnWorker(w, 4, -20);
            w.Nav.NodeOfFoot(28, -20, out int nx, out int ny);
            w.Paths.StepBudget = PathScheduler.GameStepBudget;
            w.Crew.SendToWork(a, nx, ny);
            var q = a.Query;
            Assert.NotNull(q);
            w.Paths.Tick();
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            Assert.AreEqual(nx, q.EndNx);
            Assert.AreEqual(ny, q.EndNy);
            Assert.That(q.Expanded, Is.InRange(1, PathScheduler.GameStepBudget));
            Assert.AreEqual(w.Defs.Balance.workerPathMaxNodes, q.MaxNodes);
            Assert.Greater(q.Steps.Count, 0);
            Assert.AreEqual(posted, q.Barrier.Active);
            var last = w.Nav.FootOf(q.StartNx, q.StartNy);
            var end = w.Nav.FootOf(nx, ny);
            Assert.AreEqual(posted, q.Barrier.Blocks(last.x, last.y, end.x, end.y));
            foreach (var step in q.Steps)
            {
                var next = w.Nav.FootOf(step.Nx, step.Ny);
                Assert.IsFalse(q.Barrier.BlocksStep(last.x, last.y, next.x, next.y, step.Kind));
                last = next;
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OpenBottomHaulEndsAtRealPostWithoutRemoteSale(bool distantMagma)
        {
            var w = Start();
            w.RestoreStage(14, true, 540, -100000, 0);
            DebugWorldTools.Carve(w, 1, -20, 32, 0);
            if (distantMagma)
            {
                DebugWorldTools.Carve(w, 5, -277, 10, -272);
                Assert.IsTrue(w.Terrain.SetCell(697, -27505, w.Generator.MagmaMaterial));
                Assert.Greater(w.Magma.ActiveCount, 0);
            }
            var a = DebugWorldTools.SpawnWorker(w, 27, -20);
            w.Crew.StageBegin(a);
            a.StageHidden = a.StageOut = false;
            byte soil = w.Defs.Materials.IdOf("Soil");
            long mass = w.Defs.Materials.Get(soil).MassGrams;
            a.Backpack.CapacityGrams = mass;
            a.Backpack.Add(soil, 1, mass);
            var balance = w.Wallet.BalanceCents;
            w.Paths.StepBudget = PathScheduler.GameStepBudget;
            for (int i = 0; i < 7 && a.Query == null; ++i) w.Crew.Tick(1f / 60);
            var q = a.Query;
            Assert.NotNull(q);
            Assert.AreEqual(GoalMode.Predicate, q.Mode);
            Assert.AreEqual(distantMagma, q.Barrier.Active);
            for (int i = 0; i < 6 && !q.IsDone; ++i) w.Paths.Tick();
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            var end = w.Nav.FootOf(q.EndNx, q.EndNy);
            Assert.NotNull(w.Facilities.SalePointAtFoot(end.x, end.y));
            Assert.AreEqual(mass, a.Backpack.MassGrams);
            Assert.AreEqual(balance, w.Wallet.BalanceCents);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ActiveHaulCanTakeNewPlayerLinkOnlyWhenUnposted(bool posted)
        {
            var w = Start();
            w.RestoreStage(6, false, 4000, -1400, 0);
            w.Wallet.Earn(w.SignCostCents);
            Assert.IsTrue(w.BuySign());
            DebugWorldTools.Carve(w,39,-15,42.2,-11.1);
            DebugWorldTools.Carve(w,39,-10.9,42.2,-7);
            DebugWorldTools.Carve(w,41,-15,42.2,-7);
            w.StartStage();
            if (posted) Assert.IsTrue(w.PlaceSign(4000,-1140));

            var a = w.Crew.Workers[0];
            a.StageHidden = a.StageOut = false;
            TestWorlds.PlaceAt(w,a,40,-14);
            w.Crew.StageBegin(a);
            byte soil = w.Defs.Materials.IdOf("Soil");
            a.Backpack.Add(soil, 17, w.Defs.Materials.Get(soil).MassGrams);
            var route = new System.Collections.Generic.List<PathStep>();
            int x = a.Motor.Nx, y = a.Motor.Ny;
            void Leg(int dx,int dy,int count)
            {
                for (int i = 0; i < count; ++i)
                {
                    x += dx;
                    y += dy;
                    Assert.IsTrue(w.Nav.IsValidNode(x,y));
                    route.Add(new PathStep { Nx=x, Ny=y, Kind=StepKind.Climb });
                }
            }
            Leg(0,1,10);
            Leg(1,0,16);
            Leg(0,1,36);
            Leg(-1,0,16);
            Leg(0,1,6);
            w.Crew.SetState(a,WorkerState.ReturningToCamp);
            a.Motor.SetPath(w,a,route);
            int placement = a.Motor.PlacementSerial;
            var hit = MiningShape.Make(MiningShapeType.Square,80,1,4000,-1100,1,0);
            var result = new StrikeResult(w.Defs.Materials.Count);
            w.Mining.Strike(hit,w.Player.Gate,w.Player.Backpack,result,true,true);
            Assert.AreEqual(1,w.PassageOpenings);
            w.Crew.Tick(1f/60);
            Assert.AreEqual(posted ? 0 : 1, w.Crew.ShortcutSplices);
            if (posted) Assert.Zero(w.Crew.ShortcutMeters);
            else Assert.Greater(w.Crew.ShortcutMeters, 1.0);
            Assert.AreEqual(x,a.Motor.Path[a.Motor.Path.Count-1].Nx);
            Assert.AreEqual(y,a.Motor.Path[a.Motor.Path.Count-1].Ny);
            Assert.AreEqual(17,a.Backpack.TotalCells);
            Assert.AreEqual(placement,a.Motor.PlacementSerial);
            Assert.Zero(w.PassageCount, "A changed plan is not a completed crossing");
        }

        [Test]
        public void LoadedOrEmptyWorkerAvoidsLethalDiagonalAfterLandingAndCanRetreat()
        {
            var w = Start();
            var a = w.Crew.Workers[0];
            DebugWorldTools.Carve(w,5,-277,10,-272);
            // Replay the 1318 contact geometry. Neither endpoint hits the
            // five-centimetre burn samples, but a point in between does.
            Assert.IsTrue(w.Terrain.SetCell(697,-27505,w.Generator.MagmaMaterial));
            TestWorlds.PlaceAt(w,a,7.2,-275);
            Assert.IsFalse(w.Magma.Reaches(7.2,-275));
            Assert.IsFalse(w.Magma.Reaches(7.1,-275.1));
            Assert.IsTrue(w.Magma.Reaches(7.172,-275.028));
            int x=a.Motor.Nx, y=a.Motor.Ny;
            a.Motor.SetPath(w,a,new System.Collections.Generic.List<PathStep> {
                new PathStep {Nx=x-1,Ny=y-1,Kind=StepKind.Climb}
            });
            a.Motor.Update(w,a,1f/60);
            Assert.IsTrue(a.Motor.Broken);
            Assert.AreEqual(7.2,a.Motor.X,.001);
            var guard=w.NewQuery(a,6).Barrier;
            Assert.IsTrue(guard.BlocksStep(7.2,-275,7.1,-275.1,StepKind.Climb));
            Assert.IsFalse(guard.BlocksStep(7.2,-275,7.3,-275,StepKind.Climb));
            Assert.IsTrue(w.Magma.Reaches(7.172,-275.028));
        }

        [Test]
        public void OfficeAndObservationKeepTheSameMinerAndLoad()
        {
            var w=Start();
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.AreEqual(1,w.Crew.Count);
            var a=w.Crew.Workers[0];
            a.Stamina=0;
            Assert.IsTrue(a.HasStaminaForStrike);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>a.LifetimeStrikes>0,12));
            // The physical trip credits stock. The owner decides when to sell.
            // A novice's first normal delivery can take more than a minute.
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.CrewSales>0,150));
            TestContext.WriteLine($"First office delivery at {w.Clock.SimTime:F2}s");
            Assert.Zero(w.Wallet.LifetimeEarnedCents.Sign);
            Assert.Positive(w.Market.Grams());
            var firstDelivery = w.MarketQuote();
            Assert.AreEqual(firstDelivery, w.SellStock());
            Assert.AreEqual(firstDelivery, w.Wallet.LifetimeEarnedCents);
            Assert.Greater((long)w.Wallet.LifetimeEarnedCents,0);
            Assert.Zero(w.Player.LifetimeStrikes);
            int placement=a.Motor.PlacementSerial;
            var strikes=a.LifetimeStrikes;
            Assert.IsTrue(w.StartDispatch());
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>a.LifetimeStrikes>strikes,15));
            Assert.IsTrue(w.JoinDispatch());
            Assert.IsTrue(w.HasLeftOffice);
            w.Player.Stamina=0;
            Assert.IsTrue(w.Player.CanStartMining);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,2));
            Assert.AreEqual(placement,a.Motor.PlacementSerial);
            Assert.AreEqual(1,w.StageRuns);
            Assert.AreSame(a,w.Crew.Workers[0]);
        }

        [Test]
        public void OneContinuousCutUnlocksTheNextBandWithoutAChargeOrRecall()
        {
            var w=Start();
            w.StartStage();
            var a=w.Crew.Workers[0];
            var location=a.Motor.PlacementSerial;
            var cost=w.Wallet.BalanceCents;
            DebugWorldTools.Carve(w,39,-2.99,41,0);
            TestWorlds.PlaceAt(w,w.Player,40,-2.9);
            w.Player.BeginSwing(w,4000,-300);
            w.Player.UpdateSwing(w,w.Player.SwingDuration);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StageNumber==2,1));
            Assert.AreEqual(10,w.StageGoalDepth);
            Assert.AreEqual(-1000,w.Rights.FloorCellY);
            Assert.AreEqual(location,a.Motor.PlacementSerial);
            Assert.AreEqual(StagePhase.Running,w.StagePhase);
            Assert.AreEqual(1,w.StageRuns);
            Assert.AreEqual(0,w.StageUnlockCost(2));
            Assert.IsFalse(w.CanUnlockNextStage);
            Assert.GreaterOrEqual((long)w.Wallet.BalanceCents,(long)cost);
            Assert.AreEqual(-3,w.StageSalePoint.y,.01);
            Assert.IsFalse(w.Terrain.IsSolid(4000,-300));
        }

        [Test]
        public void ReturningAndSavingNeverPayWorkerCargoOrDoubleTheRoster()
        {
            var w=Start();
            w.StartStage();
            var a=w.Crew.Workers[0];
            byte soil=w.Defs.Materials.IdOf("Soil");
            a.Backpack.Add(soil,2,w.Defs.Materials.Get(soil).MassGrams);
            var balance=w.Wallet.BalanceCents;
            w.RequestStageEnd();
            w.Tick(1f/60);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.AreEqual(balance,w.Wallet.BalanceCents);
            Assert.AreEqual(2,a.Backpack.TotalCells);
            var reload=Reload(w);
            Assert.AreEqual(1,reload.Crew.Count);
            Assert.AreEqual(2,reload.Crew.Workers[0].Backpack.TotalCells);
            Assert.AreEqual(balance,reload.Wallet.BalanceCents);
            Assert.AreEqual(StagePhase.Hub,reload.StagePhase);
            Assert.IsTrue(TestWorlds.RunUntil(reload,()=>reload.CrewSales>0,150));
            Assert.IsTrue(reload.Wallet.LifetimeEarnedCents.IsZero);
            Assert.AreEqual(balance-reload.Wallet.SpentBy[(int)SpendKind.Upkeep],reload.Wallet.BalanceCents);
            Assert.Positive(reload.Market.Grams());
            var stored = Reload(reload);
            Assert.AreEqual(reload.Market.Grams(),stored.Market.Grams());
            Assert.AreEqual(reload.Wallet.BalanceCents,stored.Wallet.BalanceCents);
            Assert.IsTrue(stored.Wallet.LifetimeEarnedCents.IsZero);
            Assert.AreEqual(reload.MarketQuote(),stored.SellStock());
            Assert.Positive(stored.Wallet.LifetimeEarnedCents.Sign);
            Assert.Zero(stored.SellStock().Sign);
            Assert.AreEqual(stored.Wallet.LifetimeEarnedCents, reload.SellStock());
            Assert.Greater((long)reload.Wallet.LifetimeEarnedCents,0);
        }

        [Test]
        public void InjuryCostsCargoAndTimeEvenAcrossOfficeAndReload()
        {
            var w=Start();
            var a=w.Crew.Workers[0];
            w.CollapseInStage(a);
            Assert.IsTrue(a.StageOut);
            Assert.AreEqual(1,w.RecoveringCrew);
            TestWorlds.Run(w,12);
            var reload=Reload(w);
            Assert.AreEqual(1,reload.RecoveringCrew);
            TestWorlds.Run(reload,15);
            Assert.AreEqual(1,reload.RecoveringCrew);
            TestWorlds.Run(reload,4);
            Assert.Zero(reload.RecoveringCrew);
            Assert.IsFalse(reload.Crew.Workers[0].StageOut);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LongReturnsUseRealShaftStandsBeforeAndAfterTheFaceFallsIdle(bool abandoned)
        {
            var w=Start();
            var a=w.Crew.Workers[0];
            w.RestoreStage(5,false,4000,-7020,0);
            DebugWorldTools.Carve(w,38,-70.4,42,0);
            TestWorlds.PlaceAt(w,a,40,0);
            a.StageHidden=a.StageOut=false;
            w.Crew.StageBegin(a);
            // A miner used these stands before unloading. The open wall
            // admits a descent but the floor is outside the short path radius.
            for(int m=4;m<=68;m+=4)
            {
                w.Nav.NodeOfFoot(40,-m,out int x,out int y);
                Assert.IsTrue(w.Nav.IsValidNode(x,y));
                w.Crew.NoteWorkFront(x,y);
            }
            var before=a.Motor.PlacementSerial;
            if (abandoned)
            {
                a.WideFan=true;
                w.Clock.SimTime+=25;
                w.Crew.NoteWorkFront(a.Motor.Nx,a.Motor.Ny);
                Assert.IsTrue(TestWorlds.RunUntil(w,()=>a.State==WorkerState.ReturningToWork,2));
            }
            else
            {
                w.Nav.NodeOfFoot(40,-68,out int x,out int y);
                w.Crew.SendToWork(a,x,y);
                Assert.That(a.Query.GoalNy, Is.GreaterThan(y));
                Assert.That(a.Motor.Ny - a.Query.GoalNy, Is.InRange(32, w.Paths.FlatFallbackNav / 2));
            }
            Assert.That(a.WorkNy,Is.LessThan(-650));
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>a.Motor.Y < -65,55));
            Assert.AreEqual(before,a.Motor.PlacementSerial);
            Assert.IsFalse(a.WideFan);
        }

        [Test]
        public void OldCompletedSaveOpensTheNextPostWithoutBuyingAnUnlock()
        {
            var old=Start(false);
            old.RestoreStage(1,true,540,-300,0);
            TestWorlds.AddEmployee(old);
            int serial=old.Crew.Workers[0].Resume.serial;
            var balance=old.Wallet.BalanceCents;
            var w=Reload(old);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.AreEqual(2,w.StageNumber);
            Assert.AreEqual(balance,w.Wallet.BalanceCents);
            Assert.AreEqual(1,w.Crew.Count);
            Assert.AreEqual(serial,w.Crew.Workers[0].Resume.serial);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.Crew.Workers[0].LifetimeStrikes>0,30));
        }
    }
}
