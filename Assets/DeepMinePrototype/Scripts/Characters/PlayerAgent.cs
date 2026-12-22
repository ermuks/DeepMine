using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum PlayerCommandType
    {
        Move,
        Mine,
        Sell,
        Interact,
        MoveToNode,
        Dig
    }

    public enum CommandPhase
    {
        Pending,
        Pathing,
        Moving,
        WaitingStamina,
        Acting,
        Done,
        Failed
    }

    public sealed class PlayerCommand
    {
        public int Serial;
        public PlayerCommandType Type;
        public long CellX;
        public long CellY;
        public double WorldX;
        public double WorldY;
        public int FacilityId;
        public int NodeX;
        public int NodeY;
        public CommandPhase Phase;
        public string FailKey;
        public PathQuery Query;
        public long StrikeX;
        public long StrikeY;
        public int Retries;
        public bool Automatic;
        internal bool Delivery;
        // Keep the grip while an upward order waits for its path or the pick.
        internal bool BraceOnFrame;
        internal bool Traverse;
        internal bool HeatTraverse;
        internal int JoinDepth;
        /// <summary>Dig: swings made so far, and how many in a row removed nothing.</summary>
        public int Strikes;
        public int Misses;
        /// <summary>Dig: no standing spot reaches the cells nearest to the click, so any cell of the area will do.</summary>
        public bool DigWide;
        /// <summary>
        /// Dig: the area cannot be reached (or nothing of it is exposed), so the character digs its own way toward the click:
        /// it clears the body-sized space in front of it, steps closer, and repeats.
        /// </summary>
        public bool Approach;
        public bool ApproachQuery;
        /// <summary>Dig: a cell of the clicked area has been struck, so the character is at the area (no more tunnelling toward it).</summary>
        public bool ReachedArea;
        /// <summary>
        /// Mine under stage rules: the click it came from (meters). StrikeX/StrikeY already hold the cell StageDigAim chose;
        /// should that cell be gone when the order starts, the click is resolved again from here.
        /// </summary>
        public bool Aimed;
        // A solid clicked behind the visible face. Keep the original destination
        // while StrikeX/Y and the reservation follow the next legal bite.
        public bool ExcavateToAim;
        internal float FollowUpSeconds;
        public double AimX;
        public double AimY;
    }

    /// <summary>
    /// The main character. Driven only by explicit commands:
    ///  - a Mine command strikes once, except an explicit click into solid rock clears a route to that cell.
    ///  - a Dig command = walk near a point and keep striking the ground around it (DigTargeting picks each cell) until
    ///    that area is cleared. No mouse button gives it now: it is kept for a later "keep digging" unlock.
    ///  - mine commands queue FIFO (QueueLimit); a move/sell/interact click or Escape clears the queue.
    ///  - a swing cancelled before its impact frame removes nothing; after the impact it completes normally.
    ///  - A/D and Space (SetMoveInput) drive the miner directly. They pause the order being carried out and keep the
    ///    queue; the orders go on shortly after the keys are let go (design Logs/Overhaul_v5/design/wp4a_input_motor.md).
    /// </summary>
    public sealed class PlayerAgent : Agent
    {
        public readonly List<PlayerCommand> Queue = new List<PlayerCommand>();
        public PlayerCommand Current;
        // Delegate click routes only. Direct steering is still at full risk.
        internal bool FollowingClick => Current != null && !HasDirectInput && !DirectPaused &&
            (Current.Type == PlayerCommandType.Mine || Current.Type == PlayerCommandType.Dig ||
             Current.Type == PlayerCommandType.Move || Current.Type == PlayerCommandType.MoveToNode || Current.Delivery);
        public bool ReturningWithOre => Current?.Delivery == true || (Queue.Count > 0 && Queue[0].Delivery);
        public int QueueLimit = 16;
        public bool AutoReturnUnlocked;
        public bool AutoReturnEnabled = true;
        /// <summary>The instant return to the camp has been bought (GameWorld.TryRecallPlayer).</summary>
        public bool RecallUnlocked;
        public long SwingsExecuted;
        public long ImpactsExecuted;
        public string LastFailKey;
        public double LastFailTime = -1e9;
        public double MaxReachedDepth;
        private int serial;
        private bool hasReturnSpot;
        private int returnNx;
        private int returnNy;

        /// <summary>No new strike starts before this sim time: the end of a swing that A/D cut short after its impact.</summary>
        public double StrikeLockUntil = double.NegativeInfinity;
        /// <summary>Orders are waiting because of A/D or Space.</summary>
        public bool DirectPaused;
        /// <summary>Paused and walked too far from where the pause began: the queue stays put until a new order (or Escape).</summary>
        public bool QueueHeld;
        private int moveX;
        private int jumpSerial;
        private double simNow;
        private double resumeAt;
        private double pauseX;
        private double pauseY;
        private bool orderWhileDriving;
        private double resumeMaxMeters = 3.0;
        private double swingStartedAt;
        private bool ownStrikeFall;

        public PlayerAgent()
        {
            Motor.EnableDirectControl();
        }

        public event Action<PlayerCommand> CommandFailed;
        public event Action<Facility> InteractRequested;

        public override bool IsPlayer
        {
            get { return true; }
        }

        public int PendingCount
        {
            get { return Queue.Count + (Current != null ? 1 : 0); }
        }

        // ------------------------------------------------------------------ issuing

        public bool EnqueueMine(long cellX, long cellY)
        {
            return AddMine(cellX, cellY) != null;
        }

        /// <summary>
        /// Stage rules: strike the cell StageDigAim resolved for a click at (aimX, aimY). Null when the order cannot start.
        /// </summary>
        public PlayerCommand EnqueueAimedMine(long cellX, long cellY, double aimX, double aimY)
        {
            PlayerCommand c = AddMine(cellX, cellY);
            if (c != null) SetAim(c,cellX,cellY,aimX,aimY);
            return c;
        }

        private static void SetAim(PlayerCommand c, long cellX, long cellY, double aimX, double aimY)
        {
            c.Aimed = true;
            c.AimX = aimX;
            c.AimY = aimY;
            c.StrikeX = cellX;
            c.StrikeY = cellY;
        }

        private static bool WithinSnap(long dx, long dy) =>
            dx*dx + dy*dy <= StageDigAim.SnapCells * StageDigAim.SnapCells;

        /// <summary>Commit a stage click only after confirming the next playable face.</summary>
        public PlayerCommand ClickMine(GameWorld w, double x, double y, float speed = 1f)
        {
            if (!CanStartMining || !StageDigAim.Resolve(w, this, x, y, out var tx, out var ty, out _, out _, out _))
                return null;
            long cx = DMath.CellOfMeters(x), cy = DMath.CellOfMeters(y);
            bool aiming = Current != null && Current.Type == PlayerCommandType.Mine && Current.Aimed;
            bool same = aiming && cx == DMath.CellOfMeters(Current.AimX) && cy == DMath.CellOfMeters(Current.AimY);
            bool approaching = aiming && !DirectPaused && Queue.Count == 0 &&
                (Current.Phase == CommandPhase.Moving || Current.Phase == CommandPhase.Pathing ||
                 Current.Phase == CommandPhase.Pending || Current.Phase == CommandPhase.WaitingStamina);
            if (approaching && same) return Current;

            // Tiny cursor shifts within one face should not abort a climb or
            // restart the wind-up. Anchor the tolerance to the original face
            // so a series of small moves can still change the destination.
            bool nearby = aiming && WithinSnap(tx-Current.CellX,ty-Current.CellY) &&
                          WithinSnap(tx-Current.StrikeX,ty-Current.StrikeY);
            bool windUp = aiming && Current.Phase == CommandPhase.Acting && IsSwinging && !ImpactDone && Job == null;
            bool repeat = (same || nearby) && (!windUp || StageDigAim.IsTarget(w,this,Current.StrikeX,Current.StrikeY));
            bool queued = Current != null && Current.Type == PlayerCommandType.Mine &&
                          Current.Phase == CommandPhase.Acting && (repeat || Job != null);
            PlayerCommand c;
            if (approaching && nearby && (Current.Phase != CommandPhase.WaitingStamina ||
                StageDigAim.CanHit(w,this,Motor.X,Motor.Y,tx,ty)))
            {
                c = Current;
            }
            else if (windUp && !repeat && StageDigAim.CanHit(w,this,Motor.X,Motor.Y,tx,ty))
            {
                // The player's swing duration is independent of the rock. A
                // new reachable face can take the same unpaid swing. A target
                // requiring travel still interrupts it immediately below.
                Queue.Clear();
                c = Current;
                c.CellX = tx;
                c.CellY = ty;
                c.WorldX = (tx+.5)*WorldConstants.CellSize;
                c.WorldY = (ty+.5)*WorldConstants.CellSize;
                AimSwing(w,tx,ty);
            }
            else
            {
                if (queued) Queue.Clear();
                else
                {
                    if (IsSwinging && ImpactDone && Job == null) CutSwingAfterImpact();
                    CancelAll(w);
                }
                c = AddMine(tx,ty);
            }
            if (c != null)
            {
                SetAim(c,tx,ty,x,y);
                c.ExcavateToAim = !(queued && repeat && cx == tx && cy == ty) &&
                    StageDigAim.Diggable(w, this, cx, cy);
                c.FollowUpSeconds = .16f * Math.Min(10f, speed);
            }
            return c;
        }

        private PlayerCommand AddMine(long cellX, long cellY)
        {
            if (PendingCount >= QueueLimit || (StageGate && !CanStartMining))
            { return null; }
            PlayerCommand c = new PlayerCommand();
            c.Serial = ++serial;
            c.Type = PlayerCommandType.Mine;
            c.CellX = cellX;
            c.CellY = cellY;
            c.WorldX = (cellX + 0.5) * WorldConstants.CellSize;
            c.WorldY = (cellY + 0.5) * WorldConstants.CellSize;
            Motor.CancelJumpIntent();
            if (QueueHeld || (DirectPaused && PendingCount > 0 && FarFromPause()))
            {
                // The held orders are far behind: the place just clicked comes first, then they go on in their old order.
                if (Current != null)
                {
                    Current.Phase = CommandPhase.Pending;
                    Queue.Insert(0, Current);
                    Current = null;
                }
                Queue.Insert(0, c);
                QueueHeld = false;
                // Measure "walked away" from here on, or the next tick would hold the new order too.
                pauseX = Motor.X;
                pauseY = Motor.Y;
            }
            else
            {
                Queue.Add(c);
            }
            NoteNewOrder();
            return c;
        }

        // ------------------------------------------------------------------ direct control (A/D, Space)

        /// <summary>
        /// Once per frame before the sub-steps: moveX -1/0/+1 from A/D, jumpSerial = number of the Space press still in its
        /// buffer window (0 = none). Every sub-step of the frame sees the same input.
        /// </summary>
        public void SetMoveInput(int moveX, int jumpSerial)
        {
            this.moveX = moveX > 0 ? 1 : (moveX < 0 ? -1 : 0);
            this.jumpSerial = jumpSerial;
            Motor.SetDirectInput(this.moveX, jumpSerial);
        }

        /// <summary>Stage rules: W / S on the frame.</summary>
        public void SetClimbInput(int moveY)
        {
            this.moveY = moveY > 0 ? 1 : (moveY < 0 ? -1 : 0);
            Motor.DriveY = this.moveY;
        }

        private int moveY;

        private bool DriveYIdle
        {
            get { return moveY <= 0; }
        }

        public bool HasDirectInput
        {
            get { return moveX != 0 || moveY != 0 || Motor.JumpWishPending || Motor.Crouching; }
        }

        /// <summary>
        /// Stage rules: one swing at the first ground met from the miner toward a point, within reach. Nothing is queued
        /// and nobody walks: false when a swing is on, stamina is out, the miner is in the air or nothing is in reach.
        /// </summary>
        public bool StrikeToward(GameWorld w, double x, double y)
        {
            if (StageOut || IsSwinging || Job != null || !ReadyToStrike(w) || Motor.Airborne || (DriveYIdle && Motor.SinkPending(w.Nav)))
            { return false; }
            long hx;
            long hy;
            if (!MiningTargeting.ResolveImpactCell(w, this, DMath.CellOfMeters(x), DMath.CellOfMeters(y), out hx, out hy))
            { return false; }
            BeginSwing(w, hx, hy);
            return true;
        }

        /// <summary>A strike may start: stamina for it, and the swing before it has run its full time even if it was cut short.</summary>
        public bool ReadyToStrike(GameWorld w)
        {
            return (w.StageRules ? CanStartMining : HasStaminaForStrike) && w.Clock.SimTime >= StrikeLockUntil;
        }

        private bool FarFromPause()
        {
            double dx = Motor.X - pauseX;
            double dy = Motor.Y - pauseY;
            return dx * dx + dy * dy > resumeMaxMeters * resumeMaxMeters;
        }

        /// <summary>A new order ends the pause at once, unless a key is still down: then it starts the moment the key comes up.</summary>
        private void NoteNewOrder()
        {
            QueueHeld = false;
            if (moveX != 0)
            {
                orderWhileDriving = true;
                return;
            }
            resumeAt = simNow;
        }

        /// <summary>
        /// A/D or Space while an order is being carried out: the order goes back to "not started" and the queue is kept.
        /// False while the miner cannot be taken over yet (a drop the route planned, a strike job in progress).
        /// </summary>
        private bool PauseForDirectInput(GameWorld w)
        {
            if (Current != null && Current.JoinDepth < 0)
            {
                // A key takes over the trip to work permanently, including
                // before the first step. Keep the player's buffered jump.
                Current.Query?.Cancel();
                Current = null;
                Motor.StopOnSegment(w, this, false);
            }
            else if (Current != null && Current.Phase != CommandPhase.Pending)
            {
                Motor.StopOnSegment(w, this, true);
                if (Motor.HasPath)
                {
                    // A planned drop: the pause begins once it has landed.
                    return false;
                }
                if (Current.Query != null)
                {
                    Current.Query.Cancel();
                    Current.Query = null;
                }
                Current.Phase = CommandPhase.Pending;
            }
            else
            {
                Motor.StopOnSegment(w, this, true);
            }
            if (!DirectPaused)
            {
                DirectPaused = true;
                QueueHeld = false;
                pauseX = Motor.X;
                pauseY = Motor.Y;
            }
            return true;
        }

        /// <summary>
        /// Direct input after the impact of a swing: the follow-through is dropped so the miner moves at once, but the next
        /// strike still waits for the time the swing would have taken, and stamina does not come back any earlier.
        /// </summary>
        private void CutSwingAfterImpact()
        {
            StrikeLockUntil = Math.Max(StrikeLockUntil,swingStartedAt + SwingDuration);
            IsSwinging = false;
            if (Current != null && Current.Type == PlayerCommandType.Mine && Current.Phase == CommandPhase.Acting)
            {
                Current.Phase = CommandPhase.Done;
                Current = null;
            }
            else if (Current != null && Current.Type == PlayerCommandType.Dig && Current.Phase == CommandPhase.Acting)
            {
                AfterDigSwing(Current);
            }
        }

        /// <summary>Replaces every command with "dig the ground around this point" (see DigTargeting for the area).</summary>
        public void IssueDig(GameWorld w, double x, double y)
        {
            if (w.StageRules && !CanStartMining) return;
            CancelAll(w);
            PlayerCommand c = new PlayerCommand();
            c.Serial = ++serial;
            c.Type = PlayerCommandType.Dig;
            c.WorldX = x;
            c.WorldY = y;
            c.CellX = DMath.CellOfMeters(x);
            c.CellY = DMath.CellOfMeters(y);
            Queue.Add(c);
            NoteNewOrder();
        }

        // One trip on explicit field entry. Each leg runs through the normal
        // motor, can be replaced with a click, and never queues any digging.
        internal void JoinWorkFront(GameWorld w, int destination = 0)
        {
            if (PendingCount != 0 || HasDirectInput || !w.ContinuousMining || w.Crew.ActiveCount == 0 ||
                !w.Crew.Colony.PlayerJoinLeg(Motor.Ny, ref destination, out int x, out int y)) return;
            var point = w.Nav.FootOf(x, y);
            Current = new PlayerCommand {
                Serial = ++serial, Type = PlayerCommandType.MoveToNode, Phase = CommandPhase.Pending,
                Automatic = true, JoinDepth = destination,
                NodeX = x, NodeY = y, WorldX = point.x, WorldY = point.y
            };
        }

        public void IssueMove(GameWorld w, double x, double y)
        {
            bool continuingTraverse = Motor.HoldingFrame || (Current != null && Current.Traverse);
            CancelAll(w);
            PlayerCommand c = new PlayerCommand();
            c.Serial = ++serial;
            c.Type = PlayerCommandType.Move;
            c.WorldX = x;
            c.WorldY = y;
            // A short lateral move beside exposed melt is a traverse on the
            // frame. A lower click still requests a descent, at full risk.
            if (w.StageRules && Motor.Sinks && w.Nav.OpenIsFrame && y < 0 &&
                y >= Motor.Y - WorldConstants.NavCellMeters * .5 && y <= Motor.Y + w.Defs.Balance.reachOriginHeight &&
                Math.Abs(x - Motor.X) <= 4 && Math.Abs(x - Motor.X) >= WorldConstants.NavCellMeters &&
                (continuingTraverse || StandingOnCrust(w) || w.Magma.NearFlow(Motor.X, Motor.Y, 4) ||
                 FragileFloor(w, Motor.X, Motor.Y) || FragileFloor(w, x, y)))
                c.Traverse = c.BraceOnFrame = true;
            Queue.Add(c);
            NoteNewOrder();
        }

        public bool CanStartDelivery(GameWorld w) =>
            w.ContinuousMining && !StageHidden && !StageOut && !w.DispatchOnly && !w.ReturningToPost &&
            w.StagePhase == StagePhase.Running && !ReturningWithOre && !Backpack.IsEmpty &&
            !Motor.Airborne && Job == null && (!IsSwinging || ImpactDone);

        public void IssueSell(GameWorld w, Facility f)
        {
            if (w.ContinuousMining)
            {
                // Remember a real, reachable work position. The return leg is created
                // only after the ore has actually been delivered at a counter.
                if (!CanStartDelivery(w)) return;
                if (IsSwinging) CutSwingAfterImpact();
                CancelAll(w);
                var trip = MakeFacilityCommand(PlayerCommandType.Sell, f);
                trip.Delivery = true;
                trip.NodeX = Motor.Nx;
                trip.NodeY = Motor.Ny;
                Queue.Add(trip);
                NoteNewOrder();
                w.ReportDeliveryStart();
                return;
            }
            if(w.StageRules)
            {
                if(!IsSwinging) w.SettleFieldBag();
                return;
            }
            CancelAll(w);
            Queue.Add(MakeFacilityCommand(PlayerCommandType.Sell, f));
            NoteNewOrder();
        }

        public void IssueInteract(GameWorld w, Facility f)
        {
            CancelAll(w);
            Queue.Add(MakeFacilityCommand(PlayerCommandType.Interact, f));
            NoteNewOrder();
        }

        private PlayerCommand MakeFacilityCommand(PlayerCommandType t, Facility f)
        {
            PlayerCommand c = new PlayerCommand();
            c.Serial = ++serial;
            c.Type = t;
            c.FacilityId = f != null ? f.id : -1;
            if (f != null)
            {
                c.WorldX = f.x;
                c.WorldY = f.y;
            }
            return c;
        }

        /// <summary>Clears queued and current commands. A swing already past its impact frame finishes its animation only.</summary>
        public void CancelAll(GameWorld w) => CancelOrders(w, keepInput: false);

        private void CancelOrders(GameWorld w, bool keepInput)
        {
            if (ReturningWithOre) UnloadTimer = 0;
            Motor.HoldingFrame = false;
            holdUntil = 0;
            Queue.Clear();
            if (Current != null)
            {
                if (Current.Query != null)
                {
                    Current.Query.Cancel();
                }
                CancelSwingBeforeImpact();
                Current = null;
            }
            DirectPaused = false;
            QueueHeld = false;
            orderWhileDriving = false;
            if (!keepInput) Motor.CancelJumpIntent();
            Motor.StopOnSegment(w, this, false);
        }

        // ------------------------------------------------------------------ tick

        private double holdUntil;

        private bool ShouldBraceForOrder()
        {
            if (QueueHeld || (DirectPaused && !orderWhileDriving && simNow < resumeAt)) return false;
            var order = Current ?? (Queue.Count > 0 ? Queue[0] : null);
            // A planned detour can legitimately pass below the target. Only
            // interrupt the previous fall, never a step of the new route.
            if (order == null || order.Phase == CommandPhase.Moving) return false;
            if (order.Delivery) return true;
            if (order.Automatic) return order.JoinDepth < 0;
            if (order.Type != PlayerCommandType.Mine && order.Type != PlayerCommandType.Dig &&
                order.Type != PlayerCommandType.Move) return false;
            // Start the approach from here, including targets slightly below
            // the hand. Passive sinking must not run ahead of the new route.
            if (order.Aimed && order.Type == PlayerCommandType.Mine) return true;
            if (order.Phase == CommandPhase.Pending &&
                (order.WorldY > Motor.Y || (order.Aimed && order.AimY > Motor.Y)))
                order.BraceOnFrame = true;
            return order.BraceOnFrame;
        }

        public void Tick(GameWorld w, float dt)
        {
            simNow = w.Clock.SimTime;
            resumeMaxMeters = w.Defs.Balance.playerResumeMaxMeters;
            bool directInput = HasDirectInput;
            // Steering takes over both legs. A paused delivery must not
            // silently lock the pack or resume after a deliberate detour.
            if (directInput && ReturningWithOre) CancelOrders(w, keepInput: true);
            if (directInput && IsSwinging && Job == null)
            {
                if (ImpactDone)
                {
                    CutSwingAfterImpact();
                }
                else
                {
                    // Before the impact nothing has been taken: the strike is simply called off and asked for again later.
                    CancelSwingBeforeImpact();
                    if (Current != null)
                    {
                        Current.Phase = CommandPhase.Pending;
                    }
                }
            }
            // A swing cut short gives no stamina back before the time it would have ended.
            float regen = dt;
            if (simNow - dt < StrikeLockUntil)
            {
                regen = (float)Math.Max(0.0, Math.Min(dt, simNow - StrikeLockUntil));
            }
            RegenStamina(regen);
            if (IsSwinging)
            {
                UpdateSwing(w, dt);
                if (ImpactThisFrame)
                {
                    ImpactsExecuted++;
                    AfterImpact(w);
                }
                if (SwingFinishedThisFrame && Current != null && Current.Type == PlayerCommandType.Mine && Current.Phase == CommandPhase.Acting)
                {
                    var c = Current;
                    // Re-evaluate from the actual landing point on the next tick.
                    // No free terrain changes or extra swings past a replacement order.
                    if (c.ExcavateToAim && Queue.Count == 0 && CanStartMining && LastStrike != null &&
                        LastStrike.Removed > 0 && AimStillSolid(w, c))
                    {
                        c.Strikes++;
                        c.Retries = 0;
                        c.Query = null;
                        c.Phase = CommandPhase.Pending;
                    }
                    else
                    {
                        // Avoid sliding several metres down a shaft between two
                        // clicks on the ceiling or upper wall. Direct input releases
                        // immediately, and the normal motor still requires support.
                        if (c.FollowUpSeconds > 0 && Queue.Count == 0 && CanStartMining &&
                            !directInput && Motor.Ny < 0 && w.Nav.OpenIsFrame &&
                            c.AimY > Motor.Y &&
                            LastStrike != null && LastStrike.Removed > 0)
                            holdUntil = simNow + c.FollowUpSeconds;
                        FinishDig(c);
                    }
                }
                else if (SwingFinishedThisFrame && Current != null && Current.Type == PlayerCommandType.Dig && Current.Phase == CommandPhase.Acting)
                {
                    AfterDigSwing(Current);
                }
                return;
            }
            if (UnloadTimer > 0f && directInput)
            {
                // Walking away from the counter: nothing is sold, the backpack is as it was, and the order is asked for again.
                UnloadTimer = 0f;
                if (Current != null)
                {
                    Current.Phase = CommandPhase.Pending;
                }
            }
            if (UnloadTimer > 0f)
            {
                UnloadTimer -= dt;
                Anim = AnimState.Unload;
                if (UnloadTimer <= 0f)
                {
                    FinishSell(w);
                }
                return;
            }
            bool interruptJoin = directInput && Current != null && Current.JoinDepth < 0;
            if (directInput && PauseForDirectInput(w))
            {
                resumeAt = simNow + w.Defs.Balance.playerResumeDelaySeconds;
            }
            // Floor-only landing is for falls of the miner's own doing: not while an order runs, not from its own strike.
            Motor.DirectContext = (Current == null || DirectPaused) && !ownStrikeFall;
            if (directInput || Current != null || Queue.Count != 0 || !CanStartMining)
            {
                holdUntil = 0;
                Motor.HoldingFrame = false;
            }
            // A key can arrest a planned join drop on a valid grip in the
            // same way an upward click arrests an earlier movement order.
            bool brace = w.StageRules && Motor.Sinks && (interruptJoin || (!directInput &&
                (ShouldBraceForOrder() || ((Motor.HoldingFrame || simNow < holdUntil) && !Motor.Airborne && w.Nav.OpenIsFrame))));
            Motor.UpdateDirect(w, this, dt, brace);
            if (ownStrikeFall && !Motor.Airborne)
            {
                ownStrikeFall = false;
            }
            if (!Motor.Settled)
            {
                // In the air or finishing a climb step: no order is decided (and no swing starts) from here.
                if (DirectPaused)
                {
                    resumeAt = simNow + w.Defs.Balance.playerResumeDelaySeconds;
                }
                return;
            }
            if (DirectPaused)
            {
                if (HasDirectInput)
                { return; }
                if (orderWhileDriving)
                {
                    // An order given while walking starts the moment the key comes up.
                    orderWhileDriving = false;
                    resumeAt = simNow;
                }
                else if (!QueueHeld && PendingCount > 0 && FarFromPause())
                {
                    // Walked away from the queued places: going back alone would drag the view off what the player came to see.
                    QueueHeld = true;
                }
                if (QueueHeld || simNow < resumeAt)
                { return; }
                DirectPaused = false;
            }
            if (Current == null)
            {
                if (Queue.Count == 0)
                { return; }
                Current = Queue[0];
                Queue.RemoveAt(0);
                Current.Phase = CommandPhase.Pending;
            }
            if (Current.ExcavateToAim && Current.Phase != CommandPhase.Pending &&
                !w.Terrain.IsSolid(DMath.CellOfMeters(Current.AimX), DMath.CellOfMeters(Current.AimY)))
            {
                // Stop as soon as another miner finishes the job, even during a long approach.
                Current.Query?.Cancel();
                if (Current.Phase == CommandPhase.Moving) Motor.StopOnSegment(w, this, false);
                FinishDig(Current);
                return;
            }
            // A previous swing can fill the pack, or the walk to the ore can use the last
            // stamina. Waiting for regeneration would leave a stage command stuck forever.
            if (w.StageRules && !CanStartMining &&
                (Current.Type == PlayerCommandType.Mine || Current.Type == PlayerCommandType.Dig))
            {
                Current.Query?.Cancel();
                if (Current.Phase == CommandPhase.Moving) Motor.StopOnSegment(w, this, false);
                if (Current.Strikes > 0) FinishDig(Current);
                else Fail(w, Current, Backpack.IsFull ? "fail.backpack_full" : "fail.no_stamina");
                return;
            }
            switch (Current.Phase)
            {
                case CommandPhase.Pending:
                    Start(w, Current);
                    break;
                case CommandPhase.Pathing:
                    PollPath(w, Current);
                    break;
                case CommandPhase.Moving:
                    PollMove(w, Current);
                    break;
                case CommandPhase.WaitingStamina:
                    if (ReadyToStrike(w))
                    {
                        StartStrike(w, Current);
                    }
                    break;
                case CommandPhase.Done:
                case CommandPhase.Failed:
                    Current = null;
                    break;
            }
        }

        private void Fail(GameWorld w, PlayerCommand c, string key)
        {
            c.Phase = CommandPhase.Failed;
            c.FailKey = key;
            LastFailKey = key;
            LastFailTime = w.Clock.SimTime;
            Current = null;
            // The return strip reports a blocked route once, even if the path is retried.
            if (CommandFailed != null && !(w.ReturningToPost && c.Type == PlayerCommandType.Sell))
            {
                CommandFailed(c);
            }
        }

        private void Start(GameWorld w, PlayerCommand c)
        {
            switch (c.Type)
            {
                case PlayerCommandType.Move:
                    StartMove(w, c);
                    break;
                case PlayerCommandType.MoveToNode:
                    SubmitNodePath(w, c, c.NodeX, c.NodeY);
                    break;
                case PlayerCommandType.Mine:
                    StartMine(w, c);
                    break;
                case PlayerCommandType.Dig:
                    StartDig(w, c);
                    break;
                case PlayerCommandType.Sell:
                case PlayerCommandType.Interact:
                    StartFacility(w, c);
                    break;
            }
        }

        // ------------------------------------------------------------------ dig (left click)

        /// <summary>Most swings in a row that may remove nothing before a dig command gives up.</summary>
        private const int DigMaxMisses = 3;
        /// <summary>
        /// Cells a path goal test tries per node. First the few nearest to the click, so the character walks right up to the
        /// clicked spot; if no standing spot reaches those, a spread over the whole area (PlayerCommand.DigWide).
        /// </summary>
        private const int DigGoalNearest = 4;
        private const int DigGoalSamples = 16;
        private readonly List<DigTargeting.Candidate> digCandidates = new List<DigTargeting.Candidate>(256);

        /// <summary>
        /// One dig cycle: strike the candidate nearest to the click that is in reach from here; if none is, walk to where one
        /// is. Runs again after every swing. Ends when the area has nothing left to strike.
        /// </summary>
        private void StartDig(GameWorld w, PlayerCommand c)
        {
            if (Motor.Airborne)
            {
                // Not settled (the last swing took the ground away, or a lift is carrying the player): decide after landing.
                // A path asked for now would start at a mid-air node and "arrive" at once, burning the retries.
                return;
            }
            bool anySolid;
            bool anyTooHard;
            DigTargeting.Scan(w, c.CellX, c.CellY, DigTargeting.HalfCells(w), Power, digCandidates, out anySolid, out anyTooHard);
            c.ApproachQuery = false;
            if (!anySolid)
            {
                FinishDig(c);
                return;
            }
            if (digCandidates.Count == 0 && (c.ReachedArea || anyTooHard))
            {
                // What is left of the area is rock this tool cannot break (or nothing exposed after digging it):
                // done. Tunnelling on from here would dig outside the area the player pointed at.
                if (c.Strikes > 0)
                {
                    FinishDig(c);
                    return;
                }
                Fail(w, c, "fail.too_hard");
                return;
            }
            if (digCandidates.Count == 0 && !c.Approach)
            {
                // Solid, but nothing of it is exposed yet: dig a way in.
                c.Approach = true;
            }
            if (c.Approach)
            {
                StartApproach(w, c);
                return;
            }
            if (Motor.Mode == MotorMode.Idle)
            {
                long sx;
                long sy;
                if (DigTargeting.FirstStrikeable(w, Motor.X, Motor.Y, Power, digCandidates, out sx, out sy))
                {
                    c.ReachedArea = true;
                    c.StrikeX = sx;
                    c.StrikeY = sy;
                    c.Retries = 0;
                    c.Phase = CommandPhase.WaitingStamina;
                    if (ReadyToStrike(w))
                    {
                        StartStrike(w, c);
                    }
                    return;
                }
            }
            int n = Math.Min(c.DigWide ? DigGoalSamples : DigGoalNearest, digCandidates.Count);
            long[] gx = new long[n];
            long[] gy = new long[n];
            for (int i = 0; i < n; i++)
            {
                DigTargeting.Candidate k = c.DigWide ? digCandidates[(int)((long)i * digCandidates.Count / n)] : digCandidates[i];
                gx[i] = k.X;
                gy[i] = k.Y;
            }
            double targetMx = c.WorldX;
            double targetMy = c.WorldY;
            float reach = w.Defs.Balance.reachMeters;
            float originH = w.Defs.Balance.reachOriginHeight;
            double span = reach + DigTargeting.HalfCells(w) * WorldConstants.CellSize * 1.5 + 0.05;
            int power = Power;
            PathQuery q = w.NewQuery(this, 0);
            q.Mode = GoalMode.Predicate;
            q.GoalTest = (nx, ny) =>
            {
                WorldPoint f = w.Nav.FootOf(nx, ny);
                double dx = targetMx - f.x;
                double dy = targetMy - (f.y + originH);
                if (dx * dx + dy * dy > span * span)
                { return false; }
                long ax;
                long ay;
                for (int i = 0; i < gx.Length; i++)
                {
                    if (MiningTargeting.CanStrikeFrom(w, f.x, f.y, gx[i], gy[i], out ax, out ay) && DigTargeting.Breakable(w, ax, ay, power))
                    { return true; }
                }
                return false;
            };
            q.HeuristicTarget = (nx, ny) =>
            {
                WorldPoint f = w.Nav.FootOf(nx, ny);
                double dx = targetMx - f.x;
                double dy = targetMy - (f.y + originH);
                return (float)Math.Max(0.0, Math.Sqrt(dx * dx + dy * dy) - span);
            };
            q.MaxNodes = w.Defs.Balance.playerPathMaxNodes;
            w.AddGoalClustersForFeet(q, targetMx - span, targetMy - originH - span, targetMx + span, targetMy - originH + span);
            c.Query = q;
            c.Phase = CommandPhase.Pathing;
            w.Paths.Submit(q);
            PollPath(w, c);
        }

        private ApproachEvaluator approachEval;

        /// <summary>
        /// Approach cycle: strike a cell of the area if one is in reach; else a cell of the body-sized space on the way to
        /// the click; else walk to the standing spot nearest to the click. Ends when none of the three is possible.
        /// </summary>
        private void StartApproach(GameWorld w, PlayerCommand c)
        {
            long sx = 0;
            long sy = 0;
            bool hit = false;
            if (Motor.Mode == MotorMode.Idle)
            {
                hit = digCandidates.Count > 0 && DigTargeting.FirstStrikeable(w, Motor.X, Motor.Y, Power, digCandidates, out sx, out sy);
                if (hit)
                {
                    c.ReachedArea = true;
                }
                else
                {
                    hit = DigTargeting.CorridorStrike(w, Motor.Nx, Motor.Ny, Power, c.WorldX, c.WorldY, digCandidates, out sx, out sy);
                }
            }
            if (hit)
            {
                c.StrikeX = sx;
                c.StrikeY = sy;
                c.Retries = 0;
                c.Phase = CommandPhase.WaitingStamina;
                if (ReadyToStrike(w))
                {
                    StartStrike(w, c);
                }
                return;
            }
            if (approachEval == null)
            {
                approachEval = new ApproachEvaluator();
            }
            approachEval.Reset(w, c.WorldX, c.WorldY, Motor.Nx, Motor.Ny);
            PathQuery q = w.NewQuery(this, 0);
            q.Mode = GoalMode.Evaluator;
            q.Evaluator = approachEval;
            q.MaxNodes = ApproachEvaluator.MaxEvaluations + 2000;
            c.Query = q;
            c.ApproachQuery = true;
            c.Phase = CommandPhase.Pathing;
            w.Paths.Submit(q);
            PollPath(w, c);
        }

        /// <summary>After each dig swing: go on with the next cell, or stop when the swings no longer remove anything.</summary>
        private void AfterDigSwing(PlayerCommand c)
        {
            c.Strikes++;
            bool removed = LastStrike != null && LastStrike.Removed > 0;
            c.Misses = removed ? 0 : c.Misses + 1;
            bool full = LastStrike != null && LastStrike.CapacityBlocked > 0 && !removed;
            if (Queue.Count > 0 && Queue[0].Automatic && !removed)
            {
                // Full before this swing took anything: the last trip to the camp did not empty the backpack (no sale
                // point in reach). Going again would repeat forever, so the dig ends and the new trip is dropped.
                while (Queue.Count > 0 && Queue[0].Automatic)
                {
                    Queue.RemoveAt(0);
                }
                FinishDig(c);
                return;
            }
            if (Queue.Count > 0 && Queue[0].Automatic)
            {
                // Auto-return queued "sell, then walk back" in front: the dig goes on after them.
                int at = 0;
                while (at < Queue.Count && Queue[at].Automatic)
                {
                    at++;
                }
                c.Phase = CommandPhase.Pending;
                c.Misses = 0;
                Queue.Insert(at, c);
                Current = null;
                return;
            }
            if (full || c.Misses >= DigMaxMisses)
            {
                FinishDig(c);
                return;
            }
            c.Phase = CommandPhase.Pending;
        }

        private void FinishDig(PlayerCommand c)
        {
            c.Phase = CommandPhase.Done;
            Current = null;
        }

        private void StartMove(GameWorld w, PlayerCommand c)
        {
            if (c.Traverse && TryTraverse(w, c)) return;
            int gx;
            int gy;
            // The ordinary destination search projects through open air to the
            // floor. A click up the back wall should target the grip itself.
            bool wall = c.BraceOnFrame && w.Nav.OpenIsFrame && c.WorldY < 0 &&
                !w.Terrain.IsSolid(DMath.CellOfMeters(c.WorldX), DMath.CellOfMeters(c.WorldY));
            bool found = wall ? w.FindStandNodeNear(c.WorldX, c.WorldY, 0, out gx, out gy)
                              : w.FindStandNodeNear(c.WorldX, c.WorldY, out gx, out gy);
            if (!found ||
                !w.ApproachFrom(this,ref gx,ref gy,20))
            {
                Fail(w, c, "fail.no_destination");
                return;
            }
            SubmitNodePath(w, c, gx, gy);
        }

        private void SubmitNodePath(GameWorld w, PlayerCommand c, int gx, int gy)
        {
            c.NodeX = gx;
            c.NodeY = gy;
            // A click in open air can project to a floor now covered in melt.
            // Never send a miner into it to discover that it is unsafe.
            if (w.ContinuousMining && w.Magma.ActiveCount > 0)
            {
                var feet = w.Nav.FootOf(gx, gy);
                if (w.Magma.HotPassage(feet.x, feet.y))
                {
                    FinishDig(c);
                    return;
                }
            }
            PathQuery q = w.NewQuery(this, 0);
            if (w.ContinuousMining) q.Barrier = default(CrewBarrier).WithFlow(w.Magma);
            if (c.JoinDepth < 0 || c.Delivery) q.FrameDescent = q.ShaftReturn = true;
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = w.Defs.Balance.playerPathMaxNodes;
            c.Query = q;
            c.Phase = CommandPhase.Pathing;
            w.Paths.Submit(q);
            PollPath(w, c);
        }

        // An aimed miner can grip the back wall at any height. The long-range
        // navigation graph models downward travel as a fall to a floor. First
        // try a short, clear approach on the wall, ending at actual pick reach.
        private readonly List<PathStep> wallSteps = new List<PathStep>(64);

        private static bool UnsafeDigStep(GameWorld w, int x, int y, int nx, int ny)
        {
            if (!w.ContinuousMining || w.Magma.ActiveCount == 0) return false;
            var from = w.Nav.FootOf(x, y);
            var to = w.Nav.FootOf(nx, ny);
            return w.Magma.BlocksTravel(from.x, from.y, to.x, to.y, StepKind.Climb) ||
                   (ny < y && w.Magma.HotPassage(to.x, to.y, .28, belowFeet: true));
        }

        private bool StandingOnCrust(GameWorld w)
        {
            if (!w.Generator.MagmaEnabled) return false;
            long x = DMath.CellOfMeters(Motor.X), y = DMath.CellOfMeters(Motor.Y);
            if (y > -w.Generator.MagmaMinDepthCells) return false;
            for (long px = x - 15; px <= x + 15; px += 15)
                for (long py = y - 1; py >= y - 10; --py)
                {
                    byte mat = w.Terrain.GetMaterial(px, py);
                    if (mat == w.Generator.MagmaShellMaterial) return true;
                    if (mat != WorldConstants.Air) break;
                }
            return false;
        }

        // A cooled floor may be just one pick away from re-opening.
        // Use the same surface and footprint as the visible dig warning.
        private bool FragileFloor(GameWorld w, double x, double y)
        {
            if (!w.Generator.MagmaEnabled || DMath.CellOfMeters(y) > -w.Generator.MagmaMinDepthCells) return false;
            if (!TerrainQuery.Raycast(w.Terrain, x, y + .1, x, y - .3, .4,
                out long fx, out long fy, out _)) return false;
            return StageDigAim.OpensMagma(w, MiningTargeting.BuildShape(w, this, null, fx, fy));
        }

        // Move forward or climb on the backing frame. Never turn around,
        // project to a floor below, or walk through a lip to get to a click.
        private readonly byte[] traverseFrom = new byte[41 * 21];

        private int rimSide;
        private double rimUntil;

        // A delegated approach that ends in a live pool must not consume
        // successive clicks on the same patch of cooling crust. Take a short
        // step along its visible edge instead. No excavation or free movement.
        private void SkirtExposedFlow(GameWorld w, PlayerCommand c)
        {
            double dx = c.AimX - Motor.X;
            if (c.Type != PlayerCommandType.Mine || !c.Aimed || c.Automatic ||
                c.AimY > Motor.Y + .15 || Math.Abs(dx) > 1.5 || Motor.Y - c.AimY > 1.5 ||
                HasDirectInput || !NavEdges.OnFrame(w.Nav, Motor.Nx, Motor.Ny) ||
                !w.Magma.HotPassage(Motor.X, Motor.Y, .85))
            {
                FinishDig(c);
                return;
            }
            // A side click always chooses its own direction. For a down click
            // retain the last side briefly, so a broad flow does not cause
            // alternating left/right moves following small pointer shifts.
            int dir = Math.Abs(dx) > .28 ? Math.Sign(dx) :
                simNow < rimUntil && rimSide != 0 ? rimSide : Motor.Facing;
            if (dir == 0) dir = 1;
            int x = Motor.Nx;
            c.Type = PlayerCommandType.Move;
            c.ExcavateToAim = c.Aimed = false;
            c.HeatTraverse = c.Traverse = c.BraceOnFrame = true;
            c.WorldX = Motor.X + dir * 1.3;
            c.WorldY = Motor.Y;
            if (!TryTraverse(w,c))
            {
                FinishDig(c);
                return;
            }
            rimSide = c.NodeX == x ? -dir : dir;
            rimUntil = simNow + 10;
        }

        private bool TryTraverse(GameWorld w, PlayerCommand c)
        {
            var nav = w.Nav;
            int x = Motor.Nx, y = Motor.Ny;
            if (Motor.Mode != MotorMode.Idle || !NavEdges.OnFrame(nav, x, y)) return false;
            nav.NodeOfFoot(c.WorldX, c.WorldY, out int target, out int level);
            int dir = Math.Sign(target - x);
            int width = Math.Min(40, Math.Abs(target - x));
            int requested = Math.Max(0, Math.Min(20, level - y));
            // Keep one reach of clearance on the backing frame when the
            // requested landing itself is unsafe. Never reverse a click.
            if (!c.HeatTraverse && FragileFloor(w, c.WorldX, c.WorldY))
            {
                // Prefer a stable foothold on the way, within the usual
                // pointer snap distance. Otherwise stay above the crust.
                int landing = width;
                int tolerance = NavGrid.NavOfMeters(StageDigAim.SearchCells * WorldConstants.CellSize);
                for (int i = width - 1; i > 0 && width - i <= tolerance; --i)
                {
                    int nx = x + dir * i;
                    if (!nav.IsValidNode(nx, level) || !nav.HasGround(nx, level)) continue;
                    var spot = nav.FootOf(nx, level);
                    if (w.Magma.HotPassage(spot.x, spot.y) || FragileFloor(w, spot.x, spot.y)) continue;
                    landing = i;
                    break;
                }
                if (landing < width) width = landing;
                else requested = Math.Max(requested, NavGrid.NavOfMeters(w.Defs.Balance.reachMeters));
            }
            int best = 0, rise = 0;
            const byte margin = 4;
            for (int h = 0; h <= 20 && (best < width || h <= requested); ++h)
            {
                bool reachable = false;
                for (int i = 0; i <= width; ++i)
                {
                    int index = h * 41 + i;
                    int nx = x + i * dir, ny = y + h;
                    int left = i > 0 ? traverseFrom[index - 1] : 0;
                    int below = h > 0 ? traverseFrom[index - 41] : 0;
                    traverseFrom[index] = 0;
                    if (index != 0 && ((left | below) == 0 || !nav.IsValidNode(nx, ny))) continue;
                    var point = nav.FootOf(nx, ny);
                    if (w.Magma.HotPassage(point.x, point.y, c.HeatTraverse ? .45 : 0))
                    {
                        // A low ceiling can leave several buffered steps
                        // between a miner and the exit. Only a continuous
                        // escape from inside is legal. Never end here.
                        if (index != 0 && (((left | below) & margin) == 0 ||
                            w.Magma.Reaches(point.x, point.y))) continue;
                        traverseFrom[index] = (byte)(margin | ((left & margin) != 0 ? 1 : 2));
                        reachable = true;
                        continue;
                    }
                    traverseFrom[index] = (byte)(left != 0 ? 1 : 2);
                    reachable = true;
                    if (i > best || (i == best && h <= requested))
                    {
                        best = i;
                        rise = h;
                    }
                }
                if (!reachable) break;
            }
            c.NodeX = x + best * dir;
            c.NodeY = y + rise;
            wallSteps.Clear();
            while (best > 0 || rise > 0)
            {
                int nx = x + best * dir, ny = y + rise;
                if ((traverseFrom[rise * 41 + best] & 1) != 0) --best;
                else --rise;
                AddWallStep(nav, x + best * dir, y + rise, nx, ny);
            }
            wallSteps.Reverse();
            if (wallSteps.Count == 0) OnArrive(w, c);
            else
            {
                Motor.SetPath(w, this, wallSteps);
                c.Phase = CommandPhase.Moving;
            }
            return true;
        }

        private bool TryWallApproach(GameWorld w, PlayerCommand c)
        {
            if (!w.StageRules || !c.Aimed || c.Automatic || Motor.Mode != MotorMode.Idle ||
                !NavEdges.OnFrame(w.Nav, Motor.Nx, Motor.Ny)) return false;
            double tx = (c.StrikeX + .5) * WorldConstants.CellSize;
            double ty = (c.StrikeY + .5) * WorldConstants.CellSize - w.Defs.Balance.reachOriginHeight;
            if (ty >= 0) return false;
            double dx = tx - Motor.X, dy = ty - Motor.Y;
            double length = Math.Sqrt(dx*dx + dy*dy);
            // Try the straight approach first. A low lip can obstruct the feet
            // even when a stance slightly to either side reaches the same face.
            if (length < .001 || length > 8) return false;
            double side = w.Defs.Balance.reachMeters / length;
            // Stay on the floor when a short level walk already reaches the ceiling.
            bool floor = Math.Abs(dy) <= w.Defs.Balance.reachMeters && w.Nav.HasGround(Motor.Nx,Motor.Ny);
            if (!(floor && WallLine(w, c, tx, Motor.Y, true)) &&
                !WallLine(w, c, tx, ty) &&
                !WallLine(w, c, tx - dy*side*.55, ty + dx*side*.55) &&
                !WallLine(w, c, tx + dy*side*.55, ty - dx*side*.55) &&
                !WallLine(w, c, tx - dy*side*.85, ty + dx*side*.85) &&
                !WallLine(w, c, tx + dy*side*.85, ty - dx*side*.85) &&
                !TryWallCorner(w, c, tx, ty)) return false;
            Motor.SetPath(w, this, wallSteps);
            c.Phase = CommandPhase.Moving;
            return true;
        }

        // A lip can leave one usable stance just around the corner. Check the
        // two axis orders, with the turn confined to the pick's reach band.
        // Never walk away from the face or past it on either axis. If a real
        // detour is required, leave it to the shared planner.
        private bool TryWallCorner(GameWorld w, PlayerCommand c, double tx, double ty)
        {
            var nav = w.Nav;
            nav.NodeOfFoot(tx, ty, out int gx, out int gy);
            int sx = Motor.Nx, sy = Motor.Ny;
            int range = (int)Math.Ceiling(w.Defs.Balance.reachMeters / WorldConstants.NavCellMeters);
            int best = int.MaxValue, turnX = sx, turnY = sy, endX = sx, endY = sy;
            for (int axis=0; axis<2; ++axis)
            {
                int first = axis==0 ? gx-sx : gy-sy, second = axis==0 ? gy-sy : gx-sx;
                int x=sx, y=sy;
                for (int i=0; i<=Math.Abs(first) && i<best; ++i)
                {
                    if (i>0)
                    {
                        if (axis==0) x+=Math.Sign(first); else y+=Math.Sign(first);
                        if (y>=0 || !nav.IsValidNode(x,y) ||
                            UnsafeDigStep(w, x-(axis==0?Math.Sign(first):0), y-(axis==1?Math.Sign(first):0), x, y)) break;
                    }
                    if (Math.Abs(first)-i > range) continue;
                    int nx=x, ny=y;
                    for (int j=0; j<=Math.Abs(second) && i+j<best; ++j)
                    {
                        if (j>0)
                        {
                            if (axis==0) ny+=Math.Sign(second); else nx+=Math.Sign(second);
                            if (ny>=0 || !nav.IsValidNode(nx,ny) ||
                                UnsafeDigStep(w, nx-(axis==1?Math.Sign(second):0), ny-(axis==0?Math.Sign(second):0), nx, ny)) break;
                        }
                        if (Math.Abs(second)-j > range || i+j==0) continue;
                        var foot=nav.FootOf(nx,ny);
                        if (!CanHit(w,c,foot.x,foot.y)) continue;
                        best=i+j;
                        turnX=x; turnY=y; endX=nx; endY=ny;
                        break;
                    }
                }
            }
            if (best==int.MaxValue) return false;
            wallSteps.Clear();
            for (int i=0; i<best; ++i)
            {
                bool turned = sx==turnX && sy==turnY;
                if (turned) { turnX=endX; turnY=endY; }
                int x=sx+Math.Sign(turnX-sx), y=sy+Math.Sign(turnY-sy);
                AddWallStep(nav,sx,sy,x,y);
                sx=x; sy=y;
            }
            return true;
        }

        private void AddWallStep(NavGrid nav, int x, int y, int nx, int ny)
        {
            bool walk = ny == y && (nav.Flags(x,y) & nav.Flags(nx,ny) & NavFlags.Floor) != 0;
            wallSteps.Add(new PathStep { Nx=nx, Ny=ny, Kind=walk ? StepKind.Walk : StepKind.Climb });
        }

        private bool WallLine(GameWorld w, PlayerCommand c, double tx, double ty, bool floorOnly = false)
        {
            var nav = w.Nav;
            nav.NodeOfFoot(tx, ty, out int gx, out int gy);
            int sx = Motor.Nx, sy = Motor.Ny;
            int dx = gx - sx, dy = gy - sy;
            int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
            int x = sx, y = sy;
            wallSteps.Clear();
            for (int i = 1; i <= steps; ++i)
            {
                int nx = sx + (int)Math.Round((double)(i*dx)/steps);
                int ny = sy + (int)Math.Round((double)(i*dy)/steps);
                if (ny >= 0 || !nav.IsValidNode(nx,ny) || (floorOnly && !nav.HasGround(nx,ny))) return false;
                if (UnsafeDigStep(w, x, y, nx, ny)) return false;
                // A diagonal sweeps through both adjacent footprints. At a
                // corner let the ordinary planner find a safe way around.
                if (nx != x && ny != y && (!nav.IsValidNode(nx,y) || !nav.IsValidNode(x,ny))) return false;
                AddWallStep(nav,x,y,nx,ny);
                WorldPoint f = nav.FootOf(nx,ny);
                if (CanHit(w, c, f.x, f.y)) return true;
                x=nx;
                y=ny;
            }
            return false;
        }

        private void StartMine(GameWorld w, PlayerCommand c)
        {
            if (Motor.Airborne)
            {
                // Not settled (the last swing took the ground away): decide after landing, as a dig does.
                return;
            }
            long ex;
            long ey;
            if (c.Aimed)
            {
                if (!StartAimedMine(w, c, out ex, out ey))
                { return; }
            }
            else
            {
                if (!TerrainQuery.FindNearestExposed(w.Terrain, c.CellX, c.CellY, 8, out ex, out ey) && !(w.Terrain.IsSolid(c.CellX, c.CellY) && TerrainQuery.FindNearestFace(w.Terrain, c.CellX, c.CellY, TerrainQuery.FaceRadius, TerrainQuery.FaceStride, out ex, out ey)))
                {
                    Fail(w, c, w.Terrain.IsSolid(c.CellX, c.CellY) ? "fail.not_exposed" : "fail.target_gone");
                    return;
                }
                if (w.Mining.IsProtected(ex, ey))
                {
                    Fail(w, c, w.IsBridgeCell(ex, ey) ? "fail.bridge" : "fail.foundation");
                    return;
                }
                MaterialDef m = w.Defs.Materials.Get(w.Terrain.GetMaterial(ex, ey));
                if (m != null && m.Hardness > Power)
                {
                    Fail(w, c, "fail.too_hard");
                    return;
                }
            }
            c.StrikeX = ex;
            c.StrikeY = ey;
            // A submerged face is not a request to walk into exposed melt.
            // Do not scan a whole cave for a stance below this hot surface.
            if (w.ContinuousMining && w.Magma.HotPassage((ex+.5)*WorldConstants.CellSize, (ey+.5)*WorldConstants.CellSize, .2) &&
                !StageDigAim.CanHit(w, this, Motor.X, Motor.Y, ex, ey))
            {
                SkirtExposedFlow(w,c);
                return;
            }
            long hx;
            long hy;
            if (Motor.Mode == MotorMode.Idle && CanHit(w, c, Motor.X, Motor.Y))
            {
                c.Phase = CommandPhase.WaitingStamina;
                if (ReadyToStrike(w))
                {
                    StartStrike(w, c);
                }
                return;
            }
            if ((c.Aimed || w.StageRules) && Motor.Mode == MotorMode.Idle && StageDigAim.SwingLandsNear(w, this, ex, ey, out hx, out hy))
            {
                // A lip of the pit stands in the way, a few cm short of the cell: the swing from here takes that instead.
                c.StrikeX = hx;
                c.StrikeY = hy;
                c.Phase = CommandPhase.WaitingStamina;
                if (ReadyToStrike(w))
                {
                    StartStrike(w, c);
                }
                return;
            }
            if (TryWallApproach(w, c)) return;
            if ((c.Aimed || w.StageRules) && Motor.Mode == MotorMode.Idle && !StageDigAim.HasStandSpot(w, ex, ey, this))
            {
                // No node within reach of the cell: a search would look at every node it may (playerPathMaxNodes, over
                // many frames, the order left waiting all that time) and fail all the same. Close by, he digs toward it:
                // the ground in the way is struck.
                if (!StrikeTowards(w, c))
                {
                    if (!RetryOpening(w, c)) Fail(w, c, "fail.unreachable");
                }
                return;
            }
            PathQuery q = w.NewQuery(this, 0);
            q.Mode = GoalMode.Predicate;
            long tx = ex;
            long ty = ey;
            if (w.ContinuousMining) q.Barrier = default(CrewBarrier).WithFlow(w.Magma);
            q.GoalTest = (nx, ny) =>
            {
                WorldPoint f = w.Nav.FootOf(nx, ny);
                return CanHit(w, c, f.x, f.y);
            };
            double targetMx = (tx + 0.5) * WorldConstants.CellSize;
            double targetMy = (ty + 0.5) * WorldConstants.CellSize;
            float reach = w.Defs.Balance.reachMeters;
            float originH = w.Defs.Balance.reachOriginHeight;
            q.HeuristicTarget = (nx, ny) =>
            {
                WorldPoint f = w.Nav.FootOf(nx, ny);
                double dx = targetMx - f.x;
                double dy = targetMy - (f.y + originH);
                return (float)Math.Max(0.0, Math.Sqrt(dx * dx + dy * dy) - reach);
            };
            q.MaxNodes = w.Defs.Balance.playerPathMaxNodes;
            w.AddGoalClustersForFeet(q, targetMx - reach, targetMy - originH - reach, targetMx + reach, targetMy - originH + reach);
            c.Query = q;
            c.Phase = CommandPhase.Pathing;
            w.Paths.Submit(q);
            PollPath(w, c);
        }

        private bool CanHit(GameWorld w, PlayerCommand c, double fx, double fy) =>
            c.Aimed ? StageDigAim.CanHit(w, this, fx, fy, c.StrikeX, c.StrikeY) :
                MiningTargeting.CanStrikeFrom(w, fx, fy, c.StrikeX, c.StrikeY, out _, out _);

        private bool AimStillSolid(GameWorld w, PlayerCommand c) =>
            StageDigAim.Diggable(w, this, DMath.CellOfMeters(c.AimX), DMath.CellOfMeters(c.AimY));

        private bool RetryOpening(GameWorld w, PlayerCommand c)
        {
            if (!c.ExcavateToAim) return false;
            // A worker may have opened the route during travel. Do not keep
            // walking toward a vanished cell or display a late failure toast.
            if (c.Retries++ < 3 && AimStillSolid(w, c) &&
                StageDigAim.TryOpening(w, this, c.AimX, c.AimY, out var x, out var y) &&
                (x != c.StrikeX || y != c.StrikeY))
            {
                c.StrikeX = c.CellX = x;
                c.StrikeY = c.CellY = y;
                c.Query = null;
                c.Phase = CommandPhase.Pending;
            }
            else FinishDig(c);
            return true;
        }

        /// <summary>The cell cannot be struck or stood by, but a swing at it from here takes ground on the way: that is struck.</summary>
        private bool StrikeTowards(GameWorld w, PlayerCommand c)
        {
            long hx;
            long hy;
            if (!StageDigAim.SwingTowards(w, this, c.StrikeX, c.StrikeY, out hx, out hy))
            { return false; }
            c.StrikeX = hx;
            c.StrikeY = hy;
            c.Query = null;
            c.Phase = CommandPhase.WaitingStamina;
            if (ReadyToStrike(w))
            {
                StartStrike(w, c);
            }
            return true;
        }

        /// <summary>
        /// Stage rules: the cell chosen at the click, if it is still ground that can be dug, or the click resolved again
        /// (a swing under way may have taken it). Retire a stale order without redirecting to unrelated rock.
        /// </summary>
        private bool StartAimedMine(GameWorld w, PlayerCommand c, out long ex, out long ey)
        {
            ex = c.StrikeX;
            ey = c.StrikeY;
            if (c.ExcavateToAim && !AimStillSolid(w, c))
            {
                FinishDig(c);
                return false;
            }
            if (StageDigAim.IsTarget(w, this, ex, ey))
            { return true; }
            if (StageDigAim.Resolve(w, this, c.AimX, c.AimY, out ex, out ey, out _, out _, out _))
            {
                c.CellX = ex;
                c.CellY = ey;
                return true;
            }
            FinishDig(c);
            return false;
        }

        private void StartFacility(GameWorld w, PlayerCommand c)
        {
            Facility f = c.FacilityId >= 0 ? w.Facilities.Get(c.FacilityId) : null;
            if (c.Type == PlayerCommandType.Interact && f == null)
            {
                Fail(w, c, "fail.no_destination");
                return;
            }
            if (c.Type == PlayerCommandType.Sell && Backpack.IsEmpty && !c.Automatic)
            {
                Fail(w, c, "fail.backpack_empty");
                return;
            }
            PathQuery q;
            if (c.Type == PlayerCommandType.Sell)
            {
                q = w.NewSalePointQuery(this, f, 0);
                if (c.Delivery) q.Barrier = default(CrewBarrier).WithFlow(w.Magma);
            }
            else
            {
                q = w.NewQuery(this, 0);
                q.Mode = GoalMode.Predicate;
                Facility target = f;
                q.GoalTest = (nx, ny) =>
                {
                    WorldPoint p = w.Nav.FootOf(nx, ny);
                    return Math.Abs(p.x - target.x) <= target.halfWidth + 0.4 && Math.Abs(p.y - target.y) <= 0.35;
                };
                q.HeuristicTarget = (nx, ny) =>
                {
                    WorldPoint p = w.Nav.FootOf(nx, ny);
                    double dx = Math.Max(0.0, Math.Abs(p.x - target.x) - target.halfWidth);
                    double dy = p.y - target.y;
                    return (float)Math.Sqrt(dx * dx + dy * dy);
                };
                w.AddGoalClustersForFeet(q, target.x - target.halfWidth - 0.4, target.y - 0.35, target.x + target.halfWidth + 0.4, target.y + 0.35);
            }
            q.MaxNodes = w.Defs.Balance.playerPathMaxNodes;
            c.Query = q;
            c.Phase = CommandPhase.Pathing;
            w.Paths.Submit(q);
            PollPath(w, c);
        }

        private void PollPath(GameWorld w, PlayerCommand c)
        {
            PathQuery q = c.Query;
            if (q == null || !q.IsDone)
            { return; }
            if (q.Status != QueryStatus.Succeeded)
            {
                if (c.JoinDepth < 0)
                {
                    // The recorded passage is no longer safe or reachable.
                    // Stay here and hand control back without a failure popup.
                    FinishDig(c);
                    return;
                }
                if (c.Type == PlayerCommandType.Dig && !c.ApproachQuery && !c.DigWide)
                {
                    // Stays set for the rest of the command: a failed search is expensive, it is not repeated every swing.
                    c.DigWide = true;
                    StartDig(w, c);
                    return;
                }
                if (c.Type == PlayerCommandType.Dig && !c.ApproachQuery && !c.Approach)
                {
                    // No standing spot reaches the area: dig a way to it instead of giving up.
                    c.Approach = true;
                    StartDig(w, c);
                    return;
                }
                if (c.Type == PlayerCommandType.Dig && c.Strikes > 0)
                {
                    // What is left of the area cannot be reached from anywhere: the dig is as done as it can be.
                    FinishDig(c);
                    return;
                }
                if (c.Type == PlayerCommandType.Mine && (c.Aimed || w.StageRules) && Motor.Mode == MotorMode.Idle && !Motor.Airborne && StrikeTowards(w, c))
                { return; }
                if (RetryOpening(w, c)) return;
                Fail(w, c, "fail.unreachable");
                return;
            }
            if (c.Type == PlayerCommandType.Dig && c.ApproachQuery)
            {
                // A strictly closer standing spot was found: not a wasted trip.
                c.Retries = 0;
            }
            Motor.SetPath(w, this, q.Steps);
            c.Phase = CommandPhase.Moving;
            if (q.Steps.Count == 0)
            {
                OnArrive(w, c);
            }
        }

        private void PollMove(GameWorld w, PlayerCommand c)
        {
            if (Motor.Airborne || Motor.Mode == MotorMode.Moving)
            { return; }
            if (Motor.Isolated)
            {
                Fail(w, c, "fail.isolated");
                return;
            }
            if (Motor.Broken)
            {
                Motor.Broken = false;
                if (c.JoinDepth < 0)
                {
                    FinishDig(c);
                    return;
                }
                c.Retries++;
                if (c.Retries > 4)
                {
                    Fail(w, c, "fail.unreachable");
                    return;
                }
                c.Phase = CommandPhase.Pending;
                if (c.Traverse && !c.Delivery)
                {
                    StartMove(w, c);
                }
                else if (c.Type == PlayerCommandType.Move)
                {
                    SubmitNodePath(w, c, c.NodeX, c.NodeY);
                }
                else
                {
                    Start(w, c);
                }
                return;
            }
            if (Motor.Arrived || Motor.Mode == MotorMode.Idle)
            {
                OnArrive(w, c);
            }
        }

        private void OnArrive(GameWorld w, PlayerCommand c)
        {
            switch (c.Type)
            {
                case PlayerCommandType.Move:
                case PlayerCommandType.MoveToNode:
                    // A floor present on arrival may be opened one tick later.
                    Motor.HoldingFrame = c.Traverse;
                    c.Phase = CommandPhase.Done;
                    Current = null;
                    if (c.Delivery && Motor.Nx == c.NodeX && Motor.Ny == c.NodeY) w.ReportDeliveryEnd();
                    if (c.JoinDepth < 0 && Motor.Ny == c.NodeY && c.NodeY > c.JoinDepth)
                        JoinWorkFront(w, c.JoinDepth);
                    break;
                case PlayerCommandType.Mine:
                {
                    if (c.ExcavateToAim && !AimStillSolid(w, c))
                    {
                        FinishDig(c);
                        return;
                    }
                    if (!CanHit(w, c, Motor.X, Motor.Y))
                    {
                        c.Retries++;
                        if (c.Retries > 3)
                        {
                            if (!RetryOpening(w, c)) Fail(w, c, "fail.unreachable");
                            return;
                        }
                        StartMine(w, c);
                        return;
                    }
                    c.Phase = CommandPhase.WaitingStamina;
                    if (ReadyToStrike(w))
                    {
                        StartStrike(w, c);
                    }
                    break;
                }
                case PlayerCommandType.Dig:
                {
                    if (Motor.Airborne)
                    {
                        // PollMove calls again once the player has landed.
                        break;
                    }
                    c.Retries++;
                    if (c.Retries > 3)
                    {
                        if (c.Strikes > 0)
                        {
                            FinishDig(c);
                            return;
                        }
                        Fail(w, c, "fail.unreachable");
                        return;
                    }
                    StartDig(w, c);
                    break;
                }
                case PlayerCommandType.Sell:
                {
                    Facility f = w.Facilities.SalePointAtFoot(Motor.X, Motor.Y);
                    if (f == null)
                    {
                        Fail(w, c, "fail.unreachable");
                        return;
                    }
                    c.FacilityId = f.id;
                    c.Phase = CommandPhase.Acting;
                    UnloadTimer = Backpack.IsEmpty ? 0.01f : w.UnloadSeconds;
                    break;
                }
                case PlayerCommandType.Interact:
                {
                    Facility f = w.Facilities.Get(c.FacilityId);
                    c.Phase = CommandPhase.Done;
                    Current = null;
                    if (f != null && InteractRequested != null)
                    {
                        InteractRequested(f);
                    }
                    break;
                }
            }
        }

        private void StartStrike(GameWorld w, PlayerCommand c)
        {
            // A cooling crust can give way after the order or between its
            // automatic follow-up hits. Keep the grip if another swing would
            // feed an open flow immediately under the miner. A sealed pocket
            // is still dangerous, as is any impact already in progress.
            if (w.ContinuousMining && w.Magma.HotPassage(Motor.X, Motor.Y, .45) &&
                !(c.Aimed && !c.Automatic && c.Strikes == 0 &&
                  c.StrikeX == DMath.CellOfMeters(c.AimX) && c.StrikeY == DMath.CellOfMeters(c.AimY)) &&
                StageDigAim.OpensMagma(w, MiningTargeting.BuildShape(w, this, null, c.StrikeX, c.StrikeY)))
            {
                SkirtExposedFlow(w,c);
                return;
            }
            c.Phase = CommandPhase.Acting;
            BeginSwing(w, c.StrikeX, c.StrikeY);
            swingStartedAt = w.Clock.SimTime;
            SwingsExecuted++;
            hasReturnSpot = true;
            returnNx = Motor.Nx;
            returnNy = Motor.Ny;
        }

        private void AfterImpact(GameWorld w)
        {
            // If this strike took the ground under the miner, that fall lands as it always did (wall holds included).
            ownStrikeFall = true;
            // The historical campaign alone settles a final strike on site.
            if(w.StageRules && !w.ContinuousMining && (Backpack.IsFull || !HasStaminaForStrike)) w.SettleFieldBag();
            // A repeat requested before impact may no longer be affordable.
            // Never keep a stale dig through an automatic sale or a fall.
            if (w.StageRules && !CanStartMining)
                for (int i=Queue.Count-1; i>=0; --i)
                    if (Queue[i].Aimed) Queue.RemoveAt(i);
            if (w.StageRules || !AutoReturnUnlocked || !AutoReturnEnabled)
            { return; }
            bool spent = w.StageRules && !HasStaminaForStrike;
            bool full = w.StageRules ? Backpack.IsFull :
                Backpack.FreeGrams < w.Defs.Materials.LightestMassGrams || (LastStrike != null && LastStrike.CapacityBlocked > 0);
            if (!full && !(spent && !Backpack.IsEmpty))
            { return; }
            PlayerCommand sell = new PlayerCommand();
            sell.Serial = ++serial;
            sell.Type = PlayerCommandType.Sell;
            sell.FacilityId = -1;
            sell.Automatic = true;
            Queue.Insert(0, sell);
            if (hasReturnSpot && !spent)
            {
                PlayerCommand back = new PlayerCommand();
                back.Serial = ++serial;
                back.Type = PlayerCommandType.MoveToNode;
                back.NodeX = returnNx;
                back.NodeY = returnNy;
                back.Automatic = true;
                Queue.Insert(1, back);
            }
        }

        private void FinishSell(GameWorld w)
        {
            PlayerCommand c = Current;
            Facility f = c != null ? w.Facilities.Get(c.FacilityId) : null;
            if (w.ContinuousMining)
            {
                if (c == null || !c.Delivery || c.Type != PlayerCommandType.Sell) return;
                if (w.SellBackpack(this, f).CellsSold == 0)
                {
                    Fail(w, c, "fail.unreachable");
                    return;
                }
                c.Phase = CommandPhase.Done;
                Current = null;
                if (c.NodeX == Motor.Nx && c.NodeY == Motor.Ny)
                    w.ReportDeliveryEnd();
                else if (w.Nav.IsValidNode(c.NodeX, c.NodeY))
                {
                    var point = w.Nav.FootOf(c.NodeX, c.NodeY);
                    Queue.Insert(0, new PlayerCommand {
                        Serial = ++serial, Type = PlayerCommandType.MoveToNode,
                        NodeX = c.NodeX, NodeY = c.NodeY, WorldX = point.x, WorldY = point.y,
                        Automatic = true, Delivery = true, Traverse = true
                    });
                }
                return;
            }
            w.SellBackpack(this, f);
            if (c != null)
            {
                c.Phase = CommandPhase.Done;
            }
            Current = null;
        }
    }

    /// <summary>
    /// Flood from the player's position that keeps the reachable standing spot whose reach origin is nearest to a point,
    /// if that is closer than where the player stands now. Bounded: it looks around, not across the whole mine.
    /// </summary>
    public sealed class ApproachEvaluator : INodeEvaluator
    {
        public const int MaxEvaluations = 4000;
        private const float MaxTravelSeconds = 30f;
        private const double MinGain = 0.05;
        private GameWorld w;
        private double tx;
        private double ty;
        private double startDist;
        private double best;
        private int bestNx;
        private int bestNy;
        private int evaluations;
        private bool satisfied;

        public void Reset(GameWorld world, double targetX, double targetY, int startNx, int startNy)
        {
            w = world;
            tx = targetX;
            ty = targetY;
            startDist = Distance(startNx, startNy);
            best = startDist;
            bestNx = startNx;
            bestNy = startNy;
            evaluations = 0;
            satisfied = false;
        }

        private double Distance(int nx, int ny)
        {
            WorldPoint f = w.Nav.FootOf(nx, ny);
            double dx = tx - f.x;
            double dy = ty - (f.y + w.Defs.Balance.reachOriginHeight);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public void Evaluate(int nx, int ny, float travelSeconds)
        {
            evaluations++;
            if (evaluations >= MaxEvaluations || travelSeconds > MaxTravelSeconds)
            {
                satisfied = true;
            }
            double d = Distance(nx, ny);
            if (d < best)
            {
                best = d;
                bestNx = nx;
                bestNy = ny;
            }
        }

        public bool Satisfied
        {
            get { return satisfied; }
        }

        public bool HasResult
        {
            get { return best < startDist - MinGain; }
        }

        public void GetResult(out int nx, out int ny)
        {
            nx = bestNx;
            ny = bestNy;
        }
    }

    /// <summary>
    /// Target choice of the player's dig command: the square of ground around the clicked point (half-size
    /// BalanceData.playerDigRadiusMeters), exposed cells the tool can break, nearest to the click first. Like the single
    /// right-click strike, the player may dig under facilities (only workers keep away from them).
    /// </summary>
    public static class DigTargeting
    {
        public struct Candidate
        {
            public long X;
            public long Y;
            public int D2;
        }

        /// <summary>Line-of-sight tests per cycle when looking for a cell in reach from where the player stands.</summary>
        private const int MaxReachTests = 256;
        private static bool[] solid = new bool[0];
        private static readonly Comparison<Candidate> ByDistance = (a, b) => a.D2 != b.D2 ? a.D2.CompareTo(b.D2) : (a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));

        public static int HalfCells(GameWorld w)
        {
            return Math.Max(1, (int)Math.Round(w.Defs.Balance.playerDigRadiusMeters / WorldConstants.CellSize));
        }

        /// <summary>
        /// Exposed cells within half cells of (cx, cy) that this power can break, sorted by distance
        /// to (cx, cy). anySolid / anyTooHard tell an empty result apart: nothing there, nothing exposed, or only too hard.
        /// Reads every cell of the square (plus a one-cell border) once.
        /// </summary>
        public static void Scan(GameWorld w, long cx, long cy, int half, int power, List<Candidate> result, out bool anySolid, out bool anyTooHard)
        {
            result.Clear();
            anySolid = false;
            anyTooHard = false;
            int side = half * 2 + 3;
            if (solid.Length < side * side)
            {
                solid = new bool[side * side];
            }
            TerrainStore t = w.Terrain;
            long x0 = cx - half - 1;
            long y0 = cy - half - 1;
            for (int j = 0; j < side; j++)
            {
                int row = j * side;
                for (int i = 0; i < side; i++)
                {
                    solid[row + i] = t.IsSolid(x0 + i, y0 + j);
                }
            }
            for (int j = 1; j < side - 1; j++)
            {
                int row = j * side;
                for (int i = 1; i < side - 1; i++)
                {
                    if (!solid[row + i])
                    { continue; }
                    anySolid = true;
                    long x = x0 + i;
                    long y = y0 + j;
                    if (w.Mining.IsProtected(x, y))
                    {
                        // A facility foundation counts like rock this tool cannot break, exposed or not: the character
                        // must not tunnel toward ground it can never dig.
                        anyTooHard = true;
                        continue;
                    }
                    if (solid[row + i - 1] && solid[row + i + 1] && solid[row + i - side] && solid[row + i + side])
                    { continue; }
                    MaterialDef def = w.Defs.Materials.Get(t.GetMaterial(x, y));
                    if (def == null)
                    { continue; }
                    if (def.Hardness > power)
                    {
                        anyTooHard = true;
                        continue;
                    }
                    int dx = (int)(x - cx);
                    int dy = (int)(y - cy);
                    Candidate c;
                    c.X = x;
                    c.Y = y;
                    c.D2 = dx * dx + dy * dy;
                    result.Add(c);
                }
            }
            result.Sort(ByDistance);
        }

        /// <summary>True if the square around the point holds a cell a dig command could strike.</summary>
        public static bool HasTarget(GameWorld w, long cx, long cy, int power, List<Candidate> scratch)
        {
            bool anySolid;
            bool anyTooHard;
            Scan(w, cx, cy, HalfCells(w), power, scratch, out anySolid, out anyTooHard);
            return scratch.Count > 0;
        }

        /// <summary>Body positions ahead (nav steps toward the target) whose space is looked at for something to strike.</summary>
        private const int CorridorSteps = 10;

        /// <summary>
        /// Digging a way through: from stand node (nx, ny), looks at where the body would be 1, 2, ... nav steps along the
        /// straight line to the target (the click at mid-body height) and returns the nearest strikeable cell of the first
        /// such body-sized box that holds one. Clearing those boxes one after another opens a passage exactly as large as
        /// the body. scratch is overwritten.
        /// </summary>
        public static bool CorridorStrike(GameWorld w, int nx, int ny, int power, double targetX, double targetY, List<Candidate> scratch, out long sx, out long sy)
        {
            sx = 0;
            sy = 0;
            WorldPoint foot = w.Nav.FootOf(nx, ny);
            double bodyH = w.Nav.H * WorldConstants.NavCellMeters;
            int tnx = NavGrid.NavOfMeters(targetX) - w.Nav.W / 2;
            int tny = NavGrid.NavOfMeters(targetY - bodyH * 0.5);
            int dx = tnx - nx;
            int dy = tny - ny;
            int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
            if (steps == 0)
            { return false; }
            int cell = WorldConstants.NavCellSize;
            long ox = DMath.CellOfMeters(foot.x);
            long oy = DMath.CellOfMeters(foot.y + w.Defs.Balance.reachOriginHeight);
            TerrainStore t = w.Terrain;
            for (int k = 1; k <= Math.Min(steps, CorridorSteps); k++)
            {
                int bx = nx + (int)Math.Round(dx * (double)k / steps);
                int by = ny + (int)Math.Round(dy * (double)k / steps);
                long x0 = (long)bx * cell;
                long y0 = (long)by * cell;
                int bw = w.Nav.W * cell;
                int bh = w.Nav.H * cell;
                scratch.Clear();
                for (int j = 0; j < bh; j++)
                {
                    long y = y0 + j;
                    for (int i = 0; i < bw; i++)
                    {
                        long x = x0 + i;
                        if (!t.IsSolid(x, y))
                        { continue; }
                        if (t.IsSolid(x - 1, y) && t.IsSolid(x + 1, y) && t.IsSolid(x, y - 1) && t.IsSolid(x, y + 1))
                        { continue; }
                        Candidate c;
                        c.X = x;
                        c.Y = y;
                        int ddx = (int)(x - ox);
                        int ddy = (int)(y - oy);
                        c.D2 = ddx * ddx + ddy * ddy;
                        scratch.Add(c);
                    }
                }
                if (scratch.Count == 0)
                { continue; }
                scratch.Sort(ByDistance);
                if (FirstStrikeable(w, foot.x, foot.y, power, scratch, out sx, out sy))
                { return true; }
            }
            return false;
        }

        /// <summary>True if the dig square around a clicked cell holds facility foundation ground.</summary>
        public static bool AnyProtected(GameWorld w, long cx, long cy)
        {
            int half = HalfCells(w);
            return w.Mining.TouchesProtected(cx - half, cy - half, cx + half, cy + half);
        }

        /// <summary>True if this power breaks the cell (a swing lands on the first solid cell of the aim line, whatever it is).</summary>
        public static bool Breakable(GameWorld w, long x, long y, int power)
        {
            MaterialDef def = w.Defs.Materials.Get(w.Terrain.GetMaterial(x, y));
            return def != null && def.Hardness <= power && !w.Mining.IsProtected(x, y);
        }

        /// <summary>
        /// The first candidate (nearest to the click) within reach and line of sight of a foot position whose aim line does not
        /// end on a harder cell just in front of it (that swing would remove nothing, again and again).
        /// </summary>
        public static bool FirstStrikeable(GameWorld w, double footX, double footY, int power, List<Candidate> sorted, out long sx, out long sy)
        {
            sx = 0;
            sy = 0;
            double ox = footX;
            double oy = footY + w.Defs.Balance.reachOriginHeight;
            double reach = w.Defs.Balance.reachMeters + 0.015;
            int tests = 0;
            for (int i = 0; i < sorted.Count && tests < MaxReachTests; i++)
            {
                Candidate c = sorted[i];
                double dx = (c.X + 0.5) * WorldConstants.CellSize - ox;
                double dy = (c.Y + 0.5) * WorldConstants.CellSize - oy;
                if (dx * dx + dy * dy > reach * reach)
                { continue; }
                tests++;
                long hx;
                long hy;
                if (MiningTargeting.CanStrikeFrom(w, footX, footY, c.X, c.Y, out hx, out hy) && Breakable(w, hx, hy, power))
                {
                    sx = c.X;
                    sy = c.Y;
                    return true;
                }
            }
            return false;
        }
    }
}
