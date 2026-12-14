using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// Draws the climbing frame on the back wall of all open space below the surface (GameWorld.FrameHoldAt): a lattice
    /// of bars 80 cm apart, one texture per 32 x 32 chunk of nav cells, only for the chunks in the view. Drawn cell by
    /// cell of the terrain, so a bar meets the rock's own edge. A chunk with no open space keeps no texture; one is
    /// drawn again when the ground in it is dug. Hidden when the view is so wide that a bar is thinner than a pixel.
    /// </summary>
    public sealed class RungRenderer : MonoBehaviour
    {
        /// <summary>Over the terrain and its fog (-100, -99), under everyone who climbs on it.</summary>
        private const int Order = -98;
        private const float PixelsPerMeter = 100f;
        private const int CellPixels = 10;
        private const int ChunkCells = 32;
        private const int ChunkPixels = ChunkCells * CellPixels;
        /// <summary>Chunks looked at and textures filled in one frame, and how long a drawn chunk waits before it is drawn again for dug ground.</summary>
        private const int ScansPerFrame = 12;
        private const int UploadsPerFrame = 3;
        private const float DirtyWait = 0.2f;
        /// <summary>Below this many screen pixels per terrain cell the bars (3 cells thick) are not drawn.</summary>
        private const float MinPixelsPerCell = 0.4f;
        private const int PoolCap = 48;
        /// <summary>Quiet colours: the frame is somewhere to go, not something to look at.</summary>
        private static readonly Color32 Lit = new Color32(168, 146, 110, 255);
        private static readonly Color32 Bar = new Color32(124, 106, 80, 255);
        private static readonly Color32 Under = new Color32(70, 58, 44, 255);

        private sealed class ChunkView
        {
            public long Key;
            public int BaseX;
            public int BaseY;
            public SpriteRenderer Renderer;
            public Texture2D Texture;
            /// <summary>Looked at since it came into view (or since its ground changed).</summary>
            public bool Scanned;
            public float DrawnAt;
        }

        private GameWorld world;
        private WorldOrigin origin;
        private TerrainStore terrain;
        private Camera cam;
        private readonly Dictionary<long, ChunkView> views = new Dictionary<long, ChunkView>();
        private readonly List<ChunkView> todo = new List<ChunkView>();
        private readonly List<long> gone = new List<long>();
        private readonly Stack<ChunkView> pool = new Stack<ChunkView>();
        private readonly Color32[] buffer = new Color32[ChunkPixels * ChunkPixels];
        private int shownRebase = int.MinValue;
        private int viewX0;
        private int viewY0;
        private int viewX1 = -1;
        private int viewY1 = -1;
        private int pendingCount;
        /// <summary>Chunks drawn (texture filled) since the start (tests, benchmarks).</summary>
        public long Uploads;

        public int ShownChunks
        {
            get { return views.Count; }
        }

        public void Init(GameWorld w, WorldOrigin o, Camera camera)
        {
            world = w;
            origin = o;
            cam = camera;
            terrain = w.Terrain;
            terrain.CellsChanged += OnCellsChanged;
        }

        private void OnDestroy()
        {
            if (terrain != null)
            {
                terrain.CellsChanged -= OnCellsChanged;
            }
        }

        /// <summary>Ground dug (or put back) under a chunk in the view: its bars reach further, or less far.</summary>
        private void OnCellsChanged(long minX, long minY, long maxX, long maxY)
        {
            if (views.Count == 0)
            { return; }
            long cx0 = DMath.FloorDiv(minX, (long)ChunkPixels);
            long cx1 = DMath.FloorDiv(maxX, (long)ChunkPixels);
            long cy0 = DMath.FloorDiv(minY, (long)ChunkPixels);
            long cy1 = DMath.FloorDiv(maxY, (long)ChunkPixels);
            if (cx1 < viewX0 || cx0 > viewX1 || cy1 < viewY0 || cy0 > viewY1)
            { return; }
            cx0 = System.Math.Max(cx0, viewX0);
            cx1 = System.Math.Min(cx1, viewX1);
            cy0 = System.Math.Max(cy0, viewY0);
            cy1 = System.Math.Min(cy1, viewY1);
            for (long cy = cy0; cy <= cy1; cy++)
            {
                for (long cx = cx0; cx <= cx1; cx++)
                {
                    ChunkView v;
                    if (views.TryGetValue(DMath.PackXY((int)cx, (int)cy), out v) && v.Scanned)
                    {
                        v.Scanned = false;
                        pendingCount++;
                    }
                }
            }
        }

        public void Tick()
        {
            float ortho = cam.orthographicSize;
            float pixelsPerCell = ortho > 0f ? ViewSize.Height / (2f * ortho * WorldConstants.PixelsPerUnit) : 1f;
            if (pixelsPerCell < MinPixelsPerCell)
            {
                if (views.Count > 0)
                {
                    SetView(0, 0, -1, -1);
                }
                return;
            }
            WorldPoint c = origin.ToWorld(cam.transform.position);
            double half = ortho;
            double wide = ortho * cam.aspect;
            double chunk = ChunkCells * WorldConstants.NavCellMeters;
            int x0 = (int)System.Math.Floor((c.x - wide) / chunk);
            int x1 = (int)System.Math.Floor((c.x + wide) / chunk);
            int y0 = (int)System.Math.Floor((c.y - half) / chunk);
            // The frame stands below the surface only.
            int y1 = System.Math.Min(-1, (int)System.Math.Floor((c.y + half) / chunk));
            if (x0 != viewX0 || x1 != viewX1 || y0 != viewY0 || y1 != viewY1)
            {
                SetView(x0, y0, x1, y1);
            }
            if (origin.RebaseCount != shownRebase)
            {
                shownRebase = origin.RebaseCount;
                foreach (KeyValuePair<long, ChunkView> kv in views)
                {
                    Place(kv.Value);
                }
            }
            if (pendingCount > 0)
            {
                DrawPending();
            }
        }

        /// <summary>The chunks in the view changed: the ones that left give their texture back, the new ones wait for their turn to be drawn.</summary>
        private void SetView(int x0, int y0, int x1, int y1)
        {
            viewX0 = x0;
            viewY0 = y0;
            viewX1 = x1;
            viewY1 = y1;
            gone.Clear();
            foreach (KeyValuePair<long, ChunkView> kv in views)
            {
                ChunkView v = kv.Value;
                int cx = v.BaseX >> 5;
                int cy = v.BaseY >> 5;
                if (cx < x0 || cx > x1 || cy < y0 || cy > y1)
                {
                    gone.Add(kv.Key);
                }
            }
            for (int i = 0; i < gone.Count; i++)
            {
                ChunkView v = views[gone[i]];
                views.Remove(gone[i]);
                if (!v.Scanned)
                {
                    pendingCount--;
                }
                Release(v);
            }
            for (int cy = y0; cy <= y1; cy++)
            {
                for (int cx = x0; cx <= x1; cx++)
                {
                    long key = DMath.PackXY(cx, cy);
                    if (views.ContainsKey(key))
                    { continue; }
                    ChunkView v = pool.Count > 0 ? pool.Pop() : MakeView();
                    v.Key = key;
                    v.BaseX = cx << 5;
                    v.BaseY = cy << 5;
                    v.Scanned = false;
                    v.DrawnAt = -1f;
                    views[key] = v;
                    pendingCount++;
                    Place(v);
                }
            }
        }

        private void Place(ChunkView v)
        {
            double cell = WorldConstants.NavCellMeters;
            v.Renderer.transform.localPosition = origin.ToUnity(v.BaseX * cell, v.BaseY * cell, 0f);
        }

        private void Release(ChunkView v)
        {
            v.Renderer.enabled = false;
            if (pool.Count < PoolCap)
            {
                pool.Push(v);
                return;
            }
            if (v.Renderer.sprite != null)
            {
                Destroy(v.Renderer.sprite);
            }
            if (v.Texture != null)
            {
                Destroy(v.Texture);
            }
            Destroy(v.Renderer.gameObject);
        }

        private ChunkView MakeView()
        {
            ChunkView v = new ChunkView();
            GameObject go = new GameObject("Frame");
            go.transform.SetParent(transform, false);
            v.Renderer = RenderMaterials.Lit2D(go);
            v.Renderer.sortingOrder = Order;
            v.Renderer.enabled = false;
            return v;
        }

        private void DrawPending()
        {
            float now = Time.unscaledTime;
            todo.Clear();
            foreach (KeyValuePair<long, ChunkView> kv in views)
            {
                ChunkView v = kv.Value;
                if (v.Scanned || (v.DrawnAt >= 0f && now - v.DrawnAt < DirtyWait))
                { continue; }
                todo.Add(v);
                if (todo.Count >= ScansPerFrame)
                { break; }
            }
            int uploads = 0;
            for (int i = 0; i < todo.Count && uploads < UploadsPerFrame; i++)
            {
                ChunkView v = todo[i];
                v.Scanned = true;
                pendingCount--;
                v.DrawnAt = now;
                if (!MayHaveAir(v) || !Fill(v))
                {
                    v.Renderer.enabled = false;
                    continue;
                }
                if (v.Texture == null)
                {
                    v.Texture = new Texture2D(ChunkPixels, ChunkPixels, TextureFormat.RGBA32, false);
                    v.Texture.filterMode = FilterMode.Point;
                    v.Texture.wrapMode = TextureWrapMode.Clamp;
                    v.Texture.hideFlags = HideFlags.HideAndDontSave;
                    v.Renderer.sprite = Sprite.Create(v.Texture, new Rect(0, 0, ChunkPixels, ChunkPixels), Vector2.zero, PixelsPerMeter, 0, SpriteMeshType.FullRect);
                }
                v.Texture.SetPixels32(buffer);
                v.Texture.Apply(false, false);
                v.Renderer.enabled = true;
                uploads++;
                Uploads++;
            }
        }

        /// <summary>False when the chunk is solid rock for certain (nothing dug, no cave): it is not looked at pixel by pixel.</summary>
        private bool MayHaveAir(ChunkView v)
        {
            long x0 = (long)v.BaseX * CellPixels;
            long y0 = (long)v.BaseY * CellPixels;
            long x1 = x0 + ChunkPixels - 1;
            long y1 = y0 + ChunkPixels - 1;
            int cx0 = (int)(x0 >> WorldConstants.ChunkShift);
            int cx1 = (int)(x1 >> WorldConstants.ChunkShift);
            int cy0 = (int)(y0 >> WorldConstants.ChunkShift);
            int cy1 = (int)(y1 >> WorldConstants.ChunkShift);
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    ChunkCoord cc = new ChunkCoord(cx, cy);
                    TerrainChunk ch = terrain.GetChunkOrNull(cc);
                    if (ch != null && ch.Loaded)
                    {
                        if (ch.AllAir || ch.AirCount > 0)
                        { return true; }
                        continue;
                    }
                    long sx0 = System.Math.Max(x0, cc.OriginCellX);
                    long sy0 = System.Math.Max(y0, cc.OriginCellY);
                    long sx1 = System.Math.Min(x1, cc.OriginCellX + WorldConstants.ChunkMask);
                    long sy1 = System.Math.Min(y1, cc.OriginCellY + WorldConstants.ChunkMask);
                    if (terrain.Generator.RectMayHaveCave(sx0, sy0, sx1, sy1))
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>
        /// Each nav cell is 10 x 10 pixels (terrain cells). A lattice column carries an upright three pixels thick (shadow,
        /// bar, light from left to right), a lattice row a crossbar (shadow below, light on top); a pixel is drawn where
        /// the ground is open. Returns false if nothing was drawn.
        /// </summary>
        private bool Fill(ChunkView v)
        {
            System.Array.Clear(buffer, 0, buffer.Length);
            long baseX = (long)v.BaseX * CellPixels;
            long baseY = (long)v.BaseY * CellPixels;
            bool any = false;
            int line = (GameWorld.FrameLineMask + 1) * CellPixels;
            for (int x = 4; x < ChunkPixels; x += line)
            {
                for (int y = 0; y < ChunkPixels; y++)
                {
                    if (terrain.IsSolid(baseX + x + 1, baseY + y))
                    { continue; }
                    int at = y * ChunkPixels + x;
                    buffer[at] = Under;
                    buffer[at + 1] = Bar;
                    buffer[at + 2] = Lit;
                    any = true;
                }
            }
            for (int y = 4; y < ChunkPixels; y += line)
            {
                for (int x = 0; x < ChunkPixels; x++)
                {
                    if (terrain.IsSolid(baseX + x, baseY + y + 1))
                    { continue; }
                    int at = y * ChunkPixels + x;
                    buffer[at] = Under;
                    buffer[at + ChunkPixels] = Bar;
                    buffer[at + 2 * ChunkPixels] = Lit;
                    any = true;
                }
            }
            return any;
        }
    }
}
