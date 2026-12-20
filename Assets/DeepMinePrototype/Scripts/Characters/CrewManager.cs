using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// Central simulation of all hired workers (no per-worker MonoBehaviour.Update). Every worker runs the same exact rules
    /// on or off screen: real movement distance, real swing time, exact backpack and sale rules. Only visuals are culled.
    /// </summary>
    /// <summary>What a worker spends a tick on, for the automation metrics (MineMetrics).</summary>
    public enum Activity
    {
        Mine,
        Rest,
        ToJob,
        Haul,
        Sell,
        Back,
        Build,
        Idle,
        Other,
        Count
    }

    public sealed partial class CrewManager
    {
        /// <summary>Activity of each WorkerState (index = state).</summary>
        private static readonly Activity[] ActivityOf =
        {
            Activity.Idle, Activity.ToJob, Activity.ToJob, Activity.Mine, Activity.Rest, Activity.Haul, Activity.Sell, Activity.Back,
            Activity.Other, Activity.Other, Activity.Other, Activity.Idle, Activity.Build, Activity.Build
        };
        /// <summary>Seconds summed over workers per activity, and sale trip sums: read by MineMetrics (one add per worker per tick).</summary>
        public readonly double[] ActivitySeconds = new double[(int)Activity.Count];
        public double TripSecondsSum;
        public long TripCount;
        public double SaleLegSecondsSum;
        public long SaleLegCount;
        public double ClimbSeconds;
        private readonly GameWorld w;
        internal readonly ColonyDigPlan Colony;
        public readonly List<WorkerAgent> Workers = new List<WorkerAgent>();
        private readonly Dictionary<int, WorkerAgent> byId = new Dictionary<int, WorkerAgent>();
        private readonly Dictionary<long, int> reservations = new Dictionary<long, int>();
        private readonly Dictionary<long, List<WorkerAgent>> spatial = new Dictionary<long, List<WorkerAgent>>();
        private readonly Stack<List<WorkerAgent>> listPool = new Stack<List<WorkerAgent>>();
        private double spatialBuiltAt = -1;
        public const double SpatialCell = 5.0;
        public const double HighValueKeepScore = 20.0;
        public int NextId = 1000;
        public int TileCells = 40;

        public event Action<WorkerAgent> WorkerDismissed;
        public event Action<WorkerAgent> WorkerArrivedFromSale;
        public event Action<WorkerAgent> WorkerLeavingToUnload;
        public event Action<WorkerAgent, string> WorkerRescued;
        /// <summary>
        /// A worker's area order ended by itself and the worker went back to free work. Reason: "done" (nothing solid is
        /// left in it), "blocked" (what is left cannot be broken: a foundation, a bridge), "level" (what is left, or the way
        /// to it, needs a higher level), "unreachable" (no way to dig toward it).
        /// </summary>
        public event Action<WorkerAgent, string> ZoneReleased;

        public CrewManager(GameWorld world)
        {
            w = world;
            Colony = new ColonyDigPlan(w);
        }

        public int Count
        {
            get { return Workers.Count; }
        }

        /// <summary>Workers that stay in the crew (the ones walking out after a dismissal no longer count).</summary>
        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Workers.Count; i++)
                {
                    if (!Workers[i].Dismissing)
                    {
                        n++;
                    }
                }
                return n;
            }
        }

        public WorkerAgent Get(int id)
        {
            WorkerAgent a;
            byId.TryGetValue(id, out a);
            return a;
        }

        public void Clear()
        {
            Colony.ResetShaft();
            ResetShortcuts();
            DropCart();
            Workers.Clear();
            byId.Clear();
            reservations.Clear();
            spatial.Clear();
            ClearWorkFront();
            noWorkMemoNext = 0;
            for (int i = 0; i < NoWorkMemoSize; i++)
            {
                noWorkMemoAt[i] = double.NegativeInfinity;
            }
        }

        public WorkerAgent Spawn(Resume r, int forcedId)
        {
            WorkerAgent a = new WorkerAgent();
            a.Id = forcedId > 0 ? forcedId : NextId++;
            NextId = Math.Max(NextId, a.Id + 1);
            a.Resume = r;
            a.NameKo = r.Name(w.Defs.ResumeText, true);
            a.NameEn = r.Name(w.Defs.ResumeText, false);
            a.Variant = Math.Max(1, Math.Min(6, r.variant));
            a.Hue = r.hue;
            a.Backpack = new Backpack(w.Defs.Materials.Count, w.Defs.Balance.workerBackpackGrams);
            // A hire starts at the level its resume shows, with no XP of its own (old resumes read as 1); set before the
            // stats so level-dependent stats see it. Loads and dev spawns set theirs afterwards.
            w.Progression.SetHired(a, r.Level);
            a.HiredAt = w.Clock.SimTime;
            a.DecisionTimer = (Workers.Count % 7) * 0.05f;
            a.FollowSlot = Workers.Count;
            Workers.Add(a);
            byId[a.Id] = a;
            w.ApplyWorkerStats(a);
            a.Stamina = a.MaxStamina;
            return a;
        }

        public void Remove(WorkerAgent a)
        {
            ReleaseTile(a);
            if (a.Query != null)
            {
                a.Query.Cancel();
            }
            Workers.Remove(a);
            byId.Remove(a.Id);
            w.RemoveCrewMember(a);
            a.Dismissed = true;
            if (a.IsCartDriver)
            {
                ForgetCart(a);
                RefreshCartDriver();
            }
        }

        /// <summary>A worker is gone for good at once (lost to magma): no return trip, no sale. Seen like a dismissal by everyone listening.</summary>
        public void Lose(WorkerAgent a)
        {
            if (a.Dismissed)
            { return; }
            CancelQuery(a);
            a.CancelSwingBeforeImpact();
            a.Motor.Stop(w, a);
            Remove(a);
            if (WorkerDismissed != null)
            {
                WorkerDismissed(a);
            }
        }

        // ------------------------------------------------------------------ reservations

        public long TileKey(long x, long y)
        {
            return DMath.PackXY((int)DMath.FloorDiv(x, TileCells), (int)DMath.FloorDiv(y, TileCells));
        }

        public bool IsTileFree(long x, long y, int workerId)
        {
            int owner;
            if (!reservations.TryGetValue(TileKey(x, y), out owner))
            { return true; }
            return owner == workerId;
        }

        /// <summary>
        /// False: a reservation is written over whoever holds the tile, as before (kept for A/B measurements only).
        /// </summary>
        public bool StrictReserve = true;
        /// <summary>
        /// False: every job search serves its own worker only and its result is not looked at again when it ends, as
        /// before (kept for A/B measurements only).
        /// </summary>
        public bool SharedSearch = true;

        /// <summary>
        /// Takes the tile of a cell for a worker. The tile belongs to whoever holds it: a worker that asks for a tile
        /// another worker holds gets false and keeps the tile it has (before, the asker wrote itself over the holder,
        /// and the holder, still at work there, then found its own tile "taken" and walked off to search again).
        /// A worker holds one tile at most; taking another gives the old one back.
        /// </summary>
        private bool TryReserve(WorkerAgent a, long x, long y)
        {
            long key = TileKey(x, y);
            JobSearchStats.ReserveCalls++;
            int held;
            bool taken = reservations.TryGetValue(key, out held);
            if (taken && held == a.Id)
            {
                if (a.ReservedTile != key)
                {
                    ReleaseTile(a);
                    a.ReservedTile = key;
                }
                return true;
            }
            if (taken)
            {
                JobSearchStats.ReserveConflicts++;
                if (StrictReserve)
                { return false; }
            }
            if (!StrictReserve && a.ReservedTile == key)
            { return true; }
            ReleaseTile(a);
            reservations[key] = a.Id;
            a.ReservedTile = key;
            return true;
        }

        /// <summary>
        /// The reservation table and the workers agree: every tile in the table is the tile its owner says it holds, and
        /// every worker that says it holds a tile is that tile's owner. For tests and checks (walks the whole table).
        /// </summary>
        public bool ReservationsConsistent(out string why)
        {
            why = null;
            int holding = 0;
            for (int i = 0; i < Workers.Count; i++)
            {
                WorkerAgent a = Workers[i];
                if (a.ReservedTile == long.MinValue)
                { continue; }
                holding++;
                int owner;
                if (!reservations.TryGetValue(a.ReservedTile, out owner) || owner != a.Id)
                {
                    why = "worker " + a.Id + " (" + a.State + ") says it holds a tile that belongs to " + owner;
                    return false;
                }
            }
            if (holding != reservations.Count)
            {
                why = reservations.Count + " tiles reserved, " + holding + " workers hold one";
                return false;
            }
            return true;
        }

        /// <summary>Who holds the tile of a cell (0: nobody). For tests and checks.</summary>
        public int TileOwner(long x, long y)
        {
            int owner;
            return reservations.TryGetValue(TileKey(x, y), out owner) ? owner : 0;
        }

        public void ReleaseTile(WorkerAgent a)
        {
            if (a.ReservedTile == long.MinValue)
            { return; }
            int owner;
            if (reservations.TryGetValue(a.ReservedTile, out owner) && owner == a.Id)
            {
                reservations.Remove(a.ReservedTile);
            }
            a.ReservedTile = long.MinValue;
        }

        public int ReservationCount
        {
            get { return reservations.Count; }
        }

        // ------------------------------------------------------------------ orders

        public void SetState(WorkerAgent a, WorkerState s)
        {
            if (a.State == s)
            { return; }
            if (s != WorkerState.Mining && s != WorkerState.MovingToJob && s != WorkerState.Resting && s != WorkerState.ReturningToWork)
            {
                ReleaseTile(a);
            }
            if (a.State == WorkerState.ReturningToWork) a.FollowShaft = false;
            a.State = s;
            a.StateSince = w.Clock.SimTime;
        }

        private void CancelQuery(WorkerAgent a)
        {
            if (a.Query != null)
            {
                a.Query.Cancel();
                a.Query = null;
            }
        }

        public void Call(WorkerAgent a)
        {
            if (a.Dismissing)
            { return; }
            a.ManualOrder = true;
            a.Directed = false;
            CancelQuery(a);
            a.CancelSwingBeforeImpact();
            a.Motor.Stop(w, a);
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
            CancelQuery(a);
            a.CancelSwingBeforeImpact();
            a.Motor.Stop(w, a);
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
            a.HasWorkSpot = false;
            if (!a.Dismissing && a.State != WorkerState.ReturningToCamp && a.State != WorkerState.Selling)
            {
                ResumeWork(a);
            }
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
            a.ZoneMinX = Math.Min(minX, maxX);
            a.ZoneMaxX = Math.Max(minX, maxX);
            a.ZoneMinY = Math.Min(minY, maxY);
            a.ZoneMaxY = Math.Max(minY, maxY);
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
            CancelQuery(a);
            a.CancelSwingBeforeImpact();
            a.Motor.Stop(w, a);
            BeginReturnToCamp(a);
        }

        // ------------------------------------------------------------------ tick

        public void Tick(float dt)
        {
            spliceBudget = 2;
            for (int i = 0; i < Workers.Count; i++)
            {
                WorkerAgent a = Workers[i];
                TickWorker(a, dt);
                if (a.Dismissed)
                {
                    i--;
                }
            }
            if (w.Clock.SimTime - spatialBuiltAt > 0.5)
            {
                RebuildSpatial();
            }
        }

        private bool CannotCarryMore(WorkerAgent a)
        {
            return w.StageRules ? a.Backpack.IsFull : a.Backpack.FreeGrams < w.Defs.Materials.LightestMassGrams;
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
            for(int i=0;i<noWorkMemoAt.Length;i++) noWorkMemoAt[i]=double.NegativeInfinity;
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

        /// <summary>Stage rules: a dig begins, the worker digs down from where everyone starts.</summary>
        public void StageBegin(WorkerAgent a)
        {
            a.ApproachingSign = false;
            CancelQuery(a);
            a.UnloadTimer = 0f;
            a.Failures = 0;
            a.CrewOrderPending = false;
            a.PorterNextMeet = 0;
            a.Order = w.CrewOrderNow == CrewOrder.Down ? WorkOrderMode.Downward : WorkOrderMode.Auto;
            a.ManualOrder = false;
            a.Directed = false;
            a.HasZone = false;
            a.OrderStopped = false;
            a.AnchorX = a.Motor.X;
            a.AnchorY = a.Motor.Y;
            a.LastJoinNy = int.MaxValue;
            Colony.Begin(a);
            a.HasWorkSpot = false;
            a.NoWorkStreak = 0;
            a.WideFan = false;
            a.FrontTries = 0;
            a.FrontSeen = -1;
            a.NoWorkSince = -1;
            scoutNextAt = 0.0;
            SetState(a, WorkerState.Idle);
            a.DecisionTimer = 0.2f + (a.Id % 7) * 0.05f;
        }

        /// <summary>Stage rules: the worker does nothing more this dig (out of stamina and sold, down, or the dig is over).</summary>
        public void StageCollapse(WorkerAgent a)
        {
            CancelQuery(a);
            a.EndStageActions();
            a.Motor.Stop(w, a);
            SetState(a, WorkerState.Stopped);
        }

        private readonly List<PathStep> escapeSteps = new List<PathStep>(16);

        // A neighbouring dig can expose the floor while a worker is still
        // winding up. Retreat on the existing frame, at normal climbing
        // speed. A fall, committed hit or hand-off cannot be interrupted.
        private bool LeaveHotFooting(WorkerAgent a)
        {
            var m = a.Motor;
            if (!w.Nav.OpenIsFrame || m.Mode != MotorMode.Idle || a.OrderStopped ||
                a.StageHidden || a.Dismissing || a.Job != null || a.UnloadTimer > 0 ||
                (a.IsSwinging && a.ImpactDone) ||
                (a.State != WorkerState.Mining && a.State != WorkerState.SearchingJob &&
                 a.State != WorkerState.Idle && a.State != WorkerState.MovingToJob) ||
                !w.Magma.HotPassage(m.X, m.Y, .28, belowFeet: true) || !NavEdges.OnFrame(w.Nav, m.Nx, m.Ny)) return false;
            escapeSteps.Clear();
            var last = w.Nav.FootOf(m.Nx, m.Ny);
            for (int y = m.Ny + 1; y <= m.Ny + 16; ++y)
            {
                if (!w.Nav.IsValidNode(m.Nx, y) || !NavEdges.OnFrame(w.Nav, m.Nx, y)) return false;
                var next = w.Nav.FootOf(m.Nx, y);
                if (w.CrewBarrier.BlocksStep(last.x, last.y, next.x, next.y, StepKind.Climb) ||
                    w.Magma.BlocksTravel(last.x, last.y, next.x, next.y, StepKind.Climb)) return false;
                last = next;
                escapeSteps.Add(new PathStep { Nx = m.Nx, Ny = y, Kind = StepKind.Climb });
                if (w.Magma.HotPassage(next.x, next.y, .5)) continue;
                CancelQuery(a);
                a.CancelSwingBeforeImpact();
                ReleaseTile(a);
                a.HasWorkSpot = false;
                a.GearTargetKind = StaffGear.None;
                SetState(a, WorkerState.Idle);
                a.DecisionTimer = 0f;
                m.SetPath(w, a, escapeSteps);
                return true;
            }
            return false;
        }

        private void TickWorker(WorkerAgent a, float dt)
        {
            if (w.StageRules && (a.StageOut || (a.State == WorkerState.Stopped && !a.HasStaminaForStrike)))
            {
                a.Motor.Update(w, a, dt);
                // A reward from an action already in flight can arrive after the last sale.
                if (!a.StageOut && !a.OrderStopped && !a.Backpack.IsEmpty) BeginReturnToCamp(a);
                return;
            }
            a.RegenStamina(dt);
            Account(a, dt);
            if (w.StageRules && w.Magma.ActiveCount > 0 && LeaveHotFooting(a))
            {
                a.Motor.Update(w, a, dt);
                return;
            }
            if (a.IsSwinging)
            {
                a.UpdateSwing(w, dt);
                if (a.ImpactThisFrame && a.LastStrike != null && a.LastStrike.CapacityBlocked > 0)
                {
                    a.HasWorkSpot = true;
                    a.WorkNx = a.Motor.Nx;
                    a.WorkNy = a.Motor.Ny;
                }
                return;
            }
            if (a.UnloadTimer > 0f)
            {
                a.UnloadTimer -= dt;
                a.Anim = AnimState.Unload;
                if (a.UnloadTimer <= 0f)
                {
                    FinishSelling(a);
                }
                return;
            }
            if (a.CrewOrderPending) FollowSignal(a);
            a.Motor.Update(w, a, dt);
            if (a.Motor.Isolated)
            {
                HandleIsolation(a, "isolated");
                return;
            }
            a.DecisionTimer -= dt;
            switch (a.State)
            {
                case WorkerState.Idle:
                case WorkerState.Stuck:
                    if (a.DecisionTimer <= 0f)
                    {
                        a.DecisionTimer = w.Defs.Balance.workerDecisionInterval;
                        Decide(a);
                    }
                    break;
                case WorkerState.SearchingJob:
                    PollJobSearch(a);
                    break;
                case WorkerState.MovingToJob:
                case WorkerState.ReturningToWork:
                    PollTravelToJob(a);
                    break;
                case WorkerState.Mining:
                    ContinueMining(a);
                    break;
                case WorkerState.Resting:
                    if (a.Stamina >= a.MaxStamina * 0.98f)
                    {
                        SetState(a, WorkerState.Mining);
                    }
                    break;
                case WorkerState.ReturningToCamp:
                    if (a.Query == null && a.Motor.Mode == MotorMode.Moving) ShortenHaul(a);
                    PollReturn(a);
                    break;
                case WorkerState.FollowingPlayer:
                    TickFollow(a);
                    break;
                case WorkerState.WaitingNearPlayer:
                    // Called to my miner and given nothing to do: back to work after a while instead of standing for ever.
                    if (w.Clock.SimTime - a.StateSince > w.Defs.Balance.workerCallWaitSeconds)
                    {
                        ResumeWork(a);
                    }
                    break;
                case WorkerState.Stopped:
                    break;
            }
        }

        /// <summary>One table lookup and one or two adds per worker per tick: what the automation metrics are made of.</summary>
        private void Account(WorkerAgent a, float dt)
        {
            Activity act;
            MotorMode m = a.Motor.Mode;
            int s = (int)a.State;
            act = s >= 0 && s < ActivityOf.Length ? ActivityOf[s] : Activity.Other;
            ActivitySeconds[(int)act] += dt;
            if ((act == Activity.Haul || act == Activity.Back) && m == MotorMode.Moving && a.Motor.CurrentKind == StepKind.Climb)
            {
                ClimbSeconds += dt;
            }
        }

        private void Decide(WorkerAgent a)
        {
            if (a.Dismissing)
            {
                BeginReturnToCamp(a);
                return;
            }
            if (a.OrderStopped)
            {
                SetState(a, WorkerState.Stopped);
                return;
            }
            if (a.Motor.Mode != MotorMode.Idle)
            { return; }
            if (CannotCarryMore(a))
            {
                BeginReturnToCamp(a);
                return;
            }
            if (!a.HasStaminaForStrike)
            {
                if (w.StageRules)
                {
                    // Stamina does not come back: sell what is carried, then that was the dig.
                    if (a.Backpack.IsEmpty)
                    {
                        StageCollapse(a);
                    }
                    else
                    {
                        BeginReturnToCamp(a);
                    }
                    return;
                }
                SetState(a, WorkerState.Resting);
                return;
            }
            if (TryLeaveSign(a)) return;
            if (a.IsCartDriver ? TryCartDuty(a) : a.IsPorter && TryPorterDuty(a)) return;
            if (JoinColony(a)) return;
            if (TryGearSearch(a)) return;
            long hx;
            long hy;
            double score;
            // Digging toward an area starts from the place a search chose (nearest to the area), not from wherever the
            // worker happens to stand.
            bool here = !(a.HasZone && a.ZoneApproach) || (a.HasWorkSpot && a.WorkNx == a.Motor.Nx && a.WorkNy == a.Motor.Ny);
            if (a.LookRound)
            {
                a.LookRound = false;
                here = false;
            }
            if (here && a.Order != WorkOrderMode.HighValue && JobEvaluator.BestTargetHere(w, a, out hx, out hy, out score))
            {
                StartMiningAt(a, hx, hy);
                return;
            }
            StartJobSearch(a);
        }

        /// <summary>
        /// A job search found nothing. Nobody stands about with a load on the back, and an area order that has nothing left
        /// (or nothing that can be reached) does not hold its worker for ever: the worker digs toward a buried area, and
        /// goes back to free work when the area is finished or cannot be dug.
        /// </summary>
        private void OnNoWork(WorkerAgent a)
        {
            a.NoWorkReason = "worker.no_work";
            a.NoWorkStreak++;
            SetState(a, WorkerState.Idle);
            if (!a.Backpack.IsEmpty)
            {
                a.HasWorkSpot = false;
                BeginReturnToCamp(a);
                return;
            }
            if (w.StageRules && !a.HasZone && (a.NoWorkStreak >= StageRecoverAfter || a.WideFan || a.NoWorkSince >= 0))
            {
                StageRecover(a);
                return;
            }
            if (a.HasZone)
            {
                ZoneWork left = ZoneWorkIn(a.ZoneMinX, a.ZoneMinY, a.ZoneMaxX, a.ZoneMaxY, a.Gate);
                if (left != ZoneWork.Some)
                {
                    // Players see the real reason; the director keeps reading "blocked" until it plans by level (WP2b).
                    string stuck = left == ZoneWork.OnlyLevelBlocked && !a.Directed ? "level" : "blocked";
                    ReleaseZone(a, left == ZoneWork.None ? "done" : stuck);
                    return;
                }
                if (!a.ZoneApproach)
                {
                    a.ZoneApproach = true;
                    a.NoWorkStreak = 0;
                    a.HasWorkSpot = false;
                    a.DecisionTimer = 0.2f;
                    return;
                }
                if (a.NoWorkStreak >= 3)
                {
                    // The way in was ground the level forbids: say that, not "no way" (a stronger tool would not help).
                    ReleaseZone(a, a.LevelRejects > 0 && !a.Directed ? "level" : "unreachable");
                    return;
                }
            }
            // Free work with nothing in reach (the tool is too weak, or everything near is taken): look again, less and less often.
            int step = a.NoWorkStreak < 4 ? a.NoWorkStreak - 1 : 3;
            a.DecisionTimer = 2.5f * (1 << step) + (a.Id % 5) * 0.3f;
        }

        private void ReleaseZone(WorkerAgent a, string reason)
        {
            a.ZoneApproach = false;
            a.NoWorkStreak = 0;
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

        private const int ZoneScanBudget = 400000;
        private const int ZoneCacheSize = 6;
        private readonly long[] zoneCacheRect = new long[ZoneCacheSize * 5];
        private readonly ZoneWork[] zoneCacheResult = new ZoneWork[ZoneCacheSize];
        private readonly double[] zoneCacheAt = new double[ZoneCacheSize];
        private int zoneCacheNext;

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

        /// <summary>Zone scans that missed the cache (tests and cost checks).</summary>
        public long ZoneScans;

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
            bool anyLevel = false;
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
                    anyLevel = true;
                }
                else if (z == ZoneWork.OnlyUnbreakable)
                {
                    anyUnbreakable = true;
                }
            }
            refusal = assigned > 0 ? ZoneWork.Some : (anyLevel ? ZoneWork.OnlyLevelBlocked : (anyUnbreakable ? ZoneWork.OnlyUnbreakable : ZoneWork.None));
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

        private void StartJobSearch(WorkerAgent a, int gearRank = 0)
        {
            if (a.Evaluator == null)
            {
                a.Evaluator = new JobEvaluator();
            }
            if (gearRank == 0 && w.StageRules && !a.HasZone && !a.WideFan && ScoutRunning)
            {
                // Someone is looking far for the whole crew: its answer is this worker's next place.
                SetState(a, WorkerState.Idle);
                a.DecisionTimer = 0.5f;
                return;
            }
            if (gearRank == 0 && w.StageRules && !a.HasZone && NoWorkKnown(a.Motor.Nx, a.Motor.Ny, SearchKind(a), double.NegativeInfinity))
            {
                // Another worker has just searched from this very place with the same fan and found nothing: the same
                // search would find the same (a crew starts every dig on one node).
                SharedNoWork++;
                OnNoWork(a);
                return;
            }
            a.Evaluator.Reset(w, a);
            a.Evaluator.Harvest = gearRank == 0 && SharedSearch && !a.HasZone;
            a.LevelRejects = 0;
            PathQuery q = w.NewQuery(a, 5);
            q.Mode = GoalMode.Evaluator;
            q.Evaluator = a.Evaluator;
            q.MaxNodes = w.Defs.Balance.workerJobSearchNodes;
            if (gearRank > 0)
            {
                a.Evaluator.BeginGearScan(gearRank);
                q.MaxNodes = Math.Min(q.MaxNodes, 96 * gearRank);
                q.NoAllowance = true;
            }
            a.Query = q;
            SetState(a, WorkerState.SearchingJob);
            JobSearchStats.Searches++;
            if (JobSearchStats.Timing)
            {
                long sk = (DMath.PackXY(q.StartNx, q.StartNy) << 1) | (JobEvaluator.DownFan(a) ? 1L : 0L);
                double last;
                if (statStarts.TryGetValue(sk, out last) && w.Clock.SimTime - last < 1.0)
                {
                    JobSearchStats.DuplicateStarts++;
                }
                if (statStarts.Count > 4096)
                {
                    statStarts.Clear();
                }
                statStarts[sk] = w.Clock.SimTime;
            }
            w.Paths.Submit(q);
        }

        private readonly Dictionary<long, double> statStarts = new Dictionary<long, double>();

        // ------------------------------------------------------------------ one search, many workers

        /// <summary>
        /// b waits for the search a is running: asked from the same node with the same order and fan, not begun yet, and
        /// free to walk the same routes (same jump band, jumps allowed or not alike). What the search finds from that node
        /// is what b's own search would find there.
        /// </summary>
        private bool WaitsForSameSearch(WorkerAgent a, PathQuery q, WorkerAgent b)
        {
            if (ReferenceEquals(a, b) || b.State != WorkerState.SearchingJob)
            { return false; }
            PathQuery bq = b.Query;
            if (bq == null || bq.Status != QueryStatus.Queued || bq.Mode != GoalMode.Evaluator || ReferenceEquals(bq, scoutQuery))
            { return false; }
            if (bq.StartNx != q.StartNx || bq.StartNy != q.StartNy || b.Motor.Nx != q.StartNx || b.Motor.Ny != q.StartNy)
            { return false; }
            if (bq.JumpClass != q.JumpClass || bq.AllowJumps != q.AllowJumps || bq.JumpFallback)
            { return false; }
            if (b.Order != a.Order || b.HasZone || b.WideFan != a.WideFan || b.Evaluator == null || !b.Evaluator.Harvest)
            { return false; }
            if (ColonyDigPlan.Applies(a) != ColonyDigPlan.Applies(b))
            { return false; }
            if (DigRole(a) != DigRole(b)) return false;
            // "Dig down" ranks places by how near they are to where the worker got its order: only workers that share
            // that column are served in this search's order.
            if (a.Order == WorkOrderMode.Downward && Math.Abs(b.AnchorX - a.AnchorX) > WorldConstants.CellSize)
            { return false; }
            return true;
        }

        /// <summary>How many workers wait for the search this worker is running (JobEvaluator: how far the search goes on).</summary>
        public int CountSearchWaiters(WorkerAgent a)
        {
            PathQuery q = a.Query;
            if (!SharedSearch || q == null || ReferenceEquals(q, scoutQuery))
            { return 0; }
            int n = 0;
            for (int i = 0; i < Workers.Count; i++)
            {
                if (WaitsForSameSearch(a, q, Workers[i]))
                {
                    n++;
                }
            }
            return n;
        }

        /// <summary>
        /// A place a search found, tried for a worker now: the node still stands, the worker's own fan still sees a cell it
        /// may take from there, and the cell's tile is free or its own. On success the tile is the worker's.
        /// </summary>
        private bool TakeCandidate(WorkerAgent b, JobEvaluator ev, int i, out long cx, out long cy)
        {
            cx = 0;
            cy = 0;
            if (ev.CandidateTaken(i))
            { return false; }
            int nx;
            int ny;
            ev.Candidate(i, out nx, out ny);
            if (!w.Nav.IsValidNode(nx, ny))
            { return false; }
            double score;
            if (!JobEvaluator.BestTargetAtNode(w, b, nx, ny, out cx, out cy, out score))
            { return false; }
            return TryReserve(b, cx, cy);
        }

        /// <summary>
        /// A job search has ended and its tree still stands (PathEngine, ISearchFinish). Two things happen here.
        /// 1. The searcher's place is looked at once more, now: a search runs over many frames while the crew digs on, so
        ///    the best place of a moment ago may have nothing left or be another worker's by now. The best place that still
        ///    holds is taken and its tile reserved at once (before, the worker walked to the stale one and searched again
        ///    on arrival: 8% of all stands at x1, 30% at x10). If none holds, the search ends "contended".
        /// 2. Workers that wait for the very same search (WaitsForSameSearch) get the other places it found, the one that
        ///    has waited longest first: each place is checked with that worker's own fan and rules, reserved, and the route
        ///    comes out of this search's tree. Their own searches end as succeeded without having run.
        /// </summary>
        internal void FinishSearch(WorkerAgent a, JobEvaluator ev, PathEngine engine, PathQuery q)
        {
            if (!SharedSearch || a.Dismissed || !ReferenceEquals(a.Query, q) || ReferenceEquals(q, scoutQuery))
            { return; }
            int count = ev.CandidateCount;
            if (count == 0)
            { return; }
            JobSearchStats.HarvestNodes += ev.HarvestSettled;
            ev.SortCandidates();
            long cx;
            long cy;
            int nx;
            int ny;
            bool own = false;
            for (int i = 0; i < count; i++)
            {
                if (!TakeCandidate(a, ev, i, out cx, out cy))
                { continue; }
                ev.Candidate(i, out nx, out ny);
                ev.TakeCandidate(i);
                ev.SetResult(nx, ny, cx, cy);
                own = true;
                if (i > 0)
                {
                    JobSearchStats.FinishRepicks++;
                }
                break;
            }
            if (!own)
            {
                // Everything this search found has gone or been taken while it ran: not "no work", look again.
                ev.ClearResult();
                q.FailReason = "contended";
                JobSearchStats.Contended++;
                return;
            }
            int left = count - 1;
            int unserved = 0;
            // The waiting workers, found in one pass over the crew, the one that has waited longest first.
            shareWaiters.Clear();
            for (int k = 0; k < Workers.Count; k++)
            {
                WorkerAgent c = Workers[k];
                if (!WaitsForSameSearch(a, q, c))
                { continue; }
                int at = shareWaiters.Count;
                shareWaiters.Add(c);
                while (at > 0 && shareWaiters[at - 1].Query.RequestedAt > c.Query.RequestedAt)
                {
                    shareWaiters[at] = shareWaiters[at - 1];
                    at--;
                }
                shareWaiters[at] = c;
            }
            // Two waiting workers in a row that none of the places suits: the places are used up for this crew.
            for (int wi = 0; wi < shareWaiters.Count && left > 0 && unserved < 2; wi++)
            {
                WorkerAgent b = shareWaiters[wi];
                unserved++;
                for (int i = 0; i < count; i++)
                {
                    if (!TakeCandidate(b, ev, i, out cx, out cy))
                    { continue; }
                    ev.Candidate(i, out nx, out ny);
                    if (!engine.RouteTo(q, nx, ny, b.Query))
                    {
                        ReleaseTile(b);
                        continue;
                    }
                    ev.TakeCandidate(i);
                    left--;
                    b.Evaluator.SetResult(nx, ny, cx, cy);
                    b.Query.Status = QueryStatus.Succeeded;
                    JobSearchStats.SharedHandouts++;
                    unserved = 0;
                    break;
                }
            }
        }

        private readonly List<WorkerAgent> shareWaiters = new List<WorkerAgent>();

        private void PollJobSearch(WorkerAgent a)
        {
            PathQuery q = a.Query;
            if (q == null)
            {
                SetState(a, WorkerState.Idle);
                return;
            }
            bool scout = ReferenceEquals(q, scoutQuery);
            if (q.Evaluator is JobEvaluator survey && survey.GearScan)
            {
                // A small tool survey cannot inherit or publish a whole-mine
                // failure. Let normal scouting take over from an empty pocket.
                if (!q.IsDone) return;
                if (q.Status != QueryStatus.Succeeded)
                {
                    a.Query = null;
                    SetState(a, WorkerState.Idle);
                    a.DecisionTimer = 0;
                    return;
                }
            }
            if (!q.IsDone)
            {
                if (!scout && q.Status == QueryStatus.Queued && w.StageRules && !a.HasZone && NoWorkKnown(q.StartNx, q.StartNy, SearchKind(a), q.RequestedAt))
                {
                    // Still waiting its turn, and the same search (place, fan) has failed for someone else meanwhile.
                    SharedNoWork++;
                    CancelQuery(a);
                    OnNoWork(a);
                }
                return;
            }
            a.Query = null;
            if (a.StatBreakSearch)
            {
                a.StatBreakSearch = false;
                JobSearchStats.BreakSearchDone++;
                JobSearchStats.BreakSearchExpanded += q.Expanded;
                if (q.Status != QueryStatus.Succeeded)
                {
                    JobSearchStats.BreakSearchFailed++;
                }
            }
            if (scout)
            {
                scoutQuery = null;
                if (q.Status == QueryStatus.Succeeded)
                {
                    // Ground the crew can dig, and the way there: the front's new place (this worker walks to it now).
                    NoteWorkFront(q.EndNx, q.EndNy);
                }
                else
                {
                    scoutNextAt = w.Clock.SimTime + ScoutRetrySeconds;
                    a.FrontTries = FrontTriesMax;
                }
            }
            if (q.Status == QueryStatus.Failed && q.FailReason == "contended")
            {
                // The search found places and all of them went to others while it ran: there is work, look again.
                SetState(a, WorkerState.Idle);
                a.DecisionTimer = w.Defs.Balance.workerDecisionInterval;
                return;
            }
            if (q.Status != QueryStatus.Succeeded)
            {
                if (!scout && w.StageRules && !a.HasZone && q.Status == QueryStatus.Failed)
                {
                    NoteNoWork(q.StartNx, q.StartNy, SearchKind(a));
                }
                OnNoWork(a);
                return;
            }
            if (SignAtNode(q.EndNx,q.EndNy) || !TryReserve(a, a.Evaluator.CellX, a.Evaluator.CellY))
            {
                // Another worker took the tile between the search's end and now: there is work, look again.
                JobSearchStats.ReserveRefused++;
                SetState(a, WorkerState.Idle);
                a.DecisionTimer = w.Defs.Balance.workerDecisionInterval;
                return;
            }
            a.NoWorkStreak = 0;
            a.NoWorkSince = -1;
            a.FrontTries = 0;
            a.JobCellX = a.Evaluator.CellX;
            a.JobCellY = a.Evaluator.CellY;
            a.WorkNx = q.EndNx;
            a.WorkNy = q.EndNy;
            a.HasWorkSpot = true;
            a.NoWorkReason = null;
            a.StatSearchStrikes = a.LifetimeStrikes;
            a.StatFromSearch = true;
            a.Motor.SetPath(w, a, q.Steps);
            SetState(a, WorkerState.MovingToJob);
            if (q.Steps.Count == 0)
            {
                PollTravelToJob(a);
            }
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
                if (q.Status != QueryStatus.Succeeded && q.NoAllowance)
                {
                    if (a.IsCartDriver) CartRouteFailed(a);
                    // The short way on to the old place was not found: not a failure, the nearest work is asked for from here.
                    JobSearchStats.RouteFailed[cat]++;
                    JobSearchStats.BrokenToSearch++;
                    a.StatBreakSearch = true;
                    a.HasWorkSpot = false;
                    SetState(a, WorkerState.Idle);
                    a.DecisionTimer = 0f;
                    return;
                }
                if (q.Status != QueryStatus.Succeeded)
                {
                    if (a.IsCartDriver) CartRouteFailed(a);
                    JobSearchStats.RouteFailed[cat]++;
                    a.HasWorkSpot = false;
                    RegisterFailure(a);
                    SetState(a, WorkerState.Idle);
                    if(w.SignPlaced && q.Mode==GoalMode.Predicate)
                    {
                        // An enclosed worker can retry when another miner opens
                        // a way out. Removing the sign wakes them immediately.
                        if(a.NoWorkSince<0) a.NoWorkSince=w.Clock.SimTime;
                        a.DecisionTimer=1f;
                    }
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
            q.FrameDescent = q.ShaftReturn || a.ApproachingSign || Colony.DescendingNearSign(a, nx, ny);
            if (q.FrameDescent) q.AllowHierarchy = false;
            q.MaxNodes = w.Defs.Balance.workerPathMaxNodes;
            a.Query = q;
            w.Paths.Submit(q);
        }

        /// <summary>False: a walk to a job that breaks asks for a route to the same place with the long limit, as before (A/B measurements only).</summary>
        public bool BoundedJobReroute = true;

        private bool JoinColony(WorkerAgent a)
        {
            if (!Colony.TryJoin(a, a.Motor.Ny)) return false;
            SendToWork(a, a.WorkNx, a.WorkNy);
            return true;
        }

        private void ContinueMining(WorkerAgent a)
        {
            if (a.Motor.Mode != MotorMode.Idle)
            { return; }
            if (a.Dismissing || a.OrderStopped)
            {
                SetState(a, WorkerState.Idle);
                return;
            }
            if (CannotCarryMore(a) || (!w.StageRules && a.LastStrike != null && a.LastStrike.CapacityBlocked > 0 && a.Backpack.Fill01 > 0.5f))
            {
                a.HasWorkSpot = true;
                a.WorkNx = a.Motor.Nx;
                a.WorkNy = a.Motor.Ny;
                if (a.LastStrike != null)
                {
                    a.LastStrike.CapacityBlocked = 0;
                }
                BeginReturnToCamp(a);
                return;
            }
            if (!a.HasStaminaForStrike)
            {
                if (w.StageRules)
                {
                    // Stamina does not come back: sell what is carried, then that was the dig.
                    if (a.Backpack.IsEmpty)
                    {
                        StageCollapse(a);
                    }
                    else
                    {
                        BeginReturnToCamp(a);
                    }
                    return;
                }
                SetState(a, WorkerState.Resting);
                return;
            }
            if (TryLeaveSign(a)) return;
            if (a.IsCartDriver ? TryCartDuty(a) : a.IsPorter && TryPorterDuty(a)) return;
            if (a.LifetimeStrikes != a.SeenStrikes)
            {
                // A swing has landed since the last look. Two in a row that broke nothing (and not for a full backpack)
                // mean the blow keeps landing on something that cannot be broken: leave that cell alone for a while.
                bool broke = a.LifetimeCellsMined != a.SeenCells || (a.LastStrike != null && a.LastStrike.CapacityBlocked > 0);
                a.SeenStrikes = a.LifetimeStrikes;
                a.SeenCells = a.LifetimeCellsMined;
                a.EmptySwings = broke ? 0 : a.EmptySwings + 1;
                // A blow the level forbids will not succeed later either (the ground changed after the choice): leave at once.
                bool levelOnly = !broke && a.LastStrike != null && a.LastStrike.LevelBlocked > 0;
                if (a.EmptySwings >= 2 || levelOnly)
                {
                    a.EmptySwings = 0;
                    a.AvoidCellX = a.JobCellX;
                    a.AvoidCellY = a.JobCellY;
                    a.AvoidUntil = w.Clock.SimTime + 20.0;
                }
            }
            long hx;
            long hy;
            double score;
            if (TryGearSearch(a)) return;
            // Swept fan: a fixed one kept extending the same ray line into a 1 cm scratch (see SweepOffsetDegrees).
            bool found = JobEvaluator.BestTargetSwept(w, a, out hx, out hy, out score);
            if (found && a.Order == WorkOrderMode.HighValue && score < HighValueKeepScore)
            {
                found = false;
            }
            if (a.StatFromSearch && a.State == WorkerState.Mining)
            {
                a.StatFromSearch = false;
                JobSearchStats.StandsReached++;
                if (!found)
                {
                    JobSearchStats.WastedTrips++;
                }
            }
            if (!found)
            {
                a.HasWorkSpot = false;
                SetState(a, WorkerState.Idle);
                a.DecisionTimer = 0f;
                return;
            }
            StartMiningAt(a, hx, hy);
        }

        private void StartMiningAt(WorkerAgent a, long hx, long hy)
        {
            if (SignBlocksStrike(a,hx,hy) || !TryReserve(a, hx, hy))
            {
                // The tile is another worker's (the target was free when it was chosen, in this same step): look again.
                JobSearchStats.ReserveRefused++;
                a.HasWorkSpot = false;
                SetState(a, WorkerState.Idle);
                a.DecisionTimer = w.Defs.Balance.workerDecisionInterval;
                return;
            }
            if (a.TripStartAt >= 0 && a.TripSold)
            {
                // Back at work after a sale: one whole trip (backpack full -> working again).
                TripSecondsSum += w.Clock.SimTime - a.TripStartAt;
                TripCount++;
                a.TripStartAt = -1;
                a.TripSold = false;
            }
            if (a.ZoneApproach && a.HasZone && a.ZoneContains(hx, hy))
            {
                // The area is in reach: from here on only its own cells count.
                a.ZoneApproach = false;
            }
            a.JobCellX = hx;
            a.JobCellY = hy;
            a.HasWorkSpot = true;
            a.WorkNx = a.Motor.Nx;
            a.WorkNy = a.Motor.Ny;
            a.NoWorkSince = -1;
            a.FrontTries = 0;
            if (a.State != WorkerState.Mining)
            {
                a.State = WorkerState.Mining;
                a.StateSince = w.Clock.SimTime;
            }
            a.GearTargetKind = DigRole(a);
            if (a.GearTargetKind!=StaffGear.None)
            {
                a.GearSwingX=DMath.CellOfMeters(a.Motor.X);
                a.GearAim=a.GearTargetKind==StaffGear.Pick ? a.Loadout.digPlan : w.GearPriorityOre(a)?.Id ?? 0;
            }
            a.BeginSwing(w, hx, hy);
        }

        // ------------------------------------------------------------------ stage rules: work recovery

        /// <summary>
        /// The crew's work front (stage rules): the nodes where someone last stood and took ground, one per 1.6 m square,
        /// the newest FrontCapacity of them. Kept from dig to dig on the same stage (the ground stays as it was dug) and
        /// cleared when a new stage begins. Not saved: after a load the first strikes of the dig fill it again.
        /// </summary>
        public const int FrontCapacity = 32;
        private const int FrontCellShift = 4;
        /// <summary>Walks to the front one worker makes before it looks all round from where it stands.</summary>
        public const int FrontTriesMax = 2;
        private readonly int[] frontNx = new int[FrontCapacity];
        private readonly int[] frontNy = new int[FrontCapacity];
        private int frontCount;
        private int frontNext;
        /// <summary>Goes up whenever the front gets a new place (a worker out of work looks at the front again).</summary>
        public long FrontStamp;
        /// <summary>Job searches not run because the same search (place, fan) had just failed for another worker.</summary>
        public long SharedNoWork;
        /// <summary>Workers sent to a place of the front by the recovery.</summary>
        public long FrontSends;

        public int FrontCount
        {
            get { return frontCount; }
        }

        /// <summary>
        /// The far look: when the front has no place for a worker out of work, one worker searches for the whole crew with
        /// the order's own fan as far as a route may go (workerPathMaxNodes instead of workerJobSearchNodes). What it finds
        /// is the front's new place. One such search at a time, and after one that found nothing not again for
        /// ScoutRetrySeconds: the cost is one long search now and then, never one per worker.
        /// </summary>
        public const double ScoutRetrySeconds = 30.0;
        private PathQuery scoutQuery;
        private double scoutNextAt;
        /// <summary>Far looks started (see scoutQuery).</summary>
        public long Scouts;

        private bool ScoutRunning
        {
            get { return scoutQuery != null && !scoutQuery.IsDone; }
        }

        private void StartScout(WorkerAgent a)
        {
            if (a.Evaluator == null)
            {
                a.Evaluator = new JobEvaluator();
            }
            a.WideFan = false;
            a.Evaluator.Reset(w, a);
            a.LevelRejects = 0;
            PathQuery q = w.NewQuery(a, 5);
            q.Mode = GoalMode.Evaluator;
            q.Evaluator = a.Evaluator;
            q.MaxNodes = w.Defs.Balance.workerPathMaxNodes;
            a.Query = q;
            scoutQuery = q;
            Scouts++;
            SetState(a, WorkerState.SearchingJob);
            w.Paths.Submit(q);
        }

        public void NoteWorkFront(int nx, int ny)
        {
            Colony.ObserveStand(nx, ny);
            int cx = nx >> FrontCellShift;
            int cy = ny >> FrontCellShift;
            for (int i = 0; i < frontCount; i++)
            {
                if ((frontNx[i] >> FrontCellShift) == cx && (frontNy[i] >> FrontCellShift) == cy)
                {
                    frontNx[i] = nx;
                    frontNy[i] = ny;
                    return;
                }
            }
            int at;
            if (frontCount < FrontCapacity)
            {
                at = frontCount++;
            }
            else
            {
                at = frontNext;
                frontNext = (frontNext + 1) % FrontCapacity;
            }
            frontNx[at] = nx;
            frontNy[at] = ny;
            FrontStamp++;
        }

        public void ClearWorkFront()
        {
            frontCount = 0;
            frontNext = 0;
            FrontStamp++;
            scoutNextAt = 0.0;
        }

        /// <summary>The order's own fan found nothing from here: this is no place of the front any more.</summary>
        private void DropFrontNear(int nx, int ny)
        {
            int cx = nx >> FrontCellShift;
            int cy = ny >> FrontCellShift;
            for (int i = frontCount - 1; i >= 0; i--)
            {
                if ((frontNx[i] >> FrontCellShift) == cx && (frontNy[i] >> FrontCellShift) == cy)
                {
                    frontCount--;
                    frontNx[i] = frontNx[frontCount];
                    frontNy[i] = frontNy[frontCount];
                }
            }
            if (frontNext >= frontCount)
            {
                frontNext = 0;
            }
        }

        /// <summary>A place of the front for this worker: spread over the places by id, never the square it stands in, only nodes that still stand.</summary>
        private bool PickFront(WorkerAgent a, out int nx, out int ny)
        {
            nx = 0;
            ny = 0;
            int n = frontCount;
            if (n == 0)
            { return false; }
            int cx = a.Motor.Nx >> FrontCellShift;
            int cy = a.Motor.Ny >> FrontCellShift;
            int start = (int)(((uint)a.Id + (uint)a.FrontTries * 7u) % (uint)n);
            for (int k = 0; k < n; k++)
            {
                int i = (start + k) % n;
                if ((frontNx[i] >> FrontCellShift) == cx && (frontNy[i] >> FrontCellShift) == cy)
                { continue; }
                if (!w.Nav.IsValidNode(frontNx[i], frontNy[i]) || SignAtNode(frontNx[i],frontNy[i]))
                { continue; }
                nx = frontNx[i];
                ny = frontNy[i];
                return true;
            }
            return false;
        }

        // A failed job search says the same for every worker that asks from the same node with the same fan (stage rules:
        // one gate, no areas; only tile reservations differ, and a searching worker holds none). Remembered for a moment,
        // so a crew standing on one node runs the search once, not once each.
        private const int NoWorkMemoSize = 8;
        private const double NoWorkMemoSeconds = 2.5;
        private readonly int[] noWorkMemoNx = new int[NoWorkMemoSize];
        private readonly int[] noWorkMemoNy = new int[NoWorkMemoSize];
        private readonly int[] noWorkMemoKind = new int[NoWorkMemoSize];
        private readonly double[] noWorkMemoAt = { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
        private int noWorkMemoNext;

        // Manual orders use a different target filter from ordinary crew work.
        private static int SearchKind(WorkerAgent a)
        {
            return (JobEvaluator.DownFan(a) ? 1 : 0) | (ColonyDigPlan.Applies(a) ? 2 : 0);
        }

        private void NoteNoWork(int nx, int ny, int kind)
        {
            int at = -1;
            for (int i = 0; i < NoWorkMemoSize; i++)
            {
                if (noWorkMemoNx[i] == nx && noWorkMemoNy[i] == ny && noWorkMemoKind[i] == kind)
                {
                    at = i;
                    break;
                }
            }
            if (at < 0)
            {
                at = noWorkMemoNext;
                noWorkMemoNext = (noWorkMemoNext + 1) % NoWorkMemoSize;
            }
            noWorkMemoNx[at] = nx;
            noWorkMemoNy[at] = ny;
            noWorkMemoKind[at] = kind;
            noWorkMemoAt[at] = w.Clock.SimTime;
        }

        /// <summary>A search from this node with this fan failed within the last moment, and not before `since`.</summary>
        private bool NoWorkKnown(int nx, int ny, int kind, double since)
        {
            double now = w.Clock.SimTime;
            for (int i = 0; i < NoWorkMemoSize; i++)
            {
                if (noWorkMemoNx[i] == nx && noWorkMemoNy[i] == ny && noWorkMemoKind[i] == kind && now - noWorkMemoAt[i] <= NoWorkMemoSeconds && noWorkMemoAt[i] >= since)
                { return true; }
            }
            return false;
        }

        /// <summary>
        /// Searches in a row that must find nothing before a worker leaves its place for the front (StageRecover). In a big
        /// crew a search also fails because everything near is taken by others for the moment, and that passes by itself:
        /// measured with 485 workers on stage 9, leaving at the first failure cost 5% of the ground mined in the same time
        /// (workers walked off from work that was free again 2.5 s later). The first two failures wait as before (2.5 s,
        /// 5 s); a pit that is really empty costs each worker those 8 s once a dig.
        /// </summary>
        public const int StageRecoverAfter = 3;

        /// <summary>
        /// Stage rules: a job search found nothing and the worker carries nothing. The search only sees what a few thousand
        /// nodes around the worker show to its fan: on a stage dug again and again the pit round the start is empty to
        /// the floor and the ground left is tens of metres off, so a whole crew stood at the start for the rest of the dig.
        /// In this order:
        ///   1. a place of the crew's front (where ground was last taken), searched from there with the order's own fan,
        ///      FrontTriesMax walks at most; if the front has no place (a loaded game, a front dug out), one far look for
        ///      the whole crew finds it one (StartScout);
        ///   2. all round from where the worker stands (walls and ceilings, not only down);
        ///   3. no work: wait, look again less and less often (and at once when the front gets a new place). After
        ///      stage.noWorkEndSeconds of that the dig no longer waits for this worker (GameWorld.StageWorkerDone).
        /// Any search or strike that succeeds ends the spell.
        /// </summary>
        private void StageRecover(WorkerAgent a)
        {
            int nx;
            int ny;
            if (!a.WideFan)
            {
                DropFrontNear(a.Motor.Nx, a.Motor.Ny);
                if (a.FrontTries < FrontTriesMax)
                {
                    if (PickFront(a, out nx, out ny))
                    {
                        a.FrontTries++;
                        SendToFront(a, nx, ny);
                        return;
                    }
                    if (ScoutRunning)
                    {
                        a.DecisionTimer = 0.5f;
                        return;
                    }
                    if (w.Clock.SimTime >= scoutNextAt)
                    {
                        StartScout(a);
                        return;
                    }
                }
                a.WideFan = true;
                // The front as it is now has been tried: only a new place sends this worker walking again.
                a.FrontSeen = FrontStamp;
                long hx;
                long hy;
                double score;
                if (JobEvaluator.BestTargetHere(w, a, out hx, out hy, out score))
                {
                    StartMiningAt(a, hx, hy);
                    return;
                }
                StartJobSearch(a);
                return;
            }
            if (a.FrontSeen != FrontStamp)
            {
                // Someone has taken ground at a new place since this worker last looked: go there, with the order's own fan.
                a.FrontSeen = FrontStamp;
                a.FrontTries = 0;
                if (PickFront(a, out nx, out ny))
                {
                    a.FrontTries = 1;
                    SendToFront(a, nx, ny);
                    return;
                }
            }
            if (a.NoWorkSince < 0)
            {
                a.NoWorkSince = w.Clock.SimTime;
            }
            if (!ScoutRunning && w.Clock.SimTime >= scoutNextAt)
            {
                // Still nothing: look far again now and then (the no-work clock keeps running meanwhile).
                StartScout(a);
                return;
            }
            int step = a.NoWorkStreak < 4 ? Math.Max(0, a.NoWorkStreak - 1) : 3;
            a.DecisionTimer = 2.5f * (1 << step) + (a.Id % 5) * 0.3f;
        }

        private void SendToFront(WorkerAgent a, int nx, int ny)
        {
            int streak = a.NoWorkStreak;
            FrontSends++;
            a.WideFan = false;
            a.NoWorkSince = -1;
            SendToWork(a, nx, ny);
            // The spell is not over until work is found: the waits between looks keep growing.
            a.NoWorkStreak = streak;
        }

        /// <summary>
        /// Stage rules: this worker has stamina but has had no work anywhere for `seconds` and stands with an empty backpack
        /// (not walking, searching, waiting for a route, selling or swinging).
        /// </summary>
        public bool OutOfWork(WorkerAgent a, float seconds)
        {
            return a.NoWorkSince >= 0 && a.State == WorkerState.Idle && a.Query == null && a.Backpack.IsEmpty && !a.IsSwinging
                && a.Motor.Mode == MotorMode.Idle && w.Clock.SimTime - a.NoWorkSince >= seconds;
        }

        // ------------------------------------------------------------------ return / sell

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
                porter.HasWorkSpot = true;
                porter.WorkNx = porter.Motor.Nx;
                porter.WorkNy = porter.Motor.Ny;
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

        private void BeginReturnToCamp(WorkerAgent a)
        {
            if (TryLoadCartBeforeReturn(a)) return;
            if (!w.ReturningToPost && w.CrewCarrierCount > 0 && !a.IsPorter && !a.IsCartDriver && !a.Dismissing && !a.StageOut && a.Backpack.IsFull &&
                a.Motor.Mode == MotorMode.Idle && (a.State == WorkerState.Mining || a.State == WorkerState.Idle))
            {
                int start = a.PorterTeamStart;
                for (int i = start; i < Math.Min(start + 4, Count); i++)
                {
                    WorkerAgent porter = Workers[i];
                    if (porter.IsPorter && !porter.IsCartDriver && HandOff(a, porter))
                    {
                        porter.HasWorkSpot = true;
                        porter.WorkNx = porter.Motor.Nx;
                        porter.WorkNy = porter.Motor.Ny;
                        BeginReturnToCamp(porter);
                        SetState(a, WorkerState.Idle);
                        a.DecisionTimer = 0;
                        return;
                    }
                }
            }
            if (!a.Dismissing && (a.TripStartAt < 0 || a.TripSold))
            {
                a.TripStartAt = w.Clock.SimTime;
                a.TripSold = false;
            }
            CancelQuery(a);
            if (w.Facilities.SalePointAtFoot(a.Motor.X, a.Motor.Y) != null && a.Motor.Mode == MotorMode.Idle)
            {
                SetState(a, WorkerState.Selling);
                a.UnloadTimer = a.Backpack.IsEmpty ? 0.05f : w.CrewUnloadSeconds(a);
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
                Remove(a);
                if (WorkerDismissed != null)
                {
                    WorkerDismissed(a);
                }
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

        public void NotifyArrivedFromSale(WorkerAgent a)
        {
            if (WorkerArrivedFromSale != null)
            {
                WorkerArrivedFromSale(a);
            }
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

        // ------------------------------------------------------------------ spatial hash

        private void RebuildSpatial()
        {
            spatialBuiltAt = w.Clock.SimTime;
            foreach (KeyValuePair<long, List<WorkerAgent>> kv in spatial)
            {
                kv.Value.Clear();
                listPool.Push(kv.Value);
            }
            spatial.Clear();
            for (int i = 0; i < Workers.Count; i++)
            {
                WorkerAgent a = Workers[i];
                long key = SpatialKey(a.Motor.X, a.Motor.Y);
                List<WorkerAgent> list;
                if (!spatial.TryGetValue(key, out list))
                {
                    list = listPool.Count > 0 ? listPool.Pop() : new List<WorkerAgent>(4);
                    spatial[key] = list;
                }
                list.Add(a);
            }
        }

        private static long SpatialKey(double x, double y)
        {
            return DMath.PackXY((int)Math.Floor(x / SpatialCell), (int)Math.Floor(y / SpatialCell));
        }

        /// <summary>Neighbours within radius using the spatial hash (no N^2 scan).</summary>
        public void QueryNear(double x, double y, double radius, List<WorkerAgent> output)
        {
            int cx0 = (int)Math.Floor((x - radius) / SpatialCell);
            int cx1 = (int)Math.Floor((x + radius) / SpatialCell);
            int cy0 = (int)Math.Floor((y - radius) / SpatialCell);
            int cy1 = (int)Math.Floor((y + radius) / SpatialCell);
            double r2 = radius * radius;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    List<WorkerAgent> list;
                    if (!spatial.TryGetValue(DMath.PackXY(cx, cy), out list))
                    { continue; }
                    for (int i = 0; i < list.Count; i++)
                    {
                        WorkerAgent a = list[i];
                        if (a.Dismissed)
                        { continue; }
                        double dx = a.Motor.X - x;
                        double dy = a.Motor.Y - y;
                        if (dx * dx + dy * dy <= r2)
                        {
                            output.Add(a);
                        }
                    }
                }
            }
        }

        public int CountInState(WorkerState s)
        {
            int c = 0;
            for (int i = 0; i < Workers.Count; i++)
            {
                if (Workers[i].State == s)
                {
                    c++;
                }
            }
            return c;
        }
    }
}
