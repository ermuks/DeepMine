namespace DeepMine
{
    /// <summary>
    /// One ground move. Cost for an agent = WalkM / walkSpeed + ClimbM / climbSpeed + FixedS.
    /// Keeping the three components separate lets cached sub-paths be re-costed exactly for any agent speed.
    /// </summary>
    public struct NavEdge
    {
        public int Tx;
        public int Ty;
        public StepKind Kind;
        public float WalkM;
        public float ClimbM;
        public float FixedS;
        /// <summary>Jump edges only: bit (1 << LoadClass) set = an agent of that load band lands it. 0 for every other kind.</summary>
        public byte JumpMask;

        public float Cost(float walk, float climb)
        {
            return WalkM / walk + ClimbM / climb + FixedS;
        }
    }

    public interface INavEdgeSink
    {
        void OnEdge(ref NavEdge e);
    }

    /// <summary>
    /// The single definition of ground movement (walk, climb walls/ceilings and the back wall of dug space, diagonal, small step-up, fall).
    /// Walls are climbed up and along, never down: going down is a step onto a floor or a fall to the floor below.
    /// Flat A* and the hierarchical planner both use it, so both see exactly the same graph.
    /// Generic over a struct sink: no delegate or interface boxing in the hot loop.
    /// </summary>
    public static class NavEdges
    {
        public const float Step = (float)WorldConstants.NavCellMeters;
        public const float Diagonal = Step * 1.41421356f;
        public const float HalfDiagonal = Diagonal * 0.5f;

        /// <summary>
        /// Pace along one move from (x, y), matching its cost: walking at walk. In dug space (OnFrame) the back wall is
        /// climbed sideways at walk, straight up or down at climb and diagonally half and half (harmonic mean); elsewhere
        /// (walls and ceilings above the surface, bare grids) every climb is at climb.
        /// </summary>
        public static float Speed(NavGrid nav, StepKind kind, int x, int y, int tx, int ty, float walk, float climb)
        {
            if (kind != StepKind.Climb)
            { return walk; }
            if (!OnFrame(nav, x, y))
            { return climb; }
            if (ty == y)
            { return walk; }
            if (tx == x)
            { return climb; }
            return 2f * walk * climb / (walk + climb);
        }

        /// <summary>
        /// A move across a cluster border (nav chunk, 3.2 m) that starts or ends held only by the back wall goes straight
        /// and on every 4th row or column (40 cm). Inside a cluster the back wall is climbed anywhere; this keeps the
        /// hierarchical planner's border entries in open dug space few (each entry costs a search of its cluster).
        /// </summary>
        public const int CrossLineMask = 3;

        public static bool MayCross(int x, int y, int tx, int ty, NavFlags from, NavFlags to)
        {
            if ((x >> WorldConstants.NavChunkShift) == (tx >> WorldConstants.NavChunkShift) && (y >> WorldConstants.NavChunkShift) == (ty >> WorldConstants.NavChunkShift))
            { return true; }
            if (((from | to) & NavFlags.Wall) == 0)
            { return true; }
            if (y == ty)
            { return (y & CrossLineMask) == 0; }
            if (x == tx)
            { return (x & CrossLineMask) == 0; }
            return false;
        }

        /// <summary>The node is in dug space below the surface, the back wall is climbed anywhere.</summary>
        public static bool OnFrame(NavGrid nav, int x, int y)
        {
            return nav.OpenIsFrame && y < 0;
        }

        // One page per nearby cluster. Store only the decisions made from the local
        // flags. A fall is recorded at the instant it must probe the column, even
        // when no landing exists. FindLanding's cache affects search work budgets.
        internal sealed class GroundPage
        {
            private const int Side = WorldConstants.NavChunkSize;
            private const int Cells = Side * Side;
            private struct Cell
            {
                public int Start;
                public int End;
                public int Open;
            }

            private struct Writer : INavEdgeSink
            {
                public GroundPage Page;

                public void OnEdge(ref NavEdge edge)
                {
                    if (Page.used == Page.moves.Length)
                    {
                        System.Array.Resize(ref Page.moves, Page.used * 2);
                    }
                    Page.moves[Page.used++] = edge;
                }
            }

            private readonly Cell[] cells = new Cell[Cells];
            private NavEdge[] moves = new NavEdge[Cells];
            private int used;
            public long Key { get; private set; }

            public void Reset(long key)
            {
                Key = key;
                System.Array.Clear(cells, 0, Cells);
                used = 1; // start 0 means the moves need to be collected
            }

            public void Invalidate(int left, int bottom, int right, int top)
            {
                for (int row = bottom; row <= top; row++)
                {
                    System.Array.Clear(cells, row * Side + left, right - left + 1);
                }
            }

            internal int Visit<T>(NavGrid nav, PathEngine physics, int x, int y, int li, ref T sink, int minLandY)
                where T : struct, INavEdgeSink
            {
                ref Cell cell = ref cells[li];
                if (cell.Start == 0)
                {
                    // Edits append replacement spans. Reclaim obsolete spans before
                    // the next node could exceed the page's bounded storage.
                    if (used > Cells * 8 - 32) Reset(Key);
                    int start = used;
                    Writer writer = new Writer { Page = this };
                    GroundCore(nav, physics, x, y, ref writer, int.MinValue, out cell.Open, true);
                    cell.Start = start;
                    cell.End = used;
                }
                for (int i = cell.Start; i < cell.End; i++)
                {
                    ref NavEdge move = ref moves[i];
                    if (move.Kind == StepKind.Fall)
                    {
                        // Ty is the start of the scan, not a cached destination.
                        int ly;
                        if (Land(nav, move.Tx, move.Ty, minLandY, out ly))
                        {
                            NavEdge fall = move;
                            fall.Ty = ly;
                            fall.FixedS = physics.FallSeconds((y - ly) * Step) + 0.05f;
                            sink.OnEdge(ref fall);
                        }
                    }
                    else if (move.Ty >= minLandY)
                    {
                        // Both planner sinks treat these shared moves as read-only.
                        sink.OnEdge(ref move);
                    }
                }
                return cell.Open;
            }
        }

        public static void Ground<T>(NavGrid nav, PathEngine physics, int x, int y, ref T sink) where T : struct, INavEdgeSink
        {
            Ground(nav, physics, x, y, ref sink, int.MinValue);
        }

        /// <summary>
        /// minLandY: the caller ignores moves landing below this row (cluster-local searches drop edges that leave the
        /// cluster), so fall scans stop there instead of following a shaft to its bottom. Edges at or above it are unchanged.
        /// </summary>
        public static void Ground<T>(NavGrid nav, PathEngine physics, int x, int y, ref T sink, int minLandY) where T : struct, INavEdgeSink
        {
            int open;
            GroundCore(nav, physics, x, y, ref sink, minLandY, out open);
        }

        /// <summary>Ground moves plus jump edges (NavJumps): the one graph every planner searches. No jump rules on the grid = Ground.</summary>
        public static void All<T>(NavGrid nav, PathEngine physics, int x, int y, ref T sink) where T : struct, INavEdgeSink
        {
            All(nav, physics, x, y, ref sink, int.MinValue);
        }

        public static void All<T>(NavGrid nav, PathEngine physics, int x, int y, ref T sink, int minLandY) where T : struct, INavEdgeSink
        {
            int open;
            GroundCore(nav, physics, x, y, ref sink, minLandY, out open);
            Jumps(nav, physics, x, y, ref sink, open);
        }

        internal static void Jumps<T>(NavGrid nav, PathEngine physics, int x, int y, ref T sink, int open)
            where T : struct, INavEdgeSink
        {
            if (open == 0)
            { return; }
            JumpEdgeRules rules = nav.Jumps;
            if (rules == null || !rules.Enabled)
            { return; }
            if ((open & 1) != 0)
            {
                NavJumps.Edge(nav, physics, rules, x, y, -1, ref sink);
            }
            if ((open & 2) != 0)
            {
                NavJumps.Edge(nav, physics, rules, x, y, 1, ref sink);
            }
        }

        /// <summary>open: bit 0 (left) / bit 1 (right) set when this floor node has no Walk move to that side - the only places a jump is looked at.</summary>
        private static void GroundCore<T>(NavGrid nav, PathEngine physics, int x, int y, ref T sink, int minLandY, out int open, bool deferFalls = false) where T : struct, INavEdgeSink
        {
            open = 0;
            NavEdge e = new NavEdge();
            if (minLandY <= y && ((x | y) & 1) == 0 && nav.IsWallInterior(x, y))
            {
                // A certified wall interior has three live drop rays followed
                // by five climb links, always in this order. No floor, ledge,
                // jump or cluster seam can interrupt one of these links.
                Drop(nav, physics, x - 1, y, y, Step, minLandY, deferFalls, ref sink, ref e);
                Drop(nav, physics, x + 1, y, y, Step, minLandY, deferFalls, ref sink, ref e);
                Drop(nav, physics, x, y - 1, y, 0f, minLandY, deferFalls, ref sink, ref e);
                Emit(ref sink, ref e, x - 2, y, StepKind.Climb, 2f * Step, 0f, 0f);
                Emit(ref sink, ref e, x + 2, y, StepKind.Climb, 2f * Step, 0f, 0f);
                Emit(ref sink, ref e, x - 2, y + 2, StepKind.Climb, Diagonal, Diagonal, 0f);
                Emit(ref sink, ref e, x, y + 2, StepKind.Climb, 0f, 2f * Step, 0f);
                Emit(ref sink, ref e, x + 2, y + 2, StepKind.Climb, Diagonal, Diagonal, 0f);
                return;
            }
            NavFlags here = nav.Flags(x, y);
            bool floorHere = (here & NavFlags.Floor) != 0;
            bool frameHere = OnFrame(nav, x, y);
            // A floor or the lip of a pit is held by terrain, so WallSteps does not
            // run there. On even coordinates the first step onto the back wall is
            // off its lattice. Enter at the next lattice point, checking both cells.
            const NavFlags wallHold = NavFlags.Fit | NavFlags.Support | NavFlags.Wall;
            bool enterWall = frameHere && (here & NavFlags.Wall) == 0 && ((x | y) & 1) == 0;
            for (int dx = -1; dx <= 1; dx += 2)
            {
                int tx = x + dx;
                NavFlags f = nav.Flags(tx, y);
                bool fitSide = (f & NavFlags.Fit) != 0;
                bool walked = false;
                bool heldSide = false;
                if (fitSide)
                {
                    if ((f & NavFlags.Support) != 0)
                    {
                        heldSide = true;
                    }
                    if ((f & NavFlags.Support) != 0 && Lattice(f, tx, y) && MayCross(x, y, tx, y, here, f))
                    {
                        bool isWalk = floorHere && (f & NavFlags.Floor) != 0;
                        walked |= isWalk;
                        // In dug space sideways along the wall goes at walking pace: the route crosses a room straight instead of
                        // following its floor down and up again.
                        bool sideways = isWalk || frameHere;
                        Emit(ref sink, ref e, tx, y, isWalk ? StepKind.Walk : StepKind.Climb, sideways ? Step : 0f, sideways ? 0f : Step, 0f);
                    }
                    else
                    {
                        if (enterWall && (f & wallHold) == wallHold)
                        {
                            int nextX = tx + dx;
                            NavFlags next = nav.Flags(nextX, y);
                            if ((next & wallHold) == wallHold && MayCross(x, y, nextX, y, here, next))
                            {
                                Emit(ref sink, ref e, nextX, y, StepKind.Climb, 2f * Step, 0f, 0f);
                            }
                        }
                        // Dropping into the pit remains an alternative to crossing it.
                        Drop(nav, physics, tx, y, y, Step, minLandY, deferFalls, ref sink, ref e);
                    }
                }
                for (int dy = -1; dy <= 1; dy += 2)
                {
                    int ty = y + dy;
                    NavFlags fd = nav.Flags(tx, ty);
                    if ((fd & NavFlags.Fit) == 0 || (fd & NavFlags.Support) == 0)
                    { continue; }
                    if (!fitSide && !nav.Fits(x, ty))
                    { continue; }
                    if (!Lattice(fd, tx, ty) || !MayCross(x, y, tx, ty, here, fd))
                    { continue; }
                    // Nobody climbs down: a step down lands on a floor, anything deeper is a fall (from the side step).
                    if (dy < 0 && (fd & NavFlags.Floor) == 0)
                    { continue; }
                    bool isWalk = floorHere && (fd & NavFlags.Floor) != 0;
                    walked |= isWalk;
                    // A diagonal on the wall: half its length at walking pace (the sideways part), half at climbing pace.
                    float dw = isWalk ? Diagonal : frameHere ? HalfDiagonal : 0f;
                    float dc = isWalk ? 0f : frameHere ? HalfDiagonal : Diagonal;
                    Emit(ref sink, ref e, tx, ty, isWalk ? StepKind.Walk : StepKind.Climb, dw, dc, 0f);
                }
                if (floorHere)
                {
                    for (int k = 2; k <= 3; k++)
                    {
                        if (!nav.Fits(x, y + k - 1))
                        { break; }
                        if (!nav.Fits(x, y + k))
                        { break; }
                        NavFlags fs = nav.Flags(tx, y + k);
                        if ((fs & NavFlags.Fit) != 0 && (fs & NavFlags.Floor) != 0)
                        {
                            Emit(ref sink, ref e, tx, y + k, StepKind.Walk, Step + k * Step, 0f, 0f);
                            walked = true;
                            break;
                        }
                    }
                    // In dug space the side is climbed on the back wall: no jump is needed (or looked at) there.
                    if (!walked && !(heldSide && frameHere))
                    {
                        open |= dx < 0 ? 1 : 2;
                    }
                }
            }
            NavFlags fu = nav.Flags(x, y + 1);
            if ((fu & NavFlags.Fit) != 0 && (fu & NavFlags.Support) != 0 && Lattice(fu, x, y + 1) && MayCross(x, y, x, y + 1, here, fu))
            {
                Emit(ref sink, ref e, x, y + 1, StepKind.Climb, 0f, Step, 0f);
            }
            if (floorHere && enterWall && (fu & wallHold) == wallHold)
            {
                NavFlags next = nav.Flags(x, y + 2);
                if ((next & wallHold) == wallHold && MayCross(x, y, x, y + 2, here, next))
                {
                    Emit(ref sink, ref e, x, y + 2, StepKind.Climb, 0f, 2f * Step, 0f);
                }
            }
            NavFlags fdn = nav.Flags(x, y - 1);
            if ((fdn & NavFlags.Fit) != 0)
            {
                // Down onto a floor is a step; down onto anything else (the back wall, a side wall) is a fall to the floor.
                if ((fdn & NavFlags.Floor) != 0)
                {
                    if (Lattice(fdn, x, y - 1) && MayCross(x, y, x, y - 1, here, fdn))
                    {
                        Emit(ref sink, ref e, x, y - 1, StepKind.Climb, 0f, Step, 0f);
                    }
                }
                else
                {
                    Drop(nav, physics, x, y - 1, y, 0f, minLandY, deferFalls, ref sink, ref e);
                }
            }
            if ((here & NavFlags.Wall) != 0 && ((x | y) & 1) == 0)
            {
                WallSteps(nav, x, y, here, ref sink, ref e, minLandY);
            }
        }

        /// <summary>
        /// Nodes held by the back wall alone are planned on the even lattice (every 2nd column and row, 20 cm): a route
        /// steps onto one only at even coordinates, and from there two cells at a time in eight directions. The body still
        /// holds on anywhere (Support); only the planned graph is this coarse, so open dug space has about as many nodes as
        /// the old 80 cm frame and the hierarchical planner's cluster trees stay as cheap. Other nodes keep every cell.
        /// </summary>
        public static bool Lattice(NavFlags f, int x, int y)
        {
            return (f & NavFlags.Wall) == 0 || ((x | y) & 1) == 0;
        }

        private static void WallSteps<T>(NavGrid nav, int x, int y, NavFlags here, ref T sink, ref NavEdge e, int minLandY) where T : struct, INavEdgeSink
        {
            for (int sy = -1; sy <= 1; sy++)
            {
                for (int sx = -1; sx <= 1; sx++)
                {
                    if (sx == 0 && sy == 0)
                    { continue; }
                    int tx = x + 2 * sx;
                    int ty = y + 2 * sy;
                    if (ty < minLandY)
                    { continue; }
                    NavFlags ft = nav.Flags(tx, ty);
                    if ((ft & NavFlags.Fit) == 0 || (ft & NavFlags.Support) == 0)
                    { continue; }
                    if (!nav.Fits(x + sx, y + sy))
                    { continue; }
                    if (!MayCross(x, y, tx, ty, here, ft))
                    { continue; }
                    if (sy < 0 && (ft & NavFlags.Floor) == 0)
                    { continue; }
                    if (sx != 0 && sy != 0)
                    {
                        // Each half must pass the same corner test as a single step.
                        // Otherwise a miner can enter a pocket it cannot climb out of.
                        if (!nav.Fits(x + sx, y) && !nav.Fits(x, y + sy)) continue;
                        if (!nav.Fits(tx - sx, ty) && !nav.Fits(tx, ty - sy)) continue;
                    }
                    if (sy == 0)
                    {
                        Emit(ref sink, ref e, tx, ty, StepKind.Climb, 2f * Step, 0f, 0f);
                    }
                    else if (sx == 0)
                    {
                        Emit(ref sink, ref e, tx, ty, StepKind.Climb, 0f, 2f * Step, 0f);
                    }
                    else
                    {
                        Emit(ref sink, ref e, tx, ty, StepKind.Climb, Diagonal, Diagonal, 0f);
                    }
                }
            }
        }

        private static void Drop<T>(NavGrid nav, PathEngine physics, int tx, int fromY, int y, float walk,
            int minLandY, bool deferred, ref T sink, ref NavEdge edge) where T : struct, INavEdgeSink
        {
            if (deferred)
            {
                Emit(ref sink, ref edge, tx, fromY, StepKind.Fall, walk, 0f, 0f);
            }
            else if (Land(nav, tx, fromY, minLandY, out int ly))
            {
                Emit(ref sink, ref edge, tx, ly, StepKind.Fall, walk, 0f, physics.FallSeconds((y - ly) * Step) + 0.05f);
            }
        }

        private static bool Land(NavGrid nav, int x, int fromY, int minLandY, out int landY)
        {
            int maxDrop = PathEngine.MaxDropNav;
            if (minLandY != int.MinValue)
            {
                // A landing at row L stops the scan at row L (support) or L - 1 (blocked cell under L).
                long cap = (long)fromY - minLandY + 1;
                if (cap < 1)
                {
                    landY = fromY;
                    return false;
                }
                if (cap < maxDrop)
                {
                    maxDrop = (int)cap;
                }
            }
            return nav.FindLanding(x, fromY, maxDrop, out landY);
        }

        private static void Emit<T>(ref T sink, ref NavEdge e, int tx, int ty, StepKind kind, float walkM, float climbM, float fixedS) where T : struct, INavEdgeSink
        {
            e.Tx = tx;
            e.Ty = ty;
            e.Kind = kind;
            e.WalkM = walkM;
            e.ClimbM = climbM;
            e.FixedS = fixedS;
            e.JumpMask = 0;
            sink.OnEdge(ref e);
        }
    }
}
