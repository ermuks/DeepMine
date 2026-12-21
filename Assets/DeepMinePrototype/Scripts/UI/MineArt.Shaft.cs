using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static Texture2D shaft;
        private static Sprite bronzeSocket, ironSocket, upgradePin, finishedPin, blankPin, lintel, pageLintel;

        // A 32-dot cast plate. Layer a plain, tintable recess inside the metal.
        internal static Sprite Socket(bool bronze)
        {
            if (bronze && bronzeSocket != null) return bronzeSocket;
            if (!bronze && ironSocket != null) return ironSocket;
            var g = new Grid(32,32);
            for(int y=0;y<32;y++)
            for(int x=0;x<32;x++)
            {
                int u=Mathf.Min(x,31-x), v=Mathf.Min(y,31-y);
                if(u+v<3) continue;
                int depth=Mathf.Min(u,v);
                int c=0x0b0d14;
                if(depth>=1 && u+v>=5)
                {
                    if (depth==1) c=y<2 ? (bronze?0xffdb82:0xadbac1) :
                        x<2 ? (bronze?0xd89749:0x778898) : (bronze?0x78452d:0x343844);
                    else if(depth==2) c=y>=29 ? (bronze?0x573029:0x252a35) :
                        bronze ? 0xb46b34 : 0x52606d;
                    else c=0x17141a;
                }
                g.Dot(x,y,c);
            }
            for(int i=0;i<4;i++)
            {
                int x=i%2==0?2:27, y=i<2?2:27;
                g.Box(x,y,3,3,0x181720);
                g.Box(x,y,2,2,bronze?0x985733:0x5d6876);
                g.Box(x,y,2,1,bronze?0xffda82:0xa3afb6);
            }
            Sprite result=g.Sprite(bronze?"Brass setting":"Iron setting",0);
            if (bronze) bronzeSocket=result; else ironSocket=result;
            return result;
        }

        internal static Sprite SkillPin(bool buy, bool complete)
        {
            if (buy && upgradePin != null) return upgradePin;
            if (!buy && complete && finishedPin != null) return finishedPin;
            if (!buy && !complete && blankPin != null) return blankPin;
            var g = new Grid(16,16);
            for(int y=0;y<16;y++)
            for(int x=0;x<16;x++)
            {
                int u=Mathf.Min(x,15-x),v=Mathf.Min(y,15-y);
                if(u+v<3)continue;
                int c=0x0b0e16;
                if(u>0 && v>0 && u+v>=4)
                    c=buy?(y<3?0xfff3b2:y>12?0xb96726:0xffc247):
                        complete?(y<3?0x8eefd1:y>12?0x235452:0x217461):0x191e27;
                g.Dot(x,y,c);
            }
            if(buy)
            {
                g.Box(3,7,10,2,0x3a241f);
                g.Box(7,3,2,10,0x3a241f);
            }
            else if(complete)
            {
                g.Line(3,7,6,10,0xeaffdc,2);
                g.Line(6,10,11,5,0xeaffdc,2);
            }
            Sprite result=g.Sprite(buy?"Plus":complete?"Finished":"Crew pin",0);
            if(buy)upgradePin=result; else if(complete)finishedPin=result; else blankPin=result;
            return result;
        }

        internal static void Lintel(Transform parent, bool page)
        {
            Sprite beamFace = page ? pageLintel : lintel;
            if (beamFace==null)
            {
                var g = new Grid(480,24);
                g.Box(0,0,480,24,0x100f16);
                g.Box(0,0,480,19,page ? 0x19243b : 0x27212a);
                g.Box(0,19,480,4,0x4b302a);
                g.Box(0,19,480,1,page ? 0xe2a96b : 0x97613a);
                g.Box(0,22,480,1,0x301f23);
                for(int i=0;i<55;i++)
                    g.Box(g.Roll(480),20+g.Roll(2),3+g.Roll(14),1,g.Roll(2)==0?0x3c2624:0x664432);
                foreach (int x in new[]{8,115,359,466})
                {
                    g.Box(x,18,6,6,0x110f14);
                    g.Box(x+1,18,4,5,0x55464a);
                    g.Box(x+1,18,4,1,0x81716a);
                    g.Box(x+2,20,2,2,0x2c2327);
                    g.Box(x+2,20,2,1,0xc69d66);
                }
                beamFace=g.Sprite("Head beam",0);
                if (page) pageLintel=beamFace;
                else lintel=beamFace;
            }
            Image beam=Layer(parent,beamFace,Color.white);
            beam.type=Image.Type.Simple;
            beam.raycastTarget=true;
        }

        internal static void Shaft(Transform parent)
        {
            if (shaft == null) shaft = DrawShaft();
            var picture = UiKit.Rect("Lamp gallery", parent).gameObject.AddComponent<RawImage>();
            picture.texture = shaft;
            picture.raycastTarget = false;
            UiKit.Stretch(picture.rectTransform, 0, 0, 0, 0);
        }

        // The contour is continuous across the screen. Keep the map area clear,
        // with the brightest scene details on the two outer timber supports.
        private static Texture2D DrawShaft()
        {
            const int w = 480, h = 270;
            var g = new Grid(w,h);
            for (int x=0; x<w; x++)
            {
                int edge = Mathf.Min(x,w-1-x);
                for (int y=0; y<h; y++)
                {
                    float u = (x-235f)/240f, v = (y-130f)/142f;
                    int light = Mathf.Clamp(6 - Mathf.FloorToInt(5*(u*u + v*v)),0,6);
                    g.Dot(x,y,0x151920+light*0x010101);
                }
                // Long low ridges, receding into haze.
                int top = Mathf.FloorToInt(239 - 39*Mathf.Exp(-edge*.016f) +
                    7*Mathf.Sin(x*.055f)+4*Mathf.Sin(x*.095f));
                g.Box(x,top,1,h,0x131922);
                g.Box(x,top+10+Mathf.RoundToInt(Mathf.Sin(x*.13f)*4),1,h,0x10161d);
            }
            for (int k=0; k<2; k++)
            {
                int dir=k==0?1:-1, x0=k==0?0:w-1;
                for(int y=0;y<h;)
                {
                    int n=6+g.Roll(14), baseWidth=g.Roll(15)+
                        Mathf.Max(0,96-y)/2+Mathf.Max(0,y-196)/2;
                    for(int j=0;j<n;j++)
                    {
                        int depth=baseWidth-Mathf.Max(0,j-n+4)*2-Mathf.Max(0,4-j);
                        for(int x=0;x<depth;x++)
                            g.Dot(x0+dir*x,y+j,x>depth-3?0x222630:x>depth-12?0x1b2029:0x11151d);
                    }
                    y+=n;
                }
            }
            // Narrow broken shelves and stalactites at the ceiling.
            for (int x=0;x<w;)
            {
                int n=9+g.Roll(31), len=24+g.Roll(9);
                for(int j=0;j<n;j++)
                {
                    int depth=len-Mathf.Max(0,j-n+6)/2-Mathf.Max(0,6-j)/2;
                    g.Box(x+j,0,1,depth,0x10151c);
                    if (g.Roll(16)==0)
                    {
                        int drop=g.Roll(13)+3;
                        g.Box(x+j,depth-2,4,drop/2,0x10151c);
                        g.Box(x+j+1,depth-1,2,drop-3,0x10151c);
                    }
                }
                x+=n;
            }
            // Timber portals. Ties, braces, straps and nail heads are on one grid.
            for (int side=0;side<2;side++)
            {
                int x=side==0?12:467, d=side==0?1:-1;
                g.Box(x-7,20,15,236,0x0b0f16);
                g.Box(x-5,22,11,232,0x31272a);
                g.Box(x+3*d,25,2,227,0x483333);
                for (int i=0;i<44;i++)
                    g.Box(x-4+g.Roll(8),22+g.Roll(211),1,3+g.Roll(16),g.Roll(2)==0?0x251f24:0x3c2e2d);
                for (int j=0;j<3;j++)
                {
                    int y=75+84*j;
                    g.Box(x-6,y,13,8,0x11131a);
                    g.Box(x-6,y+1,13,5,0x333239);
                    g.Box(x-4,y+2,2,2,0x575058);
                    g.Box(x+3,y+2,2,2,0x575058);
                }
                g.Line(x-3,69,x-3+d*42,27,0x0d1016,8);
                g.Line(x-2,69,x-2+d*42,27,0x412d2c,6);
                g.Line(x+2*d,72,x+44*d,30,0x503733,2);
                int left=side==0?0:w-81;
                g.Box(left,18,81,12,0x0e1016);
                g.Box(left,20,81,8,0x38292a);
                g.Box(left,27,81,1,0x543934);
                for(int t=0;t<13;t++)
                    g.Box(left+g.Roll(70),20+g.Roll(6),3+g.Roll(8),1,0x251e24);
                Lamp(g,x+28*d,side==0?57:64);
            }
            // A distant tunnel lip and the mine cart track along the bottom.
            for(int x=0;x<w;x++)
            {
                int edge=Mathf.Min(x,w-1-x);
                int top=258-Mathf.Max(0,78-edge)/4+g.Roll(3);
                g.Box(x,top,1,h,0x0c1017);
            }
            for(int j=0;j<140;j++)
            {
                int x=g.Roll(478);
                int y=257-Mathf.Max(0,78-Mathf.Min(x,479-x))/4+g.Roll(7);
                int size=2+g.Roll(7);
                g.Box(x,y,size,5,0x0c1017);
                g.Box(x+1,y,size-2,1,0x262831);
                g.Box(x,y+1,size,2,0x1a1d27);
            }
            for(int x=0;x<w;x+=13)
            {
                g.Box(x,261,8,4,0x38292a);
                g.Box(x,262,8,1,0x221c23);
            }
            g.Box(0,257,w,5,0x0c0f14);
            g.Box(0,258,w,1,0x47434a);
            g.Box(0,259,w,1,0x282932);
            g.Box(0,265,w,5,0x090d13);
            DriftCart(g,32,256);
            for(int i=0;i<3;i++)
            {
                int x=422+(i==1?18:i==2?10:0), y=i==2?225:242;
                g.Box(x-2,y-2,20,18,0x0c0f14);
                g.Box(x,y,16,14,0x543829);
                g.Box(x+1,y+2,14,11,0x302328);
                g.Line(x+1,y+11,x+12,y,0x674631,2);
                g.Box(x,y,16,1,0x936340);
                g.Box(x+1,y+1,1,12,0x513427);
            }
            return g.Texture("Timber drift");
        }

        private static void Lamp(Grid g,int x,int y)
        {
            g.Box(x,29,1,y-29,0x080c13);
            for(int i=30;i<y-4;i+=4)g.Box(x-1,i,2,2,0x4a3830);
            for(int j=-26;j<=26;j++)
            for(int i=-27;i<=27;i++)
            {
                float glow=Mathf.Clamp01(1f-Mathf.Sqrt(i*i+j*j*1.08f)/26);
                if(glow<=0)continue;
                int p=x+i+(269-y-j)*480;
                Color32 col=g.pixels[p];
                g.pixels[p]=Color32.Lerp(col,Paint(0xd57831),Mathf.Round(glow*glow*12)/20f);
            }
            g.Box(x-2,y-8,5,4,0x211b1e);
            g.Box(x-4,y-5,9,11,0x161317);
            g.Box(x-5,y-4,11,2,0x281e1e);
            g.Box(x-3,y-5,7,1,0x936039);
            g.Box(x-3,y-2,7,6,0xb05a2a);
            g.Box(x-2,y-2,5,5,0xee9e37);
            g.Box(x-1,y-1,3,4,0xffde85);
            g.Box(x-3,y+5,7,1,0x805035);
        }

        private static void DriftCart(Grid g,int x,int y)
        {
            for(int i=0;i<2;i++)
            {
                int axle=x+4+17*i;
                g.Box(axle,y-6,7,6,0x090d15);
                g.Box(axle+1,y-5,5,4,0x514446);
                g.Box(axle+2,y-4,2,2,0x17161e);
            }
            for(int i=0;i<14;i++)
            {
                int ox=x+1+g.Roll(22), oy=y-21-g.Roll(5)-Mathf.Min(ox-x,x+26-ox)/3;
                g.Box(ox,oy,6,7,0x12141b);
                g.Box(ox+1,oy,4,1,i%3==0?0xb68543:0x575263);
                g.Box(ox+1,oy+1,4,3,i%3==0?0x744127:0x312d3a);
            }
            for(int j=0;j<15;j++)
            {
                g.Box(x-1+j/4,y-20+j,34-2*(j/4),1,0x0c0d14);
                g.Box(x+1+j/4,y-20+j,30-2*(j/4),1,j%5==0?0x39262a:0x65402d);
            }
            g.Box(x-2,y-21,36,4,0x1b1920);
            g.Box(x-1,y-21,34,1,0x96735a);
            g.Box(x-1,y-20,34,2,0x594947);
            for(int i=0;i<2;i++)
            {
                g.Box(x+5+18*i,y-19,4,13,0x26202a);
                g.Box(x+6+18*i,y-18,1,11,0x70605a);
                g.Box(x+6+18*i,y-15,2,2,0x9b8163);
            }
        }
    }
}
