using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DeepMine
{
    /// <summary>
    /// -dmPixelShots &lt;outDir&gt; -dmPixelSet cam [-dmCamEvery N] [-dmCamReduce]: follow camera traces (WP7e). Keys are
    /// device state events on a keyboard and a mouse added for the run (never the PC's own), on the fixed clock of the
    /// pixel review (1/60 s a frame). camera.csv has one row per frame: where my miner is, where the logical and the
    /// render camera are, where his body centre is on screen and how far the render camera sits from the logical one.
    /// A picture is saved every N frames (default 2). Scenes: walk right 5 s, reverse, stop; three jumps in a row; a
    /// fall down a 6 m pit; zoom steps while walking; peek, free pan and the return key; a panel over the miner; a lift ride.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private StringBuilder camCsv;
        private int camFrame;
        private int camEvery = 2;
        private bool camHave;
        private string camScene;
        private int camSceneFrame;
        private double camTargetX;
        private double camTargetY;
        private MotorMode camMode;
        private int camZoom;
        private bool camFollowing;

        private const string CamCsvHeader = "frame,scene,sceneFrame,file,dt,zoomIndex,pxPerM,following,mode,targetX,targetFootY,targetBodyY"
            + ",focusX,focusY,renderX,renderY,screenX,screenY,snapX,snapY,lambda,commit,fallLead,clampFrames,peek,shift,gliding,lockX,lockY,pops,holds";

        private IEnumerator CamTrace(string outDir)
        {
            Directory.CreateDirectory(outDir);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            int parsed;
            if (int.TryParse(GameBootstrap.Arg("-dmCamEvery") ?? "", out parsed) && parsed > 0)
            {
                camEvery = parsed;
            }
            camCsv = new StringBuilder();
            camCsv.AppendLine(CamCsvHeader);
            GameBootstrap.FixedStep = true;
            // The camera runs on the interface clock: the same frame split as the simulation (-dmFixedStepHz, default 60).
            UiTime.FixedStep = 1f / GameBootstrap.FixedStepHz;
            host.InitAll(null);
            if (GameBootstrap.Arg("-dmCamReduce") != null)
            {
                DeviceSettings.ReduceMotion = true;
            }
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            AgentMotor m = w.Player.Motor;
            SetWeather(w, WeatherKind.Clear, 12);
            cam.EdgeScrollEnabled = false;
            yield return Frames(150);
            // Open ground right of the camp picture, default zoom, following.
            double startX = cam.CampFrameMaxX + 8.0;
            PixelPlacePlayer(w, startX, 0.0);
            cam.ZoomIndex = 3;
            cam.Following = true;
            yield return Frames(90);
            // 1. Walk right 5 s, reverse 4 s, stop.
            CamKeys(Key.D);
            yield return CamRun(outDir, "walk_right", 300);
            CamKeys(Key.A);
            yield return CamRun(outDir, "walk_reverse", 240);
            CamKeys();
            yield return CamRun(outDir, "walk_stop", 90);
            // 2. Three jumps in a row to the right, then stop.
            CamKeys(Key.D);
            yield return CamRun(outDir, "jump_chain", 30);
            for (int j = 0; j < 3; j++)
            {
                int landings = m.Landings;
                CamKeys(Key.D, Key.Space);
                yield return CamRun(outDir, "jump_chain", 2);
                CamKeys(Key.D);
                for (int f = 0; f < 240 && m.Landings == landings; f++)
                {
                    yield return CamRun(outDir, "jump_chain", 1);
                }
                yield return CamRun(outDir, "jump_chain", 6);
            }
            CamKeys();
            yield return CamRun(outDir, "jump_chain", 90);
            // 3. A jump back the other way from a walk to the right (the storyboard's worst case for the lookahead).
            CamKeys(Key.D);
            yield return CamRun(outDir, "jump_reverse", 120);
            CamKeys(Key.A, Key.Space);
            yield return CamRun(outDir, "jump_reverse", 2);
            CamKeys(Key.A);
            yield return CamRun(outDir, "jump_reverse", 240);
            CamKeys();
            yield return CamRun(outDir, "jump_reverse", 60);
            // 4. Zoom steps while walking right.
            int[] zooms = { 2, 1, 0, 3, 4, 5, 3 };
            CamKeys(Key.D);
            yield return CamRun(outDir, "zoom_walk", 60);
            for (int z = 0; z < zooms.Length; z++)
            {
                cam.ZoomIndex = zooms[z];
                yield return CamRun(outDir, "zoom_walk", 45);
            }
            CamKeys();
            yield return CamRun(outDir, "zoom_walk", 60);
            // 5. A fall: a pit 1.2 m wide and 6 m deep ahead, walked into.
            double pitX = System.Math.Floor(m.X) + 3.0;
            DebugWorldTools.Carve(w, pitX, -6.0, pitX + 1.2, 0.0);
            yield return CamRun(outDir, "fall_shaft", 30);
            CamKeys(Key.D);
            for (int f = 0; f < 600 && m.Y > -5.9; f++)
            {
                yield return CamRun(outDir, "fall_shaft", 1);
            }
            CamKeys();
            yield return CamRun(outDir, "fall_shaft", 120);
            // 6. W and S while following (peek), then a middle-button drag frees the view, W and S pan it, F returns.
            PixelPlacePlayer(w, startX + 40.0, 0.0);
            cam.Following = true;
            yield return Frames(120);
            CamKeys(Key.W);
            yield return CamRun(outDir, "pan_return", 30);
            CamKeys();
            yield return CamRun(outDir, "pan_return", 30);
            CamKeys(Key.S);
            yield return CamRun(outDir, "pan_return", 30);
            CamKeys();
            yield return CamRun(outDir, "pan_return", 30);
            Vector2 centre = new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.5f);
            CamMouse(centre, false);
            yield return CamRun(outDir, "pan_return", 2);
            CamMouse(centre, true);
            yield return CamRun(outDir, "pan_return", 2);
            for (int f = 1; f <= 20; f++)
            {
                CamMouse(centre + new Vector2(-20f * f, 6f * f), true);
                yield return CamRun(outDir, "pan_return", 1);
            }
            CamMouse(centre + new Vector2(-400f, 120f), false);
            yield return CamRun(outDir, "pan_return", 10);
            CamKeys(Key.W);
            yield return CamRun(outDir, "pan_return", 40);
            CamKeys(Key.S);
            yield return CamRun(outDir, "pan_return", 20);
            CamKeys();
            yield return CamRun(outDir, "pan_return", 10);
            CamKeys(Key.F);
            yield return CamRun(outDir, "pan_return", 2);
            CamKeys();
            yield return CamRun(outDir, "pan_return", 100);
            // 7. A panel over the right 60 % of the view (the value the interface would report), then gone.
            cam.OccludedRightPixels = ViewSize.Width * 0.6f;
            yield return CamRun(outDir, "panel_shift", 60);
            cam.OccludedRightPixels = 0f;
            yield return CamRun(outDir, "panel_shift", 150);
            // 9. Wheel zoom steps (eased) while following: standing, then walking. The backdrop must only grow and shrink.
            PixelPlacePlayer(w, startX + 60.0, 0.0);
            cam.ZoomIndex = 4;
            cam.Following = true;
            yield return Frames(150);
            int[] wheel = { 1, 1, -1, -1, -1, -1, 1, 1 };
            yield return CamRun(outDir, "wheel_stand", 20);
            for (int z = 0; z < wheel.Length; z++)
            {
                cam.ZoomStep(wheel[z], centre);
                yield return CamRun(outDir, "wheel_stand", 30);
            }
            CamKeys(Key.D);
            yield return CamRun(outDir, "wheel_walk", 60);
            for (int z = 0; z < wheel.Length; z++)
            {
                cam.ZoomStep(wheel[z], centre);
                yield return CamRun(outDir, "wheel_walk", 30);
            }
            CamKeys();
            yield return CamRun(outDir, "wheel_walk", 60);
            // 10. The pointer lean: pointer resting off-centre while walking, sweeping while walking, sweeping while standing.
            cam.PointerLeanEnabled = true;
            CamMouse(centre + new Vector2(ViewSize.Width * 0.3f, ViewSize.Height * 0.2f), false);
            yield return CamRun(outDir, "lean_rest", 60);
            CamKeys(Key.D);
            yield return CamRun(outDir, "lean_rest", 180);
            for (int f = 0; f < 240; f++)
            {
                float t = f / 60f;
                CamMouse(centre + new Vector2(ViewSize.Width * 0.3f * Mathf.Cos(t * 2f), ViewSize.Height * 0.25f * Mathf.Sin(t * 3f)), false);
                yield return CamRun(outDir, "lean_sweep_walk", 1);
            }
            CamKeys();
            for (int f = 0; f < 180; f++)
            {
                float t = f / 60f;
                CamMouse(centre + new Vector2(ViewSize.Width * 0.3f * Mathf.Cos(t * 2f), ViewSize.Height * 0.25f * Mathf.Sin(t * 3f)), false);
                yield return CamRun(outDir, "lean_sweep_stand", 1);
            }
            cam.PointerLeanEnabled = false;
            yield return CamRun(outDir, "end", 1);
            File.WriteAllText(Path.Combine(outDir, "camera.csv"), camCsv.ToString());
            GameBootstrap.FixedStep = false;
            UiTime.FixedStep = 0f;
            Debug.Log("[DeepMine] Camera trace done: " + camFrame + " frames");
            yield return null;
            Application.Quit();
        }

        private void CamKeys(params Key[] keys)
        {
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(keys));
        }

        private void CamMouse(Vector2 position, bool middle)
        {
            MouseState s = new MouseState();
            s.position = position;
            s = s.WithButton(MouseButton.Middle, middle);
            InputSystem.QueueStateEvent(injMouse, s);
        }

        /// <summary>
        /// `count` frames of a scene. The camera of a frame is set in its LateUpdate, after this coroutine has run, so the
        /// row of a frame is written one frame later: the miner as he was sampled then, the camera and the picture as
        /// they are now (both are that frame's).
        /// </summary>
        private IEnumerator CamRun(string outDir, string scene, int count)
        {
            for (int i = 0; i < count; i++)
            {
                CamRow(outDir);
                GameWorld w = host.World;
                CameraController cam = host.CameraCtl;
                if (scene != camScene)
                {
                    camScene = scene;
                    camSceneFrame = 0;
                }
                camTargetX = w.Player.Motor.X;
                camTargetY = w.Player.Motor.Y;
                camMode = w.Player.Motor.Mode;
                camZoom = cam.ZoomIndex;
                camFollowing = cam.Following;
                camHave = true;
                yield return null;
            }
            // The last frame's row, before the script goes on (it may move the miner or wait unrecorded frames).
            CamRow(outDir);
        }

        private void CamRow(string outDir)
        {
            if (!camHave)
            { return; }
            camHave = false;
            CameraController cam = host.CameraCtl;
            CultureInfo inv = CultureInfo.InvariantCulture;
            WorldOrigin o = GameBootstrap.Origin;
            // As drawn: during a wheel zoom the picture is between two levels.
            double ppm = PixelGrid.PixelsPerMeter(cam.ShownPixelsPerCell);
            Vector3 p = cam.Cam.transform.position;
            double renderX = p.x + o.OriginMetersX;
            double renderY = p.y + o.OriginMetersY;
            double body = camTargetY + host.World.Defs.Balance.agentHeightMeters * 0.5;
            string file = "";
            if (camSceneFrame % camEvery == 0)
            {
                file = camScene + "_" + camSceneFrame.ToString("0000") + ".png";
                ViewSize.Capture(Path.Combine(outDir, file));
            }
            FollowCamera f = cam.Follow;
            camCsv.Append(camFrame).Append(',').Append(camScene).Append(',').Append(camSceneFrame).Append(',').Append(file).Append(',')
                .Append(UiTime.FixedStep.ToString("R", inv)).Append(',').Append(camZoom).Append(',').Append(ppm.ToString("R", inv)).Append(',')
                .Append(camFollowing ? 1 : 0).Append(',').Append(camMode).Append(',')
                .Append(camTargetX.ToString("R", inv)).Append(',').Append(camTargetY.ToString("R", inv)).Append(',').Append(body.ToString("R", inv)).Append(',')
                .Append(cam.FocusX.ToString("R", inv)).Append(',').Append(cam.FocusY.ToString("R", inv)).Append(',')
                .Append(renderX.ToString("R", inv)).Append(',').Append(renderY.ToString("R", inv)).Append(',')
                .Append(((camTargetX - renderX) * ppm + ViewSize.Width * 0.5).ToString("0.###", inv)).Append(',')
                .Append(((body - renderY) * ppm + ViewSize.Height * 0.5).ToString("0.###", inv)).Append(',')
                .Append(((renderX - cam.FocusX) * ppm).ToString("0.###", inv)).Append(',').Append(((renderY - cam.FocusY) * ppm).ToString("0.###", inv)).Append(',')
                .Append(f.Lambda.ToString("0.#####", inv)).Append(',').Append(f.Commit).Append(',').Append(f.FallLead ? 1 : 0).Append(',').Append(f.ClampFrames).Append(',')
                .Append(f.PeekNow.ToString("0.#####", inv)).Append(',').Append(f.ShiftNow.ToString("0.#####", inv)).Append(',').Append(f.Gliding ? 1 : 0).Append(',')
                .Append(RenderView.LockedX ? 1 : 0).Append(',').Append(RenderView.LockedY ? 1 : 0).Append(',').Append(RenderView.Pops).Append(',').Append(RenderView.Holds);
            camCsv.AppendLine();
            camFrame++;
            camSceneFrame++;
        }
    }
}
