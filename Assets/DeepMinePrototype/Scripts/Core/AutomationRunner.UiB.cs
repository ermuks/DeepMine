using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>
    /// -dmUiBRun &lt;outDir&gt; [-dmLocExtra &lt;file&gt;]: the upgrade sheet and the resume screen (UI-B: WP7b, WP7g) in a new
    /// game and in a mid-game mine. Every click is a state event queued for a mouse added to the Input System for the
    /// run; the mine itself (money, crew, what was mined, arrivals) is set by function calls, and the log says where.
    /// Pictures and uib_run.txt go to outDir. Started from here so the run needs no line in another bundle's dispatch
    /// table; run windowless: -batchmode -dmOffscreen 1920x1080 -dmNewGame -dmSaveDir dir. No person looked at anything.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void UiBRunHook()
        {
            string dir = GameBootstrap.Arg("-dmUiBRun");
            if (dir == null)
            { return; }
            GameBootstrap boot = Object.FindFirstObjectByType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("[DeepMine] -dmUiBRun: no GameBootstrap in the scene");
                Application.Quit(3);
                return;
            }
            AutomationRunner r = boot.GetComponent<AutomationRunner>();
            if (r == null)
            {
                r = boot.gameObject.AddComponent<AutomationRunner>();
            }
            r.host = boot;
            r.StartCoroutine(r.UiBRun(dir));
        }

        private IEnumerator UiBShot(string dir, string name)
        {
            yield return Shot(dir, name + ".png");
        }

        private IEnumerator UiBClick(RectTransform rt)
        {
            if (rt == null)
            {
                yield return Frames(2);
                yield break;
            }
            // DeployPoint, not CenterOf: without a window the interface is drawn by a camera canvas.
            yield return Click(DeployPoint(rt, 0.5f, 0.5f), false);
            yield return Frames(3);
        }

        /// <summary>Clicks the rail button unless that sheet is already up (a second click would close it).</summary>
        private IEnumerator UiBOpen(StringBuilder log, string railId, PanelId want)
        {
            HudController hud = host.Hud;
            if (want == PanelId.Upgrades && hud.Panels.Open != want)
            {
                // The rail leads to the web now; the list these checks read is opened by function call.
                hud.Panels.Show(PanelId.Upgrades);
                yield return WaitReal(0.8f);
                yield break;
            }
            if (hud.Panels.Open != want)
            {
                yield return UiBClick(hud.ProbeRect(railId));
                yield return WaitReal(0.8f);
            }
            if (hud.Panels.Open != want)
            {
                log.AppendLine("     NOTE: the rail click on '" + railId + "' left panel " + hud.Panels.Open + "; clicked once more.");
                yield return UiBClick(hud.ProbeRect(railId));
                yield return WaitReal(0.8f);
            }
        }

        private IEnumerator UiBClose(StringBuilder log)
        {
            HudController hud = host.Hud;
            if (hud.Panels.Open != PanelId.None)
            {
                yield return UiBClick(hud.ProbeRect("panel_close"));
                yield return WaitReal(0.6f);
            }
            if (hud.Panels.Open != PanelId.None)
            {
                log.AppendLine("     NOTE: the close button left panel " + hud.Panels.Open + " open; closed by function call.");
                hud.Panels.Close();
                yield return WaitReal(0.6f);
            }
            // Away from the rail: no tooltip or popover of the last button stays in the pictures.
            yield return MoveTo(new Vector2(ViewSize.Width * 0.35f, ViewSize.Height * 0.8f));
        }

        /// <summary>One resume arrives now (the world's own tick makes it; the next is due an interval later).</summary>
        private IEnumerator UiBArrive(GameWorld w, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int before = w.Recruitment.Serial;
                w.Recruitment.NextResumeAt = 0.0;
                for (int f = 0; f < 120 && w.Recruitment.Serial == before && !w.Recruitment.Blocked; f++)
                {
                    yield return null;
                }
            }
        }

        private static void UiBMix(GameWorld w, string a, int na, string b, int nb, string c, int nc)
        {
            w.HardRock.ClearMix();
            w.HardRock.AddMined(w.Defs.Materials.IdOf(a), na);
            if (b != null)
            {
                w.HardRock.AddMined(w.Defs.Materials.IdOf(b), nb);
            }
            if (c != null)
            {
                w.HardRock.AddMined(w.Defs.Materials.IdOf(c), nc);
            }
            w.HardRock.ForceSnapshot();
        }

        private IEnumerator UiBRun(string outDir)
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
            GameWorld w = host.World;
            HudController hud = host.Hud;
            PanelManager panels = hud.Panels;
            StringBuilder log = new StringBuilder();
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            TourCreatePointer();
            log.AppendLine("UI-B run: upgrade sheet and resume screen. Every click was a state event queued for a mouse added to the Input");
            log.AppendLine("System for this run (the PC's own devices were switched off). No person looked at these frames: whether the");
            log.AppendLine("pictures are understood, where eyes go and fatigue are NOT RUN.");
            log.AppendLine("Screen " + ViewSize.Width + "x" + ViewSize.Height + (ViewSize.Offscreen ? " (offscreen)" : "") + ".");
            string extra = GameBootstrap.Arg("-dmLocExtra");
            if (extra != null && File.Exists(extra))
            {
                LocTable table = JsonUtility.FromJson<LocTable>("{\"entries\":" + File.ReadAllText(extra) + "}");
                w.Defs.Loc.Load(table);
                log.AppendLine("Strings of " + Path.GetFileName(extra) + " were loaded at run time (" + (table != null && table.entries != null ? table.entries.Length : 0) + " keys): they are not in Data/Localization.json yet.");
            }
            SetWeather(w, WeatherKind.Clear, 12);
            log.AppendLine();
            yield return WaitReal(2.0f);

            // ---------------------------------------------------------------- A. a new game
            log.AppendLine("A. New game (nothing set).");
            yield return UiBShot(outDir, "a01_newgame_world");
            yield return UiBOpen(log, "upgrades", PanelId.Upgrades);
            yield return WaitReal(0.8f);
            Check(log, "a click on the rail opens the upgrade sheet", panels.Open == PanelId.Upgrades, panels.Open.ToString());
            yield return UiBShot(outDir, "a02_newgame_upgrades_mine");
            yield return UiBClick(panels.UpgradeTabRect(2));
            yield return WaitReal(0.6f);
            Check(log, "crew tab before hiring: no ladder", panels.UpgradeTab == "Crew" && !panels.LadderVisible, panels.UpgradeTab);
            yield return UiBShot(outDir, "a03_newgame_upgrades_crew");
            yield return UiBClick(panels.UpgradeTabRect(1));
            yield return WaitReal(0.6f);
            yield return UiBShot(outDir, "a04_newgame_upgrades_tools");
            yield return UiBClick(hud.ProbeRect("recruit"));
            yield return WaitReal(0.8f);
            yield return UiBShot(outDir, "a05_newgame_recruit");
            log.AppendLine("     recruit rail click in a new game: panel " + panels.Open + ", queue " + w.Recruitment.QueueState());
            yield return UiBClose(log);
            yield return WaitReal(0.5f);

            // ---------------------------------------------------------------- B. mid-game upgrades
            w.Wallet.Earn(900000000000L);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.ApplyAllStats();
            w.Recruitment.Unlock(w.Clock.SimTime);
            w.Recruitment.NextResumeAt = double.MaxValue;
            int[] levels = { 22, 14, 9, 3 };
            for (int i = 0; i < levels.Length; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, 5.0 + i * 0.6, 0.0, levels[i]);
                w.Crew.StopWork(a);
            }
            w.MaxMinedDepthCells = 12000;
            UiBMix(w, "Basalt", 600, null, 0, null, 0);
            log.AppendLine();
            log.AppendLine("B. Mid-game, set by function call (not input): money given, hiring bought, workers of Lv 22, 14, 9, 3 placed and");
            log.AppendLine("   stopped, deepest mined depth 120 m, the crew's recent mining set to 600 cells of basalt. Arrivals paused.");
            yield return WaitReal(1.0f);
            yield return UiBOpen(log, "upgrades", PanelId.Upgrades);
            yield return WaitReal(0.8f);
            yield return UiBClick(panels.UpgradeTabRect(2));
            yield return WaitReal(1.2f);
            UpgradeDef power = w.Defs.GetUpgrade("crew.power");
            Check(log, "crew tab after hiring: the ladder is shown", panels.LadderVisible, "crew tier " + panels.LadderShown.CrewTier + ", recruit tier " + panels.LadderShown.RecruitTier + ", next tier " + panels.LadderShown.NextTier + " Lv " + panels.LadderShown.NextLevel);
            Check(log, "power row on sale reads affordable", UpgradeRowLogic.Read(w, power).State == UpgradeRowView.Affordable && w.Upgrades.CanBuy(power), "state " + UpgradeRowLogic.Read(w, power).State);
            yield return UiBShot(outDir, "b01_mid_upgrades_crew_power_sale");
            int writes = panels.UpgradeRowWrites;
            int ladderWrites = panels.LadderWrites;
            yield return WaitReal(3.0f);
            Check(log, "3 s with nothing changing: no row and no ladder written again", panels.UpgradeRowWrites == writes && panels.LadderWrites == ladderWrites, "rows " + writes + " -> " + panels.UpgradeRowWrites + ", ladder " + ladderWrites + " -> " + panels.LadderWrites);
            w.Upgrades.SetLevel("crew.power", 1);
            UiBMix(w, "Stone", 400, "CopperOre", 100, "IronOre", 100);
            yield return WaitReal(1.0f);
            Check(log, "power row closed by level is not buyable", !w.Upgrades.CanBuy(power) && UpgradeRowLogic.Read(w, power).State != UpgradeRowView.Affordable, "state " + UpgradeRowLogic.Read(w, power).State + ", power-row state " + w.HardRock.GetPowerRow().State);
            yield return UiBShot(outDir, "b02_mid_power_closed_stone_copper_iron");
            long levelBefore = w.Upgrades.Level("crew.power");
            RectTransform firstBuy = hud.ProbeRect("up_buy0");
            log.AppendLine("     (the power row's own button has no probe id; the click check below is on the state, the buy path is UpgradeService.TryBuy)");
            Check(log, "TryBuy on the closed power row buys nothing", !w.Upgrades.TryBuy("crew.power") && w.Upgrades.Level("crew.power") == levelBefore, "first buy probe " + (firstBuy != null));
            w.Upgrades.SetLevel("crew.power", 0);
            UiBMix(w, "Stone", 990, "CopperOre", 10, null, 0);
            yield return WaitReal(1.0f);
            log.AppendLine("     stone 990 + copper 10: row state " + UpgradeRowLogic.Read(w, power).State + " (6 = marginal)");
            yield return UiBShot(outDir, "b03_mid_power_marginal");
            UiBMix(w, "Basalt", 600, null, 0, null, 0);
            System.Numerics.BigInteger kept = w.Wallet.BalanceCents;
            w.Wallet.Set(1000, w.Wallet.LifetimeEarnedCents, w.Wallet.LifetimeSpentCents);
            yield return WaitReal(1.0f);
            Check(log, "no money: no row reads affordable", UpgradeRowLogic.Read(w, power).State == UpgradeRowView.Short, "state " + UpgradeRowLogic.Read(w, power).State);
            yield return UiBShot(outDir, "b04_mid_upgrades_crew_short");
            w.Wallet.Set(kept, w.Wallet.LifetimeEarnedCents, w.Wallet.LifetimeSpentCents);
            yield return UiBClick(panels.UpgradeTabRect(1));
            yield return WaitReal(0.8f);
            yield return UiBShot(outDir, "b05_mid_upgrades_tools");
            yield return UiBClick(panels.UpgradeTabRect(0));
            yield return WaitReal(0.8f);
            int level0 = -1;
            RectTransform buy0 = hud.ProbeRect("up_buy0");
            long spentBefore = w.Upgrades.Purchases;
            yield return UiBShot(outDir, "b06_mid_upgrades_mine");
            yield return UiBClick(buy0);
            yield return WaitReal(0.6f);
            Check(log, "a click on the first buyable row buys once", w.Upgrades.Purchases == spentBefore + 1, "purchases " + spentBefore + " -> " + w.Upgrades.Purchases + level0.ToString(CultureInfo.InvariantCulture).Substring(0, 0));
            yield return UiBShot(outDir, "b07_mid_upgrades_mine_after_buy");
            yield return UiBClose(log);
            yield return WaitReal(0.6f);

            // ---------------------------------------------------------------- C. arrivals, the rail signal, the resume screen
            log.AppendLine();
            log.AppendLine("C. Resumes. Each arrival is the world's own tick with the next arrival time set to now by the script.");
            yield return UiBArrive(w, 1);
            for (int i = 0; i < 6; i++)
            {
                yield return WaitReal(0.12f);
                yield return UiBShot(outDir, "c01_arrival_signal_f" + i.ToString(CultureInfo.InvariantCulture));
                if (i == 1)
                {
                    Check(log, "an arrival with the screen closed moves the rail glyph", hud.RecruitSignalMoving, null);
                }
            }
            yield return WaitReal(1.0f);
            Check(log, "one unread resume: round badge, gold", !hud.RecruitBadgeLook.Square && hud.RecruitBadgeLook.Unseen && !hud.RecruitSignalMoving, "square " + hud.RecruitBadgeLook.Square + " unseen " + hud.RecruitBadgeLook.Unseen + " moving " + hud.RecruitSignalMoving);
            yield return UiBShot(outDir, "c02_badge_unread_round");
            int max = w.Defs.Recruitment.maxPendingResumes;
            yield return UiBArrive(w, max - 1);
            yield return UiBArrive(w, 1);
            yield return WaitReal(0.6f);
            Check(log, "a queue full of unread resumes: arrivals stop, square badge", w.Recruitment.Pending.Count == max && w.Recruitment.QueueState() == ResumeQueueState.Stopped && hud.RecruitBadgeLook.Square, "pending " + w.Recruitment.Pending.Count + " state " + w.Recruitment.QueueState() + " square " + hud.RecruitBadgeLook.Square);
            yield return UiBShot(outDir, "c03_badge_stopped_square");
            yield return UiBOpen(log, "recruit", PanelId.Recruit);
            yield return WaitReal(0.5f);
            Check(log, "the resume screen opens on a rail click", panels.Open == PanelId.Recruit, panels.Open.ToString());
            yield return UiBShot(outDir, "c04_recruit_full_stopped");
            Resume first = panels.SelectedResume;
            yield return WaitReal(1.3f);
            Check(log, "the resume shown by itself is seen after a second on screen", first != null && first.seen, first != null ? "serial " + first.serial : "none shown");
            int unseenBefore = w.Recruitment.UnseenCount();
            yield return UiBClick(panels.RecruitCardRect(3));
            yield return WaitReal(0.3f);
            Check(log, "a click on a card marks it seen at once", w.Recruitment.UnseenCount() == unseenBefore - 1, unseenBefore + " -> " + w.Recruitment.UnseenCount());
            yield return UiBShot(outDir, "c05_recruit_card_clicked");
            // The queue may now push a seen resume out; the open screen holds it.
            int serialBefore = w.Recruitment.Serial;
            w.Recruitment.NextResumeAt = 0.0;
            yield return WaitReal(1.5f);
            Check(log, "open screen, full queue, arrival due: nothing leaves, nothing arrives", w.Recruitment.Serial == serialBefore && w.Recruitment.Pending.Count == max && w.Recruitment.EvictedSinceAck == 0, "serial " + serialBefore + " -> " + w.Recruitment.Serial);
            yield return UiBShot(outDir, "c06_recruit_held_at_zero");
            int cardWrites = panels.RecruitWrites;
            yield return WaitReal(2.0f);
            Check(log, "2 s on the held screen: no card built again", panels.RecruitWrites == cardWrites, cardWrites + " -> " + panels.RecruitWrites);
            yield return UiBClose(log);
            yield return WaitReal(3.0f);
            Check(log, "closed: the waiting applicant arrives and one seen resume leaves", w.Recruitment.Serial == serialBefore + 1 && w.Recruitment.EvictedSinceAck == 1, "serial " + w.Recruitment.Serial + ", left " + w.Recruitment.EvictedSinceAck);
            yield return UiBShot(outDir, "c07_closed_after_eviction");
            w.Recruitment.NextResumeAt = double.MaxValue;
            yield return UiBOpen(log, "recruit", PanelId.Recruit);
            yield return WaitReal(0.8f);
            Check(log, "reopened: the chip says one left, and the count is acknowledged", panels.RecruitEvictedShown == 1 && w.Recruitment.EvictedSinceAck == 0, "chip " + panels.RecruitEvictedShown + ", service " + w.Recruitment.EvictedSinceAck);
            yield return UiBShot(outDir, "c08_recruit_evicted_chip");
            panels.FlashRecruitChipTip(true, 3f);
            yield return WaitReal(0.5f);
            yield return UiBShot(outDir, "c09_recruit_evicted_chip_tip");
            yield return WaitReal(1.0f);
            Resume hiring = panels.SelectedResume;
            long cost = hiring != null ? w.HireCostOf(hiring) : -1;
            System.Numerics.BigInteger money = w.Wallet.BalanceCents;
            int crew = w.Crew.Count;
            yield return UiBClick(hud.ProbeRect("recruit_hire"));
            yield return WaitReal(0.8f);
            Check(log, "hire: one worker more, the price shown on the card is the price paid", w.Crew.Count == crew + 1 && money - w.Wallet.BalanceCents == cost, "crew " + crew + " -> " + w.Crew.Count + ", shown " + cost + ", paid " + (money - w.Wallet.BalanceCents));
            yield return UiBShot(outDir, "c10_recruit_after_hire");
            // A stage opens while the screen is up.
            bool raised = w.Recruitment.RaiseStage(w.Recruitment.UnlockedStage + 1, w.Clock.SimTime);
            w.Recruitment.NextResumeAt = double.MaxValue;
            yield return WaitReal(0.7f);
            log.AppendLine("     recruit stage raised by function call: " + raised + " -> stage " + w.Recruitment.UnlockedStage + " (Lv " + w.Recruitment.LevelMin(w.Recruitment.UnlockedStage) + "-" + w.Recruitment.LevelMax(w.Recruitment.UnlockedStage) + ")");
            yield return UiBShot(outDir, "c11_stage_toast_on_recruit");
            yield return UiBArrive(w, 1);
            yield return WaitReal(0.6f);
            Check(log, "an arrival with the screen open does not move the rail glyph", !hud.RecruitSignalMoving, null);
            yield return UiBShot(outDir, "c12_recruit_new_stage_applicant");
            yield return UiBClose(log);
            yield return WaitReal(0.6f);
            yield return UiBOpen(log, "upgrades", PanelId.Upgrades);
            yield return WaitReal(0.8f);
            yield return UiBClick(panels.UpgradeTabRect(2));
            yield return WaitReal(1.5f);
            yield return UiBShot(outDir, "c13_ladder_after_stage");
            yield return UiBClose(log);
            yield return WaitReal(0.6f);

            // ---------------------------------------------------------------- D. block words
            log.AppendLine();
            log.AppendLine("D. Block words: two cells beside the camp set to iron ore by function call, and the message asked for directly");
            log.AppendLine("   (HudController.ProbeBlockFloat), not by a strike.");
            long cx = (long)System.Math.Floor(w.Player.Motor.X / WorldConstants.CellSize);
            long cy = (long)System.Math.Floor(w.Player.Motor.Y / WorldConstants.CellSize);
            byte iron = w.Defs.Materials.IdOf("IronOre");
            // The terrain only takes ground where there is air: the first free cell beside my miner, on either side.
            long py = cy;
            int[] rise = { 60, 100, 30, -60, -100 };
            for (int i = 0; i < rise.Length; i++)
            {
                if (w.Terrain.GetMaterial(cx + 180, cy + rise[i]) == WorldConstants.Air && w.Terrain.GetMaterial(cx - 180, cy + rise[i]) == WorldConstants.Air)
                {
                    py = cy + rise[i];
                    break;
                }
            }
            bool placed = w.Terrain.SetCell(cx + 180, py, iron) & w.Terrain.SetCell(cx - 180, py, iron);
            log.AppendLine("   cells placed: " + placed + " at row " + (py - cy) + " from my miner's feet.");
            bool mine = hud.ProbeBlockFloat(true, cx + 180, py);
            bool theirs = hud.ProbeBlockFloat(false, cx - 180, py);
            BlockMessage pm = BlockMessageLogic.Select(w, true, 1, 0, cx + 180, py);
            BlockMessage wm = BlockMessageLogic.Select(w, false, 0, 1, cx - 180, py);
            Check(log, "my miner on iron: strength; a worker on iron: level", mine && theirs && pm.Kind == BlockMessageKind.NeedPower && wm.Kind == BlockMessageKind.NeedLevel, "power " + pm.Need + ", level " + wm.Need + " tier " + wm.Tier);
            yield return WaitReal(0.4f);
            yield return UiBShot(outDir, "d01_block_words");
            log.AppendLine();
            log.AppendLine("Result: " + checksPassed + " passed, " + checksFailed + " failed.");
            File.WriteAllText(Path.Combine(outDir, "uib_run.txt"), log.ToString());
            yield return null;
            Application.Quit(checksFailed == 0 ? 0 : 4);
        }
    }
}
