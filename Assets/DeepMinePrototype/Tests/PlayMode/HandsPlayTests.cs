using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    public class HandsPlayTests
    {
        private static void Capture(string name)
        {
            string dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(dir)) ViewSize.Capture(Path.Combine(dir, "hands-" + name + ".png"));
        }

        private static void Aim(Mouse mouse, GameBootstrap host, double x, double y)
        {
            Vector2 pt = host.CameraCtl.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(x, y, 0f));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pt });
        }

        [UnityTest]
        public IEnumerator AimAtRealSeamThenHoldReleaseAndPause()
        {
            bool previous = GameBootstrap.TestMode;
            var behavior = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
#endif
            bool isolated = AutomationInput.Isolated;
            bool background = Application.runInBackground;
            Keyboard keys = null;
            Mouse mouse = null;
            try
            {
                GameBootstrap.TestMode = true;
                Application.runInBackground = true;
                AutomationInput.Isolate(nameof(HandsPlayTests));
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
                // IgnoreFocus by itself still sends pointer and keyboard events to the editor
                // when there is no focused Game View in a batch PlayMode run.
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                keys = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "HandsKeys");
                mouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "HandsMouse");
                host.TutorialStep = TutorialController.Dig;
                // The camera still settles after leaving the title. Reproject each frame and
                // point at the seam itself, rather than a half-cell below the moving horizon.
                for (int i = 0; i < 32; i++)
                {
                    Aim(mouse, host, 5.565, -.165);
                    yield return null;
                }
                var layer = GameObject.Find("Rock clues");
                var rock = GameObject.Find("Rock traces").GetComponent<MeshRenderer>();
                Capture("match");
                var at = host.CameraCtl.ScreenToWorld(host.PointerScreen);
                Assert.IsTrue(rock.enabled && rock.sharedMaterial.GetVector("_Aim").x > 0, $"Visible starter seam should brighten in place. Pointer {host.PointerScreen} world {at.x:F3},{at.y:F3} UI {host.Hud.PointerOverUi} pause {host.IsPaused} finds {w.LocalFinds.Count} visible {host.TerrainView.IsRevealed(556,-17)}");
                Assert.IsFalse(layer.GetComponent<CanvasGroup>().blocksRaycasts);
                Assert.IsNull(GameObject.Find("Rock detail"), "A fracture should light up without a tooltip");
                Assert.IsNull(GameObject.Find("Vein income"), "Aiming alone earns no money");
                for (int i = 0; i < 16; i++)
                {
                    Aim(mouse, host, 5.91, -.025);
                    yield return null;
                }
                Capture("ordinary");
                Assert.Less(rock.sharedMaterial.GetVector("_Aim").x, 0, "An adjacent ordinary face must not advertise a chain");
                Assert.Zero(w.Player.LifetimeStrikes);

                w.Upgrades.SetLevel("economy.speed", 9);
                w.Upgrades.SetLevel("player.backpack", 2);
                w.ApplyPlayerStats();
                host.SetSpeed(10);
                var p = w.Player;
                // After a starter chain the bottom of the hole is 0.86 m below
                // reach origin, beyond the 0.80 m pick. Sweep the exposed lip
                // while holding X, so each commanded face is within reach.
                Aim(mouse,host,5.565,-.165);
                InputSystem.QueueStateEvent(keys,new KeyboardState(Key.X));
                yield return null;
                float until = Time.realtimeSinceStartup + 8;
                while (p.LifetimeStrikes < 3 && Time.realtimeSinceStartup < until)
                {
                    Assert.LessOrEqual(p.PendingCount,1);
                    Aim(mouse,host,p.LifetimeStrikes < 2 ? 5.17 : 5.01,-.005);
                    yield return null;
                }
                if (p.LifetimeStrikes < 3) Capture("stalled");
                var pt = host.CameraCtl.ScreenToWorld(host.PointerScreen);
                Assert.GreaterOrEqual(p.LifetimeStrikes,3, $"X {keys.xKey.isPressed} aim {pt.x:F3},{pt.y:F3} motor {p.Motor.X:F3},{p.Motor.Y:F3} {p.Motor.Mode} fail {p.LastFailKey} phase {p.Current?.Phase} swing {p.IsSwinging} ready {p.ReadyToStrike(w)} queue {p.PendingCount} pointer over UI {host.Hud.PointerOverUi} speed {host.SpeedMultiplier}");
                Assert.AreEqual(10f,host.SpeedMultiplier);
                Assert.Less(rock.sharedMaterial.GetVector("_Aim").x, 0, "The spent fracture must stop glowing");
                InputSystem.QueueStateEvent(keys,new KeyboardState());
                yield return new WaitForSecondsRealtime(.4f);
                long n = p.LifetimeStrikes;
                yield return new WaitForSecondsRealtime(.5f);
                Assert.AreEqual(n,p.LifetimeStrikes);
                Assert.Zero(p.PendingCount);
                Aim(mouse,host,5.85,-.005);
                InputSystem.QueueStateEvent(keys,new KeyboardState(Key.X));
                until = Time.realtimeSinceStartup + 5;
                while (p.LifetimeStrikes == n && Time.realtimeSinceStartup < until) yield return null;
                Assert.Greater(p.LifetimeStrikes,n);
                host.TogglePause();
                yield return new WaitForSecondsRealtime(.2f);
                host.TogglePause();
                yield return new WaitForSecondsRealtime(.5f);
                long resumed = p.LifetimeStrikes;
                yield return new WaitForSecondsRealtime(.5f);
                Assert.AreEqual(resumed,p.LifetimeStrikes, "A held key cannot restart after pause");
                Assert.Zero(p.PendingCount);
                InputSystem.QueueStateEvent(keys,new KeyboardState());
                yield return null;
                Capture("released");
            }
            finally
            {
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keys != null && keys.added) InputSystem.RemoveDevice(keys);
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = routing;
#endif
                InputSystem.settings.backgroundBehavior = behavior;
                if (!isolated) AutomationInput.Release();
                Application.runInBackground = background;
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
