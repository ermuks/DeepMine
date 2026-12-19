using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>Why a left click under stage rules digs nothing (None: it digs).</summary>
    public enum DigAimBlock
    {
        None,
        /// <summary>No ground near the pointer at all (open sky, a wide cave).</summary>
        Nothing,
        /// <summary>The only ground there is a facility's foundation.</summary>
        Foundation,
        /// <summary>The only ground there is the planks of a bridge.</summary>
        Bridge,
        /// <summary>The only ground there lies under the stage's floor (the next stage opens it).</summary>
        Floor,
        /// <summary>The only ground there is harder than the pickaxe.</summary>
        TooHard,
        /// <summary>Ground was found, but there is no place to stand and strike it from.</summary>
        Unreachable,
    }

    /// <summary>
    /// Stage rules: which cell one left click strikes. A click is rarely on the exact edge of the ground (the edge is a
    /// 1 cm line), so the click is read as an intent and resolved to ground that can really be dug:
    ///  1. ground that can be dug at the pointer or within a few cells of it (an exact click is kept as it is);
    ///  2. a click on my miner himself (away from any face): the ground under his boots;
    ///  3. otherwise the better of two: the first ground met from his reach origin toward the pointer, within reach
    ///     (the click's direction, struck without a step), and the ground nearest the pointer that can be dug (a step
    ///     costs WalkPenaltyMeters of extra distance, and ground nobody can stand to strike is left out);
    ///  4. ground deep inside rock with no face near the pointer: the nearest open face.
    /// The foundation, bridge planks, ground under the stage's floor and rock too hard are never picked; they only give
    /// the reason when nothing else is there. Called for a click, and for the pointer's ring when the pointer moves to a
    /// new cell: never per worker or per tick.
    /// </summary>
    public static class StageDigAim
    {
        // Probe the pick footprint, never the generated map. A sealed pocket
        // matters when the swing can remove the last solid cell beside it.
        public static bool OpensMagma(GameWorld w, MiningShape shape) => OpensMagma(w, w.Player, shape);

        internal static bool OpensMagma(GameWorld w, Agent miner, MiningShape shape)
        {
            if (!w.Generator.MagmaEnabled) return false;
            shape.Bounds(out long x0, out long y0, out long x1, out long y1);
            --x0; --y0; ++x1; ++y1;
            if (miner.IsPlayer && y0 > -w.Generator.MagmaMinDepthCells) return false;
            byte hot = w.Generator.MagmaMaterial;
            bool Hits(long x,long y) => shape.Contains(x,y) && Diggable(w,miner,x,y);
            for (long y=y0; y<=y1;)
            {
                long endY = Math.Min(y1,y|WorldConstants.ChunkMask);
                for (long x=x0; x<=x1;)
                {
                    long endX = Math.Min(x1,x|WorldConstants.ChunkMask);
                    var coord = ChunkCoord.FromCell(x,y);
                    var chunk = w.Terrain.GetChunkOrNull(coord);
                    if ((chunk == null || !chunk.Loaded) &&
                        (w.Terrain.IsModified(coord) || w.Generator.RectMayHaveMagma(x,y,endX,endY)))
                        chunk = w.Terrain.EnsureLoaded(coord);
                    if (chunk != null && chunk.Loaded && !chunk.AllAir && chunk.Histogram[hot]>0)
                    {
                        for (long py=y; py<=endY; ++py)
                        for (long px=x; px<=endX; ++px)
                        {
                            int index=(int)(((py&WorldConstants.ChunkMask)<<WorldConstants.ChunkShift) | (px&WorldConstants.ChunkMask));
                            if (chunk.Cells[index]!=hot) continue;
                            if (shape.Contains(px,py) && Diggable(w,miner,px,py)) return true;
                            if (Hits(px-1,py) || Hits(px+1,py) || Hits(px,py-1) || Hits(px,py+1)) return true;
                        }
                    }
                    x=endX+1;
                }
                y=endY+1;
            }
            return false;
        }

        /// <summary>Within this many cells of the pointer, the nearest ground is taken as clicked exactly.</summary>
        public const int SnapCells = 8;

        /// <summary>How far around the pointer (cells) ground is looked for.</summary>
        public const int SearchCells = 40;

        /// <summary>The click's direction is used while the pointer is no farther than reach + this from the reach origin.</summary>
        public const double DirectionSlackMeters = 0.35;

        /// <summary>Ground that needs a walk first counts as this much farther from the pointer.</summary>
        public const double WalkPenaltyMeters = 0.3;

        /// <summary>A pointer inside the ground this far from the reach origin is still dug toward along the line to it.</summary>
        public const double TowardMeters = 3.0;

        /// <summary>Half the width of my miner's body for "clicked on himself" (meters).</summary>
        public const double BodyHalfWidth = 0.2;

        /// <summary>The ground my miner may take with one strike here: solid, not kept by a foundation or a bridge, above the floor.</summary>
        public static bool Diggable(GameWorld w, Agent a, long x, long y)
        {
            return Classify(w, a, x, y) == DigAimBlock.None;
        }

        /// <summary>None for ground that can be dug, otherwise what keeps it (Nothing for air).</summary>
        public static DigAimBlock Classify(GameWorld w, Agent a, long x, long y)
        {
            if (!w.Terrain.IsSolid(x, y))
            { return DigAimBlock.Nothing; }
            if (w.IsProtectedCell(x, y))
            { return w.IsBridgeCell(x, y) ? DigAimBlock.Bridge : DigAimBlock.Foundation; }
            byte mat = w.Terrain.GetMaterial(x, y);
            MineVerdict v = w.Rights.Check(a.Gate, mat, x, y);
            if (v == MineVerdict.Allowed)
            { return DigAimBlock.None; }
            if (w.Rights.FloorCellY != long.MinValue && y < w.Rights.FloorCellY)
            { return DigAimBlock.Floor; }
            return DigAimBlock.TooHard;
        }

        /// <summary>An exposed cell that can be dug: what a strike aimed there takes.</summary>
        public static bool IsTarget(GameWorld w, Agent a, long x, long y)
        {
            return TerrainQuery.IsExposed(w.Terrain, x, y) && Diggable(w, a, x, y);
        }

        /// <summary>Message key for a refused click.</summary>
        public static string FailKey(DigAimBlock b)
        {
            switch (b)
            {
                case DigAimBlock.Foundation:
                    return "fail.foundation";
                case DigAimBlock.Bridge:
                    return "fail.bridge";
                case DigAimBlock.Floor:
                case DigAimBlock.TooHard:
                    return "fail.too_hard";
                case DigAimBlock.Unreachable:
                    return "fail.unreachable";
                default:
                    return "fail.no_ground";
            }
        }

        /// <summary>
        /// The cell one left click at (px, py) strikes, or false with the reason and the cell that gave it (the pointed
        /// cell when there is none).
        /// </summary>
        public static bool Resolve(GameWorld w, Agent a, double px, double py, out long tx, out long ty, out DigAimBlock why, out long bx, out long by)
        {
            bool picked = PickFace(w, a, px, py, out tx, out ty, out why, out bx, out by);
            long cx = DMath.CellOfMeters(px), cy = DMath.CellOfMeters(py);
            var pointed = Classify(w, a, cx, cy);
            // Allow the usual small snap beside a foundation or the floor. A click
            // deep inside either must not order a walk to a distant, unrelated edge.
            if (pointed != DigAimBlock.Nothing && pointed != DigAimBlock.None &&
                (!picked || DistCells2(cx, cy, tx, ty) > SearchCells * SearchCells))
            {
                why = pointed;
                bx = cx;
                by = cy;
                return false;
            }
            if (picked && ResolveFace(w, a, ref tx, ref ty))
            {
                why = DigAimBlock.None;
                return true;
            }
            // An exposed edge of a sealed cavity is not an entrance. Only
            // excavate towards a solid destination, never an empty air click.
            if (pointed == DigAimBlock.None && TryOpening(w, a, px, py, out tx, out ty))
            {
                why = DigAimBlock.None;
                return true;
            }
            if (picked || pointed == DigAimBlock.None) why = DigAimBlock.Unreachable;
            return false;
        }

        private static bool PickFace(GameWorld w, Agent a, double px, double py, out long tx, out long ty,
            out DigAimBlock why, out long bx, out long by)
        {
            long cx = DMath.CellOfMeters(px);
            long cy = DMath.CellOfMeters(py);
            why = DigAimBlock.Nothing;
            bx = cx;
            by = cy;
            long bestBlockD = long.MaxValue;
            // A slanting ray can hit the underside of the preceding chip,
            // leaving no place to stand. When pointing at a shallow streak,
            // use its exposed cap. Walking, reach and actual impact still
            // go through the regular player order and terrain checks.
            if (a.IsPlayer && w.StageRules && cy < 0 && cy >= -25 && TrySurfaceTrace(w,a,cx,cy,out tx,out ty))
                return true;
            // 1. At the pointer: an exact click (and the old snap of a few cells) is kept, or where a swing at it from
            //    here really lands when a lip stands in the way.
            if (Nearest(w, a, cx, cy, 0, SnapCells, ref why, ref bx, ref by, ref bestBlockD, out tx, out ty))
            { return true; }
            AgentMotor m = a.Motor;
            double reach = w.Defs.Balance.reachMeters;
            bool onBody = !w.Terrain.IsSolid(cx, cy) && Math.Abs(px - m.X) <= BodyHalfWidth && py >= m.Y && py <= m.Y + w.Defs.Balance.agentHeightMeters;
            if (onBody)
            {
                // Clicked on himself: the ground under his boots, nothing else.
                long fx = DMath.CellOfMeters(m.X);
                long fy = DMath.CellOfMeters(m.Y - 0.005);
                if (Nearest(w, a, fx, fy, 0, SnapCells, ref why, ref bx, ref by, ref bestBlockD, out tx, out ty))
                { return true; }
                WorldPoint so = a.ReachOrigin(w);
                long hx;
                long hy;
                double hd;
                if (TerrainQuery.Raycast(w.Terrain, so.x, so.y, m.X, so.y - reach, reach, out hx, out hy, out hd))
                {
                    DigAimBlock k = Classify(w, a, hx, hy);
                    if (k == DigAimBlock.None)
                    {
                        tx = hx;
                        ty = hy;
                        return true;
                    }
                    Note(k, hx, hy, 0, ref why, ref bx, ref by, ref bestBlockD);
                }
                tx = cx;
                ty = cy;
                return false;
            }
            WorldPoint o = a.ReachOrigin(w);
            // 2. The pointer deep in the ground (no face within the snap): he digs toward it. The first ground on the line
            //    from his reach origin to the pointer, struck from here or from a place to stand. Without this the face
            //    nearest the pointer won, and from a pit that is the surface above the wall, not the wall he faces: he
            //    climbed out instead of digging (2026-12-12).
            if (w.Terrain.IsSolid(cx, cy))
            {
                double tdx = px - o.x;
                double tdy = py - o.y;
                double tlen = Math.Sqrt(tdx * tdx + tdy * tdy);
                long lx;
                long ly;
                double ld;
                if (tlen > 1e-6 && tlen <= TowardMeters && TerrainQuery.Raycast(w.Terrain, o.x, o.y, px, py, tlen, out lx, out ly, out ld))
                {
                    DigAimBlock k = Classify(w, a, lx, ly);
                    if (k == DigAimBlock.None)
                    {
                        tx = lx;
                        ty = ly;
                        return true;
                    }
                    else
                    {
                        Note(k, lx, ly, DistCells2(cx, cy, lx, ly), ref why, ref bx, ref by, ref bestBlockD);
                    }
                }
            }
            // 2a. The click's direction, within reach: the first ground met from the reach origin toward the pointer.
            double dx = px - o.x;
            double dy = py - o.y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            bool rayOk = false;
            long rx = 0;
            long ry = 0;
            double rayCost = double.MaxValue;
            if (len > 1e-6 && len <= reach + DirectionSlackMeters)
            {
                long hx;
                long hy;
                double hd;
                if (TerrainQuery.Raycast(w.Terrain, o.x, o.y, o.x + dx / len * reach, o.y + dy / len * reach, reach, out hx, out hy, out hd))
                {
                    DigAimBlock k = Classify(w, a, hx, hy);
                    if (k == DigAimBlock.None)
                    {
                        rayOk = true;
                        rx = hx;
                        ry = hy;
                        rayCost = Dist(px, py, hx, hy);
                    }
                    else
                    {
                        Note(k, hx, hy, DistCells2(cx, cy, hx, hy), ref why, ref bx, ref by, ref bestBlockD);
                    }
                }
            }
            // 2b. The ground nearest the pointer, a step's distance dearer when it needs a walk.
            long nx;
            long ny;
            if (Nearest(w, a, cx, cy, SnapCells + 1, SearchCells, ref why, ref bx, ref by, ref bestBlockD, out nx, out ny))
            {
                double cost = Dist(px, py, nx, ny);
                long ax;
                long ay;
                bool here = MiningTargeting.CanStrikeFrom(w, m.X, m.Y, nx, ny, out ax, out ay);
                if (!here)
                {
                    cost += WalkPenaltyMeters;
                }
                if (cost < rayCost)
                {
                    tx = nx;
                    ty = ny;
                    return true;
                }
            }
            if (rayOk)
            {
                tx = rx;
                ty = ry;
                return true;
            }
            // 3. Deep in the rock with no face near the pointer: the nearest open face (it may be a walk away).
            long ex;
            long ey;
            if (w.Terrain.IsSolid(cx, cy) && TerrainQuery.FindNearestFace(w.Terrain, cx, cy, TerrainQuery.FaceRadius, TerrainQuery.FaceStride, out ex, out ey))
            {
                DigAimBlock k = Classify(w, a, ex, ey);
                if (k == DigAimBlock.None)
                {
                    tx = ex;
                    ty = ey;
                    return true;
                }
                Note(k, ex, ey, DistCells2(cx, cy, ex, ey), ref why, ref bx, ref by, ref bestBlockD);
            }
            tx = cx;
            ty = cy;
            return false;
        }

        /// <summary>How far (cells, about one strike) a swing may land short of the chosen cell and still count as striking it.</summary>
        public const int SwingSlackCells = 12;

        /// <summary>
        /// From where the miner stands, a swing aimed at (x, y) lands on ground that can be dug within SwingSlackCells of
        /// it (the first ground along the aim line, within reach: a lip of the pit may stand in the way). Out: that cell.
        /// </summary>
        public static bool SwingLandsNear(GameWorld w, Agent a, long x, long y, out long hx, out long hy)
        {
            if (!MiningTargeting.ResolveImpactCell(w, a, x, y, out hx, out hy))
            { return false; }
            if (Math.Abs(hx - x) > SwingSlackCells || Math.Abs(hy - y) > SwingSlackCells)
            { return false; }
            return IsTarget(w, a, hx, hy);
        }

        private static bool TrySurfaceTrace(GameWorld w,Agent a,long cx,long cy,out long tx,out long ty)
        {
            tx = cx;
            ty = -1;
            for (int i=0; i<w.LocalFinds.Count; i++)
            {
                var f=w.LocalFinds[i];
                if (f.Side.Sign==0 || f.Y < -16 || Math.Abs(f.X-cx)>10 || Math.Abs(f.Y-cy)>9 ||
                    !w.Terrain.IsSolid(f.X,f.Y)) continue;
                return IsTarget(w,a,tx,ty);
            }
            return false;
        }

        // CanStrikeFrom allows a two-cell lip. The lip must also pass mining
        // rights, even when the selected pixel beyond it is ordinary stone.
        internal static bool CanHit(GameWorld w, Agent a, double fx, double fy, long tx, long ty) =>
            MiningTargeting.CanStrikeFrom(w, fx, fy, tx, ty, out long hx, out long hy) &&
            Diggable(w, a, hx, hy);

        private static bool ResolveFace(GameWorld w, Agent a, ref long tx, ref long ty)
        {
            if (!IsTarget(w, a, tx, ty)) return false;
            if (CanHit(w, a, a.Motor.X, a.Motor.Y, tx, ty)) return true;
            if (SwingLandsNear(w, a, tx, ty, out var hx, out var hy))
            {
                tx = hx;
                ty = hy;
                return true;
            }
            // A theoretical stance inside a different cave is insufficient.
            return HasStandSpot(w, tx, ty, a) || SwingTowards(w, a, tx, ty, out tx, out ty);
        }

        private static readonly List<DigTargeting.Candidate> opening = new List<DigTargeting.Candidate>(256);

        // Work from the closest *connected* stance. If the pick already cut
        // a slit deeper than arm's reach, widen just the next body footprint.
        // Never schedule a path search from a per-frame hover.
        internal static bool TryOpening(GameWorld w, Agent a, double px, double py, out long tx, out long ty)
        {
            tx = ty = 0;
            var nav = w.Nav;
            nav.NodeOfFoot(px, py - w.Defs.Balance.reachOriginHeight, out int sx, out int sy);
            if (!w.ApproachFrom(a, ref sx, ref sy, 32, digging:true) ||
                !nav.IsValidNode(sx, sy)) return false;
            var foot = nav.FootOf(sx, sy);
            double oy = foot.y + w.Defs.Balance.reachOriginHeight;
            if (!TerrainQuery.Raycast(w.Terrain, foot.x, oy, px, py, TowardMeters, out tx, out ty, out _) ||
                !Diggable(w, a, tx, ty)) return false;
            if (CanHit(w, a, foot.x, foot.y, tx, ty)) return true;
            if (DigTargeting.CorridorStrike(w, sx, sy, a.Power, px, py, opening, out tx, out ty) &&
                IsTarget(w, a, tx, ty) && CanHit(w, a, foot.x, foot.y, tx, ty)) return true;

            // At a diagonal step the two body boxes may fit while neither
            // side fits. Chip the nearest lip facing into the turn.
            double dx = px - foot.x, dy = py - oy;
            double heading = Math.Atan2(dy, dx), reach = w.Defs.Balance.reachMeters;
            for (int i = 1; i <= 8; ++i)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                double angle = heading + sign * i * Math.PI / 24;
                if (TerrainQuery.Raycast(w.Terrain, foot.x, oy, foot.x + Math.Cos(angle) * reach,
                    oy + Math.Sin(angle) * reach, reach, out tx, out ty, out _) &&
                    IsTarget(w, a, tx, ty) && CanHit(w, a, foot.x, foot.y, tx, ty)) return true;
            }
            return false;
        }

        /// <summary>A cell this far past his reach that nobody can stand to strike is still dug toward (what is in the way is struck).</summary>
        public const double BlockedSlackMeters = 0.6;

        /// <summary>
        /// Ground close to the miner that he can neither strike from here nor stand to strike (a lip or a narrow pocket is
        /// in the way): the ground a swing at it takes instead, when that can be dug. He digs toward the click rather
        /// than being told it cannot be reached (2026-12-12: the pit wall 40 cm from him was refused, click after click).
        /// </summary>
        public static bool SwingTowards(GameWorld w, Agent a, long x, long y, out long hx, out long hy)
        {
            hx = x;
            hy = y;
            WorldPoint o = a.ReachOrigin(w);
            double dx = (x + 0.5) * WorldConstants.CellSize - o.x;
            double dy = (y + 0.5) * WorldConstants.CellSize - o.y;
            double far = w.Defs.Balance.reachMeters + BlockedSlackMeters;
            if (dx * dx + dy * dy > far * far)
            { return false; }
            long ix;
            long iy;
            if (!MiningTargeting.ResolveImpactCell(w, a, x, y, out ix, out iy) || !IsTarget(w, a, ix, iy))
            { return false; }
            hx = ix;
            hy = iy;
            return true;
        }

        /// <summary>
        /// Somewhere my miner can stand (a valid node) and strike (x, y) from: the nodes whose feet lie within reach of
        /// the cell. When there is none, a path search for one can only fail, after every node it may look at.
        /// </summary>
        public static bool HasStandSpot(GameWorld w, long x, long y, Agent from = null)
        {
            double reach = w.Defs.Balance.reachMeters;
            double tx = (x + 0.5) * WorldConstants.CellSize;
            double ty = (y + 0.5) * WorldConstants.CellSize - w.Defs.Balance.reachOriginHeight;
            int nx0;
            int ny0;
            int nx1;
            int ny1;
            w.Nav.NodeOfFoot(tx - reach, ty - reach, out nx0, out ny0);
            w.Nav.NodeOfFoot(tx + reach, ty + reach, out nx1, out ny1);
            for (int ny = ny0; ny <= ny1; ny++)
            {
                for (int nx = nx0; nx <= nx1; nx++)
                {
                    if (!w.Nav.IsValidNode(nx, ny))
                    { continue; }
                    WorldPoint f = w.Nav.FootOf(nx, ny);
                    long hx;
                    long hy;
                    if (!MiningTargeting.CanStrikeFrom(w, f.x, f.y, x, y, out hx, out hy) ||
                        (from != null && !Diggable(w, from, hx, hy))) continue;
                    int sx=nx, sy=ny;
                    if (from==null || w.ApproachFrom(from,ref sx,ref sy,0,digging:true)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The exposed cell that can be dug nearest to (x, y), on square rings from r0 to r1 cells (the first ring with one
        /// decides). Exposed ground that cannot be dug is noted as the reason.
        /// </summary>
        private static bool Nearest(GameWorld w, Agent a, long x, long y, int r0, int r1, ref DigAimBlock why, ref long bx, ref long by, ref long bestBlockD, out long ex, out long ey)
        {
            ex = x;
            ey = y;
            long bestD = long.MaxValue;
            TerrainStore t = w.Terrain;
            int known = r0 - 2;
            for (int r = r0; r <= r1; r++)
            {
                // An exposed cell of ring r touches air in ring r-1, r or r+1: rings with none (deep rock) are passed
                // over at one IsSolid per cell instead of five.
                while (known < r + 1)
                {
                    known++;
                    if (known >= 0)
                    {
                        ringAir[known] = RingHasAir(t, x, y, known);
                    }
                }
                if (!(r >= 1 && ringAir[r - 1]) && !ringAir[r] && !ringAir[r + 1])
                { continue; }
                for (int dy = -r; dy <= r; dy++)
                {
                    bool edgeRow = dy == -r || dy == r;
                    // Inner rows of the ring: only the two side cells.
                    int step = edgeRow || r == 0 ? 1 : 2 * r;
                    for (int dx = -r; dx <= r; dx += step)
                    {
                        long cx = x + dx;
                        long cy = y + dy;
                        if (!TerrainQuery.IsExposed(t, cx, cy))
                        { continue; }
                        long d = (long)dx * dx + (long)dy * dy;
                        if (d >= bestD)
                        { continue; }
                        DigAimBlock k = Classify(w, a, cx, cy);
                        if (k != DigAimBlock.None)
                        {
                            Note(k, cx, cy, d, ref why, ref bx, ref by, ref bestBlockD);
                            continue;
                        }
                        bestD = d;
                        ex = cx;
                        ey = cy;
                    }
                }
                if (bestD != long.MaxValue)
                { return true; }
            }
            return false;
        }

        /// <summary>Scratch for Nearest (main thread: clicks and the pointer's ring).</summary>
        private static readonly bool[] ringAir = new bool[SearchCells + 2];

        private static bool RingHasAir(TerrainStore t, long x, long y, int r)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                int step = dy == -r || dy == r || r == 0 ? 1 : 2 * r;
                for (int dx = -r; dx <= r; dx += step)
                {
                    if (!t.IsSolid(x + dx, y + dy))
                    { return true; }
                }
            }
            return false;
        }

        private static void Note(DigAimBlock k, long x, long y, long d, ref DigAimBlock why, ref long bx, ref long by, ref long bestBlockD)
        {
            if (k == DigAimBlock.Nothing || d >= bestBlockD)
            { return; }
            // Unreachable ground is a weaker reason than a foundation or the floor right at the pointer.
            if (k == DigAimBlock.Unreachable && why != DigAimBlock.Nothing)
            { return; }
            bestBlockD = d;
            why = k;
            bx = x;
            by = y;
        }

        private static long DistCells2(long ax, long ay, long bx, long by)
        {
            long dx = ax - bx;
            long dy = ay - by;
            return dx * dx + dy * dy;
        }

        private static double Dist(double px, double py, long cx, long cy)
        {
            double dx = (cx + 0.5) * WorldConstants.CellSize - px;
            double dy = (cy + 0.5) * WorldConstants.CellSize - py;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
