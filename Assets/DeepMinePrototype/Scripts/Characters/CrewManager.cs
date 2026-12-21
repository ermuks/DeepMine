using System;
using System.Collections.Generic;

namespace DeepMine
{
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

    /// <summary>
    /// Central simulation of all hired workers (no per-worker MonoBehaviour.Update). Every worker runs the same exact rules
    /// on or off screen: real movement distance, real swing time, exact backpack and sale rules. Only visuals are culled.
    /// </summary>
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

        /// <summary>
        /// False: a reservation is written over whoever holds the tile, as before (kept for A/B measurements only).
        /// </summary>
        public bool StrictReserve = true;
        /// <summary>
        /// False: every job search serves its own worker only and its result is not looked at again when it ends, as
        /// before (kept for A/B measurements only).
        /// </summary>
        public bool SharedSearch = true;

        private readonly List<PathStep> escapeSteps = new List<PathStep>(16);

        private const int ZoneScanBudget = 400000;
        private const int ZoneCacheSize = 6;
        private readonly long[] zoneCacheRect = new long[ZoneCacheSize * 5];
        private readonly ZoneWork[] zoneCacheResult = new ZoneWork[ZoneCacheSize];
        private readonly double[] zoneCacheAt = new double[ZoneCacheSize];
        private int zoneCacheNext;
        /// <summary>Zone scans that missed the cache (tests and cost checks).</summary>
        public long ZoneScans;

        private readonly Dictionary<long, double> statStarts = new Dictionary<long, double>();
        private readonly List<WorkerAgent> shareWaiters = new List<WorkerAgent>();
        /// <summary>False: a walk to a job that breaks asks for a route to the same place with the long limit, as before (A/B measurements only).</summary>
        public bool BoundedJobReroute = true;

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

        /// <summary>
        /// Searches in a row that must find nothing before a worker leaves its place for the front (StageRecover). In a big
        /// crew a search also fails because everything near is taken by others for the moment, and that passes by itself:
        /// measured with 485 workers on stage 9, leaving at the first failure cost 5% of the ground mined in the same time
        /// (workers walked off from work that was free again 2.5 s later). The first two failures wait as before (2.5 s,
        /// 5 s); a pit that is really empty costs each worker those 8 s once a dig.
        /// </summary>
        public const int StageRecoverAfter = 3;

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
            InvalidateNoWorkMemo();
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
            InterruptWork(a);
            FinishDismissal(a);
        }

        private void FinishDismissal(WorkerAgent a)
        {
            Remove(a);
            if (WorkerDismissed != null)
            {
                WorkerDismissed(a);
            }
        }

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

        private void InterruptWork(WorkerAgent a)
        {
            CancelQuery(a);
            a.CancelSwingBeforeImpact();
            a.Motor.Stop(w, a);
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
            // Reloading drops pending routes. Stagger the first decisions over
            // seven simulation ticks without leaving a loaded shift standing.
            a.DecisionTimer = WorkingAfterOil ? (a.Id % 7) / 60f : 0.2f + (a.Id % 7) * 0.05f;
        }

        // Once the bottom is open the deepest known tile no longer advances.
        // Keep the descent, legacy stage mode and their route choices unchanged.
        private bool WorkingAfterOil => w.ContinuousMining && w.OilFieldReached;

        /// <summary>Stage rules: the worker does nothing more this dig (out of stamina and sold, down, or the dig is over).</summary>
        public void StageCollapse(WorkerAgent a)
        {
            CancelQuery(a);
            a.EndStageActions();
            a.Motor.Stop(w, a);
            SetState(a, WorkerState.Stopped);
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
            float swingCarry = 0f;
            if (a.IsSwinging)
            {
                bool hadJob = a.Job != null;
                a.UpdateSwing(w, dt);
                if (a.ImpactThisFrame && a.LastStrike != null && a.LastStrike.CapacityBlocked > 0)
                {
                    RememberWorkSpot(a);
                }
                // A trained crew can start the next wind-up on the finishing
                // step. Recheck footing, capacity and the target as usual.
                // Never spend a second impact or carry time through a job.
                if (!w.ContinuousMining || a.IsSwinging || hadJob || a.RangeLevel == 0 ||
                    a.State != WorkerState.Mining || a.Motor.Mode != MotorMode.Idle || a.StageOut ||
                    a.CrewOrderPending || a.Dismissing || a.OrderStopped) return;
                if (w.Magma.ActiveCount > 0 && LeaveHotFooting(a)) return;
                swingCarry = Math.Max(0f, a.SwingTime - a.SwingDuration);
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
                    if (swingCarry > 0f && a.IsSwinging)
                        a.SwingTime = Math.Min(swingCarry, a.SwingDuration);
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

        private static void RememberWorkSpot(WorkerAgent a)
        {
            a.HasWorkSpot = true;
            a.WorkNx = a.Motor.Nx;
            a.WorkNy = a.Motor.Ny;
        }

        // Idle workers and workers between swings give the same tasks priority
        // once they have handled their own backpack capacity rules.
        private bool TryDivertFromMining(WorkerAgent a)
        {
            if (!a.HasStaminaForStrike)
            {
                // Stage stamina does not regenerate. Sell any cargo before stopping.
                if (!w.StageRules) SetState(a, WorkerState.Resting);
                else if (a.Backpack.IsEmpty) StageCollapse(a);
                else BeginReturnToCamp(a);
                return true;
            }
            if (TryLeaveSign(a)) return true;
            return a.IsCartDriver ? TryCartDuty(a) : a.IsPorter && TryPorterDuty(a);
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
            if (TryDivertFromMining(a)) return;
            if (JoinColony(a)) return;
            if (TryGearSearch(a)) return;
            // Digging toward an area starts from the place a search chose (nearest to the area), not from wherever the
            // worker happens to stand.
            bool here = !(a.HasZone && a.ZoneApproach) || (a.HasWorkSpot && a.WorkNx == a.Motor.Nx && a.WorkNy == a.Motor.Ny);
            if (a.LookRound)
            {
                a.LookRound = false;
                here = false;
            }
            MineHereOrSearch(a, here && a.Order != WorkOrderMode.HighValue);
        }

        private void MineHereOrSearch(WorkerAgent a, bool checkHere)
        {
            if (checkHere && JobEvaluator.BestTargetHere(w, a, out long hx, out long hy, out _))
                StartMiningAt(a, hx, hy);
            else
                StartJobSearch(a);
        }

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
                RememberWorkSpot(a);
                if (a.LastStrike != null)
                {
                    a.LastStrike.CapacityBlocked = 0;
                }
                BeginReturnToCamp(a);
                return;
            }
            if (TryDivertFromMining(a)) return;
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
            RememberWorkSpot(a);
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
    }
}
