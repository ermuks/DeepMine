using System;

namespace DeepMine
{
    /// <summary>Line-of-sight and exposure queries on the 1 cm grid.</summary>
    public static class TerrainQuery
    {
        /// <summary>How far (cells) and how coarsely FindNearestFace looks for open space around a buried cell: 6 m, every 8 cm.</summary>
        public const int FaceRadius = 600;
        public const int FaceStride = 8;

        /// <summary>
        /// Walks cells from (ox,oy) toward (tx,ty) (meters) with an Amanatides-Woo DDA and returns the first solid cell
        /// within maxDistance meters.
        /// </summary>
        /// <summary>
        /// Where a ray stands: the cell it is about to test and the walk's numbers. After a hit it holds the hit cell, so
        /// RayResume carries the same ray on past that cell once the cell is gone - step for step what a new Raycast from
        /// the origin does when every cell before the hit is still air.
        /// </summary>
        public struct RayState
        {
            public long Cx;
            public long Cy;
            public int StepX;
            public int StepY;
            public double TMaxX;
            public double TMaxY;
            public double TDeltaX;
            public double TDeltaY;
            public double T;
            public int Guard;
            /// <summary>The ray had no length: one cell was tested and that was all.</summary>
            public bool Point;
        }

        public static bool Raycast(TerrainStore terrain, double ox, double oy, double tx, double ty, double maxDistance, out long hitX, out long hitY, out double hitDistance)
        {
            RayState s;
            return Raycast(terrain, ox, oy, tx, ty, maxDistance, out hitX, out hitY, out hitDistance, out s);
        }

        /// <summary>Raycast that also hands back where it stopped (see RayState).</summary>
        public static bool Raycast(TerrainStore terrain, double ox, double oy, double tx, double ty, double maxDistance, out long hitX, out long hitY, out double hitDistance, out RayState s)
        {
            s = new RayState();
            hitX = 0;
            hitY = 0;
            hitDistance = 0;
            double dx = tx - ox;
            double dy = ty - oy;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9)
            {
                hitX = DMath.CellOfMeters(ox);
                hitY = DMath.CellOfMeters(oy);
                s.Point = true;
                return terrain.IsSolid(hitX, hitY);
            }
            dx /= len;
            dy /= len;
            double cs = WorldConstants.CellSize;
            long cx = DMath.CellOfMeters(ox);
            long cy = DMath.CellOfMeters(oy);
            int stepX = dx > 0 ? 1 : (dx < 0 ? -1 : 0);
            int stepY = dy > 0 ? 1 : (dy < 0 ? -1 : 0);
            s.Cx = cx;
            s.Cy = cy;
            s.StepX = stepX;
            s.StepY = stepY;
            s.TMaxX = stepX == 0 ? double.MaxValue : ((stepX > 0 ? (cx + 1) * cs : cx * cs) - ox) / dx;
            s.TMaxY = stepY == 0 ? double.MaxValue : ((stepY > 0 ? (cy + 1) * cs : cy * cs) - oy) / dy;
            s.TDeltaX = stepX == 0 ? double.MaxValue : cs / Math.Abs(dx);
            s.TDeltaY = stepY == 0 ? double.MaxValue : cs / Math.Abs(dy);
            s.T = 0;
            s.Guard = (int)(maxDistance / cs) * 3 + 8;
            return RayRun(terrain, ref s, maxDistance, out hitX, out hitY, out hitDistance);
        }

        /// <summary>
        /// Carries on a ray that stopped at a hit whose cell is air now: one step past that cell, then the same walk.
        /// Only right while every cell the ray passed before is still air (ground is only ever taken away in between).
        /// </summary>
        public static bool RayResume(TerrainStore terrain, ref RayState s, double maxDistance, out long hitX, out long hitY, out double hitDistance)
        {
            if (s.Point)
            {
                hitX = s.Cx;
                hitY = s.Cy;
                hitDistance = 0;
                return false;
            }
            RayStep(ref s);
            return RayRun(terrain, ref s, maxDistance, out hitX, out hitY, out hitDistance);
        }

        private static void RayStep(ref RayState s)
        {
            if (s.TMaxX < s.TMaxY)
            {
                s.T = s.TMaxX;
                s.TMaxX += s.TDeltaX;
                s.Cx += s.StepX;
            }
            else
            {
                s.T = s.TMaxY;
                s.TMaxY += s.TDeltaY;
                s.Cy += s.StepY;
            }
        }

