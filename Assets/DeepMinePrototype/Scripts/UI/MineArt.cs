using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    // The interface is drawn on an integer grid. Only the flat stretches of a frame
    // scale; the two-pixel steps at its corners and the hammer marks keep their size.
    internal static partial class MineArt
    {
        internal static readonly Color Ink = Paint(0x13121e);
        internal static readonly Color Brass = Paint(0xf5b54c);
        internal static readonly Color Steel = Paint(0x787993);
        private static Sprite mask, little, edge, steel, gold, raised, bolt, groove, bar, disc;
        private static Font smallFont, bodyFont, displayFont;
        private static Texture2D rock, skyline;
        private static Sprite title;

        internal static Color32 Paint(int rgb)
        {
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        // Deep strata have terrain colours but no inventory sprites. Match the exposed
        // vein palette, with separate silhouettes for bedrock and faceted minerals.
        private static readonly Sprite[] haulChips = new Sprite[WorldConstants.MaxMaterials];
        internal static Sprite HaulChip(MaterialDef material)
        {
            if (material.MapRgb < 0)
            {
                switch (material.Key)
                {
                    case "CrudeOil": return RockClue(FindKind.Oil);
                    case "Quartz": return RockClue(FindKind.Crystal);
                    case "OilShale": return ShaleChip();
                    default: return null;
                }
            }
            if (haulChips[material.Id] != null) return haulChips[material.Id];
            int face = material.MapRgb, shadow = (face & 0xfefefe) >> 1;
            int light = shadow + 0x808080;
            var g = new Grid(12, 12);
            const int rim = 0x140f22;
            if (material.IsRock)
            {
                g.Box(0,5,12,5,rim);
                g.Box(2,3,8,8,rim);
                g.Box(4,1,4,3,rim);
                g.Box(1,6,10,3,shadow);
                g.Box(3,4,6,6,face);
                g.Box(5,2,2,3,light);
                g.Box(2,5,3,2,light);
                g.Box(6,8,4,1,shadow);
            }
            else
            {
                for (int y=0; y<12; ++y)
                {
                    int edge = Mathf.Max(0, 4-y, y-6);
                    g.Box(edge,y,12-2*edge,1,rim);
                    if (y==0 || y==11) continue;
                    g.Box(edge+1,y,10-2*edge,1,y<4 ? light : shadow);
                    g.Box(edge+1,y,6-edge,1,face);
                }
                g.Box(2,4,8,1,light);
                g.Box(4,2,2,2,0xffffff);
            }
            return haulChips[material.Id] = g.Sprite("Haul " + material.Key, 0);
        }

        internal static void LoadFonts()
        {
            bodyFont = Resources.Load<Font>("PixelFonts/Galmuri14");
            displayFont = Resources.Load<Font>("PixelFonts/Galmuri11");
            smallFont = Resources.Load<Font>("PixelFonts/Galmuri9");
        }

        // At 720p a 15-unit label rasterises at 12 pixels. Use a smaller native grid
        // there so single-pixel strokes in Hangul do not drop out.
        private static float rasterScale = 1f;
        internal static float RasterScale => rasterScale;

        internal static void MatchRaster(float scale, RectTransform root)
        {
            if (rasterScale == scale) return;
            Font before = Typeface(15);
            rasterScale = scale;
            if (root != null)
                foreach (MinerPortrait pose in root.GetComponentsInChildren<MinerPortrait>(true))
                    pose.Fit(scale);
            if (root == null || before == Typeface(15)) return;
            foreach (UiLabel label in root.GetComponentsInChildren<UiLabel>(true))
                if (label.font == before && label.fontSize <= 15)
                    label.font = Typeface(label.fontSize);
        }

        internal static Font Typeface(int size)
        {
            if (size <= 15 && size * rasterScale < 14.5f && displayFont != null)
                return size * rasterScale < 11.5f && smallFont != null ? smallFont : displayFont;
            Font font = size == 20 || size == 40 ? smallFont :
                        size == 12 || size == 24 || size == 36 || size == 48 ? displayFont : bodyFont;
            return font != null ? font : UiKit.Font;
        }

        // Row zero is at the top, like the coordinates in the HUD.
        private sealed class Grid
        {
            readonly int width, height;
            internal readonly Color32[] pixels;
            uint seed = 574239;
            public Grid(int w, int h)
            {
                width = w;
                height = h;
                pixels = new Color32[w * h];
            }

            public int Roll(int n)
            {
                seed = seed * 1664525u + 1013904223u;
                return (int)((seed >> 8) % n);
            }

            public void Dot(int x, int y, int rgb)
            {
                if (x >= 0 && x < width && y >= 0 && y < height)
                    pixels[x + (height - y - 1) * width] = Paint(rgb);
            }

            public void Box(int x, int y, int w, int h, int rgb)
            {
                Color32 c = Paint(rgb);
                for (int j = Mathf.Max(y, 0); j < Mathf.Min(height, y + h); j++)
                {
                    int row = (height - j - 1) * width;
                    for (int i = Mathf.Max(x, 0); i < Mathf.Min(width, x + w); i++)
                        pixels[row + i] = c;
                }
            }

            public void Line(int x, int y, int xx, int yy, int c, int size = 1)
            {
                int steps = Mathf.Max(1, Mathf.Max(Mathf.Abs(xx-x), Mathf.Abs(yy-y)));
                for (int i = 0; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    Box(Mathf.RoundToInt(Mathf.Lerp(x, xx, t)), Mathf.RoundToInt(Mathf.Lerp(y, yy, t)), size, size, c);
                }
            }

            public Texture2D Texture(string name, bool repeat = false)
            {
                Texture2D t = new Texture2D(width, height, TextureFormat.RGBA32, false);
                t.name = name;
                t.filterMode = FilterMode.Point;
                t.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                t.SetPixels32(pixels);
                t.Apply(false, true);
                return t;
            }

            public Sprite Sprite(string name, int margin)
            {
                Sprite s = UnityEngine.Sprite.Create(Texture(name), new Rect(0, 0, width, height),
                    new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * margin);
                s.name = name;
                return s;
            }
        }

        // Chequered corners cut away two pixels on each successive step.
        private static bool Inside(int x, int y, int inset, int cut)
        {
            return x >= inset && y >= inset && (x - inset) / 2 + (y - inset) / 2 >= cut;
        }

        private const int CopperRim = 0xb68263;
        private enum Surface { Face, Small, Edge, Steel, Brass, Button }

        private static Sprite MakeSurface(Surface type)
        {
            Grid g = new Grid(32, 32);
            int cut = type == Surface.Small || type == Surface.Button ? 1 : 3;
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                int u = Mathf.Min(x, 31-x);
                int v = Mathf.Min(y, 31-y);
                if (!Inside(u, v, 0, cut)) continue;
                bool top = y <= x && y <= 31-x;
                bool left = x < 16 && u < v;
                int c;
                if (type == Surface.Face || type == Surface.Small) c = 0xffffff;
                else if (type == Surface.Edge)
                {
                    if (Inside(u, v, 2, 2)) continue;
                    c = 0xffffff;
                }
                else if (type == Surface.Button)
                {
                    if (!Inside(u, v, 2, 0)) c = 0x211b33;
                    else if (y >= 26) c = 0x936578;
                    else if (y < 4 || x < 4) c = 0xffffff;
                    else c = x >= 28 ? 0xc39198 : 0xf1e6eb;
                }
                else
                {
                    bool brass = type == Surface.Brass;
                    if (!Inside(u, v, 2, 2)) c = 0x100f1b;
                    else if (!Inside(u, v, 4, 1))
                        c = brass ? (top ? 0xffdb80 : left ? 0xd6904c : CopperRim)
                                  : (top ? 0x9b98b0 : left ? 0x676783 : 0x4a495f);
                    else if (!Inside(u, v, 6, 0))
                        c = brass ? (top ? 0xd7833f : 0x56323a) : top ? 0x4c4963 : 0x222133;
                    else if (u == 6 || v == 6) c = 0x181522;
                    else continue;
                }
                g.Dot(x, y, c);
            }
            return g.Sprite(type.ToString(), 10);
        }

        internal static void Load()
        {
            if (mask != null) return;
            mask = MakeSurface(Surface.Face);
            little = MakeSurface(Surface.Small);
            edge = MakeSurface(Surface.Edge);
            steel = MakeSurface(Surface.Steel);
            gold = MakeSurface(Surface.Brass);
            raised = MakeSurface(Surface.Button);
            Grid p = new Grid(6,6);
            p.Box(0,0,6,6,0x151523);
            p.Box(1,1,4,4,0x846050);
            p.Box(1,1,4,2,0xffcd76);
            p.Dot(1,1,0xfff7c2);
            bolt = p.Sprite("Brass pin",0);
            p = new Grid(12,12);
            for (int i=0; i<12; i++)
            {
                int offset = i == 0 || i == 11 ? 4 : i == 1 || i == 10 ? 2 : i == 2 || i == 9 ? 1 : 0;
                p.Box(offset,i,12-2*offset,1,0xffffff);
            }
            disc = p.Sprite("Badge", 0);
            p = new Grid(8,8);
            p.Box(0,0,8,8,0x0f0e1b);
            p.Box(1,1,6,6,0x48475c);
            p.Box(1,1,6,2,0x272439);
            groove = p.Sprite("Socket",3);
            p = new Grid(8,8);
            p.Box(0,0,8,8,0xffffff);
            p.Box(0,5,8,3,0xd4b3ae);
            p.Box(0,7,8,1,0x916570);
            p.Box(0,0,8,1,0x755a69);
            bar = p.Sprite("Gauge", 3);
        }

        internal static Sprite Face { get { return mask; } }
        internal static Sprite Small { get { return little; } }
        internal static Sprite Edge { get { return edge; } }
        internal static Sprite Disc { get { return disc; } }
        internal static Sprite Key { get { return raised; } }

        private static Image Layer(Transform parent, Sprite s, Color tint)
        {
            Image im = UiKit.Flat(s.name, parent, tint);
            im.sprite = s;
            im.type = Image.Type.Sliced;
            im.raycastTarget = false;
            UiKit.Stretch(im.rectTransform,0,0,0,0);
            return im;
        }

        internal static Image Trim(Transform parent, bool brass = false)
        {
            Image trim = Layer(parent, brass ? gold : steel, Color.white);
            trim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return trim;
        }

        internal static Image Frame(Transform parent, Color face, bool gold = false)
        {
            Image im = Layer(parent, mask, face);
            Trim(im.transform, gold);
            return im;
        }

        internal static void Rivet(Transform parent, float x, float y)
        {
            Image pin = Layer(parent, bolt, Color.white);
            UiKit.TopLeft(pin.rectTransform, x, y, 6, 6);
        }

        internal static void Gauge(Image track, Image fill)
        {
            track.sprite = groove;
            track.color = Color.white;
            fill.sprite = bar;
        }

        internal static void Wall(Transform parent)
        {
            if (rock == null) rock = Cave();
            RawImage img = UiKit.Rect("Slate", parent).gameObject.AddComponent<RawImage>();
            img.texture = rock;
            img.raycastTarget = false;
            img.uvRect = new Rect(0,0,3f,2f);
            UiKit.Stretch(img.rectTransform,0,0,0,0);
        }

        private static Texture2D Cave()
        {
            // Rows of split, staggered shale with thin highlights along their upper facets.
            Grid g = new Grid(192,144);
            g.Box(0,0,192,144,0x161524);
            int[] rockColors = { 0x242438,0x202033,0x252538,0x212135,0x1e1f30,0x262638 };
            for (int j = 0; j < 12; j++)
            {
                int x = -g.Roll(20);
                while (x < 192)
                {
                    int w = 11+g.Roll(26);
                    int y = j*12, h = 8+g.Roll(4), c = rockColors[g.Roll(rockColors.Length)];
                    int lean = g.Roll(5)-2;
                    for (int k=0;k<h;k++)
                    {
                        int a = Mathf.Max(0, 3-k) + Mathf.Max(0, 4-h+k);
                        int start = x+a+k*lean/h;
                        g.Box(start,y+k,w-1-a*2,1,k==0 ? 0x303047 : k>=h-2 ? 0x1b1b2c : c);
                    }
                    g.Box(x+4,y+1,3+g.Roll(w-6),1,0x2b2c40);
                    for (int i=0;i<5;i++)
                        g.Box(x+2+g.Roll(w-5),y+2+g.Roll(h-4),1+g.Roll(2),1,g.Roll(2)==0 ? 0x2c2a3d : 0x1b1b2a);
                    if (g.Roll(7)==0)
                    {
                        int cx=x+w/2;
                        g.Line(cx-2,y+6,cx+2,y+2,0x4c3641,2);
                        g.Line(cx,y+4,cx+2,y+2,0x755043);
                        g.Dot(cx-3,y+8,0x845441);
                        g.Dot(cx+5,y+2,0x694945);
                    }
                    x+=w;
                }
            }
            return g.Texture("Shale", true);
        }
    }
}
