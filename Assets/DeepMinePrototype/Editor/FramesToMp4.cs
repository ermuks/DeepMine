using System;
using System.Globalization;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// Turns the JPG frames written by the automation recorders (-dmUiTour, -dmCompare, -dmLongRun, -dmRecord) into an H.264 MP4
    /// with Unity's own encoder, so a recording can be watched on a phone without a 70 MB Motion-JPEG file.
    ///   Unity.exe -batchmode -quit -projectPath ... -executeMethod DeepMine.EditorTools.FramesToMp4.RunBatch
    ///             -mp4Frames dir -mp4Out file.mp4 [-mp4Fps 30] [-mp4From 0] [-mp4To 999999] [-mp4Quality low|medium|high] [-mp4Pattern f*.jpg]
    /// Frames are f00000.jpg, f00001.jpg ... in name order; the fps comes from dir/record.txt when -mp4Fps is not given.
    /// Odd frame sizes are cropped by one pixel (H.264 needs even sizes).
    /// </summary>
    public static class FramesToMp4
    {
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

        private static float ArgFloat(string name, float fallback)
        {
            string s = Arg(name);
            float v;
            if (s == null || !float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            { return fallback; }
            return v;
        }

        public static void RunBatch()
        {
            int code = 0;
            try
            {
                Encode(Arg("-mp4Frames"), Arg("-mp4Out"));
            }
            catch (Exception e)
            {
                Debug.LogError("[FramesToMp4] " + e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        public static void Encode(string dir, string outFile)
        {
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(outFile))
            { throw new ArgumentException("-mp4Frames and -mp4Out are required"); }
            // -mp4Pattern: other frame files (the automation time-lapse uses composed PNGs; LoadImage reads both).
            string[] files = Directory.GetFiles(dir, Arg("-mp4Pattern") ?? "f*.jpg");
            Array.Sort(files, StringComparer.Ordinal);
            int from = Mathf.Max(0, Mathf.RoundToInt(ArgFloat("-mp4From", 0f)));
            int to = Mathf.Min(files.Length - 1, Mathf.RoundToInt(ArgFloat("-mp4To", 999999f)));
            if (files.Length == 0 || from > to)
            { throw new ArgumentException("no frames in " + dir); }
            float fps = ArgFloat("-mp4Fps", 0f);
            if (fps <= 0f)
            {
                fps = 30f;
                string record = Path.Combine(dir, "record.txt");
                if (File.Exists(record))
                {
                    string text = File.ReadAllText(record);
                    int at = text.IndexOf("fps ", StringComparison.Ordinal);
                    float parsed;
                    if (at >= 0)
                    {
                        string rest = text.Substring(at + 4);
                        int end = rest.IndexOf(' ');
                        if (end < 0)
                        {
                            end = rest.IndexOf('\n');
                        }
                        if (end > 0 && float.TryParse(rest.Substring(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) && parsed > 0f)
                        {
                            fps = parsed;
                        }
                    }
                }
            }
            string quality = Arg("-mp4Quality") ?? "medium";
            Texture2D jpg = new Texture2D(2, 2, TextureFormat.RGB24, false);
            jpg.LoadImage(File.ReadAllBytes(files[from]), false);
            int w = jpg.width & ~1;
            int h = jpg.height & ~1;
            H264EncoderAttributes h264 = new H264EncoderAttributes();
            h264.gopSize = (uint)Mathf.Max(1, Mathf.RoundToInt(fps * 2f));
            h264.numConsecutiveBFrames = 2;
            h264.profile = VideoEncodingProfile.H264High;
            VideoTrackEncoderAttributes video = new VideoTrackEncoderAttributes(h264);
            int rate = Mathf.Max(1, Mathf.RoundToInt(fps * 1000f));
            video.frameRate = new MediaRational(rate, 1000);
            video.width = (uint)w;
            video.height = (uint)h;
            video.includeAlpha = false;
            video.bitRateMode = quality == "high" ? VideoBitrateMode.High : (quality == "low" ? VideoBitrateMode.Low : VideoBitrateMode.Medium);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)));
            // Pixels go straight to the encoder: no output texture and no GPU upload per frame (thousands of uploads ran
            // the D3D12 device out of memory on a 5,600-frame video). Run the editor with -nographics.
            NativeArray<byte> buffer = new NativeArray<byte>(w * h * 4, Allocator.Persistent);
            int written = 0;
            using (MediaEncoder encoder = new MediaEncoder(outFile, video))
            {
                for (int i = from; i <= to; i++)
                {
                    if (i != from)
                    {
                        jpg.LoadImage(File.ReadAllBytes(files[i]), false);
                    }
                    Color32[] src = jpg.GetPixels32();
                    int sw = jpg.width;
                    int sh = jpg.height;
                    // Same size as the first frame expected; anything else is cropped or padded black from the bottom-left.
                    for (int y = 0; y < h; y++)
                    {
                        int sy = y + (sh - h);
                        for (int x = 0; x < w; x++)
                        {
                            Color32 c = sy >= 0 && sy < sh && x < sw ? src[sy * sw + x] : new Color32(0, 0, 0, 255);
                            int o = (y * w + x) * 4;
                            buffer[o] = c.r;
                            buffer[o + 1] = c.g;
                            buffer[o + 2] = c.b;
                            buffer[o + 3] = 255;
                        }
                    }
                    encoder.AddFrame(w, h, w * 4, TextureFormat.RGBA32, buffer);
                    written++;
                }
            }
            buffer.Dispose();
            UnityEngine.Object.DestroyImmediate(jpg);
            long bytes = new FileInfo(outFile).Length;
            Debug.Log("[FramesToMp4] " + written + " frames " + w + "x" + h + " at " + fps.ToString("0.##", CultureInfo.InvariantCulture) + " fps -> " + outFile + " (" + (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB)");
        }
    }
}
