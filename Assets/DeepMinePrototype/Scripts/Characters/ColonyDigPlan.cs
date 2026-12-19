using System;

namespace DeepMine
{
    /// <summary>
    /// A shared heading for an expedition. The miners still have to walk to an actual stand, see
    /// the rock, reserve it and strike it. Nothing here creates air or reads buried material.
    /// </summary>
    internal sealed class ColonyDigPlan
    {
        private readonly GameWorld world;
        private readonly int[] rank = new int[WorldConstants.MaxMaterials];
        private const int JoinGap = 24; // 2.4 m in navigation steps
        private const int ShoulderRadius = 32;
        private const double SearchSpan = ShoulderRadius * WorldConstants.NavCellMeters;
        private int run = -1;
        private long startY;
        private int frontX, frontY = int.MaxValue;
        internal int WorkedSide { get; private set; }

        // Remember actual mining stands down the shaft. Upper side jobs must
        // not overwrite the way down when everybody has just sold a load.
        private struct Stand { public int X, Y; }
        // A seller may still be at a much older post. Keep the whole kilometre.
        private readonly Stand[] shaft = new Stand[256];
        private int deepestStand;
        private double nextRelief;

        internal void ObserveStand(int x, int y)
        {
            if (!world.ContinuousMining || y >= 0 || y > deepestStand + 40) return;
            int index = (-y / 40) % shaft.Length;
            if (shaft[index].Y > y) shaft[index] = new Stand { X = x, Y = y };
            if (y < deepestStand) deepestStand = y;
            nextRelief = world.Clock.SimTime + 24;
        }

        // Rejoining from the office uses the same occupied grips as the crew.
        // Freeze the destination on entry. A miner moving ahead during transit
        // must never turn a trip to work into an endless follow command.
        internal bool PlayerJoinLeg(int start, ref int destination, out int x, out int y)
        {
            x = y = 0;
            if (destination == 0)
            {
                if (start - deepestStand < 120) return false;
                destination = deepestStand;
            }
            int best = start;
            foreach (var grip in shaft)
            {
                if (grip.Y >= best || grip.Y < destination ||
                    start - grip.Y > world.Paths.FlatFallbackNav / 2 ||
                    !world.Nav.IsValidNode(grip.X, grip.Y)) continue;
                var feet = world.Nav.FootOf(grip.X, grip.Y);
                if (world.Magma.HotPassage(feet.x, feet.y, 1) ||
                    world.Magma.Reaches(feet.x, feet.y)) continue;
                best = grip.Y;
                x = grip.X;
            }
            y = best;
            return best < start;
        }

        private bool TryRelief(WorkerAgent a)
        {
            if (!world.ContinuousMining || world.Clock.SimTime < nextRelief ||
                world.StageCleared || a.IsCartDriver || a.IsPorter || !a.Backpack.IsEmpty ||
                a.Motor.Ny - deepestStand < 120) return false;

            // Stagger return trips. Target the last occupied, still legal
            // footprint, not a buried record cell or a guessed ore deposit.
            nextRelief = world.Clock.SimTime + 4;
            var end = shaft[(-deepestStand / 40) % shaft.Length];
            int x = end.X, y = end.Y;
            if (!world.Nav.IsValidNode(x, y) || !world.ApproachWorkFace(a, ref x, ref y, ShoulderRadius) ||
                Unsafe(world.Nav.FootOf(x, y)) || a.Motor.Ny - y < JoinGap) return false;
            a.WideFan = false;
            a.FollowShaft = true;
            a.WorkNx = x;
            a.WorkNy = y;
            a.HasWorkSpot = true;
            return true;
        }

        internal bool NextShaftStand(WorkerAgent a, ref int nx, ref int ny)
        {
            int start = a.Motor.Ny;
            if (start - ny <= world.Paths.FlatFallbackNav / 2) return false;
            // Intermediate positions have to lower the miner on every leg.
            int best = start - 32, x = nx;
            foreach (var s in shaft)
            {
                if (s.Y >= best || s.Y <= ny || start - s.Y > world.Paths.FlatFallbackNav / 2 ||
                    !world.Nav.IsValidNode(s.X, s.Y) || Unsafe(world.Nav.FootOf(s.X, s.Y))) continue;
                best = s.Y;
                x = s.X;
            }
            if (best == start - 32)
            {
                var p = world.Nav.FootOf(nx, ny);
                return TryShaftLeg(a, p.x, p.y, ref nx, ref ny);
            }
            nx = x;
            ny = best;
            return true;
        }

