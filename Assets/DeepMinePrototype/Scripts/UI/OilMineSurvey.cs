using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// Read-only cutaway of the first kilometre. X is a signed block coordinate, row 0 is
    /// immediately below the surface. One bin uses the existing 16 x 16 cm air histogram.
    /// No terrain generation, streaming requests, nav queries or changes to the save.
    /// </summary>
    public sealed class OilMineSurvey
    {
        private const int Size = WorldConstants.BlockSize;
        private const int Side = WorldConstants.BlocksPerChunkSide;
        public const float Pitch = Size / (float)WorldConstants.CellsPerMeter;
        public const int Height = 1000 * WorldConstants.CellsPerMeter / Size;

        public readonly struct Bin
        {
            public readonly int X;
            public readonly ushort Air;
            public readonly bool Cave;

            public Bin(int x, int air, bool cave)
            {
                X = x;
                Air = (ushort)air;
                Cave = cave;
            }
        }

        public readonly List<Bin>[] Rows = new List<Bin>[Height];
        public int MinX { get; private set; } = int.MaxValue;
        public int MaxX { get; private set; } = int.MinValue;
        // Visible area including opened caves, not a measure of personal mining.
        public long OpenCells { get; private set; }
        private readonly float[] focus = new float[Height];

        public OilMineSurvey(GameWorld world)
        {
            TerrainStore terrain = world.Terrain;
            // The generator's smallest region is 400 cm across. A chunk plus its 1 cm
            // border spans at most two regions per axis, with at most one cave each.
            var caves = new CaveShape[4];
            var chunks = SurveyChunks(terrain, caves);
            var order = new List<ChunkCoord>(chunks.Keys);
            // Reserve per depth band, not for the full bounding rectangle. Avoid
            // thousands of list resizes during the transition out of the office.
            var capacity = new int[(Height + Side - 1) / Side];
            foreach (var coord in order)
            {
                int band = -1 - coord.y;
                if ((uint)band < capacity.Length) capacity[band] += Side;
            }
            for (int r = 0; r < Height; ++r) Rows[r] = new List<Bin>(capacity[r / Side]);
            // Ordering chunks once keeps every cross-section sorted without per-bin sorts.
            order.Sort((a, b) => a.x.CompareTo(b.x));
            foreach (var coord in order) ReadChunk(terrain, coord, chunks[coord], caves);
            if (OpenCells == 0) MinX = MaxX = 0;
            BuildFocus();
        }

        private static Dictionary<ChunkCoord, TerrainChunk> SurveyChunks(TerrainStore terrain, CaveShape[] caves)
        {
            var chunks = new Dictionary<ChunkCoord, TerrainChunk>();
            var seen = new HashSet<long>();
            foreach (TerrainChunk ch in terrain.AllChunks)
            {
                if (!ch.Loaded || !ch.Modified || ch.Coord.y >= 0 || ch.Coord.OriginCellY + WorldConstants.ChunkSize <= -Height * Size)
                    continue;
                chunks[ch.Coord] = ch;
                if (terrain.OpenedCaveCount == 0 || ch.CaveNear == 0) continue;

                // An opened chamber can extend beyond the modified chunks, even into
                // an evicted one. Include that outline regardless of camera residency.
                long x = ch.Coord.OriginCellX, y = ch.Coord.OriginCellY;
                int count = terrain.Generator.CavesInRect(x - 1, y - 1,
                    x + WorldConstants.ChunkSize, y + WorldConstants.ChunkSize, caves);
                for (int i = 0; i < count; ++i)
                {
                    var c = caves[i];
                    if (!terrain.IsCaveOpened(c.Key) || !seen.Add(c.Key)) continue;
                    var lo = ChunkCoord.FromCell(c.MinX, c.MinY);
                    var hi = ChunkCoord.FromCell(c.MaxX, c.MaxY);
                    for (int cy = lo.y; cy <= hi.y; ++cy)
                    for (int cx = lo.x; cx <= hi.x; ++cx)
                    {
                        var key = new ChunkCoord(cx, cy);
                        if (!chunks.ContainsKey(key)) chunks.Add(key, null);
                    }
                }
            }
            return chunks;
        }

        private void ReadChunk(TerrainStore terrain, ChunkCoord coord, TerrainChunk ch, CaveShape[] caves)
        {
            long ox = coord.OriginCellX, oy = coord.OriginCellY;
            var gen = terrain.Generator;
            int count = ch != null && ch.CaveNear == 0 ? 0 :
                gen.CavesInRect(ox, oy, ox + WorldConstants.ChunkMask, oy + WorldConstants.ChunkMask, caves);
            int opened = 0;
            for (int i = 0; i < count; ++i)
                if (terrain.IsCaveOpened(caves[i].Key)) opened |= 1 << i;
            if (ch == null && opened == 0) return;

            for (int by = 0; by < Side; ++by)
            {
                int row = -1 - (coord.y * Side + by);
                if ((uint)row >= Height) continue;
                for (int bx = 0; bx < Side; ++bx)
                {
                    int air = ch == null ? 0 : ch.BlockAir[by * Side + bx];
                    if (ch != null && air == 0) continue;
                    bool cave = false;
                    long x = ox + bx * Size, y = oy + by * Size;
                    for (int i = 0; i < count; ++i)
                    {
                        ref var c = ref caves[i];
                        if (x > c.MaxX || x + Size <= c.MinX || y > c.MaxY || y + Size <= c.MinY) continue;
                        if ((opened & (1 << i)) != 0)
                        {
                            // Colour classification only. Keep measured coverage in modified
                            // chunks, sample the chamber centre per bin in untouched rock.
                            if (!gen.InCave(ref c, x + Size / 2, y + Size / 2)) continue;
                            cave = true;
                            if (ch == null) air = Size * Size;
                        }
                        else if (ch != null)
                        {
                            // A modified chunk can still contain a sealed chamber. Subtract
                            // its actual air even on a boundary shared with a narrow tunnel.
                            air -= SealedAir(gen, ch, ref c, x, y);
                        }
                    }
                    if (air <= 0) continue;
                    int col = coord.x * Side + bx;
                    Rows[row].Add(new Bin(col, air, cave));
                    MinX = Math.Min(MinX, col);
                    MaxX = Math.Max(MaxX, col);
                    OpenCells += air;
                }
            }
        }

        private static int SealedAir(WorldGenerator gen, TerrainChunk ch, ref CaveShape c, long x, long y)
        {
            long x1 = Math.Min(c.MaxX, x + Size - 1), y1 = Math.Min(c.MaxY, y + Size - 1);
            long x0 = Math.Max(c.MinX, x), y0 = Math.Max(c.MinY, y);
            int n = 0;
            for (long iy = y0; iy <= y1; ++iy)
            {
                int row = (int)(iy & WorldConstants.ChunkMask) << WorldConstants.ChunkShift;
                for (long ix = x0; ix <= x1; ++ix)
                {
                    if (!ch.AllAir && ch.Cells[row | (int)(ix & WorldConstants.ChunkMask)] != WorldConstants.Air) continue;
                    if (gen.InCave(ref c, ix, iy)) ++n;
                }
            }
            return n;
        }

        public int Left(int row) => Rows[row].Count == 0 ? 0 : Rows[row][0].X;
        public int Right(int row) => Rows[row].Count == 0 ? -1 : Rows[row][Rows[row].Count - 1].X;

        public int TryGet(int col, int row)
        {
            if ((uint)row >= Height) return 0;
            var bins = Rows[row];
            int lo = 0, hi = bins.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                Bin bin = bins[mid];
                if (col == bin.X) return bin.Air;
                if (col < bin.X) hi = mid - 1;
                else lo = mid + 1;
            }
            return 0;
        }

        private void BuildFocus()
        {
            // Equal weight per depth so a wide lateral gallery cannot suddenly drag
            // the camera sideways. Only camera positions interpolate across gaps.
            int prev = -1;
            for (int r = 0; r < Height; ++r)
            {
                if (Rows[r].Count == 0) continue;
                long moment = 0, area = 0;
                foreach (var b in Rows[r])
                {
                    moment += (long)b.X * b.Air;
                    area += b.Air;
                }
                focus[r] = ((float)moment / area + .5f) * Pitch;
                for (int j = prev + 1; j < r; ++j)
                    focus[j] = prev < 0 ? focus[r] : focus[prev] + (focus[r] - focus[prev]) * (j - prev) / (r - prev);
                prev = r;
            }
            if (prev < 0) return;
            for (int r = prev + 1; r < Height; ++r) focus[r] = focus[prev];

            // Two box filters give a soft triangular window, about 8 m to each side.
            const int radius = 25;
            var prefix = new double[Height + 1];
            for (int pass = 0; pass < 2; ++pass)
            {
                for (int r = 0; r < Height; ++r) prefix[r + 1] = prefix[r] + focus[r];
                for (int r = 0; r < Height; ++r)
                {
                    int lo = Math.Max(0, r - radius), hi = Math.Min(Height, r + radius + 1);
                    focus[r] = (float)((prefix[hi] - prefix[lo]) / (hi - lo));
                }
            }
        }

        public float FocusX(float depthMetres)
        {
            float row = Math.Max(0, Math.Min(Height - 1, depthMetres / Pitch - .5f));
            int i = (int)row;
            return focus[i] + (focus[Math.Min(i + 1, Height - 1)] - focus[i]) * (row - i);
        }
    }
}
