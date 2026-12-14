using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

namespace DeepMine
{
    /// <summary>Timed regions. Startup buckets first, then per-frame buckets. Keep Count last.</summary>
    public enum ProfScope
    {
        Awake,
        SaveRead,
        InitAll,
        Definitions,
        Materials,
        WorldCreate,
        WorldNewGame,
        SaveApply,
        CameraInit,
        BackdropInit,
        TerrainViewInit,
        FacilityViewInit,
        CharacterViewInit,
        SkyInit,
        FxInit,
        CursorInit,
        HudInit,
        SpawnWorkers,
        WorldTick,
        Present,
        CameraTick,
        BackdropTick,
        TerrainViewTick,
        FacilityViewTick,
        CharacterViewTick,
        SkyTick,
        FxTick,
        HudTick,
        InputCreate,
        DialogueCompile,
        Palette,
        HudFont,
        HudBuild,
        SimTerrainIntegrate,
        SimAgents,
        SimCrew,
        SimPaths,
        SimDialogue,
        TerrainTexture,
        RigRent,
        NavOpen,
        NavDerived,
        UiRebuild,
        PathField,
        PathEval,
        PathFlat,
        PathHier,
        PathSubmit,
        JobEvaluate,
        SaveFileRead,
        SaveParse,
        SaveWait,
        SimDirector,
        SimMagma,
        Count
    }

    /// <summary>
    /// Startup and frame-time harness for the release player. Off unless the player was started with -dmStartupProfile.
    /// - Timeline: named marks in milliseconds since the OS process started (engine start-up before scripts included).
    /// - Frames: for every frame, the frame time (frame start to next frame start), time spent in each ProfScope, GC
    ///   collections and managed heap, sampled process memory.
    /// - Scopes also emit Unity ProfilerMarkers, so a development-build capture attributes the same regions.
    /// Allocation-free while recording (preallocated arrays); the report is written once at the end.
    /// </summary>
    public static class StartupProfiler
    {
        public const int MaxFrames = 20000;
        private static readonly string[] scopeNames = Enum.GetNames(typeof(ProfScope));
        private static readonly ProfilerMarker[] markers = CreateMarkers();
        private static readonly long[] pendingTicks = new long[(int)ProfScope.Count];
        private static readonly int[] pendingCalls = new int[(int)ProfScope.Count];
        private static readonly double ticksToMs = 1000.0 / Stopwatch.Frequency;

        public static bool Enabled;
        private static long anchorTicks;
        private static double anchorMs;
        private static bool anchored;

        private static readonly List<string> markNames = new List<string>();
        private static readonly List<double> markTimes = new List<double>();
        private static readonly List<int> markFrames = new List<int>();

        private static float[] frameScopeMs;
        private static int[] frameScopeCalls;
        private static double[] frameStartMs;
        private static int[] frameGc0;
        private static int[] frameGc2;
        private static long[] frameHeap;
        private static long[] frameAllocDelta;
        private static long[] frameSysUsed;
        private static long[] frameGcReserved;
        private static ProfilerRecorder sysUsedRecorder;
        private static ProfilerRecorder gcReservedRecorder;
        private static int frameCount;
        private static long lastHeap;

        private static ProfilerMarker[] CreateMarkers()
        {
            ProfilerMarker[] m = new ProfilerMarker[(int)ProfScope.Count];
            string[] names = Enum.GetNames(typeof(ProfScope));
            for (int i = 0; i < m.Length; i++)
            {
                m[i] = new ProfilerMarker("DeepMine." + names[i]);
            }
            return m;
        }

