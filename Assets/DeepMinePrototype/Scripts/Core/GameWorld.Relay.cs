using System;
using System.Collections.Generic;

namespace DeepMine
{
    [Serializable]
    public struct RelayGate
    {
        // Nav feet in travel order. Both ends were open before the player's
        // stroke, with a solid obstruction in the middle of the span.
        public int x, y, u, v;
        internal int Length => Math.Abs(u-x) + Math.Abs(v-y);
        internal bool Valid => Math.Abs((long)x)<1000000 && Math.Abs((long)u)<1000000 &&
            y<0 && y>=-20000 && v<0 && v>=-20000 && (x==u || y==v) && Length>=2 && Length<=64;
    }

    [Serializable]
    public sealed class RelaySave
    {
        public int from, to, source, destination, stock, loads, index, gateStart, gateEnd;
        public double fraction;
        public RelayGate[] gates;
        public int[] route;
        internal RelaySave Copy() => (RelaySave)MemberwiseClone(); // published arrays are immutable
    }

    public sealed partial class GameWorld
    {
        // A cable sled is independent of the roster. No miner waits for it.
        // Two paid loads can provision the next post. The final winch still
        // needs a local delivery. Neither a sale nor a pick is replayed.
        private const int RelayCapacity = 2;
        private const double CableSpeed = 3.0;
        private readonly List<RelayGate> cutSpans = new List<RelayGate>();
        private int relayStock;
        private RelaySave relay;
        private CablePlan cable;
        private int nextGate;
        private double retryCable;
        public bool RelayActive => relay?.route != null && relay.index+3 < relay.route.Length;
        public int RelayFromDepth => relay?.from ?? 0;
        public int RelayLoads => relay?.loads ?? 0;
        public double RelayProgress => RelayActive ? (relay.index + 2 * relay.fraction) / (relay.route.Length-2) : 0;
        public double RelayArrivedAt { get; private set; } = -1000;
        public double RelayX => RelayCoord(0);
        public double RelayY => RelayCoord(1);
        public int RelayCrossings { get; private set; }
        public double RelayLastGateDepth { get; private set; }
        public double RelayLastDistance { get; private set; }

        private double RelayCoord(int axis)
        {
            if (!RelayActive) return 0;
            int i = relay.index+axis;
            return (relay.route[i] + (axis==0 ? Nav.W*.5 : 0) +
                (relay.route[i+2]-relay.route[i])*relay.fraction)*WorldConstants.NavCellMeters;
        }

        // Sample a real clearance witness before the short-lived passage
        // detector rotates it out. Never accept a blast or a widened old lane.
        private void RememberCut(List<Lane> lanes)
        {
            if (!ContinuousMining || StageBaseDepth < 200 || lanes.Count==0) return;
            int first=lanes.FindIndex(l=>l.Vertical), last=lanes.FindLastIndex(l=>l.Vertical);
            var l = lanes[first<0 ? lanes.Count/2 : (first+last)/2];
            var g = new RelayGate();
            if (l.Vertical)
            {
                Nav.NodeOfFoot(l.Axis,l.High-l.Rise,out g.x,out g.y);
                Nav.NodeOfFoot(l.Axis,l.Low-l.Rise,out g.u,out g.v);
            }
            else
            {
                Nav.NodeOfFoot(l.Low,l.Axis-l.Rise,out g.x,out g.y);
                Nav.NodeOfFoot(l.High,l.Axis-l.Rise,out g.u,out g.v);
            }
            if (!g.Valid || -g.y*.1 <= StageBaseDepth || -g.v*.1 >= StageGoalDepth) return;
            if (cutSpans.Count>=64) cutSpans.RemoveAt(0);
            cutSpans.Add(g);
        }

        private void PrepareRelay(Facility previous)
        {
            relay=null;
            cable=null;
            RelayArrivedAt=-1000;
            retryCable=nextGate=0;
            var post=StageSalePoint;
            if (StageBaseDepth >= 300 && previous!=null && post!=null && previous.id!=post.id &&
                post.id==StagePostId && previous.y == -StageDepthOf(StageNumber-2) &&
                relayStock>0 && cutSpans.Count>0)
            {
                // Prefer a down shaft close to the line between actual docks.
                cutSpans.Sort((a,b)=>Deviation(a).CompareTo(Deviation(b)));
                double Deviation(RelayGate g)
                {
                    var p=Nav.FootOf(g.x,g.y);
                    double t=(p.y-previous.y)/(post.y-previous.y);
                    return Math.Abs(p.x-previous.x-t*(post.x-previous.x)) +
                        Math.Abs(.5-t)*3 + (g.y==g.v ? 4 : 0);
                }
                relay=new RelaySave { from=(int)-previous.y, to=(int)StageBaseDepth,
                    source=previous.id, destination=post.id, stock=relayStock, gates=cutSpans.ToArray() };
            }
            relayStock=0;
            cutSpans.Clear();
        }

