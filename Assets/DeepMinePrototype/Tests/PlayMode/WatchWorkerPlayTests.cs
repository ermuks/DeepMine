using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class WatchWorkerPlayTests
    {
        private static void Click(string name)
        {
            Canvas.ForceUpdateCanvases();
            var target = GameObject.Find(name);
            Assert.NotNull(target, name);
            var rect = (RectTransform)target.transform;
            var cam = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, name);
            var button = hits[0].gameObject.GetComponentInParent<Button>();
            Assert.AreSame(target.GetComponent<Button>(), button, name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), name);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static IEnumerator Settle(string frame, float seconds = 1.1f)
        {
            float until = UiTime.Now + seconds;
            float deadline = Time.realtimeSinceStartup + 20f;
            while (UiTime.Now < until && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.GreaterOrEqual(UiTime.Now, until);
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, frame + ".png"));
        }

        [UnityTest]
        public IEnumerator ContinuousOfficeWorkshopOffersObservationThenJoiningWithoutRedispatch()
        {
            bool previous = GameBootstrap.TestMode;
            bool isolated = AutomationInput.Isolated;
            try
            {
                GameBootstrap.TestMode = true;
                AutomationInput.Isolate(nameof(WatchWorkerPlayTests));
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                if (host.IsPaused) host.TogglePause();
                var front = host.Hud.Front;
                var w = host.World;
                yield return Settle("active-office");
                Assert.IsTrue(w.ContinuousMining && w.DispatchOnly && front.StageHubOpen);
                Click("Open workshop");
                yield return Settle("active-bench", .55f);
                Assert.IsTrue(front.WorkshopOpen);
                Assert.IsNull(GameObject.Find("Dispatch crew"));
                Assert.IsNotNull(GameObject.Find("Join crew"));
                double t = w.Clock.SimTime;
                Click("Watch crew");
                yield return StagePlayWait.AfterDeparture(host);
                yield return Settle("active-watch", .6f);
                Assert.IsTrue(w.DispatchOnly && w.Player.StageHidden && !front.WorkshopOpen);
                Assert.Greater(w.Clock.SimTime, t);
                int run = w.StageRuns;
                Click("Field workshop button");
                yield return Settle("active-field-bench", .55f);
                Assert.IsTrue(front.WorkshopOpen && w.DispatchOnly);
                Click("Join crew");
                yield return Settle("active-joined", .8f);
                Assert.IsTrue(!front.WorkshopOpen && !w.DispatchOnly && w.Player.Visible);
                Assert.AreEqual(run, w.StageRuns);
                Assert.AreEqual(-1, host.TutorialStep);
            }
            finally
            {
                if (!isolated) AutomationInput.Release();
                GameBootstrap.TestMode = previous;
            }
        }

        [UnityTest]
        public IEnumerator LateJoinIdentifiesTheOwnerOnArrivalAndInCrowdsOnlyAtCloseZoom()
        {
            bool prior = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                yield return Settle("marker-office");
                Click("Observe mine");
                yield return StagePlayWait.AfterDeparture(host);
                var w = host.World;
                var camera = host.CameraCtl;
                var worker = w.Crew.Workers[0];
                camera.ZoomIndex = 4;
                Click("Follow worker");
                yield return Settle("marker-observing");
                var plate = GameObject.Find("MePlate");
                Assert.NotNull(plate);
                var word = plate.GetComponentInChildren<Text>();
                var group = plate.GetComponent<CanvasGroup>();
                Assert.IsFalse(word.enabled);
                Assert.Greater(group.alpha, .95f);

                // Isolate the arrival window from the proximity signal. The UI
                // clock must keep the same duration even late in a paused mine.
                host.TogglePause();
                w.Clock.AdvanceExact(601);
                worker.StageOut = true;
                Click("Join field");
                camera.LookAt(w.Player.Motor.X, w.Player.Motor.Y + .6);
                yield return Settle("marker-late-join");
                Assert.IsTrue(word.enabled && !w.DispatchOnly && w.Player.Visible);
                Assert.AreEqual(w.Defs.Loc.T("hud.me"), word.text);
                Assert.Greater(group.alpha, .95f);
                yield return Settle("marker-alone", 2f);
                Assert.Less(group.alpha, .05f);

                worker.StageOut = false;
                w.Player.Motor.Teleport(w.Nav, worker.Motor.Nx, worker.Motor.Ny);
                camera.LookAt(worker.Motor.X, worker.Motor.Y + .6);
                yield return Settle("marker-crowd", .5f);
                Assert.Greater(group.alpha, .95f);
                camera.ZoomIndex = 5;
                yield return Settle("marker-distant", .5f);
                Assert.Less(group.alpha, .05f);
                host.TogglePause();
            }
            finally { GameBootstrap.TestMode = prior; }
        }

        [UnityTest]
        public IEnumerator FindOffscreenWorkerOnlyOnRequestAndLetManualPanWin()
        {
            bool prior = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var camera = host.CameraCtl;
                Assert.AreEqual(1, w.Crew.ActiveCount);
                var worker = w.Crew.Workers[0];
                yield return Settle("watch-office");
                Click("Observe mine");
                yield return StagePlayWait.AfterDeparture(host);
                Assert.IsNull(camera.ObservedWorker);
                Assert.NotNull(GameObject.Find("Watching crew"));
                var follow = GameObject.Find("Follow worker").GetComponent<UiButtonFx>().Owner;
                var join = GameObject.Find("Join field").GetComponent<UiButtonFx>().Owner;
                camera.PanByPixels(new Vector2(ViewSize.Width * 3f, 0));
                double panX = camera.FocusX;
                yield return Settle("watch-lost");
                Assert.IsFalse(worker.Visible);
                Assert.AreEqual(panX, camera.FocusX, .01);
                Assert.IsNull(camera.ObservedWorker);
                Assert.AreEqual(ButtonKind.Light, follow.Kind);
                Assert.AreEqual(ButtonKind.Secondary, join.Kind);
                Assert.IsTrue(w.DispatchOnly && w.Player.StageHidden);
                Click("Follow worker");
                Assert.AreSame(worker, camera.ObservedWorker);
                yield return Settle("watch-worker");
                Assert.IsTrue(worker.Visible && camera.Following);
                Assert.AreEqual("따라가기 해제", follow.Label.text);
                Assert.AreEqual(ButtonKind.Light, join.Kind);
                Click("Follow worker");
                Assert.IsNull(camera.ObservedWorker);
                yield return null;
                Click("Follow worker");
                Assert.AreSame(worker, camera.ObservedWorker);
                camera.PanByPixels(new Vector2(60, 0));
                yield return null;
                Assert.IsNull(camera.ObservedWorker);
                Assert.AreEqual("인부 따라가기", follow.Label.text);
                Assert.IsTrue(w.DispatchOnly && w.Player.StageHidden);

                host.TogglePause();
                worker.StageOut = true;
                yield return null;
                Assert.IsFalse(follow.Button.IsInteractable());
                Assert.IsNull(camera.ObservedWorker);
                worker.StageOut = false;
                host.TogglePause();
                yield return null;
                Click("Follow worker");
                Click("Join field");
                yield return null;
                Assert.IsFalse(w.DispatchOnly || w.Player.StageHidden);
                Assert.IsNull(camera.ObservedWorker);
                Assert.IsNull(GameObject.Find("Follow worker"));
            }
            finally { GameBootstrap.TestMode = prior; }
        }
    }
}
