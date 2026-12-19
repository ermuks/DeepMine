using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    internal static partial class MineArt
    {
        // Sunset at the surface. The same bridge, cart and headframe are built once at
        // native pixel resolution. A centred crop keeps the horizon level on wide screens.
        public static RectTransform SurfaceView(Transform parent)
        {
            PrepareValley();
            RawImage view = UiKit.Rect("Shift change", parent).gameObject.AddComponent<RawImage>();
            view.texture = skyline;
            view.raycastTarget = true;
            UiKit.Center(view.rectTransform,0,0,1600,900);
            AspectRatioFitter fit = view.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = 16f/9f;
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            view.gameObject.AddComponent<ValleyTramView>().Init(view.rectTransform);
            return view.rectTransform;
        }

        public static Image Title(Transform parent)
        {
            if (title == null) title = Lettering();
            return UiKit.Icon(parent, title, 360, Color.white);
        }

        private static Sprite Lettering()
        {
            // Start with seven-column letters. Cut the chip at the final resolution
            // so its broken edge has the same bevel and shadow as the rest of the type.
            int[][] alphabet = {
                new []{124,126,103,99,99,99,103,126,124}, // D
                new []{127,127,96,96,126,96,96,127,127}, // E
                new []{126,127,99,99,127,126,96,96,96}, // P
                new []{99,119,127,127,107,99,99,99,99}, // M
                new []{126,126,24,24,24,24,24,126,126}, // I
                new []{99,115,123,123,111,111,103,99,99} // N
            };
            int[] order = {0,1,1,2,3,4,5,1};
            Grid g = new Grid(220,44);
            int[] xofs = { 7,32,57,82,117,142,165,190 };
            bool[,] face = new bool[220,44];
            for (int i=0; i<order.Length; i++)
            for (int y=0; y<9; y++)
            for (int x=0; x<7; x++)
            {
                if ((alphabet[order[i]][y] & (64 >> x))==0) continue;
                for (int v=0; v<3; v++)
                for (int u=0; u<3; u++)
                    face[xofs[i]+3*x+u,4+3*y+v] = true;
            }
            // A missing wedge out of the upper right corner of the last E.
            int[] brokenEdge = { 201,202,202,205,204,207 };
            for (int i=0; i<brokenEdge.Length; i++)
            for (int x=brokenEdge[i]; x<=210; x++) face[x,4+i] = false;

            for (int pass=0; pass<4; pass++)
            for (int y=4; y<=30; y++)
            for (int x=7; x<=210; x++)
            {
                if (!face[x,y]) continue;
                if (pass==0) g.Box(x-3,y-3,7,13,0x130f1f);
                if (pass==1) g.Box(x-1,y-1,3,8,0x583042);
                if (pass==2) g.Box(x,y+2,1,5,0x9c4a34);
                if (pass!=3) continue;
                int tone=y<13 ? 0xffeb9a : y<19 ? 0xffcd58 : y<25 ? 0xffae36 : 0xeb7828;
                if (g.Roll(100)==0) tone=y<16?0xffc34c:0xffdf7a;
                if (!face[x,y-1]) tone=0xfff9dc;
                if (!face[x-1,y]) tone=0xffdf7a;
                if (!face[x+1,y]) tone=0xd77124;
                if (!face[x,y+1]) tone=0xbb5926;
                g.Dot(x,y,tone);
            }
            // Tiny facets catch the light on the far side of each split.
            Fissure(g,4,15,14,13,12,13,12,11,10,10,9);
            Fissure(g,22,62,61,62,62,63,64,63,62,61);
            Fissure(g,4,135,134,134,133,132,133,133,132,131,132,131,130);
            Fissure(g,4,200,201,200,199,199,198);
            g.Box(211,3,4,4,0x241827);
            g.Box(212,3,2,2,0xffdc73);
            g.Box(212,5,2,1,0xb95128);
            g.Box(216,9,2,2,0x4b2432);
            g.Dot(216,9,0xffae36);
            Spark(g,26,5,3);
            Spark(g,152,17,2);
            Spark(g,202,26,2);
            return g.Sprite("Deep Mine",0);
        }

        private static void Fissure(Grid g, int y, params int[] x)
        {
            for (int i=0; i<x.Length; i++)
            {
                g.Dot(x[i]+1,y+i,0xffeba3);
                g.Dot(x[i],y+i,i==x.Length-1?0xbb5926:0x743334);
            }
        }

        private static void Spark(Grid g,int x,int y,int r)
        {
            g.Box(x-r,y,2*r+1,1,0xfffce5);
            g.Box(x,y-r,1,2*r+1,0xfffce5);
            if (r>2) g.Box(x-1,y-1,3,3,0xfffce5);
        }

        // The menu composites the full painting once. In the world these same layers
        // move independently with the sky, distant hills and mine buildings.
        internal static Sprite ValleySky, ValleySun, ValleyMist, ValleyHills, ValleyTrees;
        internal static Sprite ValleyTram, ValleyCart, ValleyLamp, ValleyBasket, ValleyGlow;
        internal const int ValleyWidth = 480, ValleyHeight = 270;
        internal const int GroundRow = 212;
        internal const int BasketCount = 4;
        private const int CableEnd = 394;
        internal const float LampX = 61.5f, LampY = 163.5f;

        private static float CableY(float x)
        {
            float u = x/CableEnd;
            return 84f - 10f*u + Mathf.Sin(u*Mathf.PI)*66f;
        }

        // The suspended baskets share the line's exact curve in both views. Fade the
        // hooks under the terminal roof and off the far left end of the cable.
        internal static Vector2 BasketPosition(int index, float time, out float alpha)
        {
            float x = Mathf.Repeat(38f + index * (CableEnd / (float)BasketCount) + 4.5f*time,CableEnd);
            alpha = Mathf.Clamp01(Mathf.Min(x-5f, CableEnd-23f-x)*.1f);
            return new Vector2(x+.5f,CableY(x)-.5f);
        }

        internal static float Lantern(float time)
        {
            return .76f + .10f*Mathf.Sin(time*1.8f) + .06f*Mathf.Sin(time*3.1f);
        }

        private static Sprite HangingBasket()
        {
            Grid g = new Grid(11,11);
            g.Box(5,0,1,7,0x40304a);
            g.Box(0,5,11,5,0x39283e);
            g.Box(1,6,8,2,0xa26147);
            return Sprite.Create(g.Texture("Ore basket"),new Rect(0,0,11,11),new Vector2(.5f,1),
                WorldArtGrid.PixelsPerMeter,0,SpriteMeshType.FullRect);
        }

        private static Sprite LanternGlow()
        {
            Grid g = new Grid(39,39);
            for (int y=-19; y<=19; y++)
            for (int x=-19; x<=19; x++)
            {
                float r = Mathf.Max(0f,1f-Mathf.Sqrt(x*x+y*y)/19f);
                g.pixels[(19+y)*39+19+x] = new Color32(255,184,72,(byte)(96*r*r));
            }
            return Sprite.Create(g.Texture("Lantern glow"),new Rect(0,0,39,39),new Vector2(.5f,.5f),
                WorldArtGrid.PixelsPerMeter,0,SpriteMeshType.FullRect);
        }
        // The mine camera follows a miner below the menu's centre. Lower the distant
        // skyline without scaling its dots so the sun still peeks over the peaks.
        private const int DistantBase = 172;

        private static void Composite(Grid layer, Grid scene)
        {
            for (int i=0; i<layer.pixels.Length; i++)
                if (layer.pixels[i].a!=0) scene.pixels[i] = layer.pixels[i];
            System.Array.Clear(layer.pixels,0,layer.pixels.Length);
        }

        private static Sprite ValleyLayer(Grid g, Grid scene, string name, int x, int y, int width, int height, float pivotY=0f)
        {
            Grid crop = new Grid(width,height);
            for (int row=0; row<height; row++)
                System.Array.Copy(g.pixels,(ValleyHeight-y-height+row)*ValleyWidth+x,crop.pixels,row*width,width);
            Composite(g,scene);
            Sprite s = Sprite.Create(crop.Texture(name),new Rect(0,0,width,height),new Vector2(.5f,pivotY),
                WorldArtGrid.PixelsPerMeter,0,SpriteMeshType.FullRect);
            s.name = name;
            return s;
        }

        internal static void PrepareValley()
        {
            if (skyline != null) return;
            Grid scene = new Grid(ValleyWidth,ValleyHeight);
            Grid g = new Grid(ValleyWidth,ValleyHeight);
            int[] sky = {0x202044,0x282952,0x343460,0x413e71,0x53457a,0x704d82,0x8e5882,0xb26080,0xd46d76,0xec8768,0xffa561,0xffc779,0xffd888};
            for (int i=0; i<sky.Length; i++)
            {
                int y=i*13;
                g.Box(0,y,480,14,sky[i]);
                for (int j=0;j<76;j++)
                {
                    g.Box(g.Roll(480),y-g.Roll(3),g.Roll(17),1,sky[i]);
                    if (i>0) g.Box(g.Roll(480),y+g.Roll(3),g.Roll(11),1,sky[i-1]);
                }
            }
            g.Box(0,169,ValleyWidth,GroundRow-169,sky[sky.Length-1]);
            ValleySky = ValleyLayer(g,scene,"Copper sky",0,0,ValleyWidth,DistantBase);
            for (int i=0;i<120;i++)
            {
                int x=g.Roll(480), y=g.Roll(85);
                if (i<9) Spark(g,x,y,1);
                else g.Dot(x,y,i%3==0?0xeebc9c:0xafa2bb);
            }
            Composite(g,scene);
            // The sun is broken into narrow horizontal bands at the low edge.
            for (int i=-18;i<=18;i++)
            {
                int r=(int)Mathf.Sqrt(324-i*i);
                if (i!=6 && i!=10 && i!=14 && i!=15)
                    g.Box(94-r,110+i,2*r+1,1,i<0 ? 0xfff3bc:0xffdb86);
            }
            ValleySun = ValleyLayer(g,scene,"Setting sun",76,92,37,37,.5f);
            for (int j=0;j<21;j++)
            {
                int x=g.Roll(480)-35,y=60+g.Roll(74),n=g.Roll(5)+4;
                for (int k=0;k<n;k++)
                {
                    int len=g.Roll(28)+8;
                    g.Box(x+k*9,y-g.Roll(4),len,2,y<83?0x975c86:0xf69375);
                    g.Box(x+k*9,y+1,len,1,y<83?0xc16d82:0xffbb78);
                }
            }
            ValleyMist = ValleyLayer(g,scene,"Cloud streaks",0,0,ValleyWidth,DistantBase);
            Ridge(g,new[]{119,92,131,147,122,148,129,105,132,118,144,99,124},0xad6077,0xdd7972,0xc96d76);
            Ridge(g,new[]{102,139,152,126,162,145,160,131,118,151,115,132,99},0x775179,0xb1667c,0x92567a);
            Ridge(g,new[]{144,150,176,148,180,187,155,171,139,169,140,151,129},0x51436b,0x795274,0x634668);
            for (int x=0;x<480;x++)
            {
                int y=189-Mathf.Abs(210-x)/9+(int)(4*Mathf.Sin(x*.043f));
                g.Box(x,y,1,86,0x39385c);
                if (g.Roll(3)==0) Pine(g,x,y+3,5+g.Roll(17),0x39385c,0x514065);
            }
            ValleyHills = ValleyLayer(g,scene,"Copper ridges",0,0,ValleyWidth,DistantBase);
            for (int x=0;x<480;x+=3+g.Roll(6))
            {
                int h=12+g.Roll(33)+Mathf.Abs(240-x)/14;
                Pine(g,x,211,h,0x262840,0x353654);
            }
            for (int k=0;k<17;k++)
            {
                int x=k%2==0 ? g.Roll(42) : 432+g.Roll(56);
                Pine(g,x,226,48+g.Roll(89),0x191c32,0x262640);
            }
            ValleyTrees = ValleyLayer(g,scene,"Valley pines",0,0,ValleyWidth,GroundRow);
            for (int x=0;x<CableEnd;x++) g.Dot(x,(int)CableY(x),0x40304a);
            Headframe(g,CableEnd,69);
            Shed(g,331,186,50,31);
            Shed(g,411,179,57,39);
            ValleyTram = ValleyLayer(g,scene,"Headframe and tram",0,0,ValleyWidth,GroundRow);
            // Jagged cross-section of the shelf and a pair of iron rails.
            g.Box(0,214,480,56,0x191622);
            for (int x=0;x<480;)
            {
                int w=4+g.Roll(15), h=4+g.Roll(16);
                g.Box(x,218,w,h,0x422c39);
                g.Box(x,218,w-1,h/2,0x664043);
                g.Box(x,218,w,3,0x9f6042);
                x+=w;
            }
            for (int i=0;i<160;i++)
            {
                int x=g.Roll(480),y=236+g.Roll(36),w=2+g.Roll(16);
                g.Box(x,y,w,3+g.Roll(8),0x231d2e);
                g.Box(x+2,y,w-2,1,0x312534);
            }
            for(int x=0;x<480;x+=12) g.Box(x,212,8,5,0x785047);
            g.Box(0,212,480,2,0x282134);
            g.Box(0,212,480,1,0xcf8261);
            g.Box(0,216,480,2,0x100e1b);
            Composite(g,scene);
            Cart(g,71,185);
            ValleyCart = ValleyLayer(g,scene,"Ore cart",69,161,50,51);
            LampPost(g,29,138);
            ValleyLamp = ValleyLayer(g,scene,"Tram lamp",23,138,47,GroundRow-138);
            for (int k=0;k<35;k++)
            {
                int x=g.Roll(480);
                g.Box(x,220+g.Roll(4),1+g.Roll(4),1,0xd99250);
            }
            Composite(g,scene);
            skyline = scene.Texture("Copper valley");
            ValleyBasket = HangingBasket();
            ValleyGlow = LanternGlow();
        }

        private static void Ridge(Grid g,int[] heights,int rock,int light,int middle)
        {
            for (int x=0;x<480;x++)
            {
                int i=x/40;
                float y=Mathf.Lerp(heights[i],heights[i+1],(x%40)*.025f);
                int top=(int)y+g.Roll(3)+(int)(Mathf.Sin(x*.42f)*2+Mathf.Sin(x*.19f)*3);
                g.Box(x,top,1,214-top,rock);
                if ((heights[i+1]<heights[i])==(x>94))
                {
                    int length=4+g.Roll(4)+(int)(6*Mathf.Sin(x*.15f));
                    g.Line(x,top,x+length,top+length,middle,2);
                    g.Box(x,top,1,3+g.Roll(5),light);
                }
            }
        }

        private static void Pine(Grid g,int x,int y,int h,int shade,int light)
        {
            g.Box(x-1,y-h,2,h,shade);
            for(int i=0;i<h*9/10;i++)
            {
                int branch=Mathf.Max(1,h/7);
                int r=(int)(i*.10f)+(i%branch)/2;
                int a=g.Roll(3);
                g.Box(x-r,y-h+i,2*r+1,1,shade);
                if (i%branch<2 && r>1) g.Box(x-r,y-h+i,r-a,1,light);
                if (i%branch==branch-1) g.Box(x-r-1,y-h+i,2*r+3,1,shade);
            }
        }

        private static void Headframe(Grid g, int x, int y)
        {
            const int wood = 0x492c39, dark=0x201b2b, rim=0x9e5640;
            for(int k=0;k<2;k++)
            {
                int side=k==0?-1:1;
                g.Line(x+side*12,y+9,x+side*38,207,dark,6);
                g.Line(x+side*12,y+9,x+side*38,207,rim,1);
                g.Box(x+side*10,y,4,214-y,dark);
            }
            for(int i=0;i<4;i++)
            {
                int j=y+18+i*30, w=13+5*i;
                g.Line(x-w,j,x+w+5,j+30,dark,3);
                g.Line(x+w,j,x-w-5,j+30,dark,3);
                g.Box(x-w-4,j,2*w+10,5,dark);
                g.Box(x-w-4,j,2*w+10,1,rim);
            }
            for(int i=0;i<17;i++) g.Box(x-5,y+20+i*7,8,1,wood);
            g.Box(x-6,y+17,1,119,rim);
            g.Box(x+3,y+17,1,119,wood);
            g.Box(x-20,y-5,43,25,dark);
            g.Box(x-17,y-3,36,18,wood);
            for(int i=0;i<6;i++)
            {
                g.Box(x-15+i*5,y+3,4,8,i<4?0xfaaa46:0x884838);
                g.Box(x-15+i*5,y+3,4,3,i<4?0xffdf81:0xa65c39);
            }
            g.Box(x-26,y+18,54,4,dark);
            g.Box(x-26,y+18,54,1,rim);
            for(int i=0;i<11;i++) g.Box(x-23+i,y-4-i,49-i*2,2,i<2?dark:wood);
            g.Line(x-23,y-6,x-12,y-17,0xd68244,2);
            g.Box(x-12,y-17,28,1,0xa15036);
            g.Box(x-3,y-35,2,18,dark);
            g.Box(x-1,y-34,12,6,0xb83936);
            g.Box(x+9,y-32,7,5,0xed5833);
            g.Box(x-1,y-34,10,1,0xffbd61);
        }

        private static void Shed(Grid g,int x,int y,int w,int h)
        {
            g.Box(x,y,w,h,0x201a2a);
            for(int i=1;i<w-2;i+=5) g.Box(x+i,y,4,h-4,0x462b36);
            for(int i=0;i<10;i++) g.Box(x-4+i,y-i,w+8-2*i,1,i==9?0xb16344:0x251c2a);
            for(int i=0;i<3;i++)
            {
                g.Box(x+6+i*6,y+6,5,9,0xe97b36);
                g.Box(x+6+i*6,y+6,5,4,0xffdf72);
            }
            g.Box(x+29,y+4,13,h-4,0x191728);
            g.Box(x+29,y+4,13,1,0xb65c39);
            g.Box(x+28,y+5,1,h-5,0x96503e);
        }

        private static void Cart(Grid g,int x,int y)
        {
            for(int i=0;i<2;i++)
            {
                int c=x+9+26*i;
                g.Box(c-5,y+17,11,10,0x10121e);
                g.Box(c-3,y+18,7,7,0x62506a);
                g.Box(c-1,y+20,3,3,0x211b30);
            }
            for (int i=0;i<24;i++)
            {
                int a=x+3+g.Roll(37),b=y-g.Roll(6)-Mathf.Min(a-x,42-a+x)/3;
                g.Box(a,b,7,12,0x1c1928);
                g.Box(a+1,b+1,5,4,0xb56129);
                g.Box(a+1,b+1,4,2,0xffbd41);
                g.Dot(a+2,b+1,0xfff8a3);
            }
            for(int j=0;j<20;j++)
            {
                int inset=j/4;
                g.Box(x+inset,y+j,46-2*inset,1,0x141427);
                if(j<17)g.Box(x+inset+2,y+j,42-2*inset,1,j<9?0x60576a:0x423b55);
            }
            g.Box(x-2,y,50,5,0x211926);
            g.Box(x-1,y,48,2,0xb38974);
            for(int k=0;k<3;k++)
            {
                int t=x+7+k*15;
                g.Box(t,y+4,4,14,0x262237);
                g.Box(t,y+6,2,2,0xcca575);
                g.Box(t,y+14,2,2,0x90735c);
            }
            Spark(g,x+22,y-13,3);
        }

        private static void LampPost(Grid g, int x, int y)
        {
            g.Box(x,y,8,214-y,0x211926);
            g.Box(x+2,y,4,214-y,0x704138);
            g.Box(x+5,y,2,214-y,0xb9643d);
            g.Line(x+5,y+29,x+27,y+7,0x241928,4);
            g.Box(x-6,y+3,47,5,0x241928);
            g.Box(x-6,y+3,46,1,0xe07f41);
            for (int i=0;i<4;i++) g.Box(x-1,y+6+i*18,10,3,0x282033);
            g.Box(x+32,y+6,1,12,0x1d1822);
            g.Box(x+26,y+16,13,19,0x2c1e2a);
            g.Box(x+24,y+17,17,3,0x452331);
            g.Box(x+28,y+20,9,12,0xea6d24);
            g.Box(x+29,y+21,7,10,0xffcf42);
            g.Box(x+31,y+22,3,7,0xffffb2);
        }
    }
}