        private void RestoreRelay(ColonySave data)
        {
            relay=null;
            cable=null;
            RelayArrivedAt=-1000;
            RelayCrossings=nextGate=0;
            RelayLastGateDepth=RelayLastDistance=retryCable=0;
            cutSpans.Clear();
            relayStock=0;
            if (!ContinuousMining || data==null) return;
            relayStock=Math.Max(0,Math.Min(RelayCapacity,data.relayStock));
            if (data.cutSpans!=null)
                foreach (var gate in data.cutSpans)
                    if (gate.Valid && cutSpans.Count<64) cutSpans.Add(gate);
            var r=data.relay;
            if (r==null || r.to<300 || r.to-r.from!=100 || r.gates==null ||
                r.gates.Length==0 || r.gates.Length>64 || r.stock<1 || r.stock>RelayCapacity ||
                r.loads<0 || r.loads>r.stock || Array.Exists(r.gates,g=>!g.Valid)) return;
            relay=r.Copy();
            if (r.route==null) return;
            if (r.route.Length>4402 || r.index<0 || r.index>r.route.Length-4 || r.index%2!=0 ||
                !(r.fraction>=0 && r.fraction<1) || r.gateStart<0 || r.gateEnd<=r.gateStart ||
                r.gateEnd>r.route.Length-2 || r.gateStart%2!=0 || r.gateEnd%2!=0 ||
                !MatchesGate(r)) relay.route=null;
        }

        private static bool MatchesGate(RelaySave r)
        {
            int[] p=r.route;
            if ((p.Length&1)!=0) return false;
            for (int i=2;i<p.Length;i+=2)
                if (Math.Abs((long)p[i]-p[i-2])+Math.Abs((long)p[i+1]-p[i-1])!=1) return false;
            foreach (var g in r.gates)
                if (g.Length*2==r.gateEnd-r.gateStart && g.y==p[r.gateStart+1] && g.v==p[r.gateEnd+1] &&
                    ((g.x==p[r.gateStart] && g.u==p[r.gateEnd]) || (g.u==p[r.gateStart] && g.x==p[r.gateEnd]))) return true;
            return false;
        }

        private void TickRelay(float dt)
        {
            if (relay==null || relay.loads>=relay.stock || Clock.SimTime<retryCable) return;
            var src=Facilities.Get(relay.source);
            var dst=StageSalePoint;
            if (src==null || src.y!=-relay.from || dst==null || dst.id!=relay.destination ||
                dst.y!=-relay.to || StageBaseDepth!=relay.to || StageCleared ||
                (expressLayer==StageNumber && expressLoads>=3))
            {
                relay.route=null;
                cable=null;
                return;
            }
            var barrier=CrewBarrier.WithCrewHeat(this);
            Nav.NodeOfFoot(src.x,src.y,out int x,out int y);
            Nav.NodeOfFoot(dst.x,dst.y,out int u,out int v);
            if (!RelayActive)
            {
                if (cable==null)
                {
                    if (nextGate>=relay.gates.Length)
                    {
                        nextGate=0;
                        retryCable=Clock.SimTime+12;
                        return;
                    }
                    cable=new CablePlan(x,y,u,v,relay.gates[nextGate++]);
                }
                if (!cable.Step(Nav,barrier,relay)) return;
                cable=null;
                if (!RelayActive) return;
                ColonyRevision++;
            }
            int[] p=relay.route;
            int end=p.Length-2;
            if (p[0]!=x || p[1]!=y || p[end]!=u || p[end+1]!=v)
            {
                relay.route=null;
                return;
            }
            double left=dt*CableSpeed/WorldConstants.NavCellMeters;
            while (left>0)
            {
                int i=relay.index;
                if (!CablePlan.Clear(Nav,barrier,p[i],p[i+1],p[i+2],p[i+3]))
                {
                    // A new sign, heat alert or cave-in breaks this run.
                    // Re-dispatch from the source. Never resume beyond the block.
                    relay.route=null;
                    retryCable=Clock.SimTime+2;
                    return;
                }
                double moved=Math.Min(left,1-relay.fraction);
                relay.fraction+=moved;
                left-=moved;
                if (relay.fraction<1) return;
                relay.fraction=0;
                relay.index+=2;
                if (relay.index==relay.gateEnd)
                {
                    RelayCrossings++;
                    RelayLastGateDepth=-(p[relay.gateStart+1]+p[relay.gateEnd+1]+Nav.H)*.05;
                }
                if (relay.index!=end) continue;
                RelayLastDistance=end*.5*WorldConstants.NavCellMeters;
                ++relay.loads;
                RelayArrivedAt=Clock.SimTime;
                InstallWinch();
                relay.index=0;
                retryCable=Clock.SimTime+1;
                if (relay.loads>=relay.stock) relay.route=null;
                return;
            }
        }

