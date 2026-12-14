using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>
    /// -dmChangeShots &lt;outDir&gt;: pictures of the skill web (a new game, a tile that waits and then comes, the whole web)
    /// and of the resumes' hire-all button (off, on, pressed). Levels and money are set by function call; the hire-all
    /// press is an injected click. Run with -dmNewGame -dmNoMenu -dmSaveDir dir.
    /// Add -dmPixelReview for the title, settings, hub and a full round of UI input checks.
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
                yield return UiBClick(front.MenuAudioButton);
                yield return WaitReal(.4f);
                Check(log, "title speaker opens mixer", front.MenuAudioOpen, "");
                yield return UiBShot(outDir, "audio");
                if (front.MenuAudioOpen) front.ToggleMenuAudio();
                yield return WaitReal(.7f);
                host.CloseMainMenu();
                audio.Note("walk");
                double px = w.Player.Motor.X, py = w.Player.Motor.Y;
                PixelPlacePlayer(w, 13, 0);
                w.Player.IssueMove(w, 14.7, .5);
                yield return WaitReal(1.85f);
                w.Player.CancelAll(w);
                audio.Note("dig");
                w.Player.BeginSwing(w, (long)((w.Player.Motor.X + .35) * WorldConstants.CellsPerMeter), -1);
                yield return WaitReal(w.Player.SwingDuration + .4f);
                PixelPlacePlayer(w, px, py);
                w.SellBackpack(w.Player, w.Facilities.SalePointAtFoot(px, py));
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
            w.Wallet.Earn(900000000000L);
            if (review) yield return UiBClick(front.StageHubRect(0));
            else front.StageHubPress(0);
            yield return WaitReal(1.0f);
            Check(log, "the web is open", front.SkillWebOpen, "");
            yield return UiBShot(outDir, "c01_web_new_game");
            if (review)
            {
                yield return UiBClick(front.SkillNodeRect("player.range"));
                yield return WaitReal(.3f);
                Check(log, "mouse opens mining skill card", front.SkillBuyRect != null, "");
                yield return UiBShot(outDir, "card");
                yield return UiBClick(front.SkillBuyRect);
                yield return WaitReal(.4f);
                Check(log, "button buys one level", w.Upgrades.Level("player.range") == 1, "");
                if (front.SkillBuyRect != null) front.StageBack();
            }
            while (w.Upgrades.Level("player.range") < 4 && w.Upgrades.TryBuy("player.range"))
            {
            }
            yield return WaitReal(1.5f);
            Check(log, "the backpack waits for reach 5 and is not shown", front.SkillNodeRect("player.backpack") == null, "reach " + w.Upgrades.Level("player.range"));
            yield return UiBShot(outDir, "c02_wait_hidden");
            w.Upgrades.TryBuy("player.range");
            yield return WaitReal(0.25f);
            yield return UiBShot(outDir, "c03_wait_coming");
            yield return WaitReal(1.5f);
            Check(log, "reach 5 brings the backpack", front.SkillNodeRect("player.backpack") != null, "reach " + w.Upgrades.Level("player.range"));
            yield return UiBShot(outDir, "c04_wait_met");
            DebugWorldTools.BuyWithChain(w, "crew.recruit");
            yield return WaitReal(0.5f);
            front.StageBack();
            front.StageBack();
            yield return WaitReal(0.5f);
            w.Recruitment.FillStage(w.Stage.resumeCount, w.Upgrades.Level("crew.talent"), w.Clock.SimTime);
            if (review)
            {
                yield return UiBShot(outDir,"hubunlocked");
                yield return UiBClick(front.StageHubRect(2));
            }
            else front.StageHubPress(2);
            yield return WaitReal(1.0f);
            Check(log, "the resumes are open", front.ResumesOpen, "");
            Check(log, "hire-all is off while not all can be hired", front.ResumeHireAllRect != null && !front.ResumeHireAllRect.GetComponent<UnityEngine.UI.Button>().interactable,
                "resumes " + w.Recruitment.Pending.Count + ", hires per round " + w.HiresPerRound);
            yield return UiBShot(outDir, "c05_hire_all_off");
            w.Upgrades.SetLevel("crew.slots", 7);
            yield return WaitReal(1.0f);
            Check(log, "hire-all is on when all can be hired", front.ResumeHireAllRect != null && front.ResumeHireAllRect.GetComponent<UnityEngine.UI.Button>().interactable,
                "resumes " + w.Recruitment.Pending.Count + ", hires per round " + w.HiresPerRound);
            yield return UiBShot(outDir, "c06_hire_all_on");
            int crew = w.Crew.Workers.Count;
            yield return UiBClick(front.ResumeHireAllRect);
            yield return WaitReal(1.2f);
            Check(log, "a click on hire-all hires them all", w.Crew.Workers.Count == crew + w.Stage.resumeCount, crew + " -> " + w.Crew.Workers.Count);
            yield return UiBShot(outDir, "c07_hire_all_pressed");
            front.StageBack();
            yield return WaitReal(0.5f);
            front.StageHubPress(0);
            yield return WaitReal(0.8f);
            string[] ids =
            {
                "player.backpack", "player.maxStamina", "player.moveSpeed", "player.carry", "player.mineRate", "player.dynamite", "economy.sell",
                "economy.speed", "player.haggle", "crew.slots", "crew.range", "crew.backpack", "crew.moveSpeed", "crew.carry", "crew.power",
                "crew.talent", "crew.dynamite"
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
                Check(log, "overview scales the expanded tree down", front.SkillNodeRect("player.range") != null &&
                    front.SkillNodeRect("player.range").parent.parent.localScale.x < 1f, "");
            }
            for (int i = 0; i < 6; i++)
            {
                front.SkillWheel(-1f);
                yield return WaitReal(0.4f);
            }
            yield return WaitReal(0.6f);
            yield return UiBShot(outDir, "c09_web_whole");
            front.StageBack();
            front.StageBack();
            yield return WaitReal(0.5f);
            if (review) yield return UiBClick(front.StageHubRect(1));
            else front.StageHubPress(1);
            yield return StageWaitDig(w, front, 6f);
            yield return WaitReal(1.0f);
            yield return UiBShot(outDir, "c10_dig_with_crew");
            yield return WaitReal(4.0f);
            yield return UiBShot(outDir, "c11_dig_with_crew_later");
            if (review)
            {
                Check(log, "dig resumed after roster", w.StagePhase == StagePhase.Running, "");
                // Isolate the unlock screen without asking the scripted player to clear a whole stage.
                w.StageCleared = true;
                w.StageDeepCellY = w.StageFloorCellY;
                w.StageDeepCellX = 620;
                w.RequestStageEnd();
                yield return StageWaitHub(w, front, 5f);
                yield return UiBShot(outDir, "cleared");
                yield return UiBClick(front.StageUnlockRect);
                yield return WaitReal(.65f);
                Check(log, "paid to open stage two", w.StageUnlocked == 2, "");
                yield return UiBClick(front.StageHubRect(1));
                yield return StageWaitDig(w, front, 5f);
                yield return UiBShot(outDir, "stage2");
                Check(log, "stage two targets 16 m", w.StageNumber == 2 && w.StageGoalDepth == 16.0, "");
            }
            if (audio != null)
            {
                audio.Note("underground");
                yield return WaitReal(3);
                Check(log, "listener output present and below full scale", audio.Save(outDir), "game.wav");
                if (GameBootstrap.HasArg("-dmSoundCycle"))
                {
                    yield return audio.CheckMusicCycle();
                    Check(log, "music rests and resumes in sync", audio.CyclePassed, audio.CycleSummary);
                }
                if (GameBootstrap.HasArg("-dmMaterialReview"))
                    yield return ReviewMaterials(audio, outDir, log);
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
