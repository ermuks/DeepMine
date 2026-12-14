using System;
using System.Collections.Generic;

namespace DeepMine
{
    public sealed class ChunkGenResult
    {
        public ChunkCoord Coord;
        public byte[] Cells;
        public int[] Histogram;
        public int AirCount;
        public int Token;
    }

    /// <summary>
    /// Deterministic, thread-safe on-demand terrain generator.
    /// Contract used by the rest of the engine: at generation time a cell is air iff y &gt;= 0 or it lies in a natural cave
    /// (IsCaveCell, a closed formula per cell). So occupancy of an unmodified chunk is known without generating its materials.
    /// Strata change with depth; deposits (pockets and ore veins) are connected irregular blobs from smoothed value noise.
    /// </summary>
    public sealed partial class WorldGenerator
    {
        private sealed class Stratum
        {
            public byte Material;
            public long MaxDepthCells;
            public float JitterCells;
            public int JitterScale;
            public ulong Seed;
        }

        private sealed class Deposit
        {
            public byte Material;
            public long MinDepthCells;
            public long MaxDepthCells;
            public long FadeCells;
            public float Threshold;
            public int ScaleX;
            public int ScaleY;
            public int DetailScale;
            public float DetailWeight;
            public ulong Seed;
        }

        private sealed class Scratch
        {
            public readonly long[] Ix = new long[WorldConstants.ChunkSize];
            public readonly float[] Tx = new float[WorldConstants.ChunkSize];
            public float[] RowInterp = new float[WorldConstants.ChunkSize * 70];
            public float[] LatticeRow = new float[WorldConstants.ChunkSize + 4];
            public readonly float[] Primary = new float[WorldConstants.ChunkCellCount];
            public readonly float[] Detail = new float[WorldConstants.ChunkCellCount];
            public readonly long[] Boundaries = new long[WorldConstants.ChunkSize * 16];
            public readonly int[] Histogram = new int[WorldConstants.MaxMaterials];
        }

        [ThreadStatic]
        private static Scratch scratch;

        public readonly ulong Seed;
        private readonly Stratum[] strata;
        private readonly Deposit[] deposits;
        private readonly int materialCount;

        public WorldGenerator(ulong seed, WorldGenData data, MaterialDatabase materials)
        {
            Seed = seed;
            materialCount = materials.Count;
            List<Stratum> s = new List<Stratum>();
            if (data != null && data.strata != null)
            {
                for (int i = 0; i < data.strata.Length; i++)
                {
                    StratumDef d = data.strata[i];
                    Stratum st = new Stratum();
                    st.Material = materials.IdOf(d.material);
                    st.MaxDepthCells = (long)Math.Round(d.maxDepth * WorldConstants.CellsPerMeter);
                    st.JitterCells = d.jitterMeters * WorldConstants.CellsPerMeter;
                    st.JitterScale = Math.Max(4, d.jitterScale);
                    st.Seed = DMath.Mix(seed ^ (ulong)(i * 7919 + 13));
                    s.Add(st);
                }
            }
            if (s.Count == 0)
            {
                s.Add(new Stratum { Material = 1, MaxDepthCells = long.MaxValue, JitterCells = 0, JitterScale = 64, Seed = seed });
            }
            if (s.Count > 16)
            {
                throw new InvalidOperationException("At most 16 strata are supported.");
            }
            strata = s.ToArray();
            List<Deposit> dl = new List<Deposit>();
            if (data != null && data.deposits != null)
            {
                for (int i = 0; i < data.deposits.Length; i++)
                {
                    DepositDef d = data.deposits[i];
                    Deposit dp = new Deposit();
                    dp.Material = materials.IdOf(d.material);
                    dp.MinDepthCells = (long)Math.Round(d.minDepth * WorldConstants.CellsPerMeter);
                    dp.MaxDepthCells = (long)Math.Round(d.maxDepth * WorldConstants.CellsPerMeter);
                    dp.FadeCells = Math.Max(1, (long)Math.Round(d.fadeMeters * WorldConstants.CellsPerMeter));
                    dp.Threshold = d.threshold;
                    dp.ScaleX = Math.Max(4, d.scaleX);
                    dp.ScaleY = Math.Max(4, d.scaleY);
                    dp.DetailScale = Math.Max(2, d.detailScale);
                    dp.DetailWeight = DMath.Clamp01(d.detailWeight);
                    dp.Seed = DMath.Mix(seed ^ (ulong)(i * 104729 + 977));
                    dl.Add(dp);
                }
            }
            deposits = dl.ToArray();
            InitMagma(data != null ? data.magma : null, seed, materials);
            InitCaves(data != null ? data.caves : null, seed, materials);
        }

