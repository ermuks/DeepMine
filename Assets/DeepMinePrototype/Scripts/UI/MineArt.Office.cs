using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        // The furnishing, the room and a miner all use the same pitch. The two
        // sixteen-dot bleeds above and below are for pan/zoom, not stretched edges.
        internal const int OfficeDot = 8;
        internal const int OfficeBleed = 16 * OfficeDot;
        internal const int OfficeRows = 103 + 2 * 16;
        private static Texture2D office, ledger, doorstep;
        private static readonly Texture2D[] bays = new Texture2D[3];

        internal static Texture2D Office()
        {
            if (office == null) office = new Room(240).Draw(-1);
            return office;
        }

        internal static Texture2D OfficeBay(int id)
        {
            if (bays[id] == null) bays[id] = new Room(136).Draw(id);
            return bays[id];
        }

        internal static Texture2D OfficeView()
        {
            if (doorstep == null)
            {
                var sky = new Grid(20,22);
                Room.Sunset(sky,-21,0);
                doorstep = sky.Texture("Beyond the door");
            }
            return doorstep;
        }

        internal static Texture2D OfficeBook()
        {
            if (ledger != null) return ledger;
            var book = new Grid(14,17);
            // Each character is one dot. The cut corners, brass binding and
            // bookmark keep the silhouette readable at its actual size.
            const string key = "#tkvgbsywpR";
            int[] palette = { 0x1c1325,0x143540,0x226064,0x57afa3,0xffc956,0xa85b34,
                0x733341,0xf38932,0xfff5bc,0xe8b780,0xe54737 };
            string[] rows = {
                "..##########..", ".#ggkvvvgggb#.", "#gktkkkktkgpb#",
                "#tktkkkkktbwp#", "#ggtkktgtktwp#", "#tktktgwgtkwp#",
                "#tktkgwgygkwp#", "#gktgwwgyygwp#", "#tktkgyybgtwp#",
                "#tktktgygtkwp#", "#tktkktbtktwp#", "#ggtkkktkkgwp#",
                "#tktvvvvgggbp#", ".#bbbbRbbbbb#.", "##ss##R#####s#",
                "#gbyy#R#yyybgg", "######.#######" };
            for (int y=0;y<rows.Length;y++)
            for (int x=0;x<rows[y].Length;x++)
            {
                int color = key.IndexOf(rows[y][x]);
                if (color >= 0) book.Dot(x,y,palette[color]);
            }
            return ledger = book.Texture("Prospector's ledger");
        }

        // Original lobby composition, in whole dots from the top-left. The
        // walking floor starts at row 92 (216 in the bottom-up room coordinates).
        private sealed class Room
        {
            private const int Ink=0x1d1528, Plum=0x332037, Shade=0x4c2734,
                Oak=0x81402f, Cedar=0xad5330, Copper=0xe48442, Gold=0xffbd58,
                Cream=0xffedb3, Slate=0x2f3b4d, Teal=0x345765, Mint=0x68aca1;
            private readonly int width;
            private readonly Grid g;

            public Room(int width)
            {
                this.width = width;
                g = new Grid(width,OfficeRows);
            }

            public Texture2D Draw(int room)
            {
                bool main = room < 0;
                Structure(main);
                if (main)
                {
                    Window();
                    Sofa(6,68,false);
                    Cooler();
                    Desk();
                    Board();
                    Door();
                }
                else
                {
                    if (room == 0) LockerRoom();
                    if (room == 1) Canteen();
                    if (room == 2) Lounge();
                }
                return g.Texture(main ? "Hiring office" : "Break room " + room);
            }

            // Warm pools below the pendants, cooler violet in the corners.
            // Mortar is just one shade darker so the workers have priority.
            private void Structure(bool main)
            {
                int[] clay = { 0x553143,0x75404b,0x935350,0xae6653,0xc78059,0xdf975f,0xf6b96a,0xffd580 };
                int[] soot = { 0x211d32,0x2c273f,0x363046,0x46384d,0x594051,0x774957,0x995861,0xbf695d };
                for (int row=0;row<10;row++)
                for (int x=(row%2)*-7;x<width;x+=14)
                {
                    int y = 26+row*5;
                    bool cool = main && x+7>=152;
                    var palette = cool ? soot : clay;
                    int lamp = main ? (x<64 ? 31 : x<152 ? 115 : 192) : 66;
                    int dx = Mathf.Abs(x+7-lamp);
                    int distance = dx+Mathf.Abs(y-46)/2;
                    int tone = distance<17 ? 6 : distance<27 ? 5 : distance<44 ? 4 : 3;
                    if (y<36) tone-=2;
                    int tile = Mathf.Clamp(tone+(g.Roll(7)==1 ? 1 : 0),1,6);
                    g.Box(x,y,14,5,palette[tile-1]);
                    g.Box(x,y,13,4,palette[tile]);
                    g.Box(x+1,y,3+g.Roll(6),1,palette[tile+1]);
                }
                if (main) g.Box(149,30,4,44,0x472c39);
                g.Box(0,72,width,20,Ink);
                g.Box(0,73,width,2,Teal);
                g.Box(0,73,width,1,0x566773);
                for (int x=0;x<width;x+=6)
                {
                    g.Box(x,76,5,13,Slate);
                    g.Box(x,76,1,13,0x3e4c5b);
                }
                g.Box(0,90,width,1,0x384456);

                g.Box(0,0,width,30,Ink);
                for (int y=1;y<24;y+=6)
                {
                    g.Box(0,y,width,5,Shade);
                    g.Box(0,y,width,3,Plum);
                }
                g.Box(0,20,width,4,0x633039);
                g.Box(0,23,width,1,Oak);
                for(int x=11;x<width;x+=53)
                {
                    g.Line(x,0,x+5,17,Ink,8);
                    g.Line(x+1,0,x+6,17,Oak,6);
                    g.Line(x+2,0,x+7,17,Shade,5);
                    g.Box(x+6,20,6,4,Plum);
                    g.Dot(x+7,22,Copper);
                    g.Dot(x+10,22,Copper);
                }
                g.Box(0,26,width,4,0x732d32);
                g.Box(0,26,width,2,0xbd5833);
                g.Box(0,26,width,1,0xf59a4d);
                g.Box(0,29,width,2,Ink);
                for(int x=11;x<width;x+=37)
                {
                    g.Box(x,24,4,7,Ink);
                    g.Box(x+1,25,2,5,Oak);
                    g.Box(x+1,26,2,1,Gold);
                }
                if (main)
                {
                    Pendant(31,34,7);
                    Pendant(115,39,11);
                    Pendant(192,34,7);
                }
                else Pendant(66,36,9);
                // Post at the right-hand join of each bay masks the brick seam.
                g.Box(width-6,0,6,92,Ink);
                g.Box(width-5,0,4,92,Shade);
                g.Box(width-5,21,1,69,Oak);
                foreach (int y in new[]{ 24, 86 })
                {
                    g.Box(width-6,y,6,5,Ink);
                    g.Box(width-5,y+1,4,3,0x5e3c45);
                    g.Box(width-4,y+2,2,1,Copper);
                }

                // A low-contrast band of reflected lamplight across the
                // planks leaves the moving silhouettes easy to track.
                int[] wood = {0x462332,0x572c36,0x693437,0x753a38,0x86423a,0x964e3d};
                g.Box(0,92,width,OfficeRows-92,0x321c2b);
                for (int y=93;y<OfficeRows;y+=6)
                {
                    for(int x=0;x<width;x++)
                    {
                        int lamp = main ? (x<68 ? 31 : x<152 ? 115 : 192) : 66;
                        int dx = Mathf.Abs(x-lamp)+(y%7);
                        int tone = y<99 ? 1 : y<117 ? 2 : 1;
                        if (dx<28) tone++;
                        if (dx<15) tone++;
                        g.Box(x,y,1,5,wood[tone]);
                        g.Dot(x,y,wood[tone+1]);
                        g.Dot(x,y+4,wood[tone-1]);
                    }
                    for (int x=(y*3)%49-49;x<width;x+=49)
                    {
                        g.Box(x,y,1,5,0x462131);
                        g.Box(x+3+g.Roll(12),y+2,5+g.Roll(17),1,0x633038);
                        g.Dot(x+2,y+1,0x472634);
                    }
                }
            }

            private void Pendant(int x,int y,int r)
            {
                g.Box(x-1,14,3,y-14,Ink);
                g.Box(x,16,1,y-16,0x844338);
                g.Box(x-3,12,7,4,Ink);
                g.Box(x-2,13,5,2,Oak);
                g.Box(x-1,13,2,1,Copper);
                g.Box(x-2,y-6,5,4,Ink);
                g.Box(x-1,y-5,3,3,Cedar);
                int h = r/2;
                for (int k=0;k<h;k++)
                {
                    int w = r-(h-1-k)*2;
                    g.Box(x-w,y-h+k,2*w+1,1,Ink);
                    g.Box(x-w+1,y-h+k,2*w-1,1,Oak);
                    g.Box(x-w+2,y-h+k,w-1,1,Cedar);
                    g.Box(x-w+3,y-h+k,2,1,Copper);
                }
                g.Box(x-r,y,2*r+1,1,Ink);
                g.Box(x-r+1,y,2*r-1,1,Gold);
                g.Box(x-3,y+1,7,1,Copper);
                g.Box(x-2,y+2,5,1,Copper);
                g.Box(x-2,y+1,5,1,0xfff6c1);
                g.Box(x-1,y+2,3,1,Cream);
            }

            // A tiny echo of the title valley. The last half also serves as
            // the view through the open door.
            internal static void Sunset(Grid canvas,int x,int y)
            {
                for(int i=0;i<22;i++)
                    canvas.Box(x,y+i,42,1,i<4 ? 0x79517f : i<7 ? 0xb95f7c :
                        i<10 ? 0xe17a72 : i<13 ? 0xfa9968 : 0xffbc72);
                for (int dy=-4;dy<=4;dy++)
                {
                    int span = Mathf.Abs(dy)==4 ? 2 : Mathf.Abs(dy)==3 ? 3 : 4;
                    canvas.Box(x+8-span,y+10+dy,2*span+1,1,Cream);
                }
                canvas.Box(x+1,y+9,10,1,0xf89468);
                canvas.Box(x+13,y+7,6,1,0xffac75);
                canvas.Box(x+23,y+8,13,1,0xffad73);
                for (int i=0;i<42;i++)
                {
                    int a=Mathf.Min(18,12+Mathf.Min(Mathf.Abs(i-17),Mathf.Abs(i-36))/2);
                    int b=15+Mathf.Min(Mathf.Abs(i-3),Mathf.Abs(i-26))/3;
                    canvas.Box(x+i,y+a,1,22-a,0xb55e71);
                    canvas.Box(x+i,y+b,1,22-b,0x78496b);
                    canvas.Box(x+i,y+20-i%3,1,3,0x422c51);
                }
                const int frame=0x38213c;
                int p=x+26;
                canvas.Line(p-2,y+12,p-4,y+21,frame);
                canvas.Line(p+2,y+12,p+4,y+21,frame);
                canvas.Line(p-2,y+13,p+3,y+19,frame);
                canvas.Box(p-3,y+9,7,5,frame);
                canvas.Box(p-2,y+8,5,1,Shade);
                canvas.Box(p-4,y+13,9,1,Ink);
                canvas.Box(p-2,y+11,2,1,Gold);
                canvas.Dot(p+1,y+11,Gold);
                canvas.Box(p-1,y+4,1,4,Ink);
                canvas.Box(p,y+4,3,1,0xffb155);
                canvas.Box(p+1,y+5,3,1,0xea6743);
                canvas.Line(x,y+12,x+14,y+15,frame);
                canvas.Line(x+14,y+15,p-3,y+12,frame);
                canvas.Box(x+14,y+16,3,2,frame);
            }

            private void Window()
            {
                g.Box(9,38,46,27,Ink);
                g.Box(10,39,44,25,Shade);
                Sunset(g,11,41);
                foreach(int x in new[]{ 21,31,42 }) g.Box(x,41,1,22,Plum);
                g.Box(11,51,42,1,Plum);
                g.Box(8,63,48,3,Ink);
                g.Box(9,63,46,1,Copper);
                g.Box(9,64,46,1,Oak);
                g.Box(11,40,42,1,Oak);
                foreach(int x in new[]{22,40}) g.Box(x,39,1,4,Ink);
                g.Box(18,42,27,7,Ink);
                g.Box(19,43,25,5,Shade);
                g.Box(19,43,25,1,Cedar);
                g.Dot(19,45,Gold);
                g.Dot(43,45,Gold);
            }

            private void Sofa(int x,int y,bool green)
            {
                int back=green?0x254047:0x813036, leather=green?0x3c6858:0xb94a31;
                int light=green?0x66915f:0xe47734, trim=green?0xa6b963:0xffaf50;
                g.Box(x+2,y+23,50,2,0x2c1926);
                g.Box(x+1,y+12,51,11,Ink);
                g.Box(x+2,y+18,49,4,back);
                g.Box(x+5,y+19,43,1,leather);
                for (int n=0;n<2;n++)
                {
                    int left = x+6+n*21;
                    g.Box(left+1,y,19,19,Ink);
                    g.Box(left,y+1,21,18,Ink);
                    g.Box(left+1,y+1,19,12,back);
                    g.Box(left+2,y+1,17,10,leather);
                    g.Box(left+2,y+2,15,6,light);
                    g.Box(left+3,y+3,13,6,leather);
                    g.Box(left+1,y+12,19,1,Shade);
                    g.Box(left+3,y+1,15,2,light);
                    g.Box(left+4,y+1,6,1,trim);
                    g.Box(left+1,y+2,1,6,light);
                    g.Box(left+5,y+11,12,1,leather);
                    g.Box(left+1,y+14,19,4,leather);
                    g.Box(left+2,y+14,17,1,trim);
                    g.Box(left+1,y+15,19,1,light);
                    g.Box(left+5,y+8,2,1,back);
                    g.Box(left+14,y+8,2,1,back);
                    g.Dot(left+5,y+9,light);
                    g.Dot(left+14,y+9,light);
                    g.Box(left+2,y+17,17,1,back);
                }
                foreach (int a in new[]{x,x+47})
                {
                    g.Box(a,y+10,6,13,Ink);
                    g.Box(a+1,y+9,5,2,Ink);
                    g.Box(a+1,y+10,4,12,back);
                    g.Box(a+1,y+11,3,10,leather);
                    g.Box(a+1,y+11,1,9,light);
                    g.Box(a+1,y+10,4,1,trim);
                    g.Box(a+1,y+23,4,1,Shade);
                }
            }

            private void Cooler()
            {
                g.Box(63,91,15,2,Plum);
                g.Box(64,64,13,28,Ink);
                g.Box(65,65,11,26,0xaf7c6d);
                g.Box(65,65,10,25,0xe0ac88);
                g.Box(65,65,1,24,0xffdcaa);
                g.Box(65,65,10,1,Cream);
                g.Box(66,68,9,8,Shade);
                g.Box(67,69,7,6,0x996057);
                g.Box(66,77,9,1,Cream);
                g.Box(66,78,9,1,0xaf7c6d);
                g.Box(68,81,5,1,0xc3876b);
                g.Box(66,88,9,1,0xce8e72);
                g.Box(66,75,9,1,0x713d44);
                foreach(int x in new[]{67,72})
                {
                    g.Box(x,69,3,4,Ink);
                    g.Dot(x+1,73,Cream);
                    g.Box(x+1,69,1,3,x==67 ? 0xef5a3e : 0x579fcc);
                }
                g.Box(66,50,9,15,Ink);
                g.Box(64,51,13,12,Ink);
                g.Box(65,52,11,10,0x305675);
                g.Box(66,52,9,10,0x5496b8);
                g.Box(67,51,7,1,0x8cded9);
                g.Box(67,62,7,1,0x365978);
                foreach(int y in new[]{54,59})
                {
                    g.Box(65,y,11,1,0x376489);
                    g.Box(66,y-1,8,1,0x75c3d3);
                }
                g.Box(67,52,1,6,0x91e4de);
                g.Box(68,52,3,1,0xc3f7ea);
                g.Box(68,55,1,2,0xb9f0e6);
                g.Dot(68,59,0xb9f0e6);
                g.Dot(71,56,0xb9f0e6);
                g.Dot(66,61,0x305675);
                g.Dot(74,61,0x305675);
                g.Box(68,64,5,1,0x5496b8);
            }

            private void Desk()
            {
                // The chair sits behind the boss. Only the edge of the
                // backrest and its two studs peek around the character.
                g.Box(108,59,27,9,Ink);
                g.Box(109,58,25,10,Ink);
                g.Box(110,57,23,11,Ink);
                g.Box(110,58,23,10,0x833442);
                g.Box(109,60,25,8,0x662a3b);
                g.Box(111,60,21,8,0x4c2334);
                foreach(int x in new[]{109,133})
                {
                    g.Box(x,60,1,5,0x9c4142);
                    g.Dot(x,60,Gold);
                    g.Box(x-1,66,3,2,Shade);
                    g.Box(x-1,66,3,1,Cedar);
                }

                g.Box(80,92,75,3,0x462332);
                g.Box(82,92,72,2,0x311a25);
                g.Box(84,70,68,23,Ink);
                g.Box(85,72,66,19,Oak);
                for (int i=0;i<3;i++)
                {
                    int y=73+i*6;
                    g.Box(86,y,16,6,Shade);
                    g.Box(87,y,14,5,Cedar);
                    g.Box(87,y+1,14,4,Oak);
                    g.Box(91,y+1,6,3,Shade);
                    g.Box(92,y+1,4,2,Copper);
                    g.Box(92,y+1,4,1,Gold);
                }
                g.Box(103,73,26,17,Shade);
                g.Box(104,74,24,15,Cedar);
                g.Box(105,75,22,13,Shade);
                g.Box(106,76,21,12,Oak);
                // Deep recessed bevel with a few quiet grain streaks.
                g.Box(104,74,24,1,0xbf6233);
                g.Box(105,75,23,1,Ink);
                g.Box(106,76,21,2,0x602835);
                g.Box(106,76,1,11,0x602835);
                g.Box(108,78,17,8,0x8c3e2e);
                g.Box(110,80,9,1,Oak);
                g.Box(112,83,11,1,0x96462f);
                g.Box(116,84,5,1,0x96462f);
                g.Box(106,87,21,1,Cedar);
                g.Box(103,89,26,1,Shade);
                g.Box(130,73,20,17,Ink);
                g.Box(130,81,20,1,Cedar);
                Books(131,81,3);
                Books(131,90,3);
                // Spare helmet, brim and headlamp.
                g.Box(139,79,10,2,0x994127);
                g.Box(140,76,8,3,Copper);
                g.Box(141,75,6,2,Gold);
                g.Box(141,76,4,2,Gold);
                g.Box(142,75,2,1,Cream);
                g.Box(139,79,10,1,Gold);
                g.Box(145,76,3,3,Oak);
                g.Box(146,76,1,2,Cream);
                g.Box(139,84,10,6,Oak);
                g.Box(139,84,10,2,Cedar);
                g.Box(139,84,10,1,Copper);
                g.Box(143,85,2,3,Shade);
                g.Box(143,85,2,1,Gold);
                g.Box(85,91,66,1,0x5a2830);
                g.Box(85,90,66,1,0x98452f);
                foreach (int x in new[]{84,150})
                {
                    g.Box(x,72,2,19,Shade);
                    g.Box(x,74,1,14,0x9b4d32);
                    g.Box(x,90,3,3,Ink);
                    g.Box(x,90,3,1,Cedar);
                }
                g.Box(83,69,70,3,Ink);
                g.Box(84,68,68,3,Ink);
                g.Box(85,68,66,1,Oak);
                g.Box(84,69,68,1,Copper);
                g.Box(84,70,68,1,Oak);
                g.Box(87,69,17,1,Gold);
                g.Box(111,69,12,1,0xf19641);
                g.Box(116,69,4,1,Gold);
                g.Box(85,72,66,1,Shade);
                // Notebook and banker's lamp.
                g.Box(95,65,11,3,Ink);
                g.Box(95,65,10,1,Cedar);
                g.Box(97,66,8,1,Cream);
                g.Dot(99,67,0xe95337);
                g.Box(86,66,8,2,Ink);
                g.Box(87,66,6,1,Copper);
                g.Box(88,59,3,7,Ink);
                g.Box(89,59,1,7,Copper);
                g.Box(89,58,5,2,Ink);
                g.Box(91,57,9,4,Ink);
                g.Box(92,56,7,1,Ink);
                g.Box(92,57,7,3,0x377457);
                g.Box(93,57,5,1,0x93bd69);
                g.Box(91,59,9,1,0x53a261);
                g.Box(93,61,5,1,Gold);
                g.Box(94,61,3,1,Cream);
                g.Box(99,61,1,3,Copper);
                g.Dot(99,63,Gold);
            }

            private void Books(int x,int bottom,int count)
            {
                for(int i=0;i<count;i++)
                {
                    int h=5+(i*2)%3;
                    int color=i%3==0 ? Teal : i%3==1 ? Cedar : 0x8b3540;
                    g.Box(x+2*i,bottom-h,2,h,color);
                    g.Box(x+2*i+1,bottom-h,1,h,Shade);
                    g.Dot(x+2*i,bottom-h+1,Gold);
                    g.Dot(x+2*i,bottom-2,Copper);
                }
            }

            private void Board()
            {
                g.Box(159,46,48,36,Plum);
                g.Box(158,44,48,36,Ink);
                g.Box(159,45,46,34,Oak);
                g.Box(159,45,45,1,Copper);
                g.Box(159,46,1,32,Cedar);
                g.Box(160,46,44,32,Shade);
                g.Box(161,47,42,30,0x854030);
                g.Box(162,48,41,29,0xa75937);
                g.Box(164,50,37,25,0xb9663f);
                Page(166,49,0xdc4434);
                Page(193,50,0x4cafa9);
                Page(178,55,0x5abdb4);
                Page(163,63,0xe94b37);
                Page(192,64,0x57929b);
                // The nameplate text itself lives in the localised UI layer.
                g.Box(172,71,20,7,Ink);
                g.Box(173,72,18,5,Shade);
                g.Box(173,72,18,1,Cedar);
                g.Dot(173,74,Gold);
                g.Dot(190,74,Gold);
            }

            private void Page(int x,int y,int tack)
            {
                g.Box(x+1,y+1,10,12,Oak);
                g.Box(x,y,10,12,0xf8c886);
                g.Box(x,y,10,1,0xffe5ad);
                g.Box(x,y,1,11,0xffe5ad);
                g.Box(x+6,y+2,2,2,0x954739);
                g.Box(x+5,y+4,4,1,0x954739);
                g.Box(x+1,y+3,3,1,0xbc7755);
                g.Box(x+1,y+6,8,1,0xbb7146);
                g.Box(x+1,y+8,6,1,0xca8154);
                g.Box(x+1,y+10,4,1,0xd1935e);
                g.Box(x+4,y-2,3,3,Shade);
                g.Box(x+4,y-2,2,2,tack);
                g.Dot(x+4,y-2,Cream);
                g.Box(x+8,y+10,2,2,0xffeaad);
                g.Dot(x+9,y+11,Oak);
            }

            private void Door()
            {
                g.Box(210,44,26,48,Ink);
                g.Box(211,45,24,47,Teal);
                g.Box(211,45,23,1,Mint);
                g.Box(212,46,22,46,Ink);
                g.Box(213,47,20,45,Teal);
                g.Box(213,47,1,44,0x49777c);
                g.Box(213,47,20,1,0x49777c);
                g.Box(232,48,1,43,Slate);
                g.Box(213,91,20,1,0x89998a);
                g.Box(218,50,10,16,Ink);
                g.Box(219,51,8,14,0x7c435b);
                g.Box(220,52,6,12,0xda7460);
                for (int i=0;i<6;i++)
                {
                    g.Box(220+i,58-i,1,2,0xffc873);
                    g.Dot(220+i,62-i,0xfaaa61);
                }
                g.Box(218,65,10,1,0x568785);
                // Arrow enamel is on the leaf, so it swings out with the door.
                g.Box(217,68,12,8,Ink);
                g.Box(218,69,10,6,Slate);
                g.Box(219,71,7,2,Gold);
                for (int i=0;i<3;i++) g.Box(223+i,69+i,2,6-2*i,Gold);
                g.Dot(226,71,Cream);
                g.Dot(226,72,Cream);
                g.Box(214,68,3,4,Ink);
                g.Box(214,69,3,2,Copper);
                g.Box(215,68,1,3,Gold);
                g.Dot(215,69,Cream);
                g.Box(215,78,16,11,Slate);
                g.Box(216,79,14,9,Teal);
                g.Box(216,88,14,1,0x568785);
                foreach(int y in new[]{52,84}) g.Box(232,y,2,4,Oak);
            }

            private void Shelf(int x,int y,int w)
            {
                g.Box(x+1,y+1,w,3,Shade);
                g.Box(x,y,w,3,Ink);
                g.Box(x+1,y,w-2,2,Cedar);
                g.Box(x+1,y,w-2,1,Copper);
                foreach (int xx in new[]{x+3,x+w-6})
                {
                    g.Box(xx,y+3,3,4,Shade);
                    g.Dot(xx+1,y+4,Gold);
                }
            }

            private void Plant(int x,int y)
            {
                for (int i=-2;i<=2;i++)
                {
                    int h=13-Mathf.Abs(i)*2;
                    g.Line(x,y-6,x+i*4,y-6-h,0x335443,2);
                    g.Line(x,y-6,x+i*4,y-6-h,0x7e9c49);
                    for(int k=1;k<4;k++)
                    {
                        int px=x+i*k;
                        int py=y-6-h*k/4;
                        g.Line(px,py,px-3,py-2,0x5c803d,2);
                        g.Line(px,py,px+3,py-2,0x91ad4a);
                    }
                }
                g.Box(x-4,y-7,9,7,Ink);
                g.Box(x-3,y-6,7,5,Oak);
                g.Box(x-3,y-6,4,4,Cedar);
                g.Box(x-5,y-8,11,3,Shade);
                g.Box(x-5,y-8,11,1,Copper);
            }

            private void Mug(int x, int y)
            {
                g.Box(x+3,y+1,5,3,Shade);
                g.Box(x+3,y+2,4,1,0xc6895e);
                g.Box(x,y,6,4,Shade);
                g.Box(x+1,y+4,4,1,Shade);
                g.Box(x+1,y,4,4,0xe3a673);
                g.Box(x+1,y,3,3,Cream);
                g.Box(x+1,y,4,1,Gold);
            }

            private void LockerRoom()
            {
                g.Box(6,59,30,33,Ink);
                g.Box(7,59,28,1,Mint);
                for (int i=0;i<3;i++)
                {
                    int x=7+9*i;
                    g.Box(x,60,9,30,Slate);
                    g.Box(x+1,61,7,28,Teal);
                    g.Box(x+1,61,1,28,0x47747b);
                    for(int j=0;j<3;j++) g.Box(x+2,63+2*j,5,1,Slate);
                    g.Box(x+2,75,2,3,Ink);
                    g.Box(x+2,75,1,2,Copper);
                }
                Shelf(42,51,36);
                for(int i=0;i<3;i++)
                {
                    int x=45+i*11;
                    g.Dot(x+4,52,Gold);
                    g.Line(x+4,53,x,61,Shade);
                    g.Line(x+4,53,x+8,61,Shade);
                    if(i==1)
                    {
                        g.Box(x,57,10,15,Shade);
                        g.Box(x+1,57,8,14,Cedar);
                        g.Box(x+1,59,6,11,0xde612b);
                        g.Box(x+1,66,8,2,Gold);
                        g.Box(x+4,57,1,15,Oak);
                    }
                    else
                    {
                        g.Box(x-1,60,11,8,Shade);
                        g.Box(x,60,9,7,i==0 ? Oak : Teal);
                        g.Box(x,61,9,2,i==0 ? Cedar : Mint);
                        g.Box(x+4,62,2,3,Gold);
                    }
                }
                g.Box(44,78,49,14,Ink);
                g.Box(45,79,47,12,Oak);
                g.Box(47,81,43,9,Plum);
                g.Box(68,81,2,9,Oak);
                for(int i=0;i<3;i++)
                {
                    int x=45+i*16;
                    g.Box(x,74,15,5,Shade);
                    g.Box(x+1,74,13,4,Cedar);
                    g.Box(x+2,74,11,1,Copper);
                }
                foreach (int x in new[]{51,59,74,81})
                {
                    g.Box(x,83,4,6,Oak);
                    g.Box(x,87,6,2,Cedar);
                    g.Box(x,83,4,1,Copper);
                }
                Shelf(94,58,25);
                g.Box(97,48,6,10,Shade);
                g.Box(98,48,4,9,0xad343c);
                g.Box(98,48,4,2,Cream);
                g.Box(98,51,1,5,0xe9773e);
                Mug(106,53);
                Plant(109,92);
            }

            private void Canteen()
            {
                g.Box(10,56,22,36,Ink);
                g.Box(11,55,20,3,Ink);
                g.Box(11,57,20,33,Teal);
                g.Box(12,56,18,32,0x598079);
                g.Box(12,56,17,1,Mint);
                g.Box(11,70,20,1,Ink);
                foreach(int y in new[]{65,72})
                {
                    g.Box(13,y,9,3,Slate);
                    g.Box(14,y,7,1,Gold);
                    g.Box(14,y+1,7,1,Copper);
                }
                g.Box(27,59,2,8,Mint);
                g.Box(16,60,3,3,Cedar);
                g.Box(23,61,3,3,Gold);
                g.Box(22,76,5,7,Cream);
                g.Box(23,78,3,1,Copper);
                g.Box(23,80,2,1,Copper);
                g.Dot(24,76,Cedar);
                g.Box(36,77,72,15,Ink);
                for (int x=37;x<108;x+=18)
                {
                    g.Box(x,78,16,13,Oak);
                    g.Box(x+1,79,14,10,Cedar);
                    g.Box(x+3,80,10,8,Oak);
                    g.Box(x+11,82,3,2,Gold);
                }
                Shelf(34,75,76);
                g.Box(44,59,14,16,Ink);
                g.Box(45,60,12,6,Cedar);
                g.Box(46,60,10,2,Copper);
                g.Box(47,62,3,3,Cream);
                g.Dot(48,63,Shade);
                g.Dot(55,63,Gold);
                g.Dot(53,63,Gold);
                g.Box(48,66,6,1,Oak);
                g.Box(50,67,2,2,Copper);
                Mug(47,69);
                g.Box(45,73,12,2,Cedar);
                g.Box(46,73,5,1,Gold);
                g.Box(46,66,1,7,Oak);
                g.Box(63,67,6,8,Oak);
                g.Box(63,67,6,2,Cream);
                Mug(73,70);
                g.Box(84,72,15,3,Ink);
                g.Box(85,67,13,6,Shade);
                g.Box(86,68,11,4,Cedar);
                g.Box(87,68,3,3,Copper);
                g.Box(86,65,11,2,Copper);
                g.Box(84,66,15,1,Gold);
                g.Box(83,68,3,1,Ink);
                g.Box(97,68,3,1,Ink);
                g.Box(90,64,3,2,Shade);
                g.Box(86,73,7,1,Oak);
                g.Dot(96,73,Gold);
                g.Box(101,76,6,9,Cream);
                g.Box(101,82,6,1,Cedar);
                g.Box(102,76,1,9,0xe3a673);
                Shelf(82,51,36);
                foreach(int x in new[]{85,96,107})
                {
                    int c=x==85?Cedar:x==96?Gold:Teal;
                    g.Box(x,46,8,3,c);
                    g.Box(x+1,49,6,2,c);
                    g.Box(x,46,8,1,Cream);
                }
                Plant(119,92);
            }

            private void Lounge()
            {
                Sofa(37,68,true);
                g.Box(42,70,8,18,Cedar);
                g.Box(43,70,5,18,0xa63b32);
                foreach(int y in new[]{76,78,85}) g.Box(42,y,8,1,Gold);
                Shelf(42,58,49);
                Books(56,58,5);
                g.Box(67,56,9,2,Oak);
                g.Box(68,56,7,1,0xe19957);
                g.Box(67,54,8,2,Teal);
                g.Box(68,54,6,1,0xb97c55);
                Plant(48,58);
                // Trailing vine balances the heavier left planter.
                g.Box(80,53,7,5,Slate);
                g.Box(79,52,9,2,Mint);
                g.Box(80,49,7,3,0x5e8c44);
                g.Box(82,47,3,3,0x8eab56);
                g.Box(86,50,4,3,0x789542);
                g.Line(89,52,91,61,0x36573e);
                foreach (int n in new[]{0,1,2,3})
                {
                    int x=88+n/2+(n%2)*2, y=52+3*n;
                    g.Box(x,y,2,3,0x527336);
                    g.Box(x,y,2,1,0x9dae51);
                }
                Plant(19,92);
                g.Box(97,80,28,12,Ink);
                g.Box(99,81,24,10,Oak);
                g.Box(101,82,20,8,Plum);
                Books(106,90,5);
                g.Box(96,79,30,2,Copper);
                // A red valve radio with a single angled aerial.
                g.Line(104,69,115,64,Ink);
                g.Box(101,69,17,10,Ink);
                g.Box(102,70,15,8,0xb24031);
                g.Box(102,70,15,1,Copper);
                g.Box(113,72,3,3,Gold);
                g.Dot(114,73,Shade);
                g.Dot(115,72,Cream);
                for(int y=72;y<78;y+=2) g.Box(103,y,8,1,Shade);
                g.Box(97,44,25,18,Shade);
                for(int i=0;i<15;i++)
                    g.Box(98,45+i,23,1,i<5?0x95607a:i<9?0xf38456:Gold);
                g.Box(113,50,4,4,Cream);
                g.Box(112,51,6,2,Cream);
                for(int i=0;i<23;i++)
                {
                    int a=Mathf.Min(6,Mathf.Abs(i-7));
                    g.Box(98+i,51+a,1,9-a,Oak);
                    int b=Mathf.Min(4,Mathf.Abs(i-17));
                    g.Box(98+i,55+b,1,5-b,Cedar);
                }
                g.Box(98,60,23,1,Copper);
                // Round wall clock.
                for (int y=-9;y<=9;y++)
                {
                    int half=Mathf.FloorToInt(Mathf.Sqrt(85-y*y));
                    g.Box(21-half,51+y,2*half+1,1,Plum);
                    g.Box(22-half,51+y,2*half-1,1,y<0 ? Copper : Oak);
                    if (half>=6) g.Box(23-half,51+y,2*half-3,1,0xf8c788);
                }
                foreach (int delta in new[]{-6,6})
                {
                    g.Dot(21+delta,51,Oak);
                    g.Dot(21,51+delta,Oak);
                }
                g.Box(17,44,7,1,Cream);
                g.Box(19,58,6,1,0xbc6d41);
                g.Line(21,51,17,48,Ink);
                g.Line(21,51,24,46,Ink);
                g.Dot(21,51,Cedar);
            }
        }
    }
}
