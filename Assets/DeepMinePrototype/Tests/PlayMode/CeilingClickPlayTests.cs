using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    public sealed class CeilingClickPlayTests
    {
        [UnityTest]
        public IEnumerator LeftClickDuringDescentDigsOverheadBeforeTheFloor() => Replay(false);

        [UnityTest]
        public IEnumerator FastMouseEdgesKeepTheirOwnPositionsAndADragOnlyPans() => Replay(true);

        private static IEnumerator Replay(bool edges)
        {
            bool priorTestMode = GameBootstrap.TestMode;
            bool background = Application.runInBackground;
            bool isolated = AutomationInput.Isolated;
            var behavior = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
#endif
            Mouse mouse = null;
            try
            {
                GameBootstrap.TestMode = true;
                Application.runInBackground = true;
                AutomationInput.Isolate(nameof(CeilingClickPlayTests));
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                host.SetSpeed(1);
                var w = host.World;
                w.RestoreStage(2, false, 540, -300, 0);
                w.StartStage();
                // Let the HUD process the departure before positioning the camera and mouse.
                yield return null;
                yield return StagePlayWait.AfterDeparture(host);
                Assert.IsFalse(host.Hud.Front.StageHubOpen || w.Player.StageHidden, "Player must be in the mine");
                DebugWorldTools.Carve(w, 37, -9, 43, -1);
                var m = w.Player.Motor;
                mouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Ceiling");
                host.CameraCtl.LookAt(40, -1.5);
                for (int i = 0; i < 24; ++i) yield return null;
                Vector2 pt = host.CameraCtl.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(40.005, -.995, 0));
                var pointer = new MouseState { position = pt };
                InputSystem.QueueStateEvent(mouse, pointer);
                yield return null;
                Assert.IsFalse(host.Hud.PointerOverUi);
                if (edges)
                {
                    host.SetSpeed(10f);
                    int count = 0;
                    double lastX = 0;
                    host.StageAimIssued += command => { ++count; lastX = command.AimX; };
                    Vector2 left = host.CameraCtl.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(39.405, -.995, 0));
                    Vector2 right = host.CameraCtl.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(40.605, -.995, 0));
                    void Edge(Vector2 pos, bool down) =>
                        InputSystem.QueueStateEvent(mouse, new MouseState {position=pos}.WithButton(MouseButton.Left, down));
                    // Two complete clicks then a pointer move, all before the next simulation frame.
                    Edge(left,true);
                    Edge(left,false);
                    Edge(right,true);
                    Edge(right,false);
                    Edge(left,false);
                    yield return null;
                    Assert.AreEqual(2,count);
                    Assert.AreEqual(40.605,lastX,.012);
                    Assert.AreEqual(1,w.Player.PendingCount);
                    Edge(left,true);
                    Edge(right,false);
                    yield return null;
                    Assert.AreEqual(2,count,"A drag must pan without leaving another order");
                    yield break;
                }
                w.Nav.NodeOfFoot(40, -4, out int x, out int y);
                m.PlaceAt(w.Nav, x, y);
                int placements = m.PlacementSerial;
                float deadline = Time.realtimeSinceStartup + 4;
                while (m.Y > -4.05 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.LessOrEqual(m.Y, -4.05, "The fixture must be descending before pressing the mouse");
                InputSystem.QueueStateEvent(mouse, pointer.WithButton(MouseButton.Left, true));
                yield return null;
                double release = m.Y;
                Assert.Greater(release, -6);
                InputSystem.QueueStateEvent(mouse, pointer.WithButton(MouseButton.Left, false));
                deadline = Time.realtimeSinceStartup + 8;
                while (w.Player.LifetimeStrikes == 0 && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    Assert.Greater(m.Y, release - .5, "The click continued the old descent");
                }
                Assert.AreEqual(1, w.Player.LifetimeStrikes, w.Player.LastFailKey);
                Assert.IsFalse(w.Terrain.IsSolid(4000, -100), "Missed the ceiling");
                Assert.AreEqual(placements, m.PlacementSerial);
            }
            finally
            {
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = routing;
#endif
                InputSystem.settings.backgroundBehavior = behavior;
                if (!isolated) AutomationInput.Release();
                Application.runInBackground = background;
                GameBootstrap.TestMode = priorTestMode;
            }
        }
    }
}
