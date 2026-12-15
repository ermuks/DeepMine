using System;

namespace DeepMine
{
    public sealed partial class HierarchicalPlanner
    {
        // Portal graph for unobstructed, climbable rooms. A route can move along
        // the wall or up it. Downward movement is a live drop, never a diagonal
        // shortcut to the floor. The motor still checks the chosen spans in order.
        public bool VectorRoutesEnabled = true;
        public long VectorSearches;
        public long VectorNodesSkipped;
        public long VectorSegments;
        public long VectorPortals;

        private readonly VectorFan[] wallRoutes = new VectorFan[Cells];

        internal struct Portal
        {
            public short Via;
            public float Walk;
            public float Climb;
        }

        // A room has a fixed shape in local space. Compile its visibility paths
        // once per entrance, including the game's exact choice among equal-cost
        // bends. Only the terrain-dependent exits are resolved at search time.
        internal sealed class VectorFan
        {
            public readonly int Source;
            public readonly short[] Bend = new short[Cells];
            public readonly Portal[] Portals = new Portal[4 * (CS / 2)];
            public int Count;
            public readonly short[] VisitOrder = new short[Cells / 4];
            public int Work;
            public int Probes;

            public VectorFan(int source)
            {
                Source = source;
            }

            public bool CanReach(int li)
            {
                return (li & (1 | CS)) == 0 && (li >> Shift) >= (Source >> Shift);
            }

            public void Record(short li, short[] parent, float walk, float climb)
            {
                VisitOrder[Work++] = li;
                int x = li & Mask;
                int y = li >> Shift;
                Probes += y == 0 ? 2 : 3;
                if (li != Source)
                {
                    short prev = parent[li];
                    Bend[li] = prev != Source && li - prev == prev - parent[prev] ? Bend[prev] : prev;
                }

                // A side or top exit can be anywhere along the edge. In the
                // interior, a higher drop into a given column is dominated by
                // crossing to the same x at the entrance height and dropping
                // there: climbing is no faster than walking, and falling from
                // higher never costs less. Keep all entry-row drops in tie order.
                if (y != (Source >> Shift) && x != 0 && x != CS - 2 && y != CS - 2)
                    return;
                Portals[Count++] = new Portal { Via = li, Walk = walk, Climb = climb };
            }
        }

        private int ConnectRoom(Cluster c, int src, SourceTree tree)
        {
            VectorFan fan = wallRoutes[src];
            if (fan == null)
            {
                fan = new VectorFan(src);
                int goal;
                int work = RunLocal(c, src, refWalk, refClimb, null, tree, true, out goal, fan);
                wallRoutes[src] = fan;
                tree.Fan = fan;
                return work;
            }

            tree.Version = c.Version;
            tree.SrcLi = src;
            tree.TargetCount = 0;
            tree.Fan = fan;
            nodeTargetIndex.Clear();
            for (int i = 0; i < fan.Count; i++)
            {
                Portal p = fan.Portals[i];
                int ex = c.ExitSlot[p.Via];
                if (ex >= 0)
                    AddTargets(c, ex, p.Via, tree, refWalk, refClimb, p.Walk, p.Climb, 0f);
            }

            // Landing scans also warm the per-column fall cache. Preserve that
            // effect and the scheduler's logical work even when no heap is used.
            int x0 = c.Cx << Shift;
            int y0 = c.Cy << Shift;
            if (!nav.TryCountCachedDrops(x0, y0, fan.Probes))
            {
                for (int i = 0; i < fan.Work; i++)
                {
                    int li = fan.VisitOrder[i];
                    int x = x0 + (li & Mask);
                    int row = li >> Shift;
                    int y = y0 + row;
                    nav.FindLanding(x - 1, y, row + 1, out _);
                    nav.FindLanding(x + 1, y, row + 1, out _);
                    if (row != 0) nav.FindLanding(x, y - 1, row, out _);
                }
            }
            VectorSearches++;
            VectorPortals += fan.Count;
            VectorNodesSkipped += fan.Work;
            LocalExpansions += fan.Work;
            return fan.Work;
        }

        // Expand only the selected vectors. Feeding the original local steps to
        // the motor keeps exact arrival times, mid-route joins and collision
        // checks for terrain dug or filled while the miner is in motion.
        private bool AppendVectors(PathQuery q, Cluster c, VectorFan fan, int dst)
        {
            liScratch.Clear();
            for (int li = dst; li != fan.Source; li = fan.Bend[li])
                liScratch.Add((short)li);
            int x = (c.Cx << Shift) + (fan.Source & Mask);
            int y = (c.Cy << Shift) + (fan.Source >> Shift);
            for (int i = liScratch.Count - 1; i >= 0; i--)
            {
                int end = liScratch[i];
                int dx = (c.Cx << Shift) + (end & Mask) - x;
                int dy = (c.Cy << Shift) + (end >> Shift) - y;
                int count = Math.Max(Math.Abs(dx), Math.Abs(dy)) / 2;
                int stepX = 2 * Math.Sign(dx);
                int stepY = 2 * Math.Sign(dy);
                VectorSegments++;
                for (int j = 0; j < count; j++)
                {
                    x += stepX;
                    y += stepY;
                    q.Steps.Add(new PathStep { Nx = x, Ny = y, Kind = StepKind.Climb });
                }
            }
            return true;
        }
    }
}
