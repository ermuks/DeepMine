using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DeepMine
{
    [Flags]
    public enum NavFlags : byte
    {
        None = 0,
        Fit = 1,
        Support = 2,
        Floor = 4,
        /// <summary>Held only by the back wall of dug space: no solid cell touches the box ring and no bar is under the feet.</summary>
        Wall = 8
    }

    /// <summary>
    /// Coarse navigation grid (1 nav cell = 10 x 10 terrain cells = 10 cm). A nav cell is open only if all its 100 terrain
    /// cells are air, so a body that fits on the nav grid never overlaps solid terrain (conservative clearance).
    /// Derived per-node layers for the upright agent box (W x H nav cells, node = box bottom-left):
    ///   Fit     - the whole box is open
    ///   Floor   - solid directly under the box
    ///   Support - any solid cell touching the box ring (floor, wall or ceiling) -> the agent can hold this position
    /// Layers are computed with 32-bit row masks per 32x32 chunk and rebuilt lazily only where terrain changed.
    /// </summary>
    public sealed class NavGrid
    {
        private const int S = WorldConstants.NavChunkSize;
        private const int Shift = WorldConstants.NavChunkShift;
        private const int Mask = WorldConstants.NavChunkMask;

        private sealed class NavChunk
        {
            public int Cx;
            public int Cy;
            public readonly uint[] Open = new uint[S];
            public readonly uint[] DirtyOpen = new uint[S];
            public bool HasDirtyOpen;
            public readonly uint[] Fit = new uint[S];
            public readonly uint[] Support = new uint[S];
            public readonly uint[] Floor = new uint[S];
            public readonly uint[] Wall = new uint[S];
            public uint ClearColumns;
            public readonly uint[] WallInterior = new uint[S];
            public bool DerivedValid;
            public int LastUsed;
            public int FrameCells;
        }

        private readonly TerrainStore terrain;
        public readonly int W;
        public readonly int H;
        private readonly Dictionary<long, NavChunk> chunks = new Dictionary<long, NavChunk>();
        private readonly List<NavChunk> pending = new List<NavChunk>();
        private readonly ulong[] winBlocked;
        private readonly ulong[] blockedWidth;
        private NavChunk last;
        private long lastKey = long.MinValue;
        private readonly NavChunk[] slotChunk = new NavChunk[4];
        private readonly long[] slotKey = { long.MinValue, long.MinValue, long.MinValue, long.MinValue };

        /// <summary>Raised when derived node flags may have changed in this nav-cell rectangle (inclusive).</summary>
        public event System.Action<int, int, int, int> DerivedChanged;
        /// <summary>Jump edge rules (WP5). Null = the graph has ground moves only (bare grids in tests and tools).</summary>
        public JumpEdgeRules Jumps;

        public int Version;
        public long DerivedRebuilds;

        /// <summary>Clock set by the owner (GameWorld: tenths of a second of sim time); chunks remember when they were last read.</summary>
        public int Epoch;
        /// <summary>Above this many chunks, the least recently read ones older than ChunkMinAge are evicted (rebuilt from terrain on demand).</summary>
        public int ChunkSoftCap = 32768;
        public int ChunkMinAge = 300;
        public long ChunksEvicted;
        public int FallRunCap = 65536;
        private readonly List<long> sweepKeys = new List<long>();
        private int sweepPos;
        private bool sweeping;
        private bool sweepPassActive;
        private int sweepPassEvicted;
        private long sweepCutoff;
        private int sweepCooldownUntil = int.MinValue;
        private long[] ageScratch = new long[0];
        /// <summary>Chunks dropped by eviction (until rebuilt). Only these can have dependents that never got their edits.</summary>
        private readonly HashSet<long> evictedKeys = new HashSet<long>();
        /// <summary>
        /// Terrain edits inside chunks that do not exist (never built, or evicted). Nobody holds their open bits, but derived
        /// flags of neighbouring chunks, planner clusters and fall runs may have read them, so Refresh invalidates the area
        /// exactly as for a present chunk. This is what makes evicting a chunk safe.
        /// </summary>
        private readonly List<int> absentRects = new List<int>();
        /// <summary>Rows read by FindLanding (work estimate for budgets) and scans answered from the fall-run cache.</summary>
        public long LandingRowsScanned;
        public long LandingCacheHits;

        /// <summary>
        /// Per column, the last open fall run seen: rows Lo..Hi fit with no support, and a fall through them stops at row
        /// Stop with landing Land. Consecutive cells of a shaft share it, so a deep shaft is scanned once, not once per row.
        /// Dropped as soon as derived flags change in that column (InvalidateDerived) or the grid is cleared.
        /// </summary>
        private struct FallRun
        {
            public int Lo;
            public int Hi;
            public int Stop;
            public int Land;
        }

        /// <summary>Land value of a run whose scan ran out of rows: Lo..Hi are open, nothing below Lo is known.</summary>
        private const int NoLanding = int.MinValue;

        private readonly Dictionary<int, FallRun> fallRuns = new Dictionary<int, FallRun>();
        // A shaft is probed repeatedly by consecutive local searches. Keep a
        // direct lookup for hot columns, with fallRuns authoritative on conflicts.
        private struct Column
        {
            public int X;
            public bool Valid;
            public FallRun Run;
        }
        private readonly Column[] columns = new Column[1024];

        private void ClearRuns()
        {
            fallRuns.Clear();
            Array.Clear(columns, 0, columns.Length);
        }

        private void StoreRun(int x, FallRun run)
        {
            fallRuns[x] = run;
            columns[x & (columns.Length - 1)] = new Column { X = x, Valid = true, Run = run };
        }

        private readonly List<int> fallRunScratch = new List<int>();
        public long OpenCellChanges;

        public NavGrid(TerrainStore terrain, int agentWidthNav, int agentHeightNav)
        {
            if (agentWidthNav < 1 || agentWidthNav > 24 || agentHeightNav < 1 || agentHeightNav > 64)
            {
                throw new ArgumentException("Agent size out of supported range.");
            }
            this.terrain = terrain;
            W = agentWidthNav;
            H = agentHeightNav;
            int rows = S + H + 2;
            winBlocked = new ulong[rows];
            blockedWidth = new ulong[rows];
            winHold = new ulong[rows];
            winFrame = new ulong[rows];
            terrain.CellsChanged += OnCellsChanged;
        }

        public int ChunkCount
        {
            get { return chunks.Count; }
        }

        // ------------------------------------------------------------------ holds (footpaths and ladders on the back wall)

        /// <summary>
        /// Hold cells: open nav cells with something fixed to the back wall. A body passes through them (they never close a
        /// cell). A node is held (stood on and hung from) when the cell at the middle of its feet row is a hold cell, so a
        /// line of hold cells is a path one node wide and not a band as wide as the body. Kept apart from the chunks,
        /// which are dropped and rebuilt from the terrain: the holds are not in the terrain.
        /// </summary>
        private readonly Dictionary<long, uint[]> holds = new Dictionary<long, uint[]>();
        private readonly ulong[] winHold;
        /// <summary>Open cells of the frame (all dug space below the surface) per window row: the body holds on anywhere.</summary>
        private readonly ulong[] winFrame;

        /// <summary>
        /// How many hold cells there are. A search limit counts nodes, and a mine of tunnels has few per metre; a painted
        /// frame is open in every direction, so the same limit ran out a few metres from the worker (759 of 998 job searches
        /// failed on a save with 18,791 cells). Searches add SearchAllowance to their limit.
        /// </summary>
        public int HoldCount;

        public int SearchAllowance
        {
            get { return HoldCount * 2 + (OpenIsFrame ? Math.Min(frameCells * 2, FrameAllowanceCap) : 0); }
        }

        /// <summary>
        /// Every open cell below the surface carries the climbing frame (the game's rule: dug space is climbed anywhere).
        /// Every node there is held (climbed up, down and sideways along the back wall: NavFlags.Wall when nothing else
        /// holds it); the bars on the lattice lines (every 8th column and row, 80 cm) are only the drawn frame (IsHoldCell).
        /// Nothing is stored: the node flags read them off the open bits. Off for bare grids in tests and tools.
        /// </summary>
        public bool OpenIsFrame;
        /// <summary>Open lattice cells below the surface in the chunks held now (search limits grow with them, up to the cap).</summary>
        private int frameCells;
        private const int FrameAllowanceCap = 20000;
        private const uint FrameColumnBits = 0x01010101u;

        public int FrameCellCount
        {
            get { return frameCells; }
        }

        private static uint FrameRowMask(int ny)
        {
            if (ny >= 0)
            { return 0u; }
            return (ny & HoldLineMask) == 0 ? 0xFFFFFFFFu : FrameColumnBits;
        }

        private static int BitCount(uint v)
        {
            v = v - ((v >> 1) & 0x55555555u);
            v = (v & 0x33333333u) + ((v >> 2) & 0x33333333u);
            return (int)((((v + (v >> 4)) & 0x0F0F0F0Fu) * 0x01010101u) >> 24);
        }

        /// <summary>Crossbar rows of the climbing frame: every 8th row of nav cells (80 cm). GameWorld puts holds on these rows and on every 8th column.</summary>
        public const int HoldLineMask = 7;

        public bool HasHolds
        {
            get { return OpenIsFrame || holds.Count > 0; }
        }

        public bool IsHoldCell(int nx, int ny)
        {
            if (OpenIsFrame && ny < 0 && ((nx & HoldLineMask) == 0 || (ny & HoldLineMask) == 0) && IsOpenCell(nx, ny))
            { return true; }
            uint[] rows;
            return holds.TryGetValue(DMath.PackXY(nx >> Shift, ny >> Shift), out rows) && ((rows[ny & Mask] >> (nx & Mask)) & 1u) != 0;
        }

        /// <summary>Sets or clears the hold cells of a rect of nav cells (inclusive); the node flags around it are worked out again.</summary>
        public void SetHoldRect(int nx0, int ny0, int nx1, int ny1, bool on)
        {
            for (int ny = ny0; ny <= ny1; ny++)
            {
                for (int nx = nx0; nx <= nx1; nx++)
                {
                    long key = DMath.PackXY(nx >> Shift, ny >> Shift);
                    uint[] rows;
                    if (!holds.TryGetValue(key, out rows))
                    {
                        if (!on)
                        { continue; }
                        rows = new uint[S];
                        holds[key] = rows;
                    }
                    uint bit = 1u << (nx & Mask);
                    bool was = (rows[ny & Mask] & bit) != 0;
                    if (on)
                    {
                        rows[ny & Mask] |= bit;
                    }
                    else
                    {
                        rows[ny & Mask] &= ~bit;
                    }
                    if (was != on)
                    {
                        HoldCount += on ? 1 : -1;
                    }
                }
            }
            InvalidateDerived(nx0 - W - 1, ny0 - H - 1, nx1 + 1, ny1 + 1);
            Version++;
        }

        /// <summary>One cell, without working the node flags out again: call CommitHolds for the rect afterwards.</summary>
        public void SetHoldCell(int nx, int ny, bool on)
        {
            long key = DMath.PackXY(nx >> Shift, ny >> Shift);
            uint[] rows;
            if (!holds.TryGetValue(key, out rows))
            {
                if (!on)
                { return; }
                rows = new uint[S];
                holds[key] = rows;
            }
            uint bit = 1u << (nx & Mask);
            bool was = (rows[ny & Mask] & bit) != 0;
            if (was == on)
            { return; }
            if (on)
            {
                rows[ny & Mask] |= bit;
            }
            else
            {
                rows[ny & Mask] &= ~bit;
            }
            HoldCount += on ? 1 : -1;
            holdsTouched = true;
        }

        private bool holdsTouched;

        /// <summary>After SetHoldCell calls inside the rect: the node flags around it are worked out again (if anything changed).</summary>
        public void CommitHolds(int nx0, int ny0, int nx1, int ny1)
        {
            if (!holdsTouched)
            { return; }
            holdsTouched = false;
            InvalidateDerived(nx0 - W - 1, ny0 - H - 1, nx1 + 1, ny1 + 1);
            Version++;
        }

        public void ClearHolds()
        {
            if (holds.Count == 0)
            { return; }
            holds.Clear();
            HoldCount = 0;
            foreach (KeyValuePair<long, NavChunk> kv in chunks)
            {
                kv.Value.DerivedValid = false;
            }
            ClearRuns();
            Version++;
        }

        public void Clear()
        {
            chunks.Clear();
            frameCells = 0;
            pending.Clear();
            absentRects.Clear();
            ClearRuns();
            sweepKeys.Clear();
            sweepPos = 0;
            sweeping = false;
            sweepPassActive = false;
            evictedKeys.Clear();
            ForgetChunkRefs();
            Version++;
        }

        private void ForgetChunkRefs()
        {
            last = null;
            lastKey = long.MinValue;
            for (int i = 0; i < 4; i++)
            {
                slotChunk[i] = null;
                slotKey[i] = long.MinValue;
            }
        }

        private bool HasPending
        {
            get { return pending.Count > 0 || absentRects.Count > 0; }
        }

        /// <summary>
        /// Budgeted LRU eviction (call once per frame). Starts when the count exceeds ChunkSoftCap and keeps going across frames
        /// until it is down to 7/8 of the cap. Each pass takes a snapshot and an age cut-off (the k-th oldest read, never newer
        /// than ChunkMinAge), so the least recently read chunks go first. A pass that frees nothing (everything is hot) stops the
        /// sweep for a while. Returns the number of chunks evicted.
        /// </summary>
        public int EvictChunks(int budget)
        {
            if (fallRuns.Count > FallRunCap)
            {
                ClearRuns();
            }
            int target = ChunkSoftCap - ChunkSoftCap / 8;
            if (!sweeping)
            {
                if (chunks.Count <= ChunkSoftCap || Epoch < sweepCooldownUntil)
                { return 0; }
                sweeping = true;
                sweepPassActive = false;
                sweepPos = sweepKeys.Count;
            }
            if (chunks.Count <= target)
            {
                EndChunkSweep();
                return 0;
            }
            Refresh();
            if (sweepPos >= sweepKeys.Count)
            {
                if (sweepPassActive && sweepPassEvicted == 0)
                {
                    EndChunkSweep();
                    sweepCooldownUntil = Epoch + Math.Max(1, ChunkMinAge / 2);
                    return 0;
                }
                TakeChunkSnapshot(target);
            }
            int evicted = 0;
            int examined = 0;
            while (sweepPos < sweepKeys.Count && examined < budget && chunks.Count > target)
            {
                long key = sweepKeys[sweepPos++];
                examined++;
                NavChunk c;
                if (!chunks.TryGetValue(key, out c))
                { continue; }
                if (c.HasDirtyOpen || c.LastUsed > sweepCutoff)
                { continue; }
                chunks.Remove(key);
                frameCells -= c.FrameCells;
                evictedKeys.Add(key);
                evicted++;
            }
            if (evicted > 0)
            {
                ForgetChunkRefs();
                ChunksEvicted += evicted;
                sweepPassEvicted += evicted;
            }
            return evicted;
        }

        private void TakeChunkSnapshot(int target)
        {
            int n = chunks.Count;
            if (ageScratch.Length < n)
            {
                ageScratch = new long[Math.Max(n, ageScratch.Length * 2)];
            }
            sweepKeys.Clear();
            int i = 0;
            foreach (KeyValuePair<long, NavChunk> kv in chunks)
            {
                sweepKeys.Add(kv.Key);
                ageScratch[i++] = kv.Value.LastUsed;
            }
            int excess = Math.Max(1, n - target);
            long kth = DMath.SelectKth(ageScratch, n, Math.Min(n - 1, excess - 1));
            sweepCutoff = Math.Min(kth, (long)Epoch - ChunkMinAge);
            sweepPos = 0;
            sweepPassActive = true;
            sweepPassEvicted = 0;
        }

        private void EndChunkSweep()
        {
            sweeping = false;
            sweepPassActive = false;
            sweepKeys.Clear();
            sweepPos = 0;
        }

        /// <summary>Whether the nav chunk holding node (nx, ny) is in memory (diagnostics and tests).</summary>
        public bool IsChunkLoaded(int nx, int ny)
        {
            return chunks.ContainsKey(DMath.PackXY(nx >> Shift, ny >> Shift));
        }

        // ------------------------------------------------------------------ coordinates

        public static int NavOfCell(long cell)
        {
            return (int)DMath.FloorDiv(cell, WorldConstants.NavCellSize);
        }

        public static int NavOfMeters(double m)
        {
            return (int)Math.Floor(m / WorldConstants.NavCellMeters + 1e-7);
        }

        /// <summary>Foot-centre position of a node (box bottom-left).</summary>
        public WorldPoint FootOf(int nx, int ny)
        {
            return new WorldPoint((nx + W * 0.5) * WorldConstants.NavCellMeters, ny * WorldConstants.NavCellMeters);
        }

        /// <summary>Node whose foot centre is closest to the given foot position.</summary>
        public void NodeOfFoot(double footX, double footY, out int nx, out int ny)
        {
            nx = (int)Math.Round(footX / WorldConstants.NavCellMeters - W * 0.5);
            ny = (int)Math.Round(footY / WorldConstants.NavCellMeters);
        }

        // ------------------------------------------------------------------ chunk management

        private NavChunk GetChunk(int cx, int cy)
        {
            long key = DMath.PackXY(cx, cy);
            if (key == lastKey && last != null)
            {
                last.LastUsed = Epoch;
                return last;
            }
            int slot = (cx & 1) | ((cy & 1) << 1);
            NavChunk c;
            if (slotKey[slot] == key)
            {
                c = slotChunk[slot];
            }
            else if (!chunks.TryGetValue(key, out c))
            {
                c = new NavChunk();
                c.Cx = cx;
                c.Cy = cy;
                ComputeAllOpen(c);
                chunks[key] = c;
                if (evictedKeys.Count > 0)
                {
                    evictedKeys.Remove(key);
                }
            }
            slotKey[slot] = key;
            slotChunk[slot] = c;
            last = c;
            lastKey = key;
            c.LastUsed = Epoch;
            return c;
        }

        private void ComputeAllOpen(NavChunk c)
        {
            using (StartupProfiler.Measure(ProfScope.NavOpen))
            {
                ComputeAllOpenInner(c);
            }
        }

        private void ComputeAllOpenInner(NavChunk c)
        {
            long x0 = (long)c.Cx * S * WorldConstants.NavCellSize;
            long y0 = (long)c.Cy * S * WorldConstants.NavCellSize;
            int span = S * WorldConstants.NavCellSize;
            bool anyModified = false;
            int tcx0 = (int)(x0 >> WorldConstants.ChunkShift);
            int tcx1 = (int)((x0 + span - 1) >> WorldConstants.ChunkShift);
            int tcy0 = (int)(y0 >> WorldConstants.ChunkShift);
            int tcy1 = (int)((y0 + span - 1) >> WorldConstants.ChunkShift);
            for (int ty = tcy0; ty <= tcy1 && !anyModified; ty++)
            {
                for (int tx = tcx0; tx <= tcx1; tx++)
                {
                    if (terrain.IsModified(new ChunkCoord(tx, ty)))
                    {
                        anyModified = true;
                        break;
                    }
                }
            }
            if (!anyModified && terrain.Generator.RectMayHaveCave(x0, y0, x0 + span - 1, y0 + span - 1))
            {
                // Untouched ground with a cave in it: open cells come from the analytic cave test, cell by cell.
                anyModified = true;
            }
            for (int r = 0; r < S; r++)
            {
                int ny = c.Cy * S + r;
                if (!anyModified)
                {
                    c.Open[r] = ny >= 0 ? 0xFFFFFFFFu : 0u;
                    continue;
                }
                uint bits = 0;
                for (int i = 0; i < S; i++)
                {
                    int nx = c.Cx * S + i;
                    if (ComputeOpenCell(nx, ny))
                    {
                        bits |= 1u << i;
                    }
                }
                c.Open[r] = bits;
            }
            int frame = 0;
            if (c.Cy < 0)
            {
                for (int r = 0; r < S; r++)
                {
                    frame += BitCount(c.Open[r] & FrameRowMask(c.Cy * S + r));
                }
            }
            c.FrameCells = frame;
            frameCells += frame;
            c.DerivedValid = false;
        }

        private bool ComputeOpenCell(int nx, int ny)
        {
            return terrain.IsRegionAllAir((long)nx * WorldConstants.NavCellSize, (long)ny * WorldConstants.NavCellSize, WorldConstants.NavCellSize, WorldConstants.NavCellSize);
        }

        private void OnCellsChanged(long minX, long minY, long maxX, long maxY)
        {
            int nx0 = NavOfCell(minX);
            int nx1 = NavOfCell(maxX);
            int ny0 = NavOfCell(minY);
            int ny1 = NavOfCell(maxY);
            for (int cy = ny0 >> Shift; cy <= ny1 >> Shift; cy++)
            {
                for (int cx = nx0 >> Shift; cx <= nx1 >> Shift; cx++)
                {
                    // The part of the edit inside this chunk.
                    int sx0 = Math.Max(nx0, cx << Shift);
                    int sx1 = Math.Min(nx1, (cx << Shift) + S - 1);
                    int sy0 = Math.Max(ny0, cy << Shift);
                    int sy1 = Math.Min(ny1, (cy << Shift) + S - 1);
                    long key = DMath.PackXY(cx, cy);
                    NavChunk c;
                    if (!chunks.TryGetValue(key, out c))
                    {
                        // Never built: nothing derived from it exists. Evicted: neighbours, clusters and fall runs may have
                        // read it, so they are invalidated at Refresh exactly as if the chunk were present.
                        if (evictedKeys.Contains(key))
                        {
                            AddAbsentRect(sx0, sy0, sx1, sy1);
                        }
                        continue;
                    }
                    int lo = sx0 & Mask;
                    int width = sx1 - sx0 + 1;
                    uint bits = width >= 32 ? 0xFFFFFFFFu : ((1u << width) - 1u) << lo;
                    for (int ny = sy0; ny <= sy1; ny++)
                    {
                        c.DirtyOpen[ny & Mask] |= bits;
                    }
                    if (!c.HasDirtyOpen)
                    {
                        c.HasDirtyOpen = true;
                        pending.Add(c);
                    }
                }
            }
        }

        private void AddAbsentRect(int x0, int y0, int x1, int y1)
        {
            for (int i = 0; i + 3 < absentRects.Count; i += 4)
            {
                // Merge with an overlapping or touching rectangle (a worker digging one face keeps hitting the same spot).
                if (x0 <= absentRects[i + 2] + 1 && x1 >= absentRects[i] - 1 && y0 <= absentRects[i + 3] + 1 && y1 >= absentRects[i + 1] - 1)
                {
                    absentRects[i] = Math.Min(absentRects[i], x0);
                    absentRects[i + 1] = Math.Min(absentRects[i + 1], y0);
                    absentRects[i + 2] = Math.Max(absentRects[i + 2], x1);
                    absentRects[i + 3] = Math.Max(absentRects[i + 3], y1);
                    return;
                }
            }
            absentRects.Add(x0);
            absentRects.Add(y0);
            absentRects.Add(x1);
            absentRects.Add(y1);
        }

        /// <summary>Applies pending terrain changes. Cheap when nothing is pending.</summary>
        public void Refresh()
        {
            if (!HasPending)
            { return; }
            for (int p = 0; p < pending.Count; p++)
            {
                NavChunk c = pending[p];
                c.HasDirtyOpen = false;
                int minNx = int.MaxValue;
                int minNy = int.MaxValue;
                int maxNx = int.MinValue;
                int maxNy = int.MinValue;
                for (int r = 0; r < S; r++)
                {
                    uint d = c.DirtyOpen[r];
                    if (d == 0)
                    { continue; }
                    c.DirtyOpen[r] = 0;
                    int ny = c.Cy * S + r;
                    for (int i = 0; i < S; i++)
                    {
                        if (((d >> i) & 1u) == 0)
                        { continue; }
                        int nx = c.Cx * S + i;
                        bool open = ComputeOpenCell(nx, ny);
                        bool was = ((c.Open[r] >> i) & 1u) != 0;
                        if (open == was)
                        { continue; }
                        if (open)
                        {
                            c.Open[r] |= 1u << i;
                        }
                        else
                        {
                            c.Open[r] &= ~(1u << i);
                        }
                        OpenCellChanges++;
                        if (((FrameRowMask(ny) >> i) & 1u) != 0)
                        {
                            c.FrameCells += open ? 1 : -1;
                            frameCells += open ? 1 : -1;
                        }
                        if (nx < minNx)
                        {
                            minNx = nx;
                        }
                        if (nx > maxNx)
                        {
                            maxNx = nx;
                        }
                        if (ny < minNy)
                        {
                            minNy = ny;
                        }
                        if (ny > maxNy)
                        {
                            maxNy = ny;
                        }
                    }
                }
                if (minNx != int.MaxValue)
                {
                    InvalidateDerived(minNx - W - 1, minNy - H - 1, maxNx + 1, maxNy + 1);
                    Version++;
                }
            }
            pending.Clear();
            for (int i = 0; i + 3 < absentRects.Count; i += 4)
            {
                InvalidateDerived(absentRects[i] - W - 1, absentRects[i + 1] - H - 1, absentRects[i + 2] + 1, absentRects[i + 3] + 1);
                Version++;
            }
            absentRects.Clear();
        }

        private void InvalidateDerived(int nx0, int ny0, int nx1, int ny1)
        {
            int cx0 = nx0 >> Shift;
            int cx1 = nx1 >> Shift;
            int cy0 = ny0 >> Shift;
            int cy1 = ny1 >> Shift;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    NavChunk c;
                    if (chunks.TryGetValue(DMath.PackXY(cx, cy), out c))
                    {
                        c.DerivedValid = false;
                    }
                }
            }
            ForgetFallRuns(nx0, ny0, nx1, ny1);
            if (DerivedChanged != null)
            {
                DerivedChanged(nx0, ny0, nx1, ny1);
            }
        }

        // ------------------------------------------------------------------ derived layers

        // The window starts one cell left of a chunk and ends W cells past its right edge.
        // W is 1..24, so exactly three chunks contribute and the window fits in a ulong.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong WindowRow(uint left, uint center, uint right, ulong mask)
        {
            return ((left >> (S - 1)) | ((ulong)center << 1) | ((ulong)right << (S + 1))) & mask;
        }

        private static ulong RunAny(ulong v, int n)
        {
            ulong acc = v;
            for (int s = 1; s < n; s++)
            {
                acc |= v >> s;
            }
            return acc;
        }

        private void BuildDerived(NavChunk c)
        {
            using (StartupProfiler.Measure(ProfScope.NavDerived))
            {
                BuildDerivedInner(c);
            }
        }

        private void BuildDerivedInner(NavChunk c)
        {
            int x0 = c.Cx * S;
            int y0 = c.Cy * S;
            ulong mask = (1UL << (S + W + 1)) - 1UL;
            int rows = S + H + 1;
            bool stored = holds.Count > 0;
            bool frame = OpenIsFrame && y0 - 1 < 0;
            bool anyHold = stored || frame;
            int leftX = (x0 - 1) >> Shift;
            int rightX = (x0 + S) >> Shift;
            uint[] leftHold = null, centerHold = null, rightHold = null;
            for (int k = 0; k < rows;)
            {
                int ny = y0 - 1 + k;
                int cy = ny >> Shift;
                uint[] left = GetChunk(leftX, cy).Open;
                uint[] center = GetChunk(c.Cx, cy).Open;
                uint[] right = GetChunk(rightX, cy).Open;
                if (stored)
                {
                    holds.TryGetValue(DMath.PackXY(leftX, cy), out leftHold);
                    holds.TryGetValue(DMath.PackXY(c.Cx, cy), out centerHold);
                    holds.TryGetValue(DMath.PackXY(rightX, cy), out rightHold);
                }
                for (int r = ny & Mask; r < S && k < rows; r++, k++, ny++)
                {
                    ulong o = WindowRow(left[r], center[r], right[r], mask);
                    winBlocked[k] = ~o & mask;
                    blockedWidth[k] = RunAny(winBlocked[k], W);
                    ulong h = stored ? WindowRow(leftHold == null ? 0u : leftHold[r],
                        centerHold == null ? 0u : centerHold[r], rightHold == null ? 0u : rightHold[r], mask) : 0UL;
                    winHold[k] = h & o;
                    winFrame[k] = frame && ny < 0 ? o : 0UL;
                }
            }
            for (int i = 0; i < S; i++)
            {
                ulong blocked = 0;
                ulong colOr = 0;
                for (int k = 0; k < H; k++)
                {
                    blocked |= blockedWidth[i + 1 + k];
                    colOr |= winBlocked[i + 1 + k];
                }
                c.Fit[i] = (uint)((~blocked >> 1) & 0xFFFFFFFFUL);
                // Expand the W-cell test by one cell on either side for the support ring.
                ulong ring = blockedWidth[i] | blockedWidth[i + 1 + H];
                ring |= (ring >> 1) | (ring >> 2);
                ulong sides = colOr | (colOr >> (W + 1));
                if (!anyHold)
                {
                    c.Floor[i] = (uint)((blockedWidth[i] >> 1) & 0xFFFFFFFFUL);
                    c.Support[i] = (uint)((ring | sides) & 0xFFFFFFFFUL);
                    c.Wall[i] = 0u;
                    continue;
                }
                // A stored hold at the middle of the feet row is held on to; on a crossbar row it is stood on like ground as well.
                // The back wall of dug space (the frame) is climbed anywhere: it holds the body but is never stood on, and its
                // drawn bars are not holds of their own (a route has no reason to seek them out).
                ulong held = winHold[i + 1] >> (W / 2);
                ulong wall = winFrame[i + 1] >> (W / 2);
                ulong stood = ((y0 + i) & HoldLineMask) == 0 ? held : 0UL;
                c.Floor[i] = (uint)(((blockedWidth[i] | stood) >> 1) & 0xFFFFFFFFUL);
                ulong grip = ring | sides | (held >> 1);
                c.Support[i] = (uint)((grip | (wall >> 1)) & 0xFFFFFFFFUL);
                c.Wall[i] = (uint)((wall >> 1) & ~grip & 0xFFFFFFFFUL);
            }
            // A bit at x certifies the whole vertical span for a fall. The
            // back-wall links need a clear two-cell margin on all four sides.
            uint through = uint.MaxValue;
            for (int i = 0; i < S; i++)
            {
                through &= c.Fit[i] & ~c.Floor[i];
            }
            c.ClearColumns = through;
            for (int i = 2; i < S - 2; i += 2)
            {
                uint rowsOpen = uint.MaxValue;
                for (int k = i - 2; k <= i + 2; k++)
                    rowsOpen &= c.Fit[k] & c.Wall[k];
                c.WallInterior[i] = rowsOpen & (rowsOpen << 1) & (rowsOpen >> 1)
                    & (rowsOpen << 2) & (rowsOpen >> 2);
            }
            c.DerivedValid = true;
            DerivedRebuilds++;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private NavChunk GetDerived(int nx, int ny)
        {
            NavChunk c = last;
            if (c != null && c.Cx == (nx >> Shift) && c.Cy == (ny >> Shift) && c.DerivedValid && !HasPending)
            {
                c.LastUsed = Epoch;
                return c;
            }
            return ResolveDerived(nx >> Shift, ny >> Shift);
        }

        private NavChunk ResolveDerived(int cx, int cy)
        {
            Refresh();
            NavChunk c = GetChunk(cx, cy);
            if (!c.DerivedValid)
            {
                BuildDerived(c);
                last = c;
                lastKey = DMath.PackXY(c.Cx, c.Cy);
            }
            return c;
        }

        // ------------------------------------------------------------------ queries

        /// <summary>Bit i set = node (chunk x * 32 + i, row) fits and is supported. Lets scans skip invalid space in bulk.</summary>
        public uint ValidRowBits(int cx, int cy, int r)
        {
            NavChunk c = GetDerived(cx << Shift, cy << Shift);
            return c.Fit[r] & c.Support[r];
        }

        /// <summary>Bit i set = node fits but has no support: an agent there falls through.</summary>
        public uint FallRowBits(int cx, int cy, int r)
        {
            NavChunk c = GetDerived(cx << Shift, cy << Shift);
            return c.Fit[r] & ~c.Support[r];
        }

        public bool IsOpenCell(int nx, int ny)
        {
            if (HasPending)
            {
                Refresh();
            }
            return ((GetChunk(nx >> Shift, ny >> Shift).Open[ny & Mask] >> (nx & Mask)) & 1u) != 0;
        }

        public NavFlags Flags(int nx, int ny)
        {
            NavChunk c = GetDerived(nx, ny);
            int r = ny & Mask;
            int b = nx & Mask;
            return (NavFlags)(((c.Fit[r] >> b) & 1u)
                | (((c.Support[r] >> b) & 1u) << 1)
                | (((c.Floor[r] >> b) & 1u) << 2)
                | (((c.Wall[r] >> b) & 1u) << 3));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool IsWallInterior(int nx, int ny)
        {
            return (GetDerived(nx, ny).WallInterior[ny & Mask] & (1u << (nx & Mask))) != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Fits(int nx, int ny)
        {
            return (GetDerived(nx, ny).Fit[ny & Mask] & (1u << (nx & Mask))) != 0;
        }

        public bool IsValidNode(int nx, int ny)
        {
            NavChunk c = GetDerived(nx, ny);
            int r = ny & Mask;
            return (c.Fit[r] & c.Support[r] & (1u << (nx & Mask))) != 0;
        }

        /// <summary>The body fits here and stands on ground (not on a bar of the frame): solid under its feet row.</summary>
        public bool HasGround(int nx, int ny)
        {
            if (!Fits(nx, ny))
            { return false; }
            for (int i = 0; i < W; i++)
            {
                if (!IsOpenCell(nx + i, ny - 1))
                { return true; }
            }
            return false;
        }

        public bool HasFloor(int nx, int ny)
        {
            NavChunk c = GetDerived(nx, ny);
            int r = ny & Mask;
            return (c.Fit[r] & c.Floor[r] & (1u << (nx & Mask))) != 0;
        }

        // A swept body must fit everywhere in the room, with only the climbable
        // back wall for support. Include the left probe column and the row below
        // the room so no side drop can land inside it. The rightmost origin is
        // x=30, so the corresponding right probe is still inside this chunk.
        internal bool IsOpenWallRoom(int cx, int cy)
        {
            if (!OpenIsFrame || cy >= 0) return false;
            int x = cx << Shift, y = cy << Shift;
            NavChunk room = GetDerived(x, y);
            for (int r = 0; r < S; r++)
            {
                if ((room.Fit[r] & room.Wall[r]) != uint.MaxValue) return false;
            }
            NavChunk left = GetDerived(x - 1, y);
            uint side = 1u << Mask;
            for (int r = 0; r < S; r++)
            {
                if ((left.Fit[r] & left.Wall[r] & side) == 0) return false;
            }
            NavChunk below = GetDerived(x, y - 1);
            if ((below.Fit[Mask] & below.Wall[Mask]) != uint.MaxValue) return false;
            NavChunk corner = GetDerived(x - 1, y - 1);
            return (corner.Fit[Mask] & corner.Wall[Mask] & side) != 0;
        }

        // The scheduler charges terrain scans to later searches. When every
        // column already covers the complete local drop, these probes would
        // all return on their first row without changing a run.
        internal bool TryCountCachedDrops(int x, int y, int count)
        {
            if (HasPending) return false;
            for (int nx = x - 1; nx < x + S; nx++)
            {
                ref Column slot = ref columns[nx & (columns.Length - 1)];
                if (!slot.Valid || slot.X != nx || slot.Run.Lo > y - 1 || slot.Run.Hi < y + S - 3)
                    return false;
            }
            LandingRowsScanned += count;
            LandingCacheHits += count;
            return true;
        }

        /// <summary>Where an agent starting to fall from (nx,ny) comes to rest (first supported row). False if it never lands.</summary>
        public bool FindLanding(int nx, int ny, int maxDrop, out int landY)
        {
            // Pending terrain edits must reach the cache (ForgetFallRuns) before it is read.
            if (HasPending)
            {
                Refresh();
            }
            FallRun run;
            ref Column columnRun = ref columns[nx & (columns.Length - 1)];
            bool cached = columnRun.Valid && columnRun.X == nx;
            if (cached)
            {
                run = columnRun.Run;
            }
            else if (fallRuns.TryGetValue(nx, out run))
            {
                columnRun = new Column { X = nx, Valid = true, Run = run };
                cached = true;
            }
            int keepHi = ny - 1;
            landY = ny;
            NavChunk scan = null;
            uint column = 1u << (nx & Mask);
            for (int d = 1; d <= maxDrop; d++)
            {
                int row = ny - d;
                if (cached && row <= run.Hi && row >= run.Lo)
                {
                    // Rows from here down to Lo are known to be open.
                    LandingCacheHits++;
                    LandingRowsScanned += d;
                    if (run.Land != NoLanding)
                    {
                        // ...so this fall ends where the cached one did.
                        if (ny - run.Stop > maxDrop)
                        { return false; }
                        landY = run.Land;
                        if (ny - 1 > run.Hi)
                        {
                            run.Hi = ny - 1;
                            StoreRun(nx, run);
                        }
                        return true;
                    }
                    if (ny - run.Lo >= maxDrop)
                    {
                        // Every row this scan may read is open: no landing (a shaft deeper than maxDrop).
                        if (ny - 1 > run.Hi)
                        {
                            run.Hi = ny - 1;
                            StoreRun(nx, run);
                        }
                        return false;
                    }
                    // Nothing known below Lo: continue the scan from there and remember the merged run.
                    keepHi = Math.Max(run.Hi, ny - 1);
                    cached = false;
                    d = ny - run.Lo;
                    continue;
                }
                // Only the column's fit and floor bits affect landing. A cache jump can skip chunks.
                if (scan == null || scan.Cy != (row >> Shift))
                {
                    scan = GetDerived(nx, row);
                }
                int r = row & Mask;
                if ((scan.ClearColumns & column) != 0)
                {
                    // Jump to the next chunk or the first cached row, whichever
                    // comes first. Keep the same logical scan cost and run history.
                    int skip = r;
                    if (cached && run.Hi < row) skip = Math.Min(skip, row - run.Hi - 1);
                    d += skip;
                    continue;
                }
                if ((scan.Fit[r] & column) == 0)
                {
                    landY = row + 1;
                    RememberFallRun(nx, row + 1, keepHi, row, landY);
                    LandingRowsScanned += d;
                    return true;
                }
                // A fall ends on a floor: it does not catch on the back wall or a side wall on the way down.
                if ((scan.Floor[r] & column) != 0)
                {
                    landY = row;
                    RememberFallRun(nx, row + 1, keepHi, row, landY);
                    LandingRowsScanned += d;
                    return true;
                }
            }
            RememberFallRun(nx, ny - maxDrop, keepHi, ny - maxDrop - 1, NoLanding);
            LandingRowsScanned += maxDrop;
            return false;
        }

        private void RememberFallRun(int nx, int lo, int hi, int stop, int land)
        {
            if (hi < lo)
            { return; }
            StoreRun(nx, new FallRun { Lo = lo, Hi = hi, Stop = stop, Land = land });
        }

        /// <summary>A landing depends only on flags of its own column between the landing and the start: drop runs touching the rect.</summary>
        private void ForgetFallRuns(int nx0, int ny0, int nx1, int ny1)
        {
            if (fallRuns.Count == 0)
            { return; }
            fallRunScratch.Clear();
            if (nx1 - nx0 + 1 > fallRuns.Count)
            {
                foreach (KeyValuePair<int, FallRun> kv in fallRuns)
                {
                    if (kv.Key >= nx0 && kv.Key <= nx1 && kv.Value.Stop <= ny1 && kv.Value.Hi >= ny0)
                    {
                        fallRunScratch.Add(kv.Key);
                    }
                }
            }
            else
            {
                for (int x = nx0; x <= nx1; x++)
                {
                    FallRun run;
                    if (fallRuns.TryGetValue(x, out run) && run.Stop <= ny1 && run.Hi >= ny0)
                    {
                        fallRunScratch.Add(x);
                    }
                }
            }
            for (int i = 0; i < fallRunScratch.Count; i++)
            {
                int x = fallRunScratch[i];
                fallRuns.Remove(x);
                columns[x & (columns.Length - 1)].Valid = false;
            }
        }

        /// <summary>Nearest valid node (fits and supported) to (nx,ny) by ring search. Prefers nodes with floor.</summary>
        public bool FindNearestValid(int nx, int ny, int radius, out int rx, out int ry)
        {
            rx = nx;
            ry = ny;
            if (IsValidNode(nx, ny))
            { return true; }
            long best = long.MaxValue;
            bool found = false;
            for (int r = 1; r <= radius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r)
                        { continue; }
                        int x = nx + dx;
                        int y = ny + dy;
                        NavFlags f = Flags(x, y);
                        if ((f & NavFlags.Fit) == 0 || (f & NavFlags.Support) == 0)
                        { continue; }
                        long d = (long)dx * dx + (long)dy * dy * 2;
                        if ((f & NavFlags.Floor) == 0)
                        {
                            d += 8;
                        }
                        if (d < best)
                        {
                            best = d;
                            rx = x;
                            ry = y;
                            found = true;
                        }
                    }
                }
                if (found && r * r > best)
                { return true; }
            }
            return found;
        }
    }
}
