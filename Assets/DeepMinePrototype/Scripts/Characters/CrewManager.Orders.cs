using System;
using System.Collections.Generic;

namespace DeepMine
{
    // Player and crew orders, sign boundaries and work zones.
    public sealed partial class CrewManager
    {
        public void Call(WorkerAgent a)
        {
            if (a.Dismissing)
            { return; }
            a.ManualOrder = true;
            a.Directed = false;
            InterruptWork(a);
            a.FollowRepathAt = 0;
            SetState(a, WorkerState.FollowingPlayer);
        }

        public void StopWork(WorkerAgent a)
        {
            StopWork(a, true);
        }

        /// <summary>manual: the player stopped the worker (the director never takes it over until the player lets it go).</summary>
        public void StopWork(WorkerAgent a, bool manual)
        {
            if (a.Dismissing)
            { return; }
            if (manual)
            {
                a.ManualOrder = true;
                a.Directed = false;
            }
            a.OrderStopped = true;
            InterruptWork(a);
            SetState(a, WorkerState.Stopped);
        }

        public void ResumeWork(WorkerAgent a)
        {
            if (a.Dismissing)
            { return; }
            a.OrderStopped = false;
            if (a.Order == WorkOrderMode.Auto && !a.HasZone)
            {
                // Back on free work: nothing the player said holds the worker any more.
                a.ManualOrder = false;
            }
            CancelQuery(a);
            a.Motor.Stop(w, a);
            SetState(a, WorkerState.Idle);
            a.DecisionTimer = 0f;
        }

        public void SetOrder(WorkerAgent a, WorkOrderMode mode)
        {
            SetOrder(a, mode, true);
        }

        /// <summary>manual: a player order (UI). The director passes false.</summary>
        public void SetOrder(WorkerAgent a, WorkOrderMode mode, bool manual)
        {
            if (manual)
            {
                a.ManualOrder = mode != WorkOrderMode.Auto;
                a.Directed = false;
            }
            a.Order = mode;
            if (mode != WorkOrderMode.Zone)
            {
                a.HasZone = false;
                a.ZoneApproach = false;
            }
            a.NoWorkStreak = 0;
            a.AnchorX = a.Motor.X;
            a.AnchorY = a.Motor.Y;
            RestartForOrder(a);
        }

        public void SetZone(WorkerAgent a, long minX, long minY, long maxX, long maxY)
        {
            SetZone(a, minX, minY, maxX, maxY, true);
        }

        /// <summary>manual: an area drawn by the player. The director passes false (the worker is then Directed).</summary>
        public void SetZone(WorkerAgent a, long minX, long minY, long maxX, long maxY, bool manual)
        {
            a.ManualOrder = manual;
            a.Directed = !manual;
            a.Order = WorkOrderMode.Zone;
            a.HasZone = true;
            a.ZoneApproach = false;
            a.NoWorkStreak = 0;
            UpdateZoneRect(a, minX, minY, maxX, maxY);
            RestartForOrder(a);
        }

        // An active sale trip finishes before the new order takes effect.
        private void RestartForOrder(WorkerAgent a)
        {
            a.HasWorkSpot = false;
            if (!a.Dismissing && a.State != WorkerState.ReturningToCamp && a.State != WorkerState.Selling)
            {
                ResumeWork(a);
            }
        }

        /// <summary>
        /// Moves a worker's area without restarting its work (the director lowers the shaft zone as the shaft deepens): the
        /// next target search uses the new rectangle.
        /// </summary>
        public void UpdateZoneRect(WorkerAgent a, long minX, long minY, long maxX, long maxY)
        {
            a.ZoneMinX = Math.Min(minX, maxX);
            a.ZoneMaxX = Math.Max(minX, maxX);
            a.ZoneMinY = Math.Min(minY, maxY);
            a.ZoneMaxY = Math.Max(minY, maxY);
        }

        /// <summary>Fire: the worker first returns and sells its backpack (money kept), then leaves. Upgrades are company-wide and stay.</summary>
        public void Dismiss(WorkerAgent a)
        {
            if (a.Dismissing)
            { return; }
            a.Dismissing = true;
            InterruptWork(a);
            BeginReturnToCamp(a);
        }

        internal void SignalOrder()
        {
            foreach (WorkerAgent a in Workers)
            {
                if (!ColonyDigPlan.Applies(a) || a.StageOut || a.StageHidden || a.OrderStopped || a.Dismissing) continue;
                a.CrewOrderPending = true;
                // Finish committed swings, trips and sales before diverting.
                if (!a.IsSwinging) FollowSignal(a);
            }
        }

