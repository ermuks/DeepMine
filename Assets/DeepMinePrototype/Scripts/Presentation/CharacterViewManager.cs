using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeepMine
{
    /// <summary>
    /// Visual layer for agents. Simulation runs for everyone; only agents inside the camera view get a pooled rig.
    /// Gait phase advances with real distance travelled so footsteps match movement speed.
    /// </summary>
    public sealed class CharacterViewManager : MonoBehaviour
    {
        /// <summary>Drawing limits shared by all visible rigs for one frame of fast-forward.</summary>
        public readonly struct MotionFrame
        {
            private readonly float maxCycles;
            private readonly double retain;
            private readonly double maxLag;

            public MotionFrame(float dt, float speed, float metresPerPixel)
            {
                // Preserve distance-driven steps at normal speed. At high speed the limbs
                // can loop nearly once per display frame, making them appear to reverse.
                maxCycles = speed > 1f ? Mathf.Clamp(dt * 9f, 0f, .2f) : float.PositiveInfinity;
                // About half a frame of trailing at 60 Hz. Bound it in both world
                // units and screen pixels so zooming in never amplifies the delay.
                retain = speed > 1f && dt > 0f && dt < .067f ? Math.Exp(-60.0 * dt) : 0.0;
                maxLag = Math.Min(.32, 12.0 * metresPerPixel);
            }

            public float GaitStep(float cycles) => Mathf.Min(cycles, maxCycles);

            // Soften uneven batches of simulation steps, never predict beyond the feet.
            // A placement changes position without contributing to distance travelled.
            public WorldPoint WorkerRoot(WorldPoint last, WorldPoint target, double moved)
            {
                if (retain == 0 || moved <= 0) return target;
                double dx = last.x - target.x, dy = last.y - target.y;
                double d2 = dx * dx + dy * dy;
                double reachable = moved + maxLag;
                if (d2 > reachable * reachable) return target;
                double k = retain;
                if (k * k * d2 > maxLag * maxLag) k = maxLag / Math.Sqrt(d2);
                return new WorldPoint(target.x + dx * k, target.y + dy * k);
            }
        }

        private sealed class AnimRuntime
        {
            public float Cycle;
            public double LastDistance;
            public float Time;
            public CharacterVisualRig Rig;
            public bool Down;
            public int Variant;
            public int ToolLook = -1;
            public bool Seen;
            public int Throws;
            public float ThrowAge = 99f;
            /// <summary>The alpha the rig's parts have now: a worker close to my miner is faded.</summary>
            public float Fade = 1f;
            /// <summary>The simulation point the rig root was last placed for (capture read-back).</summary>
            public double RootX;
            public double RootY;
        }

        private GameWorld world;
        private WorldOrigin origin;
        private Camera cam;
        private DeepMineCatalog catalog;
        private readonly Dictionary<int, AnimRuntime> runtimes = new Dictionary<int, AnimRuntime>();
        private readonly Stack<CharacterVisualRig>[] pools = new Stack<CharacterVisualRig>[7];
        private MinerPartAtlas parts;
        private readonly List<int> removeScratch = new List<int>();
        private readonly List<Light2D> lamps = new List<Light2D>();
        private Transform root;
        private MotionFrame motion;
        public int MaxVisible = 400;
        public int MaxHeadlamps = 24;
        public int VisibleCount;
        public bool HeadlampsEnabled = true;
        private float lastLampIntensity = -1f;
        private const int MeMarkerOrder = 300;
        private const int RingOrder = 195;
        private const float MeMarkerGapPixels = 6f;
        /// <summary>24 body dots plus the four dots of the feelers.</summary>
        public const float HelmetTop = MinerDots.Height / 24f;
        private float unitsPerPixel;
        // My miner's mark: the outline is gone (round 2, W3), and since round 3 (B1) the one "me" symbol floats over the
        // helmet: the Positive diamond with its dark edge (MeMark), also on the map and in the depth chip. Always, from the
        // first second of a game (round 4, W2: before the first hire the chip's diamond read as a gem). Drawn 1:1 on
        // whole screen pixels at every zoom.
        private SpriteRenderer meMarker;
        // The bought return (critique round 3, C8): my miner fades out where he was (80 ms), flashes white for two
        // frames where he lands, and a Positive ring grows at his feet (250 ms). Presentation only: the move is instant.
        /// <summary>Ignore short placement corrections when deciding whether to show the return effect.</summary>
        private const double TeleportMeters = 1.5;
        private const float DepartFade = 0.08f;
        /// <summary>A worker within NearFadeInner metres of my miner is drawn at NearFade; from NearFadeOuter on, in full.</summary>
        private const float NearFade = 0.35f;
        private const float NearFadeInner = 0.7f;
        private const float NearFadeOuter = 1.3f;
        private const int ArriveFlashFrames = 2;
        private const float ArriveRingTime = 0.25f;
        private TeleportTracker playerPlacement;
        private CharacterVisualRig departRig;
        private int departVariant;
        private float departAge;
        private int arriveFlash;
        private CharacterVisualRig flashRig;
        private float arriveRingAge = -1f;
        private SpriteRenderer arriveRing;
        private readonly Dictionary<int, Sprite> arriveSprites = new Dictionary<int, Sprite>();

        public void Init(GameWorld w, WorldOrigin o, Camera camera, DeepMineCatalog cat)
        {
            world = w;
            origin = o;
            cam = camera;
            catalog = cat;
            root = new GameObject("Characters").transform;
            root.SetParent(transform, false);
            for (int i = 0; i < pools.Length; i++)
            {
                pools[i] = new Stack<CharacterVisualRig>();
            }
        }

        private CharacterVisualRig Rent(int variant)
        {
            variant = Mathf.Clamp(variant, 0, 6);
            if (pools[variant].Count > 0)
            {
                CharacterVisualRig r = pools[variant].Pop();
                r.gameObject.SetActive(true);
                return r;
            }
            GameObject prefab = catalog.characterPrefabs != null && catalog.characterPrefabs.Length > variant ? catalog.characterPrefabs[variant] : null;
            if (prefab == null)
            { return null; }
            GameObject go;
            using (StartupProfiler.Measure(ProfScope.RigRent))
            {
                go = Instantiate(prefab, root);
            }
            CharacterVisualRig rig = go.GetComponent<CharacterVisualRig>();
            if (parts == null) parts = new MinerPartAtlas();
            rig.UseDots(parts, variant);
            RenderMaterials.ApplyLit(rig);
            float scale = world.Defs.Balance.VisualScale;
            go.transform.localScale = new Vector3(scale, scale, 1f);
            return rig;
        }

        private void Return(AnimRuntime rt)
        {
            if (rt.Rig == null)
            { return; }
            rt.Rig.SetFlash(false);
            rt.Rig.gameObject.SetActive(false);
            pools[Mathf.Clamp(rt.Variant, 0, 6)].Push(rt.Rig);
            rt.Rig = null;
        }

        private Sprite ToolSprite(string toolId)
        {
            ToolDef t = world.Defs.GetTool(toolId);
            if (t == null || string.IsNullOrEmpty(t.sprite))
            { return null; }
            return catalog.Sprite(t.sprite);
        }

        /// <summary>One throw, wind-up to rest. The stick leaves the hand when the simulation lets it go.</summary>
        public const float ThrowSeconds = GameWorld.ThrowHoldSeconds / CharacterVisualRig.ThrowWind;

        /// <summary>Where a shown character's near hand is (Unity space). False: it is not on screen.</summary>
        public bool TryGetHand(int agentId, out Vector3 hand)
        {
            AnimRuntime rt;
            if (!runtimes.TryGetValue(agentId, out rt) || rt.Rig == null)
            {
                hand = Vector3.zero;
                return false;
            }
            Transform t = rt.Rig.Joint(RigJoint.NearHand);
            hand = t != null ? t.position : rt.Rig.transform.position;
            return t != null;
        }

        /// <summary>Every character holds the pickaxe: the game has no other tool.</summary>
        private static void ShowTool(CharacterVisualRig rig)
        {
            rig.SetTool(null, ToolStyle.Pickaxe);
        }

        public void Tick(float dt, float speed = 1f)
        {
            RenderAllocProbe.Begin();
            TickViews(dt, speed);
            RenderAllocProbe.End(RenderAllocProbe.Characters);
        }

        private void OnDestroy()
        {
            parts?.Dispose();
        }

        private void TickViews(float dt, float speed)
        {
            float h = cam.orthographicSize + 2f;
            float w = h * cam.aspect + 1f;
            // Visibility from the old camera centre (RenderView.CullCentre), so which bodies count as seen does not change.
            WorldPoint c = RenderView.Ready ? new WorldPoint(RenderView.CullX, RenderView.CullY) : origin.ToWorld(cam.transform.position);
            foreach (AnimRuntime rt in runtimes.Values)
            {
                rt.Seen = false;
            }
            int visible = 0;
            int lampUsed = 0;
            unitsPerPixel = cam.orthographicSize * 2f / Mathf.Max(1, ViewSize.Height);
            motion = new MotionFrame(dt, speed, unitsPerPixel);
            CharacterVisualRig.BodyPixels = RenderView.Ready ? RenderView.SnapLength(world.Defs.Balance.agentHeightMeters) : 0.0;
            CharacterVisualRig.RigPixels = RenderView.Ready ? RenderView.PixelsPerMeter * world.Defs.Balance.VisualScale : 0.0;
            WatchTeleport();
            visible += Show(world.Player, c, w, h, dt, ref lampUsed, visible);
            TickTeleport();
            PlaceMeMarker();
            List<WorkerAgent> crew = world.Crew.Workers;
            for (int i = 0; i < crew.Count; i++)
            {
                visible += Show(crew[i], c, w, h, dt, ref lampUsed, visible);
            }
            removeScratch.Clear();
            foreach (KeyValuePair<int, AnimRuntime> kv in runtimes)
            {
                if (!kv.Value.Seen)
                {
                    Return(kv.Value);
                    removeScratch.Add(kv.Key);
                }
            }
            for (int i = 0; i < removeScratch.Count; i++)
            {
                runtimes.Remove(removeScratch[i]);
            }
            for (int i = lampUsed; i < lamps.Count; i++)
            {
                lamps[i].enabled = false;
            }
            // Lamps add up: a crowd would bleach the helmets white, so each lamp dims as more of them are lit.
            float lampIntensity = Mathf.Lerp(0.85f, 0.32f, Mathf.Clamp01((lampUsed - 2) / 12f));
            if (Mathf.Abs(lampIntensity - lastLampIntensity) > 0.01f)
            {
                lastLampIntensity = lampIntensity;
                for (int i = 0; i < lamps.Count; i++)
                {
                    lamps[i].intensity = lampIntensity;
                }
            }
            VisibleCount = visible;
        }

        private int Show(Agent a, WorldPoint c, float w, float h, float dt, ref int lampUsed, int visibleSoFar)
        {
            AgentMotor m = a.Motor;
            bool inView = Math.Abs(m.X - c.x) <= w && Math.Abs(m.Y + 0.9 - c.y) <= h;
            a.Visible = inView && visibleSoFar < MaxVisible && !a.StageHidden;
            if (!a.Visible)
            { return 0; }
            // Between sim ticks, advance the gait with the interpolated feet. Use the same
            // distance to seed a newly visible rig so it cannot start with a backwards step.
            double alpha = RenderView.StepAlpha;
            bool sampled = RenderView.PoseOf(a, world, out double rootX, out double rootY, out double distance, out int facing);
            AnimRuntime rt;
            if (!runtimes.TryGetValue(a.Id, out rt))
            {
                rt = new AnimRuntime();
                rt.LastDistance = distance;
                rt.Throws = a.Throws;
                runtimes[a.Id] = rt;
            }
            rt.Seen = true;
            if (rt.Rig == null || rt.Variant != a.Variant)
            {
                Return(rt);
                rt.Variant = a.Variant;
                rt.Rig = Rent(a.Variant);
                rt.ToolLook = -1;
                if (rt.Rig == null)
                { return 0; }
                rt.Rig.ResetPose();
                rt.Rig.SetOutline(false);
                rt.Rig.SetCoverRing(a.IsPlayer);
                rt.Rig.SetAlpha(1f);
                rt.Fade = 1f;
                rt.Rig.SetTint(a.IsPlayer ? 0f : a.Hue);
                rt.Rig.SetSortingOrder(200 + (a.IsPlayer ? 49 : a.Id % 40));
            }
            if (rt.ToolLook != 0)
            {
                rt.ToolLook = 0;
                ShowTool(rt.Rig);
            }
            rt.Time += dt;
            AnimState state = Decide(a);
            if (rt.Throws != a.Throws)
            {
                rt.Throws = a.Throws;
                if (rt.ThrowAge < ThrowSeconds)
                {
                    // Thrown again before the last throw was over: blend into the new wind-up instead of jumping to it.
                    rt.Rig.RestartBlend();
                }
                rt.ThrowAge = 0f;
            }
            else if (rt.ThrowAge < ThrowSeconds)
            {
                rt.ThrowAge += dt;
            }
            // Standing, walking or climbing the whole throw is played; at work only until the stick has left the hand, so
            // the swings are seen again at once. Hanging on the frame, riding, handing over or down, it is not played.
            bool throwing = rt.ThrowAge < ThrowSeconds && !a.StageOut
                && (state == AnimState.Idle || state == AnimState.Walk || state == AnimState.Climb
                    || (state == AnimState.Mine && rt.ThrowAge < GameWorld.ThrowHoldSeconds + 0.08f));
            if (throwing)
            {
                state = AnimState.Throw;
            }
            a.Anim = state;
            double moved = Math.Max(0, distance - rt.LastDistance);
            rt.LastDistance = distance;
            // Keep player input, stationary poses, jumps and tool contacts on their exact anchors.
            if (!sampled && !a.IsPlayer && !a.StageOut && m.Mode == MotorMode.Moving &&
                (state == AnimState.Walk || state == AnimState.Climb || state == AnimState.Ladder))
            {
                WorldPoint shown = motion.WorkerRoot(new WorldPoint(rt.RootX, rt.RootY), new WorldPoint(rootX, rootY), moved);
                rootX = shown.x;
                rootY = shown.y;
            }
            // On the frame one cycle (each hand once) covers 40 cm: four of its 10 cm bars.
            // Walking, two steps cover 80 cm: the legs are short, so they step often.
            float stride = state == AnimState.Ladder ? 0.4f : state == AnimState.Climb ? 0.5f : 0.8f;
            rt.Cycle = (rt.Cycle + motion.GaitStep((float)(moved / stride))) % 1f;
            float swing = 0f;
            if (throwing)
            {
                swing = rt.ThrowAge / ThrowSeconds;
            }
            else if (state == AnimState.Mine)
            {
                // One timeline: a large-area job takes over at the impact without a jump, then repeats the use at the
                // tool's own pace until it is done.
                // Interpolate before wrapping so a repeated swing never runs backwards through its clip.
                float elapsed = alpha < 1.0 ? Mathf.Lerp(a.DrawFromSwingTime, a.SwingTime, (float)alpha) : a.SwingTime;
                float f = elapsed / Math.Max(0.01f, a.SwingDuration);
                swing = a.Job != null ? f % 1f : Mathf.Clamp01(f);
            }
            rt.RootX = rootX;
            rt.RootY = rootY;
            // Use the same interpolated foot position for drawing and aiming at the cell.
            rt.Rig.transform.localPosition = origin.ToUnity(rootX, rootY, 0f);
            if (a.StageOut != rt.Down)
            {
                // Stage rules: out of the dig, lying where it fell.
                rt.Down = a.StageOut;
                rt.Rig.transform.localRotation = rt.Down ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;
            }
            Vector2 strike = Vector2.zero;
            if (throwing)
            {
                // Where it is thrown, facing-local: the arm lets go along it.
                strike = new Vector2(Mathf.Abs(a.ThrowDirX), a.ThrowDirY);
            }
            else if (state == AnimState.Mine)
            {
                // Struck cell centre relative to the feet, facing-local (the rig is flipped at its Visual root).
                // The rig works in art metres (drawn 1.8 m tall) and is shown scaled down to the body height.
                float inv = 1f / world.Defs.Balance.VisualScale;
                strike = new Vector2((float)(((a.SwingTargetX + 0.5) * WorldConstants.CellSize - rootX) * (m.Facing >= 0 ? 1 : -1)) * inv,
                    (float)((a.SwingTargetY + 0.5) * WorldConstants.CellSize - rootY) * inv);
            }
            rt.Rig.Pose(state, facing, rt.Cycle, rt.Time, swing, world.Defs.Balance.swingImpactFraction, strike);
            if (a.IsPlayer)
            {
                rt.Rig.TickCoverRing();
            }
            else
            {
                // Workers standing where my miner stands are faded, so that mine is the one the eye finds.
                PlayerAgent me = world.Player;
                float fade = 1f;
                if (me != null)
                {
                    float dx = (float)(m.X - me.Motor.X);
                    float dy = (float)(m.Y - me.Motor.Y);
                    fade = Mathf.Lerp(NearFade, 1f, Mathf.SmoothStep(0f, 1f, (Mathf.Sqrt(dx * dx + dy * dy) - NearFadeInner) / (NearFadeOuter - NearFadeInner)));
                }
                if (Mathf.Abs(fade - rt.Fade) > 0.02f || (fade == 1f && rt.Fade != 1f))
                {
                    rt.Fade = fade;
                    rt.Rig.SetAlpha(fade);
                }
            }
            if (HeadlampsEnabled && m.Y < -0.6 && lampUsed < MaxHeadlamps)
            {
                Light2D lamp = GetLamp(lampUsed++);
                // Follow the lamp's texel centre through the helmet's turn, scale and facing.
                Transform helmet = rt.Rig.Joint(RigJoint.Helmet);
                Vector3 bulb = state == AnimState.Ladder ? new Vector3(0f, .5f) : new Vector3(3.5f, 2.5f);
                lamp.transform.position = helmet.TransformPoint(bulb / MinerPartAtlas.Ppu);
                lamp.enabled = true;
            }
            return 1;
        }

        /// <summary>At high speed even a normal fall can move several metres between frames.</summary>
        public struct TeleportTracker
        {
            private AgentMotor previous;
            private int serial;
            private double x, y;

            public bool Observe(AgentMotor motor)
            {
                bool placed = previous == motor && serial != motor.PlacementSerial &&
                    (Math.Abs(motor.X - x) > TeleportMeters || Math.Abs(motor.Y - y) > TeleportMeters);
                previous = motor;
                serial = motor.PlacementSerial;
                x = motor.X;
                y = motor.Y;
                return placed;
            }
        }

        /// <summary>Keep the old rig at departure to fade out and show a fresh one at arrival.</summary>
        private void WatchTeleport()
        {
            bool jumped = playerPlacement.Observe(world.Player.Motor);
            if (!jumped)
            { return; }
            AnimRuntime rt;
            if (runtimes.TryGetValue(world.Player.Id, out rt) && rt.Rig != null)
            {
                EndDeparture();
                departRig = rt.Rig;
                departVariant = rt.Variant;
                departAge = 0f;
                rt.Rig = null;
            }
            arriveFlash = ArriveFlashFrames;
            arriveRingAge = 0f;
        }

        /// <summary>After my miner is shown: the departure fade, the two white frames and the ring, on interface time.</summary>
        private void TickTeleport()
        {
            float dt = UiTime.Delta;
            if (departRig != null)
            {
                departAge += dt;
                if (departAge >= DepartFade)
                {
                    EndDeparture();
                }
                else
                {
                    departRig.SetAlpha(1f - departAge / DepartFade);
                }
            }
            AnimRuntime rt;
            CharacterVisualRig rig = runtimes.TryGetValue(world.Player.Id, out rt) ? rt.Rig : null;
            if (arriveFlash > 0)
            {
                arriveFlash--;
                if (rig != null)
                {
                    rig.SetFlash(true);
                    flashRig = rig;
                }
            }
            else if (flashRig != null)
            {
                flashRig.SetFlash(false);
                flashRig = null;
            }
            if (arriveRingAge < 0f)
            { return; }
            arriveRingAge += dt;
            float t = arriveRingAge / ArriveRingTime;
            if (t >= 1f || !world.Player.Visible)
            {
                arriveRingAge = -1f;
                if (arriveRing != null)
                {
                    arriveRing.enabled = false;
                }
                return;
            }
            PlaceArriveRing(t);
        }

        private void EndDeparture()
        {
            if (departRig == null)
            { return; }
            departRig.SetAlpha(1f);
            departRig.gameObject.SetActive(false);
            pools[Mathf.Clamp(departVariant, 0, 6)].Push(departRig);
            departRig = null;
        }

        /// <summary>A Positive ring at half strength round my miner's feet, growing from about the body's width to twice it and fading.</summary>
        private void PlaceArriveRing(float t)
        {
            float e = 1f - (1f - t) * (1f - t) * (1f - t);
            float ppm = 1f / Mathf.Max(0.0001f, unitsPerPixel);
            float body = world.Defs.Balance.agentWidthMeters * ppm;
            int rw = Mathf.Max(16, Mathf.RoundToInt(body * (1.4f + 1.4f * e) / 2f) * 2);
            int rh = Mathf.Max(8, Mathf.RoundToInt(rw * 0.3f / 2f) * 2);
            int key = rw * 1000 + rh;
            Sprite s;
            if (!arriveSprites.TryGetValue(key, out s))
            {
                s = MakeRing(rw, rh, 2f);
                arriveSprites[key] = s;
            }
            if (arriveRing == null)
            {
                GameObject go = new GameObject("ArriveRing");
                go.transform.SetParent(root, false);
                arriveRing = go.AddComponent<SpriteRenderer>();
                arriveRing.sharedMaterial = RenderMaterials.Unlit;
                arriveRing.sortingOrder = RingOrder;
            }
            if (arriveRing.sprite != s)
            {
                arriveRing.sprite = s;
            }
            Color c = WorldColors.Positive;
            c.a = 0.5f * (1f - t);
            arriveRing.color = c;
            arriveRing.enabled = true;
            double rootX;
            double rootY;
            RenderView.RootOf(world.Player, world, out rootX, out rootY);
            arriveRing.transform.position = origin.ToUnity(rootX, rootY, 0f);
            arriveRing.transform.localScale = new Vector3(unitsPerPixel, unitsPerPixel, 1f);
        }

        /// <summary>
        /// My miner's diamond, its lower tip 6 px over the helmet whenever he is seen (W3, B1, round 4 W2). Measured
        /// from the body box, not from the animated helmet, so the mark does not bob with the walk.
        /// </summary>
        private void PlaceMeMarker()
        {
            bool show = world.Player.Visible;
            if (show && meMarker == null)
            {
                GameObject go = new GameObject("MeMarker");
                go.transform.SetParent(root, false);
                meMarker = go.AddComponent<SpriteRenderer>();
                meMarker.sprite = MeMark.World;
                meMarker.sharedMaterial = RenderMaterials.Unlit;
                meMarker.sortingOrder = MeMarkerOrder;
            }
            if (meMarker == null)
            { return; }
            if (meMarker.enabled != show)
            {
                meMarker.enabled = show;
            }
            if (!show)
            { return; }
            // Whole pixels over the drawn feet: the mark moves exactly with the body.
            double rootX;
            double rootY;
            RenderView.RootOf(world.Player, world, out rootX, out rootY);
            double top = RenderView.PxY(rootY) + RenderView.SnapLength(world.Defs.Balance.agentHeightMeters * HelmetTop) + MeMarkerGapPixels;
            meMarker.transform.position = RenderView.FromPixels(RenderView.PxX(rootX), top, 0f);
            meMarker.transform.localScale = new Vector3(unitsPerPixel, unitsPerPixel, 1f);
        }


        /// <summary>An ellipse ring w x h px with a stroke px wide (white, tinted per use), pivot in its middle.</summary>
        private static Sprite MakeRing(int w, int h, float stroke)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[w * h];
            float ax = w * 0.5f;
            float ay = h * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int inside = 0;
                    for (int sy = 0; sy < 4; sy++)
                    {
                        for (int sx = 0; sx < 4; sx++)
                        {
                            float fx = x + (sx + 0.5f) / 4f - ax;
                            float fy = y + (sy + 0.5f) / 4f - ay;
                            float outer = fx * fx / (ax * ax) + fy * fy / (ay * ay);
                            float ix = Mathf.Max(1f, ax - stroke);
                            float iy = Mathf.Max(1f, ay - stroke);
                            float inner = fx * fx / (ix * ix) + fy * fy / (iy * iy);
                            if (outer <= 1f && inner > 1f)
                            {
                                inside++;
                            }
                        }
                    }
                    byte a = (byte)Mathf.RoundToInt(inside * 255f / 16f);
                    px[y * w + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect);
        }

        /// <summary>The body is on the back wall of dug space and what the boots are on is not ground: moving or still, the wall is held on to.</summary>
        private bool OnLadder(AgentMotor m)
        {
            if (!world.Nav.IsOpenCell(m.Nx, m.Ny - 1))
            { return false; }
            return world.InFrame(m.Nx, m.Ny) || world.InFrame(m.Nx, m.Ny - 1);
        }

        private AnimState Decide(Agent a)
        {
            if (a.IsSwinging)
            { return AnimState.Mine; }
            if (a.UnloadTimer > 0f)
            { return AnimState.Unload; }
            AgentMotor m = a.Motor;
            switch (m.Mode)
            {
                case MotorMode.Falling:
                case MotorMode.Jumping:
                    return AnimState.Fall;
                case MotorMode.Moving:
                    if (OnLadder(m))
                    { return AnimState.Ladder; }
                    if (!m.MovedThisFrame)
                    { return AnimState.Idle; }
                    return m.CurrentKind == StepKind.Climb ? AnimState.Climb : AnimState.Walk;
                default:
                    return OnLadder(m) ? AnimState.Ladder : AnimState.Idle;
            }
        }

        /// <summary>Capture read-back: where an agent's rig root is drawn (Unity space) and the simulation point it was placed for.</summary>
        public bool TryGetRig(int agentId, out Vector3 root, out double simX, out double simY)
        {
            AnimRuntime rt;
            if (!runtimes.TryGetValue(agentId, out rt) || rt.Rig == null)
            {
                root = Vector3.zero;
                simX = 0;
                simY = 0;
                return false;
            }
            root = rt.Rig.transform.position;
            simX = rt.RootX;
            simY = rt.RootY;
            return true;
        }

        /// <summary>Capture read-back: my miner's diamond as drawn (Unity space), false while hidden.</summary>
        public bool TryGetMeMarker(out Vector3 position)
        {
            if (meMarker == null || !meMarker.enabled)
            {
                position = Vector3.zero;
                return false;
            }
            position = meMarker.transform.position;
            return true;
        }

        private Light2D GetLamp(int index)
        {
            while (lamps.Count <= index)
            {
                Light2D l = LightUtil.Point("Headlamp", root, 3.2f, lastLampIntensity > 0f ? lastLampIntensity : 0.85f, new Color(1f, 0.9f, 0.72f, 1f));
                lamps.Add(l);
            }
            return lamps[index];
        }
    }
}
