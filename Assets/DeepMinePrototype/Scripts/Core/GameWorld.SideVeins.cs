using System;

namespace DeepMine
{
    // A single exposed tip. No path is carved or reserved ahead of the pick.
    [Serializable]
    public struct SideTrace
    {
        public long X, Y;
        public long FromX, FromY;
        public int Sign, Remaining;
        public bool Wet;
    }

    public sealed partial class GameWorld
    {
        public int LeftVeinFinds => Exploration.LeftVeins;
        public int RightVeinFinds => Exploration.RightVeins;
        public int SideVeinCells => Exploration.VeinCells;

        private bool DeliberateSideAim(DigFind f)
        {
            var order = Player.Current;
            if (order == null || !order.Aimed) return false;
            double dx = order.AimX - (f.X+.5)*WorldConstants.CellSize;
            double dy = order.AimY - (f.Y+.5)*WorldConstants.CellSize;
            return dx*dx+dy*dy <= .09*.09;
        }

        // In the first pit there is already open air over both cues. A player
        // can choose either at once, or walk past them and keep digging down.
        private void ScanSideVeins()
        {
            var e = Exploration;
            if (e.NextTraceDepth == 0)
            {
                e.NextTraceDepth = 74;
                if (StageNumber == 1 && StageDeepMeters < .74)
                {
                    bool wetLeft = (DMath.Hash2(0,1,Seed) & 1) != 0;
                    TraceAt(474,-13,-1,3,wetLeft);
                    TraceAt(614,-15,1,3,!wetLeft);
                }
            }
            for (int i=e.Veins.Count-1; i>=0; --i)
            {
                var tip = e.Veins[i];
                if (Math.Abs((double)tip.Y-scanY)>Math.Max(530,FindRange)) continue;
                if (tip.Y < StageFloorCellY || tip.Y >= 0 || Math.Abs((long)tip.Sign) != 1 ||
                    tip.Remaining < 1 || tip.Remaining > 3 || Math.Abs((double)tip.X)>10000000 ||
                    !Terrain.IsSolid(tip.X,tip.Y))
                {
                    e.Veins.RemoveAt(i);
                    continue;
                }
                ScanFind(tip.X,tip.Y,FindKind.Seam,tip.Sign,side:tip);
            }
        }

        private void TraceAt(long x,long y,int sign,int left,bool wet,long fromX=0,long fromY=0)
        {
            if (y >= 0 || y-10 < StageFloorCellY || !Terrain.IsSolid(x,y) || IsProtectedCell(x,y) ||
                Generator.RectMayHaveMagma(x-25,y-25,x+25,y+25)) return;
            foreach (var other in Exploration.Veins)
                if (Math.Abs(other.X-x) < 38 && Math.Abs(other.Y-y)<32) return;
            Exploration.Veins.Add(new SideTrace { X=x,Y=y,Sign=sign,Remaining=left,Wet=wet,
                FromX=fromX,FromY=fromY });
            scanDelay = 0;
        }

        // Trace the edge of a real opening. Stop at the first solid bank,
        // including when a previous swing happened to open a broad cavity.
        private void TraceBank(long x,long y,int sign,int remaining,bool wet,int radius,bool shallow = false)
        {
            int limit = Math.Min(160,52+radius*2);
            for (int d=1; d<limit; d+=2)
            {
                long xx = x + d * sign;
                if (!Terrain.IsSolid(xx,y)) continue;
                // The starter streak peels along the shallow cap. Deeper
                // streaks follow the wall of the newly opened tunnel.
                TraceAt(xx+sign*8,shallow ? -12 : y-3,sign,remaining,wet,xx-2*sign,y);
                return;
            }
        }

