using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace DeepMine
{
    public sealed class TerrainChunk
    {
        public readonly ChunkCoord Coord;
        public byte[] Cells;
        public int[] Histogram;
        public ushort[] BlockAir;
        public int AirCount;
        public bool Loaded;
        public bool AllAir;
        public bool Modified;
        public int Version;
        public double LastTouched;
        /// <summary>-1 unknown, 0 no cave within one cell of the chunk, 1 maybe (WorldGenerator.RectMayHaveCave).</summary>
        public sbyte CaveNear = -1;

        public bool RenderDirty;
        public int DirtyMinX;
        public int DirtyMinY;
        public int DirtyMaxX;
        public int DirtyMaxY;

        public TerrainChunk(ChunkCoord coord)
        {
            Coord = coord;
        }

        public void MarkDirty(int lx, int ly)
        {
            if (!RenderDirty)
            {
                RenderDirty = true;
                DirtyMinX = DirtyMaxX = lx;
                DirtyMinY = DirtyMaxY = ly;
                return;
            }
            if (lx < DirtyMinX)
            {
                DirtyMinX = lx;
            }
            if (lx > DirtyMaxX)
            {
                DirtyMaxX = lx;
            }
            if (ly < DirtyMinY)
            {
                DirtyMinY = ly;
            }
            if (ly > DirtyMaxY)
            {
                DirtyMaxY = ly;
            }
        }

        public void MarkAllDirty()
        {
            RenderDirty = true;
            DirtyMinX = 0;
            DirtyMinY = 0;
            DirtyMaxX = WorldConstants.ChunkSize - 1;
            DirtyMaxY = WorldConstants.ChunkSize - 1;
        }

        public int SolidCount
        {
            get { return WorldConstants.ChunkCellCount - AirCount; }
        }
    }

    /// <summary>Change notification: a rectangle of cells (inclusive) turned to air.</summary>
    public delegate void TerrainChangedHandler(long minX, long minY, long maxX, long maxY);

    /// <summary>
    /// Owns all terrain cell data. Main-thread only, except for the pure generation work posted to background threads.
    /// - Unmodified chunks are regenerated on demand and may be evicted.
    /// - Modified chunks always stay resident (raw bytes) or become an AllAir marker when emptied.
    /// - Occupancy of an unloaded unmodified chunk is analytic (solid iff y &lt; 0 and not a cave cell), so navigation never
    ///   needs materials and evicting such a chunk changes no answer.
    /// - A cave counts as opened once dug space touches it (OpenedCaves): only then does the renderer reveal it.
    /// </summary>
    public sealed class TerrainStore
    {
        private readonly WorldGenerator generator;
        private readonly int materialCount;
        private readonly Dictionary<long, TerrainChunk> chunks = new Dictionary<long, TerrainChunk>();
        private readonly ConcurrentQueue<ChunkGenResult> completed = new ConcurrentQueue<ChunkGenResult>();
        private readonly HashSet<long> inFlight = new HashSet<long>();
        private readonly Stack<byte[]> cellPool = new Stack<byte[]>();
        private int token;
        private TerrainChunk lastChunk;
        private long lastKey = long.MinValue;

        public bool UseBackgroundThreads = true;
        public int MaxCachedPristineChunks = 768;
        public int LoadedChunkCount;
        public int ModifiedChunkCount;
        /// <summary>Bounding box (chunk coords) of every chunk ever modified: where open space below ground can exist.</summary>
        public int ModifiedMinChunkX = int.MaxValue;
        public int ModifiedMaxChunkX = int.MinValue;
        public int ModifiedMinChunkY = int.MaxValue;
        public long TotalCellsRemoved;
        public double Now;

        public event TerrainChangedHandler CellsChanged;
        /// <summary>
        /// Raised at once for every cell SetCell turns from air into ground (min = max = the cell), inside batches too.
        /// CellsAdded counts them: ContentEpoch - CellsAdded changes only when contents are replaced wholesale, so a cache
        /// that follows this event can keep what the added cell does not touch.
        /// </summary>
        public event TerrainChangedHandler CellAdded;
        public int CellsAdded;
        /// <summary>
        /// Raised for each chunk that leaves memory (EvictPristine). Reads there fall back to the analytic default (solid below
        /// the surface outside caves, equal to the generated cells) until the chunk is generated again.
        /// </summary>
        public event TerrainChangedHandler ChunkUnloaded;
        /// <summary>Raised with the bounding box of a cave the first time dug space touches it.</summary>
        public event TerrainChangedHandler CaveOpened;
        private readonly HashSet<long> openedCaves = new HashSet<long>();
        /// <summary>Union of the bounding boxes of the opened caves (cells): open space below ground beyond the dug chunks.</summary>
        public long OpenedCaveMinX = long.MaxValue;
        public long OpenedCaveMaxX = long.MinValue;
        public long OpenedCaveMinY = long.MaxValue;
        /// <summary>Changes whenever chunk contents are replaced wholesale (ResetAll, RestoreModified: new world, save load).</summary>
        public int ContentEpoch;

        private CellRect pendingRect = CellRect.Empty;
        private int batchDepth;

        public TerrainStore(WorldGenerator generator, int materialCount)
        {
            this.generator = generator;
            this.materialCount = materialCount;
        }

        public WorldGenerator Generator
        {
            get { return generator; }
        }

        public IEnumerable<TerrainChunk> AllChunks
        {
            get { return chunks.Values; }
        }

        public int ChunkCount
        {
            get { return chunks.Count; }
        }

        // ------------------------------------------------------------------ lookup

        public TerrainChunk GetChunkOrNull(ChunkCoord c)
        {
            long key = c.Key;
            if (key == lastKey && lastChunk != null)
            { return lastChunk; }
            TerrainChunk ch;
            if (chunks.TryGetValue(key, out ch))
            {
                lastKey = key;
                lastChunk = ch;
                return ch;
            }
            return null;
        }

        private TerrainChunk GetOrCreateChunk(ChunkCoord c)
        {
            TerrainChunk ch = GetChunkOrNull(c);
            if (ch != null)
            { return ch; }
            ch = new TerrainChunk(c);
            chunks[c.Key] = ch;
            lastKey = c.Key;
            lastChunk = ch;
            return ch;
        }

        private void NoteModified(TerrainChunk ch)
        {
            ModifiedMinChunkX = Math.Min(ModifiedMinChunkX, ch.Coord.x);
            ModifiedMaxChunkX = Math.Max(ModifiedMaxChunkX, ch.Coord.x);
            ModifiedMinChunkY = Math.Min(ModifiedMinChunkY, ch.Coord.y);
        }

        public bool IsModified(ChunkCoord c)
        {
            TerrainChunk ch = GetChunkOrNull(c);
            return ch != null && ch.Modified;
        }

        /// <summary>Solid test without forcing generation.</summary>
        public bool IsSolid(long x, long y)
        {
            TerrainChunk ch = GetChunkOrNull(ChunkCoord.FromCell(x, y));
            if (ch == null || !ch.Loaded)
            { return y < 0 && !generator.IsCaveCell(x, y); }
            if (ch.AllAir)
            { return false; }
            return ch.Cells[(int)(((y & WorldConstants.ChunkMask) << WorldConstants.ChunkShift) | (x & WorldConstants.ChunkMask))] != WorldConstants.Air;
        }

        /// <summary>Material at a cell. Generates the chunk synchronously if needed.</summary>
        public byte GetMaterial(long x, long y)
        {
            if (y >= 0)
            {
                TerrainChunk above = GetChunkOrNull(ChunkCoord.FromCell(x, y));
                if (above == null || !above.Loaded || above.AllAir)
                { return WorldConstants.Air; }
            }
            TerrainChunk ch = EnsureLoaded(ChunkCoord.FromCell(x, y));
            if (ch.AllAir)
            { return WorldConstants.Air; }
            return ch.Cells[(int)(((y & WorldConstants.ChunkMask) << WorldConstants.ChunkShift) | (x & WorldConstants.ChunkMask))];
        }

        /// <summary>True if every cell of the rectangle is air. Uses analytic occupancy for unmodified chunks.</summary>
        public bool IsRegionAllAir(long x0, long y0, int w, int h)
        {
            long x1 = x0 + w - 1;
            long y1 = y0 + h - 1;
            int cx0 = (int)(x0 >> WorldConstants.ChunkShift);
            int cx1 = (int)(x1 >> WorldConstants.ChunkShift);
            int cy0 = (int)(y0 >> WorldConstants.ChunkShift);
            int cy1 = (int)(y1 >> WorldConstants.ChunkShift);
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    ChunkCoord cc = new ChunkCoord(cx, cy);
                    long sx0 = Math.Max(x0, cc.OriginCellX);
                    long sx1 = Math.Min(x1, cc.OriginCellX + WorldConstants.ChunkMask);
                    long sy0 = Math.Max(y0, cc.OriginCellY);
                    long sy1 = Math.Min(y1, cc.OriginCellY + WorldConstants.ChunkMask);
                    TerrainChunk ch = GetChunkOrNull(cc);
                    if (ch == null || !ch.Loaded || !ch.Modified)
                    {
                        if (sy0 >= 0)
                        { continue; }
                        // Unmodified ground below the surface is air only inside a cave.
                        if (!generator.IsRectAllCave(sx0, sy0, sx1, sy1))
                        { return false; }
                        continue;
                    }
                    if (ch.AllAir)
                    { continue; }
                    byte[] cells = ch.Cells;
                    for (long y = sy0; y <= sy1; y++)
                    {
                        int rowBase = (int)((y & WorldConstants.ChunkMask) << WorldConstants.ChunkShift);
                        for (long x = sx0; x <= sx1; x++)
                        {
                            if (cells[rowBase | (int)(x & WorldConstants.ChunkMask)] != WorldConstants.Air)
                            { return false; }
                        }
                    }
                }
            }
            return true;
        }

        // ------------------------------------------------------------------ loading

        public TerrainChunk EnsureLoaded(ChunkCoord c)
        {
            TerrainChunk ch = GetOrCreateChunk(c);
            ch.LastTouched = Now;
            if (ch.Loaded)
            { return ch; }
            byte[] cells = RentCells();
            int[] hist = new int[materialCount];
            int air;
            generator.GenerateInto(c, cells, hist, out air);
            Install(ch, cells, hist, air);
            return ch;
        }

        /// <summary>Game seconds between the simulation's first look at unmade ground and the moment it counts as made.</summary>
        public const double SimMakeDelay = 0.2;
        private readonly Dictionary<long, double> simAsked = new Dictionary<long, double>(1024);

        /// <summary>
        /// Whether the simulation may count the ground of chunk c as made. When a chunk's data arrives from the background
        /// threads depends on real time, and the renderer and the pointer load chunks too, so the simulation never looks at
        /// that: ground it asks about counts as made SimMakeDelay game seconds after its first question (at once without
        /// background threads), the same at every game speed and frame rate. If the data is not there by then, the first
        /// read makes it on the spot. With `ask` false nothing is asked for.
        /// </summary>
        public bool SimMade(ChunkCoord c, bool ask)
        {
            double due;
            if (!simAsked.TryGetValue(c.Key, out due))
            {
                TerrainChunk ch = GetChunkOrNull(c);
                if (ch != null && ch.Modified)
                { return true; }
                if (!ask)
                { return false; }
                due = Now + (UseBackgroundThreads ? SimMakeDelay : 0.0);
                simAsked[c.Key] = due;
                RequestAsync(c);
            }
            return Now >= due;
        }

        /// <summary>Requests background generation (for rendering). Returns true if data is already available.</summary>
        public bool RequestAsync(ChunkCoord c)
        {
            TerrainChunk ch = GetOrCreateChunk(c);
            ch.LastTouched = Now;
            if (ch.Loaded)
            { return true; }
            if (!UseBackgroundThreads)
            {
                EnsureLoaded(c);
                return true;
            }
            long key = c.Key;
            if (inFlight.Contains(key))
            { return false; }
            inFlight.Add(key);
            int myToken = token;
            WorldGenerator gen = generator;
            ConcurrentQueue<ChunkGenResult> outQ = completed;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                ChunkGenResult r;
                try
                {
                    r = gen.Generate(c);
                }
                catch (Exception)
                {
                    r = new ChunkGenResult { Coord = c, Cells = null };
                }
                r.Token = myToken;
                outQ.Enqueue(r);
            });
            return false;
        }

        /// <summary>Installs finished background results. Call once per frame on the main thread.</summary>
        public int IntegrateCompleted(int maxPerFrame)
        {
            int count = 0;
            ChunkGenResult r;
            while (count < maxPerFrame && completed.TryDequeue(out r))
            {
                long key = r.Coord.Key;
                inFlight.Remove(key);
                if (r.Token != token || r.Cells == null)
                { continue; }
                TerrainChunk ch = GetChunkOrNull(r.Coord);
                if (ch == null || ch.Loaded)
                { continue; }
                Install(ch, r.Cells, r.Histogram, r.AirCount);
                count++;
            }
            return count;
        }

        private void Install(TerrainChunk ch, byte[] cells, int[] hist, int air)
        {
            ch.Cells = cells;
            ch.Histogram = hist;
            ch.AirCount = air;
            ch.AllAir = air == WorldConstants.ChunkCellCount;
            ch.BlockAir = BuildBlockAir(cells);
            ch.Loaded = true;
            ch.Version++;
            ch.MarkAllDirty();
            LoadedChunkCount++;
            if (ch.AllAir && !ch.Modified)
            {
                ReturnCells(ch.Cells);
                ch.Cells = null;
            }
        }

        private static ushort[] BuildBlockAir(byte[] cells)
        {
            ushort[] blocks = new ushort[WorldConstants.BlocksPerChunkSide * WorldConstants.BlocksPerChunkSide];
            int n = WorldConstants.ChunkSize;
            for (int y = 0; y < n; y++)
            {
                int rowBase = y * n;
                int by = (y >> WorldConstants.BlockShift) * WorldConstants.BlocksPerChunkSide;
                for (int x = 0; x < n; x++)
                {
                    if (cells[rowBase + x] == WorldConstants.Air)
                    {
                        blocks[by + (x >> WorldConstants.BlockShift)]++;
                    }
                }
            }
            return blocks;
        }

        private byte[] RentCells()
        {
            if (cellPool.Count > 0)
            { return cellPool.Pop(); }
            return new byte[WorldConstants.ChunkCellCount];
        }

        private void ReturnCells(byte[] cells)
        {
            if (cells != null && cellPool.Count < 64)
            {
                cellPool.Push(cells);
            }
        }

        /// <summary>Evicts unmodified chunks that were not touched recently. Returns the number evicted.</summary>
        public int EvictPristine(double olderThan, Func<ChunkCoord, bool> keepAlive)
        {
            int loadedPristine = 0;
            foreach (TerrainChunk ch in chunks.Values)
            {
                if (ch.Loaded && !ch.Modified)
                {
                    loadedPristine++;
                }
            }
            if (loadedPristine <= MaxCachedPristineChunks / 2)
            { return 0; }
            List<long> remove = null;
            foreach (KeyValuePair<long, TerrainChunk> kv in chunks)
            {
                TerrainChunk ch = kv.Value;
                if (ch.Modified || ch.LastTouched > olderThan)
                { continue; }
                if (keepAlive != null && keepAlive(ch.Coord))
                { continue; }
                if (remove == null)
                {
                    remove = new List<long>();
                }
                remove.Add(kv.Key);
            }
            if (remove == null)
            { return 0; }
            for (int i = 0; i < remove.Count; i++)
            {
                TerrainChunk ch = chunks[remove[i]];
                if (ch.Loaded)
                {
                    LoadedChunkCount--;
                }
                ReturnCells(ch.Cells);
                chunks.Remove(remove[i]);
                if (ChunkUnloaded != null)
                {
                    ChunkUnloaded(ch.Coord.OriginCellX, ch.Coord.OriginCellY, ch.Coord.OriginCellX + WorldConstants.ChunkMask, ch.Coord.OriginCellY + WorldConstants.ChunkMask);
                }
            }
            lastKey = long.MinValue;
            lastChunk = null;
            return remove.Count;
        }

        // ------------------------------------------------------------------ modification

        public void BeginBatch()
        {
            batchDepth++;
        }

        public void EndBatch()
        {
            batchDepth--;
            if (batchDepth <= 0)
            {
                batchDepth = 0;
                Flush();
            }
        }

        /// <summary>Added ground that CellAdded has not told of yet (a batch in progress).</summary>
        public bool HasAddedPending
        {
            get { return addedRect.valid; }
        }

        /// <summary>
        /// Tells CellAdded of the ground added since the last time, as one rectangle: a batch (a bridge, a foundation: up
        /// to tens of thousands of cells) is one call, not one per cell. A reader that must not miss added ground inside a
        /// batch calls this itself (JobRayCache.Get).
        /// </summary>
        public void FlushAdded()
        {
            if (!addedRect.valid)
            { return; }
            CellRect r = addedRect;
            addedRect = CellRect.Empty;
            if (CellAdded != null)
            {
                CellAdded(r.minX, r.minY, r.maxX, r.maxY);
            }
        }

        private CellRect addedRect = CellRect.Empty;

        private void Flush()
        {
            FlushAdded();
            if (!pendingRect.valid)
            { return; }
            CellRect r = pendingRect;
            pendingRect = CellRect.Empty;
            if (CellsChanged != null)
            {
                CellsChanged(r.minX, r.minY, r.maxX, r.maxY);
            }
        }

        /// <summary>Turns a cell into air. Returns the previous material (0 if it already was air).</summary>
        public byte RemoveCell(long x, long y)
        {
            TerrainChunk ch = EnsureLoaded(ChunkCoord.FromCell(x, y));
            if (ch.AllAir)
            { return WorldConstants.Air; }
            int lx = (int)(x & WorldConstants.ChunkMask);
            int ly = (int)(y & WorldConstants.ChunkMask);
            int idx = (ly << WorldConstants.ChunkShift) | lx;
            byte mat = ch.Cells[idx];
            if (mat == WorldConstants.Air)
            { return WorldConstants.Air; }
            ch.Cells[idx] = WorldConstants.Air;
            ch.Histogram[mat]--;
            ch.Histogram[0]++;
            ch.AirCount++;
            ch.BlockAir[(ly >> WorldConstants.BlockShift) * WorldConstants.BlocksPerChunkSide + (lx >> WorldConstants.BlockShift)]++;
            if (!ch.Modified)
            {
                ch.Modified = true;
                ModifiedChunkCount++;
                NoteModified(ch);
            }
            ch.Version++;
            ch.MarkDirty(lx, ly);
            TotalCellsRemoved++;
            if (ch.CaveNear != 0)
            {
                CheckCaveOpening(ch, x, y);
            }
            if (ch.AirCount == WorldConstants.ChunkCellCount)
            {
                ch.AllAir = true;
                ReturnCells(ch.Cells);
                ch.Cells = null;
                ch.MarkAllDirty();
            }
            pendingRect.Encapsulate(x, y);
            if (batchDepth == 0)
            {
                Flush();
            }
            return mat;
        }

        /// <summary>
        /// Turns an air cell into solid ground (facility foundations; everything else only ever removes). False if the
        /// cell already was solid. Bumps ContentEpoch: caches that assume ground only disappears start over.
        /// </summary>
        public bool SetCell(long x, long y, byte mat)
        {
            if (mat == WorldConstants.Air)
            { return false; }
            TerrainChunk ch = EnsureLoaded(ChunkCoord.FromCell(x, y));
            int lx = (int)(x & WorldConstants.ChunkMask);
            int ly = (int)(y & WorldConstants.ChunkMask);
            int idx = (ly << WorldConstants.ChunkShift) | lx;
            if (ch.AllAir)
            {
                // Pooled arrays keep their old contents.
                ch.Cells = RentCells();
                Array.Clear(ch.Cells, 0, ch.Cells.Length);
                ch.AllAir = false;
                ch.MarkAllDirty();
            }
            if (ch.Cells[idx] != WorldConstants.Air)
            { return false; }
            ch.Cells[idx] = mat;
            ch.Histogram[mat]++;
            ch.Histogram[0]--;
            ch.AirCount--;
            ch.BlockAir[(ly >> WorldConstants.BlockShift) * WorldConstants.BlocksPerChunkSide + (lx >> WorldConstants.BlockShift)]--;
            if (!ch.Modified)
            {
                ch.Modified = true;
                ModifiedChunkCount++;
                NoteModified(ch);
            }
            ch.Version++;
            ch.MarkDirty(lx, ly);
            ContentEpoch++;
            CellsAdded++;
            addedRect.Encapsulate(x, y);
            if (batchDepth == 0)
            {
                FlushAdded();
            }
            pendingRect.Encapsulate(x, y);
            if (batchDepth == 0)
            {
                Flush();
            }
            return true;
        }

        /// <summary>
        /// Turns a solid cell into another rock (magma crusting over). Nothing opens or closes, so only the picture changes.
        /// False if the cell is air or already that rock.
        /// </summary>
        public bool ReplaceCell(long x, long y, byte mat)
        {
            if (mat == WorldConstants.Air)
            { return false; }
            TerrainChunk ch = EnsureLoaded(ChunkCoord.FromCell(x, y));
            if (ch.AllAir)
            { return false; }
            int lx = (int)(x & WorldConstants.ChunkMask);
            int ly = (int)(y & WorldConstants.ChunkMask);
            int idx = (ly << WorldConstants.ChunkShift) | lx;
            byte old = ch.Cells[idx];
            if (old == WorldConstants.Air || old == mat)
            { return false; }
            ch.Cells[idx] = mat;
            ch.Histogram[old]--;
            ch.Histogram[mat]++;
            if (!ch.Modified)
            {
                ch.Modified = true;
                ModifiedChunkCount++;
                NoteModified(ch);
            }
            ch.Version++;
            ch.MarkDirty(lx, ly);
            pendingRect.Encapsulate(x, y);
            if (batchDepth == 0)
            {
                Flush();
            }
            return true;
        }

        /// <summary>Removes a whole chunk in one step (large-area fast path). Caller already accounted the histogram.</summary>
        public void ClearChunk(TerrainChunk ch)
        {
            if (!ch.Loaded || ch.AllAir)
            { return; }
            TotalCellsRemoved += ch.SolidCount;
            for (int i = 0; i < ch.Histogram.Length; i++)
            {
                ch.Histogram[i] = 0;
            }
            ch.Histogram[0] = WorldConstants.ChunkCellCount;
            ch.AirCount = WorldConstants.ChunkCellCount;
            for (int i = 0; i < ch.BlockAir.Length; i++)
            {
                ch.BlockAir[i] = WorldConstants.BlockSize * WorldConstants.BlockSize;
            }
            ch.AllAir = true;
            ReturnCells(ch.Cells);
            ch.Cells = null;
            if (!ch.Modified)
            {
                ch.Modified = true;
                ModifiedChunkCount++;
                NoteModified(ch);
            }
            ch.Version++;
            ch.MarkAllDirty();
            OpenCavesTouchingCleared(ch);
            pendingRect.Encapsulate(ch.Coord.OriginCellX, ch.Coord.OriginCellY);
            pendingRect.Encapsulate(ch.Coord.OriginCellX + WorldConstants.ChunkMask, ch.Coord.OriginCellY + WorldConstants.ChunkMask);
            if (batchDepth == 0)
            {
                Flush();
            }
        }

        // ------------------------------------------------------------------ persistence

        /// <summary>Restores a modified chunk from save data (raw 65536 bytes, or null for AllAir).</summary>
        public void RestoreModified(ChunkCoord c, byte[] cellsOrNull)
        {
            RestoreModified(c, cellsOrNull, 0, false);
        }

        /// <summary>
        /// As above. carveCaves: the save predates caves, so its chunks hold rock where the generator now has a cave; those
        /// cells become air (except keepMaterial, the bridge planks) so a cave is never cut off at a chunk border.
        /// </summary>
        public void RestoreModified(ChunkCoord c, byte[] cellsOrNull, byte keepMaterial, bool carveCaves)
        {
            if (carveCaves && cellsOrNull != null)
            {
                CarveSavedCaves(c, cellsOrNull, keepMaterial);
            }
            ContentEpoch++;
            TerrainChunk ch = GetOrCreateChunk(c);
            if (ch.Loaded)
            {
                ReturnCells(ch.Cells);
                LoadedChunkCount--;
            }
            ch.Loaded = false;
            ch.Modified = true;
            NoteModified(ch);
            int[] hist = new int[materialCount];
            if (cellsOrNull == null)
            {
                hist[0] = WorldConstants.ChunkCellCount;
                ch.Cells = null;
                ch.Histogram = hist;
                ch.AirCount = WorldConstants.ChunkCellCount;
                ch.AllAir = true;
                ch.BlockAir = new ushort[WorldConstants.BlocksPerChunkSide * WorldConstants.BlocksPerChunkSide];
                for (int i = 0; i < ch.BlockAir.Length; i++)
                {
                    ch.BlockAir[i] = WorldConstants.BlockSize * WorldConstants.BlockSize;
                }
                ch.Loaded = true;
                LoadedChunkCount++;
            }
            else
            {
                for (int i = 0; i < cellsOrNull.Length; i++)
                {
                    hist[cellsOrNull[i]]++;
                }
                Install(ch, cellsOrNull, hist, hist[0]);
                ch.Modified = true;
            }
            ModifiedChunkCount++;
            NoteModified(ch);
            ch.MarkAllDirty();
        }

        /// <summary>Invalidates pending background results (new world / load).</summary>
        public void ResetAll()
        {
            token++;
            ContentEpoch++;
            chunks.Clear();
            inFlight.Clear();
            lastKey = long.MinValue;
            lastChunk = null;
            LoadedChunkCount = 0;
            ModifiedChunkCount = 0;
            TotalCellsRemoved = 0;
            ModifiedMinChunkX = int.MaxValue;
            ModifiedMaxChunkX = int.MinValue;
            ModifiedMinChunkY = int.MaxValue;
            ClearOpenedCaves();
        }

        private void ClearOpenedCaves()
        {
            openedCaves.Clear();
            OpenedCaveMinX = long.MaxValue;
            OpenedCaveMaxX = long.MinValue;
            OpenedCaveMinY = long.MaxValue;
        }

        private void NoteOpenedBounds(ref CaveShape c)
        {
            OpenedCaveMinX = Math.Min(OpenedCaveMinX, c.MinX);
            OpenedCaveMaxX = Math.Max(OpenedCaveMaxX, c.MaxX);
            OpenedCaveMinY = Math.Min(OpenedCaveMinY, c.MinY);
        }

        public int InFlightCount
        {
            get { return inFlight.Count; }
        }

        // ------------------------------------------------------------------ caves

        public int OpenedCaveCount
        {
            get { return openedCaves.Count; }
        }

        /// <summary>True once dug space has touched the cave (key = CaveShape.Key).</summary>
        public bool IsCaveOpened(long caveKey)
        {
            return openedCaves.Contains(caveKey);
        }

        private bool ChunkNearCave(TerrainChunk ch)
        {
            if (ch.CaveNear < 0)
            {
                long ox = ch.Coord.OriginCellX;
                long oy = ch.Coord.OriginCellY;
                ch.CaveNear = generator.RectMayHaveCave(ox - 1, oy - 1, ox + WorldConstants.ChunkSize, oy + WorldConstants.ChunkSize) ? (sbyte)1 : (sbyte)0;
            }
            return ch.CaveNear > 0;
        }

        /// <summary>A cell just became air: a cave next to it (or under it, for refilled ground) is now part of the mine.</summary>
        private void CheckCaveOpening(TerrainChunk ch, long x, long y)
        {
            if (!ChunkNearCave(ch))
            { return; }
            TryOpenCaveAt(x, y, false);
            TryOpenCaveAt(x + 1, y, true);
            TryOpenCaveAt(x - 1, y, true);
            TryOpenCaveAt(x, y + 1, true);
            TryOpenCaveAt(x, y - 1, true);
        }

        private void TryOpenCaveAt(long x, long y, bool mustBeAir)
        {
            CaveShape c;
            if (!generator.CaveAt(generator.CaveRegionX(x), generator.CaveRegionY(y), out c) || openedCaves.Contains(c.Key))
            { return; }
            if (!generator.InCave(ref c, x, y) || (mustBeAir && IsSolid(x, y)))
            { return; }
            OpenCave(ref c);
        }

        private void OpenCave(ref CaveShape c)
        {
            if (!openedCaves.Add(c.Key))
            { return; }
            NoteOpenedBounds(ref c);
            if (CaveOpened != null)
            {
                CaveOpened(c.MinX, c.MinY, c.MaxX, c.MaxY);
            }
        }

        private readonly CaveShape[] caveScratch = new CaveShape[8];

        /// <summary>A whole chunk was emptied: every cave with cells in it now borders dug space.</summary>
        private void OpenCavesTouchingCleared(TerrainChunk ch)
        {
            if (!ChunkNearCave(ch))
            { return; }
            long ox = ch.Coord.OriginCellX;
            long oy = ch.Coord.OriginCellY;
            int n = generator.CavesInRect(ox, oy, ox + WorldConstants.ChunkMask, oy + WorldConstants.ChunkMask, caveScratch);
            for (int i = 0; i < n; i++)
            {
                CaveShape c = caveScratch[i];
                if (openedCaves.Contains(c.Key))
                { continue; }
                bool touches = false;
                long sx0 = Math.Max(ox, c.MinX);
                long sx1 = Math.Min(ox + WorldConstants.ChunkMask, c.MaxX);
                long sy0 = Math.Max(oy, c.MinY);
                long sy1 = Math.Min(oy + WorldConstants.ChunkMask, c.MaxY);
                for (long y = sy0; y <= sy1 && !touches; y += 2)
                {
                    for (long x = sx0; x <= sx1; x += 2)
                    {
                        if (generator.InCave(ref c, x, y))
                        {
                            touches = true;
                            break;
                        }
                    }
                }
                if (touches)
                {
                    OpenCave(ref c);
                }
            }
        }

        /// <summary>Saves from before caves: carves the generator's caves into a stored chunk (see RestoreModified).</summary>
        private void CarveSavedCaves(ChunkCoord cc, byte[] cells, byte keepMaterial)
        {
            long ox = cc.OriginCellX;
            long oy = cc.OriginCellY;
            int n = generator.CavesInRect(ox, oy, ox + WorldConstants.ChunkMask, oy + WorldConstants.ChunkMask, caveScratch);
            for (int i = 0; i < n; i++)
            {
                CaveShape c = caveScratch[i];
                long sx0 = Math.Max(ox, c.MinX);
                long sx1 = Math.Min(ox + WorldConstants.ChunkMask, c.MaxX);
                long sy0 = Math.Max(oy, c.MinY);
                long sy1 = Math.Min(oy + WorldConstants.ChunkMask, c.MaxY);
                for (long y = sy0; y <= sy1; y++)
                {
                    int row = (int)(y - oy) << WorldConstants.ChunkShift;
                    for (long x = sx0; x <= sx1; x++)
                    {
                        int idx = row | (int)(x - ox);
                        byte m = cells[idx];
                        if (m == WorldConstants.Air || (keepMaterial != 0 && m == keepMaterial))
                        { continue; }
                        if (generator.InCave(ref c, x, y))
                        {
                            cells[idx] = WorldConstants.Air;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// After a load: which caves already border dug space. Only modified chunks hold dug cells; a dug cell is air that is
        /// not a cave cell, and its cave is opened if a 4-neighbour of it is cave air.
        /// </summary>
        public void RebuildOpenedCaves()
        {
            ClearOpenedCaves();
            foreach (TerrainChunk ch in chunks.Values)
            {
                if (!ch.Modified || !ch.Loaded || !ChunkNearCave(ch))
                { continue; }
                long ox = ch.Coord.OriginCellX;
                long oy = ch.Coord.OriginCellY;
                int n = generator.CavesInRect(ox - 1, oy - 1, ox + WorldConstants.ChunkSize, oy + WorldConstants.ChunkSize, caveScratch);
                for (int i = 0; i < n; i++)
                {
                    CaveShape c = caveScratch[i];
                    if (openedCaves.Contains(c.Key))
                    { continue; }
                    long sx0 = Math.Max(ox, c.MinX - 1);
                    long sx1 = Math.Min(ox + WorldConstants.ChunkMask, c.MaxX + 1);
                    long sy0 = Math.Max(oy, c.MinY - 1);
                    long sy1 = Math.Min(oy + WorldConstants.ChunkMask, c.MaxY + 1);
                    if (CaveBordersDugCell(ch, ref c, sx0, sy0, sx1, sy1))
                    {
                        openedCaves.Add(c.Key);
                        NoteOpenedBounds(ref c);
                    }
                }
            }
        }

        private bool CaveBordersDugCell(TerrainChunk ch, ref CaveShape c, long sx0, long sy0, long sx1, long sy1)
        {
            long ox = ch.Coord.OriginCellX;
            long oy = ch.Coord.OriginCellY;
            for (long y = sy0; y <= sy1; y++)
            {
                int row = (int)(y - oy) << WorldConstants.ChunkShift;
                for (long x = sx0; x <= sx1; x++)
                {
                    if (!ch.AllAir && ch.Cells[row | (int)(x - ox)] != WorldConstants.Air)
                    { continue; }
                    if (y >= 0 || generator.InCave(ref c, x, y))
                    { continue; }
                    if (CaveAirAt(ref c, x + 1, y) || CaveAirAt(ref c, x - 1, y) || CaveAirAt(ref c, x, y + 1) || CaveAirAt(ref c, x, y - 1))
                    { return true; }
                }
            }
            return false;
        }

        private bool CaveAirAt(ref CaveShape c, long x, long y)
        {
            return generator.InCave(ref c, x, y) && !IsSolid(x, y);
        }
    }
}
