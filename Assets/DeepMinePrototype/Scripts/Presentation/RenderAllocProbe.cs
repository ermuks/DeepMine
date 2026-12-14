using System;
using System.IO;
using System.Text;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Profiling;

namespace DeepMine
{
    /// <summary>
    /// -dmRenderAlloc &lt;file.csv&gt; (fix round 2, QA E1): managed bytes allocated on the main thread per frame, split by
    /// phase (Update: simulation and automation; LateUpdate: presentation; the rest: rendering and fixed steps) and inside
    /// the terrain and character view ticks, so the benchmark's allocation can be split between rendering and the simulation
    /// in one build. This one runs first in Update and LateUpdate, RenderAllocProbeLast last in LateUpdate.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class RenderAllocProbe : MonoBehaviour
    {
        public const int Terrain = 0;
        public const int Characters = 1;
        private const int Scopes = 2;
        private const int MaxFrames = 72000;
        public static bool On;
        /// <summary>
        /// 1 = bytes allocated by this thread; 2 = the engine's "GC Allocated In Frame" counter read inside the frame (bytes,
        /// every thread); 3 = managed heap in use (4 KB steps, every thread, falls on a collection).
        /// </summary>
        public static int Mode;
        /// <summary>Bytes the terrain renderer allocated itself so far (its own count at every "new"), set after each of its ticks.</summary>
        public static long TerrainOwnBytes;
        private static long ownPrev;
        private static long[] own;
        private static ProfilerRecorder frameAlloc;
        private static long frameBase;
        private static string path;
        private static long scopeStart;
        private static readonly long[] scopeBytes = new long[Scopes];
        private static long markUpdate;
        private static long markLate;
        private static long markEnd;
        private static bool haveEnd;
        private static int frames;
        private static long[] update;
        private static long[] late;
        private static long[] rest;
        private static long[] terrain;
        private static long[] characters;
        private static int[] gc;
        private static byte[] probe;

        /// <summary>Starts the probe if -dmRenderAlloc was given (called once by TerrainRenderer.Init).</summary>
        public static void StartIfAsked()
        {
            string p = GameBootstrap.Arg("-dmRenderAlloc");
            if (On || string.IsNullOrEmpty(p))
            { return; }
            path = p;
            update = new long[MaxFrames];
            late = new long[MaxFrames];
            rest = new long[MaxFrames];
            terrain = new long[MaxFrames];
            characters = new long[MaxFrames];
            gc = new int[MaxFrames];
            own = new long[MaxFrames];
            long a = GC.GetAllocatedBytesForCurrentThread();
            probe = new byte[4096];
            long b = GC.GetAllocatedBytesForCurrentThread();
            Mode = b - a >= 4096 ? 1 : 3;
            if (Mode == 3)
            {
                frameAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                long c0 = frameAlloc.Valid ? frameAlloc.CurrentValue : 0;
                probe = new byte[8192];
                long c1 = frameAlloc.Valid ? frameAlloc.CurrentValue : 0;
                if (c1 - c0 >= 8192)
                {
                    Mode = 2;
                }
                else if (frameAlloc.Valid)
                {
                    frameAlloc.Dispose();
                }
            }
            GameObject go = new GameObject("RenderAllocProbe");
            DontDestroyOnLoad(go);
            go.AddComponent<RenderAllocProbe>();
            go.AddComponent<RenderAllocProbeLast>();
            Application.quitting += Write;
            On = true;
            Debug.Log("[DeepMine] Render allocation probe on, mode " + Mode + " -> " + path);
        }

        public static long Read()
        {
            if (Mode == 1)
            { return GC.GetAllocatedBytesForCurrentThread(); }
            if (Mode == 2)
            { return frameBase + frameAlloc.CurrentValue; }
            return Profiler.GetMonoUsedSizeLong();
        }

        public static void Begin()
        {
            if (On)
            {
                scopeStart = Read();
            }
        }

        public static void End(int scope)
        {
            if (On)
            {
                scopeBytes[scope] += Read() - scopeStart;
            }
        }

        private void Update()
        {
            if (Mode == 2)
            {
                // The counter starts again each frame: the frame before ended at its last value.
                frameBase += frameAlloc.LastValue;
            }
            long now = Read();
            if (haveEnd && frames < MaxFrames)
            {
                // The frame that ended at the last LateUpdate: its rendering and fixed steps run until now.
                rest[frames] = now - markEnd;
                frames++;
            }
            markUpdate = now;
            scopeBytes[Terrain] = 0;
            scopeBytes[Characters] = 0;
        }

        private void LateUpdate()
        {
            markLate = Read();
        }

        /// <summary>Called by RenderAllocProbeLast at the end of LateUpdate.</summary>
        public static void EndOfFrame()
        {
            if (frames >= MaxFrames)
            { return; }
            markEnd = Read();
            update[frames] = markLate - markUpdate;
            late[frames] = markEnd - markLate;
            terrain[frames] = scopeBytes[Terrain];
            characters[frames] = scopeBytes[Characters];
            gc[frames] = GC.CollectionCount(0);
            own[frames] = TerrainOwnBytes - ownPrev;
            ownPrev = TerrainOwnBytes;
            haveEnd = true;
        }

        private static void Write()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("frame,update,late,rest,terrain,characters,gc0,mode,terrainOwn\n");
            for (int i = 0; i < frames; i++)
            {
                sb.Append(i).Append(',').Append(update[i]).Append(',').Append(late[i]).Append(',').Append(rest[i]).Append(',')
                    .Append(terrain[i]).Append(',').Append(characters[i]).Append(',').Append(gc[i]).Append(',').Append(Mode).Append(',').Append(own[i]).Append('\n');
            }
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(path, sb.ToString());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Render allocation probe: " + e.Message);
            }
        }
    }
}
