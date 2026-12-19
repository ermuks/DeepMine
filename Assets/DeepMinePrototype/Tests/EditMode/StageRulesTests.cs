using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>The stage rules on the shipped tables: one dig per stamina bar, a sale point per stage.</summary>
    [StageRules]
    public class StageRulesTests
    {
        [Test]
        public void StageEightMovesTheRoomWithoutBreakingTheShaftOrOpeningTheSeam()
        {
            var w = TestWorlds.New(34265);
            w.RestoreStage(7, true, 395, -30000, 0);
            w.Excavate(350, -30000, 439, -29600);
            byte melt = w.Generator.MagmaMaterial;
            Assert.AreEqual(melt, w.Terrain.GetMaterial(600, -29784));
            w.StartStage();
            Assert.AreEqual(8, w.StageNumber);
            Assert.AreEqual(395, w.StageDeepCellX);
            Assert.AreEqual(-300, w.StageSalePoint.y, 1e-6);
            Assert.AreEqual(2.0, w.StageSalePoint.x + 1.2, 1e-6, "nearest safe centre on the 10 cm grid");
            w.Nav.NodeOfFoot(3.95, -300, out int shaft, out int floor);
            w.Nav.NodeOfFoot(w.Player.Motor.X, w.Player.Motor.Y, out int start, out int level);
            Assert.AreEqual(floor, level);
            Assert.Less(start, shaft);
            for (int x = start; x <= shaft; ++x) Assert.IsTrue(w.Nav.IsValidNode(x, floor));
            for (int y = floor; y <= floor + 25; ++y) Assert.IsTrue(w.Nav.Fits(shaft, y));
            Assert.IsTrue(w.Terrain.IsSolid(500, -29784));
            Assert.AreEqual(melt, w.Terrain.GetMaterial(600, -29784));
            Assert.Zero(w.Magma.ActiveCount);
        }

        [Test]
        public void HotRockOutsideThePostCannotBeCopiedIntoTheFloor()
        {
            var w = TestWorlds.NewWithoutCaves(678);
            w.RestoreStage(7, true, 8350, -30000, 0);
            Assert.AreEqual(w.Generator.MagmaMaterial, w.Generator.MaterialAt(8046, -30064));
            w.Terrain.RemoveCell(8500, -30001);
            w.StartStage();
            Assert.AreEqual(83.5, w.StageSalePoint.x + 1.2, 1e-6);
            Assert.AreEqual(w.Defs.Materials.IdOf("Stone"), w.Terrain.GetMaterial(8500, -30001));
            Assert.AreEqual(w.Generator.MagmaMaterial, w.Terrain.GetMaterial(8046, -30064));
            Assert.Zero(w.Magma.ActiveCount);
        }

        [Test]
        public void MovedMeltAtTheLeftEdgeKeepsAnIntactWallOnTheNegativeGrid()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(7, true, -4000, -30000, 0);
            Assert.IsTrue(w.Terrain.ReplaceCell(-4291, -29800, w.Generator.MagmaMaterial));
            w.StartStage();
            // A 10 cm shift puts the first empty cell next to melt, so take the next site.
            Assert.AreEqual(-39.8, w.StageSalePoint.x + 1.2, 1e-6);
            Assert.IsTrue(w.Terrain.IsSolid(-4290, -29800));
            Assert.IsFalse(w.Terrain.IsSolid(-4280, -29800));
            Assert.Zero(w.Magma.ActiveCount);
        }

        [Test]
        public void NoSafeRoomPreservesThePreviousStationAndUnlocksTheNextFloor()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(6, true, 4000, -20000, 0);
            w.StartStage();
            int oldPost = w.StagePostId;
            Assert.AreNotEqual(0, oldPost);
            w.RestoreStage(7, true, 4000, -30000, oldPost);
            Assert.IsTrue(w.Terrain.ReplaceCell(4000, -29960, w.Generator.MagmaMaterial));
            long removed = w.Terrain.TotalCellsRemoved;
            w.StartStage();
            Assert.AreEqual(8, w.StageNumber);
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
            Assert.IsFalse(w.StageCleared);
            Assert.AreEqual(-40000, w.Rights.FloorCellY);
            Assert.AreEqual(oldPost, w.StagePostId);
            Assert.AreEqual(removed, w.Terrain.TotalCellsRemoved);
            Assert.AreEqual(w.Generator.MagmaMaterial, w.Terrain.GetMaterial(4000, -29960));
            Assert.Zero(w.Magma.ActiveCount);
        }

        private static GameWorld OpenThresholdCave()
        {
            GameWorld w = TestWorlds.New(611);
            w.RestoreStage(7, false, 517, -29972, 0);
            w.StartStage();
            Assert.IsTrue(w.Generator.IsCaveCell(520, -30000));
            DebugWorldTools.Carve(w, 4.7, -299.72, 5.7, -296);
            Assert.IsTrue(w.Generator.CaveAt(w.Generator.CaveRegionX(520), w.Generator.CaveRegionY(-30000), out var cave));
            Assert.IsTrue(w.Terrain.IsCaveOpened(cave.Key));
            return w;
        }

        [Test]
        public void AnOpenCaveNeedsARealCrossingAndNeverPaysForAir()
        {
            var w = OpenThresholdCave();
            int notices = 0;
            w.Toast += (key, _) => { if (key == "toast.stage_clear") ++notices; };
            TestWorlds.PlaceAt(w, w.Player, 5.2, -298.8);
            var cash = w.Wallet.BalanceCents;
            long removed = w.Terrain.TotalCellsRemoved;
            w.Tick(GameBootstrap.SimStep);
            Assert.IsFalse(w.StageCleared);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StageCleared, 3));
            Assert.LessOrEqual(w.Player.Motor.Y, -300);
            Assert.AreEqual(-30000, w.StageDeepCellY);
            Assert.AreEqual(520, w.StageDeepCellX);
            Assert.AreEqual(removed, w.Terrain.TotalCellsRemoved);
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
            Assert.IsTrue(w.Player.Backpack.IsEmpty);
            Assert.AreEqual(MineVerdict.HardBlocked, w.Rights.Check(w.Player.Gate, w.Defs.Materials.IdOf("Stone"), 520, -30001));
            TestWorlds.Run(w, .3f);
            Assert.AreEqual(1, notices);
            w.RequestStageEnd();
            TestWorlds.Run(w, .1f);
            CheckOpenPost(w);
            w.StartStage();
            Assert.AreEqual(8, w.StageNumber);
            Assert.AreEqual(-300, w.StageSalePoint.y, .001);
        }

        [Test]
        public void DiscoveryAndTeleportBelowAnOpenedCaveDoNotClearTheStage()
        {
            var w = OpenThresholdCave();
            TestWorlds.PlaceAt(w, w.Player, 5.2, -300.7);
            TestWorlds.Run(w, .5f);
            Assert.Less(w.Player.Motor.Y, -300);
            Assert.IsFalse(w.StageCleared);
            Assert.AreEqual(-29972, w.StageDeepCellY);
        }

        [Test]
        public void CrossingEmptySpaceUnrelatedToAnOpenedCaveDoesNotAwardDepth()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(7, false, 517, -29972, 0);
            w.StartStage();
            DebugWorldTools.Carve(w, 4.7, -302, 5.7, -296);
            TestWorlds.PlaceAt(w, w.Player, 5.2, -298.8);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.Player.Motor.Y < -300, 3));
            Assert.IsFalse(w.StageCleared);
        }

        private static void Dig(GameWorld w, double x, double depth)
        {
            // What a dig leaves: an open column from the surface down, and the deepest strike noted where it landed.
            // Nobody digs under the stage's floor (its goal depth): a dig asked deeper stops there.
            if (w.Rights.FloorCellY != long.MinValue)
            {
                depth = System.Math.Min(depth, -w.Rights.FloorCellY * 0.01);
            }
            DebugWorldTools.Carve(w, x - 0.4, -depth + 0.1, x + 0.4, 0.0);
            MiningShape shape = MiningShape.Make(MiningShapeType.Blob, 30, 1, DMath.CellOfMeters(x), -(long)System.Math.Round(depth * 100) + 5, 1f, 0f);
            StrikeResult r = w.Mining.Strike(shape, MineGate.Unrestricted, new Backpack(w.Defs.Materials.Count, long.MaxValue / 4), new StrikeResult(w.Defs.Materials.Count));
            w.OnStrikeCompleted(w.Player, shape, r);
            w.Player.Backpack.Clear();
        }

        [Test]
        public void ANewGameIsTheFirstDigAndStaminaNeverComesBack()
        {
            GameWorld w = TestWorlds.New();
            Assert.IsTrue(w.StageRules);
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
            Assert.AreEqual(1, w.StageNumber);
            Assert.AreEqual(3.0, w.StageGoalDepth, 1e-6);
            Assert.AreEqual(2000L * w.Stage.valueDivisor, w.Player.Backpack.CapacityGrams);
            Assert.AreEqual("2" + UiFmt.Nb + "kg", UiFmt.Mass(w.Player.Backpack.CapacityGrams));
            w.Player.Stamina = 10f;
            TestWorlds.Run(w, 5f);
            Assert.AreEqual(10f, w.Player.Stamina, 1e-4, "standing still with an empty backpack costs nothing and gives nothing back");
        }

        private static void CheckOpenPost(GameWorld w)
        {
            var cash = w.Wallet.BalanceCents;
            Assert.IsTrue(w.NextStageUnlocked);
            Assert.Zero(w.StageUnlockCost(w.StageNumber + 1));
            Assert.IsFalse(w.CanUnlockNextStage);
            Assert.IsFalse(w.UnlockNextStage());
            Assert.AreEqual(cash, w.Wallet.BalanceCents);
        }

        [Test]
        public void UnlockingStageTwoLowersTheMiningFloorFromThreeToTenMetres()
        {
            GameWorld w = TestWorlds.New();
            int stone = -1;
            int gravel = -1;
            for (int i = 1; i < w.Defs.Materials.Count; i++)
            {
                MaterialDef d = w.Defs.Materials.Get((byte)i);
                if (d != null && d.Key == "Stone")
                {
                    stone = i;
                }
                if (d != null && d.Key == "Gravel")
                {
                    gravel = i;
                }
            }
            Assert.Greater(stone, 0);
            Assert.Greater(gravel, 0);
            // No strength: above the stage's floor any ground gives, stone too; under it nothing does.
            long floor = w.StageFloorCellY;
            Assert.AreEqual(-300L, floor, "stage 1 goes down to 3 m");
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(w.Player.Gate, (byte)stone, 0, floor));
            Assert.AreEqual(MineVerdict.HardBlocked, w.Rights.Check(w.Player.Gate, (byte)gravel, 0, floor - 1));
            Assert.IsTrue(w.Defs.GetUpgrade("player.power").retired, "the strength is no skill any more");
            Dig(w, 8.0, w.StageGoalDepth + .2);
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            CheckOpenPost(w);
            w.StartStage();
            Assert.AreEqual(2, w.StageNumber);
            Assert.AreEqual(-1000L, w.Rights.FloorCellY);
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(w.Player.Gate, (byte)stone, 0, floor - 1));
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(w.Player.Gate, (byte)stone, 0, -1000));
            Assert.AreEqual(MineVerdict.HardBlocked, w.Rights.Check(w.Player.Gate, (byte)stone, 0, -1001));
            Dig(w, 8.0, 7.0);
            Assert.IsFalse(w.StageCleared);
            Dig(w, 8.0, 10.0);
            Assert.IsTrue(w.StageCleared);
            Assert.Greater(w.StageDepthOf(3), w.StageGoalDepth);
        }

        [Test]
        public void PaidStagesStartAtThePreviousGoalAndOpenTheNextFloor()
        {
            GameWorld w = TestWorlds.New();
            int[] metres = { 0, 3, 10, 25, 50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000 };
            Assert.AreEqual(metres.Length - 1, w.FinalStageNumber);
            for (int n = 1; n < metres.Length; n++)
            {
                Assert.AreEqual(n, w.StageNumber);
                Assert.AreEqual(metres[n], w.StageGoalDepth);
                Assert.AreEqual(-metres[n - 1], w.StageSalePoint.y, 1e-6);
                Assert.AreEqual(-metres[n] * 100L, w.Rights.FloorCellY);
                Assert.IsFalse(w.StageCleared);
                Assert.AreEqual(0f, w.StageProgress);

                // Isolate the last strike at the floor from the time spent digging the shaft.
                long y = w.StageFloorCellY;
                w.Terrain.BeginBatch();
                try { w.Terrain.SetCell(800, y, w.Defs.Materials.IdOf("Stone")); }
                finally { w.Terrain.EndBatch(); }
                MiningShape shape = MiningShape.Make(MiningShapeType.Square, 1, 1, 800, y, 0, -1);
                var hit = w.Mining.Strike(shape, w.Player.Gate, w.Player.Backpack, new StrikeResult(w.Defs.Materials.Count));
                w.OnStrikeCompleted(w.Player, shape, hit);
                Assert.IsTrue(w.StageCleared, "stage " + n);
                Assert.AreEqual(1f, w.StageProgress);
                w.RequestStageEnd();
                Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,30f), "Sell the final cell at post " + n);
                Assert.IsTrue(w.Player.Backpack.IsEmpty);
                if (n == w.FinalStageNumber)
                {
                    Assert.IsTrue(w.CanInstallOilPipe);
                    Assert.IsFalse(w.UnlockNextStage());
                    break;
                }
                CheckOpenPost(w);
                w.StartStage();
            }
            Assert.AreEqual(1000, w.StageGoalDepth);
            Assert.AreEqual(1000, w.StageDepthOf(14));
        }

        [Test]
        public void ShortStageSavesKeepPaidAccessButCannotSkipUndugDepth()
        {
            GameWorld old = TestWorlds.New();
            old.Stage.depths[2] = 19f;
            old.StageNumber = 3;
            old.StageUnlocked = 4;
            old.StageDeepCellX = 800;
            old.StageDeepCellY = -1900;
            old.StageCleared = true;
            old.StagePhase = StagePhase.Hub;
            SaveData paid = SaveSystem.Capture(old, null);
            paid.stageTables = 1;
            GameWorld w = TestWorlds.New();
            SaveSystem.Apply(w, paid);
            Assert.AreEqual(3, w.StageNumber);
            Assert.IsFalse(w.StageCleared);
            Assert.IsTrue(w.NextStageUnlocked);
            w.StartStage();
            Assert.AreEqual(25, w.StageGoalDepth);
            Assert.AreEqual(-2500L, w.Rights.FloorCellY);

            // The same save after moving to the old 19 m post and digging another metre.
            old.StartStage();
            old.StageDeepCellY = -2000;
            SaveData atPost = SaveSystem.Capture(old, null);
            atPost.stageTables = 1;
            SaveSystem.Apply(w, atPost);
            Assert.AreEqual(3, w.StageNumber);
            Assert.AreEqual(20, w.StageDeepMeters);
            Assert.AreEqual(-19, w.StageSalePoint.y, 1e-6);
            Assert.AreEqual(1f / 6f, w.StageProgress, 1e-5f);
            SaveData updated = SaveSystem.Capture(w, null);
            Assert.AreEqual(SaveData.LongStageBands, updated.stageTables);
            GameWorld restored = TestWorlds.New();
            SaveSystem.Apply(restored, updated);
            Assert.AreEqual(4, restored.StageUnlocked);
            Assert.AreEqual(3, restored.StageNumber);
            Assert.IsFalse(restored.StageCleared);
            Assert.AreEqual(-19, restored.StageSalePoint.y, 1e-6);
            restored.StartStage();
            Dig(restored, 10, 25);
            restored.RequestStageEnd();
            TestWorlds.Run(restored, 0.1f);
            Assert.IsTrue(restored.StageCleared);
            Assert.IsFalse(restored.CanUnlockNextStage, "already paid");
            var balance = restored.Wallet.BalanceCents;
            restored.StartStage();
            Assert.AreEqual(4, restored.StageNumber);
            Assert.AreEqual(-25, restored.StageSalePoint.y, 1e-6);
            Assert.AreEqual(balance, restored.Wallet.BalanceCents);
        }

        [Test]
        public void ShorteningGoalsKeepsTheOldFaceAndNeverRequiresDiggingPastTheNewFloor()
        {
            var old = TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(old, 7, -4, 9, 0);
            TestWorlds.PlaceAt(old, old.Player, 8, -4);
            var saved = SaveSystem.Capture(old, null);
            saved.stageDeepX = 800;
            saved.stageDeepY = -400; // Halfway between the new 3m and old 5m objectives.
            saved.stageCleared = false;
            var w = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(w, saved);
            Assert.IsTrue(w.StageCleared);
            Assert.AreEqual(4, w.StageDeepMeters);
            Assert.AreEqual(-4, w.Player.Motor.Y, .1);
            Assert.AreEqual(old.Wallet.BalanceCents, w.Wallet.BalanceCents);
            CheckOpenPost(w);
            w.StartStage();
            Assert.AreEqual(2, w.StageNumber);
            Assert.AreEqual(-3, w.StageSalePoint.y);
            Assert.AreEqual(-3, w.Player.Motor.Y, .1);
            Assert.IsTrue(w.Nav.HasGround(w.Player.Motor.Nx, w.Player.Motor.Ny));
        }

        [Test]
        public void OutOfBandStationIsNotUsedForTheNextDeparture()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var good = w.Facilities.Add(FacilityKind.Outpost, 8, -5, 1, 0, 0);
            var tooDeep = w.Facilities.Add(FacilityKind.Outpost, 8, -12, 1, 0, 0);
            w.RestoreStage(2, false, 800, -1200, tooDeep.id);
            Assert.AreEqual(good.id, w.StagePostId);
            Assert.AreEqual(12, w.StageDeepMeters);
            CheckOpenPost(w);
        }

        [Test]
        public void EveryClearedSaveOpensItsNextPostWithAnEmptyWalletAndNoSecondPayment()
        {
            var w = TestWorlds.New();
            var defaults = new StageDef();
            CollectionAssert.AreEqual(w.Stage.depths, defaults.depths);
            CollectionAssert.AreEqual(w.Stage.unlockCents, defaults.unlockCents);
            Assert.AreEqual(w.Stage.depthStepAfter, defaults.depthStepAfter);
            Assert.AreEqual(w.Stage.unlockGrowthAfter, defaults.unlockGrowthAfter);
            w.Wallet.Set(0, 0, 0);
            for (int n = 1; n < w.FinalStageNumber; n++)
            {
                w.StageUnlocked = n;
                long floor = -(long)System.Math.Round(w.StageDepthOf(n) * WorldConstants.CellsPerMeter);
                w.RestoreStage(n, false, 800, floor + 1, 0);
                Assert.IsFalse(w.NextStageUnlocked);
                w.RestoreStage(n, false, 800, floor, 0);
                Assert.AreEqual(n + 1, w.StageUnlocked);
                CheckOpenPost(w);
                Assert.IsTrue(w.Wallet.BalanceCents.IsZero);
            }
        }

        [Test]
        public void StageThreeEntryLeavesRoomForTheFirstBackpack()
        {
            // Reaching the next post leaves the first equipment budget intact.
            GameWorld w = TestWorlds.New();
            w.StageNumber = w.StageUnlocked = 2;
            w.StageCleared = true;
            w.StagePhase = StagePhase.Hub;
            w.Upgrades.SetLevel("player.range", 2);
            long kit = w.Defs.GetUpgrade("player.range").costs[2] + w.Defs.GetUpgrade("player.backpack").costs[0];
            w.Wallet.Set(kit, 0, 0);
            w.RestoreStage(2, true, 800, w.StageFloorCellY, 0);
            CheckOpenPost(w);
            Assert.IsFalse(w.Upgrades.RequirementMet(w.Defs.GetUpgrade("player.backpack")));
            Assert.IsTrue(w.Upgrades.TryBuy("player.range"), "range 3");
            Assert.IsFalse(w.Upgrades.TryBuy("player.range"), "range 4 waits for backpack 1");
            Assert.IsTrue(w.Upgrades.TryBuy("player.backpack"));
            Assert.AreEqual(7000, w.Upgrades.Value("player.backpack"));
            Assert.IsTrue(w.Upgrades.RequirementMet(w.Defs.GetUpgrade("player.range")));
        }

        [Test]
        public void LegacyCustomPricesStillWorkWhenExplicitlyConfigured()
        {
            GameWorld w = TestWorlds.New();
            Assert.AreEqual(w.Stage.unlockCents[0], w.StageUnlockCost(2), "the table's first price is stage 2's");
            int lastStage = w.FinalStageNumber;
            Assert.AreEqual(w.StageUnlockCost(lastStage), w.StageUnlockCost(lastStage + 1), "the final ore band has a stable price");
            Assert.AreEqual(w.StageUnlockCost(lastStage), w.StageUnlockCost(1000));
            w.Stage.unlockGrowthAfter = 2f;
            w.Stage.unlockCents = new long[] { 46000, 60000 };
            Assert.AreEqual(120000L, w.StageUnlockCost(4), "custom tables can still opt into growth");
            Assert.IsFalse(w.CanUnlockNextStage, "not while digging");
            Dig(w, 8.0, w.StageGoalDepth + .2);
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            Assert.IsTrue(w.StageCleared);
            System.Numerics.BigInteger missing = w.StageUnlockCost(2) - 1 - w.Wallet.BalanceCents;
            if (missing > 0)
            {
                w.Wallet.Earn((long)missing);
            }
            Assert.IsFalse(w.UnlockNextStage(), "one cent short");
            Assert.AreEqual(1, w.StageUnlocked);
            w.StartStage();
            Assert.AreEqual(1, w.StageNumber, "not paid: the next dig is this stage again");
            Assert.AreEqual(w.StageFloorCellY, w.Rights.FloorCellY, "and the floor stays where it was");
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            System.Numerics.BigInteger before = w.Wallet.BalanceCents + 1;
            w.Wallet.Earn(1);
            Assert.IsTrue(w.UnlockNextStage());
            Assert.AreEqual(before - w.StageUnlockCost(2), w.Wallet.BalanceCents, "the price is taken");
            Assert.IsFalse(w.CanUnlockNextStage, "paid once");
            w.StartStage();
            Assert.AreEqual(2, w.StageNumber);
        }

        [Test]
        public void AnOlderSaveKeepsItsStageAndGetsWhatItPaidForTheStrengthBack()
        {
            GameWorld w = TestWorlds.New();
            Dig(w, 8.0, w.StageGoalDepth + .2);
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            SaveData d = SaveSystem.Capture(w, null);
            Assert.AreEqual(2, d.stageUnlocked);
            // A save from before the prices: no stageUnlocked, two levels of the old strength skill bought.
            string old = UnityEngine.JsonUtility.ToJson(d).Replace("\"stageUnlocked\":2,", "");
            Assert.IsFalse(old.Contains("stageUnlocked"), "setup: the field is gone");
            SaveData od = UnityEngine.JsonUtility.FromJson<SaveData>(old);
            GameWorld o = TestWorlds.New();
            SaveSystem.Apply(o, od);
            Assert.AreEqual(2, o.StageUnlocked, "a cleared stage's next one opened free then, and stays open");
            GameWorld r = TestWorlds.New();
            r.Upgrades.SetLevel("player.power", 2);
            SaveData rd = SaveSystem.Capture(r, null);
            GameWorld q = TestWorlds.New();
            SaveSystem.Apply(q, rd);
            long[] costs = q.Defs.GetUpgrade("player.power").costs;
            Assert.AreEqual(0, q.Upgrades.Level("player.power"), "the retired skill is gone");
            Assert.AreEqual(r.Wallet.BalanceCents + costs[0] + costs[1], q.Wallet.BalanceCents, "what it cost comes back");
            Assert.AreEqual(GameWorld.StagePickaxePower, q.Player.Power, "no strength to buy or to grow any more");
        }

        // These scenarios set up several prerequisite ranks in one operation.
        // Use the same unrestricted office as an established campaign.
        private static GameWorld EstablishedShift()
        {
            var w=TestWorlds.New();
            w.RestoreStage(1,false,540,0,0);
            w.StartStage();
            return w;
        }

        [Test]
        public void AutomaticMiningStartsAtThePlayerAfterOneFullInterval()
        {
            GameWorld w = EstablishedShift();
            w.Wallet.Earn(100000000000L);
            TestWorlds.Run(w, w.DynamiteIntervalSeconds + 1f);
            Assert.AreEqual(0, w.Player.Throws, "locked");
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.dynamite"));
            Assert.IsFalse(w.Upgrades.TryBuy("player.dynamite"), "the skill has one unlock");
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            w.StartStage();
            w.Player.Motor.Facing = 1;
            TestWorlds.Run(w, w.DynamiteIntervalSeconds - .25f);
            Assert.AreEqual(0, w.Player.Throws);
            Assert.AreEqual(.25f, w.DynamiteRemainingSeconds, .02f);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.Dynamites.Count == 1, .3f));
            Assert.AreEqual(1, w.Player.Throws);
            Assert.AreSame(w.Player, w.Dynamites[0].Thrower);
            WorldPoint hand = w.Player.ReachOrigin(w);
            Assert.AreEqual(hand.x, w.Dynamites[0].X, 1e-6);
            Assert.AreEqual(hand.y, w.Dynamites[0].Y, 1e-6);
            TestWorlds.Run(w, GameWorld.ThrowHoldSeconds * 0.5f);
            Assert.AreEqual(1, w.Dynamites.Count);
            Assert.AreEqual(hand.x, w.Dynamites[0].X, 1e-6, "still held");
            TestWorlds.Run(w, GameWorld.ThrowHoldSeconds);
            Assert.Greater(w.Dynamites.Count > 0 ? w.Dynamites[0].X : hand.x + 1.0, hand.x + 0.05, "let go");
        }

        [Test]
        public void AStickInTheAirDoesNotWaitForTheNextDig()
        {
            GameWorld w = TestWorlds.New();
            w.Upgrades.SetLevel("player.dynamite", 1);
            TestWorlds.Run(w, w.DynamiteIntervalSeconds + .3f);
            Assert.AreEqual(1, w.Dynamites.Count);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,4f));
            Assert.AreEqual(1,w.DynamiteBlasts, "Existing throw settles on this dig");
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.AreEqual(0, w.Dynamites.Count);
            TestWorlds.Run(w, w.DynamiteIntervalSeconds + 1f);
            Assert.AreEqual(w.DynamiteIntervalSeconds, w.DynamiteRemainingSeconds);
            w.StartStage();
            TestWorlds.Run(w, w.DynamiteIntervalSeconds - .1f);
            Assert.AreEqual(1, w.Player.Throws);
            Assert.AreEqual(1, w.DynamiteBlasts, "No second payout on the next departure");
        }

        [Test]
        public void BlockedFloorRejectsTheImpactWithoutSpendingStamina()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            long floor = w.StageFloorCellY;
            // A shaft down to the stage's floor, away from the camp (whose ground is kept as it is).
            DebugWorldTools.Carve(w, 39.6, floor * 0.01, 40.4, 0.5);
            int nx;
            int ny;
            w.Nav.NodeOfFoot(40.0, floor * 0.01, out nx, out ny);
            p.Motor.Teleport(w.Nav, nx, ny);
            long fx = DMath.CellOfMeters(p.Motor.X);
            long fy = DMath.CellOfMeters(p.Motor.Y);
            byte under = w.Terrain.GetMaterial(fx, fy - 1);
            Assert.AreNotEqual(WorldConstants.Air, under, "the boots stand on the next stage's ground");
            Assert.Less(fy - 1, floor);
            Assert.AreEqual(MineVerdict.HardBlocked, w.Rights.Check(p.Gate, under, fx, fy - 1));
            float before = p.Stamina;
            Assert.IsTrue(p.StrikeToward(w, p.Motor.X, p.Motor.Y - 0.1), "the swing starts all the same");
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(before,p.Stamina,1e-3f, "An invalid target is rejected before spending stamina");
            Assert.AreEqual(0,p.LifetimeStrikes);
            Assert.AreEqual(under, w.Terrain.GetMaterial(fx, fy - 1), "and the ground is still there");
            Assert.IsTrue(p.Backpack.IsEmpty);
            BlockMessage m = BlockMessageLogic.Select(w, true, 1, 0, fx, fy - 1);
            Assert.AreEqual(BlockMessageKind.NeedStage, m.Kind);
            Assert.AreEqual(2, m.Need, "the word names stage 2's unlock");
        }

        [Test]
        public void ASavedMineOpensBetweenDigsOnItsStage()
        {
            GameWorld w = TestWorlds.New();
            Dig(w, 8.0, w.StageGoalDepth + .2);
            w.Player.Stamina = 0f;
            TestWorlds.Run(w, 3f);
            CheckOpenPost(w);
            w.StartStage();
            Assert.AreEqual(2, w.StageNumber);
            SaveData d = SaveSystem.Capture(w, null);
            GameWorld v = TestWorlds.New();
            SaveSystem.Apply(v, d);
            Assert.AreEqual(2, v.StageNumber);
            Assert.AreEqual(StagePhase.Hub, v.StagePhase, "a loaded mine opens on the screen between digs");
            Assert.IsNotNull(v.StageSalePoint);
            // The next sale point stands at the first stage's floor.
            Assert.AreEqual(FacilityKind.Outpost, v.StageSalePoint.kind, "with the sale point the stage came with");
            Assert.AreEqual(w.StageSalePoint.y, v.StageSalePoint.y, 1e-6);
            Assert.AreEqual(-w.StageDepthOf(1), v.StageSalePoint.y, 1e-6);
            v.StartStage();
            Assert.AreEqual(2, v.StageNumber, "the stage is not skipped by loading");
            Assert.AreEqual(StagePhase.Running, v.StagePhase);
        }

        [Test]
        public void TheRoundsHiresAreKeptBySavingAndAnOlderSaveHasThemAll()
        {
            GameWorld w = EstablishedShift();
            w.Wallet.Earn(100000000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.recruit"));
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            Assert.IsNotNull(w.Hire(w.Recruitment.Pending[0]));
            SaveData d = SaveSystem.Capture(w, null);
            Assert.AreEqual(1, d.stageHires);
            GameWorld v = TestWorlds.New();
            SaveSystem.Apply(v, d);
            Assert.AreEqual(1, v.HiresThisRound);
            Assert.AreEqual(0, v.WorkerRoom(null), "reloading does not give the round's hire again");
            // A save from before the field: JsonUtility leaves it 0, the round's hires are all left.
            string old = UnityEngine.JsonUtility.ToJson(d).Replace("\"stageHires\":1,", "");
            Assert.IsFalse(old.Contains("stageHires"), "setup: the field is gone");
            GameWorld o = TestWorlds.New();
            SaveSystem.Apply(o, UnityEngine.JsonUtility.FromJson<SaveData>(old));
            Assert.AreEqual(0, o.HiresThisRound);
            Assert.AreEqual(1, o.WorkerRoom(null));
        }

        [Test]
        public void AStrikeIsARaggedCircle()
        {
            MiningShape a = MiningShape.Make(MiningShapeType.Blob, 30, 3, 0, 0, 1f, 0f);
            int inside = 0;
            int corners = 0;
            for (int y = -20; y <= 20; y++)
            {
                for (int x = -20; x <= 20; x++)
                {
                    if (a.Contains(x, y))
                    {
                        inside++;
                        corners += (x * x + y * y > 18 * 18) ? 1 : 0;
                    }
                }
            }
            Assert.AreEqual(0, corners, "nothing beyond 1.16 radii");
            Assert.Greater(inside, 380, "about a circle of 30 across (707 cells), never less than its 70 % core");
            Assert.Less(inside, 950);
            MiningShape b = MiningShape.Make(MiningShapeType.Blob, 30, 9, 0, 0, 1f, 0f);
            int differ = 0;
            for (int y = -20; y <= 20; y++)
            {
                for (int x = -20; x <= 20; x++)
                {
                    differ += a.Contains(x, y) != b.Contains(x, y) ? 1 : 0;
                }
            }
            Assert.Greater(differ, 10, "another outline number, another rim");
        }

        [Test]
        public void TheDigEndsWhenNobodyHasStaminaOrALoadAndTheNextStageStartsDeeper()
        {
            GameWorld w = TestWorlds.New();
            Dig(w, 8.0, w.StageGoalDepth + .2);
            Assert.IsTrue(w.StageCleared, "3 m dug: the first stage's goal");
            StageEnd seen = StageEnd.None;
            w.StageEnded += why => seen = why;
            w.Player.Stamina = 0f;
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(StagePhase.Hub, w.StagePhase, "stamina " + w.Player.Stamina + " load " + w.Player.Backpack.MassGrams + " t " + w.Clock.SimTime);
            Assert.AreEqual(StageEnd.Exhausted, seen);
            double t = w.Clock.SimTime;
            TestWorlds.Run(w, 1f);
            Assert.AreEqual(t, w.Clock.SimTime, 1e-9, "between digs the world stands still");
            CheckOpenPost(w);
            w.StartStage();
            Assert.AreEqual(2, w.StageNumber);
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
            Assert.AreEqual(10.0, w.StageGoalDepth, 1e-6);
            Facility post = w.StageSalePoint;
            Assert.AreEqual(FacilityKind.Outpost, post.kind);
            Assert.AreEqual(-3.0, post.y, 1e-6, "the sale point stands at the depth that was reached");
            Assert.AreEqual(w.Player.MaxStamina, w.Player.Stamina, 1e-4);
            Assert.AreEqual(-3.0, w.Player.Motor.Y, 0.35, "the player starts beside it");
            Assert.IsTrue(w.Nav.HasGround(w.Player.Motor.Nx, w.Player.Motor.Ny), "on the floor laid across the pit");
        }

        [Test]
        public void ADigThatMissedTheGoalStartsAgainFromTheSameSalePoint()
        {
            GameWorld w = TestWorlds.New();
            double shallow = w.StageGoalDepth * 0.6;
            Dig(w, 8.0, shallow);
            Assert.IsFalse(w.StageCleared);
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            Assert.AreEqual(StageEnd.Returned, w.LastStageEnd);
            w.StartStage();
            Assert.AreEqual(1, w.StageNumber);
            Assert.AreEqual(FacilityKind.HQ, w.StageSalePoint.kind);
            Assert.IsFalse(w.Terrain.IsSolid(DMath.CellOfMeters(8.0), -(long)System.Math.Round(shallow * 100) + 20), "what was dug stays dug");
        }

        [Test]
        public void ALoadedBackpackCostsStaminaOnlyOnTheMove()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            p.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 10, 150);
            float before = p.Stamina;
            TestWorlds.Run(w, 2f);
            Assert.AreEqual(before, p.Stamina, 1e-4, "standing still");
            p.SetMoveInput(1, 0);
            TestWorlds.Run(w, 2f);
            p.SetMoveInput(0, 0);
            Assert.AreEqual(before - 2f, p.Stamina, 0.25f, "1 per second while walking with a load");
        }

        [Test]
        public void EachRoundHiresAsManyAsTheSkillAllowsFromAFreshPileOfTen()
        {
            GameWorld w = EstablishedShift();
            w.Wallet.Earn(100000000000L);
            Assert.AreEqual(0, w.HiresPerRound);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.recruit"));
            Assert.AreEqual(1, w.HiresPerRound);
            Assert.AreEqual(1, w.Crew.Count, "the skill brings its first worker at once, free");
            Assert.AreEqual(0, w.HiresThisRound, "the free worker is not one of the round's hires");
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            Assert.AreEqual(10, w.Recruitment.Pending.Count);
            int firstSerial = w.Recruitment.Pending[0].serial;
            Assert.IsNotNull(w.Hire(w.Recruitment.Pending[0]), "one hire this round");
            Assert.IsNull(w.Hire(w.Recruitment.Pending[0]), "a second one waits for the next round");
            Assert.AreEqual(HireRefusal.NoRoom, w.LastHireRefusal);
            Assert.AreEqual(2, w.Crew.Count);
            w.StartStage();
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            Assert.AreEqual(0, w.HiresThisRound, "a new round");
            Assert.AreEqual(10, w.Recruitment.Pending.Count);
            Assert.AreNotEqual(firstSerial, w.Recruitment.Pending[0].serial, "a new pile of resumes");
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.slots"));
            Assert.AreEqual(2, w.HiresPerRound);
            Assert.IsNotNull(w.Hire(w.Recruitment.Pending[0]));
            Assert.IsNotNull(w.Hire(w.Recruitment.Pending[0]), "the skill's second hire in the same round");
            Assert.IsNull(w.Hire(w.Recruitment.Pending[0]));
            Assert.AreEqual(4, w.Crew.Count, "no cap on the crew itself");
            w.StartStage();
            WorkerAgent a = w.Crew.Workers[0];
            Assert.AreEqual(w.Player.Motor.Nx, a.Motor.Nx, "a hired worker starts where the player starts");
            Assert.AreEqual(w.Player.Motor.Ny, a.Motor.Ny);
        }

        [Test]
        public void DynamiteCostsNoStaminaAndBreaksGround()
        {
            GameWorld w = TestWorlds.New();
            w.Upgrades.SetLevel("player.dynamite", 1);
            w.Player.Motor.Facing = 1;
            float stamina = w.Player.Stamina;
            long solid = TestWorlds.SolidCount(w, DMath.CellOfMeters(w.Player.Motor.X) - 100, -100, DMath.CellOfMeters(w.Player.Motor.X) + 300, -1);
            TestWorlds.Run(w, w.DynamiteIntervalSeconds + 2f);
            Assert.AreEqual(1, w.DynamiteBlasts);
            Assert.Greater(w.Player.LifetimeCellsMined, 1000);
            Assert.IsTrue(w.Player.Backpack.IsEmpty);
            Assert.Greater((long)w.StageEarnedCents, 0);
            Assert.AreEqual(stamina, w.Player.Stamina, 1e-4);
            Assert.Less(TestWorlds.SolidCount(w, DMath.CellOfMeters(w.Player.Motor.X) - 100, -100, DMath.CellOfMeters(w.Player.Motor.X) + 300, -1), solid - 1000);
        }

        [Test]
        public void TheMeltDropsACharacterWhereItStandsAndNobodyIsLost()
        {
            GameWorld w = EstablishedShift();
            w.Wallet.Earn(100000000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "crew.recruit"));
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            w.StartStage();
            WorkerAgent a = w.Crew.Workers[0];
            a.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 10, 150);
            w.CollapseInStage(a);
            Assert.IsTrue(a.StageOut);
            Assert.IsTrue(a.Backpack.IsEmpty, "nothing is settled");
            Assert.AreEqual(1, w.Crew.Workers.Count, "the worker is still on the crew");
            w.Player.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 10, 150);
            w.CollapseInStage(w.Player);
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.AreEqual(StageEnd.Collapsed, w.LastStageEnd);
            Assert.IsTrue(w.Player.Backpack.IsEmpty);
            w.StartStage();
            Assert.IsFalse(a.StageOut, "everyone is up again for the next dig");
        }

        [TestCase(1f / 60f)]
        [TestCase(1f / 30f)]
        public void AutomaticMiningRepeatsOnSimulationTimeWithoutReloads(float step)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("player.dynamite", 1);
            float original = w.DynamiteIntervalSeconds;
            w.Upgrades.SetLevel("player.dynamiteInterval", int.MaxValue);
            float period = w.DynamiteIntervalSeconds;
            Assert.Less(period, original);
            w.Player.Backpack.CapacityGrams = 1_000_000_000;
            for (int i = 1; i <= 3; ++i)
            {
                Assert.IsTrue(TestWorlds.RunUntil(w, () => w.Player.Throws == i, period + .1f, step));
                Assert.AreEqual(period * i, w.Clock.SimTime, step + .001);
                Assert.AreEqual(i - 1, w.DynamiteBlasts);
                Assert.AreEqual(1, w.Dynamites.Count);
            }
        }

        [Test]
        public void UpgradingRadiusChangesTheRealMiningFootprintAndVisualTogether()
        {
            GameWorld small = TestWorlds.NewWithoutCaves(611);
            GameWorld large = TestWorlds.NewWithoutCaves(611);
            large.Upgrades.SetLevel("player.dynamiteRadius", int.MaxValue);
            Assert.Greater(large.DynamiteRadiusMeters, small.DynamiteRadiusMeters);
            foreach (GameWorld w in new[] { small, large })
            {
                w.Upgrades.SetLevel("player.dynamite", 1);
                float shown = 0f;
                w.DynamiteBlast += (x, y, radius) => shown = radius;
                TestWorlds.Run(w, w.DynamiteIntervalSeconds + 2f);
                Assert.AreEqual(w.DynamiteRadiusMeters, shown, .005f);
                Assert.IsTrue(w.Player.Backpack.IsEmpty);
                Assert.Greater((long)w.StageEarnedCents, 0);
                Assert.Greater(w.StageDeepMeters, 0f);
            }
            Assert.Greater(large.Player.LifetimeCellsMined, small.Player.LifetimeCellsMined);
            Assert.Greater(large.StageDeepMeters, small.StageDeepMeters);
        }

        [Test]
        public void AutomaticSaleAllowsScheduledThrowsWithoutBuildingUpABurst()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("player.dynamite", 1);
            w.Upgrades.SetLevel("player.dynamiteInterval", int.MaxValue);
            Backpack pack = w.Player.Backpack;
            pack.Add(w.Defs.Materials.IdOf("Soil"), pack.CapacityGrams, 1);
            TestWorlds.Run(w, w.DynamiteIntervalSeconds * 3f);
            Assert.IsTrue(pack.IsEmpty);
            Assert.AreEqual(3, w.Player.Throws);
            TestWorlds.Run(w,w.DynamiteIntervalSeconds - .1f);
            Assert.AreEqual(3,w.Player.Throws);
            Assert.AreEqual(3,w.DynamiteBlasts);
            TestWorlds.Run(w,.2f);
            Assert.AreEqual(4,w.Player.Throws);
        }

        [Test]
        public void AutomaticMiningLeavesTheActiveSwingAndFacingIntact()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("player.dynamite", 1);
            TestWorlds.Run(w, w.DynamiteIntervalSeconds - .1f);
            PlayerAgent p = w.Player;
            long target = DMath.CellOfMeters(p.Motor.X - .25);
            p.BeginSwing(w, target, -1);
            int facing = p.Motor.Facing;
            TestWorlds.Run(w, .2f);
            Assert.AreEqual(1, p.Throws);
            Assert.IsTrue(p.IsSwinging);
            Assert.AreEqual(facing, p.Motor.Facing);
            Assert.AreEqual(target, p.SwingTargetX);
            Assert.Less(p.ThrowDirX, 0);
            Assert.Less(p.ThrowDirY, 0);
        }
    }
}
