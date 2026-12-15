using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// The render view (DESIGN.md 3.4): old camera centre to the bit, one result per frame, placement that agrees with the
    /// camera's projection, a zoom anchor without drift, no allocation, late resolves counted.
    /// </summary>
    public class RenderViewTests
    {
        private static readonly float[] Ladder = { 6f, 4f, 3f, 2f, 1.5f, 1f, 0.75f, 0.5f, 0.375f, 0.25f };

        [SetUp]
        public void SetUp()
        {
            RenderView.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            RenderView.Reset();
        }

        [Test]
        public void FastForwardDrawClockDampsBurstsWithoutReversingTime()
        {
            var clock = new RenderView.TravelClock();
            double age = 0, last = 0, variation = 0;
            const float dt = 1f / 60f;
            for (int i = 0; i < 80; i++)
            {
                int ran = (i & 1) == 0 ? 2 : 10;
                double next = clock.Advance(ran, 1.0, dt, 10f);
                double shown = ran + age - next;
                Assert.GreaterOrEqual(shown, 0.0);
                Assert.That(next, Is.InRange(0.0, 10.0));
                if (i > 10) variation += Math.Abs(shown - last);
                age = next;
                last = shown;
            }
            Assert.Less(variation / 69, 3.0, "the raw batches differ by eight ticks");
            Assert.AreEqual(0.0, clock.Advance(1, 1.0, dt, 1f));
            Assert.AreEqual(0.0, clock.Advance(0, 1.0, 0f, 10f));
            Assert.AreEqual(0.0, clock.Advance(10, 1.0, .2f, 10f));
        }

        [Test]
        public void FastForwardLimitsGaitWithoutChangingNormalOrShortSteps()
        {
            const float dt = 1f / 60f;
            var normal = new CharacterViewManager.MotionFrame(dt, 1f, .01f);
            Assert.AreEqual(.53f, normal.GaitStep(.53f));
            foreach (int fps in new[] { 30, 60, 120 })
            {
                var fast = new CharacterViewManager.MotionFrame(1f / fps, 10f, .01f);
                Assert.AreEqual(.02f, fast.GaitStep(.02f));
                Assert.AreEqual(Math.Min(.2f, 9f / fps), fast.GaitStep(1.1f), 1e-6f);
            }
        }

        [Test]
        public void WorkerMotionDampsUnevenStepsAndNeverTrailsAPlacement()
        {
            var fast = new CharacterViewManager.MotionFrame(1f / 60f, 10f, .02f);
            var start = new WorldPoint(1000, -92100);
            var large = new WorldPoint(start.x, start.y + .70);
            var small = new WorldPoint(start.x, start.y + .80);
            WorldPoint first = fast.WorkerRoot(start, large, .70);
            WorldPoint next = fast.WorkerRoot(first, small, .10);
            Assert.Less(first.y, large.y);
            Assert.Greater(next.y, first.y);
            Assert.LessOrEqual(next.y, small.y);
            Assert.Less(Math.Abs((first.y - start.y) - (next.y - first.y)), .40, "raw step difference is 0.60 m");
            Assert.LessOrEqual(first.DistanceTo(large), 12 * .02 + 1e-6);
            var far = new CharacterViewManager.MotionFrame(1f / 60f, 10f, .04f);
            var farStep = new WorldPoint(start.x + 1.2, start.y);
            Assert.LessOrEqual(far.WorkerRoot(start, farStep, 1.2).DistanceTo(farStep), .320001);
            var close = new CharacterViewManager.MotionFrame(1f / 60f, 10f, .0025f);
            Assert.LessOrEqual(close.WorkerRoot(start, large, .70).DistanceTo(large), 12 * .0025 + 1e-6);
            Assert.AreEqual(small, fast.WorkerRoot(first, small, 0), "stopped");
            Assert.AreEqual(small, fast.WorkerRoot(start, small, .1), "placed, then walked");
            var normal = new CharacterViewManager.MotionFrame(1f / 60f, 1f, .02f);
            Assert.AreEqual(large, normal.WorkerRoot(start, large, .70));
            var pause = new CharacterViewManager.MotionFrame(0f, 10f, .02f);
            Assert.AreEqual(large, pause.WorkerRoot(start, large, .70));
        }

        [Test]
        public void FastForwardTravelNeverFlashesButRealPlacementsStillDo()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(610);
            AgentMotor m = w.Player.Motor;
            var tracker = new CharacterViewManager.TeleportTracker();
            m.PlaceAt(w.Nav, 0, 0);
            Assert.IsFalse(tracker.Observe(m), "first frame");

            m.X += 2.0;
            m.DistanceTravelled += 2.0;
            Assert.IsFalse(tracker.Observe(m), "fast walk");
            m.Y -= 2.33;
            m.DistanceTravelled += 2.3; // A fall counts only completed navigation rows.
            Assert.IsFalse(tracker.Observe(m), "fast fall");
            m.Y += 1.8;
            m.DistanceTravelled += 1.8;
            Assert.IsFalse(tracker.Observe(m), "jump");

            m.Teleport(w.Nav, -40, 0);
            m.X += .6;
            m.DistanceTravelled += .6;
            Assert.IsTrue(tracker.Observe(m), "recall followed by walking in the same frame");
            Assert.IsFalse(tracker.Observe(m), "show the effect only once");
            m.PlaceAt(w.Nav, -32, 0);
            Assert.IsFalse(tracker.Observe(m), "minor position correction");
            m.PlaceAt(w.Nav, 0, 0);
            Assert.IsTrue(tracker.Observe(m), "rescue");
        }

        [Test]
        public void CullCentreIsTheOldCameraCentreToTheBit()
        {
            WorldOrigin o = new WorldOrigin();
            uint seed = 7u;
            int token = 0;
            for (int rebase = 0; rebase < 2; rebase++)
            {
                o.OriginCellX = rebase * 256L * 4000L;
                o.OriginCellY = -rebase * 256L * 900L;
                for (int z = 0; z < Ladder.Length; z++)
                {
                    for (int k = 0; k < 50; k++)
                    {
                        seed = seed * 1664525u + 1013904223u;
                        double fx = o.OriginMetersX + ((seed >> 8) % 100000) / 97.0 - 400.0;
                        seed = seed * 1664525u + 1013904223u;
                        double fy = o.OriginMetersY + ((seed >> 8) % 100000) / 89.0 - 500.0;
                        RenderView.Resolve(++token, o, fx, fy, Ladder[z], 1920, 1080, -1, 0, 0);
                        // CameraController.Apply before the render view.
                        float ppm = Ladder[z] * WorldConstants.PixelsPerUnit;
                        double ox = fx;
                        double oy = fy;
                        if (Ladder[z] >= 1f)
                        {
                            ox = Math.Round(ox * ppm) / ppm;
                            oy = Math.Round(oy * ppm) / ppm;
                        }
                        Vector3 old = o.ToUnity(ox, oy, -10f);
                        WorldPoint c = o.ToWorld(old);
                        Assert.AreEqual(old, RenderView.CullUnity, "zoom " + Ladder[z]);
                        Assert.AreEqual(BitConverter.DoubleToInt64Bits(c.x), BitConverter.DoubleToInt64Bits(RenderView.CullX), "x at zoom " + Ladder[z]);
                        Assert.AreEqual(BitConverter.DoubleToInt64Bits(c.y), BitConverter.DoubleToInt64Bits(RenderView.CullY), "y at zoom " + Ladder[z]);
                    }
                }
            }
        }

        [Test]
        public void SameFrameResolvesGiveOneAnswer()
        {
            WorldOrigin o = new WorldOrigin();
            RenderView.Resolve(1, o, 10.0, 2.0, 2f, 1920, 1080, 1, 10.0, 1.4);
            Vector3 a = RenderView.Resolve(2, o, 10.013, 2.0, 2f, 1920, 1080, 1, 10.02, 1.4);
            double ra = RenderView.Rx;
            Vector3 b = RenderView.Resolve(2, o, 10.013, 2.0, 2f, 1920, 1080, 1, 10.02, 1.4);
            Assert.AreEqual(a, b);
            RenderView.Resolve(2, o, 10.5, 2.0, 2f, 1920, 1080, 1, 10.5, 1.4);
            Vector3 c = RenderView.Resolve(2, o, 10.013, 2.0, 2f, 1920, 1080, 1, 10.02, 1.4);
            Assert.AreEqual(a, c, "recomputed from the last frame, not from the earlier call of this frame");
            Assert.AreEqual(ra, RenderView.Rx);
        }

        [Test]
        public void CameraSitsOnWholePixelsPlusPhaseAndBias()
        {
            WorldOrigin o = new WorldOrigin();
            int[] widths = { 1920, 1917, 1366 };
            int[] heights = { 1080, 1002, 767 };
            for (int v = 0; v < widths.Length; v++)
            {
                RenderView.Reset();
                for (int i = 0; i < 300; i++)
                {
                    double f = 3.0 + i * 0.0137;
                    Vector3 cam = RenderView.Resolve(i + 1, o, f, 1.2 + i * 0.003, 1.5f, widths[v], heights[v], 1, f + 0.4, 0.0);
                    double ppm = RenderView.PixelsPerMeter;
                    double px = (cam.x + o.OriginMetersX) * ppm - PixelGrid.Phase(widths[v]) - PixelGrid.Beta;
                    double py = (cam.y + o.OriginMetersY) * ppm - PixelGrid.Phase(heights[v]) - PixelGrid.Beta;
                    Assert.AreEqual(Math.Round(px), px, 1e-3, "x frame " + i);
                    Assert.AreEqual(Math.Round(py), py, 1e-3, "y frame " + i);
                    Assert.LessOrEqual(Math.Abs(RenderView.Rx - f * ppm), FollowLock.PopPixels + 1.0);
                }
            }
        }

        [Test]
        public void ScreenPointAgreesWithTheCameraProjection()
        {
            WorldOrigin o = new WorldOrigin();
            int[] widths = { 1920, 1917 };
            int[] heights = { 1080, 1001 };
            for (int v = 0; v < widths.Length; v++)
            {
                for (int z = 0; z < Ladder.Length; z++)
                {
                    Vector3 cam = RenderView.Resolve(v * 100 + z + 1, o, 4.321, -2.345, Ladder[z], widths[v], heights[v], -1, 0, 0);
                    double ppm = RenderView.PixelsPerMeter;
                    for (int k = 0; k < 20; k++)
                    {
                        double x = 4.321 + (k - 10) * 0.173;
                        double y = -2.345 + (k - 10) * 0.091;
                        Vector3 world = RenderView.Snap(x, y, 0f);
                        // Orthographic camera: screen = (point - camera) * ppm + half the view.
                        double sx = ((double)world.x - cam.x) * ppm + widths[v] * 0.5;
                        double sy = ((double)world.y - cam.y) * ppm + heights[v] * 0.5;
                        Vector2 sp = RenderView.ScreenPoint(x, y);
                        Assert.AreEqual(sx, sp.x, 2e-3, "x zoom " + Ladder[z]);
                        Assert.AreEqual(sy, sp.y, 2e-3, "y zoom " + Ladder[z]);
                        // A world pixel edge lands 1/12 px short of a screen pixel corner.
                        Assert.AreEqual(1.0 - PixelGrid.Beta, sp.x - Math.Floor(sp.x), 2e-3);
                    }
                }
            }
        }

        [Test]
        public void WheelZoomKeepsThePointerGroundAndDoesNotDrift()
        {
            double focus = 12.345678;
            double start = focus;
            double pointer = 1500.0;
            for (int i = 0; i < 100; i++)
            {
                double before = focus + (pointer - 960.0) / 200.0;
                focus = CameraController.ZoomAnchor(focus, pointer, 1920, 200.0, 300.0);
                double after = focus + (pointer - 960.0) / 300.0;
                Assert.AreEqual(before, after, 1e-9);
                focus = CameraController.ZoomAnchor(focus, pointer, 1920, 300.0, 200.0);
            }
            Assert.AreEqual(start, focus, 1e-9, "100 zooms in and out come back to the same place");
        }

        [Test]
        public void ResolvingAndSnappingAllocateNothing()
        {
            WorldOrigin o = new WorldOrigin();
            double sum = 0;
            for (int i = 0; i < 10; i++)
            {
                RenderView.Resolve(i + 1, o, i * 0.01, 0.0, 2f, 1920, 1080, 1, i * 0.01, 0.0);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 10; i < 2010; i++)
            {
                Vector3 c = RenderView.Resolve(i + 1, o, i * 0.0137, Math.Sin(i * 0.01), 1.5f, 1920, 1080, 1, i * 0.0137 + 0.3, 0.0);
                Vector3 s = RenderView.Snap(i * 0.01, 0.5, 0f);
                Vector2 p = RenderView.ScreenPoint(i * 0.01, 0.5);
                sum += c.x + s.x + p.x + RenderView.PxX(i * 0.02) + RenderView.SnapLength(0.3);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(before, after, "bytes allocated");
            Assert.IsFalse(double.IsNaN(sum));
        }

        [Test]
        public void MovingTheGridAfterADrawIsCounted()
        {
            WorldOrigin o = new WorldOrigin();
            RenderView.Resolve(1, o, 10.0, 0.0, 2f, 1920, 1080, -1, 0, 0);
            RenderView.Snap(10.0, 0.0, 0f);
            RenderView.Resolve(1, o, 10.3, 0.0, 2f, 1920, 1080, -1, 0, 0);
            Assert.AreEqual(0, RenderView.LateResolves, "an absolute snap does not depend on the camera");
            RenderView.ScreenPoint(10.0, 0.0);
            RenderView.Resolve(1, o, 10.6, 0.0, 2f, 1920, 1080, -1, 0, 0);
            Assert.AreEqual(1, RenderView.LateResolves, "a screen point read before the camera moved");
            RenderView.Resolve(2, o, 10.6, 0.0, 2f, 1920, 1080, -1, 0, 0);
            RenderView.Snap(10.0, 0.0, 0f);
            RenderView.Resolve(2, o, 10.6, 0.0, 3f, 1920, 1080, -1, 0, 0);
            Assert.AreEqual(2, RenderView.LateResolves, "a zoom change after a snap");
        }

        [Test]
        public void CutsAndViewChangesDropTheLock()
        {
            WorldOrigin o = new WorldOrigin();
            int token = 0;
            for (int i = 0; i < 10; i++)
            {
                double f = 5.0 + i * 0.02;
                RenderView.Resolve(++token, o, f, 0.0, 2f, 1920, 1080, 1, f + 0.3, 0.0);
            }
            Assert.IsTrue(RenderView.LockedX, "following a walking body locks");
            RenderView.Resolve(++token, o, 5.2, 0.0, 2f, 1921, 1080, 1, 5.5, 0.0);
            Assert.IsFalse(RenderView.LockedX, "a view size change starts afresh");
            for (int i = 0; i < 10; i++)
            {
                double f = 5.2 + (i + 1) * 0.02;
                RenderView.Resolve(++token, o, f, 0.0, 2f, 1921, 1080, 1, f + 0.3, 0.0);
            }
            Assert.IsTrue(RenderView.LockedX);
            RenderView.MarkDiscontinuity();
            RenderView.Resolve(++token, o, 5.44, 0.0, 2f, 1921, 1080, 1, 5.74, 0.0);
            Assert.IsFalse(RenderView.LockedX, "a cut starts afresh");
            for (int i = 0; i < 10; i++)
            {
                double f = 5.44 + (i + 1) * 0.02;
                RenderView.Resolve(++token, o, f, 0.0, 2f, 1921, 1080, 1, f + 0.3, 0.0);
            }
            Assert.IsTrue(RenderView.LockedX);
            RenderView.Resolve(++token, o, 5.66, 0.0, 2f, 1921, 1080, 2, 5.96, 0.0);
            Assert.IsFalse(RenderView.LockedX, "another body starts afresh");
        }
    }
}
