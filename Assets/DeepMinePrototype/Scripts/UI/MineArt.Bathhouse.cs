using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static readonly Sprite[,,] bathScenes = new Sprite[5,4,3];
        private static readonly Sprite[,] bathDoors = new Sprite[5,4];
        private static Sprite bathIcon, bathBench;

        internal static Sprite BathhouseBench()
        {
            if(bathBench!=null) return bathBench;
            var bath=new BathArt(164,29,1,0);
            bath.Bench();
            return bathBench=bath.Sprite("Bathhouse changing bench");
        }

        internal static Sprite BathhouseScene(int level,int frame,int guest)
        {
            level=Mathf.Clamp(level,1,5);
            frame&=3;
            guest=Mathf.Clamp(guest,0,2);
            var art=bathScenes[level-1,frame,guest];
            if(art!=null) return art;
            var bath=new BathArt(112,60,level,frame);
            bath.Scene(guest);
            return bathScenes[level-1,frame,guest]=bath.Sprite("Bath "+level+" "+frame+" "+guest);
        }

        internal static Sprite BathhouseDoor(int level,int frame)
        {
            level=Mathf.Clamp(level,1,5);
            frame&=3;
            var art=bathDoors[level-1,frame];
            if(art!=null) return art;
            var bath=new BathArt(24,44,level,frame);
            bath.Entry();
            return bathDoors[level-1,frame]=bath.Sprite("Bath entrance "+level+" "+frame);
        }

        internal static Sprite BathhouseIcon()
        {
            if(bathIcon!=null) return bathIcon;
            var bath=new BathArt(24,24,1,0);
            bath.Badge();
            return bathIcon=bath.Sprite("Hot springs");
        }

        // All coordinates are authored on the room's dot grid, top row first.
        // Animation is phase based. Terrain and wood grain stay still across frames.
        private sealed class BathArt
        {
            private const int Ink=0x19152a, Plum=0x332239, Shade=0x572c3c, Oak=0x884136,
                Cedar=0xb75432, Copper=0xe88943, Gold=0xffbd58, Sun=0xffe476, Cream=0xfff1c9,
                White=0xfffaf0, Mist=0xbbd7df, Steel=0x48526e, Slate=0x2f344f;
            private readonly Grid g;
            private readonly int level,f;
            private bool Gilded => level==5;
            private int Wave => Gilded?0xffefa0:0xa1f5e7;
            private int Foam => Gilded?0xfffbd7:0xe4fff2;
            private int Deep => Gilded?0x965039:0x255369;

            internal BathArt(int w,int h,int stage,int frame)
            {
                g=new Grid(w,h);
                level=stage;
                f=frame;
            }

            internal Sprite Sprite(string name) => g.Sprite(name,0);

            private void B(int x,int y,int w,int h,int color) => g.Box(x,y,w,h,color);
            private void D(int x,int y,int color) => g.Dot(x,y,color);
            private void L(int x,int y,int u,int v,int color) => g.Line(x,y,u,v,color);

            // Stepped corners keep the contour sharp even on the small sign.
            private void Cut(int x,int y,int w,int h,int inset,int color)
            {
                B(x+inset,y,w-2*inset,h,color);
                B(x,y+inset,w,h-2*inset,color);
                if(inset>1) B(x+1,y+1,w-2,h-2,color);
            }

            private void Star(int x,int y,int color)
            {
                B(x-1,y,3,1,color); B(x,y-1,1,3,color); D(x,y,White);
            }

            // The enamel sign and the small header icon share the three wisps.
            private void SpringMark(int x,int y,int bright,int shadow)
            {
                for(int i=0;i<3;i++)
                {
                    int left=x-4+i*4;
                    int top=y+(i==1?0:1);
                    B(left-1,top+1,1,3,shadow);
                    B(left,top+3,1,3,shadow);
                    D(left+1,top,bright); B(left,top+1,1,2,bright);
                    B(left+1,top+3,1,2,bright); D(left,top+5,bright);
                }
                for(int side=-1;side<=1;side+=2)
                {
                    D(x+side*6,y+6,bright);
                    B(x+side*7,y+7,1,2,bright);
                    B(x+side*6-1,y+9,3,1,bright);
                }
                B(x-5,y+10,11,1,bright); B(x-4,y+11,9,1,shadow);
                B(x-4,y+8,9,1,bright);
            }

            // A quiet vignette below a short roster. No wall or outer border:
            // the loose boots and little shadows taper into the panel itself.
            internal void Bench()
            {
                const int dark=0x211625, wood=0x67363a, trim=0x95503c, edge=0xbc7651,
                    linen=0xb9aa9a, fold=0x827583, blue=0x486271, faded=0x69878a;
                B(15,25,134,2,dark); B(32,27,30,1,dark); B(109,27,36,1,dark);
                B(8,26,9,1,dark); B(150,25,6,1,dark);

                // Two short rails with brass pegs. Leave an open wall behind the cat.
                for(int side=0;side<2;side++)
                {
                    int x=side==0?14:107;
                    Cut(x,2,43,5,1,Ink);
                    B(x+1,3,41,2,wood); B(x+2,3,38,1,trim);
                    B(x+5,3,5,1,edge); D(x+2,4,fold); D(x+40,4,fold);
                    for(int i=0;i<4;i++)
                    {
                        int peg=x+6+10*i;
                        B(peg-1,4,3,4,Ink); D(peg,5,edge); D(peg,6,trim);
                    }
                    int post=side==0?x+6:x+36;
                    // Overlapping ends of a striped hand towel.
                    B(post-4,5,9,14,Ink); B(post-3,5,7,12,blue);
                    B(post-3,5,6,10,faded); B(post+1,6,1,10,blue);
                    B(post-3,12,6,1,linen); B(post-3,14,6,1,fold);
                    B(post-2,6,1,5,0x8f9f98); B(post-3,16,4,1,faded);
                    D(post,4,edge);
                }
                // Hanger on a free hook, with a slate work shirt on the other side.
                B(39,6,2,3,trim); L(39,8,32,11,edge); L(40,8,47,11,edge);
                B(32,12,16,1,trim); B(34,13,12,1,wood);
                B(129,6,2,3,edge); Cut(123,9,15,7,2,Ink);
                B(124,11,13,4,Steel); B(127,10,7,8,blue); B(129,10,2,7,Slate);
                B(128,10,4,1,fold); D(130,12,linen); D(130,15,linen);

                // Worn slats and two iron-strapped feet.
                B(30,19,104,5,Ink); B(31,20,102,2,wood);
                for(int x=33;x<=126;x+=93)
                {
                    B(x,18,6,9,Ink); B(x+1,19,4,7,wood); B(x+1,20,1,6,trim);
                    B(x,23,6,2,Slate); D(x+2,23,fold);
                }
                Cut(24,15,117,6,1,Ink); B(25,16,115,3,wood);
                B(26,16,113,1,edge); B(26,17,113,1,trim);
                for(int x=30;x<137;x+=19) { B(x,17,6,1,wood); D(x+7,18,edge); }

                // Folded towels and a spare carbide lamp helmet.
                for(int i=0;i<2;i++)
                {
                    int x=49+i*2,y=10+i*3;
                    B(x,y,15,3,Ink); B(x+1,y,13,2,fold);
                    B(x+2,y,11,1,i==0?linen:faded); D(x+1,y+1,linen);
                }
                Cut(104,9,16,7,2,Ink); B(106,10,12,5,trim);
                B(108,9,8,5,0xc17a36); B(108,10,5,1,0xe5b467);
                B(105,13,14,2,0xae6232); B(103,15,18,1,Ink);
                B(104,14,16,1,0xd5954a); B(114,10,5,4,Slate);
                B(115,10,3,3,faded); B(116,10,2,2,linen);

                // Ginger tabby curled up on a work coat, chin on its paws.
                Cut(64,13,37,4,1,Ink); B(66,14,32,2,blue); B(69,14,17,1,faded);
                Cut(75,7,21,9,2,Ink); Cut(76,8,19,7,2,trim);
                B(78,8,13,4,0xc17c4c); B(81,7,8,1,0xb66c42);
                for(int x=83;x<91;x+=4) { B(x,8,2,2,wood); D(x+1,10,trim); }
                // A hooked tail curls back across the forelegs.
                B(94,10,4,5,Ink); B(95,11,2,3,trim);
                B(84,13,12,3,Ink); B(86,13,10,2,0xb87044);
                B(89,13,2,2,wood); B(93,13,2,2,wood); B(84,13,3,2,linen);
                B(68,6,3,5,Ink); B(78,6,3,5,Ink); B(69,7,11,8,Ink);
                B(69,7,1,3,edge); B(79,7,1,3,edge);
                Cut(67,9,15,7,1,Ink); Cut(68,9,13,6,1,0xc17c4c);
                B(71,8,7,2,0xc17c4c); B(73,8,2,3,trim); D(71,9,wood); D(77,9,wood);
                B(69,12,3,1,Ink); B(76,12,3,1,Ink);
                B(71,13,6,2,0xe2be8c); B(73,13,2,1,Shade);
                B(69,15,4,2,linen); B(76,15,4,2,linen);
                B(66,13,2,1,fold); B(81,13,2,1,fold);

                for(int x=135;x<=143;x+=8)
                {
                    B(x,16,7,10,Ink); B(x+1,17,5,7,0x3c4657);
                    B(x+1,17,5,1,0xb67b48); B(x+2,18,1,5,Steel);
                    B(x-2,22,8,4,Ink); B(x-1,23,7,2,Steel); D(x,23,fold);
                }
                Cut(12,19,14,7,1,Ink); B(13,20,12,5,wood);
                for(int x=14;x<25;x+=3) B(x,20,2,5,trim);
                B(12,19,14,1,edge); B(13,23,12,1,Slate);
                L(16,18,10,13,trim); L(15,18,9,13,edge);
            }

            internal void Badge()
            {
                Cut(1,9,22,13,2,Ink);
                Cut(2,10,20,11,2,Oak);
                B(3,11,18,3,Gold); B(4,16,16,3,Copper);
                for(int x=5;x<=17;x+=4) B(x,17,1,3,Shade);
                B(3,18,18,1,Gold);
                Cut(2,9,20,7,2,Ink); Cut(3,10,18,5,2,Deep);
                B(5,12,14,2,0x53d9ca); B(9,14,7,1,Wave);
                for(int x=7;x<=17;x+=5)
                {
                    int top=x==12?1:3;
                    for(int y=top;y<12;y++)
                    {
                        int a=x+(y-top<2?1:y-top<5?0:1);
                        B(a-1,y-1,4,3,Ink);
                    }
                    for(int y=top;y<12;y++)
                    {
                        int a=x+(y-top<2?1:y-top<5?0:1);
                        D(a,y,White); D(a+1,y,Mist);
                    }
                }
                D(3,12,Sun); D(20,12,Gold);
            }

            internal void Entry()
            {
                int cloth=level switch { 1=>0x92504a,2=>0x447899,3=>0xd45850,4=>0x338c80,_=>0xab572c };
                int light=level switch { 1=>0xd37952,2=>0x81b3cf,3=>0xff9180,4=>0x6ad6ae,_=>0xffca4e };
                // Eight dark rows for the live name and progress supplied by the HUD.
                B(1,0,22,9,Ink); B(2,1,20,7,Plum);
                B(2,8,20,35,Ink); B(3,9,18,32,Shade);
                B(5,12,14,26,0x632f40); B(7,14,10,20,0x985147);
                B(8,17,8,16,0x533448); B(7,29,10,1,0xd47848);
                for(int n=0;n<2;n++)
                {
                    int x=n==0?3:19;
                    B(x,12,2,29,Oak); B(x,13,1,26,Copper);
                    B(x,35,2,5,Steel); D(x,36,Mist);
                }
                // Split noren above the low tub.
                B(5,10,14,16,Ink);
                for(int x=5;x<=18;x++)
                {
                    int l=x<12?11-x:x-12;
                    int h=13+(l>1?2:0)-(l==6?1:0);
                    B(x,11,1,h,l==0 || l==5?Shade:cloth);
                    D(x,10+h,light);
                    if(l==3) B(x,11,1,3,light);
                }
                SpringMark(12,12,Cream,Shade);
                B(0,8,24,4,Ink); B(1,9,22,1,Gilded?Sun:Gold);
                B(1,10,22,1,Oak); B(3,10,7,1,Cedar);
                for(int x=2;x<=20;x+=18)
                {
                    B(x-2,14,4,8,Ink); B(x-2,15,4,6,Cedar); B(x-1,15,2,6,Gold);
                    B(x-1,16,2,4,f==2?Sun:Cream); B(x-2,18,4,1,Copper); D(x,22,Gold);
                }
                int rim=level==2?0x86a6bd:Gilded?Sun:Gold;
                Cut(4,31,16,11,1,Ink); B(5,32,14,8,level==2?Steel:Oak);
                for(int x=6;x<19;x+=3) B(x,35,2,5,level==2?0x6893a1:Cedar);
                B(5,38,14,1,Plum); B(6,38,3,1,rim);
                Cut(3,30,18,6,1,Ink); Cut(4,31,16,4,1,rim);
                B(5,32,14,2,Deep); B(6,33,12,1,Wave); B(7+f*2,32,3,1,Foam);
                for(int i=0;i<2;i++) Steam(9+6*i,31,(f+i*2)&3,6);
                B(1,41,22,3,Ink); B(2,42,20,1,Oak);
                if(Gilded) { Star(5,28,Sun); Star(19,25,Sun); }
            }

            internal void Scene(int guest)
            {
                if(level<4) Room();
                else Cavern();
                Lamp(13,9);
                Lamp(97,8);
                if(level<=3) Shelf(89,18,guest!=0);
                if(level==1 || level==2) Vessel(level==2);
                else if(level==3) PublicBath();
                else Spring(guest!=0);
                int surface=level==1?42:level==2?38:44;
                if(guest!=0) Bather(52,surface,guest==2);
                Duck(level<=2?65:72,surface-1+(f==2?1:0));
                int left=level<=2?40:31;
                Steam(left,surface-2,f,12);
                Steam(left-3,surface-4,(f+2)&3,7);
                Steam(level<=2?68:81,surface-7,(f+1)&3,10);
                if(level<4) Bucket(14,45);
                // Dim the cut edges where the diorama meets the UI.
                B(0,0,112,1,Ink); B(0,59,112,1,Ink);
                B(0,1,1,58,Ink); B(111,1,1,58,Ink);
            }

            private void Lamp(int x,int y)
            {
                B(x-1,0,3,y,Ink); B(x,2,1,y-3,Oak);
                B(x-3,y-2,7,2,Ink); B(x-2,y-2,5,1,Copper);
                Cut(x-5,y-1,11,10,2,Ink);
                Cut(x-4,y,9,8,2,Cedar); B(x-3,y+1,7,6,Gold);
                B(x-2,y,5,8,Sun); B(x-1,y+1,3,6,f==1?Sun:Cream);
                B(x-4,y+2,9,1,Copper); B(x-4,y+5,9,1,Copper);
                B(x-3,y+8,7,2,Ink); B(x-2,y+8,5,1,Oak);
                D(x,y+10,Gold);
            }

            private void Shelf(int x,int y,bool occupied)
            {
                // Two cubbies. Rolled towels stay below the miner's cap.
                B(x-2,y+1,21,25,Ink); B(x,y+2,17,20,0x422239);
                B(x-1,y+3,1,22,Cedar); B(x+17,y+3,1,22,Oak);
                for(int i=0;i<3;i++)
                {
                    B(x-3,y+11*i,23,3,Ink); B(x-2,y+11*i,21,1,Copper);
                    B(x+1,y+11*i+1,14,1,Oak);
                }
                for(int i=0;i<2;i++)
                {
                    B(x+1,y+16+i*3,10,3,Steel); B(x+2,y+16+i*3,8,2,Mist);
                    B(x+2,y+16+i*3,6,1,White);
                }
                B(x+12,y+17,3,5,0x6abfaa); B(x+13,y+15,2,2,Gold); D(x+12,y+18,White);
                if(!occupied) return;
                B(x+2,y+6,13,4,Ink); B(x+4,y+4,9,5,Ink);
                B(x+3,y+6,11,4,0xec842a); B(x+5,y+5,7,3,0xffc532);
                B(x+5,y+5,4,1,Sun); B(x+2,y+9,14,1,Gold);
                B(x+10,y+5,4,4,Steel); B(x+11,y+5,2,3,0xd5f6f3); D(x+11,y+6,White);
                B(x+5,y+6,1,3,Cream); B(x+1,y+10,15,1,Oak);
            }

            private void Room()
            {
                int wall=level==1?0x603342:level==2?0x31354d:0x39505c;
                B(0,0,112,60,Ink); B(1,1,110,40,wall);
                for(int x=0;x<112;x+=8)
                {
                    if(level==1)
                    {
                        B(x+1,0,7,40,x%16==0?0x974e3a:0x7a3936);
                        B(x+1,1,1,39,0xb95e3d); B(x+5,11+g.Roll(12),1,10,Oak);
                        D(x+2,8,Shade); D(x+3,8,Shade);
                    }
                    else
                    {
                        int tile=level==2?0x55566c:0x8ead9e;
                        int h=level==2?12:6;
                        for(int y=1;y<40;y+=h)
                        {
                            B(x+1,y,7,h-1,tile);
                            B(x+1,y,7,1,level==2?0x727685:0xb5cfb4);
                            D(x+2,y+2,level==2?Slate:0x9cbdad);
                        }
                    }
                }
                B(0,0,112,6,Ink); B(0,1,112,3,Oak); B(0,2,112,1,Cedar);
                B(0,36,112,6,Ink); B(0,37,112,2,Oak);
                for(int x=3;x<=104;x+=101)
                {
                    B(x,0,5,42,Ink); B(x+1,0,3,40,Oak); B(x+1,5,1,34,Copper);
                    for(int y=4;y<40;y+=25)
                    { B(x,y,5,5,Slate); D(x+2,y+1,Mist); B(x,y+4,5,1,Ink); }
                }
                for(int y=41;y<60;y+=5)
                {
                    B(0,y,112,4,level==3?0x72606b:0x70363a);
                    B(0,y,112,1,level==3?0x97817c:0xad593b);
                    for(int x=y%7*4;x<112;x+=27)
                    {
                        B(x,y,1,4,Plum); B(x+3,y+1,g.Roll(5)+3,1,level==3?Steel:Oak);
                    }
                }
                if(level==2) Boiler();
                else View(level==3);
                Spout(level==1?34:level==2?38:21,level==1?24:level==2?20:22);
            }

            private void View(bool mural)
            {
                int l=mural?23:31, r=mural?84:77;
                B(l-3,4,r-l+6,24,Ink); B(l-2,5,r-l+4,22,Oak);
                B(l,6,r-l,20,0x574065); B(l,10,r-l,15,0xaa596f);
                B(l,14,r-l,9,0xf4895b); B(l,18,r-l,6,Gold);
                Cut(59,9,11,11,2,Gold); Cut(60,10,9,9,2,Sun);
                B(55,15,8,1,0xffb659); B(68,13,5,1,0xffbd86);
                for(int x=l;x<r;x++)
                {
                    int a=Mathf.Min(10,Mathf.Abs(x-43)*2/3);
                    int h=14+a;
                    B(x,h,1,26-h,0x6b3e5a);
                    if(a<3) B(x,h,1,4-a,0xffcd9a);
                    int b=19+Mathf.Min(5,Mathf.Abs(x-66)/3);
                    B(x,b,1,26-b,0x463054);
                    B(x,23+g.Roll(3),1,3,Plum);
                }
                if(mural)
                {
                    // Tiled sunset behind a three-seat bath.
                    B(l-3,26,r-l+6,2,0xd3744c);
                    B(l-2,28,r-l+4,1,Cream);
                    for(int x=l+1;x<r-1;x+=6)
                    {
                        D(x,7,Cream); D(x,13,0xdb7b75); B(x,27,2,1,Gold);
                    }
                }
                else
                {
                    // A timber headframe and its cable, visible through the window.
                    L(52,11,48,25,Plum); L(52,11,56,25,Plum);
                    B(49,11,6,2,Plum); B(50,17,5,1,Plum);
                    L(53,11,76,8,Plum); B(70,9,3,3,Plum);
                    B(37,6,2,21,Shade); B(71,6,2,21,Shade); B(l,20,r-l,1,Shade);
                    B(l-3,26,r-l+6,1,Copper);
                }
            }

            private void Boiler()
            {
                for(int x=26;x<=78;x+=52)
                {
                    B(x,0,6,35,Ink); B(x+1,1,4,34,Cedar); B(x+2,1,1,34,Gold);
                    for(int y=6;y<=31;y+=13)
                    { B(x-1,y,8,5,Ink); B(x,y+1,6,3,Steel); D(x+1,y+2,Mist); }
                }
                B(30,10,50,7,Ink); B(31,11,47,4,Cedar); B(31,12,47,1,Gold);
                for(int x=37;x<76;x+=31)
                {
                    B(x,9,4,9,Ink); B(x+1,10,2,7,Steel); D(x+1,11,Mist);
                }
                Cut(45,5,17,17,3,Ink); Cut(46,6,15,15,2,Copper);
                Cut(47,7,13,13,2,Slate); Cut(48,8,11,11,2,Cream);
                D(50,11,Steel); D(53,9,Steel); B(56,10,2,2,0xc53f34);
                L(53,15,56,11,0xcc4834); B(52,14,3,2,Ink);
            }

            private void Spout(int x,int y)
            {
                B(10,y+2,5,17,Ink); B(11,y+3,3,16,Cedar); B(12,y+4,1,14,Gold);
                Cut(10,y-2,x-7,6,1,Ink); B(11,y-1,x-9,4,Cedar); B(12,y,x-10,1,Gold);
                B(x-2,y-1,5,7,Ink); B(x-1,y,3,5,Copper); B(x-3,y+3,7,2,Ink);
                B(x-2,y+3,5,1,Gold);
                B(14,y-6,2,5,Ink); B(11,y-7,8,3,Shade); B(12,y-7,6,2,0xde4e36);
                D(13,y-7,Gold);
            }

            private void Pour(int x,int y,int end)
            {
                B(x-1,y,3,end-y,0x7cdacb); B(x,y,1,end-y,Foam);
                D(x,y+f,Wave); D(x-1,end-3+f%2,White);
                B(x-3,end,7,1,Foam); B(x-1,end+1,4,1,Wave);
                D(x-3,end-1-f%2,Cream); D(x+3,end-2+f%2,Foam);
            }

            private void Water(int left,int right,int top,int bottom)
            {
                int height=bottom-top+1;
                int mid=Gilded?0xe19343:level==4?0x2c958d:0x3396ad;
                int high=Gilded?0xffca4b:level==4?0x64dac1:0x63cbd0;
                B(left,top,right-left,height,mid);
                B(left,top,right-left,2,Deep);
                B(left,top+2,right-left,2,high);
                B(left,bottom-1,right-left,2,high);
                for(int y=top+1;y<=bottom;y+=2)
                {
                    for(int x=left+g.Roll(7);x<right-3;x+=11+g.Roll(6))
                    {
                        int u=x+((f+(x+y)/3)&3);
                        int length=Mathf.Min(right-u,3+g.Roll(7));
                        if(length>0) B(u,y,length,1,(x+y)%3==0?Wave:high);
                    }
                }
            }

            private void Vessel(bool drum)
            {
                int top=drum?27:31;
                int l=drum?32:27, r=drum?74:79;
                int mid=drum?0x426685:Cedar, lit=drum?0x72a0b6:Copper;
                int band=drum?0x89afbd:Gold;
                Cut(l-3,50,r-l+8,6,2,Plum);
                Cut(l,top+1,r-l,54-top,2,Ink);
                B(l+2,top+4,r-l-4,48-top,mid);
                for(int x=l+2;x<r-3;x+=5)
                {
                    B(x,top+5,1,46-top,drum?0x567d91:Oak);
                    B(x+1,top+5,1,46-top,lit);
                }
                B(l+2,top+13,2,39-top,drum?Steel:Oak);
                B(r-5,top+13,3,39-top,drum?Slate:Oak);
                B(l+2,52,r-l-4,1,drum?Slate:Shade);
                B(l+5,53,r-l-10,1,drum?Steel:Oak);
                Cut(l-1,49,r-l+2,3,1,Ink);
                B(l,50,r-l,1,Steel);
                B(l+4,50,r-l-8,1,drum?band:0x88717a);
                for(int x=l+4;x<r-2;x+=10) D(x,50,Cream);
                if(drum)
                {
                    B(l+6,42,r-l-12,5,Ink);
                    for(int x=l+7;x<r-8;x+=6)
                    { L(x,45,x+2,43,Gold); L(x+1,45,x+3,43,Copper); }
                }
                else
                {
                    B(l+6,44,r-l-12,1,Gold);
                    B(l+9,45,1,3,Copper); B(l+23,46,3,1,Oak);
                    B(r-11,45,2,3,Oak);
                }
                int w=r-l;
                Cut(l-2,top,w+4,14,3,Ink);
                Cut(l-1,top+1,w+2,11,2,lit);
                Cut(l+1,top+1,w-2,10,2,band);
                Water(l+2,r-2,top+2,top+11);
                for(int k=0;k<3;k++)
                {
                    B(l+k,top+9+k,4,1,lit);
                    B(r-4-k,top+9+k,4,1,lit);
                }
                B(l+4,top+12,w-8,1,band);
                Pour(drum?38:34,drum?25:29,top+6);
            }

            private void PublicBath()
            {
                Cut(8,30,83,25,2,Ink);
                B(9,31,81,22,0x466073);
                B(10,31,79,2,Cream);
                Water(12,87,33,47);
                for(int x=9;x<=84;x+=7)
                {
                    B(x,48,6,5,0x91c4bb); B(x,48,6,2,Cream); B(x,51,6,1,0x619699);
                    D(x+2,50,0x508598);
                }
                for(int y=33;y<=44;y+=4)
                {
                    B(9,y,3,3,0xbce0cb); B(87,y,3,3,0xbce0cb);
                }
                B(17,31,9,1,Ink); B(33,31,9,1,Ink); B(67,31,9,1,Ink);
                B(9,54,81,1,Plum);
                Pour(21,27,38);
                B(84,29,6,2,0xffcdab); B(85,28,4,1,Cream);
            }

            private void Bucket(int x,int y)
            {
                Cut(x-2,y+6,15,5,2,Plum);
                B(x,y,11,9,Ink); B(x+1,y+1,9,7,Cedar);
                for(int i=1;i<10;i+=3) B(x+i,y+1,1,7,Copper);
                B(x,y+5,11,1,Shade); B(x-1,y,13,2,Ink);
                B(x,y,11,1,Gold); L(x+6,y-1,x+12,y-7,Ink); L(x+7,y-1,x+13,y-7,Copper);
                D(x+12,y-7,Gold);
            }

            private void Cavern()
            {
                int far=Gilded?0x563250:0x24445b, haze=Gilded?0xa05b54:0x2c7978;
                int lit=Gilded?0xe69253:0x51b699;
                B(0,0,112,60,Ink); B(4,2,104,48,far);
                Cut(21,9,67,27,3,haze);
                Cut(30,16,50,21,3,lit);
                // Distant mine crossing over layered mineral cliffs.
                for(int x=3;x<109;x++)
                {
                    int y=27-(int)(Mathf.Abs(x-56)*.18f)-g.Roll(3);
                    B(x,y,1,35-y,far);
                    if(x%7==0) B(x,y-4,2,6,far);
                    if(x%11==3) D(x,y+1,Gold);
                }
                B(18,19,75,2,Plum);
                for(int x=20;x<88;x+=10)
                {
                    B(x,17,1,12,Plum);
                    L(x,21,x+5,26,Plum); L(x+5,26,x+10,21,Plum);
                }
                B(18,17,75,1,far);
                for(int x=38;x<=49;x+=10)
                {
                    B(x,14,8,4,Shade); B(x+1,15,6,2,Oak); B(x,14,8,1,Gold);
                    B(x+2,12,4,2,Slate); D(x+1,18,Ink); D(x+6,18,Ink);
                }
                for(int x=0;x<112;x+=5)
                {
                    int h=3+g.Roll(6)+Mathf.Abs(x-56)/6;
                    B(x,0,6,h,Plum); B(x+1,0,3,h+2,Plum);
                    B(x,0,6,h-3,Ink);
                    B(x+2,h-2,1,3,far);
                }
                for(int y=1;y<36;y+=6)
                {
                    int size=12+g.Roll(11);
                    Cut(-4,y,size+5,10,2,Plum);
                    Cut(1,y+2,size-3,6,2,Slate);
                    Cut(110-size,y,size+8,11,2,Plum);
                    Cut(116-size,y+1,size,9,2,Slate);
                }
                // A quiet mineral fall. Only the streaks move with the water.
                B(74,12,9,23,Deep); B(75,12,7,23,Gilded?Gold:0x66caba);
                B(77,12,3,23,Wave);
                for(int y=13+f;y<32;y+=5)
                { B(77,y,1,3,Foam); B(81,y+1,1,2,Wave); }
                B(72,11,13,2,Plum); B(74,12,9,1,Wave);
                if(Gilded)
                {
                    for(int x=29;x<=65;x+=12)
                    {
                        int y=4+g.Roll(4);
                        Crystal(x,y,6); B(x+1,y,1,2,Gold);
                    }
                    for(int i=0;i<17;i++)
                    {
                        int x=6+g.Roll(98),y=4+g.Roll(21);
                        if(i%5==f) Star(x,y,Sun);
                        else D(x,y,Gold);
                    }
                }
                else
                {
                    for(int x=5;x<104;x+=8)
                    {
                        int end=5+g.Roll(7);
                        B(x,0,1,end,0x27504e);
                        for(int y=2;y<end;y+=3)
                        {
                            B(x-1,y,2,2,0x338365); D(x-1,y,0x9fd65d);
                            B(x+1,y+2,2,1,0x60a959);
                        }
                    }
                }
                for(int i=0;i<2;i++)
                {
                    int x=i==0?21:86;
                    Crystal(x,19,12); Crystal(x-5,23,8); Crystal(x+4,25,6);
                }
            }

            private void Crystal(int x,int y,int h)
            {
                int lit=Gilded?Sun:0x92f3e0, mid=Gilded?Gold:0x42b6b9, dark=Gilded?0xc17036:0x3b657d;
                B(x-3,y+3,7,h-2,Plum); B(x-2,y+2,5,h-2,dark);
                B(x-1,y,3,h,mid); B(x-2,y+2,2,h-3,lit); B(x-1,y+1,1,2,Cream);
                D(x,y-1,lit); D(x+1,y+3,dark);
            }

            private void Rock(int x,int y,int width,int height)
            {
                Cut(x,y,width,height,2,Ink);
                Cut(x+1,y+1,width-2,height-2,1,Gilded?0x633952:0x3e435c);
                B(x+2,y+1,width-4,2,Gilded?0x9b6053:0x5b6b75);
                B(x+3,y+1,width/3,1,Gilded?Gold:0x98aca4);
                B(x+width-4,y+4,2,1,Plum);
                if(Gilded) { D(x+5,y+2,Sun); D(x+6,y+3,Copper); }
                else
                {
                    B(x+1,y+2,3,2,0x347054); B(x+2,y+1,3,1,0x83ae50);
                    D(x+1,y+4,0x518b51);
                }
            }

            private void Spring(bool occupied)
            {
                for(int x=0;x<109;x+=12) Rock(x-3,28+g.Roll(3),16,9);
                Water(2,93,34,54);
                Shelf(89,18,occupied);
                B(73,33,11,2,Wave); B(75,32,7,3,Foam);
                B(71+f,36,12,1,Foam); B(75,37,9,1,Wave);
                for(int i=0;i<4;i++)
                {
                    Rock(i*5-6,31+5*i,15,9);
                    if(i>1) Rock(88-i,32+i*6,18,11);
                }
                for(int x=0;x<112;x+=11) Rock(x-1,51+g.Roll(3),15,10);
                Rock(9,48,18,8); Rock(83,46,17,10);
                if(Gilded)
                {
                    Crystal(98,42,13); Crystal(103,46,8); Crystal(93,49,6);
                    Crystal(12,41,12); Crystal(18,45,8);
                    Star(32+f,47,White); Star(82-f,40,White);
                }
                else
                {
                    for(int i=0;i<5;i++)
                    {
                        int x=10+i*3, y=46+i%2*2;
                        B(x,y,1,4,0x6db57f); B(x-1,y-1,3,2,0xdb5d75); D(x,y-1,Cream);
                        L(94+i,49,88+i*3,41+i%3,i%2==0?0x60a959:0x338365);
                    }
                }
            }

            private void Steam(int x,int y,int offset,int height)
            {
                int light=Gilded?0xffdf9d:0xb6e1de, dim=Gilded?0xdca563:0x87aaba;
                for(int i=0;i<height;i++)
                {
                    int step=(i+offset*2)%8;
                    int u=x+(step<3?0:step<4?1:step<7?2:1);
                    if(i==height-2 || (i==0 && offset==1)) continue;
                    D(u,y-i,i>height/2?dim:light);
                    if(i<height/2 && (i+offset)%3!=1) D(u+1,y-i,dim);
                }
            }

            private void Duck(int x,int y)
            {
                B(x-5,y+1,10,1,Wave);
                Cut(x-4,y-3,8,5,1,Ink); Cut(x-4,y-6,5,5,1,Ink);
                B(x-3,y-5,3,5,Sun); D(x-2,y-4,Ink);
                B(x-5,y-3,2,1,0xea6b31); B(x-2,y-2,5,2,Gold);
                D(x+3,y-3,Gold); B(x-3,y,6,1,Copper); D(x,y-2,Cream);
            }

            private void Bather(int x,int water,bool happy)
            {
                int y=water-13+(f==2?1:0);
                B(x-12,water-1,24,2,Deep); B(x-9,water+1,18,1,Wave);
                // Antennae are the same brown forked tips as the miners in the office.
                for(int sign=-1;sign<=1;sign+=2)
                {
                    int u=x+sign*5;
                    L(u,y+3,u+sign*3,y-4,Ink);
                    L(u+1,y+3,u+sign*3+1,y-4,0x633245);
                    B(u+sign*3-1,y-5,3,2,Ink); D(u+sign*3,y-5,Copper);
                }
                Cut(x-9,y,18,14,3,Ink); Cut(x-8,y+1,16,12,2,0x332840);
                Cut(x-7,y+2,14,10,2,0x443856);
                B(x-6,y+3,3,1,0x60506b); B(x-7,y+4,1,4,0x60506b);
                if(happy)
                {
                    Cut(x-6,y-3,13,6,1,Ink);
                    B(x-5,y-3,10,4,Mist); B(x-4,y-3,9,2,White);
                    B(x-5,y-1,11,2,White); B(x-4,y+1,10,1,0x83abc7);
                    B(x+3,y-2,2,1,0x83abc7); D(x+5,y,Mist);
                    for(int i=0;i<2;i++)
                    {
                        int left=x-5+i*7;
                        B(left+1,y+6,2,1,White); B(left,y+7,1,2,White); B(left+3,y+7,1,2,White);
                    }
                    B(x-6,y+10,3,1,0xd27881); B(x+4,y+10,3,1,0xd27881);
                    // A tiny heart rises clear of the face and the folded towel.
                    int h=y-4-f/2;
                    B(x+11,h,2,1,0xff8590); B(x+14,h,2,1,0xff8590);
                    B(x+11,h+1,5,2,0xef596b); B(x+12,h+3,3,1,0xef596b);
                    D(x+13,h+4,0xbe4155); D(x+12,h+1,White);
                }
                else
                {
                    // Flecks of coal above and below the tired, pale eyes.
                    B(x-6,y+2,5,3,Ink); B(x-4,y+4,3,2,Ink);
                    B(x+4,y+3,3,3,Ink); B(x-7,y+9,4,2,Ink); D(x+3,y+11,Ink);
                    B(x-3,y-1,3,2,Plum); D(x-4,y-1,Steel); D(x+2,y+3,Ink);
                    D(x-7,y+6,Ink); D(x+4,y+9,Ink); D(x-4,y+1,Steel);
                    B(x-4,y+7,2,3,Cream); B(x+2,y+7,2,3,Cream);
                    D(x-5,y+6,0x60506b); D(x+4,y+6,0x60506b);
                    B(x+5,y+8,1,2,0x7cdacb); D(x+5,y+10,Foam);
                }
                B(x-9,water,18,1,Deep);
                B(x-12+f,water,6,1,Foam); B(x+6-f,water,6,1,Foam);
                D(x-10,water-2,Wave); D(x+9,water-1,Foam);
            }
        }
    }
}
