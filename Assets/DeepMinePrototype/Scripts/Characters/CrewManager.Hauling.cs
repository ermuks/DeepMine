using System;

namespace DeepMine
{
    // Transfer cargo, return to a sale point and resume work after unloading.
    public sealed partial class CrewManager
    {
        // Transfer whole loads, on the spot. Neither agent can be in a
        // mining job while the material arrays are changing. A handoff never
        // touches the wallet, the sale ledger, terrain or production totals.
        private bool HandOff(WorkerAgent miner, WorkerAgent porter)
        {
            // The cart can collect during the miner's recovery animation,
            // after a committed strike has finished updating the backpack.
            bool swinging = miner.IsSwinging && (!porter.IsCartDriver || !miner.ImpactDone);
            if (miner.IsPorter || miner.IsCartDriver || swinging || miner.Job != null || miner.StageOut ||
                miner.Backpack.IsEmpty || !CanTakeBag(porter,miner) ||
                porter.StageOut || porter.IsSwinging || porter.Job != null || !porter.HasStaminaForStrike ||
                !ColonyDigPlan.Applies(porter) || !ColonyDigPlan.Applies(miner) ||
                porter.Motor.Mode != MotorMode.Idle ||
                (porter.State != WorkerState.Idle && porter.State != WorkerState.Mining)) return false;
            double dx = miner.Motor.X - porter.Motor.X, dy = miner.Motor.Y - porter.Motor.Y;
            double sq = dx * dx + dy * dy;
            if (sq > 1.5 * 1.5 || SignBetween(miner,porter)) return false;
            double h = w.Defs.Balance.reachOriginHeight;
            if (TerrainQuery.Raycast(w.Terrain, miner.Motor.X, miner.Motor.Y + h, porter.Motor.X,
                porter.Motor.Y + h, Math.Sqrt(sq), out _, out _, out _)) return false;
            Backpack bag = miner.Backpack;
            for (int m = 1; m < bag.Counts.Length; m++)
            {
                long count = bag.Counts[m];
                if (count > 0) porter.Backpack.Add((byte)m, count, w.Defs.Materials.Get((byte)m).MassGrams);
            }
            bag.Clear();
            cartWaits.Remove(miner);
            w.CreditRelay(miner);
            w.OnGearTransfer(miner, porter);
            return true;
        }

        // Limit each check to three team-mates even with hundreds of workers.
        // Walk to a nearly loaded miner, collect locally, then use the usual
        // sale route. If there is no useful trip, work the same face.
        private bool TryPorterDuty(WorkerAgent porter)
        {
            if (!ColonyDigPlan.Applies(porter)) return false;
            WorkerAgent meet = null;
            bool pickedUp = false;
            int start = porter.PorterTeamStart;
            for (int i = start; i < Math.Min(start + 4, Count); i++)
            {
                WorkerAgent miner = Workers[i];
                if (miner.IsPorter || miner.IsCartDriver || miner.StageOut || miner.State != WorkerState.Mining ||
                    !ColonyDigPlan.Applies(miner) || miner.Backpack.Fill01 < .6f || SignBetween(miner,porter)) continue;
                if (HandOff(miner, porter)) pickedUp = true;
                else if (meet == null && w.Clock.SimTime >= porter.PorterNextMeet &&
                         Math.Abs(miner.Motor.Nx - porter.Motor.Nx) + Math.Abs(miner.Motor.Ny - porter.Motor.Ny) > 12 &&
                         w.Nav.IsValidNode(miner.Motor.Nx, miner.Motor.Ny)) meet = miner;
            }
            if (pickedUp || porter.Backpack.Fill01 >= .65f)
            {
                RememberWorkSpot(porter);
                BeginReturnToCamp(porter);
                return true;
            }
            if (meet == null || w.CrewOrderNow == CrewOrder.Rally) return false;
            porter.PorterNextMeet = w.Clock.SimTime + 6;
            SendToWork(porter, meet.Motor.Nx, meet.Motor.Ny);
            return true;
        }

        internal void PrepareReturn()
        {
            foreach (var a in Workers)
            {
                if (a.StageOut || a.State == WorkerState.ReturningToCamp || a.UnloadTimer > 0) continue;
                CancelQuery(a);
                a.CrewOrderPending = false;
                a.Motor.StopOnSegment(w, a, false);
                SetState(a, WorkerState.Idle);
                a.DecisionTimer = 0;
            }
        }

