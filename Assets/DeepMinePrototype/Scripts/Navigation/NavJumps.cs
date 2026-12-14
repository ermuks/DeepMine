using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// What the path graph needs to know to offer jumps (WP5, design Logs/Overhaul_v5/design/wp5_ai_jump.md).
    /// One instance per NavGrid; a grid without it has ground moves only.
    /// </summary>
    public sealed class JumpEdgeRules
    {
        public const byte AllClasses = 7;
        private const double Cell = WorldConstants.NavCellMeters;

        public readonly JumpConfig Config;
        public readonly double MaxDropMeters;
        /// <summary>Open rows above the head a full empty-bag jump uses (0.5 m apex = 5).</summary>
        public readonly int ApexRows;
        /// <summary>Cells one jump edge can read around its take-off node: columns to either side, rows above, rows below.</summary>
        public readonly int ReachCols;
        public readonly int ReachUp;
        public readonly int ReachDown;
        public readonly double BodyHeightMeters;
        public bool Enabled = true;
        /// <summary>Counters for tests and measurements (no effect on behaviour).</summary>
        public long Looked;
        public long Traces;
        public long Emitted;
        public long CacheHits;
        public long CacheDrops;

        // Traced answers per nav chunk (32 x 32 nodes), dropped only around terrain that changed: a search that expands
        // a rim node again does not fly the jump again. Flat searches and cluster builds share it.
        private struct Cached
        {
            public int X;
            public int Y;
            public int D;
            public int Tx;
            public int Ty;
            public byte Mask;
        }

        private sealed class Bucket
        {
            public Cached[] Items = new Cached[8];
            public int Count;
        }

        private const int Shift = WorldConstants.NavChunkShift;
        private const int MaxBuckets = 8192;
        private readonly Dictionary<long, Bucket> cache = new Dictionary<long, Bucket>();
        private readonly Stack<Bucket> pool = new Stack<Bucket>();
        private Bucket lastBucket;
        private long lastBucketKey;

        public JumpEdgeRules(JumpConfig config, double maxDropMeters, int bodyWidthNav, int bodyHeightNav)
        {
            Config = config;
            MaxDropMeters = maxDropMeters > 0.0 ? maxDropMeters : 0.0;
            JumpParams p = JumpPhysics.MakePlanned(LoadClass.Light, 1, in config);
            ApexRows = Math.Max(1, (int)Math.Ceiling(p.Apex / Cell - 1e-9));
            // Longest flight: empty bag, landing MaxDrop below the take-off. Plus the body and one row/column of border.
            double t = JumpPhysics.FallTimeTo(in p, -MaxDropMeters);
            if (double.IsInfinity(t) || double.IsNaN(t))
            {
                t = p.AirTime;
            }
            ReachCols = (int)Math.Ceiling(p.Vx * t / Cell) + bodyWidthNav + 1;
            ReachUp = ApexRows + bodyHeightNav + 1;
            ReachDown = (int)Math.Ceiling(MaxDropMeters / Cell) + 1;
            BodyHeightMeters = bodyHeightNav * Cell;
        }

        /// <summary>Listens to the grid: answers traced near changed cells are forgotten (and only those).</summary>
        public void Attach(NavGrid nav)
        {
            nav.DerivedChanged += OnDerivedChanged;
        }

        public int CachedChunks
        {
            get { return cache.Count; }
        }

        private void DropAll()
        {
            foreach (Bucket b in cache.Values)
            {
                b.Count = 0;
                pool.Push(b);
            }
            cache.Clear();
            lastBucket = null;
        }

        private void OnDerivedChanged(int nx0, int ny0, int nx1, int ny1)
        {
            if (cache.Count == 0)
            { return; }
            // A look from node (x, y) reads columns x +- ReachCols and rows y - ReachDown - 1 .. y + ReachUp.
            int cx0 = (nx0 - ReachCols) >> Shift;
            int cx1 = (nx1 + ReachCols) >> Shift;
            int cy0 = (ny0 - ReachUp) >> Shift;
            int cy1 = (ny1 + ReachDown + 1) >> Shift;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    long key = DMath.PackXY(cx, cy);
                    Bucket b;
                    if (!cache.TryGetValue(key, out b))
                    { continue; }
                    b.Count = 0;
                    cache.Remove(key);
                    pool.Push(b);
                    CacheDrops++;
                    if (lastBucket == b)
                    {
                        lastBucket = null;
                    }
                }
            }
        }

        /// <summary>The traced answer for node (x, y), side d, if it is still good. mask 0 = traced, no edge.</summary>
        public bool TryGet(int x, int y, int d, out byte mask, out int tx, out int ty)
        {
            mask = 0;
            tx = 0;
            ty = 0;
            long key = DMath.PackXY(x >> Shift, y >> Shift);
            Bucket b = lastBucket;
            if (b == null || lastBucketKey != key)
            {
                if (!cache.TryGetValue(key, out b))
                { return false; }
                lastBucket = b;
                lastBucketKey = key;
            }
            for (int i = 0; i < b.Count; i++)
            {
                if (b.Items[i].X == x && b.Items[i].Y == y && b.Items[i].D == d)
                {
                    mask = b.Items[i].Mask;
                    tx = b.Items[i].Tx;
                    ty = b.Items[i].Ty;
                    CacheHits++;
                    return true;
                }
            }
            return false;
        }

        public void Put(int x, int y, int d, byte mask, int tx, int ty)
        {
            if (cache.Count >= MaxBuckets)
            {
                DropAll();
            }
            long key = DMath.PackXY(x >> Shift, y >> Shift);
            Bucket b;
            if (!cache.TryGetValue(key, out b))
            {
                b = pool.Count > 0 ? pool.Pop() : new Bucket();
                b.Count = 0;
                cache[key] = b;
            }
            if (b.Count == b.Items.Length)
            {
                Array.Resize(ref b.Items, b.Items.Length * 2);
            }
            b.Items[b.Count++] = new Cached { X = x, Y = y, D = d, Tx = tx, Ty = ty, Mask = mask };
            lastBucket = b;
            lastBucketKey = key;
        }
    }

    /// <summary>
    /// Jump edges of the path graph. Every decision is a JumpPhysics trace over the live grid - no second formula here.
    ///
    /// Where: a floor node with no Walk move to one side (NavEdges.GroundCore reports those), and beyond it either a drop of
    /// 0.4 m or more (a gap) or a blocked column (a ledge). Ordinary floor never gets a jump edge.
    /// Who: one edge per node and side, with a mask of the load bands that land it. The bands are traced from the lightest
    /// down at their lower bound (JumpPhysics.MakePlanned); a band joins only if it lands on the row of the empty-bag
    /// landing and plain walking joins the two landings. The edge ends on the empty-bag landing node (the farthest), so a
    /// heavier agent lands short and walks the rest.
    /// Cost: the walking time of the same horizontal distance (plus the climb-equivalent of the rise and the free-fall bound
    /// of the drop). A jump therefore never beats the geometric lower bounds the searches use: heuristics stay admissible
    /// without change, and a map without jump edges is searched exactly as before.
    /// </summary>
    public static class NavJumps
    {
        private const double Cell = WorldConstants.NavCellMeters;
        private const float Step = (float)WorldConstants.NavCellMeters;

        public static byte BitOf(LoadClass c)
        {
            return (byte)(1 << (int)c);
        }

        /// <summary>
        /// Shrinks a take-off to the open rows above this foot (the same low-ceiling rule as my miner's Space).
        /// False: the box does not fit or there is no room to leave the ground (a 1.2 m tunnel).
        /// </summary>
        public static bool Shape(ref NavJumpProbe probe, JumpEdgeRules rules, double footX, double footY, ref JumpParams p)
        {
            int rows = JumpPhysics.Headroom(ref probe, footX, footY, rules.ApexRows);
            if (rows <= 0)
            { return false; }
            if (rows < rules.ApexRows)
            {
                // A hair under the open rows, so rounding never turns "apex at the ceiling" into a bump (far below the 1e-6 m touch tolerance).
                p = JumpPhysics.LimitHeadroom(in p, rows * Cell - 1e-7);
            }
            return true;
        }

        /// <summary>
        /// One take-off from node (x, y) to side d with the given parameters: does it end somewhere a route may use?
        /// gap: the next node is open (a drop); otherwise the next column is blocked (a ledge).
        /// </summary>
        public static bool TraceUsable(NavGrid nav, JumpEdgeRules rules, int x, int y, int d, bool gap, JumpParams p, out JumpResult r)
        {
            NavJumpProbe probe = new NavJumpProbe(nav);
            WorldPoint foot = nav.FootOf(x, y);
            r = new JumpResult();
            if (!Shape(ref probe, rules, foot.x, foot.y, ref p))
            { return false; }
            rules.Traces++;
            JumpPhysics.Trace(ref probe, foot.x, foot.y, in p, rules.MaxDropMeters, out r);
            if (r.Start != JumpStart.Started || !r.Landed || r.HitCeiling || r.Slides != 0)
            { return false; }
            if ((r.LandNx - x) * d <= 0)
            { return false; }
            bool higher = r.LandNy > y;
            if (!higher && (r.HitWall || !gap))
            {
                // Stopped by a wall and back on the old level, or a blocked side that was not climbed: nothing gained.
                return false;
            }
            if (gap && r.LandNy < y)
            {
                // Dropping off the edge and walking reaches the same spot: an ordinary Fall + Walk, not a jump.
                int ly;
                if (nav.FindLanding(x + d, y, rules.ReachDown + 1, out ly) && ly == r.LandNy && JumpPhysics.SameRowWalkable(ref probe, ly, x + d, r.LandNx))
                { return false; }
            }
            return true;
        }

        /// <summary>Cheap look at the side before any trace: is this a gap (true) or a ledge (false) worth tracing at all?</summary>
        private static bool Candidate(NavGrid nav, JumpEdgeRules rules, int x, int y, int d, out bool gap)
        {
            NavFlags side = nav.Flags(x + d, y);
            gap = (side & NavFlags.Fit) != 0;
            if (gap)
            {
                // A floor within 0.3 m below the next node is stepped or dropped onto.
                for (int k = 1; k <= 3; k++)
                {
                    NavFlags f = nav.Flags(x + d, y - k);
                    if ((f & NavFlags.Fit) == 0 || (f & NavFlags.Floor) != 0)
                    { return false; }
                }
                return true;
            }
            // A ledge: the box must be able to move on at some row within the apex, or it comes down where it left.
            for (int k = 1; k <= rules.ApexRows; k++)
            {
                if (nav.Fits(x + d, y + k))
                { return true; }
            }
            return false;
        }

        /// <summary>Emits the jump edge of node (x, y) to side d (-1 / +1), if there is one. Called only for sides without a Walk move.</summary>
        public static void Edge<T>(NavGrid nav, PathEngine physics, JumpEdgeRules rules, int x, int y, int d, ref T sink) where T : struct, INavEdgeSink
        {
            rules.Looked++;
            int landNx;
            int landNy;
            byte mask;
            if (!rules.TryGet(x, y, d, out mask, out landNx, out landNy))
            {
                bool gap;
                if (!Candidate(nav, rules, x, y, d, out gap))
                { return; }
                mask = Fly(nav, rules, x, y, d, gap, out landNx, out landNy);
                rules.Put(x, y, d, mask, landNx, landNy);
            }
            if (mask == 0)
            { return; }
            NavEdge e = new NavEdge();
            e.Tx = landNx;
            e.Ty = landNy;
            e.Kind = StepKind.Jump;
            int rise = landNy - y;
            float walkM = Math.Abs(landNx - x) * Step;
            if (rise > 0)
            {
                // The searches bound ascent by 0.75 x walk (a step-up): the jump's rise costs at least that.
                walkM = Math.Max(walkM, rise * Step / 0.75f);
            }
            e.WalkM = walkM;
            e.ClimbM = 0f;
            e.FixedS = rise < 0 ? -rise * Step / physics.MaxFallSpeed : 0f;
            e.JumpMask = mask;
            rules.Emitted++;
            sink.OnEdge(ref e);
        }

        /// <summary>Traces the bands from the lightest down; returns the mask of those that land compatibly and the empty-bag landing node.</summary>
        private static byte Fly(NavGrid nav, JumpEdgeRules rules, int x, int y, int d, bool gap, out int landNx, out int landNy)
        {
            NavJumpProbe probe = new NavJumpProbe(nav);
            landNx = 0;
            landNy = 0;
            byte mask = 0;
            for (int c = (int)LoadClass.Light; c <= (int)LoadClass.Heavy; c++)
            {
                JumpResult r;
                if (!TraceUsable(nav, rules, x, y, d, gap, JumpPhysics.MakePlanned((LoadClass)c, d, in rules.Config), out r))
                { break; }
                if (mask == 0)
                {
                    landNx = r.LandNx;
                    landNy = r.LandNy;
                }
                else if (!JumpPhysics.LandingMatchesPlan(ref probe, in r, landNx, landNy))
                { break; }
                mask |= (byte)(1 << c);
            }
            return mask;
        }

        private struct FindSink : INavEdgeSink
        {
            public int Tx;
            public int Ty;
            public byte Bit;
            public bool Found;
            public byte Mask;

            public void OnEdge(ref NavEdge e)
            {
                if (e.Kind == StepKind.Jump && e.Tx == Tx && e.Ty == Ty && (e.JumpMask & Bit) != 0)
                {
                    Found = true;
                    Mask = e.JumpMask;
                }
            }
        }

        /// <summary>Is there, right now, a jump edge from one node to the other for this load band? (Cached routes are re-checked with it.)</summary>
        public static bool EdgeExists(NavGrid nav, PathEngine physics, int fromNx, int fromNy, int toNx, int toNy, LoadClass c)
        {
            FindSink sink = new FindSink { Tx = toNx, Ty = toNy, Bit = BitOf(c) };
            NavEdges.All(nav, physics, fromNx, fromNy, ref sink);
            return sink.Found;
        }

        private struct MaskSink : INavEdgeSink
        {
            public int D;
            public int FromX;
            public byte Mask;
            public int Tx;
            public int Ty;

            public void OnEdge(ref NavEdge e)
            {
                if (e.Kind == StepKind.Jump && (e.Tx - FromX) * D > 0)
                {
                    Mask = e.JumpMask;
                    Tx = e.Tx;
                    Ty = e.Ty;
                }
            }
        }

        /// <summary>The jump edge of a node to side d as the planners see it: 0 = none, else the load-band mask and the landing node.</summary>
        public static byte EdgeMask(NavGrid nav, PathEngine physics, int x, int y, int d, out int toNx, out int toNy)
        {
            MaskSink sink = new MaskSink { D = d, FromX = x };
            NavEdges.All(nav, physics, x, y, ref sink);
            toNx = sink.Tx;
            toNy = sink.Ty;
            return sink.Mask;
        }

        /// <summary>
        /// The physics answer for one exact load (not a band): would a full jump from this node to side d be taken?
        /// Same candidate rule and the same trace as the edges; loadMul is the backpack multiplier 0.8..1.0.
        /// </summary>
        public static bool Feasible(NavGrid nav, JumpEdgeRules rules, int x, int y, int d, double loadMul, out JumpResult r)
        {
            r = new JumpResult();
            NavFlags here = nav.Flags(x, y);
            if ((here & NavFlags.Fit) == 0 || (here & NavFlags.Floor) == 0)
            { return false; }
            bool gap;
            if (!Candidate(nav, rules, x, y, d, out gap))
            { return false; }
            return TraceUsable(nav, rules, x, y, d, gap, JumpPhysics.Make(0.0, loadMul, d, true, in rules.Config), out r);
        }
    }
}
