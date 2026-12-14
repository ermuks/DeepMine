using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// The climbing frame stands in all open space below the surface: nobody puts it up, nothing is stored or paid, and
    /// a lift's lane is left clear.
    /// </summary>
    public class FrameEverywhereTests
    {
        [Test]
        public void DugSpaceIsFrameAndRockAndSkyAreNot()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7);
            Assert.IsFalse(w.InFrame(400, -40), "solid rock");
            DebugWorldTools.Carve(w, 39.0, -6.0, 42.0, -3.0);
            Assert.IsTrue(w.InFrame(400, -40), "dug space");
            Assert.IsTrue(w.FrameHoldAt(400, -43), "a lattice column (x = 40.0 m)");
            Assert.IsTrue(w.FrameHoldAt(403, -40), "a lattice row (y = -4.0 m)");
            Assert.IsFalse(w.FrameHoldAt(403, -43), "between the bars");
            Assert.IsTrue(w.Nav.IsHoldCell(400, -43));
            Assert.IsFalse(w.InFrame(400, 20), "the sky");
            Assert.IsFalse(w.Nav.IsHoldCell(400, 16), "no bars above the surface");
        }

        [Test]
        public void DugSpaceIsHeldBetweenTheBars()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7);
            DebugWorldTools.Carve(w, 37.0, -8.0, 44.0, -2.0);
            int nx;
            int ny;
            w.Nav.NodeOfFoot(40.3, -5.3, out nx, out ny);
            Assert.IsFalse(w.FrameHoldAt(nx, ny), "setup: between the bars");
            Assert.IsFalse(w.Nav.HasGround(nx, ny), "setup: mid-air");
            Assert.AreNotEqual(NavFlags.None, w.Nav.Flags(nx, ny) & NavFlags.Wall, "held by the back wall alone");
            Assert.IsTrue(w.Nav.IsValidNode(nx, ny), "the back wall is climbed anywhere");
        }

        [Test]
        public void MyMinerCrossesAPitStraightOnTheWall()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7);
            // A room 3 m tall with a pit 4 m wide and 8 m deep in its floor at y = -6.0 m (no crossbar on that row).
            DebugWorldTools.Carve(w, 30.0, -6.0, 40.0, -3.0);
            DebugWorldTools.Carve(w, 33.0, -14.0, 37.0, -6.0);
            TestWorlds.PlaceAt(w, w.Player, 31.0, -6.0);
            Assert.Greater(w.Player.Motor.Y, -6.1, "setup: on the floor");
            w.Player.IssueMove(w, 39.0, -6.0);
            double lo = w.Player.Motor.Y;
            double hi = w.Player.Motor.Y;
            bool ok = TestWorlds.RunUntil(w, () =>
            {
                lo = System.Math.Min(lo, w.Player.Motor.Y);
                hi = System.Math.Max(hi, w.Player.Motor.Y);
                return w.Player.Motor.X > 38.8 && w.Player.Motor.Y < -5.9;
            }, 60f);
            Assert.IsTrue(ok, "got across: at " + w.Player.Motor.X.ToString("0.0") + ", " + w.Player.Motor.Y.ToString("0.0"));
            Assert.Greater(lo, -6.3, "did not go down into the pit");
            Assert.Less(hi, -5.8, "did not go up to a crossbar either");
        }

        [Test]
        public void MyMinerClimbsOutOfAShaftNobodyPreparedFor()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7);
            // 8 m straight down, 1.2 m wide: without the frame nobody gets out of it.
            DebugWorldTools.Carve(w, 40.0, -8.0, 41.2, 0.0);
            TestWorlds.PlaceAt(w, w.Player, 40.6, -8.0);
            Assert.Less(w.Player.Motor.Y, -7.5, "setup: at the bottom");
            w.Player.IssueMove(w, 44.0, 0.0);
            bool ok = TestWorlds.RunUntil(w, () => w.Player.Motor.Y > -0.05 && w.Player.Motor.X > 43.0, 120f);
            Assert.IsTrue(ok, "came out and walked on: at " + w.Player.Motor.X.ToString("0.0") + ", " + w.Player.Motor.Y.ToString("0.0"));
        }

        /// <summary>Down is a fall: my miner walks to the pit's edge and drops to its floor, never climbing down the wall.</summary>
        [Test]
        public void MyMinerDropsIntoAPitInsteadOfClimbingDown()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7);
            DebugWorldTools.Carve(w, 30.0, -6.0, 40.0, -3.0);
            DebugWorldTools.Carve(w, 33.0, -14.0, 37.0, -6.0);
            TestWorlds.PlaceAt(w, w.Player, 31.0, -6.0);
            w.Player.IssueMove(w, 35.0, -14.0);
            double prevY = w.Player.Motor.Y;
            double climbedDown = 0.0;
            bool fell = false;
            bool ok = TestWorlds.RunUntil(w, () =>
            {
                AgentMotor m = w.Player.Motor;
                if (m.Mode == MotorMode.Falling)
                {
                    fell = true;
                }
                else if (m.CurrentKind == StepKind.Climb && m.Y < prevY)
                {
                    climbedDown += prevY - m.Y;
                }
                prevY = m.Y;
                return m.Y < -13.9 && m.Mode == MotorMode.Idle;
            }, 30f);
            Assert.IsTrue(ok, "reached the pit's floor: at " + w.Player.Motor.X.ToString("0.0") + ", " + w.Player.Motor.Y.ToString("0.0"));
            Assert.IsTrue(fell, "went down by falling");
            Assert.Less(climbedDown, 0.05, "climbed down nowhere");
        }

        [Test]
        public void ASaveWithBoughtFrameGetsItsMoneyBack()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7);
            SaveData d = SaveSystem.Capture(w, null);
            FootingSave f = new FootingSave();
            f.cx = 12;
            f.cy = -1;
            f.rows = new int[32];
            f.rows[3] = 0x0F;
            f.rows[4] = unchecked((int)0x80000001u);
            d.footing = new List<FootingSave> { f };
            GameWorld again = TestWorlds.NewWithoutCaves(7);
            System.Numerics.BigInteger before = System.Numerics.BigInteger.Parse(d.wallet);
            SaveSystem.Apply(again, d);
            Assert.AreEqual(before + 600, again.Wallet.BalanceCents, "six cells at $1.00");
            SaveData second = SaveSystem.Capture(again, null);
            Assert.IsTrue(second.footing == null || second.footing.Count == 0, "nothing of it is written again");
        }
    }
}
