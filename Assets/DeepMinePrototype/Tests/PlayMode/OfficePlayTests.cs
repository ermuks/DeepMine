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
    public class OfficePlayTests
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
            // Panning can leave the center of a clickable prop outside a narrow viewport.
            var camera = ViewSize.Offscreen ? GameBootstrap.Instance.CameraCtl.Cam : null;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, rt.TransformPoint(rt.rect.min));
            Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, rt.TransformPoint(rt.rect.max));
            min = Vector2.Max(min, Vector2.zero);
            max = Vector2.Min(max, new Vector2(ViewSize.Width, ViewSize.Height));
            Assert.Greater(max.x, min.x, name);
            Assert.Greater(max.y, min.y, name);
            return (min + max) * .5f;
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

        private static void CheckOfficeContours(Transform room)
        {
            Canvas.ForceUpdateCanvases();
            var details = room.GetComponentInChildren<OfficeDetails>();
            Assert.IsFalse(details.raycastTarget);
            var floor = details.transform.parent.Find("Office floor");
            Assert.Less(details.transform.GetSiblingIndex(), floor.GetSiblingIndex(),
                "Workers must cover the outlines as they walk past");
            var mesh = details.canvasRenderer.GetMesh();
            var points = mesh.vertices;
            var colors = mesh.colors32;
            foreach (var prop in room.GetComponentsInChildren<OfficeProp>())
            {
                Assert.IsFalse(prop.Hovered, prop.name);
                if (prop.Locked) continue;
                // Check the actual rendered white edge by the upper right
                // corner of each hit area, allowing for stepped pixel corners.
                Vector2 corner = details.transform.InverseTransformPoint(
                    prop.Bounds.TransformPoint(prop.Bounds.rect.max));
                bool found = false;
                for (int i = 0; i < points.Length; ++i)
                {
                    if (!colors[i].Equals(new Color32(255,255,255,255))) continue;
                    if (Vector2.Distance(corner, points[i]) > 3 * MineArt.OfficeDot) continue;
                    found = true;
                    break;
                }
                Assert.IsTrue(found, prop.name + " needs a white contour before hover or Alt");
            }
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
        public IEnumerator OfficeControlsAndShift() => CheckOffice(false);

        [UnityTest]
        public IEnumerator OfficeControlsWhileMining() => CheckOffice(true);

        private static IEnumerator CheckOffice(bool continuous)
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
                AutomationInput.Isolate(nameof(OfficePlayTests));
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                Assert.IsTrue(host.World.ContinuousMining);
                Assert.AreEqual(1, host.World.Crew.ActiveCount);
                Assert.AreEqual(StagePhase.Hub, host.World.StagePhase);
                if (!continuous)
                {
                    host.InitAll(null, continuousMining: false);
                    yield return null; // Destroy the previous presentation before looking up objects by name.
                }
                Assert.AreEqual(continuous, host.World.ContinuousMining);
                if (host.IsPaused) host.TogglePause();
                host.SetSpeed(10f);
                var w = host.World;
                var player = w.Player;
                mouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Office");
                keyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Office");
                Vector2 center = new Vector2(ViewSize.Width, ViewSize.Height) * .5f;
                void Point(Vector2 at, int wheel = 0) => InputSystem.QueueStateEvent(mouse,
                    new MouseState { position = at, scroll = Vector2.up * wheel });
                Point(new Vector2(center.x, 96));
                yield return ReturnToOffice(host);
                var front = host.Hud.Front;
                Assert.IsNull(GameObject.Find("Skip departure"));
                var room = GameObject.Find("StageHub").transform;
                Assert.IsNull(room.Find("Office controls/Actions"));
                Assert.IsNull(room.Find("Office controls/Pan guide"));
                Assert.IsNull(room.Find("Actions"));
                CheckOfficeContours(room);
                Capture("first");
                // At rest, even a 4:3 viewport must contain clickable scenery at both ends.
                if (ViewSize.Width * 3 >= ViewSize.Height * 4)
                {
                    float minWidth = .045f * ViewSize.Width;
                    foreach (int index in new[] { 1, 3 })
                    {
                        var prop = front.StageHubRect(index);
                        var cam = ViewSize.Offscreen ? host.CameraCtl.Cam : null;
                        float left = RectTransformUtility.WorldToScreenPoint(cam, prop.TransformPoint(prop.rect.min)).x;
                        float right = RectTransformUtility.WorldToScreenPoint(cam, prop.TransformPoint(prop.rect.max)).x;
                        Assert.Greater(Mathf.Min(right, ViewSize.Width) - Mathf.Max(left, 0), minWidth, prop.name);
                    }
                }
                Assert.IsTrue(front.StageResumesOpen);
                Click("Resume board");
                Assert.IsTrue(front.ResumesOpen);
                Assert.IsNotNull(front.DrawTenRect);
                Assert.IsTrue(front.StageBack());
                yield return null;
                w.Upgrades.SetLevel("crew.recruit", 1);
                Assert.IsTrue(front.StageResumesOpen);
                Point(new Vector2(center.x, 96));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftAlt));
                yield return null;
                yield return null;
                Capture("guide");
                if (continuous)
                {
                    var activity = GameObject.Find("Office crew activity").GetComponent<Text>();
                    Assert.IsFalse(int.TryParse(activity.text, out _), "Alt must explain the counter symbols");
                    Assert.IsNull(GameObject.Find("Crew counters"));
                    StringAssert.Contains(w.Defs.Loc.T("stage.shift_income"), GameObject.Find("ShiftIncome").GetComponent<Text>().text);
                }
                foreach (var p in room.GetComponentsInChildren<OfficeProp>())
                    foreach (var line in p.Label.GetComponentsInChildren<Text>())
                    {
                        Assert.IsNotEmpty(line.text, p.name);
                        Assert.GreaterOrEqual(line.rectTransform.rect.height, line.fontSize, p.name);
                        Assert.Greater(line.rectTransform.rect.width, 0, p.name);
                    }
                Assert.AreEqual(6, room.GetComponentsInChildren<OfficeProp>().Length);
                var equipment = GameObject.Find("Manager desk").GetComponent<OfficeProp>().Label;
                var operations = GameObject.Find("Office management").GetComponent<OfficeProp>().Label;
                Assert.IsFalse(new Rect(equipment.rect.position + equipment.anchoredPosition, equipment.rect.size)
                    .Overlaps(new Rect(operations.rect.position + operations.anchoredPosition, operations.rect.size)),
                    "Alt must keep both desk destinations readable");
                foreach (var p in room.GetComponentsInChildren<OfficeProp>())
                    Assert.IsTrue(p.Label.gameObject.activeInHierarchy, p.name);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                yield return null;
                if (continuous)
                {
                    Assert.IsTrue(int.TryParse(GameObject.Find("Office crew activity").GetComponent<Text>().text, out _));
                    Assert.IsNotNull(GameObject.Find("Crew counters"));
                    Assert.IsTrue(GameObject.Find("ShiftIncome").GetComponent<Text>().text.StartsWith("+"));
                }

                IEnumerator Hover(string name, string frameName)
                {
                    Point(Center(name));
                    yield return null;
                    yield return null;
                    Capture(frameName);
                    Assert.IsTrue(GameObject.Find(name).GetComponent<OfficeProp>().Label.gameObject.activeInHierarchy, name);
                    int shown = 0;
                    foreach (var p in room.GetComponentsInChildren<OfficeProp>()) if (p.Label.gameObject.activeInHierarchy) ++shown;
                    Assert.AreEqual(1, shown, name);
                }

                yield return Hover("Manager desk", "desk");
                Click("Manager desk");
                yield return null;
                Assert.IsTrue(front.SkillWebOpen);
                Assert.NotNull(front.ManagementRect);
                Assert.IsTrue(front.StageBack());
                yield return null;
                yield return null;
                yield return Hover("Office management", "operations");
                Click("Office management");
                yield return null;
                Assert.NotNull(front.SkillFitRect);
                Assert.IsNull(front.ManagementRect);
                Assert.IsTrue(front.StageBack());
                yield return null;
                yield return null;
                yield return Hover("Relic ledger", "ledger");
                Click("Relic ledger");
                yield return null;
                Assert.IsTrue(front.RelicBookOpen);
                Assert.IsFalse(front.SkillWebOpen);
                Assert.IsTrue(front.StageBack());
                yield return null;
                yield return null;
                Point(center);
                yield return null;
                var mine = GameObject.Find("At the desk").GetComponent<OfficeActors>();
                foreach (int hires in new[]{continuous ? 1 : 0, 7, 8, 21})
                {
                    for (int i = w.Crew.ActiveCount; i < hires; ++i) DebugWorldTools.SpawnWorker(w, 6, 0);
                    mine.Tick(-1);
                    Assert.AreEqual(hires, mine.WaitingCount);
                    mine.Tick(3.3f);
                    Assert.AreEqual(continuous ? 0 : Mathf.Min(hires, 20), mine.RunnerCount);
                    Assert.AreEqual(!continuous && hires >= 8, mine.DustVisible, "workers " + hires);
                    mine.Tick(5.98f);
                    Assert.AreEqual(mine.RunnerCount, mine.ExitedCount);
                    Assert.AreEqual(0f, mine.DoorOpen01);
                }
                mine.Tick(-1);
                yield return null;
                yield return null;
                var pan = GameObject.Find("Office room").GetComponent<OfficePan>();
                int zoom = host.CameraCtl.ZoomIndex;
                float start = pan.Fraction;
                var drag = new PointerEventData(EventSystem.current)
                {
                    position = center, delta = new Vector2(48, 0), eligibleForClick = true
                };
                ExecuteEvents.Execute(pan.gameObject, drag, ExecuteEvents.beginDragHandler);
                ExecuteEvents.Execute(pan.gameObject, drag, ExecuteEvents.dragHandler);
                yield return null;
                Assert.IsFalse(drag.eligibleForClick);
                Assert.Less(pan.Fraction, start, "Dragging should move the room without clicking through");
                ExecuteEvents.Execute(pan.gameObject, drag, ExecuteEvents.endDragHandler);
                Point(new Vector2(1, center.y), 120);
                // Twenty-one full-size miners span several screens. Check the actual
                // distance the pointer traverses before visiting the new far wall.
                float near=pan.Fraction;
                float until = UiTime.Now + 1f;
                while (pan.Fraction >= near-.035f && UiTime.Now < until) yield return null;
                Assert.Less(pan.Fraction,near-.025f);
                pan.Frame(0);
                yield return null;
                Assert.AreEqual(0f, pan.Fraction);
                Assert.Greater(pan.Sensitivity, 1f);
                Capture("lounge");
                Point(center);
                yield return null;
                pan.Frame(start);
                yield return null;
                yield return null;
                yield return Hover("Mine window", "window");
                Click("Mine window");
                yield return null;
                Assert.IsTrue(host.MenuOpen);
                host.CloseMainMenu();
                yield return null;
                yield return null;
                Assert.AreSame(w, host.World);
                Assert.IsTrue(front.StageHubOpen);
                Assert.IsFalse(w.CanSkipCommute);
                Point(new Vector2(ViewSize.Width - 1, center.y));
                until = UiTime.Now + 4;
                while (pan.Fraction < 1f && UiTime.Now < until) yield return null;
                Assert.AreEqual(1f, pan.Fraction);
                Assert.AreEqual(zoom, host.CameraCtl.ZoomIndex);
                yield return Hover("Resume board", "board");
                Click("Resume board");
                yield return null;
                Assert.IsNotNull(front.DrawTenRect);
                Assert.IsTrue(front.StageBack());
                yield return null;
                yield return null;
                yield return Hover("Office exit", "door");
                int runs = w.StageRuns;
                double clock = w.Clock.SimTime;
                Click("Office exit");
                Assert.IsTrue(front.Commuting);
                Assert.IsNull(room.GetComponentInChildren<OfficeDetails>(), "No outlines during departure");
                if (continuous)
                {
                    yield return StagePlayWait.AfterDeparture(host);
                    Assert.IsFalse(front.Commuting);
                    Assert.AreSame(player, w.Player);
                    Assert.AreEqual(StagePhase.Running, w.StagePhase);
                    Assert.AreEqual(21, w.Crew.ActiveCount);
                    Assert.AreEqual(runs, w.StageRuns);
                    Assert.Greater(w.Clock.SimTime, clock);
                    yield return ReturnToOffice(host);
                    Assert.AreEqual(StagePhase.Hub, w.StagePhase);
                    Assert.AreEqual(runs, w.StageRuns);
                    yield break;
                }
                bool film = GameBootstrap.HasArg("-dmOfficeFilm");
                float[] shots = { .25f, 1.42f, 1.93f, 3.7f, 4.75f, 5.75f, 6.52f, 7.52f, 8.52f };
                int shot = 0, frame = 0;
                bool opened = false, dust = false;
                float began = UiTime.Now;
                while (front.Commuting && UiTime.Now - began < 11)
                {
                    float elapsed = front.CommuteSeconds;
                    if (elapsed < 6)
                    {
                        Assert.IsNotNull(GameObject.Find("Skip this departure"));
                        if (!mine.LeaderExited) Assert.Zero(mine.ExitedCount);
                        opened |= mine.DoorOpen01 > .95f;
                        dust |= mine.DustVisible;
                    }
                    Assert.AreEqual(runs + (elapsed >= 7 ? 1 : 0), w.StageRuns);
                    Assert.AreEqual(clock, w.Clock.SimTime, 1e-6, "Mine advanced before the end of the reveal");
                    if (shot < shots.Length && elapsed >= shots[shot]) Capture("phase-" + shot++);
                    if (film && frame > 0) Capture("film/frame" + frame.ToString("D4"));
                    frame++;
                    yield return null;
                }
                if (film) Capture("film/frame" + frame.ToString("D4"));
                Assert.IsTrue(opened && dust);
                Assert.AreEqual(9, front.CommuteSeconds, .2);
                Assert.IsFalse(front.Commuting);
                Assert.AreSame(player, w.Player);
                Assert.AreEqual(21, w.Crew.ActiveCount);
                Assert.AreEqual(runs + 1, w.StageRuns);
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
                yield return null;
                Capture("arrived");
                Point(center);
                yield return ReturnToOffice(host);
                Assert.IsNotNull(GameObject.Find("Skip departure"));
                Capture("unchecked");
                if (GameBootstrap.HasArg("-dmOfficeTour"))
                {
                    int frameNo = 0;
                    IEnumerator Hold(Vector2 at, int frames, bool alt = false)
                    {
                        at.x = Mathf.Clamp(at.x, center.x * .19f, center.x * 1.81f);
                        Point(at);
                        InputSystem.QueueStateEvent(keyboard, alt ? new KeyboardState(Key.LeftAlt) : new KeyboardState());
                        for (int k = 0; k < frames; ++k)
                        {
                            yield return null;
                            Capture("walkthrough/frame" + (frameNo++).ToString("D4"));
                        }
                    }
                    var clear = new Vector2(center.x, 54);
                    int fps = GameBootstrap.FixedStepHz;
                    yield return Hold(clear, fps);
                    foreach (var dest in new[] { "Manager desk", "Office management", "Relic ledger", "Resume board", "Office exit", "Mine window" })
                        yield return Hold(Center(dest), fps);
                    yield return Hold(clear, fps * 2, true);
                    yield return Hold(clear, fps * 18);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                }
                front.StageHubPress(1);
                yield return null;
                Assert.Less(front.CommuteSeconds, 1);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                Assert.That(front.CommuteSeconds, Is.InRange(6f, 6.6f));
                Assert.IsNull(GameObject.Find("Skip this departure"));
                yield return StagePlayWait.AfterDeparture(host);
                Assert.AreEqual(runs + 2, w.StageRuns);

                yield return ReturnToOffice(host);
                Click("Skip departure");
                yield return null;
                Assert.IsTrue(w.SkipCommute);
                Capture("setting");
                front.StageHubPress(1);
                front.StageHubPress(1);
                Assert.AreEqual(6f, front.CommuteSeconds);
                float skippedBegin = UiTime.Now;
                yield return StagePlayWait.AfterDeparture(host);
                Assert.AreEqual(3f, UiTime.Now - skippedBegin, .4f, "Skipping retains the diamond transition");
                Assert.AreEqual(runs + 3, w.StageRuns);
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
