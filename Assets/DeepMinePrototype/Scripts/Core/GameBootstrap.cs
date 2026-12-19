using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace DeepMine
{
    /// <summary>
    /// Single scene entry point. Owns the simulation (GameWorld) and the presentation objects, routes input, sub-steps
    /// the simulation in real seconds and handles save/load. Play the Main scene once to start.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour, IGameUiHost
    {
        public DeepMineCatalog catalog;
        public Camera mainCamera;

        public static WorldOrigin Origin = new WorldOrigin();
        public static Localization Loc;
        public static GameBootstrap Instance;

        /// <summary>Set by automated tests: always start a new game, never autosave, save into a temp folder.</summary>
        public static bool TestMode;

        private GameDefinitions defs;
        private GameWorld world;
        private GameInput input;
        private GameMoveInput moveInput;
        // Space held through a text field or a question is latched until released (design wp4a_input_motor.md 2.4).
        private bool followLatched;
        private bool followWasOn;
        // Stage rules, a left click: the one place my miner is to dig (a Mine order: he goes, climbing if need be, and
        // strikes it once). Its ring, the size of one strike, stays on the place until the strike or another order.
        private PlayerCommand reserved;
        private double reserveX;
        private double reserveY;
        private double reserveRadius;
        private static readonly Color ReserveRing = Theme.Alpha(Theme.Cyan, 0.9f);
        private CameraController cameraCtl;
        private TerrainRenderer terrainRenderer;
        private CaveBackdrop backdrop;
        private CharacterViewManager characters;
        private FacilityRenderer facilities;
        private RungRenderer rungs;
        private DynamiteView dynamiteView;
        private SkyRenderer sky;
        private FxSystem fx;
        private WorldCursor cursor;
        private HudController hud;
        private MaterialPalette palette;
        private Sprite whiteSprite;
        private Transform presentationRoot;
        private MineAudio sound;

        private InteractionMode mode = InteractionMode.Normal;
        private OutpostPlan outpostPlan;
        private long strikeFromX = long.MinValue;
        private long strikeFromY;
        private long strikeToX;
        private long strikeToY;
        private bool strikeFound;
        private bool strikeTooHard;
        private int strikeFrame;
        /// <summary>Normal view: the left button's current press, a click (on my miner: back to him) or a drag (move the view).</summary>
        private PointerGesture leftGesture;
        private float recallToastAt = -100f;
        private string modeHint = "";
        // What the hover text and the mode hint were built from (critique round 2, P2): the strings are put together
        // again only when one of these changed, not every frame the pointer rests on something.
        private int hoverKind = -1;
        private long hoverA;
        private long hoverB;
        private long hoverC;
        private long hoverD;
        private string hoverText;
        private int hintKind = -1;
        private long hintA;
        private long hintB;
        private long hintC;
        private string hintReason;
        private readonly List<WorkerAgent> nearPointer = new List<WorkerAgent>(16);
        private static readonly Color DigRing = Theme.Alpha(Theme.Bone, 0.5f);
        private static readonly Color DigRingQueued = Theme.Alpha(Theme.Bone, 0.3f);
        /// <summary>The pointer is on the queue chip: its rings at full strength, so chip and rings read as one thing (critique L3).</summary>
        private static readonly Color DigRingHot = Theme.Alpha(Theme.Bone, 0.9f);
        private bool bubbles = true;
        private bool headlamps = true;
        private float speed = 1f;
        private bool paused;
        private float autosaveTimer;
        private string saveDir;
        /// <summary>The folder this session saves into (a temp folder for scripted runs without -dmSaveDir).</summary>
        public static string ActiveSaveDir { get; private set; }
        private bool menuOpen;
        /// <summary>The left system panel was up last frame (it lives in the HUD; edge scrolling follows it).</summary>
        private bool systemWasOpen;
        /// <summary>This session still answers an old key habit with the new key (storyboard S4b): one of three after the key change.</summary>
        public static bool HabitSession { get; private set; }
        private int tutorialStep = -1;
        /// <summary>A person is playing (no test, benchmark or capture run): only then is there a main screen or a tutorial.</summary>
        private bool interactive;
        private Language language = Language.Korean;

        private readonly List<DigTargeting.Candidate> digScratch = new List<DigTargeting.Candidate>(256);
        /// <summary>
        /// False in automated runs (tests, benchmark, capture, startup profile): the mouse is neither kept inside the window
        /// nor allowed to scroll the camera at the screen edges, so those runs do not depend on where the real pointer is.
        /// </summary>
        private bool pointerControl;
        private bool cursorConfined;
        private readonly float[] frameTimes = new float[240];
        private int frameIndex;
        private ProfilerRecorder gcAllocRecorder;
        public float LastSimMs;
        public bool AutosaveEnabled = true;
        /// <summary>
        /// Set when slot0 exists but could not be read or applied: the files were copied aside and this session never
        /// writes slot0, so a fresh world can not autosave over the player's progress. Only Restart (a deliberate new
        /// game) clears it.
        /// </summary>
        private string saveLockReason;
        public float LastPresentMs;

        public GameWorld World
        {
            get { return world; }
        }

        public DeepMineCatalog Catalog
        {
            get { return catalog; }
        }

        public CameraController CameraCtl
        {
            get { return cameraCtl; }
        }

        public WorldCursor PointerCursor
        {
            get { return cursor; }
        }

        public InteractionMode Mode
        {
            get { return mode; }
        }

        public string ModeHint
        {
            get { return modeHint; }
        }

        public bool IsPaused
        {
            get { return paused; }
        }

        public float SpeedMultiplier
        {
            get { return speed; }
        }

        public bool BubblesEnabled
        {
            get { return bubbles; }
            set { bubbles = value; }
        }

        public bool HeadlampsEnabled
        {
            get { return headlamps; }
            set
            {
                headlamps = value;
                if (characters != null)
                {
                    characters.HeadlampsEnabled = value;
                }
            }
        }

        public HudController Hud
        {
            get { return hud; }
        }

        public CharacterViewManager Characters
        {
            get { return characters; }
        }

        public TerrainRenderer TerrainView
        {
            get { return terrainRenderer; }
        }

        // ------------------------------------------------------------------ lifecycle

        /// <summary>
        /// Measurement switch -dmPathFrameBudgetMs: "off" = no per-frame path budget (every sim sub-step gets the per-tick unit
        /// budget, the behaviour before the startup work); a number = a fixed per-frame time budget in ms. Absent = the default
        /// adaptive budget (PathScheduler.FrameBudgetMs .. MaxFrameBudgetMs).
        /// </summary>
        public static bool PathFrameBudgetOff;
        /// <summary>
        /// Runner switch (-dmAutoRun without -dmRealtime, or -dmFixedStep): every rendered frame advances the same game time
        /// (speed / 60 s in sub-steps of at most 0.034 s) and route searches get their unit budget per sub-step instead of a
        /// share of the frame time, so a run does not depend on how fast this PC draws frames (repeatable comparisons).
        /// </summary>
        public static bool FixedStep;
        /// <summary>
        /// Frames per game second of a FixedStep run (-dmFixedStepHz N, default 60). Only the frame split changes: game speed
        /// and physics constants stay as they are, so a run at 30, 60 and 120 compares frame rates honestly.
        /// </summary>
        public static int FixedStepHz = 60;
        public static float PathFrameBudgetMsArg = float.NaN;
        private long frameStartTicks;
        private double lastFrameBusyMs;
        private float pathTargetFrameMs;

        /// <summary>
        /// Frame time the path budget may fill: 60 fps, rounded down to whole vsync intervals when vsync is on (144 Hz: two
        /// intervals, 13.9 ms). Without the rounding a frame that would fit two intervals is pushed into a third (20.8 ms); the
        /// final startup measurement showed exactly that as extra frames over 16.67 ms.
        /// </summary>
        private static float PathTargetFrameMs()
        {
            const double Target = 1000.0 / 60.0;
            int vsync = QualitySettings.vSyncCount;
            if (vsync <= 0)
            { return (float)Target; }
            double hz = Screen.currentResolution.refreshRateRatio.value;
            if (hz <= 1.0)
            { return (float)Target; }
            double interval = 1000.0 * vsync / hz;
            int n = (int)Math.Floor(Target / interval + 1e-6);
            return (float)(n < 1 ? interval : n * interval);
        }

        /// <summary>
        /// Main-thread busy time of each frame (this Update to the end of the frame, rendering included, the wait for vsync or the
        /// frame-rate cap excluded): the path budget's headroom must not count idle vsync time as work.
        /// </summary>
        private System.Collections.IEnumerator MeasureFrameBusyTime()
        {
            WaitForEndOfFrame eof = new WaitForEndOfFrame();
            while (true)
            {
                yield return eof;
                if (frameStartTicks != 0)
                {
                    lastFrameBusyMs = (System.Diagnostics.Stopwatch.GetTimestamp() - frameStartTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                }
            }
        }

        private static void ReadPathBudgetArg()
        {
            string v = Arg("-dmPathFrameBudgetMs");
            if (v == null)
            { return; }
            if (v == "off")
            {
                PathFrameBudgetOff = true;
                return;
            }
            float ms;
            if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ms))
            {
                PathFrameBudgetMsArg = ms;
            }
        }

        private void Awake()
        {
            StartupProfiler.Scope awakeScope = StartupProfiler.Measure(ProfScope.Awake);
            StartupProfiler.Mark("GameBootstrap.Awake");
            Instance = this;
            ReadPathBudgetArg();
            LegacyFrameLoop = HasArg("-dmLegacyLoop");
            if (HasArg("-dmFixedStep") || (HasArg("-dmAutoRun") && !HasArg("-dmRealtime")))
            {
                FixedStep = true;
                PathFrameBudgetOff = true;
            }
            int stepHz;
            if (int.TryParse(Arg("-dmFixedStepHz"), out stepHz) && stepHz >= 10 && stepHz <= 480)
            {
                FixedStepHz = stepHz;
                if (FixedStep)
                {
                    UiTime.FixedStep = 1f / stepHz;
                }
            }
            StartCoroutine(MeasureFrameBusyTime());
            Application.runInBackground = true;
            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }
            if (mainCamera == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                mainCamera = camGo.AddComponent<Camera>();
            }
            mainCamera.orthographic = true;
            mainCamera.clearFlags = CameraClearFlags.SolidColor;
            ViewSize.Setup(mainCamera, Arg("-dmOffscreen"));
            EnsureEventSystem();
            using (StartupProfiler.Measure(ProfScope.InputCreate))
            {
                input = new GameInput();
                input.LeftClick.performed += RecordStageEdge;
                input.LeftClick.canceled += RecordStageEdge;
                moveInput = new GameMoveInput(input);
            }
            saveDir = SaveSystem.DefaultDirectory;
            string argDir = Arg("-dmSaveDir");
            if (!string.IsNullOrEmpty(argDir))
            {
                saveDir = argDir;
            }
            if (TestMode)
            {
                saveDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "deepmine_playmode_tests");
                AutosaveEnabled = false;
            }
            gcAllocRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            Texture2D wt = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32[] px = new Color32[16];
            for (int i = 0; i < 16; i++)
            {
                px[i] = new Color32(255, 255, 255, 255);
            }
            wt.SetPixels32(px);
            wt.Apply();
            wt.filterMode = FilterMode.Point;
            whiteSprite = Sprite.Create(wt, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            bool automated = HasArg("-dmUiCRun") || HasArg("-dmBenchmark") || HasArg("-dmCapture") || HasArg("-dmMakeSave") || HasArg("-dmMinePose") || HasArg("-dmDigFog") || HasArg("-dmCaveShots") || HasArg("-dmWallMoveShots") || HasArg("-dmControlShots") || HasArg("-dmGallery") || HasArg("-dmPoseSheet") || HasArg("-dmUiShots") || HasArg("-dmWorldShots") || HasArg("-dmTutorialRun") || HasArg("-dmFirstRun") || HasArg("-dmInputRun") || HasArg("-dmRecord") || HasArg("-dmUiTour") || HasArg("-dmLongRun") || HasArg("-dmCompare") || HasArg("-dmAutoRun") || HasArg("-dmAutoUiShots") || HasArg("-dmPixelShots");
            interactive = !automated && !TestMode && !StartupProfiler.Enabled && !Application.isBatchMode;
            if (!interactive && !TestMode && string.IsNullOrEmpty(argDir) && !HasArg("-dmUseRealSave"))
            {
                // Scripted and batch runs never read or write the player's real save unless asked to by name.
                saveDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "deepmine_automation_saves");
            }
            ActiveSaveDir = saveDir;
            // Settings of this PC live beside the saves of this run (a scripted run's own folder, never the player's).
            bool deviceKnown = DeviceSettings.Load(saveDir);
            language = DeviceSettings.TitleLanguage;
            HabitSession = false;
            if (interactive)
            {
                // Every run opens on the main screen, the very first one too (its tutorial starts when the menu closes).
                bool hasSave = !HasArg("-dmNewGame") && SaveSystem.Exists(saveDir, "slot0");
                int step;
                bool legacy;
                bool known = ReadTutorial(out step, out legacy);
                tutorialStep = known ? step : (hasSave ? -1 : 0);
                menuOpen = !HasArg("-dmNoMenu");
                if ((!known && !hasSave) || legacy)
                {
                    // A new folder, or a progress file from before the walk and jump steps (its step moved on by two).
                    WriteTutorial();
                }
                if (!deviceKnown && (legacy || hasSave))
                {
                    // A mine from before the key change: owed the five key notices once, and three sessions of habit answers.
                    DeviceSettings.KeyHints = KeyHints5.All;
                    DeviceSettings.HabitSessions = KeyHints5.HabitSessionsAtMigration;
                }
                else if (!deviceKnown)
                {
                    // A new game learns the keys in its tutorial: the file exists from now on, so it is never taken for an old mine.
                    DeviceSettings.Save();
                }
                if (DeviceSettings.HabitSessions > 0)
                {
                    HabitSession = true;
                    DeviceSettings.HabitSessions = DeviceSettings.HabitSessions - 1;
                }
            }
            string uicDir = Arg("-dmUiCRun");
            if (uicDir != null)
            {
                // The UI-C capture run (AutomationRunner.UiC): a first game with its tutorial, or, with -dmUiCMigrated,
                // a mine from before the key change. Its own folder; nothing of the player's is read or written.
                bool migrated = HasArg("-dmUiCMigrated");
                tutorialStep = migrated ? -1 : 0;
                DeviceSettings.KeyHints = migrated ? KeyHints5.All : 0;
                HabitSession = migrated;
            }
            SaveData save = null;
            if (!TestMode && !HasArg("-dmNewGame") && !HasArg("-dmMakeSave") && SaveSystem.Exists(saveDir, "slot0"))
            {
                using (StartupProfiler.Measure(ProfScope.SaveRead))
                {
                    save = SaveSystem.Read(saveDir, "slot0");
                }
            }
            // A startup prefetch of a save this session does not load (tests, other folder) is dropped here.
            SaveSystem.DiscardPrefetch();
            if (save == null && !TestMode && !HasArg("-dmNewGame") && !HasArg("-dmMakeSave") && SaveSystem.Exists(saveDir, "slot0"))
            {
                // The files are there but neither the save nor its backup could be read: keep them, never write over them.
                ProtectUnreadableSave("read failed");
            }
            InitAll(save);
            StartupProfiler.Mark("InitAll done");
            if (save != null && world != null && hud != null && world.FoundationCellsRestored > 0)
            {
                // A save whose camp had been dug under: say what changed, a shaft that started there is closed now.
                hud.ShowToast(defs.Loc.T("toast.foundation_restored"), Theme.Cyan);
            }
            if (StartupProfiler.Enabled || HasArg("-dmMakeSave"))
            {
                AutosaveEnabled = false;
                int spawn;
                if (save == null && int.TryParse(Arg("-dmWorkers") ?? Arg("-dmMakeSave") ?? "", out spawn) && spawn > 0)
                {
                    using (StartupProfiler.Measure(ProfScope.SpawnWorkers))
                    {
                        DevSpawnWorkers(spawn);
                        if (!HasArg("-dmNoChunkPrefetch"))
                        {
                            world.PrefetchChunksNearAgents();
                        }
                    }
                    StartupProfiler.Mark("Spawned " + spawn + " workers");
                }
            }
            if (automated)
            {
                AutomationRunner runner = gameObject.AddComponent<AutomationRunner>();
                runner.Begin(this);
                if (uicDir != null)
                {
                    runner.BeginUiC(uicDir);
                }
            }
            string probeDir = Arg("-dmInputProbe");
            if (probeDir != null && interactive)
            {
                // An ordinary game that also reports what it did with input (see InputProbeWriter).
                Directory.CreateDirectory(probeDir);
                InputProbe.Open(Path.Combine(probeDir, "probe.log"));
                InputProbeWriter writer = gameObject.AddComponent<InputProbeWriter>();
                writer.Host = this;
                writer.Dir = probeDir;
                AutosaveEnabled = false;
                tutorialStep = -1;
                if (HasArg("-dmProbeSetup"))
                {
                    // Two standing workers to click and the instant return unlocked: given, not earned (developer tools).
                    // Ten more stand far left of the camp, out of the way: the crew window shows its search field from
                    // twelve workers on, and the typing check needs it.
                    world.DevToolsUsed = true;
                    DebugWorldTools.SpawnWorker(world, 6.4, 0.0);
                    DebugWorldTools.SpawnWorker(world, 7.4, 0.0);
                    for (int i = 0; i < 10; i++)
                    {
                        DebugWorldTools.SpawnWorker(world, -14.0 - i * 0.6, 0.0);
                    }
                    for (int i = 0; i < world.Crew.Workers.Count; i++)
                    {
                        world.Crew.StopWork(world.Crew.Workers[i]);
                    }
                    world.Wallet.Earn(world.Upgrades.NextCost(defs.GetUpgrade("player.recall")));
                    DebugWorldTools.BuyWithChain(world, "player.recall");
                    world.ApplyAllStats();
                }
            }
            pointerControl = interactive;
            string liveShot = Arg("-dmLiveShot");
            if (liveShot != null)
            {
                StartCoroutine(LiveShot(liveShot));
            }
            if (pointerControl && !Application.isEditor && !HasArg("-screen-fullscreen") && !HasArg("-window-mode"))
            {
                // A window as large as the desktop hangs below the taskbar: the cursor never reaches its bottom edge (no
                // scrolling down) and the bottom of the HUD is cut off. Borderless full screen by default, on the
                // monitor the window is on; -dmWindowed asks for a window that fits the desktop instead.
                DisplayInfo display = Screen.mainWindowDisplayInfo;
                int dw = display.width > 0 ? display.width : Display.main.systemWidth;
                int dh = display.height > 0 ? display.height : Display.main.systemHeight;
                if (HasArg("-dmWindowed"))
                {
                    int wh = Mathf.Max(540, Mathf.RoundToInt(dh * 0.8f));
                    Screen.SetResolution(Mathf.Min(dw, Mathf.RoundToInt(wh * 16f / 9f)), wh, FullScreenMode.Windowed);
                }
                else if (Screen.fullScreenMode == FullScreenMode.Windowed)
                {
                    Screen.SetResolution(dw, dh, FullScreenMode.FullScreenWindow);
                }
            }
            ApplyPointerControl();
            awakeScope.Dispose();
        }

        /// <summary>-dmLiveShot file: one screenshot of an ordinary start (main screen or first-run tutorial), then quit.</summary>
        private System.Collections.IEnumerator LiveShot(string file)
        {
            yield return new WaitForSecondsRealtime(4f);
            ViewSize.Capture(file);
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        private string TutorialPath
        {
            get { return Path.Combine(saveDir, "tutorial.txt"); }
        }

        /// <summary>False when this folder has never seen the tutorial. The file holds the step to resume at, or -1 once it is over.</summary>
        /// <summary>legacy: the file was written before the walk and jump steps existed; its step is already moved on by two.</summary>
        private bool ReadTutorial(out int step, out bool legacy)
        {
            step = -1;
            legacy = false;
            try
            {
                if (!File.Exists(TutorialPath))
                { return false; }
                if (!TutorialController.Parse(File.ReadAllText(TutorialPath), out step, out legacy))
                {
                    step = -1;
                }
                return true;
            }
            catch (Exception)
            {
                step = -1;
                return true;
            }
        }

        private void WriteTutorial()
        {
            if (!interactive)
            { return; }
            try
            {
                Directory.CreateDirectory(saveDir);
                File.WriteAllText(TutorialPath, TutorialController.Format(tutorialStep));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Tutorial progress not written: " + e.Message);
            }
        }

        /// <summary>
        /// The two camera modes. Free (C): the cursor stays in the window, the view moves while the cursor is at a window
        /// edge, and it no longer follows my miner. Follow (V, or C again): the cursor is free, the edges do nothing, the
        /// view is on my miner.
        /// </summary>
        private void SetFreeCamera(bool on)
        {
            cursorConfined = on;
            ApplyPointerControl();
            if (on)
            {
                cameraCtl.Unfollow();
            }
            else
            {
                cameraCtl.ReturnToPlayer();
            }
            InputProbe.Log("free_camera " + on);
        }

        /// <summary>Applies the camera mode's cursor rule while the game has focus, and sets up edge scrolling and the pointer lean.</summary>
        private void ApplyPointerControl()
        {
            // The cursor is free unless the player asked for it to stay in the window (C).
            Cursor.lockState = pointerControl && cursorConfined && Application.isFocused ? CursorLockMode.Confined : CursorLockMode.None;
            if (cameraCtl != null && defs != null)
            {
                cameraCtl.EdgeScrollEnabled = pointerControl && cursorConfined && !menuOpen && !systemWasOpen;
                cameraCtl.PointerLeanEnabled = pointerControl && !menuOpen && !systemWasOpen;
                cameraCtl.EdgeScrollPixels = defs.Balance.edgeScrollPixels;
                cameraCtl.EdgeScrollSpeedScreens = defs.Balance.edgeScrollScreensPerSecond;
            }
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus)
            {
                StopHeldDig();
                stageEdges.Clear();
                leftGesture.Cancel();
                if (cameraCtl != null) cameraCtl.ExternalDrag = false;
            }
            // The confinement is dropped by the OS when the window loses focus; ask for it again on return.
            ApplyPointerControl();
        }

        private void OnDestroy()
        {
            Cursor.lockState = CursorLockMode.None;
            if (gcAllocRecorder.Valid)
            {
                gcAllocRecorder.Dispose();
            }
            if (input != null)
            {
                input.LeftClick.performed -= RecordStageEdge;
                input.LeftClick.canceled -= RecordStageEdge;
                input.Dispose();
            }
            if (Instance == this)
            {
                Instance = null;
            }
        }

        // Arguments of this run: the command line plus, in the editor, the ones a watch run put in DM_EXTRA_ARGS (split
        // by '|') so the same automation scenarios can be played in the Game view. Read once per domain load.
        private static string[] allArgs;

        private static string[] AllArgs()
        {
            if (allArgs != null)
            { return allArgs; }
            string[] cmd = Environment.GetCommandLineArgs();
            string extra = Application.isEditor ? Environment.GetEnvironmentVariable("DM_EXTRA_ARGS") : null;
            if (string.IsNullOrEmpty(extra))
            {
                allArgs = cmd;
                return allArgs;
            }
            string[] more = extra.Split('|');
            string[] merged = new string[cmd.Length + more.Length];
            Array.Copy(cmd, merged, cmd.Length);
            Array.Copy(more, 0, merged, cmd.Length, more.Length);
            allArgs = merged;
            return allArgs;
        }

        public static string Arg(string name)
        {
            string[] args = AllArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                { return args[i + 1]; }
            }
            return null;
        }

        public static bool HasArg(string name)
        {
            string[] args = AllArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == name)
                { return true; }
            }
            return false;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null)
            { return; }
            GameObject go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        /// <summary>Creates the simulation and every presentation object. Also used to reload a save from scratch.</summary>
        public void InitAll(SaveData save)
        {
            StartupProfiler.Scope initScope = StartupProfiler.Measure(ProfScope.InitAll);
            TearDown();
            using (StartupProfiler.Measure(ProfScope.Definitions))
            {
                defs = catalog.BuildDefinitions();
            }
            using (StartupProfiler.Measure(ProfScope.Materials))
            {
                RenderMaterials.Init(catalog);
            }
            Loc = defs.Loc;
            if (save != null && save.settings != null)
            {
                language = (Language)save.settings.language;
                bubbles = save.settings.dialogueBubbles;
            }
            defs.Loc.Current = language;
            ulong seed = save != null ? (ulong)save.seed : (ulong)defs.Balance.defaultWorldSeed;
            string seedArg = Arg("-dmSeed");
            long parsed;
            if (save == null && seedArg != null && long.TryParse(seedArg, out parsed))
            {
                seed = (ulong)parsed;
            }
            Origin = new WorldOrigin();
            using (StartupProfiler.Measure(ProfScope.WorldCreate))
            {
                world = new GameWorld(defs, seed, continuousMining: true);
            }
            using (StartupProfiler.Measure(ProfScope.WorldNewGame))
            {
                // Keep the terrain and resume streams intact. Seeded runs are reproducible.
                ulong sites = interactive && save == null && seedArg == null
                    ? BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0) : 0;
                world.NewGame(sites);
            }
            if (save != null)
            {
                try
                {
                    using (StartupProfiler.Measure(ProfScope.SaveApply))
                    {
                        SaveSystem.Apply(world, save);
                    }
                    if (save.settings != null)
                    {
                        world.Player.AutoReturnEnabled = save.settings.autoReturn;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError("[DeepMine] Save apply failed, starting new game: " + e);
                    world = new GameWorld(defs, seed, continuousMining: true);
                    world.NewGame();
                    ProtectUnreadableSave("apply failed: " + e.GetType().Name);
                }
            }
            Origin.RebaseTo(world.Player.Motor.X, world.Player.Motor.Y);
            presentationRoot = new GameObject("Presentation").transform;
            using (StartupProfiler.Measure(ProfScope.CameraInit))
            {
                palette = new MaterialPalette(defs.Materials, catalog);
                cameraCtl = presentationRoot.gameObject.AddComponent<CameraController>();
                cameraCtl.Init(world, Origin, mainCamera, defs.Balance.zoomPixelsPerCell, save != null && save.settings != null ? save.settings.zoomIndex : -1);
            }
            using (StartupProfiler.Measure(ProfScope.BackdropInit))
            {
                GameObject bd = new GameObject("CaveBackdrop");
                bd.transform.SetParent(presentationRoot, false);
                backdrop = bd.AddComponent<CaveBackdrop>();
                backdrop.Init(mainCamera, Origin, catalog.Texture("TerrainDecoration/CaveBackdrop.png"), catalog.spriteLitMaterial);
            }
            using (StartupProfiler.Measure(ProfScope.TerrainViewInit))
            {
                MaterialPalette.BumpyBack = world.StageRules;
                terrainRenderer = NewChild<TerrainRenderer>("Terrain");
                terrainRenderer.Init(world, Origin, mainCamera, palette);
            }
            using (StartupProfiler.Measure(ProfScope.FacilityViewInit))
            {
                facilities = NewChild<FacilityRenderer>("FacilitiesView");
                facilities.Init(world, Origin, mainCamera, catalog);
                rungs = NewChild<RungRenderer>("RungsView");
                rungs.Init(world, Origin, mainCamera);
                if (world.StageRules)
                {
                    dynamiteView = NewChild<DynamiteView>("DynamiteView");
                    dynamiteView.Init(world, Origin, catalog);
                }
            }
            using (StartupProfiler.Measure(ProfScope.CharacterViewInit))
            {
                characters = NewChild<CharacterViewManager>("CharactersView");
                if (dynamiteView != null)
                {
                    dynamiteView.Characters = characters;
                }
                characters.Init(world, Origin, mainCamera, catalog);
                characters.HeadlampsEnabled = headlamps;
            }
            using (StartupProfiler.Measure(ProfScope.SkyInit))
            {
                sky = NewChild<SkyRenderer>("Sky");
                sky.Init(world, Origin, mainCamera, catalog, catalog.spriteUnlitMaterial, whiteSprite);
            }
            using (StartupProfiler.Measure(ProfScope.FxInit))
            {
                fx = NewChild<FxSystem>("Fx");
                fx.Init(world, Origin, mainCamera, catalog, palette);
            }
            using (StartupProfiler.Measure(ProfScope.CursorInit))
            {
                cursor = NewChild<WorldCursor>("Cursor");
                cursor.Init(Origin, mainCamera, catalog, whiteSprite, catalog.spriteUnlitMaterial);
            }
            using (StartupProfiler.Measure(ProfScope.HudInit))
            {
                hud = NewChild<HudController>("HUD");
                hud.Init(this);
            }
            world.Player.InteractRequested += f => hud.Panels.Show(PanelId.Skills);
            if ((interactive || HasArg("-dmSoundReview")) && !HasArg("-dmNoSound"))
            {
                if (sound == null)
                {
                    sound = new GameObject("Mine sound").AddComponent<MineAudio>();
                    sound.transform.SetParent(transform, false);
                    sound.Init(this, mainCamera);
                }
                sound.Bind(world);
            }
            if (saveLockReason != null)
            {
                hud.ShowToast(defs.Loc.T("toast.save_locked"), Theme.Red);
            }
            autosaveTimer = defs.Balance.autosaveSeconds;
            mode = InteractionMode.Normal;
            leftGesture.Cancel();
            ReleaseManualAreas();
            ApplyPointerControl();
            if (!HasArg("-dmNoChunkPrefetch"))
            {
                world.PrefetchChunksNearAgents();
            }
            initScope.Dispose();
        }

        private T NewChild<T>(string name) where T : Component
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(presentationRoot, false);
            return go.AddComponent<T>();
        }

        private void TearDown()
        {
            if (presentationRoot != null)
            {
                Destroy(presentationRoot.gameObject);
                presentationRoot = null;
            }
            world = null;
        }

        // ------------------------------------------------------------------ frame

        /// <summary>
        /// Game time of one sim step. The world only ever advances in steps of this length, and each step does the same
        /// search work (PathScheduler.StepBudget): the game speed and the frame rate decide how many steps a frame runs,
        /// never what happens in a step. The same play gives the same result at x1 and at x10.
        /// </summary>
        public const float SimStep = 1f / 60f;
        /// <summary>-dmLegacyLoop: the former loop (a frame's game time split into sub-steps, search work by real time).</summary>
        public static bool LegacyFrameLoop;
        /// <summary>The game speed the last frames really ran at: below the asked speed when the steps do not fit a frame.</summary>
        public float EffectiveSpeed = 1f;
        private double stepDebt;
        private double stepMsMean;
        private double recentCapacity;

        /// <summary>
        /// Runs the sim steps this frame owes: frame time x speed, in whole steps. A frame that has no time for all of
        /// them runs fewer (always one), and time owed beyond two frames' worth is dropped: the game then runs slower
        /// than asked, with the same result.
        /// </summary>
        /// <summary>Whole sim steps in the game time owed.</summary>
        public static int StepsOwed(double debt)
        {
            return debt <= 0.0 ? 0 : (int)((debt + 0.25 * SimStep) / SimStep);
        }

        private void RunFixedSteps(float rawDt)
        {
            stepDebt += FixedStep ? speed / FixedStepHz : Mathf.Min(rawDt, SimulationClock.MaxFrameDelta) * speed;
            // A quarter step of slack: a frame a little short of a step still runs it, so x1 at 60 Hz is one step per frame.
            int want = StepsOwed(stepDebt);
            // Under load, repay debt gradually instead of spending all the
            // stored ticks in one light frame. The tick itself is unchanged.
            if (!FixedStep && speed > 1f && rawDt > 0f)
            {
                double ramp = recentCapacity > 0 ? Math.Max(speed * .4, recentCapacity + 1.5) : speed;
                double frames = Math.Min(rawDt, 1f / 30f) / SimStep;
                int limit = (int)Math.Ceiling(Math.Min(speed + 1.0, ramp) * frames - .001);
                want = Math.Min(want, Math.Max(1, limit));
            }
            int ran = 0;
            if (want > 0)
            {
                if ((frameIndex & 63) == 0 || pathTargetFrameMs <= 0f)
                {
                    pathTargetFrameMs = PathTargetFrameMs();
                }
                // What the last frame spent outside the sim (rendering, UI) is not ours to use.
                double other = Math.Max(0.0, lastFrameBusyMs - LastSimMs);
                double allow = Math.Max(4.0, pathTargetFrameMs - 1.5 - other);
                world.Paths.StepBudget = PathScheduler.GameStepBudget;
                world.Paths.FieldStepUnits = PathScheduler.GameFieldStepUnits;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                double toMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                using (StartupProfiler.Measure(ProfScope.WorldTick))
                {
                    while (ran < want)
                    {
                        long s0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        if (!FixedStep && ran > 0 && (s0 - t0) * toMs + stepMsMean > allow)
                        { break; }
                        world.Tick(SimStep);
                        ran++;
                        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - s0) * toMs;
                        stepMsMean = stepMsMean > 0.0 ? stepMsMean * 0.9 + ms * 0.1 : ms;
                    }
                }
                stepDebt -= ran * (double)SimStep;
                double keep = 2.0 * SimStep * Math.Max(1f, speed);
                if (stepDebt > keep)
                {
                    stepDebt = keep;
                }
            }
            // Drawing between the last two steps: the part of a step the frame clock is past the last one.
            double alpha = (stepDebt + 0.25 * SimStep) / SimStep;
            RenderView.StepAlpha = FixedStep ? 1.0 : (alpha < 0.0 ? 0.0 : (alpha > 1.0 ? 1.0 : alpha));
            if (!FixedStep && speed > 1f)
            {
                RenderView.AdvanceMotion(world, ran, rawDt, speed);
                if (rawDt > 0f && ran > 0)
                {
                    double rate = ran * SimStep / rawDt;
                    recentCapacity = recentCapacity == 0 ? rate : (recentCapacity + rate) * .5;
                }
            }
            else
                RenderView.ResetMotion();
            if (rawDt > 0f)
            {
                EffectiveSpeed = EffectiveSpeed * 0.95f + 0.05f * (ran * SimStep / rawDt);
            }
        }

        private void Update()
        {
            if (world == null)
            { return; }
            float rawDt = Time.unscaledDeltaTime;
            frameStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            StartupProfiler.WatchFrame(rawDt * 1000.0, world.Crew.Workers.Count, (int)speed);
            frameTimes[frameIndex] = rawDt;
            frameIndex = (frameIndex + 1) % frameTimes.Length;
            StartupProfilerDriver.NoteControllable();
            if (hud.Front.Commuting)
            {
                // The office transition owns input, never the crew's clock.
                ApplyFollowHold(true);
                if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                    hud.Front.SkipOfficeRun();
                stageEdges.Clear();
                StopHeldDig();
                if (!world.ContinuousMining)
                {
                    RenderView.ResetMotion();
                    LastSimMs = 0f;
                    return;
                }
            }
            else
            {
                HandleGlobalKeys();
                // Cancel a pending walk-to-dig before even one tick of a fast frame runs.
                if (heldDigWorld != null && !CanHoldDig()) StopHeldDig();
                ProcessStageClicks();
            }
            if (paused || menuOpen || LegacyFrameLoop) RenderView.ResetMotion();
            float t0 = Time.realtimeSinceStartup;
            if (!paused && !menuOpen && !LegacyFrameLoop)
            {
                RunFixedSteps(rawDt);
            }
            else if (!paused && !menuOpen)
            {
                RenderView.StepAlpha = 1.0;
                float dt = FixedStep ? speed / FixedStepHz : Mathf.Min(rawDt, SimulationClock.MaxFrameDelta) * speed;
                // Routes that wait too long at a fast speed: less game time this frame (PathScheduler.SpeedThrottle).
                dt *= world.Paths.SpeedThrottle(speed);
                int steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.034f));
                float sub = dt / steps;
                using (StartupProfiler.Measure(ProfScope.WorldTick))
                {
                    if (!float.IsNaN(PathFrameBudgetMsArg))
                    {
                        world.Paths.FrameBudgetMs = PathFrameBudgetMsArg;
                        world.Paths.MaxFrameBudgetMs = PathFrameBudgetMsArg;
                    }
                    if (!PathFrameBudgetOff)
                    {
                        if ((frameIndex & 63) == 0 || pathTargetFrameMs <= 0f)
                        {
                            pathTargetFrameMs = PathTargetFrameMs();
                        }
                        world.Paths.TargetFrameMs = pathTargetFrameMs;
                        world.Paths.BeginFrame(steps, (float)lastFrameBusyMs);
                    }
                    for (int i = 0; i < steps; i++)
                    {
                        world.Tick(sub);
                    }
                }
            }
            LastSimMs = (Time.realtimeSinceStartup - t0) * 1000f;
            autosaveTimer -= rawDt;
            if (AutosaveEnabled && autosaveTimer <= 0f)
            {
                autosaveTimer = defs.Balance.autosaveSeconds;
                // Watching the title's miners must not turn a first launch into a saved game.
                if (!menuOpen || HasSave) SaveGame(true);
            }
        }

        private void LateUpdate()
        {
            if (world == null)
            { return; }
            float t0 = Time.realtimeSinceStartup;
            // A capture run pins the presentation clock too, so recorded camera and character motion is frame-exact.
            float dt = UiTime.FixedStep > 0f ? UiTime.FixedStep : Time.unscaledDeltaTime;
            StartupProfiler.Scope presentScope = StartupProfiler.Measure(ProfScope.Present);
            using (StartupProfiler.Measure(ProfScope.CameraTick))
            {
                // The system panel: the mine goes on and the view keeps following, but nothing is steered by hand behind it.
                bool system = hud.Front.SystemOpen;
                if (system != systemWasOpen)
                {
                    systemWasOpen = system;
                    ApplyPointerControl();
                    if (system)
                    {
                        cursor.HideBrush();
                    }
                }
                bool keysTaken = hud.Front.StageHubOpen || hud.Front.Commuting || hud.Front.WorkshopOpen ||
                    InputGate.GameInputBlocked(menuOpen, system, hud.Front.ConfirmOpen, hud.KeyboardCaptured);
                if (!keysTaken && !cameraCtl.Following)
                {
                    // W/S pan the free view only (they no longer climb: my miner goes where the right button sends him);
                    // while the view follows my miner they are left for the peek (WP7e).
                    float look = moveInput.LookY.ReadValue<float>();
                    if (Mathf.Abs(look) > 0.01f)
                    {
                        float metres = look * mainCamera.orthographicSize * 2f * cameraCtl.PanSpeedScreens * dt;
                        cameraCtl.PanByPixels(new Vector2(0f, -metres * cameraCtl.PixelsPerCell * WorldConstants.PixelsPerUnit));
                    }
                }
                cameraCtl.Tick(dt, input, menuOpen || system || hud.Front.Commuting || hud.PointerOverUi, keysTaken);
                if (!menuOpen && !hud.Front.Commuting && !hud.Front.StageHubOpen)
                {
                    HandleWorldPointer();
                }
            }
            using (StartupProfiler.Measure(ProfScope.BackdropTick))
            {
                backdrop.Tick();
            }
            using (StartupProfiler.Measure(ProfScope.TerrainViewTick))
            {
                terrainRenderer.Tick();
            }
            using (StartupProfiler.Measure(ProfScope.FacilityViewTick))
            {
                facilities.Tick();
                // Stage rules: the frame is still what everyone climbs on; it is just not drawn.
                if (!world.StageRules)
                {
                    rungs.Tick();
                }
                else if (dynamiteView != null)
                {
                    dynamiteView.Tick(dt);
                }
            }
            using (StartupProfiler.Measure(ProfScope.CharacterViewTick))
            {
                characters.Tick(paused || menuOpen ? 0f : dt, speed);
            }
            using (StartupProfiler.Measure(ProfScope.SkyTick))
            {
                sky.Tick(dt);
            }
            using (StartupProfiler.Measure(ProfScope.FxTick))
            {
                fx.Tick(paused || menuOpen ? 0f : dt);
            }
            using (StartupProfiler.Measure(ProfScope.HudTick))
            {
                hud.Tick(dt);
            }
            if (sound != null) sound.Tick(Time.unscaledDeltaTime);
            presentScope.Dispose();
            LastPresentMs = (Time.realtimeSinceStartup - t0) * 1000f;
        }

        // ------------------------------------------------------------------ input

        /// <summary>
        /// Space, read once per frame: held, the view follows my miner (CameraController.FollowHeld; a drag of the view wins
        /// while it lasts). blocked: the main screen, a question or a text field has the keyboard; a Space held then does
        /// nothing until it is pressed again.
        /// </summary>
        private void ApplyFollowHold(bool blocked)
        {
            bool held = moveInput.FollowHold.IsPressed();
            followLatched = held && (followLatched || blocked);
            bool on = held && !followLatched && !blocked;
            if (on != followWasOn)
            {
                followWasOn = on;
                InputProbe.Log("follow_hold " + on);
            }
            cameraCtl.FollowHeld = on;
        }

        /// <summary>
        /// One press of Esc acts on the topmost thing only (EscRouter; D9 N5, storyboard S7). With the system panel open
        /// it never reaches what is behind the panel. Orders already given are not cancelled by Esc: that is the queue
        /// chip's cross.
        /// </summary>
        private void HandleEsc(bool confirm, bool text)
        {
            if (!confirm && !text && !menuOpen && !hud.Front.SystemOpen && hud.Panels.Open == PanelId.None && hud.Front.StageBack())
            { return; }
            EscState s = new EscState();
            s.Page = hud.Front.Sys.Page;
            s.Confirm = confirm;
            s.MainMenu = menuOpen;
            s.TextField = text;
            s.Drag = hud.DragActive != null && hud.DragActive();
            s.Transient = hud.TransientOpen;
            s.ToolMode = mode != InteractionMode.Normal;
            s.Sheet = hud.Panels.Open != PanelId.None;
            switch (EscRouter.Route(s))
            {
                case EscTarget.PanelConfirm:
                case EscTarget.Confirm:
                    hud.Front.CloseConfirm();
                    break;
                case EscTarget.PanelBack:
                case EscTarget.PanelClose:
                    hud.Front.SystemBack();
                    if (InputProbe.Enabled)
                    {
                        InputProbe.Log("system_panel " + hud.Front.Sys.Page);
                    }
                    break;
                case EscTarget.TextField:
                    if (EventSystem.current != null)
                    {
                        EventSystem.current.SetSelectedGameObject(null);
                    }
                    break;
                case EscTarget.Drag:
                    if (hud.CancelDrag != null)
                    {
                        hud.CancelDrag();
                    }
                    break;
                case EscTarget.Transient:
                    hud.CloseTransient();
                    break;
                case EscTarget.ToolStep:
                    break;
                case EscTarget.ToolMode:
                    SetMode(InteractionMode.Normal);
                    break;
                case EscTarget.Sheet:
                    hud.Panels.Close();
                    break;
                case EscTarget.OpenPanel:
                    hud.Front.OpenSystem(SystemPage.Main);
                    InputProbe.Log("system_panel Main");
                    break;
            }
        }

        private void HandleGlobalKeys()
        {
            bool system = hud.Front.SystemOpen;
            bool confirm = hud.Front.ConfirmOpen;
            bool text = hud.KeyboardCaptured;
            ApplyFollowHold(InputGate.GameInputBlocked(menuOpen, system, confirm, text));
            if (hud.Front.StaffOpen || hud.Front.WorkshopOpen)
            {
                if (!text && input.Cancel.WasPressedThisFrame()) hud.Front.StageBack();
                return;
            }
            if (menuOpen && hud.Front.RelicRewardOpen)
            {
                hud.Front.RewardInput(input.Cancel.WasPressedThisFrame());
                return;
            }
            if (menuOpen && !confirm && !text && (input.Settings.WasPressedThisFrame() ||
                (hud.Front.MenuAudioOpen && input.Cancel.WasPressedThisFrame())))
            {
                hud.Front.ToggleMenuAudio();
                return;
            }
            if (input.Cancel.WasPressedThisFrame())
            {
                HandleEsc(confirm, text);
            }
            if (menuOpen || confirm || text)
            {
                // The main screen, a question and a text field take every other key.
                return;
            }
            if (system)
            {
                // Behind the system panel the game's keys are off. P still pauses (as it did behind the old settings
                // sheet) and F10 switches between the panel's settings and the game.
                if (input.Pause.WasPressedThisFrame())
                {
                    TogglePause();
                }
                if (input.Settings.WasPressedThisFrame())
                {
                    hud.Front.ToggleSystemSettings();
                }
                return;
            }
            if (!world.StageRules && input.Recall.WasPressedThisFrame())
            {
                RecallPlayer();
            }
            if (!world.StageRules && input.Upgrades.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Skills);
            }
            if (!world.StageRules && input.Build.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Build);
            }
            if (!world.StageRules && input.Recruit.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Recruit);
            }
            if (!world.StageRules && input.Crew.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Crew);
            }
            if (input.MapToggle.WasPressedThisFrame())
            {
                if (world.StageRules && hud.Front.ColonyButtonRect != null) hud.Front.ToggleColonyMap();
                else hud.Panels.Toggle(PanelId.Map);
            }
            if (input.Log.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Log);
            }
            if (input.Settings.WasPressedThisFrame())
            {
                // Settings are a page of the system panel now (storyboard S7 3): F10 goes straight to it.
                hud.Front.OpenSystem(SystemPage.Settings);
            }
            if (input.Pause.WasPressedThisFrame())
            {
                TogglePause();
            }
            if (input.FocusPlayer.WasPressedThisFrame())
            {
                hud.NoteKeyUsed(GameAction.FocusPlayer);
                SetFreeCamera(false);
            }
            if (input.QuickSave.WasPressedThisFrame())
            {
                SaveGame();
            }
            if (input.QuickLoad.WasPressedThisFrame())
            {
                LoadGame();
            }
            if (input.Debug.WasPressedThisFrame())
            {
                hud.TogglePerf();
            }
            if (input.HideHud.WasPressedThisFrame())
            {
                hud.ToggleChrome();
            }
            if (input.ConfineCursor.WasPressedThisFrame())
            {
                SetFreeCamera(!cursorConfined);
                hud.ShowToast(defs.Loc.T(cursorConfined ? "toast.cursor_confined" : "toast.cursor_free"), Theme.Cyan);
            }
            if (!world.StageRules && input.CallAll.WasPressedThisFrame())
            {
                for (int i = 0; i < world.Crew.Workers.Count; i++)
                {
                    world.Crew.Call(world.Crew.Workers[i]);
                }
            }
        }

        // Record each edge at the physical mouse position. Several edges can arrive
        // before a single Update. Sampling only the last position loses short clicks.
        private readonly List<(Vector2 screen, bool down)> stageEdges = new List<(Vector2, bool)>(4);
        private WorldPoint pressedGround;
        internal event Action<PlayerCommand> StageAimIssued;
        private readonly List<RaycastResult> stageUiHits = new List<RaycastResult>();
        private PointerEventData stagePointer;
        private EventSystem stageEventSystem;

        private void RecordStageEdge(InputAction.CallbackContext context)
        {
            if (world == null || !world.StageRules || menuOpen || mode != InteractionMode.Normal) return;
            Vector2 at = context.control.device is Mouse mouse ? mouse.position.ReadValue() : input.PointerPosition;
            stageEdges.Add((at,context.performed));
        }

        private bool OverStageUi(Vector2 screen)
        {
            // Update can run before the UI module updates its hover cache.
            var system = EventSystem.current;
            if (system == null) return false;
            if (stageEventSystem != system)
            {
                stageEventSystem = system;
                stagePointer = new PointerEventData(system);
            }
            stagePointer.Reset();
            stagePointer.position = screen;
            system.RaycastAll(stagePointer, stageUiHits);
            bool over = stageUiHits.Count != 0;
            stageUiHits.Clear();
            return over;
        }

        private void ProcessStageClicks()
        {
            if (world.StageRules && !menuOpen && mode == InteractionMode.Normal &&
                !hud.Front.StageHubOpen && !hud.Front.StagePageOpen && !hud.Front.SystemOpen && !hud.Front.ConfirmOpen && !hud.KeyboardCaptured)
            {
                // Process input against the frame the player saw, before fast-forward
                // can advance the camera or land the old command's impact.
                foreach (var edge in stageEdges)
                {
                    bool over = OverStageUi(edge.screen);
                    if (edge.down && !over)
                        pressedGround = cameraCtl.ScreenToWorld(edge.screen);
                    TickPanGesture(edge.screen, over, pressedGround, edge.down, !edge.down);
                }
                if (leftGesture.Active)
                    TickPanGesture(input.PointerPosition, false, pressedGround, false, false);
            }
            else if (world.StageRules && leftGesture.Active)
            {
                leftGesture.Cancel();
                cameraCtl.ExternalDrag = false;
            }
            stageEdges.Clear();
        }

        private void HandleWorldPointer()
        {
            bool overUi = hud.PointerOverUi;
            Vector2 screen = input.PointerPosition;
            WorldPoint p = cameraCtl.ScreenToWorld(screen);
            cursor.BeginMarkers();
            cursor.TickEcho();
            DrawQueueMarkers();
            if (!world.StageRules)
                TickPanGesture(screen, overUi, p, input.LeftClick.WasPressedThisFrame(),
                    input.LeftClick.WasReleasedThisFrame() || !input.LeftClick.IsPressed());
            if (world.StageRules)
            {
                PointerStage(leftGesture.Active && !leftGesture.Dragging ? pressedGround : p, overUi);
                cursor.EndMarkers();
                return;
            }
            if (overUi)
            {
                // A world tooltip must not linger once the pointer is on a panel (only UI tips may show there).
                if (!hud.UiHover)
                {
                    hud.HoverText = null;
                }
                cursor.HideBrush();
                if (mode == InteractionMode.Normal)
                {
                    cursor.HideRect();
                }
                cursor.EndMarkers();
                return;
            }
            hud.HoverText = null;
            hud.UiHover = false;
            switch (mode)
            {
                case InteractionMode.Normal:
                    PointerNormal(p);
                    break;
                case InteractionMode.BuildOutpost:
                    PointerBuildOutpost(p);
                    break;
                case InteractionMode.Demolish:
                    PointerDemolish(p);
                    break;
            }
            cursor.EndMarkers();
        }

        private GameWorld heldDigWorld;
        private PlayerCommand heldDigOrder;
        private int heldDigRun;

        private bool CanHoldDig()
        {
            if (world == null || !world.StageRules || world.StagePhase != StagePhase.Running ||
                world.ReturningToPost || world.Player.StageOut || !world.Player.CanStartMining ||
                (heldDigWorld != null && (heldDigWorld != world || heldDigRun != world.StageRuns)) ||
                (!Application.isFocused && !Application.isBatchMode) || !moveInput.DigHold.IsPressed() ||
                paused || mode != InteractionMode.Normal || menuOpen || hud.KeyboardCaptured ||
                hud.PointerOverUi || hud.Panels.Open != PanelId.None || hud.Front.SystemOpen ||
                hud.Front.ConfirmOpen || hud.Front.StagePageOpen || hud.Front.StageFading ||
                hud.Front.ColonyMapOpen || leftGesture.Active || input.LeftClick.IsPressed() ||
                input.MiddleClick.IsPressed() || input.RightClick.IsPressed() ||
                input.LeftClick.WasReleasedThisFrame() || input.RightClick.WasPressedThisFrame() ||
                input.MiddleClick.WasReleasedThisFrame() || input.Cancel.WasPressedThisFrame()) return false;
            var at = input.PointerPosition;
            return at.x >= 0 && at.y >= 0 && at.x < ViewSize.Width && at.y < ViewSize.Height;
        }

        private void StopHeldDig()
        {
            // Never touch a separately ordered action or interrupt an already committed swing.
            if (heldDigWorld != null && heldDigWorld == world && heldDigRun == world.StageRuns && heldDigOrder != null)
            {
                var p = world.Player;
                if (p.Current == heldDigOrder && heldDigOrder.Phase != CommandPhase.Acting && p.Queue.Count == 0)
                    p.CancelAll(world);
                else p.Queue.Remove(heldDigOrder);
            }
            heldDigWorld = null;
            heldDigOrder = null;
        }

        private void TickHeldDig(WorldPoint pointer)
        {
            // Only a fresh press can start a new sequence. A modal, sale, speed pause or
            // exhausted bag ends it even if the user keeps the key down through the change.
            if (heldDigWorld == null && !moveInput.DigHold.WasPressedThisFrame()) return;
            var p = world.Player;
            if (!CanHoldDig() || heldDigOrder?.Phase == CommandPhase.Failed ||
                (p.Current != null && p.Current.Type != PlayerCommandType.Mine))
            {
                StopHeldDig();
                return;
            }
            heldDigWorld = world;
            heldDigRun = world.StageRuns;
            if (p.PendingCount != 0 || p.IsSwinging || p.Job != null || !p.ReadyToStrike(world) ||
                ((p.Motor.Airborne || p.Motor.SinkPending(world.Nav)) &&
                 (aimTy + .5) * WorldConstants.CellSize <= p.Motor.Y)) return;
            // Use the same resolved face, walking rules, stamina and reward as a single click.
            // No backlog can form, even if the aim moves while the pick is falling.
            heldDigOrder = p.EnqueueAimedMine(aimTx, aimTy, pointer.x, pointer.y);
            if (heldDigOrder == null) StopHeldDig();
            else ReserveStrike(heldDigOrder, aimTx, aimTy);
        }

        /// <summary>
        /// Stage rules: a left click digs towards the pointer (TickPanGesture tells
        /// a click from a drag of the view), the right button sends him there (OrderAt). The outline shows where
        /// a click would land now. Automatic mining never captures the pointer.
        /// </summary>
        private void PointerStage(WorldPoint p, bool overUi)
        {
            hud.UiHover = overUi && hud.UiHover;
            if (!overUi)
            {
                hud.HoverText = null;
            }
            cursor.HideRect();
            PlayerAgent pl = world.Player;
            bool running = mode == InteractionMode.Normal && !hud.Front.WorkshopOpen &&
                world.StagePhase == StagePhase.Running && !world.ReturningToPost && !pl.StageOut;
            if (hud.Front.PlacingCrewSign)
            {
                StopHeldDig();
                cursor.HideBrush();
                cursor.HideReserve();
                AimInReach = false;
                aimShownFrame = -1;
                if (!running || input.RightClick.WasPressedThisFrame()) hud.Front.CancelCrewSign();
                else hud.Front.AimCrewSign(p.CellX, p.CellY, !overUi);
                return;
            }
            DrawReservation(running);
            if (overUi || !running)
            {
                StopHeldDig();
                cursor.HideBrush();
                return;
            }
            if (input.RightClick.WasPressedThisFrame())
            {
                OrderAt(p);
            }
            // The place a left click would dig, as the click itself resolves it (StageDigAim). Bright when he can strike it
            // from where he stands, dim when he has to go there first. Never highlight a rejected target.
            AimInReach = false;
            if (pl.CanStartMining && StageAimAt(p))
            {
                TickHeldDig(p);
                MiningShape shape = MiningTargeting.BuildShape(world, pl, defs.GetTool(pl.ToolId), aimTx, aimTy);
                bool here = StageDigAim.CanHit(world, pl, pl.Motor.X, pl.Motor.Y, aimTx, aimTy);
                AimInReach = here;
                aimShownFrame = Time.frameCount;
                if (heatFrame != aimFrame)
                {
                    heatFrame = aimFrame;
                    AimNearMagma = StageDigAim.OpensMagma(world, shape) && TerrainView != null && TerrainView.CanShowClue(aimTx,aimTy);
                }
                cursor.ShowRing((aimTx + 0.5) * WorldConstants.CellSize, (aimTy + 0.5) * WorldConstants.CellSize,
                    shape.Size * 0.5 * WorldConstants.CellSize, AimNearMagma ? Theme.Danger : here ? Theme.Bone : Theme.Mid);
            }
            else
            {
                // A chain can remove the face before the player lands on the newly exposed
                // floor. Don't reserve a stale target in midair. Check the aim on landing.
                if (heldDigWorld != null && !pl.IsSwinging && !pl.Motor.Airborne && !pl.Motor.SinkPending(world.Nav))
                    StopHeldDig();
                cursor.HideBrush();
            }
        }

        private long aimFromX = long.MinValue;
        private long aimFromY;
        private double aimFootX;
        private double aimFootY;
        private int aimFrame;
        private long aimEpoch;
        private bool aimOk;
        private int aimShownFrame = -1;
        internal bool AimInReach { get; private set; }
        private int heatFrame = -1;
        internal bool AimNearMagma { get; private set; }
        private long aimTx;
        public bool ExploreAim(out long x, out long y)
        {
            x = aimTx;
            y = aimTy;
            return aimOk && aimShownFrame == Time.frameCount && hud != null && !hud.PointerOverUi;
        }
        private long aimTy;

        /// <summary>
        /// The pointer's StageDigAim answer, worked out again only when the pointer enters another cell, my miner moves,
        /// the ground changes, or after a few frames: the ring costs nothing while the pointer rests.
        /// </summary>
        private bool StageAimAt(WorldPoint p)
        {
            AgentMotor m = world.Player.Motor;
            long epoch = world.Terrain.ContentEpoch + world.Terrain.TotalCellsRemoved;
            if (p.CellX == aimFromX && p.CellY == aimFromY && m.X == aimFootX && m.Y == aimFootY && epoch == aimEpoch && Time.frameCount - aimFrame < 6)
            { return aimOk; }
            aimFromX = p.CellX;
            aimFromY = p.CellY;
            aimFootX = m.X;
            aimFootY = m.Y;
            aimEpoch = epoch;
            aimFrame = Time.frameCount;
            aimOk = StageDigAim.Resolve(world, world.Player, p.x, p.y, out aimTx, out aimTy, out _, out _, out _);
            return aimOk;
        }

        /// <summary>The reserved place's ring while its Mine order is waiting, under way or walking there.</summary>
        private void DrawReservation(bool running)
        {
            PlayerAgent pl = world.Player;
            if (reserved != null && (!running || (pl.Current != reserved && !pl.Queue.Contains(reserved))))
            {
                reserved = null;
            }
            if (reserved == null || !StageDigAim.IsTarget(world, pl, reserved.StrikeX, reserved.StrikeY))
            {
                cursor.HideReserve();
                return;
            }
            reserveX = (reserved.StrikeX + 0.5) * WorldConstants.CellSize;
            reserveY = (reserved.StrikeY + 0.5) * WorldConstants.CellSize;
            cursor.ShowReserve(reserveX, reserveY, reserveRadius, ReserveRing);
        }

        /// <summary>
        /// Stage rules, a left click: dig there. The place is reserved (one only: a new click replaces it) and my miner
        /// strikes the face, opening a route to a buried point if needed. A new
        /// aim can interrupt the wind-up, but a committed strike always settles.
        /// </summary>
        private void StageStrikeAt(WorldPoint p)
        {
            if (world.ReturningToPost) return;
            PlayerAgent pl = world.Player;
            if (world.StagePhase != StagePhase.Running || pl.StageOut)
            { return; }
            if (!pl.CanStartMining)
            {
                hud.RefuseDig(pl.Backpack.IsFull ? "fail.backpack_full" : "fail.no_stamina", p.CellX, p.CellY);
                MineAudio.Cue("reject");
                return;
            }
            // An invalid click must neither cancel a valid route nor reserve a blocked cell.
            PlayerCommand c = pl.ClickMine(world, p.x, p.y, speed);
            if (c == null)
            {
                InputProbe.Log("stage dig_refused");
                return;
            }
            StageAimIssued?.Invoke(c);
            ReserveStrike(c, c.StrikeX, c.StrikeY);
            InputProbe.Log("stage dig " + InputProbe.F(p.x) + " " + InputProbe.F(p.y));
        }

        private void ReserveStrike(PlayerCommand c, long ex, long ey)
        {
            PlayerAgent pl = world.Player;
            reserved = c;
            reserveX = (ex + 0.5) * WorldConstants.CellSize;
            reserveY = (ey + 0.5) * WorldConstants.CellSize;
            reserveRadius = MiningTargeting.BuildShape(world, pl, defs.GetTool(pl.ToolId), ex, ey).Size * 0.5 * WorldConstants.CellSize;
        }

        /// <summary>Last resort for ground far from any opening: the face met on the straight way to my miner, who stands in open space.</summary>
        private bool FaceTowardPlayer(long cx, long cy)
        {
            AgentMotor m = world.Player.Motor;
            long px = DMath.CellOfMeters(m.X);
            long py = DMath.CellOfMeters(m.Y + defs.Balance.agentHeightMeters * 0.5);
            return TerrainQuery.FaceToward(world.Terrain, cx, cy, px, py, out strikeToX, out strikeToY);
        }

        private void DrawQueueMarkers()
        {
            // My miner's own digs only, as Bone rings (Amber is money; critique round 2, I4): the one under way at
            // half strength, the ones waiting their turn fainter.
            PlayerAgent pl = world.Player;
            if (pl.Current != null && (pl.Current.Type == PlayerCommandType.Mine || pl.Current.Type == PlayerCommandType.Dig))
            {
                cursor.Marker(pl.Current.CellX, pl.Current.CellY, hud.QueueChipHot ? DigRingHot : DigRing);
            }
            for (int i = 0; i < pl.Queue.Count; i++)
            {
                if (pl.Queue[i].Type == PlayerCommandType.Mine || pl.Queue[i].Type == PlayerCommandType.Dig)
                {
                    cursor.Marker(pl.Queue[i].CellX, pl.Queue[i].CellY, hud.QueueChipHot ? DigRingHot : DigRingQueued);
                }
            }
        }

        /// <summary>
        /// The worker under the pointer: only the workers the crew's spatial hash keeps near it are looked at (the hash
        /// is rebuilt every half second of game time, so the search reaches a little further than a body). Of several,
        /// the earliest hired.
        /// </summary>
        private WorkerAgent WorkerAt(WorldPoint p)
        {
            double halfWidth = defs.Balance.agentWidthMeters * 0.5;
            double height = defs.Balance.agentHeightMeters;
            nearPointer.Clear();
            world.Crew.QueryNear(p.x, p.y, height + 2.0, nearPointer);
            WorkerAgent best = null;
            for (int i = 0; i < nearPointer.Count; i++)
            {
                WorkerAgent a = nearPointer[i];
                if (Math.Abs(p.x - a.Motor.X) < halfWidth && p.y >= a.Motor.Y && p.y <= a.Motor.Y + height && (best == null || a.Id < best.Id))
                {
                    best = a;
                }
            }
            nearPointer.Clear();
            return best;
        }

        /// <summary>True when the hover text was built from these same values (then it is kept as it is).</summary>
        private bool SameHover(int kind, long a, long b, long c, long d)
        {
            if (kind == hoverKind && a == hoverA && b == hoverB && c == hoverC && d == hoverD && hoverText != null)
            { return true; }
            hoverKind = kind;
            hoverA = a;
            hoverB = b;
            hoverC = c;
            hoverD = d;
            return false;
        }

        /// <summary>True when the mode hint was built from these same values and is still the hint (then it is kept).</summary>
        private bool SameHint(int kind, long a, long b, long c, string reason)
        {
            kind += defs.Loc.IsKorean ? 0 : 16;
            if (kind == hintKind && a == hintA && b == hintB && c == hintC && ReferenceEquals(reason, hintReason) && !string.IsNullOrEmpty(modeHint))
            { return true; }
            hintKind = kind;
            hintA = a;
            hintB = b;
            hintC = c;
            hintReason = reason;
            return false;
        }

        /// <summary>The depth as Fmt.Depth writes it, as a number: centimetres under 1 km, metres from there.</summary>
        private static long DepthKey(double meters)
        {
            return meters < 1000.0 ? (long)Math.Round(meters * 100.0) : 1000000000L + (long)Math.Round(meters);
        }

        private void PointerNormal(WorldPoint p)
        {
            Localization loc = defs.Loc;
            long cx = p.CellX;
            long cy = p.CellY;
            Facility f = world.Facilities.FacilityAtPoint(p.x, p.y, 1.2);
            WorkerAgent hoveredWorker = WorkerAt(p);
            bool solid = world.Terrain.IsSolid(cx, cy);
            int lang = loc.IsKorean ? 0 : 16;
            if (hoveredWorker != null)
            {
                cursor.HideBrush();
                if (!SameHover(1 + lang, hoveredWorker.Id, (long)hoveredWorker.State, hoveredWorker.Backpack.MassGrams, hoveredWorker.Backpack.CapacityGrams))
                {
                    hoverText = hoveredWorker.Name(loc.IsKorean) + "\n" + loc.T("state." + hoveredWorker.State) + " · " + Fmt.Mass(hoveredWorker.Backpack.MassGrams) + "/" + Fmt.Mass(hoveredWorker.Backpack.CapacityGrams) + "\n" + loc.T("hint.lclick_select");
                }
                hud.HoverText = hoverText;
            }
            else if (f != null && !solid)
            {
                cursor.HideBrush();
                if (!SameHover(2 + lang, f.id, (long)f.kind, 0, 0))
                {
                    // The name alone: what a right click does here is learnt by doing it once.
                    hoverText = loc.T("facility." + f.kind);
                }
                hud.HoverText = hoverText;
            }
            else if (solid && world.IsBridgeCell(cx, cy))
            {
                // A bridge's planks: no dig outline, they are walked on (a right click goes there).
                cursor.HideBrush();
                if (!SameHover(5 + lang, DepthKey(-p.y), 0, 0, 0))
                {
                    hoverText = loc.T("build.name.bridge") + "\n" + Fmt.Depth(-p.y);
                }
                hud.HoverText = hoverText;
            }
            else if (solid && !terrainRenderer.IsRevealed(cx, cy))
            {
                // Too far from any open space to see what the rock holds: the outline goes to the face a click would strike.
                long ux;
                long uy;
                if (StrikeCellAt(cx, cy, false, out ux, out uy))
                {
                    long ux0;
                    long uy0;
                    long ux1;
                    long uy1;
                    MiningTargeting.BuildShape(world, world.Player, defs.GetTool(world.Player.ToolId), ux, uy).Bounds(out ux0, out uy0, out ux1, out uy1);
                    cursor.ShowBrush(ux0, uy0, ux1, uy1, Theme.Bone);
                    cursor.ShowLeash(p.x, p.y);
                }
                else
                {
                    cursor.HideBrush();
                }
                if (!SameHover(3 + lang, DepthKey(-p.y), 0, 0, 0))
                {
                    // Unseen ground already looks unseen: only the depth is worth a glance.
                    hoverText = Fmt.Depth(-p.y);
                }
                hud.HoverText = hoverText;
            }
            else if (solid)
            {
                // The outline is what one left click removes: one swing at the open face nearest to the pointer.
                byte mat = world.Terrain.GetMaterial(cx, cy);
                MaterialDef d = defs.Materials.Get(mat);
                ToolDef tool = defs.GetTool(world.Player.ToolId);
                long ex;
                long ey;
                bool exposed = StrikeCellAt(cx, cy, false, out ex, out ey);
                MiningShape shape = MiningTargeting.BuildShape(world, world.Player, tool, ex, ey);
                long x0;
                long y0;
                long x1;
                long y1;
                shape.Bounds(out x0, out y0, out x1, out y1);
                MaterialDef struck = exposed ? defs.Materials.Get(world.Terrain.GetMaterial(ex, ey)) : d;
                bool tooHard = struck != null && struck.Hardness > world.Player.Power;
                // Bone over every ground (green vanished on the grass), Danger for rock too hard (critique round 3, C6).
                Color c = !exposed ? Theme.Mid : (tooHard ? Theme.Danger : Theme.Bone);
                cursor.ShowBrush(x0, y0, x1, y1, c);
                cursor.ShowLeash(p.x, p.y);
                if (!SameHover(4 + lang, mat, DepthKey(-p.y), (long)(world.SellMultiplierPermille * 10), tooHard ? 1 : 0))
                {
                    string price = d != null ? Fmt.Money(SaleService.PriceOf(d, 1, world.SellMultiplierPermille)) : "";
                    hoverText = (d != null ? d.Name(loc.IsKorean) : "?") + "  · " + loc.F("hint.material", d != null ? d.Hardness : 0, d != null ? Fmt.Mass(d.MassGrams) : "", price) + "\n" + Fmt.Depth(-p.y) + (tooHard ? "\n<color=#FF6B5C>" + loc.T("fail.too_hard") + "</color>" : "\n" + loc.T("hint.dig"));
                }
                hud.HoverText = hoverText;
            }
            else
            {
                cursor.HideBrush();
            }
            if (input.RightClick.WasPressedThisFrame())
            {
                OrderAt(p);
            }
        }

        /// <summary>
        /// The cell one left click strikes: the open face nearest to the pointed cell (a few cells away at most), or else
        /// the nearest face my miner can break within the dig reach of the pointer. False when there is none (the out
        /// cell is then the pointed one). The pointer asks every frame, so the answer is kept for a few frames per cell;
        /// a click asks afresh.
        /// </summary>
        private bool StrikeCellAt(long cx, long cy, bool fresh, out long tx, out long ty)
        {
            if (!fresh && cx == strikeFromX && cy == strikeFromY && Time.frameCount - strikeFrame < 6)
            {
                tx = strikeToX;
                ty = strikeToY;
                return strikeFound;
            }
            strikeFromX = cx;
            strikeFromY = cy;
            strikeFrame = Time.frameCount;
            strikeTooHard = false;
            strikeFound = TerrainQuery.FindNearestExposed(world.Terrain, cx, cy, 8, out strikeToX, out strikeToY);
            if (!strikeFound)
            {
                bool anySolid;
                DigTargeting.Scan(world, cx, cy, DigTargeting.HalfCells(world), world.Player.Power, digScratch, out anySolid, out strikeTooHard);
                if (digScratch.Count > 0)
                {
                    strikeToX = digScratch[0].X;
                    strikeToY = digScratch[0].Y;
                    strikeFound = true;
                }
                else if (TerrainQuery.FindNearestFace(world.Terrain, cx, cy, TerrainQuery.FaceRadius, TerrainQuery.FaceStride, out strikeToX, out strikeToY) || FaceTowardPlayer(cx, cy))
                {
                    // Buried ground: the strike goes to the nearest open face instead of being refused.
                    strikeFound = true;
                }
                else
                {
                    strikeToX = cx;
                    strikeToY = cy;
                }
            }
            tx = strikeToX;
            ty = strikeToY;
            return strikeFound;
        }

        /// <summary>What the right button does at this place in the world (automation: the same order, without the mouse).</summary>
        public void RightClickAt(double x, double y)
        {
            OrderAt(new WorldPoint(x, y));
        }

        /// <summary>
        /// The right button: the camp or an outpost = walk there and sell, the terminal = walk there and open upgrades,
        /// anywhere else = walk there (to the nearest place to stand, for ground). Digging is the left button's (DigAt).
        /// </summary>
        private void OrderAt(WorldPoint p)
        {
            if (hud.Front.PlacingCrewSign) { hud.Front.CancelCrewSign(); return; }
            if (world.DispatchOnly || hud.Front.WorkshopOpen) return;
            long cx = p.CellX;
            long cy = p.CellY;
            Facility f = world.Facilities.FacilityAtPoint(p.x, p.y, 1.2);
            bool solid = world.Terrain.IsSolid(cx, cy);
            if (f != null && !solid && (f.IsSalePoint || f.kind == FacilityKind.UpgradeTerminal))
            {
                if (f.IsSalePoint)
                {
                    world.Player.IssueSell(world, f);
                    InputProbe.Log("order sell " + f.kind);
                }
                else
                {
                    world.Player.IssueInteract(world, f);
                    InputProbe.Log("order interact " + f.kind);
                }
                return;
            }
            Bridge deck = solid ? world.BridgeAt(p.x, p.y) : null;
            if (deck != null && world.IsBridgeCell(cx, cy))
            {
                // Planks are walked on, never dug: a click on the deck means "go and stand there".
                world.Player.IssueMove(world, p.x, deck.TopNy * WorldConstants.NavCellMeters);
                InputProbe.Log("order move_bridge " + InputProbe.F(p.x));
                return;
            }
            world.Player.IssueMove(world, p.x, p.y);
            // The click is answered where it sends him.
            cursor.Echo(cx, cy);
            InputProbe.Log("order move " + InputProbe.F(p.x) + " " + InputProbe.F(p.y));
        }

        /// <summary>
        /// The left button on ground in the normal view: walk within reach and strike it ONCE (more clicks wait their
        /// turn, up to the queue limit). Open space and the planks of a bridge: nothing.
        /// </summary>
        private void DigAt(WorldPoint p)
        {
            Localization loc = defs.Loc;
            long cx = p.CellX;
            long cy = p.CellY;
            if (!world.Terrain.IsSolid(cx, cy) || world.IsBridgeCell(cx, cy))
            { return; }
            long tx;
            long ty;
            if (!StrikeCellAt(cx, cy, true, out tx, out ty))
            {
                hud.ShowToast(loc.T(DigTargeting.AnyProtected(world, cx, cy) ? "fail.foundation" : (strikeTooHard ? "fail.too_hard" : "fail.not_exposed")), Theme.Red);
                InputProbe.Log("order dig_refused");
                return;
            }
            if (!world.Player.EnqueueMine(tx, ty))
            {
                hud.ShowToast(loc.F("toast.queue_full", world.Player.QueueLimit), Theme.Red);
                InputProbe.Log("order dig_queue_full");
                return;
            }
            // One click, one strike: the click is answered where it strikes.
            cursor.Echo(tx, ty);
            InputProbe.Log("order dig " + InputProbe.F(p.x) + " " + InputProbe.F(p.y));
        }

        /// <summary>
        /// The left button on the world: a drag moves the view (past PointerGesture.DragThresholdPixels), a click digs
        /// (ClickAt). A press that starts on the HUD or a window belongs to it and starts nothing here.
        /// </summary>
        private void TickPanGesture(Vector2 screen, bool overUi, WorldPoint p, bool pressed, bool released)
        {
            if (mode != InteractionMode.Normal)
            {
                leftGesture.Cancel();
                cameraCtl.ExternalDrag = false;
                return;
            }
            if (pressed && !overUi)
            {
                leftGesture.Begin(screen);
            }
            if (!leftGesture.Active)
            { return; }
            bool wasDragging = leftGesture.Dragging;
            Vector2 d = leftGesture.Move(screen);
            if (leftGesture.Dragging)
            {
                if (!wasDragging)
                {
                    InputProbe.Log("pan_begin");
                }
                cameraCtl.ExternalDrag = true;
                cameraCtl.PanByPixels(d);
            }
            if (released)
            {
                bool dragged = leftGesture.Dragging;
                bool click = leftGesture.End();
                cameraCtl.ExternalDrag = false;
                if (dragged)
                {
                    InputProbe.Log("pan_end " + InputProbe.F(cameraCtl.FocusX) + " " + InputProbe.F(cameraCtl.FocusY));
                }
                if (click && !overUi)
                {
                    ClickAt(p);
                }
            }
        }

        /// <summary>A left click selects one destination under stage rules and queues a dig otherwise.</summary>
        public void JoinDispatch()
        {
            if (world == null || !world.JoinDispatch()) return;
            hud.Front.CloseWorkshop();
            stageEdges.Clear();
            leftGesture.Cancel();
            StopHeldDig();
            cameraCtl.ExternalDrag = false;
            cameraCtl.ReturnToPlayer();
            SaveGame(true);
        }

        internal void CancelSignGesture()
        {
            // Cancelling with the mouse still down must not turn its
            // eventual release into a mining order.
            leftGesture.Cancel();
            cameraCtl.ExternalDrag=false;
        }

        internal void ClickAt(WorldPoint p)
        {
            if (world.StageRules)
            {
                if (hud.Front.PlacingCrewSign) { hud.Front.PlaceCrewSign(p.CellX,p.CellY); return; }
                if (world.DispatchOnly || hud.Front.WorkshopOpen) return;
                StageStrikeAt(p);
                return;
            }
            DigAt(p);
        }

        /// <summary>
        /// The area tool is gone, but a save may still hold areas the player drew: CrewManager.SetZone(manual) leaves those
        /// ManualOrder and not Directed, while the director's areas are Directed and never ManualOrder. Nothing in the game
        /// could take a drawn area away any more, so those workers go back to free work when a world starts.
        /// </summary>
        private void ReleaseManualAreas()
        {
            List<WorkerAgent> crew = world.Crew.Workers;
            int n = 0;
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                if (a.HasZone && a.ManualOrder && !a.Directed)
                {
                    world.Crew.SetOrder(a, WorkOrderMode.Auto);
                    n++;
                }
            }
            if (n > 0)
            {
                Debug.Log("[DeepMine] Manual work areas released on load: " + n);
            }
        }

        /// <summary>The bought instant return (G or the card button): my miner only, backpack kept, no waiting time.</summary>
        public void RecallPlayer()
        {
            RecallResult r = world.TryRecallPlayer();
            InputProbe.Log("recall " + r);
            if (r == RecallResult.Done)
            {
                MineAudio.Cue("return");
                world.NoteIntervention(InterventionKind.Recall);
                cameraCtl.ReturnToPlayer();
                hud.ShowToast(defs.Loc.T("toast.recalled"), Theme.Gold);
                return;
            }
            if (r == RecallResult.Locked && Time.unscaledTime - recallToastAt > 3f)
            {
                recallToastAt = Time.unscaledTime;
                hud.ShowToast(defs.Loc.T("toast.recall_locked"), Theme.Red);
            }
        }

        private void PointerBuildOutpost(WorldPoint p)
        {
            Localization loc = defs.Loc;
            if (input.RightClick.WasPressedThisFrame())
            {
                SetMode(InteractionMode.Normal);
                return;
            }
            outpostPlan = world.PlanOutpost(p);
            cursor.ShowOutpostPlan(outpostPlan);
            string reason = outpostPlan.ReasonKey != null ? loc.T(outpostPlan.ReasonKey) : loc.T("build.ok");
            if (!SameHint(2, outpostPlan.Cost, 0, 0, outpostPlan.ReasonKey))
            {
                modeHint = loc.F("mode.outpost", Fmt.Money(outpostPlan.Cost), reason);
            }
            if (!input.LeftClick.WasPressedThisFrame())
            { return; }
            if (!outpostPlan.Valid)
            {
                hud.ShowToast(reason, Theme.Red);
                return;
            }
            Facility built = world.BuildOutpost(outpostPlan);
            if (built != null)
            {
                world.NoteIntervention(InterventionKind.BuildOutpost);
                hud.ShowToast(loc.T("toast.outpost_built"), Theme.Cyan);
                SetMode(InteractionMode.Normal);
            }
        }

        private void PointerDemolish(WorldPoint p)
        {
            Localization loc = defs.Loc;
            if (input.RightClick.WasPressedThisFrame())
            {
                SetMode(InteractionMode.Normal);
                return;
            }
            modeHint = loc.T("mode.demolish");
            Facility f = world.Facilities.FacilityAtPoint(p.x, p.y, 1.2);
            Bridge deck = world.BridgeAt(p.x, p.y);
            if (deck != null)
            {
                cursor.ShowRect(deck.Nx0 * WorldConstants.NavCellMeters, (deck.TopNy - 1) * WorldConstants.NavCellMeters, (deck.Nx1 + 1) * WorldConstants.NavCellMeters, deck.TopNy * WorldConstants.NavCellMeters, Theme.Red);
            }
            else if (f != null && f.kind == FacilityKind.Outpost)
            {
                cursor.ShowRect(f.x - f.halfWidth, f.y, f.x + f.halfWidth, f.y + 2.2, Theme.Red);
            }
            else
            {
                cursor.HideRect();
            }
            if (!input.LeftClick.WasPressedThisFrame())
            { return; }
            if (deck != null)
            {
                world.DemolishBridge(deck);
                world.NoteIntervention(InterventionKind.Demolish);
                hud.ShowToast(loc.T("toast.bridge_removed"), Theme.Cyan);
                return;
            }
            if (f != null && f.kind == FacilityKind.Outpost)
            {
                world.DemolishOutpost(f);
                world.NoteIntervention(InterventionKind.Demolish);
                hud.ShowToast(loc.T("toast.outpost_removed"), Theme.Cyan);
            }
        }

        // ------------------------------------------------------------------ IGameUiHost

        public void SetMode(InteractionMode m)
        {
            if (m != mode)
            {
                InputProbe.Log("tool " + m);
            }
            mode = m;
            leftGesture.Cancel();
            cameraCtl.ExternalDrag = false;
            modeHint = "";
            cursor.HideBuild();
            cursor.HideRect();
            cursor.HideBrush();
        }


        public void TogglePause()
        {
            paused = !paused;
            world.Clock.Paused = paused;
        }

        public void SetSpeed(float multiplier)
        {
            speed = Mathf.Clamp(multiplier, 0.1f, 50f);
            // Game time still owed at the old speed is not run at the new one.
            stepDebt = Math.Min(stepDebt, SimStep);
            recentCapacity = 0;
            // Speeds up to the unlocked one (economy.speed) are the player's; anything faster is a developer tool.
            if (speed > (world != null ? world.UnlockedSpeed : 1) + 0.01f)
            {
                world.DevToolsUsed = true;
            }
        }

        public void SaveGame()
        {
            SaveGame(false);
        }

        public void SaveGame(bool quiet)
        {
            if (saveLockReason != null)
            {
                Debug.LogWarning("[DeepMine] Save skipped, slot0 is protected (" + saveLockReason + ")");
                if (!quiet && hud != null)
                {
                    hud.ShowToast(defs.Loc.T("toast.save_locked"), Theme.Red);
                }
                return;
            }
            try
            {
                SaveSystem.WriteAtomic(saveDir, "slot0", SaveSystem.Capture(world, CurrentSettings()));
                if (!quiet)
                {
                    hud.ShowToast(defs.Loc.T("toast.saved"), Theme.Green);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[DeepMine] Save failed: " + e);
                hud.ShowToast(defs.Loc.T("toast.save_failed"), Theme.Red);
            }
        }

        private SettingsSave CurrentSettings()
        {
            SettingsSave s = new SettingsSave();
            s.language = (int)language;
            s.dialogueBubbles = bubbles;
            s.autoReturn = world.Player.AutoReturnEnabled;
            s.zoomIndex = cameraCtl.ZoomIndex;
            return s;
        }

        /// <summary>
        /// slot0 could not be read or applied. Copies slot0 and its backup aside once (slot0.unreadable-&lt;time&gt;) and stops
        /// this session from writing slot0, so a silent new game can not replace the player's progress.
        /// </summary>
        private void ProtectUnreadableSave(string reason)
        {
            if (saveLockReason != null)
            { return; }
            saveLockReason = reason;
            Debug.LogError("[DeepMine] slot0 could not be loaded (" + reason + "); it is kept and this session will not save over it");
            try
            {
                string main = SaveSystem.SlotPath(saveDir, "slot0");
                string copy = SaveSystem.SlotPath(saveDir, "slot0.unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
                if (File.Exists(main))
                {
                    File.Copy(main, copy, false);
                }
                if (File.Exists(main + ".bak"))
                {
                    File.Copy(main + ".bak", copy + ".bak", false);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Unreadable save not copied: " + e.Message);
            }
        }

        public void LoadGame()
        {
            SaveData d = SaveSystem.Read(saveDir, "slot0");
            if (d == null)
            {
                hud.ShowToast(defs.Loc.T("toast.no_save"), Theme.Red);
                return;
            }
            InitAll(d);
            hud.ShowToast(defs.Loc.T("toast.loaded"), Theme.Green);
        }

        /// <summary>Writes the mine as it is into a file of its own; the running slot is not touched.</summary>
        public void KeepSave()
        {
            try
            {
                string slot = SaveSystem.KeptSlot(DateTime.Now, world.Clock.Day, world.Crew.Count, world.Wallet.BalanceCents);
                SaveSystem.WriteAtomic(saveDir, slot, SaveSystem.Capture(world, CurrentSettings()));
                hud.ShowToast(defs.Loc.T("toast.saved"), Theme.Green);
            }
            catch (Exception e)
            {
                Debug.LogError("[DeepMine] Save failed: " + e);
                hud.ShowToast(defs.Loc.T("toast.save_failed"), Theme.Red);
            }
        }

        public void ListKeptSaves(List<SaveEntry> into)
        {
            SaveSystem.ListKept(saveDir, into);
        }

        public void LoadKeptSave(string slot)
        {
            SaveData d = SaveSystem.Read(saveDir, slot);
            if (d == null)
            {
                hud.ShowToast(defs.Loc.T("toast.no_save"), Theme.Red);
                return;
            }
            InitAll(d);
            hud.ShowToast(defs.Loc.T("toast.loaded"), Theme.Green);
        }

        public void DeleteKeptSave(string slot)
        {
            try
            {
                SaveSystem.DeleteKept(saveDir, slot);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Save not deleted: " + e.Message);
            }
        }

        public bool MenuOpen
        {
            get { return menuOpen; }
        }

        public bool HasSave
        {
            get { return SaveSystem.Exists(saveDir, "slot0"); }
        }

        public int TutorialStep
        {
            get { return tutorialStep; }
            set
            {
                if (value == tutorialStep)
                { return; }
                tutorialStep = value;
                WriteTutorial();
            }
        }

        public void StartTutorial()
        {
            hud.Panels.Close();
            TutorialStep = 0;
        }

        public void EndTutorial()
        {
            TutorialStep = -1;
        }

        public void OpenMainMenu()
        {
            if (menuOpen)
            { return; }
            SaveGame(true);
            SetMode(InteractionMode.Normal);
            cursor.HideBrush();
            menuOpen = true;
            ApplyPointerControl();
            hud.SyncFront();
        }

        public void CloseMainMenu()
        {
            if (!menuOpen)
            { return; }
            if (!HasSave) autosaveTimer = defs.Balance.autosaveSeconds;
            menuOpen = false;
            ApplyPointerControl();
            hud.SyncFront();
        }

        public void RestartGame()
        {
            try
            {
                // The mine being given up is kept once, next to the save, in case the restart was a mistake.
                if (SaveSystem.Exists(saveDir, "slot0"))
                {
                    File.Copy(SaveSystem.SlotPath(saveDir, "slot0"), SaveSystem.SlotPath(saveDir, "slot0_before_restart"), true);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Old save not copied before restart: " + e.Message);
            }
            menuOpen = false;
            paused = false;
            speed = 1f;
            // Starting over is the player's own choice: from here the new game may be saved again (the unreadable
            // files stay in their copies made when they failed to load).
            saveLockReason = null;
            // A tutorial under way starts over with the new mine (its later steps ask for things the new mine has not got).
            TutorialStep = TutorialController.AfterRestart(tutorialStep);
            InitAll(null);
            SaveGame(true);
            hud.ShowToast(defs.Loc.T("front.restarted"), Theme.Green);
        }

        public void QuitGame()
        {
            if (!menuOpen || HasSave)
            {
                SaveGame(true);
            }
            Application.Quit();
        }

        public void SetLanguage(Language l)
        {
            if (language == l) return;
            language = l;
            defs.Loc.Current = l;
            if (menuOpen && !HasSave) DeviceSettings.TitleLanguage = l;
            else if (saveLockReason == null) SaveGame(true);
            // Only the labels need rebuilding. Reloading a save here also replaces the
            // world, player and camera, even when switching languages on the title.
            hud.gameObject.SetActive(false);
            Destroy(hud.gameObject);
            hud = NewChild<HudController>("HUD");
            hud.Init(this);
            ApplyPointerControl();
        }

        public void DevAddMoney(long cents)
        {
            world.DevToolsUsed = true;
            world.Wallet.Earn(cents);
        }

        public void DevSpawnWorkers(int count)
        {
            int room = world.WorkerRoom(null);
            if (count > room)
            {
                count = room;
                if (hud != null)
                {
                    hud.ShowToast(defs.Loc.F("toast.crew_full", world.MaxWorkers.ToString("N0", CultureInfo.InvariantCulture)), Theme.Red);
                }
            }
            Facility hq = world.Facilities.HQ;
            for (int i = 0; i < count; i++)
            {
                DebugWorldTools.SpawnWorker(world, (hq != null ? hq.x : 0.0) - 1.5 + (i % 10) * 0.3, 0.0);
            }
        }

        /// <summary>Explicit exception path (shown only when isolated / unreachable): return to HQ with backpack intact.</summary>
        public void EmergencyReturnPlayer()
        {
            world.Player.CancelAll(world);
            world.PlaceAtHQ(world.Player);
            hud.ShowToast(defs.Loc.T("toast.rescued_player"), Theme.Gold);
        }

        public string PerfSummary
        {
            get
            {
                float sum = 0f;
                float max = 0f;
                for (int i = 0; i < frameTimes.Length; i++)
                {
                    sum += frameTimes[i];
                    max = Mathf.Max(max, frameTimes[i]);
                }
                float avg = sum / frameTimes.Length;
                long gc = gcAllocRecorder.Valid ? gcAllocRecorder.LastValue : -1;
                return string.Format(CultureInfo.InvariantCulture,
                    "FPS {0:0} avg {1:0.0}ms max {2:0.0}ms | sim {3:0.00}ms pres {4:0.00}ms | GC/frame {5}B\nworkers {6} visible {7} | chunks loaded {8} modified {9} views {10} | nav chunks {11}\npaths active {12} exp/frame {13} cache hits {14}/{15} | fx {16} | origin rebase {17}\nhierarchy: queries {18} (flat {19}) clusters {20} trees {21} hits {22}/{23} builds {24} dirtied {25} | path ms {26:0.00}\ngoal field: {27} nodes {28} clusters {29} refreshes {30} stale {31} | field queries {32} | sale query work {33:0} | evicted clusters {34} nav chunks {35}",
                    1f / Mathf.Max(0.0001f, avg), avg * 1000f, max * 1000f, LastSimMs, LastPresentMs, gc,
                    world.Crew.Count, characters.VisibleCount, world.Terrain.LoadedChunkCount, world.Terrain.ModifiedChunkCount, terrainRenderer.ActiveViews, world.Nav.ChunkCount,
                    world.Paths.ActiveCount, world.Paths.LastFrameExpansions, world.Paths.CacheHits, world.Paths.TotalQueries, fx.ActiveCount, Origin.RebaseCount,
                    world.Paths.HierarchicalQueries, world.Paths.FlatQueries, world.Hierarchy.ClusterCount, world.Hierarchy.TreeCount, world.Hierarchy.TreeHits, world.Hierarchy.TreeHits + world.Hierarchy.TreeMisses, world.Hierarchy.ClusterBuilds, world.Hierarchy.ClustersDirtied, world.PathMsLastTick,
                    world.Hierarchy.FieldReady ? "ready" : "off", world.Hierarchy.FieldNodeCount, world.Hierarchy.FieldClusterCount, world.Hierarchy.FieldRefreshes, world.Hierarchy.FieldBoundCount, world.Hierarchy.FieldQueries, world.Hierarchy.SaleQueryWorkAvg, world.Hierarchy.ClustersEvicted, world.Nav.ChunksEvicted);
            }
        }

        public Vector2 PointerScreen
        {
            get { return input != null ? input.PointerPosition : Vector2.zero; }
        }

        public long LastGcAllocBytes
        {
            get { return gcAllocRecorder.Valid ? gcAllocRecorder.LastValue : -1; }
        }
    }
}
