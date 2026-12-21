using System;

namespace DeepMine
{
    // Routes to work and the player, stalled routes and relocation.
    public sealed partial class CrewManager
    {
        /// <summary>
        /// The director sends a worker that found no work where it stands (stranded at a far sale point after selling, out of
        /// the job search's reach) to a standing place at the dig front: the same walk as going back to a work spot, so the
        /// route has no travel limit; the worker decides there (its zone, or free work).
        /// </summary>
        public void SendToWork(WorkerAgent a, int nx, int ny)
        {
            if (SignAtNode(nx,ny)) return;
            CancelQuery(a);
            ReleaseTile(a);
            a.HasWorkSpot = true;
            a.WorkNx = nx;
            a.WorkNy = ny;
            a.NoWorkStreak = 0;
            a.ZoneApproach = false;
            a.JustArrivedFromSale = false;
            a.Failures = 0;
            SetState(a, WorkerState.ReturningToWork);
            a.StatRouteCat = 3;
            SubmitNodePath(a, nx, ny);
        }

        private void SubmitNodePath(WorkerAgent a, int nx, int ny)
        {
            // Shared long routes do not know about signs. Walk the open shaft
            // first so that a blocked last turn only needs a local search.
            // Empty carts can use the same proven descent as their collection
            // targets. Never divert a loaded cart on its way to the depot.
            bool returning = a.State == WorkerState.ReturningToWork &&
                ((!a.IsCartDriver && !a.IsPorter) || (w.ContinuousMining && a.Backpack.IsEmpty)) &&
                ColonyDigPlan.Applies(a);
            // A long return has no short-search fallback. Use the observed shaft
            // immediately instead of exhausting the cluster budget for every seller.
            if (returning && w.ContinuousMining && w.CrewOrderNow == CrewOrder.Down &&
                a.Motor.Ny - ny > w.Paths.FlatFallbackNav) a.FollowShaft = true;
            a.ApproachingSign = returning &&
                (w.SignPlaced && Colony.TryApproachSign(a, ref nx, ref ny) ||
                 a.FollowShaft && Colony.NextShaftStand(a, ref nx, ref ny));
            PathQuery q = w.NewQuery(a, 6);
            q.FreshRoute = a.IsCartDriver;
            q.Mode = GoalMode.Node;
            q.GoalNx = nx;
            q.GoalNy = ny;
            q.ShaftReturn = returning && a.FollowShaft;
            // Short legs and the established shaft still use their usual
            // routes. They have a destination and need not wait for a job scan.
            q.AssignedTrip = WorkingAfterOil;
            // Numerous entrances to each open chamber make a separate local
            // tree per entrance expensive. Search the actual grips instead.
            // The flat search filters every edge. A distant lava flow must
            // not switch the entire shift back to per-entrance searches.
            q.CrewTransit = q.AssignedTrip && !q.ShaftReturn &&
                Math.Max(Math.Abs(nx - q.StartNx), Math.Abs(ny - q.StartNy)) > w.Paths.HierarchyMinNav;
            bool hangingTarget = q.CrewTransit && q.StartNy > ny && w.Nav.IsValidNode(nx, ny) &&
                (w.Nav.Flags(nx, ny) & NavFlags.Floor) == 0;
            q.FrameDescent = q.ShaftReturn || hangingTarget || a.ApproachingSign || Colony.DescendingNearSign(a, nx, ny);
            if (q.FrameDescent) q.AllowHierarchy = false;
            q.MaxNodes = w.Defs.Balance.workerPathMaxNodes;
            a.Query = q;
            w.Paths.Submit(q);
        }

