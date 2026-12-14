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
    /// -dmUiCRun &lt;outDir&gt; [-dmUiCMigrated]: the capture run of the UI-C bundle (Esc system panel, action-first
    /// tutorial, key notices, refused jump). Every key and click is a device state event queued for a mouse and a
    /// keyboard added for this run, as in -dmInputRun; where the script does something a player could not (money given,
    /// rock carved, a step set) the log says so. Pictures and uic_run.txt go to outDir. No person looked at anything.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private string uicDir;
        private bool uicSampling;
        private int uicFrame;

        public void BeginUiC(string outDir)
        {
            uicDir = outDir;
            StartCoroutine(UiCRun(outDir, GameBootstrap.HasArg("-dmUiCMigrated")));
        }

        /// <summary>A picture every half second of real time while a sequence plays: the frames of "what the player saw".</summary>
        private IEnumerator UiCSampler(string dir, float every)
        {
            Directory.CreateDirectory(dir);
            uicSampling = true;
            float next = Time.realtimeSinceStartup;
            while (uicSampling)
            {
                if (Time.realtimeSinceStartup >= next)
                {
                    next += every;
                    ViewSize.Capture(Path.Combine(dir, "f_" + uicFrame.ToString("0000", CultureInfo.InvariantCulture) + ".png"));
                    uicFrame++;
                }
                yield return null;
            }
        }

        private IEnumerator UiCBurst(string dir, string name, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                ViewSize.Capture(Path.Combine(dir, name + "_f" + i.ToString("00", CultureInfo.InvariantCulture) + ".png"));
                // One picture every 50 ms of real time: a windowless run draws far more frames than a screen shows.
                yield return WaitReal(0.05f);
            }
        }

        /// <summary>Screen pixel of the middle of a control, on a screen or offscreen (a camera canvas there).</summary>
        private static Vector2 DeployPoint01(RectTransform rt)
        {
            return DeployPoint(rt, 0.5f, 0.5f);
        }

        private IEnumerator UiCRun(string outDir, bool migrated)
        {
            Directory.CreateDirectory(outDir);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputProbe.Open(Path.Combine(outDir, "probe.log"));
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            HudController hud = host.Hud;
            StringBuilder log = new StringBuilder();
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            log.AppendLine("UI-C capture run (" + (migrated ? "mine from before the key change" : "new game with tutorial") + "). Injected input only: device state events queued for a mouse and a");
            log.AppendLine("keyboard added for this run. Not covered: the operating system, the physical devices, and what a person sees or understands.");
            log.AppendLine("Screen " + ViewSize.Width + "x" + ViewSize.Height + ", zoom " + host.CameraCtl.PixelsPerCell.ToString("0.##", CultureInfo.InvariantCulture) + " px/cell.");
            log.AppendLine();
            SetWeather(w, WeatherKind.Clear, 12);
            yield return WaitReal(1.5f);
            yield return MoveTo(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.75f));
            if (migrated)
            {
                yield return UiCKeyNotices(outDir, log, hud, p);
            }
            else
            {
                yield return UiCTutorial(outDir, log, hud, w, p);
                yield return UiCSystemPanel(outDir, log, hud, w, p);
                yield return UiCRefusedJump(outDir, log, hud, w, p);
            }
            log.AppendLine();
            log.AppendLine("checks passed " + checksPassed + ", failed " + checksFailed);
            File.WriteAllText(Path.Combine(outDir, "uic_run.txt"), log.ToString());
            InputProbe.Close();
            Application.Quit();
        }

        private IEnumerator UiCTutorial(string outDir, StringBuilder log, HudController hud, GameWorld w, PlayerAgent p)
        {
            log.AppendLine("== A. New game: the tutorial's first steps, each ended by the action itself");
            float start = Time.realtimeSinceStartup;
            StartCoroutine(UiCSampler(Path.Combine(outDir, "tutorial_frames"), 0.5f));
            Check(log, "a new game starts at the walk step with no sentence card", host.TutorialStep == TutorialController.Move, "step " + host.TutorialStep);
            yield return Shot(outDir, "01_step_move.png");
            double x0 = p.Motor.X;
            yield return HoldKeys(0.9f, Key.D);
            yield return Frames(3);
            Check(log, "holding D for 0.9 s walks more than 0.5 m and that alone ends the walk step", host.TutorialStep == TutorialController.Jump, "moved " + P(p.Motor.X - x0) + " m, step " + host.TutorialStep);
            yield return WaitReal(0.4f);
            yield return Shot(outDir, "02_step_jump.png");
            yield return TapKey(Key.Space);
            yield return Frames(3);
            Check(log, "Space ends the jump step at take-off (the landing is not waited for)", host.TutorialStep == TutorialController.Dig, "step " + host.TutorialStep + ", last try " + p.Motor.LastJumpTry);
            yield return WaitReal(1.0f);
            yield return Shot(outDir, "03_step_dig.png");
            for (int i = 0; i < 8 && p.LifetimeCellsMined == 0; i++)
            {
                Vector2 at = ScreenOf(p.Motor.X + 0.6 * (p.Motor.Facing >= 0 ? 1 : -1), p.Motor.Y - 0.25);
                yield return Click(at, true);
                yield return WaitReal(1.4f);
            }
            yield return Frames(15);
            Check(log, "a right click on the marked tile digs and that ends the dig step", p.LifetimeCellsMined > 0 && host.TutorialStep == TutorialController.Sell, "cells " + p.LifetimeCellsMined + ", step " + host.TutorialStep);
            // W-L3: the sell cue is far from my miner; one short guide leaves the miner towards it (0.35 s after the step).
            bool guided = false;
            for (int i = 0; i < 16; i++)
            {
                guided |= hud.GuideShown;
                ViewSize.Capture(Path.Combine(outDir, "04g_sell_guide_f" + i.ToString("00", CultureInfo.InvariantCulture) + ".png"));
                yield return WaitReal(0.1f);
            }
            Check(log, "the far sell cue is pointed at once from my miner, then the pointer is gone", guided && !hud.GuideShown, "shown " + guided + ", still " + hud.GuideShown);
            yield return Shot(outDir, "04_step_sell.png");
            Facility hq = w.Facilities.HQ;
            if (hq != null)
            {
                // Towards the sale point until it is well inside the picture, then the right click a player would give.
                Key toward = hq.x < p.Motor.X ? Key.A : Key.D;
                for (int i = 0; i < 12; i++)
                {
                    Vector2 s = ScreenOf(hq.x, hq.y + 1.0);
                    if (s.x > 200f && s.x < ViewSize.Width - 200f)
                    { break; }
                    yield return HoldKeys(0.6f, toward);
                }
                yield return WaitReal(0.5f);
                yield return Shot(outDir, "05_step_sell_in_view.png");
                yield return Click(ScreenOf(hq.x, hq.y + 1.0), true);
                float until = Time.realtimeSinceStartup + 20f;
                while (w.Sales.SalesCount == 0 && Time.realtimeSinceStartup < until)
                {
                    yield return null;
                }
                yield return WaitReal(0.6f);
                Check(log, "a right click on the sale point sells and that ends the sell step", w.Sales.SalesCount > 0 && host.TutorialStep == TutorialController.Upgrade, "sales " + w.Sales.SalesCount + ", step " + host.TutorialStep);
            }
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "06_step_upgrade.png");
            log.AppendLine("first five steps took " + P(Time.realtimeSinceStartup - start) + " s of real time (script pace, not a person's)");
            // The upgrade window, opened by its key; its first payable row bought by a click.
            yield return TapKey(Key.U);
            yield return WaitReal(0.6f);
            yield return Shot(outDir, "07_step_upgrade_window.png");
            RectTransform buy = hud.ProbeRect("up_buy0");
            if (buy != null)
            {
                yield return Click(DeployPoint01(buy), false);
                yield return Frames(20);
            }
            bool bought = FrontEnd.StepDone(w, 2);
            log.AppendLine("upgrade bought by a click on the first row: " + bought + " (money " + UiFmt.Money(w.Wallet.BalanceCents) + ")");
            if (!bought)
            {
                log.AppendLine("SCRIPT: money given and an upgrade bought by call, the click did not buy one");
                host.DevAddMoney(100000);
                for (int i = 0; i < w.Defs.Upgrades.Length && !FrontEnd.StepDone(w, 2); i++)
                {
                    if (w.Defs.Upgrades[i].category != "Automation")
                    {
                        w.Upgrades.TryBuy(w.Defs.Upgrades[i].id);
                    }
                }
            }
            yield return WaitReal(0.5f);
            bool sheetOpen = hud.Panels.Open != PanelId.None;
            yield return TapKey(Key.Escape);
            yield return Frames(4);
            Check(log, "Esc with the upgrade window open closes the window and opens no panel", sheetOpen && hud.Panels.Open == PanelId.None && !hud.Front.SystemOpen, "sheet was open " + sheetOpen + ", panel " + hud.Front.Sys.Page);
            yield return WaitReal(0.5f);
            Check(log, "buying one upgrade ends the upgrade step", host.TutorialStep == TutorialController.Unlock, "step " + host.TutorialStep);
            // The unlock step has two faces: short of the price (the track fills) and paid for (ring and click word).
            System.Numerics.BigInteger had = w.Wallet.BalanceCents;
            long unlockPrice = w.Upgrades.NextCost(w.Defs.GetUpgrade("crew.recruit"));
            w.Wallet.BalanceCents = unlockPrice * 6 / 10;
            log.AppendLine("SCRIPT: money set to 60 % of the unlock price for one picture, then put back (" + UiFmt.Money(had) + ")");
            yield return WaitReal(1.0f);
            yield return Shot(outDir, "08a_step_unlock_short.png");
            w.Wallet.BalanceCents = had;
            yield return WaitReal(1.0f);
            log.AppendLine("unlock step with the price in hand: money " + UiFmt.Money(w.Wallet.BalanceCents) + ", price " + UiFmt.Money(unlockPrice));
            yield return Shot(outDir, "08_step_unlock.png");
            uicSampling = false;
            yield return Frames(2);
            log.AppendLine("frames in tutorial_frames: " + uicFrame + " (one every 0.5 s of real time)");
            // The last two steps need hiring to be paid for and a worker: set by the script, shown as they stand.
            log.AppendLine("SCRIPT: steps 7 and 8 set by call for a picture each (their completion was not played)");
            host.TutorialStep = TutorialController.Hire;
            yield return WaitReal(0.6f);
            yield return Shot(outDir, "09_step_hire_set_by_script.png");
            // W-L3: with the recruit window open the hire button is framed in its own shape, over the window.
            log.AppendLine("SCRIPT: hiring unlocked and one applicant made to arrive by call");
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.ApplyAllStats();
            w.Recruitment.Unlock(w.Clock.SimTime);
            yield return UiBArrive(w, 1);
            yield return WaitReal(0.5f);
            yield return TapKey(Key.R);
            yield return WaitReal(0.5f);
            if (hud.Panels.Open != PanelId.Recruit)
            {
                log.AppendLine("SCRIPT: R did not open the recruit window; opened by call");
                hud.Panels.Show(PanelId.Recruit);
            }
            yield return WaitReal(0.8f);
            yield return Shot(outDir, "09b_step_hire_window_open.png");
            Check(log, "hire step with the recruit window open: the button has its frame, no ring", hud.Panels.Open == PanelId.Recruit && hud.StepFrameShown, "open " + hud.Panels.Open + ", frame " + hud.StepFrameShown);
            yield return TapKey(Key.Escape);
            yield return WaitReal(0.4f);
            log.AppendLine("SCRIPT: one worker placed beside my miner by call, told to stop");
            w.Crew.StopWork(DebugWorldTools.SpawnWorker(w, p.Motor.X + 1.5, p.Motor.Y, 3));
            host.TutorialStep = TutorialController.Deploy;
            yield return WaitReal(0.6f);
            yield return Shot(outDir, "10_step_deploy_set_by_script.png");
            // W-L3: the crew list open on the place step shows the drag itself, three times at most.
            yield return MoveTo(new Vector2(ViewSize.Width * 0.3f, ViewSize.Height * 0.85f));
            yield return TapKey(Key.E);
            yield return WaitReal(0.5f);
            bool demo = false;
            for (int i = 0; i < 26; i++)
            {
                demo |= hud.DeployDemoShown;
                ViewSize.Capture(Path.Combine(outDir, "10b_deploy_demo_f" + i.ToString("00", CultureInfo.InvariantCulture) + ".png"));
                yield return WaitReal(0.1f);
            }
            Check(log, "place step with the crew list open: the drag is shown from the first row", hud.Panels.Open == PanelId.Crew && demo, "open " + hud.Panels.Open + ", demo " + demo + ", age " + P(hud.DeployDemoAge));
            float limit = Time.realtimeSinceStartup + 8f;
            while (hud.DeployDemoShown && Time.realtimeSinceStartup < limit)
            {
                yield return null;
            }
            Check(log, "the shown drag stops by itself after three times", !hud.DeployDemoShown, "age " + P(hud.DeployDemoAge));
            yield return Shot(outDir, "10c_deploy_demo_over.png");
            log.AppendLine("SCRIPT: reduce motion switched on by call for one picture of the still arrow, then off; the step set again to start the demo");
            DeviceSettings.ReduceMotion = true;
            host.TutorialStep = TutorialController.Hire;
            yield return Frames(3);
            host.TutorialStep = TutorialController.Deploy;
            yield return WaitReal(0.8f);
            yield return Shot(outDir, "10d_deploy_demo_reduce_motion.png");
            DeviceSettings.ReduceMotion = false;
            yield return TapKey(Key.E);
            yield return WaitReal(0.4f);
            // Skip is a click on the chip's word.
            host.TutorialStep = TutorialController.Unlock;
            yield return WaitReal(0.3f);
            host.EndTutorial();
            yield return WaitReal(0.4f);
            Check(log, "after the tutorial ends no step cue is left", host.TutorialStep < 0 && !hud.Front.CardVisible, "");
        }

        private IEnumerator UiCSystemPanel(string outDir, StringBuilder log, HudController hud, GameWorld w, PlayerAgent p)
        {
            log.AppendLine();
            log.AppendLine("== B. Esc: the left system panel, the game running behind it");
            yield return Shot(outDir, "20_before_esc.png");
            yield return TapKey(Key.Escape);
            yield return Frames(2);
            Check(log, "Esc with nothing else open opens the system panel on its main list", hud.Front.Sys.Page == SystemPage.Main, hud.Front.Sys.Page.ToString());
            yield return UiCBurst(outDir, "21_esc_opening", 6);
            yield return WaitReal(0.4f);
            yield return Shot(outDir, "22_esc_main.png");
            Check(log, "with the panel open the HUD is in its panel look (money chip over the panel, capsule not drawn)", hud.SystemPanelLook, hud.ProbeMoneyCanvas);
            double t0 = w.Clock.SimTime;
            double x0 = p.Motor.X;
            float zoom = host.CameraCtl.PixelsPerCell;
            yield return HoldKeys(0.6f, Key.D);
            yield return TapKey(Key.Space);
            yield return TapKey(Key.U);
            Check(log, "behind the panel the game goes on", w.Clock.SimTime - t0 > 0.3, "sim time +" + P(w.Clock.SimTime - t0) + " s");
            Check(log, "behind the panel D, Space and U do nothing", System.Math.Abs(p.Motor.X - x0) < 0.01 && hud.Panels.Open == PanelId.None && !p.Motor.Airborne, "moved " + P(p.Motor.X - x0) + " m, sheet " + hud.Panels.Open);
            yield return TapKey(Key.P);
            yield return Frames(2);
            bool pausedBehind = host.IsPaused;
            yield return TapKey(Key.P);
            yield return Frames(2);
            Check(log, "P pauses and resumes behind the panel", pausedBehind && !host.IsPaused, "paused " + pausedBehind);
            yield return TapKey(Key.F10);
            yield return WaitReal(0.4f);
            Check(log, "F10 goes to the settings page of the panel", hud.Front.Sys.Page == SystemPage.Settings, hud.Front.Sys.Page.ToString());
            yield return Shot(outDir, "23_esc_settings.png");
            RectTransform motion = hud.ProbeRect("sys_motion");
            if (motion != null)
            {
                yield return Click(DeployPoint01(motion), false);
                yield return WaitReal(0.3f);
                Check(log, "a click on the reduce-motion switch turns it on at once", DeviceSettings.ReduceMotion, "");
                yield return Shot(outDir, "24_reduce_motion_on.png");
                yield return TapKey(Key.Escape);
                yield return TapKey(Key.Escape);
                yield return TapKey(Key.Escape);
                yield return Frames(1);
                // With motion reduced the panel is simply there on the first frame.
                yield return Shot(outDir, "25_reduce_motion_open_frame.png");
                yield return TapKey(Key.F10);
                yield return WaitReal(0.3f);
                motion = hud.ProbeRect("sys_motion");
                if (motion != null)
                {
                    yield return Click(DeployPoint01(motion), false);
                    yield return WaitReal(0.3f);
                }
                Check(log, "a second click turns reduce motion off again", !DeviceSettings.ReduceMotion, "");
            }
            else
            {
                Check(log, "the reduce-motion switch is on the settings page", false, "no rect");
            }
            yield return TapKey(Key.Escape);
            yield return Frames(3);
            Check(log, "Esc on a page goes back to the main list", hud.Front.Sys.Page == SystemPage.Main, hud.Front.Sys.Page.ToString());
            yield return TapKey(Key.Escape);
            yield return Frames(3);
            Check(log, "Esc on the main list closes the panel", !hud.Front.SystemOpen, hud.Front.Sys.Page.ToString());
            yield return WaitReal(0.4f);
            Check(log, "the zoom was not changed behind the panel", host.CameraCtl.PixelsPerCell == zoom, "");
            // Orders: queued by right clicks, kept by Esc, cancelled only by the chip's cross.
            // Away from the sale point first: the ground under a building is not dug.
            Facility yard = w.Facilities.HQ;
            int away = yard != null && yard.x > p.Motor.X ? -1 : 1;
            for (int i = 0; i < 10 && yard != null && System.Math.Abs(p.Motor.X - yard.x) < 6.0; i++)
            {
                yield return HoldKeys(0.5f, away > 0 ? Key.D : Key.A);
            }
            yield return WaitReal(0.4f);
            for (int i = 0; i < 6; i++)
            {
                yield return Click(ScreenOf(p.Motor.X + away * (0.6 + 0.25 * i), p.Motor.Y - 0.25), true);
            }
            yield return WaitReal(0.4f);
            int queued = p.Queue.Count;
            yield return Shot(outDir, "26_queue_chip.png");
            yield return TapKey(Key.Escape);
            yield return WaitReal(0.4f);
            Check(log, "Esc with orders waiting opens the panel and cancels nothing", hud.Front.SystemOpen && queued > 0 && InputProbe.Count("cancel_orders") == 0, "queued " + queued + ", now " + p.Queue.Count);
            yield return Shot(outDir, "27_esc_with_orders.png");
            yield return TapKey(Key.Escape);
            yield return WaitReal(0.4f);
            RectTransform cross = hud.ProbeRect("queue_cancel");
            if (cross != null)
            {
                yield return MoveTo(DeployPoint01(cross));
                yield return WaitReal(0.3f);
                yield return Shot(outDir, "28_queue_chip_hover.png");
                yield return Click(DeployPoint01(cross), false);
                yield return WaitReal(0.4f);
            }
            Check(log, "the chip's cross cancels the waiting orders", cross != null && p.Queue.Count == 0 && InputProbe.Count("cancel_orders") == 1, "chip " + (cross != null) + ", queue " + p.Queue.Count);
            yield return Shot(outDir, "29_queue_cancelled.png");
            yield return MoveTo(new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.75f));
        }

        private IEnumerator UiCRefusedJump(string outDir, StringBuilder log, HudController hud, GameWorld w, PlayerAgent p)
        {
            log.AppendLine();
            log.AppendLine("== C. A jump that does not happen is marked at my miner, without words");
            yield return WaitReal(1.0f);
            // In the air: Space, and Space again well before the landing.
            yield return TapKey(Key.Space);
            yield return Frames(4);
            yield return TapKey(Key.Space);
            log.AppendLine("second Space in the air: last try " + p.Motor.LastJumpTry + ", airborne " + p.Motor.Airborne);
            yield return UiCBurst(outDir, "30_refused_in_air", 14);
            yield return WaitReal(1.0f);
            // Under a low roof: the script carves a pit and a 1.2 m high tunnel to the right; walking in and pressing Space is input.
            double x = p.Motor.X;
            double y = p.Motor.Y;
            log.AppendLine("SCRIPT: carved a pit and a 1.2 m high tunnel to the right of my miner (DebugWorldTools.Carve)");
            DebugWorldTools.Carve(w, x + 1.0, y - 1.5, x + 2.2, y + 0.01);
            DebugWorldTools.Carve(w, x + 2.2, y - 1.5, x + 6.0, y - 0.3);
            yield return WaitReal(0.5f);
            yield return HoldKeys(3.2f, Key.D);
            yield return WaitReal(0.8f);
            int serial = p.Motor.LastJumpTrySerial;
            yield return TapKey(Key.Space);
            yield return Frames(2);
            bool refused = p.Motor.LastJumpTrySerial != serial && (p.Motor.LastJumpTry == JumpTry.NoHeadroom || p.Motor.LastJumpTry == JumpTry.NoFit);
            Check(log, "Space under a 1.2 m roof is refused for headroom", refused, "at x +" + P(p.Motor.X - x) + " y " + P(p.Motor.Y - y) + ", last try " + p.Motor.LastJumpTry);
            yield return UiCBurst(outDir, "31_refused_low_roof", 12);
            yield return WaitReal(0.6f);
            yield return Shot(outDir, "32_after_refusal.png");
        }

        private IEnumerator UiCKeyNotices(string outDir, StringBuilder log, HudController hud, PlayerAgent p)
        {
            log.AppendLine("== D. A mine from before the key change: key caps round my miner, gone as each key is used");
            Check(log, "the five notices are owed and no tutorial runs", hud.KeyHints != null && hud.KeyHints.Bits == KeyHints5.All && host.TutorialStep < 0, hud.KeyHints == null ? "none" : hud.KeyHints.Bits.ToString());
            yield return WaitReal(0.5f);
            yield return Shot(outDir, "40_key_notices.png");
            yield return HoldKeys(0.4f, Key.D);
            yield return WaitReal(0.4f);
            Check(log, "after D only its cap is gone", hud.KeyHints != null && hud.KeyHints.Bits == (KeyHints5.All & ~KeyHints5.Right), hud.KeyHints == null ? "none" : hud.KeyHints.Bits.ToString());
            yield return Shot(outDir, "41_after_d.png");
            yield return HoldKeys(0.4f, Key.A);
            yield return TapKey(Key.Space);
            yield return WaitReal(1.0f);
            Check(log, "after A and Space the F and O caps remain", hud.KeyHints != null && hud.KeyHints.Bits == (KeyHints5.Focus | KeyHints5.Automation), hud.KeyHints == null ? "none" : hud.KeyHints.Bits.ToString());
            yield return Shot(outDir, "42_f_and_o_left.png");
            yield return TapKey(Key.F);
            yield return TapKey(Key.O);
            yield return WaitReal(0.5f);
            Check(log, "F and O used: no notice is left and it is stored", hud.KeyHints != null && hud.KeyHints.Bits == 0 && DeviceSettings.KeyHints == 0, "");
            yield return TapKey(Key.O);
            yield return WaitReal(0.4f);
            yield return Shot(outDir, "43_no_notice.png");
        }
    }
}
