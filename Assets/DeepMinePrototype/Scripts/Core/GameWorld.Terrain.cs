using System;
using System.Collections.Generic;

namespace DeepMine
{
    public sealed partial class GameWorld
    {
        public int ChunksPrefetched;

        /// <summary>
        /// Requests background generation of the unmodified underground chunks within job-search reach of every agent (after a
        /// load or a spawn). The startup profile showed the first crew tick after loading a save generating them synchronously
        /// on the main thread (deep profile: WorldGenerator.GenerateInto under Decide > BestTargetHere > GetMaterial). Occupancy
        /// of an unloaded chunk is analytic (solid below ground except cave cells) and its materials are generated deterministically:
        /// loading it earlier changes no cell any query sees, only when and on which thread the generation runs. A chunk the
        /// simulation needs before its background result arrives is still generated on demand, as before.
        /// </summary>
        public int PrefetchChunksNearAgents()
        {
            if (!Terrain.UseBackgroundThreads)
            { return 0; }
            // Before the first tick after a load the store's clock is still 0; requests stamp LastTouched with it.
            Terrain.Now = Clock.SimTime;
            int before = Terrain.InFlightCount;
            double r = Defs.Balance.reachMeters + Defs.Balance.reachOriginHeight + 0.5;
            HashSet<long> seen = new HashSet<long>();
            PrefetchAround(Player.Motor.X, Player.Motor.Y, r, seen);
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                PrefetchAround(a.Motor.X, a.Motor.Y, r, seen);
            }
            int requested = Terrain.InFlightCount - before;
            ChunksPrefetched += requested;
            return requested;
        }

