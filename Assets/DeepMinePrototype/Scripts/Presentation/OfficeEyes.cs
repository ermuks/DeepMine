using System;
using System.IO;
using UnityEngine;

namespace DeepMine
{
    // PNGs are read from disk, outside the Unity texture importer. One set is
    // shared by the entire office. No eye shapes or palette substitutions here.
    internal sealed class OfficeEyes
    {
        internal const int Width = 16, Height = 6;
        internal const int Count = 2 * ((int)MinerExpression.Proud + 1);

        internal static string FileName(int index)
        {
            var mood = (MinerExpression)(index / 2);
            string pose = (index & 1) == 0 ? "Rest" : index == 1 ? "Blink" : "Accent";
            return $"{index / 2 + 1:00}_{mood}_{pose}.png";
        }

        // Local development builds use the same art folder as the editor.
        // A standalone copy carries editable PNGs in StreamingAssets.
        internal static string FrameDirectory
        {
            get
            {
                var root = Directory.GetParent(Application.dataPath);
                if (Application.isEditor) return Path.Combine(root.FullName, "ArtSource/OfficeEyes/Frames");
                if (root?.Parent?.Name == "Builds" && root.Parent.Parent != null)
                {
                    var project = root.Parent.Parent.FullName;
                    var source = Path.Combine(project, "ArtSource/OfficeEyes/Frames");
                    if (Directory.Exists(source) && File.Exists(Path.Combine(project,"ProjectSettings/ProjectVersion.txt")))
                        return source;
                }
                return Path.Combine(Application.streamingAssetsPath, "OfficeEyes/Frames");
            }
        }

        private readonly string[] files = new string[Count];
        private readonly long[] stamps = new long[Count];
        private readonly Color32[][] frames = new Color32[Count][];
        private double nextPoll;

        internal OfficeEyes(string directory)
        {
            for (int i = 0; i < Count; i++)
            {
                files[i] = Path.Combine(directory, FileName(i));
                ReadChange(i);
            }
        }

        internal Color32[] this[int i] => frames[i] ?? frames[i ^ 1] ?? frames[0];

        internal bool Refresh(double now)
        {
            if (now < nextPoll) return false;
            nextPoll = now + .5;
            bool changed = false;
            for (int i = 0; i < Count; i++) changed |= ReadChange(i);
            return changed;
        }

        private bool ReadChange(int index)
        {
            string path = files[index];
            try
            {
                long stamp = File.GetLastWriteTimeUtc(path).Ticks;
                if (stamp == stamps[index]) return false;
                // Read before committing the timestamp. Locked files get another
                // chance on the next poll. Never replace good artwork on failure.
                byte[] bytes = File.ReadAllBytes(path);
                frames[index] = Decode(bytes);
                stamps[index] = stamp;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is InvalidDataException || ex is UnityException)
            {
                if (stamps[index] != -1) Debug.LogWarning($"[OfficeEyes] {path} — {ex.Message}");
                stamps[index] = -1;
                return false;
            }
        }

        private static Color32[] Decode(byte[] bytes)
        {
            if (bytes.Length < 33 || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 || bytes[3] != 71)
                throw new InvalidDataException("Expected a PNG.");
            int w = ReadInt(bytes, 16), h = ReadInt(bytes, 20);
            // The old 8x3 exports remain valid. The editable 256x96 version
            // uses a 16x16 square for each eye pixel.
            if (w < 8 || w > 4096 || w % 8 != 0 || h != w / 8 * 3)
                throw new InvalidDataException("Use 256x96, 16x6 or 8x3 PNG art.");
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                if (!image.LoadImage(bytes, false) || image.width != w || image.height != h)
                    throw new InvalidDataException("Could not decode PNG.");
                var pixels = new Color32[Width * Height];
                // Unity's texture origin is at the bottom left. Sample the
                // centre of each block in top-left image editor coordinates.
                for (int y = 0; y < Height; ++y)
                for (int x = 0; x < Width; ++x)
                    pixels[y * Width + x] = image.GetPixel((2*x+1)*w/(2*Width),
                        h - 1 - (2*(Height-1-y)+1)*h/(2*Height));
                return pixels;
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(image);
                else UnityEngine.Object.DestroyImmediate(image);
            }
        }

        private static int ReadInt(byte[] data, int offset) =>
            data[offset] << 24 | data[offset+1] << 16 | data[offset+2] << 8 | data[offset+3];
    }
}
