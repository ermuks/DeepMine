using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// Pooled hit FX (chips, dust, impact ring) with a hard display budget. Under load only the effect density drops;
    /// mining and income are never affected.
    /// </summary>
    public sealed class FxSystem : MonoBehaviour
    {
        private struct Particle
        {
            public double X;
            public double Y;
            public float Vx;
            public float Vy;
            public float Age;
            public float Life;
            public int Kind;
            public int Frame0;
            public int Frames;
            public float Spin;
            public Color Color;
        }

        private GameWorld world;
        private WorldOrigin origin;
        private Camera cam;
        private DeepMineCatalog catalog;
        private MaterialPalette palette;
        private readonly List<Particle> particles = new List<Particle>();
        private readonly List<SpriteRenderer> views = new List<SpriteRenderer>();
        private Sprite[] dust;
        private Sprite[] ring;
        private Sprite[] soilChips;
        private Sprite[] stoneChips;
        private Sprite[] oreChips;
        private DeterministicRandom rng = new DeterministicRandom(1234);
        public int Budget = 320;
        public int Dropped;

        public void Init(GameWorld w, WorldOrigin o, Camera camera, DeepMineCatalog cat, MaterialPalette pal)
        {
            world = w;
            origin = o;
            cam = camera;
            catalog = cat;
            palette = pal;
            dust = Load("FX/Dust_0", 6);
            ring = MakeRings();
            soilChips = Load("FX/SoilChip_0", 4);
            stoneChips = Load("FX/StoneChip_0", 4);
            oreChips = Load("FX/OreChip_0", 4);
            world.Struck += OnStruck;
        }

        private Sprite[] Load(string prefix, int count)
        {
            Sprite[] s = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                s[i] = catalog.Sprite(prefix + i + ".png");
            }
            return s;
        }

        private const int RingFrames = 5;
        private static readonly Color DigRing = new Color(0.945f, 0.933f, 0.902f, 0.5f);

        /// <summary>
        /// The impact ring's frames, made once: circles of 4 to 12 px radius with a 2 px line, point-filtered, one texel
        /// to a unit, so the ring is drawn on screen pixels at the scale Tick gives it.
        /// </summary>
        private static Sprite[] MakeRings()
        {
            Sprite[] s = new Sprite[RingFrames];
            for (int f = 0; f < RingFrames; f++)
            {
                int r = 4 + f * 2;
                int n = 2 * r + 1;
                Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                t.filterMode = FilterMode.Point;
                t.wrapMode = TextureWrapMode.Clamp;
                Color32[] px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float d = Mathf.Sqrt((x - r) * (x - r) + (y - r) * (y - r));
                        px[y * n + x] = d <= r + 0.5f && d > r - 1.5f ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                    }
                }
                t.SetPixels32(px);
                t.Apply(false);
                // Pivot on a texel edge (the centre texel's corner): with the snapped position every texel covers whole pixels.
                s[f] = Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(r / (float)n, r / (float)n), 1f);
            }
            return s;
        }

        private bool OnScreen(double x, double y)
        {
            // The old camera centre (RenderView.CullCentre): this test gates random draws, so it must not move with the pixel grid.
            WorldPoint c = RenderView.Ready ? new WorldPoint(RenderView.CullX, RenderView.CullY) : origin.ToWorld(cam.transform.position);
            float h = cam.orthographicSize + 1f;
            float w = h * cam.aspect + 1f;
            return Math.Abs(x - c.x) < w && Math.Abs(y - c.y) < h;
        }

        private void OnStruck(Agent a, MiningShape shape, StrikeResult r)
        {
            double x = (shape.CenterX + 0.5) * WorldConstants.CellSize;
            double y = (shape.CenterY + 0.5) * WorldConstants.CellSize;
            if (!OnScreen(x, y))
            { return; }
            if (a.IsPlayer)
            {
                // The ring that says "here" is my miner's alone, a 2 px Bone line at half strength drawn on screen
                // pixels (critique round 2, I4/S11: a smooth amber ring on every strike of every worker read as a
                // debug overlay, and Amber is money).
                Spawn(x, y, 0f, 0f, 0.25f, 1, 0, ring.Length, DigRing);
            }
            if (r.Removed <= 0)
            { return; }
            Spawn(x, y, 0f, 0.15f, 0.42f, 0, 0, dust.Length, new Color(1f, 1f, 1f, 0.8f));
            int chips = Math.Min(7, 2 + (int)Math.Sqrt(r.Removed));
            byte mat = r.BestMaterial;
            Color tint = mat != 0 ? (Color)palette.Average[mat] : Color.white;
            int kind = ChipKind(mat);
            for (int i = 0; i < chips; i++)
            {
                float vx = rng.Range(-1.4f, 1.4f) - a.Motor.Facing * 0.3f;
                float vy = rng.Range(0.8f, 2.4f);
                Spawn(x, y, vx, vy, rng.Range(0.45f, 0.8f), kind, rng.Range(0, 4), 1, Color.Lerp(Color.white, tint, 0.55f));
            }
        }

        private int ChipKind(byte mat)
        {
            MaterialDef d = world.Defs.Materials.Get(mat);
            if (d == null)
            { return 2; }
            if (d.Key == "Soil" || d.Key == "Sand" || d.Key == "Gravel")
            { return 2; }
            if (d.IsRock || d.Key == "Obsidian" || d.Key == "Coal")
            { return 3; }
            return 4;
        }

        private void Spawn(double x, double y, float vx, float vy, float life, int kind, int frame0, int frames, Color color)
        {
            if (particles.Count >= Budget)
            {
                Dropped++;
                return;
            }
            Particle p = new Particle();
            p.X = x;
            p.Y = y;
            p.Vx = vx;
            p.Vy = vy;
            p.Life = life;
            p.Kind = kind;
            p.Frame0 = frame0;
            p.Frames = frames;
            p.Color = color;
            p.Spin = rng.Range(-540f, 540f);
            particles.Add(p);
        }

        private Sprite SpriteFor(Particle p)
        {
            float t = Mathf.Clamp01(p.Age / p.Life);
            switch (p.Kind)
            {
                case 0:
                    return dust[Mathf.Min(dust.Length - 1, (int)(t * dust.Length))];
                case 1:
                    return ring[Mathf.Min(ring.Length - 1, (int)(t * ring.Length))];
                case 2:
                    return soilChips[p.Frame0 % soilChips.Length];
                case 3:
                    return stoneChips[p.Frame0 % stoneChips.Length];
                default:
                    return oreChips[p.Frame0 % oreChips.Length];
            }
        }

        public void Tick(float dt)
        {
            // World units per screen pixel: the ring's texels are drawn one to a pixel at any zoom.
            float pixel = cam.orthographicSize * 2f / Math.Max(1, ViewSize.Height);
            int n = 0;
            for (int i = 0; i < particles.Count; i++)
            {
                Particle p = particles[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                { continue; }
                if (p.Kind >= 2)
                {
                    p.Vy -= 9.8f * dt;
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;
                }
                else if (p.Kind == 0)
                {
                    p.Y += p.Vy * dt;
                }
                particles[n++] = p;
                SpriteRenderer sr = GetView(n - 1);
                sr.enabled = !PixelCapture.Isolate;
                sr.sprite = SpriteFor(p);
                sr.transform.localPosition = RenderView.Ready ? RenderView.Snap(p.X, p.Y, 0f) : origin.ToUnity(p.X, p.Y, 0f);
                if (p.Kind >= 2)
                {
                    sr.transform.localRotation = Quaternion.Euler(0f, 0f, p.Spin * p.Age);
                    sr.transform.localScale = Vector3.one * 0.5f;
                }
                else
                {
                    sr.transform.localRotation = Quaternion.identity;
                    sr.transform.localScale = Vector3.one * (p.Kind == 1 ? pixel : 0.7f);
                }
                Color col = p.Color;
                col.a *= 1f - Mathf.Clamp01((p.Age / p.Life - 0.6f) / 0.4f);
                sr.color = col;
            }
            particles.RemoveRange(n, particles.Count - n);
            for (int i = n; i < views.Count; i++)
            {
                views[i].enabled = false;
            }
        }

        private SpriteRenderer GetView(int index)
        {
            while (views.Count <= index)
            {
                GameObject go = new GameObject("Fx");
                go.transform.SetParent(transform, false);
                SpriteRenderer sr = RenderMaterials.Lit2D(go);
                sr.sortingOrder = 500;
                views.Add(sr);
            }
            return views[index];
        }

        public int ActiveCount
        {
            get { return particles.Count; }
        }
    }
}
