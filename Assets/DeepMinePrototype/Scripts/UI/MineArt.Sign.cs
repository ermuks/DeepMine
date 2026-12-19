using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        // Same four-screen-pixel grid as the valley at 1080p. Only the
        // straight section of a post stretches when the horizon moves.
        private static Sprite sign, litSign, foot, tally, tag, hooks, brace, skyShade;
        internal static Sprite DirectionSign(bool lit)
        {
            if (lit && litSign == null) litSign = PaintSign(true);
            if (!lit && sign == null) sign = PaintSign(false);
            return lit ? litSign : sign;
        }

        // Attenuate stars behind the language choices, even when the valley
        // is cropped differently. Fade into the existing sky on the two free sides.
        internal static Sprite TitleShade()
        {
            if (skyShade != null) return skyShade;
            const int w = 144, h = 32;
            var texture = new Texture2D(w,h,TextureFormat.RGBA32,false)
                { name = "Sky shade", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
                texture.SetPixel(x,y,new Color32(24,20,49,(byte)(205 * Mathf.SmoothStep(0,1,x/24f) *
                    Mathf.SmoothStep(0,1,y/14f))));
            texture.Apply(false,true);
            return skyShade = Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f));
        }

        internal static Sprite SignFixture(bool hanging)
        {
            if (hanging)
            {
                if (hooks != null) return hooks;
                var links = new Grid(40,8);
                foreach (int x in new[]{0,36})
                {
                    links.Box(x,0,4,8,0x1b1120);
                    links.Box(x+1,1,2,6,0x82513f);
                    links.Box(x+1,1,1,6,0xf2ac59);
                    links.Box(x,3,4,2,0x48263a);
                    links.Box(x+1,3,2,1,0xffce77);
                }
                return hooks = links.Sprite("Brass links",0);
            }
            if (brace != null) return brace;
            var g = new Grid(76,24);
            for (int i=0;i<2;i++)
            {
                int x = i==0 ? 1 : 69, dir = i==0 ? 1 : -1;
                g.Line(x,16,x+dir*16,0,0x1a1020,6);
                g.Line(x+1,17,x+1+dir*16,1,0x723636,4);
                g.Line(x+1,17,x+1+dir*16,1,0xb46336,2);
                g.Box(x-1,16,8,6,0x241729);
                g.Box(x-1,16,8,1,0x935039);
                g.Box(x+2,18,2,2,0xb66a40);
                g.Dot(x+2,18,0xffcd75);
            }
            return brace = g.Sprite("Diagonal stays",0);
        }

        private static Sprite PaintSign(bool lit)
        {
            var g = new Grid(108, 30);
            const int black = 0x160f22;
            // Stair-step the silhouette, then bevel the ivory face along the tip.
            for (int y = 0; y < 30; ++y)
            {
                int r = Mathf.Min(y,29-y);
                int l = Mathf.Max(0, 4-r);
                int end = 94 + r;
                g.Box(l, y, end-l, 1, black);
                if (r < 1 || y > 28) continue;
                g.Box(l+1,y,end-l-2,1,y < 14 ? 0x704044 : 0x542733);
                if (r < 2 || y > 26) continue;
                int tone = y == 2 ? 0xfffdf6 : y < 5 ? 0xfff9e8 :
                    y < 13 ? PrimaryFace : y < 21 ? 0xf5e1c3 : y < 24 ? 0xe5c6a7 : 0x9a6351;
                if (lit && y > 2 && y < 24) tone = y < 6 ? 0xffffff : y < 13 ? 0xfffdf9 : 0xfff1da;
                g.Box(l+2,y,end-l-5,1,tone);
                g.Box(l+2,y,1,1,0xfff8ee);
                g.Box(end-4,y,2,1,y < 15 ? 0xfff8e5 : 0xba8566);
            }
            g.Box(7,3,22,1,0xffffff);
            g.Box(31,3,4,1,0xffffff);
            g.Box(69,23,17,1,0xffe5c1);
            // Recessed enamel pick badge with a worn brass rim.
            for (int y = 0; y < 20; ++y)
            {
                int edge = Mathf.Max(0, 4-Mathf.Min(y,19-y));
                g.Box(6+edge,5+y,20-2*edge,1,0xffdc77);
                g.Box(6+edge,4+y,20-2*edge,1,0x8b432b);
                if (y > 0 && y < 19)
                    g.Box(7+edge,4+y,18-2*edge,1,y < 4 ? 0x191325 : 0x332138);
            }
            // Inlaid direction chevrons advance one dot on hover.
            for (int i = 0; i < 2; ++i)
            for (int dy = -6; dy <= 6; ++dy)
            {
                int x = 86 + 7*i - Mathf.Abs(dy) + (lit ? 1 : 0);
                g.Box(x,15+dy,4,1,0xfff5dc);
                g.Box(x,14+dy,4,1,i == 0 ? 0xaf5924 : 0x422232);
            }
            foreach (int x in new[] { 4, 92 })
            foreach (int y in new[] { 5, 21 })
            {
                g.Box(x,y,2,2,0xb95b27);
                g.Dot(x,y,0xfff0a8);
            }
            return g.Sprite("Brass direction sign",0);
        }

        internal static Sprite SignPost()
        {
            if (foot != null) return foot;
            var g = new Grid(14,32);
            g.Box(3,0,8,30,0x171122);
            g.Box(4,0,6,28,0x562b31);
            g.Box(4,0,2,28,0xad5837);
            g.Box(6,0,2,28,0x843d2c);
            g.Box(2,19,10,11,0x161020);
            g.Box(3,20,8,8,0x342839);
            for (int y=0;y<7;y++)
            for (int x=0;x<8;x++)
                if ((x+y)%8<4) g.Dot(3+x,20+y,x<5 ? 0xe6973c : 0xac5430);
            g.Box(1,27,12,5,0x171122);
            g.Box(0,29,14,3,0x171122);
            g.Box(2,28,10,2,0x644053);
            g.Box(2,28,6,1,0xb26546);
            foot = Sprite.Create(g.Texture("Timber and iron footing"), new Rect(0,0,14,32),
                new Vector2(.5f,.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(0,14,0,1));
            return foot;
        }

        internal static Sprite SignPlaque(bool small)
        {
            if (small && tag != null) return tag;
            if (!small && tally != null) return tally;
            int w = small ? 54 : 96, h = small ? 14 : 16;
            var g = new Grid(w,h);
            for (int y=0; y<h; ++y)
            {
                int e = Mathf.Max(0,2-Mathf.Min(y,h-y-1));
                g.Box(e,y,w-2*e,1,0x150f20);
                if (y<=0 || y>=h-2) continue;
                // The hanging restart plate takes input. The darker record above is data.
                int fill = small ? y==1 ? 0xfffef5 : y==h-3 ? 0x897f82 : y<8 ? CommandFace : 0xdcd6d1
                    : y==1 ? 0x985844 : y==h-3 ? 0x502736 : 0x2b1d30;
                g.Box(e+1,y,w-2*e-2,1,fill);
            }
            foreach (int x in new[]{3,w-5})
            {
                g.Box(x,h/2-2,2,3,0x130f20);
                g.Box(x,h/2-2,2,2,0x96513b);
                g.Dot(x,h/2-2,0xffc354);
            }
            if (small) return tag = g.Sprite("Small mine plate",0);
            return tally = g.Sprite("Shift record",0);
        }
    }
}
