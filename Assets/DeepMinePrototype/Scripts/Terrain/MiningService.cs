using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum MiningShapeType
    {
        Square = 0,
        Circle = 1,
        Line = 2,
        /// <summary>A circle of diameter Size whose rim wanders in and out (stage rules): no two strikes cut the same outline.</summary>
        Blob = 3
    }

    /// <summary>Abstract game tool footprint centred on a target cell. Not a physical explosion model.</summary>
    public struct MiningShape
    {
        public MiningShapeType Type;
        public int Size;
        public int Width;
        public long CenterX;
        public long CenterY;
        public float DirX;
        public float DirY;

        public static MiningShape Make(MiningShapeType type, int size, int width, long cx, long cy, float dirX, float dirY)
        {
            MiningShape s = new MiningShape();
            s.Type = type;
            s.Size = Math.Max(1, size);
            s.Width = Math.Max(1, width);
            s.CenterX = cx;
            s.CenterY = cy;
            float len = (float)Math.Sqrt(dirX * dirX + dirY * dirY);
            if (len < 1e-4f)
            {
                s.DirX = 1f;
                s.DirY = 0f;
            }
            else
            {
                s.DirX = dirX / len;
                s.DirY = dirY / len;
            }
            return s;
        }

        public bool Contains(long x, long y)
        {
            long dx = x - CenterX;
            long dy = y - CenterY;
            switch (Type)
            {
                case MiningShapeType.Square:
                {
                    int lo = -(Size / 2);
                    int hi = lo + Size - 1;
                    return dx >= lo && dx <= hi && dy >= lo && dy <= hi;
                }
                case MiningShapeType.Circle:
                {
                    long r = Size;
                    return dx * dx + dy * dy <= r * r + r;
                }
                case MiningShapeType.Blob:
                {
                    double r = Size * 0.5;
                    double d2 = dx * dx + dy * dy;
                    if (d2 <= r * r * 0.49)
                    { return true; }
                    if (d2 > r * r * 1.33)
                    { return false; }
                    double rr = r * BlobRim(Math.Atan2(dy, dx));
                    return d2 <= rr * rr;
                }
                default:
                {
                    double t = dx * DirX + dy * DirY;
                    double p = -dx * DirY + dy * DirX;
                    return t >= -0.5 && t <= Size + 0.5 && Math.Abs(p) <= Width * 0.5 + 0.25;
                }
            }
        }

        /// <summary>Rim of a Blob at an angle, as a share of its radius (0.72 .. 1.15): 7 lobes whose heights come from Width (the outline's number, 1..16).</summary>
        private double BlobRim(double angle)
        {
            const int Lobes = 7;
            double t = (angle + Math.PI) / (2.0 * Math.PI) * Lobes;
            int i0 = (int)Math.Floor(t);
            double f = t - i0;
            f = f * f * (3.0 - 2.0 * f);
            double a = BlobNoise(((i0 % Lobes) + Lobes) % Lobes);
            double b = BlobNoise((((i0 + 1) % Lobes) + Lobes) % Lobes);
            return 0.72 + 0.43 * (a + (b - a) * f);
        }

        private double BlobNoise(int lobe)
        {
            ulong h = (ulong)(Width + 1) * 0x9E3779B97F4A7C15UL ^ (ulong)(lobe + 1) * 0x165667B19E3779F9UL;
            h ^= h >> 29;
            h *= 0xBF58476D1CE4E5B9UL;
            h ^= h >> 32;
            return (h & 0xFFFF) / 65535.0;
        }

        public void Bounds(out long minX, out long minY, out long maxX, out long maxY)
        {
            switch (Type)
            {
                case MiningShapeType.Square:
                {
                    int lo = -(Size / 2);
                    int hi = lo + Size - 1;
                    minX = CenterX + lo;
                    maxX = CenterX + hi;
                    minY = CenterY + lo;
                    maxY = CenterY + hi;
                    return;
                }
                case MiningShapeType.Circle:
                {
                    minX = CenterX - Size;
                    maxX = CenterX + Size;
                    minY = CenterY - Size;
                    maxY = CenterY + Size;
                    return;
                }
                case MiningShapeType.Blob:
                {
                    long r = (long)Math.Ceiling(Size * 0.5 * 1.16) + 1;
                    minX = CenterX - r;
                    maxX = CenterX + r;
                    minY = CenterY - r;
                    maxY = CenterY + r;
                    return;
                }
                default:
                {
                    double ex = CenterX + DirX * Size;
                    double ey = CenterY + DirY * Size;
                    double pad = Width * 0.5 + 1;
                    minX = (long)Math.Floor(Math.Min(CenterX, ex) - pad);
                    maxX = (long)Math.Ceiling(Math.Max(CenterX, ex) + pad);
                    minY = (long)Math.Floor(Math.Min(CenterY, ey) - pad);
                    maxY = (long)Math.Ceiling(Math.Max(CenterY, ey) + pad);
                    return;
                }
            }
        }

        public long ApproxCellCount
        {
            get
            {
                switch (Type)
                {
                    case MiningShapeType.Square:
                        return (long)Size * Size;
                    case MiningShapeType.Circle:
                        return (long)(Math.PI * Size * Size) + 1;
                    case MiningShapeType.Blob:
                        return (long)(Math.PI * Size * Size * 0.25) + 1;
                    default:
                        return (long)(Size + 1) * Width;
                }
            }
        }

        private double SortKey(long dx, long dy)
        {
            if (Type == MiningShapeType.Line)
            { return dx * DirX + dy * DirY + Math.Abs(-dx * DirY + dy * DirX) * 0.25; }
            return dx * dx + dy * dy;
        }

        /// <summary>Cell offsets inside the shape, nearest-first. Used for small and medium tools.</summary>
        public void CollectSortedOffsets(List<long> outPacked, List<double> scratchKeys)
        {
            outPacked.Clear();
            scratchKeys.Clear();
            long minX;
            long minY;
            long maxX;
            long maxY;
            Bounds(out minX, out minY, out maxX, out maxY);
            for (long y = minY; y <= maxY; y++)
            {
                for (long x = minX; x <= maxX; x++)
                {
                    if (!Contains(x, y))
                    { continue; }
                    long dx = x - CenterX;
                    long dy = y - CenterY;
                    outPacked.Add(DMath.PackXY((int)dx, (int)dy));
                    scratchKeys.Add(SortKey(dx, dy));
                }
            }
            SortByKeys(outPacked, scratchKeys);
        }

        private static void SortByKeys(List<long> items, List<double> keys)
        {
            long[] a = items.ToArray();
            double[] k = keys.ToArray();
            Array.Sort(k, a);
            items.Clear();
            items.AddRange(a);
        }
    }

    public sealed class StrikeResult
    {
        public int Removed;
        /// <summary>Cells that stayed: too hard for the player's power, a protected foundation, a bridge plank.</summary>
        public int HardBlocked;
        /// <summary>Cells a worker's level may not mine yet (material or stratum tier above its own).</summary>
        public int LevelBlocked;
        public int CapacityBlocked;
        public long MassAdded;
        // Counts describe what broke. A paid discovery never goes into inventory.
        internal bool PendingFind;
        public bool InstantPaid { get; internal set; }
        public System.Numerics.BigInteger InstantCents { get; internal set; }
        public readonly long[] ByMaterial;
        public long MinCellY = long.MaxValue;
        public byte BestMaterial;
        // Material actually removed at the point of contact. Secondary cuts,
        // sales and the surrounding rubble must not change the sound of the hit.
        public byte ImpactMaterial { get; internal set; }

        public StrikeResult(int materialCount)
        {
            ByMaterial = new long[materialCount];
        }

        public void Reset()
        {
            Removed = 0;
            HardBlocked = 0;
            LevelBlocked = 0;
            CapacityBlocked = 0;
            MassAdded = 0;
            PendingFind = InstantPaid = false;
            InstantCents = 0;
            MinCellY = long.MaxValue;
            BestMaterial = 0;
            ImpactMaterial = WorldConstants.Air;
            Array.Clear(ByMaterial, 0, ByMaterial.Length);
        }
    }

    /// <summary>Frame-budgeted large-area job (tools whose footprint exceeds the synchronous limit).</summary>
    public sealed class MiningJob
    {
        public MiningShape Shape;
        /// <summary>Who struck, copied at the impact: every cell of the job is checked against it when it is removed.</summary>
        public MineGate Gate;
        public Backpack Backpack;
        internal bool FullReward;
        internal bool DirectPick;
        internal RelicProbe RelicProbe;
        public StrikeResult Result;
        public readonly List<ChunkCoord> Chunks = new List<ChunkCoord>();
        public int ChunkIndex;
        public long CursorY;
        public bool Done;
        public long CellsVisited;

        public float Progress
        {
            get { return Chunks.Count == 0 ? 1f : Math.Min(1f, ChunkIndex / (float)Chunks.Count); }
        }
    }

    /// <summary>
    /// One consistent mining transaction: read source material -> eligibility check (MiningRights) -> backpack check -> remove -> add to backpack.
    /// All mining runs on the main thread, so two workers striking the same cell can never both be paid:
    /// the second one reads Air and gets nothing.
    /// </summary>
    public sealed class MiningService
    {
        public const long SynchronousCellLimit = 20000;

        private readonly TerrainStore terrain;
        private readonly MaterialDatabase materials;
        private readonly MiningRights rights;
        internal RelicState[] Relics;
        internal GameWorld.PassageProbe Passages;
        internal Func<MiningShape, Backpack, bool> IsDirectFind;
        private readonly List<long> offsets = new List<long>(4096);
        private readonly List<double> keys = new List<double>(4096);
        private readonly Dictionary<long, long[]> offsetCache = new Dictionary<long, long[]>();

        public long TotalStrikes;
        public long TotalCellsMined;
        public long TotalCellsSwept;
        /// <summary>Swept cells that went nowhere (sweeps without a backpack: lift excavation).</summary>
        public long TotalCellsVanished;
        /// <summary>Walls and spikes this many cells thick or less are removed after a strike (0 = no clean-up).</summary>
        public int SweepThinCells = 3;
        /// <summary>How far around a strike leftovers are looked for (cells).</summary>
        public int SweepMarginCells = 16;
        /// <summary>Strikes larger than this many window cells are not cleaned up (the scan would cost more than it is worth).</summary>
        public int SweepMaxWindowCells = 160000;
        private byte[] sweepState = new byte[0];
        private int[] sweepStack = new int[0];
        private readonly List<int> sweepComponent = new List<int>(1024);

        public MiningService(TerrainStore terrain, MaterialDatabase materials, MiningRights rights)
        {
            this.terrain = terrain;
            this.materials = materials;
            this.rights = rights;
        }

        public MiningRights Rights
        {
            get { return rights; }
        }

        // Facility foundations: cells no strike and no sweep ever removes (rects of cells, inclusive: x0, y0, x1, y1).
        private long[] protectedRects = new long[0];
        private int protectedCount;
        private long protMinX;
        private long protMinY;
        private long protMaxX;
        private long protMaxY;

        public void SetProtected(List<long> rects)
        {
            protectedCount = rects.Count / 4;
            if (protectedRects.Length < rects.Count)
            {
                protectedRects = new long[rects.Count];
            }
            protMinX = long.MaxValue;
            protMinY = long.MaxValue;
            protMaxX = long.MinValue;
            protMaxY = long.MinValue;
            for (int i = 0; i < protectedCount * 4; i += 4)
            {
                protectedRects[i] = rects[i];
                protectedRects[i + 1] = rects[i + 1];
                protectedRects[i + 2] = rects[i + 2];
                protectedRects[i + 3] = rects[i + 3];
                protMinX = Math.Min(protMinX, rects[i]);
                protMinY = Math.Min(protMinY, rects[i + 1]);
                protMaxX = Math.Max(protMaxX, rects[i + 2]);
                protMaxY = Math.Max(protMaxY, rects[i + 3]);
            }
        }

        /// <summary>True for a cell of a facility foundation. One bounds test for almost every cell of the world.</summary>
        public bool IsProtected(long x, long y)
        {
            if (protectedCount == 0 || x < protMinX || x > protMaxX || y < protMinY || y > protMaxY)
            { return false; }
            for (int i = 0; i < protectedCount * 4; i += 4)
            {
                if (x >= protectedRects[i] && x <= protectedRects[i + 2] && y >= protectedRects[i + 1] && y <= protectedRects[i + 3])
                { return true; }
            }
            return false;
        }

        /// <summary>True if any protected cell lies inside the rect of cells (inclusive).</summary>
        public bool TouchesProtected(long x0, long y0, long x1, long y1)
        {
            if (protectedCount == 0 || x1 < protMinX || x0 > protMaxX || y1 < protMinY || y0 > protMaxY)
            { return false; }
            for (int i = 0; i < protectedCount * 4; i += 4)
            {
                if (x1 >= protectedRects[i] && x0 <= protectedRects[i + 2] && y1 >= protectedRects[i + 1] && y0 <= protectedRects[i + 3])
                { return true; }
            }
            return false;
        }

        /// <summary>
        /// Clean-up after a strike on cells [minX..maxX] x [minY..maxY]: within SweepMarginCells of it, removes
        ///  - thin leftovers: runs of solid cells at most SweepThinCells long with air at both ends (in a row or a column),
        ///  - loose pieces: ground no longer attached to anything (a piece that reaches the edge of the window counts as
        ///    attached, so only pieces smaller than the window can go).
        /// Cells the striker may not mine stay (same rule as the strike). Removed cells go into the backpack; what does not
        /// fit stays in the ground. Without a backpack (lift excavation) they vanish.
        /// Returns the number of cells removed.
        /// </summary>
        public int Sweep(long minX, long minY, long maxX, long maxY, int power, Backpack backpack)
        {
            return Sweep(minX, minY, maxX, maxY, MineGate.Player(power), backpack);
        }

        public int Sweep(long minX, long minY, long maxX, long maxY, MineGate gate, Backpack backpack, bool committed = false,
            bool directPickaxe = false, StrikeResult payout = null, byte preserveMelt = WorldConstants.Air)
        {
            int thin = SweepThinCells;
            if (thin <= 0)
            { return 0; }
            // A small strike leaves small leftovers: the window grows with the strike, up to SweepMarginCells
            // (a 1-cell pickaxe reads 17 x 17 cells, not 33 x 33; with a thousand workers that is most of the cost).
            long size = Math.Max(maxX - minX, maxY - minY) + 1;
            int margin = (int)Math.Max(thin + 2, Math.Min(SweepMarginCells, size + 7));
            long x0 = minX - margin;
            long y0 = minY - margin;
            long wl = maxX - minX + 1 + 2L * margin;
            long hl = maxY - minY + 1 + 2L * margin;
            if (wl * hl > SweepMaxWindowCells)
            { return 0; }
            int w = (int)wl;
            int h = (int)hl;
            int n = w * h;
            if (sweepState.Length < n)
            {
                sweepState = new byte[n];
                sweepStack = new int[n];
            }
            byte[] st = sweepState;
            // 0 = air, 1 = solid, 2 = solid to remove, 3 = solid that stays (visited).
            bool anySolid = false;
            bool anyAir = false;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    bool s = terrain.IsSolid(x0 + x, y0 + y);
                    st[row + x] = s ? (byte)1 : (byte)0;
                    anySolid |= s;
                    anyAir |= !s;
                }
            }
            if (!anySolid || !anyAir)
            { return 0; }
            int marked = 0;
            // Thin runs along rows: a run must start and end inside the window (air on both sides).
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                int x = 0;
                while (x < w)
                {
                    if (st[row + x] == 0)
                    {
                        x++;
                        continue;
                    }
                    int start = x;
                    while (x < w && st[row + x] != 0)
                    {
                        x++;
                    }
                    if (start > 0 && x < w && x - start <= thin)
                    {
                        for (int i = start; i < x; i++)
                        {
                            if (st[row + i] == 1)
                            {
                                st[row + i] = 2;
                                marked++;
                            }
                        }
                    }
                }
            }
            // Thin runs along columns (cells already marked still count as solid here: both tests see the same terrain).
            for (int x = 0; x < w; x++)
            {
                int y = 0;
                while (y < h)
                {
                    if (st[y * w + x] == 0)
                    {
                        y++;
                        continue;
                    }
                    int start = y;
                    while (y < h && st[y * w + x] != 0)
                    {
                        y++;
                    }
                    if (start > 0 && y < h && y - start <= thin)
                    {
                        for (int i = start; i < y; i++)
                        {
                            if (st[i * w + x] == 1)
                            {
                                st[i * w + x] = 2;
                                marked++;
                            }
                        }
                    }
                }
            }
            // Loose pieces: connected solid cells (4-neighbours, without the thin cells) that do not reach the window edge.
            int[] stack = sweepStack;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int seed = y * w + x;
                    if (st[seed] != 1)
                    { continue; }
                    sweepComponent.Clear();
                    bool attached = false;
                    int top = 0;
                    stack[top++] = seed;
                    st[seed] = 3;
                    while (top > 0)
                    {
                        int i = stack[--top];
                        sweepComponent.Add(i);
                        int ix = i % w;
                        int iy = i / w;
                        if (ix == 0 || iy == 0 || ix == w - 1 || iy == h - 1)
                        {
                            attached = true;
                        }
                        if (ix > 0 && st[i - 1] == 1)
                        {
                            st[i - 1] = 3;
                            stack[top++] = i - 1;
                        }
                        if (ix < w - 1 && st[i + 1] == 1)
                        {
                            st[i + 1] = 3;
                            stack[top++] = i + 1;
                        }
                        if (iy > 0 && st[i - w] == 1)
                        {
                            st[i - w] = 3;
                            stack[top++] = i - w;
                        }
                        if (iy < h - 1 && st[i + w] == 1)
                        {
                            st[i + w] = 3;
                            stack[top++] = i + w;
                        }
                    }
                    if (!attached)
                    {
                        for (int k = 0; k < sweepComponent.Count; k++)
                        {
                            st[sweepComponent[k]] = 2;
                            marked++;
                        }
                    }
                }
            }
            if (marked == 0)
            { return 0; }
            int removed = 0;
            var probe = new RelicProbe(backpack == null && payout == null ? null : Relics, directPickaxe && gate.IsPlayer, x0, y0, x0 + w - 1, y0 + h - 1);
            var openings = directPickaxe && gate.IsPlayer ? Passages?.Begin(x0, y0, x0 + w - 1, y0 + h - 1) : null;
            terrain.BeginBatch();
            try
            {
                for (int y = 0; y < h; y++)
                {
                    int row = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        if (st[row + x] != 2)
                        { continue; }
                        long cx = x0 + x;
                        long cy = y0 + y;
                        byte mat = terrain.GetMaterial(cx, cy);
                        if (mat == WorldConstants.Air)
                        { continue; }
                        MaterialDef def = materials.Get(mat);
                        if (def == null || rights.Check(gate, mat, cx, cy) != MineVerdict.Allowed)
                        { continue; }
                        if (IsProtected(cx, cy))
                        { continue; }
                        // The loose edge pass extends beyond the actual pick.
                        // A crew cut must not clean away the last cell of a seal.
                        if (preserveMelt != WorldConstants.Air &&
                            (mat == preserveMelt || terrain.GetMaterial(cx - 1, cy) == preserveMelt ||
                             terrain.GetMaterial(cx + 1, cy) == preserveMelt ||
                             terrain.GetMaterial(cx, cy - 1) == preserveMelt ||
                             terrain.GetMaterial(cx, cy + 1) == preserveMelt)) continue;
                        if (backpack != null && !committed && !backpack.CanFit(def.MassGrams))
                        {
                            // No room: it stays in the ground for the next trip rather than being lost.
                            continue;
                        }
                        if (terrain.RemoveCell(cx, cy) != mat)
                        { continue; }
                        openings?.Removed(cx, cy);
                        if (probe.Active) probe.Removed(cx, cy);
                        removed++;
                        if (backpack != null)
                        {
                            backpack.Add(mat, 1, def.MassGrams);
                        }
                        else if (payout != null)
                        {
                            payout.ByMaterial[mat]++;
                            payout.MassAdded += def.MassGrams;
                            payout.Removed++;
                        }
                        else
                        {
                            TotalCellsVanished++;
                        }
                    }
                }
            }
            finally
            {
                terrain.EndBatch();
            }
            TotalCellsSwept += removed;
            openings?.Finish();
            return removed;
        }

        public bool NeedsJob(MiningShape shape)
        {
            return shape.ApproxCellCount > SynchronousCellLimit;
        }

        /// <summary>
        /// A strike too big for the bag's room shrinks, about its centre, to what the bag can take of the ground it hits.
        /// The large strike works chunk by chunk and row by row: cut short by a full bag it would leave a straight-edged
        /// part of the hole. The smaller one runs nearest-first, so whatever it takes is a round hole round the target.
        /// </summary>
        public MiningShape FitToRoom(MiningShape shape, Backpack backpack)
        {
            if (rights.FloorCellY != long.MinValue || backpack == null || shape.Type == MiningShapeType.Line || !NeedsJob(shape))
            { return shape; }
            MaterialDef hit = materials.Get(terrain.GetMaterial(shape.CenterX, shape.CenterY));
            long mass = hit != null && hit.MassGrams > 0 ? hit.MassGrams : materials.LightestMassGrams;
            long fit = backpack.FreeGrams / Math.Max(1L, mass);
            if (fit >= shape.ApproxCellCount)
            { return shape; }
            long cells = Math.Min(fit, SynchronousCellLimit);
            int size;
            switch (shape.Type)
            {
                case MiningShapeType.Circle:
                    size = (int)Math.Sqrt(cells / Math.PI);
                    break;
                case MiningShapeType.Blob:
                    size = (int)Math.Sqrt(cells * 4.0 / Math.PI);
                    break;
                default:
                    size = (int)Math.Sqrt(cells);
                    break;
            }
            shape.Size = Math.Max(1, Math.Min(shape.Size, size));
            return shape;
        }

        private long[] GetOffsets(MiningShape shape)
        {
            if (shape.Type == MiningShapeType.Line)
            {
                shape.CollectSortedOffsets(offsets, keys);
                return offsets.ToArray();
            }
            long cacheKey = ((long)shape.Type << 40) | ((long)shape.Size << 16) | (long)shape.Width;
            long[] cached;
            if (offsetCache.TryGetValue(cacheKey, out cached))
            { return cached; }
            MiningShape centred = shape;
            centred.CenterX = 0;
            centred.CenterY = 0;
            centred.CollectSortedOffsets(offsets, keys);
            cached = offsets.ToArray();
            offsetCache[cacheKey] = cached;
            return cached;
        }

        // In stages capacity gates an action once. A swing or throw already committed keeps its
        // reward even if a different action fills the pack before impact or between job slices.
        private bool FullReward(Backpack backpack, bool committed)
        {
            // A committed stage payout can collect into StrikeResult.ByMaterial alone.
            // Reject missing inventory before any terrain mutation in all other cases.
            if (backpack == null && (!committed || rights.FloorCellY == long.MinValue))
                throw new ArgumentNullException(nameof(backpack));
            return rights.FloorCellY != long.MinValue && (committed || !backpack.IsFull);
        }

        // Use the impact's material counts as the only destination for a
        // planned discovery. In particular a sliced job cannot transiently
        // overfill the player's bag or change movement between updates.
        private Backpack Destination(MiningShape shape, MineGate gate, Backpack bag, StrikeResult result, bool direct, bool fullReward)
        {
            if (direct && fullReward && gate.IsPlayer && IsDirectFind?.Invoke(shape, bag) == true)
            {
                result.PendingFind = true;
                return null;
            }
            return bag;
        }

        /// <summary>Synchronous strike for small/medium footprints.</summary>
        public StrikeResult Strike(MiningShape shape, int power, Backpack backpack, StrikeResult result)
        {
            return Strike(shape, MineGate.Player(power), backpack, result);
        }

        public StrikeResult Strike(MiningShape shape, MineGate gate, Backpack backpack, StrikeResult result, bool committed = false,
            bool directPickaxe = false)
        {
            result.Reset();
            TotalStrikes++;
            bool fullReward = FullReward(backpack, committed);
            backpack = Destination(shape, gate, backpack, result, directPickaxe, fullReward);
            long[] offs = GetOffsets(shape);
            shape.Bounds(out long minX, out long minY, out long maxX, out long maxY);
            var probe = new RelicProbe(Relics, directPickaxe && gate.IsPlayer, minX, minY, maxX, maxY);
            var openings = directPickaxe && gate.IsPlayer ? Passages?.Begin(minX, minY, maxX, maxY) : null;
            terrain.BeginBatch();
            try
            {
                for (int i = 0; i < offs.Length; i++)
                {
                    long x = shape.CenterX + DMath.UnpackX(offs[i]);
                    long y = shape.CenterY + DMath.UnpackY(offs[i]);
                    if (TryTakeCell(x, y, gate, backpack, result, fullReward, x == shape.CenterX && y == shape.CenterY))
                    {
                        openings?.Removed(x, y);
                        if (probe.Active) probe.Removed(x, y);
                    }
                    if (!fullReward && backpack.FreeGrams < materials.LightestMassGrams)
                    {
                        CountRemainingAsCapacityBlocked(shape, offs, i + 1, result);
                        break;
                    }
                }
            }
            finally
            {
                terrain.EndBatch();
            }
            TotalCellsMined += result.Removed;
            openings?.Finish();
            return result;
        }

        private void CountRemainingAsCapacityBlocked(MiningShape shape, long[] offs, int start, StrikeResult result)
        {
            for (int i = start; i < offs.Length; i++)
            {
                long x = shape.CenterX + DMath.UnpackX(offs[i]);
                long y = shape.CenterY + DMath.UnpackY(offs[i]);
                if (terrain.IsSolid(x, y))
                {
                    result.CapacityBlocked++;
                }
            }
        }

        private bool TryTakeCell(long x, long y, MineGate gate, Backpack backpack, StrikeResult result, bool fullReward, bool contact)
        {
            byte mat = terrain.GetMaterial(x, y);
            if (mat == WorldConstants.Air)
            { return false; }
            MaterialDef def = materials.Get(mat);
            // Checked the moment the cell would go: whatever changed since the target was chosen, nothing ineligible leaves.
            MineVerdict v = rights.Check(gate, mat, x, y);
            if (v == MineVerdict.LevelBlocked)
            {
                result.LevelBlocked++;
                return false;
            }
            if (v != MineVerdict.Allowed || IsProtected(x, y))
            {
                result.HardBlocked++;
                return false;
            }
            if (!fullReward && !backpack.CanFit(def.MassGrams))
            {
                result.CapacityBlocked++;
                return false;
            }
            byte removed = terrain.RemoveCell(x, y);
            if (removed != mat)
            { return false; }
            if (contact) result.ImpactMaterial = mat;
            backpack?.Add(mat, 1, def.MassGrams);
            result.Removed++;
            result.MassAdded += def.MassGrams;
            result.ByMaterial[mat]++;
            if (y < result.MinCellY)
            {
                result.MinCellY = y;
            }
            if (result.BestMaterial == 0 || def.SellCents > materials.Get(result.BestMaterial).SellCents)
            {
                result.BestMaterial = mat;
            }
            return true;
        }

        // ------------------------------------------------------------------ large jobs

        public MiningJob BeginJob(MiningShape shape, int power, Backpack backpack, StrikeResult result)
        {
            return BeginJob(shape, MineGate.Player(power), backpack, result);
        }

        public MiningJob BeginJob(MiningShape shape, MineGate gate, Backpack backpack, StrikeResult result, bool committed = false,
            bool directPickaxe = false)
        {
            result.Reset();
            TotalStrikes++;
            MiningJob job = new MiningJob();
            job.Shape = shape;
            job.Gate = gate;
            job.DirectPick = directPickaxe && gate.IsPlayer;
            job.FullReward = FullReward(backpack, committed);
            job.Backpack = Destination(shape, gate, backpack, result, directPickaxe, job.FullReward);
            job.Result = result;
            long minX;
            long minY;
            long maxX;
            long maxY;
            shape.Bounds(out minX, out minY, out maxX, out maxY);
            job.RelicProbe = new RelicProbe(Relics, directPickaxe && gate.IsPlayer, minX, minY, maxX, maxY);
            int cx0 = (int)(minX >> WorldConstants.ChunkShift);
            int cx1 = (int)(maxX >> WorldConstants.ChunkShift);
            int cy0 = (int)(minY >> WorldConstants.ChunkShift);
            int cy1 = (int)(maxY >> WorldConstants.ChunkShift);
            List<double> dist = new List<double>();
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    ChunkCoord c = new ChunkCoord(cx, cy);
                    if (c.OriginCellY >= 0)
                    { continue; }
                    double mx = c.OriginCellX + WorldConstants.ChunkSize * 0.5 - shape.CenterX;
                    double my = c.OriginCellY + WorldConstants.ChunkSize * 0.5 - shape.CenterY;
                    job.Chunks.Add(c);
                    dist.Add(mx * mx + my * my);
                }
            }
            ChunkCoord[] arr = job.Chunks.ToArray();
            Array.Sort(dist.ToArray(), arr);
            job.Chunks.Clear();
            job.Chunks.AddRange(arr);
            job.CursorY = long.MinValue;
            return job;
        }

        private bool ChunkFullyInside(MiningShape shape, ChunkCoord c)
        {
            long x0 = c.OriginCellX;
            long y0 = c.OriginCellY;
            long x1 = x0 + WorldConstants.ChunkMask;
            long y1 = y0 + WorldConstants.ChunkMask;
            return shape.Contains(x0, y0) && shape.Contains(x1, y0) && shape.Contains(x0, y1) && shape.Contains(x1, y1);
        }

        /// <summary>Processes up to cellBudget cells. Returns true when the job is finished.</summary>
        public bool StepJob(MiningJob job, int cellBudget)
        {
            if (job.Done)
            { return true; }
            long minX;
            long minY;
            long maxX;
            long maxY;
            job.Shape.Bounds(out minX, out minY, out maxX, out maxY);
            int budget = cellBudget;
            // Independent slices: never include another agent's edits between steps.
            var openings = job.DirectPick ? Passages?.Begin(minX, minY, maxX, maxY) : null;
            terrain.BeginBatch();
            try
            {
                while (budget > 0 && job.ChunkIndex < job.Chunks.Count)
                {
                    if (!job.FullReward && job.Backpack.FreeGrams < materials.LightestMassGrams)
                    {
                        job.ChunkIndex = job.Chunks.Count;
                        break;
                    }
                    ChunkCoord c = job.Chunks[job.ChunkIndex];
                    TerrainChunk ch = terrain.EnsureLoaded(c);
                    if (ch.AllAir)
                    {
                        job.ChunkIndex++;
                        job.CursorY = long.MinValue;
                        continue;
                    }
                    if (job.CursorY == long.MinValue && ChunkFullyInside(job.Shape, c) && TryTakeWholeChunk(ch, job, openings))
                    {
                        budget -= 512;
                        job.ChunkIndex++;
                        continue;
                    }
                    long sx0 = Math.Max(minX, c.OriginCellX);
                    long sx1 = Math.Min(maxX, c.OriginCellX + WorldConstants.ChunkMask);
                    long sy0 = Math.Max(minY, c.OriginCellY);
                    long sy1 = Math.Min(Math.Min(maxY, c.OriginCellY + WorldConstants.ChunkMask), -1);
                    if (job.CursorY == long.MinValue)
                    {
                        job.CursorY = sy0;
                    }
                    while (job.CursorY <= sy1 && budget > 0)
                    {
                        long y = job.CursorY;
                        for (long x = sx0; x <= sx1; x++)
                        {
                            if (job.Shape.Contains(x, y))
                            {
                                if (TryTakeCell(x, y, job.Gate, job.Backpack, job.Result, job.FullReward,
                                    x == job.Shape.CenterX && y == job.Shape.CenterY))
                                {
                                    openings?.Removed(x, y);
                                    if (job.RelicProbe.Active) job.RelicProbe.Removed(x, y);
                                }
                            }
                        }
                        budget -= (int)(sx1 - sx0 + 1);
                        job.CellsVisited += sx1 - sx0 + 1;
                        job.CursorY++;
                    }
                    if (job.CursorY > sy1)
                    {
                        job.ChunkIndex++;
                        job.CursorY = long.MinValue;
                    }
                }
            }
            finally
            {
                terrain.EndBatch();
            }
            openings?.Finish();
            if (job.ChunkIndex >= job.Chunks.Count)
            {
                job.Done = true;
                TotalCellsMined += job.Result.Removed;
            }
            return job.Done;
        }

        /// <summary>Histogram fast path: a chunk fully inside the footprint is removed at once if everything fits.</summary>
        private bool TryTakeWholeChunk(TerrainChunk ch, MiningJob job, GameWorld.PassageProbe openings)
        {
            MineGate g = job.Gate;
            if (!g.IsPlayer && g.Tier < rights.MaxStratumTier)
            {
                // The stratum tier varies inside the chunk: a worker below the top stratum tier takes cells one by one.
                return false;
            }
            long mass = 0;
            if (TouchesProtected(ch.Coord.OriginCellX, ch.Coord.OriginCellY, ch.Coord.OriginCellX + WorldConstants.ChunkMask, ch.Coord.OriginCellY + WorldConstants.ChunkMask))
            {
                // A foundation inside: no whole-chunk shortcut, the cells are taken one by one.
                return false;
            }
            for (int m = 1; m < ch.Histogram.Length; m++)
            {
                int count = ch.Histogram[m];
                if (count == 0)
                { continue; }
                MaterialDef def = materials.Get((byte)m);
                // Player gates and top-tier workers: the verdict does not depend on the position.
                if (rights.Check(g, (byte)m, ch.Coord.OriginCellX, ch.Coord.OriginCellY) != MineVerdict.Allowed)
                { return false; }
                mass += count * def.MassGrams;
            }
            if (!job.FullReward && !job.Backpack.CanFit(mass))
            { return false; }
            for (int m = 1; m < ch.Histogram.Length; m++)
            {
                int count = ch.Histogram[m];
                if (count == 0)
                { continue; }
                MaterialDef def = materials.Get((byte)m);
                job.Backpack?.Add((byte)m, count, def.MassGrams);
                job.Result.ByMaterial[m] += count;
                job.Result.Removed += count;
                job.Result.MassAdded += count * def.MassGrams;
                if (job.Result.BestMaterial == 0 || def.SellCents > materials.Get(job.Result.BestMaterial).SellCents)
                {
                    job.Result.BestMaterial = (byte)m;
                }
            }
            if (ch.Coord.OriginCellY < job.Result.MinCellY)
            {
                job.Result.MinCellY = ch.Coord.OriginCellY;
            }
            // This entire chunk is committed. Inspect only non-air cells in the ordinary job's row order
            // before ClearChunk returns the buffer to the pool.
            if (job.RelicProbe.Active)
            {
                for (int i = 0; i < WorldConstants.ChunkCellCount && job.RelicProbe.Active; ++i)
                {
                    if (ch.Cells[i] == WorldConstants.Air) continue;
                    job.RelicProbe.Removed(ch.Coord.OriginCellX + (i & WorldConstants.ChunkMask),
                        ch.Coord.OriginCellY + (i >> WorldConstants.ChunkShift));
                }
            }
            if (openings != null)
                for (int i = 0; i < WorldConstants.ChunkCellCount; i++)
                    if (ch.Cells[i] != WorldConstants.Air)
                        openings.Removed(ch.Coord.OriginCellX + (i & WorldConstants.ChunkMask),
                            ch.Coord.OriginCellY + (i >> WorldConstants.ChunkShift));
            if (ch.Coord.Equals(ChunkCoord.FromCell(job.Shape.CenterX, job.Shape.CenterY)))
                job.Result.ImpactMaterial = terrain.GetMaterial(job.Shape.CenterX, job.Shape.CenterY);
            terrain.ClearChunk(ch);
            return true;
        }
    }
}
