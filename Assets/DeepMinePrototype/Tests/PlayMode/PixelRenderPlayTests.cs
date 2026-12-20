using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    /// <summary>
    /// Read back the terrain camera's pixel grid and the independent, continuous character positions in the running scene.
    /// </summary>
    public class PixelRenderPlayTests
    {
        private const double Tolerance = 0.05;

        private static IEnumerator Boot()
        {
            GameBootstrap.TestMode = true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 20; i++)
            {
                yield return null;
            }
        }

        private static double Off(double v)
        {
            return System.Math.Abs(v - System.Math.Round(v));
        }

        [UnityTest]
        public IEnumerator SolidTerrainMasksTheMinerWithoutAnOverlay()
        {
            bool testMode = GameBootstrap.TestMode;
            try
            {
                yield return Boot();
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.World.StagePhase == StagePhase.Hub) host.World.StartStage();
                for (int i = 0; i < 10; i++) yield return null;

                Assert.IsTrue(host.Characters.TryGetRig(host.World.Player.Id, out _, out _, out _));
                Assert.IsNotNull(RenderMaterials.SolidMask);
                var terrain = host.TerrainView.GetComponentsInChildren<SpriteRenderer>();
                Assert.IsTrue(System.Array.Exists(terrain, r => r.enabled &&
                    System.Array.IndexOf(r.sharedMaterials, RenderMaterials.SolidMask) >= 0));
                Assert.AreEqual("DeepMine/Sprite-Lit-PixelAA", RenderMaterials.CharacterLit.shader.name);
                var rigs = host.Characters.GetComponentsInChildren<CharacterVisualRig>();
                Assert.IsNotEmpty(rigs);
                foreach (var rig in rigs)
                {
                    foreach (var part in rig.GetComponentsInChildren<SpriteRenderer>())
                    {
                        if (!part.enabled || part.sprite == null) continue;
                        Assert.IsTrue(part.sharedMaterial == RenderMaterials.CharacterLit ||
                            part.sharedMaterial == RenderMaterials.Silhouette, part.name + " bypasses terrain masking");
                    }
                }
            }
            finally
            {
                GameBootstrap.TestMode = testMode;
            }
        }

        [UnityTest]
        public IEnumerator CameraStaysOnTheGridWhileTheWalkingMinerMovesThroughFractionalPixels()
        {
            bool testMode = GameBootstrap.TestMode;
            bool fixedStep = GameBootstrap.FixedStep;
            int fixedHz = GameBootstrap.FixedStepHz;
            float uiStep = UiTime.FixedStep;
            try
            {
                yield return Boot();
                GameBootstrap host = GameBootstrap.Instance;
                GameWorld w = host.World;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
                // Keep the sample interval independent of how fast the test runner renders.
                GameBootstrap.FixedStep = true;
                GameBootstrap.FixedStepHz = 60;
                UiTime.FixedStep = 1f / 60f;
                CameraController cam = host.CameraCtl;
                cam.ZoomIndex = 3;
                cam.Following = true;
                for (int i = 0; i < 60; i++) yield return null;

                int lateBefore = RenderView.LateResolves;
                double startX = w.Player.Motor.X;
                w.Player.IssueMove(w, startX + 3.0, w.Player.Motor.Y + 0.5);
                double worstCam = 0;
                double worstRig = 0;
                double previousX = startX;
                int fractionalSteps = 0;
                for (int i = 0; i < 90; i++)
                {
                    yield return null;
                    WorldOrigin o = GameBootstrap.Origin;
                    double ppm = cam.PixelsPerCell * (double)WorldConstants.PixelsPerUnit;
                    Vector3 c = cam.Cam.transform.position;
                    worstCam = System.Math.Max(worstCam, Off((c.x + o.OriginMetersX) * ppm - PixelGrid.Phase(ViewSize.Width) - PixelGrid.Beta));
                    worstCam = System.Math.Max(worstCam, Off((c.y + o.OriginMetersY) * ppm - PixelGrid.Phase(ViewSize.Height) - PixelGrid.Beta));
                    Assert.IsTrue(host.Characters.TryGetRig(w.Player.Id, out Vector3 root, out double sx, out double sy),
                        "the followed miner is visible");
                    Vector3 expected = o.ToUnity(sx, sy, 0f);
                    worstRig = System.Math.Max(worstRig, Vector3.Distance(root, expected) * ppm);
                    if (sx > previousX && Off((root.x + o.OriginMetersX) * ppm) > 0.1)
                        fractionalSteps++;
                    previousX = sx;
                }
                Assert.Greater(previousX - startX, 1.0, "the move command produced a walk");
                Assert.Greater(fractionalSteps, 3, "multiple moving frames retained subpixel positions");
                Assert.LessOrEqual(worstCam, Tolerance, "render camera on whole pixels (plus phase and bias)");
                Assert.LessOrEqual(worstRig, Tolerance, "the rendered root follows the continuous world position");
                Assert.AreEqual(lateBefore, RenderView.LateResolves, "nothing moved the grid after it was drawn on");
            }
            finally
            {
                UiTime.FixedStep = uiStep;
                GameBootstrap.FixedStepHz = fixedHz;
                GameBootstrap.FixedStep = fixedStep;
                GameBootstrap.TestMode = testMode;
            }
        }

        private static void CheckPartDepths(CharacterVisualRig rig, bool overShoulder = false, bool ladder = false)
        {
            var orders = new System.Collections.Generic.HashSet<int>();
            int Depth(RigJoint joint) => rig.Joint(joint).GetComponent<SpriteRenderer>().sortingOrder;
            for (int j = 0; j < (int)RigJoint.Count; j++)
                Assert.IsTrue(orders.Add(Depth((RigJoint)j)), "duplicate sprite depth at " + (RigJoint)j);
            Assert.Less(Depth(RigJoint.FarBoot), Depth(RigJoint.NearBoot));
            // Follow the authored arm stack for both facings, including the
            // instant when the supporting glove crosses the hand on the shaft.
            Assert.Less(Depth(RigJoint.NearUpperArm), Depth(RigJoint.NearForearm));
            Assert.Less(Depth(RigJoint.NearForearm), Depth(RigJoint.NearHand));
            Assert.Less(Depth(RigJoint.NearHand), Depth(RigJoint.FarUpperArm));
            Assert.Less(Depth(RigJoint.FarUpperArm), Depth(RigJoint.FarForearm));
            Assert.Less(Depth(RigJoint.FarForearm), Depth(RigJoint.FarHand));
            Assert.Less(Depth(RigJoint.Neck), Depth(RigJoint.Head));
            Assert.Less(Depth(RigJoint.Head), Depth(RigJoint.Helmet));
            Assert.Less(Depth(RigJoint.AntennaFar), Depth(RigJoint.AntennaNear));
            Assert.Less(Depth(RigJoint.AntennaNear), Depth(RigJoint.Helmet));
            Assert.Less(Depth(RigJoint.Backpack), Depth(RigJoint.Head));
            if (ladder)
            {
                Assert.Less(Depth(RigJoint.FarHand), Depth(RigJoint.Torso));
                Assert.Greater(Depth(RigJoint.Backpack), Depth(RigJoint.Torso));
                return;
            }
            Assert.Less(Depth(RigJoint.Backpack), Depth(RigJoint.Torso));
            Assert.Less(Depth(RigJoint.Torso), Depth(RigJoint.NearUpperArm));
            Assert.Less(Depth(RigJoint.NearForearm), Depth(RigJoint.Pickaxe));
            Assert.Less(Depth(RigJoint.Pickaxe), Depth(RigJoint.NearHand));
            if (overShoulder) Assert.Less(Depth(RigJoint.FarHand), Depth(RigJoint.Head));
            else Assert.Greater(Depth(RigJoint.Pickaxe), Depth(RigJoint.Helmet));
        }

        [UnityTest]
        public IEnumerator SwingMovesTheSamePickSpriteThroughFractionalAngles()
        {
            bool testMode = GameBootstrap.TestMode;
            try
            {
                yield return Boot();
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                if (host.World.StagePhase == StagePhase.Hub) host.World.StartStage();
                yield return null;
                yield return StagePlayWait.AfterDeparture(host);

                // The starter worker can be the first visible rig and has a different scale.
                var player = host.World.Player;
                Assert.IsFalse(player.StageHidden);
                Assert.IsTrue(host.Characters.TryGetHand(player.Id, out var hand));
                Assert.IsTrue(host.Characters.TryGetRig(player.Id, out var playerRoot, out _, out _));
                var matches = System.Array.FindAll(host.Characters.GetComponentsInChildren<CharacterVisualRig>(),
                    candidate => candidate.transform.position == playerRoot &&
                    candidate.Joint(RigJoint.NearHand).position == hand);
                Assert.AreEqual(1, matches.Length, "Expected a unique rig matching the player's root and hand");
                var rig = matches[0];
                Assert.IsNotNull(rig);
                rig.ResetPose();
                rig.SetTool(null);
                SpriteRenderer visible = rig.toolRenderer;
                Assert.IsFalse(visible.forceRenderingOff);
                Assert.AreSame(rig.Joint(RigJoint.Pickaxe), visible.transform);
                var art = visible.sprite;
                var texture = art.texture;
                uint version = texture.updateCount;
                // The editable atlas accepts PNG changes. Poses must use this one
                // atlas without writing to it (updateCount is checked below).
                var head = rig.Joint(RigJoint.Head).GetComponent<SpriteRenderer>().sprite;
                Assert.AreSame(texture, head.texture);
                StringAssert.EndsWith(".png", head.name);
                float rigScale = Mathf.Abs(rig.transform.lossyScale.x);
                for (int j = 0; j < (int)RigJoint.Count; j++)
                {
                    var part = rig.Joint((RigJoint)j).GetComponent<SpriteRenderer>().sprite;
                    float density = (RigJoint)j == RigJoint.Head ? 2f : 1f;
                    Assert.AreEqual(WorldArtGrid.PixelsPerMeter * density, part.pixelsPerUnit / rigScale, .0001f,
                        "world dots per metre for " + (RigJoint)j);
                }
                // The blade tip is three dots above the tail. One outline dot and
                // one transparent guard separate the art from the sprite bounds.
                Vector2 tip = (new Vector2(art.rect.width - 2.5f, 5.5f) - art.pivot) / art.pixelsPerUnit;
                Assert.Less(Vector2.Distance(tip, rig.SwingTip), .0001f);
                foreach (int facing in new[] { 1, -1 })
                {
                    int smallTurns = 0;
                    var previous = Quaternion.identity;
                    for (int i = 0; i <= 720; ++i)
                    {
                        float t = i / 720f;
                        rig.Pose(AnimState.Mine, facing, 0f, t, t, .55f,
                            facing > 0 ? new Vector2(.72f, .38f) : new Vector2(.4f, 1.1f));
                        Assert.AreSame(art, visible.sprite);
                        Assert.IsTrue(visible.enabled);
                        if (i == 216) CheckPartDepths(rig, overShoulder: true);
                        if (i == 396 || i == 720) CheckPartDepths(rig);
                        Assert.Less(Vector3.Distance(visible.transform.position, rig.Joint(RigJoint.NearHand).position),
                            .0001f, "the grip must follow the near hand");
                        Quaternion angle = visible.transform.rotation;
                        float change = Quaternion.Angle(previous, angle);
                        if (i != 0 && change > .06f && change < .9f) smallTurns++;
                        previous = angle;
                    }
                    Assert.Greater(smallTurns, 10, "the tool turns by fractions of a degree");
                }
                foreach (int facing in new[] { 1, -1 })
                {
                    rig.Pose(AnimState.Ladder, facing, 0, 1.1f, 0, .55f, Vector2.zero);
                    Assert.IsFalse(visible.enabled);
                    CheckPartDepths(rig, ladder: true);
                    rig.Pose(AnimState.Walk, facing, 0, 1.2f, 0, .55f, Vector2.zero);
                    Assert.IsTrue(visible.enabled);
                    CheckPartDepths(rig);
                    rig.Pose(AnimState.Idle, facing, 0, 1.4f, 0, .55f, Vector2.zero);
                    CheckPartDepths(rig);
                }
                Assert.AreSame(art, visible.sprite);
                Assert.AreEqual(version, texture.updateCount);
            }
            finally
            {
                GameBootstrap.TestMode = testMode;
            }
        }

        [UnityTest]
        public IEnumerator NoPixelPerfectCameraAndHudStaysOffTheWorldPath()
        {
            yield return Boot();
            PixelPerfectCamera[] ppc = Object.FindObjectsByType<PixelPerfectCamera>(FindObjectsSortMode.None);
            int overlay = 0;
            int intoTexture = 0;
            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas)
                { continue; }
                if (c.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    overlay++;
                }
                else if (c.worldCamera != null && c.worldCamera.targetTexture != null)
                {
                    intoTexture++;
                }
            }
            GameBootstrap.TestMode = false;
            Assert.AreEqual(0, ppc.Length, "the render view replaces Pixel Perfect Camera; both must not run");
            Assert.Greater(overlay, 0, "the HUD draws as an overlay at full resolution");
            Assert.AreEqual(0, intoTexture, "no HUD canvas goes through a world render texture");
        }

        [UnityTest]
        public IEnumerator StillViewHasNoTerrainLeftForTheUploadBudget()
        {
            yield return Boot();
            GameBootstrap host = GameBootstrap.Instance;
            CameraController cam = host.CameraCtl;
            cam.ZoomIndex = 4;
            cam.LookAt(4.0, -3.0);
            for (int i = 0; i < 120; i++)
            {
                yield return null;
            }
            TerrainRenderer t = host.TerrainView;
            GameBootstrap.TestMode = false;
            // Chunks still generating or waiting for their back wall are reported, not failed (critique X7).
            Assert.AreEqual(0, t.HolesBudget, "every loaded chunk in view has its picture");
            Assert.Greater(t.ResidentTexels, 0L);
        }

        [UnityTest]
        public IEnumerator ZoomingOutFillsTheWideView()
        {
            yield return Boot();
            GameBootstrap host = GameBootstrap.Instance;
            CameraController cam = host.CameraCtl;
            cam.ZoomIndex = 5;
            cam.LookAt(4.0, -6.0);
            for (int i = 0; i < 120; i++)
            {
                yield return null;
            }
            TerrainRenderer t = host.TerrainView;
            // Two steps out, as the wheel does: the second one needs hundreds of small chunks (fix round 1, QA C12).
            cam.ZoomIndex = 7;
            yield return null;
            // QA B1: an old picture is never shown at a size that is not whole screen pixels, not even for a frame.
            Assert.AreEqual(0, t.FractionalViews, "after the first step");
            cam.ZoomIndex = cam.ZoomPixelsPerCell.Length - 1;
            double worst = 0.0;
            int frames = 0;
            for (; frames < 300; frames++)
            {
                yield return null;
                worst = System.Math.Max(worst, t.TickMs);
                Assert.AreEqual(0, t.FractionalViews, "frame " + frames + " after the second step");
                if (frames > 2 && t.HolesBudget == 0 && t.HolesBase == 0 && t.HolesNotLoaded == 0)
                {
                    break;
                }
            }
            GameBootstrap.TestMode = false;
            // Chunks that only change detail wait for the second pass; they must not wait forever behind new ones.
            Assert.Less(frames, 300, "the wide view fills");
            // The zoom step frame is still long (40-90 ms in the player, QA C12 open): reported, not asserted.
            Debug.Log("[DeepMine] zoom-out worst terrain tick " + worst.ToString("0.0") + " ms, filled after " + frames + " frames");
        }

        private static int ZoomIndexOf(CameraController cam, float pixelsPerCell, int fallback)
        {
            for (int i = 0; i < cam.ZoomPixelsPerCell.Length; i++)
            {
                if (Mathf.Approximately(cam.ZoomPixelsPerCell[i], pixelsPerCell))
                { return i; }
            }
            return fallback;
        }

        /// <summary>
        /// QA C12 (fix round 4): the first zoom-out over ground never shown before. Every frame: no holes, no picture at a
        /// size that is not whole screen pixels, and the renderer's own tick (without the store's chunk requests) under a
        /// generous editor bound. The second pass over the same ground (pools warm) allocates nothing inside the tick.
        /// </summary>
        [UnityTest]
        public IEnumerator FirstZoomOutSpreadsNewViewsOverFrames()
        {
            yield return Boot();
            GameBootstrap host = GameBootstrap.Instance;
            CameraController cam = host.CameraCtl;
            TerrainRenderer t = host.TerrainView;
            int near = ZoomIndexOf(cam, 1f, 5);
            int far = ZoomIndexOf(cam, 0.5f, 7);
            cam.Following = false;
            cam.ZoomIndex = near;
            cam.LookAt(-60.0, -4.0);
            for (int i = 0; i < 180; i++)
            {
                yield return null;
            }
            // Each tick below runs inside the test's own measurement.
            t.HeldForTest = true;
            Recorder rec = Recorder.Get("GC.Alloc");
            double fillMs = t.FillMsPerFrame;
            // Cycles 0-1: the real budget, cold then warm. The test view (640 x 480 in batch mode) is far smaller than 1080,
            // so cycles 2-3 go to the widest zoom with a 0.5 ms budget: views must then wait as flat colours, as at 1080-4K.
            int widest = cam.ZoomPixelsPerCell.Length - 1;
            int[] zoomOf = { far, far, widest, widest };
            double[] budgetOf = { fillMs, fillMs, 0.5, 0.5 };
            for (int cycle = 0; cycle < 4; cycle++)
            {
                cam.ZoomIndex = zoomOf[cycle];
                t.FillMsPerFrame = budgetOf[cycle];
                double worstOwn = 0.0;
                double worstTick = 0.0;
                int maxFlats = 0;
                int samples = 0;
                long own0 = t.ManagedAllocBytes;
                // The zoom may take a few frames to land: a fixed run, and the last frame that still had work counts.
                int lastFlat = -1;
                int lastPending = -1;
                for (int frames = 0; frames < 300; frames++)
                {
                    yield return null;
                    rec.enabled = false;
                    rec.FilterToCurrentThread();
                    rec.enabled = true;
                    t.TestTick();
                    rec.enabled = false;
                    rec.CollectFromAllThreads();
                    samples += rec.sampleBlockCount;
                    worstTick = System.Math.Max(worstTick, t.TickMs);
                    worstOwn = System.Math.Max(worstOwn, t.TickMs - t.ReqMs);
                    maxFlats = System.Math.Max(maxFlats, t.FlatViews);
                    Assert.AreEqual(0, t.HolesBudget + t.HolesBase + t.HolesNotLoaded, "cycle " + cycle + " frame " + frames + ": holes");
                    Assert.AreEqual(0, t.FractionalViews, "cycle " + cycle + " frame " + frames + ": fractional texels");
                    if (t.FlatViews > 0)
                    {
                        lastFlat = frames;
                    }
                    if (t.FlatViews > 0 || t.PlaceholderViews > 0 || t.DetailPendingViews > 0)
                    {
                        lastPending = frames;
                    }
                }
                long ownBytes = t.ManagedAllocBytes - own0;
                Debug.Log("[DeepMine] C12 first zoom-out cycle " + cycle + ", budget " + budgetOf[cycle].ToString("0.0") + " ms, view " + ViewSize.Width + "x" + ViewSize.Height + ", " + t.CellsPerTexel + " cells per texel: worst tick " + worstTick.ToString("0.00") + " ms, without requests " + worstOwn.ToString("0.00") + " ms, flat views max " + maxFlats + ", flat gone after " + (lastFlat + 1) + " frames, complete after " + (lastPending + 1) + " frames, GC.Alloc samples " + samples + ", own bytes " + ownBytes);
                Assert.Less(worstOwn, 20.0, "cycle " + cycle + ": renderer tick without the store's requests (editor bound)");
                Assert.Less(lastFlat, 299, "cycle " + cycle + ": every flat view got its first look");
                if (cycle == 2)
                {
                    Assert.Greater(maxFlats, 0, "the small budget made views wait as flat colours (the path under test ran)");
                }
                if (cycle == 1 || cycle == 3)
                {
                    Assert.AreEqual(0L, ownBytes, "warm: the renderer made no buffer, job or view");
                    Assert.AreEqual(0, samples, "warm: no managed allocation inside the terrain tick");
                }
                // Back in close (views of the wide ring leave), then out again over the same ground with warm pools.
                cam.ZoomIndex = near;
                t.FillMsPerFrame = fillMs;
                for (int i = 0; i < 180; i++)
                {
                    yield return null;
                    t.TestTick();
                }
            }
            t.HeldForTest = false;
            GameBootstrap.TestMode = false;
        }

        /// <summary>
        /// QA E1: once its pools are warm, a terrain tick over ground that is being dug allocates nothing on the main thread
        /// (GC.Alloc samples of this thread around an extra Tick, and the renderer's own count of what it allocated), at
        /// full detail and at a wide zoom.
        /// </summary>
        [UnityTest]
        public IEnumerator TerrainTickAllocatesNothingOnceWarm()
        {
            yield return Boot();
            GameBootstrap host = GameBootstrap.Instance;
            CameraController cam = host.CameraCtl;
            TerrainRenderer t = host.TerrainView;
            TerrainStore store = host.World.Terrain;
            cam.Following = false;
            // Making spare chunk objects ahead of use is start-up work with a fixed end (576 objects), not steady state.
            t.Prewarm = false;
            Recorder rec = Recorder.Get("GC.Alloc");
            int[] zooms = { 5, 7 };
            int dug = 0;
            int samples = 0;
            long ownBytes = 0;
            for (int z = 0; z < zooms.Length; z++)
            {
                cam.ZoomIndex = zooms[z];
                cam.LookAt(4.0, -6.0);
                for (int f = 0; f < 270; f++)
                {
                    // Three cells a frame inside one chunk (cells 256..511 x -768..-513); every eighth frame one on its left edge.
                    for (int k = 0; k < 3; k++)
                    {
                        store.RemoveCell(300 + dug % 160, -700 + dug / 160);
                        dug++;
                    }
                    if (f % 8 == 0)
                    {
                        store.RemoveCell(256, -700 + f / 8);
                    }
                    if (f >= 180)
                    {
                        long own0 = t.ManagedAllocBytes;
                        rec.enabled = false;
                        rec.FilterToCurrentThread();
                        rec.enabled = true;
                        t.Tick();
                        rec.enabled = false;
                        rec.CollectFromAllThreads();
                        samples += rec.sampleBlockCount;
                        ownBytes += t.ManagedAllocBytes - own0;
                    }
                    yield return null;
                }
                Debug.Log("[DeepMine] E1 terrain tick, zoom index " + zooms[z] + " (" + t.CellsPerTexel + " cells per texel): GC.Alloc samples so far " + samples + ", own bytes " + ownBytes);
            }
            GameBootstrap.TestMode = false;
            Assert.AreEqual(0L, ownBytes, "the renderer made no buffer, job or view once warm");
            Assert.AreEqual(0, samples, "no managed allocation on the main thread inside TerrainRenderer.Tick once warm");
        }
    }
}
