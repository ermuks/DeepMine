using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// Independent QA of my miner's A/D + Space motor (WP4a). Report: Logs/Overhaul_v5/qa/wp4a_qa.md.
    /// Every expected number is worked out here from the rule and the data values, none is read back from the motor:
    ///   g = 9.8, apex 0.5 m, flat distance 2.0 m, walk w = 1.1111111 m/s, body 0.4 m wide x 1.2 m tall, nav cell 0.1 m.
    ///   flat air time T = 2 sqrt(2 x 0.5 / 9.8) = 0.63887656 s; full air speed = 2.0 / T = 3.1304952 m/s.
    ///   one full jump of hop debt R = (2.0 - 1.3 w T) / (0.3 w) = 3.2315350 s; a hop is w T = 0.7098628 m long.
    ///   standing pays debt back at 1.3 / 0.3 per second, so R is paid in 0.3 R / 1.3 = 0.7457388 s.
    ///   support drops under 5 cm when the foot centre is 0.15 m past the end of the floor (0.2 m half body - 0.05 m).
    /// </summary>
    [BareGround]
    public class MovementMotorQaTests
    {
        private const float Dt = 1f / 60f;
        private const float Ms = 0.001f;
        private const double F = -14.0;
        private const double G = 9.8;
        private const double W = 1.1111111;
        private static readonly double T = 2.0 * Math.Sqrt(2.0 * 0.5 / G);
        private static readonly double Air = 2.0 / T;
        private static readonly double R = (2.0 - 1.3 * W * T) / (0.3 * W);
        private static readonly long FloorCell = DMath.CellOfMeters(F) - 1;

        /// <summary>A hall 40 m long and 6 m high with its floor at F.</summary>
        private static GameWorld Hall(ulong seed = 9090)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(seed);
            DebugWorldTools.Carve(w, 60.0, F, 100.0, F + 6.0);
            // The hall stands on plain stone (hardness 3, the starting pickaxe; 14 m is limestone since the geology
            // overhaul): these tests measure orders and keys, not geology.
            JumpQa.Fill(w, 60.0, F - 1.0, 100.0, F);
            return w;
        }

        /// <summary>Lowers the hall floor by depth metres between x0 and x1.</summary>
        private static void Pit(GameWorld w, double x0, double x1, double depth)
        {
            DebugWorldTools.Carve(w, x0, F - depth, x1, F);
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

        private static void Tick(GameWorld w, PlayerAgent p, int dir, int serial, float dt = Dt)
        {
            p.SetMoveInput(dir, serial);
            w.Tick(dt);
        }

        private static void Ticks(GameWorld w, PlayerAgent p, int dir, int serial, int count, float dt = Dt)
        {
            for (int i = 0; i < count; i++)
            {
                Tick(w, p, dir, serial, dt);
            }
        }

        private static void UntilLanded(GameWorld w, PlayerAgent p, int landings, int dir, int serial)
        {
            for (int i = 0; i < 3000 && p.Motor.Landings < landings; i++)
            {
                Tick(w, p, dir, serial);
            }
            Assert.AreEqual(landings, p.Motor.Landings, "setup: landed");
        }

        /// <summary>Two full jumps of hop debt as if my miner had just come down here.</summary>
        private static void OweTwoJumps(GameWorld w, PlayerAgent p)
        {
            p.Motor.LandDebt = 2.0 * R;
            p.Motor.LandAt = w.Clock.SimTime;
            p.Motor.LandX = p.Motor.X;
        }

        // ------------------------------------------------------------------ constants

        [Test]
        public void HandConstantsMatchTheData()
        {
            BalanceData b = TestWorlds.Load().Balance;
            Assert.AreEqual(G, b.gravity, 1e-6);
            Assert.AreEqual(W, b.playerMoveSpeed, 1e-6);
            Assert.AreEqual(0.08, b.playerCoyoteSeconds, 1e-6);
            Assert.AreEqual(0.3, b.jumpCrouchDropMeters, 1e-6);
            Assert.AreEqual(4.0, b.jumpCrouchTraceMeters, 1e-6);
            Assert.AreEqual(0.63887656, T, 1e-7);
            Assert.AreEqual(3.1304952, Air, 1e-6);
            Assert.AreEqual(3.2315350, R, 2e-6);
        }

        // ------------------------------------------------------------------ no jump in the air

        [Test]
        public void SpaceInFlightDoesNotStartASecondJump()
        {
            GameWorld w = Hall();
            PlayerAgent p = Put(w, 62.0, F);
            Tick(w, p, 1, 1);
            Assert.AreEqual(MotorMode.Jumping, p.Motor.Mode);
            Ticks(w, p, 1, 0, 9);
            // A second press in the middle of the flight, gone from its buffer (0.12 s) long before the landing (0.47 s away).
            Ticks(w, p, 1, 2, 7);
            Assert.AreEqual(JumpTry.Airborne, p.Motor.LastJumpTry);
            Assert.AreEqual(1, p.Motor.Takeoffs);
            UntilLanded(w, p, 1, 1, 0);
            Ticks(w, p, 0, 0, 30);
            Assert.AreEqual(1, p.Motor.Takeoffs, "the press in the air started nothing");
            Assert.AreEqual(1, p.Motor.Landings);
            Assert.AreEqual(64.0, p.Motor.Jump.LandX, 1e-6, "and did not change the flight: 2.0 m");
            Assert.AreEqual(F, p.Motor.Y, 1e-9);
        }

        [Test]
        public void OnePressHeldForTwoSecondsIsOneJump()
        {
            GameWorld w = Hall();
            PlayerAgent p = Put(w, 62.0, F);
            Ticks(w, p, 1, 4, 120);
            Assert.AreEqual(1, p.Motor.Takeoffs, "press number 4 is answered once");
            Assert.AreEqual(1, p.Motor.Landings);
        }

        [Test]
        public void SpaceLongAfterWalkingOffDoesNothing()
        {
            GameWorld w = Hall();
            Pit(w, 70.0, 100.0, 3.0);
            PlayerAgent p = Put(w, 69.0, F);
            // The edge of support is at x = 70.15, reached after 1.15 / w = 1.035 s. 0.2 s later the miner is falling.
            Ticks(w, p, 1, 0, 1235, Ms);
            Assert.AreEqual(MotorMode.Falling, p.Motor.Mode, "setup: falling");
            double x = p.Motor.X;
            Ticks(w, p, 1, 9, 100, Ms);
            Assert.AreEqual(0, p.Motor.Takeoffs);
            Assert.AreEqual(JumpTry.Airborne, p.Motor.LastJumpTry);
            for (int i = 0; i < 2000 && p.Motor.Mode == MotorMode.Falling; i++)
            {
                Tick(w, p, 0, 0);
            }
            Assert.AreEqual(F - 3.0, p.Motor.Y, 1e-9, "comes down on the pit floor");
            Assert.AreEqual(x, p.Motor.X, 1e-9, "straight down");
            Assert.AreEqual(0, p.Motor.Takeoffs);
        }

        // ------------------------------------------------------------------ coyote 0.08 s

        private static PlayerAgent WalkPastTheEdge(GameWorld w, int millisecondsAfterEdge)
        {
            Pit(w, 70.0, 100.0, 3.0);
            PlayerAgent p = Put(w, 69.0, F);
            // 1.15 m to the edge of support at w: 1.035 s = 1035 ticks of 1 ms.
            Ticks(w, p, 1, 0, 1035 + millisecondsAfterEdge, Ms);
            return p;
        }

        [Test]
        public void CoyoteAt79MillisecondsStillJumps()
        {
            GameWorld w = Hall();
            PlayerAgent p = WalkPastTheEdge(w, 79);
            Assert.AreEqual(MotorMode.Falling, p.Motor.Mode, "setup: already falling");
            Assert.Less(p.Motor.Y, F, "setup: below the edge");
            Assert.Greater(p.Motor.Y, F - 0.006 - 1e-9, "setup: by 6 mm at most (0.034 s of falling)");
            Tick(w, p, 1, 1, Ms);
            Assert.AreEqual(JumpTry.Started, p.Motor.LastJumpTry);
            Assert.AreEqual(1, p.Motor.Takeoffs);
            Assert.AreEqual(F, p.Motor.Jump.StartY, 1e-9, "from the height of the ground just left");
            Assert.AreEqual(70.2, p.Motor.Jump.StartX, 1e-6, "from where the feet are: the node past the edge, no step back");
            Assert.IsTrue(p.Motor.Jump.P.Full, "no debt: a full jump");
            UntilLanded(w, p, 1, 1, 0);
            // Down to 3 m below the take-off: T/2 up, then sqrt(2 x 3.5 / g) = 0.8451543 s down; 1.1645925 s at 3.1304952 m/s.
            double air = T * 0.5 + Math.Sqrt(2.0 * 3.5 / G);
            Assert.AreEqual(1.1645925, air, 1e-6);
            Assert.AreEqual(70.2 + Air * air, p.Motor.Jump.LandX, 1e-5);
            Assert.AreEqual(F - 3.0, p.Motor.Jump.LandY, 1e-9);
        }

        [Test]
        public void CoyoteAt81MillisecondsIsTooLate()
        {
            GameWorld w = Hall();
            PlayerAgent p = WalkPastTheEdge(w, 81);
            Assert.AreEqual(MotorMode.Falling, p.Motor.Mode, "setup: already falling");
            Ticks(w, p, 1, 1, 60, Ms);
            Assert.AreEqual(0, p.Motor.Takeoffs);
            Assert.AreEqual(JumpTry.Airborne, p.Motor.LastJumpTry);
            Assert.AreEqual(MotorMode.Falling, p.Motor.Mode);
        }

        [Test]
        public void TheCoyoteWindowDoesNotDependOnTheFrameSplit()
        {
            // Same two presses at 60 fps: the frame before the press ends 0.0683 s / 0.0850 s after the edge (ticks 67 and 68
            // of 1/60 s end at 1.1167 s and 1.1333 s; the edge is at 1.035 s; the press is answered at the start of its tick).
            for (int k = 0; k < 2; k++)
            {
                GameWorld w = Hall();
                Pit(w, 70.0, 100.0, 3.0);
                PlayerAgent p = Put(w, 69.0, F);
                Ticks(w, p, 1, 0, 66 + k);
                Tick(w, p, 1, 1);
                Assert.AreEqual(k == 0 ? 1 : 0, p.Motor.Takeoffs, "press " + (k == 0 ? "0.065" : "0.082") + " s after the edge");
            }
        }

        [Test]
        public void LettingGoJustPastTheEdgeStepsBackInsteadOfFalling()
        {
            // IC-7. The key comes up 5, 20 or 40 ms past the edge of support (x = 70.15): 0.006, 0.022 or 0.044 m too far.
            // The miner steps back onto the edge, keeps looking ahead, does not fall, and Space still works there.
            int[] late = { 5, 20, 40 };
            for (int k = 0; k < late.Length; k++)
            {
                GameWorld w = Hall();
                Pit(w, 70.0, 100.0, 3.0);
                PlayerAgent p = Put(w, 69.0, F);
                Ticks(w, p, 1, 0, 1035 + late[k], Ms);
                Assert.AreEqual(70.15 + W * late[k] * 0.001, p.Motor.X, 2e-4, "setup: past the edge by " + late[k] + " ms");
                bool fell = false;
                for (int i = 0; i < 300; i++)
                {
                    Tick(w, p, 0, 0, Ms);
                    fell |= p.Motor.Airborne;
                }
                string at = late[k] + " ms past the edge";
                Assert.IsFalse(fell, "no fall, " + at);
                Assert.AreEqual(70.15, p.Motor.X, 1e-6, "back on the last 5 cm, " + at);
                Assert.AreEqual(F, p.Motor.Y, 1e-9);
                Assert.AreEqual(1, p.Motor.Facing, "still looking over the edge, " + at);
                Assert.AreEqual(MotorMode.Idle, p.Motor.Mode);
                Tick(w, p, 0, 1, Ms);
                Assert.AreEqual(JumpTry.Started, p.Motor.LastJumpTry, "Space works on the edge, " + at);
            }
        }

        // ------------------------------------------------------------------ crouch-wait (D-6): A and B

        private static JumpTry PressAtRimOwingTwoJumps(GameWorld w, out PlayerAgent p)
        {
            // Rim: the body's right side is flush with the end of the floor at x = 70.
            p = Put(w, 69.8, F);
            OweTwoJumps(w, p);
            Tick(w, p, 1, 1);
            return p.Motor.LastJumpTry;
        }

        [Test]
        public void CrouchWaitsWhenTheHopFallsAndTheFullJumpDoesNot()
        {
            // Trench 0.4 m deep and 1.5 m wide. The hop (0.71 m) ends in it, 0.4 m down: more than 0.3 m (A). The full jump
            // comes down at 71.8 on the far floor at take-off height (B).
            GameWorld w = Hall();
            Pit(w, 70.0, 71.5, 0.4);
            PlayerAgent p;
            double t0 = w.Clock.SimTime;
            Assert.AreEqual(JumpTry.Crouch, PressAtRimOwingTwoJumps(w, out p));
            Assert.AreEqual(0, p.Motor.Takeoffs);
            Assert.IsTrue(p.Motor.Crouching);
            Assert.AreEqual(69.8, p.Motor.X, 1e-9, "waits where it stands");
            Assert.AreEqual(F, p.Motor.Y, 1e-9);
            Assert.AreEqual(t0 + 0.3 * R / 1.3, p.Motor.CrouchUntil, 1e-5, "until one of the two jumps is paid back: 0.7457 s");
            Ticks(w, p, 1, 0, 40);
            Assert.AreEqual(0, p.Motor.Takeoffs, "0.68 s: still waiting");
            Ticks(w, p, 1, 0, 6);
            Assert.AreEqual(1, p.Motor.Takeoffs, "0.78 s: off");
            Assert.AreEqual(t0 + 0.3 * R / 1.3, p.Motor.TakeoffAt, 1e-5, "exactly when the wait ended, whatever the frame");
            Assert.IsTrue(p.Motor.Jump.P.Full);
            UntilLanded(w, p, 1, 1, 0);
            Assert.AreEqual(71.8, p.Motor.Jump.LandX, 1e-6);
            Assert.AreEqual(F, p.Motor.Jump.LandY, 1e-9);
        }

        [Test]
        public void CrouchWaitsWhenTheFarSideIsLowerButSavesTheFall()
        {
            // Pit 3 m deep, far floor 1 m lower. Hop: 3 m down (A). Full: lands 1 m down, 2 m above the hop (B).
            GameWorld w = Hall();
            Pit(w, 70.0, 71.5, 3.0);
            Pit(w, 71.5, 100.0, 1.0);
            PlayerAgent p;
            Assert.AreEqual(JumpTry.Crouch, PressAtRimOwingTwoJumps(w, out p));
            Ticks(w, p, 1, 0, 50);
            UntilLanded(w, p, 1, 1, 0);
            // 1 m below the take-off: T/2 + sqrt(2 x 1.5 / g) = 0.8727213 s in the air.
            double air = T * 0.5 + Math.Sqrt(2.0 * 1.5 / G);
            Assert.AreEqual(69.8 + Air * air, p.Motor.Jump.LandX, 1e-5);
            Assert.AreEqual(F - 1.0, p.Motor.Jump.LandY, 1e-9);
        }

        [Test]
        public void CrouchWaitsWhenTheHopFallsOutOfSight()
        {
            // Pit 8 m deep: the hop is still falling 4 m down (A, "not landed"); the full jump crosses (B).
            GameWorld w = Hall();
            Pit(w, 70.0, 71.5, 8.0);
            PlayerAgent p;
            Assert.AreEqual(JumpTry.Crouch, PressAtRimOwingTwoJumps(w, out p));
        }

        [Test]
        public void NoCrouchWhenTheHopLandsWithinThirtyCentimetres()
        {
            // A not met. Flat floor; a trench exactly 0.3 m deep ("more than 0.3 m" is the rule); and a 0.4 m ledge 0.7 m
            // ahead that only the full jump gets onto (the hop meets its wall 0.03 m up and comes down in front of it).
            for (int k = 0; k < 3; k++)
            {
                GameWorld w;
                if (k == 2)
                {
                    w = TestWorlds.NewWithoutCaves(9090);
                    DebugWorldTools.Carve(w, 60.0, F, 70.7, F + 6.0);
                    DebugWorldTools.Carve(w, 70.7, F + 0.4, 100.0, F + 6.0);
                }
                else
                {
                    w = Hall();
                }
                if (k == 1)
                {
                    Pit(w, 70.0, 71.5, 0.3);
                }
                string scene = k == 0 ? "flat" : (k == 1 ? "0.3 m trench" : "0.4 m ledge");
                PlayerAgent p;
                Assert.AreEqual(JumpTry.Started, PressAtRimOwingTwoJumps(w, out p), scene);
                Assert.IsFalse(p.Motor.Jump.P.Full, "a hop, at once: " + scene);
                Assert.IsFalse(p.Motor.Crouching);
                UntilLanded(w, p, 1, 1, 0);
                if (k == 0)
                {
                    Assert.AreEqual(69.8 + W * T, p.Motor.Jump.LandX, 1e-5, "0.71 m");
                }
                else if (k == 1)
                {
                    Assert.AreEqual(F - 0.3, p.Motor.Jump.LandY, 1e-9);
                }
                else
                {
                    Assert.AreEqual(F, p.Motor.Jump.LandY, 1e-9, "in front of the ledge");
                    Assert.LessOrEqual(p.Motor.Jump.LandX, 70.5 + 1e-6, "body against the ledge at most");
                }
            }
        }

        [Test]
        public void TheFullJumpGetsOntoTheLedgeTheHopCannot()
        {
            // The same ledge without debt: wall reached after 0.7 / 3.1304952 = 0.2236 s at 0.455 m, above its 0.4 m top;
            // down to 0.4 m at T/2 + sqrt(2 x 0.1 / g) = 0.4622954 s, 1.4472 m from the take-off.
            GameWorld w = TestWorlds.NewWithoutCaves(9090);
            DebugWorldTools.Carve(w, 60.0, F, 70.7, F + 6.0);
            DebugWorldTools.Carve(w, 70.7, F + 0.4, 100.0, F + 6.0);
            PlayerAgent p = Put(w, 69.8, F);
            Tick(w, p, 1, 1);
            UntilLanded(w, p, 1, 1, 0);
            double air = T * 0.5 + Math.Sqrt(2.0 * 0.1 / G);
            Assert.AreEqual(0.4622954, air, 1e-6, "hand value");
            Assert.AreEqual(F + 0.4, p.Motor.Jump.LandY, 1e-9);
            Assert.AreEqual(69.8 + Air * air, p.Motor.Jump.LandX, 1e-5);
        }

        [Test]
        public void SpaceJustPastTheEdgeOwingTwoJumpsStepsBackAndWaits()
        {
            // D-14. Trench 0.4 m deep, 1.5 m wide; two jumps owed since x = 69.0. The press comes 40 ms (still at edge height)
            // or 60 ms (falling) after the edge of support at x = 70.15. The miner is put back on that edge and waits there:
            // debt <= R when (1.3 w t - 1.15) / (0.3 w) >= R, t = (0.3 w R + 1.15) / (1.3 w) = 1.5418927 s after the start.
            double ready = (0.3 * W * R + 1.15) / (1.3 * W);
            Assert.AreEqual(1.5418927, ready, 2e-6, "hand value");
            int[] late = { 40, 60 };
            for (int k = 0; k < 2; k++)
            {
                GameWorld w = Hall();
                Pit(w, 70.0, 71.5, 0.4);
                PlayerAgent p = Put(w, 69.0, F);
                OweTwoJumps(w, p);
                double t0 = w.Clock.SimTime;
                Ticks(w, p, 1, 0, 1035 + late[k], Ms);
                double x = p.Motor.X;
                double y = p.Motor.Y;
                Assert.AreEqual(k == 1, p.Motor.Mode == MotorMode.Falling, "setup: falling only in the later case");
                Tick(w, p, 1, 1, Ms);
                string at = late[k] + " ms after the edge";
                Assert.AreEqual(JumpTry.Crouch, p.Motor.LastJumpTry, at);
                Assert.AreEqual(70.15, p.Motor.X, 1e-6, "back on the last 5 cm of the floor, " + at);
                Assert.AreEqual(F, p.Motor.Y, 1e-9, at);
                Assert.LessOrEqual(x - p.Motor.X, 0.05 + 1e-6, "stepped back by 5 cm at most, " + at);
                Assert.LessOrEqual(F - y, 0.006, "lifted by 6 mm at most, " + at);
                Assert.AreEqual(t0 + ready, p.Motor.CrouchUntil, 1e-5, at);
                Assert.AreEqual(0, p.Motor.Takeoffs);
                for (int i = 0; i < 2000 && p.Motor.Landings == 0; i++)
                {
                    Tick(w, p, 1, 0);
                }
                Assert.AreEqual(1, p.Motor.Takeoffs, at);
                Assert.IsTrue(p.Motor.Jump.P.Full, at);
                Assert.AreEqual(t0 + ready, p.Motor.TakeoffAt, 1e-5, at);
                Assert.AreEqual(72.15, p.Motor.Jump.LandX, 1e-5, "across, " + at);
                Assert.AreEqual(F, p.Motor.Jump.LandY, 1e-9, at);
            }
        }

        [Test]
        public void NoCrouchWhenTheFullJumpWouldFallJustTheSame()
        {
            // B not met. A 2 m cliff (jumping down on purpose) and a pit too wide to cross: both jumps end on the same floor.
            for (int k = 0; k < 2; k++)
            {
                GameWorld w = Hall();
                if (k == 0)
                {
                    Pit(w, 70.0, 100.0, 2.0);
                }
                else
                {
                    Pit(w, 70.0, 74.0, 3.0);
                }
                PlayerAgent p;
                Assert.AreEqual(JumpTry.Started, PressAtRimOwingTwoJumps(w, out p), k == 0 ? "cliff" : "wide pit");
                Assert.IsFalse(p.Motor.Jump.P.Full, "a hop, at once: waiting would change nothing");
                Assert.AreEqual(1, p.Motor.Takeoffs);
            }
        }

        [Test]
        public void NoCrouchWithoutDebt()
        {
            GameWorld w = Hall();
            Pit(w, 70.0, 71.5, 0.4);
            PlayerAgent p = Put(w, 69.8, F);
            Tick(w, p, 1, 1);
            Assert.AreEqual(JumpTry.Started, p.Motor.LastJumpTry);
            Assert.IsTrue(p.Motor.Jump.P.Full);
        }

        // ------------------------------------------------------------------ head room

        [Test]
        public void ALowTunnelShortensTheJumpToItsHeadRoom()
        {
            // Head room h over the 1.2 m body: apex = h, air time 2 sqrt(2 h / g), distance 2.0 x h / 0.5.
            //   1.5 m tunnel: h 0.3 -> 0.49487166 s, 1.2 m, debt (1.2 - 1.3 w 0.49487166) / (0.3 w) = 1.4555561 s
            //   1.4 m tunnel: h 0.2 -> 0.40406102 s, 0.8 m, debt (0.8 - 1.3 w 0.40406102) / (0.3 w) = 0.6490689 s
            //   1.7 m tunnel: h 0.5 -> the full 2.0 m in T.
            double[] tunnel = { 1.5, 1.4, 1.7 };
            double[] room = { 0.3, 0.2, 0.5 };
            double[] time = { 0.49487166, 0.40406102, 0.63887656 };
            double[] dist = { 1.2, 0.8, 2.0 };
            double[] debt = { 1.4555561, 0.6490689, 3.2315350 };
            for (int k = 0; k < tunnel.Length; k++)
            {
                GameWorld w = TestWorlds.NewWithoutCaves(9090);
                DebugWorldTools.Carve(w, 60.0, F, 100.0, F + tunnel[k]);
                PlayerAgent p = Put(w, 62.0, F);
                Tick(w, p, 1, 1);
                Assert.AreEqual(JumpTry.Started, p.Motor.LastJumpTry, "tunnel " + tunnel[k]);
                double top = p.Motor.Y;
                for (int i = 0; i < 900 && p.Motor.Landings == 0; i++)
                {
                    Tick(w, p, 0, 0, Ms);
                    top = Math.Max(top, p.Motor.Y);
                }
                Assert.AreEqual(1, p.Motor.Landings);
                Assert.AreEqual(time[k], 2.0 * Math.Sqrt(2.0 * room[k] / G), 1e-7, "hand value");
                Assert.AreEqual(time[k], p.Motor.Jump.LandTime, 1e-6, "air time, tunnel " + tunnel[k]);
                Assert.AreEqual(62.0 + dist[k], p.Motor.Jump.LandX, 1e-6, "distance, tunnel " + tunnel[k]);
                Assert.AreEqual(room[k], top - F, 0.002, "highest foot height, tunnel " + tunnel[k]);
                Assert.LessOrEqual(top - F, room[k] + 1e-9, "never above the head room");
                Assert.IsFalse(p.Motor.Jump.HitCeiling, "tunnel " + tunnel[k]);
                Assert.AreEqual(debt[k], p.Motor.LandDebt, 2e-5, "hop debt, tunnel " + tunnel[k]);
                Assert.AreEqual(0, p.Motor.EmbeddedCount);
            }
        }

        [Test]
        public void ATunnelOfBodyHeightRefusesTheJumpAndChangesNothing()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(9090);
            DebugWorldTools.Carve(w, 60.0, F, 100.0, F + 1.2);
            PlayerAgent p = Put(w, 62.0, F);
            Ticks(w, p, 0, 1, 7);
            Assert.AreEqual(JumpTry.NoHeadroom, p.Motor.LastJumpTry);
            Assert.AreEqual(0, p.Motor.Takeoffs);
            Assert.AreEqual(MotorMode.Idle, p.Motor.Mode);
            Assert.AreEqual(62.0, p.Motor.X, 1e-12);
            Assert.AreEqual(F, p.Motor.Y, 1e-12);
            Assert.IsFalse(p.Motor.Crouching);
            Assert.AreEqual(0.0, p.Motor.LandDebt, 1e-12);
            // Walking is untouched by the refusal.
            Ticks(w, p, 1, 0, 60);
            Assert.AreEqual(62.0 + W, p.Motor.X, 0.001);
        }

        // ------------------------------------------------------------------ lift lanes (D-11)

        // ------------------------------------------------------------------ taking off on a walked step

        [Test]
        public void SpaceOnAStepBeingWalkedTakesOffFromTheNearerEnd()
        {
            // Floor 0.2 m higher from x = 70. The step is walked from (69.8, F) to (69.9, F + 0.2): 0.2236 m, 0.2012 s at w,
            // begun 0.8 / w = 0.72 s after leaving x = 69.0. 30 % of it is at 0.7804 s, 70 % at 0.8609 s.
            int[] ticks = { 780, 861 };
            double[] startX = { 69.8, 69.9 };
            double[] startY = { F, F + 0.2 };
            for (int k = 0; k < 2; k++)
            {
                GameWorld w = TestWorlds.NewWithoutCaves(9090);
                DebugWorldTools.Carve(w, 60.0, F, 70.0, F + 6.0);
                DebugWorldTools.Carve(w, 70.0, F + 0.2, 100.0, F + 6.0);
                PlayerAgent p = Put(w, 69.0, F);
                Ticks(w, p, 1, 0, ticks[k], Ms);
                Assert.IsTrue(p.Motor.HasSegment, "setup: on the step");
                Assert.Greater(p.Motor.Y, F + 0.02, "setup: between the two heights");
                Assert.Less(p.Motor.Y, F + 0.18, "setup: between the two heights");
                double x = p.Motor.X;
                double y = p.Motor.Y;
                Tick(w, p, 1, 1, Ms);
                Assert.AreEqual(1, p.Motor.Takeoffs, "takes off in the tick of the press (" + ticks[k] + " ms)");
                Assert.AreEqual(startX[k], p.Motor.Jump.StartX, 1e-9, "nearer end x");
                Assert.AreEqual(startY[k], p.Motor.Jump.StartY, 1e-9, "nearer end y");
                double shift = Math.Sqrt((x - startX[k]) * (x - startX[k]) + (y - startY[k]) * (y - startY[k]));
                Assert.LessOrEqual(shift, 0.3 * 0.22360680 + 0.002, "moved to the take-off by 30 % of the step at most");
                UntilLanded(w, p, 1, 1, 0);
                Assert.AreEqual(0, p.Motor.EmbeddedCount);
                Assert.AreEqual(F + 0.2, p.Motor.Jump.LandY, 1e-9, "lands on the upper floor");
                if (k == 1)
                {
                    Assert.AreEqual(71.9, p.Motor.Jump.LandX, 1e-6, "2.0 m from the upper end");
                }
                else
                {
                    // From the lower end the body touches the step until the feet are 0.2 m up, then flies: between 1.5 and 1.8 m.
                    Assert.Greater(p.Motor.Jump.LandX, 71.3);
                    Assert.Less(p.Motor.Jump.LandX, 71.6);
                }
            }
        }

        // ------------------------------------------------------------------ orders and keys (D-12)

        private static bool Solid(GameWorld w, long cellX)
        {
            return w.Terrain.IsSolid(cellX, FloorCell);
        }

        [Test]
        public void PausedOrdersGoOnHalfASecondAfterTheKeyWhenStillNear()
        {
            GameWorld w = Hall();
            PlayerAgent p = Put(w, 70.0, F);
            Assert.IsTrue(p.EnqueueMine(7300, FloorCell));
            Assert.IsTrue(p.EnqueueMine(7320, FloorCell));
            // 2 s of A: 2.2 m, inside the 3 m.
            Ticks(w, p, -1, 0, 120);
            Assert.IsTrue(p.DirectPaused);
            Assert.AreEqual(2, p.PendingCount, "both orders kept");
            Assert.AreEqual(70.0 - 2.0 * W, p.Motor.X, 0.02);
            Ticks(w, p, 0, 0, 27);
            Assert.IsTrue(p.DirectPaused, "0.45 s after the key: still waiting");
            Assert.IsFalse(p.QueueHeld);
            Ticks(w, p, 0, 0, 6);
            Assert.IsFalse(p.DirectPaused, "0.55 s after the key: going on");
            bool done = false;
            for (int i = 0; i < 1800 && !done; i++)
            {
                Tick(w, p, 0, 0);
                done = !Solid(w, 7300) && !Solid(w, 7320);
            }
            Assert.IsTrue(done, "both cells are mined; fail key " + p.LastFailKey);
        }

        [Test]
        public void OrdersLeftFarBehindWaitInsteadOfPullingTheMinerBack()
        {
            GameWorld w = Hall();
            PlayerAgent p = Put(w, 70.0, F);
            Assert.IsTrue(p.EnqueueMine(7300, FloorCell));
            Assert.IsTrue(p.EnqueueMine(7320, FloorCell));
            // 3.5 s of A: 3.9 m, past the 3 m.
            Ticks(w, p, -1, 0, 210);
            Ticks(w, p, 0, 0, 6);
            double x = p.Motor.X;
            Assert.AreEqual(70.0 - 3.5 * W, x, 0.1 + 0.02);
            Ticks(w, p, 0, 0, 120);
            Assert.IsTrue(p.QueueHeld, "held");
            Assert.AreEqual(2, p.PendingCount, "kept");
            Assert.AreEqual(x, p.Motor.X, 1e-9, "2 s later: has not moved");
            Assert.IsTrue(Solid(w, 7300) && Solid(w, 7320));
        }

        [Test]
        public void ANewMineOrderWhileOrdersAreHeldStartsAtOnceAndTheOldOnesFollow()
        {
            GameWorld w = Hall();
            PlayerAgent p = Put(w, 74.0, F);
            Assert.IsTrue(p.EnqueueMine(7300, FloorCell));
            Assert.IsTrue(p.EnqueueMine(7320, FloorCell));
            // 3.5 s of D: 3.9 m away from the two places, past the 3 m. Then the key is up for 2 s.
            Ticks(w, p, 1, 0, 210);
            Ticks(w, p, 0, 0, 120);
            Assert.IsTrue(p.QueueHeld, "setup: held");
            // A click on the floor at x = 70.40, beyond the two held places.
            p.SetMoveInput(0, 0);
            Assert.IsTrue(p.EnqueueMine(7040, FloorCell));
            Assert.AreEqual(3, p.PendingCount);
            int first = -1;
            int second = -1;
            int third = -1;
            for (int i = 0; i < 3600 && third < 0; i++)
            {
                Tick(w, p, 0, 0);
                if (first < 0 && !Solid(w, 7040))
                {
                    first = i;
                    Assert.IsTrue(Solid(w, 7300) && Solid(w, 7320), "the place just clicked is mined before the held ones");
                }
                if (second < 0 && !Solid(w, 7300))
                {
                    second = i;
                }
                if (third < 0 && !Solid(w, 7320))
                {
                    third = i;
                }
                if (i == 30)
                {
                    Assert.IsFalse(p.QueueHeld, "0.5 s after the click the queue is no longer held (held " + p.QueueHeld + ", paused " + p.DirectPaused + ", pending " + p.PendingCount + ")");
                    Assert.Less(p.Motor.X, 74.0 + 3.5 * W - 0.3, "and the miner is on its way");
                }
            }
            Assert.IsTrue(first >= 0, "the clicked cell was mined; fail key " + p.LastFailKey);
            Assert.IsTrue(first < 900, "within 15 s: 7.5 m of walking and one strike");
            Assert.IsTrue(second > first && third > second, "then the held orders, in their old order (" + first + ", " + second + ", " + third + ")");
        }

        [Test]
        public void AnOrderGivenWhileAKeyIsDownStartsWhenTheKeyComesUp()
        {
            GameWorld w = Hall();
            PlayerAgent p = Put(w, 66.0, F);
            Ticks(w, p, 1, 0, 30);
            Assert.IsTrue(p.EnqueueMine(7300, FloorCell));
            double x = p.Motor.X;
            Ticks(w, p, 1, 0, 30);
            Assert.AreEqual(x + 0.5 * W, p.Motor.X, 0.01, "the key wins while it is down");
            Assert.AreEqual(1, p.PendingCount);
            Assert.IsTrue(Solid(w, 7300));
            Tick(w, p, 0, 0);
            Tick(w, p, 0, 0);
            Assert.IsFalse(p.DirectPaused, "no half second: it starts in the frame the key comes up");
            Assert.IsTrue(p.Current != null, "the order is being carried out (pending " + p.PendingCount + ", fail key " + p.LastFailKey + ", x " + p.Motor.X + ")");
            bool done = false;
            for (int i = 0; i < 1200 && !done; i++)
            {
                Tick(w, p, 0, 0);
                done = !Solid(w, 7300);
            }
            Assert.IsTrue(done);
        }

        // ------------------------------------------------------------------ strike lock (IC-2)

        [Test]
        public void CuttingASwingAfterItsImpactDoesNotBringTheNextStrikeEarlier()
        {
            GameWorld w = Hall();
            PlayerAgent p = Put(w, 70.0, F);
            Assert.IsTrue(p.EnqueueMine(7030, FloorCell));
            double began = -1.0;
            for (int i = 0; i < 600 && began < 0.0; i++)
            {
                double before = w.Clock.SimTime;
                Tick(w, p, 0, 0);
                if (p.IsSwinging)
                {
                    began = before;
                }
            }
            Assert.IsTrue(began >= 0.0, "setup: a swing started; fail key " + p.LastFailKey);
            double swing = p.SwingDuration;
            for (int i = 0; i < 600 && !p.ImpactDone; i++)
            {
                Tick(w, p, 0, 0);
            }
            Assert.IsTrue(p.IsSwinging && p.ImpactDone, "setup: after the impact, before the end");
            Assert.IsFalse(Solid(w, 7030), "setup: the cell is gone");
            double x = p.Motor.X;
            Tick(w, p, -1, 0);
            Assert.IsFalse(p.IsSwinging, "the follow-through is dropped");
            Assert.AreEqual(x - W * Dt, p.Motor.X, 1e-4, "and the miner moves in the same frame");
            p.SetMoveInput(0, 0);
            Assert.IsTrue(p.EnqueueMine(7040, FloorCell));
            double next = -1.0;
            for (int i = 0; i < 900 && next < 0.0; i++)
            {
                Tick(w, p, 0, 0);
                if (p.IsSwinging)
                {
                    next = w.Clock.SimTime;
                }
            }
            Assert.IsTrue(next >= 0.0, "the next swing started; fail key " + p.LastFailKey);
            // began is the start of the tick the first swing began in, next the end of the tick the second one began in.
            Assert.GreaterOrEqual(next - began, swing - 1e-6, "strike starts are a full swing apart");
        }

        // ------------------------------------------------------------------ hop debt over two full jumps

        private static void ThreeJumpsInARow(GameWorld w, PlayerAgent p)
        {
            Tick(w, p, 1, 1);
            Assert.AreEqual(1, p.Motor.Takeoffs);
            // Each next press is in the buffer when the feet come down.
            UntilLanded(w, p, 1, 1, 2);
            Assert.AreEqual(2, p.Motor.Takeoffs, "the second jump starts on landing");
            Assert.IsTrue(p.Motor.Jump.P.Full, "second: full");
            Assert.AreEqual(R, p.Motor.Jump.P.DebtAtTakeoff, 1e-5, "one jump owed at the second take-off");
            Assert.AreEqual(p.Motor.LandAt, p.Motor.TakeoffAt, 1e-6, "at the instant of the landing");
            UntilLanded(w, p, 2, 1, 3);
            Assert.AreEqual(3, p.Motor.Takeoffs);
            Assert.AreEqual(64.0 + 2.0, p.Motor.Jump.StartX, 1e-5, "two full jumps: 4.0 m");
            Assert.IsFalse(p.Motor.Jump.P.Full, "third: a hop");
            Assert.AreEqual(2.0 * R, p.Motor.Jump.P.DebtAtTakeoff, 2e-5, "two jumps owed at the third take-off");
            UntilLanded(w, p, 3, 0, 3);
        }

        [Test]
        public void TwoFullJumpsThenAHopAndTheDebtIsWhatTheRuleSays()
        {
            GameWorld w = Hall();
            PlayerAgent p = Put(w, 62.0, F);
            double t0 = w.Clock.SimTime;
            ThreeJumpsInARow(w, p);
            Assert.AreEqual(62.0 + 4.0 + W * T, p.Motor.Jump.LandX, 2e-5, "2.0 + 2.0 + 0.7098628 m");
            Assert.AreEqual(t0 + 3.0 * T, p.Motor.LandAt, 1e-5, "three flights back to back");
            // A hop pays for its own flight time: 2 R - T = 5.8241934 s.
            Assert.AreEqual(2.0 * R - T, p.Motor.LandDebt, 3e-5);
            Assert.AreEqual(5.8241934, 2.0 * R - T, 1e-5, "hand value");
            // Average speed so far: 4.7098628 m in 1.9166297 s = 2.457 m/s; the excess over 1.3 w is exactly 0.3 w x debt.
            double excess = (p.Motor.Jump.LandX - 62.0) - 1.3 * W * (p.Motor.LandAt - t0);
            Assert.AreEqual(0.3 * W * p.Motor.LandDebt, excess, 1e-4, "the bound x <= 1.3 w t + 0.3 w D holds with equality");
        }

        [Test]
        public void AfterThreeJumpsStandingBringsTheFullJumpBackOnTime()
        {
            // Debt 2 R - T; a full jump needs debt <= R. Standing pays 1.3 / 0.3 per second: (R - T) x 0.3 / 1.3 = 0.5983059 s.
            Assert.AreEqual(0.5983059, (R - T) * 0.3 / 1.3, 1e-6, "hand value");
            int[] waitMs = { 590, 607 };
            for (int k = 0; k < 2; k++)
            {
                GameWorld w = Hall();
                PlayerAgent p = Put(w, 62.0, F);
                ThreeJumpsInARow(w, p);
                double landed = p.Motor.LandAt;
                // Stand until waitMs after the landing, then press.
                for (int i = 0; i < 5000 && w.Clock.SimTime < landed + waitMs[k] * 0.001 - 1e-9; i++)
                {
                    Tick(w, p, 0, 0, Ms);
                }
                Tick(w, p, 0, 4, Ms);
                Assert.AreEqual(4, p.Motor.Takeoffs, "press " + waitMs[k] + " ms after the third landing");
                Assert.AreEqual(k == 1, p.Motor.Jump.P.Full, "full only after 598 ms; pressed at " + (p.Motor.TakeoffAt - landed));
            }
        }

        // ------------------------------------------------------------------ save and load in mid-jump

        [Test]
        public void ASaveInMidJumpLoadsStandingOnTheTakeoffNodeWithoutDebt()
        {
            GameWorld a = Hall();
            PlayerAgent p = Put(a, 62.0, F);
            Tick(a, p, 1, 1);
            Ticks(a, p, 1, 0, 14);
            Assert.AreEqual(MotorMode.Jumping, p.Motor.Mode, "setup: in the air");
            Assert.Greater(p.Motor.Y, F + 0.4, "setup: near the top");
            Assert.Greater(p.Motor.X, 62.7);
            string json = JsonUtility.ToJson(SaveSystem.Capture(a, new SettingsSave()));
            GameWorld b = TestWorlds.NewWithoutCaves(9090);
            SaveSystem.Apply(b, JsonUtility.FromJson<SaveData>(json));
            PlayerAgent q = b.Player;
            Assert.AreEqual(MotorMode.Idle, q.Motor.Mode, "not in the air after a load");
            Assert.AreEqual(62.0, q.Motor.X, 1e-9, "on the node it took off from");
            Assert.AreEqual(F, q.Motor.Y, 1e-9);
            Assert.AreEqual(0.0, q.Motor.LandDebt, 1e-12);
            Assert.AreEqual(0, q.Motor.Takeoffs);
            Assert.IsFalse(q.Motor.Crouching);
            Ticks(b, q, 0, 0, 60);
            Assert.AreEqual(62.0, q.Motor.X, 1e-9, "stands: no fall, no walk");
            Assert.AreEqual(F, q.Motor.Y, 1e-9);
            Assert.AreEqual(0, q.Motor.Takeoffs, "the press saved in mid-air does not jump again");
            Tick(b, q, 1, 1);
            Assert.AreEqual(JumpTry.Started, q.Motor.LastJumpTry);
            Assert.IsTrue(q.Motor.Jump.P.Full);
            UntilLanded(b, q, 1, 1, 0);
            Assert.AreEqual(64.0, q.Motor.Jump.LandX, 1e-6);
            // The world that was saved flies on as if nothing had happened.
            UntilLanded(a, p, 1, 1, 0);
            Assert.AreEqual(64.0, p.Motor.Jump.LandX, 1e-6);
        }

        [Test]
        public void TheSaveDoesNotCarryJumpState()
        {
            GameWorld a = Hall();
            PlayerAgent p = Put(a, 62.0, F);
            string idle = JsonUtility.ToJson(SaveSystem.Capture(a, new SettingsSave()).player);
            Tick(a, p, 0, 1);
            Ticks(a, p, 0, 0, 14);
            Assert.AreEqual(MotorMode.Jumping, p.Motor.Mode, "setup: in the air (a jump on the spot)");
            SaveData d = SaveSystem.Capture(a, new SettingsSave());
            Assert.AreEqual(p.Motor.Nx, d.player.nx);
            Assert.AreEqual(p.Motor.Ny, d.player.ny);
            Assert.AreEqual((int)Math.Round(F / 0.1), d.player.ny, "the take-off row, not the row of the body in the air");
            string air = JsonUtility.ToJson(d.player);
            Assert.AreEqual(KeysOf(idle), KeysOf(air), "same fields as a save on the ground");
        }

        private static string KeysOf(string json)
        {
            // Field names only, in order: every "name": of the text.
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int i = 0;
            while (i < json.Length)
            {
                int q = json.IndexOf('"', i);
                if (q < 0)
                { break; }
                int e = json.IndexOf('"', q + 1);
                if (e < 0)
                { break; }
                if (e + 1 < json.Length && json[e + 1] == ':')
                {
                    sb.Append(json, q + 1, e - q - 1).Append(',');
                }
                i = e + 1;
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ workers (D-16)

        [Test]
        public void WorkersWalkAtTheirOwnSpeedUpToHalfABackpack()
        {
            GameWorld w = Hall();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 65.0, F);
            double[] ratio = { 0.0, 0.25, 0.5, 0.75, 1.0 };
            double[] mul = { 1.0, 1.0, 1.0, 0.9, 0.8 };
            for (int k = 0; k < ratio.Length; k++)
            {
                a.Backpack.MassGrams = (long)Math.Round(a.Backpack.CapacityGrams * ratio[k]);
                Assert.AreEqual(mul[k], a.LoadMul, 1e-12, "multiplier at " + ratio[k]);
                // Workers are not slowed by their load in this wave (DECISIONS 12-06, deviation from design D-16 / spec
                // 7.3): the x0.8 walk stretched the crew's round trips and broke NothingStallsInALongRunWithCaves. The
                // multiplier itself (jump physics) still follows the table; only the walking and climbing speeds stay.
                Assert.IsTrue(a.EffectiveWalk == a.WalkSpeed, "a worker walks at its own speed at " + ratio[k]);
                Assert.IsTrue(a.EffectiveClimb == a.ClimbSpeed, "a worker climbs at its own speed at " + ratio[k]);
                // The miner the player drives keeps the rule: 1.0 up to half a backpack, 0.9 at 75 %, 0.8 when full.
                PlayerAgent me = w.Player;
                me.Backpack.MassGrams = (long)Math.Round(me.Backpack.CapacityGrams * ratio[k]);
                Assert.AreEqual(me.WalkSpeed * mul[k], me.EffectiveWalk, 1e-6, "my miner's walking speed at " + ratio[k]);
                Assert.AreEqual(me.ClimbSpeed * mul[k], me.EffectiveClimb, 1e-6, "my miner's climbing speed at " + ratio[k]);
            }
        }

        private static GameWorld CrewWorld(out List<WorkerAgent> crew)
        {
            GameWorld w = TestWorlds.NewWithoutCaves(5151);
            DebugWorldTools.BuildTestMine(w, 40.0, 2, true);
            crew = new List<WorkerAgent>();
            for (int i = 0; i < 16; i++)
            {
                int level = i % 2 + 1;
                double side = (i % 4 < 2) ? 1.0 : -1.0;
                crew.Add(DebugWorldTools.SpawnWorker(w, 40.0 + side * (3.0 + i * 1.1), -level * 6.0));
            }
            return w;
        }

        [Test]
        public void WorkerTrajectoriesDoNotDependOnWhatMyMinerDoesWithTheKeys()
        {
            // Same seed twice. In one world my miner stands still; in the other it walks, jumps, hops and brushes the lane
            // rim at the far end of the upper gallery. Every worker must be at the same place in the same mode on every tick.
            List<WorkerAgent> crewA;
            List<WorkerAgent> crewB;
            GameWorld a = CrewWorld(out crewA);
            GameWorld b = CrewWorld(out crewB);
            PlayerAgent pa = Put(a, 20.0, -6.0);
            PlayerAgent pb = Put(b, 20.0, -6.0);
            double moved = 0.0;
            int modes = 0;
            int serial = 0;
            for (int i = 0; i < 2400; i++)
            {
                int phase = (i / 90) % 4;
                int dir = phase == 0 ? 1 : (phase == 2 ? -1 : 0);
                if (i % 37 == 0)
                {
                    serial++;
                }
                Tick(a, pa, 0, 0);
                Tick(b, pb, dir, (i % 37) < 6 ? serial : 0);
                for (int k = 0; k < crewA.Count; k++)
                {
                    AgentMotor ma = crewA[k].Motor;
                    AgentMotor mb = crewB[k].Motor;
                    if (ma.X != mb.X || ma.Y != mb.Y || ma.Mode != mb.Mode || crewA[k].State != crewB[k].State)
                    {
                        Assert.Fail("worker " + k + " differs at tick " + i + ": " + ma.X + "," + ma.Y + " " + ma.Mode + " " + crewA[k].State + " vs " + mb.X + "," + mb.Y + " " + mb.Mode + " " + crewB[k].State);
                    }
                    if (ma.Mode != MotorMode.Idle)
                    {
                        modes++;
                    }
                }
            }
            for (int k = 0; k < crewA.Count; k++)
            {
                moved += crewA[k].Motor.DistanceTravelled;
                Assert.AreEqual(0, crewB[k].Motor.Takeoffs, "workers do not jump (WP5)");
                Assert.IsFalse(crewB[k].Motor.DriveActive);
                Assert.IsFalse(crewB[k].Motor.HasSegment);
                Assert.AreEqual(0, crewB[k].Motor.LastJumpTrySerial);
            }
            Assert.Greater(pb.Motor.Takeoffs, 5, "setup: my miner did jump");
            Assert.Greater(pb.Motor.DistanceTravelled, 10.0, "setup: and walk");
            Assert.Greater(moved, 20.0, "setup: the crew was really moving (" + moved + " m, " + modes + " moving worker-ticks)");
        }
    }
}
