using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace DeepMine
{
    /// <summary>Colour tables read once from the provided 64x64 material textures (Read/Write enabled at import).</summary>
    public sealed class MaterialPalette
    {
        public const int Size = 64;
        private readonly Color32[][][] colors;
        private readonly Color32[][][] backColors;
        public readonly Color32[] Average;
        /// <summary>Back wall tint: the rock's own texture at under a third of its brightness, greyer and flatter, so dug space never reads as rock.</summary>
        public const float BackR = 0.27f;
        public const float BackG = 0.28f;
        public const float BackB = 0.34f;
        public const float BackFlatten = 0.4f;
        public const float BackDesaturate = 0.4f;
        /// <summary>Lowest average luminance (linear) of solid rock: darker textures (coal, obsidian, shale) are lifted to it so they never look like a hole.</summary>
        public const float MinLuminance = 0.085f;
        /// <summary>Crude oil stays the darkest material ("wet black"), still well above any back wall.</summary>
        public const float MinLuminanceOil = 0.06f;
        /// <summary>Textures darker than this get light glints (about 6 % of cells): black shiny rock rather than empty space.</summary>
        public const float GlintBelow = 0.06f;
        public const int GlintPercent = 6;
        public const float GlintMix = 0.45f;

        /// <summary>The material that glows by itself (magma): never shaded by the bevel. 255 = none.</summary>
        public readonly byte SelfLit = 255;
        private readonly byte bridge = 255;

        public MaterialPalette(MaterialDatabase mats, DeepMineCatalog catalog)
        {
            byte lit;
            if (mats.TryIdOf("Magma", out lit))
            {
                SelfLit = lit;
            }
            if (mats.TryIdOf("Bridge", out byte deck)) bridge = deck;
            colors = new Color32[mats.Count][][];
            backColors = new Color32[mats.Count][][];
            Average = new Color32[mats.Count];
            for (int id = 1; id < mats.Count; id++)
            {
                MaterialDef d = mats.Get((byte)id);
                if (d == null)
                { continue; }
                int variants = Math.Max(1, d.TexturePaths.Length);
                colors[id] = new Color32[variants][];
                for (int v = 0; v < variants; v++)
                {
                    Texture2D tex = d.TexturePaths.Length > v ? catalog.Texture(d.TexturePaths[v]) : null;
                    Color32[] px;
                    if (tex != null && tex.isReadable && tex.width == Size && tex.height == Size)
                    {
                        px = tex.GetPixels32();
                    }
                    else
                    {
                        px = new Color32[Size * Size];
                        Color32 fallback = new Color32(120, 100, 80, 255);
                        for (int i = 0; i < px.Length; i++)
                        {
                            px[i] = fallback;
                        }
                        Debug.LogWarning("[DeepMine] Missing/unreadable terrain texture for " + d.Key);
                    }
                    colors[id][v] = px;
                }
                Average[id] = AverageOf(colors[id]);
                float floor = d.Key == "CrudeOil" ? MinLuminanceOil : MinLuminance;
                float lum = Luminance(Average[id]);
                if (lum < floor)
                {
                    float gain = floor / Math.Max(0.002f, lum);
                    for (int v = 0; v < variants; v++)
                    {
                        Brighten(colors[id][v], gain);
                        if (lum < GlintBelow)
                        {
                            AddGlints(colors[id][v], v);
                        }
                    }
                    Average[id] = AverageOf(colors[id]);
                }
                backColors[id] = new Color32[variants][];
                for (int v = 0; v < variants; v++)
                {
                    backColors[id][v] = MakeBack(colors[id][v], Average[id]);
                }
            }
        }

        private static Color32[] MakeBack(Color32[] src, Color32 avg)
        {
            Color32[] dst = new Color32[src.Length];
            float k = BackFlatten;
            for (int i = 0; i < src.Length; i++)
            {
                Color32 c = src[i];
                float r = c.r + (avg.r - c.r) * k;
                float g = c.g + (avg.g - c.g) * k;
                float b = c.b + (avg.b - c.b) * k;
                float y = 0.299f * r + 0.587f * g + 0.114f * b;
                r = (r + (y - r) * BackDesaturate) * BackR;
                g = (g + (y - g) * BackDesaturate) * BackG;
                b = (b + (y - b) * BackDesaturate) * BackB;
                dst[i] = new Color32((byte)Math.Min(255f, r), (byte)Math.Min(255f, g), (byte)Math.Min(255f, b), 255);
            }
            return dst;
        }

        private static Color32 AverageOf(Color32[][] variants)
        {
            long r = 0;
            long g = 0;
            long b = 0;
            long n = 0;
            for (int v = 0; v < variants.Length; v++)
            {
                Color32[] px = variants[v];
                for (int i = 0; i < px.Length; i += 7)
                {
                    r += px[i].r;
                    g += px[i].g;
                    b += px[i].b;
                    n++;
                }
            }
            return new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
        }

        /// <summary>Relative luminance (linear, 0..1) of an sRGB colour.</summary>
        public static float Luminance(Color32 c)
        {
            return 0.2126f * Mathf.GammaToLinearSpace(c.r / 255f) + 0.7152f * Mathf.GammaToLinearSpace(c.g / 255f) + 0.0722f * Mathf.GammaToLinearSpace(c.b / 255f);
        }

        /// <summary>Scattered single-cell light glints (fixed per texture texel, so they never shimmer): reads as a shiny dark rock face.</summary>
        private static void AddGlints(Color32[] px, int variant)
        {
            for (int i = 0; i < px.Length; i++)
            {
                if ((int)(DMath.Hash2((i & 63) + variant * 64, i >> 6, 0x5EE7UL) % 100UL) >= GlintPercent)
                { continue; }
                Color32 c = px[i];
                px[i] = new Color32((byte)(c.r + (190 - c.r) * GlintMix), (byte)(c.g + (200 - c.g) * GlintMix), (byte)(c.b + (215 - c.b) * GlintMix), c.a);
            }
        }

        /// <summary>Multiplies every texel's light (linear space, so the texture's own contrast reads the same) by gain.</summary>
        private static void Brighten(Color32[] px, float gain)
        {
            for (int i = 0; i < px.Length; i++)
            {
                Color32 c = px[i];
                px[i] = new Color32(Lift(c.r, gain), Lift(c.g, gain), Lift(c.b, gain), c.a);
            }
        }

        private static byte Lift(byte v, float gain)
        {
            float lin = Mathf.GammaToLinearSpace(v / 255f) * gain;
            return (byte)Math.Min(255, (int)(Mathf.LinearToGammaSpace(Math.Min(1f, lin)) * 255f + 0.5f));
        }

        // Each art dot samples the original grain at its centre. Use absolute cells because a dot can
        // straddle a chunk or texture boundary. Material IDs, silhouette and shading stay cell-accurate.
        private static int TextureCell(long cell)
        {
            return WorldArtGrid.DotIndex(cell) * WorldArtGrid.CellsPerDot + WorldArtGrid.CellsPerDot / 2;
        }

        // Use the centre material for the colour of a deposit as well as for its grain.
        // Keep holes, constructed planks and hazardous surfaces at their precise edges.
        // The outer two cells can belong to a dot centred in the next chunk. Its
        // unmodified rock can be sampled without loading the neighbouring chunk.
        public byte PaintedMaterial(byte actual, byte[] layer, int lod, long x, long y, WorldGenerator generator)
        {
            if (actual == 0 || actual == SelfLit || actual == bridge || layer == null) return actual;
            int sx = TextureCell(x), sy = TextureCell(y);
            int lx = sx - ((int)x & ~WorldConstants.ChunkMask);
            int ly = sy - ((int)y & ~WorldConstants.ChunkMask);
            byte centre;
            if ((uint)lx < WorldConstants.ChunkSize && (uint)ly < WorldConstants.ChunkSize)
                centre = layer[(ly >> lod) * (WorldConstants.ChunkSize >> lod) + (lx >> lod)];
            else
                centre = generator.BaseMaterialAt(sx, sy);
            return centre == 0 || centre == SelfLit || centre == bridge ? actual : centre;
        }

        private static Color32 SampleTexture(Color32[][] variants, int x, int y)
        {
            int v = variants.Length > 1 ? (int)(DMath.Hash2(x >> 6, y >> 6, 0xC0FFEEUL) & 1UL) : 0;
            return variants[v][((y & 63) << 6) | (x & 63)];
        }

        public Color32 Sample(byte mat, long x, long y)
        {
            return SampleTexture(colors[mat], TextureCell(x), TextureCell(y));
        }

        /// <summary>
        /// The alpha every back wall texel keeps in a chunk picture (solid ground: 255). One step of 255 is not seen; the
        /// solid mask (DeepMineSolidMask.shader) reads it, so that ground hides a figure and dug space does not.
        /// </summary>
        public const byte BackAlpha = 254;

        /// <summary>Dug space shows the same rock grain and tile phase as the solid it was cut from.</summary>
        public Color32 SampleBack(byte mat, long x, long y)
        {
            Color32[][] variants = backColors[mat];
            if (variants == null)
            { return new Color32(10, 10, 14, BackAlpha); }
            int sx = TextureCell(x);
            int sy = TextureCell(y);
            Color32 c = SampleTexture(variants, sx, sy);
            c.a = BackAlpha;
            if (!BumpyBack)
            { return c; }
            // Lumps lit from the upper left: the wall of a pit reads as hacked rock, not as a flat sheet.
            int f = Bump()[((sy & 255) << 8) | (sx & 255)];
            c.r = (byte)Math.Min(255, c.r * f >> 7);
            c.g = (byte)Math.Min(255, c.g * f >> 7);
            c.b = (byte)Math.Min(255, c.b * f >> 7);
            return c;
        }

        /// <summary>Stage rules: the back wall of dug space is shaded in lumps (see Bump).</summary>
        public static bool BumpyBack;
        private static byte[] bump;

        private static float BumpHeight(float x, float y, int lattice, ulong seed)
        {
            int wrap = 256 / lattice;
            float fx = x / lattice;
            float fy = y / lattice;
            int x0 = (int)Math.Floor(fx);
            int y0 = (int)Math.Floor(fy);
            float tx = fx - x0;
            float ty = fy - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            int xa = ((x0 % wrap) + wrap) % wrap;
            int ya = ((y0 % wrap) + wrap) % wrap;
            int xb = (xa + 1) % wrap;
            int yb = (ya + 1) % wrap;
            float a = (DMath.Hash2(xa, ya, seed) & 1023UL) / 1023f;
            float b = (DMath.Hash2(xb, ya, seed) & 1023UL) / 1023f;
            float c = (DMath.Hash2(xa, yb, seed) & 1023UL) / 1023f;
            float d = (DMath.Hash2(xb, yb, seed) & 1023UL) / 1023f;
            return (a + (b - a) * tx) * (1f - ty) + (c + (d - c) * tx) * ty;
        }

        /// <summary>
        /// A 256 x 256 cm tile of brightness factors (128 = unchanged): two sizes of lumps (16 cm and 8 cm), each texel
        /// lit by the slope of the lumps toward the upper left.
        /// </summary>
        private static byte[] Bump()
        {
            if (bump != null)
            { return bump; }
            byte[] t = new byte[256 * 256];
            for (int y = 0; y < 256; y++)
            {
                for (int x = 0; x < 256; x++)
                {
                    float hi = BumpHeight(x - 2f, y + 2f, 16, 0xB0B0UL) + 0.5f * BumpHeight(x - 1f, y + 1f, 8, 0xB1B1UL);
                    float lo = BumpHeight(x + 2f, y - 2f, 16, 0xB0B0UL) + 0.5f * BumpHeight(x + 1f, y - 1f, 8, 0xB1B1UL);
                    float f = 1f + (hi - lo) * 2.2f;
                    t[(y << 8) | x] = (byte)Math.Max(48f, Math.Min(250f, f * 128f));
                }
            }
            bump = t;
            return bump;
        }
    }

    /// <summary>
    /// How dark the ground is by its distance from open space (the surface, tunnels, caves): fully visible up to Near metres,
    /// fading to hidden at Far metres. One value per fog texel (Step x Step terrain cells); a texel with any air in it is
    /// distance 0. Pure arithmetic on a small window, shared by the renderer and its tests.
    /// </summary>
    public sealed class RevealField
    {
        /// <summary>Chamfer weights: 3 per straight texel step, 4 per diagonal one.</summary>
        public const int Unit = 3;
        public readonly int Res;
        public readonly int Step;
        public readonly int Margin;
        public readonly int Cap;
        private readonly byte[] lut;

        public RevealField(int res, float nearMeters, float farMeters)
        {
            Res = res;
            Step = WorldConstants.ChunkSize / res;
            double texel = Step * WorldConstants.CellSize;
            float near = Math.Max(0f, nearMeters);
            float far = Math.Max(near + (float)texel, farMeters);
            Margin = Math.Min(res, (int)Math.Ceiling(far / texel) + 1);
            Cap = Margin * Unit;
            lut = new byte[Cap + 1];
            for (int d = 0; d <= Cap; d++)
            {
                // A texel next to an air texel is half a texel from the air on average.
                double meters = Math.Max(0.0, d / (double)Unit - 0.5) * texel;
                double t = Math.Min(1.0, Math.Max(0.0, (meters - near) / (far - near)));
                lut[d] = d == 0 ? (byte)0 : (byte)Math.Round(t * t * (3.0 - 2.0 * t) * 255.0);
            }
        }

        /// <summary>Darkness (0 = visible, 255 = hidden) for a chamfer distance.</summary>
        public byte Alpha(int distance)
        {
            return lut[distance > Cap ? Cap : (distance < 0 ? 0 : distance)];
        }

        /// <summary>
        /// In place: d holds 0 for air texels and anything >= Cap for solid ones (w x h, row-major); afterwards each entry
        /// is the chamfer distance to the nearest air texel, capped at Cap.
        /// </summary>
        public void Distances(int[] d, int w, int h)
        {
            int cap = Cap;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x;
                    int v = d[i];
                    if (v == 0)
                    { continue; }
                    if (v > cap)
                    {
                        v = cap;
                    }
                    if (x > 0 && d[i - 1] + 3 < v)
                    {
                        v = d[i - 1] + 3;
                    }
                    if (y > 0)
                    {
                        if (d[i - w] + 3 < v)
                        {
                            v = d[i - w] + 3;
                        }
                        if (x > 0 && d[i - w - 1] + 4 < v)
                        {
                            v = d[i - w - 1] + 4;
                        }
                        if (x < w - 1 && d[i - w + 1] + 4 < v)
                        {
                            v = d[i - w + 1] + 4;
                        }
                    }
                    d[i] = v;
                }
            }
            for (int y = h - 1; y >= 0; y--)
            {
                int row = y * w;
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = row + x;
                    int v = d[i];
                    if (v == 0)
                    { continue; }
                    if (x < w - 1 && d[i + 1] + 3 < v)
                    {
                        v = d[i + 1] + 3;
                    }
                    if (y < h - 1)
                    {
                        if (d[i + w] + 3 < v)
                        {
                            v = d[i + w] + 3;
                        }
                        if (x < w - 1 && d[i + w + 1] + 4 < v)
                        {
                            v = d[i + w + 1] + 4;
                        }
                        if (x > 0 && d[i + w - 1] + 4 < v)
                        {
                            v = d[i + w - 1] + 4;
                        }
                    }
                    d[i] = v;
                }
            }
        }
    }

    /// <summary>
    /// Renders terrain chunks (256x256 cells = one texture each, 1 texel = 1 cm). Air below the surface (dug space, caves)
    /// shows a back wall: the darkened texture of the rock generated there (ChunkView.Base, made on a worker thread once
    /// per view of a chunk with air). Only chunks near the camera have views; only dirty rectangles are re-uploaded.
    /// Far zoom uses LOD textures (64 / 16 px per chunk).
    /// Each chunk also has a low-resolution darkness overlay (see RevealField): ground far from any open space is hidden,
    /// so what is in the rock only shows near the surface and near what has been dug.
    /// </summary>
    public sealed class TerrainRenderer : MonoBehaviour
    {
        private sealed class ChunkView
        {
            public ChunkCoord Coord;
            public GameObject Go;
            public SpriteRenderer Renderer;
            public Texture2D Tex;
            public Sprite Sprite;
            public int Lod = -1;
            public int RenderedVersion = -1;
            public bool EdgeRefresh;
            /// <summary>Fully dark ground: drawn by the shared cover runs, with no GameObject, texture or back wall of its own.</summary>
            public bool Covered;
            /// <summary>The picture is a stand-in (PlaceholderLod) until the view's own detail is drawn.</summary>
            public bool Placeholder;
            /// <summary>Covered while its chunk is not generated yet (below the top chunk row, untouched ground is dark).</summary>
            public bool AwaitData;
            /// <summary>Drawn as a stand-in before the fine overlay could tell whether it is all dark: its detail pass decides.</summary>
            public bool CoverUnknown;
            /// <summary>Shows a stand-in drawn from the world generator while its chunk is generated (top chunk row).</summary>
            public bool GenPicture;
            /// <summary>Shows one flat colour (the shared cover sprite, tinted) until its first look fits a frame's picture time.</summary>
            public bool Flat;
            public SpriteRenderer FogRenderer;
            public Texture2D FogTex;
            public Sprite FogSprite;
            public RevealField Fog;
            /// <summary>The overlay shows this chunk's current terrain (false until the first fill after (re)use).</summary>
            public bool FogReady;
            /// <summary>Every texel is fully dark (solid rock all around): the usual case deep down, skipped when unchanged.</summary>
            public bool FogUniform;
            /// <summary>Texels to recompute (inclusive, -1 .. Res: the texture has a one-texel border for seamless filtering).</summary>
            public bool FogDirty;
            /// <summary>Tick number when FogDirty was set: views that waited too long are served past the frame budget.</summary>
            public int FogDirtySince;
            public int FogMinX;
            public int FogMinY;
            public int FogMaxX;
            public int FogMaxY;
            /// <summary>
            /// Generated materials without caves (the back wall) at the picture's sample cells: TexSize(BaseLod) squared bytes,
            /// made on a worker thread with the picture; only for chunks with air (fix round 3, QA E1: a wide view held a
            /// whole 64 KB layer per chunk).
            /// </summary>
            public byte[] Base;
            public int BaseLod;
            public bool BaseReady;
            /// <summary>A worker is painting this view's picture at PaintLod; PaintSeq tells its result from an older request's.</summary>
            public bool PaintPending;
            public int PaintSeq;
            public int PaintLod;
        }

        /// <summary>
        /// One picture painted on a worker thread (fix round 3, QA C12): the back wall samples if the view has none, then the
        /// colours, into pooled buffers; the main thread only uploads. Reused, so a request allocates nothing.
        /// </summary>
        private sealed class PaintJob
        {
            public WorldGenerator Gen;
            public MaterialPalette Palette;
            public ChunkCoord Coord;
            public TerrainChunk Chunk;
            public byte[] Cells;
            public ushort[] BlockAir;
            public byte[] Base;
            public int BaseLod;
            public byte[] BaseOut;
            public Color32[] Colors;
            public int Lod;
            public int Seq;
            public int Epoch;
            public int Version;
            public bool Failed;
        }

        private struct PooledTex
        {
            public Texture2D Tex;
            public Sprite Sprite;
        }

        /// <summary>A view's GameObject with its picture and overlay renderers, handed between views (no GameObject per new view).</summary>
        private struct GoBundle
        {
            public GameObject Go;
            public SpriteRenderer Renderer;
            public SpriteRenderer FogRenderer;
        }

        private GameWorld world;
        private WorldOrigin origin;
        private Camera cam;
        private MaterialPalette palette;
        private readonly Dictionary<long, ChunkView> views = new Dictionary<long, ChunkView>();
        private readonly Stack<ChunkView> pool = new Stack<ChunkView>();
        private readonly List<long> removeScratch = new List<long>();
        private Transform root;
        private int currentLod;
        private bool coarseFog;

        /// <summary>Upload budget per frame in full-detail chunk equivalents (256 x 256 texels each); smaller textures cost less.</summary>
        public int FullUploadsPerFrame = 6;
        /// <summary>
        /// Terrain texels the view may hold before close zooms fall back to blocks of whole pixels (DESIGN.md 5.3, the cautious
        /// budget). Above it a block of 2 or more cells, a whole number of pixels wide, is drawn per texel.
        /// </summary>
        public double ViewTexelBudget = 3.48e6;
        public int ActiveViews;
        public int UploadsLastFrame;
        // Read-back for the pixel captures: the chunks asked for this frame (FNV-1a of their coordinates, in order), the
        // terrain cells per texel drawn now, texels held, texels written this frame, and chunks in the view left undrawn
        // by why (data not generated yet, back wall pending, upload budget spent).
        public ulong ReqHash;
        public int CellsPerTexel = 1;
        public long ResidentTexels;
        public long UploadTexelsLastFrame;
        public int HolesNotLoaded;
        public int HolesBase;
        public int HolesBudget;
        /// <summary>Milliseconds the last Tick took (pixel captures: the cost of a zoom change frame).</summary>
        public double TickMs;
        /// <summary>Back wall cells read from the generator on the main thread this frame (one per stand-in with air and no layer).</summary>
        public int SyncBaseCells;
        /// <summary>0: stand-ins do not read the generator for their back wall (-dmTerrainNoSyncBase, A/B).</summary>
        public int SyncBaseCellsPerFrame = 2048;
        /// <summary>
        /// Main-thread detail work (overlay changes, picture uploads, the wait for pictures of the view) stops for this frame
        /// once Tick has run this long (0 = no cap; -dmTerrainFillMs, -dmTerrainNoFillCap). Chunks entering the view never
        /// wait for it: they are covered or get a stand-in in the same frame, so the cap costs no holes.
        /// </summary>
        public double FillMsPerFrame = 8.0;
        /// <summary>Full pictures drawn this frame; frames with detail pictures cut short by FillMsPerFrame (pixel captures).</summary>
        public int DrawsLastFrame;
        public int TimeCappedFrames;
        /// <summary>
        /// Lod of the stand-in a chunk entering the view gets when its own detail cannot be drawn this frame (upload or time
        /// budget spent, back wall not ready): 16 x 16 texels with the back wall read from the generator.
        /// </summary>
        public const int PlaceholderLod = 4;
        /// <summary>Fully dark chunks go to the cover runs (off: -dmTerrainNoCover, the A/B that checks they look the same).</summary>
        public bool CoverEnabled = true;
        /// <summary>
        /// A chunk entering the view at a fine-overlay zoom gets the coarse overlay first (about an eighth of the work), the
        /// fine one later as a detail change (fix round 2, QA C12: 58 fine overlays were 25 ms of one zoom-out frame at 1080).
        /// Off: -dmTerrainFreshFine.
        /// </summary>
        public bool FreshCoarseFog = true;
        /// <summary>
        /// Chunk GameObjects and stand-in textures made ahead on quiet frames, a few per frame, so the first zoom-out does not
        /// make them all at once (QA C12, cold cycle). Off: -dmTerrainNoPrewarm.
        /// </summary>
        public bool Prewarm = true;
        /// <summary>
        /// A top-row chunk that is not generated yet gets a stand-in drawn straight from the world generator (8 x 8 samples
        /// of its untouched cells, 2 x 2 texels each), so the band under the surface is not a hole while the terrain store
        /// generates it (fix round 2, QA C12: up to 45 frames at 4K on a first zoom-out). Generator reads only: the chunk
        /// requests are unchanged. Replaced by the chunk's first real picture. Off: -dmTerrainNoGenStandIn.
        /// </summary>
        public bool GenStandIns = true;
        /// <summary>Generator stand-ins a frame (about 0.2 ms each), while the frame's picture time lasts.</summary>
        private const int GenStandInsPerFrame = 32;
        private int genLeft;
        private const int PrewarmGo = 320;
        private const int PrewarmStandIns = 256;
        /// <summary>
        /// Back wall buffers made a frame when the pool is empty; the rest ask again next frame (a burst
        /// of them ran garbage collections inside a zoom frame, QA C12). Since fix round 4 coarser buffers are limited the same way.
        /// </summary>
        private const int MaxBaseAllocsPerFrame = 4;
        private const int PrewarmPerFrame = 4;
        private const double PrewarmQuietMs = 2.0;
        private int detailLastFrame;
        private int goMade;
        private int standInsMade;
        private int buffersMade;
        /// <summary>Spare paint buffers made at start-up (about 4 MB, while the game loads) per detail level (colours and, from 2 up, back wall samples): the first wide
        /// zoom asked for 50-80 at once and paid two or three collections in that frame (fix round 3, QA C12).</summary>
        private static readonly int[] PrewarmBuffers = { 0, 0, 160, 192, 256 };
        /// <summary>Colour buffers made at start-up by detail level: past them a request waits for one to come back (no burst of allocations).</summary>
        private readonly int[] buffersByLod = new int[5];
        /// <summary>Paint requests made at start-up (fix round 4, QA C12: the first wide zoom made them by the hundred in one frame).</summary>
        private const int PrewarmJobs = 512;
        /// <summary>Views showing a flat colour after this frame (in the view), and flat colours drawn this frame.</summary>
        public int FlatViews;
        public int FlatsLastFrame;
        /// <summary>Tests: the game's per-frame Tick does nothing while set, so a test can run TestTick inside its own measurement.</summary>
        public bool HeldForTest;
        /// <summary>The picture being filled is a stand-in: an air texel with no back wall layer reads the generator once for the chunk.</summary>
        private bool standInGen;
        /// <summary>The last FillFull drew air texels without the exact back wall of its detail (stand-ins).</summary>
        private bool fillApprox;
        private float viewPixelsPerCell = 1f;
        private int texelBudget;
        private int lastLod = -1;
        private int waitingViews;
        /// <summary>Milliseconds this frame spent waiting for worker pictures of the view (inside TickMs, under FillMsPerFrame).</summary>
        public double WaitMs;
        /// <summary>With no time cap (-dmTerrainNoFillCap) the wait for pictures of the view still ends after this long.</summary>
        private const double UncappedWaitMs = 50.0;
        /// <summary>Pictures being painted by the workers now; pictures asked for in all.</summary>
        public int PaintsInFlight;
        public long PaintRequests;
        /// <summary>
        /// Managed objects and bytes this renderer allocated itself (views, jobs, buffers, scratch arrays), counted at every
        /// "new" in this file: flat once the pools are warm (QA E1; -dmRenderAlloc writes the per-frame difference).
        /// </summary>
        public long ManagedAllocs;
        public long ManagedAllocBytes;
        /// <summary>Views drawn by the cover runs and stand-ins on screen after this frame; stand-ins and GameObjects made this frame.</summary>
        public int CoveredViews;
        public int PlaceholderViews;
        /// <summary>Drawn views still showing another detail than the view's (old picture kept until the new one is drawn).</summary>
        public int DetailPendingViews;
        public int PlaceholdersLastFrame;
        public int GoCreatesLastFrame;
        /// <summary>Milliseconds this frame in the darkness overlay (distances and uploads) and in pictures (fill and upload).</summary>
        public double FogMs;
        public double FillMs;
        /// <summary>Texels kept in the texture pools for the next LOD switch (not in ResidentTexels).</summary>
        public long PooledTexels;
        private long fogTicks;
        private long fillTicks;
        /// <summary>
        /// Milliseconds this frame in the other phases of Tick (zoom bench): chunk data requests and lookups, the closed-ground
        /// test of chunks entering the view, view GameObjects shown, back wall requests and the cover runs; and the first pass.
        /// </summary>
        public double ReqMs;
        public double ClosedMs;
        public double GoMs;
        public double BaseMs;
        public double CoverMs;
        public double FirstPassMs;
        private long reqTicks;
        private long closedTicks;
        private long goTicks;
        private long baseTicks;
        private static readonly int[] TexPoolCap = { 8, 16, 64, 256, 1024 };
        private readonly Stack<PooledTex>[] texPool = { new Stack<PooledTex>(), new Stack<PooledTex>(), new Stack<PooledTex>(), new Stack<PooledTex>(), new Stack<PooledTex>() };
        private readonly Stack<PooledTex> fogPoolFine = new Stack<PooledTex>();
        private readonly Stack<PooledTex> fogPoolCoarse = new Stack<PooledTex>();
        private const int FogPoolFineCap = 128;
        private const int FogPoolCoarseCap = 512;
        private readonly Stack<GoBundle> goPool = new Stack<GoBundle>();
        /// <summary>Chunks in the view not generated yet that the cover runs show dark (below the top chunk row).</summary>
        public int UnloadedDark;
        private long inMinCx;
        private long inMaxCx;
        private long inMinCy;
        private long inMaxCy;
        private Sprite coverSprite;
        private readonly List<SpriteRenderer> coverRenderers = new List<SpriteRenderer>();
        private int[] coverRunX = new int[0];
        private int[] coverRunY = new int[0];
        private int coverRuns;
        private bool coverDirty;
        private int fogX0;
        private int fogY0;
        private int fogW;
        private int fogH;
        private bool deferDetail;
        private int deferredDetail;
        private bool timeCapped;
        private static readonly System.Diagnostics.Stopwatch tickWatch = new System.Diagnostics.Stopwatch();
        public int SortingOrder = -100;
        /// <summary>Darkness overlay updates per frame after terrain changes (nearest chunks first; the rest wait a frame).</summary>
        public int FogUpdatesPerFrame = 8;
        /// <summary>
        /// The budget goes to the chunks nearest the camera first; where those are dug every frame, a farther view would
        /// never get its turn. A view dirty for FogMaxWaitFrames is updated anyway (at most FogOverdueUpdatesPerFrame more).
        /// </summary>
        public int FogMaxWaitFrames = 6;
        public int FogOverdueUpdatesPerFrame = 16;
        private int fogFrame;
        private int fogOverdueLeft;
        public int FogUpdatesLastFrame;
        public long FogUpdatesTotal;
        public bool FogEnabled = true;
        private static readonly Color FogColor = new Color(0.016f, 0.016f, 0.024f, 1f);
        private RevealField fogFine;
        private RevealField fogCoarse;
        private int[] fogDist = new int[0];
        /// <summary>
        /// Pictures are painted by this renderer's own worker threads (fix rounds 2 and 3, QA C12): one full-detail picture
        /// took 6-24 ms of the main thread, more than a frame's share for the whole terrain. Plain queues under a lock: no
        /// allocation per job once they have grown. Started on the first request.
        /// </summary>
        private static readonly int PaintThreads = Math.Max(2, Math.Min(4, Environment.ProcessorCount / 4));
        private readonly Queue<PaintJob> paintTodo = new Queue<PaintJob>(PrewarmJobs);
        private readonly Queue<PaintJob> paintDone = new Queue<PaintJob>(PrewarmJobs);
        private readonly Stack<PaintJob> jobPool = new Stack<PaintJob>(PrewarmJobs);
        private readonly System.Threading.SemaphoreSlim paintWake = new System.Threading.SemaphoreSlim(0);
        private System.Threading.Thread[] paintWorkers;
        private volatile bool paintStop;
        /// <summary>Bumped when the view's detail changes: workers skip jobs queued for the detail before.</summary>
        private volatile int paintEpoch;
        private int paintSeq;
        private int paintTexelsInFlight;
        /// <summary>Texels being painted at once (16 full-detail pictures): bounds the colour buffers and the workers' backlog.</summary>
        private const int MaxPaintTexelsInFlight = 16 * WorldConstants.ChunkSize * WorldConstants.ChunkSize;
        /// <summary>Back wall sample buffers and colour buffers by LOD (256, 128, 64, 32, 16 squared), kept for reuse.</summary>
        private static readonly int[] BasePoolCap = { 128, 256, 512, 512, 512 };
        private static readonly int[] ColorPoolCap = { 16, 64, 256, 256, 256 };
        private readonly Stack<byte[]>[] basePool = { new Stack<byte[]>(), new Stack<byte[]>(), new Stack<byte[]>(), new Stack<byte[]>(), new Stack<byte[]>() };
        private readonly Stack<Color32[]>[] colorPool = { new Stack<Color32[]>(), new Stack<Color32[]>(), new Stack<Color32[]>(), new Stack<Color32[]>(), new Stack<Color32[]>() };
        /// <summary>Main-thread colour scratch by LOD for coarse pictures filled in place (edits, stand-ins).</summary>
        private readonly Color32[][] mainColors = new Color32[5][];
        /// <summary>A worker's whole back wall layer (64 KB), sampled down into the view's buffer.</summary>
        [ThreadStatic]
        private static byte[] baseScratch;
        /// <summary>Back wall buffers allocated this frame and in all (the rest come from the pool).</summary>
        public int BaseAllocsLastFrame;
        public int BaseAllocsTotal;
        public long BaseRequests;
        private readonly CaveShape[] fogCaves = new CaveShape[8];
        private readonly CaveShape[] hiddenCaves = new CaveShape[8];

        public void Init(GameWorld w, WorldOrigin o, Camera camera, MaterialPalette p)
        {
            world = w;
            origin = o;
            cam = camera;
            palette = p;
            root = new GameObject("TerrainChunks").transform;
            root.SetParent(transform, false);
            origin.Rebased += Reposition;
            BalanceData b = w.Defs.Balance;
            fogFine = new RevealField(64, b.revealNearMeters, b.revealFarMeters);
            fogCoarse = new RevealField(16, b.revealNearMeters, b.revealFarMeters);
            FogEnabled = b.revealFarMeters > 0f;
            w.Terrain.CaveOpened += OnCaveOpened;
            RenderAllocProbe.StartIfAsked();
            // Capture and benchmark A/B of the view texel budget (DESIGN.md 5.3: 3.48 M or 6 M texels).
            double budget;
            if (double.TryParse(GameBootstrap.Arg("-dmTerrainBudget") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out budget) && budget > 0)
            {
                ViewTexelBudget = budget;
            }
            // A/B of the synchronous back-wall reads for coarse first pictures (fix round 1, C12).
            if (GameBootstrap.Arg("-dmTerrainNoSyncBase") != null)
            {
                SyncBaseCellsPerFrame = 0;
            }
            // A/B of the per-frame time cap on new pictures (off by default, see FillMsPerFrame).
            double fillMs;
            if (double.TryParse(GameBootstrap.Arg("-dmTerrainFillMs") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fillMs) && fillMs > 0)
            {
                FillMsPerFrame = fillMs;
            }
            if (GameBootstrap.Arg("-dmTerrainNoFillCap") != null)
            {
                FillMsPerFrame = 0.0;
            }
            if (GameBootstrap.Arg("-dmTerrainNoCover") != null)
            {
                CoverEnabled = false;
            }
            if (GameBootstrap.Arg("-dmTerrainFreshFine") != null)
            {
                FreshCoarseFog = false;
            }
            if (GameBootstrap.Arg("-dmTerrainNoPrewarm") != null)
            {
                Prewarm = false;
            }
            while (Prewarm && PrewarmBuffer())
            {
            }
            for (int i = 0; Prewarm && i < PrewarmJobs; i++)
            {
                jobPool.Push(new PaintJob());
                CountAlloc(128);
            }
            if (GameBootstrap.Arg("-dmTerrainNoGenStandIn") != null)
            {
                GenStandIns = false;
            }
            Texture2D white = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            white.filterMode = FilterMode.Point;
            white.wrapMode = TextureWrapMode.Clamp;
            white.name = "ChunkCover";
            NativeArray<Color32> px = white.GetPixelData<Color32>(0);
            for (int i = 0; i < px.Length; i++)
            {
                px[i] = new Color32(255, 255, 255, 255);
            }
            white.Apply(false, true);
            // One chunk wide at scale 1: a run of n covered chunks is one sprite scaled n times.
            coverSprite = Sprite.Create(white, new Rect(0, 0, 4, 4), Vector2.zero, 4f / (float)WorldConstants.ChunkMeters, 0, SpriteMeshType.FullRect);
        }

        private void OnDestroy()
        {
            if (world != null)
            {
                world.Terrain.CaveOpened -= OnCaveOpened;
            }
            if (paintWorkers != null)
            {
                paintStop = true;
                paintWake.Release(PaintThreads);
            }
        }

        /// <summary>A cave just joined the mine: its air now counts as open space for the darkness overlay.</summary>
        private void OnCaveOpened(long minX, long minY, long maxX, long maxY)
        {
            if (FogEnabled)
            {
                MarkFogCells(minX, minY, maxX, maxY);
            }
        }

        private static int LodForOrtho(float ortho)
        {
            if (ortho > 14f)
            { return 2; }
            if (ortho > 7f)
            { return 1; }
            return 0;
        }

        /// <summary>Texture size of a chunk: 1 &lt;&lt; lod cells per texel (256, 128, 64, 32, 16).</summary>
        private static int TexSize(int lod)
        {
            return WorldConstants.ChunkSize >> lod;
        }

        private void Reposition()
        {
            foreach (ChunkView v in views.Values)
            {
                if (v.Go != null)
                {
                    v.Go.transform.localPosition = origin.CellToUnity(v.Coord.OriginCellX, v.Coord.OriginCellY, 0f);
                }
            }
            for (int i = 0; i < coverRuns; i++)
            {
                ChunkCoord c = new ChunkCoord(coverRunX[i], coverRunY[i]);
                coverRenderers[i].transform.localPosition = origin.CellToUnity(c.OriginCellX, c.OriginCellY, 0f);
            }
        }

        public void Tick()
        {
            if (HeldForTest)
            { return; }
            TestTick();
        }

        /// <summary>One terrain tick (also while HeldForTest).</summary>
        public void TestTick()
        {
            if (world == null)
            { return; }
            RenderAllocProbe.Begin();
            TickViews();
            RenderAllocProbe.End(RenderAllocProbe.Terrain);
            RenderAllocProbe.TerrainOwnBytes = ManagedAllocBytes;
        }

        private void CountAlloc(long bytes)
        {
            ManagedAllocs++;
            ManagedAllocBytes += bytes;
        }

        private void TickViews()
        {
            tickWatch.Restart();
            UploadsLastFrame = 0;
            UploadTexelsLastFrame = 0;
            SyncBaseCells = 0;
            WaitMs = 0.0;
            DrawsLastFrame = 0;
            PlaceholdersLastFrame = 0;
            FlatsLastFrame = 0;
            GoCreatesLastFrame = 0;
            detailLastFrame = 0;
            fogTicks = 0;
            fillTicks = 0;
            reqTicks = 0;
            genLeft = GenStandInsPerFrame;
            BaseAllocsLastFrame = 0;
            closedTicks = 0;
            goTicks = 0;
            baseTicks = 0;
            CoverMs = 0.0;
            timeCapped = false;
            FogUpdatesLastFrame = 0;
            fogFrame++;
            fogOverdueLeft = FogOverdueUpdatesPerFrame;
            // Texel size from the zoom and the screen (whole pixels per texel where it can be); the darkness overlay keeps its
            // old detail switch so its look does not change.
            float pixelsPerCell = cam.orthographicSize > 0f ? ViewSize.Height / (2f * cam.orthographicSize * WorldConstants.PixelsPerUnit) : 1f;
            if (RenderView.Ready)
            {
                pixelsPerCell = (float)(RenderView.PixelsPerMeter / WorldConstants.PixelsPerUnit);
            }
            viewPixelsPerCell = pixelsPerCell;
            currentLod = PixelGrid.TerrainLod(pixelsPerCell, ViewSize.Width, ViewSize.Height, ViewTexelBudget);
            if (currentLod != lastLod)
            {
                lastLod = currentLod;
                paintEpoch++;
            }
            coarseFog = LodForOrtho(cam.orthographicSize) >= 2;
            CellsPerTexel = WorldConstants.ChunkSize / TexSize(currentLod);
            float h = cam.orthographicSize;
            float wv = h * cam.aspect;
            // The range and the order of chunk requests come from the old camera centre, so generation is asked for exactly as before.
            Vector3 cp = RenderView.Ready ? RenderView.CullUnity : cam.transform.position;
            WorldPoint centre = origin.ToWorld(cp);
            long minCx = DMath.CellOfMeters(centre.x - wv) >> WorldConstants.ChunkShift;
            long maxCx = DMath.CellOfMeters(centre.x + wv) >> WorldConstants.ChunkShift;
            long minCy = DMath.CellOfMeters(centre.y - h) >> WorldConstants.ChunkShift;
            long maxCy = DMath.CellOfMeters(centre.y + h) >> WorldConstants.ChunkShift;
            long viewMinCx = minCx;
            long viewMaxCx = maxCx;
            long viewMinCy = minCy;
            long viewMaxCy = maxCy;
            minCx--;
            minCy--;
            maxCx++;
            maxCy++;
            if (maxCy >= 0)
            {
                maxCy = -1;
            }
            removeScratch.Clear();
            foreach (KeyValuePair<long, ChunkView> kv in views)
            {
                ChunkCoord c = kv.Value.Coord;
                if (c.x < minCx - 1 || c.x > maxCx + 1 || c.y < minCy - 1 || c.y > maxCy + 1)
                {
                    removeScratch.Add(kv.Key);
                }
            }
            for (int i = 0; i < removeScratch.Count; i++)
            {
                ChunkView v = views[removeScratch[i]];
                views.Remove(removeScratch[i]);
                if (v.Covered)
                {
                    coverDirty = true;
                }
                PutAway(v);
                ReleaseBase(v);
                v.PaintPending = false;
                pool.Push(v);
            }
            texelBudget = FullUploadsPerFrame * WorldConstants.ChunkSize * WorldConstants.ChunkSize;
            // Pictures the workers finished since the last frame go up first.
            IntegratePaint();
            int fogBudget = FogUpdatesPerFrame;
            long ccx = (long)Math.Floor(centre.x / WorldConstants.ChunkMeters);
            long ccy = (long)Math.Floor(centre.y / WorldConstants.ChunkMeters);
            int rangeX = (int)Math.Max(ccx - minCx, maxCx - ccx);
            int rangeY = (int)Math.Max(ccy - minCy, maxCy - ccy);
            int maxRing = Math.Max(rangeX, rangeY);
            ReqHash = 14695981039346656037UL;
            inMinCx = viewMinCx;
            inMaxCx = viewMaxCx;
            inMinCy = viewMinCy;
            inMaxCy = viewMaxCy;
            UnloadedDark = 0;
            HolesNotLoaded = 0;
            HolesBase = 0;
            HolesBudget = 0;
            // First pass: every chunk of the view shows something whole-pixel this frame (its picture, a stand-in or a cover)
            // and asks the workers for its picture, nearest first; the second pass does the main-thread detail work
            // (overlay changes, the all-dark test some stand-ins skipped) under the time cap, nearest first.
            deferDetail = true;
            deferredDetail = 0;
            for (int ring = 0; ring <= maxRing; ring++)
            {
                for (long cy = ccy - ring; cy <= ccy + ring; cy++)
                {
                    for (long cx = ccx - ring; cx <= ccx + ring; cx++)
                    {
                        if (Math.Abs(cx - ccx) != ring && Math.Abs(cy - ccy) != ring)
                        { continue; }
                        if (cx < minCx || cx > maxCx || cy < minCy || cy > maxCy)
                        { continue; }
                        ReqHash = (ReqHash ^ (ulong)cx) * 1099511628211UL;
                        ReqHash = (ReqHash ^ (ulong)cy) * 1099511628211UL;
                        ChunkCoord coord = new ChunkCoord((int)cx, (int)cy);
                        int why = UpdateChunk(coord, ref fogBudget);
                        if (why != 0 && cx >= viewMinCx && cx <= viewMaxCx && cy >= viewMinCy && cy <= viewMaxCy)
                        {
                            CountHole(coord, why);
                        }
                    }
                }
            }
            deferDetail = false;
            FirstPassMs = tickWatch.Elapsed.TotalMilliseconds;
            // Second pass, nearest first until the time is spent: first looks of flat views (sweep 0), then stand-ins, then
            // the other detail changes.
            for (int sweep = 0; sweep < 3 && deferredDetail > 0; sweep++)
            {
                for (int ring = 0; ring <= maxRing && !timeCapped; ring++)
                {
                    for (long cy = ccy - ring; cy <= ccy + ring; cy++)
                    {
                        for (long cx = ccx - ring; cx <= ccx + ring; cx++)
                        {
                            if (Math.Abs(cx - ccx) != ring && Math.Abs(cy - ccy) != ring)
                            { continue; }
                            if (cx < minCx || cx > maxCx || cy < minCy || cy > maxCy)
                            { continue; }
                            ChunkCoord coord = new ChunkCoord((int)cx, (int)cy);
                            ChunkView dv;
                            if (!views.TryGetValue(coord.Key, out dv))
                            { continue; }
                            if (sweep == 0)
                            {
                                // Not generated yet: the first pass gives it its generator stand-in when there is time.
                                if (!dv.Flat || !IsLoaded(coord))
                                { continue; }
                            }
                            else if (dv.RenderedVersion < 0 || dv.Placeholder != (sweep == 1) || !NeedsMainDetail(dv))
                            { continue; }
                            UpdateChunk(coord, ref fogBudget);
                        }
                    }
                }
            }
            if (timeCapped)
            {
                TimeCappedFrames++;
            }
            CountViews();
            if (waitingViews > 0)
            {
                WaitForPaints();
                CountViews();
            }
            if (coverDirty)
            {
                double c0 = tickWatch.Elapsed.TotalMilliseconds;
                RebuildCover(minCx - 1, maxCx + 1, minCy - 1, maxCy + 1);
                CoverMs = tickWatch.Elapsed.TotalMilliseconds - c0;
            }
            ActiveViews = views.Count;
            PrewarmSome();
            double toMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            FogMs = fogTicks * toMs;
            FillMs = fillTicks * toMs;
            ReqMs = reqTicks * toMs;
            ClosedMs = closedTicks * toMs;
            GoMs = goTicks * toMs;
            BaseMs = baseTicks * toMs;
            bool show = !PixelCapture.Isolate;
            if (root.gameObject.activeSelf != show)
            {
                root.gameObject.SetActive(show);
            }
            TickMs = tickWatch.Elapsed.TotalMilliseconds;
        }

        /// <summary>A chunk in the view that UpdateChunk left undrawn: counted by why (1 data, 2 back wall, 3 budget).</summary>
        private void CountHole(ChunkCoord c, int why)
        {
            ChunkView v;
            if (views.TryGetValue(c.Key, out v) && v.Covered && v.AwaitData)
            {
                UnloadedDark++;
                return;
            }
            if (views.TryGetValue(c.Key, out v) && (v.Covered || (v.Go != null && v.Go.activeSelf)))
            { return; }
            if (why == 1)
            {
                HolesNotLoaded++;
            }
            else if (why == 2)
            {
                HolesBase++;
            }
            else
            {
                HolesBudget++;
            }
        }

        /// <summary>Texels held, and for the views in the view: stand-ins, views not at their detail yet, views a worker is painting.</summary>
        /// <summary>Views of the view that show a picture of another detail at a non-whole screen pixel size (QA B1: must stay 0).</summary>
        public int FractionalViews { get; private set; }

        private void CountViews()
        {
            long texels = 0;
            int placeholders = 0;
            int pending = 0;
            int waiting = 0;
            int fractional = 0;
            int flat = 0;
            foreach (ChunkView v in views.Values)
            {
                if (v.Tex != null)
                {
                    texels += (long)v.Tex.width * v.Tex.height;
                }
                // Only views in the view count: the ring kept beyond the requests may stay at an old detail until it is needed.
                if (!InView(v.Coord))
                { continue; }
                if (v.Flat)
                {
                    flat++;
                }
                if (v.Placeholder)
                {
                    placeholders++;
                }
                if (v.RenderedVersion >= 0 && NeedsDetail(v))
                {
                    pending++;
                }
                if (WaitsForPaint(v))
                {
                    waiting++;
                }
                if (v.Tex != null && !v.Covered && v.RenderedVersion >= 0 && v.Lod != currentLod && !WholePixels(v.Lod))
                {
                    fractional++;
                }
            }
            ResidentTexels = texels;
            PlaceholderViews = placeholders;
            DetailPendingViews = pending;
            waitingViews = waiting;
            FractionalViews = fractional;
            FlatViews = flat;
        }

        private bool IsLoaded(ChunkCoord c)
        {
            TerrainChunk ch = world.Terrain.GetChunkOrNull(c);
            return ch != null && ch.Loaded;
        }

        private bool InView(ChunkCoord c)
        {
            return c.x >= inMinCx && c.x <= inMaxCx && c.y >= inMinCy && c.y <= inMaxCy;
        }

        /// <summary>Shows a stand-in or another detail while a worker paints its picture (not a repaint at the same detail).</summary>
        private static bool WaitsForPaint(ChunkView v)
        {
            return v.PaintPending && !v.Covered && (v.Lod != v.PaintLod || v.Placeholder);
        }

        /// <summary>The chunk's picture or darkness overlay is at another detail than the view's, or its picture is a stand-in.</summary>
        private bool NeedsDetail(ChunkView v)
        {
            if (v.Covered)
            { return false; }
            return v.Lod != currentLod || v.Placeholder || (FogEnabled && v.RenderedVersion >= 0 && v.Fog != (coarseFog ? fogCoarse : fogFine));
        }

        /// <summary>Detail work left for the main thread: the overlay's detail, or the all-dark test a stand-in skipped.</summary>
        private bool NeedsMainDetail(ChunkView v)
        {
            if (v.Covered)
            { return false; }
            return v.CoverUnknown || (FogEnabled && v.RenderedVersion >= 0 && v.Fog != (coarseFog ? fogCoarse : fogFine));
        }

        /// <summary>
        /// A picture at this detail lands on whole screen pixels at the current zoom (QA B1, D-17): a picture of another
        /// detail may stay on screen only then. A finer picture after a zoom-out would be 0.5 or 1.5 pixels a texel.
        /// </summary>
        private bool WholePixels(int lod)
        {
            double r = (double)viewPixelsPerCell * (1 << lod);
            return r >= 0.999 && Math.Abs(r - Math.Round(r)) < 1e-4;
        }

        /// <summary>The view's back wall samples are exact for a picture at this detail (its own detail, or every cell).</summary>
        private static bool BaseUsable(ChunkView v, int lod)
        {
            return v.Base != null && v.BaseReady && (v.BaseLod == 0 || v.BaseLod == lod);
        }

        /// <summary>Main-thread detail work has used this frame's time (after at least one item, so it always moves on).</summary>
        private bool TimeUp()
        {
            return FillMsPerFrame > 0.0 && detailLastFrame > 0 && tickWatch.Elapsed.TotalMilliseconds >= FillMsPerFrame;
        }

        /// <summary>
        /// This frame's time for pictures is spent, with no minimum: a chunk entering the view then gets a stand-in, which
        /// is always cheap, and the detail pass still draws at least one picture (TimeUp).
        /// </summary>
        private bool PassTimeUp()
        {
            return FillMsPerFrame > 0.0 && tickWatch.Elapsed.TotalMilliseconds >= FillMsPerFrame;
        }

        private bool ClosedAroundTimed(ChunkCoord c)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            bool closed = ClosedAround(c);
            closedTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            return closed;
        }

        /// <summary>Brings one chunk's picture up to date. Returns 0 when nothing is left waiting, else why it waits: 1 data, 2 back wall, 3 its picture.</summary>
        private int UpdateChunk(ChunkCoord c, ref int fogBudget)
        {
            ChunkView v;
            if (!views.TryGetValue(c.Key, out v))
            {
                if (pool.Count > 0)
                {
                    v = pool.Pop();
                }
                else
                {
                    v = new ChunkView();
                    CountAlloc(160);
                }
                v.PaintPending = false;
                v.Coord = c;
                v.RenderedVersion = -1;
                v.FogReady = false;
                v.FogUniform = false;
                v.FogDirty = false;
                v.Covered = false;
                v.AwaitData = false;
                v.Placeholder = false;
                v.CoverUnknown = false;
                v.GenPicture = false;
                v.Flat = false;
                v.EdgeRefresh = false;
                ReleaseBase(v);
                if (v.Go != null)
                {
                    v.Go.transform.localPosition = origin.CellToUnity(c.OriginCellX, c.OriginCellY, 0f);
                }
                views[c.Key] = v;
            }
            long r0 = System.Diagnostics.Stopwatch.GetTimestamp();
            // A loaded chunk is only marked as in use: the store's request allocates on every call, loaded or not
            // (its closure), which was 30-odd objects a frame per visible chunk set (fix round 3, QA E1).
            TerrainChunk ch = world.Terrain.GetChunkOrNull(c);
            if (ch != null && ch.Loaded)
            {
                ch.LastTouched = world.Terrain.Now;
            }
            else
            {
                ch = world.Terrain.RequestAsync(c) ? world.Terrain.GetChunkOrNull(c) : null;
            }
            reqTicks += System.Diagnostics.Stopwatch.GetTimestamp() - r0;
            if (ch == null || !ch.Loaded)
            { return WaitData(v, c); }
            if (v.AwaitData)
            {
                // Generated now: its first look, this frame.
                v.AwaitData = false;
                v.Covered = false;
                v.FogReady = false;
                v.RenderedVersion = -1;
                coverDirty = true;
            }
            if (FogEnabled && v.RenderedVersion >= 0 && (v.RenderedVersion != ch.Version || ch.RenderDirty))
            {
                // Before any early return below: a chunk waiting for its full refill (LOD switch) still passes its changes on.
                if (ch.RenderDirty)
                {
                    MarkFogCells(c.OriginCellX + ch.DirtyMinX, c.OriginCellY + ch.DirtyMinY, c.OriginCellX + ch.DirtyMaxX, c.OriginCellY + ch.DirtyMaxY);
                }
                else
                {
                    MarkFogCells(c.OriginCellX, c.OriginCellY, c.OriginCellX + WorldConstants.ChunkMask, c.OriginCellY + WorldConstants.ChunkMask);
                }
            }
            RevealField field = coarseFog ? fogCoarse : fogFine;
            if (v.Covered)
            { return UpdateCovered(v, ch, field, ref fogBudget); }
            if (v.RenderedVersion < 0)
            {
                // Fix round 4 (QA C12): a first look (overlay, band picture, paint request) costs about 0.2 ms; 137 of them
                // were 31-41 ms of one zoom frame. They share the frame's picture time, nearest first; past it a view shows
                // a flat colour (constant cost) and gets its first look on a later frame.
                if (deferDetail ? PassTimeUp() : TimeUp())
                {
                    if (deferDetail)
                    {
                        deferredDetail++;
                    }
                    else
                    {
                        timeCapped = true;
                    }
                    DrawFlat(v, c, ch);
                    return 3;
                }
                if (!deferDetail)
                {
                    detailLastFrame++;
                }
                return FirstPicture(v, ch, field);
            }
            bool hasAir = ch.AllAir || ch.AirCount > 0;
            if (NeedsDetail(v))
            {
                if (deferDetail)
                {
                    if (v.Lod != currentLod && v.Lod != PlaceholderLod && !WholePixels(v.Lod))
                    {
                        // QA B1 (D-17): a picture of another detail stays only while it lands on whole screen pixels. This
                        // one would not: a stand-in (16 x 16, whole pixels at every zoom step) takes its place this frame,
                        // or a flat colour once the frame's picture time is spent (its first look comes again later).
                        if (PassTimeUp())
                        {
                            deferredDetail++;
                            DrawFlat(v, c, ch);
                            return 3;
                        }
                        PlaceholdersLastFrame++;
                        DrawStandIn(v, ch);
                    }
                    if (!v.CoverUnknown && (v.Lod != currentLod || v.Placeholder))
                    {
                        StartPaint(v, ch, currentLod);
                    }
                    if (NeedsMainDetail(v))
                    {
                        deferredDetail++;
                    }
                    return NeedsDetail(v) ? 3 : 0;
                }
                if (TimeUp())
                {
                    timeCapped = true;
                    return 3;
                }
                bool distReady = false;
                if (v.CoverUnknown && FogEnabled)
                {
                    // Its first look skipped the fine all-dark test (time was up): all dark goes to the cover runs now,
                    // before a picture is painted for it; else the distances serve its overlay below.
                    FogDistances(c, field, -1, -1, field.Res, field.Res);
                    if (CoverEnabled && FogAllDark(field, -1, -1, field.Res, field.Res))
                    {
                        detailLastFrame++;
                        Cover(v, ch, field);
                        return 0;
                    }
                    distReady = true;
                }
                v.CoverUnknown = false;
                detailLastFrame++;
                if (v.Lod != currentLod || v.Placeholder)
                {
                    StartPaint(v, ch, currentLod);
                }
                if (FogEnabled)
                {
                    EnsureFog(v, coarseFog);
                    if (distReady && v.Fog == field)
                    {
                        FogUpdatesLastFrame++;
                        FogUpdatesTotal++;
                        v.FogDirty = false;
                        WriteFog(v, -1, -1, field.Res, field.Res, true);
                    }
                    else if (!v.FogReady || v.FogDirty)
                    {
                        ComputeFog(v, -1, -1, v.Fog.Res, v.Fog.Res);
                    }
                }
                if (v.Lod != currentLod || v.Placeholder)
                { return 3; }
                // The picture is at its detail: it may still need this frame's edits below.
            }
            if (v.RenderedVersion != ch.Version || ch.RenderDirty || v.EdgeRefresh)
            {
                if (hasAir && !BaseUsable(v, v.Lod))
                {
                    // Dug or cave air shows the rock behind it: the old picture stays a frame or two while a worker makes
                    // that layer and repaints the chunk with it.
                    StartPaint(v, ch, v.Lod);
                    if (hasAir && !BaseUsable(v, v.Lod))
                    { return 2; }
                }
                if (v.RenderedVersion == ch.Version && !ch.RenderDirty && v.Lod == 0)
                {
                    // Only a neighbour changed at the shared edge: the edge rows below are all there is to redraw.
                }
                else if (v.Lod == 0 && ch.RenderDirty && !ch.AllAir)
                {
                    // A changed cell recolours the rim and shadow up to RimCells around it.
                    FillRect(v, ch, ch.DirtyMinX - RimCells, ch.DirtyMinY - RimCells, ch.DirtyMaxX + RimCells, ch.DirtyMaxY + RimCells);
                    MarkNeighbourEdges(ch);
                }
                else if (v.RenderedVersion != ch.Version || ch.RenderDirty)
                {
                    FillFull(v, ch, true);
                }
                if (v.EdgeRefresh)
                {
                    FillEdges(v, ch);
                    v.EdgeRefresh = false;
                }
                ch.RenderDirty = false;
                v.RenderedVersion = ch.Version;
                v.Tex.Apply(false, false);
                UploadsLastFrame++;
                UploadTexelsLastFrame += (long)v.Tex.width * v.Tex.height;
            }
            if (FogEnabled && v.FogDirty && v.Fog != null)
            {
                if (fogBudget > 0)
                {
                    fogBudget--;
                    ComputeFog(v, v.FogMinX, v.FogMinY, v.FogMaxX, v.FogMaxY);
                }
                else if (fogOverdueLeft > 0 && fogFrame - v.FogDirtySince >= FogMaxWaitFrames)
                {
                    fogOverdueLeft--;
                    ComputeFog(v, v.FogMinX, v.FogMinY, v.FogMaxX, v.FogMaxY);
                }
            }
            return 0;
        }

        /// <summary>
        /// The chunk is not generated yet. Below the top chunk row the ground is untouched rock with closed caves until a
        /// worker reaches it, which the overlay shows fully dark: the cover runs show that while the data comes (fix round 2,
        /// QA C12), counted in UnloadedDark. The top row borders the open surface, so it stays a hole (HolesNotLoaded).
        /// </summary>
        private int WaitData(ChunkView v, ChunkCoord c)
        {
            if (v.RenderedVersion < 0 && !v.Covered && CoverEnabled && FogEnabled && c.y <= -2)
            {
                v.Covered = true;
                v.AwaitData = true;
                coverDirty = true;
            }
            else if (c.y == -1 && GenStandIns && v.RenderedVersion < 0 && !v.GenPicture && !v.Covered)
            {
                // Fix round 4 (QA C12): generator stand-ins share the picture time too; past it a flat colour from a few
                // generator reads keeps the band under the surface from being a hole.
                if (genLeft > 0 && !PassTimeUp())
                {
                    genLeft--;
                    DrawGenerated(v, c);
                }
                else
                {
                    DrawFlat(v, c, null);
                }
            }
            return 1;
        }

        /// <summary>The generator stand-in of a chunk not generated yet (see GenStandIns), with the coarse overlay.</summary>
        private void DrawGenerated(ChunkView v, ChunkCoord c)
        {
            long g0 = System.Diagnostics.Stopwatch.GetTimestamp();
            EnsureGo(v);
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            goTicks += t0 - g0;
            EnsureTexture(v, PlaceholderLod);
            int size = TexSize(PlaceholderLod);
            int cellsPerTexel = WorldConstants.ChunkSize / size;
            NativeArray<Color32> px = v.Tex.GetPixelData<Color32>(0);
            long ox = c.OriginCellX;
            long oy = c.OriginCellY;
            WorldGenerator gen = world.Generator;
            for (int ty = 0; ty < size; ty += 2)
            {
                for (int tx = 0; tx < size; tx += 2)
                {
                    // Centre of the 2 x 2 texel block.
                    long x = ox + tx * cellsPerTexel + cellsPerTexel;
                    long y = oy + ty * cellsPerTexel + cellsPerTexel;
                    byte mat = gen.MaterialAt(x, y);
                    Color32 col;
                    if (mat == WorldConstants.Air)
                    {
                        byte back = gen.BaseMaterialAt(x, y);
                        col = back == 0 ? new Color32(0, 0, 0, 0) : palette.SampleBack(back, x, y);
                    }
                    else
                    {
                        col = palette.Sample(mat, x, y);
                    }
                    int i = ty * size + tx;
                    px[i] = col;
                    px[i + 1] = col;
                    px[i + size] = col;
                    px[i + size + 1] = col;
                }
            }
            v.Tex.Apply(false, false);
            fillTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            v.GenPicture = true;
            v.Placeholder = true;
            if (!v.Go.activeSelf)
            {
                v.Go.SetActive(true);
            }
            UploadsLastFrame++;
            UploadTexelsLastFrame += (long)size * size;
            PlaceholdersLastFrame++;
            if (!FogEnabled)
            { return; }
            EnsureFog(v, true);
            FogDistances(c, fogCoarse, -1, -1, fogCoarse.Res, fogCoarse.Res);
            FogUpdatesLastFrame++;
            FogUpdatesTotal++;
            v.FogDirty = false;
            WriteFog(v, -1, -1, fogCoarse.Res, fogCoarse.Res, true);
        }

        /// <summary>
        /// A covered view looks again only when something within fog reach changed (its FogDirty, under the fog budget). If
        /// the ground there is no longer all dark it is drawn this frame like a chunk entering the view.
        /// </summary>
        private int UpdateCovered(ChunkView v, TerrainChunk ch, RevealField field, ref int fogBudget)
        {
            // Its own changes were passed on above (MarkFogCells marks this view too).
            v.RenderedVersion = ch.Version;
            ch.RenderDirty = false;
            if (!v.FogDirty)
            { return 0; }
            if (fogBudget > 0)
            {
                fogBudget--;
            }
            else if (fogOverdueLeft > 0 && fogFrame - v.FogDirtySince >= FogMaxWaitFrames)
            {
                fogOverdueLeft--;
            }
            else
            { return 0; }
            v.FogDirty = false;
            FogUpdatesLastFrame++;
            FogUpdatesTotal++;
            if (ClosedAroundTimed(v.Coord))
            { return 0; }
            FogDistances(v.Coord, field, -1, -1, field.Res, field.Res);
            if (FogAllDark(field, -1, -1, field.Res, field.Res))
            { return 0; }
            v.Covered = false;
            coverDirty = true;
            v.RenderedVersion = -1;
            v.FogReady = false;
            v.FogUniform = false;
            return DrawFresh(v, ch, field, true);
        }

        /// <summary>
        /// A chunk's first look (fix round 2, QA C12). Ground that the darkness overlay would hide completely goes to the cover
        /// runs: no texture, no overlay of its own and no back wall, the same colour on screen. Anything else gets a stand-in
        /// this frame, so a chunk entering the view is never a hole, and its picture from a worker.
        /// </summary>
        private int FirstPicture(ChunkView v, TerrainChunk ch, RevealField field)
        {
            bool distReady = false;
            if (FogEnabled)
            {
                if (CoverEnabled && ClosedAroundTimed(v.Coord))
                {
                    Cover(v, ch, field);
                    return 0;
                }
                if (FreshCoarseFog && field == fogFine)
                {
                    // Open space inside the chunk at the coarse detail is open space at the fine one too, so the chunk is not
                    // all dark: it is drawn with the coarse overlay now and gets the fine one as a detail change.
                    FogDistances(v.Coord, fogCoarse, -1, -1, fogCoarse.Res, fogCoarse.Res);
                    if (OpenInside(fogCoarse))
                    { return DrawFresh(v, ch, fogCoarse, true); }
                    // No open texel in the whole coarse window (112 cells around the chunk, wider than the fine window's 96):
                    // the fine overlay has none either, so it is all dark.
                    if (CoverEnabled && !OpenInWindow())
                    {
                        Cover(v, ch, field);
                        return 0;
                    }
                    if (PassTimeUp())
                    {
                        // Open space near it but not in it: only the fine distances can tell, and this frame's time is
                        // spent. A stand-in with the coarse overlay shows now; its detail pass decides (CoverUnknown).
                        v.CoverUnknown = CoverEnabled;
                        return DrawFresh(v, ch, fogCoarse, true);
                    }
                }
                FogDistances(v.Coord, field, -1, -1, field.Res, field.Res);
                if (CoverEnabled && FogAllDark(field, -1, -1, field.Res, field.Res))
                {
                    Cover(v, ch, field);
                    return 0;
                }
                distReady = true;
            }
            return DrawFresh(v, ch, field, distReady);
        }

        /// <summary>
        /// Shows a chunk that shows nothing yet: a 16 x 16 stand-in now (whole pixels at every zoom step, one back wall
        /// material read from the generator) and its picture from a worker, usually before this frame ends (WaitForPaints).
        /// field: the overlay it gets now (coarse first, see FreshCoarseFog); distReady: fogDist holds this chunk's whole
        /// overlay for field.
        /// </summary>
        private int DrawFresh(ChunkView v, TerrainChunk ch, RevealField field, bool distReady)
        {
            PlaceholdersLastFrame++;
            DrawStandIn(v, ch);
            if (!v.CoverUnknown && (v.Lod != currentLod || v.Placeholder))
            {
                StartPaint(v, ch, currentLod);
            }
            if (!FogEnabled)
            { return 0; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            EnsureFog(v, field == fogCoarse);
            if (ch.AirCount > 0)
            {
                // Neighbours drew their edges assuming this chunk was solid rock.
                MarkFogCells(ch.Coord.OriginCellX, ch.Coord.OriginCellY, ch.Coord.OriginCellX + WorldConstants.ChunkMask, ch.Coord.OriginCellY + WorldConstants.ChunkMask);
            }
            fogTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            if (distReady && v.Fog == field)
            {
                FogUpdatesLastFrame++;
                FogUpdatesTotal++;
                v.FogDirty = false;
                WriteFog(v, -1, -1, field.Res, field.Res, true);
                return 0;
            }
            ComputeFog(v, -1, -1, v.Fog.Res, v.Fog.Res);
            return 0;
        }

        /// <summary>
        /// The constant-cost look of a view whose first look did not fit this frame (fix round 4, QA C12): one flat colour on
        /// the shared cover sprite, no texture upload and no overlay pass, so it has no texel size to break QA B1. Untouched
        /// ground below the top chunk row gets the overlay's dark (as WaitData assumes); else the average of 16 cells.
        /// ch is null for a chunk not generated yet (generator reads). The view's first look then comes again later.
        /// </summary>
        private void DrawFlat(ChunkView v, ChunkCoord c, TerrainChunk ch)
        {
            if (v.Flat)
            { return; }
            long g0 = System.Diagnostics.Stopwatch.GetTimestamp();
            EnsureGo(v);
            if (v.Tex != null)
            {
                PoolTexture(v.Tex, v.Sprite);
                v.Tex = null;
                v.Sprite = null;
            }
            v.Lod = -1;
            v.Flat = true;
            v.Placeholder = true;
            v.GenPicture = false;
            v.RenderedVersion = -1;
            if (v.FogTex == null && c.y <= -2 && !ModifiedAround(c))
            {
                v.Renderer.sprite = null;
                v.FogRenderer.sprite = coverSprite;
            }
            else
            {
                // A view that had a picture keeps its overlay over the flat colour.
                v.Renderer.sprite = coverSprite;
                v.Renderer.color = FlatColor(c, ch);
            }
            if (!v.Go.activeSelf)
            {
                v.Go.SetActive(true);
            }
            FlatsLastFrame++;
            goTicks += System.Diagnostics.Stopwatch.GetTimestamp() - g0;
        }

        /// <summary>A flat view goes back to its own picture and overlay sprites (before any picture is put on it).</summary>
        private void ClearFlat(ChunkView v)
        {
            if (!v.Flat)
            { return; }
            v.Flat = false;
            if (v.Renderer != null)
            {
                v.Renderer.color = Color.white;
                v.Renderer.sprite = v.Tex != null ? v.Sprite : null;
            }
            if (v.FogRenderer != null)
            {
                v.FogRenderer.sprite = v.FogTex != null ? v.FogSprite : null;
            }
        }

        /// <summary>The chunk or a neighbour has been dug (loaded ones only): its ground may be revealed.</summary>
        private bool ModifiedAround(ChunkCoord c)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    TerrainChunk n = world.Terrain.GetChunkOrNull(new ChunkCoord(c.x + dx, c.y + dy));
                    if (n != null && n.Loaded && n.Modified)
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>Average material colour of 4 x 4 cells of the chunk; all air shows the back wall at its centre, or nothing (sky).</summary>
        private Color FlatColor(ChunkCoord c, TerrainChunk ch)
        {
            long ox = c.OriginCellX;
            long oy = c.OriginCellY;
            WorldGenerator gen = world.Generator;
            int r = 0;
            int g = 0;
            int b = 0;
            int n = 0;
            for (int j = 0; j < 4; j++)
            {
                int ly = 32 + 64 * j;
                for (int i = 0; i < 4; i++)
                {
                    int lx = 32 + 64 * i;
                    byte mat;
                    if (ch != null)
                    {
                        mat = ch.AllAir || ch.Cells == null ? WorldConstants.Air : ch.Cells[(ly << WorldConstants.ChunkShift) | lx];
                    }
                    else
                    {
                        mat = gen.MaterialAt(ox + lx, oy + ly);
                    }
                    if (mat == WorldConstants.Air)
                    { continue; }
                    Color32 a = palette.Average[mat];
                    r += a.r;
                    g += a.g;
                    b += a.b;
                    n++;
                }
            }
            if (n > 0)
            { return new Color(r / (255f * n), g / (255f * n), b / (255f * n), 1f); }
            byte back = gen.BaseMaterialAt(ox + 128, oy + 128);
            if (back == 0)
            { return new Color(0f, 0f, 0f, 0f); }
            return palette.SampleBack(back, ox + 128, oy + 128);
        }

        /// <summary>
        /// The view's 16 x 16 picture of the chunk as it is now, drawn on the main thread (256 texels). Its back wall comes
        /// from the samples the view has, of any detail, else one generator read for the whole chunk; it is the view's real
        /// picture only when the view's detail is 16 x 16 and no air texel needed that guess.
        /// </summary>
        private void DrawStandIn(ChunkView v, TerrainChunk ch)
        {
            standInGen = SyncBaseCellsPerFrame > 0;
            DrawPicture(v, ch, PlaceholderLod);
            standInGen = false;
            v.Placeholder = PlaceholderLod != currentLod || fillApprox;
        }

        /// <summary>Fills and uploads a whole picture at a LOD on the main thread (the view's GameObject made on first use) and shows it.</summary>
        private void DrawPicture(ChunkView v, TerrainChunk ch, int lod)
        {
            long g0 = System.Diagnostics.Stopwatch.GetTimestamp();
            EnsureGo(v);
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            goTicks += t0 - g0;
            EnsureTexture(v, lod);
            FillFull(v, ch, false);
            v.Tex.Apply(false, false);
            fillTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            v.RenderedVersion = ch.Version;
            v.EdgeRefresh = false;
            v.GenPicture = false;
            ch.RenderDirty = false;
            if (!v.Go.activeSelf)
            {
                long a0 = System.Diagnostics.Stopwatch.GetTimestamp();
                v.Go.SetActive(true);
                goTicks += System.Diagnostics.Stopwatch.GetTimestamp() - a0;
            }
            UploadsLastFrame++;
            UploadTexelsLastFrame += (long)v.Tex.width * v.Tex.height;
        }

        /// <summary>The ground of this chunk is fully dark: it leaves the screen to the cover runs and gives its textures back.</summary>
        private void Cover(ChunkView v, TerrainChunk ch, RevealField field)
        {
            PutAway(v);
            ReleaseBase(v);
            v.PaintPending = false;
            v.Covered = true;
            v.Placeholder = false;
            v.CoverUnknown = false;
            v.GenPicture = false;
            v.Fog = field;
            v.FogReady = true;
            v.FogUniform = true;
            v.FogDirty = false;
            v.RenderedVersion = ch.Version;
            ch.RenderDirty = false;
            coverDirty = true;
        }

        /// <summary>Hides a view and returns its picture and overlay textures to the pools (its GameObject is kept).</summary>
        private void PutAway(ChunkView v)
        {
            ClearFlat(v);
            if (v.Go == null)
            { return; }
            if (v.Go.activeSelf)
            {
                v.Go.SetActive(false);
            }
            if (v.Tex != null)
            {
                PoolTexture(v.Tex, v.Sprite);
                v.Tex = null;
                v.Sprite = null;
                v.Renderer.sprite = null;
            }
            if (v.FogTex != null)
            {
                PoolFog(v.FogTex, v.FogSprite);
                v.FogTex = null;
                v.FogSprite = null;
                v.FogRenderer.sprite = null;
            }
            v.Lod = -1;
            v.Fog = null;
            v.FogReady = false;
            goPool.Push(new GoBundle { Go = v.Go, Renderer = v.Renderer, FogRenderer = v.FogRenderer });
            v.Go = null;
            v.Renderer = null;
            v.FogRenderer = null;
        }

        private static int LodOfSize(int size)
        {
            for (int lod = 0; lod < 5; lod++)
            {
                if (TexSize(lod) == size)
                { return lod; }
            }
            return -1;
        }

        private void PoolTexture(Texture2D tex, Sprite sprite)
        {
            int lod = LodOfSize(tex.width);
            if (lod >= 0 && texPool[lod].Count < TexPoolCap[lod])
            {
                texPool[lod].Push(new PooledTex { Tex = tex, Sprite = sprite });
                PooledTexels += (long)tex.width * tex.height;
                return;
            }
            Destroy(sprite);
            Destroy(tex);
        }

        private void PoolFog(Texture2D tex, Sprite sprite)
        {
            bool coarse = tex.width == fogCoarse.Res + 2;
            Stack<PooledTex> stack = coarse ? fogPoolCoarse : fogPoolFine;
            if (stack.Count < (coarse ? FogPoolCoarseCap : FogPoolFineCap))
            {
                stack.Push(new PooledTex { Tex = tex, Sprite = sprite });
                return;
            }
            Destroy(sprite);
            Destroy(tex);
        }

        /// <summary>
        /// No open space in the chunk or its eight neighbours: each is solid rock, not generated yet, or untouched ground whose
        /// caves are all closed (the overlay's own rule, FogFillHidden). Its overlay is then fully dark without computing it.
        /// </summary>
        private bool ClosedAround(ChunkCoord c)
        {
            TerrainChunk n;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int kind = FogChunkKind(c.x + dx, c.y + dy, out n);
                    if (kind == 1)
                    { continue; }
                    if (kind == 0 || n == null || n.Modified)
                    { return false; }
                    int caves;
                    int hidden = HiddenCaves(n, out caves);
                    if (caves == 0 || caves >= fogCaves.Length || hidden != caves)
                    { return false; }
                }
            }
            return true;
        }

        /// <summary>The chunk and its eight neighbours are solid rock as the fog sees them: its overlay is fully dark.</summary>
        private bool AllRockAround(ChunkCoord c)
        {
            TerrainChunk n;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (FogChunkKind(c.x + dx, c.y + dy, out n) != 1)
                    { return false; }
                }
            }
            return true;
        }

        /// <summary>
        /// Rebuilds the cover runs: each row's consecutive covered views become one sprite of the overlay's own colour and
        /// sorting, one chunk high and n chunks wide, so the screen shows exactly what their fully dark overlays showed.
        /// </summary>
        private void RebuildCover(long minCx, long maxCx, long minCy, long maxCy)
        {
            coverDirty = false;
            int runs = 0;
            int covered = 0;
            for (long cy = minCy; cy <= maxCy; cy++)
            {
                long start = 0;
                int len = 0;
                for (long cx = minCx; cx <= maxCx + 1; cx++)
                {
                    ChunkView v;
                    if (cx <= maxCx && views.TryGetValue(DMath.PackXY((int)cx, (int)cy), out v) && v.Covered)
                    {
                        if (len == 0)
                        {
                            start = cx;
                        }
                        len++;
                        covered++;
                        continue;
                    }
                    if (len == 0)
                    { continue; }
                    SetCoverRun(runs, (int)start, (int)cy, len);
                    runs++;
                    len = 0;
                }
            }
            for (int i = runs; i < coverRuns; i++)
            {
                coverRenderers[i].enabled = false;
            }
            coverRuns = runs;
            CoveredViews = covered;
        }

        private void SetCoverRun(int i, int cx, int cy, int len)
        {
            if (i >= coverRenderers.Count)
            {
                GameObject go = new GameObject("ChunkCover");
                go.transform.SetParent(root, false);
                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                if (RenderMaterials.Unlit != null)
                {
                    sr.sharedMaterial = RenderMaterials.Unlit;
                }
                sr.sprite = coverSprite;
                sr.sortingOrder = SortingOrder + 2;
                sr.color = FogColor;
                coverRenderers.Add(sr);
            }
            if (i >= coverRunX.Length)
            {
                int n = Math.Max(64, coverRunX.Length * 2);
                Array.Resize(ref coverRunX, n);
                Array.Resize(ref coverRunY, n);
                CountAlloc(n * 8 + 64);
            }
            coverRunX[i] = cx;
            coverRunY[i] = cy;
            SpriteRenderer r = coverRenderers[i];
            ChunkCoord c = new ChunkCoord(cx, cy);
            r.transform.localPosition = origin.CellToUnity(c.OriginCellX, c.OriginCellY, 0f);
            r.transform.localScale = new Vector3(len, 1f, 1f);
            if (!r.enabled)
            {
                r.enabled = true;
            }
        }

        // ------------------------------------------------------------------ darkness overlay

        private void EnsureFog(ChunkView v, bool coarse)
        {
            RevealField f = coarse ? fogCoarse : fogFine;
            if (v.Fog == f && v.FogTex != null)
            { return; }
            if (v.FogTex != null)
            {
                PoolFog(v.FogTex, v.FogSprite);
                v.FogTex = null;
                v.FogSprite = null;
            }
            Stack<PooledTex> stack = coarse ? fogPoolCoarse : fogPoolFine;
            if (stack.Count > 0)
            {
                PooledTex t = stack.Pop();
                v.FogTex = t.Tex;
                v.FogSprite = t.Sprite;
            }
            else
            {
                PooledTex t = NewFogTexture(f);
                v.FogTex = t.Tex;
                v.FogSprite = t.Sprite;
            }
            v.FogRenderer.sprite = v.FogSprite;
            v.Fog = f;
            v.FogReady = false;
            v.FogUniform = false;
            v.FogDirty = false;
        }

        /// <summary>
        /// Terrain cells [x0..x1] x [y0..y1] (world, inclusive) changed: every view within fog range of them recomputes the
        /// texels that can be affected (its own chunk and its neighbours' edges).
        /// </summary>
        private void MarkFogCells(long x0, long y0, long x1, long y1)
        {
            int reach = fogCoarse.Margin * fogCoarse.Step;
            int cx0 = (int)((x0 - reach) >> WorldConstants.ChunkShift);
            int cx1 = (int)((x1 + reach) >> WorldConstants.ChunkShift);
            int cy0 = (int)((y0 - reach) >> WorldConstants.ChunkShift);
            int cy1 = (int)((y1 + reach) >> WorldConstants.ChunkShift);
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    ChunkView v;
                    if (!views.TryGetValue(DMath.PackXY(cx, cy), out v) || v.Fog == null || !v.FogReady)
                    { continue; }
                    RevealField f = v.Fog;
                    long ox = (long)cx << WorldConstants.ChunkShift;
                    long oy = (long)cy << WorldConstants.ChunkShift;
                    int tx0 = Math.Max(-1, FloorDiv(x0 - ox, f.Step) - f.Margin);
                    int ty0 = Math.Max(-1, FloorDiv(y0 - oy, f.Step) - f.Margin);
                    int tx1 = Math.Min(f.Res, FloorDiv(x1 - ox, f.Step) + f.Margin);
                    int ty1 = Math.Min(f.Res, FloorDiv(y1 - oy, f.Step) + f.Margin);
                    if (tx0 > tx1 || ty0 > ty1)
                    { continue; }
                    if (!v.FogDirty)
                    {
                        v.FogDirty = true;
                        v.FogDirtySince = fogFrame;
                        v.FogMinX = tx0;
                        v.FogMinY = ty0;
                        v.FogMaxX = tx1;
                        v.FogMaxY = ty1;
                        continue;
                    }
                    v.FogMinX = Math.Min(v.FogMinX, tx0);
                    v.FogMinY = Math.Min(v.FogMinY, ty0);
                    v.FogMaxX = Math.Max(v.FogMaxX, tx1);
                    v.FogMaxY = Math.Max(v.FogMaxY, ty1);
                }
            }
        }

        private static int FloorDiv(long a, int b)
        {
            return (int)(a >= 0 ? a / b : -((-a + b - 1) / b));
        }

        /// <summary>
        /// 0 = every cell air, 1 = every cell solid, 2 = mixed, for a chunk as the fog sees it. Above the surface is air;
        /// a chunk that is not loaded yet counts as solid rock (it marks its neighbours when it arrives with air in it).
        /// </summary>
        private int FogChunkKind(int cx, int cy, out TerrainChunk ch)
        {
            ch = null;
            if (cy >= 0)
            { return 0; }
            ch = world.Terrain.GetChunkOrNull(new ChunkCoord(cx, cy));
            if (ch == null || !ch.Loaded)
            { return 1; }
            if (ch.AllAir)
            { return 0; }
            return ch.AirCount == 0 ? 1 : 2;
        }

        /// <summary>Recomputes overlay texels [tx0..tx1] x [ty0..ty1] (inclusive, -1 .. Res) of a view and uploads them.</summary>
        private void ComputeFog(ChunkView v, int tx0, int ty0, int tx1, int ty1)
        {
            RevealField f = v.Fog;
            int res = f.Res;
            bool full = tx0 <= -1 && ty0 <= -1 && tx1 >= res && ty1 >= res;
            v.FogDirty = false;
            FogUpdatesLastFrame++;
            FogUpdatesTotal++;
            if (full && AllRockAround(v.Coord))
            {
                if (v.FogReady && v.FogUniform)
                { return; }
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                NativeArray<Color32> all = v.FogTex.GetPixelData<Color32>(0);
                Color32 dark = new Color32(255, 255, 255, 255);
                for (int i = 0; i < all.Length; i++)
                {
                    all[i] = dark;
                }
                v.FogTex.Apply(false, false);
                v.FogReady = true;
                v.FogUniform = true;
                fogTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                return;
            }
            FogDistances(v.Coord, f, tx0, ty0, tx1, ty1);
            WriteFog(v, tx0, ty0, tx1, ty1, full);
        }

        /// <summary>
        /// Chamfer distances to open space for overlay texels [tx0..tx1] x [ty0..ty1] of a chunk, into fogDist (a window
        /// Margin texels wider on each side; its origin and width in fogX0, fogY0, fogW).
        /// </summary>
        private void FogDistances(ChunkCoord coord, RevealField f, int tx0, int ty0, int tx1, int ty1)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            int res = f.Res;
            TerrainChunk n;
            int m = f.Margin;
            int wx0 = tx0 - m;
            int wy0 = ty0 - m;
            int ww = tx1 - tx0 + 1 + 2 * m;
            int wh = ty1 - ty0 + 1 + 2 * m;
            if (fogDist.Length < ww * wh)
            {
                fogDist = new int[ww * wh];
                CountAlloc((long)ww * wh * 4 + 32);
            }
            int[] d = fogDist;
            int step = f.Step;
            int solid = f.Cap + RevealField.Unit;
            // The window never reaches past the eight neighbours (Margin <= Res): fill it chunk by chunk.
            for (int dy = -1; dy <= 1; dy++)
            {
                int sy0 = Math.Max(wy0, dy * res);
                int sy1 = Math.Min(wy0 + wh - 1, dy * res + res - 1);
                if (sy0 > sy1)
                { continue; }
                for (int dx = -1; dx <= 1; dx++)
                {
                    int sx0 = Math.Max(wx0, dx * res);
                    int sx1 = Math.Min(wx0 + ww - 1, dx * res + res - 1);
                    if (sx0 > sx1)
                    { continue; }
                    int kind = FogChunkKind(coord.x + dx, coord.y + dy, out n);
                    int caves = 0;
                    int hidden = kind == 1 || n == null ? 0 : HiddenCaves(n, out caves);
                    if (hidden > 0)
                    {
                        FogFillHidden(d, n, hidden, caves, sx0, sy0, sx1, sy1, dx, dy, res, step, wx0, wy0, ww, solid);
                        continue;
                    }
                    if (kind != 2)
                    {
                        int fill = kind == 0 ? 0 : solid;
                        for (int ty = sy0; ty <= sy1; ty++)
                        {
                            int row = (ty - wy0) * ww - wx0;
                            for (int tx = sx0; tx <= sx1; tx++)
                            {
                                d[row + tx] = fill;
                            }
                        }
                        continue;
                    }
                    byte[] cells = n.Cells;
                    ushort[] blockAir = n.BlockAir;
                    for (int ty = sy0; ty <= sy1; ty++)
                    {
                        int row = (ty - wy0) * ww - wx0;
                        int ly = (ty - dy * res) * step;
                        int blockRow = (ly >> WorldConstants.BlockShift) * WorldConstants.BlocksPerChunkSide;
                        for (int tx = sx0; tx <= sx1; tx++)
                        {
                            int lx = (tx - dx * res) * step;
                            int air = blockAir[blockRow + (lx >> WorldConstants.BlockShift)];
                            bool open;
                            if (air == 0)
                            {
                                open = false;
                            }
                            else if (step >= WorldConstants.BlockSize || air == WorldConstants.BlockSize * WorldConstants.BlockSize)
                            {
                                open = true;
                            }
                            else
                            {
                                open = false;
                                for (int yy = 0; yy < step && !open; yy++)
                                {
                                    int cellRow = ((ly + yy) << WorldConstants.ChunkShift) | lx;
                                    for (int xx = 0; xx < step; xx++)
                                    {
                                        if (cells[cellRow + xx] == WorldConstants.Air)
                                        {
                                            open = true;
                                            break;
                                        }
                                    }
                                }
                            }
                            d[row + tx] = open ? 0 : solid;
                        }
                    }
                }
            }
            f.Distances(d, ww, wh);
            fogX0 = wx0;
            fogY0 = wy0;
            fogW = ww;
            fogH = wh;
            fogTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }

        /// <summary>Every texel of [tx0..tx1] x [ty0..ty1] in fogDist is fully dark.</summary>
        private bool FogAllDark(RevealField f, int tx0, int ty0, int tx1, int ty1)
        {
            int[] d = fogDist;
            for (int ty = ty0; ty <= ty1; ty++)
            {
                int src = (ty - fogY0) * fogW - fogX0;
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    if (f.Alpha(d[src + tx]) != 255)
                    { return false; }
                }
            }
            return true;
        }

        /// <summary>fogDist (the last whole window FogDistances made) has an open texel anywhere, margin included.</summary>
        private bool OpenInWindow()
        {
            int[] d = fogDist;
            int n = fogW * fogH;
            for (int i = 0; i < n; i++)
            {
                if (d[i] == 0)
                { return true; }
            }
            return false;
        }

        /// <summary>fogDist (whole chunk window for f) has an open texel inside the chunk itself.</summary>
        private bool OpenInside(RevealField f)
        {
            int[] d = fogDist;
            for (int ty = 0; ty < f.Res; ty++)
            {
                int src = (ty - fogY0) * fogW - fogX0;
                for (int tx = 0; tx < f.Res; tx++)
                {
                    if (d[src + tx] == 0)
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>Writes overlay texels [tx0..tx1] x [ty0..ty1] from fogDist into the view's texture and uploads it.</summary>
        private void WriteFog(ChunkView v, int tx0, int ty0, int tx1, int ty1, bool full)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            RevealField f = v.Fog;
            int size = f.Res + 2;
            int[] d = fogDist;
            NativeArray<Color32> px = v.FogTex.GetPixelData<Color32>(0);
            bool uniform = full;
            for (int ty = ty0; ty <= ty1; ty++)
            {
                int src = (ty - fogY0) * fogW - fogX0;
                int dst = (ty + 1) * size + 1;
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    byte a = f.Alpha(d[src + tx]);
                    if (a != 255)
                    {
                        uniform = false;
                    }
                    px[dst + tx] = new Color32(255, 255, 255, a);
                }
            }
            v.FogTex.Apply(false, false);
            v.FogReady = true;
            v.FogUniform = uniform;
            fogTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }

        /// <summary>
        /// Caves with cells in a chunk that no dug space has reached yet (into hiddenCaves). Their air is not open space for
        /// the overlay: a cave stays dark until the mine opens into it or comes within reveal distance of it.
        /// </summary>
        private int HiddenCaves(TerrainChunk n, out int caves)
        {
            long ox = n.Coord.OriginCellX;
            long oy = n.Coord.OriginCellY;
            caves = world.Generator.CavesInRect(ox, oy, ox + WorldConstants.ChunkMask, oy + WorldConstants.ChunkMask, fogCaves);
            int hidden = 0;
            for (int i = 0; i < caves; i++)
            {
                if (!world.Terrain.IsCaveOpened(fogCaves[i].Key))
                {
                    hiddenCaves[hidden++] = fogCaves[i];
                }
            }
            return hidden;
        }

        /// <summary>The overlay window for one neighbour chunk with closed caves: a texel is open if it has air outside them.</summary>
        private void FogFillHidden(int[] d, TerrainChunk n, int hidden, int caves, int sx0, int sy0, int sx1, int sy1, int dx, int dy, int res, int step, int wx0, int wy0, int ww, int solid)
        {
            byte[] cells = n.AllAir ? null : n.Cells;
            ushort[] blockAir = n.BlockAir;
            long ox = n.Coord.OriginCellX;
            long oy = n.Coord.OriginCellY;
            // Untouched ground has no dug air: with every cave in it closed, nothing in it is open.
            bool noneOpen = !n.Modified && hidden == caves;
            WorldGenerator gen = world.Generator;
            for (int ty = sy0; ty <= sy1; ty++)
            {
                int row = (ty - wy0) * ww - wx0;
                int ly = (ty - dy * res) * step;
                int blockRow = (ly >> WorldConstants.BlockShift) * WorldConstants.BlocksPerChunkSide;
                for (int tx = sx0; tx <= sx1; tx++)
                {
                    int lx = (tx - dx * res) * step;
                    bool open = false;
                    if (!noneOpen && (cells == null || blockAir[blockRow + (lx >> WorldConstants.BlockShift)] > 0))
                    {
                        for (int yy = 0; yy < step && !open; yy++)
                        {
                            int cellRow = (ly + yy) << WorldConstants.ChunkShift;
                            for (int xx = 0; xx < step; xx++)
                            {
                                if (cells != null && cells[cellRow | (lx + xx)] != WorldConstants.Air)
                                { continue; }
                                long x = ox + lx + xx;
                                long y = oy + ly + yy;
                                bool closed = false;
                                for (int k = 0; k < hidden && !closed; k++)
                                {
                                    closed = gen.InCave(ref hiddenCaves[k], x, y);
                                }
                                if (!closed)
                                {
                                    open = true;
                                    break;
                                }
                            }
                        }
                    }
                    d[row + tx] = open ? 0 : solid;
                }
            }
        }

        /// <summary>
        /// False while the ground at a cell is hidden by the darkness overlay (far from any open space). Cells whose chunk is
        /// not drawn count as revealed: there is nothing on screen to hide.
        /// </summary>
        public bool IsRevealed(long cellX, long cellY) => ReadReveal(cellX,cellY,true);

        // Wait for the actual ground and fog mask before advertising a find.
        // Other clients still treat unrendered chunks as revealed.
        internal bool CanShowClue(long cellX, long cellY) => ReadReveal(cellX,cellY,false);

        private bool ReadReveal(long cellX,long cellY,bool pendingVisible)
        {
            if (!FogEnabled || cellY >= 0)
            { return true; }
            ChunkView v;
            if (!views.TryGetValue(ChunkCoord.FromCell(cellX, cellY).Key, out v) || v.Fog == null || !v.FogReady)
            { return pendingVisible; }
            if (v.FogUniform)
            { return false; }
            int tx = (int)(cellX & WorldConstants.ChunkMask) / v.Fog.Step;
            int ty = (int)(cellY & WorldConstants.ChunkMask) / v.Fog.Step;
            return v.FogTex.GetPixelData<Color32>(0)[(ty + 1) * (v.Fog.Res + 2) + tx + 1].a < 200;
        }

        /// <summary>A change within RimCells of a shared edge recolours the neighbour's rim or shadow there too.</summary>
        private void MarkNeighbourEdges(TerrainChunk ch)
        {
            if (ch.DirtyMinX < RimCells)
            {
                MarkEdge(ch.Coord.x - 1, ch.Coord.y);
            }
            if (ch.DirtyMaxX > 255 - RimCells)
            {
                MarkEdge(ch.Coord.x + 1, ch.Coord.y);
            }
            if (ch.DirtyMinY < RimCells)
            {
                MarkEdge(ch.Coord.x, ch.Coord.y - 1);
            }
            if (ch.DirtyMaxY > 255 - RimCells)
            {
                MarkEdge(ch.Coord.x, ch.Coord.y + 1);
            }
        }

        /// <summary>Redraws the outer RimCells rows and columns of a full-detail picture with the real neighbour chunks.</summary>
        private void FillEdges(ChunkView v, TerrainChunk ch)
        {
            FillRect(v, ch, 0, 0, 255, RimCells - 1);
            FillRect(v, ch, 0, 256 - RimCells, 255, 255);
            FillRect(v, ch, 0, RimCells, RimCells - 1, 255 - RimCells);
            FillRect(v, ch, 256 - RimCells, RimCells, 255, 255 - RimCells);
        }

        private void MarkEdge(int cx, int cy)
        {
            ChunkView v;
            if (views.TryGetValue(DMath.PackXY(cx, cy), out v) && v.Lod == 0)
            {
                v.EdgeRefresh = true;
            }
        }

        // ------------------------------------------------------------------ pictures from the worker threads

        /// <summary>
        /// Asks a worker for the view's picture at a LOD (with the back wall samples of that detail if the chunk has air and
        /// the view has none). False if it must ask again next frame. Without background threads (tests) the picture is
        /// painted and uploaded here, under the same upload and time budgets.
        /// </summary>
        private bool StartPaint(ChunkView v, TerrainChunk ch, int lod)
        {
            if (v.PaintPending && v.PaintLod == lod)
            { return true; }
            bool threaded = world.Terrain.UseBackgroundThreads;
            int size = TexSize(lod);
            int texels = size * size;
            bool makeBase = (ch.AllAir || ch.AirCount > 0) && !BaseUsable(v, lod);
            if (threaded)
            {
                if (PaintsInFlight > 0 && paintTexelsInFlight + texels > MaxPaintTexelsInFlight)
                { return false; }
                if (makeBase && basePool[lod].Count == 0 && BaseAllocsLastFrame >= MaxBaseAllocsPerFrame)
                { return false; }
                // Fix round 4 (QA C12): past the colour buffers made at start-up a request waits for one to come back
                // (every job returns its buffer) instead of allocating hundreds in one zoom frame (a collection).
                if (colorPool[lod].Count == 0 && buffersByLod[lod] > 0)
                { return false; }
            }
            else if (texelBudget < texels || PassTimeUp())
            { return false; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            PaintJob job;
            if (jobPool.Count > 0)
            {
                job = jobPool.Pop();
            }
            else
            {
                job = new PaintJob();
                CountAlloc(128);
            }
            job.Gen = world.Generator;
            job.Palette = palette;
            job.Coord = v.Coord;
            job.Chunk = ch;
            // The arrays as they are now: the worker reads them while the simulation may write single cells (a stale
            // cell is repainted from the chunk's dirty rectangle once the picture is up).
            job.Cells = ch.AllAir ? null : ch.Cells;
            job.BlockAir = ch.BlockAir;
            job.Base = makeBase ? null : (BaseUsable(v, lod) ? v.Base : null);
            job.BaseLod = v.BaseLod;
            job.BaseOut = makeBase ? RentBase(lod) : null;
            job.Colors = RentColors(lod);
            job.Lod = lod;
            job.Seq = ++paintSeq;
            job.Epoch = paintEpoch;
            job.Version = ch.Version;
            job.Failed = false;
            v.PaintPending = true;
            v.PaintSeq = job.Seq;
            v.PaintLod = lod;
            PaintRequests++;
            if (makeBase)
            {
                BaseRequests++;
            }
            if (!threaded)
            {
                RunPaint(job);
                FinishPaint(job);
                baseTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                return true;
            }
            if (paintWorkers == null)
            {
                StartPaintWorkers();
            }
            PaintsInFlight++;
            paintTexelsInFlight += texels;
            lock (paintTodo)
            {
                paintTodo.Enqueue(job);
            }
            paintWake.Release();
            baseTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            return true;
        }

        private byte[] RentBase(int lod)
        {
            if (basePool[lod].Count > 0)
            { return basePool[lod].Pop(); }
            int size = TexSize(lod);
            BaseAllocsLastFrame++;
            BaseAllocsTotal++;
            CountAlloc(size * size + 32);
            return new byte[size * size];
        }

        private Color32[] RentColors(int lod)
        {
            if (colorPool[lod].Count > 0)
            { return colorPool[lod].Pop(); }
            int size = TexSize(lod);
            CountAlloc(size * size * 4 + 32);
            return new Color32[size * size];
        }

        private void StartPaintWorkers()
        {
            paintWorkers = new System.Threading.Thread[PaintThreads];
            for (int i = 0; i < PaintThreads; i++)
            {
                System.Threading.Thread t = new System.Threading.Thread(PaintWorker);
                t.IsBackground = true;
                t.Priority = System.Threading.ThreadPriority.BelowNormal;
                t.Name = "TerrainPaint" + i;
                paintWorkers[i] = t;
                t.Start();
            }
            CountAlloc(PaintThreads * 512);
        }

        /// <summary>Worker thread loop: waits for requests and paints them until the renderer is destroyed.</summary>
        private void PaintWorker()
        {
            while (true)
            {
                paintWake.Wait();
                if (paintStop)
                { return; }
                while (!paintStop)
                {
                    PaintJob job = null;
                    lock (paintTodo)
                    {
                        if (paintTodo.Count > 0)
                        {
                            job = paintTodo.Dequeue();
                        }
                    }
                    if (job == null)
                    { break; }
                    if (job.Epoch != paintEpoch)
                    {
                        // The zoom moved on before its turn: the main thread drops it and asks at the new detail.
                        job.Failed = true;
                    }
                    else
                    {
                        RunPaint(job);
                    }
                    lock (paintDone)
                    {
                        paintDone.Enqueue(job);
                    }
                }
            }
        }

        /// <summary>
        /// Worker thread (main thread without background threads): the back wall samples if asked, then every texel's colour.
        /// Reads only the job's arrays, the generator and the palette; all are safe to read from any thread.
        /// </summary>
        private static void RunPaint(PaintJob job)
        {
            try
            {
                int size = TexSize(job.Lod);
                byte[] baseCells = job.Base;
                int baseLod = job.BaseLod;
                if (job.BaseOut != null)
                {
                    if (job.Lod == 0)
                    {
                        job.Gen.GenerateBase(job.Coord, job.BaseOut);
                    }
                    else if (job.Lod >= 2)
                    {
                        // 4096 samples or fewer: asking the generator per texel is far cheaper than making all 65,536
                        // cells (which kept a wide zoom waiting 30 frames behind 190 chunks).
                        int step = WorldConstants.ChunkSize / size;
                        int half = step / 2;
                        long bx = job.Coord.OriginCellX;
                        long by = job.Coord.OriginCellY;
                        byte[] dst = job.BaseOut;
                        for (int ty = 0; ty < size; ty++)
                        {
                            for (int tx = 0; tx < size; tx++)
                            {
                                dst[ty * size + tx] = job.Gen.BaseMaterialAt(bx + tx * step + half, by + ty * step + half);
                            }
                        }
                    }
                    else
                    {
                        byte[] full = baseScratch;
                        if (full == null)
                        {
                            full = new byte[WorldConstants.ChunkCellCount];
                            baseScratch = full;
                        }
                        job.Gen.GenerateBase(job.Coord, full);
                        int step = WorldConstants.ChunkSize / size;
                        int half = step / 2;
                        byte[] dst = job.BaseOut;
                        for (int ty = 0; ty < size; ty++)
                        {
                            int row = (ty * step + half) << WorldConstants.ChunkShift;
                            for (int tx = 0; tx < size; tx++)
                            {
                                dst[ty * size + tx] = full[row | (tx * step + half)];
                            }
                        }
                    }
                    baseCells = job.BaseOut;
                    baseLod = job.Lod;
                }
                long ox = job.Coord.OriginCellX;
                long oy = job.Coord.OriginCellY;
                if (job.Lod == 0)
                {
                    PaintFine(job.Colors, job.Cells, baseCells, job.Palette, ox, oy, job.Gen);
                }
                else
                {
                    int reads;
                    PaintCoarse(job.Colors, job.Lod, job.Cells, job.BlockAir, baseCells, baseLod, job.Palette, ox, oy, job.Gen, false, out reads);
                }
            }
            catch (Exception)
            {
                job.Failed = true;
            }
        }

        /// <summary>Uploads finished pictures, oldest request first, while this frame's upload budget and time last.</summary>
        private void IntegratePaint()
        {
            while (true)
            {
                PaintJob job = null;
                lock (paintDone)
                {
                    if (paintDone.Count > 0)
                    {
                        int size = TexSize(paintDone.Peek().Lod);
                        if (DrawsLastFrame == 0 || texelBudget >= size * size)
                        {
                            job = paintDone.Dequeue();
                        }
                    }
                }
                if (job == null)
                { return; }
                PaintsInFlight--;
                paintTexelsInFlight -= TexSize(job.Lod) * TexSize(job.Lod);
                FinishPaint(job);
                if (PassTimeUp())
                { return; }
            }
        }

        /// <summary>
        /// Views of the view still show a stand-in or another detail while their pictures are being painted: the main thread
        /// gives the workers the rest of this frame's terrain time (FillMsPerFrame) and uploads what they finish, so a zoom
        /// step usually ends in the frame it started. Not for repaints at the same detail or chunks outside the view.
        /// </summary>
        private void WaitForPaints()
        {
            double w0 = tickWatch.Elapsed.TotalMilliseconds;
            double limit = FillMsPerFrame > 0.0 ? FillMsPerFrame : w0 + UncappedWaitMs;
            while (waitingViews > 0 && PaintsInFlight > 0 && texelBudget > 0 && tickWatch.Elapsed.TotalMilliseconds < limit)
            {
                PaintJob job = null;
                lock (paintDone)
                {
                    if (paintDone.Count > 0)
                    {
                        job = paintDone.Dequeue();
                    }
                }
                if (job == null)
                {
                    System.Threading.Thread.Yield();
                    continue;
                }
                PaintsInFlight--;
                paintTexelsInFlight -= TexSize(job.Lod) * TexSize(job.Lod);
                FinishPaint(job);
            }
            WaitMs = tickWatch.Elapsed.TotalMilliseconds - w0;
        }

        /// <summary>
        /// Main thread: a painted picture goes into its view's texture (one copy and one upload; at full detail the outer
        /// rows are redrawn here, where the neighbour chunks can be read). Results for a view that left, was covered, asked
        /// again or changed detail meanwhile are dropped; the buffers return to their pools either way.
        /// </summary>
        private void FinishPaint(PaintJob job)
        {
            ChunkView v;
            bool live = views.TryGetValue(job.Coord.Key, out v) && v.PaintPending && v.PaintSeq == job.Seq;
            if (live)
            {
                v.PaintPending = false;
                TerrainChunk now = world.Terrain.GetChunkOrNull(job.Coord);
                live = !job.Failed && !v.Covered && now == job.Chunk && now.Loaded;
            }
            if (live && job.BaseOut != null)
            {
                ReleaseBase(v);
                v.Base = job.BaseOut;
                v.BaseLod = job.Lod;
                v.BaseReady = true;
                job.BaseOut = null;
            }
            if (live && job.Lod == currentLod)
            {
                // It showed a stand-in or another detail until now (see WaitsForPaint; PaintPending is already cleared).
                bool waited = v.Lod != job.Lod || v.Placeholder;
                long g0 = System.Diagnostics.Stopwatch.GetTimestamp();
                EnsureGo(v);
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                goTicks += t0 - g0;
                EnsureTexture(v, job.Lod);
                v.Tex.GetPixelData<Color32>(0).CopyFrom(job.Colors);
                TerrainChunk ch = job.Chunk;
                if (job.Lod == 0)
                {
                    FillEdges(v, ch);
                }
                v.Tex.Apply(false, false);
                fillTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                v.RenderedVersion = job.Version;
                if (ch.Version == job.Version)
                {
                    ch.RenderDirty = false;
                }
                v.EdgeRefresh = false;
                v.Placeholder = false;
                v.GenPicture = false;
                if (!v.Go.activeSelf)
                {
                    v.Go.SetActive(true);
                }
                int texels = TexSize(job.Lod) * TexSize(job.Lod);
                texelBudget -= texels;
                DrawsLastFrame++;
                UploadsLastFrame++;
                UploadTexelsLastFrame += texels;
                if (waited && waitingViews > 0 && InView(v.Coord))
                {
                    waitingViews--;
                }
            }
            if (job.BaseOut != null)
            {
                ReturnBase(job.BaseOut, job.Lod);
            }
            if (colorPool[job.Lod].Count < ColorPoolCap[job.Lod])
            {
                colorPool[job.Lod].Push(job.Colors);
            }
            job.Gen = null;
            job.Palette = null;
            job.Chunk = null;
            job.Cells = null;
            job.BlockAir = null;
            job.Base = null;
            job.BaseOut = null;
            job.Colors = null;
            jobPool.Push(job);
        }

        private void ReleaseBase(ChunkView v)
        {
            if (v.Base != null)
            {
                ReturnBase(v.Base, v.BaseLod);
            }
            v.Base = null;
            v.BaseLod = 0;
            v.BaseReady = false;
        }

        private void ReturnBase(byte[] cells, int lod)
        {
            if (basePool[lod].Count < BasePoolCap[lod])
            {
                basePool[lod].Push(cells);
            }
        }

        /// <summary>The back wall material at a cell from samples of any detail (exact when they are of every cell or of the picture's own detail).</summary>
        private static byte BaseAt(byte[] samples, int lod, int lx, int ly)
        {
            if (lod == 0)
            { return samples[(ly << WorldConstants.ChunkShift) | lx]; }
            return samples[(ly >> lod) * (WorldConstants.ChunkSize >> lod) + (lx >> lod)];
        }

        /// <summary>Cells a full-detail edge treatment reaches from an exposed face (rim on the rock, shadow on the back wall).</summary>
        public const int RimCells = 2;
        // Neighbour bits of FineColor's mask: set = that neighbour is solid.
        private const int NUp = 1;
        private const int NDown = 2;
        private const int NLeft = 4;
        private const int NRight = 8;
        private const int NUp2 = 16;
        private const int NDown2 = 32;
        private const int NLeft2 = 64;
        private const int NRight2 = 128;
        private const int NAll = 255;

        /// <summary>
        /// A full-detail texel, lit from the top left. Rock: a 2-cell bevel on every face toward air (top and left lighter,
        /// bottom and right darker, the outer cell strongest) so the mass looks raised. Air: the back wall (the darkened rock
        /// it was cut from) with a 2-cell contact shadow below and right of rock, a lighter one on floors. solid: NUp.. bits.
        /// </summary>
        private static Color32 FineColor(MaterialPalette palette, byte mat, byte back, long x, long y, int solid)
        {
            int q = 256;
            if (mat == 0)
            {
                if (back == 0)
                { return new Color32(0, 0, 0, 0); }
                Color32 c = palette.SampleBack(back, x, y);
                if (solid == 0)
                { return c; }
                if ((solid & NUp) != 0)
                {
                    q = 128;
                }
                else if ((solid & NUp2) != 0)
                {
                    q = 184;
                }
                if ((solid & NLeft) != 0)
                {
                    q = q * 154 >> 8;
                }
                else if ((solid & NLeft2) != 0)
                {
                    q = q * 205 >> 8;
                }
                if ((solid & NDown) != 0)
                {
                    q = q * 210 >> 8;
                }
                if ((solid & NRight) != 0)
                {
                    q = q * 210 >> 8;
                }
                c = ShadeQ(c, Math.Max(80, q));
                c.a = MaterialPalette.BackAlpha;
                return c;
            }
            Color32 col = palette.Sample(mat, x, y);
            if (solid == NAll || mat == palette.SelfLit)
            { return col; }
            if ((solid & NUp) == 0)
            {
                q = 328;
            }
            else if ((solid & NUp2) == 0)
            {
                q = 287;
            }
            if ((solid & NLeft) == 0)
            {
                q = q * 292 >> 8;
            }
            else if ((solid & NLeft2) == 0)
            {
                q = q * 271 >> 8;
            }
            if ((solid & NDown) == 0)
            {
                q = q * 148 >> 8;
            }
            else if ((solid & NDown2) == 0)
            {
                q = q * 205 >> 8;
            }
            if ((solid & NRight) == 0)
            {
                q = q * 184 >> 8;
            }
            else if ((solid & NRight2) == 0)
            {
                q = q * 223 >> 8;
            }
            return ShadeQ(col, q);
        }

        /// <summary>FineColor's neighbour mask from the chunk's own cells; cells past the chunk's edge count as solid.</summary>
        private static int FineMask(byte[] cells, int lx, int ly)
        {
            int n = WorldConstants.ChunkSize;
            int i = (ly << WorldConstants.ChunkShift) | lx;
            if (cells == null)
            {
                int edge = 0;
                edge |= ly >= n - 1 ? NUp : 0;
                edge |= ly >= n - 2 ? NUp2 : 0;
                edge |= ly <= 0 ? NDown : 0;
                edge |= ly <= 1 ? NDown2 : 0;
                edge |= lx <= 0 ? NLeft : 0;
                edge |= lx <= 1 ? NLeft2 : 0;
                edge |= lx >= n - 1 ? NRight : 0;
                edge |= lx >= n - 2 ? NRight2 : 0;
                return edge;
            }
            int s = 0;
            s |= ly >= n - 1 || cells[i + n] != 0 ? NUp : 0;
            s |= ly >= n - 2 || cells[i + 2 * n] != 0 ? NUp2 : 0;
            s |= ly <= 0 || cells[i - n] != 0 ? NDown : 0;
            s |= ly <= 1 || cells[i - 2 * n] != 0 ? NDown2 : 0;
            s |= lx <= 0 || cells[i - 1] != 0 ? NLeft : 0;
            s |= lx <= 1 || cells[i - 2] != 0 ? NLeft2 : 0;
            s |= lx >= n - 1 || cells[i + 1] != 0 ? NRight : 0;
            s |= lx >= n - 2 || cells[i + 2] != 0 ? NRight2 : 0;
            return s;
        }

        /// <summary>
        /// Every texel of a full-detail picture (worker thread). Cells past the chunk's edge count as solid here: the main
        /// thread redraws the outer RimCells rows with the real neighbours when it uploads (FinishPaint).
        /// </summary>
        private static void PaintFine(Color32[] px, byte[] cells, byte[] baseCells, MaterialPalette palette, long ox, long oy, WorldGenerator gen)
        {
            int n = WorldConstants.ChunkSize;
            for (int ly = 0; ly < n; ly++)
            {
                int rowBase = ly << WorldConstants.ChunkShift;
                for (int lx = 0; lx < n; lx++)
                {
                    int i = rowBase | lx;
                    byte mat = cells == null ? (byte)0 : cells[i];
                    byte back = 0;
                    if (mat == 0)
                    {
                        back = baseCells != null ? baseCells[i] : (byte)0;
                        if (back == 0)
                        {
                            px[i] = new Color32(0, 0, 0, 0);
                            continue;
                        }
                    }
                    if (mat != 0) mat = palette.PaintedMaterial(mat, cells, 0, ox + lx, oy + ly, gen);
                    else back = palette.PaintedMaterial(back, baseCells, 0, ox + lx, oy + ly, gen);
                    px[i] = FineColor(palette, mat, back, ox + lx, oy + ly, FineMask(cells, lx, ly));
                }
            }
        }

        /// <summary>
        /// A region of a coarse picture (1 &lt;&lt; lod cells per texel, sampled at the block's centre): any thread. An air
        /// texel shows the back wall from the samples; with none and a generator given (stand-ins), one read serves the
        /// whole chunk. Returns the air texels drawn.
        /// </summary>
        private static int PaintCoarse(Color32[] px, int lod, byte[] cells, ushort[] blockAir, byte[] baseCells, int baseLod, MaterialPalette palette, long ox, long oy, WorldGenerator gen, bool standIn, out int reads, RectInt region = default)
        {
            int size = TexSize(lod);
            if (region.width == 0) region = new RectInt(0, 0, size, size);
            int step = WorldConstants.ChunkSize / size;
            int half = step / 2;
            int guess = -1;
            int air = 0;
            bool rim = lod <= CoarseRimMaxLod;
            reads = 0;
            for (int ty = region.yMin; ty < region.yMax; ty++)
            {
                int ly = ty * step + half;
                for (int tx = region.xMin; tx < region.xMax; tx++)
                {
                    int lx = tx * step + half;
                    byte mat = cells == null ? (byte)0 : cells[(ly << WorldConstants.ChunkShift) | lx];
                    if (mat == 0 && cells != null)
                    {
                        int blocks = blockAir[((ly >> 4) * 16) + (lx >> 4)];
                        if (blocks < 200)
                        {
                            mat = FirstSolidInBlock(cells, lx, ly, step);
                        }
                    }
                    if (mat == 0)
                    {
                        air++;
                        byte back = 0;
                        if (baseCells != null)
                        {
                            back = BaseAt(baseCells, baseLod, lx, ly);
                            back = palette.PaintedMaterial(back, baseCells, baseLod, ox + lx, oy + ly, gen);
                        }
                        else if (standIn)
                        {
                            if (guess < 0)
                            {
                                guess = gen.BaseMaterialAt(ox + lx, oy + ly);
                                reads++;
                            }
                            back = (byte)guess;
                        }
                        // Alpha 254 (BackAlpha, from SampleBack) marks a back wall texel: for the rim pass and the solid mask.
                        Color32 bc = back == 0 ? new Color32(0, 0, 0, 0) : palette.SampleBack(back, ox + lx, oy + ly);
                        px[ty * size + tx] = bc;
                        continue;
                    }
                    mat = palette.PaintedMaterial(mat, cells, 0, ox + lx, oy + ly, gen);
                    px[ty * size + tx] = palette.Sample(mat, ox + lx, oy + ly);
                }
            }
            if (rim && (air > 0 || region.width < size || region.height < size))
            {
                CoarseRim(px, size, region);
            }
            return air;
        }

        /// <summary>Coarse pictures (2 and 4 cells per texel) get a 1-texel rim: one screen pixel at their zoom, like the 2-cell rim of the fine picture at 1 px per cell. Stand-ins (16 x 16) get none.</summary>
        public const int CoarseRimMaxLod = 3;

        /// <summary>
        /// The coarse form of FineColor's bevel and contact shadow, one texel wide, at the mean strength of the fine 2-cell
        /// rim. Texels past the picture's edge count as the texel itself (no rim at chunk seams). Air texels carry alpha 254.
        /// </summary>
        private static void CoarseRim(Color32[] px, int size, RectInt region)
        {
            for (int ty = region.yMin; ty < region.yMax; ty++)
            {
                int row = ty * size;
                for (int tx = region.xMin; tx < region.xMax; tx++)
                {
                    int i = row + tx;
                    byte a = px[i].a;
                    if (a == 0)
                    { continue; }
                    bool open = a == 254;
                    bool up = ty < size - 1 ? px[i + size].a == 255 : !open;
                    bool down = ty > 0 ? px[i - size].a == 255 : !open;
                    bool left = tx > 0 ? px[i - 1].a == 255 : !open;
                    bool right = tx < size - 1 ? px[i + 1].a == 255 : !open;
                    int q = 256;
                    if (open)
                    {
                        q = up ? 156 : 256;
                        q = left ? q * 180 >> 8 : q;
                        q = down ? q * 233 >> 8 : q;
                        q = right ? q * 233 >> 8 : q;
                        if (q != 256)
                        {
                            Color32 s = ShadeQ(px[i], Math.Max(80, q));
                            s.a = 254;
                            px[i] = s;
                        }
                        continue;
                    }
                    q = up ? 256 : 307;
                    q = left ? q : q * 281 >> 8;
                    q = down ? q : q * 177 >> 8;
                    q = right ? q : q * 204 >> 8;
                    if (q != 256)
                    {
                        px[i] = ShadeQ(px[i], q);
                    }
                }
            }
        }

        /// <summary>A view gets its GameObject (picture and overlay renderers) the first time it draws a picture.</summary>
        private void EnsureGo(ChunkView v)
        {
            if (v.Go != null)
            { return; }
            if (goPool.Count > 0)
            {
                GoBundle b = goPool.Pop();
                v.Go = b.Go;
                v.Renderer = b.Renderer;
                v.FogRenderer = b.FogRenderer;
                v.Go.transform.localPosition = origin.CellToUnity(v.Coord.OriginCellX, v.Coord.OriginCellY, 0f);
                return;
            }
            GoBundle n = NewGoBundle();
            v.Go = n.Go;
            v.Renderer = n.Renderer;
            v.FogRenderer = n.FogRenderer;
            v.Go.transform.localPosition = origin.CellToUnity(v.Coord.OriginCellX, v.Coord.OriginCellY, 0f);
            GoCreatesLastFrame++;
        }

        private GoBundle NewGoBundle()
        {
            GoBundle b;
            b.Go = new GameObject("Chunk");
            b.Go.SetActive(false);
            b.Go.transform.SetParent(root, false);
            b.Renderer = RenderMaterials.Lit2D(b.Go);
            b.Renderer.sortingOrder = SortingOrder;
            if (RenderMaterials.SolidMask != null && RenderMaterials.Lit != null)
            {
                // Drawn a second time for the stencil only: where the ground is solid, figures are not drawn.
                b.Renderer.sharedMaterials = new Material[] { RenderMaterials.Lit, RenderMaterials.SolidMask };
            }
            GameObject fog = new GameObject("Fog");
            fog.transform.SetParent(b.Go.transform, false);
            b.FogRenderer = fog.AddComponent<SpriteRenderer>();
            if (RenderMaterials.Unlit != null)
            {
                b.FogRenderer.sharedMaterial = RenderMaterials.Unlit;
            }
            // Reserve +1 for the fracture details, between the ground's
            // stencil and its fog. The full-dark cover strips match this fog.
            b.FogRenderer.sortingOrder = SortingOrder + 2;
            b.FogRenderer.color = FogColor;
            goMade++;
            return b;
        }

        private static PooledTex NewChunkTexture(int lod)
        {
            int size = TexSize(lod);
            PooledTex t;
            t.Tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.Tex.filterMode = FilterMode.Point;
            t.Tex.wrapMode = TextureWrapMode.Clamp;
            t.Tex.name = "ChunkTex";
            float ppu = size / (float)WorldConstants.ChunkMeters;
            t.Sprite = Sprite.Create(t.Tex, new Rect(0, 0, size, size), Vector2.zero, ppu, 0, SpriteMeshType.FullRect);
            return t;
        }

        private static PooledTex NewFogTexture(RevealField f)
        {
            int size = f.Res + 2;
            PooledTex t;
            t.Tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.Tex.filterMode = FilterMode.Bilinear;
            t.Tex.wrapMode = TextureWrapMode.Clamp;
            t.Tex.name = "ChunkFog";
            float ppu = f.Res / (float)WorldConstants.ChunkMeters;
            t.Sprite = Sprite.Create(t.Tex, new Rect(1, 1, f.Res, f.Res), Vector2.zero, ppu, 0, SpriteMeshType.FullRect);
            return t;
        }

        /// <summary>
        /// On a quiet frame (nothing waiting, terrain under PrewarmQuietMs so far) makes a few chunk GameObjects, stand-in
        /// textures and coarse overlays for the pools, up to a fixed count, so a first zoom-out finds them made.
        /// </summary>
        private void PrewarmSome()
        {
            if (!Prewarm || tickWatch.Elapsed.TotalMilliseconds >= PrewarmQuietMs || PlaceholderViews > 0 || DetailPendingViews > 0)
            { return; }
            for (int i = 0; i < PrewarmPerFrame; i++)
            {
                if (goMade < PrewarmGo)
                {
                    goPool.Push(NewGoBundle());
                    continue;
                }
                if (standInsMade < PrewarmStandIns)
                {
                    PooledTex t = NewChunkTexture(PlaceholderLod);
                    PoolTexture(t.Tex, t.Sprite);
                    PooledTex g = NewFogTexture(fogCoarse);
                    PoolFog(g.Tex, g.Sprite);
                    standInsMade++;
                    continue;
                }
                return;
            }
        }

        /// <summary>One spare buffer set for the next detail level that is short of them. False once all are made.</summary>
        private bool PrewarmBuffer()
        {
            int n = buffersMade;
            for (int lod = 0; lod < PrewarmBuffers.Length; lod++)
            {
                if (n >= PrewarmBuffers[lod])
                {
                    n -= PrewarmBuffers[lod];
                    continue;
                }
                int size = TexSize(lod);
                colorPool[lod].Push(new Color32[size * size]);
                CountAlloc(size * size * 4 + 32);
                buffersByLod[lod]++;
                if (lod >= 2)
                {
                    basePool[lod].Push(new byte[size * size]);
                    CountAlloc(size * size + 32);
                }
                buffersMade++;
                return true;
            }
            return false;
        }

        private void EnsureTexture(ChunkView v, int lod)
        {
            using (StartupProfiler.Measure(ProfScope.TerrainTexture))
            {
                EnsureTextureInner(v, lod);
            }
        }

        private void EnsureTextureInner(ChunkView v, int lod)
        {
            ClearFlat(v);
            if (v.Lod == lod && v.Tex != null)
            { return; }
            int size = TexSize(lod);
            if (v.Tex == null || v.Tex.width != size)
            {
                if (v.Tex != null)
                {
                    PoolTexture(v.Tex, v.Sprite);
                }
                Stack<PooledTex> stack = texPool[lod];
                if (stack.Count > 0)
                {
                    PooledTex t = stack.Pop();
                    PooledTexels -= (long)size * size;
                    v.Tex = t.Tex;
                    v.Sprite = t.Sprite;
                }
                else
                {
                    PooledTex t = NewChunkTexture(lod);
                    v.Tex = t.Tex;
                    v.Sprite = t.Sprite;
                }
                v.Renderer.sprite = v.Sprite;
            }
            v.Lod = lod;
        }

        private void FillFull(ChunkView v, TerrainChunk ch, bool update)
        {
            using (StartupProfiler.Measure(ProfScope.TerrainTexture))
            {
                FillFullInner(v, ch, update);
            }
        }

        // A 16-cell block's air count influences all of its samples. The material
        // at an art dot's centre can tint cells on the other side of the block.
        // Include both, plus one texel for bevels and shadows on the boundary.
        private static RectInt CoarseDamage(TerrainChunk ch, int lod)
        {
            const int radius = WorldArtGrid.CellsPerDot / 2;
            const int blockMask = WorldConstants.BlockSize - 1;
            int size = TexSize(lod);
            int x0 = (Math.Min(ch.DirtyMinX & ~blockMask, ch.DirtyMinX - radius) >> lod) - 1;
            int y0 = (Math.Min(ch.DirtyMinY & ~blockMask, ch.DirtyMinY - radius) >> lod) - 1;
            int x1 = (Math.Max(ch.DirtyMaxX | blockMask, ch.DirtyMaxX + radius) >> lod) + 2;
            int y1 = (Math.Max(ch.DirtyMaxY | blockMask, ch.DirtyMaxY + radius) >> lod) + 2;
            x0 = Math.Max(x0, 0);
            y0 = Math.Max(y0, 0);
            return new RectInt(x0, y0, Math.Min(x1, size) - x0, Math.Min(y1, size) - y0);
        }

        private void FillFullInner(ChunkView v, TerrainChunk ch, bool update)
        {
            fillApprox = false;
            if (v.Lod == 0)
            {
                FillRect(v, ch, 0, 0, 255, 255);
                return;
            }
            Color32[] px = mainColors[v.Lod];
            if (px == null)
            {
                int size = TexSize(v.Lod);
                px = new Color32[size * size];
                mainColors[v.Lod] = px;
                CountAlloc(size * size * 4 + 32);
            }
            RectInt damage = default;
            var pixels = v.Tex.GetPixelData<Color32>(0);
            if (update && ch.RenderDirty && !ch.AllAir && !v.Placeholder && !v.GenPicture &&
                v.Lod <= CoarseRimMaxLod && BaseUsable(v, v.Lod))
            {
                damage = CoarseDamage(ch, v.Lod);
                // Keep the neighbouring alpha for the rim pass. Only the repainted
                // region is shaded, so old pixels never receive a second shadow.
                if (damage.width * damage.height < px.Length) pixels.CopyTo(px);
            }
            int reads;
            int air = PaintCoarse(px, v.Lod, ch.AllAir ? null : ch.Cells, ch.BlockAir, v.Base, v.BaseLod, palette, ch.Coord.OriginCellX, ch.Coord.OriginCellY, world.Generator, standInGen && v.Base == null, out reads, damage);
            SyncBaseCells += reads;
            fillApprox = air > 0 && !BaseUsable(v, v.Lod);
            pixels.CopyFrom(px);
        }

        private static byte FirstSolidInBlock(byte[] cells, int cx, int cy, int step)
        {
            int half = step / 2;
            for (int y = Math.Max(0, cy - half); y < Math.Min(256, cy + half); y++)
            {
                for (int x = Math.Max(0, cx - half); x < Math.Min(256, cx + half); x++)
                {
                    byte m = cells[(y << WorldConstants.ChunkShift) | x];
                    if (m != 0)
                    { return m; }
                }
            }
            return 0;
        }

        /// <summary>Loaded side neighbours of the chunk FillRect is drawing (null: not loaded), looked up once per call, not per cell.</summary>
        private TerrainChunk edgeLeft;
        private TerrainChunk edgeRight;
        private TerrainChunk edgeDown;
        private TerrainChunk edgeUp;

        private TerrainChunk LoadedOrNull(int cx, int cy)
        {
            TerrainChunk n = world.Terrain.GetChunkOrNull(new ChunkCoord(cx, cy));
            return n != null && n.Loaded ? n : null;
        }

        /// <summary>Solid at a local cell; past the chunk's edge (at most RimCells, one side at a time) from the side neighbours FillRect fetched.</summary>
        private bool SolidAt(TerrainChunk ch, int lx, int ly)
        {
            if (lx >= 0 && lx < 256 && ly >= 0 && ly < 256)
            { return !ch.AllAir && ch.Cells[(ly << WorldConstants.ChunkShift) | lx] != 0; }
            TerrainChunk n = lx < 0 ? edgeLeft : (lx > 255 ? edgeRight : (ly < 0 ? edgeDown : edgeUp));
            if (n != null)
            { return !n.AllAir && n.Cells[((ly & WorldConstants.ChunkMask) << WorldConstants.ChunkShift) | (lx & WorldConstants.ChunkMask)] != 0; }
            return world.Terrain.IsSolid(ch.Coord.OriginCellX + lx, ch.Coord.OriginCellY + ly);
        }

        /// <summary>Writes cells [x0..x1]x[y0..y1] (local, clamped) of a full-detail picture with the RimCells edge treatment (FineColor).</summary>
        private void FillRect(ChunkView v, TerrainChunk ch, int x0, int y0, int x1, int y1)
        {
            if (v.Lod != 0)
            { return; }
            x0 = Math.Max(0, x0);
            y0 = Math.Max(0, y0);
            x1 = Math.Min(255, x1);
            y1 = Math.Min(255, y1);
            NativeArray<Color32> px = v.Tex.GetPixelData<Color32>(0);
            long ox = ch.Coord.OriginCellX;
            long oy = ch.Coord.OriginCellY;
            Color32 clear = new Color32(0, 0, 0, 0);
            byte[] cells = ch.AllAir ? null : ch.Cells;
            byte[] baseCells = v.BaseLod == 0 ? v.Base : null;
            int cx = ch.Coord.x;
            int cy = ch.Coord.y;
            edgeLeft = x0 < RimCells ? LoadedOrNull(cx - 1, cy) : null;
            edgeRight = x1 > 255 - RimCells ? LoadedOrNull(cx + 1, cy) : null;
            edgeDown = y0 < RimCells ? LoadedOrNull(cx, cy - 1) : null;
            edgeUp = y1 > 255 - RimCells ? LoadedOrNull(cx, cy + 1) : null;
            for (int ly = y0; ly <= y1; ly++)
            {
                int rowBase = ly << WorldConstants.ChunkShift;
                for (int lx = x0; lx <= x1; lx++)
                {
                    byte mat = cells == null ? (byte)0 : cells[rowBase | lx];
                    byte back = 0;
                    if (mat == 0)
                    {
                        back = baseCells != null ? baseCells[rowBase | lx] : (byte)0;
                        if (back == 0)
                        {
                            px[rowBase | lx] = clear;
                            continue;
                        }
                    }
                    int solid;
                    if (lx >= RimCells && lx < 256 - RimCells && ly >= RimCells && ly < 256 - RimCells)
                    {
                        solid = FineMask(cells, lx, ly);
                    }
                    else
                    {
                        solid = SolidAt(ch, lx, ly + 1) ? NUp : 0;
                        solid |= SolidAt(ch, lx, ly + 2) ? NUp2 : 0;
                        solid |= SolidAt(ch, lx, ly - 1) ? NDown : 0;
                        solid |= SolidAt(ch, lx, ly - 2) ? NDown2 : 0;
                        solid |= SolidAt(ch, lx - 1, ly) ? NLeft : 0;
                        solid |= SolidAt(ch, lx - 2, ly) ? NLeft2 : 0;
                        solid |= SolidAt(ch, lx + 1, ly) ? NRight : 0;
                        solid |= SolidAt(ch, lx + 2, ly) ? NRight2 : 0;
                    }
                    if (mat != 0) mat = palette.PaintedMaterial(mat, cells, 0, ox + lx, oy + ly, world.Generator);
                    else back = palette.PaintedMaterial(back, baseCells, 0, ox + lx, oy + ly, world.Generator);
                    px[rowBase | lx] = FineColor(palette, mat, back, ox + lx, oy + ly, solid);
                }
            }
            edgeLeft = null;
            edgeRight = null;
            edgeDown = null;
            edgeUp = null;
        }

        /// <summary>Scales a colour by q / 256 (integer, no float per texel).</summary>
        private static Color32 ShadeQ(Color32 c, int q)
        {
            return new Color32((byte)Math.Min(255, c.r * q >> 8), (byte)Math.Min(255, c.g * q >> 8), (byte)Math.Min(255, c.b * q >> 8), 255);
        }

        /// <summary>Chunks that must stay resident because they are being rendered.</summary>
        public bool IsViewed(ChunkCoord c)
        {
            return views.ContainsKey(c.Key);
        }
    }

    /// <summary>Near-black backdrop below the surface, behind the terrain chunks (shows only while a chunk is still loading).</summary>
    public sealed class CaveBackdrop : MonoBehaviour
    {
        private Mesh mesh;
        private Camera cam;
        private WorldOrigin origin;
        private readonly Vector3[] verts = new Vector3[4];
        private readonly Vector2[] uvs = new Vector2[4];
        private MeshRenderer mr;
        private const double TileMeters = MaterialPalette.Size * WorldArtGrid.CellsPerDot * WorldConstants.CellSize;

        public void Init(Camera camera, WorldOrigin o, Texture2D tex, Material baseMaterial)
        {
            cam = camera;
            origin = o;
            mesh = new Mesh();
            mesh.name = "CaveBackdrop";
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors32 = new Color32[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) };
            mesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = gameObject.AddComponent<MeshRenderer>();
            Material m = new Material(baseMaterial);
            m.mainTexture = tex;
            // Only seen where a chunk is not drawn yet: dug space and caves have their own back wall in the chunk texture.
            m.color = new Color(0.07f, 0.07f, 0.09f, 1f);
            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Repeat;
            }
            mr.sharedMaterial = m;
            mr.sortingOrder = -300;
        }

        public void Tick()
        {
            if (PixelCapture.Isolate)
            {
                mr.enabled = false;
                return;
            }
            float h = cam.orthographicSize + 0.5f;
            float w = h * cam.aspect + 0.5f;
            Vector3 cp = cam.transform.position;
            WorldPoint c = origin.ToWorld(cp);
            double top = Math.Min(c.y + h, 0.0);
            double bottom = c.y - h;
            if (top <= bottom)
            {
                mr.enabled = false;
                return;
            }
            mr.enabled = true;
            double left = c.x - w;
            double right = c.x + w;
            verts[0] = origin.ToUnity(left, bottom, 5f);
            verts[1] = origin.ToUnity(left, top, 5f);
            verts[2] = origin.ToUnity(right, top, 5f);
            verts[3] = origin.ToUnity(right, bottom, 5f);
            double period = TileMeters * 1024.0;
            double baseX = Math.Floor(left / period) * period;
            double baseY = Math.Floor(bottom / period) * period;
            uvs[0] = Uv(left, bottom, baseX, baseY);
            uvs[1] = Uv(left, top, baseX, baseY);
            uvs[2] = Uv(right, top, baseX, baseY);
            uvs[3] = Uv(right, bottom, baseX, baseY);
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.RecalculateBounds();
        }

        private static Vector2 Uv(double x, double y, double baseX, double baseY)
        {
            return new Vector2((float)((x - baseX) / TileMeters), (float)((y - baseY) / TileMeters));
        }
    }
}
