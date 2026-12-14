using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// The surfaces of the redesign: different shapes for different jobs. Chip (one readout), Dock (a group of icon
    /// buttons), Keycap, Segmented (N choices with a sliding thumb), Sheet (the one docked window) and Dialog (a
    /// question over a scrim). All flat: depth comes from one soft shadow under sheets, dialogs, menus and tooltips.
    /// </summary>
    public static partial class UiKit
    {
        /// <summary>Readout chip: Ink800, 8 px corners. Size it yourself (40 high on the HUD) and add an icon and a value.</summary>
        public static Image Chip(string name, Transform parent)
        {
            Image chip = Sliced(name, parent, R8, Theme.Ink800);
            Edge(chip.transform, 8);
            return chip;
        }

        /// <summary>Dock: Ink800, 12 px corners, holds a row or column of icon buttons (rail, time controls, capsule).</summary>
        public static Image Dock(string name, Transform parent)
        {
            Image dock = Sliced(name, parent, R12, Theme.Ink800);
            Edge(dock.transform, 12);
            return dock;
        }

        /// <summary>A stepped steel band. Layout groups measure only the contents.</summary>
        public static Image Edge(Transform surface, int radius)
        {
            return MineArt.Trim(surface);
        }

        /// <summary>Keyboard key next to a name: 13 px bold in a 20 px high box one step lighter than its surface, as wide as its text needs.</summary>
        public static Image Keycap(Transform parent, string text)
        {
            return Keycap(parent, text, Theme.KeyFill, Theme.Mid);
        }

        public static Image Keycap(Transform parent, string text, Color box, Color ink)
        {
            Image img = Sliced("Keycap", parent, R4, box);
            img.raycastTarget = false;
            Text t = Bold(img.transform, text, Theme.F13, ink, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(t.rectTransform, 0, 1, 0, 0);
            img.rectTransform.sizeDelta = new Vector2(KeycapWidth(t), 20f);
            return img;
        }

        /// <summary>Width a keycap box needs for the text it holds now (call again after changing the text).</summary>
        public static float KeycapWidth(Text keycapText)
        {
            return Mathf.Max(20f, Mathf.Ceil(keycapText.preferredWidth) + 10f);
        }

        /// <summary>
        /// The one soft drop shadow, laid under a 12 px (or 8 px) rounded surface: add it before the surface, as a child
        /// of the same parent the surface fills. It is depth, not glow: black, never above 35 % in the design.
        /// </summary>
        public static Image Shadow(Transform parent)
        {
            Image s = Sliced("Shadow", parent, ShadowSprite, Theme.Shadow);
            s.raycastTarget = false;
            // The centre stays filled: while the surface above fades in, a hollow shadow would show as a darker rim.
            s.enabled = ShadowSprite != null;
            // The sprite keeps 24 px of falloff outside the surface; it hangs 6 px lower than the surface it belongs to.
            s.rectTransform.anchorMin = Vector2.zero;
            s.rectTransform.anchorMax = Vector2.one;
            s.rectTransform.offsetMin = new Vector2(-24f, -30f);
            s.rectTransform.offsetMax = new Vector2(24f, 18f);
            return s;
        }

        /// <summary>One-pixel inner outline of a rounded surface (radius 8 or 12), stretched over its parent: lifts a dark surface off a dark one.</summary>
        public static Image Outline(Transform parent, int radius)
        {
            Image o = Sliced("Outline", parent, radius >= 12 ? R12Line : R8Line, Theme.Hairline);
            o.raycastTarget = false;
            o.fillCenter = false;
            o.enabled = o.sprite != null;
            Stretch(o.rectTransform, 0, 0, 0, 0);
            return o;
        }

        /// <summary>Hollow frame along the edges of its parent (5 px: 2 solid, 3 fading inwards). White: tint it with UiMotion.Tint.</summary>
        public static Image EdgeFrame(Transform parent)
        {
            Image f = Sliced("EdgeFrame", parent, EdgeFrameSprite, Color.white);
            f.raycastTarget = false;
            f.fillCenter = false;
            f.enabled = EdgeFrameSprite != null;
            Stretch(f.rectTransform, 0, 0, 0, 0);
            return f;
        }

        // ------------------------------------------------------------------ frame that changes size

        /// <summary>
        /// A rounded surface whose size changes with moves and scales only (critique round 3: the capsule, the tool dock,
        /// the toasts and the tutorial card grow and shrink over 120-160 ms instead of in one frame). Three columns: the
        /// outer ones hold two corners each and are moved, the middle one is scaled in x; in every column the top piece is
        /// moved and the piece between the corners is scaled in y. Corners never stretch, and nothing rebuilds a mesh or a
        /// layout while it moves. No two pieces overlap (critique round 4, F1: where they did, a surface fading in or out
        /// was drawn twice there and showed dark corners): four r x r corners, the sides between them, the middle inset r.
        /// Root is the owner's rect, anchored to a point; its pivot is the point that stays. SetSize gives Root its new
        /// size at once (clicks, probes, the owner's own layout) and takes the face there.
        /// </summary>
        public sealed class Frame
        {
            internal const float Base = 64f;
            public RectTransform Root;
            /// <summary>Holds the pieces, under everything else in Root: fade the face alone with a CanvasGroup on it.</summary>
            public RectTransform Face;
            internal RectTransform Left;
            internal RectTransform Middle;
            internal RectTransform Right;
            internal readonly RectTransform[] Tops = new RectTransform[3];
            internal readonly RectTransform[] Spans = new RectTransform[3];
            internal RectTransform ShadowRect;
            internal float Radius;
            /// <summary>The shadow reaches this much higher than the face (a sheet's body under its header band).</summary>
            internal float ShadowTop;
            private Vector2 size = new Vector2(-1f, -1f);

            /// <summary>The size it has or is going to.</summary>
            public Vector2 Size
            {
                get { return size; }
            }

            /// <summary>The size it shows this frame: part way through a change, the size seen, not the one it is going to.</summary>
            public Vector2 Seen
            {
                get
                {
                    if (size.x < 0f)
                    { return Vector2.zero; }
                    return new Vector2(Middle.localScale.x * Base + 2f * Radius, Spans[1].localScale.y * Base + 2f * Radius);
                }
            }

            /// <summary>The first call places it at once; later ones tween (duration 0: at once), after delay when one is given.</summary>
            public void SetSize(Vector2 to, float duration, Ease ease = Ease.OutCubic, float delay = 0f)
            {
                to = new Vector2(Mathf.Max(to.x, 2f * Radius), Mathf.Max(to.y, 2f * Radius));
                bool first = size.x < 0f;
                if (!first && to == size)
                { return; }
                float d = first ? 0f : duration;
                float wait = first ? 0f : delay;
                size = to;
                Root.sizeDelta = to;
                Vector2 p = Root.pivot;
                float x0 = -p.x * to.x;
                float y0 = -p.y * to.y;
                UiMotion.Pos(Left, new Vector2(x0, y0), d, ease, wait);
                UiMotion.Pos(Right, new Vector2(x0 + to.x, y0), d, ease, wait);
                UiMotion.Pos(Middle, new Vector2(x0 + Radius, y0), d, ease, wait);
                UiMotion.ScaleX(Middle, (to.x - 2f * Radius) / Base, d, ease, wait);
                for (int i = 0; i < 3; i++)
                {
                    UiMotion.Pos(Tops[i], new Vector2(0f, to.y), d, ease, wait);
                    UiMotion.ScaleY(Spans[i], (to.y - 2f * Radius) / Base, d, ease, wait);
                }
                if (ShadowRect == null)
                { return; }
                // The soft shadow may stretch on its way (no corner to keep): its new size at once, scaled from what was seen.
                Vector2 seen = new Vector2(ShadowRect.sizeDelta.x * ShadowRect.localScale.x, ShadowRect.sizeDelta.y * ShadowRect.localScale.y);
                Vector2 next = to + new Vector2(48f, 48f + ShadowTop);
                ShadowRect.sizeDelta = next;
                if (d <= 0f || seen.x <= 0f)
                {
                    UiMotion.Stop(ShadowRect);
                    ShadowRect.localScale = Vector3.one;
                    return;
                }
                ShadowRect.localScale = new Vector3(seen.x / next.x, seen.y / next.y, 1f);
                UiMotion.ScaleX(ShadowRect, 1f, d, ease, wait);
                UiMotion.ScaleY(ShadowRect, 1f, d, ease, wait);
            }
        }

        /// <summary>
        /// A Frame on root (placed and pivoted by the owner first): radius 8 or 12, solid fill, the 1 px hairline edge of a
        /// HUD surface when outline is set, and the one soft shadow under it when shadow is set. Takes no clicks: give Root
        /// a clear raycast target if it must keep clicks from the world.
        /// </summary>
        public static Frame MakeFrame(RectTransform root, int radius, Color fill, bool outline, bool shadow)
        {
            return MakeFrame(root, radius, fill, outline, shadow, Theme.Clear);
        }

        /// <summary>highlight: a 1 px line of that colour just under the top edge, between the corners (a sheet's band, D2).</summary>
        public static Frame MakeFrame(RectTransform root, int radius, Color fill, bool outline, bool shadow, Color highlight)
        {
            return MakeFrame(root, radius, fill, outline ? Theme.Hairline : Theme.Clear, shadow, highlight);
        }

        /// <summary>edge: the colour of its 1 px edge (Clear: none); the HUD's own surfaces use Theme.HudEdge (H4).</summary>
        public static Frame MakeFrame(RectTransform root, int radius, Color fill, Color edge, bool shadow, Color highlight)
        {
            return MakeFrame(root, radius, fill, edge, shadow, highlight, false, false, 0f);
        }

        /// <summary>
        /// openTop / openBottom: that side meets another frame (a sheet's header band on its body), so its corners are
        /// square and it has no edge. shadowTop: the shadow reaches that much higher (the band above it has none of its own).
        /// </summary>
        internal static Frame MakeFrame(RectTransform root, int radius, Color fill, Color edge, bool shadow, Color highlight, bool openTop, bool openBottom, float shadowTop)
        {
            bool outline = edge.a > 0f;
            Frame f = new Frame();
            f.Root = root;
            f.Radius = radius;
            f.ShadowTop = shadowTop;
            Vector2 p = root.pivot;
            if (shadow && ShadowSprite != null)
            {
                Image s = Sliced("Shadow", root, ShadowSprite, Theme.Shadow);
                s.raycastTarget = false;
                // 24 px of falloff all round, 6 px lower than the surface (as UiKit.Shadow), from the same fixed point.
                Place(s.rectTransform, p, p, p, new Vector2(-24f + p.x * 48f, -30f + p.y * (48f + shadowTop)), Vector2.zero);
                f.ShadowRect = s.rectTransform;
            }
            f.Face = Rect("Face", root);
            Place(f.Face, p, p, p, Vector2.zero, Vector2.zero);
            f.Left = FrameColumn("Left", f.Face);
            f.Middle = FrameColumn("Middle", f.Face);
            f.Right = FrameColumn("Right", f.Face);
            float r = radius;
            for (int c = 0; c < 3; c++)
            {
                RectTransform col = c == 0 ? f.Left : (c == 1 ? f.Middle : f.Right);
                float px = c == 2 ? 1f : 0f;
                float w = c == 1 ? Frame.Base : r;
                RectTransform span = FramePiece(col, fill, new Vector2(px, 0f), new Vector2(w, Frame.Base), new Vector2(0f, r));
                f.Spans[c] = span;
                if (c == 1)
                {
                    RectTransform low = FramePiece(col, fill, Vector2.zero, new Vector2(Frame.Base, r), Vector2.zero);
                    RectTransform high = FramePiece(col, fill, new Vector2(0f, 1f), new Vector2(Frame.Base, r), Vector2.zero);
                    f.Tops[1] = high;
                    if (highlight.a > 0f && !openTop)
                    {
                        FrameLine(high, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, outline ? -2f : -1f), new Vector2(0f, outline ? -1f : 0f), highlight);
                    }
                    if (outline && !openTop)
                    {
                        FrameLine(high, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f), Vector2.zero, edge);
                    }
                    if (outline && !openBottom)
                    {
                        FrameLine(low, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), edge);
                    }
                    continue;
                }
                // Turned copies of one top left quarter: 0 for the top left, -90 top right, 180 bottom right, 90 bottom left.
                FrameCorner(col, r, fill, edge, new Vector2(px, 0f), c == 0 ? 90f : 180f, openBottom);
                f.Tops[c] = FrameCorner(col, r, fill, edge, new Vector2(px, 1f), c == 0 ? 0f : -90f, openTop);
                if (!outline)
                { continue; }
                FrameSide(span, c == 0, edge);
            }
            return f;
        }

        private static RectTransform FrameColumn(string name, RectTransform face)
        {
            RectTransform col = Rect(name, face);
            Place(col, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            return col;
        }

        private static RectTransform FramePiece(RectTransform col, Color fill, Vector2 pivot, Vector2 size, Vector2 pos)
        {
            Image img = Flat("Piece", col, fill);
            img.raycastTarget = false;
            Place(img.rectTransform, Vector2.zero, Vector2.zero, pivot, pos, size);
            return img.rectTransform;
        }

        /// <summary>
        /// One r x r corner of a Frame at the foot of its outer column (pivot: which corner of it is at the column's
        /// point): the quarter of a rounded box with its 1 px edge, turned by angle (a square turned about its middle, so
        /// whole pixels stay whole), or a square with the edge of its outer side when that side is open.
        /// </summary>
        private static RectTransform FrameCorner(RectTransform col, float r, Color fill, Color edge, Vector2 pivot, float angle, bool open)
        {
            RectTransform corner = Rect("Corner", col);
            Place(corner, Vector2.zero, Vector2.zero, pivot, Vector2.zero, new Vector2(r, r));
            bool outline = edge.a > 0f;
            Sprite quarter = r >= 12f ? Q12 : Q8;
            if (open || quarter == null)
            {
                Image square = Flat("Fill", corner, fill);
                square.raycastTarget = false;
                Stretch(square.rectTransform, 0, 0, 0, 0);
                if (outline)
                {
                    FrameSide(corner, pivot.x < 0.5f, edge);
                }
                return corner;
            }
            FrameQuarter(corner, quarter, fill, angle);
            if (outline)
            {
                FrameQuarter(corner, r >= 12f ? Q12Line : Q8Line, edge, angle);
            }
            return corner;
        }

        private static void FrameQuarter(RectTransform corner, Sprite sprite, Color color, float angle)
        {
            Image q = Sliced("Quarter", corner, sprite, color);
            q.raycastTarget = false;
            q.enabled = sprite != null;
            Stretch(q.rectTransform, 0, 0, 0, 0);
            q.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        /// <summary>The 1 px edge along the outer side of a side piece (it is scaled with the piece, along its length only).</summary>
        private static void FrameSide(RectTransform piece, bool left, Color edge)
        {
            if (left)
            {
                FrameLine(piece, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(1f, 0f), edge);
                return;
            }
            FrameLine(piece, new Vector2(1f, 0f), Vector2.one, new Vector2(-1f, 0f), Vector2.zero, edge);
        }

        /// <summary>A 1 px line along one outer side of an edge piece (it is scaled with the piece, along its length only).</summary>
        private static void FrameLine(RectTransform piece, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            Image o = Flat("Line", piece, color);
            o.raycastTarget = false;
            RectTransform rt = o.rectTransform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        /// <summary>
        /// The well a list lies in inside a sheet's body, drawn as a Frame: when the sheet grows or shrinks in place
        /// (critique round 3, D1) the well's lower edge moves with the sheet's in the same frames instead of jumping.
        /// A well as wide as the body is fixed at its top right corner (right, top), the corner of the body that never
        /// moves: when the sheet changes width as well, its left edge keeps its distance from the frame's as both ease
        /// (critique round 4, S1). A column (MakeBodyColumn) is fixed at its top left corner. The owner of the sheet calls
        /// Fit with the body's new size.
        /// </summary>
        public sealed class BodyWell
        {
            public Frame Frame;
            public float Left;
            public float Top;
            public float Right;
            public float Bottom;
            /// <summary>Above 0: the well keeps this width whatever the body's (a column at the body's left).</summary>
            public float Width;
            /// <summary>Above 0: never taller than this (a list shorter than what stands beside it, critique round 4, S5).</summary>
            public float MaxHeight;

            public RectTransform Rt
            {
                get { return Frame.Root; }
            }

            /// <summary>The body's size as it will be; the well takes its share over duration (0: at once), after delay.</summary>
            public void Fit(Vector2 body, float duration, Ease ease, float delay)
            {
                float w = Width > 0f ? Width : body.x - Left - Right;
                float h = Mathf.Max(0f, body.y - Top - Bottom);
                if (MaxHeight > 0f)
                {
                    h = Mathf.Min(h, MaxHeight);
                }
                Frame.SetSize(new Vector2(w, h), duration, ease, duration > 0f ? delay : 0f);
            }
        }

        public static BodyWell MakeBodyWell(Transform parent, float left, float top, float right, float bottom)
        {
            RectTransform rt = Rect("Well", parent);
            Place(rt, Vector2.one, Vector2.one, Vector2.one, new Vector2(-right, -top), Vector2.zero);
            BodyWell b = new BodyWell();
            b.Frame = MakeFrame(rt, 8, Theme.Well, false, false);
            b.Left = left;
            b.Top = top;
            b.Right = right;
            b.Bottom = bottom;
            return b;
        }

        /// <summary>A well of a fixed width at the body's left (the applicants' list beside the resume).</summary>
        public static BodyWell MakeBodyColumn(Transform parent, float left, float top, float width)
        {
            RectTransform rt = Rect("Well", parent);
            Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(left, -top), Vector2.zero);
            BodyWell b = new BodyWell();
            b.Frame = MakeFrame(rt, 8, Theme.Well, false, false);
            b.Left = left;
            b.Top = top;
            b.Width = width;
            return b;
        }

        // ------------------------------------------------------------------ badge

        /// <summary>
        /// Something on a button that needs attention: a 16 px pill with 13 px bold digits, or with no text a plain 8 px
        /// dot, at its glyph's corner (see PlaceAtGlyph: critique round 3, B4), with a 2 px ring in the dock's colour
        /// around it. The glyph under it never moves. Root is what is placed and pulsed.
        /// </summary>
        public sealed class Badge
        {
            public RectTransform Root;
            public Image Pill;
            public Text Text;
            internal RectTransform Cell;
            internal Vector2 Glyph;
            internal float GlyphSize = Theme.IconRail;
            private string shown;
            private bool visible;

            public bool Visible
            {
                get { return visible; }
            }

            /// <summary>Where the glyph it belongs to is: its centre from the cell's centre (y up) and its size.</summary>
            public void AtGlyph(Vector2 centre, float size)
            {
                Glyph = centre;
                GlyphSize = size;
                Place();
            }

            /// <summary>Null hides it, "" shows a dot, anything else shows the text. Rebuilds only on change.</summary>
            public void Set(string text)
            {
                bool show = text != null;
                if (show != visible)
                {
                    visible = show;
                    Root.gameObject.SetActive(show);
                }
                if (!show || text == shown)
                { return; }
                shown = text;
                Text.text = text;
                Place();
            }

            private void Place()
            {
                if (string.IsNullOrEmpty(shown))
                {
                    PlaceAtGlyph(Root, Cell, Glyph, GlyphSize, 8f, 8f);
                    return;
                }
                PlaceAtGlyph(Root, Cell, Glyph, GlyphSize, Mathf.Max(16f, Mathf.Ceil((Text.preferredWidth + 8f) * 0.5f) * 2f), 16f);
            }
        }

        /// <summary>
        /// A badge at the glyph of a button (bg: Theme.BadgeFill for a count, Amber or Danger for a dot). Takes no clicks.
        /// The glyph is taken to be 24 px in the middle of parent; say otherwise with AtGlyph.
        /// </summary>
        public static Badge MakeBadge(Transform parent, Color bg, Color ink)
        {
            Badge b = new Badge();
            Image ring = Sliced("Badge", parent, PillSprite, Theme.Ink800Solid);
            ring.raycastTarget = false;
            ring.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            b.Root = ring.rectTransform;
            b.Cell = (RectTransform)parent;
            PlaceAtGlyph(b.Root, b.Cell, Vector2.zero, Theme.IconRail, 16f, 16f);
            b.Pill = Sliced("Pill", ring.transform, PillSprite, bg);
            b.Pill.raycastTarget = false;
            Stretch(b.Pill.rectTransform, 2, 2, 2, 2);
            b.Text = Bold(b.Pill.transform, "", Theme.F13, ink, TextAnchor.MiddleCenter);
            b.Text.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(b.Text.rectTransform, 0, 1, 0, 0);
            ring.gameObject.SetActive(false);
            return b;
        }

        // ------------------------------------------------------------------ switch

        /// <summary>
        /// The one on/off control of the game: a 36 x 20 pill, Positive when on and Ink600 when off, with a Bone knob
        /// that slides across in 120 ms. Colour and knob go through the renderer and anchoredPosition: no mesh is rebuilt.
        /// </summary>
        public sealed class Toggle
        {
            public RectTransform Rt;
            public UiButton Button;
            private Image track;
            private RectTransform knob;
            private int state = -1;

            internal Toggle(RectTransform rt, UiButton button, Image trackImage, RectTransform knobRect)
            {
                Rt = rt;
                Button = button;
                track = trackImage;
                knob = knobRect;
            }

            public bool On
            {
                get { return state == 1; }
            }

            public void Set(bool on, bool instant = false)
            {
                int s = on ? 1 : 0;
                if (s == state)
                { return; }
                // The first value it is given is where it starts, not a change to show.
                float time = instant || state < 0 ? 0f : 0.12f;
                state = s;
                UiMotion.Pos(knob, new Vector2(on ? 18f : 2f, 0f), time);
                UiMotion.Tint(track.canvasRenderer, on ? Theme.Positive : Theme.Ink600, time);
            }
        }

        /// <summary>The picture of a switch only (track and knob), for a row that is itself the button (my miner's auto sell).</summary>
        public static Toggle MakeToggleView(Transform parent)
        {
            RectTransform rt = Rect("Switch", parent);
            rt.sizeDelta = new Vector2(36f, 20f);
            Image track = Pill("Track", rt, Color.white);
            track.raycastTarget = false;
            Stretch(track.rectTransform, 0, 0, 0, 0);
            track.canvasRenderer.SetColor(Theme.Ink600);
            Image knob = Pill("Knob", rt, Theme.Bone);
            knob.sprite = CircleSprite;
            knob.type = Image.Type.Simple;
            knob.raycastTarget = false;
            Place(knob.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(16f, 16f));
            return new Toggle(rt, null, track, knob.rectTransform);
        }

        /// <summary>
        /// A switch that is its own button, in a 44 x 32 hit area. A click flips it at once and reports the new state;
        /// the owner may also call Set to follow a value changed elsewhere.
        /// </summary>
        public static Toggle MakeToggle(Transform parent, Action<bool> onChange)
        {
            Toggle t = null;
            UiButton b = Blank(parent, ButtonKind.Ghost, () =>
            {
                bool next = !t.On;
                t.Set(next);
                onChange(next);
                MineAudio.Cue("toggle");
            });
            b.Rt.sizeDelta = new Vector2(44f, 32f);
            Toggle view = MakeToggleView(b.Rt);
            Center(view.Rt, 0f, 0f, 36f, 20f);
            t = view;
            t.Button = b;
            t.Rt = b.Rt;
            return t;
        }

        // ------------------------------------------------------------------ segmented

        /// <summary>
        /// N equal segments with one thumb that slides to the chosen one (140 ms). The thumb sits on its own nested
        /// canvas, so sliding it re-batches nothing else. Used for the V/M tool switch and for sheet tabs.
        /// </summary>
        public sealed class Segmented
        {
            public RectTransform Rt;
            public UiButton[] Items;
            public RectTransform Thumb;
            public Image ThumbImage;
            private CanvasGroup thumbGroup;
            private float step;
            private int index = -1;

            internal Segmented(RectTransform rt, UiButton[] items, RectTransform thumb, Image thumbImage, CanvasGroup group, float itemStep)
            {
                Rt = rt;
                Items = items;
                Thumb = thumb;
                ThumbImage = thumbImage;
                thumbGroup = group;
                step = itemStep;
            }

            public int Index
            {
                get { return index; }
            }

            /// <summary>Marks segment i as chosen and slides the thumb there; -1 = none (the thumb fades out).</summary>
            public void Select(int i, bool instant = false)
            {
                if (i == index && !instant)
                { return; }
                bool hidden = index < 0;
                index = i;
                for (int k = 0; k < Items.Length; k++)
                {
                    Items[k].SetSelected(k == i);
                    // The chosen segment is told from a hovered one by its weight as well as by the thumb under it.
                    Text label = Items[k].Label;
                    FontStyle style = k == i ? FontStyle.Bold : FontStyle.Normal;
                    if (label != null && label.fontStyle != style)
                    {
                        label.fontStyle = style;
                    }
                }
                float fade = instant ? 0f : Theme.ThumbSlide;
                if (i < 0)
                {
                    // Neither tool: gone within 90 ms and fast at first, so the HUD never says two things at once.
                    UiMotion.Alpha(thumbGroup, 0f, instant ? 0f : Theme.HoverTime, Ease.OutCubic);
                    return;
                }
                // Coming back from "none" it appears in place: sliding in from where it last was would point at the wrong segment.
                UiMotion.Pos(Thumb, new Vector2(i * step, 0f), instant || hidden ? 0f : Theme.ThumbSlide, Ease.OutCubic);
                UiMotion.Alpha(thumbGroup, 1f, fade, Ease.OutCubic);
            }

            /// <summary>Thumb colour and the content colour of the chosen segment (a mode colour needs dark content on it).</summary>
            public void SetThumb(Color thumb, Color content, bool instant = false)
            {
                UiMotion.Tint(ThumbImage.canvasRenderer, thumb, instant ? 0f : Theme.ThumbSlide);
                for (int k = 0; k < Items.Length; k++)
                {
                    Items[k].SetSelectedColors(Theme.Clear, content);
                }
            }

            /// <summary>Icon and/or label (15 px) of segment i, centred. Extra children (a keycap) may follow in its row.</summary>
            public void SetItem(int i, Sprite icon, string label)
            {
                SetItem(i, icon, label, Theme.IconRail);
            }

            /// <summary>The same with the icon tier: 16 for tabs, 20 for the tool switch, 24 elsewhere.</summary>
            public void SetItem(int i, Sprite icon, string label, float iconSize)
            {
                UiButton b = Items[i];
                if (icon != null && b.Icon == null)
                {
                    b.Icon = Icon(b.Rt, icon, iconSize, Color.white);
                    Size(b.Icon, iconSize, iconSize);
                }
                if (label != null && b.Label == null)
                {
                    b.Label = Line(b.Rt, label, Theme.F15, Color.white, TextAnchor.MiddleCenter);
                }
                b.SetIcon(icon);
                b.SetText(label);
                b.Apply();
            }
        }

        /// <summary>
        /// Builds a segmented control: count segments of itemWidth x itemHeight with gap between them; onSelect(i) is called
        /// on a click (the owner then calls Select, usually after changing the state it mirrors).
        /// </summary>
        public static Segmented MakeSegmented(Transform parent, int count, float itemWidth, float itemHeight, float gap, Action<int> onSelect)
        {
            RectTransform rt = Rect("Segmented", parent);
            rt.sizeDelta = new Vector2(count * itemWidth + (count - 1) * gap, itemHeight);
            RectTransform layer = Rect("ThumbLayer", rt);
            Stretch(layer, 0, 0, 0, 0);
            OwnCanvas(layer, false);
            CanvasGroup group = layer.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0f;
            Image thumb = Sliced("Thumb", layer, R8, Color.white);
            thumb.raycastTarget = false;
            Place(thumb.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(itemWidth, 0f));
            thumb.canvasRenderer.SetColor(Theme.KeyFill);
            UiButton[] items = new UiButton[count];
            for (int i = 0; i < count; i++)
            {
                int captured = i;
                UiButton b = Blank(rt, ButtonKind.Ghost, () =>
                {
                    bool changed = !items[captured].Selected;
                    onSelect(captured);
                    if (changed) MineAudio.Cue("toggle");
                });
                Place(b.Rt, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(i * (itemWidth + gap), 0f), new Vector2(itemWidth, 0f));
                HorizontalLayoutGroup h = HList(b.Rt, 6, 0);
                h.childAlignment = TextAnchor.MiddleCenter;
                // Quieter than the thumb: a hovered segment must not look like a second chosen one.
                b.SetFills(Theme.Alpha(Theme.RestFill, 4f / 255f), Theme.RestFill);
                b.SetFg(Theme.Mid, Theme.Bone);
                b.SetSelectedColors(Theme.Clear, Theme.Bone);
                items[i] = b;
            }
            return new Segmented(rt, items, thumb.rectTransform, thumb, group, itemWidth + gap);
        }

        // ------------------------------------------------------------------ sheet

        /// <summary>
        /// Frame of the one docked window: a body (12 px corners, one shadow), a 56 px header band (icon 24, title 24 bold,
        /// close 40) and a body under it. The owner places Root and gives it its size with SetSize; Frame is what slides and
        /// fades, so opening never touches the owner's geometry. Interactive from the frame it opens; takes no raycasts from
        /// the frame it starts closing. Every surface is a UiKit.Frame, so a new size can be eased in place (critique round
        /// 3, D1): face, band, title and the clip of the body move together while the body is laid out at its new size at once.
        /// The band and the body are two frames that meet at the band's square lower edge and never overlap (critique round
        /// 4, F1). The title has two faces, so a new one can cross-fade with the old (S1).
        /// </summary>
        public sealed class Sheet
        {
            /// <summary>One face of the title: icon and words, faded and risen as one.</summary>
            internal sealed class TitleFace
            {
                public RectTransform Rt;
                public CanvasGroup Group;
                public Image Icon;
                public Text Text;
            }

            public const float HeaderHeight = 56f;
            /// <summary>The body's edge from the frame's: wells and the hover fill of a row reach this far.</summary>
            public const float Pad = 16f;
            /// <summary>
            /// The one content inset (critique round 2, S3): header icon, tabs, row content, dividers and buttons all start
            /// 24 px in from the frame; only the hover fill (and the well) bleeds 8 px further out. Bleed: Inset - Pad.
            /// </summary>
            public const float Inset = 24f;
            public const float Bleed = Inset - Pad;
            /// <summary>The body starts this far under the header band in every sheet (critique round 3, D3: toolbars were glued to it).</summary>
            public const float ContentTop = 12f;
            /// <summary>A new size in place (D1, D12): 160 ms, fast at first.</summary>
            public const float ResizeTime = 0.16f;
            public RectTransform Root;
            public RectTransform Frame;
            public CanvasGroup Group;
            public RectTransform Header;
            public UiButton CloseButton;
            /// <summary>Everything in the body is clipped to this rect: 2 px inside the frame's sides, the body's lower edge at the bottom.</summary>
            public RectTransform Clip;
            public RectTransform Body;
            public CanvasGroup BodyGroup;
            internal UiKit.Frame Surface;
            internal UiKit.Frame Band;
            internal RectTransform TitleGroup;
            internal readonly TitleFace[] Titles = new TitleFace[2];
            private int title;
            private Vector2 size = new Vector2(-1f, -1f);
            private bool open;
            private Action hide;

            internal Sheet()
            {
                hide = Hide;
            }

            /// <summary>The title's icon now (the face that is in, or coming in).</summary>
            public Image TitleIcon
            {
                get { return Titles[title].Icon; }
            }

            public Text Title
            {
                get { return Titles[title].Text; }
            }

            /// <summary>Logical state: true from Open() to Close(), whatever the animation is doing.</summary>
            public bool IsOpen
            {
                get { return open; }
            }

            /// <summary>The size it has (Root, clicks, the body's layout) or is easing to.</summary>
            public Vector2 Size
            {
                get { return size; }
            }

            /// <summary>The size of the body under the header for a sheet of this size: what the views are laid out in.</summary>
            public static Vector2 BodyOf(Vector2 sheet)
            {
                return new Vector2(sheet.x - 2f * Pad, sheet.y - HeaderHeight - ContentTop - Pad);
            }

            /// <summary>
            /// A new size. The first one, or duration 0: at once. Else Root and Body take it at once (clicks and the
            /// views' layout follow the logical size), while the face, the band, the title and the clip of the body ease
            /// to it together, so nothing is drawn outside the face as it grows and no empty band shows as it shrinks.
            /// </summary>
            public void SetSize(Vector2 to, float duration, Ease ease = Ease.OutCubic)
            {
                SetSize(to, duration, ease, 0f);
            }

            /// <summary>delay: the easing starts that much later (a sheet that grows waits for the content that comes in).</summary>
            public void SetSize(Vector2 to, float duration, Ease ease, float delay)
            {
                if (to == size)
                { return; }
                bool first = size.x < 0f;
                float d = first ? 0f : duration;
                float wait = d > 0f ? delay : 0f;
                Vector2 seen = first || d <= 0f ? to : Surface.Seen + new Vector2(0f, HeaderHeight);
                size = to;
                Root.sizeDelta = to;
                Surface.SetSize(new Vector2(to.x, to.y - HeaderHeight), d, ease, wait);
                Band.SetSize(new Vector2(to.x, HeaderHeight), d, ease, wait);
                // The title rides the face's left edge; the close button is on the right one, which never moves.
                TitleGroup.anchoredPosition = new Vector2(to.x - seen.x, 0f);
                UiMotion.Pos(TitleGroup, Vector2.zero, d, ease, wait);
                // The clip is as big as the larger of the two sizes and only moved, so its left and lower edges follow the
                // face's; the body inside it is moved back by as much, so the content stands still.
                Vector2 clip = new Vector2(Mathf.Max(seen.x, to.x) - 4f, Mathf.Max(seen.y, to.y) - HeaderHeight - Pad);
                Clip.sizeDelta = clip;
                Clip.anchoredPosition = ClipAt(clip, seen);
                UiMotion.Pos(Clip, ClipAt(clip, to), d, ease, wait);
                Body.sizeDelta = BodyOf(to);
                Body.anchoredPosition = BodyAt(clip, seen);
                UiMotion.Pos(Body, BodyAt(clip, to), d, ease, wait);
            }

            /// <summary>The clip's top right corner for a face of this size: left edge 2 px in from the face's, lower edge on the body's.</summary>
            private static Vector2 ClipAt(Vector2 clip, Vector2 face)
            {
                return new Vector2(clip.x + 2f - face.x, clip.y + Pad - face.y);
            }

            /// <summary>The body's place in the clip that keeps it 16 px in from the frame's right and 12 px under the header band.</summary>
            private static Vector2 BodyAt(Vector2 clip, Vector2 face)
            {
                return new Vector2(-Pad, -(HeaderHeight + ContentTop)) - ClipAt(clip, face);
            }

            /// <summary>Writes the title in place (the face that is in, or coming in).</summary>
            public void SetTitle(Sprite icon, string text)
            {
                WriteTitle(Titles[title], icon, text);
            }

            /// <summary>
            /// Another view in the open sheet (critique round 4, S1): the old title fades out over outTime while the new one
            /// fades in from inDelay over inTime, rising `rise` px into place. One sheet, one close button.
            /// </summary>
            public void SwapTitle(Sprite icon, string text, float outTime, float inDelay, float inTime, float rise)
            {
                TitleFace old = Titles[title];
                title = 1 - title;
                TitleFace next = Titles[title];
                WriteTitle(next, icon, text);
                UiMotion.Alpha(old.Group, 0f, outTime, Ease.OutCubic);
                next.Group.alpha = 0f;
                next.Rt.anchoredPosition = new Vector2(0f, -rise);
                UiMotion.Alpha(next.Group, 1f, inTime, Ease.OutCubic, inDelay);
                UiMotion.Pos(next.Rt, Vector2.zero, inTime, Ease.OutCubic, inDelay);
            }

            private static void WriteTitle(TitleFace face, Sprite icon, string text)
            {
                bool has = icon != null;
                face.Icon.sprite = Tier(icon, Theme.IconRail);
                face.Icon.enabled = has;
                RectTransform t = face.Text.rectTransform;
                t.offsetMin = new Vector2(has ? Inset + Theme.IconRail + 12f : Inset, t.offsetMin.y);
                face.Text.text = text;
            }

            /// <summary>The title face in use shown whole and in place, the other one gone (a sheet that opens from hidden).</summary>
            private void SettleTitle()
            {
                for (int i = 0; i < Titles.Length; i++)
                {
                    UiMotion.Stop(Titles[i].Group);
                    UiMotion.Stop(Titles[i].Rt);
                    Titles[i].Group.alpha = i == title ? 1f : 0f;
                    Titles[i].Rt.anchoredPosition = Vector2.zero;
                }
            }

            /// <summary>Slides in 24 px from the right and fades in (160 ms). Calling it on an open sheet does nothing.</summary>
            public void Open(bool animate = true)
            {
                Open(animate, 0f);
            }

            /// <summary>
            /// delay: the slide and the fade start that much later; it takes clicks from this call on all the same. It
            /// always comes from 24 px right then.
            /// </summary>
            public void Open(bool animate, float delay)
            {
                if (open)
                { return; }
                open = true;
                bool wasHidden = !Root.gameObject.activeSelf;
                Root.gameObject.SetActive(true);
                Group.blocksRaycasts = true;
                Group.interactable = true;
                if (wasHidden)
                {
                    SettleTitle();
                }
                if (!animate)
                {
                    UiMotion.Alpha(Group, 1f, 0f);
                    UiMotion.Pos(Frame, Vector2.zero, 0f);
                    return;
                }
                if (wasHidden || delay > 0f)
                {
                    Group.alpha = 0f;
                    Frame.anchoredPosition = new Vector2(24f, 0f);
                }
                UiMotion.Alpha(Group, 1f, Theme.SheetIn, Ease.OutCubic, delay);
                UiMotion.Pos(Frame, Vector2.zero, Theme.SheetIn, Ease.OutCubic, delay);
            }

            /// <summary>Fades out to the right (110 ms). The sheet stops taking clicks at once and is deactivated when the fade ends.</summary>
            public void Close(bool animate = true)
            {
                if (!open)
                { return; }
                open = false;
                Group.blocksRaycasts = false;
                Group.interactable = false;
                if (!animate || !Root.gameObject.activeInHierarchy)
                {
                    UiMotion.Alpha(Group, 0f, 0f);
                    UiMotion.Pos(Frame, Vector2.zero, 0f);
                    Hide();
                    return;
                }
                UiMotion.Alpha(Group, 0f, Theme.SheetOut, Ease.InCubic, 0f, hide);
                UiMotion.Pos(Frame, new Vector2(16f, 0f), Theme.SheetOut, Ease.InCubic);
            }

            /// <summary>The body alone fades in (90 ms): call after swapping its content while the sheet stays open.</summary>
            public void FadeBody()
            {
                BodyGroup.alpha = 0f;
                UiMotion.Alpha(BodyGroup, 1f, Theme.BodyFade, Ease.OutCubic);
            }

            private void Hide()
            {
                if (open || Root == null)
                { return; }
                Root.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Builds a sheet under parent, hidden; give it a size with SetSize. ownCanvas: give it a nested Canvas and
        /// raycaster (leave false when the parent layer already is one). onClose is the close button's action (the owner
        /// calls sheet.Close itself).
        /// </summary>
        public static Sheet MakeSheet(Transform parent, bool ownCanvas, string closeTip, UnityAction onClose)
        {
            Sheet s = new Sheet();
            s.Root = Rect("Sheet", parent);
            if (ownCanvas)
            {
                OwnCanvas(s.Root, true);
            }
            s.Frame = Rect("Frame", s.Root);
            Stretch(s.Frame, 0, 0, 0, 0);
            s.Group = s.Frame.gameObject.AddComponent<CanvasGroup>();
            // The surfaces take no clicks: one clear rect over the whole sheet keeps them from the mine under it.
            Image hit = Flat("Hit", s.Frame, Theme.Clear);
            Stretch(hit.rectTransform, 0, 0, 0, 0);
            // Solid (S1): the body with its edge and the shadow of the whole sheet, and above it the lighter band behind the
            // header with the 1 px highlight under its top edge (D2). They meet square and never overlap (F1).
            RectTransform surface = TopRightRect("Surface", s.Frame);
            surface.anchoredPosition = new Vector2(0f, -Sheet.HeaderHeight);
            s.Surface = MakeFrame(surface, 12, Theme.SheetBody, Theme.Hairline, true, Theme.Clear, true, false, Sheet.HeaderHeight);
            s.Band = MakeFrame(TopRightRect("Band", s.Frame), 12, Theme.SheetHeader, Theme.Hairline, false, Theme.TopHighlight, false, true, 0f);
            s.Header = Rect("Header", s.Frame);
            TopStrip(s.Header, 0, 0, 0, Sheet.HeaderHeight);
            s.TitleGroup = Rect("Title", s.Header);
            Place(s.TitleGroup, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(720f, 0f));
            for (int i = 0; i < s.Titles.Length; i++)
            {
                s.Titles[i] = MakeTitleFace(s.TitleGroup, i == 0);
            }
            s.CloseButton = IconButton(s.Header, Ic("close"), 40f, ButtonKind.Ghost, onClose);
            // Its glyph's right edge on the content inset, like the buy buttons under it (S3).
            Place(s.CloseButton.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-(Sheet.Inset - (40f - Theme.IconInline) * 0.5f), 0f), new Vector2(40f, 40f));
            s.CloseButton.Tip(closeTip, "Esc");
            s.Clip = TopRightRect("Clip", s.Frame);
            s.Clip.gameObject.AddComponent<RectMask2D>();
            s.Body = TopRightRect("Body", s.Clip);
            s.BodyGroup = s.Body.gameObject.AddComponent<CanvasGroup>();
            s.Group.alpha = 0f;
            s.Root.gameObject.SetActive(false);
            return s;
        }

        private static Sheet.TitleFace MakeTitleFace(RectTransform group, bool shown)
        {
            Sheet.TitleFace t = new Sheet.TitleFace();
            t.Rt = Rect("Face", group);
            Stretch(t.Rt, 0, 0, 0, 0);
            t.Group = t.Rt.gameObject.AddComponent<CanvasGroup>();
            t.Group.blocksRaycasts = false;
            t.Group.interactable = false;
            t.Group.alpha = shown ? 1f : 0f;
            t.Icon = Icon(t.Rt, null, Theme.IconRail, Theme.Bone);
            Place(t.Icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(Sheet.Inset, 0f), new Vector2(Theme.IconRail, Theme.IconRail));
            t.Icon.enabled = false;
            t.Text = Lift(Bold(t.Rt, "", Theme.F24, Theme.Bone, TextAnchor.MiddleLeft));
            t.Text.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(t.Text.rectTransform, Sheet.Inset, 0, 0, 2);
            return t;
        }

        /// <summary>A rect anchored to its parent's top right corner, pivot there: what a sheet's surfaces and clip are.</summary>
        private static RectTransform TopRightRect(string name, Transform parent)
        {
            RectTransform rt = Rect(name, parent);
            Place(rt, Vector2.one, Vector2.one, Vector2.one, Vector2.zero, Vector2.zero);
            return rt;
        }

        // ------------------------------------------------------------------ dialog

        /// <summary>
        /// A question in the middle of the screen: black scrim fading in (120 ms), a 440 px box fading and growing from
        /// 0.96 (130 ms), buttons right-aligned and 40 px high. Lives on its own canvas; Close() destroys it after the fade.
        /// </summary>
        public sealed class Dialog
        {
            public const float Width = 440f;
            public const float Pad = 24f;
            public RectTransform Root;
            public CanvasGroup ScrimGroup;
            public RectTransform Box;
            public CanvasGroup BoxGroup;
            public Text Title;
            public Text Message;
            public RectTransform Buttons;
            private Action destroy;
            private bool closed;

            internal Dialog()
            {
                destroy = Destroy;
            }

            /// <summary>Adds a button at the right end of the row (add the cancelling one first, the confirming one last).</summary>
            public UiButton AddButton(string label, ButtonKind kind, UnityAction onClick)
            {
                UiButton b = Button(Buttons, null, label, Theme.F15, kind, onClick);
                Size(b.Bg, -1, Theme.ControlH).minWidth = 96f;
                return b;
            }

            public void Open()
            {
                ScrimGroup.alpha = 0f;
                BoxGroup.alpha = 0f;
                Box.localScale = new Vector3(0.96f, 0.96f, 1f);
                UiMotion.Alpha(ScrimGroup, 1f, Theme.ScrimIn, Ease.OutCubic);
                UiMotion.Alpha(BoxGroup, 1f, Theme.DialogIn, Ease.OutCubic);
                UiMotion.Scale(Box, 1f, Theme.DialogIn, Ease.OutCubic);
            }

            /// <summary>Stops taking clicks at once, fades out (90 ms), then destroys itself.</summary>
            public void Close()
            {
                if (closed || Root == null)
                { return; }
                closed = true;
                ScrimGroup.blocksRaycasts = false;
                BoxGroup.blocksRaycasts = false;
                if (!Root.gameObject.activeInHierarchy)
                {
                    Destroy();
                    return;
                }
                UiMotion.Alpha(BoxGroup, 0f, Theme.BodyFade, Ease.InCubic);
                UiMotion.Alpha(ScrimGroup, 0f, Theme.BodyFade, Ease.InCubic, 0f, destroy);
            }

            private void Destroy()
            {
                if (Root != null)
                {
                    UnityEngine.Object.Destroy(Root.gameObject);
                }
            }
        }

        public static Dialog MakeDialog(Transform parent, string title, string message)
        {
            Dialog d = new Dialog();
            d.Root = Rect("Dialog", parent);
            Stretch(d.Root, 0, 0, 0, 0);
            OwnCanvas(d.Root, true);
            // The scrim takes every click outside the box: the question has to be answered.
            Image scrim = Flat("Scrim", d.Root, Theme.Scrim);
            Stretch(scrim.rectTransform, 0, 0, 0, 0);
            d.ScrimGroup = scrim.gameObject.AddComponent<CanvasGroup>();
            d.Box = Rect("Box", d.Root);
            d.BoxGroup = d.Box.gameObject.AddComponent<CanvasGroup>();
            Shadow(d.Box);
            Image bg = Sliced("Bg", d.Box, R12, Theme.SheetBody);
            Stretch(bg.rectTransform, 0, 0, 0, 0);
            Outline(d.Box, 12);
            float inner = Dialog.Width - 2f * Dialog.Pad;
            d.Title = Bold(d.Box, title, Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            d.Title.horizontalOverflow = HorizontalWrapMode.Overflow;
            TopLeft(d.Title.rectTransform, Dialog.Pad, Dialog.Pad, inner, 24f);
            d.Message = Label(d.Box, message, Theme.F15, Theme.Mid, TextAnchor.UpperLeft);
            d.Message.lineSpacing = 1.1f;
            TopLeft(d.Message.rectTransform, Dialog.Pad, Dialog.Pad + 24f + 8f, inner, 0f);
            float messageHeight = Mathf.Ceil(d.Message.preferredHeight);
            d.Message.rectTransform.sizeDelta = new Vector2(inner, messageHeight);
            d.Buttons = Rect("Buttons", d.Box);
            BottomStrip(d.Buttons, Dialog.Pad, Dialog.Pad, Dialog.Pad, Theme.ControlH);
            HorizontalLayoutGroup h = HList(d.Buttons, 8, 0);
            h.childAlignment = TextAnchor.MiddleRight;
            Center(d.Box, 0f, 0f, Dialog.Width, Dialog.Pad + 24f + 8f + messageHeight + Dialog.Pad + Theme.ControlH + Dialog.Pad);
            return d;
        }
    }
}