        internal void CancelReturn()
        {
            foreach (var a in Workers)
                if (!a.StageOut && a.State == WorkerState.Stopped && a.HasStaminaForStrike && !a.OrderStopped)
                    SetState(a, WorkerState.Idle);
        }

        // Finish committed strikes in place. EndStage pays each remaining load once.
        internal void TickReturn(float dt)
        {
            for (int i = Workers.Count - 1; i >= 0; --i)
            {
                var a = Workers[i];
                if (!a.StageOut && a.IsSwinging) a.UpdateSwing(w,dt);
            }
        }

        private bool TryLoadPorterBeforeReturn(WorkerAgent a)
        {
            if (w.ReturningToPost || w.CrewCarrierCount <= 0 || a.IsPorter || a.IsCartDriver ||
                a.Dismissing || a.StageOut || !a.Backpack.IsFull || a.Motor.Mode != MotorMode.Idle ||
                (a.State != WorkerState.Mining && a.State != WorkerState.Idle)) return false;
            int start = a.PorterTeamStart;
            for (int i = start; i < Math.Min(start + 4, Count); i++)
            {
                WorkerAgent porter = Workers[i];
                if (!porter.IsPorter || porter.IsCartDriver || !HandOff(a, porter)) continue;
                RememberWorkSpot(porter);
                BeginReturnToCamp(porter);
                SetState(a, WorkerState.Idle);
                a.DecisionTimer = 0;
                return true;
            }
            return false;
        }

        private void BeginReturnToCamp(WorkerAgent a)
        {
            if (TryLoadCartBeforeReturn(a) || TryLoadPorterBeforeReturn(a)) return;
            if (!a.Dismissing && (a.TripStartAt < 0 || a.TripSold))
            {
                a.TripStartAt = w.Clock.SimTime;
                a.TripSold = false;
            }
            CancelQuery(a);
            if (w.Facilities.SalePointAtFoot(a.Motor.X, a.Motor.Y) != null && a.Motor.Mode == MotorMode.Idle)
            {
                BeginSelling(a);
                return;
            }
            PathQuery q = w.NewSalePointQuery(a, null, 7);
            if (a.IsCartDriver && !a.Backpack.IsEmpty && a.CartDeparture < 0)
                a.CartDeparture = a.Motor.DistanceTravelled;
            q.FreshRoute = a.IsCartDriver;
            if (w.ContinuousMining && !a.Backpack.IsEmpty && !a.Dismissing && !q.Barrier.Active &&
                w.StageSalePoint is Facility target && target.y > a.Motor.Y)
            {
                q.AllowHaulPrefix = true;
                w.Nav.NodeOfFoot(target.x, target.y, out q.HaulX, out q.HaulY);
            }
            // A worker can also be above the post. Use all sale zones, and
            // keep the exact checkout predicate and loaded-haul fallback.
            // For a blocked haul keep the ordinary retry. PollReturn needs
            // the terrain-only hierarchy to distinguish isolation from heat.
            q.CrewTransit = WorkingAfterOil && q.StartNy < 0 && q.UseGoalField &&
                (!q.Barrier.Active || a.State != WorkerState.Stuck) &&
                q.GoalBoxes != null && q.GoalBoxes.Count >= 4;
            q.AssignedTrip = q.CrewTransit;
            q.MaxNodes = w.Defs.Balance.workerPathMaxNodes;
            a.Query = q;
            SetState(a, WorkerState.ReturningToCamp);
            w.Paths.Submit(q);
            if (!a.Dismissing && WorkerLeavingToUnload != null)
            {
                WorkerLeavingToUnload(a);
            }
        }

