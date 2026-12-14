using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>Shared metal, timber, lamp and mineral colours. Opaque surfaces keep the same contrast at noon and underground.</summary>
    public static class Theme
    {
        public static readonly Color Ink900 = Hex(0x181824, 1f);
        public static readonly Color Ink800 = Hex(0x29293B, 1f);
        public static readonly Color Ink700 = Hex(0x35354B, 1f);
        public static readonly Color Ink600 = Hex(0x46465E, 1f);
        public static readonly Color Ink900Solid = Ink900;
        public static readonly Color Ink800Solid = Ink800;
        public static readonly Color Hairline = Hex(0x625D70, 1f);
        public static readonly Color RestFill = Hex(0xBFBCD4, 0.04f);
        public static readonly Color HoverFill = Hex(0xD0CEEC, 0.10f);
        public static readonly Color PressFill = Hex(0xF8C172, 0.20f);
        public static readonly Color DownFill = Hex(0xF8C172, 0.28f);
        public static readonly Color KeyFill = Hex(0x484861, 1f);
        public static readonly Color SheetBody = Ink800;
        public static readonly Color SheetHeader = Ink700;
        public static readonly Color Well = Hex(0x212131, 1f);
        public static readonly Color ControlFill = Hex(0x454861, 1f);
        public static readonly Color ControlHover = Hex(0x575C77, 1f);
        public static readonly Color ControlSelected = Hex(0x805333, 1f);
        public static readonly Color RowDivider = Hex(0x48455C, 1f);
        public static readonly Color ControlOff = Hex(0x303041, 1f);
        public static readonly Color Elevated = Hex(0x333349, 1f);
        public static readonly Color ElevatedHover = Hex(0x43465D, 1f);
        public static readonly Color ElevatedDown = Hex(0x504D64, 1f);
        public static readonly Color Bone = Hex(0xFFF3D9, 1f);
        public static readonly Color Mid = Hex(0xD4D4E5, 1f);
        public static readonly Color Low = Hex(0xB1B1C6, 1f);
        public static readonly Color GlyphRest = Bone;
        public static readonly Color TopHighlight = Hex(0x8B879F, 1f);
        public static readonly Color HudEdge = Hex(0x131321, 1f);
        public static readonly Color Amber = Hex(0xFFCA57, 1f);
        public static readonly Color OnAmber = Hex(0x2A1C24, 1f);
        public static readonly Color AmberQuiet = Hex(0x54342A, 1f);
        public static readonly Color Positive = Hex(0x76E8BA, 1f);
        public static readonly Color Info = Hex(0x91DBFF, 1f);
        public static readonly Color Danger = Hex(0xFFAEA3, 1f);
        public static readonly Color OnDanger = Hex(0x2A1320, 1f);
        public static readonly Color BadgeFill = Amber;
        public static readonly Color BadgeInk = Ink900Solid;
        public static readonly Color ModeSelect = Info;
        public static readonly Color ModeArea = Hex(0xCEAAF6, 1f);
        public static readonly Color ModeBuild = Positive;
        public static readonly Color ModeDemolish = Danger;
        public static readonly Color ModeSelectQuiet = Hex(0x355777, 1f);
        public static readonly Color ModeAreaQuiet = Hex(0x634981, 1f);
        public static readonly Color Track = Ink600;
        public static readonly Color Scrim = new Color(0f, 0f, 0f, 0.72f);
        public static readonly Color Shadow = new Color(0f, 0f, 0f, 0.55f);
        public static readonly Color Clear = Color.clear;

        // Native grid sizes for Galmuri 14, 9 and 11.
        public const int F13 = 15;
        public const int F15 = 15;
        public const int F18 = 20;
        public const int F24 = 24;
        public const int F32 = 30;
        public const float TextLift = 0f;

        // Icon display sizes. The icon set is drawn natively at three sizes and shown 1:1 (critique round 2, I1):
        // 16 tabs, bar icons, menu rows, tooltip status; 20 chips, capsule buttons, tool switch, time dock, close, row
        // actions; 24 rail, sheet header, list rows. IconRow is the slot a list row keeps for its icon (a 24 px glyph
        // centred in it), so rows laid out before the tiers keep their columns.
        public const float IconSmall = 16f;
        public const float IconInline = 20f;
        public const float IconRail = 24f;
        public const float IconRow = 28f;

        // Spacing scale and the safe margin from the screen edge.
        public const int S4 = 4;
        public const int S8 = 8;
        public const int S12 = 12;
        public const int S16 = 16;
        public const int S24 = 24;
        public const int S32 = 32;
        public const int Edge = 24;
        /// <summary>Height of a text button in sheets and dialogs.</summary>
        public const int ControlH = 40;

        // Motion, seconds.
        public const float HoverTime = 0.09f;
        public const float PressTime = 0.06f;
        public const float ReleaseTime = 0.13f;
        public const float PressScale = 0.95f;
        public const float ShakeTime = 0.12f;
        public const float ShakePixels = 6f;
        public const float MenuIn = 0.11f;
        public const float MenuOut = 0.08f;
        public const float SheetIn = 0.16f;
        public const float SheetOut = 0.11f;
        public const float BodyFade = 0.09f;
        public const float DialogIn = 0.13f;
        public const float ScrimIn = 0.12f;
        public const float ThumbSlide = 0.14f;

        // Rich-text forms.
        public const string MidHex = "#D4D4E5";
        public const string LowHex = "#B1B1C6";
        public const string AmberHex = "#FFCA57";
        public const string PositiveHex = "#76E8BA";
        public const string InfoHex = "#91DBFF";
        public const string DangerHex = "#FFAEA3";

        // Old names, kept so code written before the redesign compiles and picks up the new values.
        public static readonly Color Bg = Ink800;
        public static readonly Color Panel = Ink900;
        public static readonly Color Surface = Ink700;
        public static readonly Color SurfaceHi = Ink600;
        public static readonly Color Line = Hairline;
        public static readonly Color Text = Bone;
        public static readonly Color Dim = Mid;
        public static readonly Color Action = Amber;
        public static readonly Color OnAction = OnAmber;
        public static readonly Color Transit = Info;
        public static readonly Color Gold = Amber;
        public static readonly Color Green = Positive;
        public static readonly Color Cyan = Info;
        public static readonly Color Red = Danger;
        public const string DimHex = MidHex;
        public const string ActionHex = AmberHex;
        public const string TransitHex = InfoHex;
        public const int Pad = 16;
        public const int Gap = 8;
        public const int ControlHeight = 44;

        public static Color Alpha(Color c, float a)
        {
            c.a = a;
            return c;
        }

        /// <summary>
        /// The colour at the alpha that looks like `designAlpha` does in a design tool (on a dark backdrop). Blending is
        /// done in linear space here, where 0.45 of white over black comes out at 70 % grey, not 45 %.
        /// </summary>
        public static Color Seen(Color c, float designAlpha)
        {
            c.a = Mathf.Pow(Mathf.Clamp01(designAlpha), 2.2f);
            return c;
        }

        private static Color Hex(int rgb, float a)
        {
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
        }
    }

    public enum ButtonKind
    {
        /// <summary>Amber fill, dark text: the one buying action of a row or screen.</summary>
        Primary,
        /// <summary>Quiet fill one step lighter than its surface: ordinary actions.</summary>
        Secondary,
        /// <summary>No fill until hovered: rail and dock icons, menu rows, tabs.</summary>
        Ghost,
        /// <summary>Quiet destructive action: Danger text, turns into a Danger fill on hover.</summary>
        Danger,
        /// <summary>Danger fill: the confirming button of a destructive dialog.</summary>
        DangerFill,
        /// <summary>Ink800 surface that is itself a button (a clickable readout chip).</summary>
        Chip,
        /// <summary>Bone fill, dark text: the one main action of a screen that has nothing to do with money (the main menu).</summary>
        Light,
        /// <summary>A price that can be paid: dark amber with the price in Amber at rest, solid Amber with dark text under the pointer (I5).</summary>
        Buy
    }

    /// <summary>
    /// Small uGUI factory: the surfaces, the one button behaviour, the list rules. Text uses a Korean-capable font: a
    /// licensed project font if supplied, else the OS font.
    /// </summary>
    public static partial class UiKit
    {
        public static Font Font;
        public static Sprite PanelSprite;
        public static Sprite ButtonSprite;
        public static Sprite PillSprite;
        public static Sprite R4;
        public static Sprite R8;
        public static Sprite R12;
        public static Sprite R4Ring;
        public static Sprite R8Line;
        public static Sprite R12Line;
        /// <summary>The top left r x r corner of R8 / R12 and of their 1 px edge, sliced off by a left and a top border (UiKit.Frame).</summary>
        public static Sprite Q8;
        public static Sprite Q12;
        public static Sprite Q8Line;
        public static Sprite Q12Line;
        public static Sprite CircleSprite;
        public static Sprite ShadowSprite;
        public static Sprite EdgeFrameSprite;
        public static Sprite DashSprite;

        private static Font osFont;
        private static DeepMineCatalog iconCatalog;
        private static readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();
        // The native renders per size (UI/Icons/<px>/<name>.png), one cache per size: index TierIndex(px).
        private static readonly int[] tierSizes = { 12, 16, 20, 24, 32 };
        private static readonly string[] tierFolders = { "UI/Icons/12/", "UI/Icons/16/", "UI/Icons/20/", "UI/Icons/24/", "UI/Icons/32/" };
        private static readonly Dictionary<string, Sprite>[] tierIcons = { new Dictionary<string, Sprite>(), new Dictionary<string, Sprite>(), new Dictionary<string, Sprite>(), new Dictionary<string, Sprite>(), new Dictionary<string, Sprite>() };
        /// <summary>Every icon sprite handed out, back to its name: a factory swaps a glyph for the render of the size it draws.</summary>
        private static readonly Dictionary<Sprite, string> iconNames = new Dictionary<Sprite, string>();
        /// <summary>New glyph name to the sprite that stands in for it until UI/Icons/name.png exists.</summary>
        private static readonly Dictionary<string, string> iconFallback = new Dictionary<string, string>
        {
            { "coin", "UI/Coin.png" }, { "depth", "UI/Depth.png" }, { "goal", "UI/Depth.png" }, { "sun", "UI/Sun.png" }, { "moon", "UI/Moon.png" },
            { "cloud", "UI/Sun.png" }, { "rain", "UI/Sun.png" }, { "snow", "UI/Sun.png" }, { "fog", "UI/Sun.png" },
            { "heart", "UI/Heart.png" }, { "stamina_regen", "UI/Stamina.png" }, { "backpack", "UI/Backpack.png" }, { "capacity", "UI/Backpack.png" },
            { "sell", "UI/Sell.png" }, { "recall", "UI/Home.png" }, { "auto_sell", "UI/Home.png" }, { "locate", "UI/Home.png" }, { "outpost", "UI/Home.png" },
            { "pause", "UI/Pause.png" }, { "stop", "UI/Pause.png" }, { "play", "UI/Play.png" }, { "speed", "UI/Speed.png" }, { "boot", "UI/Speed.png" }, { "dig_speed", "UI/Speed.png" },
            { "upgrade", "UI/Upgrade.png" }, { "dig_power", "UI/Upgrade.png" }, { "build", "UI/Elevator.png" }, { "lift", "UI/Elevator.png" }, { "length", "UI/Elevator.png" },
            { "recruit", "UI/Recruit.png" }, { "crew", "UI/Team.png" }, { "all_workers", "UI/Team.png" }, { "talent", "UI/Team.png" },
            { "map", "UI/Map.png" }, { "eye", "UI/Map.png" }, { "menu", "UI/Chat.png" }, { "log", "UI/Chat.png" }, { "call", "UI/Call.png" },
            { "settings", "UI/Settings.png" }, { "ledge", "UI/Icons/bridge.png" }, { "clock", "UI/Clock.png" },
            { "dig_range", "UI/Pickaxe.png" }, { "drill", "UI/Pickaxe.png" }, { "laser", "UI/Pickaxe.png" }, { "dynamite", "UI/Pickaxe.png" },
            { "lock", "UIComponents/Lock.png" }, { "close", "UIComponents/Close.png" }, { "zone_clear", "UIComponents/Close.png" }, { "dismiss", "UIComponents/Close.png" },
            { "check", "UIComponents/Check.png" }, { "chevron_down", "UIComponents/ChevronDown.png" },
            // Glyphs the icon set has no drawing for: made by Tools/UiIcons/make_shapes.js in its manner.
            { "miner", "UIComponents/Miner.png" }, { "hold", "UIComponents/Hold.png" }, { "reject", "UIComponents/Reject.png" }, { "swap", "UIComponents/Swap.png" }, { "fit", "UIComponents/Fit.png" }
        };
        /// <summary>
        /// Pictures that are not glyphs of the set (Tools/UiIcons/make_shapes.js). Since critique round 2 every glyph,
        /// the ones first drawn there included (heart, lift, sell, crane, factory, pennant, mouse, diamond), is in the
        /// set with its native sizes; only the wordmark is left here.
        /// </summary>
        private static readonly Dictionary<string, string> iconOverride = new Dictionary<string, string>
        {
            { "wordmark", "UIComponents/Wordmark.png" }
        };
        private static readonly Vector3[] cornerScratch = new Vector3[4];

        public static Font ResolveFont(Font projectFont)
        {
            MineArt.LoadFonts();
            // -dmUiSoft: the OS font as Unity makes it by itself (unhinted), for before/after pictures.
            if (projectFont != null && UiSnap.Enabled)
            {
                Font = projectFont;
                return Font;
            }
            // Reloads (load game, language switch) keep the OS font and its glyph cache.
            if (osFont != null)
            {
                Font = osFont;
                return Font;
            }
            // The OS resolves the list in order of preference and falls back to the next name, so enumerating every installed
            // font first (Font.GetOSInstalledFontNames: hundreds of files) only to filter this list gave the same font.
            // Japanese kana and kanji the Korean faces lack come from the Japanese ones after them.
            string[] wanted = { "Malgun Gothic", "맑은 고딕", "Noto Sans KR", "Noto Sans CJK KR", "NanumGothic", "Apple SD Gothic Neo", "Yu Gothic UI", "Meiryo", "MS Gothic", "Hiragino Sans", "Segoe UI", "Arial" };
            osFont = Font.CreateDynamicFontFromOSFont(wanted, 18);
            Font = osFont;
            return Font;
        }

        /// <summary>The 9-slice masks (white, tinted per use). Missing sprites fall back to the older masks, then to plain rectangles.</summary>
        public static void ResolveSprites(DeepMineCatalog catalog)
        {
            iconCatalog = catalog;
            icons.Clear();
            iconNames.Clear();
            for (int i = 0; i < tierIcons.Length; i++)
            {
                tierIcons[i].Clear();
            }
            MineArt.Load();
            PanelSprite = R8 = R12 = MineArt.Face;
            ButtonSprite = PillSprite = R4 = MineArt.Small;
            R4Ring = R8Line = R12Line = MineArt.Edge;
            Q8 = catalog.Sprite("UIComponents/Q8.png");
            Q12 = catalog.Sprite("UIComponents/Q12.png");
            Q8Line = catalog.Sprite("UIComponents/Q8Line.png");
            Q12Line = catalog.Sprite("UIComponents/Q12Line.png");
            CircleSprite = MineArt.Disc;
            ShadowSprite = catalog.Sprite("UIComponents/Shadow12.png");
            EdgeFrameSprite = catalog.Sprite("UIComponents/EdgeFrame.png");
            DashSprite = catalog.Sprite("UIComponents/Dash.png");
        }

        /// <summary>
        /// Glyph of the icon set by name ("coin", "lock", "tool_area"; meanings in Logs/UiRedesign/icons/icons.json). Until
        /// UI/Icons/name.png exists it returns the old sprite that stood for the same thing, or null when there was none.
        /// </summary>
        public static Sprite Ic(string name)
        {
            Sprite s;
            if (icons.TryGetValue(name, out s))
            { return s; }
            string old;
            s = MineIcons.Get(name);
            if (s == null && iconCatalog != null && iconOverride.TryGetValue(name, out old))
            { s = iconCatalog.Sprite(old); }
            if (s == null && iconCatalog != null)
            {
                s = iconCatalog.Sprite("UI/Icons/" + name + ".png");
            }
            if (s == null && iconCatalog != null && iconFallback.TryGetValue(name, out old))
            {
                s = iconCatalog.Sprite(old);
            }
            icons[name] = s;
            if (s != null && !iconNames.ContainsKey(s))
            {
                iconNames[s] = name;
            }
            return s;
        }

        /// <summary>
        /// The glyph drawn natively at px (16, 20 or 24; 12 and 32 for the few glyphs made at those sizes), to be shown
        /// 1:1 in an image of exactly that size. Falls back to Ic(name) (the 96 px master, scaled) when there is no such
        /// render. Cached: the path is built once per name and size.
        /// </summary>
        public static Sprite Ic(string name, float px)
        {
            int t = TierIndex(px);
            if (t < 0 || name == null)
            { return Ic(name); }
            Sprite s;
            if (tierIcons[t].TryGetValue(name, out s))
            { return s; }
            s = MineIcons.Get(name);
            if (s == null && iconCatalog != null) s = iconCatalog.Sprite(tierFolders[t] + name + ".png");
            if (s == null)
            {
                s = Ic(name);
            }
            else if (!iconNames.ContainsKey(s))
            {
                iconNames[s] = name;
            }
            tierIcons[t][name] = s;
            return s;
        }

        /// <summary>The same glyph rendered for an image of px (any sprite of the set, at any size); other sprites unchanged.</summary>
        public static Sprite Tier(Sprite sprite, float px)
        {
            string name;
            if (sprite == null || TierIndex(px) < 0 || !iconNames.TryGetValue(sprite, out name))
            { return sprite; }
            return Ic(name, px);
        }

        private static int TierIndex(float px)
        {
            for (int i = 0; i < tierSizes.Length; i++)
            {
                if (Mathf.Abs(px - tierSizes[i]) < 0.01f)
                { return i; }
            }
            return -1;
        }

        // ------------------------------------------------------------------ rects

        public static RectTransform Rect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        /// <summary>Top-left anchored box: x from the left edge, y down from the top edge.</summary>
        public static void TopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(w, h));
        }

        /// <summary>Box of a fixed size centred on the middle of its parent, shifted by (x, y).</summary>
        public static void Center(RectTransform rt, float x, float y, float w, float h)
        {
            Place(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(w, h));
        }

        /// <summary>Full-width strip at the top of the parent: inset left/right, y down from the top edge.</summary>
        public static void TopStrip(RectTransform rt, float left, float right, float y, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -y - h);
            rt.offsetMax = new Vector2(-right, -y);
        }

        /// <summary>Full-width strip at the bottom of the parent: inset left/right, y up from the bottom edge.</summary>
        public static void BottomStrip(RectTransform rt, float left, float right, float y, float h)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(left, y);
            rt.offsetMax = new Vector2(-right, y + h);
        }

        public static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>Corners of a rect in the space of another (bottom-left and top-right), without allocating.</summary>
        public static void CornersIn(RectTransform rt, RectTransform space, out Vector2 min, out Vector2 max)
        {
            rt.GetWorldCorners(cornerScratch);
            Vector3 bl = space.InverseTransformPoint(cornerScratch[0]);
            Vector3 tr = space.InverseTransformPoint(cornerScratch[2]);
            min = new Vector2(bl.x, bl.y);
            max = new Vector2(tr.x, tr.y);
        }

        /// <summary>
        /// Gives a rect its own nested Canvas, so what animates or changes inside re-batches only itself. raycasts: add
        /// the GraphicRaycaster a nested canvas needs for its buttons to be clicked.
        /// Vertex colours stay in gamma space until the shader: converted on the CPU they are rounded to 8 bits in linear
        /// space, where the dark surfaces have three or four levels per channel (Ink900 came out as #0D1616).
        /// </summary>
        public static Canvas OwnCanvas(RectTransform rt, bool raycasts)
        {
            Canvas c = rt.gameObject.AddComponent<Canvas>();
            c.vertexColorAlwaysGammaSpace = true;
            if (raycasts)
            {
                rt.gameObject.AddComponent<GraphicRaycaster>();
            }
            return c;
        }

        // ------------------------------------------------------------------ surfaces

        private static Image Sliced(string name, Transform parent, Sprite sprite, Color color)
        {
            RectTransform rt = Rect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = Image.Type.Sliced;
            }
            return img;
        }

        /// <summary>Rounded surface with 12 px corners: docks, sheets, dialogs, cards.</summary>
        public static Image Panel(string name, Transform parent, Color bg)
        {
            Image panel = Sliced(name, parent, R12, bg);
            MineArt.Trim(panel.transform);
            return panel;
        }

        /// <summary>Fully rounded surface: badges, toasts.</summary>
        public static Image Pill(string name, Transform parent, Color bg)
        {
            return Sliced(name, parent, PillSprite, bg);
        }

        /// <summary>Rounded control surface with 8 px corners: buttons, chips, inputs, rows.</summary>
        public static Image Control(string name, Transform parent, Color bg)
        {
            return Sliced(name, parent, R8, bg);
        }

        /// <summary>Small rounded surface with 4 px corners: keycaps, bars.</summary>
        public static Image Round4(string name, Transform parent, Color bg)
        {
            return Sliced(name, parent, R4, bg);
        }

        /// <summary>Plain rectangle: scrims, hairlines.</summary>
        public static Image Flat(string name, Transform parent, Color color)
        {
            return Sliced(name, parent, null, color);
        }

        /// <summary>One-pixel separator for a vertical list. Lists use these instead of a box per row.</summary>
        public static Image Divider(Transform parent)
        {
            Image img = Flat("Divider", parent, Theme.Hairline);
            img.raycastTarget = false;
            Size(img, -1, 1);
            return img;
        }

        /// <summary>One-pixel separator pinned to the bottom edge of a free-layout parent.</summary>
        public static Image DividerBottom(Transform parent, float inset)
        {
            Image img = Flat("Divider", parent, Theme.RowDivider);
            img.raycastTarget = false;
            BottomStrip(img.rectTransform, inset, inset, 0f, 1f);
            return img;
        }

        // ------------------------------------------------------------------ text and icons

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor)
        {
            RectTransform rt = Rect("Text", parent);
            Text t = rt.gameObject.AddComponent<UiLabel>();
            t.font = MineArt.Typeface(size);
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            return t;
        }

        public static Text Bold(Transform parent, string text, int size, Color color, TextAnchor anchor)
        {
            Text t = Label(parent, text, size, color, anchor);
            t.fontStyle = FontStyle.Bold;
            return t;
        }

        /// <summary>Single-line label that never wraps (values, names): long strings run past the box instead of breaking.</summary>
        public static Text Line(Transform parent, string text, int size, Color color, TextAnchor anchor)
        {
            Text t = Label(parent, text, size, color, anchor);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        /// <summary>
        /// Optical centring for a single-line label that stands beside an icon or alone in a chip or button: its glyphs
        /// are raised by Theme.TextLift of the font size (whole pixels), because the font draws them low in the line.
        /// </summary>
        public static Text Lift(Text t)
        {
            UiTextLift lift = t.gameObject.GetComponent<UiTextLift>();
            if (lift == null)
            {
                lift = t.gameObject.AddComponent<UiTextLift>();
            }
            lift.Pixels = Mathf.Round(t.fontSize * Theme.TextLift);
            return t;
        }

        /// <summary>
        /// An icon image of size x size. A glyph of the set is swapped for its render of that size (16 / 20 / 24), so it
        /// is drawn 1:1 on whole pixels (UiIcon): give it a tier size and keep it there.
        /// </summary>
        public static Image Icon(Transform parent, Sprite sprite, float size, Color tint)
        {
            RectTransform rt = Rect("Icon", parent);
            Image img = rt.gameObject.AddComponent<UiIcon>();
            img.sprite = Tier(sprite, size);
            img.color = tint;
            img.preserveAspect = true;
            img.raycastTarget = false;
            rt.sizeDelta = new Vector2(size, size);
            return img;
        }

        /// <summary>
        /// Character portrait in a square slot. The portrait art is 80x96 with the helmet and eyes in the middle 72x51, so the
        /// image is drawn larger than its slot and the face fills it.
        /// </summary>
        public static Image Portrait(Transform parent, Sprite sprite, float slot)
        {
            RectTransform box = Rect("Portrait", parent);
            box.sizeDelta = new Vector2(slot, slot);
            Image img = Icon(box, sprite, slot, Color.white);
            Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(slot * 1.12f, slot * 1.344f));
            return img;
        }

        // ------------------------------------------------------------------ buttons

        /// <summary>
        /// One button. Its look is a function of (kind, selected, enabled, hover, pressed) and is applied through the
        /// CanvasRenderers of Bg, Icon and Label, so a state change rebuilds no mesh. Do not write Bg/Icon/Label.color:
        /// those stay white and the state colour multiplies them; use SetKind, SetFg or SetSelectedColors instead.
        /// </summary>
        public sealed class UiButton
        {
            public Button Button;
            public Image Bg;
            public Image Icon;
            public Text Label;
            public Text Badge;
            public RectTransform Rt;
            public ButtonKind Kind;
            public UiButtonFx Fx;
            /// <summary>Called when the button is clicked while disabled or locked, after the shake: lead to what unlocks it.</summary>
            public Action LockedClick;
            /// <summary>
            /// Set while a press would do nothing although the button looks usable (a purchase's tick, critique round 4,
            /// S7): a press neither shrinks nor darkens it and calls this instead, so the answer is not a press that fails.
            /// </summary>
            public Action PressHeld;
            private static readonly Color BoneSoft = Theme.GlyphRest;
            // 45 % as the eye sees it (0.45 of alpha rendered at 65 %: a locked glyph looked enabled), 65 % under the pointer.
            private static readonly Color BoneOff = Theme.Seen(Theme.Bone, 0.45f);
            private static readonly Color BoneOffHover = Theme.Seen(Theme.Bone, 0.65f);
            
            private static readonly Color AmberHover = Color.Lerp(Theme.Amber, Color.white, 0.16f);
            private static readonly Color AmberDown = Color.Lerp(Theme.Amber, Color.black, 0.10f);
            private static readonly Color DangerHover = Color.Lerp(Theme.Danger, Color.white, 0.14f);
            private static readonly Color DangerDown = Color.Lerp(Theme.Danger, Color.black, 0.10f);
            private static readonly Color GhostRest = Theme.Alpha(Theme.HoverFill, 0f);
            private static readonly Color ChipHover = Theme.Alpha(Theme.Ink600, Theme.Ink800.a);
            private static readonly Color ChipDown = new Color(58f / 255f, 70f / 255f, 88f / 255f, Theme.Ink800.a);
            private Image lockBadge;
            private Image accent;
            private Color accentColor;
            private bool selected;
            private bool interactable = true;
            private bool locked;
            private bool pressedShown;
            private bool customFg;
            private Color fgRest;
            private Color fgHover;
            private bool customSelected;
            private Color selectedBg;
            private Color selectedFg;
            private bool customOff;
            private Color offFg;
            private bool customFill;
            private Color fillHover;
            private Color fillDown;
            private bool lockAtTop;
            private bool glyphKnown;
            private Vector2 glyphCentre;
            private float glyphSize;
            private Sprite unlockedIcon;
            private Vector2 unlockedIconSize;
            private int bornFrame;
            // What the press scale and the shake have added to Rt's position (see UiMotion.Nudge).
            private readonly UiMotion.Nudge nudge = new UiMotion.Nudge();

            public bool Selected
            {
                get { return selected; }
            }

            /// <summary>This button's record of what scaling about its centre and shaking added (for an owner's own pop).</summary>
            public UiMotion.Nudge Nudge
            {
                get { return nudge; }
            }

            public bool Interactable
            {
                get { return interactable; }
            }

            public bool Locked
            {
                get { return locked; }
            }

            internal void Born()
            {
                bornFrame = Time.frameCount;
                // The press shrinks the face, never the place that takes the click (critique round 2, P4).
                nudge.Hit = Bg;
            }

            /// <summary>Off: dimmed and unclickable, but still hoverable (its tooltip says why) and it shakes when clicked.</summary>
            public void SetInteractable(bool on)
            {
                if (locked)
                {
                    on = false;
                }
                if (interactable == on)
                { return; }
                interactable = on;
                Button.interactable = on;
                Refresh(false);
            }

            /// <summary>
            /// Locked = disabled: the feature exists but has to be bought or unlocked first. One rule (critique round 2,
            /// H15): an icon button or a segment keeps its glyph at 45 % with a lock in the badge slot; a button with a
            /// word beside its glyph (a row) shows a 16 px Low lock in place of the glyph, its word in Low.
            /// </summary>
            public void SetLocked(bool on)
            {
                if (locked == on)
                { return; }
                locked = on;
                bool row = !lockAtTop && Icon != null && Label != null;
                if (row)
                {
                    // The lock is drawn 1:1 at 16 in the glyph's column (the column keeps its width: the word does not move).
                    LayoutElement le = Icon.GetComponent<LayoutElement>();
                    if (on)
                    {
                        unlockedIcon = Icon.sprite;
                        unlockedIconSize = le != null ? new Vector2(le.preferredWidth, le.preferredHeight) : Icon.rectTransform.sizeDelta;
                        Icon.sprite = Ic("lock", Theme.IconSmall);
                        SetIconBox(le, unlockedIconSize.x, Theme.IconSmall);
                    }
                    else if (unlockedIcon != null)
                    {
                        Icon.sprite = unlockedIcon;
                        SetIconBox(le, unlockedIconSize.x, unlockedIconSize.y);
                    }
                }
                else
                {
                    if (on && lockBadge == null)
                    {
                        lockBadge = MakeLockBadge(this);
                    }
                    if (lockBadge != null)
                    {
                        lockBadge.gameObject.SetActive(on);
                    }
                }
                interactable = !on;
                Button.interactable = !on;
                Refresh(false);
            }

            private void SetIconBox(LayoutElement le, float width, float height)
            {
                if (le == null)
                {
                    Icon.rectTransform.sizeDelta = new Vector2(height, height);
                    return;
                }
                le.preferredWidth = width;
                le.preferredHeight = height;
                le.minHeight = height;
            }

            /// <summary>The current choice of a group (open sheet, active tab, switched-on toggle): filled, full-strength content.</summary>
            public void SetSelected(bool on)
            {
                SetSelected(on, false);
            }

            /// <summary>
            /// instant: fill and content change in the same frame, with no tween (a toggle whose content turns dark on a
            /// light fill: halfway through a tween both were the same grey and the word vanished; critique round 2, M6).
            /// </summary>
            public void SetSelected(bool on, bool instant)
            {
                if (selected == on)
                { return; }
                selected = on;
                Refresh(instant);
            }

            /// <summary>Shows the current state at once (no fade): for a button whose content was just swapped for another thing's.</summary>
            public void Snap()
            {
                Refresh(true);
            }

            public void SetKind(ButtonKind kind)
            {
                if (Kind == kind)
                { return; }
                Kind = kind;
                if (Label != null)
                {
                    Label.fontStyle = BoldKind(kind) ? FontStyle.Bold : FontStyle.Normal;
                }
                Refresh(false);
            }

            internal static bool BoldKind(ButtonKind kind)
            {
                return kind == ButtonKind.Primary || kind == ButtonKind.DangerFill || kind == ButtonKind.Light || kind == ButtonKind.Buy;
            }

            public void SetText(string text)
            {
                if (Label != null)
                {
                    Label.text = text;
                }
            }

            public void SetIcon(Sprite sprite)
            {
                if (Icon != null)
                {
                    // A glyph of the set is shown as its render for the image's size.
                    sprite = Tier(sprite, Icon.rectTransform.sizeDelta.x);
                }
                if (Icon != null && Icon.sprite != sprite)
                {
                    Icon.sprite = sprite;
                    Icon.enabled = sprite != null;
                    Refresh(true);
                }
            }

            /// <summary>Own content colours instead of the kind's (a quiet "skip" in Mid that brightens on hover).</summary>
            public void SetFg(Color rest, Color hover)
            {
                customFg = true;
                fgRest = rest;
                fgHover = hover;
                Refresh(true);
            }

            /// <summary>Back to the kind's own content colours (pooled rows).</summary>
            public void ClearFg()
            {
                if (!customFg)
                { return; }
                customFg = false;
                Refresh(true);
            }

            /// <summary>Text colour while the button is off, instead of Low (a price that cannot be paid yet has to stay readable).</summary>
            public void SetOffFg(Color color)
            {
                if (customOff && offFg == color)
                { return; }
                customOff = true;
                offFg = color;
                Refresh(true);
            }

            public void ClearOffFg()
            {
                if (!customOff)
                { return; }
                customOff = false;
                Refresh(true);
            }

            /// <summary>Own hover and pressed fills (a segment on a track is quieter than a button on a dock).</summary>
            public void SetFills(Color hover, Color down)
            {
                customFill = true;
                fillHover = hover;
                fillDown = down;
                Refresh(true);
            }

            /// <summary>
            /// A button with a word that still takes the lock at its glyph's corner instead of in place of its glyph (a
            /// segment of the tool switch). Call before SetLocked.
            /// </summary>
            public void SetLockAtTop()
            {
                lockAtTop = true;
            }

            /// <summary>
            /// Where the glyph is when a layout group places it (centre from the button's centre, y up, and its size):
            /// the lock badge goes to its corner (B4). An icon centred by the factory needs no call.
            /// </summary>
            public void SetBadgeGlyph(Vector2 centre, float size)
            {
                glyphKnown = true;
                glyphCentre = centre;
                glyphSize = size;
                if (lockBadge != null)
                {
                    PlaceAtGlyph(lockBadge.rectTransform, Rt, centre, size, 16f, 16f);
                }
            }

            internal Vector2 BadgeGlyph
            {
                get
                {
                    if (glyphKnown)
                    { return glyphCentre; }
                    if (Icon == null)
                    { return Vector2.zero; }
                    RectTransform i = Icon.rectTransform;
                    bool centred = i.anchorMin == new Vector2(0.5f, 0.5f) && i.anchorMax == new Vector2(0.5f, 0.5f);
                    return centred ? i.anchoredPosition : Vector2.zero;
                }
            }

            internal float BadgeGlyphSize
            {
                get { return glyphKnown ? glyphSize : (Icon != null ? Icon.rectTransform.sizeDelta.x : Theme.IconRail); }
            }

            /// <summary>The lock badge, when the button was ever locked (it dims with the segment's keycap).</summary>
            public Image LockBadge
            {
                get { return lockBadge; }
            }

            /// <summary>Own selected look instead of Ink600 + Bone (a toggle that lights up in its mode colour).</summary>
            public void SetSelectedColors(Color bg, Color fg)
            {
                customSelected = true;
                selectedBg = bg;
                selectedFg = fg;
                Refresh(true);
            }

            /// <summary>Adds the 3 px bar that marks the selected button of a rail (left edge) or a tab row (bottom edge).</summary>
            public void SetAccent(bool leftEdge, Color color)
            {
                if (accent == null)
                {
                    accent = Round4("Accent", Rt, Color.white);
                    accent.raycastTarget = false;
                    accent.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                }
                accentColor = color;
                RectTransform a = accent.rectTransform;
                if (leftEdge)
                {
                    Place(a, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, -20f));
                }
                else
                {
                    Place(a, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(-20f, 3f));
                }
                Refresh(true);
            }

            /// <summary>Tooltip of this button: short noun, shortcut for the keycap, optional one-line description.</summary>
            public UiTip Tip(string title, string key = null, string desc = null)
            {
                return UiTip.Set(Rt.gameObject, title, key, desc);
            }

            /// <summary>Re-applies the look at once (kept for callers written before the redesign).</summary>
            public void Apply()
            {
                Refresh(true);
            }

            /// <summary>The sideways "no" of a disabled or locked button (also for its shortcut key). Use this, not UiMotion.Shake on Rt.</summary>
            public void Shake()
            {
                MineAudio.Cue("reject");
                UiMotion.Shake(Rt, Theme.ShakePixels, Theme.ShakeTime, nudge);
            }

            /// <summary>Back to rest at once: full size, no shake, and (if it was lit) the resting colours.</summary>
            internal void Settle(bool lit)
            {
                UiMotion.StopShake(Rt);
                if (pressedShown || Rt.localScale.x != 1f)
                {
                    pressedShown = false;
                    UiMotion.SnapScaleCentred(Rt, nudge, 1f);
                }
                if (lit)
                {
                    Refresh(true);
                }
            }

            internal void Refresh(bool instant)
            {
                bool hover = Fx != null && Fx.Hover;
                bool down = Fx != null && Fx.Down && PressHeld == null;
                Color bg;
                Color fg;
                Resolve(hover, down && hover, out bg, out fg);
                float d = instant || Time.frameCount == bornFrame || !Rt.gameObject.activeInHierarchy ? 0f : Theme.HoverTime;
                UiMotion.Tint(Bg.canvasRenderer, bg, d);
                if (Label != null)
                {
                    UiMotion.Tint(Label.canvasRenderer, fg, d);
                }
                if (Icon != null)
                {
                    Color tint = MineIcons.IsPixel(Icon.sprite) ? (interactable ? Color.white : Theme.Alpha(Color.white, 0.46f)) :
                        (interactable ? fg : (hover ? BoneOffHover : BoneOff));
                    UiMotion.Tint(Icon.canvasRenderer, tint, d);
                }
                if (accent != null)
                {
                    UiMotion.Tint(accent.canvasRenderer, selected ? accentColor : Theme.Alpha(accentColor, 0f), d);
                }
                bool pressed = down && hover && interactable;
                if (pressed == pressedShown)
                { return; }
                pressedShown = pressed;
                if (d <= 0f)
                {
                    UiMotion.SnapScaleCentred(Rt, nudge, pressed ? Theme.PressScale : 1f);
                }
                else if (pressed)
                {
                    UiMotion.ScaleCentred(Rt, nudge, Theme.PressScale, Theme.PressTime, Ease.OutCubic);
                }
                else
                {
                    UiMotion.ScaleCentred(Rt, nudge, 1f, Theme.ReleaseTime, Ease.Release);
                }
            }

            private void Resolve(bool hover, bool down, out Color bg, out Color fg)
            {
                if (!interactable)
                {
                    // Off, but alive: the pointer still lights it (its tooltip says what is missing).
                    fg = customOff ? offFg : Theme.Low;
                    switch (Kind)
                    {
                        case ButtonKind.Ghost:
                            bg = selected ? Theme.PressFill : (hover ? Theme.HoverFill : GhostRest);
                            break;
                        case ButtonKind.Chip:
                            bg = hover ? ChipHover : Theme.Ink800;
                            break;
                        case ButtonKind.Secondary:
                        case ButtonKind.Danger:
                            // The shape stays (it is a control), half as present; the word in Low says the rest.
                            bg = hover ? Theme.ControlFill : Theme.ControlOff;
                            break;
                        case ButtonKind.Buy:
                            // A price not payable yet is still a control, half as present as one that is (as Secondary off).
                            bg = hover ? Theme.ControlFill : Theme.ControlOff;
                            break;
                        default:
                            bg = hover ? Theme.HoverFill : Theme.RestFill;
                            break;
                    }
                    return;
                }
                switch (Kind)
                {
                    case ButtonKind.Primary:
                        bg = down ? AmberDown : (hover ? AmberHover : Theme.Amber);
                        fg = Theme.OnAmber;
                        return;
                    case ButtonKind.Buy:
                        bg = down ? AmberDown : (hover ? Theme.Amber : Theme.AmberQuiet);
                        fg = hover || down ? Theme.OnAmber : Theme.Amber;
                        return;
                    case ButtonKind.DangerFill:
                        bg = down ? DangerDown : (hover ? DangerHover : Theme.Danger);
                        fg = Theme.OnDanger;
                        return;
                    case ButtonKind.Light:
                        bg = down ? AmberDown : (hover ? AmberHover : Theme.Amber);
                        fg = Theme.Ink900Solid;
                        return;
                    case ButtonKind.Danger:
                        bg = down ? DangerDown : (hover ? Theme.Danger : Theme.Ink900Solid);
                        fg = hover ? Theme.OnDanger : Theme.Danger;
                        return;
                    case ButtonKind.Secondary:
                        // Solid control fills (S1): every surface under a control is solid now, so the light overlays
                        // made for translucent chips are not needed.
                        bg = down ? Theme.ControlSelected : (hover ? Theme.ControlHover : Theme.ControlFill);
                        fg = hover ? Theme.Bone : BoneSoft;
                        break;
                    case ButtonKind.Ghost:
                        bg = down ? (customFill ? fillDown : Theme.PressFill) : (hover ? (customFill ? fillHover : Theme.HoverFill) : GhostRest);
                        fg = hover ? Theme.Bone : BoneSoft;
                        break;
                    case ButtonKind.Chip:
                        bg = down ? ChipDown : (hover ? ChipHover : Theme.Ink800);
                        fg = Theme.Bone;
                        break;
                    default:
                        bg = down ? Theme.PressFill : (hover ? Theme.HoverFill : Theme.RestFill);
                        fg = hover ? Theme.Bone : BoneSoft;
                        break;
                }
                if (customFg)
                {
                    fg = hover ? fgHover : fgRest;
                }
                if (selected)
                {
                    bg = customSelected ? selectedBg : (Kind == ButtonKind.Secondary ? Theme.ControlSelected : Theme.PressFill);
                    fg = customSelected ? selectedFg : Theme.Bone;
                }
            }
        }

        /// <summary>
        /// The badge spot of a glyph (critique round 3, B4: between two rail buttons a badge was read as the other's):
        /// centred on the glyph's top-right corner, glyph centre + (12, -10) for a 24 px glyph, and always inside the
        /// button's own cell. Every badge, dot and lock sits there, cut out of what is under it by a 2 px ring in the
        /// dock's colour. glyph: the glyph's centre from the cell's centre (y up); width, height: the badge, ring not counted.
        /// </summary>
        public static void PlaceAtGlyph(RectTransform ring, RectTransform cell, Vector2 glyph, float glyphSize, float width, float height)
        {
            float w = width + 4f;
            float h = height + 4f;
            Vector2 half = cell.rect.size * 0.5f;
            float x = Mathf.Min(glyph.x + glyphSize * 0.5f, half.x - w * 0.5f);
            float y = Mathf.Min(glyph.y + glyphSize * 0.5f - 2f, half.y - h * 0.5f);
            Place(ring, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(Mathf.Round(x), Mathf.Round(y)), new Vector2(w, h));
        }

        private static Image MakeLockBadge(UiButton b)
        {
            Image ring = Sliced("Lock", b.Rt, CircleSprite, Theme.Ink800Solid);
            ring.type = Image.Type.Simple;
            ring.raycastTarget = false;
            ring.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            PlaceAtGlyph(ring.rectTransform, b.Rt, b.BadgeGlyph, b.BadgeGlyphSize, 16f, 16f);
            // The 16 px lock of the set, 1:1, in Mid: a state, quieter than a badge that asks for attention.
            Image glyph = Icon(ring.transform, Ic("lock", Theme.IconSmall), Theme.IconSmall, Theme.Mid);
            Center(glyph.rectTransform, 0f, 0f, Theme.IconSmall, Theme.IconSmall);
            return ring;
        }

        /// <summary>Button surface with no content: the caller places its own children (cards, whole-block buttons).</summary>
        public static UiButton Blank(Transform parent, ButtonKind kind, UnityAction onClick, bool fallbackClick = true)
        {
            UiButton b = new UiButton();
            Image bg = Control("Button", parent, Color.white);
            if (kind == ButtonKind.Primary || kind == ButtonKind.Secondary || kind == ButtonKind.Light || kind == ButtonKind.Buy || kind == ButtonKind.Danger || kind == ButtonKind.DangerFill)
                bg.sprite = MineArt.Key;
            b.Rt = bg.rectTransform;
            b.Bg = bg;
            b.Kind = kind;
            b.Button = bg.gameObject.AddComponent<Button>();
            b.Button.targetGraphic = bg;
            // The stock colour tint is replaced by UiButtonFx (hover, press, shake), which works through UiMotion.
            b.Button.transition = Selectable.Transition.None;
            // No keyboard navigation: the game owns the keys, and a clicked button must not stay highlighted.
            Navigation nav = b.Button.navigation;
            nav.mode = Navigation.Mode.None;
            b.Button.navigation = nav;
            if (onClick != null)
            {
                b.Button.onClick.AddListener(onClick);
                // Let the action claim its own sound first. A cancelled press or drag never clicks.
                if (fallbackClick) b.Button.onClick.AddListener(() => MineAudio.Cue("click"));
            }
            b.Fx = bg.gameObject.AddComponent<UiButtonFx>();
            b.Fx.Owner = b;
            if (kind == ButtonKind.Chip)
            {
                // A chip that is a button has the same inner edge as one that only shows a number.
                Edge(b.Rt, 8);
            }
            b.Born();
            b.Refresh(true);
            return b;
        }

        /// <summary>Button with an optional icon (20 px) and a text label side by side. 44 px tall unless sized otherwise.</summary>
        public static UiButton Button(Transform parent, Sprite icon, string label, int fontSize, ButtonKind kind,
            UnityAction onClick, bool fallbackClick = true)
        {
            UiButton b = Blank(parent, kind, onClick, fallbackClick);
            HorizontalLayoutGroup h = b.Rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(12, 12, 0, 0);
            h.spacing = 8;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            if (icon != null)
            {
                b.Icon = Icon(b.Rt, icon, Theme.IconInline, Color.white);
                LayoutElement le = b.Icon.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = Theme.IconInline;
                le.preferredHeight = Theme.IconInline;
            }
            if (label != null)
            {
                b.Label = Lift(Line(b.Rt, label, fontSize, Color.white, TextAnchor.MiddleCenter));
                if (UiButton.BoldKind(kind))
                {
                    b.Label.fontStyle = FontStyle.Bold;
                }
            }
            Size(b.Bg, -1, Theme.ControlHeight);
            b.Refresh(true);
            return b;
        }

        /// <summary>Square button showing only an icon: 24 px glyph from 44 px up, else 20 px. Give it a tooltip (b.Tip).</summary>
        public static UiButton IconButton(Transform parent, Sprite icon, float size, ButtonKind kind, UnityAction onClick)
        {
            return IconButton(parent, icon, size, size >= 44f ? Theme.IconRail : Theme.IconInline, kind, onClick);
        }

        public static UiButton IconButton(Transform parent, Sprite icon, float size, float iconSize, ButtonKind kind, UnityAction onClick)
        {
            UiButton b = Blank(parent, kind, onClick);
            b.Rt.sizeDelta = new Vector2(size, size);
            b.Icon = Icon(b.Rt, icon, iconSize, Color.white);
            b.Icon.enabled = icon != null;
            Center(b.Icon.rectTransform, 0f, 0f, iconSize, iconSize);
            b.Refresh(true);
            return b;
        }

        /// <summary>Icon button with its tooltip in one call: name, shortcut for the keycap, one description line.</summary>
        public static UiButton IconButton(Transform parent, string icon, float size, string tip, string key, string desc, UnityAction onClick)
        {
            UiButton b = IconButton(parent, Ic(icon), size, ButtonKind.Ghost, onClick);
            b.Tip(tip, key, desc);
            return b;
        }

        /// <summary>Icon above its name: main entries where the word says what the button opens.</summary>
        public static UiButton StackButton(Transform parent, Sprite icon, string label, float width, float height, UnityAction onClick)
        {
            UiButton b = Blank(parent, ButtonKind.Ghost, onClick);
            b.Rt.sizeDelta = new Vector2(width, height);
            b.Icon = Icon(b.Rt, icon, Theme.IconRail, Color.white);
            Place(b.Icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(Theme.IconRail, Theme.IconRail));
            b.Label = Line(b.Rt, label, 15, Color.white, TextAnchor.LowerCenter);
            Stretch(b.Label.rectTransform, 2, 7, 2, 0);
            b.Refresh(true);
            return b;
        }

        // ------------------------------------------------------------------ bars

        public sealed class Bar
        {
            public RectTransform Fill;
            public Image FillImage;
            private float last = -1f;

            /// <summary>Moves the fill (anchors only, no layout); a change under 0.2 % is not worth a mesh.</summary>
            public void Set(float t)
            {
                t = Mathf.Clamp01(t);
                if (Mathf.Abs(t - last) < 0.002f)
                { return; }
                last = t;
                Fill.anchorMax = new Vector2(t, 1f);
            }
        }

        /// <summary>
        /// Thin value bar with rounded ends: an Ink600 track and one flat fill. A bar that changes many times a second
        /// belongs on a nested Canvas with its block (see FOUNDATION_API.md), or it re-batches the canvas it sits on.
        /// </summary>
        public static Bar MakeBar(Transform parent, Color fill)
        {
            Bar b = new Bar();
            Image bg = Round4("Bar", parent, Theme.Track);
            bg.raycastTarget = false;
            Image f = Round4("Fill", bg.transform, fill);
            f.raycastTarget = false;
            MineArt.Gauge(bg, f);
            b.FillImage = f;
            b.Fill = f.rectTransform;
            b.Fill.anchorMin = Vector2.zero;
            b.Fill.anchorMax = new Vector2(0.5f, 1f);
            b.Fill.offsetMin = Vector2.zero;
            b.Fill.offsetMax = Vector2.zero;
            return b;
        }

        public static RectTransform BarRect(Bar b)
        {
            return (RectTransform)b.Fill.parent;
        }

        // ------------------------------------------------------------------ layout

        public static LayoutElement Size(Component c, float w, float h)
        {
            LayoutElement le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null)
            {
                le = c.gameObject.AddComponent<LayoutElement>();
            }
            if (w >= 0)
            {
                le.preferredWidth = w;
                le.minWidth = w;
            }
            if (h >= 0)
            {
                le.preferredHeight = h;
                le.minHeight = h;
            }
            return le;
        }

        /// <summary>Takes the free space of a row, so what follows is pushed to the far edge.</summary>
        public static LayoutElement Flexible(Component c)
        {
            LayoutElement le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null)
            {
                le = c.gameObject.AddComponent<LayoutElement>();
            }
            le.flexibleWidth = 1f;
            le.minWidth = 0f;
            return le;
        }

        public static RectTransform Spacer(Transform parent)
        {
            RectTransform rt = Rect("Spacer", parent);
            Flexible(rt);
            return rt;
        }

        public static VerticalLayoutGroup VList(Component c, int spacing, int padding)
        {
            VerticalLayoutGroup v = c.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(padding, padding, padding, padding);
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            v.childAlignment = TextAnchor.UpperLeft;
            return v;
        }

        public static HorizontalLayoutGroup HList(Component c, int spacing, int padding)
        {
            HorizontalLayoutGroup h = c.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = new RectOffset(padding, padding, padding, padding);
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            return h;
        }

        /// <summary>List row: no box of its own, a fixed height and a horizontal layout. Follow it with a Divider.</summary>
        public static RectTransform Row(Transform parent, float height)
        {
            RectTransform rt = Rect("Row", parent);
            Size(rt, -1, height);
            HList(rt, 16, 0);
            return rt;
        }

        /// <summary>Section title inside a window body, with air above it and a little below.</summary>
        public static Text Section(Transform parent, string text)
        {
            Text t = Bold(parent, text, 20, Theme.Bone, TextAnchor.LowerLeft);
            Size(t, -1, 48);
            Size(Rect("Gap", parent), -1, 10);
            return t;
        }

        /// <summary>Scroll view with a vertical content container (non-virtualized; for short lists).</summary>
        public static RectTransform ScrollArea(Transform parent, out ScrollRect scroll)
        {
            Image view = Flat("Scroll", parent, Theme.Clear);
            scroll = view.gameObject.AddComponent<ScrollRect>();
            view.gameObject.AddComponent<RectMask2D>();
            RectTransform content = Rect("Content", view.transform);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = new Vector2(0f, 0f);
            VerticalLayoutGroup v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 0;
            v.padding = new RectOffset(0, 0, 0, 8);
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            ContentSizeFitter fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 36f;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            return content;
        }

        /// <summary>
        /// Text field, 40 high: an optional glyph on the left (search), 15 px text. Its text is not lifted like other
        /// labels (the caret would not follow): its box is cut 4 px short at the bottom instead, which raises it by 2.
        /// </summary>
        public static InputField Input(Transform parent, Sprite icon, string placeholder, float width)
        {
            Image bg = Control("Input", parent, Theme.ControlFill);
            bg.rectTransform.sizeDelta = new Vector2(width, Theme.ControlH);
            InputField f = bg.gameObject.AddComponent<InputField>();
            f.transition = Selectable.Transition.None;
            Navigation nav = f.navigation;
            nav.mode = Navigation.Mode.None;
            f.navigation = nav;
            float left = Theme.S12;
            if (icon != null)
            {
                Image glyph = Icon(bg.transform, icon, Theme.IconInline, Theme.Low);
                Place(glyph.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(Theme.S12, 0f), new Vector2(Theme.IconInline, Theme.IconInline));
                left = Theme.S12 + Theme.IconInline + Theme.S8;
            }
            Text text = Line(bg.transform, "", Theme.F15, Theme.Bone, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform, left, 4, Theme.S12, 0);
            text.supportRichText = false;
            Text ph = Line(bg.transform, placeholder, Theme.F15, Theme.Low, TextAnchor.MiddleLeft);
            Stretch(ph.rectTransform, left, 4, Theme.S12, 0);
            f.textComponent = text;
            f.placeholder = ph;
            f.targetGraphic = bg;
            f.selectionColor = Theme.Alpha(Theme.Info, 0.35f);
            f.caretColor = Theme.Bone;
            f.customCaretColor = true;
            return f;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
            }
        }
    }

    /// <summary>
    /// Pointer feedback of every UiKit button: hover fill and full-strength content in 90 ms, press to 0.95 in 60 ms,
    /// release with a small overshoot in 130 ms, and a sideways shake when a disabled or locked button is clicked.
    /// It only records the pointer state; the colours and the motion are the owner's (UiButton.Refresh via UiMotion).
    /// </summary>
    public sealed class UiButtonFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public UiKit.UiButton Owner;
        public bool Hover;
        public bool Down;
        private bool offAtPress;

        public void OnPointerEnter(PointerEventData eventData)
        {
            Hover = true;
            Owner.Refresh(false);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            Hover = false;
            Owner.Refresh(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // Latched here: the click handler runs before OnPointerClick below and may disable its own button.
            offAtPress = !Owner.Interactable;
            if (offAtPress && Owner.LockedClick == null)
            {
                // "Not yet" and nothing opens: the tooltip is the answer (what unlocks it), so it stays up through the shake.
                UiTooltip.HoldHovered(2f);
            }
            else
            {
                // A press answers for itself, and a locked one that opens its panel or the upgrade answers there: the
                // tooltip (a flashed one too) is gone in this frame, not left over what opens (critique round 2, M1).
                UiTooltip.Press();
            }
            if (eventData.button != PointerEventData.InputButton.Left)
            { return; }
            Down = true;
            Owner.Refresh(false);
            if (Owner.PressHeld != null && Owner.Interactable)
            {
                Owner.PressHeld();
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!Down)
            { return; }
            Down = false;
            Owner.Refresh(false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            // Only a button that was off when it was pressed and still is: a valid click that switched its own button off is no "no".
            if (eventData.button != PointerEventData.InputButton.Left || !offAtPress || Owner.Interactable)
            { return; }
            Owner.Shake();
            if (Owner.LockedClick != null)
            {
                Owner.LockedClick();
            }
        }

        private void OnDisable()
        {
            // A pooled or hidden button comes back at rest, never half pressed or still lit.
            bool lit = Hover || Down;
            Hover = false;
            Down = false;
            Owner.Settle(lit);
        }
    }
}
