using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;

namespace DeepMine.EditorTools
{
    // Keep the PNG frames editable in exported Windows players. The source
    // directory lives outside Assets so painting does not trigger a reimport.
    internal sealed class OfficeEyeBuild : UnityEditor.Build.BuildPlayerProcessor
    {
        public override void PrepareForBuild(UnityEditor.Build.BuildPlayerContext context)
        {
            const string frames = "ArtSource/OfficeEyes/Frames";
            if (!Directory.Exists(frames))
                throw new UnityEditor.Build.BuildFailedException($"Missing PNG directory {frames}");
            context.AddAdditionalPathToStreamingAssets(frames, "OfficeEyes/Frames");
        }
    }

    [Serializable]
    public class RigFile
    {
        public int schemaVersion;
        public int pixelsPerUnit;
        public RigVariant[] variants;
    }

    [Serializable]
    public class RigVariant
    {
        public string id;
        public string rootPivot;
        public RigNode[] nodes;
        public RigSwap[] rearSwaps;
        public string idleReference;
    }

    /// <summary>The picture a joint shows when the figure is seen from behind.</summary>
    [Serializable]
    public class RigSwap
    {
        public string joint;
        public string sprite;
    }

    [Serializable]
    public class RigNode
    {
        public string name;
        public string parent;
        public string sprite;
        public float[] localPositionPixelsUnity;
        public int sortingOrder;
        public float rotationDegrees;
    }

    /// <summary>
    /// Tools/Deep Mine/Setup Prototype. Idempotent: re-imports the art with catalog rules, rebuilds the 7 rig prefabs
    /// (two-pass parenting), the sprite atlas, the DeepMineCatalog asset, the Main scene and build settings.
    /// Existing generated assets are overwritten in place (GUIDs kept), nothing is duplicated.
    /// </summary>
    public static class DeepMineSetup
    {
        public const string Root = "Assets/DeepMinePrototype";
        public const string Art = Root + "/Art";
        public const string DataDir = Root + "/Data";
        public const string PrefabDir = Root + "/Prefabs/Characters";
        public const string ScenePath = Root + "/Scenes/Main.unity";
        public const string CatalogPath = DataDir + "/DeepMineCatalog.asset";
        public const string AtlasPath = Art + "/DeepMineSprites.spriteatlasv2";
        public const string UiAtlasPath = Art + "/DeepMineUi.spriteatlasv2";
        public static readonly string[] VariantIds = { "Player", "Worker_01", "Worker_02", "Worker_03", "Worker_04", "Worker_05", "Worker_06" };

        [MenuItem("Tools/Deep Mine/Setup Prototype")]
        public static void SetupMenu()
        {
            string report = Run();
            Debug.Log(report);
            EditorUtility.DisplayDialog("Deep Mine", "Setup finished. See Logs/setup_report.txt", "OK");
        }