        private void PollReturn(WorkerAgent a)
        {
            if (a.Query != null)
            {
                if (!a.Query.IsDone)
                { return; }
                PathQuery q = a.Query;
                a.Query = null;
                if (q.Status != QueryStatus.Succeeded)
                {
                    // Keep the sale goal pending. This is real travel, never a sale or an arrival.
                    if (q.Status == QueryStatus.Failed && q.HaulPrefix != null && q.FailReason == "search_limit" &&
                        q.HaulPrefix.StartNx == a.Motor.Nx && q.HaulPrefix.StartNy == a.Motor.Ny &&
                        q.StartNx == a.Motor.Nx && q.StartNy == a.Motor.Ny &&
                        !w.CrewBarrier.WithCrewHeat(w).BlocksRoute(w.Nav, q.HaulPrefix))
                    {
                        a.Motor.SetPath(w, a, q.HaulPrefix.Steps);
                        return;
                    }
                    // A sign can deliberately close the only route to camp.
                    // Keep the load and retry instead of teleporting past it.
                    if (q.Barrier.Active && q.Mode == GoalMode.Predicate && w.StageSalePoint is Facility post &&
                        post.y - a.Motor.Y > w.Paths.FlatFallbackNav * WorldConstants.NavCellMeters)
                    {
                        int x = 0, y = 0;
                        if (Colony.TryShaftLeg(a, post.x, post.y, ref x, ref y))
                        {
                            SubmitNodePath(a, x, y);
                            return;
                        }
                    }
                    // The hierarchy searches terrain before signs and heat are applied.
                    // An exhausted terrain component is distinct from a blocked route.
                    bool isolated = q.Status == QueryStatus.Failed && q.Barrier.Active && w.ContinuousMining &&
                        !a.Dismissing && !a.Backpack.IsEmpty && !w.SignPlaced &&
                        q.StartNx == a.Motor.Nx && q.StartNy == a.Motor.Ny &&
                        !w.CrewAlert && q.Mode == GoalMode.Predicate && q.UsedHierarchy &&
                        q.AllowJumps && q.FailReason == "unreachable";
                    if (!q.Barrier.Active || isolated)
                    {
                        RegisterFailure(a);
                        if (isolated && a.State != WorkerState.ReturningToCamp) return;
                    }
                    SetState(a, WorkerState.Stuck);
                    a.DecisionTimer = 3f;
                    return;
                }
                a.Motor.SetPath(w, a, q.Steps);
                return;
            }
            if (a.Motor.Mode == MotorMode.Moving || a.Motor.Airborne)
            { return; }
            if (a.Motor.Broken)
            {
                a.Motor.Broken = false;
                BeginReturnToCamp(a);
                if (a.Query != null)
                {
                    a.Query.Join = a.Motor.Lost;
                }
                return;
            }
            if (w.Facilities.SalePointAtFoot(a.Motor.X, a.Motor.Y) == null)
            {
                BeginReturnToCamp(a);
                return;
            }
            a.Failures = 0;
            a.FirstFailureAt = -1;
            BeginSelling(a);
        }

        private void BeginSelling(WorkerAgent a)
        {
            SetState(a, WorkerState.Selling);
            a.UnloadTimer = a.Backpack.IsEmpty ? 0.05f : w.CrewUnloadSeconds(a);
        }

        private void FinishSelling(WorkerAgent a)
        {
            Facility f = w.Facilities.SalePointAtFoot(a.Motor.X, a.Motor.Y);
            w.SellBackpack(a, f);
            if (a.TripStartAt >= 0 && !a.TripSold)
            {
                double leg = w.Clock.SimTime - a.TripStartAt;
                SaleLegSecondsSum += leg;
                SaleLegCount++;
                a.TripSold = true;
                a.LastSaleLeg = (float)leg;
            }
            if (a.Dismissing)
            {
                FinishDismissal(a);
                return;
            }
            a.LastReturnTime = w.Clock.SimTime;
            a.JustArrivedFromSale = true;
            if (a.OrderStopped || w.ReturningToPost)
            {
                SetState(a, WorkerState.Stopped);
                return;
            }
            if (w.StageRules && !a.HasStaminaForStrike)
            {
                StageCollapse(a);
                return;
            }
            a.LastJoinNy = int.MaxValue;
            if (a.IsCartDriver && StartCartLeg(a)) return;
            if (Colony.TryJoin(a, a.HasWorkSpot ? a.WorkNy : a.Motor.Ny) ||
                (a.HasWorkSpot && w.Nav.IsValidNode(a.WorkNx, a.WorkNy) && !SignAtNode(a.WorkNx,a.WorkNy)))
            {
                SetState(a, WorkerState.ReturningToWork);
                a.StatRouteCat = 0;
                SubmitNodePath(a, a.WorkNx, a.WorkNy);
                a.Query.FromSale = true;
                return;
            }
            SetState(a, WorkerState.Idle);
            a.DecisionTimer = 0.1f;
        }

        public void NotifyArrivedFromSale(WorkerAgent a)
        {
            if (WorkerArrivedFromSale != null)
            {
                WorkerArrivedFromSale(a);
            }
        }
    }
}
