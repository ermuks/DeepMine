using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// What job searches cost, split by part (measurement only: counters are plain adds, the stopwatch parts run only while
    /// Timing is set). Static: one game world runs at a time; Reset before a measurement.
    /// </summary>
    public static class JobSearchStats
    {
        /// <summary>Set by a measurement: the stopwatch parts (EvalTicks, ExpandTicks, RayTicks, InvalidateTicks) are filled.</summary>
        public static bool Timing;
        public static long Searches;
        /// <summary>Searches started from a node and fan another search started from within the last second.</summary>
        public static long DuplicateStarts;
        public static long NodesSettled;
        public static long NodesThinned;
        public static long NodesEvaluated;
        public static long EvalTicks;
        public static long ExpandTicks;
        public static long RayTicks;
        public static long Raycasts;
        /// <summary>Fans cast outside the node cache (the swept fan of every strike, places off a node, unloaded ground).</summary>
        public static long UncachedFans;
        public static long HitsConsidered;
        public static long RejectGone;
        public static long RejectUnmade;
        public static long RejectRights;
        public static long RejectReserved;
        public static long RejectProtected;
        public static long RejectAvoid;
        public static long RejectZone;
        public static long InvalidateCalls;
        public static long InvalidateTicks;
        public static long ReserveCalls;
        /// <summary>Reserve asked for a tile another worker holds.</summary>
        public static long ReserveConflicts;
        /// <summary>A worker reached the stand a search chose and had nothing to strike there.</summary>
        public static long WastedTrips;
        public static long StandsReached;
        /// <summary>Workers given a place and a route by another worker's search from the same node (their own search did not run).</summary>
        public static long SharedHandouts;
        /// <summary>Nodes searches settled beyond their own need to serve waiting workers.</summary>
        public static long HarvestNodes;
        /// <summary>Searches whose best place no longer held at the end and that took the next one.</summary>
        public static long FinishRepicks;
        /// <summary>Searches that ended with every place they found gone or taken.</summary>
        public static long Contended;
        /// <summary>A worker was refused a tile another holds and looked again.</summary>
        public static long ReserveRefused;
        /// <summary>Walks to a job that broke and ended in a new job search from where the worker stood.</summary>
        public static long BrokenToSearch;
        public static long BreakSearchDone;
        public static long BreakSearchFailed;
        public static long BreakSearchExpanded;
        /// <summary>Node routes of workers by cause (WorkerAgent.StatRouteCat): finished, failed, nodes expanded.</summary>
        public static readonly long[] RouteDone = new long[4];
        public static readonly long[] RouteFailed = new long[4];
        public static readonly long[] RouteExpanded = new long[4];
        /// <summary>Route diagnostics (see WorkerSearchProbe for the meaning of each slot).</summary>
        public static readonly long[] Diag = new long[48];

        public static void Reset()
        {
            for (int i = 0; i < 4; i++)
            {
                RouteDone[i] = 0;
                RouteFailed[i] = 0;
                RouteExpanded[i] = 0;
            }
            for (int i = 0; i < Diag.Length; i++)
            {
                Diag[i] = 0;
            }
            SharedHandouts = 0;
            HarvestNodes = 0;
            FinishRepicks = 0;
            Contended = 0;
            ReserveRefused = 0;
            BrokenToSearch = 0;
            BreakSearchDone = 0;
            BreakSearchFailed = 0;
            BreakSearchExpanded = 0;
            Searches = 0;
            DuplicateStarts = 0;
            NodesSettled = 0;
            NodesThinned = 0;
            NodesEvaluated = 0;
            EvalTicks = 0;
            ExpandTicks = 0;
            RayTicks = 0;
            Raycasts = 0;
            UncachedFans = 0;
            HitsConsidered = 0;
            RejectGone = 0;
            RejectUnmade = 0;
            RejectRights = 0;
            RejectReserved = 0;
            RejectProtected = 0;
            RejectAvoid = 0;
            RejectZone = 0;
            InvalidateCalls = 0;
            InvalidateTicks = 0;
            ReserveCalls = 0;
            ReserveConflicts = 0;
            WastedTrips = 0;
            StandsReached = 0;
        }
    }

    /// <summary>
    /// Ray hits used by job evaluation, cached per stand node. A job search evaluates strike targets from nav nodes; every
    /// evaluation casts up to 12 rays through 1 cm cells (the startup profile showed this as 95% of path-scheduling time with
    /// 1,000+ workers). The rays depend only on terrain solidity and the node, so workers evaluating the same node share them.
    /// Exactness: rays are only cached while every underground chunk they can reach is loaded (an unloaded chunk reads as solid
    /// and turns into real cells when generated, so those nodes get null and the caller raycasts fresh).
    /// Ground is almost only ever taken away, and a ray reads the cells on its line up to its hit: taking ground away
    /// changes a ray only when its own hit cell goes, and a ray that hit nothing stays so. So nothing is done when cells
    /// are removed; when a node is asked for, each ray that had a hit looks whether that cell is still solid and, if not,
    /// walks on from there (TerrainQuery.RayResume: the same steps a new ray takes once it has passed the same air).
    /// Ground that is added (TerrainStore.CellAdded: foundations, bridges, flowing magma) marks the rays whose line, from
    /// the origin to the hit or the end of the reach, touches the cell grown by one cell; those are cast anew when asked for.
    /// (Before, any edit dropped every node within 5 m: with a crew striking all the time nearly every entry was gone
    /// before its second use - 523k casts of 5 rays for 624k uses, 485 workers, 300 s.)
    /// An entry is dropped when a chunk within reach is evicted (ChunkUnloaded) and on world reset / save load
    /// (ContentEpoch other than by added cells), so a cached hit is always the hit a fresh raycast would return.
    /// Everything that depends on the worker or on changing state (material and tool power, zone, reservations, protected
    /// cells) is still checked per call by the caller, in the same angle order.
    /// </summary>
    public sealed class JobRayCache
    {
        public sealed class Rays
        {
            public readonly long[] HitX = new long[12];
            public readonly long[] HitY = new long[12];
            public readonly double[] Dist = new double[12];
            public readonly bool[] Hit = new bool[12];
            /// <summary>Where each ray stopped: a ray whose hit cell has gone walks on from here.</summary>
            public readonly TerrainQuery.RayState[] State = new TerrainQuery.RayState[12];
            public int Count;
            public long Key;
            public long Bucket;
            /// <summary>Ray origin (metres) and angle set: what a marked ray is cast again from.</summary>
            public double OriginX;
            public double OriginY;
            public int Set;
            /// <summary>Bit i set: ray i may have changed since it was cast.</summary>
            public int Dirty;
            /// <summary>Box round every ray line as last cast (metres): an edit outside it touches none of them.</summary>
            public double MinX;
            public double MinY;
            public double MaxX;
            public double MaxY;
        }

        /// <summary>Buckets of 64 cells (0.64 m) by ray origin: an edit looks only at the nodes whose reach it lies in.</summary>
        private const int BucketShift = 6;
        public int MaxEntries = 60000;
        /// <summary>False: every edit drops the nodes around it whole, as before (kept for A/B measurements).</summary>
        public bool Incremental = true;

        private readonly TerrainStore terrain;
        private readonly Dictionary<long, Rays> entries = new Dictionary<long, Rays>();
        private readonly Dictionary<long, List<Rays>> buckets = new Dictionary<long, List<Rays>>();
        private readonly Stack<Rays> pool = new Stack<Rays>();
        private readonly Stack<List<Rays>> listPool = new Stack<List<Rays>>();
        private readonly List<long> bucketScratch = new List<long>();
        private double cachedReach = double.NaN;
        private double cachedOrigin = double.NaN;
        private long marginCells = 110;
        private int cachedEpoch;
        private bool cachedIncremental = true;
        private readonly float[][] setAngles = new float[2][];
        private readonly double[][] setCos = new double[2][];
        private readonly double[][] setSin = new double[2][];

        public long Hits;
        public long Misses;
        public long Invalidated;
        /// <summary>Lookups that could not be cached because an underground chunk within reach was not loaded.</summary>
        public long Uncacheable;
        /// <summary>Single rays cast from the origin (new nodes, rays marked by added ground).</summary>
        public long RaysRecast;
        /// <summary>Rays marked by added ground.</summary>
        public long RaysMarked;
        /// <summary>Rays that walked on from a hit cell that had gone.</summary>
        public long RaysResumed;

        public JobRayCache(TerrainStore terrain)
        {
            this.terrain = terrain;
            cachedEpoch = terrain.ContentEpoch - terrain.CellsAdded;
            terrain.CellsChanged += OnCellsChanged;
            terrain.CellAdded += OnCellAdded;
            terrain.ChunkUnloaded += OnChunkUnloaded;
        }

        public int Count
        {
            get { return entries.Count; }
        }

        /// <summary>
        /// Rays for a stand node; computed with the same raycast and angle order as an uncached evaluation. Null when the rays
        /// could cross an underground chunk that is not loaded: the caller must then run the uncached evaluation.
        /// </summary>
        public Rays Get(int nx, int ny, double footX, double footY, float[] angles, int angleSet, double originHeight, double reach)
        {
            // Added cells are followed one by one (OnCellAdded); any other change of the epoch replaced contents wholesale.
            if (terrain.HasAddedPending)
            {
                terrain.FlushAdded();
            }
            int epoch = Incremental ? terrain.ContentEpoch - terrain.CellsAdded : terrain.ContentEpoch;
            if (reach != cachedReach || originHeight != cachedOrigin || epoch != cachedEpoch || Incremental != cachedIncremental)
            {
                Clear();
                cachedIncremental = Incremental;
                cachedReach = reach;
                cachedOrigin = originHeight;
                cachedEpoch = epoch;
                // An edit this far from a ray origin (plus the cell the test grows the edit by) cannot touch its rays.
                marginCells = (long)Math.Ceiling(reach / WorldConstants.CellSize) + 3;
            }
            int set = angleSet & 1;
            float[] known = setAngles[set];
            if (known != angles)
            {
                if (known != null)
                {
                    Clear();
                }
                setAngles[set] = angles;
                double[] c = new double[angles.Length];
                double[] sn = new double[angles.Length];
                for (int i = 0; i < angles.Length; i++)
                {
                    double rad = angles[i] * Math.PI / 180.0;
                    c[i] = Math.Cos(rad);
                    sn[i] = Math.Sin(rad);
                }
                setCos[set] = c;
                setSin[set] = sn;
            }
            long key = (DMath.PackXY(nx, ny) << 1) | (long)set;
            Rays r;
            if (entries.TryGetValue(key, out r))
            {
                Hits++;
                if (r.Dirty != 0)
                {
                    Recast(r, reach);
                }
                if (Incremental)
                {
                    Revalidate(r, reach);
                }
                return r;
            }
            double oy = footY + originHeight;
            if (!AllLoadedWithin(footX, oy, reach))
            {
                Uncacheable++;
                return null;
            }
            Misses++;
            if (entries.Count >= MaxEntries)
            {
                Clear();
            }
            r = pool.Count > 0 ? pool.Pop() : new Rays();
            r.Key = key;
            r.Count = angles.Length;
            r.OriginX = footX;
            r.OriginY = oy;
            r.Set = set;
            r.Dirty = (1 << angles.Length) - 1;
            Recast(r, reach);
            long bucket = DMath.PackXY((int)(DMath.CellOfMeters(footX) >> BucketShift), (int)(DMath.CellOfMeters(oy) >> BucketShift));
            r.Bucket = bucket;
            List<Rays> list;
            if (!buckets.TryGetValue(bucket, out list))
            {
                list = listPool.Count > 0 ? listPool.Pop() : new List<Rays>();
                buckets[bucket] = list;
            }
            list.Add(r);
            entries[key] = r;
            return r;
        }

        /// <summary>Casts the marked rays of an entry: the same origin, target and raycast as when the entry was made.</summary>
        private void Recast(Rays r, double reach)
        {
            long t0 = JobSearchStats.Timing ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            double[] c = setCos[r.Set];
            double[] sn = setSin[r.Set];
            int dirty = r.Dirty;
            for (int i = 0; i < r.Count; i++)
            {
                if ((dirty & (1 << i)) == 0)
                { continue; }
                double tx = r.OriginX + c[i] * reach;
                double ty = r.OriginY + sn[i] * reach;
                long hx;
                long hy;
                double dist;
                r.Hit[i] = TerrainQuery.Raycast(terrain, r.OriginX, r.OriginY, tx, ty, reach, out hx, out hy, out dist, out r.State[i]);
                r.HitX[i] = hx;
                r.HitY[i] = hy;
                r.Dist[i] = dist;
                RaysRecast++;
                JobSearchStats.Raycasts++;
            }
            r.Dirty = 0;
            Bound(r, reach);
            if (JobSearchStats.Timing)
            {
                JobSearchStats.RayTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            }
        }

        /// <summary>The box round every ray line of the entry as it is now.</summary>
        private void Bound(Rays r, double reach)
        {
            double[] c = setCos[r.Set];
            double[] sn = setSin[r.Set];
            double minX = r.OriginX;
            double maxX = r.OriginX;
            double minY = r.OriginY;
            double maxY = r.OriginY;
            for (int i = 0; i < r.Count; i++)
            {
                double len = r.Hit[i] ? r.Dist[i] : reach;
                double ex = r.OriginX + c[i] * len;
                double ey = r.OriginY + sn[i] * len;
                if (ex < minX)
                {
                    minX = ex;
                }
                else if (ex > maxX)
                {
                    maxX = ex;
                }
                if (ey < minY)
                {
                    minY = ey;
                }
                else if (ey > maxY)
                {
                    maxY = ey;
                }
            }
            r.MinX = minX;
            r.MaxX = maxX;
            r.MinY = minY;
            r.MaxY = maxY;
        }

        /// <summary>
        /// A ray whose hit cell is no longer solid walks on from that cell. Rays without a hit, and hits that still stand,
        /// are what a new raycast would give: ground on their line can only have gone (added ground marks the ray, Recast).
        /// </summary>
        private void Revalidate(Rays r, double reach)
        {
            bool changed = false;
            for (int i = 0; i < r.Count; i++)
            {
                if (!r.Hit[i] || terrain.IsSolid(r.HitX[i], r.HitY[i]))
                { continue; }
                long t0 = JobSearchStats.Timing ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                long hx;
                long hy;
                double dist;
                r.Hit[i] = TerrainQuery.RayResume(terrain, ref r.State[i], reach, out hx, out hy, out dist);
                r.HitX[i] = hx;
                r.HitY[i] = hy;
                r.Dist[i] = dist;
                RaysResumed++;
                changed = true;
                if (JobSearchStats.Timing)
                {
                    JobSearchStats.RayTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                }
            }
            if (changed)
            {
                Bound(r, reach);
            }
        }

        /// <summary>
        /// True if every underground chunk touching the square the rays can visit (origin +- reach, plus one cell for the last
        /// DDA step) is loaded. Chunks at or above the surface are always air, loaded or not, so they never change a ray.
        /// </summary>
        private bool AllLoadedWithin(double ox, double oy, double reach)
        {
            long y0 = DMath.CellOfMeters(oy - reach) - 1;
            if (y0 >= 0)
            { return true; }
            long y1 = Math.Min(DMath.CellOfMeters(oy + reach) + 1, -1);
            long x0 = DMath.CellOfMeters(ox - reach) - 1;
            long x1 = DMath.CellOfMeters(ox + reach) + 1;
            int cx0 = (int)(x0 >> WorldConstants.ChunkShift);
            int cx1 = (int)(x1 >> WorldConstants.ChunkShift);
            int cy0 = (int)(y0 >> WorldConstants.ChunkShift);
            int cy1 = (int)(y1 >> WorldConstants.ChunkShift);
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    TerrainChunk ch = terrain.GetChunkOrNull(new ChunkCoord(cx, cy));
                    if (ch == null || !ch.Loaded)
                    { return false; }
                }
            }
            return true;
        }

        private void OnCellsChanged(long minX, long minY, long maxX, long maxY)
        {
            if (entries.Count == 0)
            { return; }
            if (Incremental)
            { return; }
            JobSearchStats.InvalidateCalls++;
            long t0 = JobSearchStats.Timing ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            DropChanged(minX, minY, maxX, maxY);
            if (JobSearchStats.Timing)
            {
                JobSearchStats.InvalidateTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            }
        }

        private void OnCellAdded(long minX, long minY, long maxX, long maxY)
        {
            if (!Incremental || entries.Count == 0)
            { return; }
            JobSearchStats.InvalidateCalls++;
            long t0 = JobSearchStats.Timing ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            MarkChanged(minX, minY, maxX, maxY);
            if (JobSearchStats.Timing)
            {
                JobSearchStats.InvalidateTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            }
        }

        private void OnChunkUnloaded(long minX, long minY, long maxX, long maxY)
        {
            if (entries.Count == 0)
            { return; }
            DropChanged(minX, minY, maxX, maxY);
        }

        /// <summary>
        /// Marks the rays whose line (origin to hit, or to the end of the reach) touches the rectangle of added ground grown
        /// by one cell. The raycast reads only cells that line crosses, the last of them the hit cell, whose near side the
        /// line ends on: a rectangle one cell larger than the edit holds every cell of it and every point of their borders.
        /// A ray that is not marked crosses none of the added cells, so it is still what a new raycast gives.
        /// </summary>
        private void MarkChanged(long minX, long minY, long maxX, long maxY)
        {
            double cs = WorldConstants.CellSize;
            double rx0 = (minX - 1) * cs;
            double ry0 = (minY - 1) * cs;
            double rx1 = (maxX + 2) * cs;
            double ry1 = (maxY + 2) * cs;
            double reach = cachedReach;
            long bx0 = (minX - marginCells) >> BucketShift;
            long bx1 = (maxX + marginCells) >> BucketShift;
            long by0 = (minY - marginCells) >> BucketShift;
            long by1 = (maxY + marginCells) >> BucketShift;
            if ((bx1 - bx0 + 1) * (by1 - by0 + 1) > buckets.Count)
            {
                foreach (KeyValuePair<long, List<Rays>> kv in buckets)
                {
                    long bx = DMath.UnpackX(kv.Key);
                    long by = DMath.UnpackY(kv.Key);
                    if (bx >= bx0 && bx <= bx1 && by >= by0 && by <= by1)
                    {
                        MarkList(kv.Value, rx0, ry0, rx1, ry1, reach);
                    }
                }
                return;
            }
            for (long by = by0; by <= by1; by++)
            {
                for (long bx = bx0; bx <= bx1; bx++)
                {
                    List<Rays> list;
                    if (buckets.TryGetValue(DMath.PackXY((int)bx, (int)by), out list))
                    {
                        MarkList(list, rx0, ry0, rx1, ry1, reach);
                    }
                }
            }
        }

        private void MarkList(List<Rays> list, double rx0, double ry0, double rx1, double ry1, double reach)
        {
            for (int n = 0; n < list.Count; n++)
            {
                Rays r = list[n];
                if (r.MaxX < rx0 || r.MinX > rx1 || r.MaxY < ry0 || r.MinY > ry1)
                { continue; }
                double ox = r.OriginX;
                double oy = r.OriginY;
                double[] c = setCos[r.Set];
                double[] sn = setSin[r.Set];
                int all = (1 << r.Count) - 1;
                int dirty = r.Dirty;
                if (dirty == all)
                { continue; }
                for (int i = 0; i < r.Count; i++)
                {
                    if ((dirty & (1 << i)) != 0)
                    { continue; }
                    // The raycast stops at t = Dist on a hit and looks no further than t = reach without one.
                    double len = r.Hit[i] ? r.Dist[i] : reach;
                    if (SegmentTouches(ox, oy, c[i], sn[i], len, rx0, ry0, rx1, ry1))
                    {
                        dirty |= 1 << i;
                        RaysMarked++;
                    }
                }
                r.Dirty = dirty;
            }
        }

        /// <summary>The line from (ox, oy) along (dx, dy) for len metres has a point in the closed rectangle (slab test).</summary>
        private static bool SegmentTouches(double ox, double oy, double dx, double dy, double len, double x0, double y0, double x1, double y1)
        {
            double tMin = 0.0;
            double tMax = len;
            if (dx > 1e-12 || dx < -1e-12)
            {
                double a = (x0 - ox) / dx;
                double b = (x1 - ox) / dx;
                if (a > b)
                {
                    double t = a;
                    a = b;
                    b = t;
                }
                if (a > tMin)
                {
                    tMin = a;
                }
                if (b < tMax)
                {
                    tMax = b;
                }
            }
            else if (ox < x0 || ox > x1)
            { return false; }
            if (tMin > tMax)
            { return false; }
            if (dy > 1e-12 || dy < -1e-12)
            {
                double a = (y0 - oy) / dy;
                double b = (y1 - oy) / dy;
                if (a > b)
                {
                    double t = a;
                    a = b;
                    b = t;
                }
                if (a > tMin)
                {
                    tMin = a;
                }
                if (b < tMax)
                {
                    tMax = b;
                }
            }
            else if (oy < y0 || oy > y1)
            { return false; }
            return tMin <= tMax;
        }

        /// <summary>Drops every entry whose ray origin lies within reach of the cells (whole buckets, conservatively).</summary>
        private void DropChanged(long minX, long minY, long maxX, long maxY)
        {
            long bx0 = (minX - marginCells) >> BucketShift;
            long bx1 = (maxX + marginCells) >> BucketShift;
            long by0 = (minY - marginCells) >> BucketShift;
            long by1 = (maxY + marginCells) >> BucketShift;
            if ((bx1 - bx0 + 1) * (by1 - by0 + 1) > buckets.Count)
            {
                bucketScratch.Clear();
                foreach (KeyValuePair<long, List<Rays>> kv in buckets)
                {
                    long bx = DMath.UnpackX(kv.Key);
                    long by = DMath.UnpackY(kv.Key);
                    if (bx >= bx0 && bx <= bx1 && by >= by0 && by <= by1)
                    {
                        bucketScratch.Add(kv.Key);
                    }
                }
                for (int i = 0; i < bucketScratch.Count; i++)
                {
                    DropBucket(bucketScratch[i]);
                }
                return;
            }
            for (long by = by0; by <= by1; by++)
            {
                for (long bx = bx0; bx <= bx1; bx++)
                {
                    DropBucket(DMath.PackXY((int)bx, (int)by));
                }
            }
        }

        private void DropBucket(long bucket)
        {
            List<Rays> list;
            if (!buckets.TryGetValue(bucket, out list))
            { return; }
            for (int i = 0; i < list.Count; i++)
            {
                entries.Remove(list[i].Key);
                pool.Push(list[i]);
                Invalidated++;
            }
            list.Clear();
            buckets.Remove(bucket);
            listPool.Push(list);
        }

        public void Clear()
        {
            foreach (KeyValuePair<long, List<Rays>> kv in buckets)
            {
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    pool.Push(kv.Value[i]);
                }
                kv.Value.Clear();
                listPool.Push(kv.Value);
            }
            buckets.Clear();
            entries.Clear();
        }
    }
}
