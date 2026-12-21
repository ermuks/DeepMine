using System;

namespace DeepMine
{
    public struct OutpostPlan
    {
        public double X;
        public double Y;
        public long Cost;
        public bool Valid;
        public string ReasonKey;
        /// <summary>Ground (10 cm cells) the outpost digs out of its own space when built, and the fee for it (part of Cost, not refunded).</summary>
        public int DigNavCells;
        public long DigCost;
    }

    public sealed partial class GameWorld
    {
        public OutpostPlan PlanOutpost(WorldPoint p)
        {
            return PlanOutpost(p, false);
        }

        // Preview, validation and excavation must use the same inclusive room bounds.
        private void OutpostRoomNav(double x, double y, out int cx, out int floorRow, out int half, out int height)
        {
            BalanceData b = Defs.Balance;
            half = (int)Math.Ceiling(b.outpostWidthMeters * 0.5 / WorldConstants.NavCellMeters);
            height = (int)Math.Ceiling(b.outpostHeightMeters / WorldConstants.NavCellMeters);
            cx = NavGrid.NavOfMeters(x);
            floorRow = NavGrid.NavOfMeters(y);
        }

        /// <summary>The room an outpost digs (cells, inclusive): its width on its floor, outpostHeightMeters tall.</summary>
        public void OutpostRoomCells(double x, double y, out long x0, out long y0, out long x1, out long y1)
        {
            OutpostRoomNav(x, y, out int cx, out int floorRow, out int half, out int height);
            x0 = (long)(cx - half) * WorldConstants.NavCellSize;
            x1 = (long)(cx + half) * WorldConstants.NavCellSize - 1;
            y0 = (long)floorRow * WorldConstants.NavCellSize;
            y1 = (long)(floorRow + height) * WorldConstants.NavCellSize - 1;
        }

        /// <summary>ignoreMoney: the director plans before it pays; every other check applies.</summary>
        public OutpostPlan PlanOutpost(WorldPoint p, bool ignoreMoney)
        {
            return PlanOutpost(p, ignoreMoney, false);
        }

        /// <summary>
        /// ignoreWayIn: the room is already dug and its builders stand in it (the director's completion), so the solid way in
        /// beside it is not asked for again.
        /// </summary>
        public OutpostPlan PlanOutpost(WorldPoint p, bool ignoreMoney, bool ignoreWayIn)
        {
            return PlanOutpost(p, ignoreMoney, ignoreWayIn, 200);
        }

        /// <summary>maxDown: how far the standing-place search looks down through open air (nav rows).</summary>
        public OutpostPlan PlanOutpost(WorldPoint p, bool ignoreMoney, bool ignoreWayIn, int maxDown)
        {
            int nx;
            int ny;
            if (!FindStandNodeNear(p.x, p.y, maxDown, out nx, out ny))
            {
                OutpostPlan none = new OutpostPlan();
                none.Cost = Defs.Balance.outpostCostCents;
                none.ReasonKey = "build.blocked";
                return none;
            }
            WorldPoint foot = Nav.FootOf(nx, ny);
            return PlanOutpostAt(Math.Round(foot.x / WorldConstants.NavCellMeters) * WorldConstants.NavCellMeters, foot.y, ignoreMoney, ignoreWayIn);
        }

