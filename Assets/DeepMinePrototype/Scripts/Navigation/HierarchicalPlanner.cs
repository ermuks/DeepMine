using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// Hierarchical path planner (HPA*-style, exact at reference speeds). Clusters are nav chunks (32 x 32 nav cells = 3.2 m).
    ///
    /// Abstract graph, built lazily and cached per cluster:
    ///   - Exits: nodes with at least one move that leaves the cluster (walk/climb/step, long falls, jumps).
    ///   - Source trees: for an entry node, a cluster-restricted Dijkstra (reference speeds) with parent links, reduced to
    ///     one abstract edge per distinct target (best exit + cross move into a neighbour cluster). A shaft cluster whose 64 wall nodes all fall to the same landing yields one edge, not 64.
    ///     Costs keep walk/climb/fixed components, so the same cached tree is re-costed exactly for any agent speed,
    ///     and every agent entering at the same node shares it.
    /// The abstract search runs only over Entry states (nodes reached by a cross move, the start).
    /// Goal clusters use a query-specific local search with the query's own speeds and goal test.
    ///
    /// Invalidation is local: NavGrid reports the rectangle whose node flags may have changed; only clusters whose edges look
    /// into it are rebuilt. A fall registry dirties clusters whose long falls cross or land in a changed cluster. Memory is bounded by an LRU cap on cached source trees.
    /// </summary>
    public sealed partial class HierarchicalPlanner
    {
        private const int CS = WorldConstants.NavChunkSize;
        private const int Shift = WorldConstants.NavChunkShift;
        private const int Mask = WorldConstants.NavChunkMask;
        private const int Cells = CS * CS;
        private const float Step = (float)WorldConstants.NavCellMeters;

        private const byte TEntry = 0;
        private const byte TGoal = 3;

        private struct CrossEdge
        {
            public int Tx;
            public int Ty;
            public StepKind Kind;
            public float WalkM;
            public float ClimbM;
            public float FixedS;
            public byte JumpMask;
        }

        /// <summary>A jump edge found by the exit scan (inside or leaving the cluster), kept so tree builds never trace again.</summary>
        private struct JumpMove
        {
            public short Li;
            public int Tx;
            public int Ty;
            public float WalkM;
            public float FixedS;
            public byte Mask;
        }

        /// <summary>One abstract edge out of a source tree: the best (exit, cross move) to one target node.</summary>
        internal struct Target
        {
            public long Key;
            public float SearchCost;
            public float W;
            public float C;
            public float F;
            public short Via;
            public byte Kind;
        }

        private sealed class Cluster
        {
            public int Cx;
            public int Cy;
            public long Key;
            public int Version;
            public bool Built;
            public bool OpenWallRoom;
            public long LastUsed;
            public long LastUsedAge;
            public short[] ExitSlot;
            public readonly List<int> CrossStart = new List<int>();
            public readonly List<int> CrossCount = new List<int>();
            public readonly List<CrossEdge> Cross = new List<CrossEdge>();
            public readonly Dictionary<int, SourceTree> Trees = new Dictionary<int, SourceTree>();
            public readonly List<long> FallTargets = new List<long>();
            public int ExitCount;
            // Jump edges (NavJumps). ClassSplit: some edge here is not landed by every load band, so trees are kept per band.
            public readonly List<JumpMove> Jumps = new List<JumpMove>();
            public bool ClassSplit;
            // Nav rectangle the jump looks of this cluster's nodes may read (take-off nodes without a Walk move to a side).
            public bool JumpReads;
            public int JumpX0;
            public int JumpY0;
            public int JumpX1;
            public int JumpY1;
            public readonly List<long> JumpTargets = new List<long>();
            // Goal field (see HierarchicalPlanner.Field.cs)
            public bool InField;
            public bool FieldQueued;
            public bool FieldSourcesValid;
            public bool FieldSourcesIncluded;
            public readonly List<int> FieldNodes = new List<int>();
            public readonly List<long> FieldSources = new List<long>();
        }

        internal sealed class SourceTree
        {
            public VectorFan Fan;
            public int Version;
            public int SrcLi;
            public readonly short[] Parent = new short[Cells];
            public readonly byte[] Kind = new byte[Cells];
            public Target[] Targets = new Target[8];
            public int TargetCount;

            public void Prepare()
            {
                Fan = null;
                TargetCount = 0;
                for (int i = 0; i < Cells; i++)
                {
                    Parent[i] = -1;
                }
            }

            public int AddTarget()
            {
                if (TargetCount == Targets.Length)
                {
                    Array.Resize(ref Targets, Targets.Length * 2);
                }
                return TargetCount++;
            }
        }

        internal struct AState
        {
            public long Key;
            public byte Type;
            public bool Closed;
            public bool GoalTree;
            public short Via;
            public int Parent;
            public float G;
            public StepKind Kind;
        }

        /// <summary>Per-query search state (pooled).</summary>
        internal sealed class QueryState
        {
            public readonly List<AState> States = new List<AState>(512);
            public readonly Dictionary<long, int> Entries = new Dictionary<long, int>(256, WaypointComparer.Instance);
            public readonly List<KeyValuePair<float, int>> Heap = new List<KeyValuePair<float, int>>(512);
            public readonly HashSet<long> GoalClusters = new HashSet<long>();
            public readonly Dictionary<long, SourceTree> GoalTrees = new Dictionary<long, SourceTree>();
            public int GoalState = -1;
            public int Restarts;
            public bool FieldActive;
            public int Work;
            public int Pops;
            public float FieldFactor;
            public float SecX;
            public float SecUp;
            public float SecDown;
            public int BoundFieldVersion = -1;
            public int BoundSeen;
            public readonly List<int> BoundRects = new List<int>();
            public readonly List<float> BoundLB = new List<float>();

            public void Reset()
            {
                States.Clear();
                Entries.Clear();
                Heap.Clear();
                GoalState = -1;
            }
        }

        private struct EdgeProbe : INavEdgeSink
        {
            public int Tx;
            public int Ty;
            public byte Bit;
            public bool Found;

            public void OnEdge(ref NavEdge e)
            {
                if (e.Kind == StepKind.Jump && (e.JumpMask & Bit) == 0)
                { return; }
                if (e.Tx == Tx && e.Ty == Ty)
                {
                    Found = true;
                }
            }
        }

        private readonly NavGrid nav;
        private readonly PathEngine physics;
        private readonly float refWalk;
        private readonly float refClimb;
        private readonly Dictionary<long, Cluster> clusters = new Dictionary<long, Cluster>();
        /// <summary>Where a source cluster's falls read a crossed cluster: column bits and row span (absolute nav rows).</summary>
        private struct FallFootprint
        {
            public uint Cols;
            public int YMin;
            public int YMax;
        }

        private readonly Dictionary<long, Dictionary<long, FallFootprint>> fallDependents = new Dictionary<long, Dictionary<long, FallFootprint>>();
        /// <summary>Cluster key -> clusters whose jump looks read cells of it (their JumpX0..JumpY1 rectangle reaches in).</summary>
        private readonly Dictionary<long, List<long>> jumpDependents = new Dictionary<long, List<long>>();
        private readonly HashSet<long> clustersWithJumpReads = new HashSet<long>();
        private int jumpDependentCount;
        // Load band of the search in progress (a query's, or Light for the goal field: the most edges = an admissible field).
        private int curClass;
        private byte curBit = 1;
        private int buildWork;
        private readonly Stack<SourceTree> treePool = new Stack<SourceTree>();
        private readonly Stack<QueryState> statePool = new Stack<QueryState>();
        private readonly List<long> longScratch = new List<long>();
        private readonly List<long> dirtyScratch = new List<long>();
        private readonly List<int> chainScratch = new List<int>();
        private readonly List<short> liScratch = new List<short>();
        private readonly List<Cluster> evictScratch = new List<Cluster>();
        private readonly Dictionary<long, int> nodeTargetIndex = new Dictionary<long, int>(64, WaypointComparer.Instance);
        private static readonly Comparison<Cluster> ByLastUsed = (a, b) => a.LastUsed.CompareTo(b.LastUsed);
        // Cluster versions come from one counter, so a cluster rebuilt after eviction never matches trees made before.
        private int versionSeed;
        private readonly List<long> clusterSweepKeys = new List<long>();
        private int clusterSweepPos;

        /// <summary>Above this many clusters, the least recently used ones older than ClusterMinAge are evicted (rebuilt on demand).</summary>
        public int ClusterSoftCap = 12000;
        public int ClusterMinAge = 300;
        public long ClustersEvicted;
        /// <summary>Clock for eviction ages, set by the owner (GameWorld: tenths of a second of sim time).</summary>
        public long AgeClock;
        private bool clusterSweeping;
        private bool clusterPassActive;
        private int clusterPassEvicted;
        private long clusterCutoff;
        private long clusterCooldownUntil = long.MinValue;
        private long[] clusterAgeScratch = new long[0];
        private Cluster lastCluster;

        private readonly float[] dist = new float[Cells];
        private readonly float[] accW = new float[Cells];
        private readonly float[] accC = new float[Cells];
        private readonly float[] accF = new float[Cells];
        private readonly int[] seen = new int[Cells];
        private readonly int[] closed = new int[Cells];
        private int stamp;
        private float[] heapKey = new float[4096];
        private short[] heapVal = new short[4096];
        private int heapCount;

        public int MaxTrees = 6000;
        public long Frame;
        public int TreeCount;
        public long Queries;
        public long AbstractExpansions;
        /// <summary>Logical work, including expansions avoided by vector routes, for deterministic scheduling.</summary>
        public long LocalExpansions;
        public long TreeHits;
        public long TreeMisses;
        public long ClusterBuilds;
        public long ClustersDirtied;
        public long Restarts;
        public long Reopened;

        public HierarchicalPlanner(NavGrid nav, PathEngine physics, float referenceWalk, float climbFactor)
        {
            this.nav = nav;
            this.physics = physics;
            refWalk = referenceWalk;
            refClimb = referenceWalk * climbFactor;
            nav.DerivedChanged += OnDerivedChanged;
        }

        public int ClusterCount
        {
            get { return clusters.Count; }
        }

        public static long ClusterKeyOfNode(int nx, int ny)
        {
            return DMath.PackXY(nx >> Shift, ny >> Shift);
        }

        public void Clear()
        {
            foreach (Cluster c in clusters.Values)
            {
                ReleaseTrees(c);
            }
            clusters.Clear();
            Array.Clear(groundPages, 0, groundPages.Length);
            EndClusterSweep();
            fallDependents.Clear();
            jumpDependents.Clear();
            jumpDependentCount = 0;
            clustersWithJumpReads.Clear();
            lastCluster = null;
            FieldReset();
        }

        // ------------------------------------------------------------------ invalidation

        // A direct-mapped window keeps memory bounded even in a very deep mine.
        // Collisions only discard cached moves. Search trees and work units are unchanged.
        private const int WindowShift = 3;
        private const int WindowSide = 1 << WindowShift;
        private readonly NavEdges.GroundPage[] groundPages = new NavEdges.GroundPage[WindowSide * WindowSide];

        private static int PageIndex(int cx, int cy)
        {
            // Offset each band so deep vertical shafts use the whole window.
            int column = cx + (cy >> WindowShift);
            return (cy & (WindowSide - 1)) * WindowSide + (column & (WindowSide - 1));
        }

        private NavEdges.GroundPage GetGroundPage(Cluster c)
        {
            int slot = PageIndex(c.Cx, c.Cy);
            NavEdges.GroundPage page = groundPages[slot];
            if (page == null)
            {
                page = groundPages[slot] = new NavEdges.GroundPage();
                page.Reset(c.Key);
            }
            else if (page.Key != c.Key)
            {
                page.Reset(c.Key);
            }
            return page;
        }

        private void InvalidateGround(int x0, int y0, int x1, int y1)
        {
            for (int cy = y0 >> Shift; cy <= y1 >> Shift; cy++)
            {
                for (int cx = x0 >> Shift; cx <= x1 >> Shift; cx++)
                {
                    NavEdges.GroundPage page = groundPages[PageIndex(cx, cy)];
                    if (page == null || page.Key != DMath.PackXY(cx, cy))
                    { continue; }
                    int x = cx << Shift;
                    int y = cy << Shift;
                    page.Invalidate(Math.Max(0, x0 - x), Math.Max(0, y0 - y),
                        Math.Min(Mask, x1 - x), Math.Min(Mask, y1 - y));
                }
            }
        }

        private void OnDerivedChanged(int nx0, int ny0, int nx1, int ny1)
        {
            // Wall steps can read two cells away and step-ups read three above.
            // A remote landing never invalidates these local decisions: every
            // fall and jump is evaluated against the live grid.
            InvalidateGround(nx0 - 2, ny0 - 3, nx1 + 2, ny1 + 2);
            // Keep the original search-tree invalidation and work schedule independent of page reuse.
            int cx0 = (nx0 - 1) >> Shift;
            int cx1 = (nx1 + 1) >> Shift;
            int cy0 = (ny0 - 3) >> Shift;
            int cy1 = (ny1 + 1) >> Shift;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    long key = DMath.PackXY(cx, cy);
                    MarkDirty(key);
                    PropagateFalls(key, nx0, ny0, nx1, ny1);
                }
            }
            if (jumpDependentCount == 0)
            { return; }
            // Jump looks read farther than a ground move: clusters registered on the changed cells' own clusters follow.
            for (int cy = ny0 >> Shift; cy <= ny1 >> Shift; cy++)
            {
                for (int cx = nx0 >> Shift; cx <= nx1 >> Shift; cx++)
                {
                    PropagateJumps(DMath.PackXY(cx, cy), nx0, ny0, nx1, ny1);
                }
            }
        }

        private void PropagateJumps(long key, int nx0, int ny0, int nx1, int ny1)
        {
            List<long> deps;
            if (!jumpDependents.TryGetValue(key, out deps) || deps.Count == 0)
            { return; }
            dirtyScratch.Clear();
            int bx0 = int.MaxValue;
            int by0 = int.MaxValue;
            int bx1 = int.MinValue;
            int by1 = int.MinValue;
            for (int i = 0; i < deps.Count; i++)
            {
                Cluster c;
                if (!clusters.TryGetValue(deps[i], out c) || !c.Built || !c.JumpReads)
                { continue; }
                if (c.JumpX0 > nx1 || c.JumpX1 < nx0 || c.JumpY0 > ny1 || c.JumpY1 < ny0)
                { continue; }
                dirtyScratch.Add(deps[i]);
                bx0 = Math.Min(bx0, c.Cx);
                by0 = Math.Min(by0, c.Cy);
                bx1 = Math.Max(bx1, c.Cx);
                by1 = Math.Max(by1, c.Cy);
            }
            if (dirtyScratch.Count == 0)
            { return; }
            FieldNoteRect(bx0, by0, bx1, by1);
            fieldSuppressBound = true;
            for (int i = 0; i < dirtyScratch.Count; i++)
            {
                MarkDirty(dirtyScratch[i]);
            }
            fieldSuppressBound = false;
        }

        private void UnregisterJumpReads(Cluster c)
        {
            for (int i = 0; i < c.JumpTargets.Count; i++)
            {
                List<long> deps;
                if (jumpDependents.TryGetValue(c.JumpTargets[i], out deps) && deps.Remove(c.Key))
                {
                    jumpDependentCount--;
                }
            }
            c.JumpTargets.Clear();
            c.JumpReads = false;
            clustersWithJumpReads.Remove(c.Key);
        }

        private void RegisterJumpReads(Cluster c)
        {
            clustersWithJumpReads.Add(c.Key);
            for (int cy = c.JumpY0 >> Shift; cy <= c.JumpY1 >> Shift; cy++)
            {
                for (int cx = c.JumpX0 >> Shift; cx <= c.JumpX1 >> Shift; cx++)
                {
                    long key = DMath.PackXY(cx, cy);
                    if (key == c.Key)
                    { continue; }
                    List<long> deps;
                    if (!jumpDependents.TryGetValue(key, out deps))
                    {
                        deps = new List<long>(4);
                        jumpDependents[key] = deps;
                    }
                    deps.Add(c.Key);
                    jumpDependentCount++;
                    c.JumpTargets.Add(key);
                }
            }
        }

        private void SetClass(LoadClass c)
        {
            curClass = (int)c;
            curBit = (byte)(1 << curClass);
        }

        // A "no jumps" query (WP5 fallback) is a fourth band whose bit no jump edge carries: every jump move is masked.
        private const int NoJumpClass = 3;

        private void SetClassOf(PathQuery q)
        {
            if (q.AllowJumps)
            {
                SetClass(q.JumpClass);
                return;
            }
            curClass = NoJumpClass;
            curBit = 0;
        }

        /// <summary>
        /// Trees of a cluster whose jump edges depend on the load band are kept per band; all others are shared. A no-jump
        /// search keeps its own trees only in clusters that hold a jump move.
        /// </summary>
        private int TreeKey(Cluster c, int li)
        {
            if (curBit == 0)
            {
                return c.Jumps.Count > 0 ? li | (NoJumpClass << (Shift * 2)) : li;
            }
            return c.ClassSplit ? li | (curClass << (Shift * 2)) : li;
        }

        private void MarkDirty(long key)
        {
            FieldNoteDirty(key);
            Cluster c;
            if (clusters.TryGetValue(key, out c) && c.Built)
            {
                c.Built = false;
                c.Version = ++versionSeed;
                ClustersDirtied++;
                ReleaseTrees(c);
            }
        }

        /// <summary>
        /// Dirties source clusters whose falls read the changed cells of cluster key: same column and row span only, so
        /// digging beside a shaft does not rebuild every wall cluster above it. The goal field gets one bounding rectangle.
        /// </summary>
        private void PropagateFalls(long key, int nx0, int ny0, int nx1, int ny1)
        {
            Dictionary<long, FallFootprint> deps;
            if (!fallDependents.TryGetValue(key, out deps) || deps.Count == 0)
            { return; }
            int x0 = DMath.UnpackX(key) << Shift;
            int lo = Math.Max(nx0, x0) - x0;
            int hi = Math.Min(nx1, x0 + CS - 1) - x0;
            if (lo > hi)
            { return; }
            uint mask = hi - lo + 1 >= 32 ? 0xFFFFFFFFu : ((1u << (hi - lo + 1)) - 1u) << lo;
            dirtyScratch.Clear();
            foreach (KeyValuePair<long, FallFootprint> kv in deps)
            {
                FallFootprint fp = kv.Value;
                if ((fp.Cols & mask) != 0 && fp.YMin <= ny1 && fp.YMax >= ny0)
                {
                    dirtyScratch.Add(kv.Key);
                }
            }
            if (dirtyScratch.Count == 0)
            { return; }
            int bx0 = int.MaxValue;
            int by0 = int.MaxValue;
            int bx1 = int.MinValue;
            int by1 = int.MinValue;
            for (int i = 0; i < dirtyScratch.Count; i++)
            {
                int cx = DMath.UnpackX(dirtyScratch[i]);
                int cy = DMath.UnpackY(dirtyScratch[i]);
                bx0 = Math.Min(bx0, cx);
                by0 = Math.Min(by0, cy);
                bx1 = Math.Max(bx1, cx);
                by1 = Math.Max(by1, cy);
            }
            FieldNoteRect(bx0, by0, bx1, by1);
            fieldSuppressBound = true;
            for (int i = 0; i < dirtyScratch.Count; i++)
            {
                MarkDirty(dirtyScratch[i]);
            }
            fieldSuppressBound = false;
        }

        private void ReleaseTrees(Cluster c)
        {
            foreach (SourceTree t in c.Trees.Values)
            {
                treePool.Push(t);
                TreeCount--;
            }
            c.Trees.Clear();
        }

        // ------------------------------------------------------------------ cluster build

        /// <summary>
        /// Budgeted LRU sweep (call once per frame). Only runs above ClusterSoftCap; evicts clusters not used for
        /// ClusterMinAgeFrames down to 7/8 of the cap. Clusters the goal field references are kept. Queries in flight hold
        /// only keys, and a cluster rebuilt later gets a fresh version, so their cached segments are recomputed, never reused.
        /// </summary>
        public int EvictClusters(int budget)
        {
            int target = ClusterSoftCap - ClusterSoftCap / 8;
            if (!clusterSweeping)
            {
                if (clusters.Count <= ClusterSoftCap || AgeClock < clusterCooldownUntil)
                { return 0; }
                clusterSweeping = true;
                clusterPassActive = false;
                clusterSweepPos = clusterSweepKeys.Count;
            }
            if (clusters.Count <= target)
            {
                EndClusterSweep();
                return 0;
            }
            if (clusterSweepPos >= clusterSweepKeys.Count)
            {
                if (clusterPassActive && clusterPassEvicted == 0)
                {
                    EndClusterSweep();
                    clusterCooldownUntil = AgeClock + Math.Max(1, ClusterMinAge / 2);
                    return 0;
                }
                TakeClusterSnapshot(target);
            }
            int evicted = 0;
            int examined = 0;
            while (clusterSweepPos < clusterSweepKeys.Count && examined < budget && clusters.Count > target)
            {
                long key = clusterSweepKeys[clusterSweepPos++];
                examined++;
                Cluster c;
                if (!clusters.TryGetValue(key, out c))
                { continue; }
                if (c.InField || c.FieldQueued || c.FieldNodes.Count > 0 || c.LastUsedAge > clusterCutoff)
                { continue; }
                EvictCluster(c);
                evicted++;
            }
            clusterPassEvicted += evicted;
            return evicted;
        }

        private void TakeClusterSnapshot(int target)
        {
            int n = clusters.Count;
            if (clusterAgeScratch.Length < n)
            {
                clusterAgeScratch = new long[Math.Max(n, clusterAgeScratch.Length * 2)];
            }
            clusterSweepKeys.Clear();
            int i = 0;
            foreach (KeyValuePair<long, Cluster> kv in clusters)
            {
                clusterSweepKeys.Add(kv.Key);
                clusterAgeScratch[i++] = kv.Value.LastUsedAge;
            }
            int excess = Math.Max(1, n - target);
            long kth = DMath.SelectKth(clusterAgeScratch, n, Math.Min(n - 1, excess - 1));
            clusterCutoff = Math.Min(kth, AgeClock - ClusterMinAge);
            clusterSweepPos = 0;
            clusterPassActive = true;
            clusterPassEvicted = 0;
        }

        private void EndClusterSweep()
        {
            clusterSweeping = false;
            clusterPassActive = false;
            clusterSweepKeys.Clear();
            clusterSweepPos = 0;
        }

        private void EvictCluster(Cluster c)
        {
            ReleaseTrees(c);
            for (int i = 0; i < c.FallTargets.Count; i++)
            {
                Dictionary<long, FallFootprint> deps;
                if (fallDependents.TryGetValue(c.FallTargets[i], out deps))
                {
                    deps.Remove(c.Key);
                    if (deps.Count == 0)
                    {
                        fallDependents.Remove(c.FallTargets[i]);
                    }
                }
            }
            if (c.JumpReads)
            {
                UnregisterJumpReads(c);
            }
            clusters.Remove(c.Key);
            if (lastCluster == c)
            {
                lastCluster = null;
            }
            ClustersEvicted++;
        }

        private Cluster GetCluster(long key)
        {
            if (lastCluster != null && lastCluster.Key == key)
            { return lastCluster; }
            Cluster c;
            if (!clusters.TryGetValue(key, out c))
            {
                c = new Cluster();
                c.Key = key;
                c.Cx = DMath.UnpackX(key);
                c.Cy = DMath.UnpackY(key);
                c.Version = ++versionSeed;
                clusters[key] = c;
            }
            lastCluster = c;
            return c;
        }

        private readonly int[] lastFallY = new int[CS + 2];

        private struct ExitScanSink : INavEdgeSink
        {
            public HierarchicalPlanner Planner;
            public Cluster C;
            public int SrcY;
            private ulong seenColumns;
            public int SrcLi;

            public void OnEdge(ref NavEdge e)
            {
                if (e.Kind == StepKind.Jump)
                {
                    C.Jumps.Add(new JumpMove { Li = (short)SrcLi, Tx = e.Tx, Ty = e.Ty, WalkM = e.WalkM, FixedS = e.FixedS, Mask = e.JumpMask });
                    if (e.JumpMask != JumpEdgeRules.AllClasses)
                    {
                        C.ClassSplit = true;
                    }
                }
                if ((e.Tx >> Shift) == C.Cx && (e.Ty >> Shift) == C.Cy)
                { return; }
                C.Cross.Add(new CrossEdge { Tx = e.Tx, Ty = e.Ty, Kind = e.Kind, WalkM = e.WalkM, ClimbM = e.ClimbM, FixedS = e.FixedS, JumpMask = e.JumpMask });
                if (e.Kind != StepKind.Fall)
                { return; }
                // A fall stops at the first supported (wall-grab) or blocked cell, so the landing depends on the whole column:
                // the source cluster listens to every cluster the column crosses, down to the one under the landing.
                int cx = e.Tx >> Shift;
                uint bit = 1u << (e.Tx & Mask);
                // For a repeated landing, lower clusters have already registered
                // the identical column and row range. The neighbouring top cluster
                // still needs its upper bound extended as the scan moves upwards.
                int column = e.Tx - (C.Cx << Shift) + 1;
                ulong flag = 1UL << column;
                int first = (e.Ty - 1) >> Shift;
                if ((seenColumns & flag) != 0 && Planner.lastFallY[column] == e.Ty)
                {
                    if (cx == C.Cx) return;
                    first = C.Cy;
                }
                seenColumns |= flag;
                Planner.lastFallY[column] = e.Ty;
                for (int cy = first; cy <= C.Cy; cy++)
                {
                    int rowLo = Math.Max(e.Ty - 1, cy << Shift);
                    int rowHi = Math.Min(SrcY, (cy << Shift) + CS - 1);
                    Planner.RegisterFall(C, DMath.PackXY(cx, cy), bit, rowLo, rowHi);
                }
            }
        }

        private void RegisterFall(Cluster source, long crossedKey, uint colBit, int rowLo, int rowHi)
        {
            if (crossedKey == source.Key)
            { return; }
            Dictionary<long, FallFootprint> deps;
            if (!fallDependents.TryGetValue(crossedKey, out deps))
            {
                deps = new Dictionary<long, FallFootprint>();
                fallDependents[crossedKey] = deps;
            }
            FallFootprint fp;
            if (deps.TryGetValue(source.Key, out fp))
            {
                fp.Cols |= colBit;
                fp.YMin = Math.Min(fp.YMin, rowLo);
                fp.YMax = Math.Max(fp.YMax, rowHi);
                deps[source.Key] = fp;
                return;
            }
            deps[source.Key] = new FallFootprint { Cols = colBit, YMin = rowLo, YMax = rowHi };
            source.FallTargets.Add(crossedKey);
        }

        private Cluster EnsureBuilt(long key)
        {
            Cluster c = GetCluster(key);
            c.LastUsed = Frame;
            c.LastUsedAge = AgeClock;
            if (c.Built)
            { return c; }
            Build(c);
            return c;
        }

        private void Build(Cluster c)
        {
            ClusterBuilds++;
            for (int i = 0; i < c.FallTargets.Count; i++)
            {
                Dictionary<long, FallFootprint> deps;
                if (fallDependents.TryGetValue(c.FallTargets[i], out deps))
                {
                    deps.Remove(c.Key);
                }
            }
            long rows0 = nav.LandingRowsScanned;
            int scanned = 0;
            c.FallTargets.Clear();
            if (c.JumpReads)
            {
                UnregisterJumpReads(c);
            }
            c.Jumps.Clear();
            c.ClassSplit = false;
            JumpEdgeRules jumpRules = nav.Jumps != null && nav.Jumps.Enabled ? nav.Jumps : null;
            c.ExitCount = 0;
            c.CrossStart.Clear();
            c.CrossCount.Clear();
            c.Cross.Clear();
            if (c.ExitSlot == null)
            {
                c.ExitSlot = new short[Cells];
            }
            for (int i = 0; i < Cells; i++)
            {
                c.ExitSlot[i] = -1;
            }
            NavEdges.GroundPage moves = GetGroundPage(c);
            ExitScanSink sink = new ExitScanSink { Planner = this, C = c };
            int x0 = c.Cx << Shift;
            int y0 = c.Cy << Shift;
            for (int r = 0; r < CS; r++)
            {
                uint bits = nav.ValidRowBits(c.Cx, c.Cy, r);
                while (bits != 0)
                {
                    int b = LowestBit(bits);
                    bits &= bits - 1;
                    int x = x0 + b;
                    int y = y0 + r;
                    int crossBefore = c.Cross.Count;
                    sink.SrcY = y;
                    sink.SrcLi = b | (r << Shift);
                    scanned++;
                    long looked0 = jumpRules != null ? jumpRules.Looked : 0L;
                    int open = moves.Visit(nav, physics, x, y, sink.SrcLi, ref sink, int.MinValue);
                    if (open != 0) NavEdges.Jumps(nav, physics, x, y, ref sink, open);
                    if (jumpRules != null && jumpRules.Looked != looked0)
                    {
                        // This node looked at a jump (taken or not): what it read may change the answer later.
                        int jx0 = x - jumpRules.ReachCols;
                        int jx1 = x + jumpRules.ReachCols;
                        int jy0 = y - jumpRules.ReachDown;
                        int jy1 = y + jumpRules.ReachUp;
                        if (!c.JumpReads)
                        {
                            c.JumpReads = true;
                            c.JumpX0 = jx0;
                            c.JumpY0 = jy0;
                            c.JumpX1 = jx1;
                            c.JumpY1 = jy1;
                        }
                        else
                        {
                            c.JumpX0 = Math.Min(c.JumpX0, jx0);
                            c.JumpY0 = Math.Min(c.JumpY0, jy0);
                            c.JumpX1 = Math.Max(c.JumpX1, jx1);
                            c.JumpY1 = Math.Max(c.JumpY1, jy1);
                        }
                    }
                    int crossN = c.Cross.Count - crossBefore;
                    if (crossN == 0)
                    { continue; }
                    int li = b | (r << Shift);
                    c.ExitSlot[li] = (short)c.ExitCount;
                    c.ExitCount++;
                    c.CrossStart.Add(crossBefore);
                    c.CrossCount.Add(crossN);
                }
            }
            if (c.JumpReads)
            {
                RegisterJumpReads(c);
            }
            c.Built = true;
            c.OpenWallRoom = VectorRoutesEnabled && c.Jumps.Count == 0 && scanned == Cells
                && nav.IsOpenWallRoom(c.Cx, c.Cy);
            // Charged to whoever needed the build (query or field step): one unit per node scanned plus fall scan rows.
            long rows = nav.LandingRowsScanned - rows0;
            buildWork += 1 + scanned + (int)Math.Min(rows >> 4, 1 << 20);
        }

        private int TakeBuildWork()
        {
            int w = buildWork;
            buildWork = 0;
            return w;
        }

        private static int LowestBit(uint v)
        {
            int n = 0;
            if ((v & 0xFFFF) == 0)
            {
                n += 16;
                v >>= 16;
            }
            if ((v & 0xFF) == 0)
            {
                n += 8;
                v >>= 8;
            }
            if ((v & 0xF) == 0)
            {
                n += 4;
                v >>= 4;
            }
            if ((v & 0x3) == 0)
            {
                n += 2;
                v >>= 2;
            }
            if ((v & 0x1) == 0)
            {
                n += 1;
            }
            return n;
        }

        // ------------------------------------------------------------------ local search

        private SourceTree RentTree()
        {
            SourceTree t = treePool.Count > 0 ? treePool.Pop() : new SourceTree();
            TreeCount++;
            return t;
        }

        private void ReturnTree(SourceTree t)
        {
            treePool.Push(t);
            TreeCount--;
        }

        private struct LocalSink : INavEdgeSink
        {
            public HierarchicalPlanner P;
            public SourceTree Tree;
            public int Cx;
            public int Cy;
            public int From;
            public float Walk;
            public float Climb;

            public void OnEdge(ref NavEdge e)
            {
                if ((e.Tx >> Shift) != Cx || (e.Ty >> Shift) != Cy)
                { return; }
                int li = (e.Tx & Mask) | ((e.Ty & Mask) << Shift);
                HierarchicalPlanner p = P;
                if (p.closed[li] == p.stamp)
                { return; }
                float ng = p.dist[From] + e.Cost(Walk, Climb);
                if (p.seen[li] == p.stamp && ng >= p.dist[li])
                { return; }
                p.seen[li] = p.stamp;
                p.dist[li] = ng;
                p.accW[li] = p.accW[From] + e.WalkM;
                p.accC[li] = p.accC[From] + e.ClimbM;
                p.accF[li] = p.accF[From] + e.FixedS;
                Tree.Parent[li] = (short)From;
                Tree.Kind[li] = (byte)e.Kind;
                p.HeapPushLocal(ng, (short)li);
            }
        }

        /// <summary>
        /// Cluster-restricted Dijkstra from srcLi. Fills tree parents and, when collecting, one abstract edge per distinct
        /// target. With a goal query it stops at the cheapest goal (exits farther than the goal cannot lead to a better one).
        /// </summary>
        private int RunLocal(Cluster c, int srcLi, float walk, float climb, PathQuery goalQuery, SourceTree tree, bool collect, out int goalLi, VectorFan recording = null)
        {
            stamp++;
            if (stamp == int.MaxValue)
            {
                stamp = 1;
                Array.Clear(seen, 0, Cells);
                Array.Clear(closed, 0, Cells);
            }
            heapCount = 0;
            tree.Prepare();
            tree.SrcLi = srcLi;
            tree.Version = c.Version;
            if (collect)
            {
                nodeTargetIndex.Clear();
            }
            goalLi = -1;
            seen[srcLi] = stamp;
            dist[srcLi] = 0f;
            accW[srcLi] = 0f;
            accC[srcLi] = 0f;
            accF[srcLi] = 0f;
            tree.Parent[srcLi] = -2;
            HeapPushLocal(0f, (short)srcLi);
            NavEdges.GroundPage moves = GetGroundPage(c);
            LocalSink sink = new LocalSink { P = this, Tree = tree, Cx = c.Cx, Cy = c.Cy, Walk = walk, Climb = climb };
            int x0 = c.Cx << Shift;
            int y0 = c.Cy << Shift;
            int work = 0;
            while (heapCount > 0)
            {
                short li = HeapPopLocal();
                if (closed[li] == stamp)
                { continue; }
                closed[li] = stamp;
                if (recording != null) recording.Record(li, tree.Parent, accW[li], accC[li]);
                work++;
                int x = x0 + (li & Mask);
                int y = y0 + (li >> Shift);
                if (goalQuery != null && IsGoal(goalQuery, x, y))
                {
                    goalLi = li;
                    break;
                }
                if (collect)
                {
                    int ex = c.ExitSlot[li];
                    if (ex >= 0)
                    {
                        AddTargets(c, ex, li, tree, walk, climb, accW[li], accC[li], accF[li]);
                    }
                }
                sink.From = li;
                moves.Visit(nav, physics, x, y, li, ref sink, y0);
                if (c.Jumps.Count > 0)
                {
                    LocalJumps(c, li, ref sink);
                }
            }
            LocalExpansions += work;
            return work;
        }

        /// <summary>The jump edges of one node from the cluster's own list (built by the exit scan), for the band being searched.</summary>
        private void LocalJumps(Cluster c, int li, ref LocalSink sink)
        {
            for (int i = 0; i < c.Jumps.Count; i++)
            {
                JumpMove j = c.Jumps[i];
                if (j.Li != li || (j.Mask & curBit) == 0)
                { continue; }
                NavEdge e = new NavEdge();
                e.Tx = j.Tx;
                e.Ty = j.Ty;
                e.Kind = StepKind.Jump;
                e.WalkM = j.WalkM;
                e.FixedS = j.FixedS;
                e.JumpMask = j.Mask;
                sink.OnEdge(ref e);
            }
        }

        private void AddTargets(Cluster c, int ex, int li, SourceTree t, float walk, float climb,
            float w0, float c0, float f0)
        {
            int cs = c.CrossStart[ex];
            int ce = cs + c.CrossCount[ex];
            for (int i = cs; i < ce; i++)
            {
                CrossEdge e = c.Cross[i];
                if (e.JumpMask != 0 && (e.JumpMask & curBit) == 0)
                { continue; }
                float w = w0 + e.WalkM;
                float cl = c0 + e.ClimbM;
                float f = f0 + e.FixedS;
                float cost = w / walk + cl / climb + f;
                long key = DMath.PackXY(e.Tx, e.Ty);
                int at;
                if (nodeTargetIndex.TryGetValue(key, out at))
                {
                    if (t.Targets[at].SearchCost <= cost)
                    { continue; }
                }
                else
                {
                    at = t.AddTarget();
                    nodeTargetIndex[key] = at;
                }
                t.Targets[at] = new Target { Key = key, SearchCost = cost, W = w, C = cl, F = f, Via = (short)li, Kind = (byte)e.Kind };
            }
        }

        private static bool IsGoal(PathQuery q, int x, int y)
        {
            if (q.Mode == GoalMode.Node)
            { return x == q.GoalNx && y == q.GoalNy; }
            return q.GoalTest != null && q.GoalTest(x, y);
        }

        private SourceTree GetTree(Cluster c, int li, ref int work)
        {
            SourceTree t;
            int treeKey = TreeKey(c, li);
            if (c.Trees.TryGetValue(treeKey, out t) && t.Version == c.Version)
            {
                TreeHits++;
                return t;
            }
            TreeMisses++;
            if (t == null)
            {
                t = RentTree();
                c.Trees[treeKey] = t;
            }
            if (VectorRoutesEnabled && c.OpenWallRoom && (li & (1 | CS)) == 0 && refClimb <= refWalk)
            {
                work += ConnectRoom(c, li, t);
            }
            else
            {
                int goal;
                work += RunLocal(c, li, refWalk, refClimb, null, t, true, out goal);
            }
            if (TreeCount > MaxTrees)
            {
                Evict(c);
            }
            return t;
        }

        private void Evict(Cluster keep)
        {
            evictScratch.Clear();
            foreach (Cluster c in clusters.Values)
            {
                if (c.Trees.Count > 0 && c != keep)
                {
                    evictScratch.Add(c);
                }
            }
            evictScratch.Sort(ByLastUsed);
            int target = MaxTrees * 3 / 4;
            for (int i = 0; i < evictScratch.Count && TreeCount > target; i++)
            {
                ReleaseTrees(evictScratch[i]);
            }
        }

        // ------------------------------------------------------------------ local heap

        private void HeapPushLocal(float k, short v)
        {
            if (heapCount == heapKey.Length)
            {
                Array.Resize(ref heapKey, heapKey.Length * 2);
                Array.Resize(ref heapVal, heapVal.Length * 2);
            }
            int i = heapCount++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (heapKey[p] <= k)
                { break; }
                heapKey[i] = heapKey[p];
                heapVal[i] = heapVal[p];
                i = p;
            }
            heapKey[i] = k;
            heapVal[i] = v;
        }

        private short HeapPopLocal()
        {
            short result = heapVal[0];
            heapCount--;
            if (heapCount == 0)
            { return result; }
            float k = heapKey[heapCount];
            short v = heapVal[heapCount];
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1;
                if (l >= heapCount)
                { break; }
                int r = l + 1;
                int m = (r < heapCount && heapKey[r] < heapKey[l]) ? r : l;
                if (k <= heapKey[m])
                { break; }
                heapKey[i] = heapKey[m];
                heapVal[i] = heapVal[m];
                i = m;
            }
            heapKey[i] = k;
            heapVal[i] = v;
            return result;
        }

        // ------------------------------------------------------------------ query lifecycle

        public void Begin(PathQuery q)
        {
            SetClassOf(q);
            QueryState s = statePool.Count > 0 ? statePool.Pop() : new QueryState();
            s.Reset();
            s.Restarts = 0;
            s.GoalClusters.Clear();
            if (q.Mode == GoalMode.Node)
            {
                s.GoalClusters.Add(ClusterKeyOfNode(q.GoalNx, q.GoalNy));
            }
            else if (q.GoalClusters != null)
            {
                for (int i = 0; i < q.GoalClusters.Count; i++)
                {
                    s.GoalClusters.Add(q.GoalClusters[i]);
                }
            }
            q.HState = s;
            q.Status = QueryStatus.Running;
            q.Expanded = 0;
            s.Work = 0;
            s.Pops = 0;
            Queries++;
            FieldBeginQuery(q, s);
            Push(q, s, TEntry, DMath.PackXY(q.StartNx, q.StartNy), -1, 0f, StepKind.Walk, -1, false);
        }

        private void Restart(PathQuery q, QueryState s)
        {
            ReleaseGoalTrees(s);
            s.Reset();
            Restarts++;
            q.Expanded = 0;
            Push(q, s, TEntry, DMath.PackXY(q.StartNx, q.StartNy), -1, 0f, StepKind.Walk, -1, false);
        }

        public void Release(PathQuery q)
        {
            QueryState s = q.HState;
            if (s == null)
            { return; }
            ReleaseGoalTrees(s);
            s.Reset();
            if (statePool.Count < 16)
            {
                statePool.Push(s);
            }
            q.HState = null;
        }

        private void ReleaseGoalTrees(QueryState s)
        {
            foreach (SourceTree t in s.GoalTrees.Values)
            {
                ReturnTree(t);
            }
            s.GoalTrees.Clear();
        }

        private void Push(PathQuery q, QueryState s, byte type, long key, int parent, float g, StepKind kind, int via, bool goalTree)
        {
            int idx;
            if (type == TGoal)
            {
                if (s.GoalState >= 0)
                {
                    AState gs = s.States[s.GoalState];
                    if (gs.Closed || gs.G <= g)
                    { return; }
                    gs.G = g;
                    gs.Parent = parent;
                    gs.Key = key;
                    gs.GoalTree = goalTree;
                    s.States[s.GoalState] = gs;
                    PathEngine.HeapPush(s.Heap, g, s.GoalState);
                    return;
                }
                idx = s.States.Count;
                s.States.Add(new AState { Key = key, Type = TGoal, Parent = parent, G = g, GoalTree = goalTree, Via = -1 });
                s.GoalState = idx;
                PathEngine.HeapPush(s.Heap, g, idx);
                return;
            }
            Dictionary<long, int> dict = s.Entries;
            long dkey = key;
            if (dict.TryGetValue(dkey, out idx))
            {
                AState ex = s.States[idx];
                if (ex.G <= g)
                { return; }
                if (ex.Closed)
                {
                    // The goal field mixes exact distances with plain bounds (admissible, not always consistent):
                    // a cheaper way into an expanded state reopens it, which keeps the result optimal.
                    if (!s.FieldActive || g >= ex.G - 1e-4f)
                    { return; }
                    ex.Closed = false;
                    Reopened++;
                }
                ex.G = g;
                ex.Parent = parent;
                ex.Kind = kind;
                ex.Via = (short)via;
                ex.GoalTree = goalTree;
                s.States[idx] = ex;
            }
            else
            {
                idx = s.States.Count;
                s.States.Add(new AState { Key = key, Type = type, Parent = parent, G = g, Kind = kind, Via = (short)via, GoalTree = goalTree });
                dict[dkey] = idx;
            }
            int nx = DMath.UnpackX(key);
            int ny = DMath.UnpackY(key);
            float h = physics.Heuristic(q, nx, ny);
            if (s.FieldActive)
            {
                float hf = FieldHeuristic(s, type, dkey, nx, ny);
                if (hf > h)
                {
                    h = hf;
                }
                if (float.IsPositiveInfinity(h))
                {
                    FieldPrunes++;
                    return;
                }
            }
            PathEngine.HeapPush(s.Heap, g + h, idx);
        }

        /// <summary>Runs up to budget work units (abstract expansions + local search pops). Returns work done.</summary>
        public int Run(PathQuery q, int budget)
        {
            SetClassOf(q);
            int used = RunSearch(q, budget);
            if (q.HState != null)
            {
                q.HState.Work += used;
            }
            return used;
        }

        private int RunSearch(PathQuery q, int budget)
        {
            if (q.Status != QueryStatus.Running)
            { return 0; }
            nav.Refresh();
            // Builds nobody claimed (e.g. by a field refresh start) are not this query's work.
            TakeBuildWork();
            QueryState s = q.HState;
            int used = 0;
            while (used < budget)
            {
                if (s.Heap.Count == 0)
                {
                    q.Status = QueryStatus.Failed;
                    q.FailReason = "unreachable";
                    return used;
                }
                int idx = PathEngine.HeapPop(s.Heap);
                AState st = s.States[idx];
                if (st.Closed)
                { continue; }
                st.Closed = true;
                s.States[idx] = st;
                used++;
                q.Expanded++;
                s.Pops++;
                AbstractExpansions++;
                if (st.Type == TGoal)
                {
                    bool done = Reconstruct(q, s, idx);
                    int rebuilt = TakeBuildWork();
                    used += rebuilt;
                    q.Expanded += rebuilt;
                    if (done)
                    { return used; }
                    if (s.Restarts++ < 2)
                    {
                        Restart(q, s);
                        continue;
                    }
                    q.Status = QueryStatus.Failed;
                    q.FailReason = "stale";
                    return used;
                }
                if (q.Expanded >= q.MaxNodes + nav.SearchAllowance)
                {
                    q.Status = QueryStatus.Failed;
                    q.FailReason = "search_limit";
                    return used;
                }
                switch (st.Type)
                {
                    case TEntry:
                    {
                        // MaxNodes bounds all work, local tree searches included: an unreachable goal must not let the
                        // abstract search crawl thousands of clusters of open ground for the price of a few nodes each.
                        int local = ExpandEntry(q, s, idx, st) + TakeBuildWork();
                        used += local;
                        q.Expanded += local;
                        break;
                    }
                }
            }
            return used;
        }

        private struct StartSink : INavEdgeSink
        {
            public HierarchicalPlanner P;
            public PathQuery Q;
            public QueryState S;
            public int Parent;
            public float G;
            public int Cx;
            public int Cy;
            public int Via;

            public void OnEdge(ref NavEdge e)
            {
                if ((e.Tx >> Shift) == Cx && (e.Ty >> Shift) == Cy)
                { return; }
                if (e.Kind == StepKind.Jump && (e.JumpMask & P.curBit) == 0)
                { return; }
                P.Push(Q, S, TEntry, DMath.PackXY(e.Tx, e.Ty), Parent, G + e.Cost(Q.WalkSpeed, Q.ClimbSpeed), e.Kind, Via, false);
            }
        }

        /// <summary>The start node may be invalid (mid-air) and thus absent from the exit scan: add its own outgoing moves.</summary>
        private void ExpandStartMoves(PathQuery q, QueryState s, int idx, AState st, Cluster c, int nx, int ny, int li)
        {
            StartSink sink = new StartSink { P = this, Q = q, S = s, Parent = idx, G = st.G, Cx = c.Cx, Cy = c.Cy, Via = li };
            NavEdges.All(nav, physics, nx, ny, ref sink);
        }

        private int ExpandEntry(PathQuery q, QueryState s, int idx, AState st)
        {
            int nx = DMath.UnpackX(st.Key);
            int ny = DMath.UnpackY(st.Key);
            long ck = ClusterKeyOfNode(nx, ny);
            Cluster c = EnsureBuilt(ck);
            int li = (nx & Mask) | ((ny & Mask) << Shift);
            int work = 0;
            if (st.Parent < 0 && c.ExitSlot[li] < 0)
            {
                ExpandStartMoves(q, s, idx, st, c, nx, ny, li);
            }
            if (s.GoalClusters.Contains(ck))
            {
                SourceTree gt;
                if (!s.GoalTrees.TryGetValue(st.Key, out gt))
                {
                    gt = RentTree();
                    s.GoalTrees[st.Key] = gt;
                }
                int goalLi;
                work += RunLocal(c, li, q.WalkSpeed, q.ClimbSpeed, q, gt, true, out goalLi);
                if (goalLi >= 0)
                {
                    long goalKey = DMath.PackXY((c.Cx << Shift) + (goalLi & Mask), (c.Cy << Shift) + (goalLi >> Shift));
                    Push(q, s, TGoal, goalKey, idx, st.G + dist[goalLi], StepKind.Walk, goalLi, true);
                }
                PushTargets(q, s, idx, st.G, gt, true);
                return work;
            }
            SourceTree tree = GetTree(c, li, ref work);
            PushTargets(q, s, idx, st.G, tree, false);
            return work;
        }

        private void PushTargets(PathQuery q, QueryState s, int idx, float g, SourceTree t, bool goalTree)
        {
            float walk = q.WalkSpeed;
            float climb = q.ClimbSpeed;
            Target[] targets = t.Targets;
            int n = t.TargetCount;
            for (int i = 0; i < n; i++)
            {
                float cost = g + targets[i].W / walk + targets[i].C / climb + targets[i].F;
                Push(q, s, TEntry, targets[i].Key, idx, cost, (StepKind)targets[i].Kind, targets[i].Via, goalTree);
            }
        }

        // ------------------------------------------------------------------ refinement

        private static long ViaKey(long srcKey, int via)
        {
            int sx = DMath.UnpackX(srcKey);
            int sy = DMath.UnpackY(srcKey);
            return DMath.PackXY((sx & ~Mask) + (via & Mask), (sy & ~Mask) + (via >> Shift));
        }

        private bool Reconstruct(PathQuery q, QueryState s, int goalIdx)
        {
            chainScratch.Clear();
            int idx = goalIdx;
            while (idx >= 0)
            {
                chainScratch.Add(idx);
                idx = s.States[idx].Parent;
            }
            chainScratch.Reverse();
            q.Steps.Clear();
            for (int i = 1; i < chainScratch.Count; i++)
            {
                AState a = s.States[chainScratch[i - 1]];
                AState b = s.States[chainScratch[i]];
                switch (b.Type)
                {
                    case TGoal:
                        if (!AppendIntra(q, s, a.Key, b.Key, b.GoalTree))
                        { return false; }
                        break;
                    case TEntry:
                    {
                        PathStep step = new PathStep();
                        step.Nx = DMath.UnpackX(b.Key);
                        step.Ny = DMath.UnpackY(b.Key);
                        step.Kind = b.Kind;
                        long via = ViaKey(a.Key, b.Via);
                        if (!AppendIntra(q, s, a.Key, via, b.GoalTree))
                        { return false; }
                        if (!CrossMoveExists(via, step.Nx, step.Ny))
                        { return false; }
                        q.Steps.Add(step);
                        break;
                    }
                }
            }
            AState goal = s.States[goalIdx];
            q.CostSeconds = goal.G;
            q.EndNx = DMath.UnpackX(goal.Key);
            q.EndNy = DMath.UnpackY(goal.Key);
            q.Status = QueryStatus.Succeeded;
            return true;
        }

        /// <summary>Terrain may have changed while a time-sliced query ran: confirm each cross-cluster move still exists.</summary>
        private bool CrossMoveExists(long fromKey, int tx, int ty)
        {
            EdgeProbe probe = new EdgeProbe { Tx = tx, Ty = ty, Bit = curBit };
            NavEdges.All(nav, physics, DMath.UnpackX(fromKey), DMath.UnpackY(fromKey), ref probe);
            return probe.Found;
        }

        private bool AppendIntra(PathQuery q, QueryState s, long srcKey, long dstKey, bool goalTree)
        {
            if (srcKey == dstKey)
            { return true; }
            int sx = DMath.UnpackX(srcKey);
            int sy = DMath.UnpackY(srcKey);
            int dx = DMath.UnpackX(dstKey);
            int dy = DMath.UnpackY(dstKey);
            long ck = ClusterKeyOfNode(sx, sy);
            if (ck != ClusterKeyOfNode(dx, dy))
            { return false; }
            Cluster c = GetCluster(ck);
            int srcLi = (sx & Mask) | ((sy & Mask) << Shift);
            int dstLi = (dx & Mask) | ((dy & Mask) << Shift);
            SourceTree t = null;
            if (goalTree)
            {
                if (s.GoalTrees.TryGetValue(srcKey, out t) && t.Version != c.Version)
                {
                    t = null;
                }
            }
            else
            {
                SourceTree cached;
                if (c.Built && c.Trees.TryGetValue(TreeKey(c, srcLi), out cached) && cached.Version == c.Version && cached.SrcLi == srcLi)
                {
                    t = cached;
                }
            }
            SourceTree temp = null;
            if (t != null && t.Fan != null)
            {
                if (t.Fan.CanReach(dstLi)) return AppendVectors(q, c, t.Fan, dstLi);
                t = null;
            }
            if (t == null || t.Parent[dstLi] == -1)
            {
                c = EnsureBuilt(ck);
                temp = RentTree();
                int goalLi;
                RunLocal(c, srcLi, q.WalkSpeed, q.ClimbSpeed, null, temp, false, out goalLi);
                t = temp;
                if (t.Parent[dstLi] == -1)
                {
                    ReturnTree(temp);
                    return false;
                }
            }
            liScratch.Clear();
            int li = dstLi;
            int guard = Cells + 1;
            while (li != srcLi && guard-- > 0)
            {
                liScratch.Add((short)li);
                li = t.Parent[li];
                if (li < 0)
                { break; }
            }
            bool ok = li == srcLi;
            if (ok)
            {
                int x0 = c.Cx << Shift;
                int y0 = c.Cy << Shift;
                for (int i = liScratch.Count - 1; i >= 0; i--)
                {
                    int l = liScratch[i];
                    q.Steps.Add(new PathStep { Nx = x0 + (l & Mask), Ny = y0 + (l >> Shift), Kind = (StepKind)t.Kind[l] });
                }
            }
            if (temp != null)
            {
                ReturnTree(temp);
            }
            return ok;
        }
    }
}
