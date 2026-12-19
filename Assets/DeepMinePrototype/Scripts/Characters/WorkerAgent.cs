using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum WorkerState
    {
        Idle = 0,
        SearchingJob = 1,
        MovingToJob = 2,
        Mining = 3,
        Resting = 4,
        ReturningToCamp = 5,
        Selling = 6,
        ReturningToWork = 7,
        FollowingPlayer = 8,
        WaitingNearPlayer = 9,
        Stopped = 10,
        Stuck = 11,
        Count = 12
    }

    public enum WorkOrderMode
    {
        Auto = 0,
        Nearby = 1,
        Downward = 2,
        HighValue = 3,
        Zone = 4
    }

    public sealed class WorkerAgent : Agent
    {
        public Resume Resume;
        // Keep office purchases on the hired miner. Never modify the original
        // resume, a pending applicant, or the separate XP/mastery progression.
        internal int[] Training;
        internal string OfficeName;
        internal StaffLoadout Loadout;
        public StaffGear EquippedGear => Loadout?.equipped ?? StaffGear.None;
        internal StaffGear GearTargetKind;
        internal int GearAim;
        internal long GearSwingX;
        internal long GearSweepAtStrike;
        internal double GearSweepAtTime;
        public bool Favorite { get; internal set; }
        public int Stars { get; internal set; } = 1;
        public int StarXp { get; internal set; }
        // Shift roles never replace a miner's persistent identity or personal XP.
        public bool IsPorter { get; internal set; }
        public bool IsCartDriver { get; internal set; }
        public int CartHauls { get; internal set; }
        public long CartHaulGrams { get; internal set; }
        // A hand-off is not a second strike. The seller may be a different
        // worker, so never add these two measurements together.
        public long ShiftMinedGrams { get; internal set; }
        public long ShiftSoldGrams { get; internal set; }
        internal long CartGramRemainder;
        internal double CartDeparture = -1;
        internal int PorterTeamStart;
        internal double PorterNextMeet;
        internal bool CrewOrderPending;
        public WorkerState State = WorkerState.Idle;
        public WorkOrderMode Order = WorkOrderMode.Auto;
        public bool OrderStopped;
        public int Team;
        public bool HasZone;
        public long ZoneMinX;
        public long ZoneMinY;
        public long ZoneMaxX;
        public long ZoneMaxY;
        public double AnchorX;
        public double AnchorY;
        public PathQuery Query;
        public JobEvaluator Evaluator;
        public long JobCellX;
        public long JobCellY;
        public long ReservedTile = long.MinValue;
        /// <summary>Measurement (JobSearchStats): the worker is on its way to a stand a job search chose.</summary>
        public bool StatFromSearch;
        public long StatSearchStrikes;
        /// <summary>Measurement: why the node route in flight was asked for (0 back from a sale, 1 path broke on the way to a job, 2 path broke on the way back, 3 sent to a place).</summary>
        public int StatRouteCat;
        public bool StatBreakSearch;
        public bool HasWorkSpot;
        internal bool ApproachingSign;
        internal bool FollowShaft;
        internal int LastJoinNy = int.MaxValue;
        public int WorkNx;
        public int WorkNy;
        public float DecisionTimer;
        public int Failures;
        public double FirstFailureAt = -1;
        public bool Dismissing;
        public bool Dismissed;
        public double HiredAt;
        public double FollowRepathAt;
        public double FollowTargetX;
        public double FollowTargetY;
        public int FollowSlot;
        public string NoWorkReason;
        /// <summary>Job searches in a row that found nothing.</summary>
        public int NoWorkStreak;
        /// <summary>
        /// Stage rules: the order's own fan (down) found nothing where the worker stands and nowhere at the crew's front, so
        /// it looks all round (walls, ceilings) until the dig ends or it is sent to a new place at the front.
        /// </summary>
        public bool WideFan;
        /// <summary>Stage rules: walks to places of the crew's work front since this worker last had work.</summary>
        public int FrontTries;
        /// <summary>CrewManager.FrontStamp when this worker last found no place at the front worth walking to.</summary>
        public long FrontSeen = -1;
        /// <summary>
        /// Stage rules: sim time since when this worker has had no work anywhere (its own fan, the crew's front and all
        /// round were all tried); -1 while it works or still tries. It keeps looking, less and less often.
        /// </summary>
        public double NoWorkSince = -1;
        /// <summary>Area order: no cell of the area is in reach yet, so the worker digs its way toward it.</summary>
        public bool ZoneApproach;
        /// <summary>A cell two swings could not break (the blow lands on a neighbour that cannot be broken): skipped until AvoidUntil.</summary>
        public long AvoidCellX;
        public long AvoidCellY;
        public double AvoidUntil = -1;
        public int EmptySwings;
        public long SeenStrikes;
        public long SeenCells;
        /// <summary>Free work: sale trips since the worker last looked round for better ground (see workerAutoLookEveryTrips).</summary>
        public int TripsSinceLook;
        public bool LookRound;
        public double StateSince;
        public bool JustArrivedFromSale;
        /// <summary>Where the safety net last caught this worker before returning it to HQ, and its state then (run reports).</summary>
        /// <summary>When the director last sent this worker back to the dig front from where it had no work (-1 never).</summary>
        public double SentToFrontAt = -1;
        public double RescuedFromX;
        public double RescuedFromY;
        public WorkerState RescuedInState;
        /// <summary>The director owns this worker's order (zones given by automation).</summary>
        public bool Directed;
        /// <summary>The player gave an order (area, mode, stop, call): the director never reassigns or conscripts this worker.</summary>
        public bool ManualOrder;
        /// <summary>Sale trip timing for the automation metrics: when the backpack went full (-1 none) and whether it was sold since.</summary>
        public double TripStartAt = -1;
        public bool TripSold;
        public int PendingAreaId = -1;
        public double AssignedAt;
        /// <summary>The director's work area this worker digs (-1 none).</summary>
        public int AreaId = -1;
        /// <summary>Seconds from a full backpack to the sale on the last trip (the outpost rule's demand weight).</summary>
        public float LastSaleLeg;
        /// <summary>Personal level (1..maxLevel) and the XP inside it (milli-XP). Only Progression writes these.</summary>
        public int Level = 1;
        public long XpMilli;
        /// <summary>Level at hire or at the save migration: what the worker brought, not what it earned here.</summary>
        public int StartLevel = 1;
        /// <summary>XP really earned by this worker's own sales (milli-XP): never recomputed from the curve.</summary>
        public long EarnedXpMilli;
        /// <summary>Grams this worker has sold.</summary>
        public long SoldGrams;
        /// <summary>Mining tier of Level (cached; Progression keeps it in step with Level).</summary>
        public byte Tier = 1;
        /// <summary>Hits the level ruled out during the current job search (why an area could not be reached).</summary>
        public int LevelRejects;

        public override bool IsPlayer
        {
            get { return false; }
        }

        public override MineGate Gate
        {
            get { return StageGate ? MineGate.Player(Power) : MineGate.Worker(Tier); }
        }

        public bool ZoneContains(long x, long y)
        {
            return x >= ZoneMinX && x <= ZoneMaxX && y >= ZoneMinY && y <= ZoneMaxY;
        }

        /// <summary>How far a cell is from the area, in metres (0 inside).</summary>
        public double ZoneDistanceMeters(long x, long y)
        {
            long dx = x < ZoneMinX ? ZoneMinX - x : (x > ZoneMaxX ? x - ZoneMaxX : 0);
            long dy = y < ZoneMinY ? ZoneMinY - y : (y > ZoneMaxY ? y - ZoneMaxY : 0);
            return Math.Sqrt((double)(dx * dx + dy * dy)) * WorldConstants.CellSize;
        }
    }

    /// <summary>
    /// Dijkstra job evaluator. For settled nodes it casts rays from the reach origin and records exposed minable cells
    /// that are not reserved by another worker. Mode decides the score. Stops after enough candidates.
    /// </summary>
    public sealed class JobEvaluator : INodeEvaluator, ISearchFinish
    {
        // From the reach origin (0.9 m above the feet, 1.0 m reach) a -60 degree ray ends 3.4 cm above flat ground, so on level
        // ground only the straight-down ray hit anything and workers dug under their own boots. -70 / -110 reach the ground just
        // past the toes (0.33 m out); the score below keeps cells under the body as a fallback (narrow shafts).
        private static readonly float[] AllAngles = { -90f, -70f, -110f, -30f, -150f, 0f, 180f, 30f, 150f, 60f, 120f, 90f };
        private static readonly float[] DownAngles = { -90f, -70f, -110f, -50f, -130f };
        /// <summary>Score penalty for a cell under the worker's own body (Auto / Nearby): any other reachable cell wins.</summary>
        private const double UnderBodyPenalty = 1.0;

        /// <summary>Ray angles (degrees, in evaluation order) used for an order.</summary>
        public static float[] AnglesFor(WorkOrderMode order)
        {
            return order == WorkOrderMode.Downward ? DownAngles : AllAngles;
        }

        /// <summary>The worker looks down only: a "dig down" order that has not been widened (WorkerAgent.WideFan).</summary>
        public static bool DownFan(WorkerAgent a)
        {
            return a.Order == WorkOrderMode.Downward && !a.WideFan && !CrewManager.CanSurveyFace(a);
        }

        private GameWorld w;
        private WorkerAgent agent;
        private int found;
        private int maxCandidates;
        private float maxTravel;
        private bool hasBest;
        private double bestScore;
        private int bestNx;
        private int bestNy;
        private long bestCellX;
        private long bestCellY;
        private int evaluations;
        private bool satisfied;
        private int toolRadiusSquared;
        internal bool GearScan => toolRadiusSquared > 0;

        // The places this search found, the best one per reservation tile: what the search can hand to the workers that
        // wait for the same search (CrewManager.FinishSearch). The searcher's own choice is the best of them, as before.
        public const int CandidateMax = 48;
        private readonly int[] candNx = new int[CandidateMax];
        private readonly int[] candNy = new int[CandidateMax];
        private readonly long[] candTile = new long[CandidateMax];
        private readonly double[] candScore = new double[CandidateMax];
        private readonly bool[] candTaken = new bool[CandidateMax];
        private int candCount;
        private int settled;
        private int lockSettled;
        private float lastCandidateTime;
        private int lastGain;
        private int waiters;
        private int wanted;
        /// <summary>
        /// Set by the crew for an ordinary job search (not the far look): the search keeps the places it finds and, when
        /// other workers wait for the same search, goes on until it has a place for them too.
        /// </summary>
        public bool Harvest;

        public int CandidateCount
        {
            get { return candCount; }
        }

        public void Candidate(int i, out int nx, out int ny)
        {
            nx = candNx[i];
            ny = candNy[i];
        }

        public bool CandidateTaken(int i)
        {
            return candTaken[i];
        }

        public void TakeCandidate(int i)
        {
            candTaken[i] = true;
        }

        /// <summary>Nodes this search settled after it had enough for its own worker (the price of serving the waiting ones).</summary>
        public int HarvestSettled
        {
            get { return lockSettled < 0 ? 0 : settled - lockSettled; }
        }

        /// <summary>The search's answer, set from outside: by the crew at the end of the search, or for a worker served by another's search.</summary>
        public void SetResult(int nx, int ny, long cellX, long cellY)
        {
            hasBest = true;
            bestNx = nx;
            bestNy = ny;
            bestCellX = cellX;
            bestCellY = cellY;
        }

        public void ClearResult()
        {
            hasBest = false;
        }

        /// <summary>Best first (the order the searcher itself would take them in).</summary>
        public void SortCandidates()
        {
            for (int i = 1; i < candCount; i++)
            {
                int nx = candNx[i];
                int ny = candNy[i];
                long tile = candTile[i];
                double score = candScore[i];
                int j = i - 1;
                while (j >= 0 && candScore[j] < score)
                {
                    candNx[j + 1] = candNx[j];
                    candNy[j + 1] = candNy[j];
                    candTile[j + 1] = candTile[j];
                    candScore[j + 1] = candScore[j];
                    j--;
                }
                candNx[j + 1] = nx;
                candNy[j + 1] = ny;
                candTile[j + 1] = tile;
                candScore[j + 1] = score;
            }
        }

        private void NoteCandidate(int nx, int ny, long cellX, long cellY, double score)
        {
            long tile = w.Crew.TileKey(cellX, cellY);
            for (int i = 0; i < candCount; i++)
            {
                if (candTile[i] != tile)
                { continue; }
                if (score > candScore[i])
                {
                    candNx[i] = nx;
                    candNy[i] = ny;
                    candScore[i] = score;
                }
                return;
            }
            if (candCount >= CandidateMax)
            {
                // Full: the new place takes the room of the worst one kept, if it is better (the best is never lost).
                int worst = 0;
                for (int i = 1; i < candCount; i++)
                {
                    if (candScore[i] < candScore[worst])
                    {
                        worst = i;
                    }
                }
                if (score > candScore[worst])
                {
                    candNx[worst] = nx;
                    candNy[worst] = ny;
                    candTile[worst] = tile;
                    candScore[worst] = score;
                }
                return;
            }
            candNx[candCount] = nx;
            candNy[candCount] = ny;
            candTile[candCount] = tile;
            candScore[candCount] = score;
            candTaken[candCount] = false;
            candCount++;
            lastGain = settled;
        }

        public void OnSearchFinished(PathEngine engine, PathQuery q)
        {
            if (Harvest)
            {
                w.Crew.FinishSearch(agent, this, engine, q);
            }
        }

        public void Reset(GameWorld world, WorkerAgent a)
        {
            w = world;
            agent = a;
            toolRadiusSquared = 0;
            found = 0;
            hasBest = false;
            bestScore = double.MinValue;
            evaluations = 0;
            satisfied = false;
            candCount = 0;
            settled = 0;
            lockSettled = -1;
            lastCandidateTime = -1f;
            lastGain = 0;
            waiters = 0;
            wanted = 1;
            Harvest = false;
            maxCandidates = a.Order == WorkOrderMode.HighValue ? 24 : (a.Order == WorkOrderMode.Downward ? 10 : 5);
            if (a.Order == WorkOrderMode.Auto)
            {
                maxCandidates = Math.Max(5, world.Defs.Balance.workerAutoCandidates);
            }
            if (a.HasZone && a.ZoneApproach)
            {
                // Digging toward an area: the place nearest to the area matters, not the first few places found.
                maxCandidates = 400;
            }
            maxTravel = a.Order == WorkOrderMode.HighValue ? 180f : 120f;
        }

        // Inspect the walkable area within 2 / 4 / 6 metres. Count all stands
        // in the search budget, even those reached via a long fall outside it.
        internal void BeginGearScan(int rank)
        {
            int metres = 2 * rank;
            int radius = (int)Math.Round(metres / WorldConstants.NavCellMeters);
            toolRadiusSquared = radius * radius;
            maxCandidates = int.MaxValue;
            maxTravel = 2f * metres / Math.Max(.1f, agent.ClimbSpeed);
        }

        public bool Satisfied
        {
            get { return satisfied; }
        }

        public bool HasResult
        {
            get { return hasBest; }
        }

        public long CellX
        {
            get { return bestCellX; }
        }

        public long CellY
        {
            get { return bestCellY; }
        }

        public void GetResult(out int nx, out int ny)
        {
            nx = bestNx;
            ny = bestNy;
        }

        // The candidate limit may bisect a symmetric branch. Examine the
        // rest of that arrival time before choosing between two faces. A
        // one-microsecond tolerance covers float error on a short path.
        internal bool HasEqualTravelCandidate(float next)
        {
            return lastCandidateTime >= 0 && next <= lastCandidateTime + .000001f;
        }

        public void Evaluate(int nx, int ny, float travelSeconds)
        {
            settled++;
            // Only finish the original time band. The normal node budget
            // still applies and waiting workers keep their own allowance.
            bool equalArrival = HasEqualTravelCandidate(travelSeconds);
            if (travelSeconds > maxTravel)
            {
                satisfied = true;
                return;
            }
            if (!equalArrival && lockSettled >= 0 && (settled - lockSettled > (long)lockSettled * Math.Min(waiters, HarvestFloods) || settled - Math.Max(lastGain, lockSettled) > lockSettled))
            {
                // Or one search's worth of nodes went by without a place on a new tile: the face has no more to give.
                // Served as many of the waiting workers as this search may spend on them.
                satisfied = true;
                return;
            }
            if (GearScan)
            {
                long dx = nx - (long)agent.Motor.Nx, dy = ny - (long)agent.Motor.Ny;
                if (dx * dx + dy * dy > toolRadiusSquared) return;
            }
            else if (travelSeconds > 1.5f && ((nx + ny * 3) % 3) != 0)
            {
                JobSearchStats.NodesThinned++;
                return;
            }
            evaluations++;
            JobSearchStats.NodesEvaluated++;
            WorldPoint foot = w.Nav.FootOf(nx, ny);
            long hx;
            long hy;
            double score;
            bool hit;
            using (StartupProfiler.Measure(ProfScope.JobEvaluate))
            {
                // Ray hits from this node are terrain geometry: shared by every worker evaluating it (see JobRayCache).
                bool down = DownFan(agent);
                JobRayCache.Rays rays = w.JobRays.Get(nx, ny, foot.x, foot.y, down ? DownAngles : AllAngles, down ? 1 : 0,
                    w.Defs.Balance.reachOriginHeight, w.Defs.Balance.reachMeters);
                hit = rays != null
                    ? BestTargetFromRays(w, agent, rays, foot.x, foot.y, out hx, out hy, out score)
                    : BestTargetFrom(w, agent, foot.x, foot.y, out hx, out hy, out score);
            }
            if (!hit)
            { return; }
            score -= ColonyDigPlan.Applies(agent) ? Math.Min(0.3, travelSeconds * 0.002)
                : travelSeconds * (agent.Order == WorkOrderMode.HighValue ? 0.15 : 1.0);
            found++;
            if (!hasBest || score > bestScore)
            {
                hasBest = true;
                bestScore = score;
                bestNx = nx;
                bestNy = ny;
                bestCellX = hx;
                bestCellY = hy;
            }
            if (Harvest)
            {
                NoteCandidate(nx, ny, hx, hy, score);
            }
            if (found >= maxCandidates)
            {
                if (lockSettled < 0)
                {
                    // Enough for this worker: here the search ended before. Workers waiting for the very same search
                    // (same node, same fan) are served by going on from here instead of starting over once each.
                    lockSettled = settled;
                    waiters = Harvest ? w.Crew.CountSearchWaiters(agent) : 0;
                    wanted = Math.Min(1 + waiters, CandidateMax);
                }
                if (waiters == 0 || candCount >= wanted)
                {
                    if (waiters == 0 && lastCandidateTime < 0 && ColonyDigPlan.Applies(agent))
                        lastCandidateTime = travelSeconds;
                    satisfied = true;
                }
            }
        }

        /// <summary>
        /// A search that serves waiting workers settles at most this many times its own nodes more (one search's worth per
        /// waiting worker, up to this many): never more work than the searches it replaces.
        /// </summary>
        public const int HarvestFloods = 6;

        /// <summary>Best strike cell for this worker from a stand node, now: what Evaluate finds for that node.</summary>
        public static bool BestTargetAtNode(GameWorld w, WorkerAgent a, int nx, int ny, out long bx, out long by, out double bestScore)
        {
            WorldPoint foot = w.Nav.FootOf(nx, ny);
            bool down = DownFan(a);
            JobRayCache.Rays rays = w.JobRays.Get(nx, ny, foot.x, foot.y, down ? DownAngles : AllAngles, down ? 1 : 0,
                w.Defs.Balance.reachOriginHeight, w.Defs.Balance.reachMeters);
            if (rays != null)
            {
                return BestTargetFromRays(w, a, rays, foot.x, foot.y, out bx, out by, out bestScore);
            }
            return BestTargetFrom(w, a, foot.x, foot.y, out bx, out by, out bestScore);
        }

        /// <summary>Best strike cell visible from a foot position for this worker's order. Shared with the in-place re-target.</summary>
        public static bool BestTargetFrom(GameWorld w, WorkerAgent a, double footX, double footY, out long bx, out long by, out double bestScore)
        {
            return BestTargetFrom(w, a, footX, footY, 0.0, out bx, out by, out bestScore);
        }

        /// <summary>Largest turn (degrees) of the swept fan either way: half the widest gap between AllAngles rays.</summary>
        public const double SweepHalfDegrees = 20.0;

        /// <summary>
        /// How far (degrees, in [-SweepHalfDegrees, SweepHalfDegrees)) a worker turns its ray fan for the next strike: a pure
        /// function of its last target cell, strike count and id. A fixed fan only sees the cells on its 12 lines, and as the
        /// depth bias outweighs the distance penalty the same ray won again once its first cell was gone, so every ray cut a
        /// 1 cm scratch straight to the end of the reach.
        /// </summary>
        public static double SweepOffsetDegrees(long cellX, long cellY, long strikes, int agentId)
        {
            ulong h = DMath.Hash3(cellX, cellY, strikes, (ulong)(uint)agentId ^ 0xA5F1C3D2E4B60719UL);
            return ((h >> 11) * (1.0 / 9007199254740992.0) * 2.0 - 1.0) * SweepHalfDegrees;
        }

        /// <summary>
        /// In-place re-target after a strike: the fan turned by SweepOffsetDegrees, so the face is taken back evenly instead of
        /// along fixed lines. Same 12 raycasts as an uncached BestTargetHere; only when the turned fan sees nothing does it fall
        /// back to the fixed fan (the job search chose this stand with that fan).
        /// </summary>
        public static bool BestTargetSwept(GameWorld w, WorkerAgent a, out long bx, out long by, out double bestScore)
        {
            double offset = SweepOffsetDegrees(a.JobCellX, a.JobCellY, a.LifetimeStrikes, a.Id);
            if (BestTargetFrom(w, a, a.Motor.X, a.Motor.Y, offset, out bx, out by, out bestScore))
            {
                if (ColonyDigPlan.Applies(a) &&
                    BestTargetHere(w, a, out long x, out long y, out double score) && score > bestScore)
                {
                    bx = x;
                    by = y;
                    bestScore = score;
                }
                return true;
            }
            return BestTargetHere(w, a, out bx, out by, out bestScore);
        }

        /// <summary>BestTargetFrom with every ray turned by offsetDegrees (0 = the fixed fan).</summary>
        public static bool BestTargetFrom(GameWorld w, WorkerAgent a, double footX, double footY, double offsetDegrees, out long bx, out long by, out double bestScore)
        {
            bx = 0;
            by = 0;
            bestScore = double.MinValue;
            bool any = false;
            double ox = footX;
            double oy = footY + w.Defs.Balance.reachOriginHeight;
            double reach = w.Defs.Balance.reachMeters;
            float[] angles = DownFan(a) ? DownAngles : AllAngles;
            JobSearchStats.UncachedFans++;
            JobSearchStats.Raycasts += angles.Length;
            for (int i = 0; i < angles.Length; i++)
            {
                double rad = (angles[i] + offsetDegrees) * Math.PI / 180.0;
                double tx = ox + Math.Cos(rad) * reach;
                double ty = oy + Math.Sin(rad) * reach;
                long hx;
                long hy;
                double dist;
                if (!TerrainQuery.Raycast(w.Terrain, ox, oy, tx, ty, reach, out hx, out hy, out dist))
                { continue; }
                ConsiderHit(w, a, i, hx, hy, dist, footX, footY, ref any, ref bestScore, ref bx, ref by);
            }
            return any;
        }

        /// <summary>
        /// BestTargetFrom at the agent's own position. An agent standing on a node sits exactly on the node's foot, so the shared
        /// node rays are the same inputs and give the same result; anywhere else (mid-move) it falls back to fresh raycasts.
        /// </summary>
        public static bool BestTargetHere(GameWorld w, WorkerAgent a, out long bx, out long by, out double bestScore)
        {
            WorldPoint foot = w.Nav.FootOf(a.Motor.Nx, a.Motor.Ny);
            if (foot.x == a.Motor.X && foot.y == a.Motor.Y)
            {
                bool down = DownFan(a);
                JobRayCache.Rays rays = w.JobRays.Get(a.Motor.Nx, a.Motor.Ny, foot.x, foot.y, down ? DownAngles : AllAngles, down ? 1 : 0,
                    w.Defs.Balance.reachOriginHeight, w.Defs.Balance.reachMeters);
                if (rays != null)
                {
                    return BestTargetFromRays(w, a, rays, foot.x, foot.y, out bx, out by, out bestScore);
                }
            }
            return BestTargetFrom(w, a, a.Motor.X, a.Motor.Y, out bx, out by, out bestScore);
        }

        /// <summary>Same as BestTargetFrom, from cached ray hits of a stand node (identical angles, order and filters).</summary>
        public static bool BestTargetFromRays(GameWorld w, WorkerAgent a, JobRayCache.Rays rays, double footX, double footY, out long bx, out long by, out double bestScore)
        {
            bx = 0;
            by = 0;
            bestScore = double.MinValue;
            bool any = false;
            for (int i = 0; i < rays.Count; i++)
            {
                if (!rays.Hit[i])
                { continue; }
                ConsiderHit(w, a, i, rays.HitX[i], rays.HitY[i], rays.Dist[i], footX, footY, ref any, ref bestScore, ref bx, ref by);
            }
            return any;
        }

        /// <summary>
        /// Per-worker filters and score for one ray hit: still solid, mining rights (level tier), zone, reservation, protection.
        /// footX/footY: where the worker stands when it strikes (cells under its own body are a last resort for Auto / Nearby).
        /// </summary>
        private static void ConsiderHit(GameWorld w, WorkerAgent a, int i, long hx, long hy, double dist, double footX, double footY,
            ref bool any, ref double bestScore, ref long bx, ref long by)
        {
            JobSearchStats.HitsConsidered++;
            if (w.StageRules && w.Magma.HotPassage(footX, footY)) return;
            if (w.SignPlaced && w.Crew.SignBlocksStrikeFrom(a,footX,footY,hx,hy))
            {
                JobSearchStats.RejectProtected++;
                return;
            }
            if (hy >= 0 && !w.Terrain.IsSolid(hx, hy))
            {
                JobSearchStats.RejectGone++;
                return;
            }
            // Ground that is not made yet is asked for in the background and passed over for now: reading its material
            // here made the chunk on the spot (about 1 ms each), and a search spreading over new ground did that at
            // every other node (slow frame log: 40 to 50 ms a frame with 11 workers). Without background threads the
            // request makes it at once, as before.
            if (hy < 0 && !w.Terrain.SimMade(ChunkCoord.FromCell(hx, hy), true))
            {
                JobSearchStats.RejectUnmade++;
                return;
            }
            byte mat = w.Terrain.GetMaterial(hx, hy);
            MaterialDef def = w.Defs.Materials.Get(mat);
            if (def == null || mat == WorldConstants.Air)
            {
                JobSearchStats.RejectGone++;
                return;
            }
            // The same rule the strike applies: a worker never picks a cell its level forbids.
            MineVerdict v = w.Rights.Check(a.Gate, mat, hx, hy);
            if (v != MineVerdict.Allowed)
            {
                if (v == MineVerdict.LevelBlocked)
                {
                    a.LevelRejects++;
                }
                JobSearchStats.RejectRights++;
                return;
            }
            bool approach = false;
            if (a.HasZone && !a.ZoneContains(hx, hy))
            {
                if (!a.ZoneApproach)
                {
                    JobSearchStats.RejectZone++;
                    return;
                }
                approach = true;
            }
            if (hx == a.AvoidCellX && hy == a.AvoidCellY && w.Clock.SimTime < a.AvoidUntil)
            {
                JobSearchStats.RejectAvoid++;
                return;
            }
            if (!w.Crew.IsTileFree(hx, hy, a.Id))
            {
                JobSearchStats.RejectReserved++;
                return;
            }
            if (w.IsProtectedCell(hx, hy))
            {
                JobSearchStats.RejectProtected++;
                return;
            }
            double score;
            if (w.StageRules && !ColonyDigPlan.Applies(a) && w.Crew.Colony.BreaksIntoMelt(a, hx, hy, mat)) return;
            if (approach)
            {
                // On the way to an area that is not in reach yet: whatever lies nearest to it. Any cell of the area itself
                // scores far above this, so the worker turns to the area as soon as one can be struck.
                score = ApproachBaseScore - a.ZoneDistanceMeters(hx, hy) * 8.0;
                if (!any || score > bestScore)
                {
                    any = true;
                    bestScore = score;
                    bx = hx;
                    by = hy;
                }
                return;
            }
            if (ColonyDigPlan.Applies(a))
            {
                if (!w.Crew.Colony.Score(a, hx, hy, mat, out score)) return;
            }
            else switch (a.Order)
            {
                case WorkOrderMode.Downward:
                    score = -hy * 0.03 - Math.Abs(hx * 0.01 - a.AnchorX) * 1.5;
                    break;
                case WorkOrderMode.HighValue:
                    score = def.SellCents / (double)def.MassGrams * 4.0;
                    break;
                default:
                    score = -dist * 0.5 - i * 0.01;
                    if (a.Order == WorkOrderMode.Auto)
                    {
                        // Left to itself the crew takes the deeper ground first, so the mine goes down as well as out
                        // (nearest-first alone only scraped the surface: half a metre deep after twenty minutes).
                        score -= hy * WorldConstants.CellSize * w.Defs.Balance.workerAutoDepthBias;
                        if (w.HasFront)
                        {
                            // ...and stays about the dig front: ground further to the side than the pit is wide counts for less.
                            double off = Math.Abs((hx - w.FrontCellX) * WorldConstants.CellSize) - w.FrontHalfMeters;
                            if (off > 0.0)
                            {
                                score -= off * w.Defs.Balance.workerAutoSiteBias;
                            }
                        }
                    }
                    if (IsUnderBody(w, hx, hy, footX, footY))
                    {
                        score -= UnderBodyPenalty;
                    }
                    break;
            }
            if (!any || score > bestScore)
            {
                any = true;
                bestScore = score;
                bx = hx;
                by = hy;
            }
        }

        public const double ApproachBaseScore = -1000.0;

        /// <summary>A cell at or below the feet within the body's width: striking it means hitting the ground between one's boots.</summary>
        public static bool IsUnderBody(GameWorld w, long hx, long hy, double footX, double footY)
        {
            double half = w.Nav.W * WorldConstants.NavCellMeters * 0.5;
            return Math.Abs((hx + 0.5) * WorldConstants.CellSize - footX) < half && (hy + 1) * WorldConstants.CellSize <= footY + 1e-9;
        }
    }
}
