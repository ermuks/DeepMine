using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static readonly Sprite[,] tools = new Sprite[2,3];

        // Match the haul cart's native 34 by 25 canvas. Each slot draws a
        // tool at exactly three dots per texel, including the brass fittings.
        internal static Sprite StaffTool(StaffGear gear, int rank)
        {
            rank = Mathf.Clamp(rank,1,3);
            if (gear == StaffGear.Cart) return HaulCart(rank,true);
            int key = gear == StaffGear.Pick ? 0 : 1;
            if (tools[key,rank-1] != null) return tools[key,rank-1];
            var g = new Grid(34,25);
            const int ink=0x181324, cream=0xfff1ba, copper=0xbb5826, brass=0xffaf34;
            int edge = rank == 3 ? 0x72f6e3 : rank == 2 ? 0xffcf59 : 0xc6d8e4;
            int shade = rank == 3 ? 0x267583 : rank == 2 ? 0xbc6925 : 0x516589;
            if (gear == StaffGear.Pick)
            {
                g.Line(5,20,23,2,ink,5);
                g.Line(6,21,24,3,0x803938,3);
                g.Line(6,21,24,3,brass,2);
                for (int x=6;x<=11;x++)
                {
                    g.Line(x,27-x,x+2,29-x,x%3==0?ink:shade);
                    if (x%3!=0) g.Dot(x,27-x,edge);
                }
                // Stepped steel bevel on a curved pick, with a banded socket.
                g.Box(8,2,13,4,ink);
                g.Box(11,1,8,1,ink);
                g.Box(14,3,9,5,ink);
                g.Box(19,5,7,6,ink);
                g.Box(22,9,6,6,ink);
                g.Box(24,13,5,5,ink);
                g.Box(26,17,3,4,ink);
                g.Box(11,3,9,2,edge);
                g.Box(13,2,5,1,0xffffff);
                g.Box(15,5,5,2,shade);
                g.Line(19,4,24,9,edge,3);
                g.Line(21,9,25,13,shade,2);
                g.Box(26,11,1,4,edge);
                g.Box(25,14,3,3,shade);
                g.Box(27,14,1,5,edge);
                g.Box(17,8,7,4,ink);
                g.Box(19,7,3,6,ink);
                g.Box(18,9,5,2,copper);
                g.Box(20,8,1,4,brass);
                g.Box(19,9,3,1,brass);
                g.Dot(20,9,cream);
                if(rank>=2)
                {
                    // Reinforced counterweight and a second bevel along the spine.
                    g.Box(6,1,6,8,ink);
                    g.Box(7,2,4,6,shade);
                    g.Box(7,2,2,5,edge);
                    g.Box(7,2,4,1,cream);
                    g.Line(13,5,18,5,edge,2);
                    g.Line(15,13,17,15,ink,2);
                    g.Line(16,12,18,14,brass,2);
                    g.Dot(16,12,cream);
                }
                if(rank==3)
                {
                    // Twin teeth and a bright crystal set into the socket.
                    g.Line(21,12,24,19,ink,3);
                    g.Line(22,12,25,19,edge);
                    g.Line(7,7,4,13,ink,3);
                    g.Line(8,7,5,13,edge);
                    g.Box(18,8,5,4,ink);
                    g.Box(19,8,3,4,shade);
                    g.Box(18,9,5,2,edge);
                    g.Box(20,8,1,3,0xffffff);
                }
            }
            else
            {
                // A caged survey lamp with a cut crystal at the centre.
                g.Box(13,0,8,3,ink);
                g.Box(11,2,4,6,ink);
                g.Box(19,2,4,6,ink);
                g.Box(14,1,6,1,edge);
                g.Box(12,3,1,3,shade);
                g.Box(21,3,1,3,shade);
                g.Box(10,5,14,18,ink);
                g.Box(8,7,18,4,ink);
                g.Box(9,10,16,10,ink);
                g.Box(8,20,18,4,ink);
                g.Box(11,6,12,3,copper);
                g.Box(13,6,7,1,cream);
                g.Box(9,8,16,1,brass);
                g.Box(10,10,14,9,0x135878);
                g.Box(13,11,8,7,0x2baec0);
                for (int y=-4;y<=4;y++)
                {
                    int r = 4-Mathf.Abs(y);
                    g.Box(16-r,14+y,2+2*r,1,y<0 ? 0x8efdf0 : 0x4ee2e8);
                    if (r>=2) g.Box(16,14+y,2,1,0xf4feff);
                }
                foreach (int x in new[]{10,22})
                {
                    g.Box(x,10,2,9,shade);
                    g.Box(x,10,1,7,edge);
                    g.Dot(x,10,cream);
                }
                g.Box(10,20,14,2,copper);
                g.Box(9,21,16,1,brass);
                g.Box(13,20,6,3,ink);
                g.Box(14,20,4,2,edge);
                if(rank>=2)
                {
                    foreach(int x in new[]{5,24})
                    {
                        g.Box(x,7,5,15,ink);
                        g.Box(x+1,8,3,13,shade);
                        g.Box(x+1,9,2,10,edge);
                        g.Box(x+1,9,2,2,cream);
                        g.Box(x+1,18,3,2,brass);
                    }
                    g.Box(12,4,10,1,edge);
                }
                if(rank==3)
                {
                    foreach(int x in new[]{4,23})
                    {
                        g.Box(x,4,7,5,ink);
                        g.Box(x+1,5,5,3,brass);
                        g.Box(x+1,5,3,2,cream);
                        g.Box(x+2,11,3,6,0x51eaff);
                        g.Box(x+2,11,2,2,0xffffff);
                    }
                    g.Box(1,13,3,1,edge);
                    g.Box(30,13,3,1,edge);
                    g.Box(13,21,8,1,edge);
                }
            }
            if (rank==3)
            {
                g.Box(4,5,5,1,edge);
                g.Box(6,3,1,5,edge);
                g.Dot(6,5,0xffffff);
                g.Dot(29,7,cream);
            }
            return tools[key,rank-1] = g.Sprite(gear+" "+rank,0);
        }

        // The field pick has a different grip and orientation from its menu
        // illustration. Keep its last cutting pixel on the rig's solved tip.
        internal static Sprite FieldPick(int rank)
        {
            const int ink=0x282038, copper=0xad5230, brass=0xffb139, white=0xfff5c9;
            int edge=rank==3 ? 0x75fff2 : rank==2 ? 0xffdc67 : 0xb8d5e9;
            int shadow=rank==3 ? 0x257482 : rank==2 ? 0xbe6723 : 0x556c96;
            var grid=new Grid(18,16);
            // Coordinates relative to the hand. A single dark rim, as on the rig.
            void Line(int x,int y,int count,int colour)
            {
                grid.Box(5+x,11-y,count,1,colour);
            }
            void Row(int x,int y,int count)
            {
                Line(x-1,y,count+2,ink);
                Line(x,y+1,count,ink);
                Line(x,y-1,count,ink);
            }
            for(int i=-2;i<=5;i++) Row(i,i,2);
            Row(2,7,4); Row(3,6,5); Row(4,5,5); Row(5,4,4);
            Row(7,3,3); Row(8,2,2); Row(9,1,1);
            if(rank>=2) { Row(1,7,3); Row(1,6,2); Row(4,8,2); }
            if(rank==3) { Row(1,5,1); Row(0,4,1); Row(6,3,1); Row(7,2,1); }
            for(int i=-2;i<=5;i++)
            {
                Line(i,i,2,copper);
                Line(i,i,1,i<0 ? edge : brass);
            }
            Line(2,7,4,edge); Line(3,6,5,shadow); Line(4,5,5,shadow);
            Line(5,4,4,shadow); Line(7,3,3,shadow); Line(8,2,2,shadow);
            Line(2,7,2,white); Line(6,6,2,edge); Line(7,5,2,edge);
            Line(8,4,1,edge); Line(9,3,1,edge); Line(9,2,1,edge); Line(9,1,1,white);
            Line(4,5,2,brass); Line(5,4,2,copper);
            if(rank>=2)
            {
                Line(1,7,2,white); Line(1,6,2,edge); Line(4,8,2,edge);
                Line(4,6,2,brass); Line(5,5,1,white);
            }
            if(rank==3)
            {
                Line(0,4,1,white); Line(1,5,1,edge); Line(6,3,1,edge); Line(7,2,1,white);
                Line(5,7,2,white); Line(6,6,1,0x18b9b0);
            }
            var grip=new Vector2(14.5f,5.5f)-CharacterVisualRig.ToolTip*MinerPartAtlas.Ppu;
            return Sprite.Create(grid.Texture("Tunnel pick "+rank),new Rect(0,0,18,16),
                new Vector2(grip.x/18f,grip.y/16f),MinerPartAtlas.Ppu,0,SpriteMeshType.FullRect);
        }

        internal static Sprite FieldLens(int rank)
        {
            int w=rank==1 ? 5 : rank==2 ? 7 : 9;
            var grid=new Grid(w,7);
            int x=w/2;
            const int ink=0x192d42, glow=0x44ffd2, white=0xe0fff7;
            grid.Box(x-1,1,3,5,ink);
            grid.Box(x-2,2,5,3,ink);
            grid.Box(x-1,2,3,3,0x25889c);
            grid.Box(x,2,1,3,glow);
            grid.Box(x-1,3,3,1,glow);
            grid.Dot(x,3,white);
            if(rank>=2)
            {
                grid.Box(x-2,0,5,2,ink);
                grid.Box(x-1,0,3,1,0xffcf59);
                grid.Box(x-3,2,1,3,0xffbd37);
                grid.Box(x+3,2,1,3,0xffbd37);
            }
            if(rank==3)
            {
                grid.Box(x-4,1,1,5,glow);
                grid.Box(x+4,1,1,5,glow);
                grid.Box(x-1,2,3,3,glow);
                grid.Box(x-1,3,3,1,white);
                grid.Dot(x,2,white);
                grid.Dot(x,4,white);
            }
            return Sprite.Create(grid.Texture("Survey lens "+rank),new Rect(0,0,w,7),
                new Vector2(.5f,.5f),MinerPartAtlas.Ppu,0,SpriteMeshType.FullRect);
        }
    }
}
