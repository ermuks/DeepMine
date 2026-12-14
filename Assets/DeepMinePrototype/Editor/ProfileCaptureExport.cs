using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// Turns a Unity profiler capture (.raw written by a development player) into CSV tables, so engine-side startup costs
    /// (shader programs, texture uploads, GC, UI text, loading) can be ranked without opening the Profiler window.
    ///   Unity.exe -batchmode -quit -projectPath ... -executeMethod DeepMine.EditorTools.ProfileCaptureExport.ExportBatch
    ///             -captureIn path.raw -captureOut dir [-captureMinMs 0.2] [-captureDepth 6]
    /// Writes frames.csv (frame, main-thread ms, render-thread busy ms, render-thread wait ms, GC alloc) and markers.csv (every
    /// main-thread sample with total >= captureMinMs down to captureDepth: frame, depth, path, total, self, calls, gc bytes),
    /// plus top_markers.csv (per marker name over the whole tree of every frame: total without same-name nesting, self, largest
    /// per-frame total, frames in which it appears, gc bytes).
    /// </summary>
    public static class ProfileCaptureExport
    {
        private sealed class Agg
        {
            public double Total;
            public double Self;
            public double Max;
            public int Frames;
            public long Gc;
            public double FrameTotal;
            public double FrameSelf;
            public long FrameGc;
            public bool Seen;
            public int FirstFrame = -1;
            public double FirstFrameTotal;
        }

        public static void ExportBatch()
        {
            string input = Arg("-captureIn");
            string output = Arg("-captureOut");
            float minMs = 0.2f;
            int maxDepth = 6;
            float.TryParse(Arg("-captureMinMs") ?? "0.2", NumberStyles.Float, CultureInfo.InvariantCulture, out minMs);
            int.TryParse(Arg("-captureDepth") ?? "6", out maxDepth);
            int code = 0;
            try
            {
                Export(input, output, minMs, maxDepth);
            }
            catch (Exception e)
            {
                Debug.LogError("[DeepMine] Capture export failed: " + e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                { return args[i + 1]; }
            }
            return null;
        }

        public static void Export(string input, string output, float minMs, int maxDepth)
        {
            Directory.CreateDirectory(output);
            if (!ProfilerDriver.LoadProfile(input, false))
            { throw new IOException("Could not load profile " + input); }
            int first = ProfilerDriver.firstFrameIndex;
            int last = ProfilerDriver.lastFrameIndex;
            StringBuilder frames = new StringBuilder();
            frames.Append("frame,main_ms,render_busy_ms,render_wait_ms,gc_alloc_bytes\n");
            StringBuilder markers = new StringBuilder();
            markers.Append("frame,depth,path,total_ms,self_ms,calls,gc_bytes\n");
            Dictionary<string, Agg> agg = new Dictionary<string, Agg>();
            List<Agg> touched = new List<Agg>();
            List<string> ancestors = new List<string>();
            for (int f = first; f <= last; f++)
            {
                double renderWait;
                double renderBusy = RenderThreadMs(f, out renderWait);
                using (HierarchyFrameDataView view = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
                {
                    if (view == null || !view.valid)
                    { continue; }
                    int root = view.GetRootItemID();
                    long gc = (long)view.GetItemColumnDataAsFloat(root, HierarchyFrameDataView.columnGcMemory);
                    frames.Append(f).Append(',').Append(view.frameTimeMs.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                    frames.Append(renderBusy.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                    frames.Append(renderWait.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(gc).Append('\n');
                    touched.Clear();
                    ancestors.Clear();
                    Walk(view, root, "", 0, maxDepth, minMs, f, markers, agg, touched, ancestors);
                    for (int i = 0; i < touched.Count; i++)
                    {
                        Agg a = touched[i];
                        if (a.FirstFrame < 0)
                        {
                            a.FirstFrame = f;
                            a.FirstFrameTotal = a.FrameTotal;
                        }
                        a.Total += a.FrameTotal;
                        a.Self += a.FrameSelf;
                        a.Gc += a.FrameGc;
                        a.Max = Math.Max(a.Max, a.FrameTotal);
                        a.Frames++;
                        a.FrameTotal = 0;
                        a.FrameSelf = 0;
                        a.FrameGc = 0;
                        a.Seen = false;
                    }
                }
            }
            File.WriteAllText(Path.Combine(output, "frames.csv"), frames.ToString());
            File.WriteAllText(Path.Combine(output, "markers.csv"), markers.ToString());
            List<KeyValuePair<string, Agg>> list = new List<KeyValuePair<string, Agg>>(agg);
            list.Sort((a, b) => b.Value.Self.CompareTo(a.Value.Self));
            StringBuilder top = new StringBuilder();
            top.Append("marker,total_ms,self_ms,max_ms,frames,gc_bytes\n");
            for (int i = 0; i < list.Count; i++)
            {
                Agg a = list[i].Value;
                top.Append('"').Append(list[i].Key.Replace("\"", "'")).Append("\",");
                top.Append(a.Total.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                top.Append(a.Self.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                top.Append(a.Max.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                top.Append(a.Frames).Append(',').Append(a.Gc).Append('\n');
            }
            File.WriteAllText(Path.Combine(output, "top_markers.csv"), top.ToString());
            // first_seen.csv: every marker with the first frame it appears in (a deep-profiling capture lists the managed methods
            // each startup frame calls, in order of first use).
            list.Sort((a, b) => a.Value.FirstFrame != b.Value.FirstFrame ? a.Value.FirstFrame.CompareTo(b.Value.FirstFrame) : b.Value.FirstFrameTotal.CompareTo(a.Value.FirstFrameTotal));
            StringBuilder seen = new StringBuilder();
            seen.Append("marker,first_frame,first_frame_total_ms\n");
            for (int i = 0; i < list.Count; i++)
            {
                seen.Append('"').Append(list[i].Key.Replace("\"", "'")).Append("\",");
                seen.Append(list[i].Value.FirstFrame).Append(',').Append(list[i].Value.FirstFrameTotal.ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
            }
            File.WriteAllText(Path.Combine(output, "first_seen.csv"), seen.ToString());
            Debug.Log("[DeepMine] Capture exported: frames " + first + ".." + last + " -> " + output);
        }

        /// <summary>Render-thread time of a frame: busy (work) and wait (waiting for the main thread, the GPU or present).</summary>
        private static double RenderThreadMs(int frame, out double wait)
        {
            wait = 0.0;
            for (int t = 1; t < 64; t++)
            {
                using (RawFrameDataView raw = ProfilerDriver.GetRawFrameDataView(frame, t))
                {
                    if (raw == null || !raw.valid)
                    { return 0.0; }
                    if (raw.threadName != "Render Thread")
                    { continue; }
                    // Samples are stored depth-first. Top-level samples count as busy, minus the outermost wait samples inside
                    // them; a wait sample's own descendants are skipped.
                    double busy = 0.0;
                    int s = 0;
                    while (s < raw.sampleCount)
                    {
                        int end = s + 1 + raw.GetSampleChildrenCountRecursive(s);
                        double dur = raw.GetSampleTimeMs(s);
                        if (IsWait(raw.GetSampleName(s)))
                        {
                            wait += dur;
                            s = end;
                            continue;
                        }
                        busy += dur;
                        int c = s + 1;
                        while (c < end)
                        {
                            if (IsWait(raw.GetSampleName(c)))
                            {
                                double wt = raw.GetSampleTimeMs(c);
                                wait += wt;
                                busy -= wt;
                                c += 1 + raw.GetSampleChildrenCountRecursive(c);
                                continue;
                            }
                            c++;
                        }
                        s = end;
                    }
                    return busy;
                }
            }
            return 0.0;
        }

        private static bool IsWait(string name)
        {
            if (name == null)
            { return false; }
            return name.IndexOf("WaitFor", StringComparison.Ordinal) >= 0 || name == "Idle" || name == "Gfx.PresentFrame";
        }

        private static void Walk(HierarchyFrameDataView view, int id, string path, int depth, int maxDepth, float minMs, int frame,
            StringBuilder markers, Dictionary<string, Agg> agg, List<Agg> touched, List<string> ancestors)
        {
            List<int> kids = new List<int>();
            view.GetItemChildren(id, kids);
            for (int i = 0; i < kids.Count; i++)
            {
                int k = kids[i];
                float total = view.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnTotalTime);
                float self = view.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnSelfTime);
                float calls = view.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnCalls);
                long gc = (long)view.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnGcMemory);
                string name = view.GetItemName(k);
                string p = path.Length == 0 ? name : path + " > " + name;
                Agg a;
                if (!agg.TryGetValue(name, out a))
                {
                    a = new Agg();
                    agg[name] = a;
                }
                if (!a.Seen)
                {
                    a.Seen = true;
                    touched.Add(a);
                }
                // A marker nested in a marker of the same name is already inside that one's total.
                if (!ancestors.Contains(name))
                {
                    a.FrameTotal += total;
                    a.FrameGc += gc;
                }
                a.FrameSelf += self;
                if (total >= minMs && depth < maxDepth)
                {
                    markers.Append(frame).Append(',').Append(depth).Append(",\"").Append(p.Replace("\"", "'")).Append("\",");
                    markers.Append(total.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                    markers.Append(self.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
                    markers.Append(calls.ToString("0", CultureInfo.InvariantCulture)).Append(',').Append(gc).Append('\n');
                }
                ancestors.Add(name);
                Walk(view, k, p, depth + 1, maxDepth, minMs, frame, markers, agg, touched, ancestors);
                ancestors.RemoveAt(ancestors.Count - 1);
            }
        }
    }
}