        internal void ResetShaft()
        {
            Array.Clear(shaft, 0, shaft.Length);
            deepestStand = 0;
            nextRelief = 0;
            run = -1;
        }

        internal void ClearSignHint() => WorkedSide = 0;

        public ColonyDigPlan(GameWorld w)
        {
            world = w;
            if (!w.StageRules) return;
            // Rank by the value a fixed weight of backpack can hold. Equal prices share a
            // rank. There are fewer than MaxMaterials different prices, including gaps in ids.
            MaterialDef[] materials = w.Defs.Materials.ById;
            foreach (MaterialDef m in materials)
            {
                if (m == null || m.Id == WorldConstants.Air) continue;
                foreach (MaterialDef other in materials)
                {
                    if (other != null && (decimal)other.SellCents * m.MassGrams < (decimal)m.SellCents * other.MassGrams)
                        rank[m.Id]++;
                }
            }
        }

        public static bool Applies(WorkerAgent a)
        {
            return a.StageGate && !a.ManualOrder && !a.Directed && !a.HasZone &&
                (a.Order == WorkOrderMode.Downward || a.Order == WorkOrderMode.Auto);
        }

        public void Begin(WorkerAgent a)
        {
            if (!world.StageRules || run == world.StageRuns) return;
            run = world.StageRuns;
            ClearSignHint();
            startY = DMath.CellOfMeters(a.AnchorY);
            frontY = int.MaxValue;
            if (world.StageDeepCellY >= startY - 150) return;

            // A saved strike marks the rock, not the feet. Resume from a
            // nearby open stand, subject to the normal path and hazard checks.
            world.Nav.NodeOfFoot(world.StageDeepCellX * WorldConstants.CellSize,
                (world.StageDeepCellY + 20) * WorldConstants.CellSize, out int nx, out int ny);
            if (world.Nav.FindNearestValid(nx, ny, 12, out int rx, out int ry) &&
                world.ApproachFrom(a, ref rx, ref ry, 20))
            {
                frontX = rx;
                frontY = ry;
                ObserveStand(rx, ry);
            }
        }

        internal void NotePlayerLead(Agent a)
        {
            if (run != world.StageRuns || world.StageCleared || world.CrewOrderNow != CrewOrder.Down ||
                a.Motor.Airborne || a.Motor.Ny >= 0 || frontY - (long)a.Motor.Ny < JoinGap ||
                !world.Nav.IsValidNode(a.Motor.Nx, a.Motor.Ny)) return;
            frontX = a.Motor.Nx;
            frontY = a.Motor.Ny;
        }

        public void NoteStrike(WorkerAgent a)
        {
            // Report an actual cut, never a supposed safe route. The first
            // working flank remains the landmark while the pointer moves.
            if (world.SignPlaced && WorkedSide == 0)
            {
                double dx = a.Motor.X - (world.SignX + .5) * WorldConstants.CellSize;
                double dy = a.Motor.Y - (world.SignY + .5) * WorldConstants.CellSize;
                if (dy < 0 && dy >= -2 * SearchSpan && Math.Abs(dx) <= 2 * SearchSpan &&
                    Math.Abs(dx) > world.SignRadiusCells * WorldConstants.CellSize)
                    WorkedSide = Math.Sign(dx);
            }
            if (!Applies(a) || a.WideFan || a.Motor.Ny >= frontY) return;
            frontX = a.Motor.Nx;
            frontY = a.Motor.Ny;
        }