        // Introduce the same visual language along the player's actual shaft.
        // Widely spaced below the opening, then give way to the generated ore,
        // fossils, caverns and other signals. No clock, unlock or worker trigger.
        private void RevealSideBank(MiningShape s, StrikeResult hit)
        {
            long depth = -hit.MinCellY;
            var e = Exploration;
            if (depth < e.NextTraceDepth || depth > 2500 || hit.MinCellY >= StageDeepCellY ||
                hit.MinCellY-18 < StageFloorCellY) return;
            ulong salt = DMath.Hash2(s.CenterX,depth,Seed);
            e.NextTraceDepth = depth + (depth < 300 ? 76 : depth < 1000 ? 143 : 282) + (int)(salt%31);
            int sign = (salt & 128) == 0 ? 1 : -1;
            bool wet = (salt & 256) != 0;
            long y = hit.MinCellY + Math.Max(5, s.Size / 3);
            if (Terrain.IsSolid(s.CenterX,y)) y = s.CenterY;
            if (y>=0 || Terrain.IsSolid(s.CenterX,y)) return;
            TraceBank(s.CenterX,y,sign,2,wet,s.Size);
            if (depth<110) TraceBank(s.CenterX,y+6,-sign,3,!wet,s.Size);
        }

        // All extra material goes through the same physical cut and backpack
        // as the original hit. Take a few progressively deeper bites so an
        // edge hit cannot open a disconnected pocket behind an intact wall.
        private void FollowSideVein(Agent a, MiningShape s, StrikeResult sum, DigFind find)
        {
            var tip = find.Side;
            bool end = tip.Remaining == 1;
            int before = sum.Removed;
            long grams = sum.MassAdded;
            bool shallow = tip.Y >= -16;
            int width = shallow && !end ? 13 : Math.Max(19,Math.Min(48,s.Size+6));
            int half = width/2;
            long x = tip.X, y = tip.Y;
            if (!s.Contains(x,y))
                CutBonus(a,(s.CenterX+x)/2,(s.CenterY+y)/2,width,2,sum);
            CutBonus(a,x,y,width,3,sum);
            if (Terrain.IsSolid(x,y)) return;
            // Join to the previous chip only when the player follows the glint.
            if (shallow && tip.FromY < 0 && Math.Abs((double)tip.FromX-x) <= 12 &&
                Math.Abs((double)tip.FromY-y) <= 22)
                CutBonus(a,(tip.FromX+x)/2,(tip.FromY+y)/2,14,1,sum);
            int slope = 3 + (int)(DMath.Hash2(x,y,Seed) % (shallow && !end ? 3UL : 6UL));
            for (int i=1; i<=2; i++)
            {
                long nx = x + tip.Sign*half, ny = y - slope;
                if (ny < StageFloorCellY || IsProtectedCell(nx,ny) || Generator.NextToMelt(nx,ny)) break;
                CutBonus(a,nx,ny,end && !tip.Wet ? width*2 : width,3+i,sum);
                if (Terrain.IsSolid(nx,ny)) break;
                x = nx;
                y = ny;
            }
            if (end && !tip.Wet)
            {
                // The friable pocket widens into a little shelf at the bottom.
                CutBonus(a,x,y-half,width*2,6,sum);
            }
            // Split before tracing the next tip so the new branch cannot
            // immediately erase the player's next destination.
            SplitVein(a,s,sum);
            int bonus = sum.Removed - before;
            Exploration.BonusCells += bonus;
            Exploration.VeinCells += bonus;
            if (bonus>0) Exploration.Chains++;
            Exploration.Finds++;
            if (tip.Sign < 0) Exploration.LeftVeins++; else Exploration.RightVeins++;
            for (int i=Exploration.Veins.Count-1; i>=0; --i)
                if (Exploration.Veins[i].X == tip.X && Exploration.Veins[i].Y == tip.Y)
                    Exploration.Veins.RemoveAt(i);
            if (end && tip.Wet)
            {
                find.Kind = FindKind.Spring;
                RecordPatch(find,false);
            }
            else if (!end) TraceBank(x,y,tip.Sign,tip.Remaining-1,tip.Wet,width,shallow);
            OnFieldDiscovery(find);
            LastFind = find;
            LastFindCells = bonus;
            LastFindGrams = sum.MassAdded - grams;
            LastWasTrace = false;
            FindSerial++;
            scanDelay = 0;
        }
    }
}
