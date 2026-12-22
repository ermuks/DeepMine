using System.Collections;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    public class RenderingTests
    {
        [UnityTest]
        public IEnumerator SpokenLineShowsBubbleOnScreen()
        {
            bool previous = GameBootstrap.TestMode;
            bool background = Application.runInBackground;
            GameBootstrap.TestMode = true;
            Application.runInBackground = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                Assert.IsFalse(host.AutosaveEnabled);
                Assert.AreNotEqual(System.IO.Path.GetFullPath(SaveSystem.DefaultDirectory),
                    System.IO.Path.GetFullPath(GameBootstrap.ActiveSaveDir));
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                host.SetSpeed(1);
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                Assert.AreEqual(StagePhase.Hub, w.StagePhase);
                Assert.Zero(w.Crew.Count);
                if (!w.TimedShifts) w.EnableTimedShifts();
                w.StartStage();
                float until = Time.realtimeSinceStartup + 30f;
                while ((host.Hud.Front.StageFading || host.Hud.Front.StageHubOpen) &&
                       Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(w.OnShift && w.StagePhase == StagePhase.Running && !w.DispatchOnly);
                Assert.IsTrue(host.Hud.ChromeVisible && host.BubblesEnabled);
                host.CameraCtl.ZoomIndex = 3;
                yield return new WaitForSecondsRealtime(1.5f);

                // Let the camera register both speakers before the first line.
                var pair = new System.Collections.Generic.List<WorkerAgent>();
                w.Dialogue.Enabled = false;
                for (int i = 0; i < 2; ++i)
                {
                    var worker = DebugWorldTools.SpawnWorker(w, w.Player.Motor.X + (i == 0 ? -1.1 : 1.1), 0);
                    w.Crew.StopWork(worker);
                    worker.Mood.hunger = 95f;
                    pair.Add(worker);
                }
                yield return null;
                yield return null;
                w.Dialogue.Enabled = true;
                Assert.IsTrue(pair[0].Visible && pair[1].Visible);
                long before = w.Dialogue.LinesSpoken;
                int start = w.Dialogue.Log.Count;
                var session = w.Dialogue.ForceSession(pair, "food");
                var folder = GameBootstrap.Arg("-dmLobbyFrames");
                if (!string.IsNullOrEmpty(folder)) System.IO.Directory.CreateDirectory(folder);
                var camera = ViewSize.Offscreen ? host.CameraCtl.Cam : null;
                var corners = new Vector3[4];
                int previousSpeaker = -1;
                for (int turn = 0; turn < 3; ++turn)
                {
                    until = Time.realtimeSinceStartup + (turn == 0 ? 6f : 20f);
                    while (w.Dialogue.Log.Count <= start + turn && Time.realtimeSinceStartup < until)
                        yield return null;
                    Assert.Greater(w.Dialogue.LinesSpoken, before + turn, "a line was spoken");
                    var line = w.Dialogue.Log[start + turn];
                    Assert.AreEqual(session.Id, line.SessionId);
                    Assert.AreEqual("food", line.Topic);
                    if (turn == 0) Assert.AreEqual("complain_hunger", line.Intent);
                    Assert.IsTrue(line.SpeakerId == pair[0].Id || line.SpeakerId == pair[1].Id);
                    Assert.AreNotEqual(previousSpeaker, line.SpeakerId, line.Text);
                    previousSpeaker = line.SpeakerId;

                    // A pooled, invisible bubble or a previous speaker's line cannot pass.
                    yield return new WaitForSecondsRealtime(.2f);
                    Canvas.ForceUpdateCanvases();
                    UnityEngine.UI.Text label = null;
                    foreach (var group in Object.FindObjectsByType<CanvasGroup>())
                    {
                        if (group.name != "Bubble" || !group.isActiveAndEnabled || group.alpha < .99f) continue;
                        var text = group.GetComponentInChildren<UnityEngine.UI.Text>();
                        if (text == null || !text.isActiveAndEnabled || text.text != line.Text) continue;
                        label = text;
                        var bubble = group.GetComponent<RectTransform>();
                        bubble.GetWorldCorners(corners);
                        foreach (var corner in corners)
                        {
                            var point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                            Assert.That(point.x, Is.InRange(0f, (float)ViewSize.Width), line.Text);
                            Assert.That(point.y, Is.InRange(0f, (float)ViewSize.Height), line.Text);
                        }
                        break;
                    }
                    Assert.IsNotNull(label, "Missing visible speech bubble for " + line.Text);
                    Assert.That(label.cachedTextGenerator.lineCount, Is.InRange(1, 2), line.Text);
                    Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + 1f, line.Text);
                    if (!string.IsNullOrEmpty(folder))
                        ViewSize.Capture(System.IO.Path.Combine(folder, $"dialogue-food-{turn + 1}.png"));
                }
                until = Time.realtimeSinceStartup + 20f;
                while (w.Dialogue.Sessions.Contains(session) && Time.realtimeSinceStartup < until)
                    yield return null;
                Assert.IsFalse(w.Dialogue.Sessions.Contains(session));
                Assert.AreEqual(3, session.Turn, "Food talk ends after the answer");
            }
            finally
            {
                GameBootstrap.TestMode = previous;
                Application.runInBackground = background;
            }
        }

        [UnityTest]
        public IEnumerator LitSpritesAndLightsAreActive()
        {
            GameBootstrap.TestMode = true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 20; i++)
            {
                yield return null;
            }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("pipeline: " + (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "null"));
            Light2D[] lights = Object.FindObjectsByType<Light2D>(FindObjectsSortMode.None);
            int globals = 0;
            foreach (Light2D l in lights)
            {
                if (l.lightType == Light2D.LightType.Global && l.isActiveAndEnabled)
                {
                    globals++;
                }
                sb.AppendLine("light " + l.name + " type=" + l.lightType + " int=" + l.intensity + " active=" + l.isActiveAndEnabled + " layers=" + (l.targetSortingLayers != null ? l.targetSortingLayers.Length : -1));
            }
            int lit = 0;
            int unlit = 0;
            foreach (SpriteRenderer sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                string shader = sr.sharedMaterial != null ? sr.sharedMaterial.shader.name : "none";
                if (shader.Contains("Lit") && !shader.Contains("Unlit"))
                {
                    lit++;
                }
                else
                {
                    unlit++;
                    if (unlit < 6)
                    {
                        sb.AppendLine("non-lit sprite: " + sr.name + " shader=" + shader);
                    }
                }
            }
            sb.AppendLine("lit=" + lit + " other=" + unlit);
            GameWorld w = GameBootstrap.Instance.World;
            DebugWorldTools.Carve(w, 2.0, -6.0, 8.0, -2.0);
            GameBootstrap.Instance.CameraCtl.LookAt(5.0, -3.0);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }
            foreach (SpriteRenderer sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (sr.name.StartsWith("Chunk"))
                {
                    sb.AppendLine("chunk renderer material: " + (sr.sharedMaterial != null ? sr.sharedMaterial.name + " / " + sr.sharedMaterial.shader.name : "null"));
                    break;
                }
            }
            foreach (MeshRenderer mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                sb.AppendLine("mesh renderer: " + mr.name + " enabled=" + mr.enabled + " mat=" + (mr.sharedMaterial != null ? mr.sharedMaterial.shader.name : "null") + " bounds=" + mr.bounds);
            }
            Camera cam = GameBootstrap.Instance.CameraCtl.Cam;
            RenderTexture rt = new RenderTexture(960, 640, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(960, 640, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, 960, 640), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            System.IO.File.WriteAllBytes("Logs/render_diag.png", tex.EncodeToPNG());
            Color c = tex.GetPixel(480, 320);
            sb.AppendLine("centre pixel (mined area) " + c);
            Debug.Log("[DeepMine][RenderDiag]\n" + sb);
            GameBootstrap.TestMode = false;
            Assert.AreEqual(1, globals, "exactly one active global 2D light");
            Assert.Greater(lit, 0);
        }
    }
}
