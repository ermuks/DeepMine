using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static Sprite terminal, shaleChip;

        private static Sprite ShaleChip()
        {
            if (shaleChip != null) return shaleChip;
            var g = new Grid(16, 16);
            for (int layer=0; layer<3; ++layer)
            {
                int x = 1+layer, y = 10-3*layer, width = 14-2*layer;
                g.Box(x,y,width,4,0x140f22);
                g.Box(x+1,y-1,width-2,5,0x140f22);
                g.Box(x+1,y,width-2,3,0x535471);
                g.Box(x+2,y,width-4,1,0xa38a92);
                g.Box(x+1,y+2,width-2,1,0x353149);
            }
            g.Box(7,8,6,1,0xef9639);
            g.Box(5,9,3,1,0xffcd65);
            g.Box(4,10,2,1,0xef9639);
            return shaleChip = g.Sprite("Oil shale",0);
        }

        // The room uses eight logical units per dot. The vent and brass feet
        // sit on the same grid as the drawer handles and the book beside it.
        internal static Sprite MarketTerminal()
        {
            if (terminal != null) return terminal;
            const int edge = 0x161422, iron = 0x4f4254, lip = 0xb68161;
            var g = new Grid(24, 20);
            g.Box(1, 0, 22, 19, edge);
            g.Box(0, 1, 24, 17, edge);
            g.Box(1, 18, 22, 2, edge);
            g.Box(2, 1, 20, 16, lip);
            g.Box(1, 2, 22, 15, lip);
            g.Box(1, 3, 22, 14, iron);
            g.Box(2, 2, 20, 14, edge);
            g.Box(3, 3, 18, 11, 0x0c2933);
            g.Box(2, 4, 20, 9, 0x0c2933);
            for (int i = 5; i <= 9; i += 2) g.Box(3, i, 18, 1, 0x153944);
            g.Box(2, 1, 5, 1, 0xffce84);
            g.Box(2, 17, 20, 2, 0x392831);
            g.Box(2, 18, 20, 1, lip);
            g.Box(4, 18, 16, 1, 0x71402f);
            for (int i = 3; i < 10; i += 2) g.Dot(i, 16, edge);
            g.Box(18, 16, 2, 1, 0x83e9b0);
            g.Box(3, 6, 5, 3, 0xff9c36);
            g.Box(4, 5, 3, 5, 0xffdd6c);
            g.Box(4, 6, 2, 2, 0xfff3cf);
            g.Dot(6, 8, 0xd27335);
            int[] line = { 9, 8, 7, 6, 7, 8, 7, 6, 5, 4, 4 };
            for (int i = 0; i < line.Length; ++i) g.Dot(9 + i, line[i], 0x7bf5c7);
            g.Box(17, 4, 3, 1, 0x7bf5c7);
            g.Box(19, 4, 1, 3, 0x7bf5c7);
            return terminal = g.Sprite("Desk ore exchange", 0);
        }
    }
}
