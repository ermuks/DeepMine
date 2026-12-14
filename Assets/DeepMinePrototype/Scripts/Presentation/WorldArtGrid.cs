using UnityEngine;

namespace DeepMine
{
    /// <summary>World art is measured in dots. Simulation, targeting and camera zoom still use centimetres.</summary>
    public sealed class WorldArtGrid : ScriptableObject
    {
        public const int CellsPerDot = 5;
        public const int PixelsPerMeter = WorldConstants.CellsPerMeter / CellsPerDot;
        public const float DotMeters = 1f / PixelsPerMeter;

        public static int DotIndex(long cell) => (int)DMath.FloorDiv(cell, CellsPerDot);

        [System.Serializable]
        public struct Entry
        {
            public string path;
            public Sprite[] variants;
        }

        public Entry[] entries;
        private static WorldArtGrid loaded;

        // Looked up once on view creation. Every variant already has the correct
        // physical dimensions, including the three sizes of drifting clouds.
        public static Sprite Sprite(DeepMineCatalog catalog, string path, int variant = 0)
        {
            if (loaded == null) loaded = Resources.Load<WorldArtGrid>("WorldArt");
            if (loaded != null)
            {
                foreach (var entry in loaded.entries)
                    if (entry.path == path && variant >= 0 && variant < entry.variants.Length)
                        return entry.variants[variant];
            }
            Debug.LogError($"Missing world art {path} ({variant})");
            return catalog.Sprite(path);
        }
    }
}
