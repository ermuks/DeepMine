using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// The character AnimationClips (Art/CharacterClips) are the source of every character motion. This keeps the rest in
    /// step with them: the runtime library (Resources/CharacterClipLibrary), the AnimatorController that lists them for the
    /// Animation window, and a (disabled) Animator on each character prefab so the clips open on it. Edits to a clip
    /// rebuild the library on import.
    /// </summary>
    public static class CharacterClipTools
    {
        public const string ClipDir = CharacterClipBaker.ClipDir;
        public const string IndexPath = ClipDir + "/clip_index.json";
        public const string ControllerPath = ClipDir + "/Character.controller";
        public const string LibraryPath = "Assets/DeepMinePrototype/Resources/CharacterClipLibrary.asset";
        public const string PrefabDir = "Assets/DeepMinePrototype/Prefabs/Characters";
        private const int SampleRate = 60;

        [Serializable]
        public sealed class IndexEntry
        {
            public string clip;
            public int state;
            public int style;
            public Vector2 target;
            public bool hasTarget;
            public bool loop;
        }

        [Serializable]
        private sealed class IndexFile
        {
            public List<IndexEntry> clips = new List<IndexEntry>();
        }

        private static readonly List<IndexEntry> pending = new List<IndexEntry>();

        /// <summary>The clip curve for a library channel on this rig.</summary>
        public static EditorCurveBinding Binding(CharacterVisualRig rig, int channel)
        {
            Transform root = rig.transform;
            switch (channel)
            {
                case RigClipLibrary.ChScaleX:
                    return EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(rig.visual, root), typeof(Transform), "m_LocalScale.x");
                case RigClipLibrary.ChScaleY:
                    return EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(rig.visual, root), typeof(Transform), "m_LocalScale.y");
                case RigClipLibrary.ChToolBehind:
                    return EditorCurveBinding.FloatCurve("", typeof(CharacterVisualRig), "toolBehindKey");
                default:
                    int k = channel - RigClipLibrary.ChJoints;
                    RigJoint j = (RigJoint)(k / 3);
                    string path = AnimationUtility.CalculateTransformPath(rig.Joint(j), root);
                    string prop = k % 3 == 0 ? "m_LocalPosition.x" : (k % 3 == 1 ? "m_LocalPosition.y" : "localEulerAnglesRaw.z");
                    return EditorCurveBinding.FloatCurve(path, typeof(Transform), prop);
            }
        }

        public static void WriteMeta(string relPath, int state, int style, Vector2 target, bool hasTarget, bool loop)
        {
            IndexEntry e = new IndexEntry();
            e.clip = relPath;
            e.state = state;
            e.style = style;
            e.target = target;
            e.hasTarget = hasTarget;
            e.loop = loop;
            pending.Add(e);
        }

        /// <summary>Where a clip lives and what it is called (no extension), from what it plays.</summary>
        public static string ClipPath(int state, int style, Vector2 target)
        {
            switch (state)
            {
                case (int)AnimState.Idle:
                    return "Stand/Stand_Idle_Breathing";
                case (int)AnimState.Unload:
                    return "Stand/Stand_HandOverLoad";
                case (int)AnimState.Ride:
                    return "Stand/Stand_RidePlatform";
                case (int)AnimState.Walk:
                    return "Move/Move_Walk";
                case (int)AnimState.Climb:
                    return "Move/Move_ClimbWall";
                case (int)AnimState.Ladder:
                    return "Move/Move_ClimbLadder_Back";
                case (int)AnimState.Fall:
                    return "Move/Move_Fall";
                case RigClipLibrary.StateLand:
                    return "Move/Move_Land_Squash";
                case (int)AnimState.Throw:
                    return "Throw/Throw_Dynamite_" + (target.y > 0f ? "Up" : "Down");
                case (int)AnimState.Build:
                    return "Build/Build_Swing_" + UpOrDown(target);
                default:
                    return "Dig/Dig_" + ToolName(style) + "_" + UpOrDown(target);
            }
        }

        /// <summary>Above the front (higher than the hips) or below it.</summary>
        private static string UpOrDown(Vector2 target)
        {
            return target.y > 0.55f ? "Up" : "Down";
        }

        private static string ToolName(int style)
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
                    return "LaserCutter";
                case RigClipLibrary.StyleCharge:
                    return "MiningCharge";
                default:
                    return "Pickaxe";
            }
        }

        /// <summary>Moves every clip to the name ClipPath gives it (same asset, edits and references kept), then rebuilds.</summary>
        [MenuItem("Tools/Deep Mine/Character Clips/Rename Clips By What They Play")]
        public static void RenameClips()
        {
            StringBuilder log = new StringBuilder();
            RenameAll(log);
            Debug.Log(log.ToString());
        }

        public static void RenameBatch()
        {
            StringBuilder log = new StringBuilder();
            int code = 0;
            try
            {
                RenameAll(log);
            }
            catch (Exception e)
            {
                log.AppendLine("ERROR " + e);
                code = 1;
            }
            File.WriteAllText("Logs/Overhaul_v5/character_clips_rename.txt", log.ToString());
            EditorApplication.Exit(code);
        }

        private static void RenameAll(StringBuilder log)
        {
            IndexFile f = ReadIndex();
            if (f == null)
            {
                log.AppendLine("no clip index");
                return;
            }
            HashSet<string> used = new HashSet<string>();
            int moved = 0;
            for (int i = 0; i < f.clips.Count; i++)
            {
                IndexEntry e = f.clips[i];
                string rel = ClipPath(e.state, e.style, e.target) + ".anim";
                if (!used.Add(rel))
                {
                    throw new Exception("two clips would share the name " + rel);
                }
                if (rel == e.clip)
                { continue; }
                string to = ClipDir + "/" + rel;
                EnsureFolder(Path.GetDirectoryName(to).Replace('\\', '/'));
                string err = AssetDatabase.MoveAsset(ClipDir + "/" + e.clip, to);
                if (!string.IsNullOrEmpty(err))
                {
                    throw new Exception("move " + e.clip + ": " + err);
                }
                log.AppendLine(e.clip + " -> " + rel);
                e.clip = rel;
                moved++;
            }
            File.WriteAllText(IndexPath, JsonUtility.ToJson(f, true));
            AssetDatabase.ImportAsset(IndexPath);
            RemoveEmptyFolders(ClipDir, log);
            BuildLibrary(log);
            BuildController(log);
            AssetDatabase.SaveAssets();
            log.AppendLine("renamed " + moved);
        }

        /// <summary>Clips the baker no longer makes (an older, larger set) are taken out with their empty folders.</summary>
        private static void RemoveUnlisted(IndexFile f, StringBuilder log)
        {
            HashSet<string> keep = new HashSet<string>();
            for (int i = 0; i < f.clips.Count; i++)
            {
                keep.Add(ClipDir + "/" + f.clips[i].clip);
            }
            string[] guids = AssetDatabase.FindAssets("t:AnimationClip", new[] { ClipDir });
            int removed = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!keep.Contains(p))
                {
                    AssetDatabase.DeleteAsset(p);
                    removed++;
                }
            }
            RemoveEmptyFolders(ClipDir, log);
            log.AppendLine("unlisted clips removed " + removed);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            { return; }
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>The old clip folders left empty by the rename.</summary>
        private static void RemoveEmptyFolders(string path, StringBuilder log)
        {
            string[] subs = AssetDatabase.GetSubFolders(path);
            for (int i = 0; i < subs.Length; i++)
            {
                RemoveEmptyFolders(subs[i], log);
                if (Directory.GetFiles(subs[i]).Length == 0 && Directory.GetDirectories(subs[i]).Length == 0)
                {
                    AssetDatabase.DeleteAsset(subs[i]);
                    log.AppendLine("empty folder removed " + subs[i]);
                }
            }
        }

        /// <summary>Sets every part's Order in Layer on the character prefabs from RigSortOrder (CharacterRig.json holds the same).</summary>
        [MenuItem("Tools/Deep Mine/Character Clips/Apply Part Sort Orders To Prefabs")]
        public static void ApplySortOrdersMenu()
        {
            StringBuilder log = new StringBuilder();
            ApplySortOrders(log);
            Debug.Log(log.ToString());
        }

        public static void ApplySortOrdersBatch()
        {
            StringBuilder log = new StringBuilder();
            int code = 0;
            try
            {
                ApplySortOrders(log);
            }
            catch (Exception e)
            {
                log.AppendLine("ERROR " + e);
                code = 1;
            }
            File.WriteAllText("Logs/Overhaul_v5/character_sort_orders.txt", log.ToString());
            EditorApplication.Exit(code);
        }

        public static void ApplySortOrders(StringBuilder log)
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir });
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject root = PrefabUtility.LoadPrefabContents(p);
                try
                {
                    if (root.GetComponent<CharacterVisualRig>() == null)
                    { continue; }
                    SpriteRenderer[] parts = root.GetComponentsInChildren<SpriteRenderer>(true);
                    int set = 0;
                    for (int k = 0; k < parts.Length; k++)
                    {
                        int order = RigSortOrder.Of(parts[k].gameObject.name);
                        if (order == int.MinValue)
                        {
                            log.AppendLine("WARN no order for " + parts[k].gameObject.name + " in " + p);
                            continue;
                        }
                        parts[k].sortingOrder = order;
                        set++;
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, p);
                    log.AppendLine(Path.GetFileNameWithoutExtension(p) + ": " + set + " parts");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }

        [MenuItem("Tools/Deep Mine/Character Clips/Rebuild Library, Controller and Prefab Animators")]
        public static void BuildMenu()
        {
            StringBuilder log = new StringBuilder();
            BuildAll(log);
            Debug.Log(log.ToString());
        }

        public static void BuildAll(StringBuilder log)
        {
            WriteIndex(log);
            BuildLibrary(log);
            BuildController(log);
            EnsurePrefabAnimators(log);
            AssetDatabase.SaveAssets();
        }

        /// <summary>The baker's clip list (file name without folder: state, tool, target) goes to clip_index.json.</summary>
        private static void WriteIndex(StringBuilder log)
        {
            if (pending.Count == 0)
            { return; }
            IndexFile f = new IndexFile();
            for (int i = 0; i < pending.Count; i++)
            {
                f.clips.Add(pending[i]);
            }
            File.WriteAllText(IndexPath, JsonUtility.ToJson(f, true));
            AssetDatabase.ImportAsset(IndexPath);
            pending.Clear();
            RemoveUnlisted(f, log);
            log.AppendLine("index " + f.clips.Count + " clips");
        }

        private static IndexFile ReadIndex()
        {
            if (!File.Exists(IndexPath))
            { return null; }
            return JsonUtility.FromJson<IndexFile>(File.ReadAllText(IndexPath));
        }

        /// <summary>Every indexed clip sampled at 60 per second into the runtime library.</summary>
        public static void BuildLibrary(StringBuilder log)
        {
            IndexFile f = ReadIndex();
            if (f == null)
            {
                log.AppendLine("no clip index");
                return;
            }
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Player.prefab");
            CharacterVisualRig rig = prefab.GetComponent<CharacterVisualRig>();
            EditorCurveBinding[] bindings = new EditorCurveBinding[RigClipLibrary.Channels];
            for (int c = 0; c < bindings.Length; c++)
            {
                bindings[c] = Binding(rig, c);
            }
            float[] rest = RestValues(rig);
            bool[] animated = new bool[RigClipLibrary.Channels];
            GameObject sampler = UnityEngine.Object.Instantiate(prefab);
            sampler.hideFlags = HideFlags.HideAndDontSave;
            CharacterVisualRig sRig = sampler.GetComponent<CharacterVisualRig>();
            Transform[] all = sampler.GetComponentsInChildren<Transform>(true);
            Vector3[] allPos = new Vector3[all.Length];
            Quaternion[] allRot = new Quaternion[all.Length];
            Vector3[] allScale = new Vector3[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                allPos[i] = all[i].localPosition;
                allRot[i] = all[i].localRotation;
                allScale[i] = all[i].localScale;
            }
            Dictionary<string, int> jointByPath = new Dictionary<string, int>();
            for (int j = 0; j < (int)RigJoint.Count; j++)
            {
                if (rig.Joint((RigJoint)j) != null)
                {
                    jointByPath[AnimationUtility.CalculateTransformPath(rig.Joint((RigJoint)j), rig.transform)] = j;
                }
            }
            List<RigClipLibrary.Entry> entries = new List<RigClipLibrary.Entry>();
            int missing = 0;
            for (int i = 0; i < f.clips.Count; i++)
            {
                IndexEntry ie = f.clips[i];
                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipDir + "/" + ie.clip);
                if (clip == null)
                {
                    missing++;
                    log.AppendLine("ERROR: clip missing " + ie.clip);
                    continue;
                }
                // Which parts the clip moves: any transform curve on a joint, by its path.
                EditorCurveBinding[] found = AnimationUtility.GetCurveBindings(clip);
                for (int b = 0; b < found.Length; b++)
                {
                    int j;
                    if (found[b].type != typeof(Transform) || !jointByPath.TryGetValue(found[b].path, out j))
                    { continue; }
                    string prop = found[b].propertyName;
                    if (prop.StartsWith("m_LocalPosition", StringComparison.Ordinal))
                    {
                        animated[RigClipLibrary.ChX((RigJoint)j)] = true;
                        animated[RigClipLibrary.ChX((RigJoint)j) + 1] = true;
                    }
                    else if (prop.StartsWith("m_LocalRotation", StringComparison.Ordinal) || prop.StartsWith("localEuler", StringComparison.Ordinal) || prop.StartsWith("m_LocalEuler", StringComparison.Ordinal))
                    {
                        animated[RigClipLibrary.ChTurn((RigJoint)j)] = true;
                    }
                }
                AnimationCurve behindCurve = AnimationUtility.GetEditorCurve(clip, bindings[RigClipLibrary.ChToolBehind]);
                float length = Mathf.Max(clip.length, 1f / SampleRate);
                int frames = ie.loop ? Mathf.Max(1, Mathf.RoundToInt(length * SampleRate)) : Mathf.Max(2, Mathf.RoundToInt(length * SampleRate) + 1);
                float[] values = new float[frames * RigClipLibrary.Channels];
                for (int k = 0; k < frames; k++)
                {
                    float t = ie.loop ? length * k / frames : length * k / (frames - 1);
                    // Played as the Animation window plays it: an axis the clip leaves out is what Unity fills in, not rest.
                    RestoreRest(all, allPos, allRot, allScale);
                    clip.SampleAnimation(sampler, t);
                    int o = k * RigClipLibrary.Channels;
                    Vector3 sc = sRig.visual.localScale;
                    values[o + RigClipLibrary.ChScaleX] = Mathf.Abs(sc.x);
                    values[o + RigClipLibrary.ChScaleY] = sc.y;
                    values[o + RigClipLibrary.ChToolBehind] = behindCurve != null ? behindCurve.Evaluate(t) : 0f;
                    for (int j = 0; j < (int)RigJoint.Count; j++)
                    {
                        Transform jt = sRig.Joint((RigJoint)j);
                        int c = RigClipLibrary.ChX((RigJoint)j);
                        if (jt == null)
                        { continue; }
                        // Positions are kept as offsets from the rest pose, so a character with other proportions moves by the same amount.
                        values[o + c] = jt.localPosition.x - rest[c];
                        values[o + c + 1] = jt.localPosition.y - rest[c + 1];
                        float turn = Mathf.DeltaAngle(0f, jt.localEulerAngles.z);
                        if (k > 0)
                        {
                            // Kept continuous from frame to frame, so the runtime lerp never takes the long way round.
                            float prev = values[o - RigClipLibrary.Channels + c + 2];
                            turn = prev + Mathf.DeltaAngle(prev, turn);
                        }
                        values[o + c + 2] = turn;
                    }
                }
                RigClipLibrary.Entry e = new RigClipLibrary.Entry();
                e.clip = ie.clip;
                e.state = ie.state;
                e.style = ie.style;
                e.target = ie.target;
                e.hasTarget = ie.hasTarget;
                e.loop = ie.loop;
                e.length = length;
                e.frames = frames;
                e.values = values;
                entries.Add(e);
            }
            UnityEngine.Object.DestroyImmediate(sampler);
            RigClipLibrary lib = AssetDatabase.LoadAssetAtPath<RigClipLibrary>(LibraryPath);
            if (lib == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath));
                lib = ScriptableObject.CreateInstance<RigClipLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            lib.entries = entries.ToArray();
            lib.animated = animated;
            EditorUtility.SetDirty(lib);
            RigClipLibrary.Reload();
            log.AppendLine("library " + entries.Count + " clips, " + missing + " missing");
        }

        private static void RestoreRest(Transform[] all, Vector3[] pos, Quaternion[] rot, Vector3[] scale)
        {
            for (int i = 0; i < all.Length; i++)
            {
                all[i].localPosition = pos[i];
                all[i].localRotation = rot[i];
                all[i].localScale = scale[i];
            }
        }

        private static float[] RestValues(CharacterVisualRig rig)
        {
            float[] r = new float[RigClipLibrary.Channels];
            r[RigClipLibrary.ChScaleX] = 1f;
            r[RigClipLibrary.ChScaleY] = 1f;
            for (int j = 0; j < (int)RigJoint.Count; j++)
            {
                Vector3 p = j < rig.restPositions.Length ? rig.restPositions[j] : Vector3.zero;
                r[RigClipLibrary.ChX((RigJoint)j)] = p.x;
                r[RigClipLibrary.ChX((RigJoint)j) + 1] = p.y;
            }
            return r;
        }

        /// <summary>One state per clip, so the Animation window offers every clip on a character. The game does not run it.</summary>
        public static void BuildController(StringBuilder log)
        {
            IndexFile f = ReadIndex();
            if (f == null)
            { return; }
            AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null)
            {
                ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            ChildAnimatorState[] old = sm.states;
            for (int i = 0; i < old.Length; i++)
            {
                sm.RemoveState(old[i].state);
            }
            int col = 0;
            for (int i = 0; i < f.clips.Count; i++)
            {
                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipDir + "/" + f.clips[i].clip);
                if (clip == null)
                { continue; }
                AnimatorState s = sm.AddState(clip.name, new Vector3(250f * (col % 6), 60f * (col / 6), 0f));
                s.motion = clip;
                if (clip.name == "Stand_Idle_Breathing")
                {
                    sm.defaultState = s;
                }
                col++;
            }
            EditorUtility.SetDirty(ctrl);
            log.AppendLine("controller " + col + " states");
        }

        /// <summary>Every character prefab carries a disabled Animator with the shared controller (editing only).</summary>
        public static void EnsurePrefabAnimators(StringBuilder log)
        {
            RuntimeAnimatorController ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir });
            int done = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject root = PrefabUtility.LoadPrefabContents(p);
                try
                {
                    if (root.GetComponent<CharacterVisualRig>() == null)
                    { continue; }
                    EnsureAnimator(root, ctrl);
                    PrefabUtility.SaveAsPrefabAsset(root, p);
                    done++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            log.AppendLine("prefab animators " + done);
        }

        public static void EnsureAnimator(GameObject root, RuntimeAnimatorController ctrl)
        {
            Animator an = root.GetComponent<Animator>();
            if (an == null)
            {
                an = root.AddComponent<Animator>();
            }
            an.runtimeAnimatorController = ctrl;
            // The game plays the clips through RigClipLibrary; the Animator is there for the Animation window.
            an.enabled = false;
        }
    }

    /// <summary>A character clip saved in the editor: the runtime library is rebuilt from the clips.</summary>
    public sealed class CharacterClipPostprocessor : AssetPostprocessor
    {
        private static bool queued;

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (queued || Application.isBatchMode)
            { return; }
            bool hit = Touches(imported) || Touches(deleted) || Touches(moved);
            if (!hit)
            { return; }
            queued = true;
            EditorApplication.delayCall += () =>
            {
                queued = false;
                StringBuilder log = new StringBuilder();
                CharacterClipTools.BuildLibrary(log);
                AssetDatabase.SaveAssets();
            };
        }

        /// <summary>After a code change the channel layout may have moved: a library built for the old one is rebuilt.</summary>
        [UnityEditor.Callbacks.DidReloadScripts]
        private static void AfterReload()
        {
            if (Application.isBatchMode)
            { return; }
            EditorApplication.delayCall += () =>
            {
                RigClipLibrary lib = AssetDatabase.LoadAssetAtPath<RigClipLibrary>(CharacterClipTools.LibraryPath);
                if (lib != null && !Outdated(lib))
                { return; }
                StringBuilder log = new StringBuilder();
                CharacterClipTools.BuildLibrary(log);
                AssetDatabase.SaveAssets();
            };
        }

        private static bool Outdated(RigClipLibrary lib)
        {
            if (lib.animated == null || lib.animated.Length != RigClipLibrary.Channels)
            { return true; }
            for (int i = 0; i < lib.entries.Length; i++)
            {
                RigClipLibrary.Entry e = lib.entries[i];
                if (e != null && e.values != null && e.values.Length != e.frames * RigClipLibrary.Channels)
                { return true; }
            }
            return false;
        }

        private static bool Touches(string[] paths)
        {
            for (int i = 0; i < paths.Length; i++)
            {
                if (paths[i].StartsWith(CharacterClipTools.ClipDir + "/", StringComparison.Ordinal) && paths[i].EndsWith(".anim", StringComparison.Ordinal))
                { return true; }
            }
            return false;
        }
    }
}
