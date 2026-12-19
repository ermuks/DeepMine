using System;
using System.Collections.Generic;

namespace DeepMine
{
    public sealed partial class GameWorld
    {
        // NearestValid only checks room for the body. A pocket diagonally next to a
        // tunnel may fit the body yet have no legal entrance. Work from the actor's
        // side of the wall. Never change the depth record or make a cell walkable.
        private readonly StandRegion stands = new StandRegion();
        private readonly StandRegion crewStands = new StandRegion();

        // The player's open tunnel can be divided in two by a sign. Search
        // from the worker's side and leave the player's connectivity alone.
        internal bool ApproachWorkFace(WorkerAgent a, ref int nx, ref int ny, int radius)
        {
            if (!StageRules || !Nav.OpenIsFrame) return false;
            crewStands.SetSign(SignPlaced, SignX, SignY, SignRadiusCells, CrewBarrier);
            return crewStands.Resolve(Nav, a.Motor.Nx, a.Motor.Ny, ref nx, ref ny, radius);
        }

        internal bool ApproachFrom(Agent actor, ref int nx, ref int ny, int radius, bool digging = false)
        {
            int x = actor.Motor.Nx, y = actor.Motor.Ny;
            // A miner under a sealed ceiling cannot stand on the surface above
            // it. A buried click can also start inside an invalid footprint.
            if (!StageRules || !Nav.OpenIsFrame || ny > 0 || (ny == 0 && (!digging || y >= 0))) return true;
            if (!Nav.IsValidNode(x,y) || (!digging && !Nav.IsValidNode(nx,ny))) return true;
            return stands.Resolve(Nav,x,y,ref nx,ref ny,radius);
        }

        // Underground, each fit position has the backing frame. Diagonal moves
        // require at least one side to fit, so this flood may propagate by sides.
        // One mask per 32 positions, shared for the crew. This rejects separated
        // footprints; actual steps, hazards and travel are still the planner's job.
        private sealed class StandRegion
        {
            private struct Strip { public int X,Y; public uint Bits; }
            private const int Limit=8192;
            private readonly Dictionary<long,uint> reached=new Dictionary<long,uint>();
            private readonly List<Strip> queue=new List<Strip>();
            private NavGrid grid;
            private int version, cursor, surfaceX;
            private CrewBarrier barrier;
            private long signX, signY;
            private int signRadius;

            public void SetSign(bool placed, long x, long y, int radius, CrewBarrier area)
            {
                if (placed==barrier.Active && (!placed || (x==signX && y==signY))) return;
                grid=null;
                barrier=area;
                signX=x;
                signY=y;
                signRadius=radius;
            }

            private uint Seen(int cx,int y) =>
                reached.TryGetValue(DMath.PackXY(cx,y),out uint bits) ? bits : 0;
            private bool In(int x,int y) => (Seen(x>>5,y) & (1u << (x&31))) != 0;

            private void Add(int cx,int y,uint incoming)
            {
                if(y>0) return;
                uint old=Seen(cx,y);
                incoming &= ~old;
                if(incoming==0) return;
                uint free=grid.ValidRowBits(cx,y>>5,y&31) & ~old;
                if (barrier.Active && free!=0 && Math.Abs((long)y*WorldConstants.NavCellSize-signY)<=signRadius+1)
                {
                    for (int bit=0;bit<32;bit++)
                        if ((free & (1u<<bit))!=0 && barrier.ContainsNode(grid,(cx<<5)+bit,y))
                            free &= ~(1u<<bit);
                }
                uint next=incoming & free;
                if(next==0)return;
                uint last;
                do
                {
                    last=next;
                    next|=((next<<1)|(next>>1))&free;
                } while(last!=next);
                reached[DMath.PackXY(cx,y)]=old|next;
                queue.Add(new Strip{X=cx,Y=y,Bits=next});
            }

            private void Fill(NavGrid nav,int x,int y,int tx,int ty)
            {
                if(grid!=nav || version!=nav.Version || !In(x,y))
                {
                    grid=nav;
                    reached.Clear();
                    queue.Clear();
                    cursor=0;
                    surfaceX=x>>5;
                    Add(surfaceX,y,1u<<(x&31));
                }
                // Most clicks are close. Continue the same scan only if a more
                // distant goal needs it, and discard it when the terrain changes.
                while(cursor<queue.Count && cursor<Limit && !In(tx,ty))
                {
                    var row=queue[cursor++];
                    int cx=row.X, cy=row.Y;
                    // Limit only the infinite surface, not underground branches.
                    if(cy==0 && Math.Abs(cx-surfaceX)>=5) continue;
                    if((row.Bits&1u)!=0) Add(cx-1,cy,1u<<31);
                    if((row.Bits&(1u<<31))!=0) Add(cx+1,cy,1u);
                    Add(cx,cy-1,row.Bits);
                    Add(cx,cy+1,row.Bits);
                }
                version=nav.Version;
            }

            public bool Resolve(NavGrid nav,int x,int y,ref int nx,ref int ny,int radius)
            {
                if(y>0)return true;
                Fill(nav,x,y,nx,ny);
                if(In(nx,ny) || queue.Count>Limit) return true;
                // Only correct a local click. An out-of-bounds surface route
                // remains the responsibility of the usual movement planner.
                if((ny==0 || y==0) && Math.Abs(nx-x)>128) return true;
                int best=radius*radius+1;
                int tx=nx,ty=ny;
                for(int j=-radius;j<=radius;j++)
                {
                    if(j*j>=best)continue;
                    for(int i=-radius;i<=radius;i++)
                    {
                        int distance=i*i+j*j;
                        if(distance>=best || !In(nx+i,ny+j))continue;
                        best=distance;
                        tx=nx+i;
                        ty=ny+j;
                    }
                }
                if(best>radius*radius) return false;
                nx=tx;
                ny=ty;
                return true;
            }
        }
    }
}
