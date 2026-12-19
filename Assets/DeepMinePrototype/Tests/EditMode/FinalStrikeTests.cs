using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public class FinalStrikeTests
    {
        private static void Load(GameWorld w, Backpack bag, int percent)
        {
            byte soil = w.Defs.Materials.IdOf("Soil");
            long grams = w.Defs.Materials.Get(soil).MassGrams;
            bag.Clear();
            bag.CapacityGrams = 100 * grams;
            bag.Add(soil, percent, grams);
        }

        private static Agent Miner(GameWorld w, bool worker)
        {
            Agent a = w.Player;
            if (worker)
            {
                WorkerAgent hired = DebugWorldTools.SpawnWorker(w, 5.4, 0);
                w.Crew.StageBegin(hired);
                a = hired;
            }
            TestWorlds.PlaceAt(w, a, 5.4, 0);
            a.MaxStamina = 100;
            a.StaminaPerStrike = 3;
            return a;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnePercentAndAlmostFullPaysTheSameWholeStrikeAsAnEmptyBag(bool worker)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            GameWorld control = TestWorlds.NewWithoutCaves(611);
            Agent a = Miner(w, worker);
            Agent b = Miner(control, worker);
            Load(w, a.Backpack, 99);
            b.Backpack.CapacityGrams = 100000000;
            long initial = a.Backpack.MassGrams;
            a.Stamina = 1f;
            b.Stamina = 100f;
            Assert.IsTrue(a.CanStartMining);
            // The starting face at 5.4 m has a fracture. Use ordinary soil for the overflow check.
            TestWorlds.PlaceAt(w, a, 12, 0);
            TestWorlds.PlaceAt(control, b, 12, 0);
            a.BeginSwing(w, 1200, -1);
            b.BeginSwing(control, 1200, -1);
            a.UpdateSwing(w, a.SwingDuration);
            b.UpdateSwing(control, b.SwingDuration);

            Assert.Greater(b.LifetimeCellsMined, 1);
            Assert.AreEqual(b.LifetimeCellsMined, a.LifetimeCellsMined);
            CollectionAssert.AreEqual(b.LastStrike.ByMaterial, a.LastStrike.ByMaterial);
            Assert.AreEqual(b.Backpack.MassGrams, a.Backpack.MassGrams - initial);
            Assert.Greater(a.Backpack.MassGrams, a.Backpack.CapacityGrams);
            Assert.AreEqual(0, a.LastStrike.CapacityBlocked);
            Assert.AreEqual(0f, a.Stamina);
            Assert.IsFalse(a.CanStartMining);
            var quote = w.Sales.Quote(a.Backpack, w.SellMultiplierPermille);
            long carried = a.Backpack.MassGrams;
            SaleReceipt sale = w.SellBackpack(a, null);
            Assert.AreEqual(carried, sale.GramsSold);
            Assert.AreEqual(quote, sale.TotalCents);
            Assert.IsTrue(a.Backpack.IsEmpty);
            Assert.IsFalse(a.CanStartMining, "selling does not restore stamina");
        }

        [TestCase(0f, 0)]
        [TestCase(10f, 100)]
        [TestCase(10f, 130)]
        public void AFullBagBlocksOnlyUntilSoldAndZeroStaminaStillBlocksWork(float stamina, int fill)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            PlayerAgent p = w.Player;
            w.Upgrades.SetLevel("player.dynamite", 1);
            TestWorlds.Run(w, w.DynamiteIntervalSeconds - .1f);
            Load(w, p.Backpack, fill);
            p.Stamina = stamina;
            Assert.IsFalse(p.ReadyToStrike(w));
            Assert.IsFalse(p.StrikeToward(w, p.Motor.X, -0.1));
            Assert.IsFalse(p.EnqueueMine(540, -1));
            TestWorlds.Run(w, .2f);
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.AreEqual(stamina > 0 ? 1 : 0, p.Throws);
            Assert.AreEqual(stamina > 0, w.DynamiteRemainingSeconds > 0);
            Assert.AreEqual(0, p.PendingCount);
            Assert.AreEqual(0, p.LifetimeStrikes);
            p.IssueMove(w, p.Motor.X - 1, 0);
            Assert.AreEqual(1, p.PendingCount);
        }

        [Test]
        public void AQueuedSwingNeverWaitsForStaminaThatWillNotRegenerate()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            PlayerAgent p = w.Player;
            p.Stamina = 0.01f;
            Assert.IsTrue(p.EnqueueMine(540, -1));
            Assert.IsTrue(p.EnqueueMine(560, -1));
            TestWorlds.Run(w, 5f);
            Assert.AreEqual(1, p.LifetimeStrikes);
            Assert.AreEqual(0, p.PendingCount);
            Assert.AreEqual(0f, p.Stamina);
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.IsTrue(p.LastStrike.InstantPaid);
            Assert.Greater((long)w.StageEarnedCents, 0);
        }

        [Test]
        public void ACommittedThrowStillPaysAfterThePackFillsBeforeImpact()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            PlayerAgent p = w.Player;
            Load(w, p.Backpack, 99);
            p.Stamina = 1f;
            w.Upgrades.SetLevel("player.dynamite", 1);
            TestWorlds.Run(w, w.DynamiteIntervalSeconds);
            Assert.AreEqual(1, w.Dynamites.Count);
            Load(w, p.Backpack, 100);
            var loadQuote = w.Sales.Quote(p.Backpack, w.SellMultiplierPermille);
            p.Stamina = 0f;
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(1, w.DynamiteBlasts);
            Assert.Greater(p.LifetimeCellsMined, 1000);
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.IsTrue(w.StageEarnedCents > loadQuote, "The committed blast paid in addition to the full bag");
        }

        private static Agent StartLargeFinalSwing(GameWorld w, bool worker)
        {
            Agent a = Miner(w, worker);
            if (worker) w.Player.Stamina = 0f;
            Load(w, a.Backpack, 99);
            a.Stamina = 1f;
            a.RangeLevel = 16;
            a.BeginSwing(w, 540, -1);
            a.SwingTime = a.SwingDuration * w.Defs.Balance.swingImpactFraction;
            return a;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EndingTheDigOnImpactCannotResumeTheOldJobOnTheNextDig(bool worker)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            Agent a = StartLargeFinalSwing(w, worker);
            w.RequestStageEnd();
            w.Tick(1f / 60f);
            Assert.AreEqual(1, a.LifetimeStrikes);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,35));
            Assert.AreEqual(StageEnd.Returned, w.LastStageEnd);
            Assert.IsNull(a.Job);
            Assert.IsFalse(a.IsSwinging);
            long mined=a.LifetimeCellsMined;
            var income=w.Wallet.LifetimeEarnedCents;
            Assert.Greater(mined,0,"The committed job is fully paid on the old trip");
            Assert.IsFalse(w.Terrain.IsSolid(540,-1));
            w.StartStage();
            w.Tick(1f / 60f);
            Assert.AreEqual(mined, a.LifetimeCellsMined);
            Assert.AreEqual(income,w.Wallet.LifetimeEarnedCents);
            Assert.IsTrue(a.Backpack.IsEmpty);
            Assert.IsFalse(w.Terrain.IsSolid(540, -1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExhaustionWaitsForTheLastJobAndItsFullSale(bool worker)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            Agent a = StartLargeFinalSwing(w, worker);
            var priorCargo = w.Sales.Quote(a.Backpack, w.SellMultiplierPermille);
            w.Tick(1f / 60f);
            Assert.AreEqual(0f, a.Stamina);
            Assert.IsNotNull(a.Job);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.Job == null, 1f));
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
            if (worker) Assert.Greater(a.Backpack.MassGrams, a.Backpack.CapacityGrams);
            else
            {
                Assert.IsTrue(a.LastStrike.InstantPaid);
                Assert.AreEqual(a.LastStrike.InstantCents + priorCargo, w.StageEarnedCents);
                Assert.IsTrue(a.Backpack.IsEmpty, "Zero stamina sells existing cargo even on an instant-pay strike");
            }

            var earned = w.Wallet.LifetimeEarnedCents;
            var quote = w.Sales.Quote(a.Backpack, w.SellMultiplierPermille);
            TestWorlds.PlaceAt(w, a, w.StageSalePoint.x, w.StageSalePoint.y);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 6f));
            Assert.AreEqual(StageEnd.Exhausted, w.LastStageEnd);
            Assert.AreEqual(earned + quote, w.Wallet.LifetimeEarnedCents);
        }

        [Test]
        public void ATimeSlicedJobKeepsItsFootprintAndAllMaterialAfterItCrossesCapacity()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            Backpack bag = w.Player.Backpack;
            Load(w, bag, 99);
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 180, 1, 2000, -180, 0, -1);
            Assert.IsTrue(w.Mining.NeedsJob(shape));
            Assert.AreEqual(shape.Size, w.Mining.FitToRoom(shape, bag).Size);
            var result = new StrikeResult(w.Defs.Materials.Count);
            var job = w.Mining.BeginJob(shape, w.Player.Gate, bag, result);
            int steps = 0;
            while (!w.Mining.StepJob(job, 700) && ++steps < 200) { }
            Assert.IsTrue(job.Done);
            Assert.Greater(steps, 1);
            Assert.AreEqual(180 * 180, result.Removed);
            Assert.AreEqual(99 + result.Removed, bag.TotalCells);
            Assert.AreEqual(0, result.CapacityBlocked);
        }

        [Test]
        public void OverCapacityCostsExactlyTheSameToCarryAsFull()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            PlayerAgent p = w.Player;
            Load(w, p.Backpack, 100);
            double speed = p.Backpack.LoadMultiplier;
            float start = p.Stamina;
            p.SetMoveInput(1, 0);
            TestWorlds.Run(w, 1f);
            float middle = p.Stamina;
            Load(w, p.Backpack, 250);
            Assert.AreEqual(1f, p.Backpack.Fill01);
            Assert.AreEqual(speed, p.Backpack.LoadMultiplier);
            TestWorlds.Run(w, 1f);
            Assert.Greater(start - middle, 0f);
            Assert.AreEqual(start - middle, middle - p.Stamina, 0.05f);
        }
    }
}
