using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>Colours shared by the world overlays and the HUD.</summary>
    public static class WorldColors
    {
        /// <summary>My miner's own colour: the "me" diamond, the ring where the return lands.</summary>
        public static readonly Color Positive = new Color32(0x6C, 0xCB, 0x8B, 0xFF);
    }

    /// <summary>World-space overlays: target highlight with the real tool footprint, queued targets, build previews.</summary>
    public sealed class WorldCursor : MonoBehaviour
    {
        private WorldOrigin origin;
        private Camera cam;
        private DeepMineCatalog catalog;
        private Sprite white;
        private Material unlit;
        private readonly SpriteRenderer[] brushEdges = new SpriteRenderer[4];
        private readonly SpriteRenderer[] brushInk = new SpriteRenderer[4];
        private readonly SpriteRenderer[] rectEdges = new SpriteRenderer[4];
        // Critique round 3, C6: what one right click strikes is outlined 2 px Bone on a 1 px Ink900 edge, at least 12 px
        // across on screen; a click answers with a ring there, and a dashed line joins the pointer to it when the struck
        // face is not under the pointer.
        private const float BrushMinPixels = 12f;
        private const float EchoTime = 0.12f;
        private const int EchoFrom = 8;
        private const int EchoTo = 20;
        private const int DashOn = 4;
        private const int DashOff = 3;
        private static readonly Color Ink = new Color32(0x0E, 0x12, 0x18, 0xFF);
        private static readonly Color Bone = new Color32(0xF1, 0xEE, 0xE6, 0xFF);
        // Above every world sprite (critique round 4, W6): the debris of FxSystem (500) hid sides of the outline.
        private const int LeashOrder = 602;
        private const int BrushInkOrder = 603;
        private const int BrushOrder = 604;
        private const int EchoOrder = 605;
        private bool brushShown;
        private double brushX0;
        private double brushY0;
        private double brushX1;
        private double brushY1;
        private Sprite[] echoRings;
        private SpriteRenderer echo;
        private float echoAge = -1f;
        private double echoX;
        private double echoY;
        private Sprite dash;
        private SpriteRenderer leash;
        private readonly List<SpriteRenderer> markers = new List<SpriteRenderer>();
        private SpriteRenderer ghostOutpost;
        private SpriteRenderer ghostDeck;
        private SpriteRenderer ghostEnd0;
        private SpriteRenderer ghostEnd1;
        private int markersUsed;

        public void Init(WorldOrigin o, Camera camera, DeepMineCatalog cat, Sprite whiteSprite, Material unlitMaterial)
        {
            origin = o;
            cam = camera;
            catalog = cat;
            white = whiteSprite;
            unlit = unlitMaterial;
            for (int i = 0; i < 4; i++)
            {
                brushInk[i] = MakeWhite("BrushInk", BrushInkOrder);
                brushEdges[i] = MakeWhite("BrushEdge", BrushOrder);
                rectEdges[i] = MakeWhite("RectEdge", 481);
            }
            ghostOutpost = MakeSprite("GhostOutpost", FacilityRenderer.SpriteOf(FacilityKind.Outpost), 470);
            ghostDeck = MakeWhite("GhostDeck", 470);
            ghostEnd0 = MakeWhite("GhostEnd", 471);
            ghostEnd1 = MakeWhite("GhostEnd", 471);
            HideAll();
        }

        private SpriteRenderer MakeWhite(string name, int order)
        {
            SpriteRenderer sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = white;
            sr.sortingOrder = order;
            if (unlit != null)
            {
                sr.sharedMaterial = unlit;
            }
            return sr;
        }

        private SpriteRenderer MakeSprite(string name, string path, int order)
        {
            SpriteRenderer sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = WorldArtGrid.Sprite(catalog, path);
            sr.sortingOrder = order;
            if (unlit != null)
            {
                sr.sharedMaterial = unlit;
            }
            return sr;
        }

        public void HideAll()
        {
            HideArc();
            HideReserve();
            HideBrush();
            HideRect();
            HideBuild();
            BeginMarkers();
            EndMarkers();
        }

        private float MetersPerPixel
        {
            get { return cam.orthographicSize * 2f / Math.Max(1, ViewSize.Height); }
        }

        private float Thickness
        {
            get { return Math.Max(0.006f, MetersPerPixel * 2f); }
        }

        private void DrawOutline(SpriteRenderer[] edges, double x0, double y0, double x1, double y1, Color c)
        {
            DrawOutline(edges, x0, y0, x1, y1, c, Thickness);
        }

        private void DrawOutline(SpriteRenderer[] edges, double x0, double y0, double x1, double y1, Color c, float t)
        {
            float w = (float)(x1 - x0);
            float h = (float)(y1 - y0);
            SetEdge(edges[0], x0 + w * 0.5, y1, w + t, t, c);
            SetEdge(edges[1], x0 + w * 0.5, y0, w + t, t, c);
            SetEdge(edges[2], x0, y0 + h * 0.5, t, h + t, c);
            SetEdge(edges[3], x1, y0 + h * 0.5, t, h + t, c);
        }

        private void SetEdge(SpriteRenderer sr, double x, double y, float w, float h, Color c)
        {
            sr.enabled = true;
            sr.color = c;
            sr.transform.localPosition = origin.ToUnity(x, y, 0f);
            sr.transform.localScale = new Vector3(w, h, 1f);
        }

        /// <summary>
        /// The cells one right click strikes, outlined in c (Bone, or Danger for rock too hard) on a dark edge, at least
        /// 12 px across on screen, every edge on whole pixels.
        /// </summary>
        public void ShowBrush(long minX, long minY, long maxX, long maxY, Color c)
        {
            Vector3 a = cam.WorldToScreenPoint(origin.ToUnity(minX * WorldConstants.CellSize, minY * WorldConstants.CellSize, 0f));
            Vector3 b = cam.WorldToScreenPoint(origin.ToUnity((maxX + 1) * WorldConstants.CellSize, (maxY + 1) * WorldConstants.CellSize, 0f));
            float sx0 = Mathf.Round(a.x);
            float sy0 = Mathf.Round(a.y);
            float sx1 = Mathf.Round(b.x);
            float sy1 = Mathf.Round(b.y);
            float grow = BrushMinPixels - (sx1 - sx0);
            if (grow > 0f)
            {
                sx0 -= Mathf.Floor(grow * 0.5f);
                sx1 = sx0 + BrushMinPixels;
            }
            grow = BrushMinPixels - (sy1 - sy0);
            if (grow > 0f)
            {
                sy0 -= Mathf.Floor(grow * 0.5f);
                sy1 = sy0 + BrushMinPixels;
            }
            WorldPoint p0 = ScreenToWorld(sx0, sy0);
            WorldPoint p1 = ScreenToWorld(sx1, sy1);
            brushX0 = p0.x;
            brushY0 = p0.y;
            brushX1 = p1.x;
            brushY1 = p1.y;
            brushShown = true;
            float px = MetersPerPixel;
            DrawOutline(brushInk, brushX0, brushY0, brushX1, brushY1, Ink, px * 4f);
            DrawOutline(brushEdges, brushX0, brushY0, brushX1, brushY1, c, px * 2f);
        }

        private SpriteRenderer ringView;
        private const int RingPixels = 128;

        /// <summary>
        /// Stage rules: what a strike here takes, as a ring (the strike is a ragged circle, not a box). One sprite, a
        /// bright line with a dark one outside it, scaled to the diameter.
        /// </summary>
        public void ShowRing(double x, double y, double radius, Color c)
        {
            if (ringView == null)
            {
                ringView = MakeWhite("BrushRing", BrushOrder);
                ringView.sprite = BrushRingSprite();
            }
            float minRadius = BrushMinPixels * 0.5f * MetersPerPixel;
            float size = 2f * Mathf.Max((float)radius, minRadius);
            ringView.enabled = true;
            ringView.color = c;
            RingX = x;
            RingY = y;
            ringView.transform.position = origin.ToUnity(x, y, 0f);
            ringView.transform.localScale = new Vector3(size, size, 1f);
        }

        /// <summary>The pointer's ring: shown, and where (meters). Read by automation runs.</summary>
        public bool RingVisible
        {
            get { return ringView != null && ringView.enabled; }
        }

        public double RingX;
        public double RingY;

        private Sprite brushRingSprite;
        private SpriteRenderer reserveView;

        /// <summary>
        /// The place my miner is to dig (stage rules: one at a time), drawn like the pointer's ring, under it, in its own
        /// colour; it stays where it is when the pointer moves on.
        /// </summary>
        public void ShowReserve(double x, double y, double radius, Color c)
        {
            if (reserveView == null)
            {
                reserveView = MakeWhite("ReserveRing", BrushOrder - 1);
                reserveView.sprite = BrushRingSprite();
            }
            float minRadius = BrushMinPixels * 0.5f * MetersPerPixel;
            float size = 2f * Mathf.Max((float)radius, minRadius);
            reserveView.enabled = true;
            reserveView.color = c;
            reserveView.transform.position = origin.ToUnity(x, y, 0f);
            reserveView.transform.localScale = new Vector3(size, size, 1f);
        }

        public void HideReserve()
        {
            if (reserveView != null)
            {
                reserveView.enabled = false;
            }
        }

        private Sprite BrushRingSprite()
        {
            if (brushRingSprite == null)
            {
                Texture2D tex = new Texture2D(RingPixels, RingPixels, TextureFormat.RGBA32, false);
                tex.filterMode = FilterMode.Bilinear;
                Color32[] px = new Color32[RingPixels * RingPixels];
                float mid = (RingPixels - 1) * 0.5f;
                for (int j = 0; j < RingPixels; j++)
                {
                    for (int i = 0; i < RingPixels; i++)
                    {
                        float d = Mathf.Sqrt((i - mid) * (i - mid) + (j - mid) * (j - mid));
                        float line = Mathf.Clamp01(1.6f - Mathf.Abs(d - (mid - 4f)));
                        float ink = Mathf.Clamp01(1.6f - Mathf.Abs(d - (mid - 1.5f)));
                        byte v = (byte)(255f * line);
                        px[j * RingPixels + i] = new Color32(v, v, v, (byte)(255f * Mathf.Max(line, ink * 0.7f)));
                    }
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                brushRingSprite = Sprite.Create(tex, new Rect(0, 0, RingPixels, RingPixels), new Vector2(0.5f, 0.5f), RingPixels);
            }
            return brushRingSprite;
        }

        public void HideBrush()
        {
            brushShown = false;
            if (ringView != null)
            {
                ringView.enabled = false;
            }
            for (int i = 0; i < 4; i++)
            {
                brushEdges[i].enabled = false;
                brushInk[i].enabled = false;
            }
            HideLeash();
        }

        private WorldPoint ScreenToWorld(float sx, float sy)
        {
            return origin.ToWorld(cam.ScreenToWorldPoint(new Vector3(sx, sy, -cam.transform.position.z)));
        }

        /// <summary>
        /// A 1 px dashed Bone line (a0.4) from the pointer to the outlined cells when the pointer is not on them: the
        /// struck face is the nearest open one, which can be a little way off.
        /// </summary>
        public void ShowLeash(double px, double py)
        {
            if (!brushShown)
            {
                HideLeash();
                return;
            }
            float mpp = MetersPerPixel;
            // The box as drawn, its dark edge included, and 2 px more.
            double margin = mpp * 4.0;
            double cx = (brushX0 + brushX1) * 0.5;
            double cy = (brushY0 + brushY1) * 0.5;
            double hx = (brushX1 - brushX0) * 0.5 + margin;
            double hy = (brushY1 - brushY0) * 0.5 + margin;
            double dx = cx - px;
            double dy = cy - py;
            if (Math.Abs(dx) <= hx && Math.Abs(dy) <= hy)
            {
                HideLeash();
                return;
            }
            // It ends where it meets that margin round the box, not inside it.
            double tx = Math.Abs(dx) > 1e-9 ? hx / Math.Abs(dx) : double.MaxValue;
            double ty = Math.Abs(dy) > 1e-9 ? hy / Math.Abs(dy) : double.MaxValue;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double len = dist * (1.0 - Math.Min(tx, ty));
            float pixels = Mathf.Round((float)(len / mpp));
            if (pixels < 3f)
            {
                HideLeash();
                return;
            }
            if (leash == null)
            {
                leash = MakeWhite("Leash", LeashOrder);
                leash.sprite = Dash();
                leash.drawMode = SpriteDrawMode.Tiled;
            }
            Color c = Bone;
            c.a = 0.4f;
            double ux = dx / dist;
            double uy = dy / dist;
            leash.enabled = true;
            leash.color = c;
            leash.size = new Vector2(pixels, 1f);
            leash.transform.localPosition = origin.ToUnity(px + ux * len * 0.5, py + uy * len * 0.5, 0f);
            leash.transform.localRotation = Quaternion.Euler(0f, 0f, (float)(Math.Atan2(uy, ux) * 180.0 / Math.PI));
            leash.transform.localScale = new Vector3(mpp, mpp, 1f);
        }

        public void HideLeash()
        {
            if (leash != null && leash.enabled)
            {
                leash.enabled = false;
            }
        }

        /// <summary>A right click struck: a Bone ring (0.8 to 0) grows from 8 to 20 px over 120 ms on the outlined cells, or on the cell.</summary>
        public void Echo(long cellX, long cellY)
        {
            if (brushShown)
            {
                echoX = (brushX0 + brushX1) * 0.5;
                echoY = (brushY0 + brushY1) * 0.5;
            }
            else
            {
                echoX = (cellX + 0.5) * WorldConstants.CellSize;
                echoY = (cellY + 0.5) * WorldConstants.CellSize;
            }
            echoAge = 0f;
            PlaceEcho();
        }

        /// <summary>Every frame after the camera moved: the click's ring, on interface time.</summary>
        public void TickEcho()
        {
            if (echoAge < 0f)
            { return; }
            echoAge += UiTime.Delta;
            PlaceEcho();
        }

        private void PlaceEcho()
        {
            float t = echoAge / EchoTime;
            if (t >= 1f)
            {
                echoAge = -1f;
                if (echo != null)
                {
                    echo.enabled = false;
                }
                return;
            }
            if (echoRings == null)
            {
                echoRings = new Sprite[(EchoTo - EchoFrom) / 2 + 1];
                for (int i = 0; i < echoRings.Length; i++)
                {
                    echoRings[i] = MakeCircle(EchoFrom + i * 2);
                }
                echo = MakeWhite("Echo", EchoOrder);
            }
            float e = 1f - (1f - t) * (1f - t) * (1f - t);
            echo.sprite = echoRings[Mathf.Clamp(Mathf.RoundToInt(e * (echoRings.Length - 1)), 0, echoRings.Length - 1)];
            Color c = Bone;
            c.a = 0.8f * (1f - t);
            echo.color = c;
            echo.enabled = true;
            // Even sizes centred on a pixel corner: every texel on a pixel.
            Vector3 sp = cam.WorldToScreenPoint(origin.ToUnity(echoX, echoY, 0f));
            Vector3 at = cam.ScreenToWorldPoint(new Vector3(Mathf.Round(sp.x), Mathf.Round(sp.y), sp.z));
            at.z = 0f;
            echo.transform.position = at;
            float mpp = MetersPerPixel;
            echo.transform.localScale = new Vector3(mpp, mpp, 1f);
        }

        /// <summary>A circle d px across with a 2 px line, one texel to a pixel.</summary>
        private static Sprite MakeCircle(int d)
        {
            Texture2D t = new Texture2D(d, d, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[d * d];
            float r = d * 0.5f;
            for (int y = 0; y < d; y++)
            {
                for (int x = 0; x < d; x++)
                {
                    float dist = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
                    px[y * d + x] = dist <= r && dist > r - 2f ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            }
            t.SetPixels32(px);
            t.Apply(false);
            return Sprite.Create(t, new Rect(0f, 0f, d, d), new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect);
        }

        /// <summary>One dash and its gap (4 + 3 texels, 1 high), tiled along a line at one texel per pixel.</summary>
        private Sprite Dash()
        {
            if (dash != null)
            { return dash; }
            const int n = DashOn + DashOff;
            Texture2D t = new Texture2D(n, 1, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Repeat;
            Color32[] px = new Color32[n];
            for (int x = 0; x < n; x++)
            {
                px[x] = x < DashOn ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
            t.SetPixels32(px);
            t.Apply(false);
            dash = Sprite.Create(t, new Rect(0f, 0f, n, 1f), new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect);
            return dash;
        }

        public void ShowRect(double x0, double y0, double x1, double y1, Color c)
        {
            double ax = Math.Min(x0, x1);
            double ay = Math.Min(y0, y1);
            double bx = Math.Max(x0, x1);
            double by = Math.Max(y0, y1);
            DrawOutline(rectEdges, ax, ay, bx, by, c);
            if (rectFill == null)
            {
                rectFill = MakeWhite("RectFill", 479);
            }
            SetEdge(rectFill, (ax + bx) * 0.5, (ay + by) * 0.5, (float)(bx - ax), (float)(by - ay), new Color(c.r, c.g, c.b, c.a * 0.13f));
        }

        public void HideRect()
        {
            for (int i = 0; i < 4; i++)
            {
                rectEdges[i].enabled = false;
            }
            if (rectFill != null)
            {
                rectFill.enabled = false;
            }
        }

        private SpriteRenderer rectFill;

        private const int ArcOrder = 606;
        private const float ArcDotPixels = 3f;
        private readonly List<SpriteRenderer> arcDots = new List<SpriteRenderer>();
        private SpriteRenderer arcEnd;
        private int arcShown;

        /// <summary>
        /// The flight of a stick of dynamite in hand: a 3 px dot per point along it and a dig marker ring where it lands
        /// (the last point). Pooled: nothing is allocated once the dots exist.
        /// </summary>
        public void ShowArc(double[] xs, double[] ys, int n, Color dot, Color end)
        {
            float mpp = MetersPerPixel;
            float size = mpp * ArcDotPixels;
            int dots = n > 1 ? n - 1 : 0;
            while (arcDots.Count < dots)
            {
                arcDots.Add(MakeWhite("ArcDot", ArcOrder));
            }
            for (int i = 0; i < dots; i++)
            {
                SpriteRenderer sr = arcDots[i];
                sr.enabled = true;
                sr.color = dot;
                sr.transform.localPosition = origin.ToUnity(xs[i], ys[i], 0f);
                sr.transform.localScale = new Vector3(size, size, 1f);
            }
            for (int i = dots; i < arcShown; i++)
            {
                arcDots[i].enabled = false;
            }
            arcShown = dots;
            if (n <= 0)
            {
                if (arcEnd != null)
                {
                    arcEnd.enabled = false;
                }
                return;
            }
            if (arcEnd == null)
            {
                arcEnd = MakeWhite("ArcEnd", ArcOrder);
                arcEnd.sprite = MarkerRing();
            }
            float ring = mpp * MarkerPixels;
            arcEnd.enabled = true;
            arcEnd.color = end;
            arcEnd.transform.localPosition = origin.ToUnity(xs[n - 1], ys[n - 1], 0f);
            arcEnd.transform.localScale = new Vector3(ring, ring, 1f);
        }

        public void HideArc()
        {
            for (int i = 0; i < arcShown; i++)
            {
                arcDots[i].enabled = false;
            }
            arcShown = 0;
            if (arcEnd != null && arcEnd.enabled)
            {
                arcEnd.enabled = false;
            }
        }

        public void BeginMarkers()
        {
            markersUsed = 0;
        }

        /// <summary>
        /// A cell my miner was told to dig: an 11 px diamond ring, 2 px thick, drawn 1:1 on screen pixels (critique round 2,
        /// I4/S11: the smooth filled Amber diamond read as a debug overlay, and Amber is money). The colour is the caller's.
        /// </summary>
        public void Marker(long cx, long cy, Color c)
        {
            while (markers.Count <= markersUsed)
            {
                SpriteRenderer made = MakeWhite("Marker", 479);
                made.sprite = MarkerRing();
                markers.Add(made);
            }
            SpriteRenderer sr = markers[markersUsed++];
            float metersPerPixel = cam.orthographicSize * 2f / Math.Max(1, ViewSize.Height);
            // Exactly one texel per screen pixel at every zoom (the old 2 cm floor made it 12 px of 11 texels at the closest zoom).
            float s = metersPerPixel * MarkerPixels;
            sr.enabled = true;
            sr.color = c;
            double mx = (cx + 0.5) * WorldConstants.CellSize;
            double my = (cy + 0.5) * WorldConstants.CellSize;
            if (RenderView.Ready)
            {
                // The odd-sized ring's centre texel on the pixel that holds the cell centre: every texel on one pixel.
                double ppm = RenderView.PixelsPerMeter;
                sr.transform.localPosition = RenderView.FromPixels(Math.Floor(mx * ppm) + 0.5, Math.Floor(my * ppm) + 0.5, 0f);
            }
            else
            {
                sr.transform.localPosition = origin.ToUnity(mx, my, 0f);
            }
            sr.transform.localScale = new Vector3(s, s, 1f);
            sr.transform.localRotation = Quaternion.identity;
        }

        private const int MarkerPixels = 11;
        private Sprite markerRing;

        /// <summary>The ring of a dig marker, made once: point-filtered, one texel per screen pixel at the scale Marker gives it.</summary>
        private Sprite MarkerRing()
        {
            if (markerRing != null)
            { return markerRing; }
            const int n = MarkerPixels;
            const int mid = n / 2;
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int d = Math.Abs(x - mid) + Math.Abs(y - mid);
                    px[y * n + x] = d >= mid - 1 && d <= mid ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            }
            t.SetPixels32(px);
            t.Apply(false);
            markerRing = Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), n);
            return markerRing;
        }

        public void EndMarkers()
        {
            for (int i = markersUsed; i < markers.Count; i++)
            {
                markers[i].enabled = false;
            }
        }

        public void HideBuild()
        {
            ghostOutpost.enabled = false;
            ghostDeck.enabled = false;
            ghostEnd0.enabled = false;
            ghostEnd1.enabled = false;
        }

        private void Place(SpriteRenderer sr, WorldPoint p, Color c)
        {
            sr.enabled = true;
            sr.color = c;
            sr.transform.localPosition = origin.ToUnity(p.x, p.y, 0f);
        }

        /// <summary>
        /// The deck a bridge would have, in the preview colours (green: can be built, red: cannot; pale before the
        /// start is chosen), with a post at each end where it meets the ground and the span outlined.
        /// </summary>
        public void ShowBridgePlan(GameWorld w, BridgePlan p)
        {
            Color c = !p.HasStart ? new Color(0.95f, 0.93f, 0.88f, 0.5f) : (p.Valid ? new Color(0.5f, 1f, 0.6f, 0.6f) : new Color(1f, 0.45f, 0.4f, 0.6f));
            int nx1 = Math.Max(p.Nx0, p.Nx1);
            double x0 = p.Nx0 * WorldConstants.NavCellMeters;
            double x1 = (nx1 + 1) * WorldConstants.NavCellMeters;
            double top = p.TopNy * WorldConstants.NavCellMeters;
            double bottom = top - Math.Max(1, w.Defs.Balance.bridgeThicknessCells) * WorldConstants.CellSize;
            // At least two pixels thick on screen: far out an 8 cm deck is thinner than the outline.
            double thick = Math.Max(top - bottom, MetersPerPixel * 2f);
            SetEdge(ghostDeck, (x0 + x1) * 0.5, top - thick * 0.5, (float)(x1 - x0), (float)thick, c);
            float post = Thickness;
            SetEdge(ghostEnd0, x0, top - 0.1, post, 0.4f, c);
            SetEdge(ghostEnd1, x1, top - 0.1, post, 0.4f, c);
            ShowRect(x0, top - thick, x1, top, c);
        }

        public void ShowOutpostPlan(OutpostPlan p)
        {
            Color c = p.Valid ? new Color(0.5f, 1f, 0.6f, 0.6f) : new Color(1f, 0.45f, 0.4f, 0.6f);
            Place(ghostOutpost, new WorldPoint(p.X, p.Y), c);
        }
    }
}
