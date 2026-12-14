using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// -dmPixelShots &lt;outDir&gt; [-dmPixelSet full|short|motion|overview]: pictures for the pixel-art rendering review.
    /// full / short (unchanged scene list and order, so before and after stay comparable): stills of the camp and of a dug
    /// mine at every zoom level, then runs of consecutive frames on a fixed clock (one sixtieth of a second per frame for
    /// the game and the presentation): a sub-pixel camera pan, the miner walking with the follow camera, zoom steps and a
    /// surface pan over the parallax background.
    /// motion: vertical and fast pans, walk-and-stop, rest-pose walks, isolated walks (only characters on a flat colour,
    /// so positions can be read from the picture), follow outside the camp, leaving the camp picture, rain at night, crowd
    /// stills and a lift ride. overview: the wide zooms (p &lt; 1) over a crowd: slow and fast pans, stills, a follow walk
    /// and zoom transitions frame by frame.
    /// frames.csv holds the camera state of every captured frame; columns are only ever appended at the end of a row.
    /// Best run windowless: -batchmode -dmOffscreen WxH.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private StringBuilder pixelCsv;
        private int pixelFrame;
        private readonly List<int> pixelSample = new List<int>();
        private SkyRenderer pixelSky;

        private const string PixelCsvHeader = "frame,file,scene,zoomIndex,pxPerCell,orthoSize,camX,camY,focusX,focusY,playerX,playerY,viewW,viewH"
            + ",rX,rY,trkId,rigPxX,rigPxY,rigSimX,rigSimY,meOffX,meOffY"
            + ",w0Id,w0SimX,w0SimY,w0PxX,w0PxY,w1Id,w1SimX,w1SimY,w1PxX,w1PxY,w2Id,w2SimX,w2SimY,w2PxX,w2PxY"
            + ",sunPxX,sunPxY,bandPx,terrL,terrTexels,holesNotLoaded,holesBase,holesBudget,uploadTexels,visCount,reqHash"
            + ",animIdle,animWalk,animMine,animOther,isolate,restPose"
            + ",rvX,rvY,phX,phY,lockX,lockY,popN,lateResolve,cullX,cullY,artTexels,bandSteps"
            + ",poseQuant,terrMs,syncBase,viewBudget,holds,terrDraws,terrCapped"
            + ",terrCovered,terrPlace,terrPlaceNew,terrPending,terrGo,terrFogMs,terrFillMs,terrPooled,terrUnloadedDark";

        private IEnumerator PixelShots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string set = GameBootstrap.Arg("-dmPixelSet") ?? "full";
            if (set == "bench")
            {
                yield return PixelBench(outDir);
                yield break;
            }
            if (set == "zoombench")
            {
                yield return PixelZoomBench(outDir);
                yield break;
            }
            if (set == "cam")
            {
                // Follow camera traces with injected keys (AutomationRunner.Cam.cs).
                yield return CamTrace(outDir);
                yield break;
            }
            pixelCsv = new StringBuilder();
            pixelCsv.AppendLine(PixelCsvHeader);
            GameBootstrap.FixedStep = true;
            UiTime.FixedStep = 1f / 60f;
            // A/B switches for the render review (critique X1, X5): rig offsets off the art texel grid, far bands on whole pixels,
            // squash in whole-pixel steps of body height.
            CharacterVisualRig.OffsetsOnArtTexels = GameBootstrap.Arg("-dmPixelNoQuant") == null;
            RenderView.BandsOnPixels = GameBootstrap.Arg("-dmPixelBandSteps") != null;
            CharacterVisualRig.SquashInPixelSteps = GameBootstrap.Arg("-dmPixelSquashSteps") != null;
            // Fix round 1 A/B: the px1 pose (art texel offsets, continuous turns and squash) instead of the pose on the pixel grid.
            CharacterVisualRig.PoseOnPixels = GameBootstrap.Arg("-dmPixelNoPoseQuant") == null;
            host.InitAll(null);
            if (set == "motion")
            {
                yield return PixelMotionSet(outDir);
            }
            else if (set == "overview")
            {
                yield return PixelOverviewSet(outDir);
            }
            else if (set == "chars")
            {
                yield return PixelCharsSet(outDir);
            }
            else
            {
                // The original review (full / short): scene names, order and frame counts must not change.
                bool full = set != "short";
                GameWorld w = host.World;
                CameraController cam = host.CameraCtl;
                SetWeather(w, WeatherKind.Clear, 12);
                // A fixed number of frames, not real time: a real-time wait ran a different number of fixed steps on each
                // run, so the same build showed day in one run and night with rain in the next.
                yield return PixelFrames(outDir, "settle", 0, 150);
                host.Hud.SetChromeVisible(false);
                cam.Following = false;
                // Stills: the camp at every zoom.
                for (int z = 0; z < cam.ZoomPixelsPerCell.Length; z++)
                {
                    cam.ZoomIndex = z;
                    cam.LookAt(1.5, 1.2);
                    yield return PixelFrames(outDir, "still_camp_z" + ZoomName(cam, z), 1, 3);
                }
                // The same at the default zoom with the HUD shown: text and UI must stay sharp.
                host.Hud.SetChromeVisible(true);
                cam.ZoomIndex = 3;
                cam.LookAt(1.5, 1.2);
                yield return PixelFrames(outDir, "still_camp_hud_z" + ZoomName(cam, 3), 1, 3);
                host.Hud.SetChromeVisible(false);
                // Surface pan over the parallax background, at the default and a wide zoom.
                int[] panZooms = full ? new[] { 3, 5, 4 } : new[] { 3 };
                for (int i = 0; i < panZooms.Length; i++)
                {
                    int z = panZooms[i];
                    cam.ZoomIndex = z;
                    cam.LookAt(-4.0, 2.0);
                    yield return PixelFrames(outDir, "settle", 0, 3);
                    // 0.37 screen pixels per frame at this zoom: never a whole pixel, so every rounding shows.
                    double step = 0.37 / (cam.ZoomPixelsPerCell[z] * 100.0);
                    yield return PixelPan(outDir, "pan_surface_z" + ZoomName(cam, z), step, 0.0, full ? 40 : 20);
                }
                // The miner walking right with the follow camera.
                int[] walkZooms = full ? new[] { 3, 4, 0 } : new[] { 3 };
                for (int i = 0; i < walkZooms.Length; i++)
                {
                    int z = walkZooms[i];
                    cam.ZoomIndex = z;
                    cam.Following = true;
                    yield return PixelFrames(outDir, "settle", 0, 30);
                    // Right, then back left: both directions of the follow camera.
                    w.Player.IssueMove(w, w.Player.Motor.X + (i % 2 == 0 ? 5.0 : -5.0), w.Player.Motor.Y + 0.5);
                    yield return PixelFrames(outDir, (i % 2 == 0 ? "walk_right_z" : "walk_left_z") + ZoomName(cam, z), full ? 60 : 30, 1);
                    cam.Following = false;
                }
                // Zoom steps through every level, a few frames each, at the camp.
                cam.LookAt(1.5, 1.2);
                for (int z = 0; z < cam.ZoomPixelsPerCell.Length; z++)
                {
                    cam.ZoomIndex = z;
                    yield return PixelFrames(outDir, "zoomstep_" + z.ToString("00") + "_z" + ZoomName(cam, z), full ? 3 : 1, 1);
                }
                // A dug mine with a crew, stills at every zoom and a pan.
                w.Wallet.Earn(50000000);
                DebugWorldTools.BuildTestMine(w, 9.0, 3, false);
                DebugWorldTools.BuyWithChain(w, "crew.recruit");
                for (int i = 0; i < 24; i++)
                {
                    double side = (i % 2 == 0) ? 1 : -1;
                    DebugWorldTools.SpawnWorker(w, 9.0 + side * (2.4 + (i * 0.731) % 14.0), -(i % 3 + 1) * 6.0);
                }
                yield return PixelFrames(outDir, "settle", 0, 120);
                for (int z = 0; z < cam.ZoomPixelsPerCell.Length; z++)
                {
                    cam.ZoomIndex = z;
                    cam.LookAt(9.0, -9.0);
                    yield return PixelFrames(outDir, "still_mine_z" + ZoomName(cam, z), 1, 3);
                }
                if (full)
                {
                    cam.ZoomIndex = 3;
                    cam.LookAt(5.0, -9.0);
                    yield return PixelFrames(outDir, "settle", 0, 3);
                    yield return PixelPan(outDir, "pan_mine_z" + ZoomName(cam, 3), 0.37 / (cam.ZoomPixelsPerCell[3] * 100.0), 0.0, 40);
                }
            }
            PixelCapture.Isolate = false;
            PixelCapture.RestPose = false;
            PixelCapture.IdlePose = false;
            File.WriteAllText(Path.Combine(outDir, "frames.csv"), pixelCsv.ToString());
            GameBootstrap.FixedStep = false;
            UiTime.FixedStep = 0f;
            Debug.Log("[DeepMine] Pixel shots done: " + pixelFrame + " frames");
            yield return null;
            Application.Quit();
        }

        /// <summary>The review's test mine: a shaft with three galleries, a lift and 24 workers, run for two seconds.</summary>
        private IEnumerator PixelBuildMine(string outDir)
        {
            GameWorld w = host.World;
            w.Wallet.Earn(50000000);
            DebugWorldTools.BuildTestMine(w, 9.0, 3, false);
            DebugWorldTools.BuyWithChain(w, "crew.recruit");
            for (int i = 0; i < 24; i++)
            {
                double side = (i % 2 == 0) ? 1 : -1;
                DebugWorldTools.SpawnWorker(w, 9.0 + side * (2.4 + (i * 0.731) % 14.0), -(i % 3 + 1) * 6.0);
            }
            yield return PixelFrames(outDir, "settle", 0, 120);
        }

        /// <summary>
        /// Motion checks the original list lacks (critique X1-X3, X8): every scene waits a fixed number of frames, never
        /// real time, so the same build gives the same frames.
        /// </summary>
        private IEnumerator PixelMotionSet(string outDir)
        {
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            SetWeather(w, WeatherKind.Clear, 12);
            yield return PixelFrames(outDir, "settle", 0, 150);
            host.Hud.SetChromeVisible(false);
            cam.Following = false;
            // A slow vertical pan over the camp and a fast sideways pan (0.9 screens a second at 1080 lines).
            cam.ZoomIndex = 3;
            cam.LookAt(1.5, 1.2);
            yield return PixelFrames(outDir, "settle", 0, 3);
            yield return PixelPan(outDir, "panv_surface_z2", 0.0, 0.37 / PixelPpm(cam, 3), 40);
            cam.LookAt(-4.0, 2.0);
            yield return PixelFrames(outDir, "settle", 0, 3);
            yield return PixelPan(outDir, "pan_fast_z2", 16.2 / PixelPpm(cam, 3), 0.0, 40);
            // Walk half a metre and stop: the follow camera settles while the miner stands.
            yield return PixelWalk(outDir, "walk_stop_z2", 3, 0.55, 60);
            // The same walk in the rest pose: only the root moves, so any shimmer left is placement.
            PixelCapture.RestPose = true;
            yield return PixelWalk(outDir, "walk_frozen_z2", 3, -5.0, 40);
            // Isolated walks: characters on a flat colour, read back from the picture (critique X2).
            PixelCapture.Isolate = true;
            yield return PixelWalk(outDir, "walk_isofrozen_z2", 3, 5.0, 60);
            yield return PixelWalk(outDir, "walk_isofrozen_z6", 0, -5.0, 60);
            PixelCapture.RestPose = false;
            yield return PixelWalk(outDir, "walk_iso_z2", 3, 5.0, 60);
            yield return PixelWalk(outDir, "walk_iso_z6", 0, -5.0, 60);
            PixelCapture.Isolate = false;
            // Following outside the camp picture, and walking out of it (the follow blend), at a near and a wide zoom.
            PixelPlacePlayer(w, cam.CampFrameMaxX + 4.0, 0.0);
            yield return PixelWalk(outDir, "walk_follow_z1p5", 4, 5.0, 60);
            PixelPlacePlayer(w, cam.CampFrameMaxX - 1.0, 0.0);
            yield return PixelWalk(outDir, "walk_campexit_z1", 5, 8.0, 120);
            PixelPlacePlayer(w, cam.CampFrameMaxX - 1.0, 0.0);
            yield return PixelWalk(outDir, "walk_campexit_z0p375", 8, 8.0, 120);
            // Rain at night over the camp, camera still.
            cam.Following = false;
            SetWeather(w, WeatherKind.Rain, 22);
            cam.ZoomIndex = 3;
            cam.LookAt(1.5, 1.2);
            yield return PixelFrames(outDir, "settle", 0, 30);
            yield return PixelFrames(outDir, "rain_night_z2", 40, 0);
            SetWeather(w, WeatherKind.Clear, 12);
            // The crew in the mine, camera still: what is left is the characters' own animation (critique X1).
            yield return PixelBuildMine(outDir);
            cam.ZoomIndex = 4;
            cam.LookAt(9.0, -6.0);
            yield return PixelFrames(outDir, "settle", 0, 3);
            yield return PixelFrames(outDir, "crowd_still_z1p5", 120, 0);
            cam.ZoomIndex = 3;
            cam.LookAt(9.0, -12.0);
            yield return PixelFrames(outDir, "settle", 0, 3);
            yield return PixelFrames(outDir, "crowd_still_z2", 120, 0);
            // Added after the first probe (scenes above keep their order). The crew still, isolated: only the characters'
            // own animation is left on a flat colour (critique X1).
            cam.ZoomIndex = 4;
            cam.LookAt(9.0, -6.0);
            PixelCapture.Isolate = true;
            yield return PixelFrames(outDir, "settle", 0, 3);
            yield return PixelFrames(outDir, "crowd_iso_z1p5", 120, 0);
            PixelCapture.Isolate = false;
            // A pan across the floating-origin rebase line at the closest zoom (critique X14): the picture must not jump.
            // Centred just under the surface so the ground line and terrain fill most of the view, not only sky.
            cam.ZoomIndex = 0;
            WorldOrigin o = GameBootstrap.Origin;
            cam.LookAt(o.OriginMetersX + o.RebaseDistanceMeters - 0.05, -0.3);
            yield return PixelFrames(outDir, "settle", 0, 150);
            yield return PixelPan(outDir, "pan_rebase_z6", 2.37 / PixelPpm(cam, 0), 0.0, 40);
            // The crew in its idle animation, isolated, camera still (critique X1): breathing is the motion left on a
            // character that stands still, read back per character from the picture.
            PixelCapture.Isolate = true;
            PixelCapture.IdlePose = true;
            cam.ZoomIndex = 4;
            cam.LookAt(9.0, -6.0);
            yield return PixelFrames(outDir, "settle", 0, 30);
            yield return PixelFrames(outDir, "idle_iso_z1p5", 120, 0);
            cam.ZoomIndex = 3;
            cam.LookAt(7.0, -6.0);
            yield return PixelFrames(outDir, "settle", 0, 30);
            yield return PixelFrames(outDir, "idle_iso_z2", 120, 0);
            PixelCapture.IdlePose = false;
            PixelCapture.Isolate = false;
            // Added in fix round 1 (scenes above keep their order). The "me" plate over my miner on a follow walk next to a
            // worker, isolated with the HUD on (C14b, D3): the plate has to keep its place on the body.
            PixelPlacePlayer(w, 4.0, -6.0);
            DebugWorldTools.SpawnWorker(w, w.Player.Motor.X + 0.8, w.Player.Motor.Y);
            host.Hud.SetChromeVisible(true);
            PixelCapture.Isolate = true;
            yield return PixelWalk(outDir, "walk_label_iso_z2", 3, 2.0, 60);
            yield return PixelWalk(outDir, "walk_label_iso_z1p5", 4, -2.0, 60);
            PixelCapture.Isolate = false;
            host.Hud.SetChromeVisible(false);
            cam.Following = false;
            // My miner alone on the surface, standing in his own idle animation, camera still, isolated (QA X1, D-14): with
            // no root motion and no neighbour, every pixel that flips A, B, A is the pose on the pixel grid.
            PixelPlacePlayer(w, -14.0, 0.0);
            PixelCapture.Isolate = true;
            int[] standZooms = { 0, 3, 5 };
            for (int i = 0; i < standZooms.Length; i++)
            {
                cam.ZoomIndex = standZooms[i];
                cam.LookAt(w.Player.Motor.X, w.Player.Motor.Y + 0.6);
                yield return PixelFrames(outDir, "settle", 0, 60);
                yield return PixelFrames(outDir, "stand_iso_z" + ZoomName(cam, standZooms[i]), 120, 0);
            }
            PixelCapture.Isolate = false;
        }

        /// <summary>The wide zooms (p &lt; 1) over the crew: pans at two speeds, stills, a follow walk and zoom transitions.</summary>
        private IEnumerator PixelOverviewSet(string outDir)
        {
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            SetWeather(w, WeatherKind.Clear, 12);
            yield return PixelFrames(outDir, "settle", 0, 150);
            host.Hud.SetChromeVisible(false);
            cam.Following = false;
            yield return PixelBuildMine(outDir);
            int[] wide = { 6, 7, 8, 9 };
            for (int i = 0; i < wide.Length; i++)
            {
                int z = wide[i];
                cam.ZoomIndex = z;
                cam.LookAt(4.0, -9.0);
                yield return PixelFrames(outDir, "settle", 0, 60);
                yield return PixelPan(outDir, "crowd_pan_z" + ZoomName(cam, z) + "_slow", 0.37 / PixelPpm(cam, z), 0.0, 30);
                yield return PixelPan(outDir, "crowd_pan_z" + ZoomName(cam, z) + "_fast", 16.2 / PixelPpm(cam, z), 0.0, 30);
            }
            int[] still = { 7, 9 };
            for (int i = 0; i < still.Length; i++)
            {
                cam.ZoomIndex = still[i];
                cam.LookAt(9.0, -9.0);
                yield return PixelFrames(outDir, "settle", 0, 60);
                yield return PixelFrames(outDir, "crowd_still_z" + ZoomName(cam, still[i]), 60, 0);
            }
            PixelPlacePlayer(w, 12.0, -6.0);
            yield return PixelWalk(outDir, "walk_z0p5", 7, 12.0, 40);
            cam.Following = false;
            // Zoom transitions in the mine, every frame from the change on: holes and the LOD swap show here.
            int[,] steps = { { 4, 5 }, { 5, 7 }, { 7, 9 }, { 9, 4 } };
            for (int i = 0; i < steps.GetLength(0); i++)
            {
                cam.ZoomIndex = steps[i, 0];
                cam.LookAt(9.0, -9.0);
                yield return PixelFrames(outDir, "settle", 0, 60);
                cam.ZoomIndex = steps[i, 1];
                yield return PixelFrames(outDir, "zoomstep_mine_z" + ZoomName(cam, steps[i, 0]) + "_to_z" + ZoomName(cam, steps[i, 1]), 30, 0);
            }
        }

        private static double PixelPpm(CameraController cam, int z)
        {
            return cam.ZoomPixelsPerCell[z] * 100.0;
        }

        /// <summary>Puts my miner on the nearest standing place to (x, y), with no command left.</summary>
        private static void PixelPlacePlayer(GameWorld w, double x, double y)
        {
            int nx;
            int ny;
            w.Player.CancelAll(w);
            if (w.FindStandNodeNear(x, y + 0.5, out nx, out ny))
            {
                w.Player.Motor.PlaceAt(w.Nav, nx, ny);
            }
        }

        /// <summary>Follow camera at zoom z: settles 60 frames on the standing miner, then he walks dx metres while `count` frames are saved.</summary>
        private IEnumerator PixelWalk(string outDir, string scene, int z, double dx, int count)
        {
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            cam.ZoomIndex = z;
            cam.Following = true;
            yield return PixelFrames(outDir, "settle", 0, 60);
            w.Player.IssueMove(w, w.Player.Motor.X + dx, w.Player.Motor.Y + 0.5);
            yield return PixelFrames(outDir, scene, count, 1);
        }

        private IEnumerator PixelUntilStanding(int maxFrames)
        {
            for (int i = 0; i < maxFrames && host.World.Player.Motor.Mode != MotorMode.Idle; i++)
            {
                yield return null;
            }
        }

        private static string ZoomName(CameraController cam, int z)
        {
            return cam.ZoomPixelsPerCell[z].ToString("0.###", CultureInfo.InvariantCulture).Replace('.', 'p');
        }

        /// <summary>Lets the game run `wait` frames, then saves `count` consecutive frames named scene_NNN.png.</summary>
        private IEnumerator PixelFrames(string outDir, string scene, int count, int wait)
        {
            for (int i = 0; i < wait; i++)
            {
                yield return null;
            }
            for (int i = 0; i < count; i++)
            {
                SavePixelFrame(outDir, scene, i, count);
                yield return null;
            }
        }

        /// <summary>Moves the free camera by (dx, dy) metres a frame and saves every frame.</summary>
        private IEnumerator PixelPan(string outDir, string scene, double dx, double dy, int count)
        {
            CameraController cam = host.CameraCtl;
            for (int i = 0; i < count; i++)
            {
                SavePixelFrame(outDir, scene, i, count);
                // Moved now, applied by this frame's LateUpdate, captured at the next frame with everything else.
                cam.FocusX += dx;
                cam.FocusY += dy;
                yield return null;
            }
        }

        private void SavePixelFrame(string outDir, string scene, int i, int count)
        {
            CameraController cam = host.CameraCtl;
            string file = count == 1 ? scene + ".png" : scene + "_" + i.ToString("000") + ".png";
            ViewSize.Capture(Path.Combine(outDir, file));
            Vector3 p = cam.Cam.transform.position;
            CultureInfo inv = CultureInfo.InvariantCulture;
            pixelCsv.Append(pixelFrame).Append(',').Append(file).Append(',').Append(scene).Append(',').Append(cam.ZoomIndex).Append(',')
                .Append(cam.PixelsPerCell.ToString("R", inv)).Append(',').Append(cam.Cam.orthographicSize.ToString("R", inv)).Append(',')
                .Append(p.x.ToString("R", inv)).Append(',').Append(p.y.ToString("R", inv)).Append(',')
                .Append(cam.FocusX.ToString("R", inv)).Append(',').Append(cam.FocusY.ToString("R", inv)).Append(',')
                .Append(host.World.Player.Motor.X.ToString("R", inv)).Append(',').Append(host.World.Player.Motor.Y.ToString("R", inv)).Append(',')
                .Append(ViewSize.Width).Append(',').Append(ViewSize.Height);
            AppendPixelState(p);
            pixelCsv.AppendLine();
            pixelFrame++;
        }

        /// <summary>
        /// The appended columns, all read from what is drawn now (transforms placed by the last LateUpdate, the picture just
        /// saved): render camera and rig roots in absolute world pixels, offsets in screen pixels, terrain counters.
        /// </summary>
        private void AppendPixelState(Vector3 camPos)
        {
            CameraController cam = host.CameraCtl;
            GameWorld w = host.World;
            WorldOrigin o = GameBootstrap.Origin;
            CharacterViewManager chars = host.Characters;
            TerrainRenderer terrain = host.TerrainView;
            double ppm = cam.PixelsPerCell * 100.0;
            double ox = o.OriginMetersX;
            double oy = o.OriginMetersY;
            PixelCol((camPos.x + ox) * ppm);
            PixelCol((camPos.y + oy) * ppm);
            pixelCsv.Append(',').Append(cam.Following ? w.Player.Id : -1);
            Vector3 root;
            double sx;
            double sy;
            bool rig = chars.TryGetRig(w.Player.Id, out root, out sx, out sy);
            PixelColIf(rig, (root.x + ox) * ppm);
            PixelColIf(rig, (root.y + oy) * ppm);
            PixelColIf(rig, sx);
            PixelColIf(rig, sy);
            Vector3 me;
            bool meOn = chars.TryGetMeMarker(out me) && rig;
            PixelColIf(meOn, (me.x - root.x) * ppm);
            PixelColIf(meOn, (me.y - root.y) * ppm);
            // Three sample workers: the first visible ones in crew order.
            pixelSample.Clear();
            List<WorkerAgent> crew = w.Crew.Workers;
            int idle = 0;
            int walk = 0;
            int mine = 0;
            int other = 0;
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                if (!a.Visible)
                { continue; }
                if (pixelSample.Count < 3)
                {
                    pixelSample.Add(a.Id);
                }
                if (a.Anim == AnimState.Idle)
                {
                    idle++;
                }
                else if (a.Anim == AnimState.Walk || a.Anim == AnimState.Climb || a.Anim == AnimState.Ladder)
                {
                    walk++;
                }
                else if (a.Anim == AnimState.Mine)
                {
                    mine++;
                }
                else
                {
                    other++;
                }
            }
            for (int k = 0; k < 3; k++)
            {
                bool on = k < pixelSample.Count && chars.TryGetRig(pixelSample[k], out root, out sx, out sy);
                pixelCsv.Append(',');
                if (on)
                {
                    pixelCsv.Append(pixelSample[k]);
                }
                PixelColIf(on, sx);
                PixelColIf(on, sy);
                PixelColIf(on, (root.x + ox) * ppm);
                PixelColIf(on, (root.y + oy) * ppm);
            }
            if (pixelSky == null)
            {
                pixelSky = Object.FindAnyObjectByType<SkyRenderer>();
            }
            SkyRenderer sky = pixelSky;
            Vector3 sun = Vector3.zero;
            bool sunOn = sky != null && sky.TryGetSun(out sun);
            PixelColIf(sunOn, (sun.x - camPos.x) * ppm);
            PixelColIf(sunOn, (sun.y - camPos.y) * ppm);
            Vector3 band = Vector3.zero;
            bool bandOn = sky != null && sky.TryGetBand(out band);
            PixelColIf(bandOn, (band.x - camPos.x) * ppm);
            pixelCsv.Append(',').Append(terrain.CellsPerTexel).Append(',').Append(terrain.ResidentTexels)
                .Append(',').Append(terrain.HolesNotLoaded).Append(',').Append(terrain.HolesBase).Append(',').Append(terrain.HolesBudget)
                .Append(',').Append(terrain.UploadTexelsLastFrame).Append(',').Append(chars.VisibleCount)
                .Append(',').Append(terrain.ReqHash.ToString("x16"))
                .Append(',').Append(idle).Append(',').Append(walk).Append(',').Append(mine).Append(',').Append(other)
                .Append(',').Append(PixelCapture.Isolate ? 1 : 0).Append(',').Append(PixelCapture.RestPose ? 1 : 0);
            PixelCol(RenderView.Rx);
            PixelCol(RenderView.Ry);
            PixelCol(RenderView.PhaseX);
            PixelCol(RenderView.PhaseY);
            pixelCsv.Append(',').Append(RenderView.LockedX ? 1 : 0).Append(',').Append(RenderView.LockedY ? 1 : 0)
                .Append(',').Append(RenderView.Pops).Append(',').Append(RenderView.LateResolves);
            PixelCol(RenderView.CullX);
            PixelCol(RenderView.CullY);
            pixelCsv.Append(',').Append(CharacterVisualRig.OffsetsOnArtTexels ? 1 : 0).Append(',').Append(RenderView.BandsOnPixels ? 1 : 0);
            pixelCsv.Append(',').Append(CharacterVisualRig.PoseOnPixels ? 1 : 0);
            PixelCol(terrain.TickMs);
            pixelCsv.Append(',').Append(terrain.SyncBaseCells);
            PixelCol(terrain.ViewTexelBudget);
            pixelCsv.Append(',').Append(RenderView.Holds);
            pixelCsv.Append(',').Append(terrain.DrawsLastFrame).Append(',').Append(terrain.TimeCappedFrames);
            pixelCsv.Append(',').Append(terrain.CoveredViews).Append(',').Append(terrain.PlaceholderViews).Append(',').Append(terrain.PlaceholdersLastFrame)
                .Append(',').Append(terrain.DetailPendingViews).Append(',').Append(terrain.GoCreatesLastFrame);
            PixelCol(terrain.FogMs);
            PixelCol(terrain.FillMs);
            pixelCsv.Append(',').Append(terrain.PooledTexels).Append(',').Append(terrain.UnloadedDark);
        }

        /// <summary>
        /// -dmPixelSet bench (critique X6, E1b; DESIGN.md 5.3 budget A/B): the benchmark's test mine and crew, the free camera at
        /// -dmPixelZoom (index) panning 0.9 screens a second back and forth over the galleries for -dmSeconds, real time.
        /// Writes bench.csv (one row per frame) and bench.md (frame time percentiles, terrain cost, texels, uploads, GC).
        /// </summary>
        private IEnumerator PixelBench(string outDir)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            int workers;
            if (!int.TryParse(GameBootstrap.Arg("-dmCounts") ?? "", out workers))
            {
                workers = 1000;
            }
            int zoom;
            if (!int.TryParse(GameBootstrap.Arg("-dmPixelZoom") ?? "", out zoom))
            {
                zoom = 4;
            }
            float seconds;
            if (!float.TryParse(GameBootstrap.Arg("-dmSeconds") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out seconds))
            {
                seconds = 15f;
            }
            host.InitAll(null);
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            TerrainRenderer terrain = host.TerrainView;
            const double cx = 9.0;
            DebugWorldTools.BuildTestMine(w, cx, 5, true);
            w.Wallet.Earn(100000000);
            DebugWorldTools.BuyWithChain(w, "crew.recruit");
            for (int i = 0; i < 3; i++)
            {
                DebugWorldTools.BuyWithChain(w, "crew.range");
                DebugWorldTools.BuyWithChain(w, "crew.backpack");
            }
            for (int i = 0; i < workers; i++)
            {
                double side = (i % 2 == 0) ? 1 : -1;
                DebugWorldTools.SpawnWorker(w, cx + side * (2.4 + (i * 0.731) % 22.0), -(i % 5 + 1) * 6.0);
            }
            host.Hud.SetChromeVisible(false);
            cam.Following = false;
            cam.ZoomIndex = Mathf.Clamp(zoom, 0, cam.ZoomPixelsPerCell.Length - 1);
            cam.LookAt(cx, -14.0);
            float settle = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < settle)
            {
                yield return null;
            }
            double screenMeters = ViewSize.Width / PixelPpm(cam, cam.ZoomIndex);
            double speed = 0.9 * screenMeters;
            StringBuilder rows = new StringBuilder();
            rows.AppendLine("frame,ms,terrMs,uploadTexels,residentTexels,holesBudget,holesBase,holesNotLoaded,focusX");
            List<float> ms = new List<float>(8192);
            List<double> terrMs = new List<double>(8192);
            long uploads = 0;
            long residentMax = 0;
            int holeFrames = 0;
            int gc0 = System.GC.CollectionCount(0);
            float end = Time.realtimeSinceStartup + seconds;
            float turn = Time.realtimeSinceStartup + 4f;
            double dir = 1.0;
            int frame = 0;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                ms.Add(dt * 1000f);
                terrMs.Add(terrain.TickMs);
                uploads += terrain.UploadTexelsLastFrame;
                residentMax = System.Math.Max(residentMax, terrain.ResidentTexels);
                if (terrain.HolesBudget > 0)
                {
                    holeFrames++;
                }
                rows.Append(frame).Append(',').Append((dt * 1000f).ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                    .Append(terrain.TickMs.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(terrain.UploadTexelsLastFrame).Append(',')
                    .Append(terrain.ResidentTexels).Append(',').Append(terrain.HolesBudget).Append(',').Append(terrain.HolesBase).Append(',')
                    .Append(terrain.HolesNotLoaded).Append(',').Append(cam.FocusX.ToString("0.###", CultureInfo.InvariantCulture)).AppendLine();
                frame++;
                if (Time.realtimeSinceStartup >= turn)
                {
                    dir = -dir;
                    turn = Time.realtimeSinceStartup + 4f;
                }
                cam.FocusX += dir * speed * System.Math.Min(dt, 0.1f);
            }
            int gc = System.GC.CollectionCount(0) - gc0;
            ms.Sort();
            terrMs.Sort();
            double sum = 0;
            for (int i = 0; i < ms.Count; i++)
            {
                sum += ms[i];
            }
            StringBuilder md = new StringBuilder();
            CultureInfo inv = CultureInfo.InvariantCulture;
            md.AppendLine("# Pixel bench (pan 0.9 screens/s)");
            md.AppendLine();
            md.AppendLine("| view | zoom | workers | budget | frames | avg ms | P50 | P95 | P99 | max | terrain P50 / P95 / P99 / max ms | resident texels max | upload texels/frame | frames with budget holes | GC |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            md.Append("| ").Append(ViewSize.Width).Append('x').Append(ViewSize.Height).Append(" | ").Append(cam.PixelsPerCell.ToString("0.###", inv))
                .Append(" | ").Append(workers).Append(" | ").Append(terrain.ViewTexelBudget.ToString("0", inv)).Append(" | ").Append(ms.Count)
                .Append(" | ").Append((ms.Count > 0 ? sum / ms.Count : 0).ToString("0.00", inv))
                .Append(" | ").Append(PctF(ms, 0.5).ToString("0.00", inv)).Append(" | ").Append(PctF(ms, 0.95).ToString("0.00", inv))
                .Append(" | ").Append(PctF(ms, 0.99).ToString("0.00", inv)).Append(" | ").Append((ms.Count > 0 ? ms[ms.Count - 1] : 0).ToString("0.00", inv))
                .Append(" | ").Append(PctD(terrMs, 0.5).ToString("0.00", inv)).Append(" / ").Append(PctD(terrMs, 0.95).ToString("0.00", inv))
                .Append(" / ").Append(PctD(terrMs, 0.99).ToString("0.00", inv)).Append(" / ").Append((terrMs.Count > 0 ? terrMs[terrMs.Count - 1] : 0).ToString("0.00", inv))
                .Append(" | ").Append(residentMax).Append(" | ").Append(ms.Count > 0 ? uploads / ms.Count : 0)
                .Append(" | ").Append(holeFrames).Append(" | ").Append(gc).AppendLine(" |");
            File.WriteAllText(Path.Combine(outDir, "bench.md"), md.ToString());
            File.WriteAllText(Path.Combine(outDir, "bench.csv"), rows.ToString());
            Debug.Log("[DeepMine] Pixel bench done: " + ms.Count + " frames");
            yield return null;
            Application.Quit();
        }

        /// <summary>
        /// -dmPixelSet zoombench (fix round 2, QA C12 ③): the overview set's four zoom steps in its test mine and crew, no
        /// pictures saved, vsync off, every frame timed (real frame time and terrain Tick) with holes, stand-ins and views
        /// still at another detail. -dmPixelCycles rounds (default 4); the first round is cold (views and textures not made
        /// yet). Writes zoombench.csv (one row per frame, settle frames as step frame -1) and zoombench.md.
        /// </summary>
        private IEnumerator PixelZoomBench(string outDir)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            int cycles;
            if (!int.TryParse(GameBootstrap.Arg("-dmPixelCycles") ?? "", out cycles) || cycles < 1)
            {
                cycles = 4;
            }
            host.InitAll(null);
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            TerrainRenderer terrain = host.TerrainView;
            SetWeather(w, WeatherKind.Clear, 12);
            yield return PixelFrames(outDir, "settle", 0, 150);
            host.Hud.SetChromeVisible(false);
            cam.Following = false;
            yield return PixelBuildMine(outDir);
            int[,] steps = { { 4, 5 }, { 5, 7 }, { 7, 9 }, { 9, 4 } };
            int n = steps.GetLength(0);
            const int window = 45;
            const int settle = 60;
            CultureInfo inv = CultureInfo.InvariantCulture;
            StringBuilder rows = new StringBuilder();
            rows.AppendLine("cycle,step,from,to,frame,ms,terrMs,holesNotLoaded,holesBase,holesBudget,placeViews,placeNew,pending,covered,draws,goNew,fogMs,fillMs,uploadTexels,residentTexels,gc0,unloadedDark,reqMs,closedMs,goMs,baseMs,coverMs,firstMs,baseAllocs,baseAllocsTotal,waitMs,paints,ownBytes,fractional");
            double[,] maxMs = new double[cycles, n];
            double[,] maxTerr = new double[cycles, n];
            int[,] holeFrames = new int[cycles, n];
            int[,] reach = new int[cycles, n];
            int[,] placeMax = new int[cycles, n];
            List<float> still = new List<float>(cycles * n * settle);
            List<float> stepMs = new List<float>(cycles * n * window);
            int gc0 = System.GC.CollectionCount(0);
            for (int c = 0; c < cycles; c++)
            {
                for (int i = 0; i < n; i++)
                {
                    cam.ZoomIndex = steps[i, 0];
                    cam.LookAt(9.0, -9.0);
                    for (int f = -settle; f < window; f++)
                    {
                        if (f == 0)
                        {
                            cam.ZoomIndex = steps[i, 1];
                        }
                        yield return null;
                        // Resumed after Update: unscaledDeltaTime and TickMs are the frame before, the one with the change at f = 0.
                        float ms = Time.unscaledDeltaTime * 1000f;
                        int holes = terrain.HolesNotLoaded + terrain.HolesBase + terrain.HolesBudget;
                        if (f < 0)
                        {
                            if (f >= -settle / 2)
                            {
                                still.Add(ms);
                            }
                        }
                        else
                        {
                            stepMs.Add(ms);
                            maxMs[c, i] = System.Math.Max(maxMs[c, i], ms);
                            maxTerr[c, i] = System.Math.Max(maxTerr[c, i], terrain.TickMs);
                            placeMax[c, i] = System.Math.Max(placeMax[c, i], terrain.PlaceholderViews);
                            if (holes > 0)
                            {
                                holeFrames[c, i]++;
                            }
                            bool clean = holes == 0 && terrain.PlaceholderViews == 0 && terrain.DetailPendingViews == 0;
                            if (!clean)
                            {
                                reach[c, i] = f + 1;
                            }
                        }
                        rows.Append(c).Append(',').Append(i).Append(',').Append(steps[i, 0]).Append(',').Append(steps[i, 1]).Append(',').Append(f < 0 ? -1 : f)
                            .Append(',').Append(ms.ToString("0.###", inv)).Append(',').Append(terrain.TickMs.ToString("0.###", inv))
                            .Append(',').Append(terrain.HolesNotLoaded).Append(',').Append(terrain.HolesBase).Append(',').Append(terrain.HolesBudget)
                            .Append(',').Append(terrain.PlaceholderViews).Append(',').Append(terrain.PlaceholdersLastFrame).Append(',').Append(terrain.DetailPendingViews)
                            .Append(',').Append(terrain.CoveredViews).Append(',').Append(terrain.DrawsLastFrame).Append(',').Append(terrain.GoCreatesLastFrame)
                            .Append(',').Append(terrain.FogMs.ToString("0.###", inv)).Append(',').Append(terrain.FillMs.ToString("0.###", inv))
                            .Append(',').Append(terrain.UploadTexelsLastFrame).Append(',').Append(terrain.ResidentTexels).Append(',').Append(System.GC.CollectionCount(0) - gc0).Append(',').Append(terrain.UnloadedDark)
                            .Append(',').Append(terrain.ReqMs.ToString("0.###", inv)).Append(',').Append(terrain.ClosedMs.ToString("0.###", inv)).Append(',').Append(terrain.GoMs.ToString("0.###", inv))
                            .Append(',').Append(terrain.BaseMs.ToString("0.###", inv)).Append(',').Append(terrain.CoverMs.ToString("0.###", inv)).Append(',').Append(terrain.FirstPassMs.ToString("0.###", inv))
                            .Append(',').Append(terrain.BaseAllocsLastFrame).Append(',').Append(terrain.BaseAllocsTotal)
                            .Append(',').Append(terrain.WaitMs.ToString("0.###", inv)).Append(',').Append(terrain.PaintsInFlight).Append(',').Append(terrain.ManagedAllocBytes).Append(',').Append(terrain.FractionalViews).AppendLine();
                    }
                }
            }
            still.Sort();
            stepMs.Sort();
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Zoom step bench (vsync off, no pictures saved)");
            md.AppendLine();
            md.Append("view ").Append(ViewSize.Width).Append('x').Append(ViewSize.Height).Append(", cycles ").Append(cycles)
                .Append(", window ").Append(window).Append(" frames, still frames P50 ").Append(PctF(still, 0.5).ToString("0.00", inv))
                .Append(" ms, step frames P50 / P99 / max ").Append(PctF(stepMs, 0.5).ToString("0.00", inv)).Append(" / ").Append(PctF(stepMs, 0.99).ToString("0.00", inv))
                .Append(" / ").Append((stepMs.Count > 0 ? stepMs[stepMs.Count - 1] : 0f).ToString("0.00", inv)).Append(" ms, GC ").Append(System.GC.CollectionCount(0) - gc0).AppendLine();
            md.AppendLine();
            md.AppendLine("| step | cold max frame ms | cold terrain max ms | warm max frame ms | warm terrain max ms | frames with holes (all cycles) | stand-ins max | frames to full detail (cold / warm max) |");
            md.AppendLine("|---|---|---|---|---|---|---|---|");
            for (int i = 0; i < n; i++)
            {
                double warmMs = 0;
                double warmTerr = 0;
                int holesAll = 0;
                int placeAll = 0;
                int warmReach = 0;
                for (int c = 0; c < cycles; c++)
                {
                    holesAll += holeFrames[c, i];
                    placeAll = System.Math.Max(placeAll, placeMax[c, i]);
                    if (c == 0)
                    { continue; }
                    warmMs = System.Math.Max(warmMs, maxMs[c, i]);
                    warmTerr = System.Math.Max(warmTerr, maxTerr[c, i]);
                    warmReach = System.Math.Max(warmReach, reach[c, i]);
                }
                md.Append("| z").Append(ZoomName(cam, steps[i, 0])).Append(" -> z").Append(ZoomName(cam, steps[i, 1]))
                    .Append(" | ").Append(maxMs[0, i].ToString("0.0", inv)).Append(" | ").Append(maxTerr[0, i].ToString("0.0", inv))
                    .Append(" | ").Append(warmMs.ToString("0.0", inv)).Append(" | ").Append(warmTerr.ToString("0.0", inv))
                    .Append(" | ").Append(holesAll).Append(" | ").Append(placeAll)
                    .Append(" | ").Append(reach[0, i] >= window ? ">" + window : reach[0, i].ToString(inv)).Append(" / ").Append(warmReach >= window ? ">" + window : warmReach.ToString(inv)).AppendLine(" |");
            }
            File.WriteAllText(Path.Combine(outDir, "zoombench.md"), md.ToString());
            File.WriteAllText(Path.Combine(outDir, "zoombench.csv"), rows.ToString());
            Debug.Log("[DeepMine] Pixel zoom bench done");
            yield return null;
            Application.Quit();
        }

        private static float PctF(List<float> sorted, double p)
        {
            if (sorted.Count == 0)
            { return 0f; }
            return sorted[System.Math.Min(sorted.Count - 1, (int)(p * (sorted.Count - 1) + 0.5))];
        }

        private static double PctD(List<double> sorted, double p)
        {
            if (sorted.Count == 0)
            { return 0.0; }
            return sorted[System.Math.Min(sorted.Count - 1, (int)(p * (sorted.Count - 1) + 0.5))];
        }

        private void PixelCol(double v)
        {
            pixelCsv.Append(',').Append(v.ToString("R", CultureInfo.InvariantCulture));
        }

        private void PixelColIf(bool on, double v)
        {
            pixelCsv.Append(',');
            if (on)
            {
                pixelCsv.Append(v.ToString("R", CultureInfo.InvariantCulture));
            }
        }
    }
}
