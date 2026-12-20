using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>
    /// -dmStageRun &lt;outDir&gt;: stage rules from a new game. A dig with successive clicks until the miner is spent or full,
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

        /// <summary>Click below the miner once per swing, tracking the advancing floor.</summary>
        private IEnumerator StageDig(GameWorld w, float seconds, float side)
        {
            float until = Time.realtimeSinceStartup + seconds;
            float stamina = w.Player.Stamina;
            float changedAt = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < until && w.StagePhase == StagePhase.Running && w.Player.CanStartMining && !w.StageCleared)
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
                    // Keys pan the view. Reacquire the player when the floor moves off-screen.
                    host.CameraCtl.LookAt(w.Player.Motor.X, w.Player.Motor.Y);
                    stageNudges++;
                    yield return WaitReal(0.1f);
                }
                PlayerAgent p = w.Player;
                if (!p.IsSwinging && p.Job == null && p.PendingCount == 0)
                {
                    int beat = (int)(Time.realtimeSinceStartup * 2f) % 3;
                    Vector2 target = StageScreenOf(p.Motor.X + (beat - 1) * side, p.Motor.Y - 0.12);
                    if (target.y < 80f || target.y > ViewSize.Height - 100f)
                    {
                        host.CameraCtl.LookAt(p.Motor.X, p.Motor.Y);
                        yield return null;
                        continue;
                    }
                    yield return Click(target, false);
                }
                yield return Frames(4);
            }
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

        // The office props move with the room. Pan with the same pointer the player uses
        // until the prop's centre is clear of the edge, then click its current position.
        private IEnumerator ClickOfficeProp(StringBuilder log, FrontEnd front, int index)
        {
            var target = front.StageHubRect(index);
            float margin = Mathf.Clamp(.065f * ViewSize.Width, 30f, 145f);
            float deadline = Time.realtimeSinceStartup + 10f;
            bool panned = false;
            while (target != null && Time.realtimeSinceStartup < deadline)
            {
                float x = DeployPoint(target, .5f, .5f).x;
                if (x >= margin && x <= ViewSize.Width - margin)
                {
                    if (panned) log.AppendLine("     Edge-scrolled to " + target.name);
                    yield return UiBClick(target);
                    yield break;
                }
                yield return MoveTo(new Vector2(x < margin ? 1f : ViewSize.Width - 1f, ViewSize.Height * .5f));
                panned = true;
            }
            Check(log, "office prop reachable by mouse", false, target != null ? target.name : "missing " + index);
        }

        private IEnumerator StageWaitDig(GameWorld w, FrontEnd front, float seconds)
        {
            // Allow for the six-second walkout and three-second wipe before
            // the original timeout. Recorded frames advance on the UI clock.
            float until = UiTime.Now + 9f + seconds;
            float watchdog = Time.realtimeSinceStartup + 90f;
            while (UiTime.Now < until && Time.realtimeSinceStartup < watchdog &&
                (w.StagePhase != StagePhase.Running || front.StageFading))
            {
                yield return null;
            }
            yield return WaitReal(0.6f);
        }

        // Workers keep selling ore and incurring upkeep while the UI processes the click.
        // Check the exact category charge, total spending and net balance independently.
        private static System.Func<long, bool> WatchPurchase(GameWorld world, SpendKind kind, string label)
        {
            var wallet = world.Wallet;
            var balance = wallet.BalanceCents;
            var earned = wallet.LifetimeEarnedCents;
            var spent = wallet.LifetimeSpentCents;
            var category = wallet.SpentBy[(int)kind];
            var upkeep = wallet.SpentBy[(int)SpendKind.Upkeep];
            return price =>
            {
                var charge = wallet.SpentBy[(int)kind] - category;
                var runningCosts = wallet.SpentBy[(int)SpendKind.Upkeep] - upkeep;
                var income = wallet.LifetimeEarnedCents - earned;
                var delta = wallet.BalanceCents - balance;
                Debug.Log("[DeepMine][Purchase] " + label + " price=" + price + " charge=" + charge +
                    " income=" + income + " upkeep=" + runningCosts + " balanceDelta=" + delta);
                return price > 0 && charge == price && income >= 0 && runningCosts >= 0 &&
                       wallet.LifetimeSpentCents - spent == price + runningCosts &&
                       delta == income - price - runningCosts;
            };
        }

        // Exercise the same category buttons, individual stamps, and management
        // handoff in the windowed stage run and the offscreen screenshot checks.
        private IEnumerator BuyNotebookNode(StringBuilder log, FrontEnd front, PlayerNode node)
        {
            var w = host.World;
            long price = w.TrainingCost(node);
            var debit = WatchPurchase(w, SpendKind.Upgrade, node.Id);
            var tile = front.TrainingNodeRect(node);
            Check(log, "the next notebook stamp can be selected", tile != null && w.TrainingOpen(node), node.Id);
            yield return UiBClick(tile);
            yield return WaitReal(.24f);
            Check(log, "the notebook card offers the selected purchase",
                front.TrainingBuyRect != null && front.TrainingBuyRect.GetComponent<UnityEngine.UI.Button>().IsInteractable(), node.Id);
            yield return UiBClick(front.TrainingBuyRect);
            yield return WaitReal(.55f);
            Check(log, "one notebook price buys exactly one rank",
                debit(price) && w.TrainingLevel(node.Skill) == node.Level,
                node.Id + " " + node.Level + " for " + price);
        }

        private IEnumerator NotebookToManagement(StringBuilder log, FrontEnd front, string outDir, bool stageRun)
        {
            var w = host.World;
            var pick = PlayerTraining.Nodes(PlayerPage.Pickaxe);
            Check(log, "the desk opens the player notebook first", front.SkillWebOpen &&
                front.TrainingPageRect(PlayerPage.Pickaxe) != null && front.TrainingPageRect(PlayerPage.Boots) != null &&
                front.TrainingPageRect(PlayerPage.Backpack) != null && front.SkillNodeRect("crew.recruit") == null, "");
            yield return UiBShot(outDir, stageRun ? "s05_web" : "c01_web_new_game");
            yield return UiBClick(front.TrainingPageRect(PlayerPage.Pickaxe));
            yield return WaitReal(.7f);
            Check(log, "pickaxe category opens the first stamp and card",
                front.TrainingNodeRect(pick[0]) != null && front.TrainingBuyRect != null, "");
            yield return UiBShot(outDir, stageRun ? "s06_card" : "card");
            int rangeBefore = w.Player.RangeLevel;
            yield return BuyNotebookNode(log, front, pick[0]);
            Check(log, "first rank enlarges the equipped pickaxe", w.Player.RangeLevel > rangeBefore, "");
            Check(log, "both stamps in row two open but the next row waits",
                w.TrainingOpen(pick[1]) && w.TrainingOpen(pick[2]) && !w.TrainingOpen(pick[3]), "");
            yield return UiBShot(outDir, stageRun ? "s07_bought" : "c02_wait_hidden");
            float strikeBefore = w.Player.StaminaPerStrike;
            yield return BuyNotebookNode(log, front, pick[1]);
            Check(log, "one of two is not sufficient to advance", w.Player.StaminaPerStrike < strikeBefore &&
                !w.TrainingOpen(pick[3]) && w.TrainingMissing(pick[3]) == pick[2], "");
            yield return UiBShot(outDir, stageRun ? "s07a_wait" : "c03_wait_coming");
            float rateBefore = w.Player.MineRate;
            yield return BuyNotebookNode(log, front, pick[2]);
            Check(log, "buying the second parent opens the next row", w.Player.MineRate > rateBefore &&
                w.TrainingOpen(pick[3]) && front.TrainingNodeRect(pick[3]) != null, "");
            yield return UiBShot(outDir, stageRun ? "s07b_open" : "c04_wait_met");
            yield return BuyNotebookNode(log, front, pick[3]);
            yield return UiBClick(front.TrainingPageRect(PlayerPage.Boots));
            yield return WaitReal(.68f);
            var boots = PlayerTraining.Nodes(PlayerPage.Boots);
            Check(log, "shoes have their own tree", front.TrainingNodeRect(boots[0]) != null && w.TrainingOpen(boots[0]), "");
            yield return UiBShot(outDir, "notebook-boots");
            yield return UiBClick(front.TrainingPageRect(PlayerPage.Backpack));
            yield return WaitReal(.68f);
            var pack = PlayerTraining.Nodes(PlayerPage.Backpack);
            Check(log, "backpack has its own tree", front.TrainingNodeRect(pack[0]) != null && !w.AutoDynamiteUnlocked, "");
            yield return UiBShot(outDir, "notebook-backpack");
            float staminaBefore = w.Player.MaxStamina;
            yield return BuyNotebookNode(log, front, pack[0]);
            Check(log, "the first stamina stamp opens the hiring prerequisite",
                w.Player.MaxStamina > staminaBefore && w.Upgrades.RequirementMet(w.Defs.GetUpgrade("crew.recruit")), "");
            yield return BuyNotebookNode(log, front, pack[1]);
            if (stageRun)
            {
                for (int i = 2; i <= 4; ++i) yield return BuyNotebookNode(log, front, pack[i]);
                Check(log, "the notebook unlocks automatic mining", w.AutoDynamiteUnlocked, "");
            }
            yield return UiBClick(front.ManagementRect);
            yield return WaitReal(.75f);
            Check(log, "management has the shared upgrades only",
                front.SkillNodeRect("crew.recruit") != null && front.SkillNodeRect("player.range") == null, "");
            yield return UiBShot(outDir, "management");
        }

        private IEnumerator BuyOfficeRecruitment(StringBuilder log, FrontEnd front, string burstDir)
        {
            var w = host.World;
            var debit = WatchPurchase(w, SpendKind.Upgrade, "crew.recruit");
            long price = w.Upgrades.NextCost(w.Defs.GetUpgrade("crew.recruit"));
            yield return UiBClick(front.SkillNodeRect("crew.recruit"));
            yield return WaitReal(.35f);
            Check(log, "management opens the hiring card", front.SkillBuyRect != null, "");
            yield return UiBClick(front.SkillBuyRect);
            if (burstDir != null) yield return StageAppearBurst(front, burstDir);
            yield return WaitReal(.45f);
            Check(log, "hiring unlocks at the quoted price", w.Upgrades.Level("crew.recruit") == 1 &&
                debit(price), price.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Capture the two management branches revealed when hiring opens.</summary>
        private IEnumerator StageAppearBurst(FrontEnd front, string dir)
        {
            Directory.CreateDirectory(dir);
            float keep = UiTime.FixedStep;
            UiTime.FixedStep = 1f / 60f;
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("frame,id,active,scale,angle,line");
            string[] ids = { "crew.range", "crew.slots" };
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
            log.AppendLine("     First dig by repeated clicks: " + (Time.realtimeSinceStartup - t0).ToString("0.0", CultureInfo.InvariantCulture) + " s, pit " + w.StageDeepMeters.ToString("0.00", CultureInfo.InvariantCulture) + " m, stamina " + w.Player.Stamina.ToString("0.0", CultureInfo.InvariantCulture) + ", bag " + w.Player.Backpack.MassGrams + " g.");
            Check(log, "the mining clicks dug", w.StageDeepMeters > 0.2, w.StageDeepMeters.ToString("0.00", CultureInfo.InvariantCulture));
            Check(log, "the miner is spent, full or at the goal", !w.Player.HasStaminaForStrike || w.Player.Backpack.IsFull || w.StageCleared, w.Player.Stamina.ToString("0.0", CultureInfo.InvariantCulture));
            yield return UiBShot(outDir, "s03_spent");
            // Carrying the load back by hand is not part of this run: the dig is closed from the strip.
            yield return UiBClick(front.StageEndRect);
            yield return StageWaitHub(w, front, 4f);
            Check(log, "the screen between digs came", w.StagePhase == StagePhase.Hub && front.StageHubOpen, w.LastStageEnd.ToString());
            Check(log, "depot opens before the starter skill", front.StageHubOpen && front.StageResumesOpen, "");
            yield return UiBShot(outDir, "s04_hub");
            yield return ClickOfficeProp(log, front, 0);
            yield return WaitReal(0.6f);
            w.Wallet.Earn(900000000L);
            log.AppendLine("     A large sum was given by function call before the notebook walkthrough.");
            yield return NotebookToManagement(log, front, outDir, true);
            yield return BuyOfficeRecruitment(log, front, Path.Combine(outDir, "appear"));
            string[] chain = { "crew.range", "crew.range", "crew.range", "crew.backpack", "economy.sell", "economy.speed" };
            for (int i = 0; i < chain.Length; i++)
            {
                // The card of the one before may lie over this tile: Esc puts it away.
                yield return TapKey(Key.Escape);
                yield return WaitReal(0.2f);
                Check(log, "Esc closed the card, not the web", front.SkillWebOpen && front.SkillBuyRect == null, "");
                yield return UiBClick(front.SkillFitRect);
                yield return WaitReal(.3f);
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
            Check(log, "closing management returns to the notebook", front.SkillWebOpen && front.ManagementRect != null, "");
            front.StageBack();
            yield return WaitReal(.5f);
            Check(log, "closing the notebook returns to the office", !front.SkillWebOpen && front.StageHubOpen, "");
            Check(log, "board stays available after the unlock", front.StageHubOpen && front.StageResumesOpen, "");
            yield return UiBShot(outDir, "s09_hub_unlocked");
            yield return ClickOfficeProp(log, front, 2);
            yield return WaitReal(1.0f);
            Check(log, "the depot opens", front.ResumesOpen && front.DrawTenRect!=null, "");
            yield return UiBClick(front.DrawTenRect);
            yield return WaitReal(3.1f);
            Check(log, "first pack includes a worker", w.DrawCount==10 && w.DrawHires>0 && front.DrawFinished,w.DrawCount.ToString());
            yield return UiBShot(outDir, "s10_crates");
            front.StageBack();
            front.StageBack();
            yield return WaitReal(0.5f);
            // A long arm for the second dig, so that the goal is reached in this run.
            w.Upgrades.SetLevel("player.maxStamina", 10);
            w.Upgrades.SetLevel("player.range", 12);
            w.Upgrades.SetLevel("player.mineRate", 9);
            w.Upgrades.SetLevel("player.backpack", 14);
            w.Upgrades.SetLevel("player.dynamite", 1);
            w.Upgrades.SetLevel("player.dynamiteInterval", 2);
            log.AppendLine("     Stamina, range, swing speed, automatic mining and interval set by function call for the second dig.");
            yield return ClickOfficeProp(log, front, 1);
            yield return StageWaitDig(w, front, 4f);
            Check(log, "the dig button starts a dig", w.StagePhase == StagePhase.Running && !front.StageHubOpen, w.StagePhase.ToString());
            Check(log, "the hire starts where I start", w.Crew.Workers.Count == 0 || System.Math.Abs(w.Crew.Workers[0].Motor.X - w.Player.Motor.X) < 0.6, "");
            yield return UiBShot(outDir, "s11_second_dig");
            Check(log, "one level of game speed unlocks x2", w.UnlockedSpeed == 2, w.UnlockedSpeed.ToString(CultureInfo.InvariantCulture));
            hud.OpenSpeedMenu();
            yield return WaitReal(0.3f);
            yield return UiBShot(outDir, "s11b_speed_menu");
            hud.Menu.Close();
            int blasts = w.DynamiteBlasts;
            int launches = w.Player.Throws;
            float deadline = Time.realtimeSinceStartup + w.DynamiteIntervalSeconds + 5f;
            yield return UiBShot(outDir, "s12a_auto_timer");
            while (w.Player.Throws == launches && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(log, "automatic mining starts without a click", w.AutoDynamiteUnlocked && w.Player.Throws == launches + 1,
                launches + " -> " + w.Player.Throws);
            yield return UiBShot(outDir, "s12_dynamite_thrown");
            while (w.DynamiteBlasts == blasts && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(log, "the automatic mining cycle completes", w.DynamiteBlasts == blasts + 1, blasts + " -> " + w.DynamiteBlasts);
            yield return UiBShot(outDir, "s13_dynamite_blast");
            yield return StageDig(w, 150f, 0.15f);
            log.AppendLine("     Reacquired the miner " + stageNudges + " times while digging.");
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
            Check(log, "clearing the first stage opens the next stage without an extra fee",
                w.StageUnlocked == 2 && w.StageUnlockCost(2) == 0 && front.StageUnlockRect == null, "");
            yield return UiBShot(outDir, "s15b_unlocked");
            yield return ClickOfficeProp(log, front, 1);
            yield return StageWaitDig(w, front, 4f);
            Check(log, "the next dig is stage 2", w.StageNumber == 2, w.StageNumber.ToString(CultureInfo.InvariantCulture));
            Check(log, "stage 2 opens its ground: the floor goes down to its goal", w.Rights.FloorCellY == w.StageFloorCellY && w.StageNumber == 2, w.Rights.FloorCellY.ToString(CultureInfo.InvariantCulture));
            Check(log, "its sale point is down in the pit", w.StageSalePoint != null && System.Math.Abs(w.StageSalePoint.y + w.StageBaseDepth) < .1, w.StageSalePoint != null ? w.StageSalePoint.y.ToString("0.0", CultureInfo.InvariantCulture) : "none");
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
