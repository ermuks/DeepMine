using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

namespace DeepMine
{
    /// <summary>
    /// Development automation started by command-line flags on a player build or in the editor:
    ///   -dmBenchmark &lt;outDir&gt; [-dmCounts 1,20,100,500] [-dmSeconds 15]   real frame-time / GC / memory measurement
    ///   -dmCapture &lt;outDir&gt;                                             scripted screenshot tour
    ///   -dmMinePose &lt;outDir&gt;                                            close-up shots of strikes on open ground (swing check)
    ///   -dmPixelShots &lt;outDir&gt;                                         pixel-art review stills and fixed-clock frame runs
    ///   -dmDigFog &lt;outDir&gt;                                              shots of the dig command and the darkness overlay
    /// Uses dev tools (marks DevToolsUsed) and never writes into the player's normal save slot when -dmSaveDir is given.
    /// </summary>
    public sealed partial class AutomationRunner : MonoBehaviour
    {
        private GameBootstrap host;

        /// <summary>
        /// -dmMakeSave N -dmSaveDir dir: the workers were spawned at the camp in Awake; let them work for -dmMakeSaveSeconds
        /// of game time (default 60, run at 5x) so the save holds a dug mine and busy crews, then write slot0 and quit.
        /// </summary>
        private IEnumerator MakeSave()
        {
            float seconds = 60f;
            float parsed;
            if (float.TryParse(GameBootstrap.Arg("-dmMakeSaveSeconds") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                seconds = parsed;
            }
            host.SetSpeed(5f);
            double end = host.World.Clock.SimTime + seconds;
            while (host.World.Clock.SimTime < end)
            {
                yield return null;
            }
            host.SetSpeed(1f);
            host.SaveGame(true);
            Debug.Log("[DeepMine] Save written with " + host.World.Crew.Count + " workers");
            yield return null;
            Application.Quit();
        }

        public void Begin(GameBootstrap h)
        {
            host = h;
            host.AutosaveEnabled = false;
            // Whoever is using the PC must not steer a measurement (wheel zoom, clicks, keys).
            AutomationInput.Isolate("automation");
            string bench = GameBootstrap.Arg("-dmBenchmark");
            string cap = GameBootstrap.Arg("-dmCapture");
            string minePose = GameBootstrap.Arg("-dmMinePose");
            string digFog = GameBootstrap.Arg("-dmDigFog");
            string makeSave = GameBootstrap.Arg("-dmMakeSave");
            if (makeSave != null && GameBootstrap.Arg("-dmSaveDir") == null)
            {
                Debug.LogError("[DeepMine] -dmMakeSave needs -dmSaveDir (it never writes into the player save folder)");
                Application.Quit();
                return;
            }
            if (makeSave != null)
            {
                StartCoroutine(MakeSave());
            }
            else if (bench != null)
            {
                StartCoroutine(Benchmark(bench));
            }
            else if (cap != null)
            {
                StartCoroutine(Capture(cap));
            }
            else if (minePose != null)
            {
                StartCoroutine(MinePose(minePose));
            }
            else if (digFog != null)
            {
                StartCoroutine(DigFog(digFog));
            }
            else if (GameBootstrap.Arg("-dmControlShots") != null)
            {
                StartCoroutine(ControlShots(GameBootstrap.Arg("-dmControlShots")));
            }
            else if (GameBootstrap.Arg("-dmWallMoveShots") != null)
            {
                StartCoroutine(WallMoveShots(GameBootstrap.Arg("-dmWallMoveShots")));
            }
            else if (GameBootstrap.Arg("-dmCaveShots") != null)
            {
                StartCoroutine(CaveShots(GameBootstrap.Arg("-dmCaveShots")));
            }
            else if (GameBootstrap.Arg("-dmGallery") != null)
            {
                StartCoroutine(Gallery(GameBootstrap.Arg("-dmGallery")));
            }
            else if (GameBootstrap.Arg("-dmPoseSheet") != null)
            {
                StartCoroutine(PoseSheet(GameBootstrap.Arg("-dmPoseSheet")));
            }
            else if (GameBootstrap.Arg("-dmFirstRun") != null)
            {
                StartCoroutine(FirstRun(GameBootstrap.Arg("-dmFirstRun")));
            }
            else if (GameBootstrap.Arg("-dmInputRun") != null)
            {
                StartCoroutine(InputRun(GameBootstrap.Arg("-dmInputRun")));
            }
            else if (GameBootstrap.Arg("-dmJumpShots") != null)
            {
                StartCoroutine(JumpShots(GameBootstrap.Arg("-dmJumpShots")));
            }
            else if (GameBootstrap.Arg("-dmRecord") != null)
            {
                StartCoroutine(Record(GameBootstrap.Arg("-dmRecord")));
            }
            else if (GameBootstrap.Arg("-dmTutorialRun") != null)
            {
                StartCoroutine(TutorialRun(GameBootstrap.Arg("-dmTutorialRun")));
            }
            else if (GameBootstrap.Arg("-dmWorldShots") != null)
            {
                StartCoroutine(WorldShots(GameBootstrap.Arg("-dmWorldShots")));
            }
            else if (GameBootstrap.Arg("-dmPixelShots") != null)
            {
                StartCoroutine(PixelShots(GameBootstrap.Arg("-dmPixelShots")));
            }
            else if (GameBootstrap.Arg("-dmUiShots") != null)
            {
                StartCoroutine(UiShots(GameBootstrap.Arg("-dmUiShots")));
            }
            else if (GameBootstrap.Arg("-dmUiTour") != null)
            {
                StartCoroutine(UiTour(GameBootstrap.Arg("-dmUiTour")));
            }
            else if (GameBootstrap.Arg("-dmCompare") != null)
            {
                StartCoroutine(Compare(GameBootstrap.Arg("-dmCompare")));
            }
        }

        // ------------------------------------------------------------------ UI review (-dmUiShots <outDir>)

        private int uiShotIndex;

        private IEnumerator UShot(string dir, string name)
        {
            uiShotIndex++;
            yield return WaitReal(0.35f);
            yield return Shot(dir, uiShotIndex.ToString("00") + "_" + name + ".png");
        }

        /// <summary>
        /// Every HUD state, menu and window in under a minute, for layout review at any resolution and in both languages
        /// (-dmUiWorkers N sets the crew size, default 500; -dmUiEnglish starts in English).
        /// </summary>
        private IEnumerator UiShots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            if (GameBootstrap.HasArg("-dmUiEnglish"))
            {
                host.SetLanguage(Language.English);
            }
            GameWorld w = host.World;
            HudController hud = host.Hud;
            CameraController cam = host.CameraCtl;
            long clearSeg = 1;
            while (clearSeg < 4000 && !(w.Environment.WeatherAtSegment(clearSeg) == WeatherKind.Clear && IsDaytime(clearSeg * EnvironmentState.SegmentMinutes + 30.0)))
            {
                clearSeg++;
            }
            w.Clock.GameMinutes = clearSeg * EnvironmentState.SegmentMinutes + 30.0;
            yield return WaitReal(2.0f);
            yield return UShot(outDir, "hud_new_game");
            host.TutorialStep = TutorialController.Dig;
            yield return UShot(outDir, "tutorial_step1");
            host.EndTutorial();
            hud.OpenMoreMenu();
            yield return UShot(outDir, "menu_more");
            hud.Menu.Close();
            hud.OpenSpeedMenu();
            yield return UShot(outDir, "menu_speed");
            hud.Menu.Close();
            hud.TogglePlayerDetail();
            yield return UShot(outDir, "player_detail_open");
            hud.TogglePlayerDetail();
            hud.Panels.Show(PanelId.Recruit);
            yield return UShot(outDir, "recruit_locked");
            hud.Panels.Show(PanelId.Crew);
            yield return UShot(outDir, "crew_empty");
            hud.Panels.UpgradeTab = "Player";
            hud.Panels.Show(PanelId.Upgrades);
            // With the tooltip of a price that cannot be paid yet held up (how much is missing).
            hud.Panels.FlashBuyTip(2, 30f);
            yield return UShot(outDir, "upgrades_player_poor");
            hud.FlashTip(null, 0f);
            // Critique round 2 (f3, S2): the map of a mine not yet 20 m deep is the small one (numbered after the last picture).
            hud.Panels.Show(PanelId.Map);
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "75_map_young_mine.png");
            hud.Panels.Close();
            // The tutorial's other four steps, on the untouched mine (numbered after the last picture so the older
            // numbers stay): each earlier step is made a fact of the save for the picture and taken back afterwards.
            long minedAtStart = w.Player.LifetimeCellsMined;
            long salesAtStart = w.Sales.SalesCount;
            w.Player.LifetimeCellsMined = Math.Max(1, minedAtStart);
            host.TutorialStep = TutorialController.Sell;
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "65_tutorial_step2.png");
            w.Sales.SalesCount = Math.Max(1, salesAtStart);
            host.TutorialStep = TutorialController.Upgrade;
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "66_tutorial_step3.png");
            w.Upgrades.SetLevel("player.range", 1);
            host.TutorialStep = TutorialController.Unlock;
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "67_tutorial_step4.png");
            w.Upgrades.SetLevel("crew.recruit", 1);
            host.TutorialStep = TutorialController.Hire;
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "68_tutorial_step5.png");
            host.EndTutorial();
            w.Upgrades.SetLevel("crew.recruit", 0);
            w.Upgrades.SetLevel("player.range", 0);
            w.Sales.SalesCount = salesAtStart;
            w.Player.LifetimeCellsMined = minedAtStart;
            yield return WaitReal(0.3f);

            // A running mine with a real crew.
            int workers = 500;
            int parsed;
            if (int.TryParse(GameBootstrap.Arg("-dmUiWorkers") ?? "", out parsed))
            {
                workers = parsed;
            }
            const double cx = 9.0;
            DebugWorldTools.BuildTestMine(w, cx, 5, true);
            w.Wallet.Earn(141000000);
            DebugWorldTools.BuyWithChain(w, "crew.recruit");
            DebugWorldTools.BuyWithChain(w, "player.autoReturn");
            for (int i = 0; i < 3; i++)
            {
                DebugWorldTools.BuyWithChain(w, "crew.range");
                DebugWorldTools.BuyWithChain(w, "crew.backpack");
            }
            for (int i = 0; i < workers; i++)
            {
                int level = i % 5 + 1;
                double side = (i % 2 == 0) ? 1 : -1;
                DebugWorldTools.SpawnWorker(w, cx + side * (2.4 + (i * 0.731) % 22.0), -level * 6.0);
            }
            for (int i = 0; i < 3; i++)
            {
                w.Recruitment.Pending.Add(w.Recruitment.Generate(w.Recruitment.Serial++, 0, w.Clock.SimTime));
            }
            cam.ZoomIndex = 4;
            cam.LookAt(cx, -14.0);
            yield return WaitReal(6f);
            yield return UShot(outDir, "mine_zoom4");
            cam.ZoomIndex = 3;
            cam.LookAt(cx + 6.0, -12.0);
            yield return WaitReal(2.5f);
            yield return UShot(outDir, "mine_zoom3_numbers");
            cam.ZoomIndex = 6;
            cam.LookAt(cx, -14.0);
            yield return WaitReal(2.6f);
            yield return UShot(outDir, "mine_zoom6_area_totals");
            cam.ZoomIndex = 8;
            yield return WaitReal(2.6f);
            yield return UShot(outDir, "mine_zoom8_area_totals");
            cam.ZoomIndex = 4;
            // What took the place of the crew card and its strip: a count on the rail and the numbers in its tooltip.
            hud.FlashTip("crew", 30f);
            yield return UShot(outDir, "crew_tooltip");
            hud.FlashTip(null, 0f);
            hud.TogglePlayerDetail();
            yield return UShot(outDir, "player_detail_unlocked");
            hud.TogglePlayerDetail();

            hud.Panels.Show(PanelId.Crew);
            yield return UShot(outDir, "crew");
            // A row as it looks under the pointer (its three buttons) with its menu open.
            hud.Panels.Crew.OpenFirstRowMenu();
            yield return UShot(outDir, "crew_row_menu");
            hud.Menu.Close();
            hud.Panels.Crew.HoverFirstRow(false);
            // Ticked workers bring the bar of orders up; its work-mode menu opens above it.
            hud.Panels.Crew.SelectFirst(3);
            yield return UShot(outDir, "crew_bulk_bar");
            hud.Panels.Crew.SelectAllShown();
            hud.Panels.Crew.OpenBulkOrderMenu();
            yield return UShot(outDir, "crew_bulk_all_order_menu");
            hud.Menu.Close();
            hud.Panels.Crew.ClearSelection();
            // Four tabs since the first critique ("Economy" is the first row of "Player"). The third picture keeps its
            // number: it now shows a row's tooltip, which sits beside the sheet instead of over the next row.
            string[] tabs = { "Player", "Tools", "Tools", "Crew", "Facilities" };
            for (int i = 0; i < tabs.Length; i++)
            {
                hud.Panels.UpgradeTab = tabs[i];
                hud.Panels.Show(PanelId.Upgrades);
                if (i == 2)
                {
                    hud.Panels.FlashRowTip(1, 30f);
                    yield return UShot(outDir, "upgrades_row_tip_beside_sheet");
                    hud.FlashTip(null, 0f);
                    continue;
                }
                yield return UShot(outDir, "upgrades_" + tabs[i]);
            }
            hud.Panels.UpgradeTab = "Player";
            // Outpost bought: the build sheet and its build tool are shown as a player who may use them sees them.
            DebugWorldTools.BuyWithChain(w, "build.outpost");
            w.ApplyAllStats();
            PanelId[] panels = { PanelId.Build, PanelId.Recruit, PanelId.Map, PanelId.Log, PanelId.Settings, PanelId.Goal };
            for (int i = 0; i < panels.Length; i++)
            {
                // Settings with the key list and the developer tools unfolded here; folded in shot 35.
                hud.Panels.SetFoldsOpen(panels[i] == PanelId.Settings);
                hud.Panels.Show(panels[i]);
                yield return UShot(outDir, "panel_" + panels[i]);
            }
            hud.Panels.SetFoldsOpen(false);
            hud.Panels.Close();
            host.SetMode(InteractionMode.BuildOutpost);
            yield return UShot(outDir, "mode_outpost");
            host.SetMode(InteractionMode.Normal);
            hud.ShowToast(w.Defs.Loc.T("toast.saved"), Theme.Green);
            hud.ShowToast(w.Defs.Loc.F("toast.queue_full", w.Player.QueueLimit), Theme.Danger);
            host.TogglePause();
            yield return UShot(outDir, "paused_with_toasts");
            host.TogglePause();
            host.SetSpeed(5f);
            yield return UShot(outDir, "speed_x5");
            host.SetSpeed(1f);
            hud.SetChromeVisible(false);
            yield return UShot(outDir, "hud_hidden");
            hud.SetChromeVisible(true);
            hud.Panels.Show(PanelId.Settings);
            yield return UShot(outDir, "settings_folded");
            hud.Panels.Close();
            hud.Front.AskRestart();
            yield return UShot(outDir, "restart_question_in_game");
            hud.Front.CloseConfirm();
            host.OpenMainMenu();
            yield return UShot(outDir, "main_menu");
            hud.Front.AskRestart();
            yield return UShot(outDir, "main_menu_restart_question");
            hud.Front.CloseConfirm();
            host.CloseMainMenu();
            yield return UShot(outDir, "back_in_game");
            // Developer view of the UI kit (chips, dock, segmented controls, button states, sheet frame, tooltip, cursors):
            // once over the mine and once over the day sky, the two backdrops every surface has to read on.
            hud.ToggleKitGallery();
            yield return UShot(outDir, "kit_gallery_mine");
            cam.LookAt(cx, 7.0);
            yield return WaitReal(0.6f);
            yield return UShot(outDir, "kit_gallery_sky");
            hud.ToggleKitGallery();

            // HUD states of the redesign that have no older picture: demolition, the instant return locked and bought, a
            // full pack, three kinds of message.
            cam.ZoomIndex = 4;
            cam.LookAt(cx, -14.0);
            yield return WaitReal(1.0f);
            host.SetMode(InteractionMode.Demolish);
            yield return UShot(outDir, "mode_demolish");
            host.SetMode(InteractionMode.Normal);
            hud.FlashRecallLocked();
            yield return UShot(outDir, "recall_locked_tip");
            hud.FlashTip(null, 0f);
            DebugWorldTools.BuyWithChain(w, "player.recall");
            w.ApplyAllStats();
            MaterialDef ore = w.Defs.Materials.Get(1);
            if (ore != null && ore.MassGrams > 0)
            {
                w.Player.Backpack.Add(1, (long)(w.Player.Backpack.CapacityGrams * 0.93) / ore.MassGrams, ore.MassGrams);
            }
            yield return WaitReal(0.5f);
            hud.FlashTip("sell", 30f);
            yield return UShot(outDir, "recall_bought_pack_full");
            hud.FlashTip(null, 0f);
            hud.ShowToast(w.Defs.Loc.T("toast.bridge_removed"), Theme.Cyan);
            hud.ShowToast(w.Defs.Loc.T("fail.unreachable"), Theme.Danger);
            hud.ShowToast(w.Defs.Loc.T("toast.saved"), Theme.Green);
            hud.ShowToast(w.Defs.Loc.T("toast.saved"), Theme.Green);
            hud.ShowToast(w.Defs.Loc.T("toast.outpost_removed"), Theme.Cyan);
            yield return UShot(outDir, "toasts_three_roles");
            // No way out: the red chip above the capsule, with the details open under it and a tooltip on the time dock.
            w.Player.Motor.Isolated = true;
            hud.TogglePlayerDetail();
            hud.FlashTip("pause", 30f);
            yield return UShot(outDir, "rescue_chip_details");
            hud.FlashTip(null, 0f);
            hud.TogglePlayerDetail();
            w.Player.Motor.Isolated = false;
            // The same HUD over the bright day sky.
            cam.LookAt(cx, 7.0);
            hud.FlashTip("depth", 30f);
            yield return WaitReal(0.6f);
            yield return UShot(outDir, "hud_on_sky");
            hud.FlashTip(null, 0f);
            // A tutorial step being ticked off: the first step, done by decree (no ore was dug in this run).
            yield return WaitReal(3.2f);
            host.TutorialStep = TutorialController.Dig;
            yield return WaitReal(0.5f);
            long minedBefore = w.Player.LifetimeCellsMined;
            w.Player.LifetimeCellsMined = Math.Max(1, minedBefore);
            yield return UShot(outDir, "tutorial_step_done");
            w.Player.LifetimeCellsMined = minedBefore;
            host.EndTutorial();

            // Sheet states of the redesign: every sheet over the bright sky and over the mine, with the states a still
            // picture of the open sheet does not show (a lit row, a hovered row, a filter, a search, a comparison).
            cam.LookAt(cx, 7.0);
            yield return WaitReal(0.6f);
            hud.Panels.UpgradeTab = "Player";
            hud.Panels.Show(PanelId.Upgrades);
            yield return UShot(outDir, "sheet_upgrades_on_sky");
            // Where a locked tile or a locked HUD button leads: the row scrolled into view and lit.
            hud.Panels.FocusUpgrade("Facilities", "build.outpost");
            yield return WaitReal(0.15f);
            yield return Shot(outDir, (++uiShotIndex).ToString("00") + "_sheet_upgrades_row_lit.png");
            hud.Panels.Show(PanelId.Crew);
            hud.Panels.Crew.HoverFirstRow(true);
            hud.FlashTip("crew_row0_call", 30f);
            yield return UShot(outDir, "sheet_crew_on_sky_row_hover");
            hud.FlashTip(null, 0f);
            hud.Panels.Crew.HoverFirstRow(false);
            hud.Panels.Crew.SetStateFilter(1);
            yield return UShot(outDir, "sheet_crew_filter_mining");
            hud.Panels.Crew.SetStateFilter(0);
            hud.Panels.Crew.SetSearch(w.Crew.Workers.Count > 0 ? w.Crew.Workers[0].Name(w.Defs.Loc.IsKorean).Substring(0, 1) : "");
            yield return UShot(outDir, "sheet_crew_search");
            hud.Panels.Crew.SetSearch("zz");
            yield return UShot(outDir, "sheet_crew_no_match");
            hud.Panels.Crew.SetSearch("");
            hud.Panels.Show(PanelId.Recruit);
            hud.Panels.CompareNext();
            hud.Panels.HoldSelected();
            yield return UShot(outDir, "sheet_recruit_compare_hold");
            hud.Panels.HoldSelected();
            hud.Panels.Show(PanelId.Build);
            yield return UShot(outDir, "sheet_build_on_sky");
            hud.Panels.Show(PanelId.Log);
            yield return UShot(outDir, "sheet_log_on_sky");
            cam.LookAt(cx, -14.0);
            yield return WaitReal(0.8f);
            hud.Panels.Show(PanelId.Map);
            hud.Panels.Map.ZoomIn();
            hud.Panels.Map.ZoomIn();
            yield return UShot(outDir, "sheet_map_zoomed");
            hud.Panels.Close();
            // The tutorial card steps aside for a sheet that would cover it (and the paused chip goes with it).
            host.TutorialStep = TutorialController.Dig;
            yield return WaitReal(0.3f);
            hud.Panels.Show(PanelId.Recruit);
            host.TogglePause();
            yield return WaitReal(0.4f);
            yield return UShot(outDir, "tutorial_card_beside_sheet");
            hud.Panels.Show(PanelId.Map);
            yield return WaitReal(0.4f);
            yield return UShot(outDir, "tutorial_card_under_chips");
            host.TogglePause();
            host.EndTutorial();
            // Nobody waiting to be hired.
            w.Recruitment.Pending.Clear();
            hud.Panels.Show(PanelId.Recruit);
            yield return UShot(outDir, "sheet_recruit_empty");
            hud.Panels.Close();
            // States added by the first critique (65-68 are the tutorial steps taken at the start).
            uiShotIndex = 68;
            cam.LookAt(cx, -14.0);
            w.Player.Backpack.Clear();
            MaterialDef soil = w.Defs.Materials.Get(1);
            if (soil != null && soil.MassGrams > 0)
            {
                w.Player.Backpack.Add(1, (long)(w.Player.Backpack.CapacityGrams * 0.45) / soil.MassGrams, soil.MassGrams);
            }
            yield return WaitReal(0.5f);
            // Ore in the pack, not yet full: the sell button names what it will bring.
            yield return UShot(outDir, "sell_with_cargo");
            // No way out, details closed: the rescue button right above the capsule, with its tooltip.
            w.Player.Motor.Isolated = true;
            yield return WaitReal(0.4f);
            hud.FlashTip("rescue", 30f);
            yield return UShot(outDir, "rescue_button");
            hud.FlashTip(null, 0f);
            w.Player.Motor.Isolated = false;
            // The crew sheet opened while someone needs a hand (one worker held "stuck" by decree for the picture):
            // the rail shows its red dot and the sheet opens on those who wait.
            if (w.Crew.Workers.Count > 0)
            {
                WorkerAgent held = w.Crew.Workers[0];
                for (int i = 0; i < 45; i++)
                {
                    held.State = WorkerState.Stuck;
                    yield return null;
                }
                hud.Panels.Show(PanelId.Crew);
                for (int i = 0; i < 30; i++)
                {
                    held.State = WorkerState.Stuck;
                    yield return null;
                }
                yield return Shot(outDir, (++uiShotIndex).ToString("00") + "_crew_opened_on_waiting.png");
            }
            hud.Panels.Close();
            // Critique round 2 (f1): the building markers by night, and none of them zoomed far out.
            uiShotIndex = 72;
            Facility camp = w.Facilities.HQ;
            if (camp != null)
            {
                // A nearly full pack: the sale points are marked whatever was sold already.
                MaterialDef dirt = w.Defs.Materials.Get(1);
                w.Player.Backpack.Clear();
                if (dirt != null && dirt.MassGrams > 0)
                {
                    w.Player.Backpack.Add(1, (long)(w.Player.Backpack.CapacityGrams * 0.95) / dirt.MassGrams, dirt.MassGrams);
                }
                SetWeather(w, WeatherKind.Clear, 22);
                cam.ZoomIndex = 4;
                cam.LookAt(camp.x + 2.0, 1.6);
                yield return WaitReal(1.2f);
                yield return Shot(outDir, (++uiShotIndex).ToString("00") + "_markers_night.png");
                cam.ZoomIndex = 7;
                yield return WaitReal(0.8f);
                yield return Shot(outDir, (++uiShotIndex).ToString("00") + "_camp_zoomed_out_no_markers.png");
            }
            // Critique round 2 (f3): sheet states 75 (taken at the start) to 80, then what the sheets cost per frame.
            uiShotIndex = 75;
            cam.ZoomIndex = 4;
            cam.LookAt(cx, -14.0);
            w.Player.Backpack.Clear();
            // A resume with its life story opened (S4: folded by default).
            for (int i = 0; i < 3; i++)
            {
                w.Recruitment.Pending.Add(w.Recruitment.Generate(w.Recruitment.Serial++, 0, w.Clock.SimTime));
            }
            hud.Panels.Show(PanelId.Recruit);
            hud.Panels.SetHistoryOpen(true);
            yield return UShot(outDir, "recruit_history_open");
            hud.Panels.SetHistoryOpen(false);
            // A build tile under the pointer (its fill and the place glyph, S7) and a structure row's tooltip.
            hud.Panels.Show(PanelId.Build);
            hud.Panels.HoverBuildTile(0, true);
            hud.FlashTip("build_row0", 30f);
            yield return UShot(outDir, "build_tile_hover_row_tip");
            hud.FlashTip(null, 0f);
            hud.Panels.HoverBuildTile(0, false);
            // The crew sorted by state, twice 2.2 s apart: the rows keep their order between the refreshes (P1).
            hud.Panels.Show(PanelId.Crew);
            hud.Panels.Crew.SetStateFilter(0);
            hud.Panels.Crew.SetSort(3);
            yield return UShot(outDir, "crew_sorted_by_state_a");
            yield return WaitReal(2.2f);
            yield return Shot(outDir, (++uiShotIndex).ToString("00") + "_crew_sorted_by_state_b.png");
            hud.Panels.Crew.SetSort(0);
            hud.Panels.Close();
            // Critique round 3 (g1): my miner's diamond and "나" plate with workers beside him (B1).
            uiShotIndex = 80;
            if (camp != null && w.Crew.Workers.Count >= 3)
            {
                PlayerAgent me = w.Player;
                DebugWorldTools.SpawnWorker(w, me.Motor.X + 1.1, me.Motor.Y);
                DebugWorldTools.SpawnWorker(w, me.Motor.X - 1.4, me.Motor.Y);
                SetWeather(w, WeatherKind.Clear, 12);
                cam.ZoomIndex = 3;
                cam.LookAt(me.Motor.X, me.Motor.Y + 1.2);
                yield return WaitReal(1.2f);
                yield return Shot(outDir, (++uiShotIndex).ToString("00") + "_me_marker_crowd.png");
            }
            // Critique round 3 (g2): the hiring step of the tutorial while the money is short and once it is reached
            // (A3; the unlock taken back for the picture), and what my miner is doing in the portrait's tooltip (E1).
            uiShotIndex = 83;
            int hireLevel = w.Upgrades.Level("crew.recruit");
            System.Numerics.BigInteger cash = w.Wallet.BalanceCents;
            w.Upgrades.SetLevel("crew.recruit", 0);
            w.Wallet.BalanceCents = 14000;
            cam.ZoomIndex = 4;
            cam.LookAt(cx, -14.0);
            // Paused: the crew's sales would reach the price before the picture.
            host.TogglePause();
            host.TutorialStep = TutorialController.Unlock;
            yield return WaitReal(0.6f);
            yield return UShot(outDir, "tutorial_hire_short");
            w.Wallet.BalanceCents = 50000;
            yield return WaitReal(0.6f);
            yield return UShot(outDir, "tutorial_hire_reached");
            host.EndTutorial();
            host.TogglePause();
            w.Upgrades.SetLevel("crew.recruit", hireLevel);
            w.Wallet.BalanceCents = cash;
            MaterialDef stone = w.Defs.Materials.Get(1);
            if (stone != null && stone.MassGrams > 0)
            {
                w.Player.Backpack.Clear();
                w.Player.Backpack.Add(1, (long)(w.Player.Backpack.CapacityGrams * 0.5) / stone.MassGrams, stone.MassGrams);
            }
            w.Player.IssueSell(w, null);
            yield return WaitReal(0.4f);
            hud.FlashTip("portrait", 30f);
            yield return UShot(outDir, "portrait_tip_state");
            hud.FlashTip(null, 0f);
            // The cost is measured over the mine, as before these pictures (and before g3's, which change the mine's state).
            cam.ZoomIndex = 4;
            cam.LookAt(cx, -14.0);
            yield return UiPerf(outDir, hud, w);
            // Critique round 3 (g3): the facility unlocks before they are bought, as a row (what it unlocks, where it is
            // built and what building costs) and as a Build tile (the build cost, and the unlock on a line of its own; A1);
            // the Recruit sheet with one applicant (the resume alone, D5); a purchase's tick held at the button's left end
            // (A4). The unlocks are taken back for the pictures only.
            uiShotIndex = 86;
            int outpostLevel = w.Upgrades.Level("build.outpost");
            w.Upgrades.SetLevel("build.outpost", 0);
            hud.Panels.UpgradeTab = "Facilities";
            hud.Panels.Show(PanelId.Upgrades);
            yield return UShot(outDir, "upgrades_facility_unlocks");
            hud.Panels.Show(PanelId.Build);
            yield return UShot(outDir, "build_tiles_locked");
            hud.Panels.Close();
            w.Upgrades.SetLevel("build.outpost", outpostLevel);
            while (w.Recruitment.Pending.Count > 1)
            {
                w.Recruitment.Pending.RemoveAt(w.Recruitment.Pending.Count - 1);
            }
            if (w.Recruitment.Pending.Count == 0)
            {
                w.Recruitment.Pending.Add(w.Recruitment.Generate(w.Recruitment.Serial++, 0, w.Clock.SimTime));
            }
            hud.Panels.Show(PanelId.Recruit);
            yield return UShot(outDir, "recruit_one_applicant");
            hud.Panels.UpgradeTab = "Player";
            hud.Panels.Show(PanelId.Upgrades);
            yield return WaitReal(0.3f);
            w.Wallet.Earn(100000000);
            yield return WaitReal(0.2f);
            RectTransform buy = hud.ProbeRect("up_buy0");
            if (buy != null)
            {
                buy.GetComponentInChildren<UnityEngine.UI.Button>().onClick.Invoke();
            }
            yield return WaitReal(0.2f);
            yield return Shot(outDir, (++uiShotIndex).ToString("00") + "_purchase_tick_held.png");
            hud.Panels.Close();
            // Critique round 4 (h1): the toasts in two lines (T1: host sentences split at " · " under one in a line, and a
            // long one wrapped), the depth tooltip in two lines (H8), the HUD on the night sky (H4), floats kept inside the
            // safe box when zoomed in (W4).
            uiShotIndex = 90;
            cam.ZoomIndex = 4;
            cam.LookAt(cx, -14.0);
            yield return WaitReal(0.4f);
            hud.ShowToast(w.Defs.Loc.T("toast.saved"), Theme.Positive);
            hud.ShowToast(w.Defs.Loc.T("toast.crew_too_hard"), Theme.Info);
            hud.ShowToast(w.Defs.Loc.T("fail.unreachable"), Theme.Danger);
            yield return UShot(outDir, "toasts_two_lines");
            yield return WaitReal(3.6f);
            hud.ShowToast(w.Defs.Loc.T("up.player.power.d").Replace("\n", " "), Theme.Info);
            yield return UShot(outDir, "toast_wrapped");
            hud.FlashTip("depth", 30f);
            yield return UShot(outDir, "depth_tip_two_lines");
            hud.FlashTip(null, 0f);
            yield return WaitReal(3.2f);
            SetWeather(w, WeatherKind.Clear, 23);
            cam.LookAt(cx, 8.0);
            yield return WaitReal(1.0f);
            yield return UShot(outDir, "hud_on_night_sky");
            SetWeather(w, WeatherKind.Clear, 12);
            cam.ZoomIndex = 1;
            cam.LookAt(cx, -14.0);
            yield return WaitReal(0.6f);
            WorldPoint corner = cam.ScreenToWorld(new Vector2(ViewSize.Width - 4f, ViewSize.Height - 4f));
            WorldPoint railSide = cam.ScreenToWorld(new Vector2(ViewSize.Width - 30f, ViewSize.Height * 0.5f));
            WorldPoint lowLeft = cam.ScreenToWorld(new Vector2(10f, 30f));
            hud.SpawnFloat(corner.x, corner.y, "+12 " + w.Defs.Loc.T("tip.depth_word"), Theme.Bone, 3f);
            hud.SpawnFloat(railSide.x, railSide.y, "+$1,250", Theme.Amber, 3f);
            hud.SpawnFloat(lowLeft.x, lowLeft.y, w.Defs.Loc.T("fail.too_hard"), Theme.Danger, 3f);
            yield return UShot(outDir, "floats_in_safe_box");
            cam.ZoomIndex = 4;
            // Critique round 4 (h2): a log line cut short, whole in its row's tooltip (S3), and the Build sheet with nothing
            // built (S2: the building tiles alone, three since bridges; every lift and underground sale point is taken down first).
            uiShotIndex = 97;
            cam.ZoomIndex = 2;
            cam.LookAt(cx, 2.0);
            hud.Panels.Show(PanelId.Log);
            yield return WaitReal(0.4f);
            hud.FlashTip("log_cut0", 30f);
            yield return UShot(outDir, "log_row_cut_tip");
            hud.FlashTip(null, 0f);
            hud.Panels.Close();
            IList<Facility> standing = w.Facilities.All;
            for (int i = standing.Count - 1; i >= 0; i--)
            {
                if (standing[i].kind == FacilityKind.Outpost)
                {
                    w.DemolishOutpost(standing[i]);
                }
            }
            hud.Panels.Show(PanelId.Build);
            yield return UShot(outDir, "build_nothing_built");
            hud.Panels.Close();
            // Bridges (owner request): the bridge tile under the pointer, the tool in hand (chip and hint), a bridge over a
            // chasm (built by function call) with my miner walking across it, the planks close up, and its row in the sheet.
            uiShotIndex = 100;
            double bx = BridgeSceneX;
            BridgeScene(w, bx, true);
            SetWeather(w, WeatherKind.Clear, 12);
            cam.ZoomIndex = 5;
            cam.LookAt(bx + 6.0, -7.0);
            hud.Panels.Show(PanelId.Build);
            yield return UShot(outDir, "build_bridge_tile");
            hud.Panels.Close();
            // The bridge tool was taken out of the game.
            host.SetMode(InteractionMode.Normal);
            yield return UShot(outDir, "mode_bridge");
            host.SetMode(InteractionMode.Normal);
            w.Player.IssueMove(w, bx + 10.5, -6.0);
            yield return WaitReal(2.6f);
            yield return UShot(outDir, "bridge_walked_across");
            cam.ZoomIndex = 1;
            cam.LookAt(bx + 3.4, -5.6);
            yield return WaitReal(0.4f);
            yield return UShot(outDir, "bridge_planks_closeup");
            cam.ZoomIndex = 5;
            cam.LookAt(bx + 6.0, -7.0);
            hud.Panels.Show(PanelId.Build);
            yield return UShot(outDir, "build_bridge_row");
            hud.Panels.Close();
            File.WriteAllText(Path.Combine(outDir, "ui_snap.txt"), "snap " + (UiSnap.Enabled ? "on" : "off") + ", scale " + hud.UiScale + ", text and icon meshes built " + UiSnap.Built + ", off the pixel grid by more than 0.1 px " + UiSnap.OffGrid + "\n");
            Application.Quit();
        }

        /// <summary>
        /// What the sheets cost: 3 s of real frames with no sheet, the crew sheet (sorted by state) and the map, with no
        /// frame cap (vsync off), the mean and worst frame, and the managed heap growth per frame (all of the game, not
        /// only the UI; the growth between collections is summed).
        /// </summary>
        private IEnumerator UiPerf(string outDir, HudController hud, GameWorld w)
        {
            StringBuilder s = new StringBuilder();
            int vsync = QualitySettings.vSyncCount;
            int target = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            s.AppendLine("UI cost with " + w.Crew.Count + " workers at " + ViewSize.Width + "x" + ViewSize.Height + ", no frame cap, 3 s of real frames each:");
            // No sheet between the two sheets and after them: the game itself changes over the run (sales, paths).
            hud.Panels.Close();
            yield return WaitReal(0.6f);
            yield return MeasureFrames(s, "no sheet open        ");
            hud.Panels.Show(PanelId.Crew);
            hud.Panels.Crew.SetSort(3);
            yield return WaitReal(0.6f);
            yield return MeasureFrames(s, "crew sheet, by state ");
            hud.Panels.Crew.SetSort(0);
            hud.Panels.Close();
            yield return WaitReal(0.6f);
            yield return MeasureFrames(s, "no sheet open        ");
            hud.Panels.Show(PanelId.Map);
            yield return WaitReal(0.6f);
            yield return MeasureFrames(s, "map sheet            ");
            hud.Panels.Close();
            yield return WaitReal(0.6f);
            yield return MeasureFrames(s, "no sheet open        ");
            QualitySettings.vSyncCount = vsync;
            Application.targetFrameRate = target;
            File.WriteAllText(Path.Combine(outDir, "ui_perf.txt"), s.ToString());
        }

        private IEnumerator MeasureFrames(StringBuilder s, string label)
        {
            int frames = 0;
            float sum = 0f;
            float worst = 0f;
            long bytes = 0;
            long heap = GC.GetTotalMemory(false);
            int collections = GC.CollectionCount(0);
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                frames++;
                sum += dt;
                worst = Mathf.Max(worst, dt);
                long now = GC.GetTotalMemory(false);
                if (now > heap)
                {
                    bytes += now - heap;
                }
                heap = now;
            }
            CultureInfo inv = CultureInfo.InvariantCulture;
            s.AppendLine(label + ": " + frames + " frames, mean " + (sum / Mathf.Max(1, frames) * 1000f).ToString("0.00", inv) + " ms, worst " + (worst * 1000f).ToString("0.0", inv) + " ms, " + (bytes / Mathf.Max(1, frames)).ToString(inv) + " bytes of heap growth per frame, " + (GC.CollectionCount(0) - collections) + " gen-0 collections");
        }

        // ------------------------------------------------------------------ pose sheet (-dmPoseSheet <outDir>)

        private struct PoseCell
        {
            public AnimState State;
            public float Cycle;
            public float Swing;
            public Vector2 Strike;
            public int Facing;
            public int Variant;
            public string Tool;

            public PoseCell(AnimState state, float cycle, float swing, float sx, float sy, int facing, int variant, string tool)
            {
                State = state;
                Cycle = cycle;
                Swing = swing;
                Strike = new Vector2(sx, sy);
                Facing = facing;
                Variant = variant;
                Tool = tool;
            }
        }

        /// <summary>
        /// Every animation state of the rig, frozen at chosen phases, side by side above the camp: five poses per row, two
        /// rows per page. Reviews proportions, joints and the tool grip without waiting for the simulation to produce them.
        /// </summary>
        private IEnumerator PoseSheet(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            long clearSeg = 1;
            while (clearSeg < 4000 && !(w.Environment.WeatherAtSegment(clearSeg) == WeatherKind.Clear && IsDaytime(clearSeg * EnvironmentState.SegmentMinutes + 30.0)))
            {
                clearSeg++;
            }
            w.Clock.GameMinutes = clearSeg * EnvironmentState.SegmentMinutes + 30.0;
            yield return WaitReal(2.5f);
            host.Hud.SetChromeVisible(false);
            float impact = w.Defs.Balance.swingImpactFraction;
            List<PoseCell> cells = new List<PoseCell>();
            for (int v = 0; v < 7; v++)
            {
                cells.Add(new PoseCell(AnimState.Idle, 0f, 0f, 0f, 0f, v % 2 == 0 ? 1 : -1, v, null));
            }
            cells.Add(new PoseCell(AnimState.Ride, 0f, 0f, 0f, 0f, 1, 0, null));
            cells.Add(new PoseCell(AnimState.Unload, 0f, 0f, 0f, 0f, 1, 2, null));
            cells.Add(new PoseCell(AnimState.Fall, 0f, 0f, 0f, 0f, 1, 3, null));
            for (int i = 0; i < 8; i++)
            {
                cells.Add(new PoseCell(AnimState.Walk, i / 8f, 0f, 0f, 0f, i < 6 ? 1 : -1, i % 7, null));
            }
            for (int i = 0; i < 2; i++)
            {
                cells.Add(new PoseCell(AnimState.Climb, i / 2f + 0.25f, 0f, 0f, 0f, 1, 4, null));
            }
            for (int i = 0; i < 4; i++)
            {
                cells.Add(new PoseCell(AnimState.Ladder, i / 4f, 0f, 0f, 0f, i < 3 ? 1 : -1, 3, null));
            }
            float[] swings = { 0.2f, impact * 0.64f, impact + 0.01f, impact + 0.1f, 0.85f };
            float[][] targets = { new[] { 0.9f, 0.15f }, new[] { 1.0f, 1.0f }, new[] { 0.7f, 2.0f }, new[] { 0.5f, -0.3f } };
            for (int t = 0; t < targets.Length; t++)
            {
                for (int i = 0; i < swings.Length; i++)
                {
                    cells.Add(new PoseCell(AnimState.Mine, 0f, swings[i], targets[t][0], targets[t][1], t == 3 ? -1 : 1, t, null));
                }
            }
            // Each other tool: carried, then its own use from start to finish (two targets: ahead and at the feet).
            // The pickaxe is the only tool: no other tool's sheet.
            string[] tools = new string[0];
            float[] toolSwings = { 0.12f, impact * 0.6f, impact - 0.04f, impact + 0.01f, impact + 0.12f, 0.8f, 0.96f };
            for (int t = 0; t < tools.Length; t++)
            {
                cells.Add(new PoseCell(AnimState.Idle, 0f, 0f, 0f, 0f, 1, 5, tools[t]));
                cells.Add(new PoseCell(AnimState.Walk, 0.25f, 0f, 0f, 0f, 1, 5, tools[t]));
                cells.Add(new PoseCell(AnimState.Walk, 0.5f, 0f, 0f, 0f, 1, 5, tools[t]));
                for (int i = 0; i < toolSwings.Length; i++)
                {
                    cells.Add(new PoseCell(AnimState.Mine, 0f, toolSwings[i], 0.95f, 0.7f, 1, 6, tools[t]));
                }
                for (int i = 0; i < toolSwings.Length; i++)
                {
                    cells.Add(new PoseCell(AnimState.Mine, 0f, toolSwings[i], 0.7f, 0.05f, i == 6 ? -1 : 1, 1 + t, tools[t]));
                }
                while (cells.Count % 10 != 0)
                {
                    cells.Add(new PoseCell(AnimState.Idle, 0f, 0f, 0f, 0f, -1, 2, tools[t]));
                }
            }
            // The tools that go with the dig level: one whole use per page, ten moments in order, for a cell ahead, at the
            // feet and overhead. Read left to right, top row first, as the frames of the motion.
            // The shovel and power drill are gone: the pickaxe is the only tool.
            string[] levelTools = new string[0];
            float[] strip = { 0.04f, impact * 0.3f, impact * 0.6f, impact * 0.85f, impact + 0.005f, impact + 0.07f, impact + 0.16f, impact + 0.25f, impact + 0.34f, 0.95f };
            float[][] stripTargets = { new[] { 0.9f, 0.45f }, new[] { 0.55f, -0.05f }, new[] { 0.6f, 1.55f }, new[] { 0.15f, -0.08f } };
            for (int t = 0; t < levelTools.Length; t++)
            {
                for (int g = 0; g < stripTargets.Length; g++)
                {
                    for (int i = 0; i < strip.Length; i++)
                    {
                        cells.Add(new PoseCell(AnimState.Mine, 0f, strip[i], stripTargets[g][0], stripTargets[g][1], g == 3 ? -1 : 1, 1 + t, levelTools[t]));
                    }
                }
                for (int i = 0; i < 8; i++)
                {
                    cells.Add(new PoseCell(AnimState.Walk, i / 8f, 0f, 0f, 0f, i < 6 ? 1 : -1, 1 + t, levelTools[t]));
                }
                cells.Add(new PoseCell(AnimState.Idle, 0f, 0f, 0f, 0f, 1, 1 + t, levelTools[t]));
                cells.Add(new PoseCell(AnimState.Climb, 0.25f, 0f, 0f, 0f, 1, 1 + t, levelTools[t]));
            }
            // Added after every older page, so those keep their numbers: each variant seen from behind on the frame (a
            // hold and a change of hands), then facing left at rest, falling and building.
            for (int v = 0; v < 7; v++)
            {
                cells.Add(new PoseCell(AnimState.Ladder, v % 2 == 0 ? 0.25f : 0f, 0f, 0f, 0f, v % 2 == 0 ? 1 : -1, v, null));
            }
            cells.Add(new PoseCell(AnimState.Idle, 0f, 0f, 0f, 0f, -1, 0, null));
            cells.Add(new PoseCell(AnimState.Fall, 0f, 0f, 0f, 0f, -1, 0, null));
            cells.Add(new PoseCell(AnimState.Build, 0f, impact + 0.01f, 0.5f, 0.6f, 1, 0, null));
            while (cells.Count % 10 != 0)
            {
                cells.Add(new PoseCell(AnimState.Idle, 0f, 0f, 0f, 0f, 1, 0, null));
            }
            // The three key motions, four moments each (ready, raise, hit, follow-through), then the throw in ten moments.
            float[] keys = { 0.02f, impact * 0.6f, impact + 0.005f, impact + 0.3f };
            for (int i = 0; i < 4; i++)
            {
                cells.Add(new PoseCell(AnimState.Mine, 0f, keys[i], 0.75f, 0.0f, 1, 0, "shovel"));
            }
            cells.Add(new PoseCell(AnimState.Idle, 0f, 0f, 0f, 0f, 1, 0, "shovel"));
            for (int i = 0; i < 4; i++)
            {
                cells.Add(new PoseCell(AnimState.Mine, 0f, keys[i], 0.75f, 0.0f, 1, 0, null));
            }
            cells.Add(new PoseCell(AnimState.Idle, 0f, 0f, 0f, 0f, 1, 0, null));
            float wind = CharacterVisualRig.ThrowWind;
            float[] throws = { 0.02f, wind * 0.2f, wind * 0.5f, wind * 0.85f, wind, wind + 0.05f, wind + 0.12f, wind + 0.3f, 0.8f, 0.97f };
            for (int i = 0; i < throws.Length; i++)
            {
                cells.Add(new PoseCell(AnimState.Throw, 0f, throws[i], 0.9f, 0.35f, 1, 0, null));
            }
            StringBuilder tips = new StringBuilder("page,cell,variant,tool,swing,strikeX,strikeY,facing,tipErrorMeters,tipErrorPixels,impactMissMeters,impactMissPixels\n");
            host.CameraCtl.ZoomIndex = 3;
            const double baseX = 60.0;
            const double baseY = 30.0;
            Transform root = new GameObject("PoseSheet").transform;
            var parts = new MinerPartAtlas();
            Texture2D dot = new Texture2D(1, 1);
            dot.SetPixel(0, 0, Color.white);
            dot.Apply();
            Sprite dotSprite = Sprite.Create(dot, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            float scale = w.Defs.Balance.VisualScale;
            int page = 0;
            // Optional close-up loop. Render both complete rigs through the actual player
            // camera so texture sampling, facing, layering and fractional poses are visible.
            if (GameBootstrap.HasArg("-dmMotionFrames") && ViewSize.Offscreen)
            {
                var walk = Instantiate(host.Catalog.characterPrefabs[2], root).GetComponent<CharacterVisualRig>();
                var dig = Instantiate(host.Catalog.characterPrefabs[0], root).GetComponent<CharacterVisualRig>();
                walk.UseDots(parts, 2);
                dig.UseDots(parts, 0);
                RenderMaterials.ApplyLit(walk);
                RenderMaterials.ApplyLit(dig);
                walk.transform.localScale = dig.transform.localScale = new Vector3(scale, scale, 1f);
                walk.transform.position = GameBootstrap.Origin.ToUnity(baseX - 1.06, baseY - .65, 0f);
                dig.transform.position = GameBootstrap.Origin.ToUnity(baseX + .87, baseY - .65, 0f);
                host.CameraCtl.LookAt(baseX, baseY);
                yield return WaitReal(.4f);
                for (int i = 0; i < 60; i++)
                {
                    float u = i / 60f;
                    walk.Pose(AnimState.Walk, 1, u * 2f, i * .02f, 0f, impact, Vector2.zero);
                    dig.Pose(AnimState.Mine, 1, 0f, i * .02f, u, impact, new Vector2(.4f, -.005f));
                    ViewSize.Capture(Path.Combine(outDir, "motion", i.ToString("00") + ".png"));
                    yield return null;
                }
            }
            for (int start = 0; start < cells.Count; start += 10)
            {
                for (int i = root.childCount - 1; i >= 0; i--)
                {
                    Destroy(root.GetChild(i).gameObject);
                }
                for (int i = start; i < Math.Min(cells.Count, start + 10); i++)
                {
                    PoseCell c = cells[i];
                    int col = (i - start) % 5;
                    int row = (i - start) / 5;
                    GameObject go = Instantiate(host.Catalog.characterPrefabs[c.Variant], root);
                    CharacterVisualRig rig = go.GetComponent<CharacterVisualRig>();
                    rig.UseDots(parts, c.Variant);
                    RenderMaterials.ApplyLit(rig);
                    go.transform.localScale = new Vector3(scale, scale, 1f);
                    go.transform.position = GameBootstrap.Origin.ToUnity(baseX + (col - 2) * 1.8, baseY + (row == 0 ? 0.35 : -1.85), 0f);
                    if (c.Tool != null)
                    {
                        ToolDef td = w.Defs.GetTool(c.Tool);
                        rig.SetTool(td != null ? host.Catalog.Sprite(td.sprite) : null, CharacterVisualRig.StyleOf(c.Tool));
                    }
                    if (c.State == AnimState.Mine)
                    {
                        // The cell being worked, 3 cm across: the tool's point has to be on it at the impact.
                        GameObject mark = new GameObject("Strike");
                        mark.transform.SetParent(root, false);
                        mark.transform.position = go.transform.position + new Vector3(c.Strike.x * c.Facing, c.Strike.y, -0.01f);
                        mark.transform.localScale = new Vector3(0.03f, 0.03f, 1f);
                        SpriteRenderer sr = mark.AddComponent<SpriteRenderer>();
                        sr.sprite = dotSprite;
                        sr.color = new Color(1f, 0.1f, 0.6f, 1f);
                        sr.sortingOrder = 30000;
                    }
                    float inv = 1f / scale;
                    // A different moment for each figure, so the rattling tools are caught at different points of their shake.
                    Transform held = rig.Joint(RigJoint.Pickaxe);
                    bool measured = c.State == AnimState.Mine && held != null;
                    Vector2 grip = c.Tool == null || c.Tool == "shovel" ? rig.SwingTip : CharacterVisualRig.TipOf(c.Tool == "powerdrill" ? ToolStyle.PowerDrill : CharacterVisualRig.StyleOf(c.Tool));
                    Vector3 cell = go.transform.position + new Vector3(c.Strike.x * c.Facing, c.Strike.y, 0f);
                    float impactMiss = 0f;
                    if (measured)
                    {
                        // The same figure at the very moment of the impact: how far the tool's point is from the cell then.
                        rig.Pose(c.State, c.Facing, c.Cycle, 0.4f + i * 0.013f, impact, impact, c.Strike * inv);
                        impactMiss = Vector2.Distance(held.TransformPoint(grip), cell);
                    }
                    rig.Pose(c.State, c.Facing, c.Cycle, 0.4f + i * 0.013f, c.Swing, impact, c.Strike * inv);
                    if (measured)
                    {
                        // And at the moment shown.
                        Vector3 tip = held.TransformPoint(grip);
                        float miss = Vector2.Distance(tip, cell);
                        tips.Append(page).Append(',').Append(i - start).Append(',').Append(c.Variant).Append(',').Append(c.Tool ?? "pickaxe").Append(',').Append(c.Swing.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                            .Append(c.Strike.x.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(c.Strike.y.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(c.Facing).Append(',')
                            .Append(miss.ToString("0.0000", CultureInfo.InvariantCulture)).Append(',').Append((miss * RenderView.PixelsPerMeter).ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                            .Append(impactMiss.ToString("0.0000", CultureInfo.InvariantCulture)).Append(',').Append((impactMiss * RenderView.PixelsPerMeter).ToString("0.00", CultureInfo.InvariantCulture)).Append('\n');
                    }
                }
                host.CameraCtl.LookAt(baseX, baseY);
                yield return WaitReal(0.4f);
                yield return Shot(outDir, "pose_" + page.ToString("00") + ".png");
                page++;
            }
            // Every tool against the rim of the reach the game allows, at the impact: how far the point is from the cell and
            // how far the body left the floor to get there.
            StringBuilder rim = new StringBuilder("tool,angleDegrees,strikeX,strikeY,impactMissMeters,impactMissDots,liftMeters\n");
            // The pickaxe is the only tool.
            string[] rimTools = { null };
            for (int t = 0; t < rimTools.Length; t++)
            {
                GameObject go = Instantiate(host.Catalog.characterPrefabs[0], root);
                CharacterVisualRig rig = go.GetComponent<CharacterVisualRig>();
                rig.UseDots(parts, 0);
                go.transform.localScale = new Vector3(scale, scale, 1f);
                go.transform.position = GameBootstrap.Origin.ToUnity(baseX, baseY, 0f);
                Vector2 point = rig.SwingTip;
                if (rimTools[t] != null)
                {
                    ToolDef td = w.Defs.GetTool(rimTools[t]);
                    rig.SetTool(td != null ? host.Catalog.Sprite(td.sprite) : null, CharacterVisualRig.StyleOf(rimTools[t]));
                    point = CharacterVisualRig.TipOf(CharacterVisualRig.StyleOf(rimTools[t]));
                }
                Transform held = rig.Joint(RigJoint.Pickaxe);
                Transform pelvis = rig.Joint(RigJoint.Pelvis);
                rig.Pose(AnimState.Mine, 1, 0f, 0.4f, 0f, impact, new Vector2(0.6f, 0.3f) / scale);
                float restY = pelvis.position.y;
                for (int deg = -75; deg <= 90; deg += 15)
                {
                    float r = (float)w.Defs.Balance.reachMeters;
                    Vector2 strike = new Vector2(Mathf.Max(0.05f, r * Mathf.Cos(deg * Mathf.Deg2Rad)), (float)w.Defs.Balance.reachOriginHeight + r * Mathf.Sin(deg * Mathf.Deg2Rad));
                    rig.Pose(AnimState.Mine, 1, 0f, 0.4f, impact, impact, strike / scale);
                    float miss = Vector2.Distance(held.TransformPoint(point), go.transform.position + new Vector3(strike.x, strike.y, 0f));
                    rim.Append(rimTools[t] ?? "pickaxe").Append(',').Append(deg).Append(',').Append(strike.x.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(strike.y.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                        .Append(miss.ToString("0.0000", CultureInfo.InvariantCulture)).Append(',').Append((miss * MinerPartAtlas.Ppu / scale).ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                        .Append((pelvis.position.y - restY).ToString("0.0000", CultureInfo.InvariantCulture)).Append('\n');
                }
                Destroy(go);
            }
            File.WriteAllText(Path.Combine(outDir, "reach.csv"), rim.ToString());
            File.WriteAllText(Path.Combine(outDir, "tips.csv"), tips.ToString());
            parts.Dispose();
            Application.Quit();
        }

        // ------------------------------------------------------------------ tutorial run (-dmTutorialRun <outDir>)

        private IEnumerator WaitStep(GameWorld w, int step, float seconds, System.Text.StringBuilder log)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds && !FrontEnd.StepDone(w, step))
            {
                yield return null;
            }
            log.AppendLine("step " + (step + 1) + " result present: " + FrontEnd.StepDone(w, step) + " after " + (Time.realtimeSinceStartup - start).ToString("0.0", CultureInfo.InvariantCulture) + " s, card now at step " + (host.TutorialStep + 1));
        }

        /// <summary>Waits until the tutorial stands at that step (facts are read five times a second), at most seconds.</summary>
        private IEnumerator WaitCard(int step, float seconds)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds && host.TutorialStep != step)
            {
                yield return null;
            }
        }

        /// <summary>
        /// Plays the opening the way a new player is led through it, with the same orders the mouse gives: dig, sell at the
        /// camp, buy an upgrade, unlock hiring, hire. Each step must be finished by its real result; opening a window must
        /// not finish anything. Then saves, loads and compares. The money for unlocking hiring is given (stated in the log):
        /// earning it by hand takes minutes and is not what is being checked.
        /// The tutorial has eight steps (TutorialController: walk, jump, dig, sell, upgrade, unlock, hire, place); the
        /// "step N result" lines count the mine's five facts (FrontEnd.StepDone), the checks name the tutorial's step.
        /// </summary>
        private IEnumerator TutorialRun(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            HudController hud = host.Hud;
            PlayerAgent p = w.Player;
            System.Text.StringBuilder log = new System.Text.StringBuilder();
            SetWeather(w, WeatherKind.Clear, 12);
            host.CameraCtl.ZoomIndex = 3;
            host.TutorialStep = TutorialController.Move;
            yield return WaitReal(2.0f);
            Check(log, "left alone for 2 s the tutorial stays at its first step, walking", host.TutorialStep == TutorialController.Move, "step " + host.TutorialStep);
            yield return GShot(outDir, "step1_asked_dig");
            host.RightClickAt(p.Motor.X + 1.2, -0.05);
            yield return WaitStep(w, 0, 25f, log);
            yield return WaitCard(TutorialController.Sell, 3f);
            Check(log, "a dig ordered with the mouse passes walk, jump and dig: selling is asked next", FrontEnd.StepDone(w, 0) && host.TutorialStep == TutorialController.Sell, "step " + host.TutorialStep);
            yield return WaitReal(0.5f);
            yield return GShot(outDir, "step1_done_mark");
            yield return WaitReal(4.0f);
            log.AppendLine("backpack before sale: " + p.Backpack.MassGrams + " g, money " + w.Wallet.BalanceCents + " c, sales " + w.Sales.SalesCount);
            yield return GShot(outDir, "step2_asked_sell");
            p.CancelAll(w);
            p.IssueSell(w, w.Facilities.HQ);
            yield return WaitStep(w, 1, 40f, log);
            yield return WaitCard(TutorialController.Upgrade, 3f);
            Check(log, "a sale ends the sell step: an upgrade is asked next", FrontEnd.StepDone(w, 1) && host.TutorialStep == TutorialController.Upgrade, "sales " + w.Sales.SalesCount + ", step " + host.TutorialStep);
            yield return WaitReal(0.5f);
            log.AppendLine("after sale: backpack " + p.Backpack.MassGrams + " g, money " + w.Wallet.BalanceCents + " c, sales " + w.Sales.SalesCount);
            yield return GShot(outDir, "step2_done_mark");
            yield return WaitReal(1.5f);
            hud.Panels.UpgradeTab = "Player";
            hud.Panels.Show(PanelId.Upgrades);
            yield return WaitReal(1.0f);
            log.AppendLine("upgrade window open, nothing bought: step 3 result present = " + FrontEnd.StepDone(w, 2) + " (must be False), card at step " + (host.TutorialStep + 1));
            Check(log, "opening the upgrade window finishes nothing", !FrontEnd.StepDone(w, 2) && host.TutorialStep == TutorialController.Upgrade, "step " + host.TutorialStep);
            yield return GShot(outDir, "step3_window_open_not_done");
            string before = w.Wallet.BalanceCents.ToString();
            float rangeBefore = w.Upgrades.Value("player.range");
            bool bought = DebugWorldTools.BuyWithChain(w, "player.range");
            w.ApplyAllStats();
            log.AppendLine("bought player.range: " + bought + ", money " + before + " -> " + w.Wallet.BalanceCents + " c, value " + rangeBefore + " -> " + w.Upgrades.Value("player.range"));
            hud.Panels.Show(PanelId.Upgrades);
            yield return WaitStep(w, 2, 5f, log);
            yield return WaitCard(TutorialController.Unlock, 3f);
            Check(log, "buying one upgrade ends the upgrade step: unlocking hiring is asked next", bought && host.TutorialStep == TutorialController.Unlock, "bought " + bought + ", step " + host.TutorialStep);
            yield return WaitReal(0.5f);
            yield return GShot(outDir, "step3_done_mark");
            hud.Panels.Close();
            yield return WaitReal(1.5f);
            hud.Panels.Show(PanelId.Recruit);
            yield return WaitReal(0.8f);
            log.AppendLine("recruit window open while locked: step 4 result present = " + FrontEnd.StepDone(w, 3) + " (must be False)");
            Check(log, "asking for the hiring window while it is locked finishes nothing", !FrontEnd.StepDone(w, 3) && host.TutorialStep == TutorialController.Unlock, "step " + host.TutorialStep);
            yield return GShot(outDir, "step4_asked_unlock_recruit_locked");
            hud.Panels.Close();
            w.Wallet.Earn(100000);
            log.AppendLine("DEV: gave 1,000.00 for the hiring unlock and the first hire (not earned in this run)");
            bool unlocked = DebugWorldTools.BuyWithChain(w, "crew.recruit");
            w.ApplyAllStats();
            log.AppendLine("bought crew.recruit: " + unlocked);
            yield return WaitStep(w, 3, 5f, log);
            yield return WaitCard(TutorialController.Hire, 3f);
            Check(log, "unlocking hiring ends the unlock step: hiring is asked next", unlocked && host.TutorialStep == TutorialController.Hire, "unlocked " + unlocked + ", step " + host.TutorialStep);
            yield return WaitReal(1.8f);
            yield return GShot(outDir, "step5_asked_hire");
            float until = Time.realtimeSinceStartup + 90f;
            host.SetSpeed(5f);
            while (Time.realtimeSinceStartup < until && w.Recruitment.Pending.Count == 0)
            {
                yield return null;
            }
            host.SetSpeed(1f);
            hud.Panels.Show(PanelId.Recruit);
            yield return WaitReal(0.8f);
            log.AppendLine("resumes waiting: " + w.Recruitment.Pending.Count + ", hire cost " + w.CurrentHireCost + " c, money " + w.Wallet.BalanceCents + " c; window open, nobody hired: step 5 result present = " + FrontEnd.StepDone(w, 4) + " (must be False)");
            Check(log, "opening the hiring window with nobody hired finishes nothing", !FrontEnd.StepDone(w, 4) && host.TutorialStep == TutorialController.Hire, "step " + host.TutorialStep);
            yield return GShot(outDir, "step5_recruit_window_open_not_done");
            WorkerAgent hired = w.Recruitment.Pending.Count > 0 ? w.Hire(w.Recruitment.Pending[0]) : null;
            log.AppendLine("hired: " + (hired != null) + ", crew " + w.Crew.Count);
            hud.Panels.Close();
            yield return WaitStep(w, 4, 5f, log);
            yield return WaitCard(TutorialController.Deploy, 3f);
            yield return WaitReal(0.5f);
            yield return GShot(outDir, "step5_done_mark");
            yield return WaitReal(2.0f);
            Check(log, "the first hire leaves one step, placing a worker: the tutorial is not over yet", hired != null && host.TutorialStep == TutorialController.Deploy, "step " + host.TutorialStep);
            // The drag itself belongs to -dmDeployRun; here the list's own note of a placed worker is given.
            log.AppendLine("SCRIPT: a worker counted as placed by call (FrontEnd.NoteWorkerPlaced), the drag was not played");
            FrontEnd.NoteWorkerPlaced();
            yield return WaitCard(-1, 3f);
            log.AppendLine("tutorial over: " + (host.TutorialStep < 0));
            Check(log, "a worker placed ends the tutorial", host.TutorialStep < 0 && !hud.Front.CardVisible, "step " + host.TutorialStep + ", chip " + hud.Front.CardVisible);
            yield return GShot(outDir, "finished_card_gone");
            yield return WaitReal(12.0f);
            log.AppendLine("first worker after 12 s: cells mined " + (hired != null ? hired.LifetimeCellsMined : -1) + ", sales so far " + w.Sales.SalesCount);
            yield return GShot(outDir, "first_worker_working");

            // Replaying starts at the walk step whatever the save has done: walking is of this session, not a fact.
            p.CancelAll(w);
            host.StartTutorial();
            yield return WaitReal(0.6f);
            log.AppendLine("replay on a finished save: tutorial at step " + (host.TutorialStep + 1) + " (must be 1, walking)");
            Check(log, "replay on a finished save starts at the walk step", host.TutorialStep == TutorialController.Move, "step " + host.TutorialStep);
            yield return GShot(outDir, "replay_nothing_left");
            // Half a metre walked, and every step this mine has already done is passed at once.
            p.IssueMove(w, p.Motor.X - 1.5, p.Motor.Y);
            yield return WaitCard(TutorialController.Deploy, 10f);
            Check(log, "after walking, the replay passes every step already done and offers only placing a worker", host.TutorialStep == TutorialController.Deploy, "step " + host.TutorialStep);
            yield return GShot(outDir, "replay_after_walk");
            host.EndTutorial();
            p.CancelAll(w);
            yield return WaitReal(1.0f);
            Check(log, "skipping the replay leaves no step cue", host.TutorialStep < 0 && !hud.Front.CardVisible, "step " + host.TutorialStep);

            // Save, load, compare.
            // Compared in the same frame: nothing may tick between the save and the load.
            string state0 = WorldState(w);
            host.SaveGame();
            host.LoadGame();
            w = host.World;
            string state1 = WorldState(w);
            yield return WaitReal(2.5f);
            log.AppendLine("before save: " + state0);
            log.AppendLine("after load:  " + state1);
            log.AppendLine("save/load identical: " + (state0 == state1));
            Check(log, "save and load give the same mine", state0 == state1, null);
            yield return GShot(outDir, "after_load");
            log.AppendLine("Result: " + checksPassed + " passed, " + checksFailed + " failed.");
            File.WriteAllText(Path.Combine(outDir, "tutorial_run.txt"), log.ToString());
            yield return null;
            Application.Quit(checksFailed == 0 ? 0 : 4);
        }

        private static string WorldState(GameWorld w)
        {
            System.Text.StringBuilder s = new System.Text.StringBuilder();
            s.Append("money ").Append(w.Wallet.BalanceCents).Append(" crew ").Append(w.Crew.Count).Append(" facilities");
            for (int i = 0; i < w.Facilities.All.Count; i++)
            {
                Facility f = w.Facilities.All[i];
                s.Append(' ').Append(f.kind).Append('@').Append(f.x.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(f.y.ToString("0.00", CultureInfo.InvariantCulture));
            }
            s.Append(" range ").Append(w.Upgrades.Level("player.range")).Append(" recruit ").Append(w.Upgrades.Level("crew.recruit"));
            s.Append(" weather ").Append(w.Environment.Current).Append(" mined ").Append(w.MaxMinedDepthCells);
            return s.ToString();
        }

        // ------------------------------------------------------------------ world review (-dmWorldShots <outDir>)

        private void SetWeather(GameWorld w, WeatherKind kind, int hour)
        {
            // Weather comes in four-hour segments: take the first one of that kind that contains the hour.
            long seg = 1;
            while (seg < 8000)
            {
                double startHour = (seg * EnvironmentState.SegmentMinutes % 1440.0) / 60.0;
                if (w.Environment.WeatherAtSegment(seg) == kind && hour >= startHour && hour < startHour + EnvironmentState.SegmentMinutes / 60.0)
                {
                    w.Clock.GameMinutes = seg * EnvironmentState.SegmentMinutes + Math.Max(40.0, (hour - startHour) * 60.0);
                    return;
                }
                seg++;
            }
        }

        /// <summary>
        /// The world as a player sees it, for facility / background / weather / lighting reviews: the camp at every useful
        /// zoom, each facility, both lift directions with riders, each weather, night, and the same mine looked at from
        /// different camera heights (the ground's brightness must not depend on where the camera is).
        /// </summary>
        private IEnumerator WorldShots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            PlayerAgent p = w.Player;
            SetWeather(w, WeatherKind.Clear, 12);
            yield return WaitReal(2.5f);
            cam.Following = false;
            cam.ZoomIndex = 2;
            cam.LookAt(1.5, 1.6);
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "camp_default_zoom");
            cam.ZoomIndex = 0;
            cam.LookAt(0.0, 1.0);
            yield return WaitReal(0.6f);
            yield return GShot(outDir, "camp_hq_closeup");
            Facility terminal = null;
            for (int i = 0; i < w.Facilities.All.Count; i++)
            {
                if (w.Facilities.All[i].kind == FacilityKind.UpgradeTerminal)
                {
                    terminal = w.Facilities.All[i];
                }
            }
            if (terminal != null)
            {
                cam.LookAt(terminal.x, 0.9);
                yield return WaitReal(0.6f);
                yield return GShot(outDir, "terminal_closeup");
            }
            cam.ZoomIndex = 4;
            cam.LookAt(2.0, 2.5);
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "surface_wide");
            cam.ZoomIndex = 6;
            cam.LookAt(2.0, 4.0);
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "surface_far");
            cam.ZoomIndex = 4;
            cam.LookAt(60.0, 2.5);
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "surface_wide_moved_right");

            // A mine with an outpost, lamps and a crew.
            w.Wallet.Earn(50000000);
            DebugWorldTools.UnlockAll(w, 3);
            DebugWorldTools.BuildTestMine(w, 30.0, 5, true);
            w.Facilities.Add(FacilityKind.WorkLamp, 24.0, -6.0, 0.4, 0, 0);
            w.Facilities.Add(FacilityKind.WorkLamp, 40.0, -18.0, 0.4, 0, 0);
            for (int i = 0; i < 40; i++)
            {
                DebugWorldTools.SpawnWorker(w, 30.0 + ((i % 2 == 0) ? 1 : -1) * (2.5 + (i % 14) * 1.5), -((i % 5) + 1) * 6.0);
            }
            cam.ZoomIndex = 3;
            cam.LookAt(30.0, -6.0);
            yield return WaitReal(8f);
            yield return GShot(outDir, "mine_top_working");
            cam.ZoomIndex = 1;
            cam.LookAt(44.0, -11.0);
            yield return WaitReal(1.0f);
            yield return GShot(outDir, "outpost_closeup");
            cam.LookAt(24.3, -5.2);
            yield return WaitReal(1.0f);
            yield return GShot(outDir, "worklamp_closeup");

            // Depth: the same mine at three camera heights, then far zoom.
            cam.ZoomIndex = 6;
            double[] ys = { -8.0, -12.0, -16.0 };
            for (int i = 0; i < ys.Length; i++)
            {
                cam.LookAt(30.0, ys[i]);
                yield return WaitReal(1.2f);
                yield return GShot(outDir, "depth_camera_y" + (int)(-ys[i]) + "m");
            }
            cam.ZoomIndex = 9;
            cam.LookAt(30.0, -14.0);
            yield return WaitReal(1.5f);
            yield return GShot(outDir, "mine_far_zoom");
            DebugWorldTools.Carve(w, 80.0, -150.0, 83.4, 0.0);
            DebugWorldTools.Carve(w, 70.0, -150.0, 96.0, -147.6);
            for (int i = 0; i < 6; i++)
            {
                DebugWorldTools.SpawnWorker(w, 74.0 + i * 3.0, -150.0);
            }
            cam.ZoomIndex = 9;
            cam.LookAt(81.0, -20.0);
            yield return WaitReal(3f);
            yield return GShot(outDir, "shaft_0_to_40m");
            cam.LookAt(81.0, -55.0);
            yield return WaitReal(3f);
            yield return GShot(outDir, "shaft_35_to_75m");
            cam.ZoomIndex = 3;
            cam.LookAt(82.0, -148.5);
            yield return WaitReal(3f);
            yield return GShot(outDir, "gallery_at_150m");

            // Weather and night at the camp and over the mine mouth.
            WeatherKind[] kinds = { WeatherKind.Cloudy, WeatherKind.Rain, WeatherKind.Snow, WeatherKind.Fog };
            for (int k = 0; k < kinds.Length; k++)
            {
                SetWeather(w, kinds[k], 12);
                cam.ZoomIndex = 2;
                cam.LookAt(1.5, 1.6);
                yield return WaitReal(2.5f);
                yield return GShot(outDir, "weather_" + kinds[k] + "_camp");
            }
            SetWeather(w, WeatherKind.Rain, 12);
            cam.ZoomIndex = 0;
            cam.LookAt(p.Motor.X, 0.8);
            yield return WaitReal(2.0f);
            yield return GShot(outDir, "rain_closeup");
            cam.ZoomIndex = 5;
            cam.LookAt(30.0, -3.0);
            yield return WaitReal(2.0f);
            yield return GShot(outDir, "rain_mine_mouth_wide");
            SetWeather(w, WeatherKind.Clear, 6);
            cam.ZoomIndex = 3;
            cam.LookAt(2.0, 2.2);
            yield return WaitReal(2.0f);
            yield return GShot(outDir, "dawn_camp");
            SetWeather(w, WeatherKind.Clear, 23);
            yield return WaitReal(2.0f);
            yield return GShot(outDir, "night_camp");
            cam.LookAt(30.0, -6.0);
            yield return WaitReal(2.0f);
            yield return GShot(outDir, "night_mine");
            File.WriteAllText(Path.Combine(outDir, "world_done.txt"), galleryIndex + " screenshots");
            yield return null;
            Application.Quit();
        }

        // ------------------------------------------------------------------ gallery (-dmGallery <outDir>)

        private int galleryIndex;

        private IEnumerator GShot(string dir, string name)
        {
            galleryIndex++;
            yield return Shot(dir, galleryIndex.ToString("00") + "_" + name + ".png");
        }

        /// <summary>
        /// Screenshots of everything there is to see, for design reviews: every HUD state and panel, every zoom level,
        /// every character, the facilities, tools, weather and times of day.
        /// </summary>
        private IEnumerator Gallery(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            HudController hud = host.Hud;
            CameraController cam = host.CameraCtl;
            PlayerAgent p = w.Player;
            yield return WaitReal(2.5f);
            yield return GShot(outDir, "start_default_zoom");

            // Every zoom level on the camp.
            for (int z = 0; z < cam.ZoomPixelsPerCell.Length; z++)
            {
                cam.ZoomIndex = z;
                cam.LookAt(2.5, z <= 1 ? 0.7 : (z <= 3 ? 1.5 : 0.0));
                yield return WaitReal(0.8f);
                yield return GShot(outDir, "zoom_" + z + "_" + cam.ZoomPixelsPerCell[z].ToString("0.###", CultureInfo.InvariantCulture) + "px_per_cm");
            }
            cam.ZoomIndex = 2;
            cam.LookAt(1.0, 1.6);
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "camp_hq_terminal_crate");

            // The player digging with the starting tool.
            cam.LookAt(p.Motor.X + 1.0, 0.3);
            p.IssueDig(w, p.Motor.X + 1.2, -0.05);
            yield return WaitReal(1.6f);
            yield return GShot(outDir, "player_dig_swing");
            yield return WaitReal(5f);
            yield return GShot(outDir, "player_dig_result_backpack_full");
            p.CancelAll(w);
            hud.ShowToast(host.World.Defs.Loc.T("fail.foundation"), Theme.Red);
            hud.ShowToast(host.World.Defs.Loc.T("toast.outpost_built"), Theme.Cyan);
            yield return WaitReal(0.4f);
            yield return GShot(outDir, "toasts");
            yield return WaitReal(3f);

            // Panels in the starting state (little money, nothing unlocked).
            string[] tabs = { "Player", "Crew", "Facilities", "Tools", "Economy" };
            for (int i = 0; i < tabs.Length; i++)
            {
                hud.Panels.UpgradeTab = tabs[i];
                hud.Panels.Show(PanelId.Upgrades);
                yield return WaitReal(0.5f);
                yield return GShot(outDir, "panel_upgrades_" + tabs[i] + "_start");
                hud.Panels.Close();
            }
            PanelId[] early = { PanelId.Build, PanelId.Recruit, PanelId.Crew, PanelId.Map, PanelId.Log, PanelId.Settings, PanelId.Goal };
            for (int i = 0; i < early.Length; i++)
            {
                hud.Panels.Show(early[i]);
                yield return WaitReal(0.8f);
                yield return GShot(outDir, "panel_" + early[i] + "_start");
                hud.Panels.Close();
            }

            // Everything unlocked, money, a mine with lifts, outposts and a crew.
            w.Wallet.Earn(50000000);
            DebugWorldTools.UnlockAll(w, 3);
            yield return WaitReal(1.0f);
            for (int i = 0; i < tabs.Length; i++)
            {
                hud.Panels.UpgradeTab = tabs[i];
                hud.Panels.Show(PanelId.Upgrades);
                yield return WaitReal(0.5f);
                yield return GShot(outDir, "panel_upgrades_" + tabs[i] + "_unlocked");
                hud.Panels.Close();
            }
            hud.Panels.UpgradeTab = "Player";

            // Each tool in the player's hands.
            string[] tools = { "pickaxe" };
            for (int i = 0; i < tools.Length; i++)
            {
                if (!w.EquipPlayerTool(tools[i]))
                { continue; }
                p.Backpack.Clear();
                cam.ZoomIndex = 1;
                cam.LookAt(p.Motor.X + 0.8, 0.4);
                yield return WaitReal(0.6f);
                yield return GShot(outDir, "tool_" + tools[i] + "_idle");
                p.IssueDig(w, p.Motor.X + 1.4 + i * 0.1, -0.2);
                yield return WaitReal(1.3f);
                yield return GShot(outDir, "tool_" + tools[i] + "_swing");
                yield return WaitReal(2.5f);
                yield return GShot(outDir, "tool_" + tools[i] + "_after");
                p.CancelAll(w);
            }
            w.EquipPlayerTool("pickaxe");
            cam.ZoomIndex = 2;

            // Every character, standing in a row on the surface (close-ups, three per shot).
            List<WorkerAgent> row = new List<WorkerAgent>();
            bool[] seen = new bool[16];
            int guard = 0;
            while (row.Count < 6 && guard++ < 80)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, 12.0, 0.0);
                int v = a.Resume != null ? a.Resume.variant : 0;
                if (v < 0 || v >= seen.Length || seen[v])
                {
                    w.Crew.Dismiss(a);
                    continue;
                }
                seen[v] = true;
                row.Add(a);
            }
            row.Sort((x, y) => x.Resume.variant.CompareTo(y.Resume.variant));
            for (int i = 0; i < row.Count; i++)
            {
                int nx;
                int ny;
                w.Nav.NodeOfFoot(12.0 + i * 1.0, 0.0, out nx, out ny);
                row[i].Motor.PlaceAt(w.Nav, nx, 0);
                w.Crew.StopWork(row[i]);
            }
            yield return WaitReal(1.5f);
            cam.ZoomIndex = 2;
            cam.LookAt(14.5, 1.2);
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "characters_all_workers_row");
            cam.ZoomIndex = 0;
            for (int i = 0; i < row.Count; i++)
            {
                cam.LookAt(row[i].Motor.X, 0.75);
                yield return WaitReal(0.6f);
                yield return GShot(outDir, "character_worker_variant_" + row[i].Resume.variant + "_closeup");
            }
            cam.LookAt(p.Motor.X, 0.75);
            yield return WaitReal(0.6f);
            yield return GShot(outDir, "character_player_closeup");
            cam.ZoomIndex = 2;
            hud.Panels.Show(PanelId.Crew);
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "panel_Crew_six_workers");
            hud.Panels.Show(PanelId.Recruit);
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "panel_Recruit_unlocked");
            hud.Panels.Close();
            for (int i = 0; i < row.Count; i++)
            {
                w.Crew.ResumeWork(row[i]);
            }

            // A working mine.
            DebugWorldTools.BuildTestMine(w, 30.0, 3, true);
            for (int i = 0; i < 14; i++)
            {
                DebugWorldTools.SpawnWorker(w, 30.0 + ((i % 2 == 0) ? 1 : -1) * (2.5 + i * 1.3), -((i % 3) + 1) * 6.0);
            }
            cam.ZoomIndex = 3;
            cam.LookAt(30.0, -9.0);
            yield return WaitReal(10f);
            yield return GShot(outDir, "mine_crew_working");
            cam.ZoomIndex = 2;
            cam.LookAt(30.0, -5.0);
            yield return WaitReal(1.5f);
            yield return GShot(outDir, "mine_lift_closeup");
            Facility outpost = null;
            for (int i = 0; i < w.Facilities.All.Count; i++)
            {
                if (w.Facilities.All[i].kind == FacilityKind.Outpost)
                {
                    outpost = w.Facilities.All[i];
                    break;
                }
            }
            if (outpost != null)
            {
                cam.LookAt(outpost.x, outpost.y + 1.2);
                yield return WaitReal(1.5f);
                yield return GShot(outDir, "outpost_closeup");
            }
            for (int z = 4; z <= 7; z++)
            {
                cam.ZoomIndex = z;
                cam.LookAt(30.0, -9.0);
                yield return WaitReal(1.5f);
                yield return GShot(outDir, "mine_zoom_" + z);
            }
            cam.ZoomIndex = 3;
            cam.LookAt(30.0, -9.0);
            PanelId[] late = { PanelId.Crew, PanelId.Map, PanelId.Build, PanelId.Log };
            for (int i = 0; i < late.Length; i++)
            {
                hud.Panels.Show(late[i]);
                yield return WaitReal(1.2f);
                yield return GShot(outDir, "panel_" + late[i] + "_mine_running");
                hud.Panels.Close();
            }

            // Build modes (the hint line at the top; previews follow the pointer).
            InteractionMode[] modes = { InteractionMode.BuildOutpost, InteractionMode.Demolish };
            for (int i = 0; i < modes.Length; i++)
            {
                host.SetMode(modes[i]);
                yield return WaitReal(0.8f);
                yield return GShot(outDir, "mode_" + modes[i]);
            }
            host.SetMode(InteractionMode.Normal);

            // Dialogue bubbles.
            List<WorkerAgent> group = new List<WorkerAgent>();
            for (int i = 0; i < w.Crew.Workers.Count && group.Count < 3; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                if (Math.Abs(a.Motor.Y + 6.0) < 1.5)
                {
                    group.Add(a);
                }
            }
            if (group.Count >= 2)
            {
                for (int i = 0; i < group.Count; i++)
                {
                    group[i].Mood.hunger = 90f;
                    w.Crew.StopWork(group[i]);
                }
                cam.ZoomIndex = 2;
                cam.LookAt(group[0].Motor.X, group[0].Motor.Y + 1.2);
                w.Dialogue.ForceSession(group, "food");
                long spoken = w.Dialogue.LinesSpoken;
                float until = Time.realtimeSinceStartup + 10f;
                while (Time.realtimeSinceStartup < until && w.Dialogue.LinesSpoken < spoken + 2)
                {
                    yield return null;
                }
                yield return WaitReal(0.5f);
                yield return GShot(outDir, "dialogue_bubbles");
                yield return WaitReal(5f);
                hud.Panels.Show(PanelId.Log);
                yield return WaitReal(0.6f);
                yield return GShot(outDir, "panel_Log_with_dialogue");
                hud.Panels.Close();
                for (int i = 0; i < group.Count; i++)
                {
                    w.Crew.ResumeWork(group[i]);
                }
            }

            // Sky: every weather at noon, then the times of day.
            cam.ZoomIndex = 3;
            WeatherKind[] kinds = { WeatherKind.Clear, WeatherKind.Cloudy, WeatherKind.Rain, WeatherKind.Snow, WeatherKind.Fog };
            for (int k = 0; k < kinds.Length; k++)
            {
                long seg = 1;
                while (seg < 4000 && !(w.Environment.WeatherAtSegment(seg) == kinds[k] && IsDaytime(seg * EnvironmentState.SegmentMinutes + 30.0)))
                {
                    seg++;
                }
                if (seg >= 4000)
                { continue; }
                w.Clock.GameMinutes = seg * EnvironmentState.SegmentMinutes + 30.0;
                cam.LookAt(2.0, 2.2);
                yield return WaitReal(2.5f);
                yield return GShot(outDir, "weather_" + kinds[k]);
            }
            double day = Math.Floor(w.Clock.GameMinutes / 1440.0) * 1440.0 + 1440.0;
            int[] hours = { 5, 7, 12, 18, 20, 23 };
            for (int i = 0; i < hours.Length; i++)
            {
                w.Clock.GameMinutes = day + hours[i] * 60.0;
                yield return WaitReal(2.0f);
                yield return GShot(outDir, "time_" + hours[i].ToString("00") + "h_" + w.Environment.Current);
            }
            cam.LookAt(30.0, -9.0);
            yield return WaitReal(1.5f);
            yield return GShot(outDir, "mine_at_night");

            // Underground vision and the far depths.
            cam.ZoomIndex = 2;
            DebugWorldTools.Carve(w, 60.0, -9.0, 60.6, 0.0);
            DebugWorldTools.Carve(w, 60.0, -9.0, 66.0, -7.6);
            cam.LookAt(62.0, -6.0);
            yield return WaitReal(2f);
            yield return GShot(outDir, "underground_fog_of_unknown_ground");
            DebugWorldTools.Carve(w, -3.0, -100001.2, 3.0, -99998.2);
            cam.LookAt(0.0, -99999.0);
            yield return WaitReal(3f);
            yield return GShot(outDir, "depth_100km");
            hud.Panels.ShowGoal();
            yield return WaitReal(0.8f);
            yield return GShot(outDir, "panel_Goal");
            File.WriteAllText(Path.Combine(outDir, "gallery_done.txt"), galleryIndex + " screenshots");
            yield return null;
            Application.Quit();
        }

        private static bool IsDaytime(double gameMinutes)
        {
            double h = (gameMinutes % 1440.0) / 60.0;
            return h >= 10.0 && h <= 15.0;
        }

        private static IEnumerator WaitReal(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
        }

        // ------------------------------------------------------------------ benchmark

        private sealed class BenchResult
        {
            public string Name;
            public int Workers;
            public float ZoomPixelsPerCell;
            public int Frames;
            public double AvgMs;
            public double P50Ms;
            public double P95Ms;
            public double P99Ms;
            public double MaxMs;
            public double AvgSimMs;
            public double AvgGcBytes;
            public long MaxGcBytes;
            public long TotalAllocatedMb;
            public long MonoUsedMb;
            public int LoadedChunks;
            public int ModifiedChunks;
            public int ChunkViews;
            public int NavChunks;
            public int VisibleCharacters;
            public long Strikes;
            public long CellsMined;
            public long PathQueries;
            public long CacheHits;
            public int LiftRides;
            public long LiftBoardings;
            public long Sales;
            public int GcCollections;
            public double PathMsPerFrame;
            public double PathWorkPerFrame;
            public long HierQueries;
            public long FlatQueries;
            public long TreeHits;
            public long TreeMisses;
            public long ClusterBuilds;
            public long AbstractExp;
            public long LocalExp;
            public long FieldQueries;
            public long FieldRefreshes;
            public long FieldWork;
            public int FieldNodes;
            public float SaleWorkAvg;
            public int Clusters;
            public long ClustersEvicted;
            public long ChunksEvicted;
            public string Screenshot;
        }

        private IEnumerator Benchmark(string outDir)
        {
            Directory.CreateDirectory(outDir);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            string countsArg = GameBootstrap.Arg("-dmCounts") ?? "1,20,100,500";
            float seconds = 15f;
            float parsedSeconds;
            if (float.TryParse(GameBootstrap.Arg("-dmSeconds") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out parsedSeconds))
            {
                seconds = parsedSeconds;
            }
            List<BenchResult> results = new List<BenchResult>();
            string[] parts = countsArg.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                int n;
                if (!int.TryParse(parts[i].Trim(), out n))
                { continue; }
                BenchResult r = new BenchResult();
                yield return RunScenario(outDir, n, 3, seconds, r);
                results.Add(r);
            }
            BenchResult far = new BenchResult();
            int maxN = 0;
            for (int i = 0; i < results.Count; i++)
            {
                maxN = Math.Max(maxN, results[i].Workers);
            }
            yield return RunScenario(outDir, maxN, 7, seconds, far);
            results.Add(far);
            WriteReport(outDir, results, seconds);
            yield return null;
            Application.Quit();
        }

        private IEnumerator RunScenario(string outDir, int workers, int zoomIndex, float seconds, BenchResult r)
        {
            host.InitAll(null);
            GameWorld w = host.World;
            const double cx = 9.0;
            bool deep = GameBootstrap.HasArg("-dmDeep");
            int levels = deep ? 20 : 5;
            w.Paths.HierarchyEnabled = !GameBootstrap.HasArg("-dmFlatPaths");
            w.Hierarchy.FieldEnabled = !GameBootstrap.HasArg("-dmNoField");
            DebugWorldTools.BuildTestMine(w, cx, levels, !deep);
            w.Wallet.Earn(100000000);
            DebugWorldTools.BuyWithChain(w, "crew.recruit");
            for (int i = 0; i < 3; i++)
            {
                DebugWorldTools.BuyWithChain(w, "crew.range");
                DebugWorldTools.BuyWithChain(w, "crew.backpack");
            }
            for (int i = 0; i < workers; i++)
            {
                int level = i % levels + 1;
                double side = (i % 2 == 0) ? 1 : -1;
                double x = cx + side * (2.4 + (i * 0.731) % 22.0);
                DebugWorldTools.SpawnWorker(w, x, -level * 6.0);
            }
            host.CameraCtl.ZoomIndex = Mathf.Clamp(zoomIndex, 0, host.CameraCtl.ZoomPixelsPerCell.Length - 1);
            host.CameraCtl.LookAt(cx, -14.0);
            if (GameBootstrap.HasArg("-dmBenchNoHud"))
            {
                // Same scenario without any HUD: the difference to a normal run is what the UI costs.
                host.Hud.SetChromeVisible(false);
            }
            yield return WaitReal(3f);
            long strikes0 = w.Mining.TotalStrikes;
            long cells0 = w.Terrain.TotalCellsRemoved;
            long q0 = w.Paths.TotalQueries;
            long h0 = w.Paths.CacheHits;
            double pathMs0 = w.PathMsTotal;
            long hq0 = w.Paths.HierarchicalQueries;
            long fq0 = w.Paths.FlatQueries;
            long th0 = w.Hierarchy.TreeHits;
            long tm0 = w.Hierarchy.TreeMisses;
            long cb0 = w.Hierarchy.ClusterBuilds;
            long ae0 = w.Hierarchy.AbstractExpansions;
            long le0 = w.Hierarchy.LocalExpansions;
            long fq0f = w.Hierarchy.FieldQueries;
            long fr0 = w.Hierarchy.FieldRefreshes;
            long fw0 = w.Hierarchy.FieldSyncWork + w.Hierarchy.FieldSearchWork;
            long ce0 = w.Hierarchy.ClustersEvicted;
            long ne0 = w.Nav.ChunksEvicted;
            long fe0 = w.Engine.TotalExpanded;
            long s0 = w.Sales.SalesCount;
            int gc0 = System.GC.CollectionCount(0);
            long monoPrev = Profiler.GetMonoUsedSizeLong();
            List<float> frames = new List<float>(4096);
            double simSum = 0;
            double gcSum = 0;
            long gcMax = 0;
            float end = Time.realtimeSinceStartup + seconds;
            int rides = 0;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
                simSum += host.LastSimMs;
                long mono = Profiler.GetMonoUsedSizeLong();
                long grew = mono - monoPrev;
                monoPrev = mono;
                if (grew > 0)
                {
                    gcSum += grew;
                    gcMax = Math.Max(gcMax, grew);
                }
            }
            frames.Sort();
            r.Name = workers + " workers";
            r.Workers = workers;
            r.ZoomPixelsPerCell = host.CameraCtl.PixelsPerCell;
            r.Frames = frames.Count;
            double sum = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                sum += frames[i];
            }
            r.AvgMs = frames.Count > 0 ? sum / frames.Count : 0;
            r.P50Ms = Pct(frames, 0.5);
            r.P95Ms = Pct(frames, 0.95);
            r.P99Ms = Pct(frames, 0.99);
            r.MaxMs = frames.Count > 0 ? frames[frames.Count - 1] : 0;
            r.AvgSimMs = frames.Count > 0 ? simSum / frames.Count : 0;
            r.AvgGcBytes = frames.Count > 0 ? gcSum / frames.Count : 0;
            r.MaxGcBytes = gcMax;
            r.TotalAllocatedMb = Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            r.MonoUsedMb = Profiler.GetMonoUsedSizeLong() / (1024 * 1024);
            r.LoadedChunks = w.Terrain.LoadedChunkCount;
            r.ModifiedChunks = w.Terrain.ModifiedChunkCount;
            r.ChunkViews = host.TerrainView.ActiveViews;
            r.NavChunks = w.Nav.ChunkCount;
            r.VisibleCharacters = host.Characters.VisibleCount;
            r.Strikes = w.Mining.TotalStrikes - strikes0;
            r.CellsMined = w.Terrain.TotalCellsRemoved - cells0;
            r.PathQueries = w.Paths.TotalQueries - q0;
            r.CacheHits = w.Paths.CacheHits - h0;
            r.LiftRides = rides;
            r.Sales = w.Sales.SalesCount - s0;
            r.GcCollections = System.GC.CollectionCount(0) - gc0;
            r.PathMsPerFrame = frames.Count > 0 ? (w.PathMsTotal - pathMs0) / frames.Count : 0;
            r.HierQueries = w.Paths.HierarchicalQueries - hq0;
            r.FlatQueries = w.Paths.FlatQueries - fq0;
            r.TreeHits = w.Hierarchy.TreeHits - th0;
            r.TreeMisses = w.Hierarchy.TreeMisses - tm0;
            r.ClusterBuilds = w.Hierarchy.ClusterBuilds - cb0;
            r.AbstractExp = w.Hierarchy.AbstractExpansions - ae0;
            r.LocalExp = w.Hierarchy.LocalExpansions - le0;
            r.FieldQueries = w.Hierarchy.FieldQueries - fq0f;
            r.FieldRefreshes = w.Hierarchy.FieldRefreshes - fr0;
            r.FieldWork = w.Hierarchy.FieldSyncWork + w.Hierarchy.FieldSearchWork - fw0;
            r.FieldNodes = w.Hierarchy.FieldNodeCount;
            r.SaleWorkAvg = w.Hierarchy.SaleQueryWorkAvg;
            r.Clusters = w.Hierarchy.ClusterCount;
            r.ClustersEvicted = w.Hierarchy.ClustersEvicted - ce0;
            r.ChunksEvicted = w.Nav.ChunksEvicted - ne0;
            r.PathWorkPerFrame = frames.Count > 0 ? (r.AbstractExp + r.LocalExp + (w.Engine.TotalExpanded - fe0)) / (double)frames.Count : 0;
            string shot = Path.Combine(outDir, "bench_" + workers + "_z" + zoomIndex + ".png");
            ViewSize.Capture(shot);
            r.Screenshot = Path.GetFileName(shot);
            yield return null;
            yield return null;
        }

        private static double Pct(List<float> sorted, double p)
        {
            if (sorted.Count == 0)
            { return 0; }
            int idx = Mathf.Clamp((int)Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1);
            return sorted[idx];
        }

        private void WriteReport(string outDir, List<BenchResult> results, float seconds)
        {
            StringBuilder md = new StringBuilder();
            md.AppendLine("# Deep Mine benchmark");
            md.AppendLine();
            md.AppendLine("- Date (UTC): " + DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture));
            md.AppendLine("- Unity: " + Application.unityVersion + ", build: " + (Debug.isDebugBuild ? "development" : "release"));
            md.AppendLine("- CPU: " + SystemInfo.processorType + " (" + SystemInfo.processorCount + " threads)");
            md.AppendLine("- GPU: " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ", " + SystemInfo.graphicsMemorySize + " MB)");
            md.AppendLine("- RAM: " + SystemInfo.systemMemorySize + " MB, OS: " + SystemInfo.operatingSystem);
            md.AppendLine("- Resolution: " + ViewSize.Width + "x" + ViewSize.Height + ", vSync off, uncapped frame rate");
            md.AppendLine("- Managed allocation is estimated from Mono heap growth per frame (the GC-per-frame profiler counter is not available in release players)");
            md.AppendLine("- Scenario: test mine (3.4 m shaft, 5 galleries x 52 m, no lift, outposts on galleries 2 and 5), crew 7x7 tool / 40 kg backpacks, workers spread over galleries, " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s measured after 3 s warm-up");
            md.AppendLine();
            md.AppendLine("| Scenario | Zoom px/cell | Frames | Avg ms | P50 | P95 | P99 | Max | Avg FPS | Sim ms | Managed alloc B/frame (avg) | max | GC count | Alloc MB | Mono MB | Chunks loaded/modified/views | Nav chunks | Visible chars | Strikes | Cells mined | Sales | Path queries (cache hits) | Lift boardings (max riders) |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            for (int i = 0; i < results.Count; i++)
            {
                BenchResult r = results[i];
                md.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2} | {3:0.00} | {4:0.00} | {5:0.00} | {6:0.00} | {7:0.00} | {8:0.0} | {9:0.00} | {10:0} | {11} | {12} | {13} | {14} | {15}/{16}/{17} | {18} | {19} | {20} | {21} | {22} | {23} ({24}) | {25} ({26}) |",
                    r.Name, r.ZoomPixelsPerCell, r.Frames, r.AvgMs, r.P50Ms, r.P95Ms, r.P99Ms, r.MaxMs, r.AvgMs > 0 ? 1000.0 / r.AvgMs : 0, r.AvgSimMs, r.AvgGcBytes, r.MaxGcBytes, r.GcCollections, r.TotalAllocatedMb, r.MonoUsedMb,
                    r.LoadedChunks, r.ModifiedChunks, r.ChunkViews, r.NavChunks, r.VisibleCharacters, r.Strikes, r.CellsMined, r.Sales, r.PathQueries, r.CacheHits, r.LiftBoardings, r.LiftRides));
            }
            md.AppendLine();
            md.AppendLine("Path planning (hierarchy " + (GameBootstrap.HasArg("-dmFlatPaths") ? "DISABLED, flat A* only" : "enabled") + (GameBootstrap.HasArg("-dmNoField") ? ", goal field DISABLED" : "") + (GameBootstrap.HasArg("-dmDeep") ? ", deep 20-level mine, HQ is the only sale point" : "") + ")");
            md.AppendLine();
            md.AppendLine("| Scenario | Path ms/frame | Path work/frame | Hierarchical queries | Flat queries | Tree hits / misses | Cluster builds | Abstract exp | Local exp | Field queries | Field refreshes | Field work | Field nodes | Sale query work (no field, avg) | Clusters (evicted) | Nav chunks evicted |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            for (int i = 0; i < results.Count; i++)
            {
                BenchResult r = results[i];
                md.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} @{1} | {2:0.000} | {3:0} | {4} | {5} | {6} / {7} | {8} | {9} | {10} | {11} | {12} | {13} | {14} | {15:0} | {16} ({17}) | {18} |",
                    r.Name, r.ZoomPixelsPerCell, r.PathMsPerFrame, r.PathWorkPerFrame, r.HierQueries, r.FlatQueries, r.TreeHits, r.TreeMisses, r.ClusterBuilds, r.AbstractExp, r.LocalExp,
                    r.FieldQueries, r.FieldRefreshes, r.FieldWork, r.FieldNodes, r.SaleWorkAvg, r.Clusters, r.ClustersEvicted, r.ChunksEvicted));
            }
            string suffix = (GameBootstrap.HasArg("-dmDeep") ? "_deep" : "") + (GameBootstrap.HasArg("-dmFlatPaths") ? "_flat" : "") + (GameBootstrap.HasArg("-dmNoField") ? "_nofield" : "");
            File.WriteAllText(Path.Combine(outDir, "benchmark_report" + suffix + ".md"), md.ToString());
            Debug.Log("[DeepMine] Benchmark report written: " + Path.Combine(outDir, "benchmark_report.md"));
        }

        // ------------------------------------------------------------------ dig command and darkness overlay

        /// <summary>
        /// The darkness overlay on untouched ground and around a carved tunnel at three zoom levels, then one dig command
        /// (issued exactly as a left click does) with a larger tool so the result shows after a few seconds. Then quits.
        /// </summary>
        private IEnumerator DigFog(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            yield return WaitReal(1.5f);
            host.CameraCtl.ZoomIndex = 3;
            host.CameraCtl.LookAt(p.Motor.X + 4.0, -1.5);
            yield return WaitReal(1.0f);
            ViewSize.Capture(Path.Combine(outDir, "1_fog_untouched.png"));
            yield return WaitReal(0.3f);
            DebugWorldTools.Carve(w, p.Motor.X + 3.0, -3.0, p.Motor.X + 3.7, 0.0);
            DebugWorldTools.Carve(w, p.Motor.X + 3.0, -3.0, p.Motor.X + 7.0, -1.1);
            yield return WaitReal(1.0f);
            ViewSize.Capture(Path.Combine(outDir, "2_fog_tunnel.png"));
            yield return WaitReal(0.3f);
            host.CameraCtl.ZoomIndex = 6;
            yield return WaitReal(1.0f);
            ViewSize.Capture(Path.Combine(outDir, "3_fog_tunnel_far.png"));
            yield return WaitReal(0.3f);
            host.CameraCtl.ZoomIndex = 9;
            yield return WaitReal(1.5f);
            ViewSize.Capture(Path.Combine(outDir, "4_fog_tunnel_farthest.png"));
            yield return WaitReal(0.3f);
            p.RangeLevel = 5;
            long swings = p.SwingsExecuted;
            // Open ground between the camp's foundation and the carved shaft.
            double clickX = p.Motor.X + 1.5;
            p.IssueDig(w, clickX, -0.05);
            host.CameraCtl.ZoomIndex = 2;
            float end = Time.realtimeSinceStartup + 14f;
            int shot = 0;
            float nextShot = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < end)
            {
                host.CameraCtl.LookAt(clickX, 0.4);
                if (Time.realtimeSinceStartup >= nextShot && shot < 2)
                {
                    ViewSize.Capture(Path.Combine(outDir, "5_dig_" + shot + ".png"));
                    shot++;
                    nextShot += 7f;
                }
                yield return null;
            }
            Debug.Log("[DeepMine] DigFog done: swings " + (p.SwingsExecuted - swings) + " fog updates " + host.TerrainView.FogUpdatesTotal +
                " command " + (p.Current != null ? p.Current.Type + "/" + p.Current.Phase + " strikes " + p.Current.Strikes : "none"));
            yield return WaitReal(0.5f);
            Application.Quit();
        }

        // ------------------------------------------------------------------ swing close-ups

        /// <summary>
        /// A worker and the player striking open ground next to the camp, zoomed in. Shots at the wind-up, at impact (the tool
        /// tip should touch the struck cell) and during the recovery, facing both ways, then quits.
        /// </summary>
        private IEnumerator MinePose(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            yield return WaitReal(1.5f);
            PlayerAgent p = w.Player;
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, p.Motor.X + 3.0, p.Motor.Y);
            a.Order = WorkOrderMode.Auto;
            host.CameraCtl.ZoomIndex = 1;
            float impact = w.Defs.Balance.swingImpactFraction;
            string[] names = { "wind", "impact", "recover" };
            float[] at = { 0.3f, impact + 0.01f, 0.9f };
            int[] taken = new int[3];
            float end = Time.realtimeSinceStartup + 40f;
            int strikes = 0;
            bool lastSwinging = false;
            while (Time.realtimeSinceStartup < end && (taken[0] < 2 || taken[1] < 4 || taken[2] < 2))
            {
                host.CameraCtl.LookAt(a.Motor.X, a.Motor.Y + 0.9);
                if (a.IsSwinging && a.Job == null)
                {
                    if (!lastSwinging)
                    {
                        strikes++;
                    }
                    float phase = a.SwingTime / Mathf.Max(0.01f, a.SwingDuration);
                    for (int k = 0; k < 3; k++)
                    {
                        // One shot of each kind per strike, from different strikes, so they show different targets.
                        if (taken[k] < (k == 1 ? 4 : 2) && strikes % 2 == k % 2 && phase >= at[k] && phase < at[k] + 0.04f)
                        {
                            string name = "worker_" + names[k] + "_" + taken[k] + "_f" + a.Motor.Facing + "_dx" +
                                (int)Math.Round(((a.SwingTargetX + 0.5) * WorldConstants.CellSize - a.Motor.X) * 100) + "cm.png";
                            ViewSize.Capture(Path.Combine(outDir, name));
                            Debug.Log("[DeepMine] pose shot " + name + " target " + a.SwingTargetX + "," + a.SwingTargetY + " foot " + a.Motor.X.ToString("0.000", CultureInfo.InvariantCulture));
                            taken[k]++;
                        }
                    }
                }
                lastSwinging = a.IsSwinging;
                yield return null;
            }
            // The player striking the ground just in front, then behind (facing flips).
            long footCell = DMath.CellOfMeters(p.Motor.X);
            p.EnqueueMine(footCell + 36, -1);
            p.EnqueueMine(footCell - 36, -1);
            int playerShots = 0;
            end = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < end && playerShots < 2)
            {
                host.CameraCtl.LookAt(p.Motor.X, p.Motor.Y + 0.9);
                if (p.IsSwinging && p.Job == null)
                {
                    float phase = p.SwingTime / Mathf.Max(0.01f, p.SwingDuration);
                    if (phase >= impact + 0.01f && phase < impact + 0.05f)
                    {
                        string name = "player_impact_" + playerShots + "_f" + p.Motor.Facing + ".png";
                        ViewSize.Capture(Path.Combine(outDir, name));
                        playerShots++;
                        while (p.IsSwinging)
                        {
                            yield return null;
                        }
                    }
                }
                yield return null;
            }
            yield return WaitReal(0.5f);
            Debug.Log("[DeepMine] Pose shots done: worker " + taken[0] + "/" + taken[1] + "/" + taken[2] + ", player " + playerShots);
            Application.Quit();
        }

        // ------------------------------------------------------------------ screenshot tour

        private IEnumerator Shot(string dir, string name)
        {
            yield return null;
            ViewSize.Capture(Path.Combine(dir, name));
            yield return null;
            yield return null;
        }

        private IEnumerator Capture(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            HudController hud = host.Hud;
            yield return WaitReal(2.5f);
            yield return Shot(outDir, "01_start.png");

            w.Wallet.Earn(500000);
            DebugWorldTools.BuyWithChain(w, "player.range");
            DebugWorldTools.BuyWithChain(w, "player.range");
            DebugWorldTools.BuyWithChain(w, "player.range");
            DebugWorldTools.BuyWithChain(w, "player.backpack");
            DebugWorldTools.BuyWithChain(w, "player.backpack");
            for (int i = 0; i < 6; i++)
            {
                w.Player.EnqueueMine(600 + i * 6, -1);
            }
            yield return WaitReal(7f);
            yield return Shot(outDir, "02_player_mining.png");

            hud.Panels.Show(PanelId.Upgrades);
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "03_upgrades.png");
            hud.Panels.Close();

            w.Wallet.Earn(2000000);
            DebugWorldTools.BuyWithChain(w, "crew.recruit");
            yield return WaitReal(0.6f);
            hud.Panels.Show(PanelId.Recruit);
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "04_recruit.png");
            hud.Panels.Close();

            DebugWorldTools.BuildTestMine(w, 9.0, 3);
            DebugWorldTools.BuyWithChain(w, "crew.range");
            DebugWorldTools.BuyWithChain(w, "crew.range");
            DebugWorldTools.BuyWithChain(w, "crew.backpack");
            for (int i = 0; i < 14; i++)
            {
                DebugWorldTools.SpawnWorker(w, 9.0 + ((i % 2 == 0) ? 1 : -1) * (2.5 + i * 1.3), -((i % 3) + 1) * 6.0);
            }
            host.CameraCtl.LookAt(9.0, -9.0);
            yield return WaitReal(9f);
            yield return Shot(outDir, "05_crew_mine_lift.png");
            host.CameraCtl.ZoomIndex = 6;
            yield return WaitReal(1.5f);
            yield return Shot(outDir, "06_zoomed_out_lod.png");
            host.CameraCtl.ZoomIndex = 3;

            hud.Panels.Show(PanelId.Crew);
            yield return WaitReal(0.6f);
            yield return Shot(outDir, "07_crew_panel.png");
            hud.Panels.Show(PanelId.Map);
            yield return WaitReal(1.2f);
            yield return Shot(outDir, "08_map.png");
            hud.Panels.Close();

            List<WorkerAgent> group = new List<WorkerAgent>();
            for (int i = 0; i < w.Crew.Workers.Count && group.Count < 3; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                if (Math.Abs(a.Motor.Y + 6.0) < 1.5)
                {
                    group.Add(a);
                }
            }
            if (group.Count >= 2)
            {
                for (int i = 0; i < group.Count; i++)
                {
                    group[i].Mood.hunger = 90f;
                    w.Crew.StopWork(group[i]);
                }
                host.CameraCtl.LookAt(group[0].Motor.X, group[0].Motor.Y + 1.4);
                w.Dialogue.ForceSession(group, "food");
            }
            long spoken = w.Dialogue.LinesSpoken;
            float until = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < until && w.Dialogue.LinesSpoken < spoken + 2)
            {
                yield return null;
            }
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "09_dialogue.png");
            yield return WaitReal(6f);
            hud.Panels.Show(PanelId.Log);
            yield return WaitReal(0.6f);
            yield return Shot(outDir, "09b_dialogue_log.png");
            hud.Panels.Close();
            for (int i = 0; i < group.Count; i++)
            {
                w.Crew.ResumeWork(group[i]);
            }

            long seg = 1;
            while (w.Environment.WeatherAtSegment(seg) != WeatherKind.Rain && seg < 400)
            {
                seg++;
            }
            w.Clock.GameMinutes = seg * EnvironmentState.SegmentMinutes + 60.0;
            host.CameraCtl.LookAt(0.0, 2.0);
            yield return WaitReal(2f);
            yield return Shot(outDir, "10_weather_" + w.Environment.Current + "_" + w.Clock.FormatGameTime().Replace(":", "").Replace(" ", "_") + ".png");
            double night = Math.Floor(w.Clock.GameMinutes / 1440.0) * 1440.0 + 1440.0 + 22 * 60.0;
            w.Clock.GameMinutes = night;
            yield return WaitReal(2f);
            yield return Shot(outDir, "11_night.png");

            DebugWorldTools.Carve(w, -3.0, -100001.2, 3.0, -99998.2);
            host.CameraCtl.LookAt(0.0, -99999.0);
            yield return WaitReal(3f);
            yield return Shot(outDir, "12_depth_100km_floating_origin.png");
            File.WriteAllText(Path.Combine(outDir, "capture_done.txt"), "origin=" + GameBootstrap.Origin.OriginCellX + "," + GameBootstrap.Origin.OriginCellY + " rebases=" + GameBootstrap.Origin.RebaseCount);
            yield return null;
            Application.Quit();
        }
    }
}