        /// <summary>Earliest script hook: anchors the clock to the OS process start time.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration()
        {
            Enabled = GameBootstrap.HasArg("-dmStartupProfile");
            Watch = !Enabled && (Application.isEditor || GameBootstrap.HasArg("-dmSlowFrames"));
            watchFrames = 0;
            if (!Enabled)
            { return; }
            Anchor();
            frameScopeMs = new float[MaxFrames * (int)ProfScope.Count];
            frameScopeCalls = new int[MaxFrames * (int)ProfScope.Count];
            frameStartMs = new double[MaxFrames];
            frameGc0 = new int[MaxFrames];
            frameGc2 = new int[MaxFrames];
            frameHeap = new long[MaxFrames];
            frameAllocDelta = new long[MaxFrames];
            frameSysUsed = new long[MaxFrames];
            frameGcReserved = new long[MaxFrames];
            Mark("ScriptsStart (SubsystemRegistration)");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void OnAfterAssembliesLoaded()
        {
            Mark("AfterAssembliesLoaded");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void OnBeforeSplashScreen()
        {
            Mark("BeforeSplashScreen");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void OnBeforeSceneLoad()
        {
            if (!Enabled)
            { return; }
            Mark("BeforeSceneLoad");
            // Memory counters that release players provide (process-wide memory and the reserved Mono heap).
            sysUsedRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
            gcReservedRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Reserved Memory");
            GameObject go = new GameObject("StartupProfiler");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<StartupProfilerDriver>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnAfterSceneLoad()
        {
            if (!Enabled)
            { return; }
            Mark("AfterSceneLoad (Awake done)");
        }

        private static void Anchor()
        {
            if (anchored)
            { return; }
            anchored = true;
            anchorTicks = Stopwatch.GetTimestamp();
            try
            {
                DateTime start = Process.GetCurrentProcess().StartTime;
                anchorMs = (DateTime.Now - start).TotalMilliseconds;
            }
            catch (Exception)
            {
                anchorMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            }
        }

        /// <summary>Milliseconds since the OS process started.</summary>
        public static double NowMs()
        {
            return anchorMs + (Stopwatch.GetTimestamp() - anchorTicks) * ticksToMs;
        }

        public static void Mark(string name)
        {
            if (!Enabled)
            { return; }
            markNames.Add(name);
            markTimes.Add(NowMs());
            markFrames.Add(frameCount);
        }

        public struct Scope : IDisposable
        {
            private readonly int id;
            private readonly long t0;

            public Scope(ProfScope s)
            {
                id = (int)s;
                markers[id].Begin();
                t0 = Enabled || Watch ? Stopwatch.GetTimestamp() : 0;
            }

            public void Dispose()
            {
                if (Enabled || Watch)
                {
                    pendingTicks[id] += Stopwatch.GetTimestamp() - t0;
                    pendingCalls[id]++;
                }
                markers[id].End();
            }
        }

        public static Scope Measure(ProfScope s)
        {
            return new Scope(s);
        }

        internal static void AddTicks(ProfScope s, long ticks)
        {
            if (!Enabled && !Watch)
            { return; }
            pendingTicks[(int)s] += ticks;
            pendingCalls[(int)s]++;
        }

        /// <summary>
        /// Slow frame watch (the editor, or a player started with -dmSlowFrames): where the time of frames over 33 ms went.
        /// Nothing is kept for the fast ones. One line per 60 slow frames (or 5 s) is added to Logs/slow_frames.txt.
        /// </summary>
        public static bool Watch;
        private const double WatchSlowMs = 33.0;
        private static readonly long[] watchTicks = new long[(int)ProfScope.Count];
        private static readonly int[] watchCalls = new int[(int)ProfScope.Count];
        private static int watchFrames;
        private static double watchFrameMs;
        private static double watchWorstMs;
        private static int watchGc0;
        private static int watchLastGc0;
        private static long watchSince;

        /// <summary>Called at the start of a frame with how long the frame before it took.</summary>
        public static void WatchFrame(double lastFrameMs, int workers, int speed)
        {
            if (!Watch)
            { return; }
            int n = (int)ProfScope.Count;
            int gc = GC.CollectionCount(0);
            if (lastFrameMs >= WatchSlowMs)
            {
                if (watchFrames == 0)
                {
                    watchSince = Stopwatch.GetTimestamp();
                }
                watchFrames++;
                watchFrameMs += lastFrameMs;
                watchWorstMs = Math.Max(watchWorstMs, lastFrameMs);
                watchGc0 += gc - watchLastGc0;
                for (int i = 0; i < n; i++)
                {
                    watchTicks[i] += pendingTicks[i];
                    watchCalls[i] += pendingCalls[i];
                }
            }
            watchLastGc0 = gc;
            for (int i = 0; i < n; i++)
            {
                pendingTicks[i] = 0;
                pendingCalls[i] = 0;
            }
            if (watchFrames == 0 || (watchFrames < 60 && (Stopwatch.GetTimestamp() - watchSince) * ticksToMs < 5000.0))
            { return; }
            StringBuilder sb = new StringBuilder(512);
            sb.Append(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            sb.Append(" frames=").Append(watchFrames);
            sb.Append(" avg=").Append((watchFrameMs / watchFrames).ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(" worst=").Append(watchWorstMs.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(" gc0=").Append(watchGc0);
            sb.Append(" heapMB=").Append(GC.GetTotalMemory(false) / 1048576);
            sb.Append(" workers=").Append(workers).Append(" speed=").Append(speed).Append(" |");
            for (int i = 0; i < n; i++)
            {
                double ms = watchTicks[i] * ticksToMs / watchFrames;
                if (ms >= 0.05)
                {
                    sb.Append(' ').Append(scopeNames[i]).Append('=').Append(ms.ToString("0.00", CultureInfo.InvariantCulture));
                    sb.Append('(').Append(watchCalls[i] / watchFrames).Append(')');
                }
                watchTicks[i] = 0;
                watchCalls[i] = 0;
            }
            sb.Append((char)10);
            watchFrames = 0;
            watchFrameMs = 0.0;
            watchWorstMs = 0.0;
            watchGc0 = 0;
            try
            {
                File.AppendAllText(Path.Combine(Application.dataPath, "..", "Logs", "slow_frames.txt"), sb.ToString());
            }
            catch (Exception)
            {
                Watch = false;
            }
        }

        /// <summary>Called by the driver at the very start of each frame: closes the previous frame's record.</summary>
        internal static void BeginFrame(bool sampleProcess)
        {
            if (!Enabled || frameCount >= MaxFrames)
            { return; }
            int f = frameCount;
            frameStartMs[f] = NowMs();
            int n = (int)ProfScope.Count;
            for (int i = 0; i < n; i++)
            {
                frameScopeMs[f * n + i] = (float)(pendingTicks[i] * ticksToMs);
                frameScopeCalls[f * n + i] = pendingCalls[i];
                pendingTicks[i] = 0;
                pendingCalls[i] = 0;
            }
            frameGc0[f] = GC.CollectionCount(0);
            frameGc2[f] = GC.CollectionCount(2);
            long heap = GC.GetTotalMemory(false);
            frameHeap[f] = heap;
            frameAllocDelta[f] = heap - lastHeap;
            lastHeap = heap;
            frameSysUsed[f] = sysUsedRecorder.Valid ? sysUsedRecorder.LastValue : -1;
            frameGcReserved[f] = gcReservedRecorder.Valid ? gcReservedRecorder.LastValue : -1;
            frameCount++;
        }

        public static int FrameCount
        {
            get { return frameCount; }
        }

        public static double FrameStartMs(int f)
        {
            return frameStartMs[f];
        }

        /// <summary>
        /// Writes frames.csv (one row per frame; the row for frame f holds the work done between frame f-1's start and
        /// frame f's start, i.e. scopes of the frame that just ended; row 0 holds everything before the first frame),
        /// timeline.csv and meta.txt into outDir.
        /// </summary>
        public static void Write(string outDir, IDictionary<string, string> meta)
        {
            Directory.CreateDirectory(outDir);
            int n = (int)ProfScope.Count;
            StringBuilder sb = new StringBuilder(frameCount * 200);
            sb.Append("frame,start_ms,frame_ms,gc0,gc2,heap_bytes,heap_delta,sys_used_bytes,gc_reserved_bytes");
            for (int i = 0; i < n; i++)
            {
                sb.Append(',').Append(scopeNames[i]);
            }
            sb.Append('\n');
            for (int f = 0; f < frameCount; f++)
            {
                double frameMs = f + 1 < frameCount ? frameStartMs[f + 1] - frameStartMs[f] : 0.0;
                sb.Append(f).Append(',');
                sb.Append(frameStartMs[f].ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                sb.Append(frameMs.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                sb.Append(frameGc0[f]).Append(',').Append(frameGc2[f]).Append(',');
                sb.Append(frameHeap[f]).Append(',').Append(frameAllocDelta[f]).Append(',').Append(frameSysUsed[f]).Append(',').Append(frameGcReserved[f]);
                for (int i = 0; i < n; i++)
                {
                    float v = frameScopeMs[f * n + i];
                    sb.Append(',');
                    if (v > 0f)
                    {
                        sb.Append(v.ToString("0.###", CultureInfo.InvariantCulture));
                    }
                }
                sb.Append('\n');
            }
            File.WriteAllText(Path.Combine(outDir, "frames.csv"), sb.ToString());
            sb.Length = 0;
            sb.Append("name,ms,frame\n");
            for (int i = 0; i < markNames.Count; i++)
            {
                sb.Append('"').Append(markNames[i].Replace("\"", "'")).Append("\",");
                sb.Append(markTimes[i].ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(markFrames[i]).Append('\n');
            }
            File.WriteAllText(Path.Combine(outDir, "timeline.csv"), sb.ToString());
            sb.Length = 0;
            foreach (KeyValuePair<string, string> kv in meta)
            {
                sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
            }
            File.WriteAllText(Path.Combine(outDir, "meta.txt"), sb.ToString());
        }
    }

    /// <summary>
    /// Runs first in every frame (execution order -32000) to timestamp frame starts, marks the first presented frame and the
    /// first controllable frame, isolates input, runs the requested scenario and writes the report.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class StartupProfilerDriver : MonoBehaviour
    {
        private int framesSeen;
        private bool firstPresented;
        private double recordUntilMs = double.MaxValue;
        private float recordSeconds = 30f;
        private string outDir;
        private bool written;

        private void Awake()
        {
            outDir = GameBootstrap.Arg("-dmStartupProfile");
            float s;
            if (float.TryParse(GameBootstrap.Arg("-dmRecordSeconds") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out s))
            {
                recordSeconds = s;
            }
            AutomationInput.Isolate("StartupProfiler");
            StartCoroutine(EndOfFrames());
            Canvas.preWillRenderCanvases += OnPreCanvases;
        }

        private static long canvasT0;
        private static bool canvasHooked;

        private static void OnPreCanvases()
        {
            if (!canvasHooked)
            {
                // Registered after uGUI's own handler, so it runs once the layout and graphic rebuild is done.
                canvasHooked = true;
                Canvas.willRenderCanvases += OnCanvasesDone;
            }
            canvasT0 = Stopwatch.GetTimestamp();
        }

        private static void OnCanvasesDone()
        {
            if (canvasT0 != 0)
            {
                StartupProfiler.AddTicks(ProfScope.UiRebuild, Stopwatch.GetTimestamp() - canvasT0);
                canvasT0 = 0;
            }
        }

        private void Update()
        {
            StartupProfiler.BeginFrame(framesSeen % 30 == 0);
            framesSeen++;
            if (framesSeen == 1)
            {
                StartupProfiler.Mark("FirstUpdate");
            }
            if (!written && StartupProfiler.NowMs() >= recordUntilMs)
            {
                written = true;
                Finish();
            }
        }

        private System.Collections.IEnumerator EndOfFrames()
        {
            WaitForEndOfFrame eof = new WaitForEndOfFrame();
            while (true)
            {
                yield return eof;
                if (!firstPresented)
                {
                    firstPresented = true;
                    StartupProfiler.Mark("FirstFrameRendered");
                    recordUntilMs = StartupProfiler.NowMs() + recordSeconds * 1000.0;
                    GameBootstrap h = GameBootstrap.Instance;
                    if (h != null && h.World != null)
                    {
                        // Throughput is reported over the recorded window (first presented frame to the end).
                        windowSim = h.World.Clock.SimTime;
                        windowCells = h.World.Mining.TotalCellsMined;
                        windowCompleted = h.World.Paths.Completed;
                        windowLatency = h.World.Paths.LatencySum;
                        windowQueries = h.World.Paths.TotalQueries;
                        windowSet = true;
                    }
                }
                if (controllableMarked && !interactiveMarked)
                {
                    // The world is on screen and the game loop has processed input: the player can see and act.
                    interactiveMarked = true;
                    StartupProfiler.Mark("Interactive");
                }
            }
        }

        /// <summary>Marks the first frame in which the game loop runs with a world and reads input (before that frame is shown).</summary>
        public static void NoteControllable()
        {
            if (!controllableMarked)
            {
                controllableMarked = true;
                StartupProfiler.Mark("Controllable");
            }
        }

        private static bool controllableMarked;
        private bool windowSet;
        private double windowSim;
        private long windowCells;
        private long windowCompleted;
        private double windowLatency;
        private long windowQueries;
        private static bool interactiveMarked;

        private void Finish()
        {
            Dictionary<string, string> meta = new Dictionary<string, string>();
            meta["scenario"] = GameBootstrap.Arg("-dmScenario") ?? "new";
            meta["workers"] = GameBootstrap.Arg("-dmWorkers") ?? "0";
            meta["run"] = GameBootstrap.Arg("-dmRun") ?? "";
            meta["start"] = GameBootstrap.Arg("-dmStart") ?? "";
            meta["unity"] = Application.unityVersion;
            meta["development"] = UnityEngine.Debug.isDebugBuild ? "true" : "false";
            meta["resolution"] = ViewSize.Width + "x" + ViewSize.Height;
            meta["gpu"] = SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType;
            meta["cpu"] = SystemInfo.processorType + " (" + SystemInfo.processorCount + ")";
            meta["record_seconds"] = recordSeconds.ToString(CultureInfo.InvariantCulture);
            GameBootstrap host = GameBootstrap.Instance;
            if (host != null && host.World != null)
            {
                meta["crew"] = host.World.Crew.Count.ToString(CultureInfo.InvariantCulture);
                meta["terrain_chunks"] = host.World.Terrain.ChunkCount.ToString(CultureInfo.InvariantCulture);
                meta["nav_chunks"] = host.World.Nav.ChunkCount.ToString(CultureInfo.InvariantCulture);
                meta["clusters"] = host.World.Hierarchy.ClusterCount.ToString(CultureInfo.InvariantCulture);
                meta["field_ready"] = host.World.Hierarchy.FieldReady ? "true" : "false";
                meta["path_queries"] = host.World.Paths.TotalQueries.ToString(CultureInfo.InvariantCulture);
                meta["path_completed"] = host.World.Paths.Completed.ToString(CultureInfo.InvariantCulture);
                meta["path_latency_avg_s"] = (host.World.Paths.Completed > 0 ? host.World.Paths.LatencySum / host.World.Paths.Completed : 0).ToString("0.000", CultureInfo.InvariantCulture);
                meta["path_failures"] = host.World.Paths.Failures.ToString(CultureInfo.InvariantCulture);
                meta["path_active_end"] = host.World.Paths.ActiveCount.ToString(CultureInfo.InvariantCulture);
                meta["job_rays_hits"] = host.World.JobRays.Hits.ToString(CultureInfo.InvariantCulture);
                meta["job_rays_misses"] = host.World.JobRays.Misses.ToString(CultureInfo.InvariantCulture);
                meta["job_rays_entries"] = host.World.JobRays.Count.ToString(CultureInfo.InvariantCulture);
                meta["job_rays_uncacheable"] = host.World.JobRays.Uncacheable.ToString(CultureInfo.InvariantCulture);
                meta["cells_mined"] = host.World.Terrain.TotalCellsRemoved.ToString(CultureInfo.InvariantCulture);
                PathScheduler ps = host.World.Paths;
                meta["path_budget"] = GameBootstrap.PathFrameBudgetOff ? "off"
                    : (ps.MaxFrameBudgetMs > ps.FrameBudgetMs
                        ? "adaptive " + ps.FrameBudgetMs.ToString("0.##", CultureInfo.InvariantCulture) + "-" + ps.MaxFrameBudgetMs.ToString("0.##", CultureInfo.InvariantCulture)
                        : ps.FrameBudgetMs.ToString("0.###", CultureInfo.InvariantCulture));
                meta["path_target_ms"] = ps.TargetFrameMs.ToString("0.##", CultureInfo.InvariantCulture);
                meta["path_budget_avg_ms"] = (ps.BudgetFrames > 0 ? ps.BudgetMsSum / ps.BudgetFrames : 0.0).ToString("0.##", CultureInfo.InvariantCulture);
                if (windowSet)
                {
                    long done = host.World.Paths.Completed - windowCompleted;
                    meta["window_sim_seconds"] = (host.World.Clock.SimTime - windowSim).ToString("0.###", CultureInfo.InvariantCulture);
                    meta["window_cells_mined"] = (host.World.Mining.TotalCellsMined - windowCells).ToString(CultureInfo.InvariantCulture);
                    meta["window_path_submitted"] = (host.World.Paths.TotalQueries - windowQueries).ToString(CultureInfo.InvariantCulture);
                    meta["window_path_completed"] = done.ToString(CultureInfo.InvariantCulture);
                    meta["window_path_latency_avg_s"] = (done > 0 ? (host.World.Paths.LatencySum - windowLatency) / done : 0).ToString("0.000", CultureInfo.InvariantCulture);
                }
            }
            meta["save_prefetch"] = SaveSystem.PrefetchUsed ? "used" : (GameBootstrap.HasArg("-dmNoSavePrefetch") ? "off" : "unused");
            meta["save_prefetch_read_ms"] = SaveSystem.PrefetchReadMs.ToString("0.#", CultureInfo.InvariantCulture);
            meta["save_prefetch_parse_ms"] = SaveSystem.PrefetchParseMs.ToString("0.#", CultureInfo.InvariantCulture);
            if (host != null && host.World != null)
            {
                meta["chunks_prefetched"] = host.World.ChunksPrefetched.ToString(CultureInfo.InvariantCulture);
            }
            meta["jit_warmup"] = JitWarmupList.Methods.Length == 0 || GameBootstrap.HasArg("-dmNoJitWarmup") ? "off" : "on";
            meta["jit_warmup_list"] = JitWarmupList.Methods.Length.ToString(CultureInfo.InvariantCulture);
            meta["jit_warmup_compiled"] = JitWarmup.Compiled.ToString(CultureInfo.InvariantCulture);
            meta["jit_warmup_missing"] = JitWarmup.Missing.ToString(CultureInfo.InvariantCulture);
            meta["jit_warmup_unsafe"] = JitWarmup.Unsafe.ToString(CultureInfo.InvariantCulture);
            meta["jit_warmup_failed"] = JitWarmup.Failed.ToString(CultureInfo.InvariantCulture);
            meta["jit_warmup_first_failure"] = (JitWarmup.FirstFailure ?? "").Replace('\n', ' ').Replace('\r', ' ');
            meta["jit_warmup_done"] = JitWarmup.Done ? "true" : "false";
            meta["jit_warmup_ms"] = JitWarmup.Ms.ToString("0.#", CultureInfo.InvariantCulture);
            StartupProfiler.Write(outDir, meta);
            Application.Quit();
        }
    }

    /// <summary>
    /// Benchmarks and captures must not react to whoever is using the PC: disables mouse and keyboard devices inside this
    /// process (game actions, UI hover/clicks, wheel zoom) for the whole run. Other applications are unaffected.
    /// </summary>
    public static class AutomationInput
    {
        public static bool Isolated;

        public static void Isolate(string reason)
        {
            if (Isolated)
            { return; }
            Isolated = true;
            UnityEngine.InputSystem.InputSystem.onDeviceChange += OnDeviceChange;
            DisableAll();
            UnityEngine.Debug.Log("[DeepMine] Input isolated for " + reason);
        }

        /// <summary>Devices an input check adds for itself (AutomationRunner.InputRun) stay on: only the PC's own are shut out.</summary>
        public const string InjectedPrefix = "Injected";

        private static bool IsInjected(UnityEngine.InputSystem.InputDevice d)
        {
            return d.name != null && d.name.StartsWith(InjectedPrefix, System.StringComparison.Ordinal);
        }

        /// <summary>
        /// Gives the PC's own mouse and keyboard back and removes the devices an automation run added. A player
        /// process simply ends, but the editor keeps device state after Play: without this a watch run leaves the
        /// real mouse switched off and nothing can be clicked in the next ordinary Play.
        /// </summary>
        public static void Release()
        {
            UnityEngine.InputSystem.InputSystem.onDeviceChange -= OnDeviceChange;
            Isolated = false;
            var devices = UnityEngine.InputSystem.InputSystem.devices;
            for (int i = devices.Count - 1; i >= 0; i--)
            {
                var d = devices[i];
                if (IsInjected(d))
                {
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(d);
                }
                else if (!d.enabled && (d is UnityEngine.InputSystem.Pointer || d is UnityEngine.InputSystem.Keyboard))
                {
                    UnityEngine.InputSystem.InputSystem.EnableDevice(d);
                }
            }
            var gone = UnityEngine.InputSystem.InputSystem.disconnectedDevices;
            for (int i = gone.Count - 1; i >= 0; i--)
            {
                if (IsInjected(gone[i]))
                {
                    UnityEngine.InputSystem.InputSystem.RemoveDevice(gone[i]);
                }
            }
        }

        private static void DisableAll()
        {
            var devices = UnityEngine.InputSystem.InputSystem.devices;
            for (int i = 0; i < devices.Count; i++)
            {
                var d = devices[i];
                if (d.enabled && !IsInjected(d) && (d is UnityEngine.InputSystem.Pointer || d is UnityEngine.InputSystem.Keyboard))
                {
                    UnityEngine.InputSystem.InputSystem.DisableDevice(d);
                }
            }
        }

        private static void OnDeviceChange(UnityEngine.InputSystem.InputDevice d, UnityEngine.InputSystem.InputDeviceChange change)
        {
            if (change == UnityEngine.InputSystem.InputDeviceChange.Added || change == UnityEngine.InputSystem.InputDeviceChange.Enabled)
            {
                if (d.enabled && !IsInjected(d) && (d is UnityEngine.InputSystem.Pointer || d is UnityEngine.InputSystem.Keyboard))
                {
                    UnityEngine.InputSystem.InputSystem.DisableDevice(d);
                }
            }
        }
    }
}