        private int PrefetchAround(double x, double y, double r, HashSet<long> seen)
        {
            long y1 = Math.Min(DMath.CellOfMeters(y + r), -1);
            long y0 = DMath.CellOfMeters(y - r);
            if (y0 > y1)
            { return 0; }
            int cx0 = (int)(DMath.CellOfMeters(x - r) >> WorldConstants.ChunkShift);
            int cx1 = (int)(DMath.CellOfMeters(x + r) >> WorldConstants.ChunkShift);
            int cy0 = (int)(y0 >> WorldConstants.ChunkShift);
            int cy1 = (int)(y1 >> WorldConstants.ChunkShift);
            int requested = 0;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    ChunkCoord c = new ChunkCoord(cx, cy);
                    if (!seen.Add(c.Key))
                    { continue; }
                    TerrainChunk ch = Terrain.GetChunkOrNull(c);
                    if (ch != null && ch.Loaded)
                    { continue; }
                    if (!Terrain.RequestAsync(c))
                    {
                        requested++;
                    }
                }
            }
            return requested;
        }

        /// <summary>True for a cell of a facility foundation (see RestoreFoundations): nobody digs it.</summary>
        public bool IsProtectedCell(long x, long y)
        {
            if (ProtectionStale)
            {
                UpdateFoundationRects();
            }
            return Mining.IsProtected(x, y);
        }

        /// <summary>The protected rects are out of date: facilities changed.</summary>
        private bool ProtectionStale
        {
            get { return foundationVersion != Facilities.Version; }
        }

        /// <summary>
        /// Recomputes the protected rects: the strip of ground foundationDepthMeters deep under HQ, the upgrade terminal
        /// and every outpost. Cheap (a handful of facilities); called whenever the facility list changes.
        /// </summary>
        public void UpdateFoundationRects()
        {
            BalanceData b = Defs.Balance;
            foundationVersion = Facilities.Version;
            foundationRects.Clear();
            IList<Facility> all = Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                if (f.kind == FacilityKind.WorkLamp || f.kind == FacilityKind.SupplyCrate)
                { continue; }
                long x0;
                long y0;
                long x1;
                long y1;
                FoundationRect(f.kind, f.x, f.y, f.halfWidth, out x0, out y0, out x1, out y1);
                foundationRects.Add(x0);
                foundationRects.Add(y0);
                foundationRects.Add(x1);
                foundationRects.Add(y1);
            }
            // Bridge decks are protected like foundations, but kept out of foundationRects: RestoreFoundations never fills them.
            protectedRects.Clear();
            protectedRects.AddRange(foundationRects);
            AddBridgeRects(protectedRects);
            Mining.SetProtected(protectedRects);
        }

        /// <summary>
        /// The foundation of a facility as a rect of cells (inclusive). An outpost's is exactly as wide as its room, so
        /// it never closes a shaft beside the building; the surface camp's reaches foundationMarginMeters further.
        /// </summary>
        public void FoundationRect(FacilityKind kind, double x, double y, double halfWidth, out long x0, out long y0, out long x1, out long y1)
        {
            BalanceData b = Defs.Balance;
            double half = kind == FacilityKind.Outpost ? Math.Max(halfWidth, b.outpostWidthMeters * 0.5) : halfWidth + b.foundationMarginMeters;
            long depth = Math.Max(1, (long)Math.Round(b.foundationDepthMeters / WorldConstants.CellSize));
            y1 = (long)Math.Round(y / WorldConstants.CellSize) - 1;
            y0 = y1 - depth + 1;
            x0 = (long)Math.Floor((x - half) / WorldConstants.CellSize + 1e-6);
            x1 = (long)Math.Ceiling((x + half) / WorldConstants.CellSize - 1e-6) - 1;
        }

        /// <summary>
        /// Puts the ground back wherever a foundation has a hole (the world's original material there). A facility never hangs in the air and its sale point stays reachable: this is what makes a camp
        /// buildable on rough or missing floor, and what repairs a save whose camp was undermined. Returns the cells added.
        /// </summary>
        /// <summary>After the terrain was replaced (a load): every foundation is checked again by the next RestoreFoundations.</summary>
        public void ForgetFoundationChecks()
        {
            verifiedFoundations.Clear();
        }

        public long RestoreFoundations()
        {
            UpdateFoundationRects();
            byte fallback = 0;
            long restored = 0;
            Terrain.BeginBatch();
            try
            {
                for (int r = 0; r < foundationRects.Count; r += 4)
                {
                    long x0 = foundationRects[r];
                    long y0 = foundationRects[r + 1];
                    long x1 = foundationRects[r + 2];
                    long y1 = Math.Min(-1, foundationRects[r + 3]);
                    long stamp = ChunkStamp(x0, y0, x1, y1);
                    int known = VerifiedFoundation(x0, y0, x1, y1);
                    if (known >= 0 && verifiedFoundations[known + 4] == stamp)
                    { continue; }
                    for (long y = y0; y <= y1; y++)
                    {
                        for (long x = x0; x <= x1; x++)
                        {
                            if (Terrain.IsSolid(x, y))
                            { continue; }
                            byte mat = Generator.BaseMaterialAt(x, y);
                            if (mat == WorldConstants.Air)
                            {
                                if (fallback == 0)
                                {
                                    fallback = Generator.BaseMaterialAt(0, -1);
                                }
                                mat = fallback;
                            }
                            if (mat != WorldConstants.Air && Terrain.SetCell(x, y, mat))
                            {
                                restored++;
                            }
                        }
                    }
                    stamp = ChunkStamp(x0, y0, x1, y1);
                    if (known < 0)
                    {
                        verifiedFoundations.Add(x0);
                        verifiedFoundations.Add(y0);
                        verifiedFoundations.Add(x1);
                        verifiedFoundations.Add(y1);
                        verifiedFoundations.Add(stamp);
                    }
                    else
                    {
                        verifiedFoundations[known + 4] = stamp;
                    }
                }
            }
            finally
            {
                Terrain.EndBatch();
            }
            if (restored > 0)
            {
                FoundationCellsRestored += restored;
                Paths.ClearCache();
                InvalidateGoalField();
                FreeBuriedAgents();
            }
            return restored;
        }

        private int VerifiedFoundation(long x0, long y0, long x1, long y1)
        {
            for (int i = 0; i < verifiedFoundations.Count; i += 5)
            {
                if (verifiedFoundations[i] == x0 && verifiedFoundations[i + 1] == y0 && verifiedFoundations[i + 2] == x1 && verifiedFoundations[i + 3] == y1)
                { return i; }
            }
            return -1;
        }

        /// <summary>A stamp of the chunks under a rect (versions and load state): changes whenever a cell there may have changed.</summary>
        private long ChunkStamp(long x0, long y0, long x1, long y1)
        {
            ChunkCoord a = ChunkCoord.FromCell(x0, y0);
            ChunkCoord b = ChunkCoord.FromCell(x1, y1);
            long stamp = 17;
            for (int cy = a.y; cy <= b.y; cy++)
            {
                for (int cx = a.x; cx <= b.x; cx++)
                {
                    TerrainChunk ch = Terrain.GetChunkOrNull(new ChunkCoord(cx, cy));
                    // Made as the simulation counts it (TerrainStore.SimMade), not as the background threads happen to deliver.
                    long v = ch == null ? 0 : (Terrain.SimMade(new ChunkCoord(cx, cy), false) ? ch.Version * 2L + 1 : ch.Version * 2L);
                    stamp = stamp * 1000003L + v;
                }
            }
            return stamp;
        }

        /// <summary>Anyone standing where ground was just put back is moved to the nearest free spot.</summary>
        private void FreeBuriedAgents()
        {
            FreeIfBuried(Player);
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                if (FreeIfBuried(a))
                {
                    Crew.ResetAfterRelocation(a);
                }
            }
        }

        private bool FreeIfBuried(Agent a)
        {
            if (a == null)
            { return false; }
            int nx;
            int ny;
            Nav.NodeOfFoot(a.Motor.X, a.Motor.Y, out nx, out ny);
            if (Nav.Fits(nx, ny))
            { return false; }
            int rx;
            int ry;
            if (!Nav.FindNearestValid(nx, ny, 80, out rx, out ry))
            { return false; }
            a.CancelSwingBeforeImpact();
            a.Motor.Isolated = false;
            a.Motor.PlaceAt(Nav, rx, ry);
            return true;
        }

        /// <summary>Digs out a rect of cells (inclusive) for a structure and sweeps the hairline walls left along its edges.</summary>
        private void ExcavateAndTidy(long cx0, long cy0, long cx1, long cy1)
        {
            cy1 = Math.Min(-1, cy1);
            if (cy0 > cy1)
            { return; }
            Excavate(cx0, cy0, cx1, cy1);
            // Tunnels are dug by the centimetre and structures by the 10 cm: thin walls are left along the edges.
            const int Piece = 256;
            for (long y = cy0; y <= cy1; y += Piece)
            {
                long ye = Math.Min(cy1, y + Piece - 1);
                // Infrastructure digs are exempt from levels (nothing is sold from them: no backpack, no XP).
                Mining.Sweep(cx0 - 1, y, cx0 - 1, ye, MineGate.Unrestricted, null);
                Mining.Sweep(cx1 + 1, y, cx1 + 1, ye, MineGate.Unrestricted, null);
            }
            for (long x = cx0; x <= cx1; x += Piece)
            {
                long xe = Math.Min(cx1, x + Piece - 1);
                Mining.Sweep(x, cy0 - 1, xe, cy0 - 1, MineGate.Unrestricted, null);
                if (cy1 < -1)
                {
                    Mining.Sweep(x, cy1 + 1, xe, cy1 + 1, MineGate.Unrestricted, null);
                }
            }
        }

        /// <summary>Removes every solid cell of [x0..x1] x [y0..y1] (cells, inclusive; below the surface only). Returns the count.</summary>
        public long Excavate(long x0, long y0, long x1, long y1)
        {
            y1 = Math.Min(-1, y1);
            long removed = 0;
            if (y0 > y1 || x0 > x1)
            { return 0; }
            Terrain.BeginBatch();
            try
            {
                for (int ccy = (int)(y0 >> WorldConstants.ChunkShift); ccy <= (int)(y1 >> WorldConstants.ChunkShift); ccy++)
                {
                    for (int ccx = (int)(x0 >> WorldConstants.ChunkShift); ccx <= (int)(x1 >> WorldConstants.ChunkShift); ccx++)
                    {
                        ChunkCoord c = new ChunkCoord(ccx, ccy);
                        long ox = c.OriginCellX;
                        long oy = c.OriginCellY;
                        if (x0 <= ox && x1 >= ox + WorldConstants.ChunkMask && y0 <= oy && y1 >= oy + WorldConstants.ChunkMask)
                        {
                            TerrainChunk ch = Terrain.EnsureLoaded(c);
                            removed += ch.SolidCount;
                            Terrain.ClearChunk(ch);
                            continue;
                        }
                        long sx0 = Math.Max(x0, ox);
                        long sx1 = Math.Min(x1, ox + WorldConstants.ChunkMask);
                        long sy0 = Math.Max(y0, oy);
                        long sy1 = Math.Min(y1, oy + WorldConstants.ChunkMask);
                        for (long y = sy0; y <= sy1; y++)
                        {
                            for (long x = sx0; x <= sx1; x++)
                            {
                                if (Terrain.RemoveCell(x, y) != WorldConstants.Air)
                                {
                                    removed++;
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                Terrain.EndBatch();
            }
            Paths.ClearCache();
            return removed;
        }
    }
}
