using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>All gameplay input goes through these Input System actions (activeInputHandler = Input System only).</summary>
    public sealed class GameInput : IDisposable
    {
        public readonly InputActionMap Map = new InputActionMap("DeepMine");
        public readonly InputAction Point;
        public readonly InputAction RightClick;
        public readonly InputAction LeftClick;
        public readonly InputAction MiddleClick;
        public readonly InputAction Scroll;
        public readonly InputAction Pan;
        public readonly InputAction Cancel;
        public readonly InputAction FocusPlayer;
        public readonly InputAction Pause;
        public readonly InputAction QuickSave;
        public readonly InputAction QuickLoad;
        public readonly InputAction Upgrades;
        public readonly InputAction Build;
        public readonly InputAction Recruit;
        public readonly InputAction Crew;
        public readonly InputAction MapToggle;
        public readonly InputAction Log;
        public readonly InputAction Settings;
        public readonly InputAction Debug;
        public readonly InputAction CallAll;
        public readonly InputAction HideHud;
        public readonly InputAction Recall;
        public readonly InputAction ConfineCursor;
        /// <summary>Opens the automation sheet (key table: O).</summary>
        public readonly InputAction Automation;

        /// <summary>Every key comes from GameKeys.Table (one row per action), so the bindings and the key caps in tips cannot drift apart.</summary>
        public GameInput()
        {
            Point = Map.AddAction("Point", InputActionType.PassThrough, "<Mouse>/position");
            RightClick = Button("RightClick", GameAction.RightClick);
            LeftClick = Button("LeftClick", GameAction.LeftClick);
            MiddleClick = Button("MiddleClick", GameAction.MiddleClick);
            Scroll = Map.AddAction("Scroll", InputActionType.PassThrough, "<Mouse>/scroll");
            // Arrows only: W and S look up and down, A and D walk (GameMoveInput).
            Pan = Map.AddAction("Pan", InputActionType.Value);
            Pan.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            Cancel = Button("Cancel", GameAction.Cancel);
            FocusPlayer = Button("FocusPlayer", GameAction.FocusPlayer);
            Pause = Button("Pause", GameAction.Pause);
            QuickSave = Button("QuickSave", GameAction.QuickSave);
            QuickLoad = Button("QuickLoad", GameAction.QuickLoad);
            Upgrades = Button("Upgrades", GameAction.Upgrades);
            Build = Button("Build", GameAction.Build);
            Recruit = Button("Recruit", GameAction.Recruit);
            Crew = Button("Crew", GameAction.Crew);
            MapToggle = Button("Map", GameAction.MapToggle);
            Log = Button("Log", GameAction.Log);
            Settings = Button("Settings", GameAction.Settings);
            Debug = Button("Debug", GameAction.Debug);
            CallAll = Button("CallAll", GameAction.CallAll);
            HideHud = Button("HideHud", GameAction.HideHud);
            Recall = Button("Recall", GameAction.Recall);
            ConfineCursor = Button("ConfineCursor", GameAction.ConfineCursor);
            Automation = Button("Automation", GameAction.Automation);
            Map.Enable();
        }

        private InputAction Button(string name, GameAction action)
        {
            GameKeys.Row row = GameKeys.RowOf(action);
            InputAction a = Map.AddAction(name, InputActionType.Button, row.Key);
            if (row.AltKey != null)
            {
                a.AddBinding(row.AltKey);
            }
            return a;
        }

        public Vector2 PointerPosition
        {
            get { return Point.ReadValue<Vector2>(); }
        }

        public void Dispose()
        {
            Map.Disable();
            Map.Dispose();
        }
    }

    /// <summary>
    /// One press of the left button, told apart as a click or a drag: it is a click until the pointer has moved
    /// DragThresholdPixels from where it went down, a drag from then on (and stays one even if it comes back).
    /// </summary>
    public struct PointerGesture
    {
        public const float DragThresholdPixels = 6f;
        public bool Active;
        public bool Dragging;
        public Vector2 Start;
        public Vector2 Last;

        public void Begin(Vector2 p)
        {
            Active = true;
            Dragging = false;
            Start = p;
            Last = p;
        }

        /// <summary>Pointer movement to apply this frame: zero while it is still a click, the whole way from the press once it is a drag.</summary>
        public Vector2 Move(Vector2 p)
        {
            if (!Active)
            { return Vector2.zero; }
            if (!Dragging)
            {
                if ((p - Start).sqrMagnitude < DragThresholdPixels * DragThresholdPixels)
                { return Vector2.zero; }
                Dragging = true;
            }
            Vector2 d = p - Last;
            Last = p;
            return d;
        }

        /// <summary>The button came up: true when the press was a click (never became a drag).</summary>
        public bool End()
        {
            bool click = Active && !Dragging;
            Active = false;
            Dragging = false;
            return click;
        }

        public void Cancel()
        {
            Active = false;
            Dragging = false;
        }
    }

    /// <summary>
    /// Pixel-scale camera. Zoom levels are screen pixels per 1 cm cell (2 = default: 1920x1280 shows 9.6 x 6.4 m with
    /// orthographic size 3.2). Other resolutions keep the same scale and show more/less area.
    /// Zoom policy: while following the player the zoom keeps my miner where he is on screen (FollowCamera.Rescale); in
    /// free pan it is centred on the pointer.
    /// </summary>
    public sealed class CameraController : MonoBehaviour
    {
        public Camera Cam;
        /// <summary>
        /// Screen pixels per ground cell (one art pixel). Whole numbers only, and whole divisors when zoomed out, so an
        /// art pixel is always N x N screen pixels or N x N art pixels are one screen pixel.
        /// </summary>
        public float[] ZoomPixelsPerCell = { 6f, 4f, 3f, 2f, 1f, 0.5f, 0.25f };
        private int zoomIndex = 3;

        /// <summary>The zoom level. Setting it cuts to that level at once (scripts, loading); the wheel uses ZoomStep, which eases.</summary>
        public int ZoomIndex
        {
            get { return zoomIndex; }
            set
            {
                zoomIndex = Mathf.Clamp(value, 0, ZoomPixelsPerCell.Length - 1);
                zoomEasing = false;
            }
        }

        /// <summary>Seconds a wheel zoom takes, fast at first (ease out). None with reduced motion.</summary>
        public float ZoomEaseSeconds = 0.1f;
        private bool zoomEasing;
        private float zoomEaseTime;
        private float zoomFrom = 1f;
        private float zoomShown = 1f;
        private float zoomAnchorX;
        private float zoomAnchorY;

        /// <summary>Pixels per cell as drawn this frame: the level's own value, or on the way to it during a wheel zoom.</summary>
        public float ShownPixelsPerCell
        {
            get { return zoomEasing ? zoomShown : PixelsPerCell; }
        }

        /// <summary>
        /// One wheel step (dir -1 closer, +1 wider). The level changes at once for everything that reads it; the picture
        /// eases to it. When not following, the ground under the pointer stays under it during and after the ease.
        /// </summary>
        public bool ZoomStep(int dir, Vector2 pointer)
        {
            int newIndex = Mathf.Clamp(zoomIndex + dir, 0, ZoomPixelsPerCell.Length - 1);
            if (newIndex == zoomIndex)
            { return false; }
            float shownBefore = ShownPixelsPerCell;
            double oldPpm = PixelGrid.PixelsPerMeter(PixelsPerCell);
            zoomIndex = newIndex;
            zoomAnchorX = 0f;
            zoomAnchorY = 0f;
            if (!Following)
            {
                // Measured on the logical camera so repeated zooms do not drift by the render camera's pixel rounding.
                double newPpm = PixelGrid.PixelsPerMeter(PixelsPerCell);
                FocusX = ZoomAnchor(FocusX, pointer.x, ViewSize.Width, oldPpm, newPpm);
                FocusY = ZoomAnchor(FocusY, pointer.y, ViewSize.Height, oldPpm, newPpm);
                zoomAnchorX = pointer.x - ViewSize.Width * 0.5f;
                zoomAnchorY = pointer.y - ViewSize.Height * 0.5f;
            }
            zoomEasing = ZoomEaseSeconds > 0f && !DeviceSettings.ReduceMotion;
            zoomEaseTime = 0f;
            zoomFrom = shownBefore;
            zoomShown = shownBefore;
            return true;
        }

        /// <summary>Ease-out between two zoom values, t 0..1: equal steps of t are equal ratios of size, fastest at the start.</summary>
        public static float ZoomEase(float from, float to, float t)
        {
            t = Mathf.Clamp01(t);
            float e = 1f - (1f - t) * (1f - t) * (1f - t);
            return from * Mathf.Pow(to / from, e);
        }

        private void StepZoomEase()
        {
            if (!zoomEasing)
            { return; }
            zoomEaseTime += UiTime.Delta;
            float t = zoomEaseTime / ZoomEaseSeconds;
            if (t >= 1f)
            {
                zoomEasing = false;
                return;
            }
            zoomShown = ZoomEase(zoomFrom, PixelsPerCell, t);
        }
        /// <summary>
        /// The view follows my miner. Off by default: the view stays where the player put it, and follows only while Space
        /// is held (FollowHeld) or a script asks for it.
        /// </summary>
        private bool following;
        private WorkerAgent observed;
        public bool Following
        {
            get => following;
            set
            {
                following=value;
                if(!value) observed=null;
            }
        }

        public WorkerAgent ObservedWorker => observed;

        // An explicit office selection follows that worker. Opening the
        // general field view still leaves the camera free to roam.
        public void ObserveWorker(WorkerAgent worker)
        {
            if(worker==null || !world.DispatchRun || !world.DispatchOnly ||
                world.Crew.Get(worker.Id)!=worker || worker.StageOut || worker.StageHidden ||
                worker.Dismissing || worker.Dismissed) return;
            LookAt(worker.Motor.X,worker.Motor.Y+world.Defs.Balance.agentHeightMeters*.5);
            observed=worker;
            wasFollowing=false;
            Following=true;
        }
        /// <summary>
        /// Space is held this frame (set by the host before Tick): the view follows my miner, except while the player is
        /// moving the view by hand (a drag, the arrows, the window edge), which wins; letting go of Space leaves the view
        /// where it is.
        /// </summary>
        public bool FollowHeld;
        private bool followHeldWas;
        /// <summary>While following: the followed body sits this many screen pixels left of the centre (a screen that covers the right side).</summary>
        public float FollowBiasPixels;
        public double FocusX;
        public double FocusY;
        public float PanSpeedScreens = 0.9f;
        /// <summary>
        /// Edge scrolling: while the pointer is within EdgeScrollPixels of a window edge the camera moves that way at
        /// EdgeScrollSpeedScreens screen heights per second. Off while the window has no focus, during a middle-button drag,
        /// and when EdgeScrollEnabled is false (automated runs: the real pointer must not move their camera).
        /// </summary>
        public bool EdgeScrollEnabled = true;
        /// <summary>The follow view leans toward the pointer (off in automated runs, like edge scrolling).</summary>
        public bool PointerLeanEnabled;
        /// <summary>Lean at the window's edge as a part of the view size, and how fast it eases in (1/s; 15 = there in about 0.2 s).</summary>
        public double PointerLeanFraction = 0.06;
        public double PointerLeanRate = 15.0;
        private double leanX;
        private double leanY;
        private double leanPixelsX;
        private double leanPixelsY;
        public float EdgeScrollPixels = 12f;
        public float EdgeScrollSpeedScreens = 0.9f;

        /// <summary>A left-button drag is moving the camera (select tool): no edge scrolling meanwhile.</summary>
        public bool ExternalDrag;
        /// <summary>
        /// The camp picture: while the miner is on the surface inside these bounds and the view is wide enough to hold them,
        /// the camera rests on the whole camp (office, terminal, the miner and the first ground to dig) instead of centring
        /// on the miner. Leaving the bounds or digging down blends back to following the miner over CampBlendMeters.
        /// Presentation only: nothing in the simulation reads it.
        /// </summary>
        public double CampFrameMinX;
        public double CampFrameMaxX;
        /// <summary>
        /// Off: a following view is always on my miner. On, it rested on the whole camp while he was in it, so a zoom there
        /// went to the middle of the camp instead of to him (the bounds still pick a new mine's first zoom).
        /// </summary>
        public bool CampPicture;
        /// <summary>Where the ground line sits in the camp picture, as a fraction of the view height from the bottom.</summary>
        public const float GroundLineFraction = 0.34f;
        public const double CampBlendMeters = 3.0;
        /// <summary>Clear ground kept right of the last surface facility: where a new miner stands and first digs.</summary>
        public const double CampFrameDigMargin = 3.5;
        public const double CampFrameLeftMargin = 0.4;

        private WorldOrigin origin;
        private GameWorld world;
        // A short glide to a point the interface asked for (a map click, a crew row): eased out, on the interface
        // clock, and given up the moment the player moves the view.
        private bool gliding;
        private double glideFromX;
        private double glideFromY;
        private double glideToX;
        private double glideToY;
        private float glideTime;
        private float glideDuration;
        private bool dragging;
        private Vector2 dragLast;
        private bool pointerSeen;
        /// <summary>
        /// Screen pixels at the left and right edge that an open panel covers. Set by the interface; while my miner would
        /// stand under the panel the follow view moves him into what is left (storyboard S8b).
        /// </summary>
        public float OccludedLeftPixels;
        public float OccludedRightPixels;
        private readonly FollowCamera follow = new FollowCamera();
        private FollowCameraInput followIn;
        private bool wasFollowing;
        private bool followReduced;
        private InputAction lookY;
        private int lookYTries;

        /// <summary>The follow rule's state (read only: traces and tests).</summary>
        public FollowCamera Follow
        {
            get { return follow; }
        }

        public void Init(GameWorld w, WorldOrigin o, Camera cam, float[] zoomLevels, int defaultIndex)
        {
            if(observed!=null) Following=false;
            world = w;
            origin = o;
            Cam = cam;
            if (zoomLevels != null && zoomLevels.Length > 0)
            {
                ZoomPixelsPerCell = zoomLevels;
            }
            ZoomIndex = defaultIndex;
            Cam.orthographic = true;
            RenderView.Reset();
            SetCampFrame(w);
            if (defaultIndex < 0)
            {
                // No remembered zoom (a new mine): the closest one that still shows the whole camp on this screen.
                ZoomIndex = DefaultZoomIndexFor(ViewSize.Width, (float)(CampFrameMaxX - CampFrameMinX), ZoomPixelsPerCell, w.Defs.Balance.defaultZoomIndex);
            }
            double tx;
            double ty;
            FollowPoint(out tx, out ty);
            FocusX = tx;
            FocusY = ty;
            follow.Reset();
            wasFollowing = false;
            Apply();
        }

        private void SetCampFrame(GameWorld w)
        {
            Facility hq = w.Facilities.HQ;
            if (hq == null)
            {
                CampFrameMinX = 0;
                CampFrameMaxX = 0;
                return;
            }
            double left = hq.x + FacilityRenderer.HqVisualOffsetX - FacilityRenderer.HqVisualHalfWidth;
            double right = hq.x + hq.halfWidth;
            for (int i = 0; i < w.Facilities.All.Count; i++)
            {
                Facility f = w.Facilities.All[i];
                if (f.kind == FacilityKind.Outpost || Math.Abs(f.y) > 0.5 || Math.Abs(f.x - hq.x) > 12.0)
                { continue; }
                left = Math.Min(left, f.x - f.halfWidth);
                right = Math.Max(right, f.x + f.halfWidth);
            }
            CampFrameMinX = left - CampFrameLeftMargin;
            CampFrameMaxX = right + CampFrameDigMargin;
        }

        /// <summary>
        /// The logical camera after a zoom step that keeps the ground under the pointer: the point at screen coordinate pointer
        /// (of a view this many pixels across) shows the same world point before (oldPpm) and after (newPpm).
        /// </summary>
        public static double ZoomAnchor(double focus, double pointer, int viewPixels, double oldPpm, double newPpm)
        {
            return focus + (pointer - viewPixels * 0.5) * (1.0 / oldPpm - 1.0 / newPpm);
        }

        /// <summary>The closest zoom level whose view is at least frameWidth metres wide on a screen this wide.</summary>
        public static int DefaultZoomIndexFor(int screenWidth, float frameWidth, float[] levels, int fallback)
        {
            if (levels == null || levels.Length == 0 || frameWidth <= 0f || screenWidth <= 0)
            { return fallback; }
            for (int i = 0; i < levels.Length; i++)
            {
                if (screenWidth / (levels[i] * WorldConstants.PixelsPerUnit) >= frameWidth)
                { return i; }
            }
            return levels.Length - 1;
        }

        /// <summary>
        /// Where a following camera looks for a miner whose feet are at (px, footY): the camp picture while they are in it
        /// and it fits the view, the miner otherwise, blended in between. Pure, so the framing can be tested.
        /// </summary>
        public static void FollowTarget(double px, double footY, double halfBody, double frameMinX, double frameMaxX, double viewWidth, double viewHeight, out double tx, out double ty)
        {
            FollowCamera.CampTarget(px, footY, halfBody, frameMinX, frameMaxX, viewWidth, viewHeight, out tx, out ty);
        }

        private void FollowPoint(out double tx, out double ty)
        {
            float metersPerPixel = 1f / (PixelsPerCell * WorldConstants.PixelsPerUnit);
            double fx;
            double fy;
            RenderView.RootOf(world.Player, world, out fx, out fy);
            FollowTarget(fx, fy, world.Defs.Balance.agentHeightMeters * 0.5, CampPicture ? CampFrameMinX : 0.0, CampPicture ? CampFrameMaxX : 0.0, ViewSize.Width * metersPerPixel, ViewSize.Height * metersPerPixel, out tx, out ty);
        }

        /// <summary>Moves the view with a pointer drag: the ground under the pointer stays under it.</summary>
        public void PanByPixels(Vector2 d)
        {
            if (d.sqrMagnitude <= 0f)
            { return; }
            Following = false;
            gliding = false;
            float metersPerPixel = 1f / (PixelsPerCell * WorldConstants.PixelsPerUnit);
            FocusX -= d.x * metersPerPixel;
            FocusY -= d.y * metersPerPixel;
            Apply();
        }

        public float PixelsPerCell
        {
            get { return HubFramed ? (ViewSize.Height >= 900 ? 2f : 1f) : ZoomPixelsPerCell[ZoomIndex]; }
        }

        // The lobby has its own framing. It never overwrites the player's chosen dig zoom.
        public bool HubFramed { get; private set; }

        // Leave the bottom third for the ground and the action row at every resolution.
        public double HubRise => .15 * ViewSize.Height / (PixelsPerCell * WorldConstants.PixelsPerUnit);

        public void FrameHub(bool active)
        {
            HubFramed = active;
            if (!active) return;
            zoomEasing = false;
            dragging = false;
            LookAt(world.Player.Motor.X, world.Player.Motor.Y + HubRise);
        }

        public float OrthoFor(int index)
        {
            return ViewSize.Height / (2f * ZoomPixelsPerCell[index] * WorldConstants.PixelsPerUnit);
        }

        /// <summary>
        /// Scroll direction for a pointer position: -1 / 0 / +1 per axis, non-zero within band pixels of that edge of a
        /// width x height window (a confined cursor rests on the last pixel, so the edge itself counts). A pointer outside
        /// the window gives zero: the cursor is not confined there (editor, lost capture) and must not scroll forever.
        /// </summary>
        public static Vector2 EdgeScrollDirection(Vector2 pointer, float width, float height, float band)
        {
            const float Outside = 2f;
            if (band <= 0f || width <= band * 2f || height <= band * 2f)
            { return Vector2.zero; }
            if (pointer.x < -Outside || pointer.y < -Outside || pointer.x > width + Outside || pointer.y > height + Outside)
            { return Vector2.zero; }
            float x = pointer.x < band ? -1f : (pointer.x >= width - band ? 1f : 0f);
            float y = pointer.y < band ? -1f : (pointer.y >= height - band ? 1f : 0f);
            return new Vector2(x, y);
        }

        /// <summary>The pointer is inside the window and outside every edge band.</summary>
        public static bool PointerInInterior(Vector2 pointer, float width, float height, float band)
        {
            return pointer.x >= band && pointer.y >= band && pointer.x < width - band && pointer.y < height - band;
        }

        private bool edgeArmed;

        public WorldPoint ScreenToWorld(Vector2 screen)
        {
            Vector3 u = Cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -Cam.transform.position.z));
            return origin.ToWorld(u);
        }

        /// <summary>The view stays where it is and stops following (the free camera mode).</summary>
        public void Unfollow()
        {
            Following = false;
            gliding = false;
        }

        /// <summary>The view goes back to my miner once, a short glide, and stays free there (it does not keep following).</summary>
        public void ReturnToPlayer()
        {
            if (world == null || world.Player == null)
            { return; }
            double tx;
            double ty;
            FollowPoint(out tx, out ty);
            GlideTo(tx, ty);
        }

        public void LookAt(double x, double y)
        {
            Following = false;
            gliding = false;
            FocusX = x;
            FocusY = y;
            // A cut, not a pan: the render camera starts afresh instead of holding a lock across it.
            RenderView.MarkDiscontinuity();
        }

        /// <summary>The body the view follows (its id), or -1 when the view is free. Set by Following; read by the render view.</summary>
        public int TrackedAgentId
        {
            get { return Following && world != null && world.Player != null ? (observed?.Id ?? world.Player.Id) : -1; }
        }

        /// <summary>
        /// The one camera move the interface asks for (map click, target chip, a row's "show"; critique round 3, C9): the
        /// time grows with the way on screen, 160 ms plus 0.1 ms per screen pixel, at most 400 ms, fast at first.
        /// </summary>
        public void GlideTo(double x, double y)
        {
            double pixelsPerMeter = PixelsPerCell * WorldConstants.PixelsPerUnit;
            double dx = x - FocusX;
            double dy = y - FocusY;
            float pixels = (float)(Math.Sqrt(dx * dx + dy * dy) * pixelsPerMeter);
            GlideTo(x, y, Mathf.Clamp(160f + 0.1f * pixels, 160f, 400f) / 1000f);
        }

        /// <summary>Moves the view to (x, y) in the given seconds, fast at first. Any pan of the player's own takes over at once.</summary>
        public void GlideTo(double x, double y, float seconds)
        {
            Following = false;
            gliding = true;
            glideFromX = FocusX;
            glideFromY = FocusY;
            glideToX = x;
            glideToY = y;
            glideTime = 0f;
            glideDuration = Mathf.Max(0.001f, seconds);
        }

        public void Tick(float dt, GameInput input, bool pointerOverUi, bool keyboardCaptured)
        {
            if(observed!=null && (!world.DispatchRun || !world.DispatchOnly || world.ReturningToPost ||
                observed.Dismissing || observed.Dismissed || observed.StageHidden || observed.StageOut ||
                world.Crew.Get(observed.Id)!=observed))
                Unfollow();
            if (HubFramed)
            {
                FocusX = world.Player.Motor.X;
                FocusY = world.Player.Motor.Y + HubRise;
                Apply();
                return;
            }
            Vector2 scroll = input.Scroll.ReadValue<Vector2>();
            if (!pointerOverUi && Math.Abs(scroll.y) > 0.01f)
            {
                ZoomStep(scroll.y > 0 ? -1 : 1, input.PointerPosition);
            }
            StepZoomEase();
            Vector2 pan = keyboardCaptured ? Vector2.zero : input.Pan.ReadValue<Vector2>();
            bool handPan = ExternalDrag || dragging;
            if (pan.sqrMagnitude > 0.01f)
            {
                handPan = true;
                Following = false;
                gliding = false;
                float speed = Cam.orthographicSize * 2f * PanSpeedScreens;
                FocusX += pan.x * speed * dt;
                FocusY += pan.y * speed * dt;
            }
            if (input.MiddleClick.WasPressedThisFrame() && !pointerOverUi)
            {
                dragging = true;
                dragLast = input.PointerPosition;
            }
            if (input.MiddleClick.WasReleasedThisFrame())
            {
                dragging = false;
            }
            if (!pointerSeen && input.PointerPosition != Vector2.zero)
            {
                // Until the first mouse event the position reads (0, 0), which would look like the bottom-left corner.
                pointerSeen = true;
            }
            // Edge scrolling waits until the pointer has been inside the window, away from the edges, since the window last
            // got the focus: a cursor that was resting at the bottom of the screen when the game started (or when the
            // player came back to it) must not send the view sliding away before they have touched the mouse.
            if (!Application.isFocused)
            {
                edgeArmed = false;
            }
            else if (!edgeArmed && pointerSeen && PointerInInterior(input.PointerPosition, ViewSize.Width, ViewSize.Height, EdgeScrollPixels))
            {
                edgeArmed = true;
            }
            if (EdgeScrollEnabled && edgeArmed && pointerSeen && !dragging && !ExternalDrag && Application.isFocused)
            {
                Vector2 edge = EdgeScrollDirection(input.PointerPosition, ViewSize.Width, ViewSize.Height, EdgeScrollPixels);
                if (edge.x != 0f || edge.y != 0f)
                {
                    handPan = true;
                    Following = false;
                    gliding = false;
                    float speed = Cam.orthographicSize * 2f * EdgeScrollSpeedScreens;
                    FocusX += edge.x * speed * dt;
                    FocusY += edge.y * speed * dt;
                }
            }
            if (dragging)
            {
                Vector2 p = input.PointerPosition;
                Vector2 d = p - dragLast;
                dragLast = p;
                if (d.sqrMagnitude > 0f)
                {
                    Following = false;
                    gliding = false;
                    float metersPerPixel = 1f / (PixelsPerCell * WorldConstants.PixelsPerUnit);
                    FocusX -= d.x * metersPerPixel;
                    FocusY -= d.y * metersPerPixel;
                }
            }
            if (FollowHeld && !handPan && !Following && !world.DispatchOnly)
            {
                // Space is down and no hand is on the view: follow my miner from where the view is (Reacquire below).
                Following = true;
                gliding = false;
            }
            else if (!FollowHeld && followHeldWas && Following && observed==null)
            {
                // Space let go: the view stays where the follow left it.
                Following = false;
            }
            followHeldWas = FollowHeld;
            if (gliding && !Following)
            {
                glideTime += UiTime.Delta;
                float t = Mathf.Clamp01(glideTime / glideDuration);
                double e = 1.0 - (1.0 - t) * (1.0 - t) * (1.0 - t);
                FocusX = glideFromX + (glideToX - glideFromX) * e;
                FocusY = glideFromY + (glideToY - glideFromY) * e;
                gliding = t < 1f;
            }
            if (Following)
            {
                if (lookY == null && lookYTries < 8)
                {
                    // W/S belong to the walking input, which joins the map after this object is made.
                    lookYTries++;
                    lookY = input.Map.FindAction("LookY");
                }
                FillFollowInput(keyboardCaptured || lookY == null ? 0f : lookY.ReadValue<float>());
                if (!wasFollowing || followIn.ReduceMotion != followReduced)
                {
                    // Following again (F, a steering key, a script) or the motion setting changed: start from this view.
                    follow.Reacquire(FocusX, FocusY, in followIn);
                    // The view it starts from already holds any lean: build it up again from nothing, without a jump.
                    leanX = 0.0;
                    leanY = 0.0;
                    leanPixelsX = 0.0;
                    leanPixelsY = 0.0;
                }
                followReduced = followIn.ReduceMotion;
                follow.Step(in followIn, dt);
                StepPointerLean(input.PointerPosition, pointerOverUi, dt);
                FocusX = follow.OutX + leanX + FollowBiasPixels / PixelGrid.PixelsPerMeter(PixelsPerCell);
                FocusY = follow.OutY + leanY;
            }
            wasFollowing = Following;
            Apply();
        }

        /// <summary>
        /// While following, the view leans a little toward the pointer so the player sees more of where they aim:
        /// at most PointerLeanFraction of the view at the window's edge, eased in. Held as it is while the pointer is on
        /// a panel or outside the window; none with reduced motion or in automated runs (PointerLeanEnabled).
        /// </summary>
        private void StepPointerLean(Vector2 pointer, bool pointerOverUi, float dt)
        {
            double wantX = leanPixelsX;
            double wantY = leanPixelsY;
            if (!PointerLeanEnabled || DeviceSettings.ReduceMotion)
            {
                wantX = 0.0;
                wantY = 0.0;
            }
            else if (pointerSeen && Application.isFocused && !pointerOverUi && pointer.x >= 0f && pointer.y >= 0f && pointer.x <= ViewSize.Width && pointer.y <= ViewSize.Height)
            {
                wantX = PointerLean(pointer.x, ViewSize.Width, PointerLeanFraction);
                wantY = PointerLean(pointer.y, ViewSize.Height, PointerLeanFraction);
            }
            double k = 1.0 - Math.Exp(-PointerLeanRate * dt);
            leanPixelsX += (wantX - leanPixelsX) * k;
            leanPixelsY += (wantY - leanPixelsY) * k;
            // Kept in screen pixels: a zoom then leaves the lean where it is on screen instead of adding a move of its own.
            double metersPerPixel = 1.0 / (ShownPixelsPerCell * WorldConstants.PixelsPerUnit);
            leanX = leanPixelsX * metersPerPixel;
            leanY = leanPixelsY * metersPerPixel;
        }

        /// <summary>Lean in pixels for a pointer at pos on an axis of the given size: 0 at the centre, size * fraction at either edge.</summary>
        public static double PointerLean(double pos, double size, double fraction)
        {
            if (size <= 0.0)
            { return 0.0; }
            double t = (pos - size * 0.5) / (size * 0.5);
            t = t < -1.0 ? -1.0 : (t > 1.0 ? 1.0 : t);
            return t * size * fraction;
        }

        /// <summary>
        /// Read the current subject and the ground below. No game commands are issued.
        /// The view size and half body keep the old camera's arithmetic so the reduced-motion path gives the old bits.
        /// </summary>
        private void FillFollowInput(float peek)
        {
            Agent subject = observed!=null ? (Agent)observed : world.Player;
            AgentMotor m = subject.Motor;
            BalanceData b = world.Defs.Balance;
            // The size drawn this frame: during a wheel zoom the follow rule sees the view change step by step, as drawn.
            float metersPerPixel = 1f / (ShownPixelsPerCell * WorldConstants.PixelsPerUnit);
            followIn.X = m.X;
            followIn.FootY = m.Y;
            if (RenderView.PoseOf(subject, world, out double sampleX, out double sampleY, out _, out int sampleFacing))
            {
                followIn.X = sampleX;
                followIn.FootY = sampleY;
            }
            followIn.HalfBody = b.agentHeightMeters * 0.5;
            followIn.HalfWidth = b.agentWidthMeters * 0.5;
            followIn.Facing = sampleFacing;
            followIn.ViewWidth = ViewSize.Width * metersPerPixel;
            followIn.ViewHeight = ViewSize.Height * metersPerPixel;
            followIn.CampMinX = CampPicture ? CampFrameMinX : 0.0;
            followIn.CampMaxX = CampPicture ? CampFrameMaxX : 0.0;
            followIn.Peek = peek;
            followIn.CoveredLeft = OccludedLeftPixels * metersPerPixel;
            followIn.CoveredRight = OccludedRightPixels * metersPerPixel;
            followIn.Damping = DeviceSettings.FollowDampingNow;
            followIn.ReduceMotion = DeviceSettings.ReduceMotion;
            followIn.Airborne = m.Mode == MotorMode.Falling || m.Mode == MotorMode.Jumping;
            followIn.Riding = false;
            followIn.WalkSpeed = subject.EffectiveWalk;
            followIn.FullJump = false;
            followIn.DownSpeed = 0.0;
            followIn.HasLanding = false;
            if (!followIn.Airborne || followIn.ReduceMotion)
            { return; }
            if (m.Mode == MotorMode.Falling)
            {
                followIn.DownSpeed = m.FallVy;
            }
            else
            {
                JumpParams p = m.Jump.P;
                // Compare within the jump curve, independently of the stage walking multiplier.
                followIn.FullJump = p.Vx > subject.EffectiveWalk / world.MovementSpeedFactor * 1.02;
                followIn.DownSpeed = m.Jump.T > p.ApexTime ? Math.Min(p.MaxFall, p.FallGravity * (m.Jump.T - p.ApexTime)) : 0.0;
            }
            // The first floor under the feet, no deeper than the view ever leads a fall. Looked up, never changed.
            int nx;
            int ny;
            world.Nav.NodeOfFoot(m.X, m.Y, out nx, out ny);
            int rows = (int)Math.Ceiling(FollowCamera.FallWindow(followIn.ViewHeight, b.maxFallSpeed) / WorldConstants.NavCellMeters) + 1;
            for (int d = 0; d <= rows; d++)
            {
                int row = ny - d;
                if (world.Nav.HasFloor(nx, row) || !world.Nav.Fits(nx, row - 1))
                {
                    followIn.HasLanding = true;
                    followIn.LandingY = row * WorldConstants.NavCellMeters;
                    return;
                }
            }
        }

        public void Apply()
        {
            float shown = ShownPixelsPerCell;
            Cam.orthographicSize = ViewSize.Height / (2f * shown * WorldConstants.PixelsPerUnit);
            double viewX = FocusX;
            double viewY = FocusY;
            if (zoomEasing)
            {
                // On the way to the new level the view is offset so the ground under the pointer does not slide.
                double slip = (1.0 / PixelsPerCell - 1.0 / shown) / WorldConstants.PixelsPerUnit;
                viewX += zoomAnchorX * slip;
                viewY += zoomAnchorY * slip;
            }
            if (origin.NeedsRebase(FocusX, FocusY))
            {
                origin.RebaseTo(FocusX, FocusY);
            }
            // The render view settles the pixel-exact render camera; FocusX/Y stay the smooth logical camera.
            int tracked = TrackedAgentId;
            double tx = 0;
            double ty = 0;
            if (tracked >= 0)
            {
                RenderView.RootOf(world.Player, world, out tx, out ty);
            }
            Cam.transform.position = RenderView.Resolve(Time.frameCount, origin, viewX, viewY, shown, ViewSize.Width, ViewSize.Height, tracked, tx, ty);
        }
    }
}
