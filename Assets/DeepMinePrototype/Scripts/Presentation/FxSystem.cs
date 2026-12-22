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
        private int lastFindSerial;
        public int Budget = 320;
        public int Dropped;

        public void Init(GameWorld w, WorldOrigin o, Camera camera, DeepMineCatalog cat, MaterialPalette pal)
        {
            world = w;
            origin = o;
            cam = camera;
            catalog = cat;
            palette = pal;
            // The old 64 px dust frame at 0.7 scale spans 0.448 m. Keep an odd canvas for
            // chips so the centre of even a very small fragment survives downsampling.
            dust = Load("FX/Dust_0", 6);
            ring = MakeRings();
            soilChips = Load("FX/SoilChip_0", 4);
            stoneChips = Load("FX/StoneChip_0", 4);
            oreChips = Load("FX/OreChip_0", 4);
            lastFindSerial = world.FindSerial;
            world.Struck += OnStruck;
        }

        private Sprite[] Load(string prefix, int count)
        {
            Sprite[] s = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                s[i] = WorldArtGrid.Sprite(catalog, prefix + i + ".png");
            }
            return s;
        }

        private const int RingFrames = 5;
        private static readonly Color DigRing = new Color(0.945f, 0.933f, 0.902f, 0.5f);

        /// <summary>Expand by one art dot per frame, keeping the stroke one dot wide at every zoom.</summary>
        private static Sprite[] MakeRings()
        {
            Sprite[] s = new Sprite[RingFrames];
            for (int f = 0; f < RingFrames; f++)
            {
                int n = 3 + f;
                float radius = n * 0.5f;
                Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                t.filterMode = FilterMode.Point;
                t.wrapMode = TextureWrapMode.Clamp;
                Color32[] px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float dx = x + 0.5f - radius;
                        float dy = y + 0.5f - radius;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        px[y * n + x] = d <= radius && d > radius - 1f ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                    }
                }
                t.SetPixels32(px);
                t.Apply(false, true);
                s[f] = Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), WorldArtGrid.PixelsPerMeter, 0, SpriteMeshType.FullRect);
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
            bool split = a.IsPlayer && lastFindSerial != world.FindSerial && world.LastFindCells > 0 &&
                r.DirectFindResolved && !DeviceSettings.ReduceMotion;
            if (a.IsPlayer) lastFindSerial = world.FindSerial;
            double x = (shape.CenterX + 0.5) * WorldConstants.CellSize;
            double y = (shape.CenterY + 0.5) * WorldConstants.CellSize;
            if (!OnScreen(x, y))
            { return; }
            if (a.IsPlayer)
            {
                // Keep the half-strength impact marker exclusive to the player.
                Spawn(x, y, 0f, 0f, 0.25f, 1, 0, ring.Length, DigRing);
            }
            if (r.Removed <= 0)
            { return; }
            Spawn(x, y, 0f, 0.15f, 0.42f, 0, 0, dust.Length, new Color(1f, 1f, 1f, 0.8f));
            int chips = Math.Min(7, 2 + (int)Math.Sqrt(r.Removed));
            byte mat = r.BestMaterial;
            Color tint = mat != 0 ? (Color)palette.Average[mat] : Color.white;
            int kind = ChipKind(mat);
            // Redistribute the existing chips through the freshly opened crack. No
            // extra emitters, rays into unseen rock, simulation work or input delay.
            double spanX = split ? (world.LastFind.X - shape.CenterX) * WorldConstants.CellSize : 0;
            double spanY = split ? (world.LastFind.Y - shape.CenterY) * WorldConstants.CellSize : 0;
            for (int i = 0; i < chips; i++)
            {
                float vx = rng.Range(-1.4f, 1.4f) - a.Motor.Facing * 0.3f;
                float vy = rng.Range(0.8f, 2.4f);
                double along = split ? (double)i / (chips - 1) : 0;
                double px = x + along * spanX, py = y + along * spanY;
                if (split && world.Terrain.IsSolid(DMath.CellOfMeters(px), DMath.CellOfMeters(py)))
                { px = x; py = y; }
                Color chip = Color.Lerp(Color.white, tint, 0.55f);
                if (split && i % 3 == 1)
                    chip = world.LastFind.Side.Wet ? new Color32(122, 225, 241, 255) : new Color32(255, 204, 103, 255);
                Spawn(px, py, vx, vy, rng.Range(0.45f, 0.8f), kind, rng.Range(0, 4), 1, chip);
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
                // Only the artwork is on a grid. Translation and spin stay continuous.
                sr.transform.localPosition = origin.ToUnity(p.X, p.Y, 0f);
                sr.transform.localRotation = p.Kind >= 2 ? Quaternion.Euler(0f, 0f, p.Spin * p.Age) : Quaternion.identity;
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
