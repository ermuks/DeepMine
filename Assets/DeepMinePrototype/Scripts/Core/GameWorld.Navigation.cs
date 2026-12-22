using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum RecallResult
    {
        Done,
        /// <summary>Not bought yet.</summary>
        Locked,
        /// <summary>Already standing at the camp with nothing to do: pressing again changes nothing.</summary>
        AtCamp,
        /// <summary>Unloading at a sale point: the sale finishes first.</summary>
        Busy
    }

    public sealed partial class GameWorld
    {
        public PathQuery NewQuery(Agent a, int priority)
        {
            PathQuery q = new PathQuery();
            if (a is WorkerAgent) q.Barrier = StageRules ? CrewBarrier.WithCrewHeat(this) : CrewBarrier;
            q.StartNx = a.Motor.Nx;
            q.StartNy = a.Motor.Ny;
            q.WalkSpeed = a.WalkSpeed;
            q.ClimbSpeed = a.ClimbSpeed;
            q.Priority = priority;
            if (a.Backpack != null)
            {
                q.JumpClass = JumpPhysics.ClassOf(a.Backpack.MassGrams, a.Backpack.CapacityGrams);
            }
            q.AllowJumps = Clock.SimTime >= a.Motor.NoJumpUntil;
            return q;
        }

        /// <summary>Fastest reachable sale point (HQ or any outpost) - multi-goal search; or one specific facility.</summary>
        public PathQuery NewSalePointQuery(Agent a, Facility specific, int priority)
        {
            PathQuery q = NewQuery(a, priority);
            q.Mode = GoalMode.Predicate;
            // A cancelled walk can leave the feet a few cm outside while the nearest
            // node is inside. A zero-step success would fail the checkout forever.
            var origin = Nav.FootOf(q.StartNx, q.StartNy);
            bool needsStep = (ReturningToPost || (ContinuousMining && a.IsPlayer))
                && Facilities.SalePointAtFoot(a.Motor.X, a.Motor.Y) == null
                && Facilities.SalePointAtFoot(origin.x, origin.y) != null;
            q.GoalTest = (nx, ny) =>
            {
                if (needsStep && nx == q.StartNx && ny == q.StartNy) return false;
                WorldPoint f = Nav.FootOf(nx, ny);
                Facility at = Facilities.SalePointAtFoot(f.x, f.y);
                return at != null && (specific == null || at == specific);
            };
            q.HeuristicTarget = (nx, ny) =>
            {
                WorldPoint f = Nav.FootOf(nx, ny);
                if (specific != null)
                {
                    double dx = Math.Max(0.0, Math.Abs(f.x - specific.x) - specific.halfWidth);
                    double dy = f.y - specific.y;
                    return (float)Math.Sqrt(dx * dx + dy * dy);
                }
                return (float)Facilities.DistanceToNearestSalePoint(f.x, f.y);
            };
            q.MaxNodes = Defs.Balance.workerPathMaxNodes;
            if (specific == null && !needsStep)
            {
                SyncGoalField();
                q.UseGoalField = true;
            }
            IList<Facility> all = Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                if (!f.IsSalePoint || (specific != null && f != specific))
                { continue; }
                AddGoalClustersForFeet(q, f.x - f.halfWidth, f.y - 0.35, f.x + f.halfWidth, f.y + 0.6);
            }
            return q;
        }

        /// <summary>Keeps the planner's shared "any sale point" goal field in step with the facilities (cheap when unchanged).</summary>
        public void SyncGoalField()
        {
            UpdateFieldExtent();
            if (goalFieldFacilitiesVersion == Facilities.Version)
            { return; }
            goalFieldFacilitiesVersion = Facilities.Version;
            if (anySalePointTest == null)
            {
                anySalePointTest = (nx, ny) =>
                {
                    WorldPoint f = Nav.FootOf(nx, ny);
                    return Facilities.SalePointAtFoot(f.x, f.y) != null;
                };
            }
            PathQuery goal = new PathQuery();
            IList<Facility> all = Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                if (!f.IsSalePoint)
                { continue; }
                AddGoalClustersForFeet(goal, f.x - f.halfWidth, f.y - 0.35, f.x + f.halfWidth, f.y + 0.6);
            }
            Hierarchy.SetFieldGoal(anySalePointTest, goal.GoalClusters, goal.GoalBoxes);
        }

        /// <summary>
        /// Tells the planner where its goal field may grow: every column that has ever been dug and every opened cave (plus margin). Outside that box the ground is untouched (rock below y = 0 and closed caves nobody can reach yet).
        /// </summary>
        public void UpdateFieldExtent()
        {
            const int Margin = 4;
            int shift = WorldConstants.NavChunkShift;
            int x0 = int.MaxValue / 2;
            int x1 = int.MinValue / 2;
            int y0 = 0;
            int top = 0;
            if (Terrain.ModifiedMaxChunkX >= Terrain.ModifiedMinChunkX)
            {
                long cellX0 = (long)Terrain.ModifiedMinChunkX << WorldConstants.ChunkShift;
                long cellX1 = (((long)Terrain.ModifiedMaxChunkX + 1) << WorldConstants.ChunkShift) - 1;
                long cellY0 = (long)Terrain.ModifiedMinChunkY << WorldConstants.ChunkShift;
                x0 = ((int)DMath.FloorDiv(cellX0, WorldConstants.NavCellSize) >> shift) - Margin;
                x1 = ((int)DMath.FloorDiv(cellX1, WorldConstants.NavCellSize) >> shift) + Margin;
                y0 = ((int)DMath.FloorDiv(cellY0, WorldConstants.NavCellSize) >> shift) - 2;
            }
            if (Terrain.OpenedCaveMaxX >= Terrain.OpenedCaveMinX)
            {
                // An opened cave reaches past the dug chunks: the field must cover it like dug ground.
                x0 = Math.Min(x0, ((int)DMath.FloorDiv(Terrain.OpenedCaveMinX, WorldConstants.NavCellSize) >> shift) - Margin);
                x1 = Math.Max(x1, ((int)DMath.FloorDiv(Terrain.OpenedCaveMaxX, WorldConstants.NavCellSize) >> shift) + Margin);
                y0 = Math.Min(y0, ((int)DMath.FloorDiv(Terrain.OpenedCaveMinY, WorldConstants.NavCellSize) >> shift) - 2);
            }
            Hierarchy.SetFieldExtent(x0, x1, y0, top);
        }

        /// <summary>Forces the goal field to be rebuilt (after loading a save).</summary>
        public void InvalidateGoalField()
        {
            goalFieldFacilitiesVersion = int.MinValue;
        }

        /// <summary>Declares where goal nodes can be (foot-position rectangle) so long predicate queries can use the hierarchy.</summary>
        public void AddGoalClustersForFeet(PathQuery q, double x0, double y0, double x1, double y1)
        {
            if (q.GoalClusters == null)
            {
                q.GoalClusters = new List<long>(4);
            }
            int nx0;
            int ny0;
            int nx1;
            int ny1;
            Nav.NodeOfFoot(Math.Min(x0, x1), Math.Min(y0, y1), out nx0, out ny0);
            Nav.NodeOfFoot(Math.Max(x0, x1), Math.Max(y0, y1), out nx1, out ny1);
            if (q.GoalBoxes == null)
            {
                q.GoalBoxes = new List<int>(4);
            }
            q.GoalBoxes.Add(nx0 - 1);
            q.GoalBoxes.Add(ny0 - 1);
            q.GoalBoxes.Add(nx1 + 1);
            q.GoalBoxes.Add(ny1 + 1);
            int cx0 = (nx0 - 1) >> WorldConstants.NavChunkShift;
            int cx1 = (nx1 + 1) >> WorldConstants.NavChunkShift;
            int cy0 = (ny0 - 1) >> WorldConstants.NavChunkShift;
            int cy1 = (ny1 + 1) >> WorldConstants.NavChunkShift;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    long k = DMath.PackXY(cx, cy);
                    if (!q.GoalClusters.Contains(k))
                    {
                        q.GoalClusters.Add(k);
                    }
                }
            }
        }

        public bool FindStandNodeNear(double x, double y, out int nx, out int ny)
        {
            return FindStandNodeNear(x, y, 200, out nx, out ny);
        }

        /// <summary>maxDown: nav rows looked down through open air (stage 3b: the director's searches use a short one).</summary>
        public bool FindStandNodeNear(double x, double y, int maxDown, out int nx, out int ny)
        {
            int cx = NavGrid.NavOfMeters(x) - Nav.W / 2;
            int cy = NavGrid.NavOfMeters(y);
            if (Nav.OpenIsFrame)
            {
                // The frame holds a body anywhere in open space: someone put down is put on the ground under the place.
                for (int d = 0; d <= maxDown && Nav.Fits(cx, cy - d); d++)
                {
                    if (Nav.HasGround(cx, cy - d))
                    {
                        nx = cx;
                        ny = cy - d;
                        return true;
                    }
                }
            }
            for (int d = 0; d <= maxDown; d++)
            {
                NavFlags f = Nav.Flags(cx, cy - d);
                if ((f & NavFlags.Fit) == 0)
                { break; }
                if ((f & NavFlags.Support) != 0)
                {
                    nx = cx;
                    ny = cy - d;
                    return true;
                }
            }
            return Nav.FindNearestValid(cx, cy, 20, out nx, out ny);
        }

        public bool FindFreeNodeNear(int px, int py, int slot, out int gx, out int gy)
        {
            int ring = slot / 2 + 1;
            int dir = (slot % 2 == 0) ? 1 : -1;
            int offset = dir * (4 + ring * 5);
            if (Nav.FindNearestValid(px + offset, py, 12, out gx, out gy))
            { return true; }
            return Nav.FindNearestValid(px, py, 20, out gx, out gy);
        }

        public long RecallsUsed;

        /// <summary>
        /// The bought instant return ("player.recall"), for the main character only: every order is dropped (a route still
        /// being searched is cancelled, a lift place is given up) and the miner stands at the camp with the backpack as it
        /// was. There is no waiting time. It never sells: the backpack is sold by the usual order. Pressing it before it
        /// is bought, while a sale is being unloaded, or when the miner already stands there idle changes nothing.
        /// </summary>
        public RecallResult TryRecallPlayer()
        {
            PlayerAgent p = Player;
            if (!p.RecallUnlocked)
            { return RecallResult.Locked; }
            if (p.UnloadTimer > 0f)
            { return RecallResult.Busy; }
            int rx;
            int ry;
            HqNodeFor(p, out rx, out ry);
            if (p.Motor.Nx == rx && p.Motor.Ny == ry && p.Motor.Mode == MotorMode.Idle && p.Current == null && p.Queue.Count == 0 && !p.IsSwinging)
            { return RecallResult.AtCamp; }
            p.CancelAll(this);
            PlaceAtHQ(p);
            p.LastFailKey = null;
            RecallsUsed++;
            return RecallResult.Done;
        }

        /// <summary>The standing place at the camp an agent is put on (PlaceAtHQ, the instant return).</summary>
        private void HqNodeFor(Agent a, out int rx, out int ry)
        {
            Facility hq = Facilities.HQ;
            double x = hq != null ? hq.x - 0.6 + (a.Id % 5) * 0.3 : 0.0;
            int nx;
            int ny;
            Nav.NodeOfFoot(x, 0.0, out nx, out ny);
            if (!Nav.FindNearestValid(nx, 0, 60, out rx, out ry))
            {
                rx = nx;
                ry = 0;
            }
        }

        /// <summary>The melt reached the main character: everything carried is gone and the miner is back at the camp.</summary>
        public void LosePlayerToMagma()
        {
            PlayerAgent p = Player;
            if (stage != null)
            {
                CollapseInStage(p);
                return;
            }
            p.CancelAll(this);
            p.Backpack.Clear();
            PlaceAtHQ(p);
            p.LastFailKey = null;
            RaiseToast("toast.magma_player", null);
        }

        public void PlaceAtHQ(Agent a)
        {
            int rx;
            int ry;
            HqNodeFor(a, out rx, out ry);
            a.CancelSwingBeforeImpact();
            a.Motor.Isolated = false;
            a.Motor.Teleport(Nav, rx, ry);
        }
    }
}
