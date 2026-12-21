using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// Runs path queries under a per-frame expansion budget (time slicing). Interactive queries (the player's, a
    /// drag-deploy) go first; all others (the crew's job searches, routes and sale trips) are served in the order they were
    /// asked for, with a small head start per priority level, so no kind of query waits for ever behind another.
    /// Node-to-node results are cached and shared between agents with the same start/goal (e.g. a crew walking the
    /// same camp-to-site route). Cached paths are re-validated against current terrain support before reuse.
    /// </summary>
    public sealed class PathScheduler
    {
        private sealed class CacheEntry
        {
            public PathStep[] Steps;
            public float Cost;
            public double Time;
        }

        private readonly PathEngine engine;
        private readonly HierarchicalPlanner hierarchy;
        private readonly NavGrid nav;
        private readonly List<PathQuery> active = new List<PathQuery>();
        private readonly Dictionary<long, CacheEntry> cache = new Dictionary<long, CacheEntry>();
        private readonly Queue<long> cacheOrder = new Queue<long>();

        /// <summary>Failed node routes by cache key: the nav version they failed on and why (see TryFailedBefore).</summary>
        private readonly Dictionary<long, int> failedVersion = new Dictionary<long, int>();
        private readonly Dictionary<long, string> failedReason = new Dictionary<long, string>();
        public int MaxFailedEntries = 256;
        /// <summary>Node routes answered "failed" from memory: the same route had failed and the ground has not changed since.</summary>
        public long FailedCacheHits;

        /// <summary>
        /// Priorities below this are interactive (the player's own routes are 0, a drag-deploy 3): always ahead of the rest.
        /// The rest (5 job search, 6 route, 7 sale trip) is background work.
        /// </summary>
        public const int BackgroundPriority = 5;
        /// <summary>
        /// Background queries are served by the time they were asked for (sim seconds) plus this much per priority level:
        /// asked at the same moment, the lower number goes first, as before; but one that has waited longer goes first
        /// whatever its kind. With the strict order a busy crew at high speed kept job searches (5) coming, and routes (6)
        /// and sale trips (7) behind them were never served (485 workers at x10: no sale in 300 s).
        /// </summary>
        public double AgingSecondsPerPriority = 0.25;
        /// <summary>
        /// Most of a frame's path time interactive queries may take while background queries wait (the rest of the frame is
        /// the background's; time the background does not use goes back to them). A route to somewhere unreachable costs a
        /// full search, and asked for again and again (clicks) it took every frame whole.
        /// </summary>
        public float InteractiveShare = 0.6f;
        private long frameInteractiveTicks;
        private long frameInteractiveCap;
        /// <summary>Waiting time (sim seconds, asked to answered) by kind: 0 interactive, 1 job search, 2 route, 3 sale trip (any goal test).</summary>
        public readonly double[] WaitSum = new double[4];
        public readonly double[] WaitMax = new double[4];
        public readonly long[] WaitCount = new long[4];

        public int BudgetPerFrame = 16000;
        public int MaxCacheEntries = 512;
        public double CacheLifetime = 30.0;
        public double Now;

        public int LastFrameExpansions;
        public int LastFrameCompleted;
        public long TotalQueries;
        public long CacheHits;
        public long Failures;
        /// <summary>Failures by goal mode (Node, Predicate, Evaluator) x reason (search limit, unreachable, other).</summary>
        public readonly long[] FailuresBy = new long[12];
        /// <summary>Diagnostic tools only: when set, one line per failed query is added (the first 400).</summary>
        public List<string> FailLog;
        /// <summary>Stopwatch ticks and node expansions spent on queries, by goal mode (Node, Predicate, Evaluator); [3] = hierarchical ones of any mode.</summary>
        public readonly long[] ModeTicks = new long[4];
        public readonly long[] ModeExpansions = new long[4];
        public long FieldTicksTotal;
        /// <summary>"No jumps" queries that hit the flat node limit and were searched again with jumps.</summary>
        public long JumpFallbacks;
        /// <summary>Hierarchical queries that hit the node limit and were searched again flat.</summary>
        public long FlatFallbacks;
        /// <summary>Only a node goal this near (nav cells, 51.2 m) is searched again flat: a far or unreachable one would crawl twice.</summary>
        public int FlatFallbackNav = 512;
        public long HierarchicalQueries;
        public long FlatQueries;

        /// <summary>Queries farther than this (nav cells, Chebyshev) use the hierarchical planner.</summary>
        public int HierarchyMinNav = 48;
        public bool HierarchyEnabled = true;
        public int LastFrameFieldWork;

        /// <summary>
        /// Path work per rendered frame (all sim sub-steps together), in milliseconds. Without it, a slow frame runs three
        /// sub-steps, each with the full unit budget, which makes the next frame slow as well (the startup profile showed job
        /// searches holding frames at 100+ ms with 500+ workers). Only active once BeginFrame is called (the game loop does;
        /// tests and tools that tick the world directly keep the per-tick unit budget).
        /// </summary>
        public float FrameBudgetMs = 4f;
        /// <summary>
        /// Adaptive part of the frame budget: path work may also use what the previous frame left of TargetFrameMs (that
        /// frame's time minus its own path work), up to MaxFrameBudgetMs. MaxFrameBudgetMs = FrameBudgetMs gives a fixed budget.
        /// </summary>
        public float TargetFrameMs = 16.67f;
        /// <summary>Kept free below TargetFrameMs: the time check runs between slices, so path work can overshoot a little.</summary>
        public float FrameMarginMs = 1.5f;
        public float MaxFrameBudgetMs = 12f;
        /// <summary>
        /// Goal field upkeep per rendered frame (ms), on top of the query budget. It used to get its full unit budget in
        /// every sim sub-step: at speed x3 a slow frame runs nine sub-steps, so the field alone took about 100 ms of the
        /// next frame and the frame rate never came back (slow frame log, 220 m deep mine with 67 workers).
        /// </summary>
        public float FieldFrameBudgetMs = 2.5f;
        private long fieldTicksLeft;
        /// <summary>Measured cost of one unit of field work (stopwatch ticks), smoothed. 0 until the first measurement.</summary>
        private double fieldTicksPerUnit;
        /// <summary>Path time (ms) spent in the previous rendered frame, and the budget the current frame was given.</summary>
        public double LastFramePathMs;
        public double LastFrameBudgetMs;
        public double BudgetMsSum;
        public long BudgetFrames;
        private long frameTicksUsed;
        /// <summary>Units a query runs between two time checks while the time budget is active (keeps the overshoot small).</summary>
        public int TimeSliceUnits = 1000;
        public long Completed;
        public double LatencySum;
        private bool frameBudgetActive;
        private int frameUnitsLeft;
        private long frameTicksLeft;
        private bool frameDidWork;

        public PathScheduler(PathEngine engine, NavGrid nav, HierarchicalPlanner hierarchy)
        {
            this.engine = engine;
            this.nav = nav;
            this.hierarchy = hierarchy;
        }

        public HierarchicalPlanner Hierarchy
        {
            get { return hierarchy; }
        }

        /// <summary>
        /// A goal held by the back wall alone at an odd row or column is off the planned lattice (NavEdges.Lattice): the
        /// route goes to the next lattice node around it instead (at most one cell away, 10-14 cm).
        /// </summary>
        private void SnapGoalToLattice(PathQuery q)
        {
            int gx = q.GoalNx;
            int gy = q.GoalNy;
            NavFlags f = nav.Flags(gx, gy);
            if (NavEdges.Lattice(f, gx, gy))
            { return; }
            int bx = gx - (gx & 1);
            int by = gy - (gy & 1);
            for (int k = 0; k < 4; k++)
            {
                int cx = (k & 1) != 0 && (gx & 1) != 0 ? bx + 2 : bx;
                int cy = (k & 2) != 0 && (gy & 1) != 0 ? by + 2 : by;
                NavFlags c = nav.Flags(cx, cy);
                if ((c & NavFlags.Fit) != 0 && (c & NavFlags.Support) != 0 &&
                    (!q.Barrier.Active || !q.Barrier.ContainsNode(nav, cx, cy)))
                {
                    q.GoalNx = cx;
                    q.GoalNy = cy;
                    return;
                }
            }
        }

        private bool UseHierarchy(PathQuery q)
        {
            if (hierarchy == null || !HierarchyEnabled || !q.AllowHierarchy || q.CrewTransit ||
                q.FlatFallback || q.Mode == GoalMode.Evaluator)
            { return false; }
            if (q.Mode == GoalMode.Node)
            { return Math.Max(Math.Abs(q.GoalNx - q.StartNx), Math.Abs(q.GoalNy - q.StartNy)) > HierarchyMinNav; }
            if (q.GoalClusters == null || q.GoalClusters.Count == 0)
            { return false; }
            int sx = q.StartNx >> WorldConstants.NavChunkShift;
            int sy = q.StartNy >> WorldConstants.NavChunkShift;
            int span = Math.Max(1, HierarchyMinNav >> WorldConstants.NavChunkShift);
            for (int i = 0; i < q.GoalClusters.Count; i++)
            {
                long k = q.GoalClusters[i];
                if (Math.Max(Math.Abs(DMath.UnpackX(k) - sx), Math.Abs(DMath.UnpackY(k) - sy)) <= span)
                { return false; }
            }
            return true;
        }

        private void BeginQuery(PathQuery q)
        {
            if (q.Mode == GoalMode.Node)
            {
                SnapGoalToLattice(q);
            }
            q.UsedHierarchy = UseHierarchy(q);
            if (q.UsedHierarchy)
            {
                HierarchicalQueries++;
                hierarchy.Begin(q);
                return;
            }
            FlatQueries++;
            engine.Begin(q);
        }

        /// <summary>False: a broken walk's rest is never used, every request is a whole search (A/B measurements only).</summary>
        public bool UseJoinRepair = true;
        /// <summary>Most nodes the search for the way back onto a broken walk's rest may settle.</summary>
        public int JoinMaxNodes = 400;
        /// <summary>The first nodes of the rest that the way back may end on.</summary>
        private const int JoinTargets = 48;
        /// <summary>The steps after the joining node whose moves are looked up in the graph as it is now.</summary>
        private const int JoinProbeSteps = 16;
        private readonly Dictionary<long, int> joinMap = new Dictionary<long, int>(JoinTargets * 2);
        private readonly List<int> joinBox = new List<int>(4);

        private struct StepProbe : INavEdgeSink
        {
            public int Tx;
            public int Ty;
            public StepKind Kind;
            public byte Bit;
            public bool Found;

            public void OnEdge(ref NavEdge e)
            {
                if (e.Tx != Tx || e.Ty != Ty || e.Kind != Kind)
                { return; }
                if (e.Kind == StepKind.Jump && (e.JumpMask & Bit) == 0)
                { return; }
                Found = true;
            }
        }

        /// <summary>The move of a route step exists in the graph as it is now, for this query's jumps.</summary>
        private bool StepExists(PathQuery q, int fx, int fy, PathStep st)
        {
            if (st.Kind == StepKind.Jump && (!q.AllowJumps || !JumpsOn))
            { return false; }
            StepProbe p = new StepProbe { Tx = st.Nx, Ty = st.Ny, Kind = st.Kind, Bit = (byte)(1 << (int)q.JumpClass) };
            NavEdges.All(nav, engine, fx, fy, ref p);
            return p.Found;
        }

        /// <summary>The move of a route step from (fx, fy) exists in the graph as it is now, for this query's jumps (tests).</summary>
        public bool StepExistsNow(PathQuery q, int fx, int fy, PathStep st)
        {
            nav.Refresh();
            return StepExists(q, fx, fy, st);
        }

        /// <summary>False: routes to and from the sale point are never shared between agents (A/B measurements only).</summary>
        public bool UseRouteMemo = true;
        /// <summary>Game seconds a remembered route may be handed on; after that the next agent searches afresh.</summary>
        public double MemoLifetime = 60.0;
        private const int MemoSlots = 96;
        /// <summary>Nav cells between an asker and a remembered route's first node (and its box) for the short search to be tried.</summary>
        private const int JoinNear = 24;
        /// <summary>Nav cells between a goal and the end of a remembered route from the sale point.</summary>
        private const int MemoGoalNear = 32;

        /// <summary>A route some agent was given: up (to a sale point) or down (from a sale point to a work place).</summary>
        private sealed class Memo
        {
            public readonly List<PathStep> Steps = new List<PathStep>(512);
            public int Sx;
            public int Sy;
            public int Ex;
            public int Ey;
            public double Time = -1e9;
        }

        private readonly Memo[] memoUp = NewMemos();
        private readonly Memo[] memoDown = NewMemos();
        private readonly List<PathStep> joinScratch = new List<PathStep>(1024);

        private static Memo[] NewMemos()
        {
            Memo[] m = new Memo[MemoSlots];
            for (int i = 0; i < m.Length; i++)
            {
                m[i] = new Memo();
            }
            return m;
        }

        private static bool IsUpQuery(PathQuery q)
        {
            return q.Mode == GoalMode.Predicate && q.UseGoalField && q.Priority >= BackgroundPriority;
        }

        private static bool IsDownQuery(PathQuery q)
        {
            return q.Mode == GoalMode.Node && q.FromSale;
        }

        private static int Cheb(int ax, int ay, int bx, int by)
        {
            return Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));
        }

        /// <summary>A remembered route this query may be able to walk most of, or null. For a down route `down` is true.</summary>
        private Memo PickMemo(PathQuery q, out bool down)
        {
            down = IsDownQuery(q);
            if (!UseRouteMemo || (!down && !IsUpQuery(q)))
            { return null; }
            Memo[] all = down ? memoDown : memoUp;
            Memo best = null;
            int bestD = int.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                Memo m = all[i];
                if (Now - m.Time > MemoLifetime || Cheb(m.Sx, m.Sy, q.StartNx, q.StartNy) > JoinNear)
                { continue; }
                int d = down ? Cheb(m.Ex, m.Ey, q.GoalNx, q.GoalNy) : Cheb(m.Sx, m.Sy, q.StartNx, q.StartNy);
                if (down && d > MemoGoalNear)
                { continue; }
                if (d < bestD)
                {
                    bestD = d;
                    best = m;
                }
            }
            return best;
        }

        /// <summary>Remembers a route that was just found, for the next agents that go the same way.</summary>
        private void Remember(PathQuery q)
        {
            bool down = IsDownQuery(q);
            if (!UseRouteMemo || (!down && !IsUpQuery(q)) || q.Steps.Count < 24 || q.Steps.Count > 4096)
            { return; }
            // A route put together from a remembered one is as old as that one: every MemoLifetime someone searches afresh.
            double time = q.Joined ? q.JoinTime : Now;
            // One that needed a second search may hold a way there and back: not handed on.
            if (q.Joined && (time < 0 || q.JoinSecond))
            { return; }
            Memo[] all = down ? memoDown : memoUp;
            Memo slot = null;
            for (int i = 0; i < all.Length; i++)
            {
                Memo m = all[i];
                bool same = down ? Cheb(m.Ex, m.Ey, q.EndNx, q.EndNy) <= 4 : Cheb(m.Sx, m.Sy, q.StartNx, q.StartNy) <= 4;
                if (same && Now - m.Time <= MemoLifetime)
                {
                    if (m.Time > time)
                    { return; }
                    slot = m;
                    break;
                }
                if (slot == null || m.Time < slot.Time)
                {
                    slot = m;
                }
            }
            slot.Steps.Clear();
            for (int i = 0; i < q.Steps.Count; i++)
            {
                slot.Steps.Add(q.Steps[i]);
            }
            slot.Sx = q.StartNx;
            slot.Sy = q.StartNy;
            slot.Ex = q.EndNx;
            slot.Ey = q.EndNy;
            slot.Time = time;
        }

        private void ClearMemos()
        {
            for (int i = 0; i < MemoSlots; i++)
            {
                memoUp[i].Time = -1e9;
                memoDown[i].Time = -1e9;
            }
        }

        /// <summary>
        /// Answers a query from an older route (`tail`) instead of a whole search. The part of the route that still
        /// stands, from its front, is used: a short search leads from where the agent stands onto its first nodes, the
        /// route is followed to where it comes nearest the goal (a node goal) or to its end (a sale point), and when that
        /// is not the goal a second short search leads on from there.
        /// What is taken from the old route is checked against the ground as it is now: every node must still be a
        /// standing place, every jump must still be there for this agent, and the moves of the first steps after the
        /// joining node must exist. Returns the work done in search units; the query is done (Succeeded) or as it was (Queued).
        /// </summary>
        private int TryJoin(PathQuery q, List<PathStep> tail, int slot, bool repairOwnRoute = false)
        {
            int n = tail.Count;
            if (n == 0 || n > 4096 || q.Mode == GoalMode.Evaluator || (q.Mode == GoalMode.Predicate && q.GoalTest == null))
            { return 0; }
            JobSearchStats.Diag[slot]++;
            if (q.Mode == GoalMode.Node)
            {
                SnapGoalToLattice(q);
            }
            int used = 0;
            // [first, end) stands. What is gone at the front (the place the walk broke on) is skipped.
            int first = 0;
            // A cave-in can leave a few walkable steps just before the break.
            // Rejoining those steps would spend the second search on the entire
            // trip. For a broken walk, aim just beyond the nearby obstruction.
            if (repairOwnRoute)
            {
                for (int i = 0; i < n && i <= JoinProbeSteps; i++)
                {
                    if (nav.IsValidNode(tail[i].Nx, tail[i].Ny)) continue;
                    first = i;
                    break;
                }
            }
            while (first < n && first < JoinTargets && !nav.IsValidNode(tail[first].Nx, tail[first].Ny))
            {
                first++;
            }
            if (first >= n || first >= JoinTargets)
            {
                JobSearchStats.Diag[28]++;
                return used;
            }
            // Too far from the route (a fall after the break): the short search cannot reach it. Asked before the long look below.
            int bx0 = int.MaxValue;
            int by0 = int.MaxValue;
            int bx1 = int.MinValue;
            int by1 = int.MinValue;
            for (int i = first; i < n && i < first + JoinTargets; i++)
            {
                bx0 = Math.Min(bx0, tail[i].Nx);
                by0 = Math.Min(by0, tail[i].Ny);
                bx1 = Math.Max(bx1, tail[i].Nx);
                by1 = Math.Max(by1, tail[i].Ny);
            }
            if (Math.Max(q.StartNx < bx0 ? bx0 - q.StartNx : (q.StartNx > bx1 ? q.StartNx - bx1 : 0), q.StartNy < by0 ? by0 - q.StartNy : (q.StartNy > by1 ? q.StartNy - by1 : 0)) > JoinNear)
            {
                JobSearchStats.Diag[29]++;
                return used;
            }
            int end = first + 1;
            while (end < n)
            {
                PathStep st = tail[end];
                if (!nav.IsValidNode(st.Nx, st.Ny))
                { break; }
                if (st.Kind == StepKind.Jump || st.Kind == StepKind.Fall)
                {
                    used++;
                    if (!StepExists(q, tail[end - 1].Nx, tail[end - 1].Ny, st))
                    { break; }
                }
                end++;
            }
            int probes = 0;
            for (int i = first + 1; i < end && i <= first + JoinProbeSteps; i++)
            {
                if (++probes > 64)
                { return used + probes; }
                if (!StepExists(q, tail[i - 1].Nx, tail[i - 1].Ny, tail[i]))
                {
                    first = i;
                }
            }
            used += probes + ((end - first) >> 4);
            joinMap.Clear();
            int x0 = int.MaxValue;
            int y0 = int.MaxValue;
            int x1 = int.MinValue;
            int y1 = int.MinValue;
            for (int i = first; i < end && i < first + JoinTargets; i++)
            {
                PathStep st = tail[i];
                joinMap[PathEngine.GroundKey(st.Nx, st.Ny)] = i;
                x0 = Math.Min(x0, st.Nx);
                y0 = Math.Min(y0, st.Ny);
                x1 = Math.Max(x1, st.Nx);
                y1 = Math.Max(y1, st.Ny);
            }
            // Too far from the route (a fall after the break): the short search cannot reach it.
            int far = Math.Max(q.StartNx < x0 ? x0 - q.StartNx : (q.StartNx > x1 ? q.StartNx - x1 : 0), q.StartNy < y0 ? y0 - q.StartNy : (q.StartNy > y1 ? q.StartNy - y1 : 0));
            if (far > JoinNear)
            {
                JobSearchStats.Diag[29]++;
                return used;
            }
            joinBox.Clear();
            joinBox.Add(x0);
            joinBox.Add(y0);
            joinBox.Add(x1);
            joinBox.Add(y1);
            int maxNodes = q.MaxNodes;
            bool noAllowance = q.NoAllowance;
            int startNx = q.StartNx;
            int startNy = q.StartNy;
            q.MaxNodes = JoinMaxNodes;
            q.NoAllowance = true;
            q.JoinStage = true;
            q.UsedHierarchy = false;
            engine.JoinMap = joinMap;
            engine.JoinBox = joinBox;
            engine.Begin(q);
            while (q.Status == QueryStatus.Running)
            {
                used += engine.Run(q, JoinMaxNodes + 1);
            }
            q.JoinStage = false;
            int at = 0;
            bool ok = q.Status == QueryStatus.Succeeded && joinMap.TryGetValue(PathEngine.GroundKey(q.EndNx, q.EndNy), out at);
            if (ok)
            {
                // The moves of the first steps after the joining node, in the graph as it is now: the route is used up to the first that is gone.
                for (int i = at + 1; i < end && i <= at + JoinProbeSteps; i++)
                {
                    used++;
                    if (!StepExists(q, tail[i - 1].Nx, tail[i - 1].Ny, tail[i]))
                    {
                        end = i;
                        break;
                    }
                }
                // Leave the old route where it comes nearest the goal (a sale point: at its end), and search on from there.
                int cut = end - 1;
                bool there;
                if (q.Mode == GoalMode.Node)
                {
                    cut = at;
                    int cutD = Cheb(tail[at].Nx, tail[at].Ny, q.GoalNx, q.GoalNy);
                    for (int i = at + 1; i < end; i++)
                    {
                        int d = Cheb(tail[i].Nx, tail[i].Ny, q.GoalNx, q.GoalNy);
                        if (d < cutD)
                        {
                            cutD = d;
                            cut = i;
                        }
                    }
                    there = cutD == 0;
                }
                else
                {
                    there = q.GoalTest(tail[cut].Nx, tail[cut].Ny);
                }
                joinScratch.Clear();
                for (int i = 0; i < q.Steps.Count; i++)
                {
                    joinScratch.Add(q.Steps[i]);
                }
                for (int i = at + 1; i <= cut; i++)
                {
                    joinScratch.Add(tail[i]);
                }
                engine.Release(q);
                q.Steps.Clear();
                if (there)
                {
                    q.Status = QueryStatus.Succeeded;
                }
                else
                {
                    q.JoinSecond = true;
                    q.StartNx = tail[cut].Nx;
                    q.StartNy = tail[cut].Ny;
                    q.MaxNodes = JoinMaxNodes * 2;
                    q.Expanded = 0;
                    engine.Begin(q);
                    while (q.Status == QueryStatus.Running)
                    {
                        used += engine.Run(q, JoinMaxNodes * 2 + 1);
                    }
                    q.StartNx = startNx;
                    q.StartNy = startNy;
                    ok = q.Status == QueryStatus.Succeeded;
                    if (!ok)
                    {
                        JobSearchStats.Diag[27]++;
                    }
                }
                if (ok)
                {
                    for (int i = 0; i < q.Steps.Count; i++)
                    {
                        joinScratch.Add(q.Steps[i]);
                    }
                    q.Steps.Clear();
                    for (int i = 0; i < joinScratch.Count; i++)
                    {
                        q.Steps.Add(joinScratch[i]);
                    }
                }
            }
            else
            {
                JobSearchStats.Diag[30]++;
            }
            q.MaxNodes = maxNodes;
            q.NoAllowance = noAllowance;
            JobSearchStats.Diag[slot + 2] += used;
            if (ok)
            {
                q.EndNx = q.Steps.Count > 0 ? q.Steps[q.Steps.Count - 1].Nx : startNx;
                q.EndNy = q.Steps.Count > 0 ? q.Steps[q.Steps.Count - 1].Ny : startNy;
                q.Joined = true;
                q.Expanded = used;
                JobSearchStats.Diag[slot + 1]++;
                return used;
            }
            engine.Release(q);
            q.Steps.Clear();
            q.Status = QueryStatus.Queued;
            q.FailReason = null;
            q.Expanded = 0;
            return used;
        }

        /// <summary>
        /// Before a whole search: the rest of the agent's own broken walk, then a route another agent was given to or
        /// from the sale point. Returns the work done; the query is done or still Queued.
        /// </summary>
        private int TryOlderRoutes(PathQuery q)
        {
            int used = 0;
            List<PathStep> own = q.Join;
            q.Join = null;
            q.JoinTried = true;
            q.JoinSecond = false;
            q.JoinTime = -1.0;
            if (own != null && UseJoinRepair)
            {
                used += TryJoin(q, own, q.Priority == 7 ? 23 : 20, repairOwnRoute: true);
                if (q.IsDone)
                { return used; }
            }
            bool down;
            Memo m = PickMemo(q, out down);
            if (m != null)
            {
                used += TryJoin(q, m.Steps, down ? 35 : 32);
                if (q.IsDone)
                {
                    q.JoinTime = m.Time;
                }
            }
            return used;
        }

        private int RunQuery(PathQuery q, int budget)
        {
            return q.UsedHierarchy ? hierarchy.Run(q, budget) : engine.Run(q, budget);
        }

        private void ReleaseQuery(PathQuery q)
        {
            if (q.UsedHierarchy)
            {
                hierarchy.Release(q);
                return;
            }
            engine.Release(q);
        }

        public PathEngine Engine
        {
            get { return engine; }
        }

        public int ActiveCount
        {
            get { return active.Count; }
        }

        /// <summary>
        /// A "no jumps" route goes through the hierarchy with every jump move masked (its own band there), so a far goal no
        /// longer runs a flat search into the node limit. If even that runs out of nodes, a route with jumps beats no route:
        /// the query runs once more as an ordinary one. If that fails too, the failure is the one any agent would get.
        /// A goal that cannot be reached without jumping fails "unreachable" and is not retried (the agent asks again with
        /// jumps when its NoJumpUntil runs out).
        /// </summary>
        private bool RetryWithJumps(PathQuery q)
        {
            if (q.AllowJumps || q.JumpFallback || q.Status != QueryStatus.Failed || q.FailReason != "search_limit" || !JumpsOn)
            { return false; }
            // A short second try (NoAllowance) has its own fallback: it is not run again over the jumps its asker avoids.
            if (q.NoAllowance)
            { return false; }
            ReleaseQuery(q);
            q.AllowJumps = true;
            q.JumpFallback = true;
            q.FailReason = null;
            q.Status = QueryStatus.Queued;
            JumpFallbacks++;
            return true;
        }

        /// <summary>
        /// A hierarchical search builds a whole-cluster tree for every border entry it opens. In open dug space, where the
        /// back wall is climbed anywhere, a cold cluster has many entries and a short route out of a shaft ran past the node
        /// limit while a flat search needs a few thousand nodes: a hierarchical search for a node goal within FlatFallbackNav
        /// (51 m), or for any goal given by a test (a sale point), that runs out of nodes is run once more flat, with the same
        /// limit, before the query fails (at most twice the work). A farther node goal is not: an unreachable one would crawl
        /// the open ground a second time.
        /// </summary>
        private bool RetryFlat(PathQuery q)
        {
            if (!q.UsedHierarchy || q.FlatFallback)
            { return false; }
            // Shared cluster trees know only terrain. Keep their long routes if safe.
            // A collision needs a constrained search even beyond FlatFallbackNav.
            if (q.Status == QueryStatus.Succeeded && q.Barrier.BlocksRoute(nav, q))
            {
                q.Steps.Clear();
            }
            else
            {
                if (q.Status != QueryStatus.Failed || q.FailReason != "search_limit")
                { return false; }
                if (q.Mode == GoalMode.Node && Math.Max(Math.Abs(q.GoalNx - q.StartNx), Math.Abs(q.GoalNy - q.StartNy)) > FlatFallbackNav)
                { return false; }
            }
            ReleaseQuery(q);
            q.FlatFallback = true;
            q.FailReason = null;
            q.Status = QueryStatus.Queued;
            FlatFallbacks++;
            return true;
        }

        private bool JumpsOn
        {
            get { return nav.Jumps != null && nav.Jumps.Enabled; }
        }

        private long CacheKey(PathQuery q)
        {
            ulong h = DMath.Hash3(q.StartNx, q.StartNy, DMath.PackXY(q.GoalNx, q.GoalNy), (ulong)(q.WalkSpeed * 1000f) * 31UL + (ulong)(q.ClimbSpeed * 1000f));
            long key = (long)(h & 0x7FFFFFFFFFFFFFFFUL);
            // A failed floor-to-floor drop does not rule out a descent via wall grips.
            if (q.FrameDescent) key ^= 0x100L;
            if (q.ShaftReturn) key ^= 0x200L;
            if (q.CrewTransit) key ^= 0x400L;
            if (JumpsOn)
            {
                if (!q.AllowJumps)
                {
                    // A "no jumps" route is never handed to an agent that may jump, nor the other way round.
                    key ^= 8L;
                }
                if (nav.Jumps.Emitted > 0)
                {
                    // Once the map has shown a jump edge, routes may differ by load band and are shared within a band only.
                    // Before that (and on maps that never have one) the key is the old one: sharing is exactly as before.
                    key ^= ((long)q.JumpClass + 1L) << 4;
                }
            }
            return key;
        }

        public void Submit(PathQuery q)
        {
            using (StartupProfiler.Measure(ProfScope.PathSubmit))
            {
                SubmitInner(q);
            }
        }

        private void SubmitInner(PathQuery q)
        {
            TotalQueries++;
            q.RequestedAt = Now;
            q.FlatFallback = false;
            q.FromCache = false;
            // Route rejoining only probes a short prefix. A sign may be farther along.
            q.JoinTried = q.FreshRoute || q.Barrier.Active;
            q.Joined = false;
            if (q.Mode == GoalMode.Node && q.Barrier.Active && q.Barrier.ContainsNode(nav, q.GoalNx, q.GoalNy))
            {
                q.Steps.Clear();
                q.FailReason = "unreachable";
                q.Status = QueryStatus.Failed;
                return;
            }
            if (q.StartNx == q.GoalNx && q.StartNy == q.GoalNy && q.Mode == GoalMode.Node)
            {
                q.Steps.Clear();
                q.CostSeconds = 0f;
                q.EndNx = q.GoalNx;
                q.EndNy = q.GoalNy;
                q.Status = QueryStatus.Succeeded;
                return;
            }
            if (q.Mode == GoalMode.Node && !q.FreshRoute && TryCache(q))
            {
                CacheHits++;
                return;
            }
            if (q.Mode == GoalMode.Node && !q.Barrier.Active && TryFailedBefore(q))
            {
                FailedCacheHits++;
                return;
            }
            q.Status = QueryStatus.Queued;
            // New queries are the youngest: the place is near the end, found from there.
            int insertAt = active.Count;
            while (insertAt > 0 && Before(q, active[insertAt - 1]))
            {
                insertAt--;
            }
            active.Insert(insertAt, q);
        }

        /// <summary>Service order: interactive ones by priority, then background ones by age (see AgingSecondsPerPriority). Equal ones keep their order.</summary>
        private bool Before(PathQuery a, PathQuery b)
        {
            bool ia = a.Priority < BackgroundPriority;
            bool ib = b.Priority < BackgroundPriority;
            if (ia != ib)
            { return ia; }
            if (ia)
            { return a.Priority < b.Priority; }
            return BackgroundOrder(a) < BackgroundOrder(b);
        }

        // Give an already assigned trip one age interval over speculative
        // work searches. It remains background work and cannot outrank input.
        private double BackgroundOrder(PathQuery q) =>
            q.RequestedAt + AgingSecondsPerPriority * (q.AssignedTrip ? BackgroundPriority - 1 : q.Priority);

        /// <summary>
        /// The same route (start, goal, speeds, jump band) failed before and the nav graph is exactly as it was then: it
        /// fails again without a search. Any change to the ground bumps nav.Version (or is still pending), so a route that
        /// has become possible is always searched.
        /// </summary>
        private bool TryFailedBefore(PathQuery q)
        {
            if (failedVersion.Count == 0)
            { return false; }
            long key = CacheKey(q);
            int version;
            if (!failedVersion.TryGetValue(key, out version))
            { return false; }
            nav.Refresh();
            if (version != nav.Version)
            {
                failedVersion.Remove(key);
                failedReason.Remove(key);
                return false;
            }
            q.Steps.Clear();
            q.FailReason = failedReason[key];
            q.Status = QueryStatus.Failed;
            q.FromCache = true;
            return true;
        }

        /// <summary>Runs a query to completion right now (tests, tools). Ignores the frame budget.</summary>
        public void RunImmediate(PathQuery q)
        {
            Submit(q);
            if (q.IsDone)
            { return; }
            active.Remove(q);
            nav.Refresh();
            BeginQuery(q);
            while (q.Status == QueryStatus.Running)
            {
                RunQuery(q, 100000);
                if (RetryFlat(q) || RetryWithJumps(q))
                {
                    BeginQuery(q);
                }
            }
            Finish(q);
        }

        private bool TryCache(PathQuery q)
        {
            CacheEntry e;
            long key = CacheKey(q);
            if (!cache.TryGetValue(key, out e))
            { return false; }
            if (Now - e.Time > CacheLifetime)
            {
                cache.Remove(key);
                return false;
            }
            for (int i = 0; i < e.Steps.Length; i++)
            {
                PathStep st = e.Steps[i];
                if (!nav.IsValidNode(st.Nx, st.Ny))
                {
                    cache.Remove(key);
                    return false;
                }
                if (st.Kind == StepKind.Jump)
                {
                    // A landing node that still stands says nothing about the flight (a deck or a repaired foundation in the way).
                    int fx = i == 0 ? q.StartNx : e.Steps[i - 1].Nx;
                    int fy = i == 0 ? q.StartNy : e.Steps[i - 1].Ny;
                    if (!q.AllowJumps || !JumpsOn || !NavJumps.EdgeExists(nav, engine, fx, fy, st.Nx, st.Ny, q.JumpClass))
                    {
                        cache.Remove(key);
                        return false;
                    }
                }
            }
            q.Steps.Clear();
            q.Steps.AddRange(e.Steps);
            q.CostSeconds = e.Cost;
            q.EndNx = q.GoalNx;
            q.EndNy = q.GoalNy;
            if (q.Barrier.BlocksRoute(nav, q))
            {
                q.Steps.Clear();
                return false;
            }
            q.Status = QueryStatus.Succeeded;
            q.FromCache = true;
            return true;
        }

        private void Store(PathQuery q)
        {
            if (q.Mode != GoalMode.Node || q.Steps.Count == 0 || q.Joined)
            { return; }
            long key = CacheKey(q);
            CacheEntry e = new CacheEntry();
            e.Steps = q.Steps.ToArray();
            e.Cost = q.CostSeconds;
            e.Time = Now;
            if (!cache.ContainsKey(key))
            {
                cacheOrder.Enqueue(key);
            }
            cache[key] = e;
            while (cache.Count > MaxCacheEntries && cacheOrder.Count > 0)
            {
                cache.Remove(cacheOrder.Dequeue());
            }
        }

        public void ClearCache()
        {
            cache.Clear();
            cacheOrder.Clear();
            ClearMemos();
            failedVersion.Clear();
            failedReason.Clear();
        }

        /// <summary>Starts a rendered frame: the unit and time budgets below are shared by every Tick until the next call.</summary>
        public void BeginFrame()
        {
            BeginFrame(1, 0f);
        }

        /// <summary>The game's search work per sim step, in cost units (see StepBudget).</summary>
        public const int GameStepBudget = 2500;
        /// <summary>The game's goal field upkeep per sim step, in field units.</summary>
        public const int GameFieldStepUnits = 600;
        /// <summary>
        /// Above 0: every sim step does this much search work, counted in cost units and never in real time, so what the
        /// agents get and when (in game time) is the same on every machine, at every frame rate and at every game speed.
        /// The game loop (GameBootstrap.RunFixedSteps) sets it and decides by real time only how many sim steps a frame
        /// runs. 0: BudgetPerFrame plain units per tick (tests and tools that tick the world directly).
        /// One cost unit is one node of a flat search; EvaluatorCost and HierCost say how many a node of a job search or
        /// of a far (hierarchical) search costs: about what they take in time.
        /// </summary>
        public int StepBudget;
        public int EvaluatorCost = 5;
        public int HierCost = 1;
        public int FieldStepUnits = GameFieldStepUnits;

        private int CostOf(PathQuery q)
        {
            if (StepBudget <= 0 || frameBudgetActive)
            { return 1; }
            return q.Mode == GoalMode.Evaluator ? EvaluatorCost : (q.UsedHierarchy ? HierCost : 1);
        }

        /// <summary>False: a fast game speed runs at full speed whatever waits here (A/B measurements only).</summary>
        public bool SpeedThrottleOn = true;
        /// <summary>Game seconds the oldest waiting query may have waited before a fast game speed is slowed down.</summary>
        public double ThrottleSlowAge = 0.25;
        /// <summary>Below this wait of the oldest query the game speeds up again.</summary>
        public double ThrottleFastAge = 0.10;
        /// <summary>The share of the asked game speed the last frame ran at (1 = all of it).</summary>
        public float SpeedShare = 1f;

        /// <summary>
        /// The share of this frame's game time to run, for a game speed above 1. Searches get the same real time per frame
        /// at any speed, so at a fast speed agents would wait many times longer in game time for their routes and the
        /// same game time would give less work than at speed 1. When queries have waited longer than at speed 1 the game
        /// runs slower than asked (never slower than speed 1), and as fast as asked again once they are served in time:
        /// the speed changes how fast time passes, not what happens in it.
        /// </summary>
        public float SpeedThrottle(float speed)
        {
            if (!SpeedThrottleOn || speed <= 1f)
            {
                SpeedShare = 1f;
                return 1f;
            }
            double oldest = 0.0;
            for (int i = 0; i < active.Count; i++)
            {
                PathQuery q = active[i];
                if (q.IsDone)
                { continue; }
                double age = Now - q.RequestedAt;
                if (age > oldest)
                {
                    oldest = age;
                }
            }
            if (oldest > ThrottleSlowAge)
            {
                SpeedShare = Math.Max(1f / speed, SpeedShare * 0.8f);
            }
            else if (oldest < ThrottleFastAge)
            {
                SpeedShare = Math.Min(1f, SpeedShare * 1.1f + 0.01f);
            }
            return SpeedShare;
        }

        /// <summary>
        /// Starts a rendered frame that runs subSteps sim ticks. lastFrameBusyMs is the main thread's busy time in the previous
        /// frame, without waiting for vsync or the frame-rate cap (0 = unknown, use FrameBudgetMs). Units: BudgetPerFrame per
        /// sub-step, as without the frame budget. Time: FrameBudgetMs, or more when the previous frame left headroom below
        /// TargetFrameMs - FrameMarginMs (its busy time minus its own path work), at most MaxFrameBudgetMs.
        /// </summary>
        public void BeginFrame(int subSteps, float lastFrameBusyMs)
        {
            LastFramePathMs = frameTicksUsed * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            frameTicksUsed = 0;
            LastFrameExpansions = 0;
            LastFrameCompleted = 0;
            LastFrameFieldWork = 0;
            double budgetMs = FrameBudgetMs;
            if (lastFrameBusyMs > 0f && MaxFrameBudgetMs > FrameBudgetMs)
            {
                double headroom = TargetFrameMs - FrameMarginMs - (lastFrameBusyMs - LastFramePathMs);
                budgetMs = Math.Max(FrameBudgetMs, Math.Min(MaxFrameBudgetMs, headroom));
            }
            LastFrameBudgetMs = budgetMs;
            BudgetMsSum += budgetMs;
            BudgetFrames++;
            frameBudgetActive = true;
            frameUnitsLeft = BudgetPerFrame * Math.Max(1, subSteps);
            frameTicksLeft = (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            frameDidWork = false;
            frameInteractiveTicks = 0;
            frameInteractiveCap = (long)(frameTicksLeft * (double)Math.Max(0f, Math.Min(1f, InteractiveShare)));
            fieldTicksLeft = (long)(FieldFrameBudgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        }

        public void Tick()
        {
            if (!frameBudgetActive)
            {
                LastFrameExpansions = 0;
                LastFrameCompleted = 0;
                LastFrameFieldWork = 0;
            }
            long tickStart = System.Diagnostics.Stopwatch.GetTimestamp();
            if (hierarchy != null)
            {
                hierarchy.Frame++;
                if (HierarchyEnabled)
                {
                    if (!frameBudgetActive)
                    {
                        long ft0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        using (StartupProfiler.Measure(ProfScope.PathField))
                        {
                            LastFrameFieldWork += hierarchy.FieldTick(Now, StepBudget > 0 ? FieldStepUnits : hierarchy.FieldBudgetPerFrame);
                        }
                        FieldTicksTotal += System.Diagnostics.Stopwatch.GetTimestamp() - ft0;
                    }
                    else if (fieldTicksLeft > 0)
                    {
                        // As many units as the time left pays for at the measured rate; a small first helping until it is known.
                        int units = fieldTicksPerUnit > 0.0 ? (int)Math.Min(hierarchy.FieldBudgetPerFrame, Math.Max(250.0, fieldTicksLeft / fieldTicksPerUnit)) : 1000;
                        long f0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        int work;
                        using (StartupProfiler.Measure(ProfScope.PathField))
                        {
                            work = hierarchy.FieldTick(Now, units);
                        }
                        long spent = System.Diagnostics.Stopwatch.GetTimestamp() - f0;
                        LastFrameFieldWork += work;
                        fieldTicksLeft -= spent;
                        // The field has its own allowance: it does not come out of the queries' time.
                        frameTicksLeft += spent;
                        if (work > 0)
                        {
                            double per = (double)spent / work;
                            fieldTicksPerUnit = fieldTicksPerUnit > 0.0 ? fieldTicksPerUnit * 0.8 + per * 0.2 : per;
                        }
                    }
                }
            }
            if (active.Count == 0)
            {
                ChargeFrame(tickStart, frameUnitsLeft);
                return;
            }
            nav.Refresh();
            int budget = frameBudgetActive ? frameUnitsLeft : (StepBudget > 0 ? StepBudget : BudgetPerFrame);
            // Two passes at most: in the first, interactive queries stop at their share of the frame while background
            // queries wait; if the background then leaves time over, the second pass gives it back to them.
            bool capInteractive = frameBudgetActive && InteractiveShare < 1f;
            bool frameOver = false;
            for (int pass = 0; pass < 2 && !frameOver; pass++)
            {
                bool deferred = false;
                int i = 0;
                while (i < active.Count && budget > 0)
                {
                    // Time budget: stop once this frame's share is used (at least one slice per frame, so nothing starves).
                    if (frameBudgetActive && frameDidWork && System.Diagnostics.Stopwatch.GetTimestamp() - tickStart >= frameTicksLeft)
                    {
                        frameOver = true;
                        break;
                    }
                    PathQuery q = active[i];
                    if (q.Status == QueryStatus.Cancelled)
                    {
                        ReleaseQuery(q);
                        active.RemoveAt(i);
                        continue;
                    }
                    if (q.IsDone)
                    {
                        // Answered from outside while it waited (a job search served by another search from the same node).
                        Finish(q);
                        active.RemoveAt(i);
                        LastFrameCompleted++;
                        continue;
                    }
                    bool capped = capInteractive && pass == 0 && q.Priority < BackgroundPriority && active[active.Count - 1].Priority >= BackgroundPriority;
                    if (capped && frameInteractiveTicks >= frameInteractiveCap && frameInteractiveTicks > 0)
                    {
                        deferred = true;
                        i++;
                        continue;
                    }
                    if (q.Status == QueryStatus.Queued && !q.JoinTried)
                    {
                        long jt0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        int joinUsed = TryOlderRoutes(q);
                        ModeTicks[(int)q.Mode] += System.Diagnostics.Stopwatch.GetTimestamp() - jt0;
                        ModeExpansions[(int)q.Mode] += joinUsed;
                        budget -= joinUsed;
                        LastFrameExpansions += joinUsed;
                        if (joinUsed > 0)
                        {
                            frameDidWork = true;
                        }
                        if (q.IsDone)
                        {
                            Finish(q);
                            active.RemoveAt(i);
                            LastFrameCompleted++;
                            continue;
                        }
                    }
                    if (q.Status == QueryStatus.Queued)
                    {
                        BeginQuery(q);
                    }
                    int allowance = Math.Min(active.Count > 1 ? Math.Max(budget / 2, 2000) : budget, budget);
                    int cost = CostOf(q);
                    if (cost > 1)
                    {
                        allowance = Math.Max(1, allowance / cost);
                    }
                    int used;
                    bool outOfTime = false;
                    long qt0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    using (StartupProfiler.Measure(q.UsedHierarchy ? ProfScope.PathHier : (q.Mode == GoalMode.Evaluator ? ProfScope.PathEval : ProfScope.PathFlat)))
                    {
                        if (!frameBudgetActive)
                        {
                            used = RunQuery(q, allowance);
                        }
                        else
                        {
                            // Same allowance as without the time budget, run in short slices (a search resumes exactly where it
                            // stopped) so the time check can end the frame's path work close to FrameBudgetMs.
                            used = 0;
                            while (used < allowance && !q.IsDone)
                            {
                                // A job search weighs a job at every node (tens of microseconds each): a full slice of it ran 20 to
                                // 40 ms past the frame's budget (slow frame log), so its slices are a tenth as long.
                                int slice = q.Mode == GoalMode.Evaluator ? Math.Max(50, TimeSliceUnits / 10) : TimeSliceUnits;
                                int chunk = RunQuery(q, Math.Min(slice, allowance - used));
                                used += chunk;
                                frameDidWork = true;
                                if (chunk == 0)
                                { break; }
                                long sliceEnd = System.Diagnostics.Stopwatch.GetTimestamp();
                                if (sliceEnd - tickStart >= frameTicksLeft)
                                {
                                    outOfTime = true;
                                    break;
                                }
                                if (capped && frameInteractiveTicks + (sliceEnd - qt0) >= frameInteractiveCap)
                                {
                                    // The interactive share of this frame is used: the background's turn (the search resumes where it stopped).
                                    deferred = true;
                                    break;
                                }
                            }
                        }
                    }
                    long qSpent = System.Diagnostics.Stopwatch.GetTimestamp() - qt0;
                    if (q.Priority < BackgroundPriority)
                    {
                        frameInteractiveTicks += qSpent;
                    }
                    int slot = q.UsedHierarchy ? 3 : (int)q.Mode;
                    ModeTicks[slot] += qSpent;
                    ModeExpansions[slot] += used;
                    budget -= Math.Max(used, 1) * cost;
                    LastFrameExpansions += used;
                    if (q.IsDone && (RetryFlat(q) || RetryWithJumps(q)))
                    {
                        // Queued again: it starts over in a later slice, behind nobody new.
                        i++;
                        if (outOfTime)
                        {
                            frameOver = true;
                            break;
                        }
                        continue;
                    }
                    if (q.IsDone)
                    {
                        Finish(q);
                        active.RemoveAt(i);
                        LastFrameCompleted++;
                        if (outOfTime)
                        {
                            frameOver = true;
                            break;
                        }
                        continue;
                    }
                    i++;
                    if (outOfTime)
                    {
                        frameOver = true;
                        break;
                    }
                }
                if (!deferred)
                { break; }
            }
            ChargeFrame(tickStart, budget);
        }

        private void ChargeFrame(long tickStart, int unitsLeft)
        {
            if (!frameBudgetActive)
            { return; }
            frameUnitsLeft = unitsLeft;
            long spent = System.Diagnostics.Stopwatch.GetTimestamp() - tickStart;
            frameTicksLeft -= spent;
            frameTicksUsed += spent;
        }

        private void Finish(PathQuery q)
        {
            Completed++;
            LatencySum += Now - q.RequestedAt;
            int kind = q.Priority < BackgroundPriority ? 0 : (q.Mode == GoalMode.Evaluator ? 1 : (q.Mode == GoalMode.Node ? 2 : 3));
            double waited = Now - q.RequestedAt;
            WaitSum[kind] += waited;
            WaitCount[kind]++;
            if (waited > WaitMax[kind])
            {
                WaitMax[kind] = waited;
            }
            if (q.UsedHierarchy && q.UseGoalField && q.Status == QueryStatus.Succeeded)
            {
                hierarchy.NoteSaleQueryWork(q);
            }
            // Do not publish worker-only detours or failures to the unrestricted cache.
            if (q.Status == QueryStatus.Succeeded && !q.Barrier.Active)
            {
                Store(q);
                Remember(q);
            }
            else if (q.Status == QueryStatus.Failed)
            {
                Failures++;
                // A search cut short on purpose (NoAllowance) says nothing about what a full search would find.
                if (!q.Barrier.Active && q.Mode == GoalMode.Node && (q.FailReason == "unreachable" || (q.FailReason == "search_limit" && !q.NoAllowance)))
                {
                    // nav.Refresh ran before this search: Version is the graph it failed on.
                    if (failedVersion.Count >= MaxFailedEntries)
                    {
                        failedVersion.Clear();
                        failedReason.Clear();
                    }
                    long fk = CacheKey(q);
                    failedVersion[fk] = nav.Version;
                    failedReason[fk] = q.FailReason;
                }
                int reason = q.FailReason == "search_limit" ? 0 : q.FailReason == "unreachable" ? 1 : 2;
                FailuresBy[(int)q.Mode * 3 + reason]++;
                if (FailLog != null && FailLog.Count < 400)
                {
                    FailLog.Add(q.Mode + " " + q.FailReason + " start " + q.StartNx + "," + q.StartNy + " expanded " + q.Expanded + " hier " + q.UsedHierarchy + " field " + q.UseGoalField + " jumps " + q.AllowJumps + " t " + Now.ToString("0"));
                }
            }
            ReleaseQuery(q);
        }
    }
}
