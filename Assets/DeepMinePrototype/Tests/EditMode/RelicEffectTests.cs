using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public class RelicEffectTests
    {
        [Test]
        public void FinalBootsRetainTheirSpeedWithoutOverdrivingTheMotor()
        {
            var w = TestWorlds.New();
            var r = w.Recruitment.Generate(2, 0, 0);
            w.Upgrades.SetLevel("crew.moveSpeed", 15);
            var before = w.PreviewHire(r);
            w.RestoreStage(14,false,540,-90000,0);
            var after = w.PreviewHire(r);
            Assert.AreEqual(before.WalkSpeedMps, after.WalkSpeedMps);
            Assert.AreEqual(before.ClimbSpeedMps, after.ClimbSpeedMps);
            Assert.AreEqual(before.MineRate * 2.5f, after.MineRate);
            Assert.AreEqual(before.BackpackGrams * 4, after.BackpackGrams);
        }

        private const float Epsilon = .0001f;

        // Discovery has separate terrain coverage. Change only that flag and let the
        // normal collection path recompute stats for everyone already in the mine.
        private static void Take(GameWorld w, int id)
        {
            w.Relics[id].Revealed = true;
            Assert.IsTrue(w.CollectRelic(id), RelicCatalog.Name(id, "en"));
            Assert.IsFalse(w.CollectRelic(id));
        }

        [Test]
        public void EquipmentBonusesApplyOnceWithoutRestoringSpentStamina()
        {
            var w = TestWorlds.New();
            var p = w.Player;
            float max = p.MaxStamina, walk = p.WalkSpeed, climb = p.ClimbSpeed, rate = p.MineRate;
            long capacity = p.Backpack.CapacityGrams;
            p.Stamina = 0f;
            Take(w, RelicCatalog.Seed);
            Assert.AreEqual(max * 1.25f, p.MaxStamina);
            Assert.IsFalse(p.CanStartMining);
            Take(w, RelicCatalog.Strap);
            Assert.AreEqual(capacity + capacity / 4, p.Backpack.CapacityGrams);
            Take(w, RelicCatalog.Wheel);
            Assert.AreEqual(walk * 1.25f, p.WalkSpeed, Epsilon);
            Assert.AreEqual(climb, p.ClimbSpeed, Epsilon);
            Take(w, RelicCatalog.Hook);
            Assert.AreEqual(climb * 1.25f, p.ClimbSpeed, Epsilon);
            Take(w, RelicCatalog.Hammer);
            Assert.AreEqual(rate * 1.2f, p.MineRate, Epsilon);
            Take(w, RelicCatalog.Compass);
            Assert.AreEqual(1, p.RangeLevel);
            Assert.AreEqual(0, w.Upgrades.Level("player.range"));
            w.Upgrades.SetLevel("player.maxStamina", 3);
            w.Upgrades.SetLevel("player.mineRate", 4);
            w.ApplyAllStats();
            w.ApplyAllStats();
            Assert.AreEqual(0, p.Stamina);
            Assert.AreEqual(w.Upgrades.Value("player.maxStamina") * 1.25f, p.MaxStamina);
            Assert.AreEqual(w.Upgrades.Value("player.mineRate") * 1.2f, p.MineRate, Epsilon);
            Assert.AreEqual(capacity + capacity / 4, p.Backpack.CapacityGrams);
        }

        [Test]
        public void HoneyIncludesThirtyFivePercentOnlyForThePlayerAndBellSkipsTheCrewWait()
        {
            var w = TestWorlds.New();
            var a = DebugWorldTools.SpawnWorker(w, 12, 0);
            var p = w.Player;
            p.Stamina = p.MaxStamina * .35f;
            float cost = p.StaminaPerStrike;
            Assert.AreEqual(cost, w.PickCost(p));
            Take(w, RelicCatalog.Honey);
            a.Stamina = a.MaxStamina * .1f;
            Assert.AreEqual(a.StaminaPerStrike, w.PickCost(a));
            p.Stamina += .01f;
            Assert.AreEqual(cost, w.PickCost(p));
            float before = p.Stamina = p.MaxStamina * .35f;
            p.BeginSwing(w, 540, -1);
            p.UpdateSwing(w, p.SwingDuration);
            Assert.Greater(p.LifetimeCellsMined, 0);
            Assert.AreEqual(before - cost / 2, p.Stamina, Epsilon);
            Take(w, RelicCatalog.Bell);
            Assert.AreEqual(w.Defs.Balance.unloadSeconds * .75f, w.UnloadSeconds, Epsilon);
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void CarryingRelicsReduceOnlyTheirOwnMinersDrain(bool feather, bool pinwheel)
        {
            var w = TestWorlds.New();
            var a = DebugWorldTools.SpawnWorker(w, 12, 0);
            w.Crew.StageBegin(a);
            if (feather) Take(w, RelicCatalog.Feather);
            if (pinwheel) Take(w, RelicCatalog.Pinwheel);
            foreach (var miner in new Agent[] { w.Player, a })
            {
                miner.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 10, 150);
                miner.Stamina = 10f;
                // One movement step since the last carry check, before the worker's first decision.
                miner.StageLastX = miner.Motor.X - .1;
            }
            const float dt = 1f / 60f;
            w.Tick(dt);
            Assert.AreEqual(10f - dt * w.Upgrades.Value("player.carry") * (feather ? .5f : 1f), w.Player.Stamina, Epsilon);
            Assert.AreEqual(10f - dt * w.Upgrades.Value("crew.carry") * (pinwheel ? .5f : 1f), a.Stamina, Epsilon);
        }

        [Test]
        public void SealRespectsHiringLocksAndTheTenResumeLimit()
        {
            var w = TestWorlds.New();
            Take(w, RelicCatalog.Seal);
            Assert.AreEqual(0, w.HiresPerRound);
            w.Wallet.Earn(100000000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.recruit"));
            w.RequestStageEnd();
            TestWorlds.Run(w, .1f);
            Assert.AreEqual(2, w.HiresPerRound);
            Assert.IsNotNull(w.Hire(w.Recruitment.Pending[0]));
            Assert.IsNotNull(w.Hire(w.Recruitment.Pending[0]));
            Assert.IsNull(w.Hire(w.Recruitment.Pending[0]));
            Assert.AreEqual(HireRefusal.NoRoom, w.LastHireRefusal);
            w.Upgrades.SetLevel("crew.slots", 7);
            Assert.AreEqual(10, w.HiresPerRound);
            Assert.AreEqual(8, w.HiresLeftThisRound);
        }

        [Test]
        public void ExistingAndNewWorkersGetTheSameBonusesAsTheOffer()
        {
            var w = TestWorlds.New();
            w.Wallet.Earn(100000000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.recruit"));
            w.RequestStageEnd();
            TestWorlds.Run(w, .1f);
            var starter = w.Crew.Workers[0];
            var resume = w.Recruitment.Pending[0];
            var before = w.PreviewHire(resume);
            float max = starter.MaxStamina, climb = starter.ClimbSpeed, rate = starter.MineRate;
            long capacity = starter.Backpack.CapacityGrams;
            Take(w, RelicCatalog.Lunch);
            Assert.AreEqual(max * 1.25f, starter.MaxStamina, Epsilon);
            Take(w, RelicCatalog.Boots);
            Assert.AreEqual(climb * 1.25f, starter.ClimbSpeed, Epsilon);
            Take(w, RelicCatalog.Satchel);
            Assert.AreEqual(capacity + capacity / 4, starter.Backpack.CapacityGrams);
            Take(w, RelicCatalog.Awl);
            Assert.AreEqual(rate * 1.25f, starter.MineRate, Epsilon);
            Take(w, RelicCatalog.Star);
            Assert.AreEqual(1, starter.RangeLevel);
            var offer = w.PreviewHire(resume);
            Assert.AreEqual(before.WalkSpeedMps, offer.WalkSpeedMps);
            Assert.AreEqual(before.MaxStamina * 1.25f, offer.MaxStamina, Epsilon);
            Assert.AreEqual(before.ClimbSpeedMps * 1.25f, offer.ClimbSpeedMps, Epsilon);
            Assert.AreEqual(before.MineRate * 1.25f, offer.MineRate, Epsilon);
            Assert.AreEqual(before.BackpackGrams + before.BackpackGrams / 4, offer.BackpackGrams);
            var hire = w.Hire(resume);
            Assert.IsNotNull(hire);
            Assert.AreEqual(offer.MaxStamina, hire.MaxStamina);
            Assert.AreEqual(offer.ClimbSpeedMps, hire.ClimbSpeed);
            Assert.AreEqual(offer.MineRate, hire.MineRate);
            Assert.AreEqual(offer.BackpackGrams * w.Stage.valueDivisor, hire.Backpack.CapacityGrams);
            Assert.AreEqual(1, hire.RangeLevel);
            w.StartStage();
            Assert.AreEqual(offer.MaxStamina, hire.Stamina);
            Assert.AreEqual(offer.MineRate, hire.MineRate);
        }

        [Test]
        public void AutomaticMiningStillNeedsUnlockAndCombinesWithBothSkillBranches()
        {
            var w = TestWorlds.New();
            float period = w.DynamiteIntervalSeconds, radius = w.DynamiteRadiusMeters;
            Take(w, RelicCatalog.Glass);
            Assert.AreEqual(period * .85f, w.DynamiteIntervalSeconds, Epsilon);
            Assert.AreEqual(radius, w.DynamiteRadiusMeters);
            Take(w, RelicCatalog.Ember);
            Assert.AreEqual(radius * 1.12f, w.DynamiteRadiusMeters, Epsilon);
            Assert.IsFalse(w.AutoDynamiteUnlocked);
            w.Upgrades.SetLevel("player.dynamite", 1);
            w.Upgrades.SetLevel("player.dynamiteInterval", 3);
            w.Upgrades.SetLevel("player.dynamiteRadius", 2);
            Assert.IsTrue(w.AutoDynamiteUnlocked);
            Assert.AreEqual(w.Upgrades.Value("player.dynamiteInterval") * .85f, w.DynamiteRemainingSeconds, Epsilon);
            Assert.AreEqual(w.Upgrades.Value("player.dynamiteRadius") * 1.12f, w.DynamiteRadiusMeters, Epsilon);
        }

        [Test]
        public void ScalesAndHeartBoostSalesWithoutPayingTwice()
        {
            var w = TestWorlds.New();
            var bag = w.Player.Backpack;
            var soil = w.Defs.Materials.IdOf("Soil");
            bag.Add(soil, 1000, 150);
            var quote = w.Sales.Quote(bag, w.SellMultiplierPermille);
            Assert.AreEqual(10, w.SellMultiplierPermille);
            Take(w, RelicCatalog.Scales);
            Assert.AreEqual(12m, w.SellMultiplierPermille);
            Assert.IsTrue(w.Sales.Quote(bag, w.SellMultiplierPermille) > quote);
            w.Upgrades.SetLevel("economy.sell", 2);
            Assert.AreEqual(15.6m, w.SellMultiplierPermille);
            var expected = w.Sales.Quote(bag, w.SellMultiplierPermille);
            var before = w.Wallet.BalanceCents;
            var receipt = w.SellBackpack(w.Player, w.StageSalePoint);
            Assert.AreEqual(expected, receipt.TotalCents);
            Assert.AreEqual(before + expected, w.Wallet.BalanceCents);
            Assert.AreEqual(w.Defs.Materials.Get(soil).SellCents * 156 / 10, (long)expected);
            // Finish a shift and reload before claiming. Prior sales must never be credited twice.
            w.RequestStageEnd();
            TestWorlds.Run(w, .1f);
            var loaded = TestWorlds.New(w.Seed);
            SaveSystem.Apply(loaded, SaveSystem.Capture(w, null));
            w = loaded;
            before = w.Wallet.BalanceCents;
            Take(w, RelicCatalog.Heart);
            Assert.AreEqual(before, w.Wallet.BalanceCents);
            Assert.AreEqual(18.72m, w.SellMultiplierPermille);
            w.Upgrades.SetLevel("economy.sell", 20);
            w.RestoreStage(14, true, 540, -100000, 0);
            Assert.AreEqual(144m, w.SellMultiplierPermille);
            w.ApplyAllStats();
            Assert.AreEqual(before, w.Wallet.BalanceCents);
            var saved = SaveSystem.Capture(w, null);
            var again = TestWorlds.New(w.Seed);
            SaveSystem.Apply(again, saved);
            Assert.IsFalse(again.CollectRelic(RelicCatalog.Heart));
            Assert.AreEqual(before, again.Wallet.BalanceCents);
            Assert.AreEqual(144m, again.SellMultiplierPermille);
        }

        [Test]
        public void FullEquipmentStillGainsRealMiningDiameterAndFasterSwings()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var a = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            w.Crew.StageBegin(a);
            w.Upgrades.SetLevel("player.range", 20);
            w.Upgrades.SetLevel("crew.range", 20);
            w.ApplyAllStats();
            int Size(Agent miner) => MiningTargeting.BuildShape(w, miner, w.Defs.GetTool(miner.ToolId), 540, -1).Size;
            foreach (var miner in new Agent[] {w.Player, a})
            {
                Assert.AreEqual(240, Size(miner));
                miner.BeginSwing(w, 540, -1);
                float duration = miner.SwingDuration;
                miner.CancelSwingBeforeImpact();
                Take(w, miner.IsPlayer ? RelicCatalog.Compass : RelicCatalog.Star);
                Take(w, miner.IsPlayer ? RelicCatalog.Hammer : RelicCatalog.Awl);
                Assert.AreEqual(262, Size(miner));
                miner.BeginSwing(w, 540, -1);
                Assert.AreEqual(duration / (miner.IsPlayer ? 1.2f : 1.25f), miner.SwingDuration, Epsilon);
            }
        }

        [Test]
        public void SeedAndLunchGrantOnlyTheIncreaseOnceAndDoNotReviveAnyone()
        {
            var w = TestWorlds.New();
            var a = DebugWorldTools.SpawnWorker(w, 12, 0);
            var tired = DebugWorldTools.SpawnWorker(w, 13, 0);
            w.Crew.StageBegin(a);
            w.Crew.StageBegin(tired);
            var max = a.MaxStamina;
            a.Stamina = 7;
            tired.Stamina = 0;
            w.Player.Stamina = .5f;
            Take(w, RelicCatalog.Lunch);
            Take(w, RelicCatalog.Seed);
            w.ApplyAllStats();
            Assert.AreEqual(13f, w.Player.Stamina);
            Assert.AreEqual(7 + max * .25f, a.Stamina, Epsilon);
            Assert.Zero(tired.Stamina);
        }

        [Test]
        public void SealDiscountMatchesWalletEvenAtTheMaximumHireCount()
        {
            var w = TestWorlds.New();
            w.Wallet.Earn(100000000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.recruit"));
            w.Upgrades.SetLevel("crew.slots", 7);
            w.RequestStageEnd();
            TestWorlds.Run(w, .1f);
            var r = w.Recruitment.Pending[0];
            long full = w.HireCostOf(r);
            var cash = w.Wallet.BalanceCents;
            Take(w, RelicCatalog.Seal);
            long cost = w.PreviewHire(r).CostCents;
            Assert.AreEqual(full - full / 5, cost);
            Assert.AreEqual(10, w.HiresPerRound);
            Assert.IsNotNull(w.Hire(r, null, cost));
            Assert.AreEqual(cash - cost, w.Wallet.BalanceCents);
        }

        [TestCase(false, 50)]
        [TestCase(true, 84)]
        public void RepeatActualStrikesUntilExhaustionOnFreshGround(bool withRelics, int expected)
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var p = w.Player;
            if (withRelics)
            {
                Take(w, RelicCatalog.Seed);
                Take(w, RelicCatalog.Honey);
            }
            // Isolate strike consumption: identical untouched soil, no walking cost
            // and no cargo carried from one impact into the next.
            for (int i = 0; i < 100 && p.CanStartMining; ++i)
            {
                TestWorlds.PlaceAt(w, p, 5.4 + i, 0);
                long cells = p.LifetimeCellsMined;
                p.BeginSwing(w, 540 + 100 * i, -1);
                p.UpdateSwing(w, p.SwingDuration);
                Assert.Greater(p.LifetimeCellsMined, cells);
                p.Backpack.Clear();
            }
            Assert.AreEqual(expected, p.LifetimeStrikes);
            Assert.Zero(p.Stamina);
            Assert.IsFalse(p.CanStartMining);
        }

        [Test]
        public void AutomaticImpactFollowsActualCooldownAndUpgradedRadius()
        {
            var w = TestWorlds.New();
            w.Upgrades.SetLevel("player.dynamite", 1);
            float period = w.DynamiteIntervalSeconds;
            float radius = w.DynamiteRadiusMeters;
            float impact = 0f;
            w.DynamiteBlast += (x, y, r) => impact = r;
            TestWorlds.Run(w, period * .9f);
            Assert.AreEqual(0, w.Player.Throws);
            Take(w, RelicCatalog.Glass);
            Take(w, RelicCatalog.Ember);
            w.Tick(1f/60f);
            Assert.AreEqual(1, w.Player.Throws);
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(1, w.DynamiteBlasts);
            Assert.AreEqual(radius * 1.12f, impact, .0051f);
            Assert.Greater(w.Player.LifetimeCellsMined, 1000);
        }

        [Test]
        public void BellFinishesARealWorkerSaleAfterThreeQuartersOfTheBaseTime()
        {
            var w = TestWorlds.New();
            var a = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            w.Crew.StageBegin(a);
            Take(w, RelicCatalog.Bell);
            a.Stamina = 0;
            a.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1000, 150);
            TestWorlds.PlaceAt(w, a, w.StageSalePoint.x, w.StageSalePoint.y);
            var before = w.Wallet.BalanceCents;
            var price = w.Sales.Quote(a.Backpack, w.SellMultiplierPermille);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.State == WorkerState.Selling, 2f));
            float unloading = w.Defs.Balance.unloadSeconds * .75f;
            Assert.AreEqual(unloading,w.UnloadSeconds,Epsilon);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => a.Backpack.IsEmpty, unloading + 1f/60f));
            Assert.AreEqual(before + price, w.Wallet.BalanceCents);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RushStacksOnceWithGearAndRelicsOnlyAtTheThreeDeepStarts(bool owned)
        {
            var w = TestWorlds.New();
            var a = DebugWorldTools.SpawnWorker(w, 8, 0);
            var p = w.Player;
            Assert.AreEqual(4.444f, p.WalkSpeed, Epsilon);
            Assert.AreEqual(1f, p.MineRate, Epsilon);
            Assert.AreEqual(2000L * w.Stage.valueDivisor, p.Backpack.CapacityGrams);
            Assert.AreEqual(a.Resume.MoveSpeedMps * 4, a.WalkSpeed, Epsilon);
            Assert.AreEqual(a.Resume.mineRate, a.MineRate, Epsilon);
            Assert.AreEqual(5000L * w.Stage.valueDivisor, a.Backpack.CapacityGrams);

            foreach (string id in new[] { "moveSpeed", "mineRate", "backpack", "range" })
            {
                w.Upgrades.SetLevel("player." + id, 3);
                w.Upgrades.SetLevel("crew." + id, 4);
            }
            w.ApplyAllStats();
            if (owned)
                for (int id = 0; id < RelicCatalog.Count; ++id) Take(w, id);
            Assert.AreEqual(owned ? 20 : 0, w.RelicCount);
            float walk = p.WalkSpeed, climb = p.ClimbSpeed, rate = p.MineRate;
            long capacity = p.Backpack.CapacityGrams;
            var crew = w.PreviewHire(a.Resume);
            int[] starts = { 0, 3, 10, 25, 50, 100, 200, 300, 400, 500, 600, 700, 800, 900 };
            for (int i = 0; i < starts.Length; i++)
            {
                int depth = starts[i];
                int tier = depth == 900 ? 3 : depth == 800 ? 2 : depth == 700 ? 1 : 0;
                float speed = 1f + .5f * tier;
                int load = 1 + tier;
                string label = depth + "m";
                w.StageUnlocked = i + 1;
                w.RestoreStage(i + 1, false, 540, -depth * 100L, 0);
                w.StartStage();
                w.ApplyAllStats();
                Assert.AreEqual(depth, w.StageBaseDepth, label);
                Assert.AreEqual(tier, w.RushTier, label);
                Assert.AreEqual(walk * speed, p.WalkSpeed, Epsilon, label);
                Assert.AreEqual(climb * speed, p.ClimbSpeed, Epsilon, label);
                Assert.AreEqual(rate * speed, p.MineRate, Epsilon, label);
                Assert.AreEqual(capacity * load, p.Backpack.CapacityGrams, label);
                Assert.AreEqual(3 + (owned ? 1 : 0) + tier, p.RangeLevel, label);
                Assert.AreEqual(crew.WalkSpeedMps * speed, a.WalkSpeed, Epsilon, label);
                Assert.AreEqual(crew.ClimbSpeedMps * speed, a.ClimbSpeed, Epsilon, label);
                Assert.AreEqual(crew.MineRate * speed, a.MineRate, Epsilon, label);
                Assert.AreEqual(crew.BackpackGrams * load * w.Stage.valueDivisor, a.Backpack.CapacityGrams, label);
                Assert.AreEqual(4 + (owned ? 1 : 0) + tier, a.RangeLevel, label);
                Assert.AreEqual(crew.MaxStamina, a.MaxStamina, label);
                Assert.AreEqual(a.MineRate, w.PreviewHire(a.Resume).MineRate, label);
            }
            w.Upgrades.SetLevel("player.range", 19);
            w.Upgrades.SetLevel("crew.range", 19);
            w.ApplyAllStats();
            Assert.AreEqual(owned ? 21 : 20, p.RangeLevel);
            Assert.AreEqual(owned ? 21 : 20, a.RangeLevel);
            Assert.AreEqual(19, w.Upgrades.Level("player.range"));
            Assert.AreEqual(19, w.Upgrades.Level("crew.range"));
            var loaded = TestWorlds.New(w.Seed);
            SaveSystem.Apply(loaded, SaveSystem.Capture(w, null));
            Assert.AreEqual(3, loaded.RushTier);
            Assert.AreEqual(w.RelicCount, loaded.RelicCount);
            Assert.AreEqual(p.MineRate, loaded.Player.MineRate, Epsilon);
            Assert.AreEqual(a.MineRate, loaded.Crew.Workers[0].MineRate, Epsilon);
            Assert.AreEqual(a.Backpack.CapacityGrams, loaded.Crew.Workers[0].Backpack.CapacityGrams);
        }
    }
}
