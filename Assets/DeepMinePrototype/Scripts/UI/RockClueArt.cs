using UnityEngine;

namespace DeepMine
{
    public sealed partial class RockTraceGraphic
    {
        // One character is one WORLD art dot. The middle dot contains the
        // real target cell, even at negative coordinates or after a rebase.
        // : / , = cut edge and host stone, s = recess, d m g * = facet tones.
        internal static readonly string[] Amber = {
            "......:,,....",
            ".....:g*m,...",
            "..:,.*ggd.:..",
            "..gmsgmmd:gg,",
            ".:mgmgmmdgmds",
            "..sddmmddds,.",
            "...,ssdss....",
            "..m,,.,...d..",
            "............."
        };
        private static readonly string[] Ochre = {
            ".....,,......",
            "...::gm:.....",
            "...:g*gm..:,.",
            "..,sg*gmddgms",
            ".,mgdgmdg*mds",
            ".dmmsddmgmds,",
            ".,ssdsddds,.:",
            "....,,ss,....",
            "...d........."
        };
        private static readonly string[] Wet = {
            "......::.....",
            "....:,gm:....",
            "..:gs.g*d....",
            "..d*mm*gmd:..",
            ".:smgdmgsgd,.",
            "..,sdsgd,s...",
            "....m,s......",
            "......m......",
            "............."
        };
        // A compressed fern frond with alternating leaflets in a shale bed.
        internal static readonly string[] Fern = {
            ".......::,.",
            "....:m.s*g:",
            "..,g.dggs,.",
            "..,gsd*ggm,",
            ".:,dmgsss:.",
            ".msg*gggm:.",
            ".,mgssdds,.",
            "..gdmg:,...",
            ".,s,,......"
        };
        private static readonly string[] Spring = {
            "....::...", "...:gms..", "...m*gs..", "..:g*mgs.",
            "..dmgmds.", ".,smdss,.", ".mggmmmd.", "...,,,...", "........."
        };
        private static readonly string[] Crystal = {
            ".....:.....", "....:gm....", "....m*g.:..", "..g.dgmg*s.",
            ".m*gd*gmds.", ".sdmggdms,.", "..,sdmds,..", "....,,.....", "..........."
        };
        private static readonly string[] Cavern = {
            "....::::...", "..:,mgmg:..", "..mmdsssgm.", ".:gdssssds.",
            ".mdssssssg:", ",sdssgsssd,", "..,mmdmm,.."
        };
        private static readonly string[] Oil = {
            ".....:...", "....mg...", "...:gd,..", "...gssm..",
            "..mg*ssd.", "..dsssgd.", ".,smssd:.", "..,ddd,..", "....,,..."
        };
        private static readonly string[] OilLens = {
            ".......,:..", ".....:ggms.", "...:mmssgd.", ".:mgssdgs,.",
            ".mssg*ds,..", ",dmdssm:...", "..,,dd,...."
        };
        private static readonly string[] Trace = { ".ggg.", "gmdsg", "gdssm", ".gmg.", "....g" };
        private static readonly RectInt[] TraceRim = BuildTraceRim();
        private static readonly string[] Pool = { "..g..", ".mgd.", "..s..", "mgggm", ".ddd." };
        private static readonly string[] Caps = { ".gg...", "g*gm..", ".d..g.", ".d.g*m", ".d..m." };

        // Cache the outline as horizontal runs on a half-dot grid. The original
        // stamp is translucent in places, so leave its entire interior untouched.
        private static RectInt[] BuildTraceRim()
        {
            int w = Trace[0].Length, h = Trace.Length;
            bool Filled(int x, int y) => x>=0 && x<2*w && y>=0 && y<2*h && Trace[y/2][x/2]!='.';
            bool Edge(int x, int y)
            {
                if (Filled(x,y)) return false;
                for (int j=y-1;j<=y+1;j++)
                    for (int i=x-1;i<=x+1;i++)
                        if (Filled(i,j)) return true;
                return false;
            }

            var runs = new System.Collections.Generic.List<RectInt>();
            for (int y=-1;y<=2*h;y++)
            for (int x=-1;x<=2*w;x++)
            {
                if (!Edge(x,y)) continue;
                int start = x;
                while (Edge(x+1,y)) ++x;
                runs.Add(new RectInt(start-2*(w/2),2*(h/2)+1-y,x-start+1,1));
            }
            return runs.ToArray();
        }