        private void PollTravelToJob(WorkerAgent a)
        {
            if (a.Query != null)
            {
                if (!a.Query.IsDone)
                { return; }
                PathQuery q = a.Query;
                a.Query = null;
                int cat = a.StatRouteCat & 3;
                JobSearchStats.RouteDone[cat]++;
                JobSearchStats.RouteExpanded[cat] += q.Expanded;
                if (q.Status == QueryStatus.Succeeded)
                {
                    a.Motor.SetPath(w, a, q.Steps);
                    return;
                }
                bool shortDetour = q.NoAllowance;
                if (a.IsCartDriver) CartRouteFailed(a);
                JobSearchStats.RouteFailed[cat]++;
                if (shortDetour)
                {
                    // The short detour failed. Search for nearby work without recording a stuck worker.
                    JobSearchStats.BrokenToSearch++;
                    a.StatBreakSearch = true;
                    a.HasWorkSpot = false;
                    SetState(a, WorkerState.Idle);
                    a.DecisionTimer = 0f;
                    return;
                }
                a.HasWorkSpot = false;
                RegisterFailure(a);
                SetState(a, WorkerState.Idle);
                if (w.SignPlaced && q.Mode == GoalMode.Predicate)
                {
                    // An enclosed worker can retry when another miner opens
                    // a way out. Removing the sign wakes them immediately.
                    if (a.NoWorkSince < 0) a.NoWorkSince = w.Clock.SimTime;
                    a.DecisionTimer = 1f;
                }
                return;
            }
            if (a.Motor.Mode == MotorMode.Moving || a.Motor.Airborne)
            { return; }
            if (a.Motor.Broken)
            {
                a.Motor.Broken = false;
                if (a.HasWorkSpot && w.Nav.IsValidNode(a.WorkNx, a.WorkNy))
                {
                    a.StatRouteCat = a.State == WorkerState.MovingToJob ? 1 : 2;
                    SubmitNodePath(a, a.WorkNx, a.WorkNy);
                    // The rest of the walk that broke: a short way back onto it is tried before the whole search.
                    a.Query.Join = a.Motor.Lost;
                    if (BoundedJobReroute && a.State == WorkerState.MovingToJob)
                    {
                        // The ground changed under the way to a place a job search found within workerJobSearchNodes of
                        // where the worker then stood, and the worker is nearer now: the way on is looked for within the
                        // same number of nodes, flat. When it is not found the worker looks for work again from here
                        // (below: Idle). Before, such a route ran to workerPathMaxNodes: with 485 workers at x10, 13
                        // routes that failed cost 0.9 M of the 1.09 M nodes of all 259 (the others about 800 each) and
                        // held up every search and sale route waiting behind them.
                        a.Query.MaxNodes = Math.Min(a.Query.MaxNodes, w.Defs.Balance.workerJobSearchNodes);
                        a.Query.NoAllowance = true;
                        a.Query.AllowHierarchy = false;
                    }
                    return;
                }
                SetState(a, WorkerState.Idle);
                return;
            }
            if (a.ApproachingSign && a.HasWorkSpot && a.State == WorkerState.ReturningToWork)
            {
                SubmitNodePath(a, a.WorkNx, a.WorkNy);
                return;
            }
            a.Failures = 0;
            a.FirstFailureAt = -1;
            if (a.State == WorkerState.ReturningToWork && a.JustArrivedFromSale)
            {
                a.JustArrivedFromSale = false;
                NotifyArrivedFromSale(a);
                a.TripsSinceLook++;
                int every = w.Defs.Balance.workerAutoLookEveryTrips;
                if (!a.IsCartDriver && a.Order == WorkOrderMode.Auto && every > 0 && a.TripsSinceLook >= every)
                {
                    // Free work: every few trips look round from here for better (deeper) ground instead of carrying on at the
                    // same spot, so a crew left alone gathers in the deepest pit near it and takes the mine down.
                    a.TripsSinceLook = 0;
                    a.LookRound = true;
                    SetState(a, WorkerState.Idle);
                    a.DecisionTimer = 0f;
                    return;
                }
            }
            SetState(a, WorkerState.Mining);
            ContinueMining(a);
        }

        // ------------------------------------------------------------------ follow player

