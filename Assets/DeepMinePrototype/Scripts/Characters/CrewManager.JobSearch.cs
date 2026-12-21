using System;

namespace DeepMine
{
    // Reserve tiles and share job search results among eligible workers.
    public sealed partial class CrewManager
    {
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
            if (!JobEvaluator.BestTargetAtNode(w, b, nx, ny, out cx, out cy, out _))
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
    }
}