        private void StampRecoverableTrace()
        {
            // The world dot is five cells. Keep the half-cell fraction even
            // when the camera moves or the world origin changes.
            const double half = Unit * .5;
            var origin = GameBootstrap.Origin;
            Vector3 Corner(int x, int y) => new Vector3(
                (float)((baseX-origin.OriginCellX+x*half)*WorldConstants.CellSize),
                (float)((baseY-origin.OriginCellY+y*half)*WorldConstants.CellSize),0);
            foreach (var r in TraceRim)
                Quad(Corner(r.xMin,r.yMin),Corner(r.xMax,r.yMax),0xffffff,255,0,0);
            Stamp(Trace,Sun,false);
        }

        internal readonly struct StoneColors
        {
            public readonly int Dark, Mid, Light, Glint;
            internal StoneColors(int dark,int mid,int light,int glint)
            {
                Dark=dark; Mid=mid; Light=light; Glint=glint;
            }
            internal int Color(char c)
            {
                switch (c)
                {
                    case '*': return Glint;
                    case 'g': case ':': return Light;
                    case 'm': return Mid;
                    case 'd': case ',': return Dark;
                    default: return Coal;
                }
            }
        }

        // Light comes from the upper left. The rim is deliberately much
        // fainter than the mineral and never participates in the hover gleam.
        internal static readonly StoneColors LeafColors = new StoneColors(0x614537,0xd6a566,0xffe0a5,0xfff6d7);
        internal static readonly StoneColors Sun = new StoneColors(0x934421,0xe17820,0xffc043,0xfff4bf);
        private static readonly StoneColors Ice = new StoneColors(0x1e546a,0x298eaa,0x61d9dd,0xcefffa);
        private static readonly StoneColors Quartz = new StoneColors(0x51336e,0x9459ce,0xcf99fb,0xffedff);
        private static readonly StoneColors Moss = new StoneColors(0x285256,0x3e9384,0x86d9ad,0xdaffcc);
        private static readonly StoneColors Pitch = new StoneColors(0x251f39,0x5c4860,0xeaa452,0xffdeb0);

        private void Inlay(DigFind f)
        {
            bool flip = f.Direction < 0;
            switch (f.Kind)
            {
                case FindKind.Seam:
                    bool wet = f.Side.Wet;
                    bool alternate = (DMath.Hash2(f.X,f.Y,world.Seed) & 8) != 0;
                    Stamp(wet ? Wet : alternate ? Amber : Ochre, wet ? Ice : Sun, flip);
                    break;
                case FindKind.Fossil: Stamp(Fern,LeafColors,flip); break;
                case FindKind.Spring: Stamp(Spring,Ice,flip); break;
                case FindKind.Crystal: Stamp(Crystal,Quartz,flip); break;
                case FindKind.Cavern: Stamp(Cavern,Moss,flip); break;
                case FindKind.Oil: Stamp(f.Layer==0 ? Oil : OilLens,Pitch,flip); break;
            }
        }

        private void Stamp(string[] rows,StoneColors palette,bool flip)
        {
            for (int row=0;row<rows.Length;++row)
            {
                string line=rows[row];
                for (int i=0;i<line.Length;i++)
                {
                    char c=line[i];
                    if (c=='.') continue;
                    int x=i-line.Length/2, y=rows.Length/2-row;
                    byte alpha = c==':' ? (byte)31 : c==',' ? (byte)49 :
                                 c=='s' ? (byte)159 : c=='d' ? (byte)206 : (byte)246;
                    float shine = c=='*' ? .83f : c=='g' ? .62f : c=='m' ? .33f : 0f;
                    Dot(flip ? -x : x,y,palette.Color(c),alpha,shine,
                        1f - Mathf.Clamp01((Mathf.Abs(x)+Mathf.Abs(y))/7f));
                }
            }
        }
    }
}