        // A suspended load needs body clearance but not a floor. Follow the
        // centreline of one witnessed span, then search out to both docks.
        // The two arms may never share a node (no detours into a blind spur).
        // Work is sliced separately from character queries and never reserves
        // a job, moves an actor or writes terrain.
        private sealed class CablePlan
        {
            private struct Node { internal int x,y,parent,distance; }
            private readonly List<Node> nodes=new List<Node>();
            private readonly List<KeyValuePair<float,int>> heap=new List<KeyValuePair<float,int>>();
            private readonly HashSet<long> seen=new HashSet<long>(WaypointComparer.Instance);
            private readonly List<int> points=new List<int>();
            private readonly int ex,ey;
            private readonly RelayGate gate;
            private int tx,ty,start,end;
            private bool second;

            internal CablePlan(int x,int y,int u,int v,RelayGate g)
            {
                tx=x; ty=y; ex=u; ey=v;
                if (g.y==g.v && x>u) (g.x,g.u)=(g.u,g.x);
                gate=g;
                Begin(g.x,g.y);
            }

            internal static bool Clear(NavGrid nav,CrewBarrier b,int x,int y,int u,int v) =>
                nav.Fits(x,y) && nav.Fits(u,v) && (!b.Active ||
                    (!b.ContainsNode(nav,x,y) && !b.ContainsNode(nav,u,v) && !b.BlocksEdge(nav,x,y,u,v,StepKind.Climb)));

            private void Begin(int x,int y)
            {
                seen.Clear(); heap.Clear(); nodes.Clear();
                for (int i=0;i<points.Count;i+=2) seen.Add(DMath.PackXY(points[i],points[i+1]));
                for (int k=0;k<=gate.Length;k++) seen.Add(DMath.PackXY(
                    gate.x+k*Math.Sign(gate.u-gate.x),gate.y+k*Math.Sign(gate.v-gate.y)));
                nodes.Add(new Node{x=x,y=y,parent=-1});
                PathEngine.HeapPush(heap,0,0);
            }

            // True means finished, including no path. Only a complete route
            // ending at both docks is ever published to the moving sled.
            internal bool Step(NavGrid nav,CrewBarrier b,RelaySave r)
            {
                for (int budget=0;budget<180;budget++)
                {
                    if (heap.Count==0 || nodes.Count>=50000) return true;
                    int index=PathEngine.HeapPop(heap);
                    Node n=nodes[index];
                    if (n.x==tx && n.y==ty)
                    {
                        int at=points.Count;
                        for (int k=index;k>=0;k=nodes[k].parent)
                        {
                            points.Add(nodes[k].x);
                            points.Add(nodes[k].y);
                        }
                        if (second)
                        {
                            // Reverse node pairs, dropping the duplicate exit.
                            for (int i=at,j=points.Count-2;i<j;i+=2,j-=2)
                            {
                                (points[i],points[j])=(points[j],points[i]);
                                (points[i+1],points[j+1])=(points[j+1],points[i+1]);
                            }
                            points.RemoveRange(at,2);
                            if (points.Count>4402) return true;
                            r.gateStart=start; r.gateEnd=end;
                            r.index=0; r.fraction=0;
                            r.route=points.ToArray();
                            return true;
                        }
                        start=points.Count-2;
                        int dx=Math.Sign(gate.u-gate.x),dy=Math.Sign(gate.v-gate.y);
                        for (int k=1;k<=gate.Length;k++)
                        {
                            int x=gate.x+k*dx,y=gate.y+k*dy;
                            if (!Clear(nav,b,x-dx,y-dy,x,y)) return true;
                            points.Add(x); points.Add(y);
                        }
                        end=points.Count-2;
                        tx=ex; ty=ey; second=true;
                        Begin(gate.u,gate.v);
                        continue;
                    }
                    for (int d=0;d<4;d++)
                    {
                        int x=n.x+(d==2?1:d==3?-1:0), y=n.y+(d==0?-1:d==1?1:0);
                        if (y>-(r.from-5)*10 || y<-(r.to+5)*10 ||
                            !seen.Add(DMath.PackXY(x,y)) || !Clear(nav,b,n.x,n.y,x,y)) continue;
                        float score=n.distance+1+1.4f*(Math.Abs(tx-x)+Math.Abs(ty-y));
                        PathEngine.HeapPush(heap,score,nodes.Count);
                        nodes.Add(new Node{x=x,y=y,parent=index,distance=n.distance+1});
                    }
                }
                return false;
            }
        }
    }
}