        // ---------------------------------------------------------------- noise primitives

        private static float SmoothFrac(long v, long lattice, int scale)
        {
            float t = (v - lattice * scale) / (float)scale;
            return DMath.SmoothStep01(t);
        }

        private static float Lattice(long i, long j, ulong seed)
        {
            return DMath.HashToSigned(DMath.Hash2(i, j, seed));
        }

        /// <summary>Single-cell value noise. Uses the same operation order as the chunk fill so results are bit-identical.</summary>
        public static float ValueNoise(long x, long y, int sx, int sy, ulong seed)
        {
            long i = DMath.FloorDiv(x, sx);
            long j = DMath.FloorDiv(y, sy);
            float tx = SmoothFrac(x, i, sx);
            float ty = SmoothFrac(y, j, sy);
            float a = DMath.Lerp(Lattice(i, j, seed), Lattice(i + 1, j, seed), tx);
            float b = DMath.Lerp(Lattice(i, j + 1, seed), Lattice(i + 1, j + 1, seed), tx);
            return DMath.Lerp(a, b, ty);
        }

        private static float Noise1D(long x, int scale, ulong seed)
        {
            long i = DMath.FloorDiv(x, scale);
            float t = SmoothFrac(x, i, scale);
            return DMath.Lerp(Lattice(i, 0, seed), Lattice(i + 1, 0, seed), t);
        }

        private static void FillNoise(float[] dst, long ox, long oy, int sx, int sy, ulong seed, Scratch sc)
        {
            int n = WorldConstants.ChunkSize;
            for (int lx = 0; lx < n; lx++)
            {
                long x = ox + lx;
                long i = DMath.FloorDiv(x, sx);
                sc.Ix[lx] = i;
                sc.Tx[lx] = SmoothFrac(x, i, sx);
            }
            long iMin = sc.Ix[0];
            int iCount = (int)(sc.Ix[n - 1] - iMin) + 2;
            long jMin = DMath.FloorDiv(oy, sy);
            long jMax = DMath.FloorDiv(oy + n - 1, sy) + 1;
            int jCount = (int)(jMax - jMin) + 1;
            if (sc.RowInterp.Length < jCount * n)
            {
                sc.RowInterp = new float[jCount * n];
            }
            if (sc.LatticeRow.Length < iCount + 1)
            {
                sc.LatticeRow = new float[iCount + 1];
            }
            for (int jj = 0; jj < jCount; jj++)
            {
                long j = jMin + jj;
                for (int ii = 0; ii < iCount; ii++)
                {
                    sc.LatticeRow[ii] = Lattice(iMin + ii, j, seed);
                }
                int rowBase = jj * n;
                for (int lx = 0; lx < n; lx++)
                {
                    int ii = (int)(sc.Ix[lx] - iMin);
                    sc.RowInterp[rowBase + lx] = DMath.Lerp(sc.LatticeRow[ii], sc.LatticeRow[ii + 1], sc.Tx[lx]);
                }
            }
            for (int ly = 0; ly < n; ly++)
            {
                long y = oy + ly;
                long j = DMath.FloorDiv(y, sy);
                float ty = SmoothFrac(y, j, sy);
                int a = (int)(j - jMin) * n;
                int b = a + n;
                int dstBase = ly * n;
                for (int lx = 0; lx < n; lx++)
                {
                    dst[dstBase + lx] = DMath.Lerp(sc.RowInterp[a + lx], sc.RowInterp[b + lx], ty);
                }
            }
        }

        // ---------------------------------------------------------------- rules

