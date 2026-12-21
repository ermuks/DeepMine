using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DeepMine
{
    // Packed coordinates have many repeated diagonals. The default Int64
    // hash (x ^ y) chains those waypoints together in the A* lookup table.
    internal sealed class WaypointComparer : IEqualityComparer<long>
    {
        public static readonly WaypointComparer Instance = new WaypointComparer();
        public bool Equals(long a, long b) => a == b;
        public int GetHashCode(long key) => Hash(key);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int Hash(long key)
        {
            unchecked
            {
                uint h = (uint)key * 0x9e3779b1u + (uint)(key >> 32) * 0x85ebca77u;
                return (int)(h ^ (h >> 16));
            }
        }
    }

    /// <summary>One worker-only exclusion disc, measured at the agent's feet in world metres.</summary>
    public readonly struct CrewBarrier
    {
        private readonly double x, y, radiusSquared;
        private readonly MagmaSim flow;
        private readonly GameWorld crewWorld;
        public bool Active => radiusSquared > 0 || flow != null || crewWorld != null;
        internal bool HasFlow => flow != null && flow.ActiveCount > 0;

        private CrewBarrier(CrewBarrier sign, MagmaSim melt, GameWorld crew = null)
        {
            x = sign.x;
            y = sign.y;
            radiusSquared = sign.radiusSquared;
            flow = melt;
            crewWorld = crew;
        }

        internal CrewBarrier WithCrewHeat(GameWorld w) =>
            new CrewBarrier(this, w.Magma.ActiveCount > 0 ? w.Magma : null,
                w.ContinuousMining && (w.Magma.ActiveCount > 0 || w.CrewAlert) ? w : null);

        internal CrewBarrier WithFlow(MagmaSim melt) =>
            melt.ActiveCount > 0 ? new CrewBarrier(this, melt) : this;

        public CrewBarrier(double x, double y, double radius)
        {
            this.x = x;
            this.y = y;
            radiusSquared = radius > 0 ? radius * radius : 0;
            flow = null;
            crewWorld = null;
        }

        public bool Contains(double x, double y)
        {
            double dx = x - this.x, dy = y - this.y;
            return radiusSquared > 0 && dx * dx + dy * dy <= radiusSquared;
        }

        public bool Blocks(double x0, double y0, double x1, double y1)
        {
            // Let a worker already inside find an exit, including around obstacles.
            // Once outside, even a single long fall must not cross back through the disc.
            if (radiusSquared <= 0 || Contains(x0, y0)) return false;
            double dx = x1 - x0, dy = y1 - y0;
            double projection = (x - x0) * dx + (y - y0) * dy;
            if (projection <= 0) return false;
            double lengthSquared = dx * dx + dy * dy;
            if (projection >= lengthSquared) return Contains(x1, y1);
            double t = projection / lengthSquared;
            return Contains(x0 + t * dx, y0 + t * dy);
        }

        // Inside a reported accident, don't repeat the inward leg that
        // just failed. A lateral move around the edge or an exit is legal.
        private bool EntersAlert(double x0,double y0,double x1,double y1)
        {
            if (!Contains(x0,y0)) return Blocks(x0,y0,x1,y1);
            return (x0-x)*(x1-x0) + (y0-y)*(y1-y0) < -1e-6;
        }

        internal bool ContainsNode(NavGrid nav, int nx, int ny)
        {
            WorldPoint foot = nav.FootOf(nx, ny);
            return Contains(foot.x, foot.y) || (flow != null && flow.HotPassage(foot.x, foot.y)) ||
                (crewWorld != null && crewWorld.AvoidCrewReturn(foot.x,foot.y));
        }

        public bool BlocksStep(double x0, double y0, double x1, double y1, StepKind kind)
        {
            if (crewWorld != null && crewWorld.CrewAlert)
            {
                var alert = crewWorld.CrewDangerArea;
                if (kind == StepKind.Fall && x0 != x1)
                {
                    if (alert.EntersAlert(x0,y0,x1,y0) || alert.EntersAlert(x1,y0,x1,y1)) return true;
                }
                else if (alert.EntersAlert(x0,y0,x1,y1)) return true;
            }
            if (flow != null && flow.BlocksTravel(x0, y0, x1, y1, kind)) return true;
            if (kind == StepKind.Fall && x0 != x1)
                return Blocks(x0, y0, x1, y0) || Blocks(x1, y0, x1, y1);
            return Blocks(x0, y0, x1, y1);
        }

        internal bool BlocksEdge(NavGrid nav, int x0, int y0, int x1, int y1, StepKind kind)
        {
            WorldPoint a = nav.FootOf(x0, y0), b = nav.FootOf(x1, y1);
            return BlocksStep(a.x, a.y, b.x, b.y, kind);
        }

        internal bool BlocksRoute(NavGrid nav, PathQuery q)
        {
            if (!Active) return false;
            if (ContainsNode(nav, q.EndNx, q.EndNy)) return true;
            int nx = q.StartNx, ny = q.StartNy;
            foreach (PathStep step in q.Steps)
            {
                if (BlocksEdge(nav, nx, ny, step.Nx, step.Ny, step.Kind)) return true;
                nx = step.Nx;
                ny = step.Ny;
            }
            return false;
        }
    }

    public enum StepKind : byte
    {
        Walk = 0,
        Climb = 1,
        Fall = 2,
        /// <summary>A jump from the node of the step before to this node (NavJumps). 3..5 were the lift's steps.</summary>
        Jump = 6
    }

    [Serializable]
    public struct PathStep
    {
        public int Nx;
        public int Ny;
        public StepKind Kind;

        public override string ToString()
        {
            return Kind + "(" + Nx + "," + Ny + ")";
        }
    }

    /// <summary>Evaluates settled nodes during a Dijkstra job search and decides when to stop.</summary>
    public interface INodeEvaluator
    {
        void Evaluate(int nx, int ny, float travelSeconds);
        bool Satisfied { get; }
        bool HasResult { get; }
        void GetResult(out int nx, out int ny);
    }

    /// <summary>
    /// An evaluator that wants a say when its search ends, while the search tree still stands: it may change its result
    /// and take routes to other settled nodes out of the tree (PathEngine.RouteTo).
    /// </summary>
    public interface ISearchFinish
    {
        void OnSearchFinished(PathEngine engine, PathQuery q);
    }

    public enum QueryStatus
    {
        Queued,
        Running,
        Succeeded,
        Failed,
        Cancelled
    }

    public enum GoalMode
    {
        Node,
        Predicate,
        Evaluator
    }

    /// <summary>One path request. Owned by the requester; executed (time-sliced) by the PathScheduler.</summary>
    public sealed class PathQuery
    {
        public CrewBarrier Barrier;
        internal bool FrameDescent;
        internal bool ShaftReturn;
        internal bool CrewTransit;
        internal bool AssignedTrip;
        // An exhausted loaded sale search may hand the caller a verified prefix.
        // Never put a prefix into Steps or publish it as a successful sale route.
        internal bool AllowHaulPrefix;
        internal int HaulX, HaulY, BestHaul, BestHaulDistance;
        internal PathQuery HaulPrefix;
        public QueryStatus Status = QueryStatus.Queued;
        public string FailReason;
        public int StartNx;
        public int StartNy;
        public GoalMode Mode;
        public int GoalNx;
        public int GoalNy;
        public Func<int, int, bool> GoalTest;
        public Func<int, int, float> HeuristicTarget;
        public INodeEvaluator Evaluator;
        public float WalkSpeed = 1.1111f;
        public float ClimbSpeed = 0.6667f;
        public int MaxNodes = 60000;
        /// <summary>MaxNodes is the whole limit: NavGrid.SearchAllowance is not added (a short second try that has a fallback).</summary>
        public bool NoAllowance;
        public int Priority;
        /// <summary>Load band of the agent when the route was asked for: only jump edges this band lands are used.</summary>
        public LoadClass JumpClass = LoadClass.Heavy;
        /// <summary>False: a route without jumps (an agent whose jump just failed twice at the same edge). Searched flat.</summary>
        public bool AllowJumps = true;
        /// <summary>The "no jumps" search ran into the node limit and the route was searched again with jumps (AllowJumps is true again).</summary>
        public bool JumpFallback;
        /// <summary>The hierarchical search ran into the node limit and the route was searched again flat (PathScheduler.RetryFlat).</summary>
        public bool FlatFallback;
        public readonly List<PathStep> Steps = new List<PathStep>();
        public float CostSeconds;
        public int Expanded;
        public int EndNx;
        public int EndNy;
        public double RequestedAt;
        public bool FromCache;
        // A cart runs the same route repeatedly. A passable older route
        // isn't necessarily the shortest one once a new tunnel opens.
        internal bool FreshRoute;
        /// <summary>Goal is "any sale point": the hierarchical planner may use its shared reverse distance field as heuristic.</summary>
        public bool UseGoalField;
        /// <summary>Nav-chunk keys that may contain goal nodes (predicate goals). Required for hierarchical search.</summary>
        public List<long> GoalClusters;
        /// <summary>Nav rectangles (x0, y0, x1, y1 per box) that contain every goal node. Gives predicate goals a tight
        /// direction-aware heuristic instead of distance / fall speed.</summary>
        public List<int> GoalBoxes;
        public bool AllowHierarchy = true;
        /// <summary>
        /// The unwalked rest of the walk that broke (AgentMotor.Lost), or null. The scheduler first looks for a short way
        /// from the start onto it (PathScheduler.TryJoin); when there is none the query runs as if this were null.
        /// </summary>
        public List<PathStep> Join;
        /// <summary>Set while the scheduler looks for the way onto Join: the goal is any node of PathEngine.JoinMap.</summary>
        internal bool JoinStage;
        /// <summary>The steps were put together from a short search and the rest of an older route.</summary>
        public bool Joined;
        /// <summary>When the route the steps were taken from was searched (game seconds); below 0: not from a remembered route.</summary>
        public double JoinTime = -1.0;
        internal bool JoinTried;
        /// <summary>The joined route needed a second short search from the old route to the goal.</summary>
        internal bool JoinSecond;
        /// <summary>A walk from a sale point back to a work place: routes of this kind are shared between agents.</summary>
        public bool FromSale;
        public bool UsedHierarchy;
        internal PathEngine.SearchState Search;
        internal HierarchicalPlanner.QueryState HState;

        public bool IsDone
        {
            get { return Status == QueryStatus.Succeeded || Status == QueryStatus.Failed || Status == QueryStatus.Cancelled; }
        }

        public void Cancel()
        {
            if (!IsDone)
            {
                Status = QueryStatus.Cancelled;
            }
        }
    }

    /// <summary>
    /// A* / Dijkstra over the nav node graph: walk, climb (walls and ceilings), step-up, fall and jump edges.
    /// Searches are resumable so the scheduler can spread work across frames.
    /// </summary>
    public sealed class PathEngine
    {
        public const int MaxDropNav = 6000;
        private const float Step = (float)WorldConstants.NavCellMeters;

        internal struct NodeRec
        {
            public long Key;
            public int Parent;
            public float G;
            public int Next;
            public StepKind Kind;
            public bool Closed;
        }

        internal sealed class SearchState
        {
            // Nodes are append-only during a search. Store the collision chain in
            // each record, so an edge probe reads the node and its cost together.
            // Heads and Next are one-based, while heap and parent indices stay zero-based.
            private const int InitialSize = 4096;
            public NodeRec[] Nodes = new NodeRec[InitialSize];
            private int[] heads = new int[InitialSize * 2];
            private int count;
            public readonly List<KeyValuePair<float, int>> Heap = new List<KeyValuePair<float, int>>(InitialSize);

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public int Find(long key, out int bucket)
            {
                bucket = WaypointComparer.Hash(key) & (heads.Length - 1);
                for (int link = heads[bucket]; link != 0; link = Nodes[link - 1].Next)
                {
                    if (Nodes[link - 1].Key == key) return link - 1;
                }
                return -1;
            }

            public int Add(int bucket, long key, int parent, float g, StepKind kind)
            {
                if (count == Nodes.Length)
                {
                    Grow();
                    bucket = WaypointComparer.Hash(key) & (heads.Length - 1);
                }
                int idx = count++;
                Nodes[idx] = new NodeRec { Key = key, Parent = parent, G = g, Kind = kind, Next = heads[bucket] };
                heads[bucket] = idx + 1;
                return idx;
            }

            private void Grow()
            {
                Array.Resize(ref Nodes, count * 2);
                heads = new int[Nodes.Length * 2];
                for (int i = 0; i < count; i++)
                {
                    int bucket = WaypointComparer.Hash(Nodes[i].Key) & (heads.Length - 1);
                    Nodes[i].Next = heads[bucket];
                    heads[bucket] = i + 1;
                }
            }

            public void Reset()
            {
                // A short repair can reuse a much larger sale-point search.
                if (count < heads.Length / 16)
                {
                    for (int i = 0; i < count; i++)
                        heads[WaypointComparer.Hash(Nodes[i].Key) & (heads.Length - 1)] = 0;
                }
                else
                {
                    Array.Clear(heads, 0, heads.Length);
                }
                count = 0;
                Heap.Clear();
            }
        }

        private readonly NavGrid nav;
        private readonly Stack<SearchState> statePool = new Stack<SearchState>();
        public float Gravity = 9.8f;
        public float MaxFallSpeed = 14f;
        public long TotalExpanded;

        public PathEngine(NavGrid nav)
        {
            this.nav = nav;
        }

        public NavGrid Nav
        {
            get { return nav; }
        }

        public static long GroundKey(int nx, int ny)
        {
            return DMath.PackXY(nx, ny);
        }

        public float FallSeconds(float meters)
        {
            if (meters <= 0f)
            { return 0f; }
            float tFree = (float)Math.Sqrt(2.0 * meters / Gravity);
            float vReach = Gravity * tFree;
            if (vReach <= MaxFallSpeed)
            { return tFree; }
            float tAccel = MaxFallSpeed / Gravity;
            float dAccel = 0.5f * Gravity * tAccel * tAccel;
            return tAccel + (meters - dAccel) / MaxFallSpeed;
        }

        private static void PositionOf(long key, out int nx, out int ny)
        {
            nx = DMath.UnpackX(key);
            ny = DMath.UnpackY(key);
        }

        /// <summary>Upper bounds on travel speed (as seconds per nav cell) used by every geometric lower bound.</summary>
        internal void HeuristicSpeeds(PathQuery q, out float secPerX, out float secPerUp, out float secPerDown)
        {
            float hs = Math.Max(q.WalkSpeed, q.ClimbSpeed);
            // Fastest ascent on foot: climbing, or walking a step-up (3 up per 4 walked) / a 45 degree slope (0.71).
            float vsUp = Math.Max(q.ClimbSpeed, q.WalkSpeed * 0.75f);
            float vsDown = Math.Max(MaxFallSpeed, q.ClimbSpeed);
            secPerX = Step / hs;
            secPerUp = Step / vsUp;
            secPerDown = Step / vsDown;
        }

        /// <summary>Goal nodes (node key to index in the joined route) and their bounding box while a query's JoinStage runs.</summary>
        internal Dictionary<long, int> JoinMap;
        internal List<int> JoinBox;

        // Weighted A* for assigned crew trips across the open bottom. Rank
        // progress by the wall's actual sideways, diagonal and upward speeds.
        // This trades optimality for response time. Edge costs and arrival
        // tests still come from the original graph and the sale predicate.
        private static float TransitTime(PathQuery q, int dx, int dy, float secDown)
        {
            int diagonal = Math.Max(0, Math.Min(dx, dy));
            float horizontal = (dx - diagonal) * Step / q.WalkSpeed;
            float up = (dy - diagonal) * Step / q.ClimbSpeed;
            float slant = diagonal * NavEdges.HalfDiagonal * (1f / q.WalkSpeed + 1f / q.ClimbSpeed);
            return horizontal + slant + (dy > 0 ? up : -dy * secDown);
        }

        private static float TransitHeuristic(PathQuery q, int nx, int ny, float secDown)
        {
            const float weight = 1.5f;
            if (q.Mode == GoalMode.Node)
                return weight * TransitTime(q, Math.Abs(nx - q.GoalNx), q.GoalNy - ny, secDown);

            float estimate = float.PositiveInfinity;
            var goals = q.GoalBoxes;
            for (int i = 0; i < goals.Count; i += 4)
            {
                int dx = Math.Max(0, Math.Max(goals[i] - nx, nx - goals[i + 2]));
                int dy = Math.Max(goals[i + 1], Math.Min(ny, goals[i + 3])) - ny;
                estimate = Math.Min(estimate, TransitTime(q, dx, dy, secDown));
            }
            return weight * estimate;
        }

        internal float Heuristic(PathQuery q, int nx, int ny)
        {
            if (q.Mode == GoalMode.Evaluator)
            { return 0f; }
            float secX;
            float secUp;
            float secDown;
            HeuristicSpeeds(q, out secX, out secUp, out secDown);
            if (q.JoinStage)
            { return BoxHeuristic(JoinBox, nx, ny, secX, secUp, secDown); }
            if (q.CrewTransit) return TransitHeuristic(q, nx, ny, secDown);
            if (q.Mode == GoalMode.Node)
            {
                int dyi = q.GoalNy - ny;
                if (q.ShaftReturn)
                {
                    // A miner returning to a known grip needs a valid route under
                    // the budget, not a minimum-time drop onto a distant floor.
                    // Bias this one search toward the actual foothold. Edge costs,
                    // body clearance, heat and sign exclusions are unchanged.
                    float horizontal = Math.Abs(nx - q.GoalNx) * secX;
                    float vertical = Math.Abs(dyi) * Step / q.ClimbSpeed;
                    return 1.25f * (horizontal + vertical);
                }
                return Math.Max(Math.Abs(nx - q.GoalNx) * secX, dyi > 0 ? dyi * secUp : -dyi * secDown);
            }
            if (q.GoalBoxes != null && q.GoalBoxes.Count >= 4)
            { return BoxHeuristic(q.GoalBoxes, nx, ny, secX, secUp, secDown); }
            if (q.HeuristicTarget != null)
            { return q.HeuristicTarget(nx, ny) * Math.Min(secX, secDown) / Step; }
            return 0f;
        }

        /// <summary>Lower bound on seconds to reach any goal box: min over boxes of max(horizontal, vertical) travel time.</summary>
        internal static float BoxHeuristic(List<int> boxes, int nx, int ny, float secPerX, float secPerUp, float secPerDown)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 3 < boxes.Count; i += 4)
            {
                int bx0 = boxes[i];
                int by0 = boxes[i + 1];
                int bx1 = boxes[i + 2];
                int by1 = boxes[i + 3];
                int dx = nx < bx0 ? bx0 - nx : (nx > bx1 ? nx - bx1 : 0);
                float t = dx * secPerX;
                if (ny < by0)
                {
                    t = Math.Max(t, (by0 - ny) * secPerUp);
                }
                else if (ny > by1)
                {
                    t = Math.Max(t, (ny - by1) * secPerDown);
                }
                if (t < best)
                {
                    best = t;
                }
            }
            return best;
        }

        private bool IsGoal(PathQuery q, long key, int nx, int ny)
        {
            if (q.JoinStage)
            { return JoinMap.ContainsKey(key); }
            switch (q.Mode)
            {
                case GoalMode.Node:
                    return nx == q.GoalNx && ny == q.GoalNy;
                case GoalMode.Predicate:
                    return q.GoalTest != null && q.GoalTest(nx, ny);
                default:
                    return false;
            }
        }

        public void Begin(PathQuery q)
        {
            SearchState s = statePool.Count > 0 ? statePool.Pop() : new SearchState();
            s.Reset();
            q.Search = s;
            q.HaulPrefix = null;
            q.BestHaul = -1;
            q.BestHaulDistance = int.MaxValue;
            q.Status = QueryStatus.Running;
            q.Expanded = 0;
            long startKey = GroundKey(q.StartNx, q.StartNy);
            Push(q, s, startKey, -1, 0f, StepKind.Walk);
        }

        public void Release(PathQuery q)
        {
            if (q.Search != null)
            {
                q.Search.Reset();
                if (statePool.Count < 16)
                {
                    statePool.Push(q.Search);
                }
                q.Search = null;
            }
        }

        private void Push(PathQuery q, SearchState s, long key, int parent, float g, StepKind kind)
        {
            int idx = s.Find(key, out int bucket);
            if (idx >= 0)
            {
                ref NodeRec existing = ref s.Nodes[idx];
                if (existing.Closed || existing.G <= g)
                { return; }
                existing.G = g;
                existing.Parent = parent;
                existing.Kind = kind;
            }
            else
            {
                idx = s.Add(bucket, key, parent, g, kind);
            }
            int nx;
            int ny;
            PositionOf(key, out nx, out ny);
            HeapPush(s.Heap, g + Heuristic(q, nx, ny), idx);
        }

        /// <summary>Runs up to budget expansions. Returns the number of expansions performed.</summary>
        public int Run(PathQuery q, int budget)
        {
            if (q.Status != QueryStatus.Running)
            { return 0; }
            SearchState s = q.Search;
            int used = 0;
            while (used < budget)
            {
                if (s.Heap.Count == 0)
                {
                    FinishWithoutGoal(q, s);
                    return used;
                }
                int idx = HeapPop(s.Heap);
                ref NodeRec rec = ref s.Nodes[idx];
                if (rec.Closed)
                { continue; }
                rec.Closed = true;
                used++;
                q.Expanded++;
                TotalExpanded++;
                int nx;
                int ny;
                PositionOf(rec.Key, out nx, out ny);
                bool canStop = !q.Barrier.Active || !q.Barrier.ContainsNode(nav, nx, ny);
                if (canStop && IsGoal(q, rec.Key, nx, ny))
                {
                    Reconstruct(q, s, idx);
                    return used;
                }
                if (q.AllowHaulPrefix && !q.NoAllowance && !q.JoinStage && canStop &&
                    ny >= q.StartNy + WorldConstants.NavChunkSize && ny <= q.HaulY)
                {
                    int distance = Math.Abs(nx - q.HaulX) + q.HaulY - ny;
                    if (distance < q.BestHaulDistance &&
                        distance < Math.Abs(q.StartNx - q.HaulX) + q.HaulY - q.StartNy)
                    {
                        q.BestHaul = idx;
                        q.BestHaulDistance = distance;
                    }
                }
                bool timed = false;
                if (canStop && q.Mode == GoalMode.Evaluator)
                {
                    timed = JobSearchStats.Timing;
                    long et0 = timed ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    JobSearchStats.NodesSettled++;
                    q.Evaluator.Evaluate(nx, ny, rec.G);
                    if (timed)
                    {
                        JobSearchStats.EvalTicks += System.Diagnostics.Stopwatch.GetTimestamp() - et0;
                    }
                    if (q.Evaluator.Satisfied && !(q.Evaluator is JobEvaluator job && s.Heap.Count > 0 &&
                        job.HasEqualTravelCandidate(s.Heap[0].Key)))
                    {
                        FinishWithoutGoal(q, s);
                        return used;
                    }
                }
                // A job search that finds nothing is an ordinary thing and runs to its limit: it gets at most its own limit
                // again (59 such searches at 24,700 nodes each were most of the path time on a painted save).
                int allowance = q.NoAllowance ? 0 : q.Mode == GoalMode.Evaluator ? Math.Min(nav.SearchAllowance, q.MaxNodes) : nav.SearchAllowance;
                if (q.Expanded >= q.MaxNodes + allowance)
                {
                    FinishWithoutGoal(q, s);
                    return used;
                }
                if (timed)
                {
                    long xt0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    ExpandGround(q, s, idx, nx, ny, rec.G);
                    JobSearchStats.ExpandTicks += System.Diagnostics.Stopwatch.GetTimestamp() - xt0;
                    continue;
                }
                ExpandGround(q, s, idx, nx, ny, rec.G);
            }
            return used;
        }

        private void FinishWithoutGoal(PathQuery q, SearchState s)
        {
            if (q.Mode == GoalMode.Evaluator)
            {
                ISearchFinish fin = q.Evaluator as ISearchFinish;
                if (fin != null)
                {
                    fin.OnSearchFinished(this, q);
                }
            }
            if (q.Mode == GoalMode.Evaluator && q.Evaluator.HasResult)
            {
                int gx;
                int gy;
                q.Evaluator.GetResult(out gx, out gy);
                int idx = s.Find(GroundKey(gx, gy), out _);
                if (idx >= 0 && (!q.Barrier.Active || !q.Barrier.ContainsNode(nav, gx, gy)))
                {
                    Reconstruct(q, s, idx);
                    return;
                }
            }
            q.Status = QueryStatus.Failed;
            if (q.FailReason == null)
            {
                // An evaluator that threw its own result away at the end has said why (ISearchFinish).
                q.FailReason = s.Heap.Count == 0 ? "unreachable" : "search_limit";
                if (q.AllowHaulPrefix && q.Mode == GoalMode.Predicate && !q.NoAllowance && !q.JoinStage &&
                    q.FailReason == "search_limit" && q.BestHaul >= 0)
                {
                    var leg = new PathQuery { StartNx = q.StartNx, StartNy = q.StartNy, Barrier = q.Barrier };
                    Fill(leg, s, q.BestHaul);
                    if (!leg.Barrier.BlocksRoute(nav, leg)) q.HaulPrefix = leg;
                }
            }
        }

        /// <summary>
        /// The route from the start of `from` to a node its search has settled, written into `into` (steps, cost, end node;
        /// not its status). Only while `from` still has its search tree (inside ISearchFinish.OnSearchFinished). The route is
        /// the tree's shortest one for the searcher; any agent that starts on the same node and may use the same jumps can
        /// walk it.
        /// </summary>
        public bool RouteTo(PathQuery from, int nx, int ny, PathQuery into)
        {
            SearchState s = from.Search;
            if (s == null)
            { return false; }
            int idx = s.Find(GroundKey(nx, ny), out _);
            if (idx < 0 || !s.Nodes[idx].Closed)
            { return false; }
            Fill(into, s, idx);
            if (into.Barrier.BlocksRoute(nav, into))
            {
                into.Steps.Clear();
                return false;
            }
            return true;
        }

        private void Reconstruct(PathQuery q, SearchState s, int goalIdx)
        {
            Fill(q, s, goalIdx);
            q.Status = QueryStatus.Succeeded;
        }

        private static void Fill(PathQuery q, SearchState s, int goalIdx)
        {
            q.Steps.Clear();
            int idx = goalIdx;
            q.CostSeconds = s.Nodes[goalIdx].G;
            while (idx >= 0)
            {
                NodeRec r = s.Nodes[idx];
                if (r.Parent < 0)
                { break; }
                PathStep st = new PathStep();
                st.Kind = r.Kind;
                st.Nx = DMath.UnpackX(r.Key);
                st.Ny = DMath.UnpackY(r.Key);
                q.Steps.Add(st);
                idx = r.Parent;
            }
            q.Steps.Reverse();
            NodeRec goal = s.Nodes[goalIdx];
            q.EndNx = DMath.UnpackX(goal.Key);
            q.EndNy = DMath.UnpackY(goal.Key);
        }

        private struct FlatSink : INavEdgeSink
        {
            public PathEngine Engine;
            public PathQuery Query;
            public SearchState State;
            public int Parent;
            public int FromX, FromY;
            public float G;
            public bool BlockedDrop;
            public bool DeepDrop;

            public void OnEdge(ref NavEdge e)
            {
                if (e.Kind == StepKind.Jump && (!Query.AllowJumps || (e.JumpMask & (1 << (int)Query.JumpClass)) == 0))
                { return; }
                if (Query.CrewTransit && e.Kind == StepKind.Fall && FromY - e.Ty > WorldConstants.NavChunkSize)
                    DeepDrop = true;
                if (Query.Barrier.Active && Query.Barrier.BlocksEdge(Engine.nav, FromX, FromY, e.Tx, e.Ty, e.Kind))
                {
                    if (e.Kind == StepKind.Fall && e.Tx == FromX && e.Ty < FromY && Query.Barrier.HasFlow)
                        BlockedDrop = true;
                    return;
                }
                Engine.Push(Query, State, GroundKey(e.Tx, e.Ty), Parent, G + e.Cost(Query.WalkSpeed, Query.ClimbSpeed), e.Kind);
            }
        }

        private void ExpandGround(PathQuery q, SearchState s, int idx, int x, int y, float g)
        {
            FlatSink sink = new FlatSink { Engine = this, Query = q, State = s, Parent = idx, G = g, FromX = x, FromY = y };
            NavEdges.All(nav, this, x, y, ref sink);
            // A drop normally skips every grip down to the floor. If melt
            // closes that drop, allow a worker to reach a side passage above it.
            // Use the same climb, cost and barrier checks as for a posted shaft.
            // A saved return waypoint may also be partway down an open shaft.
            // A hauler on a lip can step down onto a valid grip to round the
            // corner instead of falling a whole chamber and climbing back.
            if ((sink.BlockedDrop || (sink.DeepDrop && q.Mode == GoalMode.Predicate) ||
                 (q.FrameDescent && y > q.GoalNy)) &&
                NavEdges.OnFrame(nav, x, y) && nav.IsValidNode(x, y - 1))
            {
                var step = new NavEdge { Tx = x, Ty = y - 1, Kind = StepKind.Climb,
                    ClimbM = (float)WorldConstants.NavCellMeters };
                sink.OnEdge(ref step);
            }
        }

        // ------------------------------------------------------------------ binary heap

        // Move the hole instead of swapping records. Equal keys stay in place
        // and an equal pair of children favours the left, preserving route ties.
        internal static void HeapPush(List<KeyValuePair<float, int>> h, float f, int idx)
        {
            int i = h.Count;
            var entry = new KeyValuePair<float, int>(f, idx);
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                var parent = h[p];
                if (parent.Key <= f)
                { break; }
                if (i == h.Count) h.Add(parent);
                else h[i] = parent;
                i = p;
            }
            if (i == h.Count) h.Add(entry);
            else h[i] = entry;
        }

        internal static int HeapPop(List<KeyValuePair<float, int>> h)
        {
            int result = h[0].Value;
            int n = h.Count - 1;
            var last = h[n];
            h.RemoveAt(n);
            if (n == 0) return result;
            int i = 0;
            while (i < (n >> 1))
            {
                int child = i * 2 + 1;
                var next = h[child];
                if (child + 1 < n)
                {
                    var right = h[child + 1];
                    if (right.Key < next.Key)
                    {
                        child++;
                        next = right;
                    }
                }
                if (last.Key <= next.Key)
                { break; }
                h[i] = next;
                i = child;
            }
            h[i] = last;
            return result;
        }
    }
}
