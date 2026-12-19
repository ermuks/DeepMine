using System;
using System.Collections.Generic;

namespace DeepMine
{
    public sealed partial class GameWorld
    {
        // A location change is not a reset of the simulation. The historical
        // shift rules remain available to legacy campaign and replay fixtures.
        public bool ContinuousMining { get; }
        public bool MineRunning => ContinuousMining || StagePhase == StagePhase.Running;
        public int RecoveringCrew => recovery.Count;
        private readonly Dictionary<int, double> recovery = new Dictionary<int, double>();
        private const double RecoverySeconds = 30;
        private bool returningFromField;
        private int parkedPost = -1;

        // A depot can open below us while we're still exploring an upper
        // branch. A return to the office must not label that branch as part
        // of the new depot. Keep working positions inside and below its room.
        private int PlayerParkingPost => Player.Motor.Airborne ||
            Player.Motor.Y > StageSalePoint.y + stage.platformHeightMeters ? -1 : StagePostId;

        private void PlacePlayerAtPost()
        {
            hasLeftOffice = true;
            StageStartNode(out int nx, out int ny);
            // Rejoin the last safe working position on this level. A new
            // outpost, a vanished grip or active heat invalidates it.
            if (parkedPost == StagePostId && PlayerParkingPost == StagePostId &&
                Nav.IsValidNode(Player.Motor.Nx, Player.Motor.Ny))
            {
                var pos = Nav.FootOf(Player.Motor.Nx, Player.Motor.Ny);
                if (!Magma.HotPassage(pos.x, pos.y, 1.0) && !Magma.Reaches(pos.x,pos.y))
                {
                    nx = Player.Motor.Nx;
                    ny = Player.Motor.Ny;
                }
            }
            Player.StageHidden = Player.StageOut = false;
            Player.Motor.Sinks = true;
            Player.Motor.Isolated = false;
            Player.Motor.Teleport(Nav, nx, ny);
            Player.RememberStagePosition();
            Player.JoinWorkFront(this);
        }

        private void EnterField(bool watch)
        {
            shop.dispatch = watch;
            shop.joined = false;
            stageEndAsked = returningFromField = false;
            if (!watch)
            {
                hasLeftOffice = true;
                PlacePlayerAtPost();
            }
            StagePhase = StagePhase.Running;
            LastStageEnd = StageEnd.None;
            StageStarted?.Invoke();
        }

        private void EnterOffice(StageEnd reason)
        {
            stageEndAsked = returningFromField = false;
            if (!DispatchOnly)
                parkedPost = reason == StageEnd.Returned ? PlayerParkingPost : -1;
            shop.dispatch = shop.joined = false;
            if (reason == StageEnd.Returned && !Player.Backpack.IsEmpty) SellBackpack(Player, null);
            Player.CancelAll(this);
            Player.EndStageActions();
            Player.Motor.Stop(this, Player);
            Player.StageHidden = Player.StageOut = true;
            Player.Motor.Sinks = false;
            StagePhase = StagePhase.Hub;
            LastStageEnd = reason;
            if (reason != StageEnd.None) StageEnded?.Invoke(reason);
        }

        private void StartNewEmployee(WorkerAgent a)
        {
            StageStartNode(out int nx, out int ny);
            a.Motor.Teleport(Nav, nx, ny);
            a.Motor.Isolated = false;
            a.StageOut = a.StageHidden = false;
            a.RememberStagePosition();
            Crew.StageBegin(a);
            RefreshEmployeeGear(a);
        }

        private void RefreshEmployeeGear(WorkerAgent a)
        {
            RefreshHaulers(true);
            Crew.RefreshCartDriver();
            ApplyWorkerStats(a);
        }

        private void BeginRecovery(WorkerAgent miner)
        {
            miner.StageHidden = true;
            recovery[miner.Id] = Clock.SimTime + RecoverySeconds;
            Crew.RefreshCartDriver();
        }