        /// <summary>The one walk every ray takes (new or resumed), so both give the same cells and distances bit for bit.</summary>
        private static bool RayRun(TerrainStore terrain, ref RayState s, double maxDistance, out long hitX, out long hitY, out double hitDistance)
        {
            hitX = 0;
            hitY = 0;
            hitDistance = 0;
            while (s.T <= maxDistance && s.Guard-- > 0)
            {
                if (terrain.IsSolid(s.Cx, s.Cy))
                {
                    hitX = s.Cx;
                    hitY = s.Cy;
                    hitDistance = s.T;
                    return true;
                }
                RayStep(ref s);
            }
            return false;
        }

        public static bool IsExposed(TerrainStore terrain, long x, long y)
        {
            if (!terrain.IsSolid(x, y))
            { return false; }
            return !terrain.IsSolid(x + 1, y) || !terrain.IsSolid(x - 1, y) || !terrain.IsSolid(x, y + 1) || !terrain.IsSolid(x, y - 1);
        }

        /// <summary>Finds the nearest exposed solid cell within radius cells of (x,y). Spiral by distance rings.</summary>
        public static bool FindNearestExposed(TerrainStore terrain, long x, long y, int radius, out long ex, out long ey)
        {
            ex = x;
            ey = y;
            if (IsExposed(terrain, x, y))
            { return true; }
            long bestD = long.MaxValue;
            bool found = false;
            for (int r = 1; r <= radius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r)
                        { continue; }
                        if (!IsExposed(terrain, x + dx, y + dy))
                        { continue; }
                        long d = (long)dx * dx + (long)dy * dy;
                        if (d < bestD)
                        {
                            bestD = d;
                            ex = x + dx;
                            ey = y + dy;
                            found = true;
                        }
                    }
                }
                if (found)
                { return true; }
            }
            return false;
        }

        /// <summary>
        /// The open face nearest to a solid cell deep inside the ground, for a click on rock that shows no face nearby.
        /// Looks for open space on square rings every stride cells out to radius, then walks from the cell toward the
        /// nearest find: the last solid cell before the open one is the face. Approximate by up to stride cells.
        /// </summary>
        public static bool FindNearestFace(TerrainStore terrain, long x, long y, int radius, int stride, out long ex, out long ey)
        {
            ex = x;
            ey = y;
            long bestD = long.MaxValue;
            long ax = 0;
            long ay = 0;
            for (int r = stride; r <= radius; r += stride)
            {
                if (bestD != long.MaxValue && (long)r * r > bestD)
                {
                    // Every later ring is farther than the find (a ring's corners are farther than its sides).
                    break;
                }
                for (int k = -r; k <= r; k += stride)
                {
                    FaceSample(terrain, x, y, k, -r, ref bestD, ref ax, ref ay);
                    FaceSample(terrain, x, y, k, r, ref bestD, ref ax, ref ay);
                    FaceSample(terrain, x, y, -r, k, ref bestD, ref ax, ref ay);
                    FaceSample(terrain, x, y, r, k, ref bestD, ref ax, ref ay);
                }
            }
            if (bestD == long.MaxValue)
            { return false; }
            return FaceToward(terrain, x, y, ax, ay, out ex, out ey);
        }

        private static void FaceSample(TerrainStore terrain, long x, long y, int dx, int dy, ref long bestD, ref long ax, ref long ay)
        {
            long d = (long)dx * dx + (long)dy * dy;
            if (d >= bestD || terrain.IsSolid(x + dx, y + dy))
            { return; }
            bestD = d;
            ax = x + dx;
            ay = y + dy;
        }

        /// <summary>
        /// Walks one cell at a time (never diagonally) from solid (x, y) toward (tx, ty): the solid cell just before the
        /// first open one is an exposed face. False when the whole way is solid.
        /// </summary>
        public static bool FaceToward(TerrainStore terrain, long x, long y, long tx, long ty, out long ex, out long ey)
        {
            ex = x;
            ey = y;
            long dx = Math.Abs(tx - x);
            long dy = Math.Abs(ty - y);
            int sx = tx > x ? 1 : -1;
            int sy = ty > y ? 1 : -1;
            long ix = 0;
            long iy = 0;
            long cx = x;
            long cy = y;
            while (ix < dx || iy < dy)
            {
                if (iy >= dy || (ix < dx && (2 * ix + 1) * dy < (2 * iy + 1) * dx))
                {
                    cx += sx;
                    ix++;
                }
                else
                {
                    cy += sy;
                    iy++;
                }
                if (!terrain.IsSolid(cx, cy))
                { return true; }
                ex = cx;
                ey = cy;
            }
            ex = x;
            ey = y;
            return false;
        }
    }
}
