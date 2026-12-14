using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>
    /// -dmStageRun &lt;outDir&gt;: stage rules from a new game. A dig with the left button held until the stamina is gone,
    /// the screen between digs, the web of skills and its card, resumes, and the next stage's sale point. Clicks and
    /// holds are state events queued for a mouse added to the Input System for the run; what is given by function call
    /// (money, levels) is said in the log. Pictures and stage_run.txt go to outDir.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StageRunHook()
        {
            string dir = GameBootstrap.Arg("-dmStageRun");
            if (dir == null)
            { return; }
            GameBootstrap boot = Object.FindAnyObjectByType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("[DeepMine] -dmStageRun: no GameBootstrap in the scene");
                Application.Quit(3);
                return;
            }
            AutomationRunner r = boot.GetComponent<AutomationRunner>();
            if (r == null)
            {
                r = boot.gameObject.AddComponent<AutomationRunner>();
            }
            r.host = boot;
            r.StartCoroutine(r.StageRun(dir));
        }

        private int stageNudges;

        private Vector2 StageScreenOf(double x, double y)
        {
            CameraController cam = host.CameraCtl;
            double ppm = PixelGrid.PixelsPerMeter(cam.PixelsPerCell);
            return new Vector2((float)(ViewSize.Width * 0.5 + (x - cam.FocusX) * ppm), (float)(ViewSize.Height * 0.5 + (y - cam.FocusY) * ppm));
        }

        /// <summary>The left button held under my miner's feet, re-aimed as the pit deepens, until the stamina is gone or time is up.</summary>
        private IEnumerator StageDig(GameWorld w, float seconds, float side)
        {
            float until = Time.realtimeSinceStartup + seconds;
            float stamina = w.Player.Stamina;
            float changedAt = Time.realtimeSinceStartup;
            injLeft = true;
            while (Time.realtimeSinceStartup < until && w.StagePhase == StagePhase.Running && w.Player.HasStaminaForStrike && !w.StageCleared)
            {
                if (w.Player.Stamina != stamina)
                {
                    stamina = w.Player.Stamina;
                    changedAt = Time.realtimeSinceStartup;
                }
                if (Time.realtimeSinceStartup - changedAt > 12f)
                {
                    // No strike for twelve seconds: the run goes on and says so.
                    break;
                }
                if (Time.realtimeSinceStartup - changedAt > 1.2f)
                {
                    // Nothing in reach from here: down the frame (S), and a step aside when that does not help either.
                    stageNudges++;
                    yield return HoldKeys(0.5f, Key.S);
                    if (w.Player.Stamina == stamina && (stageNudges & 1) == 0)
                    {
                        yield return HoldKeys(0.15f, (stageNudges & 2) == 0 ? Key.D : Key.A);
                    }
                }
                PlayerAgent p = w.Player;
                // Under the boots, a little to one side and then the other: the pit grows as wide as the miner.
                int beat = (int)(Time.realtimeSinceStartup * 2f) % 3;
                injPos = StageScreenOf(p.Motor.X + (beat - 1) * side, p.Motor.Y - 0.12);
                QueueMouse();
                yield return Frames(4);
            }
            injLeft = false;
            QueueMouse();
            yield return Frames(3);
        }

        private IEnumerator StageWaitHub(GameWorld w, FrontEnd front, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until && (w.StagePhase != StagePhase.Hub || !front.StageHubOpen || front.StageFading))
            {
                yield return null;
            }
            yield return WaitReal(0.4f);
        }

        private IEnumerator StageWaitDig(GameWorld w, FrontEnd front, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until && (w.StagePhase != StagePhase.Running || front.StageFading))
            {
                yield return null;
            }
            yield return WaitReal(0.6f);
        }

        /// <summary>
        /// 48 frames from the click that buys the first skill: a picture each frame and, per frame, the scale, angle and
        /// line growth of a lock that turns into a skill (player.backpack) and of a hidden one that comes in (economy.sell).
        /// </summary>
        private IEnumerator StageAppearBurst(FrontEnd front, string dir)
        {
            Directory.CreateDirectory(dir);
            float keep = UiTime.FixedStep;
            UiTime.FixedStep = 1f / 60f;
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("frame,id,active,scale,angle,line");
            string[] ids = { "player.backpack", "economy.sell" };
            for (int f = 0; f < 48; f++)
            {
                yield return null;
                ViewSize.Capture(Path.Combine(dir, "f" + f.ToString("00", CultureInfo.InvariantCulture) + ".png"));
                for (int i = 0; i < ids.Length; i++)
                {
                    float scale;
                    float angle;
                    float line;
                    bool on = front.SkillAppearProbe(ids[i], out scale, out angle, out line);
                    csv.Append(f).Append(',').Append(ids[i]).Append(',').Append(on ? 1 : 0).Append(',')
                        .Append(scale.ToString("0.000", CultureInfo.InvariantCulture)).Append(',')
                        .Append(angle.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                        .Append(line.ToString("0.000", CultureInfo.InvariantCulture)).AppendLine();
                }
            }
            File.WriteAllText(Path.Combine(dir, "appear.csv"), csv.ToString());
            UiTime.FixedStep = keep;
        }

        private IEnumerator StageRun(string outDir)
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
            FrontEnd front = hud.Front;
            StringBuilder log = new StringBuilder();
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            TourCreatePointer();
            log.AppendLine("Stage run. Clicks and holds are injected mouse events; no person looked at these frames (gaze, fatigue: NOT RUN).");
            SetWeather(w, WeatherKind.Clear, 12);
            yield return WaitReal(2.0f);
            Check(log, "a new game is stage 1, digging", w.StageRules && w.StageNumber == 1 && w.StagePhase == StagePhase.Running, w.StagePhase.ToString());
            Check(log, "a new game offers x1 only", w.UnlockedSpeed == 1, w.UnlockedSpeed.ToString(CultureInfo.InvariantCulture));
            log.AppendLine("     Money " + w.Wallet.BalanceCents + " cents, stamina " + w.Player.MaxStamina.ToString("0", CultureInfo.InvariantCulture) + ", goal " + w.StageGoalDepth.ToString("0.0", CultureInfo.InvariantCulture) + " m.");
            yield return UiBShot(outDir, "s01_start");
            float t0 = Time.realtimeSinceStartup;
            yield return StageDig(w, 4f, 0.15f);
            yield return UiBShot(outDir, "s02_digging");
            yield return StageDig(w, 90f, 0.15f);
            yield return WaitReal(0.5f);
            log.AppendLine("     First dig by held left button: " + (Time.realtimeSinceStartup - t0).ToString("0.0", CultureInfo.InvariantCulture) + " s, pit " + w.StageDeepMeters.ToString("0.00", CultureInfo.InvariantCulture) + " m, stamina " + w.Player.Stamina.ToString("0.0", CultureInfo.InvariantCulture) + ", bag " + w.Player.Backpack.MassGrams + " g.");
            Check(log, "the held button dug", w.StageDeepMeters > 0.2, w.StageDeepMeters.ToString("0.00", CultureInfo.InvariantCulture));
            Check(log, "the stamina ran out", !w.Player.HasStaminaForStrike, w.Player.Stamina.ToString("0.0", CultureInfo.InvariantCulture));
            yield return UiBShot(outDir, "s03_spent");
            // Carrying the load back by hand is not part of this run: the dig is closed from the strip.
            yield return UiBClick(front.StageEndRect);
            yield return StageWaitHub(w, front, 4f);
            Check(log, "the screen between digs came", w.StagePhase == StagePhase.Hub && front.StageHubOpen, w.LastStageEnd.ToString());
            Check(log, "resumes are closed before hiring is unlocked", front.StageHubOpen && !front.StageResumesOpen, "");
            yield return UiBShot(outDir, "s04_hub");
            yield return UiBClick(front.StageHubRect(0));
            yield return WaitReal(0.6f);
            Check(log, "skills open full screen", front.SkillWebOpen, "");
            Check(log, "the first skill is there, hiring is not yet", front.SkillNodeRect("player.range") != null && front.SkillNodeRect("crew.dynamite") == null, "");
            yield return UiBShot(outDir, "s05_web");
            yield return UiBClick(front.SkillNodeRect("player.range"));
            yield return WaitReal(0.5f);
            Check(log, "a click on a tile opens its card", front.SkillBuyRect != null, "");
            yield return UiBShot(outDir, "s06_card");
            w.Wallet.Earn(100000L);
            log.AppendLine("     1,000.00 was given by function call.");
            yield return WaitReal(0.3f);
            int before = w.Upgrades.Level("player.range");
            // Every frame of what the purchase sets free, on a fixed 60 Hz interface clock: the frames and the numbers.
            StartCoroutine(StageAppearBurst(front, Path.Combine(outDir, "appear")));
            yield return UiBClick(front.SkillBuyRect);
            yield return WaitReal(0.5f);
            Check(log, "the price button buys a level", w.Upgrades.Level("player.range") == before + 1, before + " -> " + w.Upgrades.Level("player.range"));
            yield return UiBShot(outDir, "s07_bought");
            w.Wallet.Earn(900000000L);
            log.AppendLine("     A large sum was given by function call.");
            // In the order the web opens them: the backpack waits for reach 5, hiring for stamina 3, the crew's backpack
            // for the crew's reach 3.
            string[] chain =
            {
                "player.range", "player.range", "player.range", "player.range", "player.backpack", "player.maxStamina", "player.maxStamina",
                "player.maxStamina", "crew.recruit", "crew.range", "crew.range", "crew.range", "crew.backpack", "player.mineRate",
                "player.dynamite", "economy.sell", "economy.speed"
            };
            for (int i = 0; i < chain.Length; i++)
            {
                // The card of the one before may lie over this tile: Esc puts it away.
                yield return TapKey(Key.Escape);
                yield return WaitReal(0.2f);
                Check(log, "Esc closed the card, not the web", front.SkillWebOpen && front.SkillBuyRect == null, "");
                int had = w.Upgrades.Level(chain[i]);
                yield return UiBClick(front.SkillNodeRect(chain[i]));
                yield return WaitReal(0.3f);
                yield return UiBClick(front.SkillBuyRect);
                yield return WaitReal(0.3f);
                Check(log, chain[i] + " bought through its card", w.Upgrades.Level(chain[i]) == had + 1, had + " -> " + w.Upgrades.Level(chain[i]));
            }
            yield return TapKey(Key.Escape);
            yield return WaitReal(0.2f);
            yield return UiBShot(outDir, "s08_web_spread");
            yield return UiBClick(front.SkillNodeRect("crew.range"));
            yield return WaitReal(0.5f);
            yield return UiBShot(outDir, "s08b_crew_card");
            // The wait ending is seen: crew.moveSpeed hangs from the crew's backpack and waits for its 12th level. The
            // badge names it while it waits; the 12th level takes the badge away and pops the tile (the "finally").
            yield return TapKey(Key.Escape);
            yield return WaitReal(0.2f);
            w.Wallet.Earn(1000000000000L);
            while (w.Upgrades.Level("crew.backpack") < 11 && DebugWorldTools.BuyWithChain(w, "crew.backpack"))
            {
            }
            log.AppendLine("     Money given and the crew's backpack bought to 11 (with what it waits for) by function call.");
            yield return WaitReal(0.6f);
            string walkNeed;
            int walkLevel;
            bool walkWaits = front.SkillNeedProbe("crew.moveSpeed", out walkNeed, out walkLevel);
            Check(log, "crew.moveSpeed's badge names the crew's backpack 12", walkWaits && walkNeed == "crew.backpack" && walkLevel == 12, walkNeed + " " + walkLevel);
            yield return UiBShot(outDir, "s08c_need_badge");
            Check(log, "the 12th level of the crew's backpack", DebugWorldTools.BuyWithChain(w, "crew.backpack"), "level " + w.Upgrades.Level("crew.backpack"));
            log.AppendLine("     The 12th level bought by function call: what follows is the web's own reaction.");
            bool popped = false;
            float until = Time.realtimeSinceStartup + 1.5f;
            while (!popped && Time.realtimeSinceStartup < until)
            {
                float sc;
                float an;
                float ln;
                popped = front.SkillAppearProbe("crew.moveSpeed", out sc, out an, out ln) && Mathf.Abs(sc - 1f) > 0.01f;
                yield return null;
            }
            Check(log, "the freed tile pops", popped, "");
            yield return WaitReal(0.8f);
            Check(log, "and its badge is gone", !front.SkillNeedProbe("crew.moveSpeed", out walkNeed, out walkLevel), walkNeed + " " + walkLevel);
            yield return UiBShot(outDir, "s08d_need_met");
            yield return UiBClick(front.SkillCloseRect);
            yield return WaitReal(0.5f);
            Check(log, "the close button leaves the web", !front.SkillWebOpen && front.StageHubOpen, "");
            Check(log, "resumes are open after the unlock", front.StageHubOpen && front.StageResumesOpen, "");
            yield return UiBShot(outDir, "s09_hub_unlocked");
            // The pile is filled at the end of a dig; this one ended before the unlock.
            w.Recruitment.FillStage(w.Stage.resumeCount, w.Upgrades.Level("crew.talent"), w.Clock.SimTime);
            log.AppendLine("     Resumes filled by function call (the dig ended before hiring was unlocked).");
            yield return UiBClick(front.StageHubRect(2));
            yield return WaitReal(1.0f);
            Check(log, "the resume sheet opens", hud.Panels.Open == PanelId.Recruit, hud.Panels.Open.ToString());
            Check(log, "ten resumes", w.Recruitment.Pending.Count == w.Stage.resumeCount, w.Recruitment.Pending.Count.ToString(CultureInfo.InvariantCulture));
            yield return UiBShot(outDir, "s10_resumes");
            if (w.Recruitment.Pending.Count > 0)
            {
                bool hired = w.Hire(w.Recruitment.Pending[0]) != null;
                log.AppendLine("     One hire by function call: " + hired + "; crew " + w.Crew.Workers.Count + ", hires this round " + w.HiresThisRound + " of " + w.HiresPerRound + ".");
            }
            hud.Panels.Close();
            yield return WaitReal(0.5f);
            // A long arm for the second dig, so that the goal is reached in this run.
            w.Upgrades.SetLevel("player.maxStamina", 10);
            w.Upgrades.SetLevel("player.range", 12);
            w.Upgrades.SetLevel("player.mineRate", 9);
            w.Upgrades.SetLevel("player.backpack", 14);
            w.Upgrades.SetLevel("player.dynamite", 3);
            log.AppendLine("     Stamina, range, swing speed and dynamite levels set by function call for the second dig.");
            yield return UiBClick(front.StageHubRect(1));
            yield return StageWaitDig(w, front, 4f);
            Check(log, "the dig button starts a dig", w.StagePhase == StagePhase.Running && !front.StageHubOpen, w.StagePhase.ToString());
            Check(log, "the hire starts where I start", w.Crew.Workers.Count == 0 || System.Math.Abs(w.Crew.Workers[0].Motor.X - w.Player.Motor.X) < 0.6, "");
            yield return UiBShot(outDir, "s11_second_dig");
            Check(log, "one level of game speed unlocks x2", w.UnlockedSpeed == 2, w.UnlockedSpeed.ToString(CultureInfo.InvariantCulture));
            hud.OpenSpeedMenu();
            yield return WaitReal(0.3f);
            yield return UiBShot(outDir, "s11b_speed_menu");
            hud.Menu.Close();
            int sticks = w.PlayerDynamite;
            PlayerAgent pl = w.Player;
            yield return Click(StageScreenOf(pl.Motor.X + 1.2, pl.Motor.Y - 0.6), true);
            yield return WaitReal(0.12f);
            yield return UiBShot(outDir, "s12a_throw_windup");
            yield return WaitReal(0.12f);
            yield return UiBShot(outDir, "s12b_throw_release");
            yield return WaitReal(0.3f);
            yield return UiBShot(outDir, "s12_dynamite_thrown");
            yield return WaitReal(2.2f);
            Check(log, "the right button throws a stick", w.PlayerDynamite == sticks - 1, sticks + " -> " + w.PlayerDynamite);
            yield return UiBShot(outDir, "s13_dynamite_blast");
            yield return StageDig(w, 150f, 0.15f);
            log.AppendLine("     The run went down by S or stepped aside " + stageNudges + " times when nothing was in reach.");
            log.AppendLine("     Second dig: pit " + w.StageDeepMeters.ToString("0.00", CultureInfo.InvariantCulture) + " m of " + w.StageGoalDepth.ToString("0.0", CultureInfo.InvariantCulture) + ", cleared " + w.StageCleared + ".");
            {
                PlayerAgent q = w.Player;
                log.AppendLine("     Miner: node " + q.Motor.Nx + "," + q.Motor.Ny + " mode " + q.Motor.Mode + " here " + w.Nav.Flags(q.Motor.Nx, q.Motor.Ny) + " below " + w.Nav.Flags(q.Motor.Nx, q.Motor.Ny - 1)
                    + " stamina " + q.Stamina.ToString("0.0", CultureInfo.InvariantCulture) + " bag " + q.Backpack.MassGrams + "/" + q.Backpack.CapacityGrams + " swinging " + q.IsSwinging + " ready " + q.ReadyToStrike(w) + " foot " + q.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture) + ".");
            }
            Check(log, "the stage's depth is dug", w.StageCleared, w.StageDeepMeters.ToString("0.00", CultureInfo.InvariantCulture));
            yield return UiBShot(outDir, "s14_cleared");
            yield return UiBClick(front.StageEndRect);
            yield return StageWaitHub(w, front, 4f);
            yield return UiBShot(outDir, "s15_hub_cleared");
            Check(log, "the cleared stage offers the next one for its price", front.StageUnlockRect != null, "");
            yield return UiBClick(front.StageUnlockRect);
            yield return WaitReal(0.5f);
            Check(log, "the unlock button pays for stage 2", w.StageUnlocked == 2, w.StageUnlocked.ToString(CultureInfo.InvariantCulture));
            yield return UiBShot(outDir, "s15b_unlocked");
            yield return UiBClick(front.StageHubRect(1));
            yield return StageWaitDig(w, front, 4f);
            Check(log, "the next dig is stage 2", w.StageNumber == 2, w.StageNumber.ToString(CultureInfo.InvariantCulture));
            Check(log, "stage 2 opens its ground: the floor goes down to its goal", w.Rights.FloorCellY == w.StageFloorCellY && w.StageNumber == 2, w.Rights.FloorCellY.ToString(CultureInfo.InvariantCulture));
            Check(log, "its sale point is down in the pit", w.StageSalePoint != null && w.StageSalePoint.y < -4.0, w.StageSalePoint != null ? w.StageSalePoint.y.ToString("0.0", CultureInfo.InvariantCulture) : "none");
            yield return WaitReal(1.0f);
            yield return UiBShot(outDir, "s16_stage2");
            log.AppendLine();
            log.AppendLine("Result: " + checksPassed + " passed, " + checksFailed + " failed.");
            File.WriteAllText(Path.Combine(outDir, "stage_run.txt"), log.ToString());
            yield return null;
            Application.Quit(checksFailed == 0 ? 0 : 4);
        }
    }
}
