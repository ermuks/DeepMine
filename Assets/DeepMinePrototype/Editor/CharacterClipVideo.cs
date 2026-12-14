using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// Short showcase frames: the 7 characters side by side playing the same clips, one state after another.
    /// Batch (with graphics): -executeMethod DeepMine.EditorTools.CharacterClipVideo.RunBatch -clipVideoOut dir
    /// </summary>
    public static class CharacterClipVideo
    {
        private const int Width = 1920;
        private const int Height = 600;
        private const int Fps = 30;

        private struct Shot
        {
            public string Label;
            public AnimState State;
            public int Style;
            public float Seconds;
            public float SwingSeconds;
            public Vector2 Target;

            public Shot(string label, AnimState state, int style, float seconds, float swingSeconds, Vector2 target)
            {
                Label = label;
                State = state;
                Style = style;
                Seconds = seconds;
                SwingSeconds = swingSeconds;
                Target = target;
            }
        }

        public static void RunBatch()
        {
            string dir = null;
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-clipVideoOut")
                {
                    dir = args[i + 1];
                }
            }
            int code = 0;
            try
            {
                Capture(dir);
            }
            catch (System.Exception e)
            {
                Debug.LogError(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        private static void Capture(string dir)
        {
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject camGo = new GameObject("Cam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 2.1f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.17f, 0.16f, 0.19f);
            camGo.transform.position = new Vector3(0.4f, 1.85f, -10f);
            GameObject lightGo = new GameObject("Light");
            Light2D light = lightGo.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.transform.position = new Vector3(0f, -0.12f, 1f);
            floor.transform.localScale = new Vector3(20f, 0.24f, 1f);
            Material fm = new Material(Shader.Find("Sprites/Default"));
            fm.color = new Color(0.32f, 0.26f, 0.22f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = fm;
            GameObject labelGo = new GameObject("Label");
            TextMesh label = labelGo.AddComponent<TextMesh>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelGo.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.fontSize = 64;
            label.characterSize = 0.04f;
            label.anchor = TextAnchor.UpperLeft;
            label.color = new Color(0.95f, 0.92f, 0.85f);
            labelGo.transform.position = new Vector3(0.4f - 6.5f, 3.85f, 0f);
            string[] variants = { "Player", "Worker_01", "Worker_02", "Worker_03", "Worker_04", "Worker_05", "Worker_06" };
            CharacterVisualRig[] rigs = new CharacterVisualRig[variants.Length];
            for (int i = 0; i < variants.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterClipTools.PrefabDir + "/" + variants[i] + ".prefab");
                rigs[i] = Object.Instantiate(prefab).GetComponent<CharacterVisualRig>();
                rigs[i].transform.position = new Vector3((i - 3) * 1.75f, 0f, 0f);
                rigs[i].OnPixelGrid = false;
                rigs[i].ResetPose();
            }
            Vector2 low = new Vector2(0.335f, -0.005f);
            Shot[] shots =
            {
                new Shot("Idle", AnimState.Idle, RigClipLibrary.StyleOwnPickaxe, 1.5f, 0f, Vector2.zero),
                new Shot("Walk", AnimState.Walk, RigClipLibrary.StyleOwnPickaxe, 1.6f, 0f, Vector2.zero),
                new Shot("Mine - Pickaxe", AnimState.Mine, RigClipLibrary.StyleOwnPickaxe, 2.1f, 0.7f, low),
                new Shot("Mine - Pickaxe (high)", AnimState.Mine, RigClipLibrary.StyleOwnPickaxe, 1.4f, 0.7f, new Vector2(0.6f, 1.2f)),
                new Shot("Climb", AnimState.Climb, RigClipLibrary.StyleOwnPickaxe, 1.2f, 0f, Vector2.zero),
                new Shot("Ladder", AnimState.Ladder, RigClipLibrary.StyleOwnPickaxe, 1.2f, 0f, Vector2.zero),
                new Shot("Throw", AnimState.Throw, RigClipLibrary.StyleOwnPickaxe, 1.0f, 0.964f, new Vector2(0.8f, 0.6f)),
                new Shot("Fall", AnimState.Fall, RigClipLibrary.StyleOwnPickaxe, 0.8f, 0f, Vector2.zero),
                new Shot("Land + Idle", AnimState.Idle, RigClipLibrary.StyleOwnPickaxe, 1.0f, 0f, Vector2.zero)
            };
            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            Texture2D tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            float time = 0f;
            float cycle = 0f;
            int frame = 0;
            for (int s = 0; s < shots.Length; s++)
            {
                Shot sh = shots[s];
                label.text = sh.Label + "   (same clips, 7 characters)";
                for (int i = 0; i < rigs.Length; i++)
                {
                    SetTool(rigs[i], sh.Style);
                }
                int n = Mathf.RoundToInt(sh.Seconds * Fps);
                for (int f = 0; f < n; f++)
                {
                    float local = f / (float)Fps;
                    float swing = sh.SwingSeconds > 0f ? (local % sh.SwingSeconds) / sh.SwingSeconds : 0f;
                    if (sh.State == AnimState.Throw)
                    {
                        swing = Mathf.Clamp01(local / sh.SwingSeconds);
                    }
                    float stride = sh.State == AnimState.Ladder ? 0.4f : (sh.State == AnimState.Climb ? 0.5f : 0.8f);
                    if (sh.State == AnimState.Walk || sh.State == AnimState.Climb || sh.State == AnimState.Ladder)
                    {
                        cycle = (cycle + 1f / Fps / stride) % 1f;
                    }
                    for (int i = 0; i < rigs.Length; i++)
                    {
                        rigs[i].Pose(sh.State, 1, cycle, time, swing, 0.55f, sh.Target);
                    }
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, "f_" + frame.ToString("00000") + ".png"), tex.EncodeToPNG());
                    frame++;
                    time += 1f / Fps;
                }
            }
            Debug.Log("CharacterClipVideo frames " + frame);
        }

        private static void SetTool(CharacterVisualRig r, int style)
        {
            switch (style)
            {
                default:
                    r.SetTool(null, ToolStyle.Pickaxe);
                    break;
            }
        }
    }
}
