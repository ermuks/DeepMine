using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>The stage rules on the shipped tables: one dig per stamina bar, a sale point per stage.</summary>
    [StageRules]
    public class StageRulesTests
    {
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
            Assert.AreEqual(5.0, w.StageGoalDepth, 1e-6);
            Assert.AreEqual(2000L * w.Stage.valueDivisor, w.Player.Backpack.CapacityGrams);
            Assert.AreEqual("2" + UiFmt.Nb + "kg", UiFmt.Mass(w.Player.Backpack.CapacityGrams));
            w.Player.Stamina = 10f;
            TestWorlds.Run(w, 5f);
            Assert.AreEqual(10f, w.Player.Stamina, 1e-4, "standing still with an empty backpack costs nothing and gives nothing back");
        }

        private static void PayForTheNextStage(GameWorld w)
        {
            w.Wallet.Earn(w.StageUnlockCost(w.StageNumber + 1));
            Assert.IsTrue(w.UnlockNextStage());
        }

        [Test]
        public void UnlockingStageTwoLowersTheMiningFloorFromFiveToSixteenMetres()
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
            Assert.AreEqual(-500L, floor, "stage 1 goes down to 5 m");
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(w.Player.Gate, (byte)stone, 0, floor));
            Assert.AreEqual(MineVerdict.HardBlocked, w.Rights.Check(w.Player.Gate, (byte)gravel, 0, floor - 1));
            Assert.IsTrue(w.Defs.GetUpgrade("player.power").retired, "the strength is no skill any more");
            Dig(w, 8.0, 5.2);
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            Assert.IsTrue(w.CanUnlockNextStage);
            PayForTheNextStage(w);
            w.StartStage();
            Assert.AreEqual(2, w.StageNumber);
            Assert.AreEqual(-1600L, w.Rights.FloorCellY);
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(w.Player.Gate, (byte)stone, 0, floor - 1));
            Assert.AreEqual(MineVerdict.Allowed, w.Rights.Check(w.Player.Gate, (byte)stone, 0, -1600));
            Assert.AreEqual(MineVerdict.HardBlocked, w.Rights.Check(w.Player.Gate, (byte)stone, 0, -1601));
            Dig(w, 8.0, 7.0);
            Assert.IsFalse(w.StageCleared);
            Dig(w, 8.0, 16.0);
            Assert.IsTrue(w.StageCleared);
            Assert.Greater(w.StageDepthOf(3), w.StageGoalDepth);
        }

        [Test]
        public void PaidStagesStartAtThePreviousGoalAndOpenTheNextFloor()
        {
            GameWorld w = TestWorlds.New();
            int[] metres = { 0, 5, 16, 40, 80, 150, 240, 320, 400, 500, 600, 700, 800 };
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
                TestWorlds.Run(w, 0.1f);
                PayForTheNextStage(w);
                w.StartStage();
            }
            Assert.AreEqual(900, w.StageGoalDepth);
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
            Assert.AreEqual(40, w.StageGoalDepth);
            Assert.AreEqual(-4000L, w.Rights.FloorCellY);

            // The same save after moving to the old 19 m post and digging another metre.
            old.StartStage();
            old.StageDeepCellY = -2000;
            SaveData atPost = SaveSystem.Capture(old, null);
            atPost.stageTables = 1;
            SaveSystem.Apply(w, atPost);
            Assert.AreEqual(3, w.StageNumber);
            Assert.AreEqual(20, w.StageDeepMeters);
            Assert.AreEqual(-19, w.StageSalePoint.y, 1e-6);
            Assert.AreEqual(1f / 21f, w.StageProgress, 1e-5f);
            SaveData updated = SaveSystem.Capture(w, null);
            Assert.AreEqual(SaveData.LongStageBands, updated.stageTables);
            GameWorld restored = TestWorlds.New();
            SaveSystem.Apply(restored, updated);
            Assert.AreEqual(4, restored.StageUnlocked);
            Assert.AreEqual(3, restored.StageNumber);
            Assert.IsFalse(restored.StageCleared);
            Assert.AreEqual(-19, restored.StageSalePoint.y, 1e-6);
            restored.StartStage();
            Dig(restored, 10, 40);
            restored.RequestStageEnd();
            TestWorlds.Run(restored, 0.1f);
            Assert.IsTrue(restored.StageCleared);
            Assert.IsFalse(restored.CanUnlockNextStage, "already paid");
            var balance = restored.Wallet.BalanceCents;
            restored.StartStage();
            Assert.AreEqual(4, restored.StageNumber);
            Assert.AreEqual(-40, restored.StageSalePoint.y, 1e-6);
            Assert.AreEqual(balance, restored.Wallet.BalanceCents);
        }

        [Test]
        public void EachStageChargesTheConfiguredProgressionPriceExactlyOnce()
        {
            long[] dollars = {
                150, 800, 12_000, 150_000, 1_500_000,
                35_000_000, 450_000_000, 1_000_000_000, 1_400_000_000, 1_600_000_000,
                1_800_000_000, 1_900_000_000, 2_000_000_000, 2_100_000_000, 2_200_000_000,
                2_250_000_000, 2_300_000_000, 2_350_000_000, 2_400_000_000, 2_450_000_000,
                2_500_000_000
            };
            GameWorld w = TestWorlds.New();
            var defaults = new StageDef();
            CollectionAssert.AreEqual(w.Stage.depths, defaults.depths);
            CollectionAssert.AreEqual(w.Stage.unlockCents, defaults.unlockCents);
            Assert.AreEqual(w.Stage.depthStepAfter, defaults.depthStepAfter);
            Assert.AreEqual(w.Stage.unlockGrowthAfter, defaults.unlockGrowthAfter);
            w.StagePhase = StagePhase.Hub;
            w.StageCleared = true;
            Assert.AreEqual(dollars.Length, w.Stage.unlockCents.Length);
            for (int i = 0; i < dollars.Length; i++)
            {
                int stage = i + 2;
                w.StageNumber = stage - 1;
                long cents = dollars[i] * 100L;
                Assert.AreEqual(cents, w.StageUnlockCost(stage), "price of stage " + stage);
                w.Wallet.Set(cents - 1, 0, 0);
                Assert.IsFalse(w.UnlockNextStage(), "one cent short for stage " + stage);
                w.Wallet.Earn(1);
                Assert.IsTrue(w.UnlockNextStage(), "pay for stage " + stage);
                Assert.AreEqual(stage, w.StageUnlocked);
                Assert.IsTrue(w.Wallet.BalanceCents.IsZero, "charge for stage " + stage);
                w.Wallet.Earn(cents);
                Assert.IsFalse(w.UnlockNextStage(), "already unlocked stage " + stage);
                Assert.IsTrue(w.Wallet.BalanceCents == cents);
            }
        }

        [Test]
        public void StageThreeEntryLeavesRoomForTheFirstBackpack()
        {
            // Round the low end of the measured 5–16 m solo receipts down to $2,300.
            // The player arrives with range 2 and buys access before upgrading equipment.
            GameWorld w = TestWorlds.New();
            w.StageNumber = w.StageUnlocked = 2;
            w.StageCleared = true;
            w.StagePhase = StagePhase.Hub;
            w.Upgrades.SetLevel("player.range", 2);
            w.Wallet.Set(230_000L, 0, 0);
            Assert.IsTrue(w.UnlockNextStage());
            for (int level = 3; level <= 5; level++)
                Assert.IsTrue(w.Upgrades.TryBuy("player.range"), "range " + level);
            Assert.IsTrue(w.Upgrades.TryBuy("player.backpack"));
            Assert.AreEqual(7000, w.Upgrades.Value("player.backpack"));
        }

        [Test]
        public void TheNextStageOpensOnlyForItsPriceAndUntilThenTheDigStaysOnThisStage()
        {
            GameWorld w = TestWorlds.New();
            Assert.AreEqual(w.Stage.unlockCents[0], w.StageUnlockCost(2), "the table's first price is stage 2's");
            Assert.AreEqual(w.StageUnlockCost(22), w.StageUnlockCost(23), "the final ore band has a stable price");
            Assert.AreEqual(w.StageUnlockCost(22), w.StageUnlockCost(1000));
            w.Stage.unlockGrowthAfter = 2f;
            Assert.AreEqual(w.StageUnlockCost(22) * 2, w.StageUnlockCost(23), "custom tables can still opt into growth");
            w.Stage.unlockGrowthAfter = 1f;
            long last = 0;
            for (int n = 2; n < 40; n++)
            {
                Assert.GreaterOrEqual(w.StageUnlockCost(n), last, "stage " + n + " costs no less than the one before");
                last = w.StageUnlockCost(n);
            }
            Assert.IsFalse(w.CanUnlockNextStage, "not while digging");
            Dig(w, 8.0, 5.2);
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
            Dig(w, 8.0, 5.2);
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            SaveData d = SaveSystem.Capture(w, null);
            Assert.AreEqual(1, d.stageUnlocked);
            // A save from before the prices: no stageUnlocked, two levels of the old strength skill bought.
            string old = UnityEngine.JsonUtility.ToJson(d).Replace("\"stageUnlocked\":1,", "");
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

        [Test]
        public void AStickStaysInTheHandThroughTheWindUp()
        {
            GameWorld w = TestWorlds.New();
            w.Wallet.Earn(100000000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.dynamite"));
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            w.StartStage();
            int thrown = w.Player.Throws;
            Assert.IsTrue(w.ThrowPlayerDynamite(w.Player.Motor.X + 2.0, w.Player.Motor.Y + 1.0));
            Assert.AreEqual(thrown + 1, w.Player.Throws);
            Assert.Greater(w.Player.ThrowDirX, 0f);
            WorldPoint hand = w.Player.ReachOrigin(w);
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
            w.Wallet.Earn(100000000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.dynamite"));
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            w.StartStage();
            Assert.IsTrue(w.ThrowPlayerDynamite(w.Player.Motor.X + 2.0, w.Player.Motor.Y + 1.0));
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.AreEqual(0, w.Dynamites.Count);
        }

        [Test]
        public void GroundUnderTheStagesFloorStaysButTheSwingIsPaidFor()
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
            Assert.LessOrEqual(p.Stamina, before - p.StaminaPerStrike + 1e-3f, "the swing cost its stamina");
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
            Dig(w, 8.0, 5.2);
            w.Player.Stamina = 0f;
            TestWorlds.Run(w, 3f);
            PayForTheNextStage(w);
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
            GameWorld w = TestWorlds.New();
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
            Dig(w, 8.0, 5.2);
            Assert.IsTrue(w.StageCleared, "5 m dug: the first stage's goal");
            StageEnd seen = StageEnd.None;
            w.StageEnded += why => seen = why;
            w.Player.Stamina = 0f;
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(StagePhase.Hub, w.StagePhase, "stamina " + w.Player.Stamina + " load " + w.Player.Backpack.MassGrams + " t " + w.Clock.SimTime);
            Assert.AreEqual(StageEnd.Exhausted, seen);
            double t = w.Clock.SimTime;
            TestWorlds.Run(w, 1f);
            Assert.AreEqual(t, w.Clock.SimTime, 1e-9, "between digs the world stands still");
            PayForTheNextStage(w);
            w.StartStage();
            Assert.AreEqual(2, w.StageNumber);
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
            Assert.AreEqual(16.0, w.StageGoalDepth, 1e-6);
            Facility post = w.StageSalePoint;
            Assert.AreEqual(FacilityKind.Outpost, post.kind);
            Assert.AreEqual(-5.0, post.y, 1e-6, "the sale point stands at the depth that was reached");
            Assert.AreEqual(w.Player.MaxStamina, w.Player.Stamina, 1e-4);
            Assert.AreEqual(-5.0, w.Player.Motor.Y, 0.35, "the player starts beside it");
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
            GameWorld w = TestWorlds.New();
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
            w.Wallet.Earn(100000000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.dynamite"));
            w.RequestStageEnd();
            TestWorlds.Run(w, 0.1f);
            w.StartStage();
            Assert.AreEqual(1, w.PlayerDynamite);
            float stamina = w.Player.Stamina;
            long solid = TestWorlds.SolidCount(w, DMath.CellOfMeters(w.Player.Motor.X) - 100, -100, DMath.CellOfMeters(w.Player.Motor.X) + 300, -1);
            Assert.IsTrue(w.ThrowPlayerDynamite(w.Player.Motor.X + 1.0, w.Player.Motor.Y - 1.0));
            Assert.IsFalse(w.ThrowPlayerDynamite(w.Player.Motor.X + 1.0, w.Player.Motor.Y - 1.0), "that was the only one");
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(1, w.DynamiteBlasts);
            Assert.AreEqual(stamina, w.Player.Stamina, 1e-4);
            Assert.Less(TestWorlds.SolidCount(w, DMath.CellOfMeters(w.Player.Motor.X) - 100, -100, DMath.CellOfMeters(w.Player.Motor.X) + 300, -1), solid - 1000);
        }

        [Test]
        public void TheMeltDropsACharacterWhereItStandsAndNobodyIsLost()
        {
            GameWorld w = TestWorlds.New();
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

        /// <summary>
        /// The drawn flight is where the stick goes, and it goes through the pointer: for points in throwing reach both
        /// pass within 0.1 m of it; a point too far gets the farthest arc toward it, which comes down short, where drawn.
        /// </summary>
        [Test]
        public void TheStickFliesThroughThePointerAlongItsDrawnFlight()
        {
            double[] aims = { 3.0, 1.0, 5.0, -0.5, 2.0, 1.5, -4.0, 0.5, 0.3, 2.0, 1.5, -0.4, 6.5, 0.5 };
            double[] xs = new double[40];
            double[] ys = new double[40];
            for (int k = 0; k < aims.Length; k += 2)
            {
                GameWorld w = TestWorlds.New();
                w.Wallet.Earn(100000000000L);
                Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.dynamite"));
                w.RequestStageEnd();
                TestWorlds.Run(w, 0.1f);
                w.StartStage();
                DebugWorldTools.Carve(w, 10.0, -16.0, 24.0, -9.0);
                TestWorlds.PlaceAt(w, w.Player, 17.0, -16.0);
                WorldPoint hand = w.Player.ReachOrigin(w);
                double ax = hand.x + aims[k];
                double ay = hand.y + aims[k + 1];
                bool far = k == aims.Length - 2;
                int n = w.PredictPlayerThrow(ax, ay, xs, ys);
                Assert.Greater(n, 2);
                double drawn = double.MaxValue;
                for (int i = 1; i < n; i++)
                {
                    drawn = System.Math.Min(drawn, SegmentDistance(ax, ay, xs[i - 1], ys[i - 1], xs[i], ys[i]));
                }
                Assert.IsTrue(w.ThrowPlayerDynamite(ax, ay));
                Dynamite d = w.Dynamites[0];
                double flown = double.MaxValue;
                double lastX = d.X;
                double lastY = d.Y;
                for (int i = 0; i < 300 && w.Dynamites.Count > 0; i++)
                {
                    double fx = d.X;
                    double fy = d.Y;
                    bool flying = d.Held <= 0f;
                    w.Tick(1f / 60f);
                    if (flying && !d.Resting && w.Dynamites.Count > 0)
                    {
                        flown = System.Math.Min(flown, SegmentDistance(ax, ay, fx, fy, d.X, d.Y));
                    }
                    if (w.Dynamites.Count > 0)
                    {
                        lastX = d.X;
                        lastY = d.Y;
                    }
                }
                string at = "aim " + aims[k] + ", " + aims[k + 1];
                double endGap = System.Math.Sqrt((lastX - xs[n - 1]) * (lastX - xs[n - 1]) + (lastY - ys[n - 1]) * (lastY - ys[n - 1]));
                Assert.Less(endGap, 0.1, at + ": the stick ends where its drawn flight ends");
                if (far)
                {
                    Assert.Greater(drawn, 1.0, at + ": out of throwing reach, it comes down short");
                    Assert.Less(xs[n - 1], ax, at);
                }
                else
                {
                    Assert.Less(drawn, 0.1, at + ": the drawn flight goes through the pointer");
                    Assert.Less(flown, 0.1, at + ": so does the stick");
                }
            }
        }

        private static double SegmentDistance(double px, double py, double x0, double y0, double x1, double y1)
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            double l2 = dx * dx + dy * dy;
            double t = l2 < 1e-12 ? 0.0 : System.Math.Max(0.0, System.Math.Min(1.0, ((px - x0) * dx + (py - y0) * dy) / l2));
            double ex = x0 + dx * t - px;
            double ey = y0 + dy * t - py;
            return System.Math.Sqrt(ex * ex + ey * ey);
        }
    }
}
