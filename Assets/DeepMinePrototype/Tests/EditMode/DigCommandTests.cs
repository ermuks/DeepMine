using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>Left-click dig command, screen-edge scrolling and the darkness that hides ground far from open space.</summary>
    public class DigCommandTests
    {
        [Test]
        public void OneDigCommandKeepsStrikingTheGroundAroundTheClick()
        {
            GameWorld w = TestWorlds.New(6161);
            PlayerAgent p = w.Player;
            double clickX = p.Motor.X + 2.0;
            double clickY = -0.03;
            long cx = DMath.CellOfMeters(clickX);
            long cy = DMath.CellOfMeters(clickY);
            int half = DigTargeting.HalfCells(w);
            List<long> struck = new List<long>();
            w.Struck += (a, shape, r) =>
            {
                if (a == p && r.Removed > 0)
                {
                    struck.Add(shape.CenterX);
                    struck.Add(shape.CenterY);
                }
            };
            double startX = p.Motor.X;
            p.IssueDig(w, clickX, clickY);
            TestWorlds.Run(w, 20f);
            Assert.GreaterOrEqual(p.SwingsExecuted, 6, "one click, many swings");
            Assert.GreaterOrEqual(struck.Count / 2, 6);
            Assert.IsNotNull(p.Current, "still digging: the area is far from cleared with a 1 cm pickaxe");
            Assert.AreEqual(PlayerCommandType.Dig, p.Current.Type);
            Assert.Greater(p.Motor.X, startX + 0.8, "walked over to the clicked spot");
            for (int i = 0; i < struck.Count; i += 2)
            {
                // The impact lands on the first solid cell along the aim line: at most 2 cells from the chosen one.
                Assert.LessOrEqual(System.Math.Abs(struck[i] - cx), half + 2, "inside the dig square (x)");
                Assert.LessOrEqual(System.Math.Abs(struck[i + 1] - cy), half + 2, "inside the dig square (y)");
            }
            // Nearest to the click first: the clicked cell itself is the first to go.
            Assert.LessOrEqual(System.Math.Abs(struck[0] - cx), 6, "the first strike lands at the click, not at the edge of the area");
            Assert.LessOrEqual(System.Math.Abs(struck[1] - cy), 6);
            Assert.IsFalse(w.Terrain.IsSolid(cx, cy));
        }

        [Test]
        public void ANewCommandReplacesTheDig()
        {
            GameWorld w = TestWorlds.New(6262);
            PlayerAgent p = w.Player;
            p.IssueDig(w, p.Motor.X + 1.0, -0.03);
            TestWorlds.Run(w, 6f);
            Assert.Greater(p.SwingsExecuted, 0);
            p.CancelAll(w);
            TestWorlds.Run(w, 2f);
            long swings = p.SwingsExecuted;
            TestWorlds.Run(w, 5f);
            Assert.AreEqual(swings, p.SwingsExecuted, "cancelled: no more swings");
            Assert.IsNull(p.Current);
        }

        [Test]
        public void TheDigEndsWhenTheAreaIsCleared()
        {
            GameWorld w = TestWorlds.New(6363);
            PlayerAgent p = w.Player;
            p.RangeLevel = 9;
            p.Backpack.CapacityGrams = long.MaxValue / 4;
            double clickX = p.Motor.X + 1.5;
            long cx = DMath.CellOfMeters(clickX);
            p.IssueDig(w, clickX, -0.03);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Current == null && p.Queue.Count == 0, 120f), "the command ends by itself");
            Assert.Greater(p.SwingsExecuted, 0);
            List<DigTargeting.Candidate> left = new List<DigTargeting.Candidate>();
            bool anySolid;
            bool anyTooHard;
            DigTargeting.Scan(w, cx, DMath.CellOfMeters(-0.03), DigTargeting.HalfCells(w), p.Power, left, out anySolid, out anyTooHard);
            long swings = p.SwingsExecuted;
            TestWorlds.Run(w, 4f);
            Assert.AreEqual(swings, p.SwingsExecuted, "finished: no more swings");
            if (left.Count > 0)
            {
                // Whatever is left could not be reached from any standing spot.
                long sx;
                long sy;
                Assert.IsFalse(DigTargeting.FirstStrikeable(w, p.Motor.X, p.Motor.Y, p.Power, left, out sx, out sy));
            }
        }

        [Test]
        public void ScanFindsOnlyExposedBreakableCells()
        {
            GameWorld w = TestWorlds.New(6464);
            List<DigTargeting.Candidate> list = new List<DigTargeting.Candidate>();
            bool anySolid;
            bool anyTooHard;
            int half = DigTargeting.HalfCells(w);
            // Away from the camp, on the surface: the top row of the ground is exposed.
            long cx = 4000;
            DigTargeting.Scan(w, cx, -1, half, 99, list, out anySolid, out anyTooHard);
            Assert.IsTrue(anySolid);
            Assert.AreEqual(half * 2 + 1, list.Count, "one exposed cell per column: the surface row");
            Assert.AreEqual(cx, list[0].X, "nearest to the click first");
            Assert.AreEqual(-1, list[0].Y);
            for (int i = 1; i < list.Count; i++)
            {
                Assert.GreaterOrEqual(list[i].D2, list[i - 1].D2);
                Assert.AreEqual(-1, list[i].Y);
            }
            // Deep inside untouched rock: solid, but nothing exposed.
            DigTargeting.Scan(w, cx, -600, half, 99, list, out anySolid, out anyTooHard);
            Assert.IsTrue(anySolid);
            Assert.AreEqual(0, list.Count);
            // No power at all: exposed cells exist but all are too hard.
            DigTargeting.Scan(w, cx, -1, half, -1, list, out anySolid, out anyTooHard);
            Assert.AreEqual(0, list.Count);
            Assert.IsTrue(anyTooHard);
            // Up in the air: nothing.
            DigTargeting.Scan(w, cx, 300, half, 99, list, out anySolid, out anyTooHard);
            Assert.IsFalse(anySolid);
            Assert.AreEqual(0, list.Count);
        }

        [Test]
        public void DiggingTowardGroundThatIsNotExposedTunnelsInInsteadOfFailing()
        {
            GameWorld w = TestWorlds.New(6565);
            PlayerAgent p = w.Player;
            p.RangeLevel = 4;
            p.Backpack.CapacityGrams = long.MaxValue / 4;
            int failures = 0;
            p.CommandFailed += c => failures++;
            double clickX = p.Motor.X + 6.0;
            double clickY = -1.5;
            long cx = DMath.CellOfMeters(clickX);
            long cy = DMath.CellOfMeters(clickY);
            List<DigTargeting.Candidate> list = new List<DigTargeting.Candidate>();
            bool anySolid;
            bool anyTooHard;
            DigTargeting.Scan(w, cx, cy, DigTargeting.HalfCells(w), p.Power, list, out anySolid, out anyTooHard);
            Assert.IsTrue(anySolid);
            Assert.AreEqual(0, list.Count, "nothing of the clicked area is exposed");
            p.IssueDig(w, clickX, clickY);
            bool reached = TestWorlds.RunUntil(w, () => !w.Terrain.IsSolid(cx, cy), 600f, 1f / 30f);
            UnityEngine.Debug.Log("[DeepMine][DigTest] tunnel: swings " + p.SwingsExecuted + " player " + p.Motor.X.ToString("0.00") + "," + p.Motor.Y.ToString("0.00") +
                " sim " + w.Clock.SimTime.ToString("0") + " s, reached " + reached);
            Assert.AreEqual(0, failures, "no \"unreachable\" message");
            Assert.IsTrue(reached, "dug its own way down to the clicked spot");
            Assert.Less(p.Motor.Y, -0.5, "the character went down its own tunnel");
        }

        [Test]
        public void ThinWallsAndLooseBitsAreSweptAway()
        {
            GameWorld w = TestWorlds.New(6666);
            // Two rooms with a 2 cm wall between them.
            DebugWorldTools.Carve(w, 40.0, -1.0, 40.5, -0.5);
            DebugWorldTools.Carve(w, 40.52, -1.0, 41.0, -0.5);
            Assert.IsTrue(w.Terrain.IsSolid(4050, -75));
            int swept = w.Mining.Sweep(4049, -100, 4052, -51, 99, null);
            Assert.AreEqual(2 * 50, swept, "the whole 2 cm wall");
            Assert.IsFalse(w.Terrain.IsSolid(4050, -75));
            Assert.IsFalse(w.Terrain.IsSolid(4051, -52));
            // A 10 x 10 cm block left hanging in the middle of a room.
            DebugWorldTools.Carve(w, 44.0, -1.0, 44.5, -0.7);
            DebugWorldTools.Carve(w, 44.0, -0.6, 44.5, -0.5);
            DebugWorldTools.Carve(w, 44.0, -0.7, 44.2, -0.6);
            DebugWorldTools.Carve(w, 44.3, -0.7, 44.5, -0.6);
            Assert.IsTrue(w.Terrain.IsSolid(4425, -65));
            Assert.AreEqual(0, w.Mining.Sweep(4425, -65, 4425, -65, -1, null), "harder than the tool: stays");
            Assert.AreEqual(100, w.Mining.Sweep(4425, -65, 4425, -65, 99, null), "the loose block");
            Assert.IsFalse(w.Terrain.IsSolid(4425, -65));
            // Plain ground, a room corner and a step are not leftovers.
            Assert.AreEqual(0, w.Mining.Sweep(5000, -1, 5010, -1, 99, null), "flat surface");
            Assert.AreEqual(0, w.Mining.Sweep(4400, -100, 4405, -95, 99, null), "room corner");
            DebugWorldTools.Carve(w, 48.0, -1.0, 48.5, -0.5);
            DebugWorldTools.Carve(w, 48.5, -0.8, 49.0, -0.5);
            Assert.AreEqual(0, w.Mining.Sweep(4845, -85, 4855, -75, 99, null), "a 20 cm step");
            // One strike into flat ground leaves nothing to sweep: exactly the struck cell is gone.
            PlayerAgent p = w.Player;
            long tx = DMath.CellOfMeters(p.Motor.X) + 25;
            long before = w.Terrain.TotalCellsRemoved;
            Assert.IsTrue(p.EnqueueMine(tx, -1));
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(1, w.Terrain.TotalCellsRemoved - before);
        }

        [Test]
        public void EdgeScrollDirectionFollowsThePointer()
        {
            const float W = 1920f;
            const float H = 1080f;
            const float Band = 12f;
            Assert.AreEqual(Vector2.zero, CameraController.EdgeScrollDirection(new Vector2(960f, 540f), W, H, Band));
            Assert.AreEqual(new Vector2(-1f, 0f), CameraController.EdgeScrollDirection(new Vector2(0f, 540f), W, H, Band));
            Assert.AreEqual(new Vector2(1f, 0f), CameraController.EdgeScrollDirection(new Vector2(1919f, 540f), W, H, Band));
            Assert.AreEqual(new Vector2(0f, 1f), CameraController.EdgeScrollDirection(new Vector2(960f, 1079f), W, H, Band));
            Assert.AreEqual(new Vector2(0f, -1f), CameraController.EdgeScrollDirection(new Vector2(960f, 3f), W, H, Band));
            Assert.AreEqual(new Vector2(1f, 1f), CameraController.EdgeScrollDirection(new Vector2(1915f, 1075f), W, H, Band));
            Assert.AreEqual(Vector2.zero, CameraController.EdgeScrollDirection(new Vector2(12f, 1067f), W, H, Band), "just inside the band");
            Assert.AreEqual(new Vector2(-1f, 0f), CameraController.EdgeScrollDirection(new Vector2(-1f, 540f), W, H, Band), "resting on the edge still scrolls");
            Assert.AreEqual(Vector2.zero, CameraController.EdgeScrollDirection(new Vector2(-40f, 540f), W, H, Band), "outside the window: not confined, no scrolling");
            Assert.AreEqual(Vector2.zero, CameraController.EdgeScrollDirection(new Vector2(960f, 1400f), W, H, Band));
            Assert.AreEqual(Vector2.zero, CameraController.EdgeScrollDirection(new Vector2(0f, 0f), W, H, 0f), "band 0 = off");
        }

        [Test]
        public void GroundIsVisibleNearOpenSpaceAndDarkFarFromIt()
        {
            RevealField f = new RevealField(64, 0.35f, 0.9f);
            Assert.AreEqual(4, f.Step);
            int n = 80;
            int[] d = new int[n * n];
            for (int i = 0; i < d.Length; i++)
            {
                d[i] = int.MaxValue / 2;
            }
            // Open space: the top row (the surface) and one dug cell in the middle.
            for (int x = 0; x < n; x++)
            {
                d[(n - 1) * n + x] = 0;
            }
            d[40 * n + 40] = 0;
            f.Distances(d, n, n);
            Assert.AreEqual(0, f.Alpha(d[(n - 1) * n + 5]), "air is never covered");
            Assert.AreEqual(0, f.Alpha(d[(n - 2) * n + 5]), "ground right under the surface is visible");
            Assert.AreEqual(0, f.Alpha(d[(n - 8) * n + 5]), "0.3 m under the surface: still fully visible");
            Assert.AreEqual(255, f.Alpha(d[(n - 30) * n + 5]), "1.2 m from any open space: hidden");
            Assert.AreEqual(0, f.Alpha(d[40 * n + 44]), "next to the dug cell: visible");
            Assert.AreEqual(0, f.Alpha(d[44 * n + 36]), "diagonally near the dug cell: visible");
            Assert.AreEqual(255, f.Alpha(d[10 * n + 5]), "far corner: hidden");
            int mid = f.Alpha(d[40 * n + 40 + 15]);
            Assert.Greater(mid, 0, "0.6 m away: in the fade");
            Assert.Less(mid, 255);
            // Darkness never decreases with distance.
            int last = 0;
            for (int x = 40; x < 75; x++)
            {
                int a = f.Alpha(d[40 * n + x]);
                Assert.GreaterOrEqual(a, last);
                last = a;
            }
            // Straight-line distances are exact in chamfer units; diagonals are within 6 %.
            Assert.AreEqual(5 * RevealField.Unit, d[40 * n + 45]);
            Assert.AreEqual(5 * 4, d[45 * n + 45]);
        }
    }
}