        private void TickFollow(WorkerAgent a)
        {
            PlayerAgent p = w.Player;
            double dx = p.Motor.X - a.Motor.X;
            double dy = p.Motor.Y - a.Motor.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (a.Query != null)
            {
                if (!a.Query.IsDone)
                { return; }
                PathQuery q = a.Query;
                a.Query = null;
                if (q.Status == QueryStatus.Succeeded)
                {
                    a.Motor.SetPath(w, a, q.Steps);
                }
                else
                {
                    RegisterFailure(a);
                }
            }
            if (dist < 1.8 && a.Motor.Mode == MotorMode.Idle && !p.Motor.HasPath)
            {
                SetState(a, WorkerState.WaitingNearPlayer);
                return;
            }
            double moved = Math.Abs(p.Motor.X - a.FollowTargetX) + Math.Abs(p.Motor.Y - a.FollowTargetY);
            bool motorFree = a.Motor.Mode == MotorMode.Idle || a.Motor.Mode == MotorMode.Moving;
            if (motorFree && (w.Clock.SimTime >= a.FollowRepathAt && (moved > 1.2 || a.Motor.Mode == MotorMode.Idle)))
            {
                a.FollowRepathAt = w.Clock.SimTime + 0.8;
                a.FollowTargetX = p.Motor.X;
                a.FollowTargetY = p.Motor.Y;
                int gx;
                int gy;
                if (w.FindFreeNodeNear(p.Motor.Nx, p.Motor.Ny, a.FollowSlot, out gx, out gy))
                {
                    SubmitNodePath(a, gx, gy);
                }
            }
        }

        // ------------------------------------------------------------------ failure handling

        private void RegisterFailure(WorkerAgent a)
        {
            a.Failures++;
            if (w.ReturningToPost) return;
            if (a.FirstFailureAt < 0)
            {
                a.FirstFailureAt = w.Clock.SimTime;
            }
            if (a.Failures >= 6 && w.Clock.SimTime - a.FirstFailureAt > w.Defs.Balance.workerStuckRescueSeconds && (a.State == WorkerState.Stuck || a.State == WorkerState.ReturningToCamp || a.Dismissing))
            {
                HandleIsolation(a, "path");
            }
        }

        /// <summary>
        /// Explicitly labelled exception safety net: a worker that cannot reach any sale point for a long time is returned
        /// to HQ without losing anything. Normal movement never teleports.
        /// </summary>
        private void HandleIsolation(WorkerAgent a, string reason)
        {
            // Where and in which state the net caught the worker (run reports look for the cause).
            a.RescuedFromX = a.Motor.X;
            a.RescuedFromY = a.Motor.Y;
            a.RescuedInState = a.State;
            a.Motor.Isolated = false;
            a.Failures = 0;
            a.FirstFailureAt = -1;
            CancelQuery(a);
            w.PlaceAtHQ(a);
            SetState(a, WorkerState.Idle);
            if (WorkerRescued != null)
            {
                WorkerRescued(a, reason);
            }
        }

        /// <summary>The world moved this worker (ground was put back where they stood): whatever they were doing starts over.</summary>
        public void ResetAfterRelocation(WorkerAgent a)
        {
            a.Failures = 0;
            a.FirstFailureAt = -1;
            CancelQuery(a);
            if (a.State == WorkerState.FollowingPlayer || a.State == WorkerState.WaitingNearPlayer)
            {
                // Called by the player: the order stands, only the route starts over.
                a.FollowRepathAt = 0;
                SetState(a, WorkerState.FollowingPlayer);
                return;
            }
            SetState(a, WorkerState.Idle);
        }

        /// <summary>
        /// The player put this worker somewhere (crew list drag, WP7c): there in the same step, standing, with pack, level,
        /// XP and stamina as they were. Whatever held the worker is let go at once - the reserved tile, a route being
        /// searched, a swing before its impact, a lift place, an unfinished sale (the pack stays unsold, no money). A jump
        /// in flight is settled by the motor (hop debt, as a landing). The drop is the latest order: work near that place.
        /// False (nothing changed) for a worker who is leaving or a node nobody can stand on.
        /// </summary>
        public bool TeleportTo(WorkerAgent a, int nx, int ny)
        {
            if (a == null || a.Dismissed || a.Dismissing || !w.Nav.IsValidNode(nx, ny))
            { return false; }
            a.Failures = 0;
            a.FirstFailureAt = -1;
            CancelQuery(a);
            a.CancelSwingBeforeImpact();
            a.UnloadTimer = 0f;
            a.Motor.Isolated = false;
            a.Motor.Teleport(w.Nav, nx, ny);
            a.OrderStopped = false;
            // Idle first: SetOrder restarts work only from a state that is not a sale trip, and Idle releases the tile.
            SetState(a, WorkerState.Idle);
            SetOrder(a, WorkOrderMode.Nearby, true);
            return true;
        }
    }
}