        private void FollowSignal(WorkerAgent a)
        {
            if (!ColonyDigPlan.Applies(a) || a.OrderStopped || a.Dismissing || !a.HasStaminaForStrike)
            {
                a.CrewOrderPending = false;
                return;
            }
            if (a.State == WorkerState.ReturningToCamp || a.State == WorkerState.Selling || CannotCarryMore(a)) return;
            a.CrewOrderPending = false;
            a.Order = w.CrewOrderNow == CrewOrder.Down ? WorkOrderMode.Downward : WorkOrderMode.Auto;
            a.WideFan = a.HasWorkSpot = a.LookRound = false;
            a.NoWorkStreak = a.FrontTries = 0;
            a.NoWorkSince = -1;
            a.LastJoinNy = int.MaxValue;
            ResumeWork(a);
            if (w.CrewOrderNow == CrewOrder.Rally && w.Nav.IsValidNode(w.RallyNx, w.RallyNy) &&
                Math.Abs(a.Motor.Nx - w.RallyNx) + Math.Abs(a.Motor.Ny - w.RallyNy) > 8)
                SendToWork(a, w.RallyNx, w.RallyNy);
        }

        // A route may go around a sign. Check the actual working position and
        // stroke, never the straight line from a distant job search's origin.
        public bool SignBlocksStrike(WorkerAgent a,long x,long y) =>
            SignBlocksStrikeFrom(a,a.Motor.X,a.Motor.Y,x,y);

        internal bool SignBlocksStrikeFrom(WorkerAgent a,double footX,double footY,long x,long y)
        {
            if(!w.SignPlaced) return false;
            var barrier=w.CrewBarrier;
            double tx=(x+.5)*WorldConstants.CellSize, ty=(y+.5)*WorldConstants.CellSize;
            double originY=footY+w.Defs.Balance.reachOriginHeight;
            if(barrier.Contains(footX,footY) || barrier.Contains(footX,originY) ||
                barrier.Blocks(footX,footY,tx,ty) || barrier.Blocks(footX,originY,tx,ty)) return true;
            // Stage blobs protrude by up to 15% beyond the nominal radius.
            int size=w.DigDiameterCm(a.RangeLevel,false);
            return w.SignOverlaps(tx,ty,(size*.575+1)*WorldConstants.CellSize);
        }

        private bool SignAtNode(int nx,int ny)
        {
            return w.SignPlaced && w.CrewBarrier.ContainsNode(w.Nav,nx,ny);
        }

        // A new boundary invalidates jobs and meeting places, including paths
        // already handed to the motors. Keep the miners, cargo and current sale.
        public void OnSignChanged()
        {
            if(!w.StageRules) return;
            Colony.ClearSignHint();
            scoutQuery?.Cancel();
            scoutQuery=null;
            scoutNextAt=0;
            FrontStamp++;
            InvalidateNoWorkMemo();
            ResetCartMeetings();
            foreach(var a in Workers)
            {
                CancelQuery(a);
                ReleaseTile(a);
                a.HasWorkSpot=a.StatFromSearch=a.StatBreakSearch=false;
                a.ApproachingSign = false;
                a.LastJoinNy=int.MaxValue;
                a.FrontTries=a.NoWorkStreak=a.Failures=0;
                a.FrontSeen=-1;
                a.NoWorkSince=a.FirstFailureAt=-1;
                a.PorterNextMeet=0;
                if(a.StageOut || a.Dismissed || a.State==WorkerState.Selling || a.UnloadTimer>0) continue;
                a.CancelSwingBeforeImpact();
                if(a.Job==null) a.GearTargetKind=StaffGear.None;
                a.Motor.Stop(w,a);
                a.Motor.Broken=false;
                if(a.OrderStopped || a.State==WorkerState.Stopped || a.State==WorkerState.ReturningToCamp) continue;
                SetState(a,WorkerState.Idle);
                a.DecisionTimer=0;
            }
        }

        // A sign placed over a miner must allow a real walk to the nearest
        // unmarked stand, even if there is nothing to mine beyond the sign.
        private bool TryLeaveSign(WorkerAgent a)
        {
            if(!w.SignPlaced || !w.CrewBarrier.Contains(a.Motor.X,a.Motor.Y)) return false;
            CancelQuery(a);
            ReleaseTile(a);
            var q=w.NewQuery(a,6);
            q.Mode=GoalMode.Predicate;
            q.GoalTest=(nx,ny)=>(nx!=q.StartNx || ny!=q.StartNy) && CanStop(nx,ny,allowPost:true);
            q.FreshRoute=true;
            q.AllowHierarchy=false;
            q.MaxNodes=w.Defs.Balance.workerJobSearchNodes;
            a.Query=q;
            a.HasWorkSpot=false;
            a.StatRouteCat=3;
            SetState(a,WorkerState.ReturningToWork);
            w.Paths.Submit(q);
            return true;
        }

        private void ReleaseZone(WorkerAgent a, string reason)
        {
            // The area ended by itself: no player order holds the worker any more. Directed stays set until the
            // director has seen the release (it hands out the next zone).
            a.ManualOrder = false;
            SetOrder(a, WorkOrderMode.Auto, false);
            if (ZoneReleased != null)
            {
                ZoneReleased(a, reason);
            }
        }

        public enum ZoneWork
        {
            /// <summary>At least one cell this gate may break (or the area is too large to be sure).</summary>
            Some,
            /// <summary>Nothing solid is left.</summary>
            None,
            /// <summary>Only foundation cells, bridge planks and (hardness gates) rock harder than the tool.</summary>
            OnlyUnbreakable,
            /// <summary>Worker gates only: nothing breakable for this level, and some cells a higher level could mine.</summary>
            OnlyLevelBlocked
        }

