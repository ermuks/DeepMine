using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    public enum PanelId
    {
        None,
        Upgrades,
        Build,
        Recruit,
        Crew,
        Map,
        Log,
        Settings,
        Goal,
        /// <summary>The upgrade web (Panels.Web): what the Upgrades button of the rail opens.</summary>
        Skills
    }

    /// <summary>
    /// The one sheet of the game: docked to the right, left of the rail, with no scrim, so the mine on the left stays
    /// visible and playable. Every window is a view inside that sheet. A view is built the first time it is asked for
    /// and kept; after that opening, changing tab and buying only refresh what changed (each text behind a guard).
    /// A sheet is as tall as what it holds (critique round 2, S2; round 3, D1: each tab its own height) and as wide as
    /// its view. The sheet slides and fades in 160 ms and out in 110 ms. A view whose content changes its size grows or
    /// shrinks in place over 160 ms (D1, D12: face, wells and the clip of the body together). Another view is the same
    /// sheet too (critique round 4, S1: two frames showed two titles and two close buttons for three frames): it takes
    /// the new view's size in place over 160 ms while title and body cross-fade inside it (old out in 60 ms, new in from
    /// 40 ms over 120 ms, rising 6 px). Clicks follow the logical state at once.
    /// Files: this one (the sheet, views, open/close), .Upgrades, .Build, .Recruit, .Info (log, settings, goal), CrewList, MapView.
    /// </summary>
    public sealed partial class PanelManager : ITipProvider
    {
        /// <summary>The sheet's right edge from the screen's: safe margin, the rail, a gap.</summary>
        public const float RightInset = Theme.Edge + 56f + Theme.S12;
        public const float TopInset = Theme.Edge;
        /// <summary>
        /// The sheet ends above the bottom row of the HUD (tool switch 56 high, time dock): both stay in sight and in
        /// reach while a sheet is open, and the sheet keeps the same 12 px from them as from the rail.
        /// </summary>
        public const float BottomInset = Theme.Edge + 56f + Theme.S12;
        private const float RowHeight = 64f;
        /// <summary>A sheet as tall as its content is never shorter than this (header 56 + a block of 164).</summary>
        private const float MinSheetHeight = 220f;
        /// <summary>The content inset inside a view's body (the body itself starts at the sheet's Pad): 24 px from the frame.</summary>
        private const float In = UiKit.Sheet.Bleed;
        /// <summary>Another list in the same view (a tab): the old one out over 90 ms, fast at first (M7) ...</summary>
        private const float BodyOut = 0.09f;
        /// <summary>... and the new one from the moment the old is at 30 % or less, so no frame shows an empty sheet.</summary>
        private const float BodyInDelay = 0.035f;
        /// <summary>Another view in the open sheet (S1): the old title and body out over 60 ms, fast at first (evenly, two titles ...</summary>
        private const float SwapOut = 0.06f;
        /// <summary>... lay over each other in a frame) and the new ones in from 40 ms over 120 ms, rising 6 px into place.</summary>
        private const float SwapInDelay = 0.04f;
        private const float SwapIn = 0.12f;
        private const float SwapRise = 6f;
        /// <summary>The same view at a new width (D12): its content, laid out anew at once, fades in over this while the frame eases.</summary>
        private const float RelayoutFade = 0.12f;

        private sealed class View
        {
            public PanelId Id;
            public string Icon;
            public string TitleKey;
            /// <summary>Width of the sheet for this view (Recruit and Map change theirs with what they hold).</summary>
            public float Width;
            /// <summary>Height of the body: what the view holds (S2). The sheet is header + this + 16, within the screen.</summary>
            public float Height;
            public RectTransform Root;
            public CanvasGroup Group;
            public Action Hide;
            public bool Built;
            /// <summary>The wells of the view's lists: they follow the body's size in step with the sheet (D1).</summary>
            public readonly System.Collections.Generic.List<UiKit.BodyWell> Wells = new System.Collections.Generic.List<UiKit.BodyWell>();
        }

        private IGameUiHost host;
        private GameWorld w;
        private Localization loc;
        private DeepMineCatalog cat;
        private HudController hud;
        private RectTransform layer;
        private PanelId open = PanelId.None;
        private UiKit.Sheet sheet;
        private RectTransform window;
        /// <summary>Where the sheet is and how big it is going to be: what tooltips stay out of, what the HUD steps aside for. Draws nothing.</summary>
        private RectTransform area;
        private bool showing;
        private Vector2 logical = new Vector2(HudController.ReferenceWidth, HudController.ReferenceHeight);
        private readonly View[] views = new View[Enum.GetValues(typeof(PanelId)).Length];
        private CrewList crewList;
        private int crewTitleCount = -1;
        private MapView mapView;

        public PanelId Open
        {
            get { return open; }
        }

        /// <summary>The crew list (automation screenshots drive its menus); null until the crew sheet was opened once.</summary>
        public CrewList Crew
        {
            get { return crewList; }
        }

        /// <summary>The map (automation screenshots zoom it); null until the map sheet was opened once.</summary>
        public MapView Map
        {
            get { return mapView; }
        }

        /// <summary>How far in from the right screen edge the open sheet reaches (0 when none is open): what sits at the top centre steps aside by this.</summary>
        public float CoveredFromRight
        {
            get { return open == PanelId.None ? 0f : RightInset + area.sizeDelta.x; }
        }

        /// <summary>Where the open sheet is (null when none is open): what the speech bubbles keep clear of.</summary>
        public RectTransform OpenArea
        {
            get { return open == PanelId.None ? null : area; }
        }

        public void Init(IGameUiHost h, RectTransform panelLayer, HudController owner)
        {
            host = h;
            w = h.World;
            loc = w.Defs.Loc;
            cat = h.Catalog;
            hud = owner;
            layer = panelLayer;
            area = UiKit.Rect("SheetArea", layer);
            UiKit.Place(area, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-RightInset, -TopInset), new Vector2(620f, 600f));
            // The frame is the kit's sheet (header, close, shadow, open and close motion); the panel layer is its canvas.
            sheet = UiKit.MakeSheet(layer, false, loc.T("tip.close"), DismissSheet);
            UiKit.Place(sheet.Root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-RightInset, -TopInset), Vector2.zero);
            sheet.SetSize(new Vector2(620f, 600f), 0f);
            window = sheet.Root;
            AddView(PanelId.Upgrades, "upgrade", "panel.upgrades", 620f);
            // Three tiles and two gaps of 8 between the well's edges, 16 px in (D3).
            AddView(PanelId.Build, "build", "panel.build", 3f * BuildTileWidth + 2f * TileGap + 2f * UiKit.Sheet.Pad);
            AddView(PanelId.Recruit, "recruit", "panel.recruit", RecruitWidth);
            // The columns of S8 (1024 of content) on the 24 px inset.
            AddView(PanelId.Crew, "crew", "panel.crew", CrewList.ContentWidth + 2f * UiKit.Sheet.Inset);
            AddView(PanelId.Map, "map", "panel.map", 980f);
            AddView(PanelId.Log, "log", "panel.log", 560f);
            AddView(PanelId.Settings, "settings", "panel.settings", 620f);
            AddView(PanelId.Goal, "goal", "panel.goal_progress", 520f);
            AddView(PanelId.Skills, "upgrade", "panel.upgrades", 620f);
            // The ladder's tiles lead to the crew list (UI-B_to_UI-A 1); set once, no per-frame delegate.
            CrewTowardTier = ShowCrewTowardTier;
        }

        private void AddView(PanelId id, string icon, string titleKey, float width)
        {
            View v = new View();
            v.Id = id;
            v.Icon = icon;
            v.TitleKey = titleKey;
            v.Width = width;
            v.Height = MinSheetHeight;
            // Made once: the end of a fade-out puts the view away unless it was asked for again in the meantime.
            v.Hide = () =>
            {
                if (open != v.Id && v.Root != null)
                {
                    v.Root.gameObject.SetActive(false);
                }
            };
            views[(int)id] = v;
        }

        /// <summary>The map's texture lives as long as the HUD: given back when the HUD is destroyed (language switch, load).</summary>
        public void Dispose()
        {
            if (mapView != null)
            {
                mapView.Dispose();
                mapView = null;
            }
        }

        /// <summary>Controls inside the open sheet, for input checks and the recorder (see HudController.ProbeRect).</summary>
        public RectTransform ProbeRect(string id)
        {
            switch (id)
            {
                case "panel_close":
                    // Not while the closed sheet is still fading: it takes no clicks then.
                    return open != PanelId.None ? sheet.CloseButton.Rt : null;
                case "panel_header":
                    return open != PanelId.None ? sheet.Header : null;
                case "up_buy0":
                    return open == PanelId.Upgrades ? FirstBuyButton() : null;
                case "up_tab0":
                    return open == PanelId.Upgrades ? upgradeTabs.Items[0].Rt : null;
                case "up_tab1":
                    return open == PanelId.Upgrades ? upgradeTabs.Items[1].Rt : null;
                case "up_tab3":
                    return open == PanelId.Upgrades ? upgradeTabs.Items[3].Rt : null;
                case "recruit_hire":
                    return open == PanelId.Recruit ? hireButton.Button.Rt : null;
                case "recruit_reject":
                    return open == PanelId.Recruit && rejectButton != null ? rejectButton.Rt : null;
                case "recruit_history":
                    return open == PanelId.Recruit && historyButton != null ? historyButton.Rt : null;
                case "build_tile0":
                    return open == PanelId.Build ? buildTiles[0].Button.Rt : null;
                case "build_tile1":
                    return open == PanelId.Build ? buildTiles[1].Button.Rt : null;
                case "build_row0":
                    return open == PanelId.Build && structureCount > 0 ? structureRows[0].Rt : null;
                case "settings_fold0":
                    return open == PanelId.Settings ? helpHeader : null;
                case "map_image":
                    return open == PanelId.Map ? mapView.ImageRect : null;
                case "log_cut0":
                    return open == PanelId.Log ? FirstCutLogRow() : null;
                default:
                    return open == PanelId.Crew && crewList != null ? crewList.ProbeRect(id) : null;
            }
        }

        /// <summary>The sheet follows the screen: never wider or taller than fits between the rail, the edges and the bottom row.</summary>
        public void Resize(Vector2 logicalSize)
        {
            logical = logicalSize;
            hud.Menu.Close();
            ApplySize();
        }

        /// <summary>The tallest body a sheet can have on this screen (header, the gap under it and bottom padding taken off).</summary>
        private float MaxBody
        {
            get { return logical.y - TopInset - BottomInset - UiKit.Sheet.HeaderHeight - UiKit.Sheet.ContentTop - UiKit.Sheet.Pad; }
        }

        /// <summary>The widest sheet that fits left of the rail with the safe margin.</summary>
        private float MaxWidth
        {
            get { return logical.x - RightInset - Theme.Edge; }
        }

        /// <summary>Size of the sheet for a view as it is now: header + 12 + body + 16, at least 220, at most the screen allows.</summary>
        private Vector2 SizeOf(View v)
        {
            float maxHeight = logical.y - TopInset - BottomInset;
            float width = Mathf.Min(v.Width, MaxWidth);
            float height = Mathf.Min(maxHeight, Mathf.Max(MinSheetHeight, UiKit.Sheet.HeaderHeight + UiKit.Sheet.ContentTop + v.Height + UiKit.Sheet.Pad));
            return new Vector2(width, height);
        }

        /// <summary>The sheet takes a view's size (eased over duration, 0: at once) and the view's wells follow its body.</summary>
        private void SetFrameSize(View v, Vector2 size, float duration)
        {
            SetFrameSize(v, size, duration, 0f);
        }

        /// <summary>delay: the easing starts that much later (a sheet that grows while its new content fades in, D1).</summary>
        private void SetFrameSize(View v, Vector2 size, float duration, float delay)
        {
            sheet.SetSize(size, duration, Ease.OutCubic, delay);
            if (area.sizeDelta != size)
            {
                area.sizeDelta = size;
            }
            FitWells(v, size, duration, delay);
            if (v.Id == PanelId.Crew && crewList != null)
            {
                // The pool of rows follows the list's new height (a sheet that grew needs more of them).
                crewList.Relayout();
            }
        }

        private static void FitWells(View v, Vector2 size, float duration)
        {
            FitWells(v, size, duration, 0f);
        }

        private static void FitWells(View v, Vector2 size, float duration, float delay)
        {
            Vector2 body = UiKit.Sheet.BodyOf(size);
            for (int i = 0; i < v.Wells.Count; i++)
            {
                v.Wells[i].Fit(body, duration, Ease.OutCubic, delay);
            }
        }

        private void ApplySize()
        {
            if (open == PanelId.None)
            { return; }
            SetFrameSize(views[(int)open], SizeOf(views[(int)open]), 0f);
        }

        /// <summary>
        /// A view's content changed its size while it is up (a tab, a fold, a row more or less, the last applicant gone):
        /// the sheet grows or shrinks in place over 160 ms, fast at first, and so do the wells (D1). A new width is the same
        /// frame too (D12: no second frame that leaves with the header alone): the content, laid out anew, fades in while
        /// the frame eases. duration: 0.14 for the crew's bar of orders (D4).
        /// </summary>
        private void ContentResized(PanelId id)
        {
            ContentResized(id, UiKit.Sheet.ResizeTime, 0f);
        }

        /// <summary>
        /// growDelay: when the sheet grows, it waits this long first, so the content that fades in (a tab, a filtered
        /// list, from 35 ms) fills it as it grows instead of the first frame showing an empty band (D1, D13).
        /// </summary>
        private void ContentResized(PanelId id, float duration, float growDelay)
        {
            if (open != id || showing)
            { return; }
            View v = views[(int)id];
            Vector2 size = SizeOf(v);
            bool animate = sheet.IsOpen && window.gameObject.activeInHierarchy;
            if (size == sheet.Size)
            {
                // The body keeps its size, but a well inside it may have a new inset (the crew's bar of orders).
                SetFrameSize(v, size, animate ? duration : 0f);
                return;
            }
            if (animate && size.x != sheet.Size.x)
            {
                v.Group.alpha = 0f;
                UiMotion.Alpha(v.Group, 1f, RelayoutFade, Ease.OutCubic);
            }
            SetFrameSize(v, size, animate ? duration : 0f, size.y > sheet.Size.y ? growDelay : 0f);
            hud.PanelChanged();
        }

        public void Toggle(PanelId id)
        {
            if (open == id)
            {
                DismissSheet();
                return;
            }
            Show(id);
        }

        // A sheet closed by navigation or a HUD rebuild must not play over the incoming page.
        private void DismissSheet()
        {
            if (open != PanelId.None) MineAudio.Cue("back");
            Close();
        }

        /// <summary>Closed as of this call (Open, clicks, keys); the sheet only takes 110 ms more to fade.</summary>
        public void Close()
        {
            bool wasOpen = open != PanelId.None;
            open = PanelId.None;
            hud.Menu.Close();
            if (!wasOpen)
            { return; }
            ReleaseKeyboard();
            sheet.Close();
            hud.PanelChanged();
        }

        /// <summary>A text field in the sheet gives the keyboard back when its view leaves, not when the fade is over.</summary>
        private void ReleaseKeyboard()
        {
            EventSystem es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null && es.currentSelectedGameObject.transform.IsChildOf(layer))
            {
                es.SetSelectedGameObject(null);
            }
        }

        public void ShowGoal()
        {
            Show(PanelId.Goal);
        }

        public void Show(PanelId id)
        {
            Show(id, true);
        }

        private void Show(PanelId id, bool animate)
        {
            if (id == PanelId.None)
            {
                Close();
                return;
            }
            // A sheet is never open behind a hidden HUD: opening one (hotkey, terminal) brings the HUD back.
            if (!hud.ChromeVisible)
            {
                hud.SetChromeVisible(true);
            }
            // Hiring that is still locked and a crew of nobody have no sheet: a small panel on the rail answers.
            if (hud.LockedInstead(id))
            { return; }
            hud.Menu.Close();
            View v = views[(int)id];
            PanelId previous = open;
            bool up = previous != PanelId.None && sheet.IsOpen;
            Vector2 sizeBefore = sheet.Size;
            open = id;
            showing = true;
            if (!v.Built)
            {
                v.Built = true;
                v.Root = UiKit.Rect(id.ToString(), sheet.Body);
                UiKit.Stretch(v.Root, 0, 0, 0, 0);
                v.Group = v.Root.gameObject.AddComponent<CanvasGroup>();
                // Unseen until it is swapped in: the first time a view is shown it fades in like every other time.
                v.Group.alpha = 0f;
                BuildView(v);
            }
            if (previous != id)
            {
                ReleaseKeyboard();
                crewTitleCount = -1;
            }
            // The size comes from what the view holds now, so the frame is right before anything is drawn in it.
            MeasureView(v);
            Vector2 size = SizeOf(v);
            // In the open sheet every change of size is eased in place, another view's too (S1).
            bool live = animate && up && window.gameObject.activeInHierarchy;
            float ease = live ? UiKit.Sheet.ResizeTime : 0f;
            float grow = 0f;
            if (previous != id)
            {
                if (live)
                {
                    sheet.SwapTitle(UiKit.Ic(v.Icon), TitleOf(v), SwapOut, SwapInDelay, SwapIn, SwapRise);
                    // A sheet that grows waits for the view that fills it, so the new room never shows empty (D1).
                    grow = size.x > sizeBefore.x || size.y > sizeBefore.y ? SwapInDelay : 0f;
                }
                else
                {
                    sheet.SetTitle(UiKit.Ic(v.Icon), TitleOf(v));
                }
                // A view that comes in finds its wells at the body's size now and eases them with the sheet.
                FitWells(v, sheet.Size, 0f);
                SwapViews(previous, v, animate);
            }
            SetFrameSize(v, size, ease, grow);
            EnterView(id);
            // Filling it may have changed what it holds (a resume bound, a list refiltered): the frame follows in place.
            MeasureView(v);
            SetFrameSize(v, SizeOf(v), ease, grow);
            showing = false;
            if (previous == PanelId.None)
            {
                // Usable from this frame; the slide and the fade are only seen.
                sheet.Open(animate);
            }
            if (previous != id)
            {
                if (animate)
                    MineAudio.Cue(id switch
                    {
                        PanelId.Skills or PanelId.Upgrades => "skills",
                        PanelId.Recruit => "resumes",
                        PanelId.Crew => "crew",
                        PanelId.Map => "atlas",
                        PanelId.Log => "journal",
                        _ => "open"
                    });
                hud.PanelChanged();
            }
            // The same view asked for again may have another width (hiring, the map): the camera hears of it here.
            hud.SyncOcclusion(false);
        }

        /// <summary>The crew list holds another number of rows, or its bar of orders came or went: the sheet follows in place.</summary>
        public void CrewResized(float duration, float growDelay)
        {
            if (crewList == null)
            { return; }
            views[(int)PanelId.Crew].Height = crewList.Measure(MaxBody);
            ContentResized(PanelId.Crew, duration, growDelay);
        }

        private string TitleOf(View v)
        {
            if (v.Id == PanelId.Goal && w.StageRules)
                return w.OilPipeInstalled ? loc.T("goal.pipe_done") : loc.F("goal.oil_title", HudController.GoalText(w));
            return v.Id == PanelId.Crew ? CrewTitle() : loc.T(v.Id == PanelId.Goal && w.GoalReached ? "panel.goal" : v.TitleKey);
        }

        /// <summary>
        /// The view's size for what it holds now (S2), without filling it: Upgrades its tallest tab, Crew its rows, the
        /// map the dug area, the others their blocks and lines.
        /// </summary>
        private void MeasureView(View v)
        {
            switch (v.Id)
            {
                case PanelId.Upgrades:
                    v.Height = UpgradesHeight();
                    break;
                case PanelId.Skills:
                    MeasureWeb(v);
                    break;
                case PanelId.Build:
                    MeasureBuild(v);
                    break;
                case PanelId.Recruit:
                    MeasureRecruit(v);
                    break;
                case PanelId.Crew:
                    v.Height = crewList.Measure(MaxBody);
                    break;
                case PanelId.Map:
                {
                    Vector2 body = mapView.Measure(MaxWidth - 2f * UiKit.Sheet.Pad, MaxBody);
                    v.Width = body.x + 2f * UiKit.Sheet.Pad;
                    v.Height = body.y;
                    break;
                }
                case PanelId.Log:
                    RefreshLog();
                    v.Height = LogHeight();
                    break;
            }
        }

        /// <summary>
        /// Another view in the open sheet (S1): the one that was up fades out over 60 ms, fast at first, pinned to the top
        /// right corner at the size it had (the sheet's edge cuts it as it eases), and the next one comes in from 40 ms over
        /// 120 ms, rising 6 px.
        /// </summary>
        private void SwapViews(PanelId previous, View next, bool animate)
        {
            bool fade = animate && previous != PanelId.None && sheet.IsOpen;
            for (int i = 1; i < views.Length; i++)
            {
                View o = views[i];
                if (o == next || o.Root == null || !o.Root.gameObject.activeSelf)
                { continue; }
                o.Group.blocksRaycasts = false;
                if (fade && o.Id == previous)
                {
                    Vector2 size = o.Root.rect.size;
                    UiMotion.Stop(o.Root);
                    UiKit.Place(o.Root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, size);
                    UiMotion.Alpha(o.Group, 0f, SwapOut, Ease.OutCubic, 0f, o.Hide);
                }
                else
                {
                    UiMotion.Alpha(o.Group, 0f, 0f);
                    o.Root.gameObject.SetActive(false);
                }
            }
            bool wasActive = next.Root.gameObject.activeSelf;
            next.Root.gameObject.SetActive(true);
            UiMotion.Stop(next.Root);
            UiKit.Stretch(next.Root, 0, 0, 0, 0);
            next.Root.SetAsLastSibling();
            next.Group.blocksRaycasts = true;
            if (!fade)
            {
                UiMotion.Alpha(next.Group, 1f, 0f);
                return;
            }
            if (!wasActive)
            {
                next.Group.alpha = 0f;
            }
            // A view still fading out (back and forth) comes back from where it is, risen as far as it is seen.
            next.Root.anchoredPosition = new Vector2(0f, -SwapRise * (1f - next.Group.alpha));
            UiMotion.Alpha(next.Group, 1f, SwapIn, Ease.OutCubic, SwapInDelay);
            UiMotion.Pos(next.Root, Vector2.zero, SwapIn, Ease.OutCubic, SwapInDelay);
        }

        private void BuildView(View v)
        {
            switch (v.Id)
            {
                case PanelId.Upgrades:
                    BuildUpgrades(v);
                    break;
                case PanelId.Skills:
                    BuildWeb(v);
                    break;
                case PanelId.Build:
                    BuildBuild(v);
                    break;
                case PanelId.Recruit:
                    BuildRecruit(v);
                    break;
                case PanelId.Crew:
                    crewList = new CrewList();
                    crewList.Build(host, v.Root, hud);
                    v.Wells.Add(crewList.Well);
                    break;
                case PanelId.Map:
                    mapView = new MapView();
                    mapView.Build(host, v.Root, hud);
                    break;
                case PanelId.Log:
                    BuildLog(v);
                    break;
                case PanelId.Settings:
                    BuildSettings(v);
                    break;
                case PanelId.Goal:
                    BuildGoal(v);
                    break;
            }
        }

        /// <summary>The view is on screen (again): bring it up to date now, so it never shows with stale or empty values.</summary>
        private void EnterView(PanelId id)
        {
            switch (id)
            {
                case PanelId.Upgrades:
                    ShowUpgradeTab(false);
                    break;
                case PanelId.Skills:
                    RefreshWeb();
                    break;
                case PanelId.Build:
                    RefreshBuild();
                    break;
                case PanelId.Recruit:
                    RefreshRecruit();
                    break;
                case PanelId.Crew:
                    crewList.Enter();
                    break;
                case PanelId.Map:
                    mapView.Enter();
                    break;
                case PanelId.Log:
                    RefreshLog();
                    break;
                case PanelId.Settings:
                    RefreshSettings();
                    break;
                case PanelId.Goal:
                    goalTimer = 0f;
                    RefreshGoal();
                    break;
            }
        }

        /// <summary>The crew sheet's title carries the head count (it left the rail's badge; H11). Written when the count changed.</summary>
        private string CrewTitle()
        {
            crewTitleCount = w.Crew.Count;
            return loc.F("panel.crew_n", crewTitleCount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
        }

        public void Tick(float dt, bool slow)
        {
            if (open == PanelId.None)
            { return; }
            if (confirmRow != null && confirmRow.Buy.ConfirmOver)
            {
                EndPurchase();
            }
            if (recruitSwap && UiTime.Now >= recruitSwapUntil)
            {
                EndRecruitSwap();
            }
            if (open == PanelId.Crew)
            {
                if (slow && w.Crew.Count != crewTitleCount)
                {
                    // Someone joined or left: the title counts again and the sheet takes the rows' new height in place.
                    sheet.SetTitle(UiKit.Ic(views[(int)PanelId.Crew].Icon), CrewTitle());
                    CrewResized(UiKit.Sheet.ResizeTime, 0f);
                }
                crewList.Tick(dt, slow);
                return;
            }
            if (open == PanelId.Map)
            {
                mapView.Tick(dt);
                return;
            }
            if (!slow)
            { return; }
            switch (open)
            {
                case PanelId.Upgrades:
                    RefreshUpgrades();
                    break;
                case PanelId.Skills:
                    RefreshWeb();
                    break;
                case PanelId.Build:
                    RefreshBuild();
                    break;
                case PanelId.Recruit:
                    RefreshRecruit();
                    break;
                case PanelId.Log:
                    RefreshLog();
                    break;
                case PanelId.Settings:
                    RefreshSettings();
                    break;
                case PanelId.Goal:
                    RefreshGoal();
                    break;
            }
        }

        /// <summary>Live tooltips inside the sheets: the shortfall under a price that cannot be paid yet.</summary>
        public void FillTip(UiTip tip)
        {
            if (open == PanelId.Upgrades)
            {
                FillUpgradeTip(tip);
            }
            else if (open == PanelId.Recruit)
            {
                FillHireTip(tip);
            }
        }

        /// <summary>
        /// The view is moved to a spot in the mine, and the sheet stays: the spot goes to the middle of the part of the
        /// screen the sheet leaves free, so looking at a place never costs reopening the sheet (Esc and the close
        /// button close it).
        /// </summary>
        public void LookAt(double x, double y)
        {
            float cover = CoveredFromRight;
            Camera cam = host.CameraCtl.Cam;
            double metersPerUnit = 2.0 * cam.orthographicSize * cam.aspect / Mathf.Max(1f, logical.x);
            // A glide, not a cut, its time from the way on screen (critique round 3, C9).
            host.CameraCtl.GlideTo(x + cover * 0.5 * metersPerUnit, y);
        }

        /// <summary>
        /// The tooltip of something inside the sheet's lists stays outside the sheet (to its left, level with the row):
        /// under the pointer it covered the next row's price, which is the number being compared.
        /// </summary>
        public UiTip Outside(UiTip tip)
        {
            return tip.Outside(area);
        }

        // ------------------------------------------------------------------ shared pieces

        /// <summary>A price in the interface's one money format: "$10", "$1,200", "$1.62M".</summary>
        private static string Price(long cents)
        {
            return UiFmt.Money(cents);
        }

        private static string Num(float v, string format)
        {
            return v.ToString(format, CultureInfo.InvariantCulture);
        }

        /// <summary>One line of a sheet with a name on the left: settings, toggles. Returns the strip; controls go on its right.</summary>
        private static RectTransform OptionRow(Transform parent, float y, float height, string label, string caption, bool action = false)
        {
            RectTransform row = UiKit.Rect("Option", parent);
            UiKit.TopStrip(row, 0, 0, y, height);
            Text name = UiKit.Lift(UiKit.Line(row, label, Theme.F15, action ? UiKit.ActionInk : Theme.Bone, TextAnchor.MiddleLeft));
            if (caption == null)
            {
                UiKit.Stretch(name.rectTransform, In, 0, 0, 0);
            }
            else
            {
                UiKit.TopLeft(name.rectTransform, In, height * 0.5f - 22f, 300f, 22f);
                Text sub = UiKit.Caption(row, caption, TextAnchor.MiddleLeft);
                if (action) sub.color = UiKit.ActionDetail;
                UiKit.TopLeft(sub.rectTransform, In, height * 0.5f, 300f, 20f);
            }
            UiKit.DividerBottom(row, In);
            return row;
        }

        /// <summary>Puts a control at the right end of an option row, `right` in from the edge. Returns the x of its left edge from the right.</summary>
        private static float AtRight(RectTransform rt, float right, float width, float height)
        {
            UiKit.Place(rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-right, 0f), new Vector2(width, height));
            return right + width;
        }
    }
}
