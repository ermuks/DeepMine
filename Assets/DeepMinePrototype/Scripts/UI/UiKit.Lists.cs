using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// What the sheets are made of: a scroll view laid out by hand (no layout groups, a thin scrollbar in the gutter), a
    /// list row with a quiet hover fill, the buy button with its three states, a checkbox, an on/off switch and a
    /// segmented control on a track. Rows have fixed heights, so a sheet is placed once and never re-laid out.
    /// </summary>
    public static partial class UiKit
    {
        // ------------------------------------------------------------------ scroll view

        public sealed class Scroller
        {
            public RectTransform Root;
            public RectTransform View;
            public RectTransform Content;
            public ScrollRect Scroll;

            /// <summary>Height of everything in Content, in canvas units (the caller places the rows itself).</summary>
            public void SetContentHeight(float height)
            {
                if (Content.sizeDelta.y != height)
                {
                    Content.sizeDelta = new Vector2(0f, height);
                }
            }

            /// <summary>Scrolls so that the span y .. y + height (from the top of the content) sits in the middle of the view.</summary>
            public void Centre(float y, float height)
            {
                float hidden = Content.sizeDelta.y - View.rect.height;
                float target = hidden <= 0f ? 0f : Mathf.Clamp(y + height * 0.5f - View.rect.height * 0.5f, 0f, hidden);
                Scroll.StopMovement();
                Content.anchoredPosition = new Vector2(Content.anchoredPosition.x, target);
            }
        }

        /// <summary>
        /// Vertical scroll view with no layout group: place Root, put rows into Content at fixed offsets and call
        /// SetContentHeight. The scrollbar (4 px, shown only when there is more than fits) lies in the 16 px gutter
        /// to the right of Root, so rows keep the full width.
        /// </summary>
        public static Scroller MakeScroller(Transform parent, float wheelStep)
        {
            Scroller s = new Scroller();
            s.Root = Rect("Scroller", parent);
            Image view = Flat("View", s.Root, Theme.Clear);
            s.View = view.rectTransform;
            Stretch(s.View, 0, 0, 0, 0);
            view.gameObject.AddComponent<RectMask2D>();
            s.Scroll = view.gameObject.AddComponent<ScrollRect>();
            s.Content = Rect("Content", s.View);
            s.Content.anchorMin = new Vector2(0f, 1f);
            s.Content.anchorMax = new Vector2(1f, 1f);
            s.Content.pivot = new Vector2(0.5f, 1f);
            s.Content.sizeDelta = Vector2.zero;
            // The list is its own canvas: scrolling moves it without re-batching anything, and a row that changes
            // (a bar, a line of progress, a flash) re-batches the list, not the sheet around it.
            OwnCanvas(s.Content, true);
            s.Scroll.content = s.Content;
            s.Scroll.viewport = s.View;
            s.Scroll.horizontal = false;
            s.Scroll.vertical = true;
            s.Scroll.scrollSensitivity = wheelStep;
            s.Scroll.movementType = ScrollRect.MovementType.Clamped;
            Image hit = Flat("Bar", s.Root, Theme.Clear);
            Place(hit.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(12f, 0f));
            Scrollbar bar = hit.gameObject.AddComponent<Scrollbar>();
            bar.transition = Selectable.Transition.None;
            Navigation nav = bar.navigation;
            nav.mode = Navigation.Mode.None;
            bar.navigation = nav;
            // The handle is never shorter than 24 px, however long the list: the part that slides is 12 px short at both
            // ends and the grip drawn on it reaches 12 px past it.
            RectTransform slide = Rect("Slide", hit.transform);
            Place(slide, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4f, -24f));
            RectTransform handleRect = Rect("Handle", slide);
            handleRect.offsetMin = Vector2.zero;
            handleRect.offsetMax = Vector2.zero;
            Image handle = Sliced("Grip", handleRect, R4, Color.white);
            handle.raycastTarget = false;
            Stretch(handle.rectTransform, 0, -12, 0, -12);
            bar.handleRect = handleRect;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            s.Scroll.verticalScrollbar = bar;
            s.Scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            UiHoverTint tint = hit.gameObject.AddComponent<UiHoverTint>();
            tint.Init(handle, Theme.Ink600, Theme.Low, null);
            return s;
        }

        // ------------------------------------------------------------------ rows

        /// <summary>
        /// One row of a list: a strip of the given height at y from the top of its parent, with a fill that lights up
        /// a little while the pointer is anywhere on the row (so its tooltip has something to belong to) and a
        /// hairline along its lower edge. Children are placed by hand.
        /// </summary>
        public static RectTransform ListRow(Transform parent, float y, float height, bool divider)
        {
            RectTransform row = Rect("Row", parent);
            TopStrip(row, 0, 0, y, height);
            Image fill = Sliced("Fill", row, R8, Color.white);
            Stretch(fill.rectTransform, 0, 1, 0, 0);
            UiHoverTint tint = row.gameObject.AddComponent<UiHoverTint>();
            tint.Init(fill, RowRest, RowHover, null);
            if (divider)
            {
                // On the content inset (S3): only the hover fill reaches the well's edge.
                DividerBottom(row, Sheet.Bleed);
            }
            return row;
        }

        /// <summary>A list row at rest (no fill) and under the pointer: one light step over the well it lies in.</summary>
        public static readonly Color RowRest = Theme.Alpha(Theme.HoverFill, 0f);
        public static readonly Color RowHover = Theme.HoverFill;

        /// <summary>
        /// The inset well a list lies in (S1): darker than the sheet's body, 8 px corners, takes no clicks. Stretch or
        /// place it; the rows go on top of it with their content 8 px in (Sheet.Bleed).
        /// </summary>
        public static Image Well(Transform parent)
        {
            Image well = Sliced("Well", parent, R8, Theme.Well);
            well.raycastTarget = false;
            return well;
        }

        // ------------------------------------------------------------------ portraits

        /// <summary>
        /// The shirt colour of each worker variant (Worker_01..06's torso art), for the shoulders under a portrait (critique
        /// round 3, D9): the face drawing is the same for everyone, the shirt is what tells two workers apart.
        /// </summary>
        private static readonly Color[] shirts =
        {
            new Color(0x43 / 255f, 0x4D / 255f, 0x5C / 255f, 1f),
            new Color(0x52 / 255f, 0x7D / 255f, 0x72 / 255f, 1f), new Color(0x52 / 255f, 0x6C / 255f, 0x94 / 255f, 1f),
            new Color(0x86 / 255f, 0x5B / 255f, 0x52 / 255f, 1f), new Color(0x6F / 255f, 0x66 / 255f, 0x8D / 255f, 1f),
            new Color(0x4F / 255f, 0x79 / 255f, 0x87 / 255f, 1f), new Color(0x7E / 255f, 0x73 / 255f, 0x51 / 255f, 1f)
        };

        public static Color ShirtOf(int variant)
        {
            return shirts[variant >= 0 && variant < shirts.Length ? variant : 0];
        }

        /// <summary>
        /// The lower 10 / 32 of a portrait's round disc in the shirt's colour (D9): a disc filled from the bottom, so the
        /// shoulders follow the disc's curve. Add it to the disc before the face.
        /// </summary>
        public static Image Shoulders(Transform disc, float size)
        {
            Image img = Flat("Shoulders", disc, Color.white);
            img.sprite = CircleSprite;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Vertical;
            img.fillOrigin = (int)Image.OriginVertical.Bottom;
            img.fillAmount = 10f / 32f;
            img.raycastTarget = false;
            Center(img.rectTransform, 0f, 0f, size, size);
            return img;
        }

        /// <summary>The face (an 80 x 96 portrait) in a disc of this size: raised by a tenth so its chin sits on the shoulders.</summary>
        public static void PlacePortrait(RectTransform face, float size)
        {
            Center(face, 0f, Mathf.Round(size * 0.1f), Mathf.Round(size * 1.0625f), Mathf.Round(size * 1.25f));
        }

        private static Sprite fadeUp;

        /// <summary>
        /// A white ramp, opaque at its lower edge and clear at its upper one (made once): tinted with a well's colour, it
        /// fades a list out where it goes on under the well's lower edge (critique round 3, D7).
        /// </summary>
        public static Sprite FadeUp
        {
            get
            {
                if (fadeUp != null)
                { return fadeUp; }
                const int h = 32;
                Texture2D t = new Texture2D(1, h, TextureFormat.RGBA32, false, true);
                t.wrapMode = TextureWrapMode.Clamp;
                t.filterMode = FilterMode.Bilinear;
                Color32[] px = new Color32[h];
                for (int i = 0; i < h; i++)
                {
                    // Row 0 is the lower edge; eased, so the list thins out instead of meeting a band.
                    float k = 1f - (i + 0.5f) / h;
                    px[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * k * k * (3f - 2f * k)));
                }
                t.SetPixels32(px);
                t.Apply(false, true);
                fadeUp = Sprite.Create(t, new Rect(0f, 0f, 1f, h), new Vector2(0.5f, 0.5f), 100f);
                return fadeUp;
            }
        }

        /// <summary>Quiet caption in words: column heads, group names, second lines (15 px, the smallest size Hangul is set in; Mid).</summary>
        public static Text Caption(Transform parent, string text, TextAnchor anchor)
        {
            Text t = Line(parent, text, Theme.F15, Theme.Mid, anchor);
            return t;
        }

        /// <summary>Quiet figures: digits, units, counts, ages (13 px, Mid). Not for sentences.</summary>
        public static Text Small(Transform parent, string text, TextAnchor anchor)
        {
            Text t = Line(parent, text, Theme.F13, Theme.Mid, anchor);
            return t;
        }

        // ------------------------------------------------------------------ buy button

        /// <summary>
        /// The action of a list row that costs money, 132 x 40. Buy: Amber with the price. Short: quiet fill, the price in
        /// Mid (it is the number a poor player reads most) and a 2 px line showing how far the money has come. Locked:
        /// quiet fill, the price in Low, with a lock when the button itself is the limit. Done: no button at all, only a
        /// tick. Every setter is guarded: asking for what is shown costs nothing.
        /// </summary>
        public sealed class BuyButton
        {
            public const float Width = 132f;
            /// <summary>
            /// How long the tick of a purchase stands in the button; a second click on it then does nothing (critique round
            /// 3, A4: 180 ms let a normal 270-500 ms double click buy a second level at the next price).
            /// </summary>
            public const float ConfirmTime = 0.45f;
            /// <summary>The price that follows it rises 6 px into place and fades in over this.</summary>
            public const float RiseTime = 0.12f;
            private const float RiseStep = 1f / 60f;
            /// <summary>A press on the tick: it pulses 1 -> 1.15 -> 1 over 120 ms instead of the button shrinking (S7).</summary>
            private const float PulseScale = 1.15f;
            private const float PulseHalf = 0.06f;
            public RectTransform Rt;
            public UiButton Button;
            public UiTip Tip;
            private Image done;
            private RectTransform track;
            private RectTransform fill;
            private CanvasGroup priceGroup;
            private int state = -1;
            private string text;
            private int progress = -1;
            private bool lockShown;
            private float confirmUntil = -1f;
            private readonly Action pulse;
            private readonly Action pulseBack;

            internal BuyButton(RectTransform rt, UiButton button, Image doneIcon, RectTransform trackRect, RectTransform fillRect, CanvasGroup price)
            {
                Rt = rt;
                Button = button;
                done = doneIcon;
                track = trackRect;
                fill = fillRect;
                priceGroup = price;
                Tip = button.Tip(null);
                Tip.enabled = false;
                pulse = Pulse;
                pulseBack = PulseBack;
            }

            /// <summary>True for the 450 ms the tick of a purchase is shown: the owner leaves the button as it is and ignores clicks.</summary>
            public bool Confirming
            {
                get { return confirmUntil >= 0f; }
            }

            /// <summary>True once the tick has stood its time: the owner then calls EndConfirm and sets the new state.</summary>
            public bool ConfirmOver
            {
                get { return confirmUntil >= 0f && UiTime.Now >= confirmUntil; }
            }

            /// <summary>
            /// The purchase went through: a tick takes the price's place in the button, which keeps its look (M12). It
            /// stands 12 px from the button's left end (A4: in the middle it was under the pointer, unseen).
            /// </summary>
            public void Confirm()
            {
                confirmUntil = UiTime.Now + ConfirmTime;
                UiMotion.Alpha(priceGroup, 0f, 0f);
                UiMotion.Stop(Button.Label.rectTransform);
                Button.Icon.sprite = Ic("check", Theme.IconInline);
                // Its middle is the pivot: the pulse of a press on it (S7) swells it about its middle.
                Place(Button.Icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(Theme.S12 + Theme.IconInline * 0.5f, 0f), new Vector2(Theme.IconInline, Theme.IconInline));
                Button.Icon.gameObject.SetActive(true);
                Button.PressHeld = pulse;
            }

            /// <summary>The tick is gone: the button is free for the owner's next Set call, then RiseIn.</summary>
            public void EndConfirm()
            {
                if (confirmUntil < 0f)
                { return; }
                confirmUntil = -1f;
                Button.PressHeld = null;
                RectTransform icon = Button.Icon.rectTransform;
                UiMotion.Stop(icon);
                icon.localScale = Vector3.one;
                Button.Icon.sprite = Ic("lock", Theme.IconSmall);
                Button.Icon.gameObject.SetActive(lockShown);
                PlaceContent();
            }

            /// <summary>A press while the tick stands: nothing is bought, the tick answers (S7).</summary>
            private void Pulse()
            {
                UiMotion.Scale(Button.Icon.rectTransform, PulseScale, PulseHalf, Ease.OutCubic, 0f, pulseBack);
            }

            private void PulseBack()
            {
                UiMotion.Scale(Button.Icon.rectTransform, 1f, PulseHalf, Ease.OutCubic);
            }

            /// <summary>
            /// The price now set rises 6 px into its place and fades in (120 ms). It is shown at its first step at once:
            /// the frame the tick leaves is never an empty button.
            /// </summary>
            public void RiseIn()
            {
                PlaceContent();
                RectTransform label = Button.Label.rectTransform;
                Vector2 rest = label.anchoredPosition;
                float first = UiMotion.Evaluate(Ease.OutCubic, RiseStep / RiseTime);
                label.anchoredPosition = rest + new Vector2(0f, -6f * (1f - first));
                priceGroup.alpha = first;
                UiMotion.Pos(label, rest, RiseTime - RiseStep, Ease.OutCubic);
                UiMotion.Alpha(priceGroup, 1f, RiseTime - RiseStep, Ease.OutCubic);
            }

            public void SetBuy(string price)
            {
                Apply(0, price, false);
            }

            /// <summary>progress: money / price, 0..1.</summary>
            public void SetShort(string price, float progress01)
            {
                Apply(1, price, false);
                int p = Mathf.Clamp(Mathf.RoundToInt(progress01 * 100f), 0, 100);
                if (p == progress)
                { return; }
                progress = p;
                fill.anchorMax = new Vector2(p / 100f, 1f);
            }

            /// <summary>showLock false: the row says what is missing (a prerequisite); a lock beside a price would read "cannot afford".</summary>
            public void SetLocked(string price, bool showLock = true)
            {
                Apply(2, price, showLock);
            }

            public void SetDone()
            {
                Apply(3, null, false);
            }

            /// <summary>Tooltip of the button itself for the states that cannot be pressed; null: the row's tooltip shows through.</summary>
            public void SetTip(string title, Sprite statusIcon, string status)
            {
                bool on = title != null;
                if (Tip.enabled != on)
                {
                    Tip.enabled = on;
                }
                Tip.Title = title;
                Tip.SetStatus(statusIcon, status, Theme.Amber);
            }

            private void Apply(int s, string label, bool locked)
            {
                if (s != state)
                {
                    state = s;
                    bool button = s != 3;
                    if (Button.Rt.gameObject.activeSelf != button)
                    {
                        Button.Rt.gameObject.SetActive(button);
                    }
                    if (done.gameObject.activeSelf == button)
                    {
                        done.gameObject.SetActive(!button);
                    }
                    Button.SetInteractable(s == 0);
                    track.gameObject.SetActive(s == 1);
                    if (s == 1)
                    {
                        Button.SetOffFg(Theme.Mid);
                    }
                    else
                    {
                        Button.ClearOffFg();
                    }
                }
                bool changed = false;
                if (lockShown != locked)
                {
                    lockShown = locked;
                    Button.Icon.gameObject.SetActive(locked);
                    changed = true;
                }
                if (label != null && label != text)
                {
                    text = label;
                    Button.SetText(label);
                    changed = true;
                }
                if (changed)
                {
                    PlaceContent();
                }
            }

            /// <summary>
            /// Price alone in the middle, or the lock and the price side by side and centred together. Placed by hand: the
            /// price is moved when it rises in, which a layout group would undo.
            /// </summary>
            private void PlaceContent()
            {
                RectTransform label = Button.Label.rectTransform;
                if (!lockShown)
                {
                    Stretch(label, 0, 0, 0, 0);
                    return;
                }
                float textWidth = Mathf.Ceil(Button.Label.preferredWidth);
                float total = Theme.IconSmall + 6f + textWidth;
                Center(Button.Icon.rectTransform, Mathf.Round(-total * 0.5f + Theme.IconSmall * 0.5f), 0f, Theme.IconSmall, Theme.IconSmall);
                Stretch(label, Theme.IconSmall + 6f, 0, 0, 0);
            }
        }

        /// <summary>Builds a buy button anchored to the right edge of its row, vertically centred, `inset` from the edge.</summary>
        public static BuyButton MakeBuyButton(Transform row, float inset, float width, UnityAction onClick)
        {
            RectTransform rt = Rect("Buy", row);
            Place(rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-inset, 0f), new Vector2(width, Theme.ControlH));
            UiButton b = Blank(rt, ButtonKind.Buy, onClick);
            Stretch(b.Rt, 0, 0, 0, 0);
            b.Icon = Icon(b.Rt, Ic("lock", Theme.IconSmall), Theme.IconSmall, Color.white);
            Center(b.Icon.rectTransform, 0f, 0f, Theme.IconSmall, Theme.IconSmall);
            b.Icon.gameObject.SetActive(false);
            b.Label = Lift(Line(b.Rt, "", Theme.F15, Color.white, TextAnchor.MiddleCenter));
            b.Label.fontStyle = FontStyle.Bold;
            Stretch(b.Label.rectTransform, 0, 0, 0, 0);
            // Its own group: the price fades under the tick of a purchase and back in, whatever colour the button gives it.
            CanvasGroup price = b.Label.gameObject.AddComponent<CanvasGroup>();
            price.blocksRaycasts = false;
            b.Refresh(true);
            // How far the money has come towards the price, under a price that cannot be paid yet.
            Image track = Flat("Progress", b.Rt, Theme.Ink600);
            track.raycastTarget = false;
            BottomStrip(track.rectTransform, 12f, 12f, 5f, 2f);
            Image fill = Flat("Fill", track.transform, Theme.Amber);
            fill.raycastTarget = false;
            RectTransform fillRt = fill.rectTransform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0f, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            track.gameObject.SetActive(false);
            Image done = Icon(rt, Ic("check"), Theme.IconRail, Theme.Positive);
            Center(done.rectTransform, 0f, 0f, Theme.IconRail, Theme.IconRail);
            done.gameObject.SetActive(false);
            return new BuyButton(rt, b, done, track.rectTransform, fillRt, price);
        }

        // ------------------------------------------------------------------ checkbox

        /// <summary>Tick box, 18 px in a 32 px hit area: empty ring, filled with a tick, or filled with a dash ("some").</summary>
        public sealed class CheckBox
        {
            public UiButton Button;
            private Image ring;
            private Image box;
            private Image tick;
            private Image dash;
            private int state = -1;

            internal CheckBox(UiButton button, Image ringImage, Image boxImage, Image tickImage, Image dashImage)
            {
                Button = button;
                ring = ringImage;
                box = boxImage;
                tick = tickImage;
                dash = dashImage;
                Set(0);
            }

            /// <summary>0 off, 1 on, 2 some.</summary>
            public void Set(int s)
            {
                if (s == state)
                { return; }
                state = s;
                ring.enabled = s == 0;
                box.enabled = s != 0;
                tick.enabled = s == 1;
                dash.enabled = s == 2;
            }
        }

        public static CheckBox MakeCheckBox(Transform parent, UnityAction onClick)
        {
            UiButton b = Blank(parent, ButtonKind.Ghost, onClick);
            b.Rt.sizeDelta = new Vector2(32f, 32f);
            Image ring = Sliced("Ring", b.Rt, R4Ring != null ? R4Ring : R4, Theme.Low);
            ring.raycastTarget = false;
            Center(ring.rectTransform, 0f, 0f, 18f, 18f);
            Image box = Sliced("Box", b.Rt, R4, Theme.Bone);
            box.raycastTarget = false;
            Center(box.rectTransform, 0f, 0f, 18f, 18f);
            Image tick = Icon(b.Rt, Ic("check"), Theme.IconSmall, Theme.Ink900Solid);
            Center(tick.rectTransform, 0f, 0f, Theme.IconSmall, Theme.IconSmall);
            Image dash = Flat("Dash", b.Rt, Theme.Ink900Solid);
            dash.raycastTarget = false;
            Center(dash.rectTransform, 0f, 0f, 10f, 2f);
            return new CheckBox(b, ring, box, tick, dash);
        }

        // ------------------------------------------------------------------ segmented on a track

        /// <summary>
        /// A segmented control on its own track (one step lighter than the sheet, 4 px around the segments): sheet
        /// tabs, filters, language, on/off. Returns the control; the track is seg.Rt.parent (place that).
        /// </summary>
        public static Segmented MakeTrackSegmented(Transform parent, int count, float itemWidth, float itemHeight, Action<int> onSelect)
        {
            // The track is sunk like a well; the chosen segment is a raised control on it, a hovered one a step less (S1).
            Image track = Sliced("Track", parent, R12, Theme.Well);
            track.rectTransform.sizeDelta = new Vector2(count * itemWidth + 8f, itemHeight + 8f);
            Segmented seg = MakeSegmented(track.transform, count, itemWidth, itemHeight, 0f, onSelect);
            TopLeft(seg.Rt, 4f, 4f, seg.Rt.sizeDelta.x, itemHeight);
            seg.ThumbImage.canvasRenderer.SetColor(Theme.ControlSelected);
            for (int i = 0; i < count; i++)
            {
                seg.Items[i].SetFills(Theme.ControlFill, Theme.ControlHover);
            }
            return seg;
        }

        /// <summary>On/off switch: two short segments with the thumb on the current one. onChange(bool) reports a click on the other one.</summary>
        public static Segmented MakeSwitch(Transform parent, string off, string on, Action<bool> onChange)
        {
            Segmented seg = null;
            seg = MakeTrackSegmented(parent, 2, 60f, 28f, i =>
            {
                if (seg.Index == i)
                { return; }
                seg.Select(i);
                onChange(i == 1);
            });
            seg.SetItem(0, null, off);
            seg.SetItem(1, null, on);
            Lift(seg.Items[0].Label);
            Lift(seg.Items[1].Label);
            return seg;
        }
    }

    /// <summary>
    /// Lights a graphic (through its CanvasRenderer, no mesh rebuild) and optionally fades a group in while the pointer
    /// is on this object or anything inside it: the hover fill of a list row and the actions that show only then.
    /// </summary>
    public sealed class UiHoverTint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public bool Hover;
        private Graphic target;
        private Color rest;
        private Color over;
        private CanvasGroup reveal;
        private bool held;

        /// <summary>
        /// Keeps the lit look while something that belongs to this object is open (a row's menu: the row and its buttons
        /// stay as they were under the pointer, M11). Let go, it follows the pointer again.
        /// </summary>
        public void Hold(bool on)
        {
            if (held == on)
            { return; }
            held = on;
            bool lit = on || Hover;
            UiMotion.Tint(target.canvasRenderer, lit ? over : rest, Theme.HoverTime);
            if (reveal != null)
            {
                UiMotion.Alpha(reveal, lit ? 1f : 0f, Theme.HoverTime);
            }
        }

        public void Init(Graphic graphic, Color restColor, Color overColor, CanvasGroup revealGroup)
        {
            target = graphic;
            rest = restColor;
            over = overColor;
            reveal = revealGroup;
            target.canvasRenderer.SetColor(rest);
            if (reveal != null)
            {
                reveal.alpha = 0f;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            Hover = true;
            UiMotion.Tint(target.canvasRenderer, over, Theme.HoverTime);
            if (reveal != null)
            {
                UiMotion.Alpha(reveal, 1f, Theme.HoverTime);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            Hover = false;
            if (held)
            { return; }
            UiMotion.Tint(target.canvasRenderer, rest, Theme.HoverTime);
            if (reveal != null)
            {
                UiMotion.Alpha(reveal, 0f, Theme.HoverTime);
            }
        }

        private void OnDisable()
        {
            // A pooled or hidden row comes back at rest.
            if ((!Hover && !held) || target == null)
            { return; }
            Hover = false;
            held = false;
            UiMotion.Tint(target.canvasRenderer, rest, 0f);
            if (reveal != null)
            {
                UiMotion.Alpha(reveal, 0f, 0f);
            }
        }
    }
}
