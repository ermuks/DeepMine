using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    // Use the game's input module, including pointer capture, rather than invoking
    // the shade or X directly. A passing test requires a real hit on the background.
    public sealed class PopupDismissTests
    {
        private bool prior, isolated;
        private InputSettings.BackgroundBehavior background;
#if UNITY_EDITOR
        private InputSettings.EditorInputBehaviorInPlayMode routing;
#endif
        private GameBootstrap host;
        private Mouse mouse;
        private FrontEnd Front => host.Hud.Front;
        private Vector2 Outside => new Vector2(ViewSize.Width - 8, ViewSize.Height * .5f);

        [UnitySetUp]
        public IEnumerator Start()
        {
            prior = GameBootstrap.TestMode;
            isolated = AutomationInput.Isolated;
            GameBootstrap.TestMode = true;
            AutomationInput.Isolate(nameof(PopupDismissTests));
            background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 24; ++i) yield return null;
            host = GameBootstrap.Instance;
            mouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Outside");
            host.CloseMainMenu();
            if (host.IsPaused) host.TogglePause();
            yield return new WaitForSecondsRealtime(1.1f);
        }

        [TearDown]
        public void Restore()
        {
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            InputSystem.settings.backgroundBehavior = background;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = routing;
#endif
            GameBootstrap.TestMode = prior;
            if (!isolated) AutomationInput.Release();
        }

        private static RectTransform Find(string name)
        {
            var item = GameObject.Find(name);
            Assert.NotNull(item, name);
            return (RectTransform)item.transform;
        }

        private static void Open(string name)
        {
            var b = Find(name).GetComponent<Button>();
            Assert.IsTrue(b.isActiveAndEnabled && b.IsInteractable(), name);
            b.onClick.Invoke();
        }

        private Vector2 Screen(RectTransform panel, bool margin = false)
        {
            var p = margin ? panel.rect.min + Vector2.one * 12 : panel.rect.center;
            return RectTransformUtility.WorldToScreenPoint(ViewSize.Offscreen ? host.CameraCtl.Cam : null,
                panel.TransformPoint(p));
        }

        private void Point(Vector2 at, bool down = false, MouseButton button = MouseButton.Left) =>
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(button, down));

        private IEnumerator Click(Vector2 at, MouseButton button = MouseButton.Left)
        {
            Point(at);
            yield return null;
            Point(at, true, button);
            yield return null;
            Point(at, false, button);
            yield return null;
            yield return new WaitForSecondsRealtime(.26f);
        }

        [UnityTest]
        public IEnumerator DeskDrawersOpenSeparateDestinationsAndBackRespectsTheEntryPoint()
        {
            host.EndTutorial();
            Assert.AreEqual(-1, host.TutorialStep);
            var cash = host.World.Wallet.BalanceCents;
            var equipment = Find("Manager desk sign");
            var operations = Find("Office management sign");
            Assert.Less(Screen(equipment).x, Screen(operations).x);

            yield return Click(Screen(operations));
            Assert.NotNull(Front.SkillFitRect, "Shared upgrades must open directly");
            Assert.IsNull(Front.ManagementRect);
            Assert.True(Front.StageBack());
            yield return null;
            Assert.True(Front.StageHubOpen && !Front.SkillWebOpen);

            yield return Click(Screen(equipment));
            Assert.NotNull(Front.TrainingPageRect(PlayerPage.Backpack));
            Assert.IsNull(Front.SkillFitRect);
            yield return Click(Screen(Front.ManagementRect));
            Assert.NotNull(Front.SkillFitRect);
            Assert.True(Front.StageBack());
            yield return null;
            Assert.IsTrue(Front.ManagementRect.gameObject.activeInHierarchy);
            Assert.True(Front.StageBack());
            yield return null;
            Assert.False(Front.SkillWebOpen);
            Assert.AreEqual(cash, host.World.Wallet.BalanceCents);
            Assert.AreEqual(-1, host.TutorialStep);
        }

        [UnityTest]
        public IEnumerator OfficeSignsAndHeadcountLeadToTheAdvertisedActions()
        {
            var w = host.World;
            Assert.True(Front.StageHubOpen && w.ContinuousMining);
            Assert.AreEqual(1, w.Crew.ActiveCount);
            // The inset count and the surrounding button share a single action.
            yield return Click(Screen(Find("Crew total")));
            Assert.True(Front.StaffOpen);
            Assert.IsNull(GameObject.Find("Crew directory"));
            Assert.AreSame(w.Crew.Workers[0], Front.SelectedStaff);
            yield return Click(Outside);
            Assert.False(Front.StaffOpen);

            yield return Click(Screen(Find("Resume board sign")));
            Assert.True(Front.ResumesOpen);
            yield return new WaitForSecondsRealtime(.45f);
            yield return Click(Outside);
            Assert.False(Front.ResumesOpen);
            Assert.Zero(w.DrawCount);

            yield return Click(Screen(Find("Manager desk sign")));
            Assert.True(Front.SkillWebOpen);
            Assert.True(Front.StageBack());
            yield return null;
            DebugWorldTools.SpawnWorker(w, 6, 0);
            yield return new WaitForSecondsRealtime(.45f);
            yield return Click(Screen(Find("Manage crew")));
            Assert.True(Front.StaffOpen);
            Assert.NotNull(GameObject.Find("Crew directory"));
            yield return new WaitForSecondsRealtime(.32f);
            yield return Click(Screen(Find("Staff entry 2")));
            Assert.AreSame(w.Crew.Workers[1], Front.SelectedStaff);
            Assert.IsNull(GameObject.Find("Crew directory"));
            yield return Click(Outside);
            Assert.False(Front.StaffOpen);

            var sign = Find("Office exit sign");
            var cam = ViewSize.Offscreen ? host.CameraCtl.Cam : null;
            var corner = RectTransformUtility.WorldToScreenPoint(cam, sign.TransformPoint(sign.rect.max));
            Assert.LessOrEqual(corner.x, ViewSize.Width, "The whole join sign must be visible at rest.");
            yield return Click(Screen(sign));
            yield return StagePlayWait.AfterDeparture(host);
            Assert.AreEqual(StagePhase.Running, w.StagePhase);
            Assert.False(w.DispatchOnly || w.Player.StageHidden);
        }

        [UnityTest]
        public IEnumerator OfficeWatchJoinAndReturnClicksNeverOrderMining()
        {
            var w = host.World;
            int orders = 0;
            void CountOrder(PlayerCommand command) => ++orders;
            IEnumerator InOffice()
            {
                bool Ready() => Front.StageHubOpen && !Front.StageFading && w.StagePhase == StagePhase.Hub;
                float until = UiTime.Now + 12f;
                float watchdog = Time.realtimeSinceStartup + 90f;
                while (!Ready() && UiTime.Now < until && Time.realtimeSinceStartup < watchdog)
                    yield return null;
                Assert.True(Ready(), "The office must be visible after the transition.");
                Assert.True(w.DispatchOnly && w.Player.StageHidden);
                yield return null;
            }

            Assert.True(w.ContinuousMining);
            host.StartTutorial();
            yield return InOffice();
            var worker = w.Crew.Workers[0];
            host.StageAimIssued += CountOrder;
            try
            {
                yield return Click(Screen(Find("Observe mine")));
                yield return StagePlayWait.AfterDeparture(host);
                Assert.False(Front.StageHubOpen);
                Assert.True(w.DispatchOnly && w.Player.StageHidden, "Watching must not join the field.");
                Assert.NotNull(GameObject.Find("Watching crew"));
                Assert.False(host.PointerCursor.RingVisible);
                Assert.AreEqual(0f, Find("Cues/Tag").GetComponent<CanvasGroup>().alpha, .001f,
                    "A parked player cannot move or dig during observation.");
                Assert.Zero(orders, "Observe mine");

                // Joining hides the button, exposing the terrain under its release position.
                yield return Click(Screen(Find("Join field")));
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
                Assert.False(w.DispatchOnly || w.Player.StageHidden);
                Assert.IsNull(GameObject.Find("Join field"));
                Assert.Zero(orders, "Join field");

                yield return Click(Screen(Find("PostReturn")));
                yield return InOffice();
                Assert.AreSame(worker, w.Crew.Workers[0]);
                Assert.Zero(orders, "PostReturn");
            }
            finally { host.StageAimIssued -= CountOrder; }
        }

        [UnityTest]
        public IEnumerator OnlyAnOutsideClickCancelsAndOnlyTheTopWindowCloses()
        {
            Front.OpenSystem(SystemPage.Main, true);
            Front.OpenSystem(SystemPage.Settings, true);
            int accepted = 0;
            Front.Ask("Delete?", "Test slot", "Delete", () => ++accepted);
            yield return new WaitForSecondsRealtime(.32f);
            Assert.True(Front.ConfirmOpen);
            var margin = Screen(Find("Dialog/Box"), true);
            yield return Click(margin);
            Assert.True(Front.ConfirmOpen, "The dialog margin is inside.");
            yield return Click(Outside, MouseButton.Right);
            Assert.True(Front.ConfirmOpen, "Right click");
            Point(Outside, true);
            yield return null;
            Assert.True(Front.ConfirmOpen, "Mouse down");
            Point(Outside + Vector2.up * 64, true);
            yield return null;
            Point(Outside);
            yield return null;
            Assert.True(Front.ConfirmOpen, "Drag out and back");
            Point(margin, true);
            yield return null;
            Point(Outside);
            yield return null;
            Assert.True(Front.ConfirmOpen, "Release outside after pressing inside");
            yield return Click(Outside);
            Assert.False(Front.ConfirmOpen, "Cancel on release");
            Assert.Zero(accepted);
            Assert.AreEqual(SystemPage.Settings, Front.Sys.Page, "Do not back out of two layers");
            yield return Click(Outside);
            Assert.AreEqual(SystemPage.Main, Front.Sys.Page);
            yield return Click(Outside);
            Assert.False(Front.SystemOpen);
            Assert.Zero(accepted);
        }

        [UnityTest]
        public IEnumerator TitleAudioProtectsItsPanelAndReturnsToTitle()
        {
            host.OpenMainMenu();
            yield return new WaitForSecondsRealtime(.6f);
            yield return Click(Screen(Front.MenuAudioButton));
            Assert.True(Front.MenuAudioOpen);
            yield return Click(Screen(Find("Faders"), true));
            Assert.True(Front.MenuAudioOpen, "Panel click bubbled to the parent shade");
            yield return Click(Outside);
            Assert.False(Front.MenuAudioOpen);
            Assert.True(host.MenuOpen);
        }

        [UnityTest]
        public IEnumerator DepotAndOfficeWindowsRespectTheirOwnBackSteps()
        {
            Assert.True(Front.StageHubOpen);
            host.World.Wallet.Earn(5000000);
            Front.StageHubPress(2);
            yield return new WaitForSecondsRealtime(.65f);
            Assert.True(Front.ResumesOpen);
            yield return Click(Screen(Find("Supply counter"), true));
            Assert.True(Front.ResumesOpen);
            Open("Draw rates");
            yield return new WaitForSecondsRealtime(.3f);
            Assert.NotNull(GameObject.Find("Worker rate 5"));
            yield return Click(Outside);
            Assert.True(Front.ResumesOpen, "Rates -> counter, not office");
            Assert.NotNull(GameObject.Find("Draw ten"));
            yield return Click(Outside);
            Assert.False(Front.ResumesOpen);
            Assert.Zero(host.World.DrawCount);
            Front.OpenWorkshop();
            yield return new WaitForSecondsRealtime(.5f);
            yield return Click(Screen(Find("Workbench"), true));
            Assert.True(Front.WorkshopOpen);
            yield return Click(Outside);
            Assert.False(Front.WorkshopOpen);
            Open("Open bathhouse");
            yield return new WaitForSecondsRealtime(.4f);
            yield return Click(Screen(Find("Bathhouse panel"), true));
            Assert.True(Front.BathhouseOpen);
            yield return Click(Outside);
            Assert.False(Front.BathhouseOpen);
            Open("Office worker 1");
            yield return new WaitForSecondsRealtime(.55f);
            yield return Click(Screen(Find("Employee card"), true));
            Assert.True(Front.StaffOpen);
            yield return Click(Outside);
            Assert.False(Front.StaffOpen);
            Front.StageHubPress(0);
            yield return new WaitForSecondsRealtime(.65f);
            Front.TrainingPageRect(PlayerPage.Backpack).GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(.8f);
            yield return Click(Screen(Find("Ruled paper"), true));
            yield return Click(Screen(Find("Training card"), true));
            Assert.True(Front.SkillWebOpen);
            // The recruitment card is locked until the first stamina upgrade.
            yield return Click(Screen(Front.TrainingBuyRect));
            Assert.True(host.World.TrainingOwned(PlayerTraining.Nodes(PlayerPage.Backpack)[0]));
            Front.ManagementRect.GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(.65f);
            Assert.NotNull(Front.SkillCloseRect);
            Point(Outside);
            yield return null;
            Point(Outside, true);
            yield return null;
            Point(Outside + Vector2.up * 64, true);
            yield return null;
            Point(Outside + Vector2.up * 64);
            yield return null;
            Assert.NotNull(Front.SkillCloseRect, "Panning must not close the tree");
            Front.SkillPress("crew.recruit");
            yield return new WaitForSecondsRealtime(.3f);
            Assert.NotNull(Front.SkillBuyRect);
            yield return Click(Outside);
            Assert.Null(Front.SkillBuyRect);
            Assert.NotNull(Front.SkillCloseRect, "Only the skill card was dismissed");
            yield return Click(Outside);
            Assert.Null(Front.SkillCloseRect);
            Assert.NotNull(Front.ManagementRect, "Return to the underlying notebook");
            yield return Click(Outside);
            Assert.False(Front.SkillWebOpen);
            Assert.True(Front.StageHubOpen);
        }

        [UnityTest]
        public IEnumerator LeavingTheLampEditorDoesNotApplyItsPreview()
        {
            var world = host.World;
            world.RestoreStage(14, true, 540, -100000, 0);
            DebugWorldTools.Carve(world, 5, -5.5, 5.8, 0);
            yield return new WaitForSecondsRealtime(1.2f);
            Front.OilInstallRect.GetComponent<Button>().onClick.Invoke();
            if (!Front.OilEndingFinished) Front.OilReplayRect.GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(.3f);
            Open("OilLamp");
            yield return new WaitForSecondsRealtime(.3f);
            Assert.True(Front.LampOpen);
            yield return Click(Screen(Find("Lantern"), true));
            Assert.True(Front.LampOpen);
            yield return Click(Outside);
            Assert.False(Front.LampOpen);
            Assert.False(world.HasLamp);
            Assert.True(world.HasOilRecord);
        }

        [UnityTest]
        public IEnumerator FastBookDismissRestoresPauseAndNeverOrdersMining()
        {
            var w = host.World;
            w.RestoreStage(2, false, 540, -300, 0);
            w.StartStage();
            yield return null;
            yield return StagePlayWait.AfterDeparture(host);
            int orders = 0;
            host.StageAimIssued += _ => ++orders;
            foreach (bool paused in new[] { false, true })
            {
                if (host.IsPaused != paused) host.TogglePause();
                Front.RelicBookButtonRect.GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(.32f);
                Assert.True(Front.RelicBookOpen);
                Assert.True(host.IsPaused);
                yield return Click(Screen(Find("Display case"), true));
                Assert.True(Front.RelicBookOpen);
                Point(Outside);
                yield return null;
                Point(Outside, true);
                Point(Outside);
                yield return null;
                yield return null;
                Assert.False(Front.RelicBookOpen);
                Assert.AreEqual(paused, host.IsPaused);
                Assert.Zero(orders, "The same click must not issue a mine order.");
            }
        }
    }
}