        // Rejoin the deepest known face only between jobs. The normal
        // job search and reservations choose the actual rock from there.
        public bool TryJoin(WorkerAgent a, int fromNy)
        {
            if (!Applies(a) || world.CrewOrderNow != CrewOrder.Down) return false;
            if (TryRelief(a)) return true;
            if (a.WideFan || frontY == int.MaxValue || fromNy - frontY < JoinGap ||
                a.LastJoinNy - (long)frontY < JoinGap ||
                (a.LastJoinNy != int.MaxValue && a.NoWorkStreak == 0)) return false;
            int x = frontX, y = frontY;
            WorldPoint feet = world.Nav.FootOf(x, y);
            bool posted = world.SignOverlaps(feet.x, feet.y, world.Defs.Balance.reachMeters);
            if (posted || Unsafe(feet))
            {
                // Keep the crew at the working depth when the old standing
                // point itself is off limits. The planner still owns the walk.
                if (!TryFlank(a, feet, posted, out x, out y)) return false;
            }
            else if (!world.Nav.IsValidNode(x, y) || !world.ApproachFrom(a, ref x, ref y, 20) ||
                     Unsafe(world.Nav.FootOf(x, y))) return false;
            a.LastJoinNy = frontY;
            a.WorkNx = x;
            a.WorkNy = y;
            a.HasWorkSpot = true;
            return true;
        }

        private bool Unsafe(WorldPoint p) => world.CrewBarrier.Contains(p.x, p.y) ||
            world.Magma.HotPassage(p.x, p.y) || world.Magma.Reaches(p.x, p.y) ||
            world.TryCrewAccident(p, out _);

        private bool TryFlank(WorkerAgent a, WorldPoint origin, bool posted, out int x, out int y)
        {
            // Approach the upper shoulders, not the far side of the obstacle.
            // Keep the same preference for the round trip even as the deepest
            // strike moves left and right. Only switch if that side is closed.
            if (!posted && world.TryCrewAccident(origin, out var accident)) origin = accident;
            double middle = posted ? (world.SignX + .5) * WorldConstants.CellSize : origin.x;
            double level = posted ? (world.SignY + .5) * WorldConstants.CellSize : origin.y;
            double halfBody = world.Defs.Balance.agentWidthMeters * .5;
            double margin = (posted ? world.SignRadiusCells : GameWorld.AccidentHalfWidth) * WorldConstants.CellSize + halfBody;
            double top = (posted ? world.SignRadiusCells : GameWorld.AccidentTop) * WorldConstants.CellSize + halfBody;
            int side = (a.Id & 1) == 0 ? -1 : 1;
            for (int i = 0; i < 2; i++, side = -side)
            {
                double goalX = middle + side * (margin + world.Defs.Balance.reachMeters);
                world.Nav.NodeOfFoot(goalX, level + top, out int nx, out int ny);
                if (!world.ApproachWorkFace(a, ref nx, ref ny, ShoulderRadius) ||
                    !world.Nav.IsValidNode(nx, ny) || Unsafe(world.Nav.FootOf(nx, ny))) continue;
                x = nx;
                y = ny;
                return true;
            }
            x = y = 0;
            return false;
        }

        // Leave room for lateral turns within the ordinary flat-search budget.
        private double LegMeters => world.Paths.FlatFallbackNav * WorldConstants.NavCellMeters * .5;

        internal bool DescendingNearSign(WorkerAgent a, int nx, int ny)
        {
            if (!world.SignPlaced || a.State != WorkerState.ReturningToWork ||
                a.Motor.Ny <= ny || a.Motor.Ny - ny > world.Paths.FlatFallbackNav / 2) return false;
            var target = world.Nav.FootOf(nx, ny);
            return world.SignOverlaps(target.x, target.y, 2 * SearchSpan);
        }

        internal bool TryApproachSign(WorkerAgent a, ref int nx, ref int ny)
        {
            double level = (world.SignY + .5) * WorldConstants.CellSize;
            double rim = level + world.SignRadiusCells * WorldConstants.CellSize;
            // The intermediate stand must make progress and stay on the
            // approach side. Never divert a separate shaft towards a sign.
            double center = (world.SignX + .5) * WorldConstants.CellSize;
            WorldPoint target = world.Nav.FootOf(nx, ny);
            if (a.Motor.Y - rim <= 2 * SearchSpan || target.y > rim + SearchSpan ||
                Math.Abs(target.x - center) > 2 * SearchSpan ||
                a.Motor.Y - target.y <= LegMeters) return false;
            return TryShaftLeg(a, center, rim + SearchSpan, ref nx, ref ny);
        }

