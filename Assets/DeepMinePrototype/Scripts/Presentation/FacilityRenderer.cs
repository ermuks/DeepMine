using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeepMine
{
    /// <summary>
    /// Facilities and the grass edge.
    /// Pictures only: where things stand, what can be clicked and where miners walk is decided elsewhere.
    /// </summary>
    public sealed class FacilityRenderer : MonoBehaviour
    {
        private sealed class FacilityView
        {
            public Facility F;
            public SpriteRenderer Sr;
            public SpriteRenderer Depot;
            public Light2D Light;
            /// <summary>Surface facilities: a small bright light on the lamp or screen itself, so it reads as switched on.</summary>
            public Light2D Glow;
            public float LightMax;
            public float GlowMax;
            /// <summary>Lit only as daylight goes (camp lamp, terminal screen). Underground lights are always on.</summary>
            public bool NightOnly;
            public bool Seen;
        }

        // The markers that say what the sale points and the upgrade station are for (bubble, glyph, name plate) are
        // drawn by the HUD over the world (HudController.Places), at a fixed size on screen: one marker system for both
        // buildings, crisp at every zoom (critique round 2, W2).

        /// <summary>
        /// How far the surface lamps are switched on for this much daylight (EnvironmentState.Daylight, 0..1): off in the
        /// day, coming on through dusk, full at night. They light the sale bay and the terminal, not the landscape.
        /// </summary>
        public static float NightLamp(float daylight)
        {
            float t = Mathf.Clamp01((0.6f - daylight) / 0.4f);
            return t * t * (3f - 2f * t);
        }

        private GameWorld world;
        private WorldOrigin origin;
        private Camera cam;
        private DeepMineCatalog catalog;
        private Transform root;
        private readonly Dictionary<int, FacilityView> facilityViews = new Dictionary<int, FacilityView>();
        private readonly List<SpriteRenderer> grass = new List<SpriteRenderer>();
        private readonly List<int> removeScratch = new List<int>();
        private const int GrassCells = 13 * WorldArtGrid.CellsPerDot;
        private const double GrassTile = GrassCells * WorldConstants.CellSize;

        public void Init(GameWorld w, WorldOrigin o, Camera camera, DeepMineCatalog cat)
        {
            world = w;
            origin = o;
            cam = camera;
            catalog = cat;
            root = new GameObject("Facilities").transform;
            root.SetParent(transform, false);
        }


        private SpriteRenderer MakeSprite(string name, string path, int order, Transform parent)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : root, false);
            SpriteRenderer sr = RenderMaterials.Lit2D(go);
            sr.sprite = WorldArtGrid.Sprite(catalog, path);
            sr.sortingOrder = order;
            return sr;
        }

        /// <summary>
        /// Sideways offset of a picture from its facility's position. The camp is drawn 5.6 m wide with its sale bay (the
        /// counter under the canopy) on the facility's own position, where miners actually stand to sell; the office
        /// wing extends to the left of it.
        /// </summary>
        public static double VisualOffsetX(FacilityKind k)
        {
            return k == FacilityKind.HQ ? HqVisualOffsetX : 0.0;
        }

        public const double HqVisualOffsetX = -0.6;
        public const double HqVisualHalfWidth = 2.8;

        public static string SpriteOf(FacilityKind k)
        {
            switch (k)
            {
                case FacilityKind.HQ:
                    return "WorldPolish/HQ_SaleCamp.png";
                case FacilityKind.Outpost:
                    return "WorldPolish/UndergroundOutpost.png";
                case FacilityKind.UpgradeTerminal:
                    return "WorldPolish/UpgradeTerminal.png";
                case FacilityKind.WorkLamp:
                    return "WorldPolish/WorkLamp.png";
                default:
                    return "Props/SupplyCrate.png";
            }
        }

        public void Tick()
        {
            float h = cam.orthographicSize + 3f;
            float wv = h * cam.aspect + 3f;
            // Visibility from the old camera centre (RenderView.CullCentre): the same buildings are shown as before.
            WorldPoint c = RenderView.Ready ? new WorldPoint(RenderView.CullX, RenderView.CullY) : origin.ToWorld(cam.transform.position);
            foreach (FacilityView v in facilityViews.Values)
            {
                v.Seen = false;
            }
            float night = NightLamp(world.Environment.Daylight);
            IList<Facility> all = world.Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                FacilityView v;
                if (!facilityViews.TryGetValue(f.id, out v))
                {
                    v = new FacilityView();
                    v.F = f;
                    v.Sr = MakeSprite(f.kind.ToString(), SpriteOf(f.kind), f.kind == FacilityKind.SupplyCrate ? 60 : 50, null);
                    if (world.ContinuousMining && (f.kind == FacilityKind.HQ || f.kind == FacilityKind.Outpost))
                    {
                        var sign = new GameObject("Ore receiving bay");
                        sign.transform.SetParent(v.Sr.transform, false);
                        v.Depot = RenderMaterials.Lit2D(sign);
                        v.Depot.sprite = MineArt.DepotFront();
                        v.Depot.sortingOrder = v.Sr.sortingOrder + 1;
                        var bounds = v.Sr.sprite.bounds;
                        bool surface = f.kind == FacilityKind.HQ;
                        sign.transform.localPosition = new Vector3(bounds.min.x + (surface ? 62 : 17) * WorldArtGrid.DotMeters,
                            bounds.max.y - (surface ? 11 : 3) * WorldArtGrid.DotMeters, 0);
                    }
                    if (f.kind == FacilityKind.WorkLamp || f.kind == FacilityKind.Outpost)
                    {
                        // The outpost bulb hangs under the awning, 17 world dots above the floor.
                        Light2D l = LightUtil.Point("Light", v.Sr.transform, f.kind == FacilityKind.WorkLamp ? 4.5f : 3.5f, 0.9f, new Color(1f, 0.86f, 0.6f, 1f));
                        l.transform.localPosition = f.kind == FacilityKind.WorkLamp ? new Vector3(0.23f, 0.78f, 0f) : new Vector3(0f, 0.85f, 0f);
                        v.Light = l;
                        v.LightMax = 0.9f;
                    }
                    else if (f.kind == FacilityKind.HQ)
                    {
                        // The lamp under the striped awning is at (68.5, 34) from the top left of the 112 x 54 master.
                        var lamp = new Vector3(0.625f, 0.98f, 0f);
                        v.Light = LightUtil.Point("CampLamp", v.Sr.transform, 3.6f, 0f, new Color(1f, 0.84f, 0.56f, 1f));
                        v.Light.transform.localPosition = lamp;
                        v.LightMax = 0.85f;
                        v.Glow = LightUtil.Point("CampLampGlow", v.Sr.transform, 0.42f, 0f, new Color(1f, 0.9f, 0.66f, 1f));
                        v.Glow.transform.localPosition = lamp;
                        v.GlowMax = 1.5f;
                        v.NightOnly = true;
                    }
                    else if (f.kind == FacilityKind.UpgradeTerminal)
                    {
                        // The screen: a small teal light, so the terminal is found in the dark without lighting the camp.
                        v.Light = LightUtil.Point("Screen", v.Sr.transform, 1.7f, 0f, new Color(0.5f, 1f, 0.86f, 1f));
                        v.Light.transform.localPosition = new Vector3(-0.2f, 0.74f, 0f);
                        v.LightMax = 0.6f;
                        v.Glow = LightUtil.Point("ScreenGlow", v.Sr.transform, 0.5f, 0f, new Color(0.6f, 1f, 0.9f, 1f));
                        v.Glow.transform.localPosition = new Vector3(-0.2f, 0.74f, 0f);
                        v.GlowMax = 1.1f;
                        v.NightOnly = true;
                    }
                    facilityViews[f.id] = v;
                }
                v.Seen = true;
                bool vis = Math.Abs(f.x - c.x) < wv + 3 && Math.Abs(f.y - c.y) < h + 3;
                v.Sr.enabled = vis && !PixelCapture.Isolate;
                if (v.Depot != null) v.Depot.enabled = v.Sr.enabled;
                if (v.Light != null)
                {
                    float on = v.NightOnly ? night : 1f;
                    bool lit = vis && on > 0.01f;
                    v.Light.enabled = lit;
                    if (lit)
                    {
                        v.Light.intensity = v.LightMax * on;
                    }
                    if (v.Glow != null)
                    {
                        v.Glow.enabled = lit;
                        if (lit)
                        {
                            v.Glow.intensity = v.GlowMax * on;
                        }
                    }
                }
                if (vis)
                {
                    v.Sr.transform.localPosition = OnTexelGrid(v.Sr, f.x + VisualOffsetX(f.kind), f.y);
                }
            }
            removeScratch.Clear();
            foreach (KeyValuePair<int, FacilityView> kv in facilityViews)
            {
                if (!kv.Value.Seen)
                {
                    Destroy(kv.Value.Sr.gameObject);
                    removeScratch.Add(kv.Key);
                }
            }
            for (int i = 0; i < removeScratch.Count; i++)
            {
                facilityViews.Remove(removeScratch[i]);
            }
            TickGrass(c, wv, h);
        }

        /// <summary>
        /// Align a stationary sprite's bottom left to the terrain dots. Its gameplay anchor never moves.
        /// </summary>
        private Vector3 OnTexelGrid(SpriteRenderer sr, double x, double y)
        {
            Sprite s = sr.sprite;
            if (s == null || !RenderView.Ready)
            { return origin.ToUnity(x, y, 0f); }
            double ppu = s.pixelsPerUnit;
            double pivotX = s.pivot.x / ppu;
            double pivotY = s.pivot.y / ppu;
            double ox = Math.Round((x - pivotX) * ppu) / ppu;
            double oy = Math.Round((y - pivotY) * ppu) / ppu;
            return origin.ToUnity(RenderView.SnapMeters(ox) + pivotX, RenderView.SnapMeters(oy) + pivotY, 0f);
        }

        // ------------------------------------------------------------------ grass

        private void TickGrass(WorldPoint c, float wv, float h)
        {
            int used = 0;
            if (c.y - h < 0.4 && c.y + h > -0.4 && !PixelCapture.Isolate)
            {
                long start = (long)Math.Floor((c.x - wv) / GrassTile);
                for (long i = start; i * GrassTile < c.x + wv; i++)
                {
                    if (!SurfaceIntact(i * GrassCells))
                    { continue; }
                    SpriteRenderer g = GetGrass(used++);
                    g.transform.localPosition = origin.ToUnity((i + 0.5) * GrassTile, 0.0, 0f);
                    g.enabled = true;
                }
            }
            for (int i = used; i < grass.Count; i++)
            {
                grass[i].enabled = false;
            }
        }

        private bool SurfaceIntact(long cx)
        {
            for (int k = WorldArtGrid.CellsPerDot / 2; k < GrassCells; k += WorldArtGrid.CellsPerDot)
            {
                if (!world.Terrain.IsSolid(cx + k, -1))
                { return false; }
            }
            return true;
        }

        private SpriteRenderer GetGrass(int index)
        {
            while (grass.Count <= index)
            {
                grass.Add(MakeSprite("Grass", "TerrainDecoration/GrassEdge.png", 30, null));
            }
            return grass[index];
        }
    }
}
