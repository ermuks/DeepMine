using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>What a place answers to "may this worker be put here" (storyboard S3: cheapest reason first).</summary>
    public enum DeployVerdict : byte
    {
        Valid = 0,
        /// <summary>Everything cheap passed; the way back is still being searched (S3b 1: grey, at most 0.1 s).</summary>
        Pending = 1,
        Terrain = 2,
        Unexplored = 3,
        Level = 4,
        NoReturn = 5,
        /// <summary>Open air with no floor near below, or nobody to place.</summary>
        Air = 7
    }

    /// <summary>What the player has seen of the rock (the terrain view's darkness); null in tests = everything seen.</summary>
    public interface IDeployReveal
    {
        bool IsRevealed(long cellX, long cellY);
    }

    public enum DeployGesture : byte
    {
        Undecided = 0,
        Deploy = 1,
        Scroll = 2
    }

    public enum DeployRelease : byte
    {
        Cancel = 0,
        Drop = 1
    }

    /// <summary>
    /// The rules of a crew drop, without any UI (EditMode tests drive this directly). One worker at a time: a hover asks
    /// once per new node, cheapest check first (ground, seen, level), and the way back to a sale point is one
    /// bounded route search - in the background while hovering, at once when the button comes up.
    /// </summary>
    public sealed class DeployRules
    {
        /// <summary>Route nodes a hover may spend on "is there a way back" (S3b budget table).</summary>
        public const int HoverReturnNodes = 4096;
        /// <summary>... and the one synchronous check at the drop.</summary>
        public const int DropReturnNodes = 16384;
        /// <summary>Nav rows looked up when the pointer is just inside the floor, and down when it is just above it.</summary>
        public const int SnapUp = 3;
        public const int SnapDown = 20;
        /// <summary>A new background search at most this often (10 Hz).</summary>
        public const double HoverInterval = 0.1;
        /// <summary>A background search not answered by then (paused game) is run at once.</summary>
        public const double HoverPatience = 0.25;
        private PathQuery pending;
        private long pendingKey = long.MinValue;
        private int pendingVersion;
        private double pendingAt;
        private double lastSubmitAt = double.NegativeInfinity;
        private long cacheKey = long.MinValue;
        private int cacheVersion;
        private DeployVerdict cacheVerdict;
        private int resolveNx;
        private int resolveNy;
        /// <summary>The node the worker would stand on (set whenever the ground checks passed).</summary>
        public int Nx;
        public int Ny;
        /// <summary>Level the stratum asks for (set with DeployVerdict.Level).</summary>
        public int NeedLevel;
        /// <summary>Route searches started for the way back (tests: one per new node, none while the answer is known).</summary>
        public long ReturnSearches;

        /// <summary>6 px before anything is decided; then the larger axis says which gesture it is (S3 rules).</summary>
        public static DeployGesture Classify(Vector2 delta, float threshold)
        {
            if (delta.sqrMagnitude < threshold * threshold)
            { return DeployGesture.Undecided; }
            return Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? DeployGesture.Deploy : DeployGesture.Scroll;
        }

        /// <summary>
        /// The button came up (or Esc / right click): only a release in the world, off the origin strip, after the sheet
        /// was left, on a valid place, is a drop. Everything else changes nothing.
        /// </summary>
        public static DeployRelease Release(bool leftSheet, bool onOriginStrip, bool cancelKey, DeployVerdict verdict)
        {
            return leftSheet && !onOriginStrip && !cancelKey && verdict == DeployVerdict.Valid ? DeployRelease.Drop : DeployRelease.Cancel;
        }

        /// <summary>Ground, seen, level: O(1) each, no route search. Sets Nx/Ny when the worker could stand there.</summary>
        public DeployVerdict Ground(GameWorld w, WorkerAgent a, double x, double y, IDeployReveal reveal)
        {
            if (a == null || a.Dismissed || a.Dismissing || double.IsNaN(x) || double.IsNaN(y))
            { return DeployVerdict.Air; }
            long cx = (long)Math.Floor(x * WorldConstants.CellsPerMeter);
            long cy = (long)Math.Floor(y * WorldConstants.CellsPerMeter);
            // Sky chunks are never made, so above ground the rock just under the surface is asked instead.
            TerrainChunk chunk = w.Terrain.GetChunkOrNull(ChunkCoord.FromCell(cx, cy < 0 ? cy : -1));
            if (chunk == null || !chunk.Loaded)
            {
                // Off the part of the mine that exists: nothing is asked of ground that was never made (and none is made for a hover).
                return DeployVerdict.Unexplored;
            }
            int nx;
            int ny;
            w.Nav.NodeOfFoot(x, y, out nx, out ny);
            if (!w.Nav.Fits(nx, ny))
            {
                bool found = false;
                for (int u = 1; u <= SnapUp && !found; u++)
                {
                    if (w.Nav.Fits(nx, ny + u))
                    {
                        ny += u;
                        found = true;
                    }
                }
                if (!found)
                { return reveal != null && w.Terrain.IsSolid(cx, cy) && !reveal.IsRevealed(cx, cy) ? DeployVerdict.Unexplored : DeployVerdict.Terrain; }
            }
            if (!w.Nav.IsValidNode(nx, ny))
            {
                bool found = false;
                for (int d = 1; d <= SnapDown && !found; d++)
                {
                    NavFlags f = w.Nav.Flags(nx, ny - d);
                    if ((f & NavFlags.Fit) == 0)
                    { break; }
                    if ((f & NavFlags.Support) != 0)
                    {
                        ny -= d;
                        found = true;
                    }
                }
                if (!found)
                { return DeployVerdict.Air; }
            }
            WorldPoint foot = w.Nav.FootOf(nx, ny);
            long fx = (long)Math.Floor(foot.x * WorldConstants.CellsPerMeter);
            long fy = (long)Math.Floor(foot.y * WorldConstants.CellsPerMeter) - 1;
            byte tier = w.Progression.StratumTier(fx, fy);
            if (tier != ProgressionRules.NeverTier && tier > a.Tier)
            {
                NeedLevel = w.Progression.Rules.RequiredLevelOfTier(tier);
                return DeployVerdict.Level;
            }
            Nx = nx;
            Ny = ny;
            return DeployVerdict.Valid;
        }

        private static long KeyOf(WorkerAgent a, int nx, int ny)
        {
            return DMath.PackXY(nx, ny) ^ ((long)a.Id << 48);
        }

        private static int VersionOf(GameWorld w)
        {
            return w.Nav.Version;
        }

        private PathQuery ReturnQuery(GameWorld w, WorkerAgent a, int nx, int ny, int maxNodes)
        {
            PathQuery q = w.NewSalePointQuery(a, null, 3);
            q.StartNx = nx;
            q.StartNy = ny;
            q.MaxNodes = maxNodes;
            ReturnSearches++;
            return q;
        }

        private DeployVerdict ReturnAnswer(GameWorld w, WorkerAgent a, int nx, int ny, int maxNodes)
        {
            WorldPoint foot = w.Nav.FootOf(nx, ny);
            if (w.Facilities.SalePointAtFoot(foot.x, foot.y) != null)
            { return DeployVerdict.Valid; }
            PathQuery q = ReturnQuery(w, a, nx, ny, maxNodes);
            w.Paths.RunImmediate(q);
            return Answer(q);
        }

        /// <summary>
        /// A search that ran out of its node budget found nothing out: that is Pending ("not known"), never "no way back".
        /// Only a search that looked at everything it could reach and found no sale point says NoReturn.
        /// </summary>
        public static DeployVerdict Answer(PathQuery q)
        {
            if (q.Status == QueryStatus.Succeeded)
            { return DeployVerdict.Valid; }
            bool cut = q.Expanded >= q.MaxNodes || q.FailReason == "search_limit";
            return cut ? DeployVerdict.Pending : DeployVerdict.NoReturn;
        }

        /// <summary>
        /// While the worker is held over the world. now: real seconds. The answer for a node is kept until the ground
        /// changes; a new node starts one background search (10 Hz at most) and reads Pending until it ends, and
        /// stays Pending when that search was cut at its budget.
        /// </summary>
        public DeployVerdict Hover(GameWorld w, WorkerAgent a, double x, double y, IDeployReveal reveal, double now)
        {
            DeployVerdict v = Ground(w, a, x, y, reveal);
            if (v != DeployVerdict.Valid)
            { return v; }
            long key = KeyOf(a, Nx, Ny);
            int version = VersionOf(w);
            if (key == cacheKey && version == cacheVersion)
            { return cacheVerdict; }
            if (pending != null && (pendingKey != key || pendingVersion != version))
            {
                Cancel();
            }
            if (pending == null)
            {
                WorldPoint foot = w.Nav.FootOf(Nx, Ny);
                if (w.Facilities.SalePointAtFoot(foot.x, foot.y) != null)
                {
                    Keep(key, version, DeployVerdict.Valid);
                    return DeployVerdict.Valid;
                }
                if (now - lastSubmitAt < HoverInterval)
                { return DeployVerdict.Pending; }
                lastSubmitAt = now;
                pending = ReturnQuery(w, a, Nx, Ny, HoverReturnNodes);
                pendingKey = key;
                pendingVersion = version;
                pendingAt = now;
                w.Paths.Submit(pending);
            }
            if (!pending.IsDone)
            {
                if (now - pendingAt < HoverPatience)
                { return DeployVerdict.Pending; }
                // Nobody runs the searches (the game is paused): this one is answered here.
                Cancel();
                Keep(key, version, ReturnAnswer(w, a, Nx, Ny, HoverReturnNodes));
                return cacheVerdict;
            }
            // Cut at the hover's budget: the place stays grey and the drop's own, larger search decides (S3b 2).
            DeployVerdict answer = Answer(pending);
            pending = null;
            Keep(key, version, answer);
            return answer;
        }

        private void Keep(long key, int version, DeployVerdict answer)
        {
            cacheKey = key;
            cacheVersion = version;
            cacheVerdict = answer;
        }

        /// <summary>
        /// The drop: every check again, now (the ground may have changed under the drag), then the move. Valid = the
        /// worker stands there; any other answer = nothing changed. Pending: the way back was not found within the
        /// drop's budget and not ruled out either (measured in director-built mines: 12-06, WL3DropSearchTests) - the
        /// caller lets the worker's own search decide over the next frames (BeginResolve, Resolve).
        /// </summary>
        public DeployVerdict Drop(GameWorld w, WorkerAgent a, double x, double y, IDeployReveal reveal)
        {
            Cancel();
            cacheKey = long.MinValue;
            DeployVerdict v = Ground(w, a, x, y, reveal);
            if (v != DeployVerdict.Valid)
            { return v; }
            DeployVerdict back = ReturnAnswer(w, a, Nx, Ny, DropReturnNodes);
            if (back != DeployVerdict.Valid)
            { return back; }
            return Place(w, a);
        }

        private DeployVerdict Place(GameWorld w, WorkerAgent a)
        {
            if (!w.Crew.TeleportTo(a, Nx, Ny))
            { return DeployVerdict.Air; }
            w.NoteIntervention(InterventionKind.Order);
            return DeployVerdict.Valid;
        }

        /// <summary>
        /// After Drop said Pending: the search the worker himself would run from that node, with his own budget, queued
        /// like any worker's (no long search inside the frame of the release). now: real seconds.
        /// </summary>
        public void BeginResolve(GameWorld w, WorkerAgent a, double now)
        {
            Cancel();
            resolveNx = Nx;
            resolveNy = Ny;
            pending = ResolveQuery(w, a);
            pendingAt = now;
            w.Paths.Submit(pending);
        }

        private PathQuery ResolveQuery(GameWorld w, WorkerAgent a)
        {
            PathQuery q = w.NewSalePointQuery(a, null, 3);
            q.StartNx = resolveNx;
            q.StartNy = resolveNy;
            ReturnSearches++;
            return q;
        }

        /// <summary>
        /// Every frame after BeginResolve. Pending: still searching. Valid: the worker stands there now. NoReturn: his
        /// own search found no way to a sale point (or gave up), nothing changed. A search nobody runs (paused game) is
        /// run here once the patience is over.
        /// </summary>
        public DeployVerdict Resolve(GameWorld w, WorkerAgent a, double now)
        {
            if (pending == null)
            { return DeployVerdict.NoReturn; }
            PathQuery q = pending;
            if (!q.IsDone)
            {
                if (now - pendingAt < HoverPatience)
                { return DeployVerdict.Pending; }
                Cancel();
                q = ResolveQuery(w, a);
                w.Paths.RunImmediate(q);
            }
            pending = null;
            pendingKey = long.MinValue;
            if (q.Status != QueryStatus.Succeeded)
            { return DeployVerdict.NoReturn; }
            // The ground may have changed while the search ran: the node must still be one to stand on.
            if (a == null || a.Dismissed || a.Dismissing || !w.Nav.IsValidNode(resolveNx, resolveNy))
            { return DeployVerdict.Air; }
            Nx = resolveNx;
            Ny = resolveNy;
            return Place(w, a);
        }

        /// <summary>The drag ended or moved on: a search still running is given up.</summary>
        public void Cancel()
        {
            if (pending != null)
            {
                pending.Cancel();
                pending = null;
            }
            pendingKey = long.MinValue;
        }
    }

    /// <summary>
    /// A crew row dragged into the world puts that worker there at once (storyboard S3, S3b). The row starts it; from then
    /// on this reads the pointer itself every frame (so it needs no hook in the world pointer code): on the sheet a
    /// portrait follows the pointer; past the sheet's edge the sheet fades to 20 % and takes no clicks, the row's place
    /// stays as an opaque strip (the one place to put the worker back), and the worker's sprite stands at true scale where
    /// he would land, with a ground line and one mark beside the pointer: a check, or a barred circle and one reason.
    /// Esc (through the HUD's Esc order), right click, the strip or a release on the sheet cancel. Disabled (no Update)
    /// while nothing is dragged.
    /// </summary>
    public sealed class DragDeploy : MonoBehaviour, IDeployReveal
    {
        public const float StartPixels = 6f;
        private const float FadeTime = 0.12f;
        private const float ReturnTime = 0.12f;
        private const float HoldAfterDrop = 0.6f;
        private const float RestoreTime = 0.16f;
        private const float RestoreMove = 32f;
        private const float RingTime = 0.3f;
        private const double RingMeters = 0.6;
        private const float MarkOffset = 42f;
        private const float MarkRadius = 15f;
        private const float ChipOffset = 82f;
        private const float EdgeMargin = 16f;
        private const float FlipBack = 40f;
        private const float RefusedTime = 0.3f;
        private const float TipDwell = 0.5f;
        private const float ChipHeight = 32f;
        private const float GlyphSize = 24f;
        /// <summary>The rail's left edge from the right of the screen (S3: marks flip before they go under it).</summary>
        private const float RailWidth = 92f;

        private enum Phase
        {
            None,
            Sheet,
            World,
            Refused,
            Returning,
            Dropped,
            /// <summary>Released on a place whose way back the drop's search did not settle: grey until the worker's own search has.</summary>
            Judging
        }

        /// <summary>The "reduce motion" setting: no slides, no ring growth, fades at once.</summary>
        public static bool ReduceMotion
        {
            get { return DeviceSettings.ReduceMotion; }
        }
        /// <summary>A worker is being dragged: the world pointer, the camera's tracking and the list's order hold still.</summary>
        public static bool Active;

        private IGameUiHost host;
        private HudController hud;
        private GameWorld w;
        private Localization loc;
        private DeepMineCatalog cat;
        private TerrainRenderer terrainView;
        private readonly DeployRules rules = new DeployRules();
        private InputAction leftAction;
        private InputAction rightAction;
        private InputAction wheelAction;
        private RectTransform layer;
        private Image catcher;
        private RectTransform strip;
        private Image stripLine;
        private MinerPortrait stripFace;
        private Image stripDisc;
        private RectTransform uiGhost;
        private Image uiGhostDisc;
        private MinerPortrait uiGhostFace;
        private RectTransform worldGhost;
        private Image worldGhostImage;
        private Image pendingFrame;
        private RectTransform ground;
        private Image groundImage;
        private RectTransform mark;
        private Image markDisc;
        private Image markIcon;
        private RectTransform chip;
        private Image chipIcon;
        private Image chipIcon2;
        private Text chipText;
        private RectTransform ring;
        private Image ringImage;
        private Sprite rockGlyph;
        private readonly Sprite[] bodies = new Sprite[8];
        private readonly Sprite[] tierOres = new Sprite[16];
        private Phase phase;
        private WorkerAgent agent;
        private Rect stripRect;
        private Vector2 portraitAt;
        private bool leftSheet;
        private bool prevFollowing;
        private DeployVerdict shown = (DeployVerdict)255;
        private int shownLevel;
        private bool shownTip;
        private float verdictSince;
        private int side = 1;
        private float flipX;
        private float phaseAt;
        private Vector2 returnFrom;
        private Vector2 dropPointer;
        private double dropX;
        private double dropY;
        private bool sheetFaded;
        private int stripSolid = -1;

        /// <summary>A drag, its way back or the moment after a drop is on screen: the list keeps its order and place.</summary>
        public bool Busy
        {
            get { return phase != Phase.None; }
        }

        /// <summary>Worker put down by the last drop (tests, the capture run); null after a cancel.</summary>
        public WorkerAgent LastDropped { get; private set; }

        public long Drops { get; private set; }

        public long Cancels { get; private set; }

        public static DragDeploy Create(IGameUiHost h, HudController owner)
        {
            RectTransform rt = UiKit.Rect("DragDeploy", owner.DeployLayer);
            UiKit.Stretch(rt, 0, 0, 0, 0);
            DragDeploy d = rt.gameObject.AddComponent<DragDeploy>();
            d.Build(h, owner, rt);
            return d;
        }

        private void Build(IGameUiHost h, HudController owner, RectTransform root)
        {
            host = h;
            hud = owner;
            w = h.World;
            loc = w.Defs.Loc;
            cat = h.Catalog;
            GameBootstrap boot = h as GameBootstrap;
            terrainView = boot != null ? boot.TerrainView : null;
            layer = root;
            // Esc comes through the HUD's one Esc order (EscRouter): a drag is ended before anything behind it is closed.
            owner.DragActive = Dragging;
            owner.CancelDrag = CancelNow;
            // Value actions read the button as it is from the first frame; they stay on (three bindings, no callbacks).
            leftAction = new InputAction("DeployLeft", InputActionType.Value, "<Mouse>/leftButton");
            rightAction = new InputAction("DeployRight", InputActionType.Value, "<Mouse>/rightButton");
            wheelAction = new InputAction("DeployWheel", InputActionType.PassThrough, "<Mouse>/scroll");
            leftAction.Enable();
            rightAction.Enable();
            wheelAction.Enable();
            // Takes every click and hover while the worker is over the world: the tools under the pointer stay quiet.
            catcher = UiKit.Flat("Catcher", root, Theme.Clear);
            UiKit.Stretch(catcher.rectTransform, 0, 0, 0, 0);
            catcher.raycastTarget = true;
            strip = UiKit.Rect("Origin", root);
            Corner(strip);
            Image stripBg = UiKit.Round4("Bg", strip, Theme.SheetBody);
            stripBg.raycastTarget = false;
            UiKit.Stretch(stripBg.rectTransform, 0, 0, 0, 0);
            stripLine = UiKit.Flat("Line", strip, Theme.Low);
            stripLine.sprite = UiKit.R8Line;
            stripLine.type = Image.Type.Sliced;
            stripLine.raycastTarget = false;
            UiKit.Stretch(stripLine.rectTransform, 0, 0, 0, 0);
            stripDisc = Disc(strip, out stripFace);
            uiGhost = UiKit.Rect("Held", root);
            Corner(uiGhost);
            uiGhost.sizeDelta = new Vector2(32f, 32f);
            uiGhost.pivot = new Vector2(0.5f, 0.5f);
            uiGhostDisc = Disc(uiGhost, out uiGhostFace);
            UiKit.Stretch(uiGhostDisc.rectTransform, 0, 0, 0, 0);
            pendingFrame = UiKit.Flat("Judging", root, Theme.Low);
            pendingFrame.sprite = UiKit.R8Line;
            pendingFrame.type = Image.Type.Sliced;
            pendingFrame.raycastTarget = false;
            Corner(pendingFrame.rectTransform);
            pendingFrame.rectTransform.pivot = new Vector2(0.5f, 0f);
            worldGhostImage = UiKit.Flat("Body", root, Color.white);
            worldGhostImage.raycastTarget = false;
            worldGhostImage.preserveAspect = true;
            worldGhost = worldGhostImage.rectTransform;
            Corner(worldGhost);
            worldGhost.pivot = new Vector2(0.5f, 0f);
            groundImage = UiKit.Flat("Ground", root, Theme.Positive);
            groundImage.raycastTarget = false;
            ground = groundImage.rectTransform;
            Corner(ground);
            ground.pivot = new Vector2(0.5f, 0.5f);
            ringImage = UiKit.Flat("Arrived", root, Theme.Bone);
            ringImage.sprite = cat.Sprite("UIComponents/Ring40.png");
            ringImage.raycastTarget = false;
            ring = ringImage.rectTransform;
            Corner(ring);
            ring.pivot = new Vector2(0.5f, 0.5f);
            mark = UiKit.Rect("Mark", root);
            Corner(mark);
            mark.pivot = new Vector2(0.5f, 0.5f);
            mark.sizeDelta = new Vector2(MarkRadius * 2f, MarkRadius * 2f);
            markDisc = UiKit.Flat("Disc", mark, Theme.Positive);
            markDisc.sprite = UiKit.CircleSprite;
            markDisc.raycastTarget = false;
            UiKit.Stretch(markDisc.rectTransform, 0, 0, 0, 0);
            markIcon = UiKit.Icon(mark, UiKit.Ic("check"), Theme.IconInline, Theme.Ink900Solid);
            UiKit.Place(markIcon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Theme.IconInline, Theme.IconInline));
            chip = UiKit.Rect("Reason", root);
            Corner(chip);
            Image chipBg = UiKit.Round4("Bg", chip, Theme.Ink900Solid);
            chipBg.raycastTarget = false;
            UiKit.Stretch(chipBg.rectTransform, 0, 0, 0, 0);
            chipIcon = UiKit.Icon(chip, null, GlyphSize, Theme.Bone);
            chipIcon2 = UiKit.Icon(chip, null, GlyphSize, Color.white);
            chipText = UiKit.Lift(UiKit.Bold(chip, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft));
            chipText.horizontalOverflow = HorizontalWrapMode.Overflow;
            chipText.raycastTarget = false;
            MaterialDatabase mats = w.Defs.Materials;
            for (int i = 1; i < mats.ById.Length; i++)
            {
                MaterialDef m = mats.ById[i];
                if (m == null)
                { continue; }
                if (rockGlyph == null && m.Key == "Stone" && m.TexturePaths != null && m.TexturePaths.Length > 0)
                {
                    // A piece of the rock itself, not an ore icon (Q-L4): "inside rock", not "this ore".
                    rockGlyph = cat.Sprite(m.TexturePaths[0]);
                }
                int tier = w.Defs.Progression.TierOf(m.Id);
                if (tier >= 1 && tier < tierOres.Length && tierOres[tier] == null && !string.IsNullOrEmpty(m.IconPath))
                {
                    tierOres[tier] = cat.Sprite(m.IconPath);
                }
            }
            HideAll();
            enabled = false;
        }

        private static void Corner(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
        }

        private static Image Disc(RectTransform parent, out MinerPortrait face)
        {
            Image disc = UiKit.Flat("Disc", parent, Theme.Ink700);
            disc.sprite = UiKit.CircleSprite;
            disc.raycastTarget = false;
            face = MinerPortrait.Badge(disc.transform, 32f);
            return disc;
        }

        private void OnDestroy()
        {
            if (phase != Phase.None)
            {
                Active = false;
                // The HUD was rebuilt under the drag (quick load, language): the view is given back (code review L3).
                CameraController cam = host != null ? host.CameraCtl : null;
                if (leftSheet && cam != null)
                {
                    cam.ExternalDrag = false;
                    // Only if nobody set it since: a load that chose to follow keeps its choice.
                    if (!cam.Following)
                    {
                        cam.Following = prevFollowing;
                    }
                }
            }
            if (leftAction != null)
            {
                leftAction.Dispose();
                rightAction.Dispose();
                wheelAction.Dispose();
            }
        }

        public bool IsRevealed(long cellX, long cellY)
        {
            return terrainView == null || terrainView.IsRevealed(cellX, cellY);
        }

        private float Scale
        {
            get { return ViewSize.Width / Mathf.Max(1f, hud.LogicalSize.x); }
        }

        /// <summary>A rect of the interface in this layer's units from the bottom left (what the pointer is compared with).</summary>
        public Rect CanvasRect(RectTransform rt)
        {
            Vector3[] c = corners;
            rt.GetWorldCorners(c);
            Vector2 min = layer.rect.min;
            Vector3 a = layer.InverseTransformPoint(c[0]);
            Vector3 b = layer.InverseTransformPoint(c[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x) - min.x, Mathf.Min(a.y, b.y) - min.y, Mathf.Max(a.x, b.x) - min.x, Mathf.Max(a.y, b.y) - min.y);
        }

        private readonly Vector3[] corners = new Vector3[4];

        /// <summary>
        /// The row said: this worker is being dragged sideways. row: the row's rect, portrait: its portrait's rect (both
        /// stay where they are for the whole drag: the list is held still by its owner).
        /// </summary>
        public bool Begin(WorkerAgent a, RectTransform row, RectTransform portrait, Sprite face, Color discColor)
        {
            if (phase == Phase.Dropped)
            {
                Finish();
            }
            if (phase != Phase.None || a == null || a.Dismissed || a.Dismissing)
            { return false; }
            agent = a;
            stripRect = CanvasRect(row);
            Rect pr = CanvasRect(portrait);
            portraitAt = pr.center;
            strip.anchoredPosition = stripRect.min;
            strip.sizeDelta = stripRect.size;
            stripDisc.rectTransform.anchorMin = Vector2.zero;
            stripDisc.rectTransform.anchorMax = Vector2.zero;
            stripDisc.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            stripDisc.rectTransform.anchoredPosition = portraitAt - stripRect.min;
            stripDisc.rectTransform.sizeDelta = pr.size;
            stripFace.Show(a.Variant);
            stripDisc.color = discColor;
            uiGhostFace.Show(a.Variant);
            uiGhostDisc.color = discColor;
            int v = Mathf.Clamp(a.Variant, 0, bodies.Length - 1);
            if (bodies[v] == null)
            {
                bodies[v] = MinerPortrait.Standing(v);
            }
            worldGhostImage.sprite = bodies[v] != null ? bodies[v] : face;
            leftSheet = false;
            LastDropped = null;
            shown = (DeployVerdict)255;
            side = 1;
            stripSolid = -1;
            phase = Phase.Sheet;
            Active = true;
            enabled = true;
            uiGhost.gameObject.SetActive(true);
            InputProbe.Log("deploy_begin " + a.Id);
            Update();
            return true;
        }

        private void HideAll()
        {
            catcher.gameObject.SetActive(false);
            strip.gameObject.SetActive(false);
            uiGhost.gameObject.SetActive(false);
            HideWorld();
            ring.gameObject.SetActive(false);
        }

        private void HideWorld()
        {
            worldGhost.gameObject.SetActive(false);
            pendingFrame.gameObject.SetActive(false);
            ground.gameObject.SetActive(false);
            mark.gameObject.SetActive(false);
            chip.gameObject.SetActive(false);
        }

        private void FadeSheet(bool on, float seconds)
        {
            if (sheetFaded == on)
            { return; }
            sheetFaded = on;
            hud.Panels.DeployFade(on, ReduceMotion ? 0f : seconds);
        }

        private void EnterWorld()
        {
            leftSheet = true;
            phase = Phase.World;
            FadeSheet(true, FadeTime);
            catcher.gameObject.SetActive(true);
            strip.gameObject.SetActive(true);
            CameraController cam = host.CameraCtl;
            prevFollowing = cam.Following;
            // The view holds still under the drag: no tracking, no edge scrolling; the wheel still zooms (to reach a
            // place that is off screen, zoom out).
            cam.Following = false;
        }

        private void ReleaseCamera()
        {
            if (!leftSheet)
            { return; }
            CameraController cam = host.CameraCtl;
            cam.ExternalDrag = false;
            cam.Following = prevFollowing;
        }

        private void Update()
        {
            if (phase == Phase.None)
            {
                enabled = false;
                return;
            }
            float now = UiTime.Now;
            Vector2 screen = host.PointerScreen;
            Vector2 p = screen / Scale;
            if (phase == Phase.Sheet || phase == Phase.World || phase == Phase.Refused || phase == Phase.Judging)
            {
                if (hud.Panels.Open != PanelId.Crew || agent.Dismissed || agent.Dismissing || host.MenuOpen || hud.Front.SystemOpen)
                {
                    // The sheet went (a hotkey), the system panel came (F10) or the worker left: nothing to put back anywhere.
                    Cancels++;
                    InputProbe.Log("deploy_cancel " + agent.Id + " closed");
                    ReleaseCamera();
                    Finish();
                    return;
                }
                if (focusLost || FocusGone)
                {
                    // The window lost the keyboard and mouse: the devices read as released, which must not be a drop (M3).
                    focusLost = false;
                    BeginReturn(p, now);
                    return;
                }
            }
            focusLost = false;
            switch (phase)
            {
                case Phase.Sheet:
                    TickSheet(p);
                    break;
                case Phase.World:
                    TickWorld(screen, p, now);
                    break;
                case Phase.Refused:
                    if (now - phaseAt >= RefusedTime)
                    {
                        BeginReturn(dropPointer, now);
                    }
                    break;
                case Phase.Judging:
                    TickJudging(now);
                    break;
                case Phase.Returning:
                    TickReturn(now);
                    break;
                case Phase.Dropped:
                    TickDropped(p, now);
                    break;
            }
        }

        private bool focusLost;

        /// <summary>The game is not the focused window and the devices are reset for it (not so in a windowless capture run).</summary>
        private static bool FocusGone
        {
            get { return !Application.isFocused && !Application.isBatchMode && InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus; }
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus)
            {
                NoteFocusLost();
            }
        }

        /// <summary>Focus went while a worker was held: the next frame puts him back instead of reading a release (tests call this).</summary>
        public void NoteFocusLost()
        {
            if (Dragging())
            {
                focusLost = true;
            }
        }

        private bool CancelPressed
        {
            get { return rightAction.WasPressedThisFrame(); }
        }

        private bool Dragging()
        {
            return phase == Phase.Sheet || phase == Phase.World || phase == Phase.Refused || phase == Phase.Judging;
        }

        /// <summary>Esc: the worker goes back to his row and nothing has changed. False when nothing was being dragged.</summary>
        private bool CancelNow()
        {
            if (!Dragging())
            { return false; }
            BeginReturn(host.PointerScreen / Scale, UiTime.Now);
            return true;
        }

        private bool Held
        {
            get { return leftAction.ReadValue<float>() > 0.5f; }
        }

        private void TickSheet(Vector2 p)
        {
            uiGhost.anchoredPosition = p;
            if (CancelPressed || !Held)
            {
                BeginReturn(p, UiTime.Now);
                return;
            }
            if (!hud.Panels.DeploySheetRect(this).Contains(p))
            {
                EnterWorld();
            }
        }

        private void TickWorld(Vector2 screen, Vector2 p, float now)
        {
            CameraController cam = host.CameraCtl;
            cam.ExternalDrag = true;
            Zoom(cam, screen);
            bool cancel = CancelPressed;
            bool held = Held;
            bool onStrip = stripRect.Contains(p);
            int solid = onStrip ? 1 : 0;
            if (solid != stripSolid)
            {
                // Over its old place the strip's edge is solid and bright: "put back here".
                stripSolid = solid;
                stripLine.color = onStrip ? Theme.Bone : Theme.Low;
            }
            DeployVerdict verdict = DeployVerdict.Air;
            WorldPoint at = cam.ScreenToWorld(screen);
            if (onStrip)
            {
                HideWorld();
                shown = (DeployVerdict)255;
                uiGhost.gameObject.SetActive(true);
                uiGhost.anchoredPosition = p;
            }
            else
            {
                uiGhost.gameObject.SetActive(false);
                verdict = rules.Hover(w, agent, at.x, at.y, this, Time.realtimeSinceStartupAsDouble);
                ShowWorld(verdict, p, now);
            }
            if (!cancel && held)
            { return; }
            // The way back is the drop's to say: a hover that does not know it, or that said "none", is judged again below.
            bool dropDecides = verdict == DeployVerdict.Pending || verdict == DeployVerdict.NoReturn;
            if (DeployRules.Release(true, onStrip, cancel, dropDecides ? DeployVerdict.Valid : verdict) == DeployRelease.Cancel)
            {
                BeginReturn(p, now);
                return;
            }
            // Judged again at the instant of the drop (the ground may have changed under the drag, S3b 2).
            DeployVerdict final = rules.Drop(w, agent, at.x, at.y, this);
            if (final == DeployVerdict.Pending)
            {
                // Not known within the drop's budget: he stays grey over the place while his own search runs (frames, not this one).
                rules.BeginResolve(w, agent, Time.realtimeSinceStartupAsDouble);
                ShowWorld(final, p, now);
                dropPointer = p;
                phase = Phase.Judging;
                phaseAt = now;
                InputProbe.Log("deploy_judging " + agent.Id);
                return;
            }
            if (final != DeployVerdict.Valid)
            {
                Refuse(final, p, now);
                return;
            }
            Land(p, now);
        }

        private void Refuse(DeployVerdict final, Vector2 p, float now)
        {
            ShowWorld(final, p, now);
            dropPointer = p;
            phase = Phase.Refused;
            phaseAt = now;
            InputProbe.Log("deploy_refused " + agent.Id + " " + final);
        }

        /// <summary>The button is up and the answer is still open: right click cancels, the answer lands or refuses.</summary>
        private void TickJudging(float now)
        {
            if (CancelPressed)
            {
                BeginReturn(dropPointer, now);
                return;
            }
            DeployVerdict final = rules.Resolve(w, agent, Time.realtimeSinceStartupAsDouble);
            if (final == DeployVerdict.Pending)
            {
                ShowWorld(final, dropPointer, now);
                return;
            }
            if (final != DeployVerdict.Valid)
            {
                Refuse(final, dropPointer, now);
                return;
            }
            Land(dropPointer, now);
        }

        private void Land(Vector2 p, float now)
        {
            Drops++;
            FrontEnd.NoteWorkerPlaced();
            LastDropped = agent;
            dropX = agent.Motor.X;
            dropY = agent.Motor.Y;
            dropPointer = p;
            InputProbe.Log("deploy_drop " + agent.Id + " " + InputProbe.F(dropX) + " " + InputProbe.F(dropY));
            rules.Cancel();
            ReleaseCamera();
            Active = false;
            HideWorld();
            uiGhost.gameObject.SetActive(false);
            strip.gameObject.SetActive(false);
            catcher.gameObject.SetActive(false);
            ring.gameObject.SetActive(true);
            phase = Phase.Dropped;
            phaseAt = now;
            TickDropped(p, now);
        }

        /// <summary>The wheel zooms as it does over the world (the catcher counts as interface, so the camera does not see it).</summary>
        private void Zoom(CameraController cam, Vector2 screen)
        {
            Vector2 scroll = wheelAction.ReadValue<Vector2>();
            if (Mathf.Abs(scroll.y) < 0.01f)
            { return; }
            if (cam.ZoomStep(scroll.y > 0f ? -1 : 1, screen))
            {
                cam.Apply();
            }
        }

        /// <summary>The sprite where he would stand, the ground line, and one mark beside the pointer; texts only when the answer changed.</summary>
        private void ShowWorld(DeployVerdict v, Vector2 p, float now)
        {
            bool stands = v == DeployVerdict.Valid || v == DeployVerdict.Pending;
            double height = w.Defs.Balance.agentHeightMeters;
            Vector2 feet = p;
            float bodyHeight;
            if (stands)
            {
                WorldPoint foot = w.Nav.FootOf(rules.Nx, rules.Ny);
                feet = hud.DeployWorldToCanvas(foot.x, foot.y);
                bodyHeight = hud.DeployWorldToCanvas(foot.x, foot.y + height).y - feet.y;
                float line = hud.DeployWorldToCanvas(foot.x + RingMeters, foot.y).x - feet.x;
                ground.anchoredPosition = feet;
                ground.sizeDelta = new Vector2(Mathf.Max(8f, line), 3f);
            }
            else
            {
                WorldPoint at = host.CameraCtl.ScreenToWorld(host.PointerScreen);
                bodyHeight = hud.DeployWorldToCanvas(at.x, at.y + height).y - hud.DeployWorldToCanvas(at.x, at.y).y;
            }
            Sprite body = worldGhostImage.sprite;
            float aspect = body != null && body.rect.height > 0f ? body.rect.width / body.rect.height : 0.8f;
            worldGhost.anchoredPosition = feet;
            if (body != null && body == bodies[Mathf.Clamp(agent != null ? agent.Variant : 0, 0, bodies.Length - 1)])
            {
                // The standing figure's picture is larger than the body (feelers, tool, margin): its pivot is the feet and
                // the body is ArtHeightMeters of its pixels tall.
                float perPixel = bodyHeight / (BalanceData.ArtHeightMeters * body.pixelsPerUnit);
                worldGhost.pivot = new Vector2(body.pivot.x / body.rect.width, body.pivot.y / body.rect.height);
                worldGhost.sizeDelta = new Vector2(body.rect.width * perPixel, body.rect.height * perPixel);
            }
            else
            {
                worldGhost.pivot = new Vector2(0.5f, 0f);
                worldGhost.sizeDelta = new Vector2(bodyHeight * aspect, bodyHeight);
            }
            bool changed = v != shown || (v == DeployVerdict.Level && rules.NeedLevel != shownLevel);
            if (changed)
            {
                shown = v;
                shownLevel = rules.NeedLevel;
                shownTip = false;
                verdictSince = now;
                worldGhost.gameObject.SetActive(true);
                worldGhostImage.color = stands ? new Color(1f, 1f, 1f, 0.92f) : new Color(1f, 0.72f, 0.7f, 0.6f);
                ground.gameObject.SetActive(stands);
                groundImage.color = v == DeployVerdict.Valid ? Theme.Positive : Theme.Low;
                pendingFrame.gameObject.SetActive(v == DeployVerdict.Pending);
                mark.gameObject.SetActive(v != DeployVerdict.Pending);
                bool ok = v == DeployVerdict.Valid;
                markDisc.color = ok ? Theme.Positive : Theme.Ink900Solid;
                markIcon.sprite = UiKit.Ic(ok ? "check" : "reject");
                markIcon.color = ok ? Theme.Ink900Solid : Theme.Danger;
                FillChip(v, false);
            }
            else if (!shownTip && chip.gameObject.activeSelf && now - verdictSince >= TipDwell)
            {
                // Half a second on the same refusal: its words come out beside the glyph.
                shownTip = true;
                FillChip(v, true);
            }
            if (v == DeployVerdict.Pending)
            {
                pendingFrame.rectTransform.anchoredPosition = feet;
                pendingFrame.rectTransform.sizeDelta = new Vector2(bodyHeight * aspect + 8f, bodyHeight + 8f);
            }
            // Marks stay on one side of the pointer; they flip before the screen's end or the rail, and flip back only
            // once the pointer is 40 px further in (no flutter at the limit).
            float need = (chip.gameObject.activeSelf ? ChipOffset + chip.sizeDelta.x : MarkOffset + MarkRadius) + EdgeMargin;
            float limit = hud.LogicalSize.x - RailWidth;
            if (side > 0 && p.x + need > limit)
            {
                side = -1;
                flipX = p.x;
            }
            else if (side < 0 && p.x < flipX - FlipBack && p.x + need <= limit)
            {
                side = 1;
            }
            mark.anchoredPosition = new Vector2(p.x + side * MarkOffset, p.y);
            chip.pivot = new Vector2(side > 0 ? 0f : 1f, 0.5f);
            chip.anchoredPosition = new Vector2(p.x + side * ChipOffset, p.y);
        }

        /// <summary>One glyph for the reason; the level refusal also shows the ore and "Lv n". words: the sentence after the dwell.</summary>
        private void FillChip(DeployVerdict v, bool words)
        {
            Sprite glyph = null;
            Sprite second = null;
            string text = null;
            Color tint = Theme.Bone;
            switch (v)
            {
                case DeployVerdict.Terrain:
                    glyph = rockGlyph != null ? rockGlyph : UiKit.Ic("pickaxe");
                    tint = rockGlyph != null ? Color.white : Theme.Bone;
                    text = words ? Word("deploy.reason_terrain", "지형 안", "Inside rock") : null;
                    break;
                case DeployVerdict.Unexplored:
                    glyph = UiKit.Ic("eye_off");
                    text = words ? Word("deploy.reason_unexplored", "미탐사", "Unexplored") : null;
                    break;
                case DeployVerdict.Level:
                    glyph = UiKit.Ic("lock");
                    int tier = w.Defs.Progression.TierOfLevel(rules.NeedLevel);
                    second = tier >= 0 && tier < tierOres.Length ? tierOres[tier] : null;
                    string lv = rules.NeedLevel.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    text = words && loc.Has("deploy.reason_lv") ? loc.F("deploy.reason_lv", lv) : "Lv " + lv;
                    break;
                case DeployVerdict.NoReturn:
                    glyph = UiKit.Ic("walking");
                    text = words ? Word("deploy.reason_no_return", "돌아올 길 없음", "No way back") : null;
                    break;
            }
            bool on = glyph != null;
            if (chip.gameObject.activeSelf != on)
            {
                chip.gameObject.SetActive(on);
            }
            if (!on)
            { return; }
            float x = Theme.S8;
            chipIcon.sprite = glyph;
            chipIcon.color = tint;
            UiKit.Place(chipIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(GlyphSize, GlyphSize));
            x += GlyphSize;
            chipIcon2.gameObject.SetActive(second != null);
            if (second != null)
            {
                chipIcon2.sprite = second;
                UiKit.Place(chipIcon2.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x + Theme.S4, 0f), new Vector2(GlyphSize, GlyphSize));
                x += Theme.S4 + GlyphSize;
            }
            chipText.gameObject.SetActive(text != null);
            if (text != null)
            {
                chipText.text = text;
                float width = Mathf.Ceil(chipText.preferredWidth);
                UiKit.Place(chipText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x + 6f, 0f), new Vector2(width, ChipHeight));
                x += 6f + width;
            }
            chip.sizeDelta = new Vector2(x + Theme.S8, ChipHeight);
        }

        private string Word(string key, string ko, string en)
        {
            return loc.Has(key) ? loc.T(key) : (loc.IsKorean ? ko : en);
        }

        /// <summary>Back to the row: the held portrait goes home over 0.12 s (at once with reduced motion), then the sheet returns.</summary>
        private void BeginReturn(Vector2 from, float now)
        {
            Cancels++;
            InputProbe.Log("deploy_cancel " + (agent != null ? agent.Id : 0));
            rules.Cancel();
            ReleaseCamera();
            Active = false;
            HideWorld();
            catcher.gameObject.SetActive(false);
            returnFrom = from;
            uiGhost.gameObject.SetActive(true);
            uiGhost.anchoredPosition = from;
            phase = Phase.Returning;
            phaseAt = now;
            if (ReduceMotion)
            {
                Finish();
            }
        }

        private void TickReturn(float now)
        {
            float t = Mathf.Clamp01((now - phaseAt) / ReturnTime);
            float e = 1f - (1f - t) * (1f - t) * (1f - t);
            uiGhost.anchoredPosition = Vector2.LerpUnclamped(returnFrom, portraitAt, e);
            if (t >= 1f)
            {
                Finish();
            }
        }

        /// <summary>After a drop: a ring at the feet for 0.3 s; the sheet stays faded 0.6 s, or until the pointer moved 32 px.</summary>
        private void TickDropped(Vector2 p, float now)
        {
            float age = now - phaseAt;
            if (ring.gameObject.activeSelf)
            {
                if (age >= RingTime)
                {
                    ring.gameObject.SetActive(false);
                }
                else
                {
                    Vector2 feet = hud.DeployWorldToCanvas(dropX, dropY);
                    float width = hud.DeployWorldToCanvas(dropX + RingMeters, dropY).x - feet.x;
                    float t = ReduceMotion ? 1f : Mathf.Clamp01(age / RingTime);
                    float grow = 0.6f + 0.4f * (1f - (1f - t) * (1f - t));
                    ring.anchoredPosition = feet;
                    ring.sizeDelta = new Vector2(width * grow, width * grow * 0.45f);
                    ringImage.color = new Color(Theme.Bone.r, Theme.Bone.g, Theme.Bone.b, ReduceMotion ? 0.9f : 1f - t * 0.6f);
                }
            }
            if (age >= HoldAfterDrop || (p - dropPointer).sqrMagnitude >= RestoreMove * RestoreMove)
            {
                FadeSheet(false, RestoreTime);
            }
            if (!sheetFaded && !ring.gameObject.activeSelf)
            {
                Finish();
            }
        }

        private void Finish()
        {
            rules.Cancel();
            Active = false;
            phase = Phase.None;
            agent = null;
            HideAll();
            FadeSheet(false, RestoreTime);
            enabled = false;
        }
    }
}
