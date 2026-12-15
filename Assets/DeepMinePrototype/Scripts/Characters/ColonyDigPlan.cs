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
        // Distances used by the motor are navigation steps (10 cm), the layout uses cm.
        private const int JoinGap = 24;
        private const int MaxBranchLag = 140;
        private int run = -1;
        private long startY;
        private long startX;
        private struct Face
        {
            public int Nx;
            public int Ny;
        }
        private Face[] faces = Array.Empty<Face>();
        private int spacing;
        private int radius;
        private int lead;
        private int wings;
        private int[] entries;
        private int entryCount;

        // A horizontal slice every navigation step. Adjacent tunnels split and
        // meet at different depths, leaving rock between the workings.
        private struct Slice
        {
            public int Center;
            public int HalfWidth;
        }

        private Slice[] slices = Array.Empty<Slice>();
        private int[] centers = Array.Empty<int>();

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

        public bool UsesCorridors(WorkerAgent a)
        {
            return Applies(a) && !world.StageCleared && !a.WideFan && a.FrontTries == 0 &&
                a.NoWorkStreak < CrewManager.StageRecoverAfter && slices.Length > 0;
        }

        public void Begin(WorkerAgent a)
        {
            if (!world.StageRules || run == world.StageRuns) return;
            run = world.StageRuns;
            startX = (long)Math.Round(a.AnchorX * WorldConstants.CellsPerMeter);
            startY = (long)Math.Round(a.AnchorY * WorldConstants.CellsPerMeter);
            bool resume = false;
            if (world.StageDeepCellY < startY - 150)
            {
                // The save records a strike, not a legal standing position. Use open ground
                // just above the old cut, then let the normal path query prove connectivity.
                int nx, ny;
                world.Nav.NodeOfFoot(world.StageDeepCellX * WorldConstants.CellSize,
                    (world.StageDeepCellY + 20) * WorldConstants.CellSize, out nx, out ny);
                if (world.Nav.FindNearestValid(nx, ny, 12, out int rx, out int ry))
                {
                    resume = true;
                    startX = (long)Math.Round(world.Nav.FootOf(rx, ry).x * WorldConstants.CellsPerMeter);
                    startY = world.StageDeepCellY;
                }
            }

            int[] sizes = world.Stage.digSizes;
            int diameter = sizes[Math.Max(0, Math.Min(a.RangeLevel, sizes.Length - 1))];
            radius = (diameter + 1) / 2;
            spacing = 160 + diameter * 5 / 2;
            wings = Math.Min(8, Math.Max(1, world.Crew.Count / 16));
            lead = wings;
            faces = new Face[wings * 2 + 1];
            for (int i = 0; i < faces.Length; i++) faces[i].Ny = int.MaxValue;
            entries = new int[faces.Length];
            entryCount = 0;
            int count = (int)Math.Max(1, (startY - world.StageFloorCellY) / WorldConstants.NavCellSize + 1);
            slices = new Slice[count];
            centers = new int[count * faces.Length];
            for (int i = 0; i < count; i++)
            {
                double d = i * WorldConstants.NavCellSize / (double)spacing;
                double phase = world.StageNumber * 2.4;
                int center = (int)(spacing * (0.36 * (Math.Sin(d * 0.8 + phase) - Math.Sin(phase)) + 0.12 * Math.Sin(d * 2.1)));
                slices[i] = new Slice
                {
                    Center = center, HalfWidth = (int)((26 + diameter * 0.96) * (1 + 0.24 * Math.Cos(d * 3.2 + phase)))
                };
                for (int k = -wings; k <= wings; k++)
                {
                    double bend = k == 0 ? 0 : 0.43 * Math.Sin(d * 1.85 + k * 2.1);
                    centers[i * faces.Length + k + wings] = center + (int)(spacing * (k + bend));
                }
            }

            for (int i = 0; i < faces.Length; i++)
            {
                if (!resume) continue;
                long x = startX + centers[i];
                // Only inspect a handful of stands in the already-open mine.
                for (int rise = 20; rise <= 500; rise += 30)
                {
                    if (!world.Terrain.SimMade(ChunkCoord.FromCell(x, startY + rise), false)) continue;
                    world.Nav.NodeOfFoot(x * WorldConstants.CellSize, (startY + rise) * WorldConstants.CellSize, out int nx, out int ny);
                    if (!world.Nav.IsValidNode(nx, ny)) continue;
                    faces[i] = new Face { Nx = nx, Ny = ny };
                    entries[entryCount++] = i;
                    if (ny < faces[lead].Ny) lead = i;
                    break;
                }
            }
        }

        public void NoteStrike(WorkerAgent a)
        {
            if (!Applies(a) || a.WideFan || faces.Length == 0) return;
            int i = Nearest(a.JobCellX - startX, startY - a.JobCellY, out _, out _);
            if (a.Motor.Ny < faces[i].Ny)
            {
                faces[i] = new Face { Nx = a.Motor.Nx, Ny = a.Motor.Ny };
                if (faces[i].Ny < faces[lead].Ny) lead = i;
            }
        }

        // A separate, bounded catch-up route, never a new path request every time the lead
        // changes. A failed route falls back to local work and the existing recovery process.
        public bool TryJoin(WorkerAgent a, int fromNy)
        {
            if (!Applies(a) || a.WideFan || faces.Length == 0) return false;
            // A brief gap between strikes is normal. Finish searching this branch before
            // walking over to another one, even if the latter just pulled ahead.
            if (a.LastJoinNy != int.MaxValue && a.NoWorkStreak == 0) return false;
            Face front = faces[lead];
            if (front.Ny == int.MaxValue || fromNy - front.Ny < JoinGap || a.LastJoinNy - (long)front.Ny < JoinGap) return false;
            // Spread arrivals over the active branches. Stragglers join the lead when their
            // own branch is exhausted or too far above the rest.
            int branch = a.HasWorkSpot ? Nearest(a.JobCellX - startX, startY - a.JobCellY, out _, out _)
                : entryCount > 0 ? entries[a.Id % entryCount] : a.Id % faces.Length;
            Face target = faces[branch];
            if (target.Ny == int.MaxValue || target.Ny - front.Ny > MaxBranchLag ||
                !world.Nav.IsValidNode(target.Nx, target.Ny)) target = front;
            if (fromNy - target.Ny < JoinGap) return false;
            if (!world.Nav.IsValidNode(target.Nx, target.Ny)) return false;
            WorldPoint feet = world.Nav.FootOf(target.Nx, target.Ny);
            if (world.Magma.Reaches(feet.x, feet.y)) return false;
            a.LastJoinNy = front.Ny;
            a.WorkNx = target.Nx;
            a.WorkNy = target.Ny;
            a.HasWorkSpot = true;
            return true;
        }

        private int Nearest(long dx, long depth, out long nearest, out Slice slice)
        {
            int row = (int)Math.Max(0L, Math.Min(slices.Length - 1L, depth / WorldConstants.NavCellSize));
            slice = slices[row];
            int lane = Math.Max(0, Math.Min(faces.Length - 1, wings + (int)Math.Round((dx - slice.Center) / (double)spacing)));
            nearest = long.MaxValue;
            int best = lane;
            for (int k = Math.Max(0, lane - 1); k <= Math.Min(faces.Length - 1, lane + 1); k++)
            {
                long d = Math.Abs(dx - centers[row * faces.Length + k]);
                if (d >= nearest) continue;
                nearest = d;
                best = k;
            }
            return best;
        }

        // The crust is also a valuable ore in its own right. On contact, check a few
        // points inside the planned cut for melt. Never load a chunk to do this.
        private bool MeltAt(long x, long y)
        {
            TerrainChunk ch = world.Terrain.GetChunkOrNull(ChunkCoord.FromCell(x, y));
            return ch != null && ch.Loaded && !ch.AllAir && world.Terrain.GetMaterial(x, y) == world.Generator.MagmaMaterial;
        }

        public bool BreaksIntoMelt(long x, long y, byte material)
        {
            if (!world.Generator.MagmaEnabled) return false;
            if (material == world.Generator.MagmaMaterial) return true;
            if (material != world.Generator.MagmaShellMaterial) return false;
            // Ragged tools can extend out to 1.16 times the nominal radius (MiningShape.Bounds).
            int rim = (int)Math.Ceiling(radius * 1.16) + 1;
            int d = rim * 7 / 10;
            return MeltAt(x, y - radius) || MeltAt(x, y - rim) || MeltAt(x - d, y - d) || MeltAt(x + d, y - d) ||
                MeltAt(x - rim, y) || MeltAt(x + rim, y) || MeltAt(x - d, y + d) || MeltAt(x + d, y + d) || MeltAt(x, y + rim);
        }

        public bool Score(WorkerAgent a, long x, long y, byte material, out double score)
        {
            if (BreaksIntoMelt(x, y, material))
            {
                score = double.MinValue;
                return false;
            }
            long dx = x - startX;
            long offset = Math.Abs(dx);
            // At the goal the only productive direction may be along the floor. A scout or a
            // worker sent to a recovery stand must also be able to work beyond the pattern.
            if (y > world.Rights.FloorCellY + 80 && UsesCorridors(a))
            {
                long depth = startY - y;
                Nearest(dx, depth, out long nearest, out Slice s);
                offset = Math.Abs(dx - s.Center);
                // The common entrance flares out so a group can start side by side.
                if (nearest > s.HalfWidth && !(depth < 25 && offset <= 360))
                {
                    score = double.MinValue;
                    return false;
                }
            }
            // One centimetre outranks every price. Distance and travel together cost
            // less than one rank, including for very long walks to the face.
            score = -y * WorldConstants.MaxMaterials + rank[material] - Math.Min(offset, 2000) * 0.0003;
            return true;
        }
    }
}
