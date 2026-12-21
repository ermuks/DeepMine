using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// Magma as a liquid. A magma cell is rock in the terrain like any other; only the cells that touch air are kept here
    /// and moved. Sealed in its shell nothing is active and nothing is paid. Once a dig opens a body, the exposed cells
    /// fall, slide and are pushed sideways, a bounded number of them per step (thick, slow lava), and every cell that has
    /// touched air crusts over into the shell rock within its own time (40-90 s after it first met air). Anyone the melt
    /// reaches is lost. Everything is decided by hashes of cell and step: the same game gives the same flow.
    /// </summary>
    public sealed class MagmaSim
    {
        private struct Parcel
        {
            public int X;
            public int Y;
            public double ExposedAt;
            public float Life;
        }

        public const double StepSeconds = 0.05;
        /// <summary>Exposed cells looked at per step; with more of them active the flow just gets slower.</summary>
        public const int StepBudget = 500;
        private const int FallCells = 4;
        /// <summary>A cell is pushed sideways on one step in this many.</summary>
        private const int SlideEvery = 3;
        private const ulong FlowSeed = 0x3A63A51DEUL;

        private readonly GameWorld w;
        private readonly TerrainStore terrain;
        private readonly WorldGenerator gen;
        private readonly List<Parcel> active = new List<Parcel>(1024);
        private readonly Dictionary<long, int> indexOf = new Dictionary<long, int>(1024);
        private readonly List<WorkerAgent> lost = new List<WorkerAgent>(8);
        private readonly byte magma;
        private readonly byte crust;
        private readonly bool on;
        private readonly float lifeMin;
        private readonly float lifeMax;
        private bool stepping;
        private double nextStep;
        private long stepCount;
        private int cursor;
        private int boundsMinX;
        private int boundsMinY;
        private int boundsMaxX;
        private int boundsMaxY;
        private int boundsAge;

        /// <summary>Cells that moved or crusted over since the start (tests, benchmarks).</summary>
        public long CellsMoved;
        public long CellsCrusted;
        public long PlayerLosses;
        public long WorkerLosses;

        public MagmaSim(GameWorld world, MagmaGenDef def)
        {
            w = world;
            terrain = world.Terrain;
            gen = world.Generator;
            on = gen.MagmaEnabled;
            magma = gen.MagmaMaterial;
            crust = gen.MagmaShellMaterial;
            lifeMin = def != null ? Math.Max(1f, def.crustMinSeconds) : 40f;
            lifeMax = def != null ? Math.Max(lifeMin, def.crustMaxSeconds) : 90f;
            if (on)
            {
                terrain.CellsChanged += OnCellsChanged;
            }
        }

        public int ActiveCount
        {
            get { return active.Count; }
        }

        // A live index of exposed melt. Navigation uses 16 cm buckets
        // for clearance. Actual burns always use the original body probe.
        private readonly Dictionary<long, int> flow = new Dictionary<long, int>();
        private void CountFlow(int x, int y, int delta)
        {
            long key = KeyOf(x >> 4, y >> 4);
            flow.TryGetValue(key, out int n);
            if (n + delta <= 0) flow.Remove(key);
            else flow[key] = n + delta;
        }

        internal bool HotPassage(double x, double y, double lower = 0, bool belowFeet = false)
        {
            if (active.Count == 0) return false;
            int cx = (int)DMath.CellOfMeters(x), cy = (int)DMath.CellOfMeters(y);
            int half = (int)Math.Ceiling(w.Defs.Balance.agentWidthMeters * 50) + 6;
            int bottom = cy - 10 - (int)Math.Ceiling(lower * 100);
            int top = belowFeet ? cy : cy + (int)Math.Ceiling(w.Defs.Balance.agentHeightMeters * 100) + 5;
            if (bottom > boundsMaxY || top < boundsMinY || cx + half < boundsMinX || cx - half > boundsMaxX) return false;
            for (int j = Math.Max(bottom, boundsMinY) >> 4; j <= Math.Min(top, boundsMaxY) >> 4; ++j)
                for (int i = (cx - half) >> 4; i <= (cx + half) >> 4; ++i)
                    if (flow.ContainsKey(KeyOf(i, j))) return true;
            return false;
        }

        internal bool BlocksTravel(double x0, double y0, double x1, double y1, StepKind kind)
        {
            if (active.Count == 0) return false;
            // A worker already on the margin can still climb out. Check
            // an entire planned drop, including the approach to the lip.
            if (kind == StepKind.Fall && y1 < y0)
                return HotPassage(x1, y0, y0 - y1);
            return HotPassage(x1, y1) && (!HotPassage(x0, y0) || Reaches(x1, y1));
        }

        // Only already exposed parcels count. This is queried on a move
        // order, never during path expansion or per simulation step.
        internal bool NearFlow(double x, double y, double radius)
        {
            foreach (var p in active)
            {
                double dx = (p.X + .5) * WorldConstants.CellSize - x;
                double dy = (p.Y + .5) * WorldConstants.CellSize - y;
                if (dx * dx + dy * dy <= radius * radius) return true;
            }
            return false;
        }

        private static long KeyOf(int x, int y)
        {
            return DMath.PackXY(x, y);
        }

        private bool IsAir(int x, int y)
        {
            return terrain.GetMaterial(x, y) == WorldConstants.Air;
        }

        private bool TouchesAir(int x, int y)
        {
            return IsAir(x, y - 1) || IsAir(x - 1, y) || IsAir(x + 1, y) || IsAir(x, y + 1);
        }

        private void Activate(int x, int y, double now)
        {
            long key = KeyOf(x, y);
            if (indexOf.ContainsKey(key))
            { return; }
            Parcel p = new Parcel();
            p.X = x;
            p.Y = y;
            p.ExposedAt = now;
            p.Life = DMath.Lerp(lifeMin, lifeMax, DMath.HashTo01(DMath.Hash3(x, y, stepCount, FlowSeed)));
            indexOf[key] = active.Count;
            active.Add(p);
            CountFlow(x, y, 1);
            Grow(x, y);
        }

        private void Grow(int x, int y)
        {
            if (active.Count == 1)
            {
                boundsMinX = x;
                boundsMaxX = x;
                boundsMinY = y;
                boundsMaxY = y;
                return;
            }
            if (x < boundsMinX) { boundsMinX = x; }
            if (x > boundsMaxX) { boundsMaxX = x; }
            if (y < boundsMinY) { boundsMinY = y; }
            if (y > boundsMaxY) { boundsMaxY = y; }
        }

        private void RemoveAt(int i)
        {
            Parcel p = active[i];
            CountFlow(p.X, p.Y, -1);
            indexOf.Remove(KeyOf(p.X, p.Y));
            int last = active.Count - 1;
            if (i != last)
            {
                Parcel moved = active[last];
                active[i] = moved;
                indexOf[KeyOf(moved.X, moved.Y)] = i;
            }
            active.RemoveAt(last);
        }

        /// <summary>Forgets everything and finds the exposed magma again (after a load or a reset: only dug chunks can hold any).</summary>
        public void Rebuild(double now)
        {
            active.Clear();
            flow.Clear();
            indexOf.Clear();
            cursor = 0;
            nextStep = now + StepSeconds;
            if (!on)
            { return; }
            // TouchesAir can load a neighbour at a chunk boundary. Finish
            // enumerating the terrain before any scan can grow its dictionary.
            var candidates = new List<TerrainChunk>();
            foreach (TerrainChunk ch in terrain.AllChunks)
            {
                if (!ch.Loaded || !ch.Modified || ch.AllAir || ch.Histogram[magma] == 0)
                { continue; }
                candidates.Add(ch);
            }
            foreach (TerrainChunk ch in candidates)
            {
                long ox = ch.Coord.OriginCellX;
                long oy = ch.Coord.OriginCellY;
                ScanChunk(ch, ox, oy, ox + WorldConstants.ChunkMask, oy + WorldConstants.ChunkMask, now);
            }
        }

        private void OnCellsChanged(long minX, long minY, long maxX, long maxY)
        {
            if (stepping)
            { return; }
            // Magma only ever moves down from where it was made.
            long top = -gen.MagmaMinDepthCells + 2;
            if (minY > top)
            { return; }
            Scan(minX - 1, minY - 1, maxX + 1, Math.Min(maxY + 1, top), w.Clock.SimTime);
        }

        private void Scan(long x0, long y0, long x1, long y1, double now)
        {
            int cx0 = (int)(x0 >> WorldConstants.ChunkShift);
            int cx1 = (int)(x1 >> WorldConstants.ChunkShift);
            int cy0 = (int)(y0 >> WorldConstants.ChunkShift);
            int cy1 = (int)(y1 >> WorldConstants.ChunkShift);
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    TerrainChunk ch = terrain.GetChunkOrNull(new ChunkCoord(cx, cy));
                    if (ch == null || !ch.Loaded || ch.AllAir || ch.Histogram[magma] == 0)
                    { continue; }
                    ScanChunk(ch, x0, y0, x1, y1, now);
                }
            }
        }

        private void ScanChunk(TerrainChunk ch, long x0, long y0, long x1, long y1, double now)
        {
            long ox = ch.Coord.OriginCellX;
            long oy = ch.Coord.OriginCellY;
            int lx0 = (int)(Math.Max(x0, ox) - ox);
            int lx1 = (int)(Math.Min(x1, ox + WorldConstants.ChunkMask) - ox);
            int ly0 = (int)(Math.Max(y0, oy) - oy);
            int ly1 = (int)(Math.Min(y1, oy + WorldConstants.ChunkMask) - oy);
            byte[] cells = ch.Cells;
            for (int ly = ly0; ly <= ly1; ly++)
            {
                int row = ly << WorldConstants.ChunkShift;
                for (int lx = lx0; lx <= lx1; lx++)
                {
                    if (cells[row | lx] != magma)
                    { continue; }
                    int x = (int)(ox + lx);
                    int y = (int)(oy + ly);
                    if (TouchesAir(x, y))
                    {
                        Activate(x, y, now);
                    }
                }
            }
        }

        public void Tick(double now)
        {
            if (!on || active.Count == 0)
            {
                nextStep = now + StepSeconds;
                return;
            }
            // At most two steps a tick: a long frame does not turn into a burst of terrain writes.
            for (int k = 0; k < 2 && now >= nextStep && active.Count > 0; k++)
            {
                nextStep += StepSeconds;
                Step(now);
            }
            if (now >= nextStep)
            {
                nextStep = now + StepSeconds;
            }
            if (active.Count > 0)
            {
                Burn();
            }
        }

        private void Step(double now)
        {
            stepCount++;
            stepping = true;
            terrain.BeginBatch();
            int todo = Math.Min(StepBudget, active.Count);
            if (cursor >= active.Count)
            {
                cursor = 0;
            }
            for (int n = 0; n < todo && active.Count > 0; n++)
            {
                if (cursor >= active.Count)
                {
                    cursor = 0;
                }
                if (Visit(cursor, now))
                {
                    cursor++;
                }
            }
            terrain.EndBatch();
            stepping = false;
            boundsAge++;
            if (boundsAge >= 20)
            {
                boundsAge = 0;
                Rebound();
            }
        }

        private void Rebound()
        {
            for (int i = 0; i < active.Count; i++)
            {
                Parcel p = active[i];
                if (i == 0)
                {
                    boundsMinX = p.X;
                    boundsMaxX = p.X;
                    boundsMinY = p.Y;
                    boundsMaxY = p.Y;
                    continue;
                }
                if (p.X < boundsMinX) { boundsMinX = p.X; }
                if (p.X > boundsMaxX) { boundsMaxX = p.X; }
                if (p.Y < boundsMinY) { boundsMinY = p.Y; }
                if (p.Y > boundsMaxY) { boundsMaxY = p.Y; }
            }
        }

        /// <summary>One exposed cell: falls, slides or is pushed, else crusts over when its time is up. False if it left the list.</summary>
        private bool Visit(int i, double now)
        {
            Parcel p = active[i];
            int x = p.X;
            int y = p.Y;
            if (terrain.GetMaterial(x, y) != magma)
            {
                RemoveAt(i);
                return false;
            }
            int nx = x;
            int ny = y;
            for (int k = 0; k < FallCells && IsAir(nx, ny - 1); k++)
            {
                ny--;
            }
            if (ny == y)
            {
                ulong h = DMath.Hash3(x, y, stepCount, FlowSeed);
                int dir = (h & 1UL) == 0UL ? 1 : -1;
                if (IsAir(x + dir, y) && IsAir(x + dir, y - 1))
                {
                    nx = x + dir;
                    ny = y - 1;
                }
                else if (IsAir(x - dir, y) && IsAir(x - dir, y - 1))
                {
                    nx = x - dir;
                    ny = y - 1;
                }
                else if ((h >> 8) % SlideEvery == 0UL)
                {
                    // Sideways only with melt behind or on top of it: a lone cell on a floor stays where it is. And only
                    // into open air: a pocket shut in under a roof would otherwise wander through the melt for ever,
                    // each move exposing fresh cells that never get old enough to crust.
                    if (IsAir(x + dir, y) && IsAir(x + dir, y + 1) && (terrain.GetMaterial(x - dir, y) == magma || terrain.GetMaterial(x, y + 1) == magma))
                    {
                        nx = x + dir;
                    }
                    else if (IsAir(x - dir, y) && IsAir(x - dir, y + 1) && (terrain.GetMaterial(x + dir, y) == magma || terrain.GetMaterial(x, y + 1) == magma))
                    {
                        nx = x - dir;
                    }
                }
            }
            if (nx != x || ny != y)
            {
                terrain.RemoveCell(x, y);
                // Not a dug cell: the count of removed ground stays what the miners did.
                terrain.TotalCellsRemoved--;
                terrain.SetCell(nx, ny, magma);
                indexOf.Remove(KeyOf(x, y));
                if ((x >> 4) != (nx >> 4) || (y >> 4) != (ny >> 4))
                {
                    CountFlow(x, y, -1);
                    CountFlow(nx, ny, 1);
                }
                p.X = nx;
                p.Y = ny;
                active[i] = p;
                indexOf[KeyOf(nx, ny)] = i;
                Grow(nx, ny);
                CellsMoved++;
                Wake(x, y + 1, now);
                Wake(x - 1, y, now);
                Wake(x + 1, y, now);
                Wake(x, y - 1, now);
                return true;
            }
            if (!TouchesAir(x, y))
            {
                // Sealed again (buried by the flow): it is plain melt once more.
                RemoveAt(i);
                return false;
            }
            if (now - p.ExposedAt >= p.Life)
            {
                terrain.ReplaceCell(x, y, crust);
                CellsCrusted++;
                RemoveAt(i);
                return false;
            }
            return true;
        }

        private void Wake(int x, int y, double now)
        {
            if (terrain.GetMaterial(x, y) == magma)
            {
                Activate(x, y, now);
            }
        }

        // Predict with the exact same contact test as Burn. Clip to the live
        // bounds before sampling this short walk or climb in half-cell steps.
        internal bool SweptContact(double x, double y, double ex, double ey, out double cx, out double cy)
        {
            cx=x;
            cy=y;
            double half=w.Defs.Balance.agentWidthMeters*.5+.04;
            if (active.Count==0 || Math.Max(x,ex)+half < boundsMinX*.01 ||
                Math.Min(x,ex)-half > boundsMaxX*.01 ||
                Math.Max(y,ey)+w.Defs.Balance.agentHeightMeters+.04 < boundsMinY*.01 ||
                Math.Min(y,ey)-.06 > boundsMaxY*.01) return false;
            int n=Math.Max(1,(int)Math.Ceiling(Math.Max(Math.Abs(ex-x),Math.Abs(ey-y))*200));
            for (int i=1;i<=n;i++)
            {
                cx=x+(ex-x)*i/n;
                cy=y+(ey-y)*i/n;
                if (Reaches(cx,cy)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ harm

        /// <summary>True if the melt is in or right under the body standing with its feet at (footX, footY) metres.</summary>
        public bool Reaches(double footX, double footY)
        {
            int fx = (int)Math.Floor(footX * WorldConstants.CellsPerMeter);
            int fy = (int)Math.Floor(footY * WorldConstants.CellsPerMeter);
            int half = (int)(w.Defs.Balance.agentWidthMeters * WorldConstants.CellsPerMeter * 0.5f);
            int tall = (int)(w.Defs.Balance.agentHeightMeters * WorldConstants.CellsPerMeter);
            if (fx + half < boundsMinX - 2 || fx - half > boundsMaxX + 2 || fy + tall < boundsMinY - 2 || fy - 2 > boundsMaxY + 2)
            { return false; }
            // A whole crew can be inside the bounds of several open seams. Skip empty
            // chunks and read each remaining chunk once per body. The sample grid stays
            // anchored to the feet, even when the body straddles a chunk boundary.
            const int stepX = 5, stepY = 6;
            for (int y = fy - 2; y <= fy + tall;)
            {
                int top = Math.Min(fy + tall, y | WorldConstants.ChunkMask);
                for (int x = fx - half; x <= fx + half;)
                {
                    int right = Math.Min(fx + half, x | WorldConstants.ChunkMask);
                    ChunkCoord cc = ChunkCoord.FromCell(x, y);
                    TerrainChunk ch = y < 0 ? terrain.EnsureLoaded(cc) : terrain.GetChunkOrNull(cc);
                    if (ch != null && ch.Loaded && !ch.AllAir && ch.Histogram[magma] > 0)
                    {
                        for (int sy = y; sy <= top; sy += stepY)
                        {
                            int row = (sy & WorldConstants.ChunkMask) << WorldConstants.ChunkShift;
                            for (int sx = x; sx <= right; sx += stepX)
                            {
                                if (ch.Cells[row | (sx & WorldConstants.ChunkMask)] == magma)
                                { return true; }
                            }
                        }
                    }
                    x += ((right - x) / stepX + 1) * stepX;
                }
                y += ((top - y) / stepY + 1) * stepY;
            }
            return false;
        }

        private void Burn()
        {
            PlayerAgent p = w.Player;
            if (p != null && !p.StageOut && Reaches(p.Motor.X, p.Motor.Y))
            {
                PlayerLosses++;
                w.LosePlayerToMagma();
            }
            List<WorkerAgent> crew = w.Crew.Workers;
            lost.Clear();
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                if (!a.StageOut && Reaches(a.Motor.X, a.Motor.Y))
                {
                    lost.Add(a);
                }
            }
            for (int i = 0; i < lost.Count; i++)
            {
                if (w.StageRules)
                {
                    w.CollapseInStage(lost[i]);
                    continue;
                }
                WorkerLosses++;
                w.Crew.Lose(lost[i]);
            }
            // CollapseInStage already announces the downed worker. Only classic workers are lost.
            if (!w.StageRules && lost.Count > 0)
            {
                w.RaiseToast("toast.magma_worker", null);
            }
            lost.Clear();
        }
    }
}
