using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Where a tooltip sits against its control. Pointer (the default): under the control with left edges level, so it
    /// never lies over the control it explains; the pointer itself places only the world's tooltip.
    /// </summary>
    public enum TipSide : byte
    {
        Pointer,
        Left,
        Right,
        Above,
        Below,
        /// <summary>Above the control with right edges level: the action buttons at the right end of a list row (S6).</summary>
        AboveRight
    }

    /// <summary>
    /// For tooltips with live values. FillTip is called right before the tooltip shows and four times a second while it
    /// stays up: write the UiTip fields there, building a string only when the value behind it changed.
    /// </summary>
    public interface ITipProvider
    {
        void FillTip(UiTip tip);
    }

    /// <summary>
    /// Reads the world's hover text (one string put together by the host) into the tooltip's parts. Called when that
    /// text is about to be shown and it changed, never per frame.
    /// </summary>
    public interface IWorldTipReader
    {
        void ReadWorldTip(string raw, out string title, out string desc, out string status);
    }

    /// <summary>
    /// The tooltip of one control: a short name, the shortcut for the keycap, at most one description line, and an
    /// optional status line with a small icon (a lock and a price, a coin and a cost). Attach with UiTip.Set.
    /// </summary>
    public sealed class UiTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string Title;
        public string Keycap;
        public string Desc;
        public string Status;
        public Sprite StatusIcon;
        public Color StatusColor = Theme.Amber;
        /// <summary>Colour of the status line's glyph (a price line: Amber lock beside a Mid path).</summary>
        public Color StatusIconColor = Theme.Amber;
        public TipSide Side;
        public ITipProvider Provider;
        /// <summary>
        /// For a sided tip: the rect the tooltip is placed against instead of the control's own (null: the control).
        /// A control with something right above it (the hint line over the tool switch) points this at a taller rect.
        /// </summary>
        public RectTransform Anchor;
        /// <summary>
        /// For a control inside a list: the surface the tooltip stays out of (the sheet). The tooltip then sits to the
        /// left of that surface, level with the control, and covers neither the row nor the next thing to click.
        /// </summary>
        public RectTransform Dock;
        private RectTransform group;
        private bool groupKnown;

        /// <summary>
        /// The block this control belongs to (the nearest canvas above it: the rail, the capsule, the tool row, a sheet's
        /// list). A tooltip hands over at once only within one block, and stays up while the pointer crosses a gap in it.
        /// </summary>
        internal RectTransform Group
        {
            get
            {
                if (!groupKnown)
                {
                    groupKnown = true;
                    Transform p = transform.parent;
                    Canvas c = p != null ? p.GetComponentInParent<Canvas>() : null;
                    group = c != null && !c.isRootCanvas ? (RectTransform)c.transform : null;
                }
                return group;
            }
        }

        /// <summary>Adds the tooltip to a control, or rewrites the one it has.</summary>
        public static UiTip Set(GameObject go, string title, string key = null, string desc = null)
        {
            UiTip tip = go.GetComponent<UiTip>();
            if (tip == null)
            {
                tip = go.AddComponent<UiTip>();
            }
            tip.Title = title;
            tip.Keycap = key;
            tip.Desc = desc;
            return tip;
        }

        /// <summary>Status line under the description; null text removes it.</summary>
        public UiTip SetStatus(Sprite icon, string text, Color color)
        {
            StatusIcon = icon;
            Status = text;
            StatusColor = color;
            StatusIconColor = color;
            return this;
        }

        /// <summary>
        /// Status line of a feature behind a condition ("인부를 고용하면 사용"): a Low lock and the condition in Mid. Amber
        /// is for prices only (critique round 2, I4).
        /// </summary>
        public UiTip SetLocked(string text)
        {
            SetStatus(text != null ? UiKit.Ic("lock") : null, text, Theme.Mid);
            StatusIconColor = Theme.Low;
            return this;
        }

        /// <summary>
        /// Status line of a feature that is bought: lock and price in Amber, then " · " and the rest (where to buy it,
        /// or what is missing) in Mid. Builds a string: call it when the price or the rest changed.
        /// </summary>
        public UiTip SetLockedPrice(string price, string rest)
        {
            string text = "<color=" + Theme.AmberHex + ">" + price + "</color>" + (string.IsNullOrEmpty(rest) ? "" : " · " + rest);
            SetStatus(UiKit.Ic("lock"), text, Theme.Mid);
            StatusIconColor = Theme.Amber;
            return this;
        }

        public UiTip At(TipSide side)
        {
            Side = side;
            return this;
        }

        /// <summary>Places a sided tooltip against another rect than the control's own (see Anchor).</summary>
        public UiTip Against(RectTransform anchor)
        {
            Anchor = anchor;
            return this;
        }

        /// <summary>Keeps the tooltip outside a surface (see Dock): to its left, level with this control.</summary>
        public UiTip Outside(RectTransform surface)
        {
            Dock = surface;
            return this;
        }

        /// <summary>Fills the fields from one string the old way: "Name (Key)" on the first line, the rest is the description.</summary>
        public void SetFromText(string text)
        {
            Keycap = null;
            Desc = null;
            if (string.IsNullOrEmpty(text))
            {
                Title = null;
                return;
            }
            int nl = text.IndexOf('\n');
            string first = nl >= 0 ? text.Substring(0, nl) : text;
            if (nl >= 0 && nl + 1 < text.Length)
            {
                Desc = text.Substring(nl + 1);
            }
            int open = first.LastIndexOf(" (", StringComparison.Ordinal);
            int keyLength = first.Length - open - 3;
            if (open > 0 && first[first.Length - 1] == ')' && keyLength >= 1 && keyLength <= 6)
            {
                Keycap = first.Substring(open + 2, keyLength);
                first = first.Substring(0, open);
            }
            Title = first;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            UiTooltip.Enter(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            UiTooltip.Leave(this, true);
        }

        // No pointer-down handler here: it would make a tip on a plain child (an icon, a bar) the press target and
        // take the press away from the button around it. The tooltip sees presses itself (UiTooltip.Tick).
        private void OnDisable()
        {
            UiTooltip.Leave(this, false);
        }
    }

    /// <summary>
    /// Tooltip written the old way (one localized string, "Name (Key)" then free lines). A thin adapter over UiTip so
    /// code from before the redesign keeps working; new code calls UiTip.Set or button.Tip.
    /// </summary>
    public sealed class HoverTip : MonoBehaviour, ITipProvider
    {
        /// <summary>Unused (the tooltip is global now); kept so old call sites compile.</summary>
        public HudController Hud;
        public string Key;
        public string Raw;
        private string parsed;
        private bool filled;

        private void Awake()
        {
            UiTip tip = GetComponent<UiTip>();
            if (tip == null)
            {
                tip = gameObject.AddComponent<UiTip>();
            }
            tip.Provider = this;
        }

        public void FillTip(UiTip tip)
        {
            string text = Raw ?? (Key != null ? GameBootstrap.Loc.T(Key) : null);
            if (filled && text == parsed)
            { return; }
            filled = true;
            parsed = text;
            tip.SetFromText(text);
        }
    }

    /// <summary>
    /// The one tooltip. It lives on its own nested canvas above everything in the HUD and never takes a raycast.
    /// Controls: shown 350 ms after the pointer comes to rest on one, at once when a tooltip was up in the last 300 ms;
    /// once up it stays while the pointer moves within the control; placed against the control (under it by default,
    /// outside the sheet for rows of a list). World hover text (HudController.HoverText): shown when the pointer rests,
    /// gone when it moves on, 14 px below-right of the pointer, flipping at the screen edges. Fades in 90 ms, out
    /// 70 ms; hidden by any press or drag, except a press on a locked control, whose tooltip is the answer. Of nested
    /// tips the innermost one under the pointer shows.
    /// </summary>
    public static class UiTooltip
    {
        /// <summary>320 ms: the frame it lands on made the 350 of the spec read as 400-433 (critique round 2, M14).</summary>
        private const float ShowDelay = 0.32f;
        private const float WarmWindow = 0.3f;
        private const float FadeIn = 0.09f;
        private const float FadeOut = 0.07f;
        private const float Offset = 14f;
        /// <summary>Between a tooltip and the control it explains.</summary>
        private const float Margin = 8f;
        /// <summary>A tooltip keeps the safe margin from every screen edge (critique round 2, S6).</summary>
        private const float Edge = 24f;
        private const float DockGap = 12f;
        private const float MaxWidth = 320f;
        private const float PadX = 12f;
        private const float PadY = 8f;
        private const float RowHeight = 20f;
        private const float StatusHeight = 18f;
        private const float RefreshEvery = 0.25f;
        /// <summary>Screen pixels per second above which the pointer counts as moving (tips wait for it to rest).</summary>
        private const float RestSpeed = 150f;
        /// <summary>
        /// Seconds the speed is measured over. One frame is too short: at 240 fps a single mouse count in a frame would
        /// already be "moving", at 60 fps two would not.
        /// </summary>
        private const float RestWindow = 0.03f;

        private static RectTransform root;
        private static RectTransform box;
        private static CanvasGroup group;
        private static Text title;
        private static Image keyBox;
        private static Text keyText;
        private static Text desc;
        private static Image statusIcon;
        private static Text status;

        private static UiTip hovered;
        private static UiTip forced;
        private static float forcedUntil;
        private static bool heldByPress;
        private static Sprite warningIcon;
        private static UiTip subjectTip;
        private static int subject;
        private static float rest;
        private static bool suppressed;
        private static bool visible;
        private static float lastVisible = -10f;
        private static float nextRefresh;
        private static Vector2 restAnchor;
        private static float restSpan;
        private static bool moving;
        private static Vector2 size;
        private static Vector2 shownPos;
        private static RectTransform lastGroup;
        private static float gapSince = -1f;
        private static float coolUntil = -1f;
        // After a press on the interface the world's tooltip waits for the pointer to move WorldHoldPixels and then for its
        // whole delay: it is a block of its own, not the next tip of the control just pressed (critique round 3, E11).
        private const float WorldHoldPixels = 4f;
        private static bool worldHeld;
        private static Vector2 worldHeldAt;
        private static bool wasPressed;
        private static bool lastWasWorld;
        /// <summary>After a popover or menu closes, the pointer rests this long before a tooltip's own delay even starts (M9).</summary>
        private const float CoolTime = 0.35f;
        /// <summary>How long a tooltip waits over a gap of its own block for the pointer to reach the next control.</summary>
        private const float GapHold = 0.25f;

        private static string shownTitle;
        private static string shownKey;
        private static string shownDesc;
        private static string shownStatus;
        private static Sprite shownStatusIcon;
        private static Color shownStatusColor;
        private static Color shownStatusIconColor;
        private static string worldRaw;
        private static string worldTitle;
        private static string worldDesc;
        private static string worldStatus;

        /// <summary>Turns the world's hover text into title, description and status line (set by the HUD when it is built).</summary>
        public static IWorldTipReader WorldReader;

        /// <summary>True while the tooltip is up (or fading in).</summary>
        public static bool Visible
        {
            get { return visible; }
        }

        /// <summary>The control whose tooltip is up now; null when none is, or when it is the world's.</summary>
        public static UiTip Showing
        {
            get { return visible && subject != 2 ? subjectTip : null; }
        }

        /// <summary>Builds the view as the last child of the HUD canvas root. Called again when the HUD is rebuilt.</summary>
        public static void Build(RectTransform canvasRoot)
        {
            root = canvasRoot;
            box = UiKit.Rect("Tooltip", root);
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.zero;
            box.pivot = new Vector2(0f, 1f);
            UiKit.OwnCanvas(box, false);
            group = box.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0f;
            UiKit.Shadow(box);
            // Its own raised surface (critique round 2, S1): a layer above sheet and HUD, not cut from either.
            Image bg = UiKit.Control("Bg", box, Theme.Elevated);
            bg.raycastTarget = false;
            UiKit.Stretch(bg.rectTransform, 0, 0, 0, 0);
            UiKit.Outline(box, 8);
            // The 1 px highlight just under the top edge, between the corners (critique round 3, D2: sheets and tooltips only).
            Image highlight = UiKit.Flat("Highlight", box, Theme.TopHighlight);
            highlight.raycastTarget = false;
            UiKit.TopStrip(highlight.rectTransform, 8f, 8f, 1f, 1f);
            title = UiKit.Bold(box, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft);
            keyBox = UiKit.Keycap(box, "");
            keyText = keyBox.GetComponentInChildren<Text>();
            desc = UiKit.Label(box, "", Theme.F13, Theme.Mid, TextAnchor.UpperLeft);
            statusIcon = UiKit.Icon(box, null, Theme.IconSmall, Theme.Amber);
            status = UiKit.Line(box, "", Theme.F13, Theme.Amber, TextAnchor.MiddleLeft);
            hovered = null;
            forced = null;
            subjectTip = null;
            subject = 0;
            rest = 0f;
            restSpan = 0f;
            moving = false;
            nextRefresh = 0f;
            suppressed = false;
            visible = false;
            shownTitle = null;
            shownKey = null;
            shownDesc = null;
            shownStatus = null;
            shownStatusIcon = null;
            heldByPress = false;
            worldRaw = null;
            lastGroup = null;
            worldHeld = false;
            wasPressed = false;
            lastWasWorld = false;
            warningIcon = UiKit.Ic("warning");
            shownPos = new Vector2(-1f, -1f);
        }

        public static void Enter(UiTip tip)
        {
            // Enter goes to the control under the pointer first and then to every parent: the innermost tip keeps the say.
            if (hovered != null && !ReferenceEquals(hovered, tip) && hovered.transform.IsChildOf(tip.transform))
            { return; }
            hovered = tip;
        }

        /// <summary>
        /// pointerLeft: the pointer went off the control, so the tip of the control around it takes over (that one gets
        /// no new Enter while the pointer stays inside it). False: the control was disabled, and nothing takes over.
        /// </summary>
        public static void Leave(UiTip tip, bool pointerLeft)
        {
            if (!ReferenceEquals(hovered, tip))
            { return; }
            // Exits arrive child first, then parent, so leaving a whole row unwinds through here to null.
            Transform parent = pointerLeft ? tip.transform.parent : null;
            hovered = parent != null ? parent.GetComponentInParent<UiTip>() : null;
        }

        /// <summary>
        /// A press hides the tooltip in this same frame (the click may open something it would lie over), and it stays
        /// away until the pointer goes to something else and back (critique round 2, M1).
        /// </summary>
        public static void Press()
        {
            suppressed = true;
            forced = null;
            if (!visible || group == null)
            { return; }
            visible = false;
            UiMotion.Alpha(group, 0f, 0f);
        }

        /// <summary>
        /// A popover or menu just closed: the control under the pointer waits the full delay for its tooltip, as if
        /// none had been up (it flashed when the pointer left after a popover closed; critique round 2, M9).
        /// </summary>
        public static void Cool()
        {
            lastVisible = -10f;
            rest = 0f;
            coolUntil = UiTime.Now + CoolTime;
        }

        /// <summary>Shows a control's tooltip against the control for some seconds without the pointer (a locked shortcut was pressed).</summary>
        public static void Flash(UiTip tip, float seconds)
        {
            forced = tip;
            forcedUntil = UiTime.Now + seconds;
            heldByPress = false;
        }

        /// <summary>
        /// A locked control was pressed: the tooltip under the pointer (its price, what unlocks it) stays up through the
        /// press for some seconds, or until the pointer goes elsewhere.
        /// </summary>
        public static void HoldHovered(float seconds)
        {
            if (hovered == null)
            { return; }
            forced = hovered;
            forcedUntil = UiTime.Now + seconds;
            heldByPress = true;
        }

        /// <summary>
        /// Once a frame. pointer: screen pixels; scale: canvas scale factor; world: the world hover text or null. That
        /// text is handed to WorldReader (title, one description, a status line in Danger) only when it is about to be
        /// shown, never while the pointer is merely passing over the mine.
        /// </summary>
        public static void Tick(Vector2 pointer, float scale, string world, bool worldAllowed, bool worldAbove)
        {
            if (box == null)
            { return; }
            float dt = UiTime.Delta;
            float now = UiTime.Now;
            bool pressed = PointerPressed();
            if (pressed && !wasPressed && (hovered != null || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())))
            {
                worldHeld = true;
                worldHeldAt = pointer;
            }
            wasPressed = pressed;
            UiTip tip = hovered;
            if (tip != null && (!tip.isActiveAndEnabled || !HasContent(tip)))
            {
                tip = null;
            }
            if (forced != null && (now >= forcedUntil || !forced.isActiveAndEnabled || (heldByPress && !ReferenceEquals(hovered, forced))))
            {
                forced = null;
            }
            int kind = 0;
            if (forced != null && (tip == null || ReferenceEquals(tip, forced)))
            {
                tip = forced;
                kind = 3;
            }
            else if (tip != null)
            {
                kind = 1;
                gapSince = -1f;
            }
            else if (visible && subject == 1 && subjectTip != null && subjectTip.isActiveAndEnabled && InGroup(subjectTip, pointer) && (gapSince < 0f || now - gapSince < GapHold))
            {
                // On the way from one control to the next across a gap of the same block (the rail's separator): the
                // tooltip stays up instead of blinking out for the frames the pointer is between them (M9). Only for
                // as long as a crossing takes: a pointer that stops in the gap is not on the control any more.
                if (gapSince < 0f)
                {
                    gapSince = now;
                }
                tip = subjectTip;
                kind = 1;
            }
            else if (worldAllowed && !string.IsNullOrEmpty(world))
            {
                kind = 2;
            }
            if (kind != subject || !ReferenceEquals(tip, subjectTip))
            {
                subject = kind;
                subjectTip = tip;
                rest = 0f;
                suppressed = false;
                // Another subject: its own content from the first frame, not the last one's until the next refresh.
                nextRefresh = 0f;
            }
            TrackPointer(pointer, dt);
            if (kind == 2 && moving)
            {
                // The world tip belongs to a spot: moving on dismisses it and lifts a press's suppression.
                rest = 0f;
                suppressed = pressed;
            }
            else if (kind == 1 && !visible && (moving || now < coolUntil))
            {
                // A control's tip waits for the pointer to rest on it (and, just after a popover closed, for the quiet
                // time to pass first); once up, moving within the control keeps it.
                rest = 0f;
            }
            if (pressed && kind != 3)
            {
                suppressed = true;
            }
            bool held = false;
            if (worldHeld)
            {
                held = (pointer - worldHeldAt).sqrMagnitude < WorldHoldPixels * WorldHoldPixels;
                worldHeld = held;
                if (kind == 2)
                {
                    // Held, or just let go by the move: the delay counts from here.
                    rest = 0f;
                }
            }
            rest += dt;
            // A tooltip that was up a moment ago lets the next one come at once only in the same block: a tip 900 px
            // away is a new subject and waits like the first (M9). The world is a block of its own (E11).
            bool warm = now - lastVisible < WarmWindow && (kind == 1 ? ReferenceEquals(tip.Group, lastGroup) : (kind != 2 || lastWasWorld));
            bool want;
            switch (kind)
            {
                case 0:
                    want = false;
                    break;
                case 1:
                    want = !suppressed && (warm || rest >= ShowDelay);
                    break;
                case 2:
                    want = !suppressed && !held && rest >= (warm ? 0.05f : ShowDelay);
                    break;
                default:
                    want = true;
                    break;
            }
            if (want)
            {
                if (kind == 2)
                {
                    SplitWorld(world);
                    bool hasStatus = !string.IsNullOrEmpty(worldStatus);
                    SetContent(worldTitle, null, worldDesc, hasStatus ? worldStatus : null, hasStatus ? warningIcon : null, Theme.Danger, Theme.Danger);
                }
                else if (now >= nextRefresh)
                {
                    // On a change of subject and four times a second after it (a provider with nothing to say included).
                    nextRefresh = now + RefreshEvery;
                    if (tip.Provider != null)
                    {
                        tip.Provider.FillTip(tip);
                    }
                    SetContent(tip.Title, tip.Keycap, tip.Desc, tip.Status, tip.StatusIcon, tip.StatusColor, tip.StatusIconColor);
                }
                // A provider with nothing to say yet shows no empty box.
                want = !string.IsNullOrEmpty(shownTitle);
            }
            if (!want)
            {
                if (visible)
                {
                    visible = false;
                    // A press is answered at once (the click's own feedback takes over); anything else fades, fast at
                    // first: with a slow start it stood at full strength for two frames after the pointer had left.
                    UiMotion.Alpha(group, 0f, suppressed ? 0f : FadeOut, Ease.OutCubic);
                }
                return;
            }
            Position(pointer, scale, kind, tip, worldAbove);
            lastVisible = now;
            lastGroup = kind == 2 ? null : tip.Group;
            lastWasWorld = kind == 2;
            if (!visible)
            {
                visible = true;
                UiMotion.Alpha(group, 1f, FadeIn, Ease.OutCubic);
            }
        }

        /// <summary>The pointer is still over the block of this control (between two of its buttons, say).</summary>
        private static bool InGroup(UiTip tip, Vector2 pointer)
        {
            RectTransform g = tip.Group;
            return g != null && RectTransformUtility.RectangleContainsScreenPoint(g, pointer, null);
        }

        private static bool HasContent(UiTip tip)
        {
            return tip.Provider != null || !string.IsNullOrEmpty(tip.Title);
        }

        /// <summary>
        /// Sets `moving` from the distance covered over RestWindow (or sooner, once that distance is already too far for
        /// a resting pointer), so the answer does not depend on the frame rate.
        /// </summary>
        private static void TrackPointer(Vector2 pointer, float dt)
        {
            restSpan += dt;
            float limit = RestSpeed * Mathf.Max(restSpan, RestWindow);
            bool far = (pointer - restAnchor).sqrMagnitude > limit * limit;
            if (!far && restSpan < RestWindow)
            { return; }
            moving = far;
            restAnchor = pointer;
            restSpan = 0f;
        }

        private static bool PointerPressed()
        {
            Mouse m = Mouse.current;
            return m != null && (m.leftButton.isPressed || m.rightButton.isPressed || m.middleButton.isPressed);
        }

        /// <summary>
        /// The host's hover text as a tooltip: by WorldReader when one is set (the HUD knows the game's words), else
        /// first line = title and the rest = description. Read again only when the text changed.
        /// </summary>
        private static void SplitWorld(string raw)
        {
            if (raw == worldRaw)
            { return; }
            worldRaw = raw;
            worldStatus = null;
            if (WorldReader != null)
            {
                WorldReader.ReadWorldTip(raw, out worldTitle, out worldDesc, out worldStatus);
                return;
            }
            int nl = raw.IndexOf('\n');
            worldTitle = nl >= 0 ? raw.Substring(0, nl) : raw;
            worldDesc = nl >= 0 && nl + 1 < raw.Length ? raw.Substring(nl + 1) : null;
        }

        private static void SetContent(string t, string key, string d, string s, Sprite sIcon, Color sColor, Color sIconColor)
        {
            if (t == shownTitle && key == shownKey && d == shownDesc && s == shownStatus && sIcon == shownStatusIcon && sColor == shownStatusColor && sIconColor == shownStatusIconColor)
            { return; }
            shownTitle = t;
            shownKey = key;
            shownDesc = d;
            shownStatus = s;
            shownStatusIcon = sIcon;
            shownStatusColor = sColor;
            shownStatusIconColor = sIconColor;
            Layout();
        }

        private static void Layout()
        {
            float inner = MaxWidth - 2f * PadX;
            bool hasKey = !string.IsNullOrEmpty(shownKey);
            bool hasDesc = !string.IsNullOrEmpty(shownDesc);
            bool hasStatus = !string.IsNullOrEmpty(shownStatus);
            float keyWidth = 0f;
            keyBox.gameObject.SetActive(hasKey);
            if (hasKey)
            {
                keyText.text = shownKey;
                keyWidth = UiKit.KeycapWidth(keyText);
            }
            // Title: one line when it fits beside the keycap, else wrapped to the tooltip width.
            float titleMax = inner - (hasKey ? keyWidth + 8f : 0f);
            title.text = shownTitle ?? "";
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            float titleWidth = Mathf.Ceil(title.preferredWidth);
            float titleHeight = RowHeight;
            if (titleWidth > titleMax)
            {
                titleWidth = titleMax;
                title.horizontalOverflow = HorizontalWrapMode.Wrap;
                UiKit.TopLeft(title.rectTransform, PadX, PadY, titleWidth, RowHeight);
                titleHeight = Mathf.Max(RowHeight, Mathf.Ceil(title.preferredHeight));
            }
            float y = PadY;
            UiKit.TopLeft(title.rectTransform, PadX, y, titleWidth, titleHeight);
            if (hasKey)
            {
                UiKit.TopLeft(keyBox.rectTransform, PadX + titleWidth + 8f, y, keyWidth, 20f);
            }
            float width = titleWidth + (hasKey ? keyWidth + 8f : 0f);
            y += titleHeight;
            desc.gameObject.SetActive(hasDesc);
            if (hasDesc)
            {
                desc.text = shownDesc;
                // One pixel of slack: a line exactly as wide as its box must not wrap its last word.
                float descWidth = Mathf.Min(inner, Mathf.Ceil(desc.preferredWidth) + 1f);
                y += 2f;
                UiKit.TopLeft(desc.rectTransform, PadX, y, descWidth, 0f);
                float descHeight = Mathf.Ceil(desc.preferredHeight);
                desc.rectTransform.sizeDelta = new Vector2(descWidth, descHeight);
                y += descHeight;
                width = Mathf.Max(width, descWidth);
            }
            statusIcon.gameObject.SetActive(hasStatus && shownStatusIcon != null);
            status.gameObject.SetActive(hasStatus);
            if (hasStatus)
            {
                status.text = shownStatus;
                status.color = shownStatusColor;
                float textX = PadX;
                y += 4f;
                if (shownStatusIcon != null)
                {
                    statusIcon.sprite = UiKit.Tier(shownStatusIcon, Theme.IconSmall);
                    statusIcon.color = shownStatusIconColor;
                    UiKit.TopLeft(statusIcon.rectTransform, PadX, y + 1f, Theme.IconSmall, Theme.IconSmall);
                    textX += Theme.IconSmall + 4f;
                }
                // One line when it fits; a long price or unlock line wraps inside the 320 px limit like the title.
                float statusMax = inner - (textX - PadX);
                status.horizontalOverflow = HorizontalWrapMode.Overflow;
                float statusWidth = Mathf.Ceil(status.preferredWidth);
                float statusHeight = StatusHeight;
                if (statusWidth > statusMax)
                {
                    statusWidth = statusMax;
                    status.horizontalOverflow = HorizontalWrapMode.Wrap;
                    UiKit.TopLeft(status.rectTransform, textX, y, statusWidth, StatusHeight);
                    statusHeight = Mathf.Max(StatusHeight, Mathf.Ceil(status.preferredHeight));
                }
                UiKit.TopLeft(status.rectTransform, textX, y, statusWidth, statusHeight);
                y += statusHeight;
                width = Mathf.Max(width, textX - PadX + statusWidth);
            }
            y += PadY;
            size = new Vector2(Mathf.Ceil(width) + 2f * PadX, y);
            box.sizeDelta = size;
        }

        private static void Position(Vector2 pointer, float scale, int kind, UiTip tip, bool worldAbove)
        {
            Vector2 area = root.rect.size;
            float w = size.x;
            float h = size.y;
            float x;
            float top;
            TipSide side = kind == 2 ? TipSide.Pointer : tip.Side;
            // A control's tooltip belongs to the control: under it, left edges level (never over the number it explains).
            bool start = kind != 2 && side == TipSide.Pointer;
            if (start)
            {
                side = TipSide.Below;
            }
            if (kind != 2 && tip.Dock != null)
            {
                Vector2 dockMin;
                Vector2 dockMax;
                Vector2 rowMin;
                Vector2 rowMax;
                UiKit.CornersIn(tip.Dock, root, out dockMin, out dockMax);
                RectTransform against = tip.Anchor != null ? tip.Anchor : (RectTransform)tip.transform;
                UiKit.CornersIn(against, root, out rowMin, out rowMax);
                // A control that shakes ("no") moves alone: its tooltip stays where it was (M10).
                float shake = UiMotion.ShakeOffset(against);
                rowMin.x -= shake;
                Vector2 o = root.rect.min;
                x = dockMin.x - o.x - DockGap - w;
                top = rowMax.y - o.y;
                if (x < Edge)
                {
                    // No room beside the sheet (a narrow window): over the row instead, never on the row below.
                    x = rowMin.x - o.x;
                    top = rowMax.y - o.y + Margin + h;
                }
            }
            else if (side == TipSide.Pointer)
            {
                float px = pointer.x / scale;
                float py = pointer.y / scale;
                // Right of the pointer, the other side when there is no room; never under the pointer. Over the mine in
                // the select tool it sits above the pointer, off the ground about to be dug (M13), below only at the top.
                x = px + Offset;
                if (x + w > area.x - Edge)
                {
                    x = px - Offset - w;
                }
                if (worldAbove)
                {
                    top = py + Offset + h;
                    if (top > area.y - Edge)
                    {
                        top = py - Offset;
                    }
                }
                else
                {
                    top = py - Offset;
                    if (top - h < Edge)
                    {
                        top = py + Offset + h;
                    }
                }
            }
            else
            {
                Vector2 min;
                Vector2 max;
                RectTransform against = tip.Anchor != null ? tip.Anchor : (RectTransform)tip.transform;
                UiKit.CornersIn(against, root, out min, out max);
                Vector2 origin = root.rect.min;
                float shake = UiMotion.ShakeOffset(against);
                min -= origin;
                max -= origin;
                min.x -= shake;
                max.x -= shake;
                float midX = (min.x + max.x) * 0.5f;
                float midY = (min.y + max.y) * 0.5f;
                if (side == TipSide.Left || side == TipSide.Right)
                {
                    bool left = side == TipSide.Left;
                    if (left && min.x - Margin - w < Edge)
                    {
                        left = false;
                    }
                    else if (!left && max.x + Margin + w > area.x - Edge)
                    {
                        left = true;
                    }
                    x = left ? min.x - Margin - w : max.x + Margin;
                    top = midY + h * 0.5f;
                }
                else
                {
                    bool above = side == TipSide.Above || side == TipSide.AboveRight;
                    if (above && max.y + Margin + h > area.y - Edge)
                    {
                        above = false;
                    }
                    else if (!above && min.y - Margin - h < Edge)
                    {
                        above = true;
                    }
                    x = start ? min.x : (side == TipSide.AboveRight ? max.x - w : midX - w * 0.5f);
                    top = above ? max.y + Margin + h : min.y - Margin;
                }
            }
            x = Mathf.Round(Mathf.Clamp(x, Edge, Mathf.Max(Edge, area.x - Edge - w)));
            top = Mathf.Round(Mathf.Clamp(top, h + Edge, Mathf.Max(h + Edge, area.y - Edge)));
            if (x == shownPos.x && top == shownPos.y)
            { return; }
            shownPos = new Vector2(x, top);
            box.anchoredPosition = shownPos;
        }
    }
}
