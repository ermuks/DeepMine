using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// Underground map. The sheet is as big as the dug area needs (critique round 2, S2): 480 x 320 of picture while the
    /// mine is less than 20 m deep, else the dug area plus 20 % at 12 px per metre, within the screen. It is drawn from
    /// the chunks' air statistics (16x16-cell blocks) at half the size it is shown, never as a full image of the world,
    /// and can be zoomed (wheel, the buttons on the picture) and dragged. Ground that was opened up is drawn in the colour
    /// of its material; what nobody has dug near stays one unknown tone. The ground is drawn into a base buffer only when
    /// the view or the terrain changed; lifts and crew are stamped on a copy of it, and nothing is uploaded when nothing
    /// moved (P5). Sale points and my miner are the legend's own glyphs over the picture, kept 12 px inside it and clear
    /// of the zoom buttons' column (critique round 3, D8). A 1 px Bone frame with no fill shows what the game view looks
    /// at; a click sends the view there and the sheet stays.
    /// </summary>
    public sealed class MapView
    {
        private const float LegendRow = 32f;
        private const float LegendGap = Theme.S8;
        private const double MinScale = 0.02;
        private const double MaxScale = 80.0;
        private const float RenderEvery = 0.5f;
        private const float RenderEveryMoving = 0.05f;
        private const int MaxSaleMarks = 12;
        /// <summary>The picture of a young mine (less than this deep) is the smallest one: 480 x 320.</summary>
        private const double YoungDepth = 20.0;
        private const float MinPictureWidth = 480f;
        private const float MinPictureHeight = 320f;
        /// <summary>Screen pixels per metre a dug area is shown at before the screen limits it.</summary>
        private const float PixelsPerMeter = 12f;
        private const double Margin = 1.2;
        /// <summary>The zoom buttons stand in a column this wide at the picture's right edge, on a dark band (D8).</summary>
        private const float ZoomColumn = 48f;
        /// <summary>Marks never come nearer an edge of the picture (or the zoom column) than this.</summary>
        private const float MarkInset = 12f;
        /// <summary>The view frame and its legend entry: 1 px Bone at 80 %, no fill.</summary>
        private static readonly Color FrameLine = Theme.Seen(Theme.Bone, 0.8f);
        private static readonly Color32 Sky = new Color32(74, 116, 148, 255);
        // Dug-out ground is darker than the sheet around the map: where a tunnel reaches the picture's edge the edge still shows.
        private static readonly Color32 Rock = new Color32(46, 41, 40, 255);
        private static readonly Color32 Air = new Color32(5, 7, 10, 255);
        private static readonly Color32 Partial = new Color32(25, 24, 25, 255);
        // Bone at 70 %: Info is the info toast's colour only (I6), and the view frame is the select tool's blue.
        private static readonly Color32 LiftColor = new Color32(0xF1, 0xEE, 0xE6, 255);
        /// <summary>A worker: Bone at 85 % (S6), 2 x 2 px, 3 x 3 from this many px per metre (a worker is about that wide then).</summary>
        private static readonly Color32 CrewColor = new Color32(241, 238, 230, 217);
        private const float BigDotsFrom = 3f;
        /// <summary>Map tones by material key: the tileset's colours, a third darker, so the markers stay the brightest things.</summary>
        private static readonly string[] toneKeys = { "Soil", "Sand", "Gravel", "Stone", "Coal", "CopperOre", "IronOre", "Obsidian", "SilverOre", "GoldOre", "RubyOre", "EmeraldOre", "DiamondOre", "Basalt", "DeepCrystal", "AbyssOre", "AncientOre", "Bridge", "OilShale", "CrudeOil", "Granite", "Quartz", "Amethyst", "Magma" };
        private static readonly int[] toneValues = { 0x6E4E36, 0x9C8558, 0x6F6A62, 0x555A63, 0x33363C, 0xA8623A, 0x8A5648, 0x302848, 0xA9B2BC, 0xC99B38, 0xB23C46, 0x3A9562, 0x74C4D6, 0x3C4048, 0x7E62C4, 0x45399C, 0xBE7E2A, 0xB2804C, 0x403830, 0x1C2A2E, 0x6A5C5A, 0x8E949E, 0x6E46A0, 0xE0782A };

        /// <summary>One entry of the legend: its mark and its word, laid out in rows that fit the sheet's width.</summary>
        private sealed class LegendEntry
        {
            public Image Mark;
            public Text Label;
            public float Width;
            public float MarkWidth;
            public float MarkHeight;
        }

        private IGameUiHost host;
        private GameWorld w;
        private HudController hud;
        private RectTransform root;
        private RectTransform mapRect;
        private RectTransform strip;
        private RawImage image;
        private MapDots crewDots;
        private RectTransform viewFrame;
        private RectTransform meMark;
        private RectTransform stationMark;
        private readonly RectTransform[] saleMarks = new RectTransform[MaxSaleMarks];
        /// <summary>The glyph of each sale mark and whether it shows an underground one (outpost) now.</summary>
        private readonly Image[] saleGlyphs = new Image[MaxSaleMarks];
        private readonly bool[] saleOutpost = new bool[MaxSaleMarks];
        private readonly LegendEntry[] legend = new LegendEntry[7];
        private Sprite sellGlyph;
        private Sprite outpostGlyph;
        private Image legendInfo;
        private Color32[] tones;
        private Texture2D tex;
        private Color32[] pixels;
        private Color32[] basePixels;
        private long[] columnCell;
        private int[] columnChunk;
        private TerrainChunk[] columnTerrain;
        private int texW;
        private int texH;
        private double scale = 0.64;
        private double centerX;
        private double centerY;
        private float timer;
        private bool moved;
        private Vector2 frameMin = new Vector2(-1f, -1f);
        private Vector2 frameSize;
        private double baseScale = -1.0;
        private double baseX;
        private double baseY;
        private int baseW;
        private int baseH;
        private long baseTerrain = long.MinValue;
        private long stampKey = long.MinValue;
        private float stripHeight = LegendRow;

        public void Build(IGameUiHost h, RectTransform viewRoot, HudController owner)
        {
            host = h;
            w = h.World;
            hud = owner;
            root = viewRoot;
            Localization loc = w.Defs.Loc;
            BuildTones();
            // Own canvas: the frame of the game view moves with the camera and must re-batch nothing else.
            mapRect = UiKit.Rect("Map", root);
            UiKit.Stretch(mapRect, 0, LegendRow + LegendGap, 0, 0);
            UiKit.OwnCanvas(mapRect, true);
            mapRect.gameObject.AddComponent<RectMask2D>();
            GameObject go = new GameObject("MapImage", typeof(RectTransform));
            go.transform.SetParent(mapRect, false);
            image = go.AddComponent<RawImage>();
            UiKit.Stretch(image.rectTransform, 0, 0, 0, 0);
            MapPointer pointer = go.AddComponent<MapPointer>();
            pointer.Owner = this;
            // The crew over the picture and under every mark, my miner's diamond included (S6).
            GameObject dotsGo = new GameObject("Crew", typeof(RectTransform));
            dotsGo.transform.SetParent(mapRect, false);
            crewDots = dotsGo.AddComponent<MapDots>();
            crewDots.raycastTarget = false;
            crewDots.color = CrewColor;
            UiKit.Stretch(crewDots.rectTransform, 0, 0, 0, 0);
            for (int i = 0; i < MaxSaleMarks; i++)
            {
                // The glyphs of the markers over the buildings in the world (W2): the stall for a sale point, the anvil for the station.
                // Bone on an Ink900 disc, like the markers in the world: Amber is money only (I4).
                saleMarks[i] = Mark(UiKit.Ic("sell"), Theme.IconSmall, Theme.Bone, true);
                saleGlyphs[i] = saleMarks[i].GetChild(0).GetComponent<Image>();
            }
            // An underground sale point is the sale point's glyph with its down badge, as on the Build sheet (g3).
            sellGlyph = UiKit.Tier(UiKit.Ic("sell"), Theme.IconSmall);
            outpostGlyph = UiKit.Tier(UiKit.Ic("outpost"), Theme.IconSmall);
            stationMark = Mark(UiKit.Ic("upgrade"), Theme.IconSmall, Theme.Bone, true);
            // What the game view looks at: four 1 px Bone lines, no fill (D8: a mode colour with a fill read as a selection).
            viewFrame = UiKit.Rect("View", mapRect);
            viewFrame.anchorMin = Vector2.zero;
            viewFrame.anchorMax = Vector2.zero;
            viewFrame.pivot = Vector2.zero;
            LineBox(viewFrame);
            // My miner: the one "me" diamond with its dark edge, as over his helmet and in the depth chip (B1).
            meMark = Mark(MeMark.Ui, MeMark.Size, Color.white, false);
            // The zoom buttons' column: Ink900 at 70 % over the picture's right edge, so the buttons read over any ground.
            Image column = UiKit.Flat("ZoomColumn", mapRect, Theme.Seen(Theme.Ink900Solid, 0.7f));
            column.raycastTarget = false;
            UiKit.Place(column.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(ZoomColumn, 0f));
            // The corners of the picture are cut to the sheet's 8 px: a frame in the sheet's colour, hollow in the middle.
            Sprite cut = h.Catalog.Sprite("UIComponents/R8Cut.png");
            if (cut != null)
            {
                Image corners = UiKit.Flat("Corners", mapRect, Theme.SheetBody);
                corners.sprite = cut;
                corners.type = Image.Type.Sliced;
                corners.fillCenter = false;
                corners.raycastTarget = false;
                UiKit.Stretch(corners.rectTransform, 0, 0, 0, 0);
            }
            // Fit, zoom in, zoom out: on the picture's top right corner, so the legend below has the whole width.
            MapButton(0, "fit", loc.T("map.fit"), loc.T("map.fit_tip"), Fit);
            MapButton(1, "plus", loc.T("map.zoom_in"), null, () => Zoom(1.0 / 1.5, 0.5f, 0.5f));
            MapButton(2, "minus", loc.T("map.zoom_out"), null, () => Zoom(1.5, 0.5f, 0.5f));
            strip = UiKit.Rect("Strip", root);
            UiKit.BottomStrip(strip, 0, 0, 0, LegendRow);
            legend[0] = Legend(UiKit.Ic("sell"), Theme.IconSmall, Theme.IconSmall, Theme.Bone, loc.T("map.sale"));
            legend[1] = Legend(UiKit.Ic("upgrade"), Theme.IconSmall, Theme.IconSmall, Theme.Bone, loc.T("facility.UpgradeTerminal"));
            legend[2] = Legend(null, 14f, 3f, Theme.Alpha(Theme.Bone, 0.7f), loc.T("map.lift"));
            legend[3] = Legend(null, 3f, 3f, CrewColor, loc.T("map.crew"));
            legend[4] = Legend(MeMark.Ui, MeMark.Size, MeMark.Size, Color.white, loc.T("map.me"));
            legend[5] = Legend(null, 14f, 12f, Theme.Clear, loc.T("map.view"));
            LineBox(legend[5].Mark.rectTransform);
            legend[6] = Legend(UiKit.Ic("outpost"), Theme.IconSmall, Theme.IconSmall, Theme.Bone, loc.T("build.name.outpost"));
            // How to move about on it: for whoever asks, on a quiet glyph (it was a third of the legend's line).
            legendInfo = UiKit.Icon(strip, UiKit.Ic("info"), Theme.IconInline, Theme.Low);
            legendInfo.raycastTarget = true;
            UiTip.Set(legendInfo.gameObject, loc.T("map.how"), null, loc.T("map.click")).At(TipSide.Above);
        }

        /// <summary>A colour per material id, looked up by key once (an id the table does not know keeps the unknown tone).</summary>
        private void BuildTones()
        {
            MaterialDef[] defs = w.Defs.Materials.ById;
            tones = new Color32[256];
            for (int i = 0; i < tones.Length; i++)
            {
                tones[i] = Rock;
            }
            for (int i = 1; i < defs.Length; i++)
            {
                if (defs[i] == null)
                { continue; }
                // The catalog's tone first (data, replaceable with the art), then the built-in table.
                int at = Array.IndexOf(toneKeys, defs[i].Key);
                if (defs[i].MapRgb < 0 && at < 0)
                { continue; }
                int rgb = defs[i].MapRgb >= 0 ? MapTone(defs[i].MapRgb) : toneValues[at];
                tones[i] = new Color32((byte)(rgb >> 16), (byte)((rgb >> 8) & 255), (byte)(rgb & 255), 255);
            }
        }

        /// <summary>A catalog colour as a map tone: a third darker, like the built-in table, so the markers stay brightest.</summary>
        private static int MapTone(int rgb)
        {
            int r = (rgb >> 16) * 2 / 3;
            int g = ((rgb >> 8) & 255) * 2 / 3;
            int b = (rgb & 255) * 2 / 3;
            return (r << 16) | (g << 8) | b;
        }

        private bool HasOutpost()
        {
            IList<Facility> facilities = w.Facilities.All;
            for (int i = 0; i < facilities.Count; i++)
            {
                if (facilities[i].kind == FacilityKind.Outpost)
                { return true; }
            }
            return false;
        }

        /// <summary>Four 1 px lines along the edges of a rect (the view frame and its legend entry): crisp at any size, no fill.</summary>
        private static void LineBox(RectTransform box)
        {
            for (int i = 0; i < 4; i++)
            {
                Image line = UiKit.Flat("Line", box, FrameLine);
                line.raycastTarget = false;
                RectTransform rt = line.rectTransform;
                bool across = i < 2;
                rt.anchorMin = across ? new Vector2(0f, i) : new Vector2(i - 2, 0f);
                rt.anchorMax = across ? new Vector2(1f, i) : new Vector2(i - 2, 1f);
                rt.pivot = across ? new Vector2(0.5f, i) : new Vector2(i - 2, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = across ? new Vector2(0f, 1f) : new Vector2(1f, -2f);
            }
        }

        /// <summary>disc: the glyph on a 22 px Ink900 disc (the buildings), else the picture alone (my miner's diamond).</summary>
        private RectTransform Mark(Sprite sprite, float size, Color color, bool disc)
        {
            if (disc)
            {
                Image back = UiKit.Pill("Mark", mapRect, Theme.Ink900Solid);
                back.sprite = UiKit.CircleSprite;
                back.type = Image.Type.Simple;
                back.raycastTarget = false;
                RectTransform d = back.rectTransform;
                d.anchorMin = Vector2.zero;
                d.anchorMax = Vector2.zero;
                d.pivot = new Vector2(0.5f, 0.5f);
                d.sizeDelta = new Vector2(size + 6f, size + 6f);
                Image glyph = UiKit.Icon(d, sprite, size, color);
                UiKit.Center(glyph.rectTransform, 0f, 0f, size, size);
                back.gameObject.SetActive(false);
                return d;
            }
            // The diamond carries its own dark edge.
            Image img = UiKit.Icon(mapRect, sprite, size, color);
            RectTransform rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            img.gameObject.SetActive(false);
            return rt;
        }

        /// <summary>One entry of the legend: the mark as it is drawn on the map (a glyph, or a plain shape) and what it is.</summary>
        private LegendEntry Legend(Sprite sprite, float width, float height, Color color, string label)
        {
            LegendEntry e = new LegendEntry();
            e.Mark = UiKit.Flat("Mark", strip, color);
            e.Mark.raycastTarget = false;
            if (sprite != null)
            {
                bool ring = ReferenceEquals(sprite, UiKit.R4Ring);
                e.Mark.sprite = ring ? sprite : UiKit.Tier(sprite, width);
                e.Mark.type = ring ? Image.Type.Sliced : Image.Type.Simple;
                e.Mark.fillCenter = !ring;
                e.Mark.preserveAspect = !ring;
            }
            e.MarkWidth = width;
            e.MarkHeight = height;
            e.Label = UiKit.Lift(UiKit.Caption(strip, label, TextAnchor.MiddleLeft));
            float labelWidth = Mathf.Ceil(e.Label.preferredWidth);
            e.Label.rectTransform.sizeDelta = new Vector2(labelWidth, LegendRow);
            e.Width = 16f + 6f + labelWidth;
            return e;
        }

        /// <summary>
        /// The legend in rows across `width`, from the content inset: only the marks the map shows now (no lift yet, no
        /// lift in the legend). Returns the height it takes.
        /// </summary>
        private float LayoutLegend(float width)
        {
            float x = UiKit.Sheet.Bleed;
            float y = 0f;
            float right = width - UiKit.Sheet.Bleed;
            for (int i = 0; i < legend.Length; i++)
            {
                LegendEntry e = legend[i];
                // Entry 2 was the lift's (lifts are gone): never shown.
                bool shown = i != 2 && (i != 3 || w.Crew.Count > 0) && (i != 6 || HasOutpost());
                e.Mark.gameObject.SetActive(shown);
                e.Label.gameObject.SetActive(shown);
                if (!shown)
                { continue; }
                if (x > UiKit.Sheet.Bleed && x + e.Width > right)
                {
                    x = UiKit.Sheet.Bleed;
                    y += LegendRow;
                }
                UiKit.TopLeft(e.Mark.rectTransform, x + Mathf.Round((16f - e.MarkWidth) * 0.5f), y + Mathf.Round((LegendRow - e.MarkHeight) * 0.5f), e.MarkWidth, e.MarkHeight);
                UiKit.TopLeft(e.Label.rectTransform, x + 16f + 6f, y, e.Label.rectTransform.sizeDelta.x, LegendRow);
                x += e.Width + Theme.S16;
            }
            if (x > UiKit.Sheet.Bleed && x + Theme.IconInline > right)
            {
                x = UiKit.Sheet.Bleed;
                y += LegendRow;
            }
            UiKit.TopLeft(legendInfo.rectTransform, x, y + (LegendRow - Theme.IconInline) * 0.5f, Theme.IconInline, Theme.IconInline);
            return y + LegendRow;
        }

        /// <summary>One of the three buttons in a column on the picture's top right corner (above the picture, under nothing).</summary>
        private void MapButton(int slot, string icon, string title, string desc, UnityEngine.Events.UnityAction onClick)
        {
            UiKit.UiButton b = UiKit.IconButton(mapRect, UiKit.Ic(icon), 32f, Theme.IconInline, ButtonKind.Secondary, onClick);
            UiKit.Place(b.Rt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-Theme.S8, -(Theme.S8 + slot * 36f)), new Vector2(32f, 32f));
            b.Tip(title, null, desc).At(TipSide.Left);
        }

        /// <summary>The picture, for input checks and the recorder.</summary>
        public RectTransform ImageRect
        {
            get { return image.rectTransform; }
        }

        public void Dispose()
        {
            if (tex != null)
            {
                UnityEngine.Object.Destroy(tex);
                tex = null;
            }
        }

        /// <summary>
        /// The body this map wants (S2): picture plus legend. A mine under 20 m gets the 480 x 320 picture; a deeper one
        /// the dug area plus 20 % at 12 px per metre, scaled down to fit maxWidth x maxBody, never under 480 x 320.
        /// </summary>
        public Vector2 Measure(float maxWidth, float maxBody)
        {
            double minX;
            double maxX;
            double minY;
            double maxY;
            Bounds(out minX, out maxX, out minY, out maxY);
            float pw = MinPictureWidth;
            float ph = MinPictureHeight;
            if (-minY >= YoungDepth)
            {
                pw = (float)((maxX - minX) * Margin * PixelsPerMeter);
                ph = (float)((maxY - minY) * Margin * PixelsPerMeter);
            }
            float legendHeight = LayoutLegend(Mathf.Clamp(pw, MinPictureWidth, maxWidth));
            float maxPicture = Mathf.Max(MinPictureHeight, maxBody - LegendGap - legendHeight);
            float k = Mathf.Min(1f, Mathf.Min(maxWidth / Mathf.Max(1f, pw), maxPicture / Mathf.Max(1f, ph)));
            // Even sizes: a texel of the picture is 2 x 2 screen pixels.
            pw = Mathf.Round(Mathf.Clamp(pw * k, MinPictureWidth, maxWidth) * 0.5f) * 2f;
            ph = Mathf.Round(Mathf.Clamp(ph * k, MinPictureHeight, maxPicture) * 0.5f) * 2f;
            stripHeight = LayoutLegend(pw);
            UiKit.BottomStrip(strip, 0, 0, 0, stripHeight);
            UiKit.Stretch(mapRect, 0, stripHeight + LegendGap, 0, 0);
            return new Vector2(pw, ph + LegendGap + stripHeight);
        }

        /// <summary>The sheet is on screen (again) at the size Measure gave it: the picture is fitted and drawn at once.</summary>
        public void Enter()
        {
            EnsureTexture();
            Fit();
            Render();
            timer = RenderEvery;
        }

        /// <summary>Half the size the map is shown at (point-filtered: one texel is 2x2 screen pixels). Made again only if the sheet changed size.</summary>
        private void EnsureTexture()
        {
            Rect r = mapRect.rect;
            int tw = Mathf.Max(16, Mathf.RoundToInt(r.width * 0.5f));
            int th = Mathf.Max(16, Mathf.RoundToInt(r.height * 0.5f));
            if (tex != null && tw == texW && th == texH)
            { return; }
            Dispose();
            texW = tw;
            texH = th;
            tex = new Texture2D(texW, texH, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            pixels = new Color32[texW * texH];
            basePixels = new Color32[texW * texH];
            columnCell = new long[texW];
            columnChunk = new int[texW];
            columnTerrain = new TerrainChunk[texW];
            baseScale = -1.0;
            image.texture = tex;
        }

        /// <summary>Everything that was dug, the camp, the lifts and my miner.</summary>
        private void Bounds(out double minX, out double maxX, out double minY, out double maxY)
        {
            TerrainStore t = w.Terrain;
            minX = w.Player.Motor.X;
            maxX = minX;
            minY = Math.Min(0.0, w.Player.Motor.Y);
            maxY = 4.0;
            if (t.ModifiedMinChunkX <= t.ModifiedMaxChunkX)
            {
                minX = Math.Min(minX, t.ModifiedMinChunkX * WorldConstants.ChunkMeters);
                maxX = Math.Max(maxX, (t.ModifiedMaxChunkX + 1) * WorldConstants.ChunkMeters);
                minY = Math.Min(minY, t.ModifiedMinChunkY * WorldConstants.ChunkMeters);
            }
            IList<Facility> facilities = w.Facilities.All;
            for (int i = 0; i < facilities.Count; i++)
            {
                Facility f = facilities[i];
                minX = Math.Min(minX, f.x - f.halfWidth);
                maxX = Math.Max(maxX, f.x + f.halfWidth);
                minY = Math.Min(minY, f.y);
            }
        }

        /// <summary>The dug area plus 20 % fills the picture; never closer than a screenful of the start (24 x 12 m).</summary>
        public void Fit()
        {
            double minX;
            double maxX;
            double minY;
            double maxY;
            Bounds(out minX, out maxX, out minY, out maxY);
            double spanX = Math.Max(24.0, (maxX - minX) * Margin);
            double spanY = Math.Max(12.0, (maxY - minY) * Margin);
            scale = Math.Max(MinScale, Math.Min(MaxScale, Math.Max(spanX / texW, spanY / texH)));
            centerX = (minX + maxX) * 0.5;
            centerY = (minY + maxY) * 0.5;
            moved = true;
        }

        /// <summary>factor below 1 zooms in. (u, v): the point of the picture (0..1) that stays where it is.</summary>
        private void Zoom(double factor, float u, float v)
        {
            double next = Math.Max(MinScale, Math.Min(MaxScale, scale * factor));
            centerX += (u - 0.5) * texW * (scale - next);
            centerY += (v - 0.5) * texH * (scale - next);
            scale = next;
            moved = true;
        }

        /// <summary>One step closer about the middle of the picture.</summary>
        public void ZoomIn()
        {
            Zoom(1.0 / 1.5, 0.5f, 0.5f);
        }

        public void OnScroll(Vector2 local01, float wheel)
        {
            if (wheel == 0f)
            { return; }
            Zoom(wheel > 0f ? 1.0 / 1.25 : 1.25, local01.x, local01.y);
        }

        /// <summary>delta: how far the pointer moved, as a share of the picture.</summary>
        public void OnDrag(Vector2 delta01)
        {
            centerX -= delta01.x * texW * scale;
            centerY -= delta01.y * texH * scale;
            moved = true;
        }

        /// <summary>
        /// A click sends the game view to that spot, shown in the part of the screen the sheet leaves free. The sheet
        /// stays open (Esc, the close button and Tab close it): looking at three places is three clicks, not three reopenings.
        /// </summary>
        public void OnClick(Vector2 local01)
        {
            double x = centerX + (local01.x - 0.5) * texW * scale;
            double y = centerY + (local01.y - 0.5) * texH * scale;
            hud.Panels.LookAt(x, y);
        }

        public void Tick(float dt)
        {
            timer -= dt;
            if (timer <= 0f || (moved && timer <= RenderEvery - RenderEveryMoving))
            {
                timer = RenderEvery;
                moved = false;
                EnsureTexture();
                Render();
            }
            PlaceViewFrame();
        }

        /// <summary>The frame of the game view, in the picture's own units; moved only when the camera or the map did.</summary>
        private void PlaceViewFrame()
        {
            Camera cam = host.CameraCtl.Cam;
            double halfH = cam.orthographicSize;
            double halfW = halfH * cam.aspect;
            Rect r = mapRect.rect;
            double perMeterX = r.width / (texW * scale);
            double perMeterY = r.height / (texH * scale);
            double x0 = centerX - texW * 0.5 * scale;
            double y0 = centerY - texH * 0.5 * scale;
            Vector2 min = new Vector2(Mathf.Round((float)((host.CameraCtl.FocusX - halfW - x0) * perMeterX)), Mathf.Round((float)((host.CameraCtl.FocusY - halfH - y0) * perMeterY)));
            Vector2 size = new Vector2(Mathf.Max(8f, Mathf.Round((float)(2.0 * halfW * perMeterX))), Mathf.Max(8f, Mathf.Round((float)(2.0 * halfH * perMeterY))));
            if (min == frameMin && size == frameSize)
            { return; }
            frameMin = min;
            frameSize = size;
            viewFrame.anchoredPosition = min;
            viewFrame.sizeDelta = size;
        }

        /// <summary>
        /// Twice a second (twenty times while dragged): the ground only if the view or the terrain changed, then the lifts
        /// on a copy of it, and the upload only if any of that differs from what is shown (P5). The crew is a graphic of
        /// its own over the picture (S6).
        /// </summary>
        private void Render()
        {
            double s = scale;
            double x0 = centerX - texW * 0.5 * s;
            double y0 = centerY - texH * 0.5 * s;
            bool fresh = RenderBase(x0, y0, s);
            long key = 17L * 31 + w.BridgesVersion;
            PlaceMarks(x0, y0, s);
            PlaceCrew(x0, y0, s);
            if (!fresh && key == stampKey)
            { return; }
            stampKey = key;
            Array.Copy(basePixels, pixels, pixels.Length);
            List<Bridge> bridges = w.Bridges;
            for (int i = 0; i < bridges.Count; i++)
            {
                // A bridge is a Bone line along its deck (70 % on one texel, half on the next): where one can cross.
                Bridge b = bridges[i];
                double y = b.TopNy * WorldConstants.NavCellMeters;
                int py = (int)Math.Floor((y - y0) / s);
                int pxa = (int)Math.Floor((b.Nx0 * WorldConstants.NavCellMeters - x0) / s);
                int pxb = (int)Math.Floor(((b.Nx1 + 1) * WorldConstants.NavCellMeters - x0) / s);
                for (int px = pxa; px <= pxb && px - pxa <= 2048; px++)
                {
                    Put(px, py, LiftColor, 178);
                    Put(px, py - 1, LiftColor, 89);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
        }

        /// <summary>Every worker in the picture as a dot of whole canvas units (S6); the dots' mesh is built again only when one moved.</summary>
        private void PlaceCrew(double x0, double y0, double s)
        {
            Rect r = mapRect.rect;
            double perMeterX = r.width / (texW * s);
            double perMeterY = r.height / (texH * s);
            int size = perMeterX >= BigDotsFrom ? 3 : 2;
            long key = size;
            crewDots.Begin(size);
            List<WorkerAgent> crew = w.Crew.Workers;
            for (int i = 0; i < crew.Count; i++)
            {
                double x = Math.Round((crew[i].Motor.X - x0) * perMeterX);
                double y = Math.Round((crew[i].Motor.Y + 0.6 - y0) * perMeterY);
                if (x < 0.0 || y < 0.0 || x >= r.width || y >= r.height)
                { continue; }
                crewDots.Add((int)x, (int)y);
                key = key * 31 + (long)x * 65599 + (long)y;
            }
            crewDots.End(key);
        }

        /// <summary>
        /// The ground into the base buffer, only when the view (place, scale, size) or the terrain (cells removed, content
        /// replaced) changed. Each column's cell and chunk are worked out once per view, each chunk is looked up once per
        /// band of rows that share it. Returns true when it drew.
        /// </summary>
        private bool RenderBase(double x0, double y0, double s)
        {
            TerrainStore terrain = w.Terrain;
            long terrainKey = (terrain.TotalCellsRemoved * 31 + terrain.ContentEpoch) * 31 + terrain.ModifiedChunkCount;
            bool view = s != baseScale || x0 != baseX || y0 != baseY || texW != baseW || texH != baseH;
            if (!view && terrainKey == baseTerrain)
            { return false; }
            baseTerrain = terrainKey;
            if (view)
            {
                baseScale = s;
                baseX = x0;
                baseY = y0;
                baseW = texW;
                baseH = texH;
                for (int px = 0; px < texW; px++)
                {
                    long cx = DMath.CellOfMeters(x0 + (px + 0.5) * s);
                    columnCell[px] = cx;
                    columnChunk[px] = (int)(cx >> WorldConstants.ChunkShift);
                }
            }
            int bandChunkY = int.MinValue;
            for (int py = 0; py < texH; py++)
            {
                int o = py * texW;
                long cy = DMath.CellOfMeters(y0 + (py + 0.5) * s);
                if (cy >= 0)
                {
                    for (int px = 0; px < texW; px++)
                    {
                        basePixels[o + px] = Sky;
                    }
                    continue;
                }
                int chunkY = (int)(cy >> WorldConstants.ChunkShift);
                if (chunkY != bandChunkY)
                {
                    // A new band of rows: each run of columns in one chunk looks it up once.
                    bandChunkY = chunkY;
                    TerrainChunk ch = null;
                    for (int px = 0; px < texW; px++)
                    {
                        if (px == 0 || columnChunk[px] != columnChunk[px - 1])
                        {
                            ch = terrain.GetChunkOrNull(new ChunkCoord(columnChunk[px], chunkY));
                            if (ch != null && (!ch.Loaded || !ch.Modified))
                            {
                                ch = null;
                            }
                        }
                        columnTerrain[px] = ch;
                    }
                }
                int by = (int)((cy & WorldConstants.ChunkMask) >> WorldConstants.BlockShift);
                int rowBase = (int)((cy & WorldConstants.ChunkMask) << WorldConstants.ChunkShift);
                for (int px = 0; px < texW; px++)
                {
                    TerrainChunk ch = columnTerrain[px];
                    Color32 col;
                    if (ch == null)
                    {
                        // Nobody dug near here: one tone for "not known" (the map does not give ore away).
                        col = Rock;
                    }
                    else if (ch.AllAir)
                    {
                        col = Air;
                    }
                    else
                    {
                        int lx = (int)(columnCell[px] & WorldConstants.ChunkMask);
                        int a = ch.BlockAir[by * WorldConstants.BlocksPerChunkSide + (lx >> WorldConstants.BlockShift)];
                        if (a >= 200)
                        {
                            col = Air;
                        }
                        else
                        {
                            // Opened ground in the colour of what it is: one cell of the chunk's own data per texel.
                            byte m = ch.Cells != null ? ch.Cells[rowBase | lx] : (byte)0;
                            col = m == 0 ? Partial : tones[m];
                        }
                    }
                    basePixels[o + px] = col;
                }
            }
            return true;
        }

        private void Put(int px, int py, Color32 c, int alpha)
        {
            if (px < 0 || px >= texW || py < 0 || py >= texH)
            { return; }
            int at = py * texW + px;
            if (alpha >= 255)
            {
                pixels[at] = c;
                return;
            }
            Color32 under = pixels[at];
            pixels[at] = new Color32((byte)((c.r * alpha + under.r * (255 - alpha)) / 255), (byte)((c.g * alpha + under.g * (255 - alpha)) / 255), (byte)((c.b * alpha + under.b * (255 - alpha)) / 255), 255);
        }

        /// <summary>Sale points, the upgrade station and my miner as glyphs over the picture: put in place when the picture was drawn, hidden outside it.</summary>
        private void PlaceMarks(double x0, double y0, double s)
        {
            Rect r = mapRect.rect;
            float perMeterX = (float)(r.width / (texW * s));
            float perMeterY = (float)(r.height / (texH * s));
            int used = 0;
            bool station = false;
            IList<Facility> facilities = w.Facilities.All;
            for (int i = 0; i < facilities.Count; i++)
            {
                Facility f = facilities[i];
                if (f.kind == FacilityKind.UpgradeTerminal && !station)
                {
                    station = true;
                    PlaceMark(stationMark, (float)(f.x - x0) * perMeterX, (float)(f.y + 1.0 - y0) * perMeterY, r);
                }
                if (!f.IsSalePoint || used >= MaxSaleMarks)
                { continue; }
                bool outpost = f.kind == FacilityKind.Outpost;
                if (saleOutpost[used] != outpost)
                {
                    saleOutpost[used] = outpost;
                    saleGlyphs[used].sprite = outpost ? outpostGlyph : sellGlyph;
                }
                PlaceMark(saleMarks[used++], (float)(f.x - x0) * perMeterX, (float)(f.y + 1.0 - y0) * perMeterY, r);
            }
            for (int i = used; i < MaxSaleMarks; i++)
            {
                if (saleMarks[i].gameObject.activeSelf)
                {
                    saleMarks[i].gameObject.SetActive(false);
                }
            }
            if (!station && stationMark.gameObject.activeSelf)
            {
                stationMark.gameObject.SetActive(false);
            }
            PlaceMark(meMark, (float)(w.Player.Motor.X - x0) * perMeterX, (float)(w.Player.Motor.Y + 0.6 - y0) * perMeterY, r);
        }

        private static void PlaceMark(RectTransform mark, float x, float y, Rect area)
        {
            bool inside = x >= 0f && y >= 0f && x <= area.width && y <= area.height;
            if (mark.gameObject.activeSelf != inside)
            {
                mark.gameObject.SetActive(inside);
            }
            if (!inside)
            { return; }
            // 12 px inside the picture and left of the zoom column (D8): never cut by an edge or under a button.
            float cx = Mathf.Clamp(x, MarkInset, Mathf.Max(MarkInset, area.width - ZoomColumn - MarkInset));
            float cy = Mathf.Clamp(y, MarkInset, area.height - MarkInset);
            mark.anchoredPosition = new Vector2(Mathf.Round(cx), Mathf.Round(cy));
        }
    }

    /// <summary>Pointer on the map picture: a click moves the game view, a drag moves the map, the wheel zooms about the pointer.</summary>
    public sealed class MapPointer : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        public MapView Owner;

        private bool Local01(PointerEventData eventData, out Vector2 uv)
        {
            RectTransform rt = (RectTransform)transform;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out local))
            {
                uv = Vector2.zero;
                return false;
            }
            Rect r = rt.rect;
            uv = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);
            return true;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            Vector2 uv;
            if (eventData.button != PointerEventData.InputButton.Left || eventData.dragging || !Local01(eventData, out uv))
            { return; }
            Owner.OnClick(uv);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
        }

        public void OnDrag(PointerEventData eventData)
        {
            RectTransform rt = (RectTransform)transform;
            Vector3 scale = rt.lossyScale;
            Rect r = rt.rect;
            if (scale.x <= 0f || r.width <= 0f || r.height <= 0f)
            { return; }
            Owner.OnDrag(new Vector2(eventData.delta.x / (scale.x * r.width), eventData.delta.y / (scale.y * r.height)));
        }

        public void OnScroll(PointerEventData eventData)
        {
            Vector2 uv;
            if (Local01(eventData, out uv))
            {
                Owner.OnScroll(uv, eventData.scrollDelta.y);
            }
        }
    }
}