        /// <summary>Depth (cells) where stratum index ends in column x: a cell is in the first stratum whose boundary is below it.</summary>
        public long StratumBoundary(int index, long x)
        {
            Stratum st = strata[index];
            if (st.MaxDepthCells == long.MaxValue || st.JitterCells <= 0f)
            { return st.MaxDepthCells; }
            return st.MaxDepthCells + (long)(st.JitterCells * Noise1D(x, st.JitterScale, st.Seed));
        }

        public int StratumCount
        {
            get { return strata.Length; }
        }

        public byte StratumMaterial(int index)
        {
            return strata[index].Material;
        }

        /// <summary>
        /// Depths (cells) between which StratumBoundary(index, x) lies for every x, with a cell of margin:
        /// lo &lt; boundary &lt; hi (the jitter noise is in [-1, 1)).
        /// </summary>
        public void StratumBand(int index, out long lo, out long hi)
        {
            Stratum st = strata[index];
            if (st.MaxDepthCells == long.MaxValue)
            {
                lo = long.MaxValue;
                hi = long.MaxValue;
                return;
            }
            long j = st.JitterCells > 0f ? (long)Math.Ceiling(st.JitterCells) : 0;
            lo = st.MaxDepthCells - j - 1;
            hi = st.MaxDepthCells + j + 1;
        }

        /// <summary>Reference stratum choice without shortcuts (tests compare the fast queries against it).</summary>
        public int StratumIndexAt(long x, long depthCells)
        {
            for (int k = 0; k < strata.Length; k++)
            {
                if (depthCells < StratumBoundary(k, x))
                { return k; }
            }
            return strata.Length - 1;
        }

        private static float FadeThreshold(Deposit d, long depthCells)
        {
            float fade = 1f;
            if (depthCells < d.MinDepthCells)
            {
                fade = 1f - (d.MinDepthCells - depthCells) / (float)d.FadeCells;
            }
            else if (depthCells > d.MaxDepthCells)
            {
                fade = 1f - (depthCells - d.MaxDepthCells) / (float)d.FadeCells;
            }
            fade = DMath.Clamp01(fade);
            return d.Threshold + (1f - fade) * (1.01f - d.Threshold);
        }

        private static bool DepthInRange(Deposit d, long depthCells)
        {
            return depthCells >= d.MinDepthCells - d.FadeCells && depthCells <= d.MaxDepthCells + d.FadeCells;
        }

        /// <summary>Slow single-cell reference evaluation (tests, debug, tooltips). Equals the chunk output.</summary>
        public byte MaterialAt(long x, long y)
        {
            if (IsCaveCell(x, y))
            { return WorldConstants.Air; }
            return BaseMaterialAt(x, y);
        }

        /// <summary>The rock a cell is made of ignoring caves: what a cave wall or a dug cell shows as its back wall, and what refills a foundation.</summary>
        public byte BaseMaterialAt(long x, long y)
        {
            if (y >= 0)
            { return WorldConstants.Air; }
            long depth = -y;
            byte mat = strata[strata.Length - 1].Material;
            for (int k = 0; k < strata.Length; k++)
            {
                if (depth < StratumBoundary(k, x))
                {
                    mat = strata[k].Material;
                    break;
                }
            }
            for (int d = 0; d < deposits.Length; d++)
            {
                Deposit dp = deposits[d];
                if (!DepthInRange(dp, depth))
                { continue; }
                float p = ValueNoise(x, y, dp.ScaleX, dp.ScaleY, dp.Seed);
                float q = ValueNoise(x, y, dp.DetailScale, dp.DetailScale, dp.Seed ^ 0xABCDEFUL);
                float v = p * (1f - dp.DetailWeight) + q * dp.DetailWeight;
                if (v > FadeThreshold(dp, depth))
                {
                    mat = dp.Material;
                }
            }
            byte lining;
            if (GeodeAt(x, y, out lining))
            {
                mat = lining;
            }
            if (MagmaAt(x, y, out lining))
            {
                mat = lining;
            }
            return mat;
        }

