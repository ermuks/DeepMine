using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private static Sprite depotFront;
        // One sign and a receiving crate shared by both sizes of building.
        // The pivot is the top left of the sign on the world art grid.
        public static Sprite DepotFront()
        {
            if (depotFront != null) return depotFront;
            var g = new Grid(25,31);
            const int navy = 0x1e2739, rim = 0x221927, timber = 0xb76836;
            const int edge = 0xffbe6b, brass = 0xf59649, steel = 0x8ca4b1;
            g.Box(0,0,25,10,navy);
            g.Box(2,4,6,2,0xffedce);
            for (int x=0;x<4;x++) g.Box(7+x,1+x,1,8-2*x,0xffedce);
            g.Box(12,2,11,7,0x76412b);
            g.Box(12,2,11,1,edge);
            g.Box(12,3,11,1,brass);
            g.Box(13,4,9,4,timber);
            g.Box(13,8,9,1,brass);
            for (int x=14;x<=20;x+=6) g.Box(x,4,1,4,edge);
            g.Box(16,4,3,2,rim);
            g.Box(17,4,1,2,0xfff3bf);

            // Bins of rough ore on the counter, under the same hanging lamp.
            g.Box(9,21,15,10,rim);
            g.Box(10,20,4,4,navy);
            g.Box(11,20,2,3,steel);
            g.Box(14,21,5,3,0x5e7281);
            g.Box(17,19,5,5,navy);
            g.Box(18,18,3,5,0x297787);
            g.Box(18,19,2,3,0x3be4da);
            g.Box(18,19,1,1,0xfffddd);
            g.Box(10,23,13,7,0x623433);
            g.Box(10,23,13,1,edge);
            g.Box(10,24,13,1,brass);
            g.Box(11,26,11,1,timber);
            g.Box(11,28,11,1,timber);
            for (int x=11; x<=21; x+=10)
            {
                g.Box(x,24,1,6,steel);
                g.Dot(x,25,0x475064);
                g.Dot(x,28,0x475064);
            }
            g.Box(15,25,3,3,navy);
            g.Box(16,25,1,2,edge);
            depotFront = Sprite.Create(g.Texture("Receiving depot"),new Rect(0,0,25,31),
                Vector2.up,WorldArtGrid.PixelsPerMeter,0,SpriteMeshType.FullRect);
            return depotFront;
        }
    }
}
