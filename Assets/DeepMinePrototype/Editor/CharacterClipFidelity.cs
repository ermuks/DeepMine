using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// Does the game show what the Animation window shows? Samples each clip on a prefab copy (AnimationClip.SampleAnimation)
    /// and poses another copy through the runtime library, then compares every joint's position and turn.
    /// Batch: -executeMethod DeepMine.EditorTools.CharacterClipFidelity.RunBatch
    /// </summary>
    public static class CharacterClipFidelity
    {
        public static void RunBatch()
        {
            StringBuilder log = new StringBuilder();
            int code = 0;
            try
            {
                Run(log);
            }
            catch (System.Exception e)
            {
                log.AppendLine("ERROR " + e);
                code = 1;
            }
            File.WriteAllText("Logs/Overhaul_v5/character_clips_fidelity.txt", log.ToString());
            EditorApplication.Exit(code);
        }

        private static void Run(StringBuilder log)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterClipTools.PrefabDir + "/Player.prefab");
            RigClipLibrary lib = RigClipLibrary.Instance;
            GameObject a = Object.Instantiate(prefab);
            GameObject b = Object.Instantiate(prefab);
            CharacterVisualRig ra = a.GetComponent<CharacterVisualRig>();
            CharacterVisualRig rb = b.GetComponent<CharacterVisualRig>();
            rb.OnPixelGrid = false;
            bool texels = CharacterVisualRig.OffsetsOnArtTexels;
            CharacterVisualRig.OffsetsOnArtTexels = false;
            for (int i = 0; i < lib.entries.Length; i++)
            {
                RigClipLibrary.Entry e = lib.entries[i];
                if (e.state == RigClipLibrary.StateLand)
                { continue; }
                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CharacterClipTools.ClipDir + "/" + e.clip);
                // The rig plays a tool's clips only while it holds that tool.
                string[] art = { null, null, "Drill", "PowerDrill", "LaserCutter", "CartoonMiningCharge", "Shovel" };
                ToolStyle[] styles = { ToolStyle.Pickaxe, ToolStyle.Pickaxe, ToolStyle.Drill, ToolStyle.PowerDrill, ToolStyle.Laser, ToolStyle.Charge, ToolStyle.Shovel };
                if (e.style > RigClipLibrary.StyleDrawnPickaxe && e.style < art.Length)
                {
                    rb.SetTool(AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DeepMinePrototype/Art/Tools/" + art[e.style] + ".png"), styles[e.style]);
                }
                else
                {
                    rb.SetTool(null, ToolStyle.Pickaxe);
                }
                float worstPos = 0f;
                float worstTurn = 0f;
                string worstAt = "";
                for (int s = 0; s <= 10; s++)
                {
                    float u = s / 10f;
                    clip.SampleAnimation(a, u * clip.length);
                    rb.ResetPose();
                    AnimState st = (AnimState)e.state;
                    rb.Pose(st, 1, u, u * e.length, u, 0.55f, e.hasTarget ? e.target : new Vector2(0.3f, 0f));
                    for (int j = 0; j < (int)RigJoint.Count; j++)
                    {
                        Transform ta = ra.Joint((RigJoint)j);
                        Transform tb = rb.Joint((RigJoint)j);
                        if (ta == null || tb == null)
                        { continue; }
                        float dp = ((Vector2)(ta.position - a.transform.position) - (Vector2)(tb.position - b.transform.position)).magnitude;
                        float dt = Mathf.Abs(Mathf.DeltaAngle(ta.eulerAngles.z, tb.eulerAngles.z));
                        if (dp > worstPos)
                        {
                            worstPos = dp;
                            worstAt = ((RigJoint)j) + " u=" + u.ToString("0.0");
                        }
                        if (dt > worstTurn)
                        {
                            worstTurn = dt;
                        }
                    }
                }
                log.AppendLine(string.Format("{0,-40} worst position {1,6:0.000} m ({2})  worst turn {3,6:0.0} deg", e.clip, worstPos, worstAt, worstTurn));
            }
            CharacterVisualRig.OffsetsOnArtTexels = texels;
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
        }
    }
}