        public ChunkGenResult Generate(ChunkCoord coord)
        {
            ChunkGenResult r = new ChunkGenResult();
            r.Coord = coord;
            r.Cells = new byte[WorldConstants.ChunkCellCount];
            r.Histogram = new int[materialCount];
            GenerateInto(coord, r.Cells, r.Histogram, out r.AirCount);
            return r;
        }

        public void GenerateInto(ChunkCoord coord, byte[] cells, int[] histogram, out int airCount)
        {
            Fill(coord, cells, histogram, out airCount, true);
        }

        /// <summary>The chunk without its caves (thread-safe): the material behind every cell, for the back wall of dug space.</summary>
        public void GenerateBase(ChunkCoord coord, byte[] cells)
        {
            Scratch sc = GetScratch();
            int air;
            Fill(coord, cells, sc.Histogram, out air, false);
        }

        private static Scratch GetScratch()
        {
            Scratch sc = scratch;
            if (sc == null)
            {
                sc = new Scratch();
                scratch = sc;
            }
            return sc;
        }

        private void Fill(ChunkCoord coord, byte[] cells, int[] histogram, out int airCount, bool carveCaves)
        {
            Scratch sc = GetScratch();
            int n = WorldConstants.ChunkSize;
            long ox = coord.OriginCellX;
            long oy = coord.OriginCellY;
            Array.Clear(histogram, 0, histogram.Length);
            airCount = 0;
            if (oy >= 0)
            {
                Array.Clear(cells, 0, cells.Length);
                airCount = WorldConstants.ChunkCellCount;
                histogram[0] = airCount;
                return;
            }
            for (int k = 0; k < strata.Length; k++)
            {
                for (int lx = 0; lx < n; lx++)
                {
                    sc.Boundaries[k * n + lx] = StratumBoundary(k, ox + lx);
                }
            }
            for (int ly = 0; ly < n; ly++)
            {
                long y = oy + ly;
                int rowBase = ly * n;
                if (y >= 0)
                {
                    for (int lx = 0; lx < n; lx++)
                    {
                        cells[rowBase + lx] = WorldConstants.Air;
                    }
                    continue;
                }
                long depth = -y;
                byte last = strata[strata.Length - 1].Material;
                for (int lx = 0; lx < n; lx++)
                {
                    byte mat = last;
                    for (int k = 0; k < strata.Length; k++)
                    {
                        if (depth < sc.Boundaries[k * n + lx])
                        {
                            mat = strata[k].Material;
                            break;
                        }
                    }
                    cells[rowBase + lx] = mat;
                }
            }
            long chunkTopDepth = oy + n - 1 >= 0 ? 0 : -(oy + n - 1);
            long chunkBottomDepth = -oy;
            for (int d = 0; d < deposits.Length; d++)
            {
                Deposit dp = deposits[d];
                if (chunkBottomDepth < dp.MinDepthCells - dp.FadeCells || chunkTopDepth > dp.MaxDepthCells + dp.FadeCells)
                { continue; }
                FillNoise(sc.Primary, ox, oy, dp.ScaleX, dp.ScaleY, dp.Seed, sc);
                FillNoise(sc.Detail, ox, oy, dp.DetailScale, dp.DetailScale, dp.Seed ^ 0xABCDEFUL, sc);
                float w0 = 1f - dp.DetailWeight;
                float w1 = dp.DetailWeight;
                for (int ly = 0; ly < n; ly++)
                {
                    long y = oy + ly;
                    if (y >= 0)
                    { break; }
                    long depth = -y;
                    if (!DepthInRange(dp, depth))
                    { continue; }
                    float thr = FadeThreshold(dp, depth);
                    int rowBase = ly * n;
                    for (int lx = 0; lx < n; lx++)
                    {
                        int idx = rowBase + lx;
                        float v = sc.Primary[idx] * w0 + sc.Detail[idx] * w1;
                        if (v > thr)
                        {
                            cells[idx] = dp.Material;
                        }
                    }
                }
            }
            PaintGeodes(ox, oy, cells);
            PaintMagma(ox, oy, cells);
            if (carveCaves)
            {
                CarveCaves(ox, oy, cells);
            }
            for (int i = 0; i < cells.Length; i++)
            {
                histogram[cells[i]]++;
            }
            airCount = histogram[0];
        }
    }
}
