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
    public sealed partial class GameBootstrap : MonoBehaviour, IGameUiHost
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
                bool hasSave = !HasArg("-dmNewGame") && HasSave;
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
            SaveData save = ReadStartupSave();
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
        public void InitAll(SaveData save) => InitAll(save, continuousMining: true);

        // Shift-based replays and tests need the original stage lifecycle.
        internal void InitAll(SaveData save, bool continuousMining)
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
                world = new GameWorld(defs, seed, continuousMining);
            }
            using (StartupProfiler.Measure(ProfScope.WorldNewGame))
            {
                // Keep the terrain and resume streams intact. Seeded runs are reproducible.
                ulong sites = interactive && save == null && seedArg == null
                    ? BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0) : 0;
                world.NewGame(sites);
                if (continuousMining && (interactive || HasArg("-dmTimedShifts"))) world.EnableTimedShifts();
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
                    world = new GameWorld(defs, seed, continuousMining);
                    world.NewGame();
                    if (continuousMining && (interactive || HasArg("-dmTimedShifts"))) world.EnableTimedShifts();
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

        // Record each edge at the physical mouse position. Several edges can arrive
        // before a single Update. Sampling only the last position loses short clicks.
        private readonly List<(Vector2 screen, bool down)> stageEdges = new List<(Vector2, bool)>(4);
        private WorldPoint pressedGround;
        internal event Action<PlayerCommand> StageAimIssued;
        private readonly List<RaycastResult> stageUiHits = new List<RaycastResult>();
        private PointerEventData stagePointer;
        private EventSystem stageEventSystem;

        private GameWorld heldDigWorld;
        private PlayerCommand heldDigOrder;
        private int heldDigRun;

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
        private long aimTy;

        /// <summary>Whole sim steps in the game time owed.</summary>
        public static int StepsOwed(double debt)
        {
            return debt <= 0.0 ? 0 : (int)((debt + 0.25 * SimStep) / SimStep);
        }

        /// <summary>
        /// Runs the sim steps this frame owes: frame time x speed, in whole steps. A frame that has no time for all of
        /// them runs fewer (always one), and time owed beyond two frames' worth is dropped: the game then runs slower
        /// than asked, with the same result.
        /// </summary>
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
            if (world.ContinuousMining && !world.TimedShifts && !paused && !menuOpen)
                world.Market.Advance(rawDt);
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
            bool offDuty = world.TimedShifts && !world.OnShift;
            if (offDuty) stepDebt = 0;
            if (paused || menuOpen || offDuty || LegacyFrameLoop) RenderView.ResetMotion();
            float t0 = Time.realtimeSinceStartup;
            if (!offDuty && !paused && !menuOpen && !LegacyFrameLoop)
            {
                RunFixedSteps(rawDt);
            }
            else if (!offDuty && !paused && !menuOpen)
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
            if (!paused && !menuOpen)
            {
                double active = FixedStep ? 1d / FixedStepHz : Math.Min(rawDt, SimulationClock.MaxFrameDelta);
                if (world.TimedShifts && world.OnShift) world.Market.Advance(active);
                world.AdvanceBathhouse(active);
                world.AdvanceShiftClock(active);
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
