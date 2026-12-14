using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>
    /// -dmDeployRun &lt;outDir&gt;: the crew list and the drag of a row into the world (WP7a, WP7c), with injected mouse
    /// events only (a mouse added to the Input System for the run; the PC's own devices are switched off). Pictures before,
    /// during and after the drag, and deploy_run.txt with what was checked. Started from here so the run needs no line in
    /// another bundle's dispatch table; best run windowless: -batchmode -dmOffscreen 1920x1080 -dmNewGame -dmSaveDir dir.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void DeployRunHook()
        {
            string dir = GameBootstrap.Arg("-dmDeployRun");
            if (dir == null)
            { return; }
            GameBootstrap boot = Object.FindFirstObjectByType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("[DeepMine] -dmDeployRun: no GameBootstrap in the scene");
                Application.Quit(3);
                return;
            }
            AutomationRunner r = boot.GetComponent<AutomationRunner>();
            if (r == null)
            {
                r = boot.gameObject.AddComponent<AutomationRunner>();
            }
            r.host = boot;
            r.StartCoroutine(r.DeployRun(dir));
        }

        private static readonly Vector3[] deployCorners = new Vector3[4];

        /// <summary>Screen pixel of a point inside a rect of the interface (fx, fy: 0..1 from its bottom left), on a screen or offscreen.</summary>
        private static Vector2 DeployPoint(RectTransform rt, float fx, float fy)
        {
            Canvas c = rt.GetComponentInParent<Canvas>().rootCanvas;
            Camera cam = c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
            rt.GetWorldCorners(deployCorners);
            Vector3 p = new Vector3(Mathf.Lerp(deployCorners[0].x, deployCorners[2].x, fx), Mathf.Lerp(deployCorners[0].y, deployCorners[2].y, fy), deployCorners[0].z);
            return RectTransformUtility.WorldToScreenPoint(cam, p);
        }

        private Vector2 DeployScreenOf(double x, double y)
        {
            Vector2 canvas = host.Hud.DeployWorldToCanvas(x, y);
            return canvas * (ViewSize.Width / Mathf.Max(1f, host.Hud.LogicalSize.x));
        }

        /// <summary>Row i taken by a sideways drag and carried to a screen point; the button stays down.</summary>
        private IEnumerator DeployHold(CrewList list, int i, Vector2 to, float settle)
        {
            Vector2 press = DeployPoint(list.RowRect(i), 0.42f, 0.5f);
            yield return MoveTo(press);
            yield return Button(false, true);
            yield return DragTo(press + new Vector2(-40f, 0f), 5);
            yield return DragTo(to, 10);
            if (settle > 0f)
            {
                yield return WaitReal(settle);
            }
        }

        /// <summary>W-L3: what ends a drag from outside (F10, focus, the sheet's own key), and the rows that change place.</summary>
        private IEnumerator DeployWl3(string outDir, StringBuilder log, HudController hud, GameWorld w, CameraController cam, CrewList list, double targetX)
        {
            log.AppendLine();
            log.AppendLine("W-L3 additions");
            Vector2 over = DeployScreenOf(targetX - 1.5, 0.05);
            // F10 while holding: the panel opens and the drag is given up (code review L2).
            WorkerAgent a = list.WorkerAt(1);
            string before = DeployWhere(a);
            long cancels = list.Deploy.Cancels;
            long drops = list.Deploy.Drops;
            yield return DeployHold(list, 1, over, 0.4f);
            bool held = DragDeploy.Active;
            yield return TapKey(Key.F10);
            yield return WaitReal(0.7f);
            yield return GShot(outDir, "wl3_f10_while_holding");
            Check(log, "F10 while holding opens the panel and gives the drag up: worker where he was, camera following", held && hud.Front.SystemOpen && !list.Deploy.Busy && !DragDeploy.Active && list.Deploy.Cancels == cancels + 1 && list.Deploy.Drops == drops && before == DeployWhere(a) && !cam.ExternalDrag, "held " + held + ", cancels " + list.Deploy.Cancels + ", drops " + list.Deploy.Drops + ", following " + cam.Following + ", " + DeployWhere(a));
            yield return Button(false, false);
            for (int i = 0; i < 3 && hud.Front.SystemOpen; i++)
            {
                yield return TapKey(Key.Escape);
                yield return WaitReal(0.3f);
            }
            if (hud.Panels.Open != PanelId.Crew)
            {
                hud.Panels.Show(PanelId.Crew);
            }
            yield return WaitReal(0.8f);
            // Focus lost while holding (code review M3). A windowless run has no focus to lose: the note is given by call.
            cancels = list.Deploy.Cancels;
            a = list.WorkerAt(1);
            before = DeployWhere(a);
            yield return DeployHold(list, 1, over, 0.4f);
            held = DragDeploy.Active;
            log.AppendLine("SCRIPT: DragDeploy.NoteFocusLost() called (the window of a batch run never loses focus)");
            list.Deploy.NoteFocusLost();
            yield return WaitReal(0.7f);
            Check(log, "focus lost while holding gives the drag up and drops nobody", held && !list.Deploy.Busy && list.Deploy.Cancels == cancels + 1 && list.Deploy.Drops == drops && before == DeployWhere(a), "held " + held + ", cancels " + list.Deploy.Cancels + ", " + DeployWhere(a));
            yield return Button(false, false);
            yield return WaitReal(0.3f);
            // The sheet closed by its key inside the 0.12 s fade (code review M2): open again, the rows must be there.
            yield return DeployHold(list, 1, over, 0f);
            yield return TapKey(Key.E);
            yield return WaitReal(0.6f);
            yield return Button(false, false);
            yield return WaitReal(0.3f);
            if (hud.Panels.Open != PanelId.Crew)
            {
                yield return TapKey(Key.E);
            }
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "wl3_sheet_reopened_after_fade");
            Check(log, "the sheet closed by its key during the drag fade shows its rows when opened again", hud.Panels.Open == PanelId.Crew && hud.Panels.ProbeSheetBodyAlpha > 0.99f && !list.Deploy.Busy, "open " + hud.Panels.Open + ", body alpha " + hud.Panels.ProbeSheetBodyAlpha.ToString("0.00", CultureInfo.InvariantCulture));
            list = hud.Panels.Crew;
            // A level that changes the order: the row slides to its place (0.18 s), and a first worker of a new ore stage is told once.
            yield return MoveTo(new Vector2(ViewSize.Width * 0.2f, ViewSize.Height * 0.3f));
            yield return WaitReal(0.3f);
            WorkerAgent low = list.WorkerAt(w.Crew.Count - 1);
            int from = low.Level;
            int to = 55;
            log.AppendLine("SCRIPT: the last row's worker set from Lv " + from + " to Lv " + to + " by call (Progression.Restore), the level-up notice raised by HudController.ProbeLevelUp");
            w.Progression.Restore(low, to, 0, low.StartLevel, low.EarnedXpMilli, low.SoldGrams);
            hud.ProbeLevelUp(low, from, to);
            yield return GShot(outDir, "wl3_level_changed");
            // The list sorts again within its one-second pass; the frames are taken from the frame the order changed.
            float sortBy = Time.realtimeSinceStartup + 3f;
            while (!ReferenceEquals(list.WorkerAt(0), low) && Time.realtimeSinceStartup < sortBy)
            {
                yield return null;
            }
            for (int i = 0; i < 8; i++)
            {
                galleryIndex++;
                ViewSize.Capture(Path.Combine(outDir, galleryIndex.ToString("00") + "_wl3_row_slide_f" + i.ToString("00", CultureInfo.InvariantCulture) + ".png"));
                yield return WaitReal(0.03f);
            }
            yield return WaitReal(0.6f);
            yield return GShot(outDir, "wl3_first_tier_toast");
            Check(log, "the worker whose level rose is the first row", ReferenceEquals(list.WorkerAt(0), low), "first row Lv " + (list.WorkerAt(0) != null ? list.WorkerAt(0).Level : -1));
        }

        private static string DeployWhere(WorkerAgent a)
        {
            return a.Motor.X.ToString("0.00", CultureInfo.InvariantCulture) + ", " + a.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture) + " " + a.State + " order " + a.Order;
        }

        private IEnumerator DeployRun(string outDir)
        {
            Directory.CreateDirectory(outDir);
            while (host.World == null || host.Hud == null || host.CameraCtl == null)
            {
                yield return null;
            }
            host.AutosaveEnabled = false;
            AutomationInput.Isolate("automation");
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputProbe.Open(Path.Combine(outDir, "probe.log"));
            GameWorld w = host.World;
            HudController hud = host.Hud;
            CameraController cam = host.CameraCtl;
            StringBuilder log = new StringBuilder();
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            TourCreatePointer();
            log.AppendLine("Crew list and drag-to-deploy run. Every pointer event was a state event queued for a mouse added to the Input");
            log.AppendLine("System for this run; it took the game's normal path (UI input module, crew row, DragDeploy). The PC's own devices");
            log.AppendLine("were switched off. No person looked at these frames: discoverability, gaze and fatigue are NOT RUN.");
            log.AppendLine("Screen " + ViewSize.Width + "x" + ViewSize.Height + (ViewSize.Offscreen ? " (offscreen)" : "") + ", zoom " + cam.PixelsPerCell.ToString("0.##", CultureInfo.InvariantCulture) + " px/cell.");
            SetWeather(w, WeatherKind.Clear, 12);
            w.Upgrades.SetLevel("crew.recruit", 1);
            int[] levels = { 34, 27, 19, 12, 7, 1, 20, 3 };
            for (int i = 0; i < levels.Length; i++)
            {
                DebugWorldTools.SpawnWorker(w, 5.0 + i * 0.6, 0.0, levels[i]);
            }
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                w.Crew.StopWork(w.Crew.Workers[i]);
            }
            log.AppendLine("Setup by function call (not input): hiring unlocked, " + levels.Length + " workers of levels 34, 27, 19, 12, 7, 1, 20, 3 placed beside the camp and told to stop (they stand still until one is put somewhere).");
            log.AppendLine();
            yield return WaitReal(2.0f);
            yield return GShot(outDir, "world_before");
            hud.Panels.Show(PanelId.Crew);
            yield return WaitReal(0.8f);
            CrewList list = hud.Panels.Crew;
            yield return GShot(outDir, "list_level_sorted");
            bool sorted = true;
            for (int i = 1; i < w.Crew.Count; i++)
            {
                WorkerAgent above = list.WorkerAt(i - 1);
                WorkerAgent below = list.WorkerAt(i);
                sorted &= above != null && below != null && (above.Level > below.Level || (above.Level == below.Level && above.Id < below.Id));
            }
            Check(log, "the list opens strongest first (level high to low, ties by hiring order)", sorted, "first row Lv " + (list.WorkerAt(0) != null ? list.WorkerAt(0).Level : -1));

            // --- 1. A sideways drag of a row takes its worker; on the sheet the portrait follows the pointer.
            WorkerAgent a = list.WorkerAt(2);
            RectTransform row = list.RowRect(2);
            string before = DeployWhere(a);
            Vector2 press = DeployPoint(row, 0.42f, 0.5f);
            yield return MoveTo(press);
            yield return WaitReal(0.2f);
            yield return GShot(outDir, "row_hover_grip");
            yield return Button(false, true);
            yield return DragTo(press + new Vector2(-60f, 4f), 6);
            Check(log, "a press that moves 60 px sideways on a row starts the drag", DragDeploy.Active && list.Deploy.Busy, "active: " + DragDeploy.Active);
            yield return GShot(outDir, "drag_on_sheet");

            // --- 2. Past the sheet's edge: the sheet fades, the worker stands where he would land.
            double targetX = w.Player.Motor.X - 2.5;
            Vector2 valid = DeployScreenOf(targetX, 0.05);
            yield return DragTo(valid, 16);
            yield return WaitReal(0.5f);
            Check(log, "over the world the pointer still counts as over the interface (no tool acts under the drag)", hud.PointerOverUi, null);
            yield return GShot(outDir, "drag_world_valid");
            Vector2 rock = DeployScreenOf(targetX, -1.6);
            yield return DragTo(rock, 8);
            yield return WaitReal(0.15f);
            yield return GShot(outDir, "drag_world_refused");
            yield return WaitReal(0.6f);
            yield return GShot(outDir, "drag_world_refused_words");
            yield return DragTo(DeployPoint(row, 0.6f, 0.5f), 12);
            yield return WaitReal(0.15f);
            yield return GShot(outDir, "drag_over_origin_strip");
            Check(log, "nothing has changed while the worker is only held", before == DeployWhere(a) && list.Deploy.Drops == 0, before + " -> " + DeployWhere(a));

            // --- 3. Released on a valid place: there in the same frame.
            yield return DragTo(valid, 12);
            yield return WaitReal(0.4f);
            long bag = a.Backpack.FreeGrams;
            int level = a.Level;
            yield return Button(false, false);
            WorldPoint foot = cam.ScreenToWorld(valid);
            Check(log, "releasing on open ground puts the worker there at once", list.Deploy.Drops == 1 && System.Math.Abs(a.Motor.X - foot.x) < 0.3, "worker at " + DeployWhere(a) + ", pointer at x " + foot.x.ToString("0.00", CultureInfo.InvariantCulture));
            Check(log, "pack and level are as they were, and the stopped worker has an order to work near the place", a.Backpack.FreeGrams == bag && a.Level == level && a.Order == WorkOrderMode.Nearby && !a.OrderStopped, DeployWhere(a));
            yield return GShot(outDir, "dropped_ring");
            yield return WaitReal(1.2f);
            yield return GShot(outDir, "after_drop_sheet_back");
            Check(log, "the drag is over and the sheet takes the pointer again", !list.Deploy.Busy && !DragDeploy.Active, "busy: " + list.Deploy.Busy);

            // --- 4. Right click while holding: nothing changes.
            WorkerAgent b = list.WorkerAt(0);
            RectTransform row0 = list.RowRect(0);
            string bBefore = DeployWhere(b);
            Vector2 press0 = DeployPoint(row0, 0.42f, 0.5f);
            yield return MoveTo(press0);
            yield return Button(false, true);
            yield return DragTo(press0 + new Vector2(-40f, 0f), 5);
            yield return DragTo(DeployScreenOf(targetX - 1.0, 0.05), 12);
            yield return WaitReal(0.4f);
            yield return Button(true, true);
            yield return Button(true, false);
            yield return GShot(outDir, "cancel_right_click");
            yield return Button(false, false);
            yield return WaitReal(0.5f);
            Check(log, "a right click while holding cancels: the worker is where he was", list.Deploy.Cancels >= 1 && list.Deploy.Drops == 1 && bBefore == DeployWhere(b) && !list.Deploy.Busy, bBefore + " -> " + DeployWhere(b));

            // --- 5. An up-down drag on a row is still the list's scroll, and a release on the sheet is no drop.
            long cancels = list.Deploy.Cancels;
            yield return MoveTo(press0);
            yield return Button(false, true);
            yield return DragTo(press0 + new Vector2(2f, 40f), 6);
            Check(log, "a press that moves up or down does not start a drag", !DragDeploy.Active, null);
            yield return Button(false, false);
            yield return MoveTo(press0);
            yield return Button(false, true);
            yield return DragTo(press0 + new Vector2(-50f, 0f), 6);
            yield return Button(false, false);
            yield return WaitReal(0.4f);
            Check(log, "released on the sheet without leaving it: cancelled, no drop", list.Deploy.Cancels == cancels + 1 && list.Deploy.Drops == 1, "cancels " + list.Deploy.Cancels + " drops " + list.Deploy.Drops);
            yield return GShot(outDir, "end");

            yield return DeployWl3(outDir, log, hud, w, cam, list, targetX);

            // --- 6. From twelve workers the list shows its order button: the menu, and the oldest-first order.
            for (int i = 0; i < 5; i++)
            {
                w.Crew.StopWork(DebugWorldTools.SpawnWorker(w, 4.0 - i * 0.6, 0.0, 5 + i * 9));
            }
            yield return MoveTo(new Vector2(300f, 300f));
            yield return WaitReal(1.2f);
            RectTransform sort = list.ProbeRect("crew_sort");
            Check(log, "with 13 workers the order button is shown", sort != null, null);
            if (sort != null)
            {
                yield return GShot(outDir, "list_13_resorted");
                yield return Click(DeployPoint(sort, 0.5f, 0.5f), false);
                yield return WaitReal(0.5f);
                yield return GShot(outDir, "sort_menu");
            }
            log.AppendLine();
            log.AppendLine("Result: " + checksPassed + " passed, " + checksFailed + " failed.");
            File.WriteAllText(Path.Combine(outDir, "deploy_run.txt"), log.ToString());
            yield return null;
            Application.Quit(checksFailed == 0 ? 0 : 4);
        }
    }
}
