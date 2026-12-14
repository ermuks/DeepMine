using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// Bake a compact point-filtered atlas at import time. The original sprites
    /// stay available at source resolution for the HUD and the existing catalog.
    /// </summary>
    [ScriptedImporter(2, "worldart")]
    public sealed class WorldArtImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            const string root = DeepMineAssetPostprocessor.ArtRoot;
            ctx.DependsOnSourceAsset(root + "AssetCatalog.json");
            var catalog = DeepMineAssetPostprocessor.Catalog();
            var entries = new List<WorldArtGrid.Entry>();
            var tiles = new List<Texture2D>();
            try
            {
                foreach (string row in File.ReadLines(ctx.assetPath))
                {
                    string line = row.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    string[] fields = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    string path = fields[0];
                    var asset = catalog[path];
                    var variants = new Sprite[Math.Max(1, fields.Length - 1)];
                    entries.Add(new WorldArtGrid.Entry { path = path, variants = variants });
                    ctx.DependsOnSourceAsset(root + path);
                    var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        if (!source.LoadImage(File.ReadAllBytes(root + path)))
                            throw new InvalidDataException(path);
                        for (int v = 0; v < variants.Length; ++v)
                        {
                            float width = fields.Length == 1
                                ? source.width * WorldArtGrid.PixelsPerMeter / asset.pixelsPerUnit
                                : int.Parse(fields[v + 1]);
                            // Grass is bottom-anchored. Skip the empty cap so the first
                            // row forms a continuous turf and the next keeps the tips.
                            int rows = path == "TerrainDecoration/GrassEdge.png" ? 7 : source.height;
                            tiles.Add(Sample(source, width, rows));
                        }
                    }
                    finally { Object.DestroyImmediate(source); }
                }

                var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "World dots" };
                Rect[] rects = atlas.PackTextures(tiles.ToArray(), 2, 2048);
                atlas.filterMode = FilterMode.Point;
                atlas.wrapMode = TextureWrapMode.Clamp;
                ctx.AddObjectToAsset("Atlas", atlas);
                int i = 0;
                foreach (var entry in entries)
                {
                    float[] xy = catalog[entry.path].pivotNormalizedUnity;
                    for (int v = 0; v < entry.variants.Length; ++v, ++i)
                    {
                        Rect uv = rects[i];
                        var rect = new Rect(Mathf.Round(uv.x * atlas.width), Mathf.Round(uv.y * atlas.height),
                            tiles[i].width, tiles[i].height);
                        if (Mathf.RoundToInt(uv.width * atlas.width) != rect.width ||
                            Mathf.RoundToInt(uv.height * atlas.height) != rect.height)
                            throw new InvalidDataException("World dot atlas exceeded its packing budget");
                        var sprite = Sprite.Create(atlas, rect, new Vector2(xy[0], xy[1]),
                            WorldArtGrid.PixelsPerMeter, 0, SpriteMeshType.FullRect);
                        sprite.name = Path.GetFileNameWithoutExtension(entry.path) + "_" + v;
                        ctx.AddObjectToAsset(sprite.name, sprite);
                        entry.variants[v] = sprite;
                    }
                }
                var grid = ScriptableObject.CreateInstance<WorldArtGrid>();
                grid.entries = entries.ToArray();
                ctx.AddObjectToAsset("Grid", grid);
                ctx.SetMainObject(grid);
            }
            finally
            {
                foreach (var tile in tiles) Object.DestroyImmediate(tile);
            }
        }

        // One sample from the centre of each output dot keeps the source palette
        // and the hard alpha edge. Never resample a previously reduced variant.
        private static Texture2D Sample(Texture2D source, float width, int rows)
        {
            int w = Mathf.Max(1, Mathf.RoundToInt(width));
            int h = Mathf.Max(1, Mathf.RoundToInt(width * source.height / source.width));
            Color32[] input = source.GetPixels32();
            var output = new Color32[w * h];
            for (int y = 0; y < h; ++y)
            {
                int row = (2 * y + 1) * rows / (2 * h) * source.width;
                for (int x = 0; x < w; ++x)
                    output[y * w + x] = input[row + (2 * x + 1) * source.width / (2 * w)];
            }
            var tile = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tile.SetPixels32(output);
            tile.Apply(false);
            return tile;
        }
    }
}