        // If the sign invalidates a long drop, the unrestricted cluster path
        // can be much longer than one constrained search. Rejoin the actual
        // open shaft partway along it. The motor still walks every step.
        internal bool TryShaftLeg(WorkerAgent a, double endX, double endY, ref int nx, ref int ny)
        {
            double dy = endY - a.Motor.Y;
            if (Math.Abs(dy) <= 2 * SearchSpan) return false;
            double t = Math.Min(1, LegMeters / Math.Abs(dy));
            world.Nav.NodeOfFoot(a.Motor.X + (endX - a.Motor.X) * t, a.Motor.Y + dy * t, out int x, out int y);
            if (!world.ApproachWorkFace(a, ref x, ref y, 2 * ShoulderRadius) || !world.Nav.IsValidNode(x, y)) return false;
            var point = world.Nav.FootOf(x, y);
            if ((point.y - a.Motor.Y) * Math.Sign(dy) < SearchSpan || Unsafe(point)) return false;
            nx = x;
            ny = y;
            return true;
        }

        // Check the actual miner's ragged outline. A hit centred on ordinary
        // stone can open a neighbouring seam just as a hit on the shell can.
        internal bool BreaksIntoMelt(WorkerAgent miner, long x, long y, byte material)
        {
            if (!world.Generator.MagmaEnabled) return false;
            if (material == world.Generator.MagmaMaterial) return true;
            int size = world.DigDiameterCm(miner.RangeLevel, false);
            if (y - size > -world.Generator.MagmaMinDepthCells && material != world.Generator.MagmaShellMaterial) return false;
            var shape = MiningTargeting.BuildShape(world, miner, null, x, y);
            return StageDigAim.OpensMagma(world, miner, shape);
        }

        public bool Score(WorkerAgent a, long x, long y, byte material, out double score)
        {
            if ((world.SignPlaced && world.CrewBarrier.Contains((x+.5)*WorldConstants.CellSize,(y+.5)*WorldConstants.CellSize)) ||
                BreaksIntoMelt(a, x, y, material) || world.KnownCrewHazard(x, y))
            {
                score = double.MinValue;
                return false;
            }
            StaffGear role = world.Crew.DigRole(a);
            if (role != StaffGear.None)
            {
                score = world.Crew.GearScore(a, role, x, y, material, rank[material]);
                return true;
            }
            // Once descent is blocked, pick the richest exposed face with a
            // short haul. Never look beyond the rays that actually hit ground.
            if (world.CrewOrderNow == CrewOrder.Ore ||
                (world.CrewOrderNow != CrewOrder.Rally && (world.StageCleared || a.WideFan || a.FrontTries > 0)))
            {
                Facility sale = world.StageSalePoint;
                double haul = Math.Abs(x * WorldConstants.CellSize - sale.x) + Math.Abs(y * WorldConstants.CellSize - sale.y);
                score = rank[material] * 4.0 - Math.Min(3.5, haul * .025);
                // Follow a vein's lower edge rather than scraping the ceiling
                // above the post. Eight metres offset one price rank.
                if (world.CrewOrderNow == CrewOrder.Ore && !world.StageCleared)
                    score += .005 * (startY - y);
                return true;
            }
            if (world.CrewOrderNow == CrewOrder.Rally)
            {
                // Clear the indicated pocket; take progressively deeper bites
                // instead of permanently crowding the player's feet.
                double extra = Math.Max(0, Math.Abs(x - world.CrewRallyX) - 75);
                score = -extra * 2 - Math.Max(0, y - world.CrewRallyY) * 2 - y + rank[material] * .4;
                return true;
            }
            // One centimetre outranks every price. Distance and travel together cost
            // less than one rank, including for very long walks to the face.
            long offset = Math.Abs(x - DMath.CellOfMeters(a.Motor.X));
            score = -y * WorldConstants.MaxMaterials + rank[material] - Math.Min(offset, 2000) * 0.0003;
            return true;
        }
    }
}
