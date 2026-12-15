using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// Goal field: reverse shortest distances (reference speeds) from every abstract node to the
    /// nearest sale point. Used as an A* heuristic for "any sale point" queries, so they expand little more than the
    /// optimal path.
    ///
    /// Exactness while terrain changes (mining never stops): the field is a snapshot. Every cluster dirtied since the
    /// snapshot is remembered; an optimal path that differs from the snapshot graph must first reach one of them, so
    ///     h(u) = max(box(u), min(factor * d_snapshot(u), min over dirty C of [time(u -> C) + box_min(C)]))
    /// stays admissible. A* reopens states when a cheaper way in appears, so results stay equal to flat A*.
    ///
    /// Maintenance is time-sliced: Sync recomputes edges of nodes in dirty clusters, Search runs the reverse Dijkstra
    /// (growing the region from the sale points through every cluster that can reach them), Publish swaps it in.
    /// It only runs while recent sale queries are expensive enough to pay for it (small mines skip it).
    /// </summary>
    public sealed partial class HierarchicalPlanner
    {
        private const int MaxFallChain = PathEngine.MaxDropNav / CS + 2;
        private const byte PhaseIdle = 0;
        private const byte PhaseSync = 1;
        private const byte PhaseSearch = 2;

        private struct FieldEdge
        {
            public int Node;
            public float Cost;
        }

        private sealed class FieldNode
        {
            public long Key;
            public byte Type;
            public long ClusterKey;
            public bool Alive;
            public bool IsEntry;
            public bool Pending;
            public bool HasExitGoal;
            public int EdgesVersion;
            public float GoalCost;
            public FieldEdge[] Out = new FieldEdge[8];
            public int OutCount;
            public FieldEdge[] In = new FieldEdge[8];
            public int InCount;
        }

        public bool FieldEnabled = true;
        public int FieldBudgetPerFrame = 8000;
        public double FieldRefreshSeconds = 1.0;
        public int FieldRefreshDirty = 32;
        public int FieldMaxBound = 96;
        public double FieldIdleSeconds = 20.0;
        public int FieldMaxNodes = 150000;
        /// <summary>Average abstract expansions of a sale query without the field above which keeping the field is worth it.</summary>
        public float FieldMinQueryWork = 150f;

        public long FieldRefreshes;
        public long FieldSyncWork;
        public long FieldSearchWork;
        public long FieldQueries;
        public long FieldPrunes;
        public int FieldNodeCount;
        public int FieldClusterCount;
        public float SaleQueryWorkAvg;

        private PathQuery fieldGoal;
        private readonly HashSet<long> fieldGoalClusters = new HashSet<long>();
        private readonly List<FieldNode> fieldNodes = new List<FieldNode>();
        private readonly Stack<int> fieldFree = new Stack<int>();
        private readonly Dictionary<long, int> fieldEntryIndex = new Dictionary<long, int>(WaypointComparer.Instance);
        private float[] fieldG = new float[0];
        private float[] fieldNext = new float[0];
        private int[] fieldClosed = new int[0];
        private int fieldStamp;
        private readonly List<KeyValuePair<float, int>> fieldHeap = new List<KeyValuePair<float, int>>(1024);
        private readonly List<long> fieldSyncQueue = new List<long>();
        private readonly List<long> fieldSyncWorking = new List<long>();
        private int fieldSyncPos;
        private readonly Queue<int> fieldPendingEdges = new Queue<int>();
        // Clusters changed since a snapshot, as rectangles in cluster coords (x0, y0, x1, y1 per entry). Single clusters are
        // deduplicated through the sets; a fall fan-out (one dig under a shaft dirtying every wall cluster above) is one entry.
        private readonly List<int> boundPubRects = new List<int>();
        private readonly HashSet<long> boundPublishedSet = new HashSet<long>();
        private readonly List<int> boundPendRects = new List<int>();
        private readonly HashSet<long> boundPendingSet = new HashSet<long>();
        private bool fieldSuppressBound;
        private int fieldUnusableStreak;
        private double fieldCapRetryAt;
        private double fieldCapBackoff = 30.0;
        private int prevX0 = int.MaxValue;
        private int prevX1 = int.MinValue;
        private int prevY0 = int.MaxValue;
        private int prevTop = int.MinValue;
        private readonly Dictionary<long, uint> throughCache = new Dictionary<long, uint>();
        private readonly List<long> fieldWalkKeys = new List<long>();
        private readonly HashSet<long> fieldWalkSet = new HashSet<long>();
        private readonly int[] entryMark = new int[Cells];
        private int entryStamp;
        private readonly List<int> entryScratch = new List<int>();
        private byte fieldPhase;
        private bool fieldPublished;
        private bool fieldOverCap;
        private bool fieldForce;
        private int fieldVersion;
        private double fieldPublishTime;
        private double fieldNow;
        private double fieldWantedTime = double.NegativeInfinity;
        // Region extent (cluster coords). Outside it, below ground is untouched: rock and closed caves no sale point reaches.
        private int extX0 = int.MaxValue;
        private int extX1 = int.MinValue;
        private int extY0;
        private int extTop;
        private int runX0;
        private int runX1;
        private int runY0;
        private int runTop;
        private float refSecX;
        private float refSecUp;
        private float refSecDown;

        public bool FieldReady
        {
            get { return fieldPublished && !fieldOverCap; }
        }

        public int FieldBoundCount
        {
            get { return boundPubRects.Count / 4; }
        }

        /// <summary>Defines the field goal ("any sale point"). Resets the field.</summary>
        public void SetFieldGoal(Func<int, int, bool> test, List<long> goalClusters, List<int> goalBoxes)
        {
            fieldGoal = new PathQuery();
            fieldGoal.Mode = GoalMode.Predicate;
            fieldGoal.GoalTest = test;
            fieldGoal.GoalClusters = goalClusters;
            fieldGoal.GoalBoxes = goalBoxes;
            fieldGoalClusters.Clear();
            if (goalClusters != null)
            {
                for (int i = 0; i < goalClusters.Count; i++)
                {
                    fieldGoalClusters.Add(goalClusters[i]);
                }
            }
            FieldReset();
        }

        /// <summary>
        /// Where the region may grow (cluster coords): every column with modified terrain (plus margin) between the
        /// deepest modification and the top (ground level or the highest sale point).
        /// </summary>
        public void SetFieldExtent(int cx0, int cx1, int cyBottom, int cyTop)
        {
            extX0 = cx0;
            extX1 = cx1;
            extY0 = cyBottom;
            extTop = cyTop;
        }

        private bool InRunExtent(Cluster c)
        {
            return c.Cx >= runX0 && c.Cx <= runX1 && c.Cy >= runY0 && c.Cy <= runTop;
        }

        private void FieldReset()
        {
            foreach (Cluster c in clusters.Values)
            {
                c.InField = false;
                c.FieldQueued = false;
                c.FieldSourcesValid = false;
                c.FieldSourcesIncluded = false;
                c.FieldNodes.Clear();
                c.FieldSources.Clear();
            }
            fieldNodes.Clear();
            fieldFree.Clear();
            fieldEntryIndex.Clear();
            fieldHeap.Clear();
            fieldSyncQueue.Clear();
            fieldSyncWorking.Clear();
            fieldSyncPos = 0;
            fieldPendingEdges.Clear();
            boundPubRects.Clear();
            boundPublishedSet.Clear();
            boundPendRects.Clear();
            boundPendingSet.Clear();
            fieldWalkKeys.Clear();
            fieldWalkSet.Clear();
            fieldPhase = PhaseIdle;
            fieldPublished = false;
            fieldUnusableStreak = 0;
            prevX0 = int.MaxValue;
            prevX1 = int.MinValue;
            prevY0 = int.MaxValue;
            prevTop = int.MinValue;
            fieldVersion++;
            FieldNodeCount = 0;
            FieldClusterCount = 0;
        }

        // ------------------------------------------------------------------ change tracking

        private void FieldNoteDirty(long key)
        {
            if (fieldGoal == null || (FieldNodeCount == 0 && !fieldPublished))
            { return; }
            int cx = DMath.UnpackX(key);
            int cy = DMath.UnpackY(key);
            if (!fieldSuppressBound)
            {
                AddBoundRect(cx, cy, cx, cy);
            }
            Cluster c;
            if (clusters.TryGetValue(key, out c) && (c.InField || c.FieldNodes.Count > 0))
            {
                QueueFieldSync(c);
            }
            if (fieldWalkSet.Add(key))
            {
                fieldWalkKeys.Add(key);
            }
        }

        /// <summary>Several clusters changed together (fall sources over a dug shaft bottom): one bounding rectangle.</summary>
        private void FieldNoteRect(int cx0, int cy0, int cx1, int cy1)
        {
            if (fieldGoal == null || (FieldNodeCount == 0 && !fieldPublished))
            { return; }
            AddBoundRect(cx0, cy0, cx1, cy1);
        }

        private void AddBoundRect(int x0, int y0, int x1, int y1)
        {
            if (fieldPublished)
            {
                AddRectTo(boundPubRects, boundPublishedSet, x0, y0, x1, y1);
            }
            if (fieldPhase != PhaseIdle)
            {
                AddRectTo(boundPendRects, boundPendingSet, x0, y0, x1, y1);
            }
        }

        private static void AddRectTo(List<int> rects, HashSet<long> singles, int x0, int y0, int x1, int y1)
        {
            if (x0 == x1 && y0 == y1)
            {
                if (!singles.Add(DMath.PackXY(x0, y0)))
                { return; }
            }
            else
            {
                for (int i = rects.Count - 4; i >= 0 && i >= rects.Count - 32; i -= 4)
                {
                    if (rects[i] <= x0 && rects[i + 1] <= y0 && rects[i + 2] >= x1 && rects[i + 3] >= y1)
                    { return; }
                }
            }
            rects.Add(x0);
            rects.Add(y0);
            rects.Add(x1);
            rects.Add(y1);
        }

        private void QueueFieldSync(Cluster c)
        {
            if (c.FieldQueued)
            { return; }
            c.FieldQueued = true;
            fieldSyncQueue.Add(c.Key);
        }

        /// <summary>A cluster's fall-source chain runs up through open columns: a change here can alter it for clusters below.</summary>
        private void ProcessDirtyWalks()
        {
            throughCache.Clear();
            for (int w = 0; w < fieldWalkKeys.Count; w++)
            {
                long key = fieldWalkKeys[w];
                int cx = DMath.UnpackX(key);
                int cy = DMath.UnpackY(key);
                uint mask = 0xFFFFFFFFu;
                for (int k = 1; k <= MaxFallChain; k++)
                {
                    Cluster b;
                    if (clusters.TryGetValue(DMath.PackXY(cx, cy - k), out b))
                    {
                        b.FieldSourcesValid = false;
                        b.FieldSourcesIncluded = false;
                    }
                    long below = DMath.PackXY(cx, cy - k);
                    uint open;
                    if (!throughCache.TryGetValue(below, out open))
                    {
                        open = ThroughOpen(cx, cy - k);
                        throughCache[below] = open;
                    }
                    mask &= open;
                    if (mask == 0)
                    { break; }
                }
            }
            fieldWalkKeys.Clear();
            fieldWalkSet.Clear();
        }

        private uint ThroughOpen(int cx, int cy)
        {
            uint m = 0xFFFFFFFFu;
            for (int r = 0; r < CS && m != 0; r++)
            {
                m &= nav.FallRowBits(cx, cy, r);
            }
            return m;
        }

        // ------------------------------------------------------------------ maintenance

        /// <summary>Per-frame field maintenance (time-sliced). Returns work done.</summary>
        public int FieldTick(double now, int budget)
        {
            SetClass(LoadClass.Light);
            fieldNow = now;
            if (fieldOverCap && now >= fieldCapRetryAt)
            {
                fieldOverCap = false;
            }
            if (!FieldEnabled || fieldGoal == null || fieldOverCap)
            { return 0; }
            // A dig on many faces can invalidate a pending snapshot faster than we can
            // finish it. These bounds only grow until publication. If both snapshots
            // are already unusable, fall back to the exact search and retry later.
            if (!fieldForce && fieldPhase != PhaseIdle && boundPendRects.Count / 4 > FieldMaxBound &&
                (!fieldPublished || FieldBoundCount > FieldMaxBound))
            {
                FieldReleaseOverCap();
                return 0;
            }
            if (fieldPhase == PhaseIdle)
            {
                // A published field nobody can use (too many changes since its snapshot) keeps maintenance going only if
                // field-less sale queries are expensive, and then with an exponential back-off.
                bool usable = fieldPublished && fieldUnusableStreak == 0;
                bool wanted = fieldForce || (now - fieldWantedTime <= FieldIdleSeconds && (usable || SaleQueryWorkAvg >= FieldMinQueryWork));
                if (!wanted)
                { return 0; }
                int bounds = FieldBoundCount;
                double interval = FieldRefreshSeconds * (fieldUnusableStreak > 0 ? (1 << Math.Min(fieldUnusableStreak, 5)) : 1);
                bool need = fieldForce || !fieldPublished || (fieldUnusableStreak == 0 && bounds >= FieldRefreshDirty)
                    || (bounds > 0 && now - fieldPublishTime >= interval);
                if (!need)
                { return 0; }
            }
            nav.Refresh();
            if (fieldGoal == null || fieldOverCap)
            { return 0; }
            TakeBuildWork();
            ProcessDirtyWalks();
            int used = 0;
            if (fieldPhase == PhaseIdle)
            {
                FieldStartRefresh();
                used += TakeBuildWork();
            }
            if (fieldPhase == PhaseSync)
            {
                used += FieldSyncStep(budget);
            }
            if (fieldPhase == PhaseSearch && used < budget)
            {
                used += FieldSearchStep(budget - used);
            }
            if (fieldOverCap)
            {
                FieldReleaseOverCap();
            }
            return used;
        }

        /// <summary>
        /// The region or its changes exceeded the usable limits: free everything and retry later
        /// with an exponential back-off, instead of rebuilding to the cap after every reset.
        /// </summary>
        private void FieldReleaseOverCap()
        {
            FieldReset();
            fieldG = new float[0];
            fieldNext = new float[0];
            fieldClosed = new int[0];
            fieldOverCap = true;
            fieldCapRetryAt = fieldNow + fieldCapBackoff;
            fieldCapBackoff = Math.Min(fieldCapBackoff * 2.0, 600.0);
        }

        /// <summary>Builds or refreshes the field to completion right now (tests, tools).</summary>
        public void FieldRefreshNow(double now)
        {
            fieldWantedTime = now;
            fieldForce = true;
            for (int guard = 0; guard < 1000; guard++)
            {
                FieldTick(now, int.MaxValue / 4);
                if (fieldPhase == PhaseIdle && !fieldForce)
                { return; }
                if (fieldOverCap || fieldGoal == null)
                { return; }
            }
        }

        private void FieldStartRefresh()
        {
            fieldForce = false;
            fieldPhase = PhaseSync;
            runX0 = extX0;
            runX1 = extX1;
            runY0 = extY0;
            runTop = extTop;
            refSecX = Step / Math.Max(refWalk, refClimb);
            refSecUp = Step / Math.Max(refClimb, refWalk * 0.75f);
            refSecDown = Step / Math.Max(physics.MaxFallSpeed, refClimb);
            if (fieldGoal.GoalClusters != null)
            {
                for (int i = 0; i < fieldGoal.GoalClusters.Count; i++)
                {
                    long g = fieldGoal.GoalClusters[i];
                    runX0 = Math.Min(runX0, DMath.UnpackX(g) - 2);
                    runX1 = Math.Max(runX1, DMath.UnpackX(g) + 2);
                    runY0 = Math.Min(runY0, DMath.UnpackY(g) - 1);
                    runTop = Math.Max(runTop, DMath.UnpackY(g) + 1);
                }
            }
            boundPendRects.Clear();
            boundPendingSet.Clear();
            fieldSyncWorking.Clear();
            for (int i = 0; i < fieldSyncQueue.Count; i++)
            {
                Cluster c;
                if (clusters.TryGetValue(fieldSyncQueue[i], out c))
                {
                    c.FieldQueued = false;
                    fieldSyncWorking.Add(c.Key);
                }
            }
            fieldSyncQueue.Clear();
            fieldSyncPos = 0;
            if (runX0 < prevX0 || runX1 > prevX1 || runY0 < prevY0 || runTop > prevTop)
            {
                // The region may grow into the new area: clusters at the old border look for sources again and moves that
                // were priced as exits (out of the old extent) become real edges.
                bool topGrew = runTop > prevTop;
                foreach (Cluster c in clusters.Values)
                {
                    if (!c.InField)
                    { continue; }
                    c.FieldSourcesIncluded = false;
                    if (topGrew)
                    {
                        c.FieldSourcesValid = false;
                    }
                    for (int i = 0; i < c.FieldNodes.Count; i++)
                    {
                        FieldNode n = fieldNodes[c.FieldNodes[i]];
                        if (n.Alive && n.HasExitGoal)
                        {
                            FieldQueueEdges(c.FieldNodes[i]);
                        }
                    }
                }
                prevX0 = runX0;
                prevX1 = runX1;
                prevY0 = runY0;
                prevTop = runTop;
            }
            if (fieldGoal.GoalClusters != null)
            {
                for (int i = 0; i < fieldGoal.GoalClusters.Count; i++)
                {
                    Cluster g = EnsureBuilt(fieldGoal.GoalClusters[i]);
                    FieldJoin(g);
                }
            }
        }

        private int FieldSyncStep(int budget)
        {
            int used = 0;
            while (used < budget)
            {
                if (fieldOverCap)
                { return used; }
                if (fieldPendingEdges.Count > 0)
                {
                    used += FieldComputeEdges(fieldPendingEdges.Dequeue()) + TakeBuildWork();
                    continue;
                }
                if (fieldSyncPos >= fieldSyncWorking.Count)
                {
                    FieldStartSearch();
                    return used;
                }
                Cluster c = EnsureBuilt(fieldSyncWorking[fieldSyncPos++]);
                int w = 1 + TakeBuildWork();
                used += w;
                FieldSyncWork += w;
                for (int i = 0; i < c.FieldNodes.Count; i++)
                {
                    int id = c.FieldNodes[i];
                    if (fieldNodes[id].Alive && fieldNodes[id].EdgesVersion != c.Version)
                    {
                        FieldQueueEdges(id);
                    }
                }
            }
            return used;
        }

        private void FieldStartSearch()
        {
            fieldPhase = PhaseSearch;
            fieldStamp++;
            if (fieldStamp == int.MaxValue)
            {
                fieldStamp = 1;
                Array.Clear(fieldClosed, 0, fieldClosed.Length);
            }
            fieldHeap.Clear();
            for (int i = 0; i < fieldNodes.Count; i++)
            {
                fieldNext[i] = float.PositiveInfinity;
                FieldNode n = fieldNodes[i];
                if (n.Alive && n.GoalCost < float.PositiveInfinity)
                {
                    fieldNext[i] = n.GoalCost;
                    PathEngine.HeapPush(fieldHeap, n.GoalCost, i);
                }
            }
        }

        private int FieldSearchStep(int budget)
        {
            int used = 0;
            while (used < budget)
            {
                if (fieldOverCap)
                {
                    fieldPhase = PhaseIdle;
                    return used;
                }
                if (fieldPendingEdges.Count > 0)
                {
                    used += FieldComputeEdges(fieldPendingEdges.Dequeue()) + TakeBuildWork();
                    continue;
                }
                if (fieldHeap.Count == 0)
                {
                    FieldPublish();
                    return used;
                }
                int id = PathEngine.HeapPop(fieldHeap);
                if (fieldClosed[id] == fieldStamp)
                { continue; }
                fieldClosed[id] = fieldStamp;
                used++;
                FieldSearchWork++;
                FieldNode v = fieldNodes[id];
                if (!v.Alive)
                { continue; }
                if (v.Type == TEntry)
                {
                    Cluster k = GetCluster(v.ClusterKey);
                    if (!k.FieldSourcesIncluded)
                    {
                        used += FieldIncludeSources(k) + TakeBuildWork();
                    }
                }
                float gv = fieldNext[id];
                FieldEdge[] ins = v.In;
                for (int i = 0; i < v.InCount; i++)
                {
                    int u = ins[i].Node;
                    if (fieldClosed[u] == fieldStamp)
                    { continue; }
                    float nd = gv + ins[i].Cost;
                    if (nd < fieldNext[u])
                    {
                        fieldNext[u] = nd;
                        PathEngine.HeapPush(fieldHeap, nd, u);
                    }
                }
            }
            return used;
        }

        private void FieldPublish()
        {
            float[] t = fieldG;
            fieldG = fieldNext;
            fieldNext = t;
            fieldPublished = true;
            fieldPhase = PhaseIdle;
            fieldVersion++;

            fieldPublishTime = fieldNow;
            FieldRefreshes++;
            boundPubRects.Clear();
            boundPubRects.AddRange(boundPendRects);
            boundPublishedSet.Clear();
            foreach (long k in boundPendingSet)
            {
                boundPublishedSet.Add(k);
            }
            boundPendRects.Clear();
            boundPendingSet.Clear();
            fieldUnusableStreak = FieldBoundCount > FieldMaxBound ? fieldUnusableStreak + 1 : 0;
            // Nodes nobody points at any more (old targets of edges that changed) carry no information: recycle them.
            for (int i = 0; i < fieldNodes.Count; i++)
            {
                FieldNode n = fieldNodes[i];
                if (n.Alive && n.Type == TEntry && !n.IsEntry && n.InCount == 0 && !n.Pending)
                {
                    FieldFreeNode(i, n);
                }
            }
        }

        // ------------------------------------------------------------------ region

        /// <summary>Clusters that can hold moves into c: the 8 neighbours plus, up open columns, clusters a fall can start in.</summary>
        private void EnsureFieldSources(Cluster c)
        {
            if (c.FieldSourcesValid)
            { return; }
            c.FieldSources.Clear();
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                    { continue; }
                    c.FieldSources.Add(DMath.PackXY(c.Cx + dx, c.Cy + dy));
                }
            }
            uint mask = 0xFFFFFFFFu;
            for (int j = 2; j <= MaxFallChain && c.Cy + j <= runTop; j++)
            {
                mask &= ThroughOpen(c.Cx, c.Cy + j - 1);
                if (mask == 0)
                { break; }
                for (int dx = -1; dx <= 1; dx++)
                {
                    c.FieldSources.Add(DMath.PackXY(c.Cx + dx, c.Cy + j));
                }
            }
            c.FieldSourcesValid = true;
        }

        /// <summary>Adds c to the region: creates a node for each entry (target of a move from a source cluster).</summary>
        private void FieldJoin(Cluster c)
        {
            if (c.InField || !InRunExtent(c))
            { return; }
            c.InField = true;
            FieldClusterCount++;
            EnsureFieldSources(c);
            entryStamp++;
            if (entryStamp == int.MaxValue)
            {
                entryStamp = 1;
                Array.Clear(entryMark, 0, Cells);
            }
            entryScratch.Clear();
            for (int s = 0; s < c.FieldSources.Count; s++)
            {
                Cluster m = EnsureBuilt(c.FieldSources[s]);
                List<CrossEdge> cross = m.Cross;
                for (int i = 0; i < cross.Count; i++)
                {
                    CrossEdge e = cross[i];
                    if ((e.Tx >> Shift) != c.Cx || (e.Ty >> Shift) != c.Cy)
                    { continue; }
                    MarkEntry((e.Tx & Mask) | ((e.Ty & Mask) << Shift));
                }
            }
            int x0 = c.Cx << Shift;
            int y0 = c.Cy << Shift;
            for (int i = 0; i < entryScratch.Count; i++)
            {
                int li = entryScratch[i];
                int id = FieldEntryNode(DMath.PackXY(x0 + (li & Mask), y0 + (li >> Shift)), true);
                if (id < 0)
                { return; }
                fieldNodes[id].IsEntry = true;
            }
        }

        private void MarkEntry(int li)
        {
            if (entryMark[li] == entryStamp)
            { return; }
            entryMark[li] = entryStamp;
            entryScratch.Add(li);
        }

        private int FieldIncludeSources(Cluster k)
        {
            EnsureFieldSources(k);
            int work = 0;
            for (int i = 0; i < k.FieldSources.Count; i++)
            {
                long key = k.FieldSources[i];
                int mx = DMath.UnpackX(key);
                int my = DMath.UnpackY(key);
                if (mx < runX0 || mx > runX1 || my < runY0 || my > runTop)
                { continue; }
                Cluster m = GetCluster(key);
                if (!m.InField)
                {
                    FieldJoin(m);
                    work += 8;
                }
            }
            k.FieldSourcesIncluded = true;
            return work + 1;
        }

        // ------------------------------------------------------------------ nodes and edges

        private void EnsureFieldArrays(int n)
        {
            if (fieldG.Length >= n)
            { return; }
            int size = Math.Max(n, Math.Max(256, fieldG.Length * 2));
            int old = fieldG.Length;
            Array.Resize(ref fieldG, size);
            Array.Resize(ref fieldNext, size);
            Array.Resize(ref fieldClosed, size);
            for (int i = old; i < size; i++)
            {
                fieldNext[i] = float.PositiveInfinity;
            }
        }

        private int FieldNewNode()
        {
            if (FieldNodeCount >= FieldMaxNodes)
            {
                fieldOverCap = true;
                fieldPublished = false;
                return -1;
            }
            int id;
            FieldNode n;
            if (fieldFree.Count > 0)
            {
                id = fieldFree.Pop();
                n = fieldNodes[id];
            }
            else
            {
                id = fieldNodes.Count;
                n = new FieldNode();
                fieldNodes.Add(n);
            }
            n.Alive = true;
            n.IsEntry = false;
            n.Pending = false;
            n.OutCount = 0;
            n.InCount = 0;
            n.GoalCost = float.PositiveInfinity;
            n.EdgesVersion = int.MinValue;
            EnsureFieldArrays(id + 1);
            // Unknown until the next publish: 0 is always a valid lower bound.
            fieldG[id] = 0f;
            fieldNext[id] = float.PositiveInfinity;
            fieldClosed[id] = 0;
            FieldNodeCount++;
            return id;
        }

        private void FieldFreeNode(int id, FieldNode n)
        {
            FieldRemoveOut(id, n);
            n.Alive = false;
            fieldG[id] = 0f;
            fieldEntryIndex.Remove(n.Key);
            Cluster c;
            if (clusters.TryGetValue(n.ClusterKey, out c))
            {
                c.FieldNodes.Remove(id);
            }
            fieldFree.Push(id);
            FieldNodeCount--;
        }

        private int FieldEntryNode(long key, bool create)
        {
            int id;
            if (fieldEntryIndex.TryGetValue(key, out id))
            { return id; }
            if (!create)
            { return -1; }
            id = FieldNewNode();
            if (id < 0)
            { return -1; }
            FieldNode n = fieldNodes[id];
            n.Key = key;
            n.Type = TEntry;
            n.ClusterKey = ClusterKeyOfNode(DMath.UnpackX(key), DMath.UnpackY(key));
            fieldEntryIndex[key] = id;
            GetCluster(n.ClusterKey).FieldNodes.Add(id);
            FieldQueueEdges(id);
            return id;
        }

        private void FieldQueueEdges(int id)
        {
            FieldNode n = fieldNodes[id];
            if (n.Pending)
            { return; }
            n.Pending = true;
            fieldPendingEdges.Enqueue(id);
        }

        private void FieldAddEdge(int u, int v, float cost)
        {
            FieldNode a = fieldNodes[u];
            FieldNode b = fieldNodes[v];
            if (a.OutCount == a.Out.Length)
            {
                Array.Resize(ref a.Out, a.Out.Length * 2);
            }
            a.Out[a.OutCount].Node = v;
            a.Out[a.OutCount].Cost = cost;
            a.OutCount++;
            if (b.InCount == b.In.Length)
            {
                Array.Resize(ref b.In, b.In.Length * 2);
            }
            b.In[b.InCount].Node = u;
            b.In[b.InCount].Cost = cost;
            b.InCount++;
            // Edge appears while a search runs: if its target is already settled, relax its source now.
            if (fieldPhase == PhaseSearch && fieldClosed[v] == fieldStamp && fieldClosed[u] != fieldStamp)
            {
                float nd = fieldNext[v] + cost;
                if (nd < fieldNext[u])
                {
                    fieldNext[u] = nd;
                    PathEngine.HeapPush(fieldHeap, nd, u);
                }
            }
        }

        private void FieldRemoveOut(int u, FieldNode a)
        {
            for (int i = 0; i < a.OutCount; i++)
            {
                FieldNode b = fieldNodes[a.Out[i].Node];
                for (int j = 0; j < b.InCount; j++)
                {
                    if (b.In[j].Node != u)
                    { continue; }
                    b.InCount--;
                    b.In[j] = b.In[b.InCount];
                    break;
                }
            }
            a.OutCount = 0;
        }

        private int FieldComputeEdges(int id)
        {
            FieldNode n = fieldNodes[id];
            n.Pending = false;
            if (!n.Alive)
            { return 1; }
            int work = 1 + FieldComputeEntryEdges(id, n);
            if (fieldPhase == PhaseSync)
            {
                FieldSyncWork += work;
            }
            else
            {
                FieldSearchWork += work;
            }
            return work;
        }

        private int FieldComputeEntryEdges(int id, FieldNode n)
        {
            FieldRemoveOut(id, n);
            n.GoalCost = float.PositiveInfinity;
            n.HasExitGoal = false;
            int nx = DMath.UnpackX(n.Key);
            int ny = DMath.UnpackY(n.Key);
            Cluster c = EnsureBuilt(n.ClusterKey);
            int li = (nx & Mask) | ((ny & Mask) << Shift);
            int work = 0;
            SourceTree t;
            SourceTree temp = null;
            if (fieldGoalClusters.Contains(c.Key))
            {
                temp = RentTree();
                int goalLi;
                work += RunLocal(c, li, refWalk, refClimb, fieldGoal, temp, true, out goalLi);
                if (goalLi >= 0)
                {
                    n.GoalCost = dist[goalLi];
                }
                t = temp;
            }
            else
            {
                t = GetTree(c, li, ref work);
            }
            for (int i = 0; i < t.TargetCount; i++)
            {
                Target tg = t.Targets[i];
                // A move out of the region (onto the endless ground line) becomes an exit "goal" priced with a lower
                // bound for the rest of the trip: the field stays admissible without following the ground forever.
                int tx = DMath.UnpackX(tg.Key);
                int ty = DMath.UnpackY(tg.Key);
                int tcx = tx >> Shift;
                int tcy = ty >> Shift;
                if (tcx < runX0 || tcx > runX1 || tcy < runY0 || tcy > runTop)
                {
                    float exit = tg.SearchCost + FieldBoxRef(tx, ty);
                    n.HasExitGoal = true;
                    if (exit < n.GoalCost)
                    {
                        n.GoalCost = exit;
                    }
                    continue;
                }
                int v = FieldEntryNode(tg.Key, true);
                if (v < 0)
                { break; }
                FieldAddEdge(id, v, tg.SearchCost);
            }
            if (temp != null)
            {
                ReturnTree(temp);
            }
            n.EdgesVersion = c.Version;
            if (fieldPhase == PhaseSearch && n.GoalCost < fieldNext[id] && fieldClosed[id] != fieldStamp)
            {
                fieldNext[id] = n.GoalCost;
                PathEngine.HeapPush(fieldHeap, n.GoalCost, id);
            }
            return work;
        }

        // ------------------------------------------------------------------ query side

        private void FieldBeginQuery(PathQuery q, QueryState s)
        {
            s.FieldActive = false;
            s.BoundFieldVersion = -1;
            if (!q.UseGoalField || fieldGoal == null)
            { return; }
            fieldWantedTime = fieldNow;
            if (!FieldEnabled || !fieldPublished || fieldOverCap || FieldBoundCount > FieldMaxBound)
            { return; }
            s.FieldActive = true;
            FieldQueries++;
            float f = 1f;
            f = Math.Min(f, refWalk / q.WalkSpeed);
            f = Math.Min(f, refClimb / q.ClimbSpeed);
            s.FieldFactor = f;
            physics.HeuristicSpeeds(q, out s.SecX, out s.SecUp, out s.SecDown);
        }

        /// <summary>Called when a sale-point query finishes: tracks how expensive such queries are without the field.</summary>
        internal void NoteSaleQueryWork(PathQuery q)
        {
            if (q.HState == null || q.HState.FieldActive)
            { return; }
            int work = q.HState.Pops;
            SaleQueryWorkAvg = SaleQueryWorkAvg <= 0f ? work : SaleQueryWorkAvg * 0.9f + work * 0.1f;
        }

        private float FieldHeuristic(QueryState s, byte type, long dkey, int nx, int ny)
        {
            // Over the node cap the snapshot stops receiving change bounds: 0 is the only safe answer for queries in flight.
            if (fieldOverCap)
            { return 0f; }
            int id;
            if (type != TEntry || !fieldEntryIndex.TryGetValue(dkey, out id))
            { return 0f; }
            float g = fieldG[id];
            float h = float.IsPositiveInfinity(g) ? g : g * s.FieldFactor;
            if (boundPubRects.Count == 0)
            { return h; }
            FieldSyncBounds(s);
            List<int> rects = s.BoundRects;
            List<float> lbs = s.BoundLB;
            for (int i = 0; i < lbs.Count; i++)
            {
                float lb = lbs[i];
                if (lb >= h)
                { continue; }
                int r = i * 4;
                float hb = lb + GeoToRect(nx, ny, rects[r], rects[r + 1], rects[r + 2], rects[r + 3], s.SecX, s.SecUp, s.SecDown);
                if (hb < h)
                {
                    h = hb;
                }
            }
            return h;
        }

        private void FieldSyncBounds(QueryState s)
        {
            List<int> boxes = fieldGoal.GoalBoxes;
            if (s.BoundFieldVersion != fieldVersion)
            {
                s.BoundFieldVersion = fieldVersion;
                s.BoundSeen = 0;
                s.BoundRects.Clear();
                s.BoundLB.Clear();
            }
            int count = boundPubRects.Count / 4;
            for (; s.BoundSeen < count; s.BoundSeen++)
            {
                int r = s.BoundSeen * 4;
                int x0 = boundPubRects[r] << Shift;
                int y0 = boundPubRects[r + 1] << Shift;
                int x1 = (boundPubRects[r + 2] << Shift) + CS - 1;
                int y1 = (boundPubRects[r + 3] << Shift) + CS - 1;
                s.BoundRects.Add(x0);
                s.BoundRects.Add(y0);
                s.BoundRects.Add(x1);
                s.BoundRects.Add(y1);
                s.BoundLB.Add(RectToBoxes(x0, y0, x1, y1, boxes, s.SecX, s.SecUp, s.SecDown));
            }
        }

        /// <summary>Lower bound (reference speeds) on seconds from a node to the nearest goal box.</summary>
        private float FieldBoxRef(int nx, int ny)
        {
            List<int> boxes = fieldGoal.GoalBoxes;
            if (boxes == null || boxes.Count < 4)
            { return 0f; }
            return PathEngine.BoxHeuristic(boxes, nx, ny, refSecX, refSecUp, refSecDown);
        }

        /// <summary>Lower bound on seconds from a node to anywhere in a rectangle (nav cells).</summary>
        private static float GeoToRect(int nx, int ny, int x0, int y0, int x1, int y1, float secX, float secUp, float secDown)
        {
            int dx = nx < x0 ? x0 - nx : (nx > x1 ? nx - x1 : 0);
            float t = dx * secX;
            if (ny < y0)
            {
                t = Math.Max(t, (y0 - ny) * secUp);
            }
            else if (ny > y1)
            {
                t = Math.Max(t, (ny - y1) * secDown);
            }
            return t;
        }

        /// <summary>Lower bound on seconds from anywhere in a rectangle to the nearest goal box.</summary>
        private static float RectToBoxes(int x0, int y0, int x1, int y1, List<int> boxes, float secX, float secUp, float secDown)
        {
            if (boxes == null || boxes.Count < 4)
            { return 0f; }
            float best = float.MaxValue;
            for (int i = 0; i + 3 < boxes.Count; i += 4)
            {
                int bx0 = boxes[i];
                int by0 = boxes[i + 1];
                int bx1 = boxes[i + 2];
                int by1 = boxes[i + 3];
                int gap = Math.Max(0, Math.Max(bx0 - x1, x0 - bx1));
                float t = gap * secX;
                if (y1 < by0)
                {
                    t = Math.Max(t, (by0 - y1) * secUp);
                }
                else if (y0 > by1)
                {
                    t = Math.Max(t, (y0 - by1) * secDown);
                }
                if (t < best)
                {
                    best = t;
                }
            }
            return best;
        }
    }
}
