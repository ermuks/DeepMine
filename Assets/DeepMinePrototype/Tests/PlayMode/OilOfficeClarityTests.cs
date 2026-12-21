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
    public class OilOfficeClarityTests
    {
        private static RectTransform Find(string name)
        {
            var obj = GameObject.Find(name);
            Assert.NotNull(obj, name);
            return (RectTransform)obj.transform;
        }

        // Raycast at the visible label, including the inset count at the far right.
        // Calling onClick directly would miss an overlapping survey or replay button.
        private static void Click(RectTransform target)
        {
            Assert.NotNull(target);
            Canvas.ForceUpdateCanvases();
            var camera = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var point = RectTransformUtility.WorldToScreenPoint(camera, target.TransformPoint(target.rect.center));
            var pointer = new PointerEventData(EventSystem.current) { position = point };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, target.name);
            var button = target.GetComponentInParent<Button>();
            Assert.NotNull(button, target.name);
            Assert.AreSame(button, hits[0].gameObject.GetComponentInParent<Button>(), target.name);
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), target.name);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static IEnumerator WaitForOffice(FrontEnd front)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((!front.StageHubOpen || front.StageFading || front.OilInstallRect == null) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(front.StageHubOpen && !front.StageFading);
            Assert.NotNull(front.OilInstallRect);
            yield return null;
        }

        private static void CheckOffice(FrontEnd front, string name)
        {
            var crew = Find("Manage crew");
            var row = (RectTransform)front.OilInstallRect.parent;
            Assert.Less(crew.TransformPoint(crew.rect.max).x, row.TransformPoint(row.rect.min).x, name);
            var folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, name + ".png"));
            Click(Find("Crew total"));
            Assert.IsTrue(front.StaffOpen && !front.OilEndingOpen);
            Assert.IsTrue(front.StageBack());
        }

        [UnityTest]
        public IEnumerator OilChoiceAndReplayLeaveHeadcountClickableWithoutTutorial()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.EndTutorial();
                host.SetLanguage(Language.Korean);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                var front = host.Hud.Front;
                w.RestoreStage(w.FinalStageNumber, true, 800, -100000, 0);
                w.ResumeCargoRun(null);
                yield return WaitForOffice(front);
                Click(Find("Observe mine"));
                yield return StagePlayWait.AfterDeparture(host);
                Assert.IsTrue(w.DispatchOnly && w.OilFieldReached && !w.OilPipeInstalled);
                var join = Find("Join field");
                Assert.AreEqual(ButtonKind.Secondary, join.GetComponent<UiButtonFx>().Owner.Kind);
                Assert.IsTrue(join.GetComponent<Button>().IsInteractable());
                Click(front.StageEndRect);
                yield return WaitForOffice(front);
                CheckOffice(front, "oil-before-install");
                yield return null;

                var install = front.OilInstallRect;
                var caption = install.GetComponentInChildren<Text>();
                StringAssert.Contains("안정 채유", caption.text);
                Click(front.OilWellRect(1));
                Assert.IsTrue(w.CanInstallOilPipe && !w.OilPipeInstalled);
                StringAssert.Contains("고압 채유", caption.text);
                StringAssert.Contains("송유관 설치", caption.text);
                Click(install);
                Assert.IsTrue(w.OilPipeInstalled && front.OilEndingOpen);
                Assert.AreEqual(1, w.CaptureMineLamp().well);
                if (!front.OilEndingFinished) front.OilReplayRect.GetComponent<Button>().onClick.Invoke();
                yield return null;
                Click(front.OilContinueRect);
                yield return WaitForOffice(front);
                CheckOffice(front, "oil-after-install");
                yield return null;

                var replay = front.OilInstallRect;
                StringAssert.Contains("다시 보기", replay.GetComponentInChildren<Text>().text);
                Assert.AreEqual(ButtonKind.Secondary, replay.GetComponent<UiButtonFx>().Owner.Kind);
                Click(replay);
                Assert.IsTrue(front.OilEndingOpen && !w.CanInstallOilPipe);
                Assert.AreEqual(1, w.CaptureMineLamp().well);
                Assert.AreEqual(-1, host.TutorialStep);
                Assert.IsTrue(front.StageBack());
            }
            finally { GameBootstrap.TestMode = previous; }
        }
    }
}
