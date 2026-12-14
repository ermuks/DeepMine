using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// Checks the character clips against the hand-written poses they were made from (how far any part lands apart),
    /// times both on 400 rigs, and writes the clip editing scene.
    /// Batch: -executeMethod DeepMine.EditorTools.CharacterClipCheck.RunBatch
    /// </summary>
    public static class CharacterClipCheck
    {
        public const string ScenePath = "Assets/DeepMinePrototype/Scenes/CharacterClipEditing.unity";
        private const string Out = "Logs/Overhaul_v5/character_clips_check.txt";
        /// <summary>Screen pixels per rig metre at the default zoom (100 px/m, rig drawn at 1.2/1.8).</summary>
        private const float PxPerRigMetre = 100f * 1.2f / 1.8f;

        public static void RunBatch()
        {
            StringBuilder log = new StringBuilder();
            int code = 0;
            try
            {
                CharacterClipTools.BuildLibrary(log);
                CharacterClipTools.BuildController(log);
                AssetDatabase.SaveAssets();
                Compare(log);
                Bench(log);
                BuildScene(log);
            }
            catch (System.Exception e)
            {
                log.AppendLine("ERROR " + e);
                code = 1;
            }
            File.WriteAllText(Out, log.ToString());
            EditorApplication.Exit(code);
        }

        [MenuItem("Tools/Deep Mine/Character Clips/Open Editing Scene")]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath))
            {
                BuildScene(new StringBuilder());
            }
            EditorSceneManager.OpenScene(ScenePath);
        }

        private static CharacterVisualRig Make(string variant)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterClipTools.PrefabDir + "/" + variant + ".prefab");
            CharacterVisualRig r = Object.Instantiate(prefab).GetComponent<CharacterVisualRig>();
            r.OnPixelGrid = false;
            return r;
        }

        private struct Case
        {
            public AnimState State;
            public int Style;
            public bool Random;
        }

        private static void Compare(StringBuilder log)
        {
            CharacterVisualRig a = Make("Player");
            CharacterVisualRig b = Make("Player");
            bool oldTexels = CharacterVisualRig.OffsetsOnArtTexels;
            CharacterVisualRig.OffsetsOnArtTexels = false;
            Random.InitState(7);
            AnimState[] plain = { AnimState.Idle, AnimState.Walk, AnimState.Climb, AnimState.Ladder, AnimState.Fall, AnimState.Unload, AnimState.Ride };
            int[] styles = { RigClipLibrary.StyleOwnPickaxe };
            log.AppendLine("Clip vs hand-written pose: largest gap of any part (sprite bounds), screen px at default zoom");
            try
            {
                for (int si = 0; si < styles.Length; si++)
                {
                    SetTool(a, styles[si]);
                    SetTool(b, styles[si]);
                    for (int p = 0; p < plain.Length; p++)
                    {
                        Report(log, a, b, plain[p], styles[si], false);
                    }
                    Report(log, a, b, AnimState.Mine, styles[si], false);
                    Random.InitState(7 + si);
                    Report(log, a, b, AnimState.Mine, styles[si], true);
                    if (si == 0)
                    {
                        Report(log, a, b, AnimState.Build, styles[si], false);
                        Report(log, a, b, AnimState.Build, styles[si], true);
                        Report(log, a, b, AnimState.Throw, styles[si], true);
                    }
                }
            }
            finally
            {
                CharacterVisualRig.OffsetsOnArtTexels = oldTexels;
                CharacterVisualRig.BakeProcedural = false;
                Object.DestroyImmediate(a.gameObject);
                Object.DestroyImmediate(b.gameObject);
            }
        }

        private static void SetTool(CharacterVisualRig r, int style)
        {
            string file = null;
            ToolStyle ts = ToolStyle.Pickaxe;
            switch (style)
            {
                case RigClipLibrary.StyleShovel:
                    file = "Shovel.png";
                    ts = ToolStyle.Shovel;
                    break;
                case RigClipLibrary.StyleDrill:
                    file = "Drill.png";
                    ts = ToolStyle.Drill;
                    break;
                case RigClipLibrary.StylePowerDrill:
                    file = "PowerDrill.png";
                    ts = ToolStyle.PowerDrill;
                    break;
                case RigClipLibrary.StyleLaser:
                    file = "LaserCutter.png";
                    ts = ToolStyle.Laser;
                    break;
                case RigClipLibrary.StyleCharge:
                    file = "CartoonMiningCharge.png";
                    ts = ToolStyle.Charge;
                    break;
            }
            Sprite s = file != null ? AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DeepMinePrototype/Art/Tools/" + file) : null;
            r.SetTool(s, ts);
        }

        /// <summary>Poses both rigs the same way over one cycle (a: hand-written, b: clips) and logs the largest gap.</summary>
        private static void Report(StringBuilder log, CharacterVisualRig a, CharacterVisualRig b, AnimState state, int style, bool randomTargets)
        {
            float worst = 0f;
            float sum = 0f;
            int n = 0;
            float tipWorst = 0f;
            float tipSum = 0f;
            int tipN = 0;
            int runs = randomTargets ? 12 : 1;
            for (int run = 0; run < runs; run++)
            {
                Vector2 target = CharacterClipBaker.Targets[0];
                if (state == AnimState.Throw)
                {
                    float deg = Random.Range(-50f, 75f) * Mathf.Deg2Rad;
                    target = new Vector2(Mathf.Cos(deg), Mathf.Sin(deg));
                }
                else if (randomTargets)
                {
                    target = new Vector2(Random.Range(0f, 1f), Random.Range(0f, 1.9f));
                }
                a.ResetPose();
                b.ResetPose();
                for (int i = 0; i <= 60; i++)
                {
                    float u = i / 60f;
                    float time = state == AnimState.Mine || state == AnimState.Build || state == AnimState.Throw ? u : u * 3f;
                                        CharacterVisualRig.BakeProcedural = true;
                    a.Pose(state, 1, u, time, u, 0.55f, target);
                    CharacterVisualRig.BakeProcedural = false;
                    b.Pose(state, 1, u, time, u, 0.55f, target);
                    float g = Gap(a, b) * PxPerRigMetre;
                    if (i == 33 && state != AnimState.Throw)
                    {
                        // At the impact: how far the tool's tip is from where the hand-written pose put it (on the cell).
                        Vector3 ta = a.Joint(RigJoint.Pickaxe).TransformPoint(CharacterVisualRig.ToolTip) - a.transform.position;
                        Vector3 tb = b.Joint(RigJoint.Pickaxe).TransformPoint(CharacterVisualRig.ToolTip) - b.transform.position;
                        float tg = Vector3.Distance(ta, tb) * PxPerRigMetre;
                        tipWorst = Mathf.Max(tipWorst, tg);
                        tipSum += tg;
                        tipN++;
                    }
                    worst = Mathf.Max(worst, g);
                    sum += g;
                    n++;
                }
            }
            string mode = randomTargets ? "random" : "T0";
            string tip = tipN > 0 ? string.Format("  tip at impact worst {0,6:F2} mean {1,6:F2} px", tipWorst, tipSum / tipN) : "";
            log.AppendLine(string.Format("{0,-7} {1,-12} {2,-8} worst {3,6:F2} px  mean {4,6:F2} px{5}", state, StyleName(style), mode, worst, sum / n, tip));
        }

        private static string StyleName(int style)
        {
            switch (style)
            {
                case RigClipLibrary.StyleShovel:
                    return "Shovel";
                case RigClipLibrary.StyleDrill:
                    return "Drill";
                case RigClipLibrary.StylePowerDrill:
                    return "PowerDrill";
                case RigClipLibrary.StyleLaser:
                    return "Laser";
                case RigClipLibrary.StyleCharge:
                    return "Charge";
                default:
                    return "Pickaxe";
            }
        }

        private static float Gap(CharacterVisualRig a, CharacterVisualRig b)
        {
            float worst = 0f;
            Vector3 oa = a.transform.position;
            Vector3 ob = b.transform.position;
            for (int i = 0; i < a.renderers.Length; i++)
            {
                SpriteRenderer ra = a.renderers[i];
                SpriteRenderer rb = b.renderers[i];
                if (ra == null || rb == null || !ra.enabled || !rb.enabled || ra.sprite == null)
                { continue; }
                Bounds ba = ra.bounds;
                Bounds bb = rb.bounds;
                float d = Mathf.Max(Vector3.Distance(ba.min - oa, bb.min - ob), Vector3.Distance(ba.max - oa, bb.max - ob));
                worst = Mathf.Max(worst, d);
            }
            return worst;
        }

        /// <summary>400 rigs posed per frame, old hand-written path against clips, alternated to even out a noisy machine.</summary>
        private static void Bench(StringBuilder log)
        {
            const int count = 400;
            const int frames = 200;
            CharacterVisualRig[] rigs = new CharacterVisualRig[count];
            string[] variants = { "Player", "Worker_01", "Worker_02", "Worker_03", "Worker_04", "Worker_05", "Worker_06" };
            for (int i = 0; i < count; i++)
            {
                rigs[i] = Make(variants[i % variants.Length]);
                rigs[i].OnPixelGrid = true;
                SetTool(rigs[i], RigClipLibrary.StyleOwnPickaxe);
            }
            CharacterVisualRig.RigPixels = PxPerRigMetre;
            CharacterVisualRig.BodyPixels = 80.0;
            double[] total = new double[2];
            try
            {
                for (int round = 0; round < 8; round++)
                {
                    int mode = round % 2;
                    CharacterVisualRig.BakeProcedural = mode == 0;
                    for (int i = 0; i < count; i++)
                    {
                        rigs[i].ResetPose();
                    }
                    Stopwatch sw = Stopwatch.StartNew();
                    for (int f = 0; f < frames; f++)
                    {
                        float t = f / 60f;
                        for (int i = 0; i < count; i++)
                        {
                            AnimState st = (i % 4) == 0 ? AnimState.Idle : ((i % 4) == 1 ? AnimState.Walk : AnimState.Mine);
                            float swing = (t * 1.3f + i * 0.037f) % 1f;
                            rigs[i].Pose(st, (i & 1) == 0 ? 1 : -1, (t * 1.6f + i * 0.11f) % 1f, t + i, swing, 0.55f, CharacterClipBaker.Targets[i % 8] * 0.97f);
                        }
                    }
                    sw.Stop();
                    if (round >= 2)
                    {
                        total[mode] += sw.Elapsed.TotalMilliseconds;
                    }
                }
            }
            finally
            {
                CharacterVisualRig.BakeProcedural = false;
                for (int i = 0; i < count; i++)
                {
                    Object.DestroyImmediate(rigs[i].gameObject);
                }
            }
            double perOld = total[0] / (3 * frames);
            double perNew = total[1] / (3 * frames);
            log.AppendLine();
            log.AppendLine(string.Format("Bench 400 rigs (Pose only, editor, 3 rounds each after 2 warm-up): hand-written {0:F3} ms/frame, clips {1:F3} ms/frame, ratio {2:F2}", perOld, perNew, perNew / perOld));
        }

        /// <summary>The 7 characters in a row with their Animators on, for the Animation window.</summary>
        public static void BuildScene(StringBuilder log)
        {
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject camGo = new GameObject("Main Camera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 1.6f;
            cam.backgroundColor = new Color(0.16f, 0.15f, 0.17f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.transform.position = new Vector3(0f, 1f, -10f);
            string[] variants = { "Player", "Worker_01", "Worker_02", "Worker_03", "Worker_04", "Worker_05", "Worker_06" };
            for (int i = 0; i < variants.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterClipTools.PrefabDir + "/" + variants[i] + ".prefab");
                GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.position = new Vector3((i - 3) * 1.1f, 0f, 0f);
                Animator an = go.GetComponent<Animator>();
                if (an != null)
                {
                    // On in this scene only: the Animation window previews and records on it.
                    an.enabled = true;
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            log.AppendLine("scene " + ScenePath);
        }
    }
}
