using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    /// <summary>
    /// WP7e review (independent QA): the follow view in the running scene while my miner jumps over a pit, with keys on a
    /// keyboard added for the test (InputTestFixture: never the PC's own). It records the view per frame to
    /// Logs/Overhaul_v5/after/cam2/review/playmode_jump_pit*.csv and only asserts that the scene played out (he jumped and
    /// landed on the far side); the camera numbers are judged in qa/wp7e_qa.md, not here.
    /// </summary>
    public class WP7eReviewPlayTests : InputTestFixture
    {
        private Keyboard keyboard;

        public override void Setup()
        {
            base.Setup();
            keyboard = InputSystem.AddDevice<Keyboard>();
            GameBootstrap.TestMode = true;
        }

        public override void TearDown()
        {
            GameBootstrap.TestMode = false;
            GameBootstrap.FixedStep = false;
            UiTime.FixedStep = 0f;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator JumpOverAPitRecordsTheView()
        {
            // A 1.2 m pit jumped from 0.45 m before it: most of the way down is over the far ground.
            yield return JumpOverPit(1.2, 0.45, 3, "playmode_jump_pit.csv");
        }

        [UnityTest]
        public IEnumerator JumpOverAWidePitRecordsTheView()
        {
            // A 1.6 m pit jumped from its edge: the whole way down is over the pit, the landing just past it.
            yield return JumpOverPit(1.6, 0.15, 3, "playmode_jump_pit_wide.csv");
        }

        [UnityTest]
        public IEnumerator JumpOverATightPitRecordsTheView()
        {
            // A 1.75 m pit, close to the 2 m reach of the jump: the landing is 0.1 to 0.15 m past the far edge.
            yield return JumpOverPit(1.75, 0.10, 3, "playmode_jump_pit_tight.csv");
        }

        [UnityTest]
        public IEnumerator JumpOverAWidePitAtTheClosestZoomRecordsTheView()
        {
            yield return JumpOverPit(1.6, 0.15, 0, "playmode_jump_pit_wide_z6.csv");
        }

        private IEnumerator JumpOverPit(double pitWidth, double takeOffBefore, int zoomIndex, string fileName)
        {
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 20; i++)
            {
                yield return null;
            }
            GameBootstrap host = GameBootstrap.Instance;
            Assert.IsNotNull(host, "bootstrap created");
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            AgentMotor m = w.Player.Motor;
            // Every frame is 1/60 s of game time, so the record does not depend on how fast this PC draws.
            GameBootstrap.FixedStep = true;
            // The presentation clock too (the camera runs on it): without this the editor's own frame time steps the camera.
            UiTime.FixedStep = 1f / 60f;
            cam.EdgeScrollEnabled = false;
            double startX = System.Math.Floor(cam.CampFrameMaxX) + 8.0;
            int nx;
            int ny;
            w.Player.CancelAll(w);
            Assert.IsTrue(w.FindStandNodeNear(startX, 0.5, out nx, out ny), "a place to stand right of the camp");
            m.PlaceAt(w.Nav, nx, ny);
            double pitLeft = System.Math.Floor(m.X) + 3.0;
            double pitRight = pitLeft + pitWidth;
            DebugWorldTools.Carve(w, pitLeft, -4.0, pitRight, 0.0);
            cam.ZoomIndex = zoomIndex;
            cam.Following = true;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
            }
            double groundY = m.Y;
            StringBuilder csv = new StringBuilder("frame,mode,x,footY,focusX,focusY,fallLead,lambda,pxPerM\n");
            CultureInfo inv = CultureInfo.InvariantCulture;
            double ppm = cam.PixelsPerCell * (double)WorldConstants.PixelsPerUnit;
            int frame = 0;
            Press(keyboard.dKey);
            bool jumped = false;
            bool overPitInAir = false;
            bool pressed = false;
            int landedFrames = 0;
            int spaceFrames = 0;
            for (int i = 0; i < 900 && landedFrames < 90; i++)
            {
                yield return null;
                if (!pressed && m.X >= pitLeft - takeOffBefore)
                {
                    Press(keyboard.spaceKey);
                    pressed = true;
                }
                if (pressed && spaceFrames < 3)
                {
                    spaceFrames++;
                    if (spaceFrames == 3)
                    {
                        Release(keyboard.spaceKey);
                    }
                }
                if (m.Mode == MotorMode.Jumping)
                {
                    jumped = true;
                    if (m.X > pitLeft && m.X < pitRight)
                    {
                        overPitInAir = true;
                    }
                }
                if (jumped && m.Mode != MotorMode.Jumping && m.Mode != MotorMode.Falling)
                {
                    landedFrames++;
                }
                csv.Append(frame++).Append(',').Append(m.Mode).Append(',').Append(m.X.ToString("R", inv)).Append(',').Append(m.Y.ToString("R", inv)).Append(',')
                    .Append(cam.FocusX.ToString("R", inv)).Append(',').Append(cam.FocusY.ToString("R", inv)).Append(',').Append(cam.Follow.FallLead ? 1 : 0).Append(',')
                    .Append(cam.Follow.Lambda.ToString("R", inv)).Append(',').Append(ppm.ToString("R", inv)).Append('\n');
            }
            Release(keyboard.dKey);
            yield return null;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "Overhaul_v5", "after", "cam2", "review"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, fileName), csv.ToString());
            GameBootstrap.FixedStep = false;
            UiTime.FixedStep = 0f;
            Assert.IsTrue(jumped, "Space started a jump");
            Assert.IsTrue(overPitInAir, "the jump passed over the pit");
            Assert.Greater(m.X, pitRight, "he landed on the far side");
            Assert.AreEqual(groundY, m.Y, 0.05, "at the height he left from");
        }
    }
}
