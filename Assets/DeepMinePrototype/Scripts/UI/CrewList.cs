using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The crew sheet. Virtualised: only the rows in view exist (a ring of pooled rows, so a row keeps its worker while
    /// it stays on screen), and thousands of workers cost a fixed number of UI objects. The summary is the filter
    /// (all / mining / moving / idle), a row is one 48 px line in a well, its buttons show while the pointer is on it,
    /// and the orders for ticked workers are a bar that slides up only while something is ticked.
    /// The order is one master list sorted by an int key with the worker's id as tie-break, sorted again only when the
    /// sort or the crew changes; a filter is one pass over it, and the rows are re-laid only when what they show changed
    /// (critique round 2, P1): the list no longer reshuffles every second.
    /// Critique round 3: the sheet is as tall as the rows it lists (D1; nobody matching: a small centred block), search
    /// and sort come with the twelfth worker and the team filter with the second team, the bar of orders grows the sheet
    /// in place when the first box is ticked (D4), a filter or a search cross-fades two pools of rows (D13), counts are
    /// quiet and only blocked workers are red, in a "막힘 n" pill of their own (D11), names that repeat carry a quiet
    /// number and every portrait shows its shirt (D9).
    /// The rows scroll on their own canvas and the bars (which move ten times a second) on another.
    /// Storyboard S1 (WP7a): the level is the first thing in a row (a number over a thin XP bar), the best ore the worker
    /// may dig stands where the team chip was, and the list opens strongest first. A level-up never moves a row under the
    /// pointer: the order waits (a quiet ring on the sort button) until the pointer has been off the list for half a
    /// second. S3 (WP7c): a row dragged sideways hands its worker to DragDeploy; the six dots are the grip.
    /// </summary>
    public sealed class CrewList : ITipProvider
    {
        private const float RowHeight = 48f;
        private const float TopHeight = 40f;
        private const float HeadHeight = 32f;
        private const float WellTop = TopHeight + Theme.S12;
        private const float ListTop = WellTop + HeadHeight;
        private const float BulkHeight = 56f;
        private const float BulkGap = Theme.S8;
        /// <summary>The bar of orders grows the sheet in place over this (D4).</summary>
        private const float BulkGrow = 0.14f;
        /// <summary>Under the heads when nobody matches: the sentence and the way back, centred in this.</summary>
        private const float EmptyHeight = 176f;
        private const float EmptyBlockHeight = 128f;
        /// <summary>Search and sort from this many workers, the team filter from two teams (D4).</summary>
        private const int SearchFrom = 12;
        /// <summary>A filter or a search (D13, as the tabs, M7): the old rows out over 90 ms, the new from 35 ms over 90 ms.</summary>
        private const float FadeOut = 0.09f;
        private const float FadeInDelay = 0.035f;
        private const float FadeIn = 0.09f;
        private const float FadeHeight = 24f;
        // The columns from the content inset: checkbox 24, the grip in the 16 px after it, portrait 32, level 36, name
        // 136, best ore 40, state 280, depth 72 (right-aligned), bars 180, actions 108.
        private const float C = UiKit.Sheet.Bleed;
        private const float CheckX = C;
        private const float GripX = C + 24f + 4f;
        private const float PortraitX = C + 24f + 16f;
        /// <summary>From a row's left edge to the middle of its portrait: where the shown drag of the tutorial starts.</summary>
        public const float PortraitCentreX = PortraitX + 16f;
        private const float LevelX = PortraitX + 32f + 12f;
        private const float LevelWidth = 36f;
        private const float NameX = LevelX + LevelWidth + 8f;
        private const float NameWidth = 136f;
        private const float OreX = NameX + NameWidth + 16f;
        private const float OreWidth = 40f;
        private const float OreWell = 28f;
        private const float StateX = OreX + OreWidth + 16f;
        private const float DepthEnd = StateX + 280f + 16f + 72f;
        private const float BarsX = DepthEnd + 16f;
        private const float ActionsX = BarsX + 180f + 16f;
        private const float BarWidth = 180f - Theme.IconSmall - 4f;
        private const float ActionSize = 32f;
        private const float ActionGap = 6f;
        private const float PortraitSize = 32f;
        /// <summary>Width of the columns: the sheet is this plus the 24 px inset on both sides.</summary>
        public const float ContentWidth = ActionsX + 3f * ActionSize + 2f * ActionGap - C;
        private static readonly string[] SortKeys = { "crew.sort_name", "crew.sort_rate", "crew.sort_speed", "crew.sort_state", "crew.sort_level_desc", "crew.sort_level_asc", "crew.sort_levelup_soon", "crew.sort_hired", "resume.until_ore" };
        // Until the new keys are merged into Localization.json the words come from here.
        private static readonly string[] SortKo = { null, null, null, null, "레벨 높은 순", "레벨 낮은 순", "레벨업 임박", "고용 순", null };
        private static readonly string[] SortEn = { null, null, null, null, "Level: high to low", "Level: low to high", "Closest to level-up", "Hire order", null };
        /// <summary>The sort menu (S1b 4): the four level orders, a rule, the four older ones.</summary>
        private static readonly int[] SortMenu = { CrewSorter.LevelDesc, CrewSorter.LevelAsc, CrewSorter.LevelUpSoon, CrewSorter.Hired, -1, CrewSorter.Name, CrewSorter.Rate, CrewSorter.Speed, CrewSorter.State };
        private const float SortWidth = 176f;
        /// <summary>The order waits this long after the pointer left the list (S1 4).</summary>
        private const float PinSeconds = 0.5f;
        private const float LevelFlash = 0.6f;
        private const float BandSeconds = 2f;
        private const float GripRest = 0.35f;
        /// <summary>The well behind the ore: lighter than the list's own, so coal and obsidian still read (S1 warning).</summary>
        private static readonly Color OreWellColor = new Color(0x3E / 255f, 0x4B / 255f, 0x5C / 255f, 1f);
        private static readonly string[] FilterKeys = { "crew.team_all", "crew.f_mining", "crew.f_moving", "crew.f_idle" };
        private static readonly WorkOrderMode[] OrderModes = { WorkOrderMode.Auto, WorkOrderMode.Nearby, WorkOrderMode.Downward, WorkOrderMode.HighValue };
        // One quiet tint per team behind the portrait: the faces are the same drawing, the discs tell the teams apart.
        private static readonly Color[] TeamTints =
        {
            Color.Lerp(Theme.Ink700, Theme.Info, 0.4f), Color.Lerp(Theme.Ink700, Theme.Positive, 0.4f),
            Color.Lerp(Theme.Ink700, Theme.ModeArea, 0.4f), Color.Lerp(Theme.Ink700, new Color(0.91f, 0.63f, 0.48f, 1f), 0.4f)
        };

        /// <summary>
        /// On a row: a press on its plain part that moves 6 px decides once - sideways hands the worker to DragDeploy,
        /// up or down scrolls the list as before. A press on a box or a button only ever scrolls.
        /// </summary>
        private sealed class RowDrag : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            public CrewList List;
            public Row Row;
            private bool plain;
            private DeployGesture gesture;

            public void OnInitializePotentialDrag(PointerEventData e)
            {
                ScrollRect scroll = List.scroller.Scroll;
                scroll.OnInitializePotentialDrag(e);
                gesture = DeployGesture.Undecided;
                plain = false;
                if (e.button != PointerEventData.InputButton.Left)
                { return; }
                GameObject hit = e.pointerPressRaycast.gameObject;
                GameObject control = hit != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) : null;
                plain = control == null || !control.transform.IsChildOf(transform);
                if (plain)
                {
                    // Our own 6 px, not the event system's: the same distance as a drag of the view.
                    e.useDragThreshold = false;
                }
            }

            public void OnBeginDrag(PointerEventData e)
            {
                if (plain)
                { return; }
                gesture = DeployGesture.Scroll;
                List.scroller.Scroll.OnBeginDrag(e);
            }

            public void OnDrag(PointerEventData e)
            {
                if (gesture == DeployGesture.Undecided && plain)
                {
                    DeployGesture g = DeployRules.Classify(e.position - e.pressPosition, DragDeploy.StartPixels);
                    if (g == DeployGesture.Undecided)
                    { return; }
                    gesture = g == DeployGesture.Deploy && List.BeginDeploy(Row) ? DeployGesture.Deploy : DeployGesture.Scroll;
                    if (gesture == DeployGesture.Scroll)
                    {
                        List.scroller.Scroll.OnBeginDrag(e);
                    }
                }
                if (gesture == DeployGesture.Scroll)
                {
                    List.scroller.Scroll.OnDrag(e);
                }
            }

            public void OnEndDrag(PointerEventData e)
            {
                if (gesture == DeployGesture.Scroll)
                {
                    List.scroller.Scroll.OnEndDrag(e);
                }
                gesture = DeployGesture.Undecided;
            }
        }

        private sealed class Row
        {
            public RectTransform Rt;
            public UiHoverTint Hover;
            public UiKit.CheckBox Check;
            public Image Disc;
            public Image Shoulders;
            public MinerPortrait Portrait;
            public Text Name;
            public CanvasGroup Grip;
            public bool GripLit;
            public Text Level;
            public UiKit.Bar Xp;
            public RectTransform OreRt;
            public Image Ore;
            public Image Band;
            public bool BandOn;
            public int SlideDir;
            public float SlideSince;
            public float SlideAt;
            public CrewRowShown Progress;
            public float FlashUntil;
            public Image Dot;
            public int ShownDot = -1;
            public Text State;
            public Text Depth;
            public CanvasGroup Actions;
            public UiKit.UiButton Call;
            public UiKit.UiButton More;
            public UiTip Tip;
            public RectTransform Bars;
            public UiKit.Bar Stamina;
            public Text Power;
            public float DisplayedPower = -1;
            public UiKit.Bar Bag;
            public WorkerAgent Agent;
            public int Index = -1;
            public int Variant = -1;
            public WorkerState ShownState = (WorkerState)(-1);
            public string ShownReason;
            public bool ShownDismissing;
            public int ShownTeam = -1;
            public long ShownDepth = long.MinValue;
            public int ShownSelected = -1;
            public long TipKey = long.MinValue;
        }

        /// <summary>
        /// One set of pooled rows with their bars, faded as one (D13): a filter or a search leaves the old set showing
        /// what it showed while it fades out, and the other set comes in with the new list.
        /// </summary>
        private sealed class Pool
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public RectTransform Bars;
            public readonly List<Row> Rows = new List<Row>();
            public Action Hide;
        }

        private GameWorld w;
        private Localization loc;
        private DeepMineCatalog cat;
        private HudController hud;
        private UiKit.Scroller scroller;
        private UiKit.BodyWell well;
        private Image listFade;
        private readonly Pool[] pools = new Pool[2];
        private Pool live;
        private List<WorkerAgent> filtered = new List<WorkerAgent>();
        private List<WorkerAgent> refiltered = new List<WorkerAgent>();
        private readonly List<WorkerAgent> order = new List<WorkerAgent>();
        private readonly CrewSorter sorter = new CrewSorter();
        private ProgressionRules rules;
        private DragDeploy deploy;
        /// <summary>Level of order[i] when the order was made: who changed since is told by one compare per worker.</summary>
        private int[] orderLevels = new int[64];
        private long orderXpSum;
        private bool sortStale;
        private bool reopened;
        private float lastOnList = -10f;
        private Image sortRing;
        private readonly HashSet<int> bandIds = new HashSet<int>();
        /// <summary>Worker id to where he was in the order before the re-sort, then to the way he moved (CrewRowSlide.Direction).</summary>
        private readonly Dictionary<int, int> bandMove = new Dictionary<int, int>();
        private bool bandMoveOld;
        private float bandUntil;
        private readonly Sprite[] tierOres = new Sprite[16];
        private int orderMode = -1;
        private int orderCount = -1;
        private int orderNextId = -1;
        /// <summary>Second and later bearers of a name: their number (D9), by worker id; worked out when the crew changes.</summary>
        private readonly Dictionary<int, int> ordinals = new Dictionary<int, int>();
        private readonly Dictionary<string, int> nameCounts = new Dictionary<string, int>();
        private readonly HashSet<int> selection = new HashSet<int>();
        private readonly List<WorkerAgent> scratch = new List<WorkerAgent>();
        private readonly string[] stateNames = new string[16];
        private string search = "";
        private int sortMode = CrewSorter.LevelDesc;
        private int towardTier = 1;
        private int teamFilter = -1;
        private int stateFilter;
        private UiKit.Segmented filterSwitch;
        private RectTransform filterTrack;
        private readonly int[] filterCounts = { -1, -1, -1, -1 };
        private readonly string[] teamNames = new string[4];
        private RectTransform searchRect;
        private InputField searchField;
        private UiKit.UiButton searchClear;
        private UiKit.UiButton teamButton;
        private UiKit.UiButton sortButton;
        private UiKit.UiButton blockedPill;
        private int blockedShown = -1;
        private int toolbarShown = -1;
        private int teamsUsed;
        private UiKit.CheckBox headCheck;
        private Text rangeText;
        private RectTransform emptyBlock;
        private CanvasGroup emptyGroup;
        private RectTransform bulkBar;
        private CanvasGroup bulkGroup;
        private Text bulkCount;
        private UiKit.UiButton bulkOrder;
        private bool bulkShown;
        private int bulkCountShown = -1;
        private int selectedInList;
        private float refreshTimer;
        private int lastTotal = -1;
        private int lastCrewCount = -1;
        private int countShown = -1;
        private Row firstRow;
        private Row menuRow;

        /// <summary>The well of the list: the sheet fits it to the body in step with its own size (D1).</summary>
        public UiKit.BodyWell Well
        {
            get { return well; }
        }

        public void Build(IGameUiHost h, RectTransform root, HudController owner)
        {
            w = h.World;
            loc = w.Defs.Loc;
            cat = h.Catalog;
            hud = owner;
            rules = w.Defs.Progression;
            deploy = DragDeploy.Create(h, owner);
            MaterialDatabase mats = w.Defs.Materials;
            for (int i = 1; i < mats.ById.Length; i++)
            {
                // A tier is shown by its first ore (soil, stone, coal, iron, silver, obsidian).
                MaterialDef m = mats.ById[i];
                int tier = m != null ? rules.TierOf(m.Id) : 0;
                if (tier >= 1 && tier < tierOres.Length && tierOres[tier] == null && !string.IsNullOrEmpty(m.IconPath))
                {
                    tierOres[tier] = cat.Sprite(m.IconPath);
                }
            }
            for (int i = 0; i < teamNames.Length; i++)
            {
                // "1팀": a team is never written "T1" (that read as a tool tier beside a name).
                teamNames[i] = loc.F("crew.team_n", i + 1);
            }
            // The summary is the filter: four segments with their head counts, sharing the well's left edge (D3).
            filterSwitch = UiKit.MakeTrackSegmented(root, FilterKeys.Length, 108f, 32f, PickFilter);
            filterTrack = (RectTransform)filterSwitch.Rt.parent;
            UiKit.TopLeft(filterTrack, 0f, 0f, filterTrack.sizeDelta.x, TopHeight);
            for (int i = 0; i < FilterKeys.Length; i++)
            {
                filterSwitch.SetItem(i, null, loc.T(FilterKeys[i]));
                UiKit.Lift(filterSwitch.Items[i].Label);
            }
            filterSwitch.Select(0, true);
            // Blocked workers, the one real trouble (D11): a red pill of their own beside the filter; it shows the idle ones.
            blockedPill = UiKit.Button(root, UiKit.Ic("warning"), "", Theme.F15, ButtonKind.Danger, PickBlocked);
            blockedPill.Tip(loc.T("crew.blocked_title"), null, loc.T("crew.blocked_tip"));
            blockedPill.Rt.gameObject.SetActive(false);
            sortButton = DropButton(root, SortWidth, OpenSortMenu);
            // "The order will change": a still, bone-coloured ring while a level-up waits for the pointer to leave (S1 3).
            sortRing = UiKit.Flat("Waiting", sortButton.Rt, Theme.Bone);
            sortRing.sprite = UiKit.R8Line;
            sortRing.type = Image.Type.Sliced;
            sortRing.raycastTarget = false;
            UiKit.Stretch(sortRing.rectTransform, 0, 0, 0, 0);
            LayoutElement ringOut = sortRing.gameObject.AddComponent<LayoutElement>();
            ringOut.ignoreLayout = true;
            sortRing.enabled = false;
            teamButton = DropButton(root, 124f, OpenTeamMenu);
            InputField field = UiKit.Input(root, UiKit.Ic("search"), loc.T("crew.search"), 200f);
            searchField = field;
            searchRect = (RectTransform)field.transform;
            searchRect.anchorMin = new Vector2(0f, 1f);
            searchRect.anchorMax = new Vector2(1f, 1f);
            searchRect.pivot = new Vector2(0.5f, 1f);
            // A way out of a search that finds nobody: a small "clear" inside the field while it holds text.
            field.textComponent.rectTransform.offsetMax = new Vector2(-(Theme.S8 + 24f + Theme.S4), 0f);
            searchClear = UiKit.IconButton(searchRect, UiKit.Ic("close"), 24f, 16f, ButtonKind.Ghost, () => searchField.text = "");
            UiKit.Place(searchClear.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-Theme.S8, 0f), new Vector2(24f, 24f));
            searchClear.Rt.gameObject.SetActive(false);
            field.onValueChanged.AddListener(OnSearch);
            // The table lies in a well: the column heads at its top, the rows under them (S1).
            well = UiKit.MakeBodyWell(root, 0f, WellTop, 0f, 0f);
            BuildHead(root);
            scroller = UiKit.MakeScroller(root, RowHeight * 2f);
            UiKit.Place(scroller.Root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -ListTop), new Vector2(0f, RowHeight));
            for (int i = 0; i < pools.Length; i++)
            {
                pools[i] = MakePool(i);
            }
            live = pools[0];
            live.Root.gameObject.SetActive(true);
            live.Group.alpha = 1f;
            // The list goes on under the well's lower edge: its last row fades out there instead of being cut (S4, as
            // the log's D7). Clear of the well's rounded corners; shown only while there is more below.
            listFade = UiKit.Flat("Fade", root, Theme.Well);
            listFade.sprite = UiKit.FadeUp;
            listFade.raycastTarget = false;
            UiKit.BottomStrip(listFade.rectTransform, Theme.S8, Theme.S8, 0f, FadeHeight);
            listFade.enabled = false;
            scroller.Scroll.onValueChanged.AddListener(OnScroll);
            BuildEmpty(root);
            BuildBulkBar(root);
            UpdateButtons();
            LayoutToolbar();
        }

        /// <summary>A set of rows on the list's canvas, its bars on a canvas of their own (they change ten times a second).</summary>
        private Pool MakePool(int index)
        {
            Pool p = new Pool();
            p.Root = UiKit.Rect("Rows" + index, scroller.Content);
            UiKit.Stretch(p.Root, 0, 0, 0, 0);
            p.Group = p.Root.gameObject.AddComponent<CanvasGroup>();
            p.Group.alpha = 0f;
            p.Bars = UiKit.Rect("Bars", p.Root);
            UiKit.Stretch(p.Bars, 0, 0, 0, 0);
            UiKit.OwnCanvas(p.Bars, false);
            p.Hide = () =>
            {
                if (!ReferenceEquals(p, live))
                {
                    p.Root.gameObject.SetActive(false);
                }
            };
            p.Root.gameObject.SetActive(false);
            return p;
        }

        /// <summary>Nobody matches: said right under the column heads, centred in a block the sheet shrinks to (D1), with the way back.</summary>
        private void BuildEmpty(RectTransform root)
        {
            emptyBlock = UiKit.Rect("Empty", root);
            UiKit.TopStrip(emptyBlock, 0f, 0f, ListTop + (EmptyHeight - EmptyBlockHeight) * 0.5f, EmptyBlockHeight);
            emptyGroup = emptyBlock.gameObject.AddComponent<CanvasGroup>();
            Image icon = UiKit.Icon(emptyBlock, UiKit.Ic("search"), Theme.IconRail, Theme.Mid);
            UiKit.Place(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(Theme.IconRail, Theme.IconRail));
            Text text = UiKit.Lift(UiKit.Line(emptyBlock, loc.T("crew.none_shown"), Theme.F15, Theme.Mid, TextAnchor.MiddleCenter));
            UiKit.TopStrip(text.rectTransform, 0f, 0f, Theme.IconRow + Theme.S12, 24f);
            UiKit.UiButton clear = UiKit.Button(emptyBlock, null, loc.T("crew.clear_filters"), Theme.F15, ButtonKind.Secondary, ClearFilters);
            UiKit.Place(clear.Rt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -(Theme.IconRow + Theme.S12 + 24f + Theme.S16)), new Vector2(132f, Theme.ControlH));
            emptyBlock.gameObject.SetActive(false);
        }

        /// <summary>Everyone again: no search, every team, every state.</summary>
        private void ClearFilters()
        {
            teamFilter = -1;
            stateFilter = 0;
            filterSwitch.Select(0);
            UpdateButtons();
            if (searchField.text.Length > 0)
            {
                // Clearing the field refilters by itself.
                searchField.text = "";
                return;
            }
            UserRefilter();
        }

        /// <summary>A quiet button that opens a list of choices: its current choice as the label, 8 px before the chevron at its right end (D6).</summary>
        private UiKit.UiButton DropButton(RectTransform root, float width, UnityAction onClick)
        {
            UiKit.UiButton b = UiKit.Button(root, UiKit.Ic("chevron_down"), "", Theme.F15, ButtonKind.Secondary, onClick);
            b.Icon.transform.SetAsLastSibling();
            UiKit.Size(b.Icon, 16f, 16f);
            HorizontalLayoutGroup h = b.Rt.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(12, 8, 0, 0);
            h.spacing = 8;
            UiKit.Flexible(b.Label);
            b.Label.alignment = TextAnchor.MiddleLeft;
            UiKit.Place(b.Rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(width, TopHeight));
            return b;
        }

        private void BuildHead(RectTransform root)
        {
            RectTransform head = UiKit.Rect("Head", root);
            UiKit.TopStrip(head, 0, 0, WellTop, HeadHeight);
            headCheck = UiKit.MakeCheckBox(head, ToggleAll);
            UiKit.TopLeft(headCheck.Button.Rt, CheckX + 12f - 16f, 0f, 32f, 32f);
            headCheck.Button.Tip(loc.T("crew.select_all_tip"));
            HeadCaption(head, Word("crew.col_level", "Lv", "Lv"), LevelX, LevelWidth, TextAnchor.MiddleLeft);
            HeadCaption(head, loc.T("crew.col_worker"), NameX, NameWidth, TextAnchor.MiddleLeft);
            HeadCaption(head, Word("crew.col_ore", "광석", "Ore"), OreX, OreWidth + 16f, TextAnchor.MiddleLeft);
            HeadCaption(head, loc.T("crew.col_state"), StateX, 280f, TextAnchor.MiddleLeft);
            HeadCaption(head, loc.T("crew.col_depth"), DepthEnd - 72f, 72f, TextAnchor.MiddleRight);
            HeadCaption(head, loc.T("crew.col_bars"), BarsX, 180f, TextAnchor.MiddleLeft);
            // How many a search found, only while searching (D10: no "1-16 / 500" counter).
            rangeText = UiKit.Lift(UiKit.Small(head, "", TextAnchor.MiddleRight));
            rangeText.color = Theme.Low;
            UiKit.Place(rangeText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-C, 0f), new Vector2(120f, 0f));
            UiKit.DividerBottom(head, C);
        }

        /// <summary>A key that may not be merged into Localization.json yet: its words until then.</summary>
        private string Word(string key, string ko, string en)
        {
            return loc.Has(key) ? loc.T(key) : (loc.IsKorean ? ko : en);
        }

        private string SortName(int mode)
        {
            if (mode == CrewSorter.TowardLevel)
            {
                // The ladder's tile (S5 4): "to Coal Lv 20". Built when the sort is chosen, not per frame.
                MaterialDef ore = CrewLadderLogic.OreOfTier(w.Defs, towardTier);
                string goal = (ore != null ? ore.Name(loc.IsKorean) + " " : "") + "Lv " + sorter.TargetLevel.ToString(CultureInfo.InvariantCulture);
                return loc.Has(SortKeys[mode]) ? loc.F(SortKeys[mode], goal) : goal;
            }
            return Word(SortKeys[mode], SortKo[mode], SortEn[mode]);
        }

        private static void HeadCaption(RectTransform head, string text, float x, float width, TextAnchor anchor)
        {
            Text t = UiKit.Lift(UiKit.Caption(head, text, anchor));
            UiKit.TopLeft(t.rectTransform, x, 0f, width, HeadHeight);
        }

        /// <summary>Orders for the ticked workers. It lies under the sheet's lower edge until someone is ticked, then slides up into its place.</summary>
        private void BuildBulkBar(RectTransform root)
        {
            bulkBar = UiKit.Rect("Bulk", root);
            UiKit.BottomStrip(bulkBar, 0, 0, 0, BulkHeight);
            bulkBar.anchoredPosition = new Vector2(0f, -(BulkHeight + Theme.S24));
            // Own canvas: its slide re-batches the bar, not the sheet.
            UiKit.OwnCanvas(bulkBar, true);
            bulkGroup = bulkBar.gameObject.AddComponent<CanvasGroup>();
            bulkGroup.alpha = 0f;
            bulkGroup.blocksRaycasts = false;
            bulkGroup.interactable = false;
            // A band like the sheet's header over the end of the list, with controls on it.
            Image bg = UiKit.Panel("Bg", bulkBar, Theme.SheetHeader);
            UiKit.Stretch(bg.rectTransform, 0, 0, 0, 0);
            UiKit.Outline(bulkBar, 12);
            bulkCount = UiKit.Lift(UiKit.Bold(bulkBar, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft));
            bulkCount.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(bulkCount.rectTransform, Theme.S16, 0f, 120f, BulkHeight);
            UiKit.UiButton clear = UiKit.Button(bulkBar, null, loc.T("crew.select_none"), Theme.F15, ButtonKind.Ghost, ClearSelection);
            clear.SetFg(Theme.Mid, Theme.Bone);
            UiKit.TopLeft(clear.Rt, Theme.S16 + 112f, Theme.S8, Mathf.Ceil(clear.Label.preferredWidth) + 2f * Theme.S12, Theme.ControlH);
            float right = Theme.S8;
            bulkOrder = BulkButton(ref right, "chevron_down", loc.T("crew.order_menu"), OpenBulkOrderMenu);
            bulkOrder.Icon.transform.SetAsLastSibling();
            BulkButton(ref right, "play", loc.T("crew.resume_group"), () => ForSelected(2));
            BulkButton(ref right, "stop", loc.T("crew.stop_group"), () => ForSelected(1));
            BulkButton(ref right, "call", loc.T("crew.call_group"), () => ForSelected(0));
        }

        private UiKit.UiButton BulkButton(ref float right, string icon, string label, UnityAction onClick)
        {
            UiKit.UiButton b = UiKit.Button(bulkBar, UiKit.Ic(icon), label, Theme.F15, ButtonKind.Secondary, onClick);
            float width = Theme.S12 + Theme.IconInline + Theme.S8 + Mathf.Ceil(b.Label.preferredWidth) + Theme.S12;
            UiKit.Place(b.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-right, 0f), new Vector2(width, Theme.ControlH));
            right += width + Theme.S8;
            return b;
        }

        // ------------------------------------------------------------------ size

        /// <summary>
        /// The body height for what the list shows (D1): the top row, the heads, one row per worker that passes the
        /// filters (or the small "nobody" block), and the bar of orders while it is up (D4: no band kept for it), within
        /// maxBody. A sheet at the screen's limit lays the bar over the end of the list, and the well ends above it.
        /// </summary>
        public float Measure(float maxBody)
        {
            float content = ListTop + (filtered.Count == 0 ? EmptyHeight : filtered.Count * RowHeight);
            float bar = bulkShown ? BulkGap + BulkHeight : 0f;
            // The well and the list end above the bar while it is up, whether the sheet grew for it or not.
            if (well.Bottom != bar)
            {
                well.Bottom = bar;
                UiKit.BottomStrip(listFade.rectTransform, Theme.S8, Theme.S8, bar, FadeHeight);
            }
            // The list's view is as tall as the tallest sheet allows, whatever the sheet's height now: the sheet's own
            // edge cuts it. A list that shrinks (D1) then keeps its old rows in view while they fade (D13), cut by the
            // sheet's lower edge as it rises, instead of a view that is small at once over an empty well.
            float view = Mathf.Max(RowHeight, maxBody - ListTop - bar);
            if (scroller.Root.sizeDelta.y != view)
            {
                scroller.Root.sizeDelta = new Vector2(0f, view);
            }
            return Mathf.Min(maxBody, content + bar);
        }

        // ------------------------------------------------------------------ controls

        private void UpdateButtons()
        {
            teamButton.SetText(loc.F("crew.team", teamFilter < 0 ? loc.T("crew.team_all") : teamNames[teamFilter]));
            sortButton.SetText(loc.F("crew.sort", SortName(sortMode)));
        }

        /// <summary>
        /// The top row for the crew as it is (D4): the filter always, the "막힘" pill while someone is blocked, search and
        /// sort from the twelfth worker, the team filter from the second team (or while one is chosen, or a search runs).
        /// Laid out again only when what shows changed.
        /// </summary>
        private void LayoutToolbar()
        {
            int crew = w.Crew.Count;
            bool searchOn = crew >= SearchFrom || search.Length > 0;
            bool teamOn = teamsUsed >= 2 || teamFilter >= 0;
            int blocked = blockedShown > 0 ? 1 : 0;
            // A sort the ladder chose shows its label (and the way back) even for a crew too small for the sort menu.
            bool sortOn = searchOn || sortMode == CrewSorter.TowardLevel;
            int key = (searchOn ? 1 : 0) + (teamOn ? 2 : 0) + blocked * 4 + (sortOn ? 8 : 0);
            if (key == toolbarShown)
            { return; }
            toolbarShown = key;
            float left = filterTrack.sizeDelta.x + Theme.S12;
            if (blocked == 1)
            {
                UiKit.Place(blockedPill.Rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(left, 0f), new Vector2(blockedPill.Rt.sizeDelta.x, TopHeight));
                left += blockedPill.Rt.sizeDelta.x + Theme.S12;
            }
            float right = 0f;
            sortButton.Rt.gameObject.SetActive(sortOn);
            if (sortOn)
            {
                sortButton.Rt.anchoredPosition = new Vector2(-right, 0f);
                right += sortButton.Rt.sizeDelta.x + Theme.S8;
            }
            teamButton.Rt.gameObject.SetActive(teamOn);
            if (teamOn)
            {
                teamButton.Rt.anchoredPosition = new Vector2(-right, 0f);
                right += teamButton.Rt.sizeDelta.x + Theme.S8;
            }
            searchRect.gameObject.SetActive(searchOn);
            searchRect.offsetMin = new Vector2(left, -TopHeight);
            searchRect.offsetMax = new Vector2(-right, 0f);
        }

        /// <summary>The pill's count, written when it changed; its width follows its words.</summary>
        private void ShowBlocked(int n)
        {
            if (n == blockedShown)
            { return; }
            bool was = blockedShown > 0;
            blockedShown = n;
            blockedPill.Rt.gameObject.SetActive(n > 0);
            if (n > 0)
            {
                blockedPill.SetText(loc.F("crew.blocked_n", n.ToString("N0", CultureInfo.InvariantCulture)));
                blockedPill.Rt.sizeDelta = new Vector2(Theme.S12 + Theme.IconInline + Theme.S8 + Mathf.Ceil(blockedPill.Label.preferredWidth) + Theme.S12, TopHeight);
                if (was)
                {
                    // Same place, new width: the search field after it moves with it.
                    toolbarShown = -1;
                }
            }
            LayoutToolbar();
        }

        /// <summary>The pill leads to the waiting ones, where the blocked are counted.</summary>
        private void PickBlocked()
        {
            PickFilter(3);
        }

        private void PickFilter(int index)
        {
            if (index == stateFilter)
            { return; }
            stateFilter = index;
            filterSwitch.Select(index);
            UserRefilter();
        }

        private void OnSearch(string s)
        {
            search = (s ?? "").Trim();
            bool has = !string.IsNullOrEmpty(s);
            if (searchClear.Rt.gameObject.activeSelf != has)
            {
                searchClear.Rt.gameObject.SetActive(has);
            }
            UserRefilter();
        }

        private void OnScroll(Vector2 position)
        {
            Layout();
        }

        private void OpenTeamMenu()
        {
            PopupMenu m = hud.Menu;
            m.Begin();
            for (int t = -1; t <= 3; t++)
            {
                int team = t;
                m.Add(null, t < 0 ? loc.T("crew.team_all") : teamNames[t], () =>
                {
                    teamFilter = team;
                    UpdateButtons();
                    UserRefilter();
                }, true, teamFilter == t, false);
            }
            m.Show(teamButton.Rt, 124f, false);
        }

        private void OpenSortMenu()
        {
            PopupMenu m = hud.Menu;
            m.Begin();
            for (int i = 0; i < SortMenu.Length; i++)
            {
                int mode = SortMenu[i];
                if (mode < 0)
                {
                    m.AddRule();
                    continue;
                }
                m.Add(null, SortName(mode), () =>
                {
                    sortMode = mode;
                    UpdateButtons();
                    UserRefilter();
                }, true, sortMode == mode, false);
            }
            m.Show(sortButton.Rt, SortWidth, false);
        }

        /// <summary>How the ticked workers pick their work (automation screenshots open it too).</summary>
        public void OpenBulkOrderMenu()
        {
            PopupMenu m = hud.Menu;
            m.Begin();
            for (int i = 0; i < OrderModes.Length; i++)
            {
                WorkOrderMode mode = OrderModes[i];
                m.Add(null, loc.T("order." + mode), () => SetOrderForSelected(mode), true, null, false);
            }
            m.Show(bulkOrder.Rt, 200f, true);
        }

        /// <summary>The header box: everything in the list ticked, or nothing.</summary>
        private void ToggleAll()
        {
            if (selectedInList >= filtered.Count && filtered.Count > 0)
            {
                ClearSelection();
                return;
            }
            SelectAllShown();
        }

        public void SelectAllShown()
        {
            for (int i = 0; i < filtered.Count; i++)
            {
                selection.Add(filtered[i].Id);
            }
            SelectionChanged();
        }

        public void ClearSelection()
        {
            selection.Clear();
            SelectionChanged();
        }

        private void ToggleRow(Row r)
        {
            if (r.Agent == null)
            { return; }
            if (!selection.Remove(r.Agent.Id))
            {
                selection.Add(r.Agent.Id);
            }
            SelectionChanged();
        }

        /// <summary>Ticks changed: the header box, the rows in view and the bar of orders follow.</summary>
        private void SelectionChanged()
        {
            int n = 0;
            for (int i = 0; i < filtered.Count; i++)
            {
                if (selection.Contains(filtered[i].Id))
                {
                    n++;
                }
            }
            selectedInList = n;
            headCheck.Set(selection.Count == 0 ? 0 : (n >= filtered.Count && n > 0 ? 1 : 2));
            List<Row> rows = live.Rows;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                if (r.Agent == null)
                { continue; }
                int sel = selection.Contains(r.Agent.Id) ? 1 : 0;
                if (sel != r.ShownSelected)
                {
                    r.ShownSelected = sel;
                    r.Check.Set(sel);
                }
            }
            if (selection.Count != bulkCountShown)
            {
                bulkCountShown = selection.Count;
                if (selection.Count > 0)
                {
                    bulkCount.text = loc.F("crew.selected", selection.Count.ToString("N0", CultureInfo.InvariantCulture));
                }
            }
            bool show = selection.Count > 0;
            if (show == bulkShown)
            { return; }
            bulkShown = show;
            // Clicks follow at once; the slide is only seen. The sheet grows in place to make room for the bar (D4).
            bulkGroup.blocksRaycasts = show;
            bulkGroup.interactable = show;
            UiMotion.Alpha(bulkGroup, show ? 1f : 0f, show ? Theme.SheetIn : Theme.SheetOut, show ? Ease.OutCubic : Ease.InCubic);
            UiMotion.Pos(bulkBar, new Vector2(0f, show ? 0f : -(BulkHeight + Theme.S24)), show ? Theme.SheetIn : Theme.SheetOut, show ? Ease.OutCubic : Ease.InCubic);
            hud.Panels.CrewResized(BulkGrow, 0f);
            Layout();
        }

        private void CollectSelected(List<WorkerAgent> into)
        {
            into.Clear();
            List<WorkerAgent> crew = w.Crew.Workers;
            for (int i = 0; i < crew.Count; i++)
            {
                if (selection.Contains(crew[i].Id))
                {
                    into.Add(crew[i]);
                }
            }
        }

        /// <summary>what: 0 call, 1 stop, 2 resume.</summary>
        private void ForSelected(int what)
        {
            CollectSelected(scratch);
            if (scratch.Count > 0)
            {
                w.NoteIntervention(what == 0 ? InterventionKind.Call : InterventionKind.Order);
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                if (what == 0)
                {
                    w.Crew.Call(scratch[i]);
                }
                else if (what == 1)
                {
                    w.Crew.StopWork(scratch[i]);
                }
                else
                {
                    w.Crew.ResumeWork(scratch[i]);
                }
            }
            scratch.Clear();
            Rebind();
        }

        private void SetOrderForSelected(WorkOrderMode mode)
        {
            CollectSelected(scratch);
            if (scratch.Count > 0)
            {
                w.NoteIntervention(InterventionKind.Order);
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                w.Crew.SetOrder(scratch[i], mode);
            }
            scratch.Clear();
            Rebind();
        }

        // ------------------------------------------------------------------ rows

        private Row MakeRow(Pool pool)
        {
            Row r = new Row();
            r.Rt = UiKit.Rect("CrewRow", pool.Root);
            r.Rt.anchorMin = new Vector2(0f, 1f);
            r.Rt.anchorMax = new Vector2(1f, 1f);
            r.Rt.pivot = new Vector2(0.5f, 1f);
            r.Rt.sizeDelta = new Vector2(0f, RowHeight);
            // Under the bars layer, which stays the last child.
            r.Rt.SetSiblingIndex(pool.Root.childCount - 2);
            Image fill = UiKit.Control("Fill", r.Rt, Color.white);
            UiKit.Stretch(fill.rectTransform, 0, 1, 0, 0);
            // The worker's numbers, beside the sheet and level with the row: under the pointer it hid the next row's box and name.
            r.Tip = hud.Panels.Outside(UiTip.Set(r.Rt.gameObject, null));
            r.Tip.Provider = this;
            r.Check = UiKit.MakeCheckBox(r.Rt, () => ToggleRow(r));
            UiKit.Place(r.Check.Button.Rt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(CheckX + 12f - 16f, 0f), new Vector2(32f, 32f));
            r.Disc = UiKit.Pill("Disc", r.Rt, Theme.Ink700);
            r.Disc.sprite = UiKit.CircleSprite;
            r.Disc.type = Image.Type.Simple;
            r.Disc.raycastTarget = false;
            UiKit.Place(r.Disc.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(PortraitX, 0f), new Vector2(PortraitSize, PortraitSize));
            // The shirt under the face (D9): every face is the same drawing, the shirt's colour tells them apart.
            r.Shoulders = UiKit.Shoulders(r.Disc.transform, PortraitSize);
            r.Portrait = MinerPortrait.Badge(r.Disc.transform, PortraitSize);
            // The grip (S3): six quiet dots between the box and the face say "this row can be taken"; brighter under the pointer.
            RectTransform grip = UiKit.Rect("Grip", r.Rt);
            UiKit.Place(grip, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(GripX, 0f), new Vector2(8f, 14f));
            r.Grip = grip.gameObject.AddComponent<CanvasGroup>();
            r.Grip.alpha = GripRest;
            r.Grip.blocksRaycasts = false;
            for (int i = 0; i < 6; i++)
            {
                Image dot = UiKit.Flat("Dot", grip, Theme.Mid);
                dot.raycastTarget = false;
                UiKit.TopLeft(dot.rectTransform, (i % 2) * 5f, (i / 2) * 5f + 1f, 2f, 2f);
            }
            // Moved rows carry a bone band at the left edge for two seconds after the order changed (S1 4).
            r.Band = UiKit.Flat("Moved", r.Rt, Theme.Bone);
            r.Band.raycastTarget = false;
            UiKit.Place(r.Band.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, -8f));
            r.Band.enabled = false;
            // The level leads the row: the number, and under it how far the next one is (S1 2).
            r.Level = UiKit.Lift(UiKit.Bold(r.Rt, "", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft));
            r.Level.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(r.Level.rectTransform, LevelX, 4f, LevelWidth, 28f);
            r.Xp = UiKit.MakeBar(r.Rt, Theme.Mid);
            UiKit.TopLeft(UiKit.BarRect(r.Xp), LevelX, 35f, LevelWidth, 3f);
            r.Name = UiKit.Lift(UiKit.Bold(r.Rt, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft));
            r.Name.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(r.Name.rectTransform, NameX, 0f, NameWidth, RowHeight);
            // The best ore this worker may dig, on a well light enough for the dark ones.
            Image oreWell = UiKit.Round4("Ore", r.Rt, OreWellColor);
            oreWell.raycastTarget = false;
            UiKit.Place(oreWell.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(OreX, 0f), new Vector2(OreWell, OreWell));
            r.Ore = UiKit.Icon(oreWell.transform, null, OreWell - 4f, Color.white);
            r.OreRt = r.Ore.rectTransform;
            UiKit.Place(r.OreRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(OreWell - 4f, OreWell - 4f));
            RowDrag drag = r.Rt.gameObject.AddComponent<RowDrag>();
            drag.List = this;
            drag.Row = r;
            // A red dot before a blocked worker's state: the one trouble that needs the player (D11).
            r.Dot = UiKit.Pill("Dot", r.Rt, Theme.Danger);
            r.Dot.sprite = UiKit.CircleSprite;
            r.Dot.type = Image.Type.Simple;
            r.Dot.raycastTarget = false;
            UiKit.Place(r.Dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(StateX, 0f), new Vector2(6f, 6f));
            r.State = UiKit.Lift(UiKit.Line(r.Rt, "", Theme.F15, Theme.Mid, TextAnchor.MiddleLeft));
            UiKit.TopLeft(r.State.rectTransform, StateX, 0f, 280f, RowHeight);
            r.Depth = UiKit.Lift(UiKit.Small(r.Rt, "", TextAnchor.MiddleRight));
            UiKit.TopLeft(r.Depth.rectTransform, DepthEnd - 72f, 0f, 72f, RowHeight);
            // What can be done with this one worker: shown while the pointer is on the row, clickable all the time.
            RectTransform actions = UiKit.Rect("Actions", r.Rt);
            UiKit.Place(actions, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(ActionsX, 0f), new Vector2(3f * ActionSize + 2f * ActionGap, ActionSize));
            r.Actions = actions.gameObject.AddComponent<CanvasGroup>();
            r.Call = RowAction(actions, 0, "call", loc.T("crew.call_group"), loc.T("crew.call_tip"), () => CallRow(r));
            RowAction(actions, 1, "eye", loc.T("crew.locate"), loc.T("crew.locate_tip"), () => LocateRow(r));
            r.More = RowAction(actions, 2, "menu", loc.T("menu.more"), loc.T("crew.more_tip"), () => OpenRowMenu(r));
            // While its menu is open the opener stands raised (M11).
            r.More.SetSelectedColors(Theme.ControlSelected, Theme.Bone);
            r.Hover = r.Rt.gameObject.AddComponent<UiHoverTint>();
            r.Hover.Init(fill, UiKit.RowRest, UiKit.RowHover, r.Actions);
            UiKit.DividerBottom(r.Rt, C);
            r.Bars = UiKit.Rect("RowBars", pool.Bars);
            r.Bars.anchorMin = new Vector2(0f, 1f);
            r.Bars.anchorMax = new Vector2(0f, 1f);
            r.Bars.pivot = new Vector2(0f, 1f);
            r.Bars.sizeDelta = new Vector2(Theme.IconSmall + 4f + BarWidth, RowHeight);
            // Bar icons are the 16 px tier, each centred on its bar.
            Image primary = UiKit.Icon(r.Bars, UiKit.Ic(w.ContinuousMining ? "dig_power" : "heart"), Theme.IconSmall, Theme.Positive);
            UiKit.TopLeft(primary.rectTransform, 0f, 9f, Theme.IconSmall, Theme.IconSmall);
            if (w.ContinuousMining)
            {
                r.Power = UiKit.Line(r.Bars, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft);
                UiKit.TopLeft(r.Power.rectTransform, Theme.IconSmall + 4f, 5f, BarWidth, 20f);
            }
            else
            {
                r.Stamina = UiKit.MakeBar(r.Bars, Theme.Positive);
                UiKit.TopLeft(UiKit.BarRect(r.Stamina), Theme.IconSmall + 4f, 14f, BarWidth, 6f);
            }
            Image pack = UiKit.Icon(r.Bars, UiKit.Ic("backpack"), Theme.IconSmall, Theme.Mid);
            UiKit.TopLeft(pack.rectTransform, 0f, 25f, Theme.IconSmall, Theme.IconSmall);
            r.Bag = UiKit.MakeBar(r.Bars, Theme.Amber);
            UiKit.TopLeft(UiKit.BarRect(r.Bag), Theme.IconSmall + 4f, 30f, BarWidth, 6f);
            return r;
        }

        private static UiKit.UiButton RowAction(RectTransform actions, int slot, string icon, string title, string desc, UnityAction onClick)
        {
            UiKit.UiButton b = UiKit.IconButton(actions, UiKit.Ic(icon), ActionSize, Theme.IconInline, ButtonKind.Ghost, onClick);
            UiKit.TopLeft(b.Rt, slot * (ActionSize + ActionGap), 0f, ActionSize, ActionSize);
            // Above the button, right edges level, 8 px off: it covers neither its own row's bars nor the row below (S6).
            b.Tip(title, null, desc).At(TipSide.AboveRight);
            return b;
        }

        private void CallRow(Row r)
        {
            if (r.Agent != null)
            {
                w.NoteIntervention(InterventionKind.Call);
                w.Crew.Call(r.Agent);
            }
        }

        /// <summary>Shows where the worker is: in the middle of what the sheet leaves free, and the sheet stays.</summary>
        private void LocateRow(Row r)
        {
            if (r.Agent == null)
            { return; }
            hud.Panels.LookAt(r.Agent.Motor.X, r.Agent.Motor.Y + 0.6);
        }

        /// <summary>The search field and the buttons of the first row in view, for input checks and the recorder.</summary>
        public RectTransform ProbeRect(string id)
        {
            bool row = firstRow != null && firstRow.Agent != null;
            switch (id)
            {
                case "crew_search":
                    return searchRect.gameObject.activeSelf ? searchRect : null;
                case "crew_row0_call":
                    return row ? firstRow.Call.Rt : null;
                case "crew_row0_check":
                    return row ? firstRow.Check.Button.Rt : null;
                case "crew_filter1":
                    return filterSwitch.Items[1].Rt;
                case "crew_row0_more":
                    return row ? firstRow.More.Rt : null;
                case "crew_sort":
                    return sortButton.Rt.gameObject.activeSelf ? sortButton.Rt : null;
                default:
                    return null;
            }
        }

        /// <summary>For screenshots: the first row as it looks under the pointer, and its menu.</summary>
        public void OpenFirstRowMenu()
        {
            if (firstRow == null || firstRow.Agent == null)
            { return; }
            HoverFirstRow(true);
            OpenRowMenu(firstRow);
        }

        /// <summary>For screenshots: shows the first row as it looks under the pointer (its buttons), or puts it back.</summary>
        public void HoverFirstRow(bool on)
        {
            if (firstRow == null)
            { return; }
            if (on)
            {
                firstRow.Hover.OnPointerEnter(null);
            }
            else
            {
                firstRow.Hover.OnPointerExit(null);
            }
        }

        /// <summary>For screenshots: 0 everyone, 1 mining, 2 moving, 3 idle.</summary>
        public void SetStateFilter(int index)
        {
            PickFilter(index);
        }

        /// <summary>For screenshots and the tour: 0 name, 1 mining rate, 2 move speed, 3 state, 4 level high first (the default), 5 low first, 6 next level-up, 7 hiring order.</summary>
        public void SetSort(int mode)
        {
            sortMode = Mathf.Clamp(mode, 0, SortKeys.Length - 1);
            UpdateButtons();
            UserRefilter();
        }

        /// <summary>
        /// The upgrade sheet's ladder tile (S5 4): whoever has the least XP left to that ore's level is the first row;
        /// workers who mine it already come last. tier 1..MaxTier.
        /// </summary>
        public void SortTowardTier(int tier)
        {
            towardTier = Mathf.Clamp(tier, 1, rules.MaxTier);
            sorter.TargetLevel = rules.RequiredLevelOfTier(towardTier);
            sortMode = CrewSorter.TowardLevel;
            // The same mode with another goal is another order.
            orderMode = -1;
            scroller.Content.anchoredPosition = Vector2.zero;
            UpdateButtons();
            UserRefilter();
        }

        /// <summary>For tests and screenshots: the sort in use (CrewSorter constants).</summary>
        public int SortMode
        {
            get { return sortMode; }
        }

        /// <summary>For screenshots: what a typed name does (the run does not produce operating-system text input).</summary>
        public void SetSearch(string text)
        {
            searchField.text = text;
        }

        /// <summary>For screenshots: ticks the first n workers of the list.</summary>
        public void SelectFirst(int n)
        {
            for (int i = 0; i < n && i < filtered.Count; i++)
            {
                selection.Add(filtered[i].Id);
            }
            SelectionChanged();
        }

        /// <summary>
        /// Everything else one worker can be told: stop or resume, how to pick work, team, dismissal. Every row has its
        /// glyph column; the ways to pick work are a group of radio dots (S9). While it is open the row stays lit and
        /// its opener raised (M11).
        /// </summary>
        private void OpenRowMenu(Row row)
        {
            WorkerAgent a = row.Agent;
            if (a == null || a.Dismissed)
            { return; }
            PopupMenu m = hud.Menu;
            bool stopped = a.OrderStopped || a.State == WorkerState.WaitingNearPlayer;
            m.BeginWithIcons();
            m.Add(UiKit.Ic(stopped ? "play" : "stop"), loc.T(stopped ? "crew.resume_group" : "crew.stop_group"), () =>
            {
                w.NoteIntervention(InterventionKind.Order);
                if (stopped)
                {
                    w.Crew.ResumeWork(a);
                }
                else
                {
                    w.Crew.StopWork(a);
                }
                Rebind();
            }, true, null, false);
            m.AddNote(loc.T("crew.order_title"));
            for (int i = 0; i < OrderModes.Length; i++)
            {
                WorkOrderMode mode = OrderModes[i];
                m.Add(UiKit.Ic(a.Order == mode ? "radio_on" : "radio_off"), loc.T("order." + mode), () =>
                {
                    w.NoteIntervention(InterventionKind.Order);
                    w.Crew.SetOrder(a, mode);
                    Rebind();
                }, true, a.Order == mode, false);
            }
            m.Add(UiKit.Ic("team"), loc.F("crew.team_next", teamNames[a.Team & 3], teamNames[(a.Team + 1) & 3]), () =>
            {
                a.Team = (a.Team + 1) % 4;
                Rebind();
            }, true, null, false);
            // Apart from the rest, and asked about first: a dismissal is not taken back.
            m.AddRule();
            m.Add(UiKit.Ic("dismiss"), loc.T("crew.fire"), () => AskDismiss(a), !a.Dismissing, null, true);
            m.Show(row.More.Rt, 240f, false);
            ReleaseMenuRow();
            menuRow = row;
            row.Hover.Hold(true);
            row.More.SetSelected(true);
        }

        /// <summary>The menu went: the row follows the pointer again and its opener comes down.</summary>
        private void ReleaseMenuRow()
        {
            if (menuRow == null)
            { return; }
            menuRow.Hover.Hold(false);
            menuRow.More.SetSelected(false);
            menuRow = null;
        }

        private void AskDismiss(WorkerAgent a)
        {
            hud.Front.Ask(loc.F("crew.fire_title", a.Name(loc.IsKorean)), loc.T("crew.fire_body"), loc.T("crew.fire"), () =>
            {
                if (a.Dismissed || a.Dismissing)
                { return; }
                w.NoteIntervention(InterventionKind.Dismiss);
                w.Crew.Dismiss(a);
                Rebind();
            });
        }

        // ------------------------------------------------------------------ list

        /// <summary>The sheet is on screen again: the list is brought up to date at once.</summary>
        public void Enter()
        {
            refreshTimer = 1f;
            if (hud.CrewTrouble && stateFilter != 3)
            {
                // The red dot on the rail said someone is blocked: the sheet opens on those who are waiting.
                stateFilter = 3;
                filterSwitch.Select(3, true);
                scroller.Content.anchoredPosition = Vector2.zero;
            }
            // Shown anew: every row is laid out again even if the membership is what it was, and levels reached while the
            // sheet was away are sorted in at once (rows whose ore stage changed carry the band for two seconds).
            reopened = true;
            lastOnList = -10f;
            List<Row> shownRows = live.Rows;
            for (int i = 0; i < shownRows.Count; i++)
            {
                // A row that was under the pointer when the sheet closed never heard the pointer leave.
                shownRows[i].Hover.OnPointerExit(null);
            }
            if (sortMode == CrewSorter.LevelUpSoon || sortMode == CrewSorter.TowardLevel)
            {
                sortStale = true;
            }
            for (int i = 0; !sortStale && CrewSorter.FollowsLevel(sortMode) && i < order.Count && i < orderLevels.Length; i++)
            {
                sortStale = order[i].Level != orderLevels[i];
            }
            lastTotal = -1;
            filtered.Clear();
            Refilter(false);
            // "Reopened" is about the order found on opening only: a level reached from now on is a re-sort seen happening.
            reopened = false;
        }

        /// <summary>
        /// The master order: every worker by the current sort, ties by id. Sorted again only when the sort or the crew
        /// changed (a hire or a departure moves the count or the next id), never because a state or a number moved.
        /// </summary>
        private bool EnsureOrder()
        {
            List<WorkerAgent> crew = w.Crew.Workers;
            bool crewChanged = crew.Count != orderCount || w.Crew.NextId != orderNextId;
            // A level-up re-sorts only once the pointer is off the list (S1 3): the row being read stays where it is.
            bool levels = sortStale && !Pinned;
            if (sortMode == orderMode && !crewChanged && !levels)
            { return false; }
            if (levels && sortMode == orderMode && !crewChanged)
            {
                MarkMoved();
            }
            orderMode = sortMode;
            orderCount = crew.Count;
            orderNextId = w.Crew.NextId;
            if (crewChanged)
            {
                CountNames(crew);
            }
            sorter.Sort(crew, sortMode, loc.IsKorean, rules, order);
            if (bandMoveOld)
            {
                // Which way each marked worker went: his row settles in from that side (S1 4).
                bandMoveOld = false;
                for (int i = 0; i < order.Count; i++)
                {
                    int was;
                    if (bandMove.TryGetValue(order[i].Id, out was))
                    {
                        bandMove[order[i].Id] = CrewRowSlide.Direction(was, i);
                    }
                }
            }
            if (orderLevels.Length < order.Count)
            {
                orderLevels = new int[Mathf.NextPowerOfTwo(order.Count)];
            }
            orderXpSum = 0;
            for (int i = 0; i < order.Count; i++)
            {
                orderLevels[i] = order[i].Level;
                orderXpSum += order[i].XpMilli;
            }
            sortStale = false;
            reopened = false;
            return true;
        }

        /// <summary>The pointer is on the list (or was within half a second), a menu is open or a worker is being dragged: the order holds.</summary>
        private bool Pinned
        {
            get { return deploy.Busy || hud.Menu.IsOpen || UiTime.Now - lastOnList < PinSeconds; }
        }

        /// <summary>
        /// Before a level re-sort: who moved. While the sheet was open, every worker whose level changed; after it was
        /// away, only those whose ore stage changed (S1 table). At most 64 are remembered - more than a screen of rows.
        /// </summary>
        private void MarkMoved()
        {
            bandIds.Clear();
            bandMove.Clear();
            for (int i = 0; i < order.Count && bandIds.Count < 64; i++)
            {
                WorkerAgent a = order[i];
                if (a.Level == orderLevels[i])
                { continue; }
                if (reopened && rules.TierOfLevel(orderLevels[i]) == a.Tier)
                { continue; }
                bandIds.Add(a.Id);
                // A sheet just reopened shows the new order as it is: only a re-sort seen happening slides.
                if (!reopened)
                {
                    bandMove[a.Id] = i;
                }
            }
            bandMoveOld = bandMove.Count > 0;
            bandUntil = bandIds.Count > 0 ? UiTime.Now + BandSeconds : 0f;
        }

        /// <summary>
        /// Names that repeat (D9, display only: the names themselves are the game's): the first bearer, in hiring order,
        /// keeps it as it is, the next ones show "2", "3" after it. Worked out when the crew changes.
        /// </summary>
        private void CountNames(List<WorkerAgent> crew)
        {
            ordinals.Clear();
            nameCounts.Clear();
            bool korean = loc.IsKorean;
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                string name = a.Name(korean);
                int n;
                nameCounts.TryGetValue(name, out n);
                n++;
                nameCounts[name] = n;
                if (n > 1)
                {
                    ordinals[a.Id] = n;
                }
            }
        }

        /// <summary>The name as the list shows it: with its quiet number when it is the second or later of that name.</summary>
        private string ShownName(WorkerAgent a)
        {
            string name = a.Name(loc.IsKorean);
            int n;
            if (!ordinals.TryGetValue(a.Id, out n))
            { return name; }
            return name + " <color=" + Theme.LowHex + ">" + n.ToString(CultureInfo.InvariantCulture) + "</color>";
        }

        /// <summary>The player changed a filter, the search or the sort: back to the top, and the two lists cross-fade (D13).</summary>
        private void UserRefilter()
        {
            Refilter(true);
        }

        /// <summary>
        /// One pass over the master order: the head counts and the workers the filters let through. When that is the
        /// same list as before (the usual case once a second) nothing in the rows is touched. fade: the player asked for
        /// another list (D13): the rows that show the old one fade out where they are while the other pool comes in.
        /// </summary>
        private void Refilter(bool fade)
        {
            bool sorted = EnsureOrder();
            refiltered.Clear();
            int mining = 0;
            int moving = 0;
            int idle = 0;
            int blocked = 0;
            int teams = 0;
            bool korean = loc.IsKorean;
            bool byLevel = sortMode == CrewSorter.LevelDesc || sortMode == CrewSorter.LevelAsc;
            long xpSum = 0;
            for (int i = 0; i < order.Count; i++)
            {
                WorkerAgent a = order[i];
                if (byLevel && a.Level != orderLevels[i])
                {
                    sortStale = true;
                }
                xpSum += a.XpMilli;
                int g = HudController.CrewGroup(a.State);
                if (g == 0)
                {
                    mining++;
                }
                else if (g == 1)
                {
                    moving++;
                }
                else
                {
                    idle++;
                    if (a.State == WorkerState.Stuck)
                    {
                        blocked++;
                    }
                }
                teams |= 1 << (a.Team & 3);
                if (teamFilter >= 0 && a.Team != teamFilter)
                { continue; }
                if (stateFilter > 0 && g != stateFilter - 1)
                { continue; }
                if (search.Length > 0 && a.Name(korean).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                { continue; }
                refiltered.Add(a);
            }
            if ((sortMode == CrewSorter.LevelUpSoon || sortMode == CrewSorter.TowardLevel) && xpSum != orderXpSum)
            {
                // Sales move this order all the time: it follows once a second at most, and never under the pointer.
                sortStale = true;
            }
            ShowCounts(order.Count, mining, moving, idle);
            teamsUsed = (teams & 1) + ((teams >> 1) & 1) + ((teams >> 2) & 1) + ((teams >> 3) & 1);
            ShowBlocked(blocked);
            LayoutToolbar();
            bool same = !sorted && lastTotal >= 0 && refiltered.Count == filtered.Count;
            for (int i = 0; same && i < refiltered.Count; i++)
            {
                same = ReferenceEquals(refiltered[i], filtered[i]);
            }
            if (same)
            { return; }
            bool resized = refiltered.Count != filtered.Count;
            float scrolled = scroller.Content.anchoredPosition.y;
            if (fade)
            {
                // Another list from the top: the rows that showed the old one stay where they were seen while they fade.
                scroller.Scroll.StopMovement();
                scroller.Content.anchoredPosition = Vector2.zero;
                CrossFade(scrolled);
            }
            List<WorkerAgent> swap = filtered;
            filtered = refiltered;
            refiltered = swap;
            refiltered.Clear();
            if (w.Crew.Count != lastCrewCount)
            {
                // Dismissed workers leave the selection, so its count is always the number an order will reach.
                lastCrewCount = w.Crew.Count;
                if (selection.Count > 0)
                {
                    CollectSelected(scratch);
                    selection.Clear();
                    for (int i = 0; i < scratch.Count; i++)
                    {
                        selection.Add(scratch[i].Id);
                    }
                    scratch.Clear();
                }
            }
            scroller.SetContentHeight(filtered.Count * RowHeight);
            ShowEmpty(filtered.Count == 0, fade);
            ShowSearchCount();
            SelectionChanged();
            Layout();
            if (resized)
            {
                // As tall as the rows it lists now (D1); in place, over 160 ms, a taller list from when it fades in.
                hud.Panels.CrewResized(UiKit.Sheet.ResizeTime, fade ? FadeInDelay : 0f);
            }
        }

        /// <summary>
        /// D13: the pool that shows the list now keeps it and fades out over 90 ms, fast at first, taking no clicks, at
        /// the place it was seen (the list goes back to the top); the other pool takes the new list from 35 ms on.
        /// </summary>
        private void CrossFade(float scrolled)
        {
            Pool old = live;
            Pool next = ReferenceEquals(old, pools[0]) ? pools[1] : pools[0];
            ReleaseMenuRow();
            old.Group.blocksRaycasts = false;
            old.Root.anchoredPosition = new Vector2(0f, scrolled);
            UiMotion.Alpha(old.Group, 0f, FadeOut, Ease.OutCubic, 0f, old.Hide);
            live = next;
            next.Root.anchoredPosition = Vector2.zero;
            bool wasShown = next.Root.gameObject.activeSelf;
            next.Root.gameObject.SetActive(true);
            next.Root.SetAsLastSibling();
            next.Group.blocksRaycasts = true;
            if (!wasShown)
            {
                next.Group.alpha = 0f;
            }
            UiMotion.Alpha(next.Group, 1f, FadeIn, Ease.OutCubic, FadeInDelay);
            // Its rows show whatever they showed last time: all of them are bound anew.
            for (int i = 0; i < next.Rows.Count; i++)
            {
                next.Rows[i].Agent = null;
                next.Rows[i].Index = -1;
            }
        }

        /// <summary>Nobody passes the filters: the block comes in with the same fade as a list (D13), and goes at once.</summary>
        private void ShowEmpty(bool empty, bool fade)
        {
            if (emptyBlock.gameObject.activeSelf == empty)
            { return; }
            emptyBlock.gameObject.SetActive(empty);
            if (!empty)
            { return; }
            emptyGroup.alpha = fade ? 0f : 1f;
            UiMotion.Alpha(emptyGroup, 1f, fade ? FadeIn : 0f, Ease.OutCubic, fade ? FadeInDelay : 0f);
        }

        /// <summary>How many a search found, beside the heads; nothing while no search runs (D10).</summary>
        private void ShowSearchCount()
        {
            int n = search.Length > 0 ? filtered.Count : -1;
            if (n == countShown)
            { return; }
            countShown = n;
            rangeText.text = n < 0 ? "" : loc.F("crew.count_short", n.ToString("N0", CultureInfo.InvariantCulture));
        }

        /// <summary>Head counts on the four filter segments, all in the label's quiet colour (D11); written only when a number changed.</summary>
        private void ShowCounts(int total, int mining, int moving, int idle)
        {
            ShowCount(0, total);
            ShowCount(1, mining);
            ShowCount(2, moving);
            ShowCount(3, idle);
        }

        private void ShowCount(int index, int n)
        {
            if (filterCounts[index] == n)
            { return; }
            filterCounts[index] = n;
            filterSwitch.Items[index].SetText(loc.T(FilterKeys[index]) + "  " + n.ToString("N0", CultureInfo.InvariantCulture));
        }

        /// <summary>The sheet took a new size: as many pooled rows as the view now needs, on the rows in view.</summary>
        public void Relayout()
        {
            Layout();
        }

        /// <summary>
        /// Puts the pooled rows on the part of the list that is in view. Row for worker i is rows[i % pool], so while
        /// the list scrolls a row keeps its worker until it leaves the view: only the row that comes in is written.
        /// </summary>
        private void Layout()
        {
            float viewHeight = scroller.View.rect.height;
            int needed = Mathf.CeilToInt(viewHeight / RowHeight) + 1;
            List<Row> rows = live.Rows;
            while (rows.Count < needed)
            {
                rows.Add(MakeRow(live));
            }
            int pool = rows.Count;
            float y = scroller.Content.anchoredPosition.y;
            int first = Mathf.Clamp(Mathf.FloorToInt(y / RowHeight), 0, Mathf.Max(0, filtered.Count - 1));
            firstRow = null;
            for (int i = 0; i < pool; i++)
            {
                Row r = rows[i];
                int index = first + ((i - first % pool + pool) % pool);
                bool on = index < filtered.Count;
                if (r.Rt.gameObject.activeSelf != on)
                {
                    r.Rt.gameObject.SetActive(on);
                    r.Bars.gameObject.SetActive(on);
                }
                if (!on)
                {
                    r.Agent = null;
                    r.Index = -1;
                    continue;
                }
                if (index == first)
                {
                    firstRow = r;
                }
                if (r.Index != index)
                {
                    r.Index = index;
                    r.Rt.anchoredPosition = new Vector2(0f, -index * RowHeight);
                    r.Bars.anchoredPosition = new Vector2(BarsX, -index * RowHeight);
                }
                if (!ReferenceEquals(r.Agent, filtered[index]))
                {
                    r.Agent = filtered[index];
                    r.ShownState = (WorkerState)(-1);
                    r.ShownTeam = -1;
                    r.ShownDepth = long.MinValue;
                    r.ShownSelected = -1;
                    r.TipKey = long.MinValue;
                    r.Progress.Reset();
                    if (r.FlashUntil > 0f)
                    {
                        r.FlashUntil = 0f;
                        r.Level.color = Theme.Bone;
                    }
                    bool band = bandIds.Count > 0 && bandIds.Contains(r.Agent.Id);
                    if (band != r.BandOn)
                    {
                        r.BandOn = band;
                        r.Band.enabled = band;
                    }
                    int way;
                    if (band && !bandMoveOld && bandMove.TryGetValue(r.Agent.Id, out way) && way != 0 && !DeviceSettings.ReduceMotion)
                    {
                        // Once per move: the entry is used up, so scrolling the row out and in does not slide it again.
                        bandMove.Remove(r.Agent.Id);
                        r.SlideDir = way;
                        r.SlideSince = UiTime.Now;
                        // Placed off its line in this very frame: the rows are ticked before they are bound, and one frame
                        // at rest before the slide would read as a jump.
                        r.SlideAt = CrewRowSlide.Offset(way, 0f, false);
                        r.Rt.anchoredPosition = new Vector2(0f, -r.Index * RowHeight + r.SlideAt);
                        r.Bars.anchoredPosition = new Vector2(BarsX, -r.Index * RowHeight + r.SlideAt);
                    }
                    else if (r.SlideDir != 0)
                    {
                        EndSlide(r);
                    }
                    Bind(r);
                }
            }
            lastTotal = filtered.Count;
            ShowFade();
        }

        /// <summary>The fade at the well's lower edge while rows are hidden under it (S4); the view ends where the well does.</summary>
        private void ShowFade()
        {
            RectTransform content = scroller.Content;
            bool show = content.sizeDelta.y - scroller.View.rect.height - content.anchoredPosition.y > 1f;
            if (listFade.enabled != show)
            {
                listFade.enabled = show;
            }
        }

        private void Rebind()
        {
            List<Row> rows = live.Rows;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Agent != null)
                {
                    rows[i].ShownState = (WorkerState)(-1);
                    rows[i].ShownTeam = -1;
                    rows[i].TipKey = long.MinValue;
                    Bind(rows[i]);
                }
            }
        }

        private string StateName(WorkerState s)
        {
            int i = (int)s;
            if (i < 0 || i >= stateNames.Length)
            { return loc.T("state." + s); }
            if (stateNames[i] == null)
            {
                stateNames[i] = loc.T("state." + s);
            }
            return stateNames[i];
        }

        /// <summary>Bars move by anchors; each text is written only when what it says changed (the row took another worker, or his state did).</summary>
        private void Bind(Row r)
        {
            WorkerAgent a = r.Agent;
            if (a == null || a.Dismissed)
            { return; }
            if (r.Power == null) r.Stamina.Set(a.StaminaFraction);
            else if (r.DisplayedPower != a.MaxStamina)
            {
                r.DisplayedPower = a.MaxStamina;
                r.Power.text = a.MaxStamina.ToString("#,0.##", CultureInfo.InvariantCulture);
            }
            r.Bag.Set(a.Backpack.Fill01);
            int sel = selection.Contains(a.Id) ? 1 : 0;
            if (sel != r.ShownSelected)
            {
                r.ShownSelected = sel;
                r.Check.Set(sel);
            }
            if (r.Variant != a.Variant)
            {
                r.Variant = a.Variant;
                r.Portrait.Show(a.Variant);
                r.Shoulders.color = UiKit.ShirtOf(a.Variant);
            }
            string reason = a.State == WorkerState.Idle ? a.NoWorkReason : null;
            if (a.State != r.ShownState || a.Dismissing != r.ShownDismissing || reason != r.ShownReason)
            {
                if (r.ShownState == (WorkerState)(-1))
                {
                    WriteName(r, a);
                }
                r.ShownState = a.State;
                r.ShownDismissing = a.Dismissing;
                r.ShownReason = reason;
                int g = HudController.CrewGroup(a.State);
                // Colour is for what differs: digging is green, everything else plain, and red with a dot only for a
                // worker whose way is blocked, the one trouble that needs the player (D11).
                bool blocked = a.State == WorkerState.Stuck && !a.Dismissing;
                r.State.color = blocked ? Theme.Danger : (g == 0 && !a.Dismissing ? Theme.Positive : Theme.Mid);
                int dot = blocked ? 1 : 0;
                if (dot != r.ShownDot)
                {
                    r.ShownDot = dot;
                    r.Dot.enabled = blocked;
                    r.State.rectTransform.anchoredPosition = new Vector2(StateX + (blocked ? 12f : 0f), 0f);
                }
                // Why he has no work, if that is the case, in the same line.
                string state = a.Dismissing ? loc.T("crew.dismissing") : StateName(a.State);
                r.State.text = reason != null && !a.Dismissing ? state + "  <color=" + Theme.LowHex + ">" + loc.T(reason) + "</color>" : state;
                r.Call.SetInteractable(!a.Dismissing);
            }
            long depth = (long)Math.Round(a.DepthMeters);
            if (depth != r.ShownDepth)
            {
                r.ShownDepth = depth;
                r.Depth.text = UiFmt.Length(depth);
            }
            if (a.Team != r.ShownTeam)
            {
                // The team is the disc's tint (and a word in the tooltip): a column of "1팀" told nothing (S1).
                r.ShownTeam = a.Team;
                r.Disc.color = TeamTints[a.Team & 3];
            }
            CrewRowChange change = CrewRowModel.Update(ref r.Progress, a, rules);
            if (change == CrewRowChange.None)
            { return; }
            if ((change & CrewRowChange.Level) != 0)
            {
                r.Level.text = CrewRowModel.LevelText(a.Level);
                r.TipKey = long.MinValue;
                if ((change & CrewRowChange.LevelUp) != 0)
                {
                    // Seen happening: the number is green for 0.6 s. A colour, not a movement (the same with reduced motion).
                    r.Level.color = Theme.Positive;
                    r.FlashUntil = UiTime.Now + LevelFlash;
                }
            }
            if ((change & CrewRowChange.Xp) != 0)
            {
                r.Xp.Set(r.Progress.XpStep / (float)CrewRowModel.XpSteps);
            }
            if ((change & CrewRowChange.Tier) != 0)
            {
                Sprite ore = a.Tier < tierOres.Length ? tierOres[a.Tier] : null;
                r.Ore.sprite = ore;
                r.Ore.enabled = ore != null;
                if ((change & CrewRowChange.TierUp) != 0 && !DragDeploy.ReduceMotion)
                {
                    // A new ore stage: the ore pops once, in the row that already has the eye.
                    r.OreRt.localScale = new Vector3(1.3f, 1.3f, 1f);
                    UiMotion.Scale(r.OreRt, 1f, 0.2f, Ease.OutCubic);
                }
            }
        }

        /// <summary>The name in its column; one that does not fit ends in "…" (the tooltip has all of it, S1b 1).</summary>
        private void WriteName(Row r, WorkerAgent a)
        {
            string shownName = ShownName(a);
            r.Name.text = shownName;
            if (r.Name.preferredWidth <= NameWidth)
            { return; }
            string plain = a.Name(loc.IsKorean);
            for (int keep = plain.Length - 1; keep > 1; keep--)
            {
                r.Name.text = plain.Substring(0, keep) + "…";
                if (r.Name.preferredWidth <= NameWidth)
                { return; }
            }
        }

        /// <summary>A row was dragged sideways: its worker goes to the drag, and the list holds still until it ends.</summary>
        private bool BeginDeploy(Row r)
        {
            WorkerAgent a = r.Agent;
            if (a == null || a.Dismissed || a.Dismissing || !live.Rows.Contains(r))
            { return false; }
            if (!deploy.Begin(a, r.Rt, r.Disc.rectTransform, r.Portrait.Sprite, r.Disc.color))
            { return false; }
            ReleaseMenuRow();
            scroller.Scroll.StopMovement();
            scroller.Scroll.enabled = false;
            return true;
        }

        /// <summary>The drag in progress (the capture run reads where it stands); never null after Build.</summary>
        public DragDeploy Deploy
        {
            get { return deploy; }
        }

        /// <summary>Row i in view, for input checks: its rect, or null.</summary>
        public RectTransform RowRect(int i)
        {
            List<Row> rows = live.Rows;
            for (int k = 0; k < rows.Count; k++)
            {
                if (rows[k].Agent != null && rows[k].Index == i)
                { return rows[k].Rt; }
            }
            return null;
        }

        /// <summary>The worker of row i of the list as it is filtered and sorted now, or null.</summary>
        public WorkerAgent WorkerAt(int i)
        {
            return i >= 0 && i < filtered.Count ? filtered[i] : null;
        }

        /// <summary>The numbers of a worker are his row's tooltip: put together when it shows, again only when team or work mode changed.</summary>
        public void FillTip(UiTip tip)
        {
            List<Row> rows = live.Rows;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                if (!ReferenceEquals(r.Tip, tip) || r.Agent == null)
                { continue; }
                WorkerAgent a = r.Agent;
                long key = ((long)a.Id << 24) + ((long)r.Progress.XpStep << 16) + (a.Level << 8) + (a.Team << 4) + (int)a.Order;
                if (key == r.TipKey)
                { return; }
                r.TipKey = key;
                tip.Title = ShownName(a);
                string xp = (a.XpMilli / ProgressionRules.MilliPerXp).ToString("N0", CultureInfo.InvariantCulture);
                string need = (rules.RequiredXpMilli(a.Level) / ProgressionRules.MilliPerXp).ToString("N0", CultureInfo.InvariantCulture);
                string level = loc.Has("crew.row_tip_lv") ? loc.F("crew.row_tip_lv", a.Level, xp, need) : "Lv " + a.Level + " · XP " + xp + " / " + need;
                tip.Desc = level + "\n" + loc.F("crew.row_tip", teamNames[a.Team & 3], a.Resume.mineRate.ToString("0.00", CultureInfo.InvariantCulture) + loc.T("unit.per_sec"), (a.WalkSpeed * 3.6f).ToString("0.0", CultureInfo.InvariantCulture), loc.T("order." + a.Order));
                return;
            }
        }

        private static int gripHoverFrame = -10;

        /// <summary>The pointer is on a crew row that can be taken (this frame or the last): the cursor's owner may show the grab hand.</summary>
        public static bool GripHover
        {
            get { return Time.frameCount - gripHoverFrame <= 1; }
        }

        /// <summary>Every frame, over the rows in view only: where the pointer is (grip, pin), and lights that ran out.</summary>
        private void TickRows()
        {
            float now = UiTime.Now;
            List<Row> rows = live.Rows;
            bool bandsOver = bandIds.Count > 0 && now >= bandUntil;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                bool over = r.Hover.Hover && r.Agent != null;
                if (over)
                {
                    lastOnList = now;
                    gripHoverFrame = Time.frameCount;
                }
                if (over != r.GripLit)
                {
                    r.GripLit = over;
                    r.Grip.alpha = over ? 1f : GripRest;
                }
                if (r.FlashUntil > 0f && now >= r.FlashUntil)
                {
                    r.FlashUntil = 0f;
                    r.Level.color = Theme.Bone;
                }
                if (bandsOver && r.BandOn)
                {
                    r.BandOn = false;
                    r.Band.enabled = false;
                }
                if (r.SlideDir != 0)
                {
                    float offset = CrewRowSlide.Offset(r.SlideDir, now - r.SlideSince, DeviceSettings.ReduceMotion);
                    if (offset == 0f)
                    {
                        EndSlide(r);
                    }
                    else if (offset != r.SlideAt)
                    {
                        r.SlideAt = offset;
                        r.Rt.anchoredPosition = new Vector2(0f, -r.Index * RowHeight + offset);
                        r.Bars.anchoredPosition = new Vector2(BarsX, -r.Index * RowHeight + offset);
                    }
                }
            }
            if (bandsOver)
            {
                bandIds.Clear();
                bandMove.Clear();
            }
        }

        private void EndSlide(Row r)
        {
            r.SlideDir = 0;
            r.SlideAt = 0f;
            r.Rt.anchoredPosition = new Vector2(0f, -r.Index * RowHeight);
            r.Bars.anchoredPosition = new Vector2(BarsX, -r.Index * RowHeight);
        }

        public void Tick(float dt, bool slow)
        {
            if (menuRow != null && !hud.Menu.IsOpen)
            {
                ReleaseMenuRow();
            }
            TickRows();
            if (deploy.Busy)
            {
                // A worker is held: the rows keep their workers and their places until he is put down (S1 table).
                return;
            }
            if (!scroller.Scroll.enabled)
            {
                scroller.Scroll.enabled = true;
            }
            if (sortStale && !Pinned)
            {
                // The pointer has been off the list for half a second: the waiting order is applied, once.
                Refilter(false);
            }
            if (sortRing.enabled != sortStale)
            {
                sortRing.enabled = sortStale;
            }
            if (!slow)
            { return; }
            refreshTimer -= 0.1f;
            if (refreshTimer <= 0f)
            {
                refreshTimer = 1f;
                // Once a second: one pass for the head counts and the filters; the rows move only if what they list changed.
                Refilter(false);
            }
            List<Row> rows = live.Rows;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Agent != null)
                {
                    Bind(rows[i]);
                }
            }
        }
    }
}
