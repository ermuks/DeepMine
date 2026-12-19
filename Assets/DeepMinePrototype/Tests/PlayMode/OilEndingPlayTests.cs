using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class OilEndingPlayTests
    {
        // The canvas clamps unusually slow frames, so capture against its own clock.
        private static IEnumerator Frame(string name, float seconds)
        {
            float until = UiTime.Now + seconds;
            float timeout = Time.realtimeSinceStartup + 20f;
            while (UiTime.Now < until && Time.realtimeSinceStartup < timeout) yield return null;
            yield return null;
            Assert.GreaterOrEqual(UiTime.Now, until, "UI clock stalled");
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, name + ".png"));
        }

        private static void Click(RectTransform rect)
        {
            Assert.IsNotNull(rect);
            var button = rect.GetComponent<Button>();
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), rect.name);
            button.onClick.Invoke();
        }

        // A short test shaft ending one cell above oil, then use the normal hit
        // pipeline for the discovery. No stage-clear or victory flags are set by the test.
        private static void ReachOil(GameWorld w)
        {
            w.RestoreStage(14, false, 800, -90000, 0);
            w.StageUnlocked = 14;
            // This isolated 4 m chamber has no tunnel to the surface HQ. Use
            // the real cart to retrieve the last hit when we leave the well.
            w.StartStage();
            Assert.AreEqual(1000, w.StageGoalDepth);
            Assert.IsFalse(w.StageCleared);
            DebugWorldTools.Carve(w, 3, -999.9, 13, -996);
            w.Nav.NodeOfFoot(8, -999.9, out int nx, out int ny);
            w.Player.Motor.Teleport(w.Nav, nx, ny);
            long y = w.StageFloorCellY;
            w.Terrain.BeginBatch();
            try { w.Terrain.SetCell(800, y, w.Defs.Materials.IdOf("Soil")); }
            finally { w.Terrain.EndBatch(); }
            var shape = MiningShape.Make(MiningShapeType.Square, 1, 1, 800, y, 0, -1);
            var hit = w.Mining.Strike(shape, w.Player.Gate, w.Player.Backpack,
                new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(1, hit.Removed);
            w.OnStrikeCompleted(w.Player, shape, hit);
            Assert.IsTrue(w.OilFieldReached && w.StageCleared);
        }

        private static IEnumerator CheckGoal(GameBootstrap host, string shot, string hintKey)
        {
            var panels = host.Hud.Panels;
            var w = host.World;
            Assert.AreEqual("1 km", HudController.GoalText(w).Replace('\u00A0', ' ').Replace('\u202F', ' '));
            panels.ShowGoal();
            yield return Frame(shot, .45f);
            Assert.AreEqual(PanelId.Goal, panels.Open);
            string expected = w.Defs.Loc.T(hintKey);
            var visible = Object.FindObjectsByType<Text>();
            Assert.IsTrue(System.Array.Exists(visible, label => label.text == expected), expected);
            Assert.IsFalse(System.Array.Exists(visible, label => label.text == w.Defs.Loc.T("goal.hint")));
            panels.Close();
            yield return null;
        }

        [UnityTest]
        public IEnumerator DiscoverInstallReplayAndContinue() => CheckEnding(1);

        [UnityTest]
        public IEnumerator SteadyDrawAndDerrickLights() => CheckEnding(0);

        private static IEnumerator CheckEnding(int well)
        {
            string prefix = well == 1 ? "oil-" : "oil-steady-";
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            bool? motion = null;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                var w = host.World;
                var front = host.Hud.Front;
                string folder = GameBootstrap.ActiveSaveDir;
                Assert.AreEqual(Path.Combine(Path.GetTempPath(), "deepmine_playmode_tests"), folder);
                Assert.AreNotEqual(SaveSystem.DefaultDirectory, folder);
                motion = DeviceSettings.ReduceMotion;
                DeviceSettings.ReduceMotion = false;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                Assert.IsNull(front.OilInstallRect);
                yield return CheckGoal(host, prefix + "target", "goal.pipe_hint");
                ReachOil(w);
                Assert.IsFalse(w.CanInstallOilPipe);
                Assert.IsNull(front.OilInstallRect);
                yield return CheckGoal(host, prefix + "found", "goal.pipe_install");
                Assert.AreEqual(1, w.LoadedBags);
                var expectedBalance = w.Wallet.BalanceCents + w.UnsoldCents;
                w.RequestStageEnd();
                yield return Frame(prefix + "hub", 1.25f);
                Assert.IsTrue(front.StageHubOpen && !front.StageFading && w.CanInstallOilPipe);
                Assert.AreEqual(1, w.CartLoads);
                Assert.Zero(w.LoadedBags);
                Assert.AreEqual(expectedBalance, w.Wallet.BalanceCents);
                Assert.IsNull(front.StageUnlockRect);
                Assert.AreEqual(0, w.Exploration.OilSamples);
                Assert.Greater(w.FirstOilLitres(0), w.FirstOilLitres(1));
                if (well == 1)
                {
                    // Re-evaluate a visible choice using the same high totals as a mature mine.
                    w.Exploration.OilSamples=5;
                    w.Exploration.Chains=135;
                    w.RestoreColony(new ColonySave {passageCount=35, passageOpenings=90});
                    yield return Frame(prefix+"survey",.3f);
                    foreach (var name in new[] {"Haul yield","Chain yield"})
                    {
                        var row=GameObject.Find(name).GetComponent<Text>();
                        Assert.LessOrEqual(row.preferredWidth,row.rectTransform.rect.width+1,row.text);
                        StringAssert.Contains(name=="Haul yield"?"+245 L":"+135 L",row.text);
                    }
                    for(int i=0;i<2;i++)
                    {
                        var label=front.OilWellRect(i).GetComponentInChildren<Text>();
                        StringAssert.Contains(i==0 ? "1,245 L" : "1,255 L",label.text);
                        Assert.LessOrEqual(label.preferredWidth,label.rectTransform.rect.width+1,label.text);
                    }
                }
                Click(front.OilWellRect(1));
                Assert.AreEqual(1, w.Exploration.Well);
                Click(front.OilWellRect(0));
                Assert.AreEqual(0, w.Exploration.Well);
                Click(front.OilWellRect(well));
                Assert.AreEqual(well, w.Exploration.Well);
                yield return Frame(prefix + "selected", .25f);
                var player = w.Player;
                var balance = w.Wallet.BalanceCents;
                var income = w.Wallet.LifetimeEarnedCents;

                Click(front.OilInstallRect);
                Assert.IsTrue(front.OilEndingOpen && w.OilPipeInstalled);
                Assert.IsFalse(front.OilEndingFinished);
                Assert.IsNull(front.OilInstallRect);
                Assert.IsFalse(w.CanInstallOilPipe);
                yield return Frame(prefix + "lowering", 1.4f);
                Assert.IsFalse(front.OilEndingFinished);
                yield return Frame(prefix + "extraction", 1.9f);
                yield return Frame(prefix + (well == 1 ? "geyser" : "lights"), .54f);
                Assert.IsNotNull(GameObject.Find(well == 1 ? "Oil spray" : "Derrick light"));
                yield return Frame(prefix + "complete", 1.26f);
                Assert.IsTrue(front.OilEndingFinished);

                // Read the file the installation wrote, before any other save action.
                SaveData saved = SaveSystem.Read(folder, "slot0");
                Assert.IsNotNull(saved);
                var loaded = new GameWorld(w.Defs, w.Seed);
                loaded.NewGame();
                SaveSystem.Apply(loaded, saved);
                Assert.IsTrue(loaded.FinalStage && loaded.OilPipeInstalled && loaded.GoalReached);
                Assert.AreEqual(well, loaded.Exploration.Well);
                Assert.AreEqual(well==1,loaded.PressureLamp);
                Assert.AreEqual(w.FirstOilLitres(well),loaded.CaptureMineLamp().litres);
                Assert.AreEqual(w.FirstOilLitres(well),loaded.FirstOilLitres(well));
                Assert.IsFalse(loaded.SelectWell(1 - well));
                Assert.IsFalse(loaded.InstallOilPipe());
                Assert.IsFalse(loaded.UnlockNextStage());

                Click(front.OilReplayRect);
                Assert.IsFalse(front.OilEndingFinished);
                yield return null;
                Click(front.OilReplayRect); // Skip an active replay.
                Assert.IsTrue(front.OilEndingFinished);
                Click(front.OilContinueRect);
                yield return Frame(prefix + "return", .25f);
                Assert.IsFalse(front.OilEndingOpen);
                Assert.IsNotNull(front.OilInstallRect);
                DeviceSettings.ReduceMotion = true;
                Click(front.OilInstallRect);
                Assert.IsTrue(front.OilEndingFinished);
                Assert.IsTrue(front.StageBack());
                Assert.IsFalse(front.OilEndingOpen);
                Assert.AreEqual(balance, w.Wallet.BalanceCents);
                Assert.AreEqual(income, w.Wallet.LifetimeEarnedCents);
                Assert.AreSame(player, w.Player);
                Click(front.StageHubRect(1));
                yield return StagePlayWait.AfterDeparture(host);
                yield return Frame(prefix + "explore", 0f);
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
                Assert.AreEqual(14, w.StageNumber);
                Assert.IsTrue(w.OilPipeInstalled);
                Assert.AreSame(player, w.Player);
                yield return CheckGoal(host, prefix + "installed", "stage.oil_thanks");
            }
            finally
            {
                if (motion.HasValue) DeviceSettings.ReduceMotion = motion.Value;
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