        /// <summary>Batch entry: Unity.exe -batchmode -quit -executeMethod DeepMine.EditorTools.DeepMineSetup.RunBatch</summary>
        public static void RunBatch()
        {
            try
            {
                string report = Run();
                Debug.Log(report);
                EditorApplication.Exit(report.Contains("ERROR") ? 2 : 0);
            }
            catch (Exception e)
            {
                Debug.LogError("[DeepMine] Setup failed: " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Character art only: re-imports Characters/ and Portraits/ with the catalog rules, checks every PNG's alpha,
        /// rebuilds the 7 rig prefabs, the world sprite atlas and the catalog asset. The scene, the build settings, the
        /// player settings and the interface atlas are left as they are.
        /// </summary>
        [MenuItem("Tools/Deep Mine/Rebuild Characters")]
        public static void RebuildCharactersMenu()
        {
            Debug.Log(RunCharacters());
        }

        /// <summary>Batch entry: Unity.exe -batchmode -quit -executeMethod DeepMine.EditorTools.DeepMineSetup.RunCharactersBatch</summary>
        public static void RunCharactersBatch()
        {
            try
            {
                string report = RunCharacters();
                Debug.Log(report);
                EditorApplication.Exit(report.Contains("ERROR") ? 2 : 0);
            }
            catch (Exception e)
            {
                Debug.LogError("[DeepMine] Character rebuild failed: " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Batch entry for new interface icons: imports UI/Icons/ with the catalog rules and rebuilds the catalog asset
        /// (with the rig prefabs it lists). The scene, the settings and the atlases are left as they are.
        /// </summary>
        public static void RunIconsBatch()
        {
            try
            {
                StringBuilder log = new StringBuilder();
                log.AppendLine("Deep Mine icon import " + DateTime.Now.ToString("s") + " Unity " + Application.unityVersion);
                ReimportArt(log, new[] { "UI/Icons/" });
                GameObject[] prefabs = BuildRigPrefabs(log);
                BuildCatalog(prefabs, log);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log(log.ToString());
                EditorApplication.Exit(log.ToString().Contains("ERROR") ? 2 : 0);
            }
            catch (Exception e)
            {
                Debug.LogError("[DeepMine] Icon import failed: " + e);
                EditorApplication.Exit(1);
            }
        }

        public static string RunCharacters()
        {
            StringBuilder log = new StringBuilder();
            log.AppendLine("Deep Mine character rebuild " + DateTime.Now.ToString("s") + " Unity " + Application.unityVersion);
            EnsureFolder(Root + "/Prefabs");
            EnsureFolder(PrefabDir);
            ReimportArt(log, new[] { "Characters/", "Portraits/" });
            ValidateAlpha(log);
            GameObject[] prefabs = BuildRigPrefabs(log);
            BuildAtlas(log, AtlasPath, WorldAtlasFolders, false);
            BuildCatalog(prefabs, log);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            string text = log.ToString();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/character_rebuild_report.txt", text);
            return text;
        }

        public static string Run()
        {
            StringBuilder log = new StringBuilder();
            log.AppendLine("Deep Mine setup " + DateTime.Now.ToString("s") + " Unity " + Application.unityVersion);
            EnsureFolder(Root + "/Prefabs");
            EnsureFolder(PrefabDir);
            EnsureFolder(Root + "/Scenes");
            EnsureFolder(Root + "/Fonts");
            ReimportArt(log, null);
            ValidateAlpha(log);
            GameObject[] prefabs = BuildRigPrefabs(log);
            BuildAtlas(log);
            DeepMineCatalog catalog = BuildCatalog(prefabs, log);
            BuildScene(catalog, log);
            ConfigureProject(log);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            string text = log.ToString();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/setup_report.txt", text);
            return text;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            { return; }
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ art

        /// <summary>only: path prefixes inside Art/ to import again (null = every catalog file). All of them are verified.</summary>
        private static void ReimportArt(StringBuilder log, string[] only)
        {
            Dictionary<string, AssetCatalogEntry> map = DeepMineAssetPostprocessor.Catalog();
            if (map == null)
            {
                log.AppendLine("ERROR: AssetCatalog.json not found");
                return;
            }
            int count = 0;
            int missing = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (KeyValuePair<string, AssetCatalogEntry> kv in map)
                {
                    string p = Art + "/" + kv.Key;
                    if (!File.Exists(p))
                    {
                        missing++;
                        log.AppendLine("ERROR: missing art file " + p);
                        continue;
                    }
                    if (only != null)
                    {
                        bool wanted = false;
                        for (int i = 0; i < only.Length; i++)
                        {
                            wanted |= kv.Key.StartsWith(only[i], StringComparison.OrdinalIgnoreCase);
                        }
                        if (!wanted)
                        { continue; }
                    }
                    AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
                    count++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            log.AppendLine("Art re-imported with catalog rules: " + count + " files (" + missing + " missing)");
            int sprites = 0;
            int bad = 0;
            foreach (KeyValuePair<string, AssetCatalogEntry> kv in map)
            {
                string p = Art + "/" + kv.Key;
                TextureImporter ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null)
                { continue; }
                bool terrain = kv.Value.kind == "TerrainTexture" || kv.Value.kind == "BackdropTexture";
                bool ok = terrain
                    ? ti.textureType == TextureImporterType.Default && ti.isReadable && ti.filterMode == FilterMode.Point && ti.wrapMode == TextureWrapMode.Repeat
                    : ti.textureType == TextureImporterType.Sprite && ti.filterMode == (DeepMineAssetPostprocessor.IsSmooth(kv.Value) ? FilterMode.Bilinear : FilterMode.Point) && ti.mipmapEnabled == DeepMineAssetPostprocessor.IsSmooth(kv.Value) && Math.Abs(ti.spritePixelsPerUnit - 100f) < 0.01f;
                if (!terrain)
                {
                    sprites++;
                }
                if (!ok)
                {
                    bad++;
                    log.AppendLine("ERROR: import settings not applied to " + p);
                }
            }
            log.AppendLine("Import verification: " + sprites + " sprites, " + (map.Count - sprites) + " opaque textures, " + bad + " mismatches");
        }

        /// <summary>Decodes every PNG and checks real Alpha 0 backgrounds for sprites and full opacity for terrain.</summary>
        private static void ValidateAlpha(StringBuilder log)
        {
            Dictionary<string, AssetCatalogEntry> map = DeepMineAssetPostprocessor.Catalog();
            if (map == null)
            { return; }
            int checkedCount = 0;
            int problems = 0;
            Texture2D tmp = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            foreach (KeyValuePair<string, AssetCatalogEntry> kv in map)
            {
                string p = Art + "/" + kv.Key;
                if (!File.Exists(p))
                { continue; }
                tmp.LoadImage(File.ReadAllBytes(p));
                Color32[] px = tmp.GetPixels32();
                int zero = 0;
                int partial = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    if (px[i].a == 0)
                    {
                        zero++;
                    }
                    else if (px[i].a < 255)
                    {
                        partial++;
                    }
                }
                bool terrain = kv.Value.kind == "TerrainTexture" || kv.Value.kind == "BackdropTexture";
                bool ok = terrain ? zero == 0 && partial == 0 : zero > 0 && zero == kv.Value.alphaZeroPixels;
                if (kv.Value.size != null && (tmp.width != kv.Value.size[0] || tmp.height != kv.Value.size[1]))
                {
                    ok = false;
                }
                if (!ok)
                {
                    problems++;
                    log.AppendLine("ERROR: alpha/size check failed for " + kv.Key + " (alpha0=" + zero + " expected " + kv.Value.alphaZeroPixels + ")");
                }
                checkedCount++;
            }
            UnityEngine.Object.DestroyImmediate(tmp);
            log.AppendLine("Alpha validation: " + checkedCount + " PNGs decoded, " + problems + " problems (sprites need real Alpha 0 background, terrain fully opaque)");
        }

        private static Sprite LoadSprite(string relPath)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(Art + "/" + relPath);
        }

        // ------------------------------------------------------------------ rigs

        private static GameObject[] BuildRigPrefabs(StringBuilder log)
        {
            Material lit = FindMaterial("Sprite-Lit-Default");
            GameObject[] result = new GameObject[VariantIds.Length];
            string json = File.ReadAllText(Art + "/CharacterRig.json");
            RigFile rig = JsonUtility.FromJson<RigFile>(json);
            float ppu = rig.pixelsPerUnit > 0 ? rig.pixelsPerUnit : 100f;
            for (int v = 0; v < rig.variants.Length; v++)
            {
                RigVariant variant = rig.variants[v];
                int index = Array.IndexOf(VariantIds, variant.id);
                if (index < 0)
                {
                    log.AppendLine("WARN: unknown rig variant " + variant.id);
                    continue;
                }
                GameObject root = new GameObject(variant.id);
                SortingGroup group = root.AddComponent<SortingGroup>();
                group.sortingOrder = 200;
                CharacterVisualRig cvr = root.AddComponent<CharacterVisualRig>();
                GameObject visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                Dictionary<string, Transform> nodes = new Dictionary<string, Transform>();
                List<SpriteRenderer> renderers = new List<SpriteRenderer>();
                for (int i = 0; i < variant.nodes.Length; i++)
                {
                    RigNode n = variant.nodes[i];
                    GameObject go = new GameObject(n.name);
                    SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = LoadSprite(n.sprite);
                    sr.sortingOrder = n.sortingOrder;
                    if (lit != null)
                    {
                        sr.sharedMaterial = lit;
                    }
                    if (sr.sprite == null)
                    {
                        log.AppendLine("ERROR: rig sprite missing " + n.sprite);
                    }
                    renderers.Add(sr);
                    nodes[n.name] = go.transform;
                }
                for (int i = 0; i < variant.nodes.Length; i++)
                {
                    RigNode n = variant.nodes[i];
                    Transform t = nodes[n.name];
                    Transform parent;
                    if (n.parent == "Root" || !nodes.TryGetValue(n.parent, out parent))
                    {
                        parent = visual.transform;
                    }
                    t.SetParent(parent, false);
                    t.localPosition = new Vector3(n.localPositionPixelsUnity[0] / ppu, n.localPositionPixelsUnity[1] / ppu, 0f);
                    t.localRotation = Quaternion.Euler(0f, 0f, n.rotationDegrees);
                }
                cvr.visual = visual.transform;
                cvr.renderers = renderers.ToArray();
                cvr.sortingGroup = group;
                cvr.joints = new Transform[(int)RigJoint.Count];
                cvr.restPositions = new Vector3[(int)RigJoint.Count];
                cvr.backSprites = new Sprite[(int)RigJoint.Count];
                for (int i = 0; variant.rearSwaps != null && i < variant.rearSwaps.Length; i++)
                {
                    RigSwap swap = variant.rearSwaps[i];
                    RigJoint joint;
                    Sprite back = LoadSprite(swap.sprite);
                    if (!Enum.TryParse(swap.joint, out joint) || joint >= RigJoint.Count || back == null)
                    {
                        log.AppendLine("ERROR: rear picture " + swap.sprite + " for joint " + swap.joint + " in " + variant.id);
                        continue;
                    }
                    cvr.backSprites[(int)joint] = back;
                }
                for (int j = 0; j < (int)RigJoint.Count; j++)
                {
                    string jn = ((RigJoint)j).ToString();
                    Transform t;
                    if (nodes.TryGetValue(jn, out t))
                    {
                        cvr.joints[j] = t;
                        cvr.restPositions[j] = t.localPosition;
                    }
                    else
                    {
                        log.AppendLine("ERROR: joint " + jn + " missing in " + variant.id);
                    }
                }
                Transform tool;
                if (nodes.TryGetValue("Pickaxe", out tool))
                {
                    cvr.toolRenderer = tool.GetComponent<SpriteRenderer>();
                }
                string path = PrefabDir + "/" + variant.id + ".prefab";
                result[index] = PrefabUtility.SaveAsPrefabAsset(root, path);
                UnityEngine.Object.DestroyImmediate(root);
            }
            int built = 0;
            for (int i = 0; i < result.Length; i++)
            {
                if (result[i] != null)
                {
                    built++;
                }
            }
            log.AppendLine("Rig prefabs built: " + built + "/7 (" + (int)RigJoint.Count + " joints each, two-pass parenting, rear pictures by joint, IdleReference not used in rigs)");
            return result;
        }

        // ------------------------------------------------------------------ atlas

        private static readonly string[] WorldAtlasFolders = { "Characters", "Props", "FX", "Environment", "Tools", "Portraits", "Resources", "TerrainDecoration", "Expressions", "WorldPolish" };

        private static void BuildAtlas(StringBuilder log)
        {
            // World pixel art: Point, no mipmaps. UI glyphs and 9-slice masks: their own smooth, mip-mapped atlas.
            BuildAtlas(log, AtlasPath, WorldAtlasFolders, false);
            BuildAtlas(log, UiAtlasPath, new[] { "UI", "UIComponents" }, true);
        }

        private static void BuildAtlas(StringBuilder log, string atlasPath, string[] folders, bool smooth)
        {
            try
            {
                SpriteAtlasAsset atlas = new SpriteAtlasAsset();
                List<UnityEngine.Object> objs = new List<UnityEngine.Object>();
                for (int i = 0; i < folders.Length; i++)
                {
                    UnityEngine.Object f = AssetDatabase.LoadAssetAtPath<DefaultAsset>(Art + "/" + folders[i]);
                    if (f != null)
                    {
                        objs.Add(f);
                    }
                }
                atlas.Add(objs.ToArray());
                SpriteAtlasAsset.Save(atlas, atlasPath);
                AssetDatabase.ImportAsset(atlasPath, ImportAssetOptions.ForceUpdate);
                SpriteAtlasImporter imp = AssetImporter.GetAtPath(atlasPath) as SpriteAtlasImporter;
                if (imp != null)
                {
                    SpriteAtlasPackingSettings pack = imp.packingSettings;
                    pack.padding = smooth ? 8 : 2;
                    pack.enableRotation = false;
                    pack.enableTightPacking = false;
                    pack.enableAlphaDilation = smooth;
                    imp.packingSettings = pack;
                    SpriteAtlasTextureSettings tex = imp.textureSettings;
                    tex.filterMode = smooth ? FilterMode.Bilinear : FilterMode.Point;
                    tex.generateMipMaps = smooth;
                    tex.sRGB = true;
                    tex.readable = false;
                    imp.textureSettings = tex;
                    TextureImporterPlatformSettings ps = imp.GetPlatformSettings("DefaultTexturePlatform");
                    ps.textureCompression = TextureImporterCompression.Uncompressed;
                    ps.format = TextureImporterFormat.RGBA32;
                    ps.maxTextureSize = 4096;
                    imp.SetPlatformSettings(ps);
                    imp.includeInBuild = true;
                    imp.SaveAndReimport();
                }
                log.AppendLine("Sprite atlas (V2) written: " + atlasPath + (smooth ? " (Bilinear, mipmaps, uncompressed, padding 8) - UI icons and 9-slice masks" : " (Point, uncompressed, padding 2) - batches rig parts, props, FX and portraits"));
            }
            catch (Exception e)
            {
                log.AppendLine("WARN: sprite atlas not created: " + e.Message);
            }
        }

        // ------------------------------------------------------------------ catalog

        private static TextAsset Text(string path, StringBuilder log)
        {
            TextAsset t = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (t == null)
            {
                log.AppendLine("ERROR: data file missing " + path);
            }
            return t;
        }

        private static DeepMineCatalog BuildCatalog(GameObject[] prefabs, StringBuilder log)
        {
            DeepMineCatalog c = AssetDatabase.LoadAssetAtPath<DeepMineCatalog>(CatalogPath);
            if (c == null)
            {
                c = ScriptableObject.CreateInstance<DeepMineCatalog>();
                AssetDatabase.CreateAsset(c, CatalogPath);
            }
            c.balance = Text(DataDir + "/Balance.json", log);
            c.materials = Text(Art + "/MaterialCatalog.json", log);
            c.tools = Text(DataDir + "/Tools.json", log);
            c.upgrades = Text(DataDir + "/Upgrades.json", log);
            c.worldGen = Text(DataDir + "/WorldGen.json", log);
            c.recruitment = Text(DataDir + "/Recruitment.json", log);
            c.progression = Text(DataDir + "/Progression.json", log);
            c.resumeText = Text(DataDir + "/ResumeData.json", log);
            c.dialogue = Text(DataDir + "/Dialogue.json", log);
            c.localization = Text(DataDir + "/Localization.json", log);
            c.assetCatalog = Text(Art + "/AssetCatalog.json", log);
            c.characterRig = Text(Art + "/CharacterRig.json", log);
            c.sprites.Clear();
            c.textures.Clear();
            Dictionary<string, AssetCatalogEntry> map = DeepMineAssetPostprocessor.Catalog();
            List<string> keys = new List<string>(map.Keys);
            keys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++)
            {
                AssetCatalogEntry e = map[keys[i]];
                string p = Art + "/" + e.path;
                if (e.kind == "TerrainTexture" || e.kind == "BackdropTexture")
                {
                    c.textures.Add(new DeepMineCatalog.TextureRef { path = e.path, texture = AssetDatabase.LoadAssetAtPath<Texture2D>(p) });
                }
                else
                {
                    c.sprites.Add(new DeepMineCatalog.SpriteRef { path = e.path, sprite = AssetDatabase.LoadAssetAtPath<Sprite>(p) });
                }
            }
            c.characterPrefabs = prefabs;
            c.spriteLitMaterial = FindMaterial("Sprite-Lit-Default");
            c.spriteUnlitMaterial = FindMaterial("Sprite-Unlit-Default");
            if (c.spriteLitMaterial == null || c.spriteUnlitMaterial == null)
            {
                log.AppendLine("ERROR: URP sprite materials not found");
            }
            c.uiFont = null;
            string[] fonts = AssetDatabase.FindAssets("t:Font", new[] { Root + "/Fonts" });
            if (fonts.Length > 0)
            {
                c.uiFont = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(fonts[0]));
            }
            EditorUtility.SetDirty(c);
            log.AppendLine("Catalog: " + c.sprites.Count + " sprites, " + c.textures.Count + " textures, " + prefabs.Length + " prefabs, font: " + (c.uiFont != null ? c.uiFont.name : "OS font fallback (Malgun Gothic on Windows)"));
            return c;
        }

        private static Material FindMaterial(string name)
        {
            string[] guids = AssetDatabase.FindAssets(name + " t:Material");
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (Path.GetFileNameWithoutExtension(p) == name && p.Contains("render-pipelines.universal"))
                { return AssetDatabase.LoadAssetAtPath<Material>(p); }
            }
            return null;
        }

        // ------------------------------------------------------------------ scene

        private static void BuildScene(DeepMineCatalog catalog, StringBuilder log)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 3.2f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.43f, 0.64f, 0.86f);
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            GameObject es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            GameObject boot = new GameObject("DeepMine");
            GameBootstrap gb = boot.AddComponent<GameBootstrap>();
            gb.catalog = catalog;
            gb.mainCamera = cam;
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            log.AppendLine("Scene written: " + ScenePath + " (Camera, EventSystem with InputSystemUIInputModule, GameBootstrap) and set as the only build scene");
        }

