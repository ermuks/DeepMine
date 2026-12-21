using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    // Simulate a final Korean composition still pending at pointer blur.
    internal sealed class StaffComposition : BaseInput
    {
        public override string compositionString => "왕";
        public override IMECompositionMode imeCompositionMode { get; set; }
    }

    public class StaffPlayTests
    {
        private static void Capture(string file)
        {
            string dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(dir)) ViewSize.Capture(Path.Combine(dir, file + ".png"));
        }

        private static Vector2 Center(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, name);
            var rt = go.GetComponent<RectTransform>();
            return RectTransformUtility.WorldToScreenPoint(ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null,
                rt.TransformPoint(rt.rect.center));
        }

        private static void Click(string name)
        {
            Canvas.ForceUpdateCanvases();
            var p = new PointerEventData(EventSystem.current) { position = Center(name) };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(p, hits);
            Assert.IsNotEmpty(hits, name + " at " + p.position);
            var btn = hits[0].gameObject.GetComponentInParent<Button>();
            Assert.IsNotNull(btn, name + " obscured by " + hits[0].gameObject.name);
            Assert.AreEqual(name, btn.name);
            ExecuteEvents.Execute(btn.gameObject, p, ExecuteEvents.pointerClickHandler);
        }

        private static IEnumerator CheckEntireOffice(GameWorld w, int count)
        {
            var actors = GameObject.Find("At the desk").GetComponent<OfficeActors>();
            var room = GameObject.Find("Office room").GetComponent<RectTransform>();
            var pan = room.GetComponent<OfficePan>();
            Assert.AreEqual(count, actors.WaitingCount);
            Assert.AreEqual(8, actors.BodyDot);
            Assert.AreEqual(6.4f, actors.WorkerDot, .001f);
            var plate = GameObject.Find("Crew total").GetComponentInChildren<Text>();
            Assert.AreEqual(UiFmt.Count(count), plate.text);
            Assert.IsTrue(plate.transform.IsChildOf(GameObject.Find("Manage crew").transform));
            Assert.AreEqual(count, w.Crew.ActiveCount);
            var camera = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            var seen = new HashSet<int>();
            float view = ((RectTransform)room.parent).rect.width / room.localScale.x;
            int segments = Mathf.Max(1,Mathf.CeilToInt((actors.FloorWidth-view)/(view*.62f)));
            var corners = new Vector3[4];
            for(int frame=0;frame<=segments;frame++)
            {
                pan.Frame(1f-frame/(float)segments);
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                float boss = GameObject.Find("Office manager").GetComponentInChildren<CharacterVisualRig>().transform.localScale.x;
                foreach(var actor in GameObject.Find("Office floor").GetComponentsInChildren<CharacterVisualRig>())
                    Assert.AreEqual(boss*.8f,actor.transform.localScale.x,.001,"Worker lost role scale");
                Assert.LessOrEqual(actors.LiveModels,Mathf.CeilToInt((view+500)/185)+1);
                var rectangles = new List<Rect>();
                for(int i=0;i<count;i++)
                {
                    Assert.AreSame(w.Crew.Workers[i], actors.WaitingAt(i));
                    string name="Office worker "+(i+1);
                    var target=GameObject.Find(name);
                    Assert.IsNotNull(target,name);
                    target.GetComponent<RectTransform>().GetWorldCorners(corners);
                    var min=RectTransformUtility.WorldToScreenPoint(camera,corners[0]);
                    var max=RectTransformUtility.WorldToScreenPoint(camera,corners[2]);
                    var rect=Rect.MinMaxRect(min.x,min.y,max.x,max.y);
                    Assert.GreaterOrEqual(rect.width,60f,name);
                    Assert.Greater(rect.height,0,name);
                    foreach(var other in rectangles) Assert.IsFalse(rect.Overlaps(other), name+" overlaps "+other);
                    rectangles.Add(rect);
                    if(min.x<0 || max.x>ViewSize.Width) continue;
                    Assert.That(min.y,Is.GreaterThanOrEqualTo(0), name);
                    Assert.That(max.y,Is.LessThanOrEqualTo(ViewSize.Height), name);
                    seen.Add(i);
                    var p=new PointerEventData(EventSystem.current){position=rect.center};
                    var hits=new List<RaycastResult>();
                    EventSystem.current.RaycastAll(p,hits);
                    Assert.IsNotEmpty(hits,name);
                    Assert.AreSame(target.GetComponent<Button>(),hits[0].gameObject.GetComponentInParent<Button>(),
                        name+" covered by "+hits[0].gameObject.name);
                }
                if(count==23 && frame==segments/2) Capture("break-room");
            }
            Assert.AreEqual(count,seen.Count,"Every worker must be reachable by panning");
            Capture("left-"+count);
        }

        private static IEnumerator BringIntoView(int slot)
        {
            var actors = GameObject.Find("At the desk").GetComponent<OfficeActors>();
            var room = GameObject.Find("Office room").GetComponent<RectTransform>();
            float view=((RectTransform)room.parent).rect.width/room.localScale.x;
            float left=actors.FeetAt(slot).x-view*.5f;
            room.GetComponent<OfficePan>().Frame((left+actors.FloorWidth-1920)/(actors.FloorWidth-view));
            yield return null;
            yield return null;
        }

        private static IEnumerator ReturnToOffice(GameBootstrap host)
        {
            host.World.RequestStageEnd();
            float deadline = UiTime.Now + 12;
            var f = host.Hud.Front;
            while ((!f.StageHubOpen || f.StageFading) && UiTime.Now < deadline) yield return null;
            Assert.IsTrue(f.StageHubOpen && !f.StageFading);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SelectRenameTrainAndReachEveryWorker()
        {
            bool previous = GameBootstrap.TestMode;
            bool isolated = AutomationInput.Isolated;
            var background = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
#endif
            Mouse mouse = null;
            Keyboard keyboard = null;
            try
            {
                GameBootstrap.TestMode = true;
                AutomationInput.Isolate(nameof(StaffPlayTests));
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                host.SetSpeed(1f);
                var w = host.World;
                w.Wallet.Earn(50_000_000L);
                for (int i = w.Crew.ActiveCount; i < 7; ++i) DebugWorldTools.SpawnWorker(w, 6, 0);
                var first = w.Crew.Workers[0];
                mouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Office");
                keyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Office");
                Vector2 center = new Vector2(ViewSize.Width, ViewSize.Height) * .5f;
                void Point(Vector2 at, int wheel = 0) => InputSystem.QueueStateEvent(mouse,
                    new MouseState { position = at, scroll = Vector2.up * wheel });
                Point(new Vector2(center.x, ViewSize.Height - 8));
                yield return ReturnToOffice(host);
                var front = host.Hud.Front;
                var room = GameObject.Find("Office room").GetComponent<RectTransform>();
                var fullScale = room.localScale;
                Capture("floor-07");
                var actors=GameObject.Find("At the desk").GetComponent<OfficeActors>();
                float width=actors.FloorWidth;
                var third=actors.FeetAt(2);
                Assert.IsTrue(actors.TalkingAt(0) && actors.TalkingAt(1));
                int frames=0;
                float wait=UiTime.Now+1.45f;
                while(UiTime.Now<wait)
                {
                    yield return null;
                    if(GameBootstrap.HasArg("-dmSocialFilm")) Capture("life/frame"+(frames++).ToString("D4"));
                }
                if(!DeviceSettings.ReduceMotion) Assert.Greater(Vector2.Distance(third,actors.FeetAt(2)),15);
                if(GameBootstrap.HasArg("-dmSocialFilm"))
                {
                    var cameraPan=room.GetComponent<OfficePan>();
                    float at=cameraPan.Fraction;
                    int hz=GameBootstrap.FixedStepHz;
                    for(; frames<14*hz; ++frames)
                    {
                        float t=frames/(float)hz;
                        float left=Mathf.SmoothStep(0,1,Mathf.InverseLerp(4,8.5f,t));
                        float right=Mathf.SmoothStep(0,1,Mathf.InverseLerp(10,13.5f,t));
                        cameraPan.Frame(at*(1-left+right));
                        yield return null;
                        Capture("life/frame"+frames.ToString("D4"));
                    }
                }
                yield return CheckEntireOffice(w,7);
                yield return BringIntoView(6);
                Click("Office worker 7");
                yield return null;
                Assert.AreSame(w.Crew.Workers[6], front.SelectedStaff);
                Assert.IsTrue(front.StageBack());
                yield return null;
                for (int i = w.Crew.ActiveCount; i < 23; ++i) DebugWorldTools.SpawnWorker(w, 6, 0);
                yield return null;
                yield return null;
                Assert.Greater(actors.FloorWidth,width);
                width=actors.FloorWidth;
                yield return BringIntoView(0);
                Capture("floor-23");
                yield return CheckEntireOffice(w,23);
                yield return BringIntoView(0);
                Point(Center("Office worker 1"));
                yield return null;
                yield return null;
                Assert.IsNotNull(GameObject.Find("Worker silhouette"));
                var shownName = GameObject.Find("Worker nameplate").GetComponentInChildren<Text>();
                Assert.AreEqual(first.Name(w.Defs.Loc.IsKorean), shownName.text);
                var title=GameObject.Find("Worker job title").GetComponent<Text>();
                Assert.AreEqual(FrontEnd.JobTitle(first.Stars,w.Defs.Loc.Current),title.text);
                Assert.IsFalse(title.raycastTarget);
                Assert.LessOrEqual(title.rectTransform.rect.xMax+title.rectTransform.localPosition.x,
                    shownName.rectTransform.rect.xMin+shownName.rectTransform.localPosition.x);
                Vector2 stationary = Center("Office worker 1");
                for (int i = 0; i < 10; i++) yield return null;
                Assert.Less(Vector2.Distance(stationary, Center("Office worker 1")), .1f);
                Capture("staff-hover");
                Click("Office worker 1");
                Assert.IsTrue(front.StaffOpen);
                float until = UiTime.Now + .6f;
                while (UiTime.Now < until) yield return null;
                Assert.AreSame(first, front.SelectedStaff);
                Assert.Greater(room.localScale.x, fullScale.x);
                Assert.GreaterOrEqual(room.localScale.x*actors.WorkerDot,13.99f,"Profile lost the original portrait scale");
                Assert.IsFalse(front.Commuting);
                Capture("staff-profile");
                Assert.IsFalse(first.Favorite);
                Click("Staff favorite");
                Assert.IsTrue(first.Favorite);
                yield return null;
                Capture("starred");
                Click("Rename worker");
                yield return null;
                yield return null;
                var input = GameObject.Find("Staff name input").GetComponent<InputField>();
                Assert.IsTrue(input.isFocused);
                input.text = "보석";
                input.MoveTextEnd(false);
                yield return null;
                Capture("staff-name");
                var ui = EventSystem.current.currentInputModule;
                var before = ui.inputOverride;
                var ime = ui.gameObject.AddComponent<StaffComposition>();
                try
                {
                    ui.inputOverride = ime;
                    EventSystem.current.SetSelectedGameObject(null);
                }
                finally
                {
                    ui.inputOverride = before;
                    Object.Destroy(ime);
                }
                yield return null;
                Assert.AreEqual("보석왕", first.Name(true));
                Assert.IsFalse(host.Hud.KeyboardCaptured);
                Click("Rename worker");
                yield return null;
                yield return null;
                input.text = "보석왕 두리";
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Assert.AreEqual("보석왕 두리", first.Name(true));
                Assert.IsTrue(first.Favorite);
                Assert.IsFalse(host.Hud.KeyboardCaptured);

                foreach (StaffStat stat in System.Enum.GetValues(typeof(StaffStat)))
                {
                    var cost = w.StaffPrice(first, stat);
                    var money = w.Wallet.BalanceCents;
                    var predicted = w.StaffValue(first, stat, true);
                    Click("Staff train " + stat);
                    yield return null;
                    Assert.AreEqual(money - cost, w.Wallet.BalanceCents);
                    Assert.AreEqual(predicted, w.StaffValue(first, stat), .001);
                    Assert.AreEqual(1, w.StaffLevel(first, stat));
                    Assert.Zero(w.StaffLevel(w.Crew.Workers[1], stat));
                }
                Capture("staff-upgraded");
                var batch = w.StaffBatchPrice(first, StaffStat.Stamina, out int ranks);
                var beforeBatch = w.Wallet.BalanceCents;
                Assert.Greater(ranks, 1);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
                yield return null;
                yield return null;
                Capture("staff-shift");
                Click("Staff train Stamina");
                yield return null;
                Assert.AreEqual(1 + ranks, w.StaffLevel(first, StaffStat.Stamina));
                Assert.AreEqual(beforeBatch - batch, w.Wallet.BalanceCents);
                Assert.AreEqual(1, w.StaffLevel(first, StaffStat.Mining));
                Assert.Zero(w.StaffLevel(w.Crew.Workers[1], StaffStat.Stamina));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                yield return null;
                Click("Staff roster");
                yield return null;
                Capture("staff-roster");
                Click("Roster next");
                yield return null;
                Click("Roster next");
                yield return null;
                Click("Staff entry 23");
                yield return null;
                yield return null;
                Assert.AreSame(w.Crew.Workers[22], front.SelectedStaff);
                Capture("staff-last");
                Click("Staff next");
                yield return null;
                Assert.AreSame(first, front.SelectedStaff);
                Assert.AreEqual("보석왕 두리", GameObject.Find("Staff name").GetComponent<Text>().text);
                Click("Staff close");
                yield return null;
                Assert.IsFalse(front.StaffOpen);
                Assert.IsFalse(front.StagePageOpen);
                Assert.AreEqual(fullScale, room.localScale);
                Capture("staff-return");
                Point(center);
                yield return BringIntoView(1);
                Click("Office worker 2");
                yield return null;
                Assert.AreSame(w.Crew.Workers[1], front.SelectedStaff);
                Assert.IsTrue(front.StageBack());
                Assert.IsFalse(front.StaffOpen);
                yield return null;
                foreach (int n in new[] {48, 80})
                {
                    for (int i = w.Crew.ActiveCount; i < n; ++i) DebugWorldTools.SpawnWorker(w, 6, 0);
                    yield return null;
                    yield return null;
                    Capture("floor-" + n);
                    Assert.Greater(actors.FloorWidth,width);
                    width=actors.FloorWidth;
                    yield return CheckEntireOffice(w,n);
                    yield return BringIntoView(n-1);
                    Click("Office worker " + n);
                    yield return null;
                    Assert.AreSame(w.Crew.Workers[n-1], front.SelectedStaff);
                    Assert.IsTrue(front.StageBack());
                    yield return null;
                }
            }
            finally
            {
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = routing;
#endif
                InputSystem.settings.backgroundBehavior = background;
                if (!isolated) AutomationInput.Release();
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
