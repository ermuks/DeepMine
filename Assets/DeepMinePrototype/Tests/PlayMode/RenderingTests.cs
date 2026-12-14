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
            GameBootstrap.TestMode = true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 10; i++)
            {
                yield return null;
            }
            GameWorld w = GameBootstrap.Instance.World;
            // The test window is small (480 px high): one zoom step out so the space above the heads is on screen.
            GameBootstrap.Instance.CameraCtl.ZoomIndex = 3;
            // The mine opens on the camp picture; at this closer zoom the camera follows the miner. Let it get there.
            yield return new WaitForSecondsRealtime(1.5f);
            System.Collections.Generic.List<WorkerAgent> g = new System.Collections.Generic.List<WorkerAgent>();
            for (int i = 0; i < 2; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, w.Player.Motor.X + 0.2 + i * 0.5, 0.0);
                w.Crew.StopWork(a);
                a.Mood.hunger = 95f;
                g.Add(a);
            }
            yield return null;
            yield return null;
            long before = w.Dialogue.LinesSpoken;
            w.Dialogue.ForceSession(g, "food");
            float until = Time.realtimeSinceStartup + 6f;
            while (w.Dialogue.LinesSpoken == before && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
            yield return null;
            Assert.Greater(w.Dialogue.LinesSpoken, before, "a line was spoken");
            RectTransform bubble = null;
            foreach (RectTransform rt in Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None))
            {
                if (rt.name == "Bubble" && rt.gameObject.activeInHierarchy)
                {
                    bubble = rt;
                }
            }
            GameBootstrap.TestMode = false;
            Assert.IsNotNull(bubble, "speech bubble is active");
            Vector3[] corners = new Vector3[4];
            bubble.GetWorldCorners(corners);
            Assert.That(corners[0].x, Is.InRange(0f, Screen.width), "bubble inside the screen");
            Assert.That(corners[0].y, Is.InRange(0f, Screen.height), "bubble inside the screen");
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
