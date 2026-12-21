using System;

namespace DeepMine
{
    // Remember recent digs and failed searches so idle workers can find a new face.
    public sealed partial class CrewManager
    {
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
            // Don't retry an exhausted floor twice if another working face is
            // already known. Keep the usual backoff when there is no alternative.
            if (w.StageRules && !a.HasZone && (a.NoWorkStreak >= StageRecoverAfter || a.WideFan ||
                a.NoWorkSince >= 0 || (WorkingAfterOil && a.FrontTries < FrontTriesMax &&
                PickFront(a, out _, out _))))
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

        public int FrontCount
        {
            get { return frontCount; }
        }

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

        private bool InFrontCell(int i, int cx, int cy)
        {
            return (frontNx[i] >> FrontCellShift) == cx && (frontNy[i] >> FrontCellShift) == cy;
        }

        public void NoteWorkFront(int nx, int ny)
        {
            Colony.ObserveStand(nx, ny);
            int cx = nx >> FrontCellShift;
            int cy = ny >> FrontCellShift;
            for (int i = 0; i < frontCount; i++)
            {
                if (InFrontCell(i, cx, cy))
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
                if (InFrontCell(i, cx, cy))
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
                if (InFrontCell(i, cx, cy))
                { continue; }
                if (!w.Nav.IsValidNode(frontNx[i], frontNy[i]) || SignAtNode(frontNx[i],frontNy[i]))
                { continue; }
                nx = frontNx[i];
                ny = frontNy[i];
                return true;
            }
            return false;
        }

        // Manual orders use a different target filter from ordinary crew work.
        private static int SearchKind(WorkerAgent a)
        {
            return (JobEvaluator.DownFan(a) ? 1 : 0) | (ColonyDigPlan.Applies(a) ? 2 : 0);
        }

        private void InvalidateNoWorkMemo()
        {
            for (int i = 0; i < noWorkMemoAt.Length; i++)
                noWorkMemoAt[i] = double.NegativeInfinity;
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
                MineHereOrSearch(a, checkHere: true);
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
    }
}
