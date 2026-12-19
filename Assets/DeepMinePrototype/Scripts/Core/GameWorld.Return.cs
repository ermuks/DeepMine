using System;
using System.Numerics;

namespace DeepMine
{
    // The material counts live in AgentSave. Never copy a second payable receipt.
    [Serializable]
    public sealed class ShiftCargoSave
    {
        public bool returning;
        public int run, charge, parkedPost;
        public bool hasParking;
        public double[] recoverySeconds;
        public string earned;
        public double window, elapsed;
        public int[] down;
        public bool inFlight, resting;
        public double x,y,vx,vy;
        public float held,fuse;
    }

    public sealed partial class GameWorld
    {
        public bool ReturningToPost => StageRules && stageEndAsked && StagePhase == StagePhase.Running;
        public int LoadedBags
        {
            get
            {
                int count = Player.Backpack.IsEmpty ? 0 : 1;
                foreach (var a in Crew.Workers) if (!a.Backpack.IsEmpty) count++;
                return count;
            }
        }

        public BigInteger UnsoldCents
        {
            get
            {
                var rate = SellMultiplierPermille;
                var crewValue = BigInteger.Zero;
                long projected=BulkSoldGrams;
                foreach (var a in Crew.Workers)
                    if (!a.Backpack.IsEmpty)
                    {
                        crewValue+=Sales.Quote(a.Backpack,rate);
                        projected+=Math.Min(long.MaxValue-projected,a.Backpack.MassGrams);
                    }
                var premium=StagePhase==StagePhase.Running ? PremiumFor(projected,bulkRevenue+crewValue)-BulkPremium : 0;
                return Sales.Quote(Player.Backpack,rate)+crewValue+premium;
            }
        }

        private void PrepareReturn()
        {
            stageEndAsked = true;
            Player.SetMoveInput(0, 0);
            Player.SetClimbInput(0);
            Player.Queue.Clear();
            if (!Player.IsSwinging) Player.CancelAll(this);
            if (!ContinuousMining) Crew.PrepareReturn();
        }

        public void CancelReturn()
        {
            if (!ReturningToPost) return;
            stageEndAsked = false;
            if (!Player.IsSwinging && Player.UnloadTimer <= 0) Player.CancelAll(this);
            if (!ContinuousMining) Crew.CancelReturn();
        }

        private bool HasPendingImpact
        {
            get
            {
                if (Dynamites.Count != 0 || Player.IsSwinging || Player.Job != null) return true;
                foreach (var a in Crew.Workers) if (a.IsSwinging || a.Job != null) return true;
                return false;
            }
        }

        private void TickPlayerReturn(float dt)
        {
            if (!Player.IsSwinging) return;
            Player.Tick(this, dt);
            Player.Queue.Clear();
        }

        private bool CanCompleteReturn() => !HasPendingImpact;

        internal ShiftCargoSave CaptureCargoRun()
        {
            if (!StageRules || (!ContinuousMining && (StagePhase != StagePhase.Running ||
                (ActiveFood<0 && !DispatchRun && !Crew.HasCarts && LoadedBags == 0 && !ReturningToPost && Dynamites.Count == 0)))) return null;
            var save = new ShiftCargoSave
            {
                run = StageRuns, returning = ReturningToPost,
                earned = (Wallet.LifetimeEarnedCents-stageEarnedAtStart).ToString(),
                window = autoMiningWindow, elapsed = dynamiteElapsed,
                down = Crew.Workers.FindAll(a => a.StageOut).ConvertAll(a => a.Id).ToArray()
            };
            if (ContinuousMining)
            {
                save.charge = AutoMiningCharge;
                save.parkedPost = DispatchOnly || StagePhase == StagePhase.Hub ? parkedPost : PlayerParkingPost;
                save.hasParking = save.parkedPost >= 0 && !Player.Motor.Airborne;
                save.recoverySeconds = Array.ConvertAll(save.down, id =>
                    recovery.TryGetValue(id, out double ready) ? Math.Max(0, ready - Clock.SimTime) : RecoverySeconds);
            }
            if (Dynamites.Count != 0)
            {
                var d = Dynamites[0];
                save.inFlight = true;
                save.x=d.X; save.y=d.Y; save.vx=d.Vx; save.vy=d.Vy;
                save.held=d.Held; save.fuse=d.Fuse; save.resting=d.Resting;
            }
            return save;
        }

        // Resume the old trip without a new hire, free stamina, a renewed window or a post advance.
        internal void ResumeCargoRun(ShiftCargoSave saved)
        {
            if (ContinuousMining) { RestoreContinuousMine(saved); return; }
            StagePhase = StagePhase.Running;
            StageRuns = Math.Max(1, saved?.run ?? StageRuns);
            if (!BigInteger.TryParse(saved?.earned, out var revenue)) revenue = 0;
            StageEarnedCents = BigInteger.Min(Wallet.LifetimeEarnedCents,BigInteger.Max(0,revenue));
            stageEarnedAtStart = Wallet.LifetimeEarnedCents - StageEarnedCents;
            stageDoneFor = 0;
            BeginCrewLife(resuming:true);
            Player.RememberStagePosition();
            checkResumedCave = true;
            foreach (var a in Crew.Workers)
            {
                a.StageOut = saved?.down != null && Array.IndexOf(saved.down,a.Id)>=0;
                a.StageHidden = a.StageOut;
                a.RememberStagePosition();
                if (!a.StageOut) Crew.StageBegin(a);
            }
            autoMiningWindow = Math.Min(AutoMiningWindowSeconds, Math.Max(0, saved?.window ?? 0));
            dynamiteElapsed = Math.Min(DynamiteIntervalSeconds, Math.Max(0,saved?.elapsed ?? 0));
            RestorePendingImpact(saved);
            BeginCart();
            if (saved == null || saved.returning) PrepareReturn();
        }

        private void RestorePendingImpact(ShiftCargoSave saved)
        {
            if (saved != null && saved.inFlight && saved.fuse > 0)
                Dynamites.Add(new Dynamite {Id=nextDynamiteId++,Thrower=Player,X=saved.x,Y=saved.y,
                    Vx=saved.vx,Vy=saved.vy,Held=saved.held,Fuse=saved.fuse,Resting=saved.resting});
        }
    }
}
