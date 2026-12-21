using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static readonly Sprite[] firstOilTrophies = new Sprite[2];

        internal static Sprite FirstOilTrophy(bool pressure)
        {
            int i = pressure ? 1 : 0;
            if (firstOilTrophies[i] != null) return firstOilTrophies[i];
            var g = new Grid(32, 32);
            const int ink = 0x171126, bronze = 0x8b4226, gold = 0xf7a830, glint = 0xffe884;
            // A small brass derrick on a walnut plinth. The inset of the drop
            // carries the blue-black crude or the amber of the steady well.
            for (int j = 0; j < 3; j++)
            {
                int x = 13 - 2*j, y = 5 + 6*j;
                g.Line(x,y,x-2,y+6,ink,4);
                g.Line(28-x,y,30-x,y+6,ink,4);
                g.Line(x+1,y,30-x,y+6,bronze,2);
                g.Line(30-x,y,x,y+6,bronze,2);
                g.Line(x+1,y,x-1,y+6,glint,2);
                g.Line(29-x,y,31-x,y+6,gold,2);
                g.Box(x-2,y,36-2*x,3,ink);
                g.Box(x-1,y,34-2*x,2,gold);
                g.Box(x-1,y,30-2*x,1,glint);
            }
            g.Box(12,1,8,4,ink);
            g.Box(13,2,6,2,gold);
            g.Box(13,2,4,1,0xfffac0);
            g.Box(4,23,24,6,ink);
            g.Box(5,23,22,4,bronze);
            g.Box(5,23,22,1,glint);
            g.Box(2,27,28,4,ink);
            g.Box(3,28,26,2,bronze);
            g.Box(3,28,26,1,gold);
            g.Box(12,25,8,3,gold);
            g.Box(13,25,5,1,glint);
            int[] drop = {1,2,2,3,4,5,6,7,7,7,7,6,5,4,2};
            for (int y = 0; y < drop.Length; y++)
            {
                int r = drop[y];
                g.Box(16-r,y+10,r*2,1,ink);
                if (r > 1) g.Box(17-r,y+10,r*2-2,1,glint);
                if (r > 2 && y < 13) g.Box(18-r,y+10,r*2-4,1,pressure ? 0x231d3b : 0xd66222);
            }
            g.Box(15,16,3,5,pressure ? 0x465074 : gold);
            g.Box(13,17,2,3,0xfff6c2);
            g.Dot(15,16,0xfff6c2);
            Spark(g,5,11,2);
            Spark(g,25,5,1);
            return firstOilTrophies[i] = g.Sprite(pressure ? "Pressure well" : "Steady well", 0);
        }

        private static Sprite oilStem;
        internal static Sprite OilStem()
        {
            if (oilStem != null) return oilStem;
            var g = new Grid(14,1);
            g.Box(0,0,14,1,0x151326);
            g.Box(1,0,12,1,0x38334e);
            g.Box(2,0,6,1,0x677495);
            g.Box(3,0,2,1,0xbbd4dc);
            g.Dot(11,0,0x677495);
            return oilStem=g.Sprite("Feed pipe",0);
        }

        public static Texture2D MineHorizon
        {
            get { PrepareValley(); return skyline; }
        }

        // Inked once per visit. The travelling camera and the five panels on the
        // commemorative print use exactly the same air and loaded-haul mask.
        internal sealed class OilAtlas
        {
            const int Rows = OilMineSurvey.Height;
            const float Pitch = OilMineSurvey.Pitch;
            const int Bed = 260;
            public const int SectionCount = 5, SectionMetres = 1000 / SectionCount;
            public const int PrintWidth = 855, MaxHeight = 522;
            public readonly RectInt[] Sections = new RectInt[SectionCount];
            public float LeftEdge => left * Pitch;
            public float WidthMetres => width * stride * Pitch;
            readonly int left, stride, width;
            readonly byte[] air;
            public readonly Texture2D Upper, Lower, Print;
            public readonly Vector2 Strike;
            public readonly float[] Stations;
            public readonly float[] Camera = new float[101];
            public readonly float[] Span = new float[101];
            public readonly float Bottom = (Rows + Bed) * Pitch;

            public OilAtlas(GameWorld w, bool pressure)
            {
                var s = new OilMineSurvey(w);
                float hit = w.StageDeepCellX * .01f;
                int min = Mathf.Min(s.MinX, Mathf.FloorToInt(hit / Pitch), 0);
                int max = Mathf.Max(s.MaxX + 1, Mathf.CeilToInt(hit / Pitch), 1);
                // Keep the camera margin but bound memory for very long horizontal mines.
                stride = 1 + (max - min + 639) / 1152;
                left = min - 320;
                width = (max - min + 640 + stride - 1) / stride;
                air = new byte[width * Rows];
                for (int y = 0; y < Rows; ++y)
                    foreach (var b in s.Rows[y])
                    {
                        int i = y * width + (b.X - left) / stride;
                        if (air[i] < 2) air[i] = (byte)(b.Cave ? 1 : 2);
                    }
                PlotHauls(w);
                for (int i = 0; i <= 100; i++)
                {
                    float d = i * 10;
                    // Anticipate bends and keep the entire local cross-section in view.
                    Bounds(s, (int)((d-44)/Pitch), (int)((d+44)/Pitch), out float middle, out float range);
                    float focus = 0;
                    for (int j = -4; j <= 4; j++) focus += s.FocusX(d + j * 5);
                    Camera[i] = Mathf.Lerp(focus / 9f, middle, .62f);
                    Span[i] = range * 1.25f + 9;
                }
                var map = new Grid(width, Rows + Bed);
                Rock(map);
                Galleries(map, pressure);
                var centres = LayoutPrint(s, hit);
                var panels = new Grid(PrintWidth, Sections[0].height);
                for (int j = 0; j < SectionCount; j++)
                    Engrave(map, panels, j, centres[j], s, w, hit, pressure);
                Stations = new float[w.ColonyDepots.Count * 2];
                int a = 0;
                foreach (var depot in w.ColonyDepots)
                {
                    Stations[a++] = (float)depot.Mx;
                    Stations[a++] = -(float)depot.My;
                }
                Strike = new Vector2(hit, 1000);
                // Two height slices keep both uploads below 16 MiB on D3D12 and fit
                // devices with a 4096-pixel maximum texture dimension.
                Lower = Half(map,0);
                Upper = Half(map,1);
                Print = panels.Texture("The first kilometre");
                air = null;
            }

            Texture2D Half(Grid g,int index)
            {
                const int height = (Rows + Bed) / 2;
                var tex = new Texture2D(width,height,TextureFormat.RGBA32,false)
                {
                    name = index==1 ? "Upper shaft" : "Lower shaft",
                    filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                };
                tex.SetPixelData(g.pixels,0,index*height*width);
                tex.Apply(false,true);
                return tex;
            }

            void Bounds(OilMineSurvey s, int from, int to, out float middle, out float range)
            {
                int lo = int.MaxValue, hi = int.MinValue;
                for (int r = Mathf.Max(0, from); r < Mathf.Min(Rows, to); ++r)
                {
                    if (s.Rows[r].Count == 0) continue;
                    lo = Mathf.Min(lo, s.Left(r));
                    hi = Mathf.Max(hi, s.Right(r));
                }
                if (hi < lo) hi = lo = 0;
                middle = (lo + hi + 1) * (.5f * Pitch);
                range = (hi - lo + 1) * Pitch;
            }

            public float U(float x) => (x / Pitch - left) / (stride * width);

            void PlotHauls(GameWorld w)
            {
                foreach (var t in w.ColonyTiles)
                for (int dir = 0; dir < 4; ++dir)
                {
                    var b = w.ColonyLink(t, dir);
                    if (b == null) continue;
                    int traffic = Mathf.Min(t.Traffic, b.Traffic);
                    if (traffic == 0) continue;
                    byte level = (byte)(t.Winch && b.Winch ? 6 : traffic >= GameWorld.ColonyExpressThreshold ? 5 :
                        traffic >= GameWorld.ColonyRailThreshold ? 4 : 3);
                    float x0 = U((float)t.Mx) * width, x1 = U((float)b.Mx) * width;
                    float y0 = (-(float)t.My - .25f)/Pitch, y1 = (-(float)b.My - .25f)/Pitch;
                    int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1-x0), Mathf.Abs(y1-y0))));
                    for (int j = 0; j <= n; ++j)
                    {
                        float u = (float)j/n;
                        int x = Mathf.FloorToInt(Mathf.Lerp(x0, x1, u)), y = Mathf.FloorToInt(Mathf.Lerp(y0, y1, u));
                        if ((uint)x >= width || (uint)y >= Rows) continue;
                        int i = y * width + x;
                        if (air[i] != 0 && air[i] < level) air[i] = level;
                    }
                }
            }

            // A subdued relief of shale, slate, copper and basalt behind the real voids.
            void Rock(Grid g)
            {
                int[,] layers = {
                    {0x2b1e29,0x392732,0x49303a,0x56373b,0x87503e},
                    {0x1c1c2c,0x252638,0x302a3d,0x382f42,0x674356},
                    {0x121c2d,0x192738,0x213244,0x263d4b,0x396370},
                    {0x18172e,0x211f38,0x2b2742,0x352a47,0x64486d},
                    {0x221627,0x2d1a2c,0x392034,0x482634,0x8e3d37}
                };
                g.Box(0, 0, width, Rows+Bed, 0x110f20);
                for (int layer = 0; layer < 5; layer++)
                {
                    int top = Rows*layer/5, end = Rows*(layer+1)/5;
                    for (int y = top; y < end+18; y += 11)
                    for (int x = -14; x < width;)
                    {
                        int length = 10+g.Roll(40);
                        int y0 = y + (int)(12*Mathf.Sin(x*.023f+y*.009f)+5*Mathf.Sin(x*.053f-y*.03f));
                        int c = g.Roll(3);
                        g.Box(x, y0, length+1, 23, layers[layer,c]);
                        g.Box(x+1, y0, length-3, 5+g.Roll(7), layers[layer,c+1]);
                        g.Box(x+3, y0+1, length/2, 1, layers[layer,3]);
                        if (g.Roll(7)==0)
                            for (int j=0; j<4; ++j)
                                g.Box(x+g.Roll(length), y0+g.Roll(8), 2+g.Roll(4), 2, layers[layer,4]);
                        x += length;
                    }
                }
                g.Box(0, Rows, width, Bed, 0x0d0e1b);
                for (int i=0; i<width*2; ++i)
                {
                    int x=g.Roll(width), y=Rows+g.Roll(Bed);
                    g.Box(x,y,2+g.Roll(40),2+g.Roll(4),y<Rows+16 ? 0x823635 : 0x1c1a32);
                    if (y<Rows+42) g.Box(x,y,4+g.Roll(20),1,y<Rows+12 ? 0xffbd4e : 0xb6542d);
                }
                g.Box(0,Rows,width,2,0xff9e3d);
            }

            void Galleries(Grid g, bool pressure)
            {
                // Cool side passages frame the hot routes. Traces stop at rock even
                // if a stored metre-to-metre link cuts across the inside of a corner.
                int[] colour = {0, 0x12283f, 0x154559, 0x3b8085, 0xf69a44, 0xffed97, 0x85fdff};
                if (pressure) { colour[3]=0x4aaab7; colour[4]=0x6cdeee; colour[5]=0xecffff; colour[6]=0xffbd4e; }
                for (int y=0; y<Rows; ++y)
                for (int x=1; x<width-1; ++x)
                {
                    int i=y*width+x, v=air[i];
                    if (v==0) continue;
                    bool edge = air[i-1]==0 || air[i+1]==0 || y>0 && air[i-width]==0 || y<Rows-1 && air[i+width]==0;
                    int c = colour[v];
                    if (edge && v<4) c = 0x78dcdc;
                    else if (v==2 && g.Roll(9)==0) c=0x205364;
                    if (edge)
                    {
                        if (air[i-1]==0) g.Dot(x-1,y,0x111022);
                        if (air[i+1]==0) g.Dot(x+1,y,0x0c0d1d);
                    }
                    g.Dot(x,y,c);
                }
            }

            // All strips have the same number of pixels per metre in both axes.
            // Wide galleries get more paper. If even that is insufficient, reduce
            // the scale of the entire print together, including the depth axis.
            float[] LayoutPrint(OilMineSurvey survey, float hit)
            {
                const int rowsPerSection = Rows / SectionCount;
                var mid = new float[SectionCount];
                var range = new float[SectionCount];
                for (int j = 0; j < SectionCount; j++)
                    Bounds(survey, j*rowsPerSection, (j+1)*rowsPerSection, out mid[j], out range[j]);
                int last = SectionCount - 1;
                float low = Mathf.Min(mid[last] - range[last]*.5f, hit);
                float high = Mathf.Max(mid[last] + range[last]*.5f, hit);
                mid[last] = (low + high)*.5f;
                range[last] = high - low;

                // Reserve space for the depth label and for marks at the edges.
                int Required(int j, int height) => Mathf.Max(j == last ? 162 : 148,
                    Mathf.CeilToInt(range[j]*height/SectionMetres) + 24);
                int Used(int height)
                {
                    int sum = 0;
                    for (int j = 0; j < SectionCount; j++) sum += Required(j, height);
                    return sum;
                }

                int min = 1, max = MaxHeight;
                while (min < max)
                {
                    int h = (min + max + 1)/2;
                    if (Used(h) <= PrintWidth) min = h;
                    else max = h - 1;
                }
                int free = PrintWidth - Used(min);
                int offset = 0;
                for (int j=0; j<SectionCount; ++j)
                {
                    int extra = free / (SectionCount-j);
                    int size = Required(j, min) + extra;
                    Sections[j] = new RectInt(offset, 0, size, min);
                    offset += size;
                    free -= extra;
                }
                return mid;
            }

            void Engrave(Grid map, Grid print, int page, float mid, OilMineSurvey s, GameWorld w, float hit, bool pressure)
            {
                const int count = Rows / SectionCount;
                var section = Sections[page];
                int start = page * count, ox = section.x;
                int panel = section.width, height = section.height;
                float scale = height / (float)SectionMetres;
                int X(float mx) => Mathf.FloorToInt((mx-mid)*scale + panel*.5f);
                int Y(float d) => Mathf.FloorToInt((d-page*SectionMetres)*scale);
                // Downsample with coverage. Preserve a narrow working shaft and the strongest path.
                var detail = new byte[panel * height];
                for (int y=0; y<height; y++)
                for (int x=0; x<panel; x++)
                {
                    int sx = Mathf.Clamp((int)(U(mid+(x+.5f-panel*.5f)/scale)*width),0,width-1);
                    int sy = start + y*count/height;
                    Color32 p = map.pixels[(Rows+Bed-1-sy)*width+sx];
                    print.pixels[(height-1-y)*PrintWidth+ox+x] = new Color32((byte)(p.r*2/3),(byte)(p.g*2/3),(byte)(p.b*2/3),255);
                }
                for (int i=0; i<count; ++i)
                foreach (var b in s.Rows[start+i])
                {
                    int c = b.X-left;
                    int index = i * height/count * panel;
                    byte val = air[(start+i)*width+c/stride];
                    int x0=X(b.X*Pitch), x1=X((b.X+1)*Pitch);
                    for(int x=x0; x<Mathf.Max(x0+1,x1); ++x)
                        if ((uint)x<panel && val>detail[index+x]) detail[index+x]=val;
                }
                int[] ink = {0,0x14283e,0x21546a,0x469692,pressure?0x80eaf7:0xfeb357,
                    pressure?0xeaffff:0xfff6a5,pressure?0xffb050:0xb3ffff};
                for (int i=0; i<detail.Length; ++i)
                    if (detail[i]>0) print.Dot(ox+i%panel,i/panel,ink[detail[i]]);
                int last=-100;
                foreach (var depot in w.ColonyDepots)
                {
                    int x = X((float)depot.Mx), y = Y(-(float)depot.My);
                    if ((uint)y>=height || x<5 || x>=panel-5 || Mathf.Abs(y-last)<9) continue;
                    last=y;
                    StationMark(ox+x, y);
                }
                if (page==SectionCount-1)
                {
                    int x = ox+X(hit);
                    for (int j=0; j<10; j++)
                        print.Box(x-j,height-1-j,1+j*2,1,j<6 ? 0xfff3b8:0xff9d2e);
                }

                void StationMark(int x, int y)
                {
                    print.Box(x-5,y-4,11,9,0x14121d);
                    print.Box(x-4,y-3,9,7,0xf29537);
                    print.Box(x-2,y-2,5,5,0xfff5ba);
                }
            }
        }
    }
}
