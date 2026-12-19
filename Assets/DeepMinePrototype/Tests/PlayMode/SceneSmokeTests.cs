using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    /// <summary>Runs the real Main scene: bootstrap, rendering objects, Input System clicks, UI blocking.</summary>
    public class SceneSmokeTests : InputTestFixture
    {
        private Mouse mouse;

        public override void Setup()
        {
            base.Setup();
            mouse = InputSystem.AddDevice<Mouse>();
            GameBootstrap.TestMode = true;
        }

        public override void TearDown()
        {
            GameBootstrap.TestMode = false;
            base.TearDown();
        }

        private IEnumerator LoadMain()
        {
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 10; i++)
            {
                yield return null;
            }
            Assert.IsNotNull(GameBootstrap.Instance, "bootstrap created");
            Assert.IsNotNull(GameBootstrap.Instance.World, "world created");
        }

        private Vector2 ScreenOfWorld(double x, double y)
        {
            Camera cam = GameBootstrap.Instance.CameraCtl.Cam;
            Vector3 sp = cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(x, y, 0f));
            return new Vector2(sp.x, sp.y);
        }

        [UnityTest]
        public IEnumerator SceneBootsAndSimulates()
        {
            yield return LoadMain();
            GameWorld w = GameBootstrap.Instance.World;
            double t0 = w.Clock.SimTime;
            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }
            Assert.Greater(w.Clock.SimTime, t0);
            Assert.AreEqual(0, w.Crew.Count, "only the main character at start");
            Assert.AreEqual(0, w.Recruitment.Pending.Count, "no resumes before hiring is unlocked");
        }

        [UnityTest]
        public IEnumerator DefaultZoomIsTheClosestThatShowsTheWholeCamp()
        {
            // A new mine opens on the camp picture: office, terminal, the miner and the first ground to dig in one view.
            yield return LoadMain();
            CameraController c = GameBootstrap.Instance.CameraCtl;
            float frame = (float)(c.CampFrameMaxX - c.CampFrameMinX);
            Assert.Greater(frame, 9f, "the camp picture spans the office and the terminal");
            float view = ViewSize.Width / (c.PixelsPerCell * WorldConstants.PixelsPerUnit);
            Assert.GreaterOrEqual(view, frame, "the whole camp fits");
            if (c.ZoomIndex > 0)
            {
                float closer = ViewSize.Width / (c.ZoomPixelsPerCell[c.ZoomIndex - 1] * WorldConstants.PixelsPerUnit);
                Assert.Less(closer, frame, "and one step closer it would not");
            }
            Assert.AreEqual(ViewSize.Height / (2f * c.PixelsPerCell * WorldConstants.PixelsPerUnit), c.Cam.orthographicSize, 1e-4f);
            GameWorld w = GameBootstrap.Instance.World;
            Vector3 miner = c.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(w.Player.Motor.X, w.Player.Motor.Y, 0f));
            Assert.That(miner.x, Is.InRange(0f, ViewSize.Width), "the miner is in the opening view");
            Assert.That(miner.y, Is.InRange(0f, ViewSize.Height));
        }

        [UnityTest]
        public IEnumerator RightClickOnTerrainMovesWithoutDigging()
        {
            yield return LoadMain();
            var p = GameBootstrap.Instance.World.Player;
            Set(mouse.position, ScreenOfWorld(p.Motor.X + .75, -.015));
            yield return null;
            Press(mouse.rightButton);
            yield return null;
            Release(mouse.rightButton);
            yield return null;
            Assert.AreEqual(1, p.PendingCount);
            Assert.AreEqual(PlayerCommandType.Move, (p.Current ?? p.Queue[0]).Type);
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.Zero(p.SwingsExecuted);
            Assert.Zero(p.ImpactsExecuted);
        }

        [UnityTest]
        public IEnumerator LeftClickOnTerrainIsExactlyOneSwing()
        {
            yield return LoadMain();
            GameWorld w = GameBootstrap.Instance.World;
            PlayerAgent p = w.Player;
            Vector2 target = ScreenOfWorld(p.Motor.X + 0.25, -0.015);
            Set(mouse.position, target);
            yield return null;
            Press(mouse.leftButton);
            yield return null;
            Release(mouse.leftButton);
            yield return null;
            Assert.AreEqual(1, p.PendingCount, "one click, one order");
            PlayerCommand order = p.Current ?? p.Queue[0];
            Assert.AreEqual(PlayerCommandType.Mine, order.Type, "the left button strikes once");
            yield return new WaitForSecondsRealtime(3.5f);
            Assert.AreEqual(1, p.SwingsExecuted, "one click, one swing: nothing more without another click");
            Assert.AreEqual(1, p.ImpactsExecuted);
            Assert.AreEqual(0, p.PendingCount);
            Assert.Greater(p.LifetimeCellsMined, 0);
        }

        [UnityTest]
        public IEnumerator RightClickOverHudDoesNotCommandTheWorld()
        {
            yield return LoadMain();
            GameWorld w = GameBootstrap.Instance.World;
            Graphic hudPanel = null;
            foreach (Image img in Object.FindObjectsByType<Image>(FindObjectsSortMode.None))
            {
                // The miner capsule at the bottom left (it was called PlayerCard before the HUD redesign).
                if (img.gameObject.name == "Capsule")
                {
                    hudPanel = img;
                }
            }
            Assert.IsNotNull(hudPanel);
            Vector3[] corners = new Vector3[4];
            hudPanel.rectTransform.GetWorldCorners(corners);
            Vector2 centre = RectTransformUtility.WorldToScreenPoint(hudPanel.canvas.worldCamera, (corners[0] + corners[2]) * 0.5f);
            Set(mouse.position, centre);
            yield return null;
            yield return null;
            Press(mouse.rightButton);
            yield return null;
            Release(mouse.rightButton);
            yield return null;
            Assert.Zero(w.Player.PendingCount, "A move must not start beneath the HUD");
            Press(mouse.leftButton);
            yield return null;
            Release(mouse.leftButton);
            yield return new WaitForSecondsRealtime(3f);
            Assert.AreEqual(0, w.Player.SwingsExecuted);
            Assert.AreEqual(0, w.Player.PendingCount, "UI click is not forwarded to the world");
        }
    }
}