        /// <summary>
        /// An outpost whose floor is given (stage 3b: the director carves a sale point into the shaft wall at the face, where
        /// no standing place exists yet): every check of PlanOutpost but the snap to a standing place.
        /// </summary>
        public OutpostPlan PlanOutpostAt(double floorX, double floorY, bool ignoreMoney, bool ignoreWayIn)
        {
            OutpostPlan o = new OutpostPlan();
            BalanceData b = Defs.Balance;
            o.Cost = b.outpostCostCents;
            o.X = floorX;
            o.Y = floorY;
            if (Upgrades.Level("build.outpost") <= 0)
            {
                o.ReasonKey = "build.locked";
                return o;
            }
            if (o.Y > -1.0)
            {
                o.ReasonKey = "build.underground_only";
                return o;
            }
            OutpostRoomNav(o.X, o.Y, out int cx, out int floorRow, out int half, out int height);
            // Ground in the way is dug out when the outpost is built (for a fee), and the outpost makes its own floor
            // (RestoreFoundations): rough, sloped or missing ground never blocks it.
            for (int y = floorRow; y < floorRow + height; y++)
            {
                for (int x = cx - half; x < cx + half; x++)
                {
                    if (!Nav.IsOpenCell(x, y))
                    {
                        o.DigNavCells++;
                    }
                }
            }
            o.DigCost = o.DigNavCells * b.liftDigCostPerNavCellCents;
            o.Cost += o.DigCost;
            // The outpost digs its room and fills its foundation: neither may take a bridge's deck.
            if (BridgeInNavRect(cx - half, floorRow - (int)Math.Ceiling(b.foundationDepthMeters / WorldConstants.NavCellMeters), cx + half - 1, floorRow + height - 1))
            {
                o.ReasonKey = "build.overlap";
                return o;
            }
            for (int i = 0; i < Facilities.All.Count; i++)
            {
                Facility f = Facilities.All[i];
                if (Math.Abs(f.x - o.X) < f.halfWidth + b.outpostWidthMeters * 0.5 && Math.Abs(f.y - o.Y) < 2.5)
                {
                    o.ReasonKey = "build.overlap";
                    return o;
                }
                if (f.kind == FacilityKind.WorkLamp || f.kind == FacilityKind.SupplyCrate)
                { continue; }
                // Neither building may stand in, or have its floor made inside, the other's room or foundation.
                long fx0;
                long fy0;
                long fx1;
                long fy1;
                FoundationRect(f.kind, f.x, f.y, f.halfWidth, out fx0, out fy0, out fx1, out fy1);
                long nx0;
                long ny0;
                long nx1;
                long ny1;
                FoundationRect(FacilityKind.Outpost, o.X, o.Y, b.outpostWidthMeters * 0.5, out nx0, out ny0, out nx1, out ny1);
                long roomCells = (long)Math.Ceiling(Math.Max(b.outpostHeightMeters, 2.5) / WorldConstants.CellSize);
                if (nx0 <= fx1 && nx1 >= fx0 && ny0 <= fy1 + roomCells && ny1 + roomCells >= fy0)
                {
                    o.ReasonKey = "build.overlap";
                    return o;
                }
            }
            long rx0;
            long ry0;
            long rx1;
            long ry1;
            OutpostRoomCells(o.X, o.Y, out rx0, out ry0, out rx1, out ry1);
            long ox0;
            long oy0;
            long ox1;
            long oy1;
            FoundationRect(FacilityKind.Outpost, o.X, o.Y, b.outpostWidthMeters * 0.5, out ox0, out oy0, out ox1, out oy1);
            // The floor and the ways in on both sides must be real rock: a cave under them leaves a thin slab.
            long strip = (long)Math.Round(0.6 / WorldConstants.CellSize);
            long depth = (long)Math.Round(0.3 / WorldConstants.CellSize);
            if (RectHasCaveCell(ox0, oy0, ox1, oy1) || RectHasCaveCell(rx0 - strip, ry0 - depth, rx0 - 1, ry0 - 1) || RectHasCaveCell(rx1 + 1, ry0 - depth, rx1 + strip, ry0 - 1))
            {
                o.ReasonKey = "build.cave_floor";
                return o;
            }
            if (!ignoreWayIn && !MostlySolid(rx0 - strip, ry0 - depth, rx0 - 1, ry0 - 1) && !MostlySolid(rx1 + 1, ry0 - depth, rx1 + strip, ry0 - 1))
            {
                o.ReasonKey = "build.no_landing";
                return o;
            }
            if (!ignoreMoney && !Wallet.CanAfford(o.Cost))
            {
                o.ReasonKey = "build.no_money";
                return o;
            }
            o.Valid = true;
            return o;
        }

        /// <summary>True if any cave cell lies in the rect of cells (sampled every 2 cm; caves are blobs of a metre or more).</summary>
        public bool RectHasCaveCell(long x0, long y0, long x1, long y1)
        {
            if (!Generator.RectMayHaveCave(x0, y0, x1, y1))
            { return false; }
            for (long y = y0; y <= y1; y += 2)
            {
                for (long x = x0; x <= x1; x += 2)
                {
                    if (Generator.IsCaveCell(x, y))
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>At least half of the rect of cells is solid now (sampled every 5 cm): a floor to walk in on.</summary>
        private bool MostlySolid(long x0, long y0, long x1, long y1)
        {
            int solid = 0;
            int total = 0;
            for (long y = y0 + 2; y <= y1; y += 5)
            {
                for (long x = x0 + 2; x <= x1; x += 5)
                {
                    total++;
                    if (Terrain.IsSolid(x, y))
                    {
                        solid++;
                    }
                }
            }
            return total > 0 && solid * 2 >= total;
        }

        public Facility BuildOutpost(OutpostPlan o)
        {
            return BuildOutpost(o, false);
        }

        /// <summary>auto: built by the crew automation (Facility.auto, saved).</summary>
        public Facility BuildOutpost(OutpostPlan o, bool auto)
        {
            if (!o.Valid || !Wallet.TrySpend(o.Cost, SpendKind.Construction))
            { return null; }
            BalanceData b = Defs.Balance;
            if (o.DigNavCells > 0)
            {
                OutpostRoomCells(o.X, o.Y, out long x0, out long y0, out long x1, out long y1);
                ExcavateAndTidy(x0, y0, x1, y1);
            }
            // The digging fee is spent for good; demolition refunds the outpost itself.
            Facility f = Facilities.Add(FacilityKind.Outpost, o.X, o.Y, b.outpostWidthMeters * 0.5 - 0.2, o.Cost - o.DigCost, 0);
            f.auto = auto;
            f.lastSaleAt = Math.Max(1e-3, Clock.SimTime);
            Facilities.Add(FacilityKind.WorkLamp, o.X + b.outpostWidthMeters * 0.5 + 0.3, o.Y, 0.2, 0, 0);
            RestoreFoundations();
            Paths.ClearCache();
            return f;
        }

        public void DemolishOutpost(Facility f)
        {
            if (f == null || f.kind != FacilityKind.Outpost)
            { return; }
            Wallet.Refund(f.paidCents, SpendKind.Construction);
            Facilities.Remove(f);
            // The foundation goes with the building. It may hold ground that was put back for free when the outpost
            // was built: left behind it could be mined and sold, over and over.
            long x0;
            long y0;
            long x1;
            long y1;
            FoundationRect(f.kind, f.x, f.y, f.halfWidth, out x0, out y0, out x1, out y1);
            Excavate(x0, y0, x1, y1);
            RestoreFoundations();
            Paths.ClearCache();
        }
    }
}