        private void TickContinuousStage()
        {
            StageEarnedCents = Wallet.LifetimeEarnedCents - stageEarnedAtStart;
            caveCrossings.Clear();
            if (!DispatchOnly)
            {
                DrainCarrying(Player, 0);
                if (!ReturningToPost && !Player.IsSwinging && Player.Job == null &&
                    !Player.Backpack.IsEmpty && (Player.Backpack.IsFull || PlayerAtStageSalePoint))
                    SettleFieldBag();
            }
            foreach (var a in Crew.Workers)
            {
                if (!a.StageOut) DrainCarrying(a, 0);
                else if (recovery.TryGetValue(a.Id, out double until) && Clock.SimTime >= until)
                {
                    recovery.Remove(a.Id);
                    StartNewEmployee(a);
                }
            }
            checkResumedCave = false;
            // Check contact before removing the player from the field.
            returningFromField = stageEndAsked && !Player.IsSwinging && Player.Job == null && Dynamites.Count == 0;
        }

        private void UpdateContinuousMine()
        {
            if (StageCleared && !FinalStage) AdvanceStratum();
            if (returningFromField) EnterOffice(StageEnd.Returned);
        }

        private void AdvanceStratum()
        {
            Facility previousPost=StageSalePoint;
            StageNumber++;
            StageUnlocked = Math.Max(StageUnlocked, StageNumber);
            StageCleared = false;
            Rights.FloorCellY = StageFloorCellY;
            // Do not relocate any existing miner, refill the shaft, erase
            // routes the player cut, or cash out a cart in transit.
            BuildStagePost();
            PrepareRelay(previousPost);
            StageEarnedCents = 0;
            stageEarnedAtStart = Wallet.LifetimeEarnedCents;
            HiresThisRound = 0;
            ApplyAllStats();
            if (HasRelic(RelicCatalog.Seal) && hatchProgress >= SalesToHatch &&
                hatchStage != StageNumber && Crew.Count > 0 && Crew.Count < MaxWorkers)
            {
                var hire = Recruitment.Generate(++Recruitment.Serial, 0, Clock.SimTime, 1);
                WelcomeHire(hire);
                CrewHatches++;
                hatchStage = StageNumber;
                hatchProgress = 0;
            }
        }

        private void RestoreContinuousMine(ShiftCargoSave saved)
        {
            recovery.Clear();
            if (Crew.Count == 0) GrantStarterWorker();
            StageRuns = Math.Max(1, saved?.run ?? 1);
            if (!System.Numerics.BigInteger.TryParse(saved?.earned, out var revenue)) revenue = 0;
            StageEarnedCents = System.Numerics.BigInteger.Min(Wallet.LifetimeEarnedCents,
                System.Numerics.BigInteger.Max(0, revenue));
            stageEarnedAtStart = Wallet.LifetimeEarnedCents - StageEarnedCents;
            BeginCrewLife(resuming:true);
            checkResumedCave = true;
            foreach (var a in Crew.Workers)
            {
                int index = saved?.down == null ? -1 : Array.IndexOf(saved.down, a.Id);
                a.StageOut = a.StageHidden = index >= 0;
                if (index >= 0)
                {
                    double delay = saved.recoverySeconds != null && index < saved.recoverySeconds.Length ?
                        saved.recoverySeconds[index] : RecoverySeconds;
                    recovery[a.Id] = Clock.SimTime + (delay >= 0 && delay <= RecoverySeconds ? delay : RecoverySeconds);
                }
                a.RememberStagePosition();
                if (!a.StageOut) Crew.StageBegin(a);
            }
            RestoreAutoMining(saved?.charge ?? 0, saved?.window ?? 0, saved?.elapsed ?? 0);
            RestorePendingImpact(saved);
            EnterOffice(StageEnd.None);
            parkedPost = saved != null && saved.hasParking ? saved.parkedPost : -1;
            Crew.RefreshCartDriver();
            // Old saves could be waiting for a manual unlock at a boundary.
            while (StageCleared && !FinalStage)
            {
                AdvanceStratum();
                if (StageDeepCellY <= StageFloorCellY) RecordStageDepth(StageDeepCellX, StageDeepCellY);
            }
        }
    }
}