        /// <summary>What is left to dig for a tool of this power (the hardness rule: the director's view of the crew).</summary>
        public ZoneWork ZoneWorkIn(long minX, long minY, long maxX, long maxY, int power)
        {
            return ZoneWorkIn(minX, minY, maxX, maxY, MineGate.Player(power));
        }

        /// <summary>
        /// What is left to dig in a rectangle of cells for this gate (a worker's level tier, or a tool power). Several
        /// workers usually share one area, so the answer is kept for a few seconds per rectangle and gate.
        /// </summary>
        public ZoneWork ZoneWorkIn(long minX, long minY, long maxX, long maxY, MineGate gate)
        {
            double now = w.Clock.SimTime;
            long key = gate.Key;
            for (int i = 0; i < ZoneCacheSize; i++)
            {
                int o = i * 5;
                if (zoneCacheAt[i] > 0 && now - zoneCacheAt[i] < 3.0 && zoneCacheRect[o] == minX && zoneCacheRect[o + 1] == minY && zoneCacheRect[o + 2] == maxX && zoneCacheRect[o + 3] == maxY && zoneCacheRect[o + 4] == key)
                { return zoneCacheResult[i]; }
            }
            ZoneWork r = ScanZone(minX, minY, maxX, maxY, gate);
            ZoneScans++;
            int s = zoneCacheNext * 5;
            zoneCacheRect[s] = minX;
            zoneCacheRect[s + 1] = minY;
            zoneCacheRect[s + 2] = maxX;
            zoneCacheRect[s + 3] = maxY;
            zoneCacheRect[s + 4] = key;
            zoneCacheResult[zoneCacheNext] = r;
            zoneCacheAt[zoneCacheNext] = now + 1e-6;
            zoneCacheNext = (zoneCacheNext + 1) % ZoneCacheSize;
            return r;
        }

        /// <summary>
        /// A player-drawn area: given (as a manual order) to each target whose level may break something in it, so a mixed
        /// group is not sent to stand in ground some of them cannot dig. Returns how many got it; refusal says why nobody
        /// did (None, OnlyUnbreakable, OnlyLevelBlocked); levelExcluded counts targets left out for their level.
        /// </summary>
        public int AssignManualZone(List<WorkerAgent> targets, long x0, long y0, long x1, long y1, out ZoneWork refusal, out int levelExcluded)
        {
            long minX = Math.Min(x0, x1);
            long maxX = Math.Max(x0, x1);
            long minY = Math.Min(y0, y1);
            long maxY = Math.Max(y0, y1);
            int assigned = 0;
            bool anyUnbreakable = false;
            levelExcluded = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                WorkerAgent a = targets[i];
                // Cached per rectangle and tier: a crew has a handful of tiers, so a group costs a handful of scans.
                ZoneWork z = ZoneWorkIn(minX, minY, maxX, maxY, a.Gate);
                if (z == ZoneWork.Some)
                {
                    SetZone(a, x0, y0, x1, y1, true);
                    assigned++;
                    continue;
                }
                if (z == ZoneWork.OnlyLevelBlocked)
                {
                    levelExcluded++;
                }
                else if (z == ZoneWork.OnlyUnbreakable)
                {
                    anyUnbreakable = true;
                }
            }
            refusal = assigned > 0 ? ZoneWork.Some :
                levelExcluded > 0 ? ZoneWork.OnlyLevelBlocked :
                anyUnbreakable ? ZoneWork.OnlyUnbreakable : ZoneWork.None;
            return assigned;
        }

        private ZoneWork ScanZone(long minX, long minY, long maxX, long maxY, MineGate gate)
        {
            long top = Math.Min(maxY, -1);
            if (top < minY)
            { return ZoneWork.None; }
            long wide = maxX - minX + 1;
            long high = top - minY + 1;
            if (wide < 100000 && high < 100000 && w.Terrain.IsRegionAllAir(minX, minY, (int)wide, (int)high))
            { return ZoneWork.None; }
            int budget = ZoneScanBudget;
            bool anySolid = false;
            bool anyLevel = false;
            for (long y = top; y >= minY; y--)
            {
                for (long x = minX; x <= maxX; x++)
                {
                    if (--budget < 0)
                    { return ZoneWork.Some; }
                    if (!w.Terrain.IsSolid(x, y))
                    { continue; }
                    anySolid = true;
                    if (w.IsProtectedCell(x, y))
                    { continue; }
                    MineVerdict v = w.Rights.Check(gate, w.Terrain.GetMaterial(x, y), x, y);
                    if (v == MineVerdict.Allowed)
                    { return ZoneWork.Some; }
                    if (v == MineVerdict.LevelBlocked)
                    {
                        anyLevel = true;
                    }
                }
            }
            if (!anySolid)
            { return ZoneWork.None; }
            return anyLevel ? ZoneWork.OnlyLevelBlocked : ZoneWork.OnlyUnbreakable;
        }
    }
}
