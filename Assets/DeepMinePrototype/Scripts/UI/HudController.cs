using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    public enum InteractionMode
    {
        Normal,
        BuildOutpost,
        Demolish
    }

    /// <summary>What the HUD needs from the scene bootstrap.</summary>
    public interface IGameUiHost
    {
        GameWorld World { get; }
        DeepMineCatalog Catalog { get; }
        CameraController CameraCtl { get; }
        InteractionMode Mode { get; }
        string ModeHint { get; }
        bool IsPaused { get; }
        bool BubblesEnabled { get; set; }
        bool HeadlampsEnabled { get; set; }
        float SpeedMultiplier { get; }
        void SetMode(InteractionMode mode);
        /// <summary>The bought instant return of my miner.</summary>
        void RecallPlayer();
        void JoinDispatch();
        void TogglePause();
        void SetSpeed(float multiplier);
        void SaveGame();
        void LoadGame();
        /// <summary>Saves the player keeps, each a file of its own beside the running slot.</summary>
        void KeepSave();
        void ListKeptSaves(System.Collections.Generic.List<SaveEntry> into);
        void LoadKeptSave(string slot);
        void DeleteKeptSave(string slot);
        void SetLanguage(Language language);
        void DevAddMoney(long cents);
        void DevSpawnWorkers(int count);
        void EmergencyReturnPlayer();
        /// <summary>The main screen is up: the mine is frozen behind it and takes no input.</summary>
        bool MenuOpen { get; }
        bool HasSave { get; }
        /// <summary>Saves, then shows the main screen.</summary>
        void OpenMainMenu();
        void CloseMainMenu();
        /// <summary>A new mine from the start (the old save is kept once as a copy).</summary>
        void RestartGame();
        void QuitGame();
        /// <summary>Current tutorial step, -1 when there is none.</summary>
        int TutorialStep { get; set; }
        void StartTutorial();
        void EndTutorial();
        string PerfSummary { get; }
        Vector2 PointerScreen { get; }
    }

    /// <summary>
    /// The always-visible layer: "quiet chips, one rail, one sheet". Readout chips top-left, one rail of icon buttons
    /// top-right, my miner's capsule bottom-left, the build tool's dock bottom-centre, the time dock bottom-right, and a
    /// thin frame along the screen edge in the colour of the tool in hand. Words live in the one shared tooltip.
    /// Each block is its own nested canvas, so a number that changes re-batches that block only.
    /// Files: this one (layers, tick, visibility), .Chips, .Rail, .Capsule, .Tools, .Messages, .Places (markers over the
    /// sale points and the upgrade station, the tutorial pulse), .Marks (the "나" plate), .Cues (tutorial steps and key
    /// notices shown in the world, the refused jump, the level-blocked face).
    /// </summary>
    public sealed partial class HudController : MonoBehaviour, ITipProvider, IWorldTipReader
    {
        public const float ReferenceWidth = 1920f;
        public const float ReferenceHeight = 1080f;
        /// <summary>Below this the UI stops shrinking with the window: text stays readable and panels use the space.</summary>
        public const float MinScale = 0.8f;
        /// <summary>The canvas never gets smaller than this in its own units, whatever the window size: every layout fits it.</summary>
        public const float MinLogicalWidth = 1600f;
        public const float MinLogicalHeight = 900f;
        /// <summary>Height of the chip row along the top edge: a window never starts above its lower edge.</summary>
        public const float ToolbarHeight = ChipHeight;
        private const float ChipHeight = 48f;
        private const float BubblesBelowPixelsPerCell = 0.75f;

        private IGameUiHost host;
        private GameWorld w;
        private Localization loc;
        private DeepMineCatalog cat;
        private Canvas canvas;
        private CanvasScaler scaler;
        private RectTransform root;
        private RectTransform worldLayer;
        private RectTransform chrome;
        private CanvasGroup chromeGroup;
        private RectTransform railLayer;
        private CanvasGroup railGroup;
        private RectTransform panelLayer;
        private RectTransform popLayer;
        private int lastScreenW;
        private int lastScreenH;
        private bool chromeVisible = true;
        private float slowTimer;
        private int slowCount;
        /// <summary>This frame ran the ten-a-second update (some per-frame checks fall back on it).</summary>
        private bool slowFrame;
        private Text perfText;
        private bool perfVisible;
        private UiKit.UiButton restoreButton;
        private RectTransform kitGallery;

        /// <summary>Main screen, restart question and tutorial card.</summary>
        public FrontEnd Front;
        public PanelManager Panels;
        /// <summary>What the open panels cover on the left and right, as last given to the camera.</summary>
        public readonly PanelOcclusion Occlusion = new PanelOcclusion();
        public PopupMenu Menu;
        public string HoverText;
        /// <summary>True while HoverText belongs to a UI control (a HoverTip), so the world must not clear or replace it.</summary>
        public bool UiHover;

        /// <summary>Where a HUD control is, for input checks (AutomationRunner.InputRun, InputProbeWriter). Null if unknown.</summary>
        public RectTransform ProbeRect(string id)
        {
            RectTransform rt = FindProbe(id);
            return rt != null && rt.gameObject.activeInHierarchy ? rt : null;
        }

        private RectTransform FindProbe(string id)
        {
            switch (id)
            {
                case "money":
                    return moneyChip;
                case "depth":
                    return depthChip.Rt;
                case "time":
                    return timeChip;
                case "upgrades":
                    return railButtons[RailUpgrades].Rt;
                case "build":
                    return railButtons[RailBuild].Rt;
                case "recruit":
                    return railButtons[RailRecruit].Rt;
                case "crew":
                    return railButtons[RailCrew].Rt;
                case "map":
                    return railButtons[RailMap].Rt;
                case "more":
                    return railButtons[RailMore].Rt;
                case "more_item0":
                    return Menu.RowRect(0);
                case "card":
                    return capsule;
                case "portrait":
                    return portraitButton.Rt;
                case "sell":
                    return sellButton.Rt;
                case "recall":
                    return recallButton.Rt;
                case "detail":
                    return detailButton.Rt;
                case "mode_cancel":
                    return IsBuildMode(host.Mode) ? modeCancelButton.Rt : null;
                case "queue_cancel":
                    return queueUp ? queueCancel.Rt : null;
                case "sys_motion":
                    return Front.SystemProbe(id);
                case "pause":
                    return pauseButton.Rt;
                case "speed":
                    return speedButton.Rt;
                case "kit_row0":
                case "kit_buy0":
                case "kit_buy1":
                    return kitGallery != null ? UiKitGallery.Probe(id) : null;
                default:
                    return Panels.ProbeRect(id);
            }
        }

        public bool PointerOverUi
        {
            get { return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(); }
        }

        public bool KeyboardCaptured
        {
            get
            {
                if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                { return false; }
                return EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null;
            }
        }

        /// <summary>Canvas units across the screen (the reference size, or more of it on wider and taller windows).</summary>
        public Vector2 LogicalSize
        {
            get { return new Vector2(ViewSize.Width, ViewSize.Height) / Mathf.Max(0.01f, scaler.scaleFactor); }
        }

        public float UiScale
        {
            get { return scaler.scaleFactor; }
        }

        public bool ChromeVisible
        {
            get { return chromeVisible; }
        }

        public void Init(IGameUiHost h)
        {
            host = h;
            w = h.World;
            loc = w.Defs.Loc;
            cat = h.Catalog;
            UiFmt.Korean = loc.IsKorean;
            UiSnap.Enabled = !GameBootstrap.HasArg("-dmUiSoft");
            using (StartupProfiler.Measure(ProfScope.HudFont))
            {
                UiKit.ResolveFont(cat.uiFont);
            }
            StartupProfiler.Scope buildScope = StartupProfiler.Measure(ProfScope.HudBuild);
            UiKit.ResolveSprites(cat);
            // The old HUD's objects are gone (language switch, load): so are the tweens that moved them.
            UiMotion.Clear();
            UiCursor.Init();
            GameObject cgo = new GameObject("HUD Canvas", typeof(RectTransform));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            ViewSize.AdoptCanvas(canvas, host.CameraCtl != null ? host.CameraCtl.Cam : Camera.main);
            // Exact dark colours: see UiKit.OwnCanvas.
            canvas.vertexColorAlwaysGammaSpace = true;
            scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            cgo.AddComponent<GraphicRaycaster>();
            root = (RectTransform)cgo.transform;
            UiSnap.SetRoot(canvas);
            ApplyScale();
            worldLayer = UiKit.Rect("WorldLayer", root);
            UiKit.Stretch(worldLayer, 0, 0, 0, 0);
            // Its own canvas: labels that move every frame re-batch only themselves, not the HUD blocks.
            UiKit.OwnCanvas(worldLayer, false);
            MineArt.SpeechSprites(out bubbleBody, out bubbleTail);
            BuildModeFrame();
            chrome = UiKit.Rect("Chrome", root);
            UiKit.Stretch(chrome, 0, 0, 0, 0);
            chromeGroup = chrome.gameObject.AddComponent<CanvasGroup>();
            railLayer = UiKit.Rect("Rail", root);
            UiKit.Stretch(railLayer, 0, 0, 0, 0);
            railGroup = railLayer.gameObject.AddComponent<CanvasGroup>();
            BuildPlaces();
            BuildMarks();
            BuildCues();
            BuildChips();
            BuildRail();
            BuildCapsule();
            BuildQueueChip();
            BuildTools();
            BuildTimeDock();
            perfText = UiKit.Label(chrome, "", Theme.F13, Theme.Mid, TextAnchor.LowerRight);
            UiKit.Place(perfText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-Theme.Edge, Theme.Edge + TimeDockHeight + Theme.S8), new Vector2(900f, 140f));
            perfText.gameObject.SetActive(false);
            RectTransform cardLayer = UiKit.Rect("TutorialLayer", root);
            UiKit.Stretch(cardLayer, 0, 0, 0, 0);
            panelLayer = UiKit.Rect("Panels", root);
            UiKit.Stretch(panelLayer, 0, 0, 0, 0);
            UiKit.OwnCanvas(panelLayer, true);
            // Messages stay readable over an open window, and under a question (the Front layer).
            BuildToasts();
            popLayer = UiKit.Rect("Popovers", root);
            UiKit.Stretch(popLayer, 0, 0, 0, 0);
            UiKit.OwnCanvas(popLayer, true);
            BuildRailPopovers();
            BuildDetailPopover();
            RectTransform menuLayer = UiKit.Rect("Menus", root);
            UiKit.Stretch(menuLayer, 0, 0, 0, 0);
            Menu = new PopupMenu();
            Menu.Init(menuLayer);
            // The button a menu hangs on is lit while it is open: looked at in the next frame, not at the next slow tick.
            Menu.Changed = () => slowTimer = 0f;
            // The one thing left on screen while the HUD is hidden: a chip with the key that brings it back.
            restoreButton = UiKit.Button(root, null, loc.T("hud.show_hud"), Theme.F15, ButtonKind.Chip, () => SetChromeVisible(true));
            UiKit.Size(UiKit.Keycap(restoreButton.Rt, "H"), 20f, 20f);
            float restoreWidth = Theme.S12 + TextWidth(restoreButton.Label) + Theme.S8 + 20f + Theme.S12;
            UiKit.Place(restoreButton.Rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-Theme.Edge, -Theme.Edge), new Vector2(restoreWidth, ChipHeight));
            restoreButton.Rt.gameObject.SetActive(false);
            Panels = new PanelManager();
            Panels.Init(h, panelLayer, this);
            Panels.Resize(LogicalSize);
            RectTransform frontLayer = UiKit.Rect("Front", root);
            UiKit.Stretch(frontLayer, 0, 0, 0, 0);
            Front = new FrontEnd();
            Front.Init(h, frontLayer, cardLayer, this);
            // Last child: the tooltip is above every layer, the main screen included.
            UiTooltip.Build(root);
            UiTooltip.WorldReader = this;
            digHint = loc.T("hint.dig");
            tooHardText = loc.T("fail.too_hard");
            depthWord = loc.T("tip.depth_word");
            BuildToastPolicy();
            SyncFront();
            SyncOcclusion(true);
            w.Toast += OnWorldToast;
            w.Sold += OnSold;
            w.Crew.PlayerCargoTransferred += OnCargoTransferred;
            w.AutoMiningPaid += OnAutoMiningPaid;
            w.VeinPaid += OnVeinPaid;
            w.Struck += OnStruck;
            w.Dialogue.LineSpoken += OnLine;
            w.Player.CommandFailed += OnCommandFailed;
            w.GoalReachedEvent += Panels.ShowGoal;
            buildScope.Dispose();
        }

        /// <summary>Shows or hides the main screen to match the host; the HUD is out of the way while it is up.</summary>
        public void SyncFront()
        {
            bool open = host.MenuOpen;
            ApplyChromeVisibility();
            restoreButton.Rt.gameObject.SetActive(!chromeVisible && !open && !GameBootstrap.HasArg("-dmPoseSheet"));
            if (open)
            {
                Menu.Close();
                ClosePopovers();
                Panels.Close();
                HoverText = null;
                Front.ShowMenu();
            }
            else
            {
                Front.HideMenu();
            }
            slowTimer = 0f;
        }

        internal static double GoalDepthMeters(GameWorld world) =>
            world != null && world.StageRules ? world.Defs.Balance.oilFieldDepthMeters : WorldConstants.TargetDepthMeters;

        /// <summary>Stage mines target the oil field. Classic mines retain the original personal depth goal.</summary>
        public static string GoalText(GameWorld world = null)
        {
            return (GoalDepthMeters(world) / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + UiFmt.Nb + "km";
        }

        /// <summary>
        /// One canvas unit is one pixel at 1920x1080. Larger screens scale up by the smaller axis ratio, so wide and tall
        /// windows gain world area instead of bigger UI; small windows stop shrinking at MinScale.
        /// </summary>
        private void ApplyScale()
        {
            lastScreenW = ViewSize.Width;
            lastScreenH = ViewSize.Height;
            float sw = lastScreenW;
            float sh = lastScreenH;
            float shrink = 1f;
            // -dmUiSimulate 3440x1440: lay out as on that screen, drawn smaller in this window (same aspect needed).
            string sim = GameBootstrap.Arg("-dmUiSimulate");
            if (sim != null)
            {
                string[] parts = sim.Split('x');
                float simW;
                float simH;
                if (parts.Length == 2 && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out simW) && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out simH) && simW > 0f && simH > 0f)
                {
                    shrink = lastScreenW / simW;
                    sw = simW;
                    sh = simH;
                }
            }
            float s = Mathf.Min(sw / ReferenceWidth, sh / ReferenceHeight);
            float fit = Mathf.Min(sw / MinLogicalWidth, sh / MinLogicalHeight);
            float scale = Mathf.Min(Mathf.Max(MinScale, s), fit);
            if (UiSnap.Enabled && s < 1f && fit >= 1f)
            {
                // A window a little under 1920x1080 (maximised, with its title bar) still holds the smallest layout at
                // 1:1: text, icons and 1 px lines stay on whole pixels instead of being drawn at 0.9x.
                scale = 1f;
            }
            scaler.scaleFactor = shrink * scale;
            MineArt.MatchRaster(scaler.scaleFactor, root);
        }

        private void LayoutForSize()
        {
            Vector2 size = LogicalSize;
            if (Panels != null)
            {
                Panels.Resize(size);
            }
            // The hint line may use what is left between my miner's capsule and its mirror image on the right.
            hintMaxWidth = Mathf.Max(320f, size.x - 2f * (Theme.Edge + capsuleWidth + Theme.S16));
            shownHint = null;
        }

        // ------------------------------------------------------------------ tick

        internal RectTransform WorldLayer => worldLayer;

        internal Vector2 WorldToCanvas(double x, double y)
        {
            float scale = canvas.scaleFactor <= 0f ? 1f : canvas.scaleFactor;
            if (RenderView.Ready)
            {
                // The screen pixel the world point is drawn on (WP-PX handoff, DESIGN.md 9): a label steps with the body it
                // belongs to, never between pixels, so it does not shake against a miner the camera holds still.
                Vector2 px = RenderView.ScreenPoint(x, y);
                return new Vector2(Mathf.Round(px.x) / scale, Mathf.Round(px.y) / scale);
            }
            Camera cam = host.CameraCtl.Cam;
            Vector3 sp = cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(x, y, 0f));
            return new Vector2(sp.x / scale, sp.y / scale);
        }

        public void Tick(float dt)
        {
            // Interface time, not the caller's: unscaled, and one video frame per frame while the recorder runs.
            dt = UiTime.Delta;
            UiMotion.Tick();
            UiSnap.Tick();
            if (ViewSize.Width != lastScreenW || ViewSize.Height != lastScreenH)
            {
                ApplyScale();
                Canvas.ForceUpdateCanvases();
                LayoutForSize();
                SyncOcclusion(false);
            }
            slowTimer -= dt;
            bool slow = slowTimer <= 0f;
            slowFrame = slow;
            if (slow)
            {
                slowTimer = 0.1f;
                slowCount++;
                if (chromeVisible)
                {
                    UpdateChips();
                    UpdateRail();
                    UpdateCapsule();
                    UpdateQueueChip();
                    UpdateTimeDock();
                    UpdatePopovers();
                }
            }
            if (chromeVisible)
            {
                UpdateMoneyCount(dt);
                UpdateMode();
                UpdateRecallPop();
                WatchRailPopovers();
            }
            UpdateToasts(dt);
            // The world layer is off while the HUD is hidden: nothing there to place (P9).
            bool world = worldLayer.gameObject.activeSelf;
            if (world)
            {
                UpdateBubbles(dt);
            }
            UpdateFloats(dt);
            if (world)
            {
                UpdatePlaces(dt);
                UpdateMarks();
            }
            UpdateTooltip();
            // The grab hand also says "this row can be dragged" (UiA_to_UiC 1) and stays while a worker is held.
            UiCursor.Tick(host.Mode, host.CameraCtl.ExternalDrag || CrewList.GripHover || DragDeploy.Active, host.MenuOpen || PointerOverUi);
            Panels.Tick(dt, slow);
            Front.Tick(dt);
            // After the tutorial moved on: the step's cue in the world changes in the same frame as its dot.
            UpdateCues(dt, slow);
            if (chromeVisible)
            {
                // After the card: it follows a change of the card in the same frame.
                PlacePauseChip();
            }
            if (perfVisible && slow)
            {
                perfText.text = host.PerfSummary;
            }
        }

        /// <summary>The map texture and anything else the sheets hold outside the scene go with the HUD (language switch, load, restart).</summary>
        private void OnDestroy()
        {
            // Switching the language replaces this canvas while keeping the current mine.
            if (w != null)
            {
                w.Toast -= OnWorldToast;
                w.Sold -= OnSold;
                w.Crew.PlayerCargoTransferred -= OnCargoTransferred;
                w.AutoMiningPaid -= OnAutoMiningPaid;
                w.VeinPaid -= OnVeinPaid;
                w.Struck -= OnStruck;
                w.Dialogue.LineSpoken -= OnLine;
                w.Player.CommandFailed -= OnCommandFailed;
                w.Progression.LevelUp -= OnWorkerLevelUp;
                w.Recruitment.ResumeArrived -= OnResumeArrived;
                w.Recruitment.StageUnlocked -= OnRecruitStage;
                if (Panels != null) w.GoalReachedEvent -= Panels.ShowGoal;
            }
            if (Panels != null)
            {
                Panels.Dispose();
            }
        }

        /// <summary>
        /// A sheet was opened, changed or closed: the rail shows it in the next frame (not at the next slow tick), and
        /// the messages move to the middle of the part of the screen that the sheet leaves free.
        /// </summary>
        public void PanelChanged()
        {
            slowTimer = 0f;
            float width = LogicalSize.x;
            // While digging the camera follows the miner down the middle of the screen.
            // Keep notifications above the status gauges, away from the miner and speech.
            if (w.StageRules)
            {
                PositionStageToasts();
                Front.SheetChanged();
                SyncOcclusion(false);
                return;
            }
            float shift = Mathf.Max(-Panels.CoveredFromRight * 0.5f, Theme.Edge + ToastMaxWidth * 0.5f - width * 0.5f);
            UiMotion.Pos(toastRoot, new Vector2(Mathf.Min(0f, shift), ToastBase), Theme.SheetIn, Ease.OutCubic);
            Front.SheetChanged();
            SyncOcclusion(false);
        }

        /// <summary>
        /// Tells the follow camera what the open panels cover (WP7e S8b). Called when a panel opens, closes or changes
        /// size and when the window does; the camera is written to only when a number changed. force: a rebuilt HUD
        /// starts from nothing open, whatever the camera still holds from the HUD before it.
        /// </summary>
        public void SyncOcclusion(bool force)
        {
            if (Panels == null || Front == null)
            { return; }
            bool changed = Occlusion.Sync(Front.SystemOpen, Panels.CoveredFromRight, scaler.scaleFactor);
            CameraController cam = host.CameraCtl;
            if ((changed || force) && cam != null)
            {
                cam.OccludedLeftPixels = Occlusion.LeftPixels;
                cam.OccludedRightPixels = Occlusion.RightPixels;
            }
        }

        /// <summary>
        /// Where something `width` wide at the top centre goes while a sheet is open: its x from the centre of the
        /// screen (0, or to the left by as much as keeps it 12 px clear of the sheet).
        /// </summary>
        public float TopCentreShift(float width)
        {
            float cover = Panels.CoveredFromRight;
            if (cover <= 0f)
            { return 0f; }
            float screen = LogicalSize.x;
            return Mathf.Min(0f, screen - cover - Theme.S12 - width * 0.5f - screen * 0.5f);
        }

        /// <summary>Right end of the chip row at the top left, from the left screen edge.</summary>
        public float ChipsRight
        {
            get { return Theme.Edge + chipsWidth; }
        }

        /// <summary>Observation mode: hides every HUD block and world label; one small button (or H) brings them back.</summary>
        public void SetChromeVisible(bool on)
        {
            chromeVisible = on;
            ApplyChromeVisibility();
            restoreButton.Rt.gameObject.SetActive(!on && !GameBootstrap.HasArg("-dmPoseSheet"));
            if (!on)
            {
                Menu.Close();
                ClosePopovers();
                Panels.Close();
                HoverText = null;
            }
            slowTimer = 0f;
        }

        private void ApplyChromeVisibility()
        {
            bool side = chromeVisible && !host.MenuOpen && kitGallery == null && !stageHub;
            // Stage rules: skills, resumes and the rest are on the screen between digs, not on a rail during one.
            bool bar = side && !w.StageRules;
            // Clicks follow at once; the fade is only seen.
            UiMotion.Alpha(chromeGroup, side ? 1f : 0f, 0.1f);
            chromeGroup.interactable = side;
            chromeGroup.blocksRaycasts = side;
            UiMotion.Alpha(railGroup, bar ? 1f : 0f, 0.1f);
            railGroup.interactable = bar;
            railGroup.blocksRaycasts = bar;
            bool world = chromeVisible && !host.MenuOpen;
            if (worldLayer.gameObject.activeSelf != world)
            {
                worldLayer.gameObject.SetActive(world);
                toastRoot.gameObject.SetActive(world);
            }
            // The kit sample draws an edge frame of its own.
            bool frame = world && kitGallery == null;
            if (frameLayer.gameObject.activeSelf != frame)
            {
                frameLayer.gameObject.SetActive(frame);
            }
            if (!side && detailPop.IsOpen)
            {
                detailPop.Close();
                ShowDetailState();
            }
        }

        /// <summary>Developer view: every UiKit piece on one screen, the HUD blocks out of the way (-dmUiShots 40 and 41).</summary>
        public void ToggleKitGallery()
        {
            if (kitGallery != null)
            {
                Destroy(kitGallery.gameObject);
                kitGallery = null;
                ApplyChromeVisibility();
                return;
            }
            kitGallery = UiKitGallery.Build(root);
            // Under the tooltip, which stays the last child.
            kitGallery.SetSiblingIndex(root.childCount - 2);
            ApplyChromeVisibility();
        }

        private bool stageHub;

        private void PositionStageToasts()
        {
            Vector2 anchor = stageHub ? new Vector2(.5f, 0f) : Vector2.zero;
            toastRoot.anchorMin = toastRoot.anchorMax = anchor;
            toastRoot.anchoredPosition = stageHub
                ? new Vector2(0f, Theme.S32 + ToastRise)
                : new Vector2(Theme.Edge + ToastMaxWidth * .5f, ToastBase);
        }

        /// <summary>Stage rules, between digs: the HUD of the dig is out of the way.</summary>
        public void SetStageHub(bool on)
        {
            if (stageHub == on)
            { return; }
            stageHub = on;
            PositionStageToasts();
            ApplyChromeVisibility();
        }

        public void ToggleChrome()
        {
            SetChromeVisible(!chromeVisible);
        }

        /// <summary>
        /// A drag out of a list is under way and Esc should end it: set by the list that owns the drag. Returns true when
        /// there was one and it was cancelled. Null: no list offers that.
        /// </summary>
        public Func<bool> CancelDrag;
        /// <summary>The same list says whether a drag is under way (Esc acts on it before anything behind it).</summary>
        public Func<bool> DragActive;

        /// <summary>Something CloseTransient would close is up: a menu, a rail popover, or the HUD is hidden.</summary>
        public bool TransientOpen
        {
            get { return Menu.IsOpen || recruitPop.IsOpen || crewPop.IsOpen || !chromeVisible; }
        }

        /// <summary>Esc closes the topmost transient thing first. Returns true when something was closed.</summary>
        public bool CloseTransient()
        {
            if (Menu.IsOpen)
            {
                Menu.Close();
                return true;
            }
            if (recruitPop.IsOpen || crewPop.IsOpen)
            {
                recruitPop.Close();
                crewPop.Close();
                return true;
            }
            if (!chromeVisible)
            {
                SetChromeVisible(true);
                return true;
            }
            return false;
        }

        public void TogglePerf()
        {
            perfVisible = !perfVisible;
            perfText.gameObject.SetActive(perfVisible);
        }

        /// <summary>
        /// Live tooltips of the HUD. Called right before one shows and four times a second while it is up, never
        /// otherwise; each part rebuilds its string only when the value behind it changed.
        /// </summary>
        public void FillTip(UiTip tip)
        {
            if (ReferenceEquals(tip, moneyTip))
            {
                FillMoneyTip();
            }
            else if (ReferenceEquals(tip, depthTip))
            {
                FillDepthTip();
            }
            else if (ReferenceEquals(tip, timeTip))
            {
                FillTimeTip();
            }
            else if (ReferenceEquals(tip, recruitTip))
            {
                FillRecruitTip();
            }
            else if (ReferenceEquals(tip, crewTip))
            {
                FillCrewTip();
            }
            else if (ReferenceEquals(tip, barsTip))
            {
                FillBarsTip();
            }
            else if (ReferenceEquals(tip, sellTip))
            {
                FillSellTip();
            }
            else if (ReferenceEquals(tip, portraitTip))
            {
                FillPortraitTip();
            }
            else if (ReferenceEquals(tip, speedTip))
            {
                FillSpeedTip();
            }
        }

        /// <summary>
        /// Holds the tooltip of a HUD control (by probe id) up against it without the pointer, for screenshots of every
        /// state; null takes a held tooltip down.
        /// </summary>
        public void FlashTip(string id, float seconds)
        {
            RectTransform rt = id != null ? ProbeRect(id) : null;
            UiTooltip.Flash(rt != null ? rt.GetComponent<UiTip>() : null, seconds);
        }

        /// <summary>
        /// One tooltip for controls (UiTip) and for the world: HoverText is what the pointer rests on in the mine, its
        /// first line the title. The world text is not shown over a menu, the main screen or a hidden HUD.
        /// </summary>
        private void UpdateTooltip()
        {
            Vector2 pointer = host.PointerScreen;
            bool inside = pointer.x > 1f && pointer.y > 1f && pointer.x < ViewSize.Width - 1 && pointer.y < ViewSize.Height - 1;
            float scale = canvas.scaleFactor <= 0f ? 1f : canvas.scaleFactor;
            // Over the ground in the select tool the world's tooltip goes above the pointer, off the cells about to be dug.
            UiTooltip.Tick(pointer, scale, HoverText, inside && chromeVisible && !Menu.IsOpen && !host.MenuOpen, host.Mode == InteractionMode.Normal);
        }

        /// <summary>How many cells my miner digs before the ground's tooltip stops repeating how to dig.</summary>
        private const long DigHintCells = 20;
        private const string FactsMark = "  · ";
        private string digHint;
        private string tooHardText;
        private string depthWord;
        private readonly System.Text.StringBuilder worldBuilder = new System.Text.StringBuilder(160);

        /// <summary>
        /// The host's hover text as the tooltip shows it. Title: the thing itself ("흙"), not four facts in bold. One
        /// quiet line under it with the facts (hardness, weight, price, depth). "Right-click digs" only until the player
        /// has plainly learnt it. Ground that is too hard says so in a Danger status line that names my miner's number,
        /// in the same two words as everywhere else: the ground's 경도 against my 채굴 강도.
        /// Called when the text is about to be shown and changed (see UiTooltip.SplitWorld), never per frame.
        /// </summary>
        public void ReadWorldTip(string raw, out string title, out string desc, out string status)
        {
            status = null;
            string text = UiFmt.Clean(raw);
            int end = text.IndexOf('\n');
            string first = end >= 0 ? text.Substring(0, end) : text;
            int mark = first.IndexOf(FactsMark, StringComparison.Ordinal);
            title = mark > 0 ? first.Substring(0, mark) : first;
            worldBuilder.Length = 0;
            bool facts = mark > 0;
            if (facts)
            {
                worldBuilder.Append(first, mark + FactsMark.Length, first.Length - mark - FactsMark.Length);
            }
            bool taught = w.Player.LifetimeCellsMined >= DigHintCells;
            int line = 0;
            while (end >= 0 && end + 1 < text.Length)
            {
                int start = end + 1;
                end = text.IndexOf('\n', start);
                string part = end >= 0 ? text.Substring(start, end - start) : text.Substring(start);
                line++;
                if (part.StartsWith("<color=", StringComparison.Ordinal))
                {
                    // The host's red line: what is in the way.
                    int open = part.IndexOf('>');
                    int close = part.LastIndexOf("</color>", StringComparison.Ordinal);
                    string plain = open >= 0 && close > open ? part.Substring(open + 1, close - open - 1) : part;
                    status = plain == tooHardText ? loc.F("tip.too_hard", w.Player.Power) : plain;
                    continue;
                }
                if (taught && part == digHint)
                { continue; }
                bool depth = facts && line == 1;
                if (worldBuilder.Length > 0)
                {
                    // The depth joins the facts on their line; anything after that is a line of its own.
                    worldBuilder.Append(depth ? " · " : "\n");
                }
                if (depth && part.Length > 0 && char.IsDigit(part[0]))
                {
                    // A number with nothing to say what it is read as a price or a weight (E6): "깊이 0.20 m".
                    worldBuilder.Append(depthWord).Append(UiFmt.Nb);
                }
                worldBuilder.Append(part);
            }
            desc = worldBuilder.Length > 0 ? worldBuilder.ToString() : null;
        }

        // ------------------------------------------------------------------ small shared pieces

        private static bool IsBuildMode(InteractionMode mode)
        {
            return mode == InteractionMode.BuildOutpost || mode == InteractionMode.Demolish;
        }

        /// <summary>
        /// For the tooltip of a control that sits inside a dock: a rect as wide as the control that reaches `up` above
        /// it, to the dock's edge (or past a line above the dock). The tooltip then keeps its 8 px from the dock, not
        /// from the control, and never lies over the dock's own edge.
        /// </summary>
        private static RectTransform TipAnchor(RectTransform control, float up)
        {
            RectTransform anchor = UiKit.Rect("TipAnchor", control);
            anchor.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiKit.Stretch(anchor, 0, 0, 0, -up);
            return anchor;
        }

        /// <summary>Width a single-line label needs for the text it holds now, in whole canvas units.</summary>
        private static float TextWidth(Text t)
        {
            return Mathf.Ceil(t.preferredWidth);
        }

        /// <summary>A price or an amount in the interface's one money format (see UiFmt).</summary>
        internal static string MoneyPrice(System.Numerics.BigInteger cents)
        {
            return UiFmt.Money(cents);
        }

        /// <summary>Width a string would take in the style of a label, without putting it on that label.</summary>
        private static float MeasureText(Text style, string s)
        {
            return Mathf.Ceil(style.cachedTextGeneratorForLayout.GetPreferredWidth(s, style.GetGenerationSettings(Vector2.zero)) / style.pixelsPerUnit);
        }

        /// <summary>A depth or a length in the interface's one format: "30.2 m", "10.24 km" (see UiFmt).</summary>
        internal static string DepthShort(double meters)
        {
            return UiFmt.Length(meters);
        }
    }
}
