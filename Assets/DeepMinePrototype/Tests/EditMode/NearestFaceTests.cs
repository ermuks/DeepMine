using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>A click on buried ground goes to the nearest open face; the follow view leans toward the pointer.</summary>
    public class NearestFaceTests
    {
        private const long PocketX = 1000;
        private const long PocketY = -3000;
        private const int PocketSide = 20;

        /// <summary>Solid ground 30 m down with one 20 cm pocket of air in it.</summary>
        private static GameWorld PocketWorld()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(77);
            for (int j = 0; j < PocketSide; j++)
            {
                for (int i = 0; i < PocketSide; i++)
                {
                    w.Terrain.RemoveCell(PocketX + i, PocketY + j);
                }
            }
            return w;
        }

        [Test]
        public void WalkingTowardOpenSpaceStopsAtTheFace()
        {
            GameWorld w = PocketWorld();
            long ex;
            long ey;
            // One metre to the left of the pocket, level with its middle: the way is a straight row of cells.
            bool found = TerrainQuery.FaceToward(w.Terrain, PocketX - 100, PocketY + 10, PocketX + 10, PocketY + 10, out ex, out ey);
            Assert.IsTrue(found);
            Assert.AreEqual(PocketX - 1, ex, "the last solid cell before the pocket");
            Assert.AreEqual(PocketY + 10, ey);
        }

        [Test]
        public void BuriedCellFindsTheNearestFace()
        {
            GameWorld w = PocketWorld();
            long x = PocketX - 100;
            long y = PocketY + 10;
            long ex;
            long ey;
            Assert.IsFalse(TerrainQuery.FindNearestExposed(w.Terrain, x, y, 8, out ex, out ey), "nothing open within 8 cells: the old rule refused here");
            Assert.IsTrue(TerrainQuery.FindNearestFace(w.Terrain, x, y, TerrainQuery.FaceRadius, TerrainQuery.FaceStride, out ex, out ey));
            Assert.IsTrue(TerrainQuery.IsExposed(w.Terrain, ex, ey), "the answer is a solid cell with an open side");
            // The pocket's left wall is 99 cells away; the coarse search may land up to one stride off the nearest cell.
            long dx = ex - x;
            long dy = ey - y;
            Assert.LessOrEqual(dx * dx + dy * dy, (99 + TerrainQuery.FaceStride) * (99 + TerrainQuery.FaceStride));
            Assert.GreaterOrEqual(ex, PocketX - 1 - TerrainQuery.FaceStride);
        }

        [Test]
        public void NoOpenSpaceInReachIsNotFound()
        {
            GameWorld w = PocketWorld();
            long ex;
            long ey;
            Assert.IsFalse(TerrainQuery.FindNearestFace(w.Terrain, PocketX - 100, PocketY + 10, 40, TerrainQuery.FaceStride, out ex, out ey), "the pocket is 99 cells away, the search 40");
            Assert.IsFalse(TerrainQuery.FaceToward(w.Terrain, PocketX - 100, PocketY + 10, PocketX - 50, PocketY + 10, out ex, out ey), "solid all the way");
        }

        [Test]
        public void PointerLeanIsZeroAtTheCentreAndBoundedAtTheEdges()
        {
            Assert.AreEqual(0.0, CameraController.PointerLean(960.0, 1920.0, 0.06), 1e-9);
            // Right edge: 1920 px * 0.06 = 115.2 px. Half way to it: 57.6 px.
            Assert.AreEqual(115.2, CameraController.PointerLean(1920.0, 1920.0, 0.06), 1e-9);
            Assert.AreEqual(57.6, CameraController.PointerLean(1440.0, 1920.0, 0.06), 1e-9);
            Assert.AreEqual(-115.2, CameraController.PointerLean(0.0, 1920.0, 0.06), 1e-9);
            Assert.AreEqual(115.2, CameraController.PointerLean(5000.0, 1920.0, 0.06), 1e-9, "outside the window it is held at the edge value");
            Assert.AreEqual(0.0, CameraController.PointerLean(10.0, 0.0, 0.06), 1e-9);
        }

        [Test]
        public void EveryZoomLevelIsAWholeMultipleOrAWholeDivisor()
        {
            float[] levels = TestWorlds.New().Defs.Balance.zoomPixelsPerCell;
            Assert.Greater(levels.Length, 1);
            for (int i = 0; i < levels.Length; i++)
            {
                float whole = levels[i] >= 1f ? levels[i] : 1f / levels[i];
                Assert.AreEqual(UnityEngine.Mathf.Round(whole), whole, 0f, "level " + i + " = " + levels[i]);
                if (i > 0)
                {
                    Assert.Less(levels[i], levels[i - 1], "closest first");
                }
            }
        }

        [Test]
        public void WheelZoomEasesOut()
        {
            Assert.AreEqual(1f, CameraController.ZoomEase(1f, 0.5f, 0f), 1e-6f);
            Assert.AreEqual(0.5f, CameraController.ZoomEase(1f, 0.5f, 1f), 1e-6f);
            // Half the time: e = 1 - 0.5^3 = 0.875, so 0.5^0.875 = 0.5453 (most of the way already).
            Assert.AreEqual(0.5453f, CameraController.ZoomEase(1f, 0.5f, 0.5f), 1e-4f);
            Assert.AreEqual(4f, CameraController.ZoomEase(2f, 4f, 2f), 1e-6f, "past the end it stays at the level");
        }
    }
}
