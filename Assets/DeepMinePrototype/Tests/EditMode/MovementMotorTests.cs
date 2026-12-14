using System;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// My miner under A/D and Space (design Logs/Overhaul_v5/design/wp4a_input_motor.md 7.1 and R.4).
    /// Expected numbers are worked out by hand from the rule, not read back from the code:
    ///   walk w = 1.1111111 m/s; flat jump 2.0 m in T = 0.6388765650 s, apex 0.5 m; with load multiplier m: 2.0 m^2 and T m;
    ///   a ceiling leaving h of head room scales speed and time by sqrt(h / 0.5): 0.1 m -> 0.4 m in 2/7 s, 0.4 m -> 1.6 m in 4/7 s;
    ///   one full jump is R = (2.0 - 1.3 w T) / (0.3 w) = 3.2315349 s of hop debt, two fit, the third is a hop of 0.7098628 m;
    ///   waiting at an edge with 2R of debt: 0.3 R / 1.3 = 0.7457388 s until a full jump is allowed again.
    /// </summary>
    [BareGround]
    public class MovementMotorTests
    {
        private const float Dt = 1f / 60f;
        private const double Floor = -14.0;
        private const double Walk = 1.1111111;
        private const double FlatT = 0.6388765650;
        private const double RFull = 3.2315349;

        private static GameWorld Arena()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            // The wall the swing tests strike is plain stone (hardness 3, the starting pickaxe; 14 m is limestone since
            // the geology overhaul): they measure swing timing, not geology.
            JumpQa.Fill(w, 59.0, Floor, 60.0, -8.0);
            DebugWorldTools.Carve(w, 60.0, Floor, 100.0, -8.0);
            return w;
        }

        private static PlayerAgent Put(GameWorld w, double x, double y)
        {
            PlayerAgent p = w.Player;
            p.CancelAll(w);
            TestWorlds.PlaceAt(w, p, x, y);
            Assert.AreEqual(x, p.Motor.X, 1e-9, "setup: foot x");
            Assert.AreEqual(y, p.Motor.Y, 1e-9, "setup: foot y");
            return p;
        }

        private static void Step(GameWorld w, PlayerAgent p, int dir, int serial, float dt = Dt)
        {
            p.SetMoveInput(dir, serial);
            w.Tick(dt);
        }

        private static void Steps(GameWorld w, PlayerAgent p, int dir, int serial, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Step(w, p, dir, serial);
            }
        }

        /// <summary>One press of Space with this direction held, then the direction alone until the landing.</summary>
        private static void JumpOnce(GameWorld w, PlayerAgent p, int dir, float dt = Dt)
        {
            int landings = p.Motor.Landings;
            Step(w, p, dir, 1, dt);
            for (int i = 0; i < 2000 && p.Motor.Landings == landings; i++)
            {
                Step(w, p, dir, 0, dt);
            }
            Assert.AreEqual(landings + 1, p.Motor.Landings, "the jump landed");
        }

        // ------------------------------------------------------------------ data

        [Test]
        public void BalanceCarriesTheJumpRule()
        {
            BalanceData b = TestWorlds.Load().Balance;
            Assert.AreEqual(0.5, b.jumpApexMeters, 1e-9);
            Assert.AreEqual(2.0, b.jumpDistanceMeters, 1e-9);
            Assert.AreEqual("Binary", b.jumpHopRecovery);
            Assert.AreEqual(2.0, b.jumpHopCapacityJumps, 1e-9);
            Assert.AreEqual(0.08, b.playerCoyoteSeconds, 1e-6);
            Assert.AreEqual(0.12, b.jumpBufferSeconds, 1e-6);
            Assert.AreEqual(0.15, b.wallClimbHoldSeconds, 1e-6);
            Assert.AreEqual(0.5, b.playerResumeDelaySeconds, 1e-6);
            Assert.AreEqual(3.0, b.playerResumeMaxMeters, 1e-6);
            JumpConfig cfg = b.JumpCfg;
            Assert.AreEqual(2.0, cfg.FlatDistanceMeters, 1e-9);
            Assert.AreEqual(0.5, cfg.ApexMeters, 1e-9);
            Assert.AreEqual(HopRecovery.Binary, cfg.Recovery);
            Assert.AreEqual(FlatT, cfg.AirTime0, 1e-6);
        }

        // ------------------------------------------------------------------ walking

        [Test]
        public void HoldingDWalksAtWalkingSpeedAndStopsWhereTheKeyCameUp()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 62.0, Floor);
            Steps(w, p, 1, 0, 60);
            double held = p.Motor.X;
            Assert.AreEqual(62.0 + Walk, held, 0.02, "1 s of D");
            Assert.IsTrue(p.Motor.DriveActive, "walking under the key");
            Assert.IsFalse(p.Motor.HasPath, "A/D walking is not a route");
            Assert.AreEqual(1, p.Motor.Facing);
            Steps(w, p, 0, 0, 30);
            Assert.AreEqual(MotorMode.Idle, p.Motor.Mode);
            Assert.IsFalse(p.Motor.DriveActive);
            // Design 3.3: on flat ground the miner stops on the spot when the key comes up (X is continuous, it is not
            // pulled to a mark). By hand: 60 frames x (1.1111111 m/s / 60) = 1.1111111 m, so X = 63.1111111 m, which is
            // 1262.2222 five-centimetre marks: the old "rests on a 5 cm mark" expectation contradicted the design.
            Assert.AreEqual(held, p.Motor.X, 1e-9, "stops exactly where the key came up");
            Assert.AreEqual(63.1111111, p.Motor.X, 1e-4, "62 m + 1 s of walking, by hand");
            Assert.AreEqual(Floor, p.Motor.Y, 1e-9);
            Assert.AreEqual(0, p.Motor.Takeoffs);
            double before = p.Motor.X;
            Steps(w, p, -1, 0, 60);
            Assert.AreEqual(before - Walk, p.Motor.X, 0.02, "1 s of A");
            Assert.AreEqual(-1, p.Motor.Facing);
        }

        [Test]
        public void WalkingDistanceDoesNotDependOnTheFrameSplit()
        {
            double[] moved = new double[3];
            float[] dts = { 1f / 30f, 1f / 60f, 1f / 120f };
            for (int k = 0; k < 3; k++)
            {
                GameWorld w = Arena();
                PlayerAgent p = Put(w, 62.0, Floor);
                int n = (int)Math.Round(2.0 / dts[k]);
                for (int i = 0; i < n; i++)
                {
                    Step(w, p, 1, 0, dts[k]);
                }
                moved[k] = p.Motor.X - 62.0;
                Assert.AreEqual(2.0 * Walk, moved[k], 0.01, "2 s of D at dt " + dts[k]);
            }
            Assert.AreEqual(moved[1], moved[0], 0.005);
            Assert.AreEqual(moved[1], moved[2], 0.005);
        }

        [Test]
        public void ALowStepIsWalkedUpAndDown()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, Floor, 70.0, -8.0);
            DebugWorldTools.Carve(w, 70.0, Floor + 0.2, 100.0, -8.0);
            PlayerAgent p = Put(w, 68.0, Floor);
            Steps(w, p, 1, 0, 240);
            Steps(w, p, 0, 0, 30);
            Assert.AreEqual(Floor + 0.2, p.Motor.Y, 1e-9, "up the 0.2 m step");
            Assert.Greater(p.Motor.X, 70.2);
            Assert.AreEqual(0, p.Motor.Takeoffs, "no jump for a low step");
            Steps(w, p, -1, 0, 300);
            Steps(w, p, 0, 0, 30);
            Assert.AreEqual(Floor, p.Motor.Y, 1e-9, "and down again");
            Assert.Less(p.Motor.X, 69.8);
            Assert.AreEqual(0, p.Motor.Takeoffs);
        }

        [Test]
        public void AWallIsClimbedOnlyAfterPushingAgainstIt()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, Floor, 70.0, -8.0);
            DebugWorldTools.Carve(w, 70.0, Floor + 1.0, 100.0, -8.0);
            PlayerAgent p = Put(w, 69.8, Floor);
            // 0.1 s of D against the wall is shorter than the 0.15 s hold: nothing happens.
            Steps(w, p, 1, 0, 6);
            Steps(w, p, 0, 0, 60);
            Assert.AreEqual(Floor, p.Motor.Y, 1e-9, "a brush against the wall does not climb");
            Assert.AreEqual(69.8, p.Motor.X, 1e-6);
            Assert.IsFalse(p.Motor.HasSegment);
            bool up = false;
            for (int i = 0; i < 600 && !up; i++)
            {
                Step(w, p, 1, 0);
                up = Math.Abs(p.Motor.Y - (Floor + 1.0)) < 1e-9 && p.Motor.X > 70.0;
            }
            Assert.IsTrue(up, "holding D climbs the 1 m wall; at " + p.Motor.X + ", " + p.Motor.Y);
            Assert.AreEqual(0, p.Motor.Takeoffs);
        }

        // ------------------------------------------------------------------ jumping

        [Test]
        public void AFlatJumpIsTwoMetresLongHalfAMetreHigh()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 62.0, Floor);
            Step(w, p, 1, 1);
            Assert.AreEqual(MotorMode.Jumping, p.Motor.Mode);
            Assert.AreEqual(JumpTry.Started, p.Motor.LastJumpTry);
            Assert.AreEqual(1, p.Motor.Takeoffs);
            double top = p.Motor.Y;
            for (int i = 0; i < 200 && p.Motor.Landings == 0; i++)
            {
                Step(w, p, 1, 0);
                top = Math.Max(top, p.Motor.Y);
            }
            Assert.AreEqual(1, p.Motor.Landings);
            Assert.AreEqual(2.0, p.Motor.Jump.LandX - p.Motor.Jump.StartX, 1e-6, "distance");
            Assert.AreEqual(FlatT, p.Motor.Jump.LandTime, 1e-6, "air time");
            Assert.AreEqual(FlatT, p.Motor.LandAt - p.Motor.TakeoffAt, 1e-6);
            Assert.AreEqual(0.5, p.Motor.Jump.P.Apex, 1e-9, "apex");
            Assert.AreEqual(0.5, top - Floor, 0.01, "highest sampled foot height");
            Assert.AreEqual(64.0, p.Motor.X, 0.03, "the rest of the landing frame is walked on under D");
            Assert.AreEqual(Floor, p.Motor.Y, 1e-9);
            Assert.AreEqual(RFull, p.Motor.LandDebt, 1e-5, "one full jump of hop debt");
        }

        [Test]
        public void AStandingJumpComesDownWhereItLeft()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 62.0, Floor);
            JumpOnce(w, p, 0);
            Assert.AreEqual(62.0, p.Motor.X, 1e-9);
            Assert.AreEqual(Floor, p.Motor.Y, 1e-9);
            Assert.AreEqual(FlatT, p.Motor.Jump.LandTime, 1e-6);
            Assert.AreEqual(0.0, p.Motor.LandDebt, 1e-9, "a jump on the spot is not faster than walking");
        }

        [Test]
        public void AFullBackpackShortensTheJump()
        {
            // m = 1 - 0.2 (r - 0.5) / 0.5: 60 % -> 0.96, 100 % -> 0.8.
            double[] ratio = { 0.0, 0.5, 0.6, 1.0 };
            double[] mul = { 1.0, 1.0, 0.96, 0.8 };
            double[] dist = { 2.0, 2.0, 1.8432, 1.28 };
            for (int k = 0; k < ratio.Length; k++)
            {
                GameWorld w = Arena();
                PlayerAgent p = Put(w, 62.0, Floor);
                p.Backpack.MassGrams = (long)Math.Round(p.Backpack.CapacityGrams * ratio[k]);
                Assert.AreEqual(mul[k], p.LoadMul, 1e-9, "multiplier at " + ratio[k]);
                JumpOnce(w, p, 1);
                Assert.AreEqual(dist[k], p.Motor.Jump.LandX - p.Motor.Jump.StartX, 1e-6, "distance at " + ratio[k]);
                Assert.AreEqual(FlatT * mul[k], p.Motor.Jump.LandTime, 1e-6, "air time at " + ratio[k]);
                Assert.AreEqual(Walk * mul[k], p.EffectiveWalk, 1e-6, "walking speed at " + ratio[k]);
            }
        }

        [Test]
        public void TheJumpDoesNotDependOnTheFrameSplit()
        {
            float[] dts = { 1f / 30f, 1f / 60f, 1f / 120f, 0.25f };
            for (int k = 0; k < dts.Length; k++)
            {
                GameWorld w = Arena();
                PlayerAgent p = Put(w, 62.0, Floor);
                double t0 = w.Clock.SimTime;
                JumpOnce(w, p, 1, dts[k]);
                Assert.AreEqual(1, p.Motor.Takeoffs, "one press is one jump at dt " + dts[k]);
                Assert.AreEqual(2.0, p.Motor.Jump.LandX - p.Motor.Jump.StartX, 1e-6, "distance at dt " + dts[k]);
                Assert.AreEqual(t0, p.Motor.TakeoffAt, 1e-6, "takes off at the start of the frame of the press, dt " + dts[k]);
                Assert.AreEqual(t0 + FlatT, p.Motor.LandAt, 1e-5, "lands at the same game time at dt " + dts[k]);
            }
        }

        [Test]
        public void OnePressIsOneJumpHoweverLongItStaysBuffered()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 62.0, Floor);
            // The same press number offered for 2 s: answered once.
            Steps(w, p, 0, 7, 120);
            Assert.AreEqual(1, p.Motor.Takeoffs);
            Assert.AreEqual(1, p.Motor.Landings);
            Steps(w, p, 0, 8, 120);
            Assert.AreEqual(2, p.Motor.Takeoffs, "a new press is a new jump");
        }

        [Test]
        public void ALowCeilingShortensTheJumpInsteadOfBumping()
        {
            // Tunnel height 1.3 m leaves 0.1 m over a 1.2 m body, 1.6 m leaves 0.4 m.
            double[] height = { 1.3, 1.6 };
            double[] dist = { 0.4, 1.6 };
            double[] time = { 2.0 / 7.0, 4.0 / 7.0 };
            for (int k = 0; k < height.Length; k++)
            {
                GameWorld w = TestWorlds.NewWithoutCaves(4242);
                DebugWorldTools.Carve(w, 60.0, Floor, 100.0, Floor + height[k]);
                PlayerAgent p = Put(w, 62.0, Floor);
                JumpOnce(w, p, 1);
                Assert.AreEqual(dist[k], p.Motor.Jump.LandX - p.Motor.Jump.StartX, 1e-6, "distance under " + height[k]);
                Assert.AreEqual(time[k], p.Motor.Jump.LandTime, 1e-5, "air time under " + height[k]);
                Assert.IsFalse(p.Motor.Jump.HitCeiling, "does not touch the ceiling under " + height[k]);
            }
        }

        [Test]
        public void NoHeadRoomIsNoJump()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, Floor, 100.0, Floor + 1.2);
            PlayerAgent p = Put(w, 62.0, Floor);
            Steps(w, p, 1, 1, 10);
            Assert.AreEqual(0, p.Motor.Takeoffs);
            Assert.AreEqual(JumpTry.NoHeadroom, p.Motor.LastJumpTry);
            Assert.Greater(p.Motor.X, 62.05, "walking goes on");
        }

        // ------------------------------------------------------------------ hop rule

        [Test]
        public void JumpingOnEveryLandingIsTwoFullJumpsThenHops()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 62.0, Floor);
            double[] expected = { 2.0, 2.0, 0.7098628, 0.7098628, 0.7098628, 0.7098628, 0.7098628, 0.7098628, 2.0 };
            double t0 = w.Clock.SimTime;
            int serial = 0;
            int seen = 0;
            double lastLandX = 62.0;
            for (int i = 0; i < 2000 && seen < expected.Length; i++)
            {
                serial++;
                Step(w, p, 1, serial);
                if (p.Motor.Landings > seen)
                {
                    Assert.AreEqual(expected[seen], p.Motor.LandX - lastLandX, 1e-5, "jump " + (seen + 1));
                    lastLandX = p.Motor.LandX;
                    seen++;
                    // Never ahead of 1.3 x walking plus two full jumps of head start: 2 (2.0 - 1.3 w T) = 2.154357 m.
                    double bound = 1.3 * Walk * (p.Motor.LandAt - t0) + 2.154357;
                    Assert.LessOrEqual(p.Motor.LandX - 62.0, bound + 1e-4, "bound after jump " + seen);
                }
            }
            Assert.AreEqual(expected.Length, seen);
        }

        [Test]
        public void TwentySecondsOfJumpingStayWithinTheSpeedBound()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 61.0, Floor);
            double t0 = w.Clock.SimTime;
            int serial = 0;
            for (int i = 0; i < 1200; i++)
            {
                serial++;
                Step(w, p, 1, serial);
                if (!p.Motor.Airborne)
                {
                    double bound = 1.3 * Walk * (w.Clock.SimTime - t0) + 2.154357;
                    Assert.LessOrEqual(p.Motor.X - 61.0, bound + 1e-3, "at " + (w.Clock.SimTime - t0) + " s");
                }
            }
            Assert.Greater(p.Motor.X - 61.0, Walk * 20.0, "jumping is still faster than walking");
            Assert.AreEqual(0, p.Motor.EmbeddedCount);
        }

        [Test]
        public void StandingStillPaysTheHopDebtBack()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 62.0, Floor);
            JumpOnce(w, p, 1);
            double landAt = p.Motor.LandAt;
            double landX = p.Motor.LandX;
            // Standing pays 1.3 / 0.3 = 4.3333 s of debt per second: R is gone after 0.3 R / 1.3 = 0.7457388 s.
            Assert.AreEqual(RFull - 0.5 * 1.3 / 0.3, p.Motor.HopDebtAt(landAt + 0.5, landX, Walk), 1e-5);
            Assert.AreEqual(0.0, p.Motor.HopDebtAt(landAt + 0.7458, landX, Walk), 1e-9);
            Assert.Greater(p.Motor.HopDebtAt(landAt + 0.7456, landX, Walk), 0.0);
            // Walking on at w pays 1 s per second.
            Assert.AreEqual(RFull - 1.0, p.Motor.HopDebtAt(landAt + 1.0, landX + Walk, Walk), 1e-5);
        }

        [Test]
        public void AtAGapAHopBecomesAWaitAndThenAFullJump()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, Floor, 66.2, -8.0);
            DebugWorldTools.Carve(w, 66.2, Floor - 2.0, 67.7, -8.0);
            DebugWorldTools.Carve(w, 67.7, Floor, 100.0, -8.0);
            PlayerAgent p = Put(w, 62.0, Floor);
            int serial = 0;
            for (int i = 0; i < 400 && !p.Motor.Crouching; i++)
            {
                serial++;
                Step(w, p, 1, serial);
            }
            Assert.IsTrue(p.Motor.Crouching, "braces at the edge");
            Assert.AreEqual(2, p.Motor.Takeoffs);
            Assert.AreEqual(2, p.Motor.Landings);
            Assert.AreEqual(JumpTry.Crouch, p.Motor.LastJumpTry);
            Assert.AreEqual(66.0, p.Motor.X, 1e-6);
            double ready = p.Motor.CrouchUntil;
            Assert.AreEqual(0.3 * RFull / 1.3, ready - p.Motor.LandAt, 1e-5, "0.7457388 s after the landing");
            double x = p.Motor.X;
            for (int i = 0; i < 200 && p.Motor.Takeoffs == 2; i++)
            {
                Assert.AreEqual(x, p.Motor.X, 1e-9, "stands still while it waits");
                Step(w, p, 1, 0);
            }
            Assert.AreEqual(3, p.Motor.Takeoffs);
            Assert.AreEqual(ready, p.Motor.TakeoffAt, 1e-6, "takes off exactly when the full jump is allowed");
            Assert.IsTrue(p.Motor.Jump.P.Full);
            for (int i = 0; i < 200 && p.Motor.Landings == 2; i++)
            {
                Step(w, p, 1, 0);
            }
            Assert.AreEqual(68.0, p.Motor.LandX, 1e-6, "over the 1.5 m gap");
            Assert.AreEqual(Floor, p.Motor.Y, 1e-9);
        }

        [Test]
        public void TheOppositeKeyCallsTheWaitingJumpOff()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, Floor, 66.2, -8.0);
            DebugWorldTools.Carve(w, 66.2, Floor - 2.0, 67.7, -8.0);
            DebugWorldTools.Carve(w, 67.7, Floor, 100.0, -8.0);
            PlayerAgent p = Put(w, 62.0, Floor);
            int serial = 0;
            for (int i = 0; i < 400 && !p.Motor.Crouching; i++)
            {
                serial++;
                Step(w, p, 1, serial);
            }
            Assert.IsTrue(p.Motor.Crouching);
            Step(w, p, -1, 0);
            Assert.IsFalse(p.Motor.Crouching);
            Steps(w, p, 0, 0, 120);
            Assert.AreEqual(2, p.Motor.Takeoffs);
            Assert.AreEqual(Floor, p.Motor.Y, 1e-9);
        }

        // ------------------------------------------------------------------ edges

        private static GameWorld Ledge()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(4242);
            DebugWorldTools.Carve(w, 60.0, Floor, 70.0, -8.0);
            DebugWorldTools.Carve(w, 70.0, Floor - 4.0, 100.0, -8.0);
            return w;
        }

        private static void WalkOff(GameWorld w, PlayerAgent p)
        {
            for (int i = 0; i < 300 && p.Motor.Mode != MotorMode.Falling; i++)
            {
                Step(w, p, 1, 0);
            }
            Assert.AreEqual(MotorMode.Falling, p.Motor.Mode, "walked off the edge");
        }

        [Test]
        public void WalkingOffAnEdgeFallsToTheFloorBelow()
        {
            GameWorld w = Ledge();
            PlayerAgent p = Put(w, 69.0, Floor);
            WalkOff(w, p);
            for (int i = 0; i < 600 && p.Motor.Airborne; i++)
            {
                Step(w, p, 1, 0);
            }
            Steps(w, p, 0, 0, 30);
            Assert.AreEqual(Floor - 4.0, p.Motor.Y, 1e-9);
            Assert.Greater(p.Motor.X, 70.0);
            Assert.AreEqual(0, p.Motor.Takeoffs);
            Assert.AreEqual(0, p.Motor.EmbeddedCount);
        }

        [Test]
        public void SpaceJustAfterTheEdgeStillJumpsFromItsHeight()
        {
            GameWorld w = Ledge();
            PlayerAgent p = Put(w, 69.0, Floor);
            WalkOff(w, p);
            Step(w, p, 1, 1);
            Assert.AreEqual(1, p.Motor.Takeoffs, "within 0.08 s of the edge: " + p.Motor.LastJumpTry);
            Assert.AreEqual(Floor, p.Motor.Jump.StartY, 1e-9, "from the height of the ground just left");
            Assert.LessOrEqual(p.Motor.TakeoffAt - p.Motor.LastGroundedAt, 0.08 + 1e-6);
        }

        [Test]
        public void SpaceLateInAFallDoesNothing()
        {
            GameWorld w = Ledge();
            PlayerAgent p = Put(w, 69.0, Floor);
            WalkOff(w, p);
            Steps(w, p, 1, 0, 9);
            Assert.AreEqual(MotorMode.Falling, p.Motor.Mode, "setup: still falling after 0.15 s");
            Step(w, p, 1, 1);
            Assert.AreEqual(0, p.Motor.Takeoffs);
            Assert.AreEqual(JumpTry.Airborne, p.Motor.LastJumpTry);
        }

        // ------------------------------------------------------------------ orders and direct control

        [Test]
        public void AKeyPausesTheOrderAndItGoesOnHalfASecondAfterTheKeyComesUp()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 62.0, Floor);
            p.IssueMove(w, 70.0, Floor + 0.5);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.HasPath && p.Motor.X > 62.5, 5f), "setup: the order is being walked");
            Steps(w, p, -1, 0, 30);
            Assert.IsTrue(p.DirectPaused);
            Assert.IsNotNull(p.Current, "the order is kept");
            Assert.AreEqual(CommandPhase.Pending, p.Current.Phase);
            Assert.IsFalse(p.Motor.HasPath);
            double x = p.Motor.X;
            Steps(w, p, 0, 0, 24);
            Assert.IsTrue(p.DirectPaused, "0.4 s after the key: still waiting");
            Assert.AreEqual(x, p.Motor.X, 0.1 + 1e-6);
            Steps(w, p, 0, 0, 12);
            Assert.IsFalse(p.DirectPaused, "0.6 s after the key: going on");
            Assert.IsFalse(p.QueueHeld);
            bool arrived = false;
            for (int i = 0; i < 1200 && !arrived; i++)
            {
                Step(w, p, 0, 0);
                arrived = p.Current == null && p.Queue.Count == 0;
            }
            Assert.IsTrue(arrived);
            Assert.AreEqual(70.0, p.Motor.X, 0.5, "arrived where the order pointed");
        }

        [Test]
        public void WalkingFarAwayHoldsTheOrderUntilANewOne()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 70.0, Floor);
            p.IssueMove(w, 78.0, Floor + 0.5);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.HasPath && p.Motor.X > 70.5, 5f), "setup: the order is being walked");
            // 4 s of A is 4.4 m, more than the 3 m the miner goes back alone.
            Steps(w, p, -1, 0, 240);
            Steps(w, p, 0, 0, 90);
            Assert.IsTrue(p.QueueHeld);
            Assert.IsTrue(p.DirectPaused);
            Assert.AreEqual(1, p.PendingCount, "the order is kept, not dropped");
            double x = p.Motor.X;
            Steps(w, p, 0, 0, 180);
            Assert.AreEqual(x, p.Motor.X, 1e-9, "and nothing moves on its own");
            p.IssueMove(w, 64.0, Floor + 0.5);
            Assert.IsFalse(p.QueueHeld);
            bool arrived = false;
            for (int i = 0; i < 1200 && !arrived; i++)
            {
                Step(w, p, 0, 0);
                arrived = p.Current == null && p.Queue.Count == 0;
            }
            Assert.IsTrue(arrived);
            Assert.AreEqual(64.0, p.Motor.X, 0.5, "the new order is carried out");
        }

        [Test]
        public void AnOrderGivenWhileWalkingStartsWhenTheKeyComesUp()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 70.0, Floor);
            Steps(w, p, 1, 0, 30);
            p.IssueMove(w, 64.0, Floor + 0.5);
            double x = p.Motor.X;
            Steps(w, p, 1, 0, 30);
            Assert.Greater(p.Motor.X, x + 0.4, "the key wins while it is down");
            Assert.AreEqual(1, p.PendingCount);
            // No half second here: the order was given after the key went down.
            Steps(w, p, 0, 0, 12);
            Assert.IsFalse(p.DirectPaused, "0.2 s after the key came up");
            bool arrived = false;
            for (int i = 0; i < 1200 && !arrived; i++)
            {
                Step(w, p, 0, 0);
                arrived = p.Current == null && p.Queue.Count == 0;
            }
            Assert.IsTrue(arrived);
            Assert.AreEqual(64.0, p.Motor.X, 0.5);
        }

        [Test]
        public void EscapeDropsTheOrdersAndTheWaitingJump()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 62.0, Floor);
            p.IssueMove(w, 70.0, Floor + 0.5);
            Steps(w, p, 0, 0, 30);
            Steps(w, p, -1, 0, 10);
            Assert.IsTrue(p.DirectPaused);
            p.SetMoveInput(0, 5);
            p.CancelAll(w);
            Assert.IsFalse(p.DirectPaused);
            Assert.AreEqual(0, p.PendingCount);
            Steps(w, p, 0, 5, 60);
            Assert.AreEqual(0, p.Motor.Takeoffs, "the press that was in the buffer at Escape is spent");
            Assert.AreEqual(MotorMode.Idle, p.Motor.Mode);
        }

        // The arena is open from x = 60.00 m, floor top at -14.00 m, and a cell is 1 cm: the first wall cell on the left
        // is x = 5999, and 10 / 20 cm above the floor are rows -1390 / -1380 (the tests used 599 / -139, 5.99 m: deep rock).
        private const long WallCellX = 5999;
        private const long WallRowA = -1390;
        private const long WallRowB = -1380;

        /// <summary>My miner next to the left wall of the arena with one wall cell ordered; false when no swing could be set up.</summary>
        private static bool StartSwing(GameWorld w, PlayerAgent p, long cellY, out double startedBy)
        {
            startedBy = 0.0;
            if (!p.EnqueueMine(WallCellX, cellY))
            { return false; }
            for (int i = 0; i < 600; i++)
            {
                Step(w, p, 0, 0);
                if (p.IsSwinging)
                {
                    startedBy = w.Clock.SimTime;
                    return true;
                }
            }
            return false;
        }

        [Test]
        public void AKeyBeforeTheImpactCallsTheStrikeOffForFree()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 60.4, Floor);
            double startedBy;
            Assert.IsTrue(w.Terrain.IsSolid(WallCellX, WallRowA) && !w.Terrain.IsSolid(WallCellX + 1, WallRowA), "setup: the ordered cell is the wall face");
            Assert.IsTrue(StartSwing(w, p, WallRowA, out startedBy), "setup: a swing started on the arena wall; fail key " + p.LastFailKey);
            Assert.IsFalse(p.ImpactDone, "setup: before the impact");
            float stamina = p.Stamina;
            long impacts = p.ImpactsExecuted;
            Step(w, p, 1, 0);
            Assert.IsFalse(p.IsSwinging);
            Assert.AreEqual(impacts, p.ImpactsExecuted, "nothing was struck");
            Assert.IsTrue(double.IsNegativeInfinity(p.StrikeLockUntil), "nothing to lock: nothing was gained");
            Assert.GreaterOrEqual(p.Stamina, stamina, "and nothing was paid");
            Assert.IsTrue(w.Terrain.IsSolid(WallCellX, WallRowA), "the wall cell is untouched");
        }

        [Test]
        public void AKeyAfterTheImpactDoesNotBringTheNextStrikeEarlier()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 60.4, Floor);
            double startedBy;
            Assert.IsTrue(StartSwing(w, p, WallRowA, out startedBy), "setup: a swing started on the arena wall; fail key " + p.LastFailKey);
            for (int i = 0; i < 600 && !p.ImpactDone; i++)
            {
                Step(w, p, 0, 0);
            }
            Assert.IsTrue(p.IsSwinging && p.ImpactDone, "setup: after the impact, before the end of the swing");
            long impacts = p.ImpactsExecuted;
            Step(w, p, 1, 0);
            Assert.IsFalse(p.IsSwinging, "the follow-through is dropped");
            // The swing began within the frame before startedBy.
            Assert.LessOrEqual(p.StrikeLockUntil, startedBy + p.SwingDuration + 1e-6);
            Assert.GreaterOrEqual(p.StrikeLockUntil, startedBy + p.SwingDuration - Dt - 1e-6);
            Assert.Greater(p.StrikeLockUntil, w.Clock.SimTime + 0.1, "setup: the lock is still ahead");
            Steps(w, p, -1, 0, 2);
            Assert.IsTrue(w.Terrain.IsSolid(WallCellX, WallRowB), "setup: the second wall cell is still there");
            Assert.IsTrue(p.EnqueueMine(WallCellX, WallRowB));
            bool swung = false;
            for (int i = 0; i < 900 && !swung; i++)
            {
                Step(w, p, 0, 0);
                swung = p.IsSwinging;
            }
            Assert.IsTrue(swung, "the second swing started; fail key " + p.LastFailKey);
            Assert.GreaterOrEqual(w.Clock.SimTime, p.StrikeLockUntil - 1e-6, "the next swing waits for the end of the one that was cut");
            Assert.AreEqual(impacts, p.ImpactsExecuted, "no impact in between");
        }

        // ------------------------------------------------------------------ lift lanes

        // ------------------------------------------------------------------ allocations

        [Test]
        public void WalkingAndJumpingAllocateNothing()
        {
            GameWorld w = Arena();
            PlayerAgent p = Put(w, 61.0, Floor);
            int serial = 0;
            int ticks = 1;
            Action walk = () =>
            {
                for (int i = 0; i < ticks; i++)
                {
                    serial++;
                    p.SetMoveInput(1, serial);
                    p.Tick(w, Dt);
                }
            };
            // The delegate's first call may cost one runtime allocation (patches/WP6u_to_WP4a.md 5): one tick, not counted.
            walk();
            byte[] probe = null;
            int control = GcAllocSamples(() => { probe = new byte[4096]; });
            if (control <= 0 || probe == null)
            {
                Assert.Inconclusive("BLOCKED: the GC.Alloc recorder did not see a 4 KB array");
            }
            // First pass over new ground: nav and terrain chunks are made on first touch (logged, not the steady state).
            ticks = 660;
            int first = GcAllocSamples(walk);
            double reached = p.Motor.X;
            // Second pass over the same ground: the steady state, which must not allocate.
            p = Put(w, 61.0, Floor);
            ticks = 1;
            walk();
            int takeoffs = p.Motor.Takeoffs;
            ticks = 600;
            int allocs = GcAllocSamples(walk);
            TestContext.WriteLine("walking and jumping: first pass (660 ticks) over new ground " + first + " allocation(s) up to x = " + reached.ToString("0.0") + " m, second pass (600 ticks) over the same ground " + allocs + ", ends at x = " + p.Motor.X.ToString("0.0") + " m");
            Assert.Greater(p.Motor.Takeoffs, takeoffs + 3, "setup: the measured stretch contains jumps and landings");
            Assert.LessOrEqual(p.Motor.X, reached + 0.5, "setup: the second pass stays on ground the first pass touched");
            Assert.AreEqual(0, allocs, "allocations in 600 player ticks of walking and jumping over ground already visited");
        }

        // Counts managed allocations the way Is.Not.AllocatingGCMemory does (Mono's per-thread byte counter misses them).
        private static int GcAllocSamples(Action action)
        {
            UnityEngine.Profiling.Recorder rec = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            rec.enabled = false;
            rec.FilterToCurrentThread();
            rec.enabled = true;
            try
            {
                action();
            }
            finally
            {
                rec.enabled = false;
                rec.CollectFromAllThreads();
            }
            return rec.sampleBlockCount;
        }
    }

    /// <summary>The key table and the bindings actually in the input map say the same thing (design 2.1, D-4).</summary>
    public class MovementKeyTests
    {
        private static string[] KeysOf(string[] lines, GameAction a)
        {
            string head = a.ToString() + "=";
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith(head))
                {
                    string rest = lines[i].Substring(head.Length);
                    return rest.Length == 0 ? new string[0] : rest.Split(' ');
                }
            }
            Assert.Fail("no line for " + a);
            return null;
        }

        private static bool Has(string[] lines, GameAction a, string path)
        {
            return Array.IndexOf(KeysOf(lines, a), path) >= 0;
        }

        [Test]
        public void SpaceHoldsTheViewQTakesDynamiteFReturnsTheViewOOpensAutomation()
        {
            // No walking or jump keys: my miner goes where the right button sends him (A and D listen to nothing).
            string[] lines = GameKeyAudit.EffectiveBindings();
            Assert.IsTrue(Has(lines, GameAction.FollowHold, "<Keyboard>/space"));
            Assert.IsTrue(Has(lines, GameAction.Dynamite, "<Keyboard>/q"));
            for (int i = 0; i < GameKeys.Table.Length; i++)
            {
                GameAction a = GameKeys.Table[i].Action;
                Assert.IsFalse(Has(lines, a, "<Keyboard>/a") || Has(lines, a, "<Keyboard>/d"), "A and D do nothing: " + lines[i]);
            }
            Assert.IsTrue(Has(lines, GameAction.LookY, "<Keyboard>/w"));
            Assert.IsTrue(Has(lines, GameAction.LookY, "<Keyboard>/s"));
            Assert.IsTrue(Has(lines, GameAction.FocusPlayer, "<Keyboard>/f"));
            Assert.IsTrue(Has(lines, GameAction.FocusPlayer, "<Keyboard>/v"), "V holds the camera on my miner (F stays as the second key)");
            Assert.IsFalse(Has(lines, GameAction.FocusPlayer, "<Keyboard>/space"));
            Assert.IsTrue(Has(lines, GameAction.Automation, "<Keyboard>/o"));
            Assert.IsFalse(Has(lines, GameAction.Automation, "<Keyboard>/a"));
            Assert.IsTrue(Has(lines, GameAction.Pan, "<Keyboard>/leftArrow"));
            Assert.IsTrue(Has(lines, GameAction.Pan, "<Keyboard>/rightArrow"));
            Assert.IsTrue(Has(lines, GameAction.Pan, "<Keyboard>/upArrow"));
            Assert.IsTrue(Has(lines, GameAction.Pan, "<Keyboard>/downArrow"));
            Assert.IsFalse(Has(lines, GameAction.Pan, "<Keyboard>/w"), "W no longer pans through the camera's own action");
            Assert.IsFalse(Has(lines, GameAction.Pan, "<Keyboard>/s"));
            Assert.IsFalse(Has(lines, GameAction.Pan, "<Keyboard>/d"));
            Assert.AreEqual("Space", GameKeys.LabelOf(GameAction.FollowHold));
            Assert.AreEqual("Q", GameKeys.LabelOf(GameAction.Dynamite));
            Assert.AreEqual("V", GameKeys.LabelOf(GameAction.FocusPlayer));
            Assert.AreEqual("O", GameKeys.LabelOf(GameAction.Automation));
        }

        [Test]
        public void EveryRowOfTheTableIsTheKeyItsActionListensTo()
        {
            string[] lines = GameKeyAudit.EffectiveBindings();
            Assert.AreEqual((int)GameAction.Count, GameKeys.Table.Length, "one row per action");
            for (int i = 0; i < GameKeys.Table.Length; i++)
            {
                GameKeys.Row row = GameKeys.Table[i];
                if (row.Key != null)
                {
                    Assert.IsTrue(Has(lines, row.Action, row.Key), row.Action + " listens to " + row.Key + ": " + lines[i]);
                }
                if (row.AltKey != null)
                {
                    Assert.IsTrue(Has(lines, row.Action, row.AltKey), row.Action + " listens to " + row.AltKey + ": " + lines[i]);
                }
                if (row.Key != null && row.Key.StartsWith("<Keyboard>/"))
                {
                    Assert.AreEqual(row.AltKey == null ? 1 : 2, KeysOf(lines, row.Action).Length, row.Action + " listens to nothing else: " + lines[i]);
                }
            }
        }

        [Test]
        public void NoKeyboardKeyDoesTwoThings()
        {
            string[] lines = GameKeyAudit.EffectiveBindings();
            System.Collections.Generic.Dictionary<string, GameAction> owner = new System.Collections.Generic.Dictionary<string, GameAction>();
            for (int i = 0; i < GameKeys.Table.Length; i++)
            {
                GameAction a = GameKeys.Table[i].Action;
                string[] keys = KeysOf(lines, a);
                for (int k = 0; k < keys.Length; k++)
                {
                    if (!keys[k].StartsWith("<Keyboard>/"))
                    { continue; }
                    GameAction other;
                    if (owner.TryGetValue(keys[k], out other))
                    {
                        Assert.AreEqual(other, a, keys[k] + " is bound to two actions");
                    }
                    owner[keys[k]] = a;
                }
            }
            Assert.AreEqual(GameAction.FollowHold, owner["<Keyboard>/space"]);
            Assert.AreEqual(GameAction.Dynamite, owner["<Keyboard>/q"]);
            Assert.IsFalse(owner.ContainsKey("<Keyboard>/a"));
            Assert.IsFalse(owner.ContainsKey("<Keyboard>/d"));
            Assert.AreEqual(GameAction.LookY, owner["<Keyboard>/w"]);
            Assert.AreEqual(GameAction.LookY, owner["<Keyboard>/s"]);
        }
    }
}