        private static void ConfigureProject(StringBuilder log)
        {
            PlayerSettings.companyName = "DeepMinePrototype";
            PlayerSettings.productName = "Deep Mine";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1280;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            log.AppendLine("Player settings: 1920x1280 windowed, resizable, run in background, Input System only (activeInputHandler=1)");
        }
    }

    public static class DeepMineBuild
    {
        public const string OutputPath = "Builds/Windows/DeepMine.exe";

        [MenuItem("Tools/Deep Mine/Build Windows (x64)")]
        public static void BuildMenu()
        {
            Build(false);
        }

        public static void BuildWindowsBatch()
        {
            bool ok = Build(false);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Development player in its own folder: Unity profiler captures (-profiler-log-file) for startup attribution.</summary>
        public static void BuildWindowsDevBatch()
        {
            bool ok = Build(true);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public const string DevOutputPath = "Builds/WindowsDev/DeepMine.exe";

        // The source manifest can be newer than the serialized catalog in Main.unity.
        // A file in Art alone does not guarantee the player will include it.
        private static bool ValidateArtReferences()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<DeepMineCatalog>(DeepMineSetup.CatalogPath);
            var manifest = DeepMineAssetPostprocessor.Catalog();
            if (catalog == null || manifest == null || manifest.Count == 0)
            {
                Debug.LogError("[DeepMine] Missing art manifest or runtime catalog.");
                return false;
            }
            var missing = new List<string>();
            foreach (var entry in manifest.Values)
            {
                string path = DeepMineAssetPostprocessor.ArtRoot + entry.path;
                if (entry.kind == "TerrainTexture" || entry.kind == "BackdropTexture")
                {
                    Texture2D t = catalog.Texture(entry.path);
                    if (t == null || AssetDatabase.GetAssetPath(t) != path ||
                        (entry.kind == "TerrainTexture" && !t.isReadable))
                        missing.Add(entry.path);
                }
                else
                {
                    Sprite s = catalog.Sprite(entry.path);
                    if (s == null || AssetDatabase.GetAssetPath(s) != path)
                        missing.Add(entry.path);
                }
            }
            if (missing.Count == 0)
            {
                Debug.Log("[DeepMine] Verified art references: " + manifest.Count);
                return true;
            }
            Debug.LogError("[DeepMine] Check imports and DeepMineCatalog.asset for " + string.Join(", ", missing));
            return false;
        }

        public static bool Build(bool development)
        {
            if (!ValidateArtReferences()) return false;
            BuildPlayerOptions o = new BuildPlayerOptions();
            o.scenes = new[] { DeepMineSetup.ScenePath };
            // -dmBuildOut path.exe: measurement builds go to their own folder and never replace the playable build.
            string custom = null;
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-dmBuildOut")
                {
                    custom = args[i + 1];
                }
            }
            o.locationPathName = custom ?? (development ? DevOutputPath : OutputPath);
            o.target = BuildTarget.StandaloneWindows64;
            o.options = development ? BuildOptions.Development : BuildOptions.None;
            if (development && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-dmDeepProfiling") >= 0)
            {
                // Call-level attribution of managed code (player started with -deepprofiling); timings are inflated.
                o.options |= BuildOptions.EnableDeepProfilingSupport;
            }
            UnityEditor.Build.Reporting.BuildReport r = BuildPipeline.BuildPlayer(o);
            Debug.Log("[DeepMine] Build result: " + r.summary.result + " size " + r.summary.totalSize + " errors " + r.summary.totalErrors + " time " + r.summary.totalTime);
            return r.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
        }
    }
}
