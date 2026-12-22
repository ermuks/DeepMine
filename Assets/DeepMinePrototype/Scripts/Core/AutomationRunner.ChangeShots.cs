using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>
    /// -dmChangeShots &lt;outDir&gt;: pictures of the skill web (a new game, a tile that waits and then comes, the whole web)
    /// and of the ten-draw button and results. Levels and money are set by function call; the purchase
    /// press is an injected click. Run with -dmNewGame -dmNoMenu -dmSaveDir dir.
    /// Add -dmPixelReview for the title, settings, hub and a full round of UI input checks.
    /// Add -dmRelicReview to check instant, non-blocking pickups and an unobstructed title.
    /// With -dmPixelReview, add -dmShaftReview for mid-progression and full skill maps in a separate new game.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ChangeShotsHook()
        {
            string dir = GameBootstrap.Arg("-dmChangeShots");
            if (dir == null)
            { return; }
            if (GameBootstrap.HasArg("-dmShaftReview"))
            {
                string save = GameBootstrap.Arg("-dmSaveDir");
                if (!GameBootstrap.HasArg("-dmPixelReview") || !GameBootstrap.HasArg("-dmNewGame") ||
                    string.IsNullOrWhiteSpace(save) || string.Equals(
                        Path.GetFullPath(save).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        Path.GetFullPath(SaveSystem.DefaultDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        System.StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogError("[DeepMine] -dmShaftReview requires -dmPixelReview -dmNewGame -dmSaveDir <separate directory>");
                    Application.Quit(3);
                    return;
                }
            }
            GameBootstrap boot = Object.FindAnyObjectByType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("[DeepMine] -dmChangeShots: no GameBootstrap in the scene");
                Application.Quit(3);
                return;
            }
            AutomationRunner r = boot.GetComponent<AutomationRunner>();
            if (r == null)
            {
                r = boot.gameObject.AddComponent<AutomationRunner>();
            }
            r.host = boot;
            r.StartCoroutine(r.ChangeShots(dir));
        }

        private IEnumerator ChangeShots(string outDir)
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
            FrontEnd front = host.Hud.Front;
            bool review = GameBootstrap.HasArg("-dmPixelReview");
            if (review && GameBootstrap.HasArg("-reviewJP")) w.Defs.Loc.Current = Language.Japanese;
            if (review && GameBootstrap.HasArg("-reviewEN")) w.Defs.Loc.Current = Language.English;
            StringBuilder log = new StringBuilder();
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            TourCreatePointer();
            log.AppendLine("Scripted player checks. Money, levels and the cleared-stage fixture are injected. Screenshots require visual inspection.");
            SetWeather(w, WeatherKind.Clear, 12);
            yield return WaitReal(2.0f);
            SoundReview audio = null;
            if (review && GameBootstrap.HasArg("-dmSoundReview") &&
                GameBootstrap.HasArg("-dmNewGame") && !string.IsNullOrEmpty(GameBootstrap.Arg("-dmSaveDir")))
            {
                audio = host.CameraCtl.Cam.gameObject.AddComponent<SoundReview>();
                audio.StartCapture(host.GetComponentInChildren<MineAudio>());
                audio.Note("menu");
                host.OpenMainMenu();
                yield return WaitReal(2.4f);
                if (GameBootstrap.HasArg("-dmHoverReview"))
                {
                    var mixer = host.GetComponentInChildren<MineAudio>();
                    int brushes = 0;
                    void CountBrush(string id, string take) { if (id == "hover") ++brushes; }
                    yield return MoveTo(new Vector2(140, 100));
                    yield return WaitReal(.2f);
                    mixer.Played += CountBrush;
                    yield return MoveTo(DeployPoint(front.MenuAudioButton, .5f, .5f));
                    yield return WaitReal(.34f);
                    mixer.Played -= CountBrush;
                    Check(log, "one hover while resting on a button", brushes == 1, brushes.ToString());
                }
                yield return UiBClick(front.MenuAudioButton);
                yield return WaitReal(.4f);
                Check(log, "title speaker opens mixer", front.MenuAudioOpen, "");
                yield return UiBShot(outDir, "audio");
                if (front.MenuAudioOpen) front.ToggleMenuAudio();
                yield return WaitReal(.7f);
                host.CloseMainMenu();
            }
            // Both the settings review and the sound review exercise the player's field controls.
            if (review)
            {
                if (w.StagePhase == StagePhase.Hub)
                {
                    yield return StageWaitHub(w, front, 6f);
                    front.StageHubPress(1);
                    yield return StageWaitDig(w, front, 6f);
                }
                Check(log, "player joins the field before the HUD review",
                    w.StagePhase == StagePhase.Running && !w.DispatchOnly && !w.Player.StageHidden &&
                    !front.StageFading && !front.StageHubOpen, w.StagePhase.ToString());
            }
            if (audio != null)
            {
                audio.Note("walk");
                double px = w.Player.Motor.X, py = w.Player.Motor.Y;
                PixelPlacePlayer(w, 13, 0);
                w.Player.IssueMove(w, 14.7, .5);
                yield return WaitReal(1.85f);
                w.Player.CancelAll(w);
                audio.Note("dig");
                w.Player.BeginSwing(w, (long)((w.Player.Motor.X + .35) * WorldConstants.CellsPerMeter), -1);
                yield return WaitReal(w.Player.SwingDuration + .4f);
                // Exercise the same round trip as a new solo player. Office
                // navigation alone must not turn a field load into inventory.
                float readyBy = Time.realtimeSinceStartup + 5;
                while (!w.Player.CanStartDelivery(w) && Time.realtimeSinceStartup < readyBy) yield return null;
                long cargo = w.Player.Backpack.MassGrams;
                var stockBefore = w.Market.Grams();
                var cashBefore = w.Wallet.BalanceCents;
                w.Player.IssueSell(w, null);
                Check(log, "solo player can start a loaded trip", w.Player.ReturningWithOre, cargo.ToString());
                float deadline = Time.realtimeSinceStartup + 30;
                while (w.Player.ReturningWithOre && Time.realtimeSinceStartup < deadline) yield return null;
                Check(log, "solo return deposits once without payment", cargo > 0 && w.Player.Backpack.IsEmpty &&
                    !w.Player.ReturningWithOre && w.Market.Grams() == stockBefore + cargo &&
                    w.Wallet.BalanceCents == cashBefore && w.Market.Trades == 0, cargo.ToString());
                PixelPlacePlayer(w, px, py);
                yield return WaitReal(1.1f);
            }
            if (review)
            {
                yield return UiBShot(outDir, "hud");
                if (!string.IsNullOrEmpty(GameBootstrap.Arg("-dmSaveDir")))
                {
                    int step = host.TutorialStep;
                    host.StartTutorial();
                    yield return WaitReal(.6f);
                    yield return UiBShot(outDir, "tutorial");
                    host.TutorialStep = step;
                    yield return WaitReal(.3f);
                }
                front.ShowMenu();
                yield return WaitReal(.5f);
                yield return UiBShot(outDir, "main");
                front.HideMenu();
                front.OpenSystem(SystemPage.Main, true);
                yield return WaitReal(.35f);
                yield return UiBShot(outDir, "pause");
                front.OpenSystem(SystemPage.Settings, true);
                yield return WaitReal(.35f);
                yield return UiBShot(outDir, "settings");
                if (audio != null)
                {
                    foreach (string channel in new[] { "master", "music", "effects", "ambience" })
                    {
                        RectTransform control = front.SystemProbe("sys_" + channel);
                        var slider = control.GetComponent<UnityEngine.UI.Slider>();
                        int initial = (int)slider.value;
                        yield return Click(DeployPoint(control, .012f, .5f), false);
                        yield return Frames(3);
                        Check(log, channel + " slider mutes", slider.value == 0, slider.value.ToString());
                        audio.Note(channel + "_off");
                        yield return WaitReal(.53f);
                        yield return Click(DeployPoint(control, (10 + initial * 2) / 220f, .5f), false);
                        yield return Frames(3);
                        Check(log, channel + " slider restores", Mathf.Abs(initial-slider.value) <= 1, slider.value.ToString());
                        audio.Note(channel + "_on");
                    }
                }
                Check(log, "finish hidden in settings", front.StageEndRect == null, "");
                front.OpenSystem(SystemPage.Controls, true);
                yield return WaitReal(.35f);
                yield return UiBShot(outDir, "keys");
                front.CloseSystem(true);
                // The HUD restores the strip on the next tick. Resolve the target after that tick.
                yield return WaitReal(.4f);
                Check(log, "finish restored after menu", front.StageEndRect != null, "");
                yield return UiBClick(front.StageEndRect);
            }
            else w.RequestStageEnd();
            yield return StageWaitHub(w, front, 6f);
            if (review)
            {
                Check(log,"finish opens hub", w.StagePhase == StagePhase.Hub && front.StageHubOpen, "");
                yield return UiBShot(outDir, "hub");
            }
            if (audio != null)
            {
                // Unloading stocks the warehouse. Only the office trade pays and plays the sale sound.
                // Freeze the quote across pointer down/up just as a player can with P.
                bool wasPaused = host.IsPaused;
                if (!wasPaused) host.TogglePause();
                yield return UiBClick(GameObject.Find("Open market")?.GetComponent<RectTransform>());
                var quote = w.MarketQuote();
                var earned = w.Wallet.LifetimeEarnedCents;
                var trades = w.Market.Trades;
                Check(log, "desk monitor opens stocked exchange", front.MarketOpen && quote > 0, quote.ToString());
                yield return UiBClick(GameObject.Find("Sell all")?.GetComponent<RectTransform>());
                Check(log, "one manual sale pays the full quote", w.Market.Trades == trades + 1 &&
                    w.Market.Grams() == 0 && w.Wallet.LifetimeEarnedCents == earned + quote, quote.ToString());
                yield return UiBClick(GameObject.Find("Market close")?.GetComponent<RectTransform>());
                if (!wasPaused) host.TogglePause();
                Check(log, "exchange closes back to office", !front.MarketOpen && front.StageHubOpen, "");
            }
            w.Wallet.Earn(900000000000L);
            if (review) yield return ClickOfficeProp(log, front, 0);
            else front.StageHubPress(0);
            yield return WaitReal(1.0f);
            yield return NotebookToManagement(log, front, outDir, false);
            yield return BuyOfficeRecruitment(log, front, null);
            for (int i = 0; i < 3 && front.SkillWebOpen; i++) front.StageBack();
            yield return WaitReal(.5f);
            Check(log, "return to office with live recruitment", !front.SkillWebOpen && front.StageResumesOpen, "");
            if (review)
            {
                yield return UiBShot(outDir,"hubunlocked");
                yield return ClickOfficeProp(log, front, 2);
            }
            else front.StageHubPress(2);
            yield return WaitReal(1.0f);
            Check(log, "depot opened from the board", front.ResumesOpen, "");
            Check(log, "ten draws are offered without a hiring quota", front.DrawTenRect != null && front.DrawTenRect.GetComponent<UnityEngine.UI.Button>().interactable,
                "first draw guarantee " + w.DrawRemaining(0));
            yield return UiBShot(outDir, "c05_depot");
            w.Upgrades.SetLevel("crew.slots", 7);
            yield return WaitReal(1.0f);
            Check(log, "office upgrade shortens the next regular guarantee", w.DrawGuarantee(0)<DrawCatalog.Guarantee(0),w.DrawGuarantee(0).ToString());
            int crew = w.Crew.Workers.Count;
            var drawDebit = WatchPurchase(w, SpendKind.Other, "draw.ten");
            long packCost = w.DrawCost(0, 10);
            yield return UiBClick(front.DrawTenRect);
            yield return WaitReal(.42f);
            yield return UiBShot(outDir, "c06_opening");
            yield return WaitReal(2.7f);
            Check(log, "one purchase grants ten results and the first worker", front.DrawFinished && w.DrawCount == 10 &&
                w.DrawHires > 0 && w.Crew.Count == crew + w.DrawHires && drawDebit(packCost), crew + " -> " + w.Crew.Count);
            yield return UiBShot(outDir, "c07_results");
            front.StageBack();
            front.StageBack();
            yield return WaitReal(0.5f);
            front.StageHubPress(0);
            yield return WaitReal(0.8f);
            yield return UiBClick(front.ManagementRect);
            yield return WaitReal(.6f);
            // Populate the overview with an older office's mix of company levels.
            // The player stamps and paired requirements were checked above.
            string[] ids =
            {
                "economy.sell", "economy.speed", "crew.slots", "crew.range", "crew.backpack",
                "crew.moveSpeed", "crew.carry", "crew.power", "crew.talent"
            };
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    DebugWorldTools.BuyWithChain(w, ids[i]);
                }
            }
            yield return WaitReal(2.5f);
            yield return UiBShot(outDir, "c08_web_grown");
            if (review)
            {
                yield return UiBClick(front.SkillFitRect);
                yield return WaitReal(.45f);
                yield return UiBShot(outDir,"fit");
                Check(log, "overview scales the expanded management tree down", front.SkillNodeRect("crew.recruit") != null &&
                    front.SkillNodeRect("crew.recruit").parent.parent.localScale.x < 1f, "");
            }
            for (int i = 0; i < 6; i++)
            {
                front.SkillWheel(-1f);
                yield return WaitReal(0.4f);
            }
            yield return WaitReal(0.6f);
            yield return UiBShot(outDir, "c09_web_whole");
            for (int i = 0; i < 3 && front.SkillWebOpen; i++) front.StageBack();
            yield return WaitReal(0.5f);
            if (review) yield return ClickOfficeProp(log, front, 1);
            else front.StageHubPress(1);
            yield return StageWaitDig(w, front, 6f);
            yield return WaitReal(1.0f);
            yield return UiBShot(outDir, "c10_dig_with_crew");
            yield return WaitReal(4.0f);
            yield return UiBShot(outDir, "c11_dig_with_crew_later");
            if (review)
            {
                Check(log, "dig resumed after roster", w.StagePhase == StagePhase.Running, "");
                // Isolate the automatic opening without having to mine the whole stage.
                w.StageCleared = true;
                w.StageDeepCellY = w.StageFloorCellY;
                w.StageDeepCellX = 620;
                w.UnlockBreakthrough();
                w.RequestStageEnd();
                // A full crew must finish unloading before the hub starts its fade.
                // Keep the existing UI timeout separate from the actual trip home.
                float returningAt = Time.realtimeSinceStartup;
                while (w.ReturningToPost && Time.realtimeSinceStartup - returningAt < 15f)
                    yield return null;
                float returnDuration = Time.realtimeSinceStartup - returningAt;
                yield return StageWaitHub(w, front, 5f);
                var nextButton = front.StageHubRect(1);
                Check(log, "next dig accepts a click after unloading", w.StagePhase == StagePhase.Hub &&
                    front.StageHubOpen && !front.StageFading && nextButton != null &&
                    nextButton.GetComponent<UnityEngine.UI.Button>().IsInteractable(),
                    $"return {returnDuration:F2}s, bags {w.LoadedBags}, fading {front.StageFading}");
                yield return UiBShot(outDir, "cleared");
                Check(log, "depth opened stage two automatically", w.StageUnlocked == 2 &&
                    front.StageUnlockRect == null && w.StageUnlockCost(2) == 0, "");
                yield return ClickOfficeProp(log, front, 1);
                yield return StageWaitDig(w, front, 5f);
                yield return UiBShot(outDir, "stage2");
                Check(log, "stage two targets 10 m", w.StageNumber == 2 && w.StageGoalDepth == 10.0, "");
            }
            if (audio != null)
            {
                audio.Note("underground");
                yield return WaitReal(3);
                Check(log, "listener output present and below full scale", audio.Save(outDir), "game.wav");
                if (GameBootstrap.HasArg("-dmSoundCycle"))
                {
                    yield return audio.CheckMusicCycle();
                    Check(log, "music streams through the two-minute loop", audio.CyclePassed, audio.CycleSummary);
                }
                if (GameBootstrap.HasArg("-dmMaterialReview"))
                    yield return ReviewMaterials(audio, outDir, log);
            }
            if (review && GameBootstrap.HasArg("-dmRelicReview") && GameBootstrap.HasArg("-dmNewGame")
                && !string.IsNullOrEmpty(GameBootstrap.Arg("-dmSaveDir")))
            {
                w.RequestStageEnd();
                yield return StageWaitHub(w, front, 20);
                foreach (int id in new[] { RelicCatalog.Seed, RelicCatalog.Strap, RelicCatalog.Boots })
                {
                    w.Relics[id].Revealed = true;
                    w.CollectRelic(id);
                }
                yield return WaitReal(.45f);
                Check(log, "non-blocking pickup while in office", front.StageHubOpen && front.RelicNoticeVisible && !host.MenuOpen, "");
                yield return UiBShot(outDir, "relic-office");
                var balance = w.Wallet.BalanceCents;
                host.OpenMainMenu();
                yield return WaitReal(.55f);
                Check(log, "title does not present or pay relics again", host.MenuOpen && !front.RelicNoticeVisible &&
                    w.Wallet.BalanceCents == balance && w.HasRelic(RelicCatalog.Boots), "");
                yield return UiBShot(outDir, "relic-title");
            }
            if (review && GameBootstrap.HasArg("-dmShaftReview"))
            {
                yield return ShaftReviewShots(outDir, w, front);
            }
            log.AppendLine();
            log.AppendLine("Result: " + checksPassed + " passed, " + checksFailed + " failed.");
            File.WriteAllText(Path.Combine(outDir, "change_shots.txt"), log.ToString());
            yield return null;
            Application.Quit(checksFailed == 0 ? 0 : 4);
        }

        // After the normal mix capture, exercise the same player impact path
        // at two speeds without changing the device sliders or saved game.
        private IEnumerator ReviewMaterials(SoundReview audio, string outDir, StringBuilder log)
        {
            var stage = host.GetComponentInChildren<MineAudio>();
            host.OpenMainMenu();
            yield return WaitReal(1.3f);
            var muted = new System.Collections.Generic.List<AudioSource>();
            foreach (var source in stage.GetComponentsInChildren<AudioSource>())
            {
                if (source.mute || source.clip == null ||
                    (!source.loop && source.clip.loadType != AudioClipLoadType.Streaming)) continue;
                source.mute = true;
                muted.Add(source);
            }
            try
            {
                yield return WaitReal(.2f);
                string dir = Path.Combine(outDir, "materials");
                Directory.CreateDirectory(dir);
                audio.StartCapture(stage, true);
                foreach (float interval in new[] { .43f, .18f })
                {
                    audio.Note(interval > .3f ? "normal" : "rapid");
                    foreach (string material in new[] { "earth", "sand", "softrock", "stone", "ore" })
                    {
                        yield return WaitReal(.30f);
                        for (int i=0; i<6; i++)
                        {
                            stage.PlayImpact(material, 0);
                            yield return WaitReal(interval);
                        }
                    }
                }
                yield return WaitReal(.45f);
                Check(log, "isolated material impacts", audio.Save(dir), "materials/game.wav");
            }
            finally
            {
                foreach (var source in muted) source.mute = false;
                host.CloseMainMenu();
            }
        }

        // These fixtures replace the test world's levels only after all play checks and audio capture have finished.
        private IEnumerator ShaftReviewShots(string outDir, GameWorld w, FrontEnd front)
        {
            w.RequestStageEnd();
            yield return StageWaitHub(w, front, 5f);
            foreach (UpgradeDef d in w.Defs.Upgrades)
                if (!d.retired && d.web != null && d.web.Length >= 2) w.Upgrades.SetLevel(d.id, 0);

            // The 17-tile view with a mixture of complete, affordable, unaffordable and locked skills.
            w.Upgrades.SetLevel("player.range", 10);
            w.Upgrades.SetLevel("player.backpack", 5);
            w.Upgrades.SetLevel("player.maxStamina", 5);
            w.Upgrades.SetLevel("player.moveSpeed", 2);
            w.Upgrades.SetLevel("player.carry", 5);
            w.Upgrades.SetLevel("player.mineRate", 3);
            w.Upgrades.SetLevel("player.dynamite", 1);
            w.Upgrades.SetLevel("economy.speed", 5);
            w.Upgrades.SetLevel("crew.recruit", 1);
            w.Upgrades.SetLevel("crew.slots", 3);
            w.Upgrades.SetLevel("crew.range", 3);
            w.Wallet.Set(2496300L, w.Wallet.LifetimeEarnedCents, w.Wallet.LifetimeSpentCents);
            front.StageHubPress(0);
            yield return WaitReal(.45f);
            yield return UiBClick(front.ManagementRect);
            yield return WaitReal(.55f);
            yield return UiBClick(front.SkillFitRect);
            yield return MoveTo(new Vector2(6f, 6f));
            yield return WaitReal(.5f);
            yield return UiBShot(outDir, "c12_shaft_mid");

            foreach (UpgradeDef d in w.Defs.Upgrades)
                if (!d.retired && d.web != null && d.web.Length >= 2) w.Upgrades.SetLevel(d.id, w.Upgrades.SaleCap(d));
            yield return WaitReal(1.2f);
            yield return UiBClick(front.SkillFitRect);
            yield return MoveTo(new Vector2(6f, 6f));
            yield return WaitReal(.5f);
            yield return UiBShot(outDir, "c13_shaft_max");
        }
    }
}
