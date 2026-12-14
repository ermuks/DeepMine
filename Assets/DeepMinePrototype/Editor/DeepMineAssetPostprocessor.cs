using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeepMine.EditorTools
{
    [Serializable]
    public class AssetCatalogFile
    {
        public int schemaVersion;
        public string unityVersion;
        public int basePixelsPerUnit;
        public AssetCatalogEntry[] assets;
    }

    [Serializable]
    public class AssetCatalogEntry
    {
        public string path;
        public string kind;
        public int[] size;
        public float pixelsPerUnit;
        public string filterMode;
        public string compression;
        public bool mipmaps;
        public int[] pivotPixelsTopLeft;
        public float[] pivotNormalizedUnity;
        public string group;
        public string variant;
        public string part;
        public bool readable;
        public string wrapMode;
        public int[] borderPixelsUnity;
        public int alphaZeroPixels;
        public int alphaMax;
        public bool referenceOnly;
    }

    /// <summary>
    /// Applies the per-file import rules from Art/AssetCatalog.json on every (re)import of the starter-pack art:
    /// sprites = Single, Full Rect, Point, no compression, no mipmaps, no NPOT scaling, PPU 100, custom pivot;
    /// terrain/backdrop = Default texture, RGBA32, Read/Write, Point, Repeat. Re-running never duplicates anything.
    /// </summary>
    public sealed class DeepMineAssetPostprocessor : AssetPostprocessor
    {
        public const string ArtRoot = "Assets/DeepMinePrototype/Art/";
        private static Dictionary<string, AssetCatalogEntry> cache;
        private static DateTime cacheStamp;

        public static Dictionary<string, AssetCatalogEntry> Catalog()
        {
            string file = ArtRoot + "AssetCatalog.json";
            if (!File.Exists(file))
            { return null; }
            DateTime stamp = File.GetLastWriteTimeUtc(file);
            if (cache != null && stamp == cacheStamp)
            { return cache; }
            AssetCatalogFile data = JsonUtility.FromJson<AssetCatalogFile>(File.ReadAllText(file));
            cache = new Dictionary<string, AssetCatalogEntry>(StringComparer.OrdinalIgnoreCase);
            if (data != null && data.assets != null)
            {
                for (int i = 0; i < data.assets.Length; i++)
                {
                    cache[data.assets[i].path] = data.assets[i];
                }
            }
            cacheStamp = stamp;
            return cache;
        }

        private static int MaxSizeFor(int[] size)
        {
            int m = 32;
            int need = size != null && size.Length >= 2 ? Math.Max(size[0], size[1]) : 2048;
            while (m < need)
            {
                m *= 2;
            }
            return m;
        }

        public static bool IsSmooth(AssetCatalogEntry e)
        {
            return e != null && e.filterMode == "Bilinear";
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ArtRoot, StringComparison.OrdinalIgnoreCase))
            { return; }
            Dictionary<string, AssetCatalogEntry> map = Catalog();
            if (map == null)
            { return; }
            string rel = assetPath.Substring(ArtRoot.Length);
            AssetCatalogEntry e;
            if (!map.TryGetValue(rel, out e))
            {
                Debug.LogWarning("[DeepMine] Art file not in AssetCatalog.json: " + rel);
                return;
            }
            TextureImporter ti = (TextureImporter)assetImporter;
            // UI glyphs and 9-slice masks are drawn smaller than their pixels: they are the only smooth, mip-mapped art.
            bool smooth = IsSmooth(e);
            ti.mipmapEnabled = smooth;
            ti.filterMode = smooth ? FilterMode.Bilinear : FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = MaxSizeFor(e.size);
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            TextureImporterPlatformSettings ps = ti.GetDefaultPlatformTextureSettings();
            ps.format = TextureImporterFormat.RGBA32;
            ps.textureCompression = TextureImporterCompression.Uncompressed;
            ps.maxTextureSize = ti.maxTextureSize;
            ti.SetPlatformTextureSettings(ps);
            if (e.kind == "TerrainTexture" || e.kind == "BackdropTexture")
            {
                ti.textureType = TextureImporterType.Default;
                ti.isReadable = true;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.alphaIsTransparency = false;
                return;
            }
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.isReadable = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.alphaIsTransparency = true;
            ti.spritePixelsPerUnit = e.pixelsPerUnit > 0 ? e.pixelsPerUnit : 100f;
            TextureImporterSettings s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteExtrude = 0;
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            Vector2 pivot = new Vector2(0.5f, 0.5f);
            if (e.pivotNormalizedUnity != null && e.pivotNormalizedUnity.Length >= 2)
            {
                pivot = new Vector2(e.pivotNormalizedUnity[0], e.pivotNormalizedUnity[1]);
            }
            s.spritePivot = pivot;
            if (e.borderPixelsUnity != null && e.borderPixelsUnity.Length == 4)
            {
                s.spriteBorder = new Vector4(e.borderPixelsUnity[0], e.borderPixelsUnity[1], e.borderPixelsUnity[2], e.borderPixelsUnity[3]);
            }
            s.spriteGenerateFallbackPhysicsShape = false;
            ti.SetTextureSettings(s);
        }
    }
}
