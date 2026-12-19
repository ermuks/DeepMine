using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static readonly Sprite[] carts = new Sprite[8];
        private static readonly Sprite[] workshopGoods = new Sprite[3];
        private static Sprite workshopBench;

        // The field and workbench use the very same drawing. The coupling
        // points to the right, with the wheels on the bottom edge.
        internal static Sprite HaulCart(int rank, bool loaded)
        {
            rank = Mathf.Clamp(rank, 0, 3);
            int index = rank * 2 + (loaded ? 1 : 0);
            if (carts[index] != null) return carts[index];
            const int dark = 0x181324, brass = 0xf9ab39, light = 0xffedaa;
            int trim = rank >= 3 ? 0x70eee0 : rank == 2 ? 0xffcd57 : 0xbac3cd;
            int side = rank >= 3 ? 0x29727d : rank == 2 ? 0x99452b : 0x58627a;
            var g = new Grid(34,25);
            if (loaded)
            {
                void Rock(int x, int y, int top, int face, int shadow)
                {
                    g.Box(x+1,y,5,8,dark);
                    g.Box(x,y+2,7,6,dark);
                    g.Box(x+1,y+2,5,6,shadow);
                    g.Box(x+1,y+2,4,3,face);
                    g.Box(x+2,y+1,3,2,top);
                    g.Dot(x+2,y+3,light);
                }
                Rock(5,4,0xffd375,0xe28436,0x854532);
                Rock(10,2,0xffefa0,0xffb32a,0xc66525);
                Rock(16,0,0xacf4ed,0x6bc7db,0x357199);
                Rock(21,4,0xffec99,0xe28436,0x854532);
                Rock(13,5,0xffefa0,0xffbe20,0xd2601e);
            }
            g.Box(2,16,32,4,dark);
            g.Box(3,17,30,1,0x9b6b5c);
            g.Box(31,15,3,6,dark);
            g.Box(32,16,1,4,brass);
            g.Box(2,18,27,3,dark);
            g.Box(4,19,23,1,0x794439);
            for (int y = 7; y <= 17; y++)
            {
                int cut = (y-7)/3;
                g.Box(2+cut, y, 27-2*cut, 1, dark);
                g.Box(3+cut, y, 25-2*cut, 1, y>=16 ? 0x392734 : side);
                g.Box(4+cut, y, 2, 1, y>=16 ? 0x5c3937 : trim);
                g.Box(24-cut, y, 3, 1, y>=16 ? 0x271d30 : 0x3b3249);
            }
            g.Box(1,7,29,4,dark);
            g.Box(2,8,27,1,trim);
            g.Box(2,9,27,1,0xb96d38);
            g.Box(3,8,7,1,light);
            g.Box(12,8,1,1,light);
            if (rank >= 2)
            {
                g.Box(5,6,2,13,dark);
                g.Box(24,6,2,13,dark);
                foreach (int x in new[]{5,24})
                {
                    g.Box(x,7,2,10,0xd87d2b);
                    g.Box(x,7,1,8,brass);
                    g.Box(x,8,2,1,light);
                    g.Dot(x,12,dark);
                    g.Dot(x,16,dark);
                }
            }
            for (int y = -4; y <= 4; y++)
            {
                int r = 4 - Mathf.Abs(y);
                g.Box(15-r,13+y,2*r+1,1,dark);
                if (r>0) g.Box(16-r,13+y,2*r-1,1,y<0?light:y==0?brass:0xbc622d);
            }
            if (rank>=3)
            {
                g.Box(27,11,4,5,dark);
                g.Box(28,12,2,3,brass);
                g.Box(29,12,1,2,light);
            }
            foreach (int x in new[]{8,22})
            {
                g.Box(x-3,18,7,7,dark);
                g.Box(x-4,19,9,5,dark);
                g.Box(x-2,17,5,1,dark);
                g.Box(x-2,18,5,6,0x48394e);
                g.Box(x-3,19,7,4,0x48394e);
                g.Box(x-2,18,5,1,trim);
                g.Box(x-3,19,1,3,0x7f8090);
                g.Box(x-2,20,5,2,dark);
                g.Box(x-1,19,3,4,dark);
                g.Box(x-1,20,3,2,rank>=2 ? brass : 0x8f898d);
                g.Dot(x-1,20,light);
            }
            return carts[index] = g.Sprite("Haul cart "+index,0);
        }

        // A lit repair bay. The rail sits flush under the cart, at row 38.
        internal static Sprite WorkshopBench()
        {
            if (workshopBench != null) return workshopBench;
            var g = new Grid(84,48);
            const int ink=0x1b1323;
            g.Box(0,0,84,48,ink);
            for (int y=0;y<37;y+=5)
            for (int x=(y%2==0 ? -6 : 0);x<84;x+=12)
            {
                int d = Mathf.Abs(x+6-42) + Mathf.Abs(y-18);
                int tone = d<20 ? 0x9c543b : d<28 ? 0x7d3d35 : d<37 ? 0x5d3035 : 0x392335;
                g.Box(x,y,11,4,tone);
                g.Box(x+2,y,7,1,d<28 ? 0xab5e40 : 0x653239);
            }
            foreach(int x in new[]{3,76})
            {
                g.Box(x,0,5,38,ink);
                g.Box(x+1,0,2,38,0x572734);
                g.Box(x+1,0,1,38,0x8b4131);
                g.Box(x-1,20,7,4,ink);
                g.Box(x,21,5,2,0x56313c);
                g.Dot(x+1,21,0xcc7441);
                g.Dot(x+3,21,0xcc7441);
            }
            g.Box(0,2,84,5,ink);
            g.Box(0,3,84,2,0x9c502e);
            g.Box(0,3,84,1,0xe59045);
            foreach(int x in new[]{18,42,66})
            {
                int y = x==42?6:11;
                g.Box(x-1,0,3,y+3,ink);
                g.Box(x,1,1,y,0xaa6342);
                g.Box(x-3,y,7,3,ink);
                g.Box(x-2,y+1,5,2,0xae5635);
                g.Box(x-5,y+2,11,2,ink);
                g.Box(x-4,y+2,9,1,0xd87b32);
                g.Box(x-3,y+4,7,1,0xffb532);
                g.Box(x-2,y+4,5,2,0xffeb8c);
                g.Box(x-1,y+4,3,1,0xfffee5);
            }
            for (int x=0;x<84;x+=7) g.Box(x,38,4,10,0x422736);
            g.Box(0,38,84,1,0xffcb72);
            g.Box(0,39,84,2,0x9a4e34);
            g.Box(0,42,84,4,0x633439);
            g.Box(0,42,84,1,0xa75631);
            for(int x=2;x<84;x+=13) g.Box(x,43,2,2,ink);
            // Crates and copper stock on either side of the platform.
            foreach(int x in new[]{8,63})
            {
                g.Box(x,29,13,9,ink);
                g.Box(x+1,30,11,6,0x7f3c2f);
                g.Box(x+1,30,11,1,0xe78d4b);
                for (int y=0;y<5;y++) g.Box(x+2+y*2,31+y,2,1,0xb45b37);
                g.Box(x+2,26,8,3,ink);
                g.Box(x+3,27,6,1,0xca703f);
            }
            return workshopBench = g.Sprite("Repair bay",0);
        }

        internal static Sprite WorkshopGood(int id)
        {
            if (workshopGoods[id]!=null) return workshopGoods[id];
            var g = new Grid(16,16);
            const int ink=0x150f20;
            if (id==2)
            {
                for (int y=-7;y<=7;y++)
                {
                    int r = Mathf.Min(5,7-Mathf.Abs(y));
                    g.Box(8-r,8+y,2*r+1,1,ink);
                    if(r>0) g.Box(9-r,8+y,2*r-1,1,y<0?0x93f6ec:0x2f8eb6);
                    if(r>1) g.Box(9-r,8+y,r,1,y<0?0x4cbed3:0x3d66af);
                }
                g.Box(9,5,2,3,0xffffff);
            }
            else
            {
                for(int i=0;i<2;i++)
                {
                    int x=1+i*2, y=7-i*4;
                    g.Box(x,y,12,7,ink);
                    g.Box(x+1,y-1,10,7,ink);
                    g.Box(x+1,y+1,10,4,id==0?0x63758c:0xbb532f);
                    g.Box(x+1,y+1,3,4,id==0?0xa4bdc9:0xe98849);
                    g.Box(x+2,y,8,2,id==0?0xdce1d8:0xffc768);
                    g.Dot(x+2,y,0xfffff0);
                }
            }
            return workshopGoods[id]=g.Sprite("Workshop stock "+id,0);
        }
    }
}
