using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// A bridge: a row of solid plank cells (terrain material "Bridge") over open air that characters walk on. The deck
    /// fills the top BridgeThickness cells of one 10 cm nav row, so that row is closed and the row above it stands on it.
    /// Its cells are protected like a foundation (never mined, swept, sold or put back) and go when it is demolished.
    /// </summary>
    public sealed class Bridge
    {
        public int Id;
        /// <summary>First and last nav column of the deck (inclusive).</summary>
        public int Nx0;
        public int Nx1;
        /// <summary>The nav row standing on the deck: the deck lies in row TopNy - 1.</summary>
        public int TopNy;
        public long PaidCents;
        /// <summary>Built by the crew automation (saved with the bridge).</summary>
        public bool AutoBuilt;

        public double LengthMeters
        {
            get { return (Nx1 - Nx0 + 1) * WorldConstants.NavCellMeters; }
        }

        public double DepthMeters
        {
            get { return -TopNy * WorldConstants.NavCellMeters; }
        }

        public WorldPoint Center
        {
            get { return new WorldPoint((Nx0 + Nx1 + 1) * 0.5 * WorldConstants.NavCellMeters, TopNy * WorldConstants.NavCellMeters); }
        }
    }

    public struct BridgePlan
    {
        public bool HasStart;
        /// <summary>Deck columns after the ends that lie in ground were trimmed off (inclusive); Nx0 > Nx1 when nothing is left.</summary>
        public int Nx0;
        public int Nx1;
        public int TopNy;
        public double LengthMeters;
        public long Cost;
        public bool Valid;
        public string ReasonKey;
    }

    public sealed partial class GameWorld
    {
        public readonly List<Bridge> Bridges = new List<Bridge>();
        public int NextBridgeId = 1;
        /// <summary>Changes whenever a bridge is built or removed (the Build sheet and the map redraw on it).</summary>
        public int BridgesVersion;
        private byte bridgeMaterial = 255;

        /// <summary>The plank material's id, or 0 when the material table has none (old data: bridges cannot be built).</summary>
        public byte BridgeMaterial
        {
            get
            {
                if (bridgeMaterial == 255)
                {
                    byte id;
                    bridgeMaterial = Defs.Materials.TryIdOf("Bridge", out id) ? id : (byte)0;
                }
                return bridgeMaterial;
            }
        }

        /// <summary>A plank cell. Never generates a chunk (the pointer may be over rock nobody has seen): planks are only in loaded, modified chunks.</summary>
        public bool IsBridgeCell(long x, long y)
        {
            byte m = BridgeMaterial;
            if (m == 0 || Bridges.Count == 0)
            { return false; }
            TerrainChunk ch = Terrain.GetChunkOrNull(ChunkCoord.FromCell(x, y));
            if (ch == null || !ch.Loaded || ch.AllAir || !ch.Modified)
            { return false; }
            return ch.Cells[(int)(((y & WorldConstants.ChunkMask) << WorldConstants.ChunkShift) | (x & WorldConstants.ChunkMask))] == m;
        }

        /// <summary>Deck cells of a bridge span as a rect of cells (inclusive).</summary>
        public void BridgeCells(int nx0, int nx1, int topNy, out long x0, out long y0, out long x1, out long y1)
        {
            int thick = Math.Max(1, Math.Min(WorldConstants.NavCellSize, Defs.Balance.bridgeThicknessCells));
            x0 = (long)nx0 * WorldConstants.NavCellSize;
            x1 = (long)(nx1 + 1) * WorldConstants.NavCellSize - 1;
            y1 = (long)topNy * WorldConstants.NavCellSize - 1;
            y0 = y1 - thick + 1;
        }

        private void AddBridgeRects(List<long> rects)
        {
            for (int i = 0; i < Bridges.Count; i++)
            {
                Bridge b = Bridges[i];
                long x0;
                long y0;
                long x1;
                long y1;
                BridgeCells(b.Nx0, b.Nx1, b.TopNy, out x0, out y0, out x1, out y1);
                rects.Add(x0);
                rects.Add(y0);
                rects.Add(x1);
                rects.Add(y1);
            }
        }

        /// <summary>True if a bridge deck lies in the rect of nav cells (inclusive).</summary>
        public bool BridgeInNavRect(int nx0, int ny0, int nx1, int ny1)
        {
            for (int i = 0; i < Bridges.Count; i++)
            {
                Bridge b = Bridges[i];
                if (b.Nx0 <= nx1 && b.Nx1 >= nx0 && b.TopNy - 1 >= ny0 && b.TopNy - 1 <= ny1)
                { return true; }
            }
            return false;
        }

        /// <summary>The bridge whose deck (with a little slack for the pointer) holds the point, or null.</summary>
        public Bridge BridgeAt(double x, double y)
        {
            for (int i = 0; i < Bridges.Count; i++)
            {
                Bridge b = Bridges[i];
                double top = b.TopNy * WorldConstants.NavCellMeters;
                if (x >= b.Nx0 * WorldConstants.NavCellMeters && x <= (b.Nx1 + 1) * WorldConstants.NavCellMeters && y >= top - 0.3 && y <= top + 0.3)
                { return b; }
            }
            return null;
        }

        /// <summary>
        /// Plans a bridge from point a to point b: horizontal at a's height (snapped to 10 cm), over the columns between the
        /// two x positions. Ends that lie in ground are trimmed off, so a click on a ledge or a wall starts the deck where the
        /// air begins. Valid when the rest is open air, both ends have a standing place within bridgeEndReachMeters, nothing
        /// built and nobody is in the way, and the money is there. Never digs.
        /// </summary>
        public BridgePlan PlanBridge(WorldPoint a, WorldPoint b, bool hasStart)
        {
            return PlanBridge(a, b, hasStart, false);
        }

        /// <summary>ignoreMoney: the director plans before it pays; every other check applies.</summary>
        public BridgePlan PlanBridge(WorldPoint a, WorldPoint b, bool hasStart, bool ignoreMoney)
        {
            BalanceData bal = Defs.Balance;
            BridgePlan p = new BridgePlan();
            p.HasStart = hasStart;
            p.TopNy = (int)Math.Round(a.y / WorldConstants.NavCellMeters);
            int ca = NavGrid.NavOfMeters(a.x);
            int cb = NavGrid.NavOfMeters(hasStart ? b.x : a.x);
            p.Nx0 = Math.Min(ca, cb);
            p.Nx1 = Math.Max(ca, cb);
            if (BridgeMaterial == 0)
            {
                p.ReasonKey = "build.locked";
                return p;
            }
            if (p.TopNy > 0)
            {
                p.ReasonKey = "build.bridge_surface";
                return p;
            }
            // A span this long is refused before the columns are read (bounded work per frame while the pointer moves).
            int maxCols = (int)Math.Round(bal.bridgeMaxLengthMeters / WorldConstants.NavCellMeters);
            if (p.Nx1 - p.Nx0 + 1 > maxCols + 40)
            {
                SetLength(ref p);
                p.ReasonKey = "build.bridge_long";
                return p;
            }
            int spanX0 = p.Nx0;
            int spanX1 = p.Nx1;
            while (p.Nx0 <= p.Nx1 && DeckColumnSolid(p.Nx0, p.TopNy))
            {
                p.Nx0++;
            }
            while (p.Nx1 >= p.Nx0 && DeckColumnSolid(p.Nx1, p.TopNy))
            {
                p.Nx1--;
            }
            SetLength(ref p);
            if (p.Nx0 > p.Nx1)
            {
                // All of it lies in something solid: say so when that is a bridge already there.
                p.ReasonKey = BridgeInNavRect(spanX0, p.TopNy - 1, spanX1, p.TopNy - 1) ? "build.overlap" : "build.bridge_blocked";
                return p;
            }
            if (p.LengthMeters < bal.bridgeMinLengthMeters - 1e-6)
            {
                p.ReasonKey = "build.bridge_short";
                return p;
            }
            if (p.LengthMeters > bal.bridgeMaxLengthMeters + 1e-6)
            {
                p.ReasonKey = "build.bridge_long";
                return p;
            }
            long x0;
            long y0;
            long x1;
            long y1;
            BridgeCells(p.Nx0, p.Nx1, p.TopNy, out x0, out y0, out x1, out y1);
            // The end columns may be partly ground (a rough edge); everything between them must be open air.
            if (p.Nx1 - p.Nx0 >= 2 && !Terrain.IsRegionAllAir(x0 + WorldConstants.NavCellSize, y0, (int)(x1 - x0 + 1) - 2 * WorldConstants.NavCellSize, (int)(y1 - y0 + 1)))
            {
                p.ReasonKey = "build.bridge_blocked";
                return p;
            }
            if (!EndHasFooting(p.Nx0, p.TopNy, -1) || !EndHasFooting(p.Nx1, p.TopNy, 1))
            {
                p.ReasonKey = "build.bridge_ends";
                return p;
            }
            if (BridgeOverlapsStructure(p.Nx0, p.Nx1, p.TopNy))
            {
                p.ReasonKey = "build.overlap";
                return p;
            }
            if (BridgeHitsBody(p.Nx0, p.Nx1, p.TopNy))
            {
                p.ReasonKey = "build.bridge_body";
                return p;
            }
            if (!ignoreMoney && !Wallet.CanAfford(p.Cost))
            {
                p.ReasonKey = "build.no_money";
                return p;
            }
            p.Valid = true;
            return p;
        }

        /// <summary>Length from the columns, and the price: per metre with the length rounded up to 10 cm, at least the minimum.</summary>
        private void SetLength(ref BridgePlan p)
        {
            BalanceData bal = Defs.Balance;
            int cols = Math.Max(0, p.Nx1 - p.Nx0 + 1);
            p.LengthMeters = cols * WorldConstants.NavCellMeters;
            p.Cost = Math.Max(bal.bridgeMinCostCents, (cols * bal.bridgeCostPerMeterCents + 9) / 10);
        }

        /// <summary>True when every deck cell of the column is ground (the click was on a ledge or into a wall).</summary>
        private bool DeckColumnSolid(int nx, int topNy)
        {
            long x0;
            long y0;
            long x1;
            long y1;
            BridgeCells(nx, nx, topNy, out x0, out y0, out x1, out y1);
            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    if (!Terrain.IsSolid(x, y))
                    { return false; }
                }
            }
            return true;
        }

        /// <summary>
        /// Ground (or another bridge) within bridgeEndReachMeters past this end of the deck and of its height, the end column
        /// itself included (a rough edge): what a character steps on or holds to get on. Only the strip at deck level counts,
        /// so a ceiling over a deck that ends in mid-air does not. Read before the deck exists.
        /// </summary>
        private bool EndHasFooting(int endNx, int topNy, int side)
        {
            int reach = Math.Max(1, (int)Math.Round(Defs.Balance.bridgeEndReachMeters / WorldConstants.NavCellMeters));
            int from = side < 0 ? endNx - reach : endNx;
            int to = side < 0 ? endNx : endNx + reach;
            int deckRow = topNy - 1;
            for (int ny = deckRow - reach; ny <= deckRow + reach; ny++)
            {
                for (int nx = from; nx <= to; nx++)
                {
                    if (!Nav.IsOpenCell(nx, ny))
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>The deck (and the room to stand on it) against facilities with their foundations, lift spaces and other bridges.</summary>
        private bool BridgeOverlapsStructure(int nx0, int nx1, int topNy)
        {
            BalanceData bal = Defs.Balance;
            double left = nx0 * WorldConstants.NavCellMeters;
            double right = (nx1 + 1) * WorldConstants.NavCellMeters;
            double bottom = (topNy - 1) * WorldConstants.NavCellMeters;
            double top = topNy * WorldConstants.NavCellMeters + bal.agentHeightMeters;
            IList<Facility> all = Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                double fx0 = f.x - f.halfWidth;
                double fx1 = f.x + f.halfWidth;
                double fy0 = f.y - bal.foundationDepthMeters;
                if (f.kind != FacilityKind.WorkLamp && f.kind != FacilityKind.SupplyCrate)
                {
                    long cx0;
                    long cy0;
                    long cx1;
                    long cy1;
                    FoundationRect(f.kind, f.x, f.y, f.halfWidth, out cx0, out cy0, out cx1, out cy1);
                    fx0 = Math.Min(fx0, cx0 * WorldConstants.CellSize);
                    fx1 = Math.Max(fx1, (cx1 + 1) * WorldConstants.CellSize);
                    fy0 = Math.Min(fy0, cy0 * WorldConstants.CellSize);
                }
                double fy1 = f.y + Math.Max(bal.outpostHeightMeters, 2.5);
                if (left < fx1 && right > fx0 && bottom < fy1 && top > fy0)
                { return true; }
            }
            return BridgeInNavRect(nx0, topNy - 1, nx1, topNy - 1);
        }

        /// <summary>Someone's body is where the deck would go (it would be buried in planks).</summary>
        private bool BridgeHitsBody(int nx0, int nx1, int topNy)
        {
            BalanceData bal = Defs.Balance;
            double left = nx0 * WorldConstants.NavCellMeters;
            double right = (nx1 + 1) * WorldConstants.NavCellMeters;
            double top = topNy * WorldConstants.NavCellMeters;
            double bottom = top - Math.Max(1, bal.bridgeThicknessCells) * WorldConstants.CellSize;
            if (BodyIn(Player, left, right, bottom, top))
            { return true; }
            List<WorkerAgent> crew = Crew.Workers;
            for (int i = 0; i < crew.Count; i++)
            {
                if (BodyIn(crew[i], left, right, bottom, top))
                { return true; }
            }
            return false;
        }

        private bool BodyIn(Agent a, double left, double right, double bottom, double top)
        {
            double half = Nav.W * 0.5 * WorldConstants.NavCellMeters;
            double height = Nav.H * WorldConstants.NavCellMeters;
            AgentMotor m = a.Motor;
            return m.X + half > left + 1e-6 && m.X - half < right - 1e-6 && m.Y + height > bottom + 1e-6 && m.Y < top - 1e-6;
        }

        /// <summary>Pays and lays the planks: only open cells become deck, ground at a rough end stays as it was.</summary>
        public Bridge BuildBridge(BridgePlan p)
        {
            return BuildBridge(p, false);
        }

        /// <summary>auto: built by the crew automation (Bridge.AutoBuilt, saved).</summary>
        public Bridge BuildBridge(BridgePlan p, bool auto)
        {
            if (!p.Valid || !Wallet.TrySpend(p.Cost, SpendKind.Construction))
            { return null; }
            Bridge br = new Bridge();
            br.Id = NextBridgeId++;
            br.AutoBuilt = auto;
            br.Nx0 = p.Nx0;
            br.Nx1 = p.Nx1;
            br.TopNy = p.TopNy;
            br.PaidCents = p.Cost;
            Bridges.Add(br);
            byte mat = BridgeMaterial;
            long x0;
            long y0;
            long x1;
            long y1;
            BridgeCells(br.Nx0, br.Nx1, br.TopNy, out x0, out y0, out x1, out y1);
            Terrain.BeginBatch();
            try
            {
                for (long y = y0; y <= y1; y++)
                {
                    for (long x = x0; x <= x1; x++)
                    {
                        if (!Terrain.IsSolid(x, y))
                        {
                            Terrain.SetCell(x, y, mat);
                        }
                    }
                }
            }
            finally
            {
                // The batch's change notice closes the nav cells (paths, planner clusters and job rays follow it).
                Terrain.EndBatch();
            }
            AfterBridgesChanged();
            FreeBuriedAgents();
            return br;
        }

        /// <summary>Takes the planks away (the cells become air again) and refunds everything paid. Whoever stands on it falls.</summary>
        public void DemolishBridge(Bridge br)
        {
            if (br == null || !Bridges.Remove(br))
            { return; }
            Wallet.Refund(br.PaidCents, SpendKind.Construction);
            byte mat = BridgeMaterial;
            long x0;
            long y0;
            long x1;
            long y1;
            BridgeCells(br.Nx0, br.Nx1, br.TopNy, out x0, out y0, out x1, out y1);
            Terrain.BeginBatch();
            try
            {
                for (long y = y0; y <= y1; y++)
                {
                    for (long x = x0; x <= x1; x++)
                    {
                        if (Terrain.GetMaterial(x, y) == mat)
                        {
                            Terrain.RemoveCell(x, y);
                        }
                    }
                }
            }
            finally
            {
                Terrain.EndBatch();
            }
            AfterBridgesChanged();
        }

        /// <summary>Restores the bridge list from a save (its cells come with the terrain chunks).</summary>
        public void RestoreBridge(int id, int nx0, int nx1, int topNy, long paid)
        {
            RestoreBridge(id, nx0, nx1, topNy, paid, false);
        }

        public void RestoreBridge(int id, int nx0, int nx1, int topNy, long paid, bool auto)
        {
            Bridge br = new Bridge();
            br.AutoBuilt = auto;
            br.Id = id > 0 ? id : NextBridgeId;
            br.Nx0 = Math.Min(nx0, nx1);
            br.Nx1 = Math.Max(nx0, nx1);
            br.TopNy = topNy;
            br.PaidCents = paid;
            Bridges.Add(br);
            NextBridgeId = Math.Max(NextBridgeId, br.Id + 1);
            BridgesVersion++;
        }

        public void ClearBridges()
        {
            Bridges.Clear();
            NextBridgeId = 1;
            BridgesVersion++;
        }

        private void AfterBridgesChanged()
        {
            BridgesVersion++;
            UpdateFoundationRects();
            // Routes planned before the change may cross the old space: start over, as for a lift (the goal field too).
            Paths.ClearCache();
            InvalidateGoalField();
        }
    }
}
