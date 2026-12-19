using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeepMine
{
    /// <summary>
    /// Visual-only environment: sky colour, sun/moon on an arc, a few quiet clouds, far mountains and a forest behind the
    /// surface, stars, thin rain/snow, fog and the 2D lighting. Never changes simulation values.
    /// Lighting belongs to places, not to the camera: a dim cave ambient everywhere, a surface glow that fades with depth
    /// (anchored at y = 0, so the same spot keeps its brightness wherever the camera is) and daylight above the ground.
    /// </summary>
    public sealed class SkyRenderer : MonoBehaviour
    {
        private struct Drop
        {
            public Vector2 Pos;
            public float Speed;
            public float Phase;
        }

        private sealed class Band
        {
            public Sprite Sprite;
            public readonly List<SpriteRenderer> Tiles = new List<SpriteRenderer>();
            /// <summary>How much of the camera's sideways movement shows as movement of this band on screen.</summary>
            public float Parallax;
            public int Order;
            /// <summary>How much of the sky colour replaces the band's own colours on a clear day (distance).</summary>
            public float Haze;
            public Material Material;
        }

        private GameWorld world;
        private WorldOrigin origin;
        private Camera cam;
        private DeepMineCatalog catalog;
        private Material unlit;
        private Sprite white;
        /// <summary>The rain streak drawn one texel to a screen pixel (made once per line width), and its width.</summary>
        private Sprite streak;
        private int streakWidth;
        private SpriteRenderer sun;
        private SpriteRenderer moon;
        private readonly Sprite[] cloudSizes = new Sprite[3];
        private readonly List<SpriteRenderer> clouds = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> stars = new List<SpriteRenderer>();
        private readonly List<Vector2> starOffsets = new List<Vector2>();
        private readonly List<SpriteRenderer> dropViews = new List<SpriteRenderer>();
        private readonly List<Drop> drops = new List<Drop>();
        private Band sunset;
        private Band mist;
        private Band mountains;
        private Band forest;
        private SpriteRenderer tram;
        private SpriteRenderer cart;
        private SpriteRenderer lamp;
        private SpriteRenderer lantern;
        private readonly SpriteRenderer[] baskets = new SpriteRenderer[MineArt.BasketCount];
        private float tramTime;
        private SpriteRenderer fog;
        private Light2D globalLight;
        private Light2D daylight;
        private Light2D surfaceGlow;
        private Light2D depthGlow;
        private float cloudScroll;
        // Critique round 3, C11: the environment's sunset and sunrise are steps (the dusk tint, the sun, the moon and the
        // stars change in one frame, and the light jumps). The picture cross-fades over 2.5 s of interface time from what
        // it showed to what the clock says; a jump of the clock itself (a developer time skip) is shown at once.
        private const float SkyBlendSeconds = 2.5f;
        private const double ClockJumpMinutes = 20.0;
        private bool skyKnown;
        /// <summary>Frames left in which the clock's values are shown as they are: the environment catches up with a jumped clock only at its next tick.</summary>
        private int snapFrames;
        private bool lastIsDay;
        private double lastMinutes;
        private float blendAge = -1f;
        private float fromDay;
        private float fromDawn;
        private float fromSun;
        private float shownDay;
        private float shownDawn;
        private float shownSun;
        private DeterministicRandom rng = new DeterministicRandom(99);

        /// <summary>Drops on screen in the heaviest rain. A fixed number for the whole view: zooming out never adds more.</summary>
        public int MaxDrops = 180;
        /// <summary>Sky objects are drawn for a view this wide (metres) and grow slower than the view when zooming out.</summary>
        public const float ReferenceViewWidth = 12.8f;
        public const float SkyScaleExponent = 0.6f;
        /// <summary>
        /// The sky is laid out once, for this view (metres: half width, height of sky above the surface), and then only
        /// magnified with the world: a zoom makes clouds, sun, mountains and trees larger or smaller where they are instead
        /// of arranging them again for the new view. The frame is the default view on a 1920 wide screen.
        /// </summary>
        public const float SkyFrameHalfWidth = 9.6f;
        public const float SkyFrameHeight = 7.5f;
        /// <summary>Clouds repeat sideways every this many metres, so a wide view has more of them instead of wider gaps.</summary>
        public const float CloudPeriod = 24f;
        /// <summary>Pixels per metre of the view the star sizes were drawn for: stars keep that size on screen at every zoom.</summary>
        public const float StarPixelsPerMeter = 100f;
        private const int MaxBandTiles = 16;
        private const int MaxCloudViews = 48;
        /// <summary>Light that reaches every place, however deep (0 = black, 1 = full colour).</summary>
        public const float DeepAmbient = 0.24f;
        /// <summary>Extra light at the surface; it fades to nothing GlowDepthMeters below the surface.</summary>
        public const float SurfaceGlow = 0.26f;
        public const float GlowDepthMeters = 60f;
        public const float DaylightMax = 0.52f;

        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int HazeId = Shader.PropertyToID("_Haze");
        private static readonly Color NightSky = MineArt.Paint(0x131532);
        private static readonly Color DaySky = MineArt.Paint(0x977495);
        private static readonly Color DawnSky = MineArt.Paint(0xd78378);
        private static readonly Color RainSky = MineArt.Paint(0x666186);
        private static readonly Color RainColor = new Color(0.8f, 0.88f, 0.96f, 0.26f);
        private static readonly Color SnowColor = new Color(0.96f, 0.97f, 1f, 0.6f);

        public void Init(GameWorld w, WorldOrigin o, Camera camera, DeepMineCatalog cat, Material unlitMaterial, Sprite whiteSprite)
        {
            world = w;
            origin = o;
            cam = camera;
            catalog = cat;
            unlit = unlitMaterial;
            white = whiteSprite;
            MineArt.PrepareValley();
            sun = MakeSky("Sun", MineArt.ValleySun, -900);
            moon = MakeSky("Moon", WorldArtGrid.Sprite(catalog, "Environment/Moon.png"), -900);
            for (int i = 0; i < cloudSizes.Length; i++)
                cloudSizes[i] = WorldArtGrid.Sprite(catalog, "WorldPolish/Cloud_Soft.png", i);
            for (int i = 0; i < 4; i++)
                clouds.Add(MakeSky("Cloud", cloudSizes[0], -850));
            for (int i = 0; i < 46; i++)
            {
                stars.Add(MakeSky("Star", catalog.Sprite("Environment/Star.png"), -950));
                starOffsets.Add(new Vector2(rng.Range(-0.5f, 0.5f), rng.Range(0.05f, 0.5f)));
            }
            Shader backdropShader = Resources.Load<Shader>("DeepMineBackdrop");
            sunset = MakeBand(MineArt.ValleySky, 0f, -960, 0f, backdropShader);
            mist = MakeBand(MineArt.ValleyMist, 0.04f, -880, 0.03f, backdropShader);
            mountains = MakeBand(MineArt.ValleyHills, 0.08f, -840, 0.04f, backdropShader);
            forest = MakeBand(MineArt.ValleyTrees, 0.18f, -830, 0.01f, backdropShader);
            tram = MakeSky("Headframe", MineArt.ValleyTram, -820);
            for (int i=0; i<baskets.Length; i++) baskets[i] = MakeSky("Ore basket", MineArt.ValleyBasket, -819);
            lamp = MakeSky("Tram lamp", MineArt.ValleyLamp, -810);
            lantern = MakeSky("Lantern glow", MineArt.ValleyGlow, -808);
            cart = MakeSky("Ore cart", MineArt.ValleyCart, -809);
            fog = MakeSky("Fog", white, 450);
            globalLight = LightUtil.Create("GlobalLight2D", transform, Light2D.LightType.Global);
            globalLight.intensity = DeepAmbient;
            globalLight.color = new Color(0.82f, 0.86f, 1f);
            globalLight.gameObject.SetActive(true);
            Vector3[] aboveGround = { new Vector3(-6000f, 0f, 0f), new Vector3(-6000f, 6000f, 0f), new Vector3(6000f, 6000f, 0f), new Vector3(6000f, 0f, 0f) };
            Color glowColor = new Color(0.86f, 0.88f, 1f);
            surfaceGlow = LightUtil.Create("SurfaceGlow", transform, Light2D.LightType.Freeform);
            surfaceGlow.SetShapePath(aboveGround);
            surfaceGlow.shapeLightFalloffSize = 0f;
            surfaceGlow.intensity = SurfaceGlow;
            surfaceGlow.color = glowColor;
            surfaceGlow.gameObject.SetActive(true);
            // Below the surface the same glow fades out along a ramp texture: one smooth curve from full at y = 0 to nothing
            // at GlowDepthMeters, with no mesh seams (a freeform light's own falloff showed a step half way down).
            Texture2D ramp = new Texture2D(4, 64, TextureFormat.RGBA32, false);
            ramp.name = "DepthGlowRamp";
            ramp.filterMode = FilterMode.Bilinear;
            ramp.wrapMode = TextureWrapMode.Clamp;
            Color32[] rampPixels = new Color32[4 * 64];
            for (int y = 0; y < 64; y++)
            {
                float t = y / 63f;
                byte a = (byte)Mathf.RoundToInt(t * t * (3f - 2f * t) * 255f);
                for (int x = 0; x < 4; x++)
                {
                    rampPixels[y * 4 + x] = new Color32(255, 255, 255, a);
                }
            }
            ramp.SetPixels32(rampPixels);
            ramp.Apply(false, true);
            // Half a texel is kept off each end so the ramp starts at exactly full and ends at exactly nothing.
            Sprite rampSprite = Sprite.Create(ramp, new Rect(0f, 0.5f, 4f, 63f), new Vector2(0.5f, 1f), 63f / GlowDepthMeters, 0, SpriteMeshType.FullRect);
            depthGlow = LightUtil.Create("DepthGlow", transform, Light2D.LightType.Sprite);
            depthGlow.lightCookieSprite = rampSprite;
            depthGlow.intensity = SurfaceGlow;
            depthGlow.color = glowColor;
            depthGlow.transform.localScale = new Vector3(12000f / rampSprite.bounds.size.x, 1f, 1f);
            depthGlow.gameObject.SetActive(true);
            daylight = LightUtil.Create("SurfaceDaylight", transform, Light2D.LightType.Freeform);
            daylight.SetShapePath(new Vector3[] { new Vector3(-6000f, -0.05f, 0f), new Vector3(-6000f, 6000f, 0f), new Vector3(6000f, 6000f, 0f), new Vector3(6000f, -0.05f, 0f) });
            daylight.shapeLightFalloffSize = 1.2f;
            daylight.intensity = DaylightMax;
            daylight.gameObject.SetActive(true);
        }

        private SpriteRenderer MakeSky(string name, Sprite sprite, int order)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (unlit != null)
            {
                sr.sharedMaterial = unlit;
            }
            return sr;
        }

        private Band MakeBand(Sprite sprite, float parallax, int order, float haze, Shader shader)
        {
            Band b = new Band();
            b.Haze = haze;
            b.Material = shader != null ? new Material(shader) : unlit;
            b.Sprite = sprite;
            b.Parallax = parallax;
            b.Order = order;
            return b;
        }

        /// <summary>Size of sky objects for a view width: 1 at the reference width, growing slower than the view.</summary>
        public static float SkyScale(float viewWidthMeters)
        {
            return Mathf.Pow(Mathf.Max(0.5f, viewWidthMeters) / ReferenceViewWidth, SkyScaleExponent);
        }

        public void Tick(float dt)
        {
            EnvironmentState env = world.Environment;
            float h = cam.orthographicSize;
            float w = h * cam.aspect;
            // Every decision (what shows, where drops spawn) and every offset is taken from the old camera centre
            // (RenderView.CullCentre); only the final placement goes onto the render camera's pixel grid.
            WorldPoint c = RenderView.Ready ? new WorldPoint(RenderView.CullX, RenderView.CullY) : origin.ToWorld(cam.transform.position);
            double viewTop = c.y + h;
            double viewBottom = c.y - h;
            bool skyVisible = viewTop > 0.0;
            // One size for every zoom: what the sky scale gave for the frame's own width.
            float scale = SkyScale(SkyFrameHalfWidth * 2f);

            SmoothSky(env, env.IsDay ? Mathf.Clamp01(1f - Mathf.Min(env.SunProgress, 1f - env.SunProgress) * 8f) : 0f);
            float day = shownDay;
            float dawn = shownDawn;
            Color sky = Color.Lerp(NightSky, DaySky, day);
            sky = Color.Lerp(sky, DawnSky, dawn * 0.55f);
            sky = Color.Lerp(sky, RainSky * Mathf.Max(0.35f, day), env.CloudCover * 0.6f);
            // The palette is the title's copper sunset at first and last light. At
            // noon soften the lower bands slightly; at night cool and dim them.
            float light = Mathf.Clamp01(day + dawn * .65f);
            Color tint = Color.Lerp(new Color(.24f,.31f,.57f), Color.white, light);
            float wash = env.CloudCover * .12f + env.FogIntensity * .28f;
            float skyWash = wash + .19f * day * (1f - dawn);
            cam.backgroundColor = Color.Lerp((Color)MineArt.Paint(0x202044) * tint, sky, skyWash);
            TickBand(sunset, c, w, skyVisible, tint, sky, skyWash);
            TickBand(mist, c, w, skyVisible, tint, sky, skyWash);

            // The sun, moon and clouds stand in the frame, above the surface line. The stars alone are a still backdrop:
            // they keep their places and sizes on screen (starHorizon, starArc are the view's own).
            double horizon = 2.5;
            double arcHeight = SkyFrameHeight - horizon;
            double starHorizon = Math.Max(0.0, viewBottom);
            double starArc = Math.Max(1.0, viewTop - starHorizon);
            float frameW = SkyFrameHalfWidth;
            // Each stays on its end of the arc while it fades (the progress runs past 1 once its time is over).
            PlaceBody(sun, shownSun > 0.004f && skyVisible, Mathf.Clamp01(env.SunProgress), c, frameW, horizon, arcHeight, (1f - env.CloudCover * 0.5f) * shownSun);
            PlaceBody(moon, shownSun < 0.996f && skyVisible, Mathf.Clamp01(env.MoonProgress), c, frameW, horizon, arcHeight, (1f - env.CloudCover * 0.4f) * (1f - shownSun));
            TickClouds(dt, env, c, w, 0, SkyFrameHeight, skyVisible, day, scale);

            // Stars fade out as soon as the sky takes colour at dawn.
            float starZoom = RenderView.Ready ? StarPixelsPerMeter / (float)RenderView.PixelsPerMeter : 1f;
            float starAlpha = skyVisible ? Mathf.Clamp01(1f - day * 1.6f) * (1f - env.CloudCover) * (1f - dawn) : 0f;
            for (int i = 0; i < stars.Count; i++)
            {
                SpriteRenderer s = stars[i];
                s.enabled = starAlpha > 0.02f;
                if (!s.enabled)
                { continue; }
                Vector2 o = starOffsets[i];
                double sy = starHorizon + starArc * (0.15 + o.y * 1.6);
                s.transform.localPosition = OnScreenPixels(c.x + o.x * w * 2f, sy, c);
                float starSize = scale * (0.45f + (i % 3) * 0.15f) * starZoom;
                s.transform.localScale = new Vector3(starSize, starSize, 1f);
                float tw = 0.75f + 0.25f * Mathf.Sin(UiTime.Now * 1.3f + i);
                s.color = new Color(1f, 1f, 1f, starAlpha * tw * 0.8f);
            }

            // Far land: dimmer than anything in the mine, lit by the sky's own brightness, washed out by distance and weather.
            TickBand(mountains, c, w, skyVisible, tint, sky, wash);
            TickBand(forest, c, w, skyVisible, tint, sky, wash);
            TickCamp(c, w, skyVisible, light);

            TickPrecipitation(dt, env, c, w, h, skyVisible);

            float fogA = skyVisible ? env.FogIntensity * 0.38f : 0f;
            fog.enabled = fogA > 0.01f;
            if (fog.enabled)
            {
                double top = viewTop;
                // Down to the surface line and no further: fog never lies over ground that is still to be dug.
                double bottom = Math.Max(0.0, viewBottom);
                fog.transform.localPosition = origin.ToUnity(c.x, (top + bottom) * 0.5, 0f);
                fog.transform.localScale = new Vector3(w * 2f + 1f, (float)(top - bottom), 1f);
                fog.color = new Color(0.86f, 0.88f, 0.92f, fogA);
            }

            // The lights are anchored to the surface line; only their x follows the camera in 100 m steps.
            Vector3 anchor = origin.ToUnity(Math.Round(c.x / 100.0) * 100.0, 0.0, 0f);
            bool glowInView = viewTop > -GlowDepthMeters - 2.0;
            if (depthGlow.enabled != glowInView)
            {
                depthGlow.enabled = glowInView;
            }
            if (surfaceGlow.enabled != skyVisible)
            {
                surfaceGlow.enabled = skyVisible;
            }
            depthGlow.transform.localPosition = anchor;
            bool dayInView = viewTop > -3.0;
            if (daylight.enabled != dayInView)
            {
                daylight.enabled = dayInView;
            }
            surfaceGlow.transform.localPosition = anchor;
            daylight.transform.localPosition = anchor;
            daylight.intensity = day * DaylightMax;
            daylight.color = Color.Lerp(new Color(0.55f, 0.62f, 0.95f), new Color(1f, 0.97f, 0.92f), day);
            if (PixelCapture.Isolate)
            {
                HideForIsolate();
            }
        }

        /// <summary>Isolated capture: every sky picture off on a flat background; the lights stay as they are.</summary>
        private void HideForIsolate()
        {
            sun.enabled = false;
            moon.enabled = false;
            fog.enabled = false;
            SetCampVisible(false);
            for (int i = 0; i < clouds.Count; i++)
            {
                clouds[i].enabled = false;
            }
            for (int i = 0; i < stars.Count; i++)
            {
                stars[i].enabled = false;
            }
            for (int i = 0; i < dropViews.Count; i++)
            {
                dropViews[i].enabled = false;
            }
            HideBand(sunset);
            HideBand(mist);
            HideBand(mountains);
            HideBand(forest);
            cam.backgroundColor = PixelCapture.IsolateBackground;
        }

        private static void HideBand(Band band)
        {
            for (int i = 0; i < band.Tiles.Count; i++) band.Tiles[i].enabled = false;
        }

        /// <summary>Capture read-back: the sun as drawn (Unity space), false while hidden.</summary>
        public bool TryGetSun(out Vector3 position)
        {
            position = sun.transform.position;
            return sun.enabled;
        }

        /// <summary>Capture read-back: the first tile of the forest band as drawn (Unity space), false while hidden.</summary>
        public bool TryGetBand(out Vector3 position)
        {
            bool on = forest.Tiles.Count > 0 && forest.Tiles[0].enabled;
            position = on ? forest.Tiles[0].transform.position : Vector3.zero;
            return on;
        }

        /// <summary>
        /// The daylight, the dusk tint and the sun's share (1 by day, 0 by night) as shown: the clock's values, except for
        /// 2.5 s after the clock crossed sunrise or sunset, when they ease (smoothstep) from what was shown. Pausing
        /// changes nothing here: a cross-fade under way finishes on interface time.
        /// </summary>
        private void SmoothSky(EnvironmentState env, float dawn)
        {
            float sunNow = env.IsDay ? 1f : 0f;
            double minutes = world.Clock.GameMinutes;
            bool jumped = !skyKnown || Math.Abs(minutes - lastMinutes) > ClockJumpMinutes;
            lastMinutes = minutes;
            if (jumped)
            {
                skyKnown = true;
                snapFrames = 3;
            }
            if (snapFrames > 0)
            {
                snapFrames--;
                lastIsDay = env.IsDay;
                blendAge = -1f;
            }
            else if (env.IsDay != lastIsDay)
            {
                lastIsDay = env.IsDay;
                fromDay = shownDay;
                fromDawn = shownDawn;
                fromSun = shownSun;
                blendAge = 0f;
            }
            if (blendAge < 0f)
            {
                shownDay = env.Daylight;
                shownDawn = dawn;
                shownSun = sunNow;
                return;
            }
            blendAge += UiTime.Delta;
            float t = Mathf.Clamp01(blendAge / SkyBlendSeconds);
            float s = t * t * (3f - 2f * t);
            shownDay = Mathf.Lerp(fromDay, env.Daylight, s);
            shownDawn = Mathf.Lerp(fromDawn, dawn, s);
            shownSun = Mathf.Lerp(fromSun, sunNow, s);
            if (t >= 1f)
            {
                blendAge = -1f;
            }
        }

        /// <summary>
        /// A sky point given against the old camera centre c, placed the same whole number of pixels from the render camera:
        /// the sun, moon, stars and clouds sit still on screen between their own one-pixel steps.
        /// </summary>
        private Vector3 OnScreenPixels(double x, double y, WorldPoint c)
        {
            if (!RenderView.Ready)
            { return origin.ToUnity(x, y, 0f); }
            double ppm = RenderView.PixelsPerMeter;
            return RenderView.FromPixels(RenderView.Rx + PixelGrid.Round((x - c.x) * ppm), RenderView.Ry + PixelGrid.Round((y - c.y) * ppm), 0f);
        }

        private void PlaceBody(SpriteRenderer body, bool show, float progress, WorldPoint c, float w, double horizon, double arcHeight, float alpha)
        {
            body.enabled = show;
            if (!show)
            { return; }
            double x = c.x + (progress - 0.5) * w * 1.7;
            double y = horizon + Math.Sin(Math.PI * Mathf.Clamp01(progress)) * arcHeight * 0.72 + 0.15;
            body.transform.localPosition = OnScreenPixels(x, y, c);
            body.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
        }

        private void TickClouds(float dt, EnvironmentState env, WorldPoint c, float w, double horizon, double arcHeight, bool skyVisible, float day, float scale)
        {
            cloudScroll += dt * (0.05f + env.CloudCover * 0.07f);
            int visible = skyVisible ? Mathf.Clamp(Mathf.RoundToInt(1f + env.CloudCover * 3f), 1, 4) : 0;
            float shade = Mathf.Lerp(0.3f, 1f, day) * (1f - env.CloudCover * 0.22f);
            int used = 0;
            float half = w + 1.2f * scale * 1.24f;
            for (int i = 0; i < visible; i++)
            {
                // Each drifts at its own slow pace; its copies stand one period apart, as far as the view reaches.
                float drift = RenderView.ReduceParallax ? 0f : (float)(c.x * 0.05);
                double u = (0.13 + i * 0.31) * CloudPeriod + cloudScroll * scale * (0.7f + (i % 2) * 0.35f) - drift;
                long n0 = (long)Math.Ceiling((-half - u) / CloudPeriod);
                long n1 = (long)Math.Floor((half - u) / CloudPeriod);
                for (long n = n0; n <= n1 && used < MaxCloudViews; n++)
                {
                    // The copy's own number picks its size and height, so the row does not look stamped.
                    int v = (int)(((i + n) % 3 + 3) % 3);
                    double cy = horizon + arcHeight * (0.56 + ((v * 2) % 3) * 0.12);
                    SpriteRenderer cl = GetCloud(used++);
                    cl.enabled = true;
                    cl.transform.localPosition = OnScreenPixels(c.x + u + n * CloudPeriod, cy, c);
                    cl.sprite = cloudSizes[v];
                    cl.color = new Color(shade, shade, Mathf.Min(1f, shade * 1.03f), 0.62f);
                }
            }
            for (int i = used; i < clouds.Count; i++)
            {
                clouds[i].enabled = false;
            }
        }

        private SpriteRenderer GetCloud(int index)
        {
            while (clouds.Count <= index)
            {
                clouds.Add(MakeSky("Cloud", clouds[0].sprite, -850));
            }
            return clouds[index];
        }

        /// <summary>
        /// One background band standing on the surface line. The image is not a repeating tile, so neighbours are mirrored:
        /// a mirrored copy always continues its neighbour's edge. It follows the camera sideways by (1 - Parallax) and never
        /// moves vertically, so it cannot follow the camera into the mine.
        /// </summary>
        private void TickBand(Band b, WorldPoint c, float w, bool show, Color tint, Color sky, float wash)
        {
            int used = 0;
            if (show && b.Sprite != null)
            {
                if (b.Material != unlit)
                {
                    b.Material.SetColor(TintId, tint);
                    b.Material.SetColor(HazeId, new Color(sky.r, sky.g, sky.b, Mathf.Clamp01(b.Haze + wash)));
                }
                float width = b.Sprite.bounds.size.x;
                // The band keeps its old smooth place on screen (critique X5: a soft picture is not stepped by default); it is
                // laid against the render camera so the camera's own pixel steps do not show in it.
                double camX = RenderView.Ready ? RenderView.CameraX : c.x;
                double parallax = RenderView.ReduceParallax ? 0.0 : b.Parallax;
                // Centre the painted valley, rather than the seam between two mirrors.
                double shift = camX - c.x * parallax - width * 0.5;
                if (RenderView.Ready && RenderView.BandsOnPixels)
                {
                    double ppm = RenderView.PixelsPerMeter;
                    shift = camX + PixelGrid.Round((shift - camX) * ppm) / ppm;
                }
                double u0 = camX - w - shift;
                double u1 = camX + w - shift;
                long i0 = (long)Math.Floor(u0 / width);
                long i1 = (long)Math.Floor(u1 / width);
                for (long i = i0; i <= i1 && used < MaxBandTiles; i++)
                {
                    SpriteRenderer sr = GetTile(b, used++);
                    sr.enabled = true;
                    sr.flipX = (i & 1L) != 0;
                    sr.transform.localPosition = origin.ToUnity((i + 0.5) * width + shift, 0.0, 0f);
                    sr.color = tint;
                }
            }
            for (int i = used; i < b.Tiles.Count; i++)
            {
                b.Tiles[i].enabled = false;
            }
        }

        private SpriteRenderer GetTile(Band b, int index)
        {
            while (b.Tiles.Count <= index)
            {
                SpriteRenderer sr = MakeSky("Band", b.Sprite, b.Order);
                sr.sharedMaterial = b.Material;
                b.Tiles.Add(sr);
            }
            return b.Tiles[index];
        }

        // The headframe is scenery beyond the playable ground. The parked cart
        // sits between the sale bay and the miner's start. Leave the upgrade
        // terminal clear in free play. None of these objects are interactive.
        private void SetCampVisible(bool visible)
        {
            tram.enabled = lamp.enabled = cart.enabled = lantern.enabled = visible;
            foreach (SpriteRenderer basket in baskets) basket.enabled = visible;
        }

        private void TickCamp(WorldPoint c, float halfWidth, bool surface, float light)
        {
            Facility hq = surface ? world.Facilities.HQ : null;
            if (hq == null || Math.Abs(c.x - hq.x) > halfWidth + 16)
            {
                if (tram.enabled) SetCampVisible(false);
                return;
            }
            if (!tram.enabled) SetCampVisible(true);
            Color copper = Color.Lerp(new Color(.60f,.64f,.82f), Color.white, light);
            tram.color = lamp.color = cart.color = copper;
            double cartX = hq.x + (world.StageRules ? 3.70 : -5.20);
            PlaceProp(tram, hq.x + 3.5);
            PlaceProp(lamp, cartX - .625);
            PlaceProp(cart, cartX);
            if (!DeviceSettings.ReduceMotion) tramTime += UiTime.Delta;
            for (int i=0; i<baskets.Length; i++)
            {
                Vector2 pos = MineArt.BasketPosition(i, tramTime, out float opacity);
                baskets[i].transform.localPosition = tram.transform.localPosition + WorldArtGrid.DotMeters *
                    new Vector3(pos.x - MineArt.ValleyWidth*.5f, MineArt.GroundRow - pos.y, 0f);
                copper.a = opacity;
                baskets[i].color = copper;
            }
            lantern.transform.localPosition = lamp.transform.localPosition + WorldArtGrid.DotMeters *
                new Vector3(MineArt.LampX - 46.5f, MineArt.GroundRow - MineArt.LampY, 0f);
            lantern.color = new Color(1f,1f,1f,MineArt.Lantern(tramTime) * (1f - .55f*light));
        }

        private void PlaceProp(SpriteRenderer prop, double x)
        {
            double left = prop.sprite.bounds.extents.x;
            if (RenderView.Ready) x = RenderView.SnapMeters(x - left) + left;
            prop.transform.localPosition = origin.ToUnity(x, 0, 0f);
        }

        /// <summary>
        /// Thin, short streaks sized in screen pixels (so no zoom turns them into bars) and a fixed number for the whole view.
        /// Drawn above the ground line only and behind buildings and miners: nothing under a roof or in the mine gets rained on,
        /// and no drop ever asks the terrain anything.
        /// </summary>
        private void TickPrecipitation(float dt, EnvironmentState env, WorldPoint c, float w, float h, bool skyVisible)
        {
            float intensity = Mathf.Max(env.RainIntensity, env.SnowIntensity);
            bool snow = env.SnowIntensity > env.RainIntensity;
            double top = c.y + h;
            double bottom = Math.Max(0.0, c.y - h);
            float skyShare = skyVisible ? Mathf.Clamp01((float)((top - bottom) / (h * 2f))) : 0f;
            int target = Mathf.RoundToInt(MaxDrops * intensity * skyShare);
            while (drops.Count < target)
            {
                Drop d = new Drop();
                d.Pos = new Vector2((float)(c.x + rng.Range(-w, w)), (float)(bottom + rng.NextDouble() * (top - bottom)));
                d.Speed = rng.Range(0.85f, 1.15f);
                d.Phase = rng.Range(0f, 6f);
                drops.Add(d);
            }
            if (drops.Count > target)
            {
                drops.RemoveRange(target, drops.Count - target);
            }
            if (drops.Count > 0)
            {
                float pixel = h * 2f / Mathf.Max(1, ViewSize.Height);
                float viewH = h * 2f;
                // Rain crosses the view in about 0.9 s, snow in about 7 s, whatever the zoom.
                Vector2 fall = snow ? new Vector2(0f, -viewH * 0.14f) : new Vector2(-viewH * 0.1f, -viewH * 1.1f);
                // Rain: a slanted streak drawn texel for pixel (1 px wide, 2 px from 1440 lines up), not a 1.5 px bar turned
                // by 5.2 degrees that the point sampler drew 1 and 2 px wide by turns (C17). Alpha keeps the light it adds.
                int line = ViewSize.Height >= 1440 ? 2 : 1;
                Sprite rainSprite = snow ? white : Streak(line);
                Vector3 size = snow ? new Vector3(pixel * 3f, pixel * 3f, 1f) : new Vector3(pixel, pixel, 1f);
                Quaternion tilt = Quaternion.identity;
                Color color = snow ? SnowColor : RainColor;
                color.a *= Mathf.Lerp(0.55f, 1f, shownDay);
                if (!snow)
                {
                    color.a = Mathf.Min(1f, color.a * 1.5f / line);
                }
                float halfW = snow ? 0f : (line + 1) * 0.5f * pixel;
                float halfH = snow ? 0f : StreakRows * 0.5f * pixel;
                float spanX = w * 2f + pixel * 16f;
                float left = (float)c.x - spanX * 0.5f;
                for (int i = 0; i < drops.Count; i++)
                {
                    Drop d = drops[i];
                    d.Phase += dt;
                    Vector2 v = fall * d.Speed;
                    if (snow)
                    {
                        v.x += Mathf.Sin(d.Phase * 1.7f) * viewH * 0.03f;
                    }
                    d.Pos += v * dt;
                    if (d.Pos.y < bottom || d.Pos.y > top + pixel * 16f)
                    {
                        d.Pos = new Vector2(left + rng.Range(0f, spanX), (float)top);
                    }
                    float rel = (d.Pos.x - left) % spanX;
                    if (rel < 0f)
                    {
                        rel += spanX;
                    }
                    d.Pos.x = left + rel;
                    drops[i] = d;
                    SpriteRenderer sr = GetDropView(i);
                    sr.enabled = true;
                    if (sr.sprite != rainSprite)
                    {
                        sr.sprite = rainSprite;
                    }
                    sr.color = color;
                    sr.transform.localPosition = OnScreenPixels(d.Pos.x - halfW, d.Pos.y - halfH, c);
                    sr.transform.localScale = size;
                    sr.transform.localRotation = tilt;
                }
            }
            for (int i = drops.Count; i < dropViews.Count; i++)
            {
                dropViews[i].enabled = false;
            }
        }

        private const int StreakRows = 12;

        /// <summary>
        /// A rain streak, line px wide and 12 tall, its top half one pixel to the right: the old bar's 5.2 degree slant
        /// (12 x tan 5.2 = 1.1 px). Pivot at the bottom left, one texel per unit, so it lands on whole pixels unturned.
        /// </summary>
        private Sprite Streak(int line)
        {
            if (streak != null && streakWidth == line)
            { return streak; }
            int w = line + 1;
            Texture2D tex = new Texture2D(w, StreakRows, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = "RainStreak";
            Color32 clear = new Color32(255, 255, 255, 0);
            Color32 on = new Color32(255, 255, 255, 255);
            for (int y = 0; y < StreakRows; y++)
            {
                int x0 = y >= StreakRows / 2 ? 1 : 0;
                for (int x = 0; x < w; x++)
                {
                    tex.SetPixel(x, y, x >= x0 && x < x0 + line ? on : clear);
                }
            }
            tex.Apply(false, true);
            streak = Sprite.Create(tex, new Rect(0, 0, w, StreakRows), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
            streakWidth = line;
            return streak;
        }

        private SpriteRenderer GetDropView(int index)
        {
            while (dropViews.Count <= index)
            {
                dropViews.Add(MakeSky("Drop", white, 45));
            }
            return dropViews[index];
        }
    }
}
