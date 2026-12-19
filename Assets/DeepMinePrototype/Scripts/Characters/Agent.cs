using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum AnimState
    {
        Idle = 0,
        Walk = 1,
        Climb = 2,
        Fall = 3,
        Ride = 4,
        Mine = 5,
        Unload = 6,
        Build = 7,
        /// <summary>On a ladder fixed to the back wall, with no ground under the boots.</summary>
        Ladder = 8,
        /// <summary>Throwing a stick of dynamite: no tool in the hand.</summary>
        Throw = 9
    }

    public enum MotorMode
    {
        Idle,
        Moving,
        Falling,
        /// <summary>In a jump (JumpPhysics flight).</summary>
        Jumping
    }

    /// <summary>What one Space press came to. The HUD picks its wordless cue from this (WP7f).</summary>
    public enum JumpTry : byte
    {
        Started,
        Crouch,
        Airborne,
        NotGrounded,
        NoFit,
        NoHeadroom
    }

    /// <summary>
    /// Movement state for one agent. Pure data + logic, no MonoBehaviour. Follows a path of nav nodes at real-second
    /// speeds and falls without damage when support disappears.
    /// My miner is also driven directly (A/D, Space): UpdateDirect, design Logs/Overhaul_v5/design/wp4a_input_motor.md.
    /// </summary>
    public sealed class AgentMotor
    {
        public double X;
        public double Y;
        /// <summary>Transient marker for a placement between render frames, including recalls and rescues.</summary>
        public int PlacementSerial { get; private set; }
        /// <summary>Where the body was before the sim step that is being drawn (NaN: none yet). For drawing only (RenderView.RootOf).</summary>
        public double DrawFromX = double.NaN;
        public double DrawFromY = double.NaN;
        public int Nx;
        public int Ny;
        public MotorMode Mode = MotorMode.Idle;
        public readonly List<PathStep> Path = new List<PathStep>();
        public int Index;
        public bool Arrived;
        public bool Broken;
        public bool Isolated;
        public float FallVy;
        public int Facing = 1;
        public StepKind CurrentKind;
        public bool MovedThisFrame;
        public float CurrentSpeed;
        public double DistanceTravelled;

        // Jump state. None of it is saved: a load stands on the take-off node with no hop debt.
        public JumpState Jump;
        public double TakeoffAt;
        /// <summary>Landing anchor of the hop rule (ledger D11 a'): written at landings and when the game moves the agent.</summary>
        public double LandAt;
        public double LandX;
        public double LandDebt;
        public int Takeoffs;
        public int Landings;
        public int EmbeddedCount;

        // Direct control, my miner only. Workers never read or write these.
        public int DriveDir;
        /// <summary>The Space press already answered by a take-off or a crouch; the same press never starts a second jump.</summary>
        public int ConsumedJumpSerial;
        /// <summary>Sim time at which a crouch at an edge ends with a full jump, or -1.</summary>
        public double CrouchUntil = -1.0;
        public JumpTry LastJumpTry;
        public double LastJumpTryAt;
        /// <summary>Goes up when a press gets a new answer; the HUD and the input probe compare numbers only.</summary>
        public int LastJumpTrySerial;
        /// <summary>Sim time support under the feet last was at least 5 cm (the coyote window starts here).</summary>
        public double LastGroundedAt = double.NegativeInfinity;
        /// <summary>Set by the owner each tick: an unplanned fall now is my miner's own doing (no order running), so it lands on floors only.</summary>
        public bool DirectContext;

        /// <summary>Until this sim time routes are asked for without jumps (a planned jump failed twice at one edge, WP5).</summary>
        public double NoJumpUntil = double.NegativeInfinity;
        /// <summary>Planned jumps refused or landed off the plan (for tests and the soak log).</summary>
        public int PlannedJumpFails;
        private const double HalfCell = WorldConstants.NavCellMeters * 0.5;
        private bool plannedFall;
        // Route jump (WP5): in flight for a Jump step / walking from the landing to the step's node / waiting at the take-off since.
        private bool plannedJump;
        private bool jumpWalkIn;
        private double jumpWaitFrom = -1.0;
        private int jumpFailNx;
        private int jumpFailNy;
        private double jumpFailAt = double.NegativeInfinity;
        private int plannedLandY;
        private bool direct;
        private int wishSerial;
        private int notedSerial = -1;
        private JumpTry notedTry;
        private int crouchDir;
        private bool driving;
        private bool segActive;
        private StepKind segKind;
        private int segFromNx;
        private int segFromNy;
        private int segToNx;
        private int segToNy;
        private float pushTime;
        private int pushDir;
        private bool floorOnlyFall;
        private bool walkedOff;
        private int groundedNx;
        private int groundedNy;
        private int edgeDir;

        public bool HasPath
        {
            get
            {
                if (Mode == MotorMode.Moving)
                {
                    // A/D walking is not a route: followers and callers see "no path".
                    return !driving;
                }
                return (Mode == MotorMode.Falling && plannedFall) || (Mode == MotorMode.Jumping && plannedJump);
            }
        }

        /// <summary>Standing at the take-off node of a route jump until the hop rule allows a full jump (the view may show a brace).</summary>
        public bool JumpWaiting
        {
            get { return jumpWaitFrom >= 0.0 && Mode == MotorMode.Moving; }
        }

        /// <summary>In the air on a jump the route planned (not a Space press).</summary>
        public bool PlannedJumpActive
        {
            get { return Mode == MotorMode.Jumping && plannedJump; }
        }

        public bool Airborne
        {
            get { return Mode == MotorMode.Falling || Mode == MotorMode.Jumping; }
        }

        /// <summary>Walking under A/D (also the last stretch of a step after the key came up).</summary>
        public bool DriveActive
        {
            get { return driving; }
        }

        /// <summary>A step of a paused route (or a driven step) is kept: the body is between its two nodes.</summary>
        public bool HasSegment
        {
            get { return segActive; }
        }

        public bool Crouching
        {
            get { return CrouchUntil >= 0.0; }
        }

        /// <summary>On the ground and not finishing a climb step: orders may be decided from here.</summary>
        public bool Settled
        {
            get { return !Airborne && !(segActive && segKind == StepKind.Climb); }
        }

        public bool JumpWishPending
        {
            get { return wishSerial != 0 && wishSerial != ConsumedJumpSerial; }
        }

        /// <summary>Marks this motor as my miner's: A/D and Space rules apply.</summary>
        public void EnableDirectControl()
        {
            direct = true;
        }

        /// <summary>Once per frame, before the sub-steps: dir -1/0/+1, jumpSerial = the buffered Space press (0 = none).</summary>
        public void SetDirectInput(int dir, int jumpSerial)
        {
            DriveDir = dir > 0 ? 1 : (dir < 0 ? -1 : 0);
            wishSerial = jumpSerial;
        }

        /// <summary>Up / down keys (stage rules): +1 climbs, -1 climbs down, wherever the frame holds.</summary>
        public int DriveY;
        /// <summary>Stage rules, my miner: with no ground under the boots and no key held, it lets itself down the frame.</summary>
        public bool Sinks;
        internal bool HoldingFrame;

        /// <summary>It is about to let itself down (or is on its way): no swing starts until it stands.</summary>
        public bool SinkPending(NavGrid nav)
        {
            if (HoldingFrame) return false;
            // StopOnSegment retains a diagonal step to allow a manual reversal.
            // A stationary foot on that step has no downward movement scheduled.
            if (segActive) return Sinks && (segKind == StepKind.Climb || driving || Mode != MotorMode.Idle);
            return Sinks && HoldsOn(nav.Flags(Nx, Ny - 1));
        }

        /// <summary>Escape or a new order: the crouch ends without a jump and the buffered press is spent.</summary>
        public void CancelJumpIntent()
        {
            CrouchUntil = -1.0;
            ConsumedJumpSerial = wishSerial;
        }

        public void PlaceAt(NavGrid nav, int nx, int ny)
        {
            WorldPoint p = nav.FootOf(nx, ny);
            PlacementSerial++;
            HoldingFrame = false;
            if (Mode == MotorMode.Jumping)
            {
                // Moved in mid-air: the part of the jump already flown is settled now, so "jump, get moved" never clears hop debt.
                double tau = Jump.T;
                LandDebt = Math.Max(0.0, Jump.P.DebtAtTakeoff + JumpPhysics.ExcessSeconds(X - Jump.StartX, tau, Jump.P.WalkEff));
                LandAt = TakeoffAt + tau;
                LandX = p.x;
            }
            else
            {
                // The anchor moves along: the distance of the move itself is not counted as travel.
                LandX += p.x - X;
            }
            Nx = nx;
            Ny = ny;
            X = p.x;
            Y = p.y;
            Mode = MotorMode.Idle;
            Path.Clear();
            Index = 0;
            FallVy = 0f;
            ClearDirectState();
            ClearRouteJump();
            CrouchUntil = -1.0;
            ConsumedJumpSerial = wishSerial;
            LastGroundedAt = double.NegativeInfinity;
        }

        private void ClearRouteJump()
        {
            plannedJump = false;
            jumpWalkIn = false;
            jumpWaitFrom = -1.0;
        }

        private void ClearDirectState()
        {
            driving = false;
            segActive = false;
            pushTime = 0f;
            pushDir = 0;
            floorOnlyFall = false;
            walkedOff = false;
        }

        /// <summary>
        /// Re-anchors the hop rule at this instant (same debt, measured from here): for callers that know the time and
        /// move the agent themselves (air drop, WP7c).
        /// </summary>
        public void RebaseHop(double now, double walkEff)
        {
            LandDebt = HopDebtAt(now, X, walkEff);
            LandAt = now;
            LandX = X;
        }

        /// <summary>Hop debt at time t and foot x: standing pays it back 4.33 times faster than walking on (ledger D11).</summary>
        public double HopDebtAt(double t, double x, double walkEff)
        {
            if (!(walkEff > 0.0) || !(LandDebt > 0.0))
            { return 0.0; }
            double paid = (JumpPhysics.HopSpeedCap * walkEff * (t - LandAt) - Math.Abs(x - LandX)) / ((JumpPhysics.HopSpeedCap - 1.0) * walkEff);
            double d = LandDebt - paid;
            return d > 0.0 ? d : 0.0;
        }

        /// <summary>
        /// Put somewhere else by the game (return to camp): as PlaceAt, and nothing of the old trip survives - no arrival
        /// or broken-path flag for a command that no longer exists.
        /// </summary>
        public void Teleport(NavGrid nav, int nx, int ny)
        {
            PlaceAt(nav, nx, ny);
            plannedFall = false;
            Arrived = false;
            Broken = false;
        }

        /// <summary>Measurement: a walk broke with this many steps not yet walked.</summary>
        private void NoteBreak()
        {
            JobSearchStats.Diag[11]++;
            JobSearchStats.Diag[12] += Math.Max(0, Path.Count - Index);
            Lost.Clear();
            for (int i = Index; i < Path.Count; i++)
            {
                Lost.Add(Path[i]);
            }
        }

        /// <summary>
        /// The steps of the last broken walk that were not walked yet. The owner hands them to its next route request
        /// (PathQuery.Join): a short way back onto them replaces a whole new search when they still stand.
        /// </summary>
        public readonly List<PathStep> Lost = new List<PathStep>();

        /// <summary>The node under the feet holds the agent (a standing or holding place).</summary>
        public bool OnSupportedNode(GameWorld w)
        {
            return HoldsOn(w.Nav.Flags(Nx, Ny));
        }

        public void SetPath(GameWorld w, Agent self, List<PathStep> steps)
        {
            Path.Clear();
            Path.AddRange(steps);
            Index = 0;
            Arrived = false;
            Broken = false;
            // A new route replaces the one that planned the jump in flight: the landing is judged as "handed over in mid-air".
            ClearRouteJump();
            if (Airborne)
            {
                // Kept for the landing.
                return;
            }
            driving = false;
            segActive = false;
            pushTime = 0f;
            Mode = Path.Count > 0 ? MotorMode.Moving : MotorMode.Idle;
            if (Path.Count == 0)
            {
                Arrived = true;
            }
        }

        /// <summary>Stops as soon as it is safe.</summary>
        public void Stop(GameWorld w, Agent self)
        {
            LeaveWalkIn(w);
            Path.Clear();
            Index = 0;
            ClearRouteJump();
            if (Mode == MotorMode.Moving)
            {
                Mode = MotorMode.Idle;
            }
        }

        /// <summary>Stopped between a jump's landing and the step's node: the node under the feet is the one stood on.</summary>
        private void LeaveWalkIn(GameWorld w)
        {
            if (!jumpWalkIn || Mode != MotorMode.Moving)
            { return; }
            int nx;
            int ny;
            w.Nav.NodeOfFoot(X, Y, out nx, out ny);
            if (ny == Ny && w.Nav.Fits(nx, ny))
            {
                Nx = nx;
            }
        }

        /// <summary>
        /// My miner's stop (A/D or Space over a route, Escape, a new order). As Stop, but a step cut in the middle is kept
        /// so the next key continues or retraces it instead of sliding through a corner: a diagonal step waits for input,
        /// a climb step is finished first. keepPlannedDrop: a walk-off the route planned is left to land.
        /// </summary>
        public void StopOnSegment(GameWorld w, Agent self, bool keepPlannedDrop)
        {
            if (Mode == MotorMode.Moving && !driving && !segActive && Index < Path.Count)
            {
                PathStep st = Path[Index];
                if (st.Kind == StepKind.Fall && keepPlannedDrop)
                { return; }
                WorldPoint from = w.Nav.FootOf(Nx, Ny);
                bool onRow = Math.Abs(Y - from.y) <= 1e-9;
                if (st.Kind == StepKind.Climb || (st.Kind == StepKind.Walk && (st.Ny != Ny || !onRow)))
                {
                    WorldPoint to = w.Nav.FootOf(st.Nx, st.Ny);
                    if (Math.Abs(X - to.x) > 1e-9 || Math.Abs(Y - to.y) > 1e-9)
                    {
                        segActive = true;
                        segKind = st.Kind;
                        segFromNx = Nx;
                        segFromNy = Ny;
                        segToNx = st.Nx;
                        segToNy = st.Ny;
                    }
                }
                else if ((st.Kind == StepKind.Walk || st.Kind == StepKind.Fall) && onRow)
                {
                    // On a level stretch X is free: stand here, on whichever of the two nodes is nearer.
                    WorldPoint to = w.Nav.FootOf(st.Nx, Ny);
                    if (Math.Abs(X - to.x) < Math.Abs(X - from.x) && w.Nav.Fits(st.Nx, Ny))
                    {
                        Nx = st.Nx;
                    }
                }
            }
            else if (Mode == MotorMode.Falling && plannedFall && keepPlannedDrop)
            { return; }
            else if (Mode == MotorMode.Jumping && plannedJump && keepPlannedDrop)
            {
                // A jump the route planned is left to land, as a planned drop is.
                return;
            }
            LeaveWalkIn(w);
            Path.Clear();
            Index = 0;
            ClearRouteJump();
            if (segActive && segKind == StepKind.Climb)
            {
                Mode = MotorMode.Moving;
                driving = true;
                return;
            }
            if (Mode == MotorMode.Moving && !driving)
            {
                Mode = MotorMode.Idle;
            }
        }

        public void Update(GameWorld w, Agent self, float dt)
        {
            MovedThisFrame = false;
            CurrentSpeed = 0f;
            switch (Mode)
            {
                case MotorMode.Idle:
                    CheckSupport(w);
                    break;
                case MotorMode.Moving:
                    FollowPath(w, self, dt);
                    break;
                case MotorMode.Falling:
                    UpdateFall(w, self, dt);
                    break;
                case MotorMode.Jumping:
                    {
                        // What is left of the sub-step after the landing goes on along the route (ledger D-16).
                        float left = UpdateJump(w, dt);
                        if (left > 1e-6f && Mode == MotorMode.Moving)
                        {
                            FollowPath(w, self, left);
                        }
                        break;
                    }
            }
        }

        // ------------------------------------------------------------------ direct control (my miner)

        /// <summary>
        /// My miner's sub-step. A short loop: what is left of the sub-step after a landing, a crouch running out or a wall
        /// push completing goes on into the next move, so landing places and times do not depend on the frame split.
        /// The clock has already advanced: the sub-step is [SimTime - dt, SimTime].
        /// </summary>
        public void UpdateDirect(GameWorld w, Agent self, float dt, bool braceOnFrame = false)
        {
            MovedThisFrame = false;
            CurrentSpeed = 0f;
            double end = w.Clock.SimTime;
            float remaining = dt;
            if (braceOnFrame && segActive && segKind == StepKind.Climb && segToNy < segFromNy &&
                w.Nav.IsValidNode(segFromNx, segFromNy))
            {
                // Retrace the partial down-step without cutting a corner or
                // changing the miner's position outside the movement budget.
                segToNx = segFromNx;
                segToNy = segFromNy;
            }
            int guard = 12;
            while (remaining > 1e-7f && guard-- > 0)
            {
                double t = end - remaining;
                if (Mode == MotorMode.Jumping)
                {
                    if (JumpWishPending)
                    {
                        NoteTry(JumpTry.Airborne, t);
                    }
                    remaining = UpdateJump(w, remaining);
                    continue;
                }
                if (Mode == MotorMode.Falling)
                {
                    if (braceOnFrame && Path.Count == 0)
                    {
                        // The old route was cancelled in flight. Grip a wall
                        // only where the body fits. Otherwise keep falling up
                        // to the first support crossed by the normal sweep.
                        plannedFall = floorOnlyFall = false;
                        if (OnSupportedNode(w))
                        {
                            FallVy = 0f;
                            walkedOff = false;
                            remaining = BeginSegment(w, self, StepKind.Climb, Nx, Ny, remaining);
                            continue;
                        }
                    }
                    if (JumpWishPending)
                    {
                        TryJump(w, self, DriveDir, t);
                        if (Mode != MotorMode.Falling)
                        { continue; }
                    }
                    UpdateFall(w, self, remaining);
                    break;
                }
                if (Mode == MotorMode.Moving && !driving && !segActive)
                {
                    FollowPath(w, self, remaining);
                    break;
                }
                remaining = UpdateGround(w, self, remaining, t, braceOnFrame);
            }
            if (Mode == MotorMode.Idle || Mode == MotorMode.Moving)
            {
                NavJumpProbe probe = new NavJumpProbe(w.Nav);
                if (JumpPhysics.GroundSupport(ref probe, X, Y) + 1e-9 >= JumpPhysics.MinSupportMeters)
                {
                    LastGroundedAt = end;
                    groundedNx = Nx;
                    groundedNy = Ny;
                    walkedOff = false;
                }
            }
        }

        /// <summary>Standing or walking on the ground under A/D. Returns the part of the sub-step still unused.</summary>
        private float UpdateGround(GameWorld w, Agent self, float remaining, double t, bool braceOnFrame)
        {
            NavGrid nav = w.Nav;
            if (segActive && segKind == StepKind.Climb)
            {
                // Halfway up a wall neither walking nor jumping is defined: the step is finished first.
                if (JumpWishPending)
                {
                    NoteTry(JumpTry.NotGrounded, t);
                }
                return MoveSegment(w, self, remaining);
            }
            NavFlags here = nav.Flags(Nx, Ny);
            if ((here & NavFlags.Fit) == 0)
            {
                SnapToValid(w);
                return 0f;
            }
            if ((here & NavFlags.Support) == 0)
            {
                driving = false;
                segActive = false;
                CrouchUntil = -1.0;
                walkedOff = false;
                StartFall(false, 0);
                floorOnlyFall = DirectContext;
                return remaining;
            }
            if (CrouchUntil >= 0.0)
            {
                if (DriveDir != 0 && DriveDir != crouchDir)
                {
                    // The opposite key calls the jump off.
                    CrouchUntil = -1.0;
                }
                else if (t + 1e-7 < CrouchUntil)
                {
                    Mode = MotorMode.Idle;
                    double wait = CrouchUntil - t;
                    if (wait >= remaining)
                    { return 0f; }
                    return remaining - (float)wait;
                }
                else
                {
                    double at = CrouchUntil;
                    CrouchUntil = -1.0;
                    JumpTry r = TryJumpCore(w, self, crouchDir, at, true);
                    NoteTry(r, at);
                    if (r == JumpTry.Started)
                    { return remaining; }
                }
            }
            if (JumpWishPending)
            {
                JumpTry r = TryJump(w, self, DriveDir, t);
                if (r == JumpTry.Started || r == JumpTry.Crouch)
                { return remaining; }
            }
            if (!braceOnFrame && Sinks && DriveY == 0 && !segActive && CrouchUntil < 0.0 && HoldsOn(nav.Flags(Nx, Ny - 1)))
            {
                // Do not let an unattended descent carry the player into
                // exposed melt. A down input and a real fall remain dangerous.
                if (w.StageRules && self.IsPlayer && DriveDir == 0 && w.Magma.HotPassage(X, Y, .45, belowFeet: true))
                {
                    HoldingFrame = true;
                    return 0;
                }
                return BeginSegment(w, self, StepKind.Climb, Nx, Ny - 1, remaining);
            }
            if (DriveY != 0 && !segActive && CrouchUntil < 0.0)
            {
                // Up or down the frame: straight if it holds here, else one step toward the nearest upright that does.
                if (HoldsOn(nav.Flags(Nx, Ny + DriveY)))
                { return BeginSegment(w, self, StepKind.Climb, Nx, Ny + DriveY, remaining); }
                for (int k = 1; k <= 4 && DriveDir == 0; k++)
                {
                    for (int s = 1; s >= -1; s -= 2)
                    {
                        if (!HoldsOn(nav.Flags(Nx + s * k, Ny + DriveY)))
                        { continue; }
                        bool open = true;
                        for (int j = 1; j <= k && open; j++)
                        {
                            open = HoldsOn(nav.Flags(Nx + s * j, Ny));
                        }
                        if (open)
                        {
                            Facing = s;
                            return BeginSegment(w, self, StepKind.Walk, Nx + s, Ny, remaining);
                        }
                    }
                }
            }
            if (segActive)
            {
                if (DriveDir == 0 && !driving)
                {
                    // Stopped in the middle of a diagonal step (Escape): stands there until a key says which way.
                    Mode = MotorMode.Idle;
                    return 0f;
                }
                int segDir = segToNx >= segFromNx ? 1 : -1;
                if (DriveDir != 0 && DriveDir != segDir)
                {
                    // The other key walks the same step back.
                    int sx = segFromNx;
                    int sy = segFromNy;
                    segFromNx = segToNx;
                    segFromNy = segToNy;
                    segToNx = sx;
                    segToNy = sy;
                }
                return MoveSegment(w, self, remaining);
            }
            if (DriveDir == 0)
            {
                return Settle(w, self, remaining);
            }
            Facing = DriveDir;
            return DriveOnRow(w, self, DriveDir, remaining, t);
        }

        private float MoveSegment(GameWorld w, Agent self, float remaining)
        {
            WorldPoint target = w.Nav.FootOf(segToNx, segToNy);
            float speed = NavEdges.Speed(w.Nav, segKind, Nx, Ny, segToNx, segToNy, self.EffectiveWalk * w.ColonyTravelFactor(self), self.EffectiveClimb * w.ColonyTravelFactor(self));
            CurrentKind = segKind;
            Mode = MotorMode.Moving;
            driving = true;
            float rem = remaining;
            if (!MoveToward(target.x, target.y, speed, ref rem))
            { return 0f; }
            Nx = segToNx;
            Ny = segToNy;
            segActive = false;
            NavFlags f = w.Nav.Flags(Nx, Ny);
            if ((f & NavFlags.Fit) == 0)
            {
                SnapToValid(w);
                return 0f;
            }
            if ((f & NavFlags.Support) == 0)
            {
                driving = false;
                walkedOff = false;
                StartFall(false, 0);
                floorOnlyFall = true;
            }
            return rem;
        }

        private float BeginSegment(GameWorld w, Agent self, StepKind kind, int tx, int ty, float remaining)
        {
            segActive = true;
            segKind = kind;
            segFromNx = Nx;
            segFromNy = Ny;
            segToNx = tx;
            segToNy = ty;
            pushTime = 0f;
            return MoveSegment(w, self, remaining);
        }

        /// <summary>The key came up on a level stretch: stand where the feet are, but never left hanging over an edge.</summary>
        private float Settle(GameWorld w, Agent self, float remaining)
        {
            NavGrid nav = w.Nav;
            pushTime = 0f;
            pushDir = 0;
            WorldPoint c = nav.FootOf(Nx, Ny);
            double off = X - c.x;
            if (Math.Abs(off) > HalfCell + 1e-9)
            {
                int side = off > 0.0 ? 1 : -1;
                NavFlags f = nav.Flags(Nx + side, Ny);
                bool floorHere = (nav.Flags(Nx, Ny) & NavFlags.Floor) != 0;
                if ((f & NavFlags.Fit) != 0 && ((f & NavFlags.Floor) != 0 || !floorHere))
                {
                    Nx += side;
                }
                else
                {
                    // Let go within the last 5 cm of an edge: step back onto it rather than walk off. The miner keeps looking the same way.
                    int facing = Facing;
                    float rem = remaining;
                    Mode = MotorMode.Moving;
                    driving = true;
                    CurrentKind = StepKind.Walk;
                    bool done = MoveToward(c.x + side * HalfCell, Y, self.EffectiveWalk * w.ColonyTravelFactor(self), ref rem);
                    Facing = facing;
                    if (!done)
                    { return 0f; }
                }
            }
            Mode = MotorMode.Idle;
            driving = false;
            return 0f;
        }

        private float DriveOnRow(GameWorld w, Agent self, int d, float remaining, double t)
        {
            NavGrid nav = w.Nav;
            WorldPoint c = nav.FootOf(Nx, Ny);
            double off = X - c.x;
            if (Math.Abs(off) > HalfCell + 1e-9)
            {
                int side = off > 0.0 ? 1 : -1;
                NavFlags fn = nav.Flags(Nx + side, Ny);
                if ((fn & NavFlags.Fit) != 0 && (fn & NavFlags.Floor) != 0)
                {
                    Nx += side;
                    c = nav.FootOf(Nx, Ny);
                    off = X - c.x;
                }
            }
            if (off * d < -1e-9)
            {
                // Short of the node centre: walk up to it, the next move is chosen from there.
                Mode = MotorMode.Moving;
                driving = true;
                CurrentKind = StepKind.Walk;
                float rem = remaining;
                if (!MoveToward(c.x, Y, self.EffectiveWalk * w.ColonyTravelFactor(self), ref rem))
                { return 0f; }
                return rem;
            }
            bool floorHere = (nav.Flags(Nx, Ny) & NavFlags.Floor) != 0;
            if (off * d > 1e-9)
            {
                // Between this node and the next one on the row: go on if it is still open.
                NavFlags fa = nav.Flags(Nx + d, Ny);
                if ((fa & NavFlags.Fit) == 0)
                {
                    Mode = MotorMode.Idle;
                    driving = false;
                    return 0f;
                }
                return FlatAdvance(w, self, d, (fa & NavFlags.Floor) != 0, floorHere, c.x, remaining, t);
            }
            return DriveFromNode(w, self, d, floorHere, c.x, remaining, t);
        }

        private static bool StandsOn(NavFlags f)
        {
            return (f & NavFlags.Fit) != 0 && (f & NavFlags.Floor) != 0;
        }

        private static bool HoldsOn(NavFlags f)
        {
            return (f & NavFlags.Fit) != 0 && (f & NavFlags.Support) != 0;
        }

        /// <summary>
        /// At a node centre, the first move that works in direction d. On a floor it is the Walk edges of NavEdges.Ground plus
        /// 0.2-0.3 m steps down and walking off an edge; a wall is climbed only after it has been pushed for a moment.
        /// </summary>
        private float DriveFromNode(GameWorld w, Agent self, int d, bool floorHere, double cx, float remaining, double t)
        {
            NavGrid nav = w.Nav;
            int x = Nx;
            int y = Ny;
            NavFlags f = nav.Flags(x + d, y);
            bool fitSide = (f & NavFlags.Fit) != 0;
            if (!floorHere)
            {
                // Holding on to a wall: the climb edges toward d, or let go.
                if (HoldsOn(nav.Flags(x + d, y + 1)) && (fitSide || nav.Fits(x, y + 1)))
                { return BeginSegment(w, self, StepKind.Climb, x + d, y + 1, remaining); }
                if (fitSide && (f & NavFlags.Support) != 0)
                { return BeginSegment(w, self, StepKind.Climb, x + d, y, remaining); }
                if (!fitSide)
                {
                    if (HoldsOn(nav.Flags(x, y + 1)))
                    { return BeginSegment(w, self, StepKind.Climb, x, y + 1, remaining); }
                    Mode = MotorMode.Idle;
                    driving = false;
                    return 0f;
                }
                return FlatAdvance(w, self, d, false, false, cx, remaining, t);
            }
            if (fitSide && (f & NavFlags.Floor) != 0)
            { return FlatAdvance(w, self, d, true, true, cx, remaining, t); }
            if (StandsOn(nav.Flags(x + d, y + 1)) && (fitSide || nav.Fits(x, y + 1)))
            { return BeginSegment(w, self, StepKind.Walk, x + d, y + 1, remaining); }
            for (int k = 2; k <= 3; k++)
            {
                if (!nav.Fits(x, y + k - 1) || !nav.Fits(x, y + k))
                { break; }
                if (StandsOn(nav.Flags(x + d, y + k)))
                { return BeginSegment(w, self, StepKind.Walk, x + d, y + k, remaining); }
            }
            if (StandsOn(nav.Flags(x + d, y - 1)) && (fitSide || nav.Fits(x, y - 1)))
            { return BeginSegment(w, self, StepKind.Walk, x + d, y - 1, remaining); }
            if (fitSide)
            {
                for (int k = 2; k <= 3; k++)
                {
                    if (!nav.Fits(x + d, y - k + 1))
                    { break; }
                    NavFlags fk = nav.Flags(x + d, y - k);
                    if ((fk & NavFlags.Fit) == 0)
                    { break; }
                    if ((fk & NavFlags.Floor) != 0)
                    {
                        // A 0.2-0.3 m step down is walked, like the step up (no hanging on every stair).
                        return BeginSegment(w, self, StepKind.Walk, x + d, y - k, remaining);
                    }
                }
                return FlatAdvance(w, self, d, false, true, cx, remaining, t);
            }
            return PushWall(w, self, d, remaining);
        }

        private float FlatAdvance(GameWorld w, Agent self, int d, bool floorAhead, bool floorHere, double cx, float remaining, double t)
        {
            WorldPoint target = w.Nav.FootOf(Nx + d, Ny);
            pushTime = 0f;
            Mode = MotorMode.Moving;
            driving = true;
            CurrentKind = StepKind.Walk;
            float speed = self.EffectiveWalk * w.ColonyTravelFactor(self);
            if (!floorAhead && floorHere && speed > 0f)
            {
                double toEdge = (cx + d * HalfCell - X) * d;
                if (toEdge >= 0.0 && toEdge <= (double)speed * remaining)
                {
                    // Support drops under 5 cm at this instant: the coyote window opens here, whatever the frame split.
                    LastGroundedAt = t + toEdge / speed;
                    groundedNx = Nx;
                    groundedNy = Ny;
                    walkedOff = true;
                    edgeDir = d;
                }
            }
            float rem = remaining;
            if (!MoveToward(target.x, Y, speed, ref rem))
            { return 0f; }
            Nx += d;
            if (!floorAhead)
            {
                driving = false;
                StartFall(false, 0);
                floorOnlyFall = true;
            }
            return rem;
        }

        private float PushWall(GameWorld w, Agent self, int d, float remaining)
        {
            NavGrid nav = w.Nav;
            if (pushDir != d)
            {
                pushDir = d;
                pushTime = 0f;
            }
            Mode = MotorMode.Idle;
            driving = false;
            float hold = w.Defs.Balance.wallClimbHoldSeconds;
            if (pushTime + remaining < hold)
            {
                pushTime += remaining;
                return 0f;
            }
            float rem = remaining - Math.Max(0f, hold - pushTime);
            if (HoldsOn(nav.Flags(Nx + d, Ny + 1)) && nav.Fits(Nx, Ny + 1))
            { return BeginSegment(w, self, StepKind.Climb, Nx + d, Ny + 1, rem); }
            if (HoldsOn(nav.Flags(Nx, Ny + 1)))
            { return BeginSegment(w, self, StepKind.Climb, Nx, Ny + 1, rem); }
            pushTime = hold;
            return 0f;
        }

        // ------------------------------------------------------------------ jump

        /// <summary>One Space press (or a planned take-off): starts the jump, starts a crouch, or says why not. Nothing changes on a refusal.</summary>
        public JumpTry TryJump(GameWorld w, Agent self, int dir, double now)
        {
            JumpTry r = TryJumpCore(w, self, dir, now, false);
            NoteTry(r, now);
            return r;
        }

        private void NoteTry(JumpTry r, double now)
        {
            LastJumpTry = r;
            LastJumpTryAt = now;
            if (wishSerial != notedSerial || r != notedTry)
            {
                notedSerial = wishSerial;
                notedTry = r;
                LastJumpTrySerial++;
            }
        }

        private JumpTry TryJumpCore(GameWorld w, Agent self, int dir, double now, bool afterCrouch)
        {
            if (Mode == MotorMode.Jumping)
            { return JumpTry.Airborne; }
            if (Math.Abs(now - LandAt) < 1e-6)
            {
                // Taking off in the frame of the landing: the sub-step clock is a float, the landing time is exact. Without
                // this the second of two chained full jumps would turn into a hop on a rounding error.
                now = LandAt;
            }
            BalanceData b = w.Defs.Balance;
            NavGrid nav = w.Nav;
            NavJumpProbe probe = new NavJumpProbe(nav);
            bool inWindow = direct && now - LastGroundedAt <= b.playerCoyoteSeconds + 1e-9;
            double jx = X;
            double jy = Y;
            int jnx = Nx;
            int jny = Ny;
            bool coyote = false;
            if (Mode == MotorMode.Falling)
            {
                if (!inWindow)
                { return JumpTry.Airborne; }
                // Coyote: from where the feet are now, at the height of the ground just left. No step back.
                coyote = true;
                jny = groundedNy;
                jy = groundedNy * WorldConstants.NavCellMeters;
            }
            else
            {
                if (segActive)
                {
                    if (segKind == StepKind.Climb)
                    { return JumpTry.NotGrounded; }
                    // On a diagonal step the box overlaps the step corner: take off from the nearer end, both are floor nodes.
                    WorldPoint a = nav.FootOf(segFromNx, segFromNy);
                    WorldPoint c = nav.FootOf(segToNx, segToNy);
                    double da = (X - a.x) * (X - a.x) + (Y - a.y) * (Y - a.y);
                    double dc = (X - c.x) * (X - c.x) + (Y - c.y) * (Y - c.y);
                    bool toEnd = dc < da;
                    jnx = toEnd ? segToNx : segFromNx;
                    jny = toEnd ? segToNy : segFromNy;
                    jx = toEnd ? c.x : a.x;
                    jy = toEnd ? c.y : a.y;
                }
                if (JumpPhysics.GroundSupport(ref probe, jx, jy) + 1e-9 < JumpPhysics.MinSupportMeters)
                {
                    if (!inWindow || segActive)
                    { return JumpTry.NotGrounded; }
                    coyote = true;
                }
            }
            int rows = JumpPhysics.Headroom(ref probe, jx, jy, 5);
            if (rows < 0)
            { return JumpTry.NoFit; }
            if (rows == 0)
            { return JumpTry.NoHeadroom; }
            JumpConfig cfg = b.JumpCfg;
            double mul = self.LoadMul;
            double walkEff = mul * self.WalkSpeed;
            double debt = HopDebtAt(now, jx, walkEff);
            // Recovery on the ground uses actual travel. Keep take-off physics on the original jump curve.
            float jumpBase = self.WalkSpeed / w.MovementSpeedFactor;
            JumpParams p = JumpPhysics.MakeForDebt(jumpBase, mul, dir, debt, in cfg);
            double room = rows * WorldConstants.NavCellMeters;
            if (direct && rows < 5)
            {
                p = JumpPhysics.LimitHeadroom(in p, room);
            }
            if (direct && dir != 0)
            {
                bool hop = !p.Full && !afterCrouch;
                if (hop)
                {
                    bool landed;
                    double landX;
                    double landY;
                    double endX;
                    FlyAhead(ref probe, jx, jy, in p, b.jumpCrouchTraceMeters, coyote, out landed, out landX, out landY, out endX);
                    if ((!landed || landY < jy - b.jumpCrouchDropMeters))
                    {
                        JumpParams pf = JumpPhysics.Make(jumpBase, mul, dir, true, in cfg);
                        if (rows < 5)
                        {
                            pf = JumpPhysics.LimitHeadroom(in pf, room);
                        }
                        bool fLanded;
                        double fLandX;
                        double fLandY;
                        double fEndX;
                        FlyAhead(ref probe, jx, jy, in pf, b.jumpCrouchTraceMeters, coyote, out fLanded, out fLandX, out fLandY, out fEndX);
                        bool fullHelps = fLanded && (!landed || fLandY > landY + b.jumpCrouchDropMeters);
                        if (fullHelps)
                        {
                            // The hop would drop into the gap and the full jump would not: wait at the edge, visibly, then jump.
                            return BeginCrouch(w, self, dir, now, jx, jy, jnx, jny, coyote, walkEff, mul, in cfg);
                        }
                    }
                }
            }
            JumpState js;
            JumpStart st = JumpPhysics.Begin(ref probe, jx, jy, in p, out js, coyote);
            if (st == JumpStart.NotGrounded)
            { return JumpTry.NotGrounded; }
            if (st == JumpStart.NoFit)
            { return JumpTry.NoFit; }
            if (st == JumpStart.NoHeadroom)
            { return JumpTry.NoHeadroom; }
            Jump = js;
            X = js.X;
            Y = js.Y;
            Nx = jnx;
            Ny = jny;
            Mode = MotorMode.Jumping;
            TakeoffAt = now;
            FallVy = 0f;
            plannedFall = false;
            ClearDirectState();
            CrouchUntil = -1.0;
            ConsumedJumpSerial = wishSerial;
            if (dir != 0)
            {
                Facing = dir > 0 ? 1 : -1;
            }
            Takeoffs++;
            return JumpTry.Started;
        }

        private JumpTry BeginCrouch(GameWorld w, Agent self, int dir, double now, double jx, double jy, int jnx, int jny, bool coyote, double walkEff, double mul, in JumpConfig cfg)
        {
            if (coyote)
            {
                // Already past the edge. Walked off and the ground is still there: back to its last 5 cm and brace. Ground gone: nowhere to wait.
                if (!walkedOff || !StandsOn(w.Nav.Flags(groundedNx, groundedNy)))
                { return JumpTry.NotGrounded; }
                jnx = groundedNx;
                jny = groundedNy;
                WorldPoint g = w.Nav.FootOf(groundedNx, groundedNy);
                jx = g.x + edgeDir * HalfCell;
                jy = g.y;
            }
            double rFull = JumpPhysics.FullJumpRecoverySeconds(self.WalkSpeed / w.MovementSpeedFactor, mul, in cfg);
            double over = LandDebt - (cfg.HopCapacityJumps - 1.0) * rFull;
            double ready = LandAt + ((JumpPhysics.HopSpeedCap - 1.0) * walkEff * over + Math.Abs(jx - LandX)) / (JumpPhysics.HopSpeedCap * walkEff);
            X = jx;
            Y = jy;
            Nx = jnx;
            Ny = jny;
            Mode = MotorMode.Idle;
            FallVy = 0f;
            plannedFall = false;
            ClearDirectState();
            Facing = dir > 0 ? 1 : -1;
            crouchDir = dir > 0 ? 1 : -1;
            CrouchUntil = ready > now ? ready : now;
            ConsumedJumpSerial = wishSerial;
            return JumpTry.Crouch;
        }

        /// <summary>
        /// Where a jump from here would come down, looking at most maxDrop below the take-off. Same sweep as the real flight
        /// (Begin + Advance), so the crouch and lift-lane decisions never disagree with what then happens.
        /// </summary>
        private static void FlyAhead(ref NavJumpProbe probe, double x, double y, in JumpParams p, double maxDrop, bool assumeSupport, out bool landed, out double landX, out double landY, out double endX)
        {
            landed = false;
            landX = x;
            landY = y;
            endX = x;
            JumpState s;
            if (JumpPhysics.Begin(ref probe, x, y, in p, out s, assumeSupport) != JumpStart.Started)
            { return; }
            JumpStatus st = JumpPhysics.Advance(ref probe, ref s, JumpPhysics.FallTimeTo(in p, -maxDrop));
            endX = s.X;
            if (st != JumpStatus.Landed)
            { return; }
            landed = true;
            landX = s.LandX;
            landY = s.LandY;
        }

        /// <summary>Advances the flight by dt and returns the time left after a landing (0 while still flying).</summary>
        private float UpdateJump(GameWorld w, float dt)
        {
            NavJumpProbe probe = new NavJumpProbe(w.Nav);
            double x0 = X;
            double y0 = Y;
            JumpStatus st = JumpPhysics.Advance(ref probe, ref Jump, dt);
            if (st == JumpStatus.Embedded)
            {
                // Terrain filled the box in mid-flight: moved to the nearest free spot, never passed off as a landing.
                EmbeddedCount++;
                SnapToValid(w);
                if (Mode == MotorMode.Jumping)
                {
                    Mode = MotorMode.Idle;
                }
                ClearRouteJump();
                return 0f;
            }
            MovedThisFrame = true;
            CurrentSpeed = (float)Jump.P.Vx;
            if (st == JumpStatus.Flying)
            {
                X = Jump.X;
                Y = Jump.Y;
                DistanceTravelled += Math.Sqrt((X - x0) * (X - x0) + (Y - y0) * (Y - y0));
                return 0f;
            }
            X = Jump.LandX;
            Y = Jump.LandY;
            Nx = Jump.LandNx;
            Ny = Jump.LandNy;
            DistanceTravelled += Math.Sqrt((X - x0) * (X - x0) + (Y - y0) * (Y - y0));
            // Exact: flight time is analytic, so the landing instant does not depend on the sub-step split.
            LandAt = TakeoffAt + Jump.LandTime;
            LandX = Jump.LandX;
            LandDebt = Jump.LandDebt;
            LastGroundedAt = LandAt;
            groundedNx = Nx;
            groundedNy = Ny;
            walkedOff = false;
            Landings++;
            Mode = MotorMode.Idle;
            if (plannedJump)
            {
                plannedJump = false;
                bool onPlan = false;
                if (Index < Path.Count && Path[Index].Kind == StepKind.Jump && Path[Index].Ny == Ny)
                {
                    onPlan = Path[Index].Nx == Nx || JumpPhysics.SameRowWalkable(ref probe, Ny, Nx, Path[Index].Nx);
                }
                if (onPlan)
                {
                    // Landed short of (or beside) the step's node on its row: the rest is walked, which also centres the feet.
                    jumpWalkIn = true;
                    Mode = MotorMode.Moving;
                }
                else
                {
                    // Terrain changed under the flight: never stuck - the owner sees Broken and asks for a new route from here.
                    PlannedJumpFails++;
                    NoteBreak();
                    Path.Clear();
                    Index = 0;
                    Broken = true;
                }
            }
            else if (Path.Count > 0)
            {
                // A route handed over in mid-air: it goes on only if its next node is where the feet came down.
                if (Index < Path.Count && Path[Index].Nx == Nx && Path[Index].Ny == Ny)
                {
                    Index++;
                    Mode = MotorMode.Moving;
                }
                else
                {
                    NoteBreak();
                    Path.Clear();
                    Index = 0;
                    Broken = true;
                }
            }
            return (float)Jump.Leftover;
        }

        private void CheckSupport(GameWorld w)
        {
            NavFlags f = w.Nav.Flags(Nx, Ny);
            if ((f & NavFlags.Fit) == 0)
            {
                SnapToValid(w);
                return;
            }
            if ((f & NavFlags.Support) == 0)
            {
                StartFall(false, 0);
            }
        }

        public void SnapToValid(GameWorld w)
        {
            int rx;
            int ry;
            if (w.Nav.FindNearestValid(Nx, Ny, 24, out rx, out ry))
            {
                PlaceAt(w.Nav, rx, ry);
                NoteBreak();
                Broken = true;
                return;
            }
            Isolated = true;
        }

        private void StartFall(bool planned, int landY)
        {
            plannedFall = planned;
            plannedLandY = landY;
            // A planned drop is planned to a floor (NavGrid.FindLanding): it does not catch on a wall on the way.
            floorOnlyFall = planned;
            FallVy = 0f;
            Mode = MotorMode.Falling;
        }

        private bool MoveToward(double tx, double ty, float speed, ref float remaining)
        {
            double dx = tx - X;
            double dy = ty - Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (Math.Abs(dx) > 1e-6)
            {
                Facing = dx > 0 ? 1 : -1;
            }
            double travel = speed * remaining;
            MovedThisFrame = true;
            CurrentSpeed = speed;
            if (travel >= dist)
            {
                X = tx;
                Y = ty;
                remaining -= (float)(dist / speed);
                DistanceTravelled += dist;
                return true;
            }
            X += dx / dist * travel;
            Y += dy / dist * travel;
            DistanceTravelled += travel;
            remaining = 0f;
            return false;
        }

        private void FollowPath(GameWorld w, Agent self, float dt)
        {
            float remaining = dt;
            int guard = 128;
            while (remaining > 1e-6f && guard-- > 0)
            {
                if (Index >= Path.Count)
                {
                    Mode = MotorMode.Idle;
                    Arrived = true;
                    return;
                }
                PathStep st = Path[Index];
                if ((!self.IsPlayer && (w.SignPlaced || w.CrewAlert || (w.StageRules && w.Magma.ActiveCount > 0))) ||
                    (self is PlayerAgent player && player.Current != null &&
                     (player.Current.Traverse || (w.ContinuousMining && player.FollowingClick))))
                {
                    // A sign can be put down while a route is in flight, or
                    // while a worker stands between the planned foot nodes.
                    WorldPoint end = w.Nav.FootOf(st.Nx, st.Ny);
                    if (self.IsPlayer ? w.StageRules && w.Magma.BlocksTravel(X, Y, end.x, end.y, st.Kind)
                        : w.UnsafeCrewStep(X,Y,end.x,end.y,st.Kind))
                    {
                        Stop(w,self);
                        NoteBreak();
                        Broken = true;
                        return;
                    }
                }
                if (st.Kind == StepKind.Jump && !jumpWalkIn)
                {
                    RouteTakeoff(w, self, st, ref remaining);
                    return;
                }
                if (st.Kind == StepKind.Fall)
                {
                    if (st.Nx != Nx)
                    {
                        WorldPoint edge = w.Nav.FootOf(st.Nx, Ny);
                        CurrentKind = StepKind.Walk;
                        if (!MoveToward(edge.x, edge.y, self.EffectiveWalk * w.ColonyTravelFactor(self), ref remaining))
                        { return; }
                        Nx = st.Nx;
                    }
                    CurrentKind = StepKind.Fall;
                    StartFall(true, st.Ny);
                    return;
                }
                WorldPoint target = w.Nav.FootOf(st.Nx, st.Ny);
                float road = w.ColonyTravelFactor(self);
                float speed = NavEdges.Speed(w.Nav, st.Kind, Nx, Ny, st.Nx, st.Ny, self.EffectiveWalk * road, self.EffectiveClimb * road);
                CurrentKind = st.Kind == StepKind.Jump ? StepKind.Walk : st.Kind;
                float assistance = st.Kind == StepKind.Walk || st.Kind == StepKind.Climb ? w.HaulPace(self) : 1f;
                double beforeLeg = DistanceTravelled;
                bool arrived = MoveToward(target.x, target.y, speed * assistance, ref remaining);
                if (assistance > 1f) w.RecordExpressMotion(self, DistanceTravelled - beforeLeg, speed, assistance);
                if (!arrived) return;
                Nx = st.Nx;
                Ny = st.Ny;
                Index++;
                jumpWalkIn = false;
                NavFlags f = w.Nav.Flags(Nx, Ny);
                if ((f & NavFlags.Fit) == 0)
                {
                    SnapToValid(w);
                    Mode = Mode == MotorMode.Moving ? MotorMode.Idle : Mode;
                    NoteBreak();
                    Broken = true;
                    return;
                }
                if ((f & NavFlags.Support) == 0)
                {
                    NoteBreak();
                    Broken = true;
                    StartFall(false, 0);
                    return;
                }
            }
        }

        /// <summary>
        /// A Jump step of the route (workers and my miner's right-click route alike, design wp5_ai_jump.md):
        /// 1. stand on the take-off node, 2. wait there until the hop rule gives a full jump, 3. trace the jump with the real
        /// load from the real foot and take it only if it comes down on the planned row within a plain walk of the planned
        /// node, 4. take off. Anything else ends the route with Broken (the owner replans from where the agent stands).
        /// </summary>
        private void RouteTakeoff(GameWorld w, Agent self, PathStep st, ref float remaining)
        {
            NavGrid nav = w.Nav;
            WorldPoint from = nav.FootOf(Nx, Ny);
            if (Math.Abs(X - from.x) > 1e-9 || Math.Abs(Y - from.y) > 1e-9)
            {
                CurrentKind = StepKind.Walk;
                if (!MoveToward(from.x, from.y, self.EffectiveWalk * w.ColonyTravelFactor(self), ref remaining))
                { return; }
            }
            double now = w.Clock.SimTime - remaining;
            if (Math.Abs(now - LandAt) < 1e-6)
            {
                // Same rounding guard as a Space press in the frame of a landing.
                now = LandAt;
            }
            int dir = st.Nx > Nx ? 1 : -1;
            Facing = dir;
            CurrentKind = StepKind.Jump;
            BalanceData b = w.Defs.Balance;
            JumpEdgeRules rules = nav.Jumps;
            if (rules == null || st.Nx == Nx)
            {
                FailRouteJump(now);
                return;
            }
            double mul = self.LoadMul;
            // Hop debt is paid at the speed this agent really walks: a worker's load does not slow its walking (RC-2).
            double debt = HopDebtAt(now, X, self.IsPlayer ? mul * self.WalkSpeed : self.WalkSpeed);
            JumpParams p = JumpPhysics.MakeForDebt(self.WalkSpeed / w.MovementSpeedFactor, mul, dir, debt, self.IsPlayer, in rules.Config);
            if (!p.Full)
            {
                // Hop debt: a hop would fall short of what the route planned. Stand and let it run down (never more than
                // about 0.75 s with the default capacity); the timeout only guards against bad data.
                if (jumpWaitFrom < 0.0)
                {
                    jumpWaitFrom = now;
                }
                if (now - jumpWaitFrom > b.aiJumpWaitTimeoutSeconds)
                {
                    FailRouteJump(now);
                    return;
                }
                remaining = 0f;
                return;
            }
            jumpWaitFrom = -1.0;
            NavJumpProbe probe = new NavJumpProbe(nav);
            bool gap = nav.Fits(Nx + dir, Ny);
            JumpResult r;
            if (!NavJumps.TraceUsable(nav, rules, Nx, Ny, dir, gap, p, out r) || !JumpPhysics.LandingMatchesPlan(ref probe, in r, st.Nx, st.Ny))
            {
                FailRouteJump(now);
                return;
            }
            NavJumps.Shape(ref probe, rules, X, Y, ref p);
            JumpState js;
            if (JumpPhysics.Begin(ref probe, X, Y, in p, out js) != JumpStart.Started)
            {
                FailRouteJump(now);
                return;
            }
            Jump = js;
            X = js.X;
            Y = js.Y;
            Mode = MotorMode.Jumping;
            TakeoffAt = now;
            FallVy = 0f;
            plannedFall = false;
            plannedJump = true;
            ClearDirectState();
            CrouchUntil = -1.0;
            Takeoffs++;
            // The rest of the sub-step is flown now, as in direct control: LandAt (TakeoffAt + flight time) is then the
            // instant the feet really come down, whatever the frame split.
            float rest = remaining;
            remaining = 0f;
            if (rest > 1e-6f)
            {
                UpdateJump(w, rest);
            }
        }

        /// <summary>
        /// The route's jump is not there any more (terrain changed since planning, or the wait ran out). A second failure at
        /// the same node within 30 s means plan and flight disagree on unchanged ground: routes go without jumps for a while.
        /// </summary>
        private void FailRouteJump(double now)
        {
            PlannedJumpFails++;
            if (jumpFailNx == Nx && jumpFailNy == Ny && now - jumpFailAt < 30.0)
            {
                NoJumpUntil = now + 30.0;
            }
            jumpFailNx = Nx;
            jumpFailNy = Ny;
            jumpFailAt = now;
            NoteBreak();
            Path.Clear();
            Index = 0;
            ClearRouteJump();
            Broken = true;
            Mode = MotorMode.Idle;
        }

        private void UpdateFall(GameWorld w, Agent self, float dt)
        {
            float g = w.Defs.Balance.gravity;
            FallVy = Math.Min(FallVy + g * dt, w.Defs.Balance.maxFallSpeed);
            double newY = Y - FallVy * dt;
            MovedThisFrame = true;
            CurrentSpeed = FallVy;
            // My miner's own walk-off never catches on the wall it left: it comes down on a floor (ledger N4, D-15).
            NavFlags landMask = floorOnlyFall ? NavFlags.Floor : NavFlags.Support;
            bool watchLanding = w.StageRules && !self.StageOut &&
                (self is WorkerAgent || (plannedFall && w.ContinuousMining && self is PlayerAgent p && p.FollowingClick)) &&
                w.Nav.OpenIsFrame && w.Magma.ActiveCount > 0;
            int guard = 100000;
            while (guard-- > 0)
            {
                NavFlags here = w.Nav.Flags(Nx, Ny);
                // A planned drop starts on a held node (a ceiling or a wall touches the body, e.g. right under a facility
                // foundation): landing there again at once would replan the same drop forever. It lands where the path says,
                // or on the first support below the start (checked as it passes each row).
                bool leavingStart = plannedFall && Ny > plannedLandY;
                if (!leavingStart && (here & landMask) != 0 && (here & NavFlags.Fit) != 0 && Y <= Ny * WorldConstants.NavCellMeters + 1e-6)
                {
                    Land(w);
                    return;
                }
                double nextRowY = (Ny - 1) * WorldConstants.NavCellMeters;
                if (newY > nextRowY + 1e-9)
                { break; }
                NavFlags below = w.Nav.Flags(Nx, Ny - 1);
                if ((below & NavFlags.Fit) == 0)
                {
                    Land(w);
                    return;
                }
                Ny--;
                Y = Ny * WorldConstants.NavCellMeters;
                DistanceTravelled += WorldConstants.NavCellMeters;
                // The floor may have disappeared or flooded since takeoff.
                // Test every crossed row, not just the frame's endpoint. Only
                // an actual grip can interrupt a drop and invalidate the route.
                if (watchLanding && w.Magma.HotPassage(X, Y, w.Defs.Balance.reachOriginHeight, belowFeet: true) &&
                    NavEdges.OnFrame(w.Nav, Nx, Ny))
                {
                    Stop(w, self);
                    Land(w);
                    return;
                }
                if ((below & landMask) != 0)
                {
                    Land(w);
                    return;
                }
            }
            Y = newY;
        }

        private void Land(GameWorld w)
        {
            Y = Ny * WorldConstants.NavCellMeters;
            FallVy = 0f;
            floorOnlyFall = false;
            if (direct)
            {
                // A fall keeps the free X it started with; if that leaves the box in a wall here, it stands on the node.
                double cx = w.Nav.FootOf(Nx, Ny).x;
                if (Math.Abs(X - cx) > 1e-9 && !w.Nav.Fits(Nx + (X > cx ? 1 : -1), Ny))
                {
                    X = cx;
                }
            }
            if (plannedFall)
            {
                plannedFall = false;
                if (Index < Path.Count && Path[Index].Ny == Ny && Path[Index].Nx == Nx)
                {
                    Index++;
                    Mode = MotorMode.Moving;
                    return;
                }
                NoteBreak();
                Broken = true;
            }
            Mode = MotorMode.Idle;
        }
    }

    /// <summary>Dialogue-only mood values (0..100). They never change any gameplay number.</summary>
    [Serializable]
    public sealed class MoodState
    {
        public float interest = 50f;
        public float fatigue = 20f;
        public float hunger = 30f;
        public float thirst = 30f;
        public float mood = 60f;
        public float boredom = 20f;
    }

    /// <summary>Common state of the main character and hired workers.</summary>
    public abstract class Agent
    {
        public int Id;
        public string NameKo;
        public string NameEn;
        public int Variant;
        public float Hue;
        public Backpack Backpack;
        /// <summary>In a stage both miners and workers check stamina and room once, at the start of an action.</summary>
        public bool StageGate;
        internal bool ContinuousWork;
        public readonly AgentMotor Motor = new AgentMotor();

        // Presentation only. Keep the unwrapped gait and swing clocks from the same step as the feet.
        internal double DrawFromDistance = double.NaN;
        internal float DrawFromSwingTime;

        // Samples stay on the path the motor actually took, including corners.
        // They are never used for commands, collisions, saving or simulation.
        private struct TravelSample
        {
            public double X, Y, Distance;
            public int Facing;
        }
        private const int HistoryLength = 16;
        private readonly TravelSample[] travel = new TravelSample[HistoryLength];
        private int travelHead, travelCount, travelPlacement;

        private TravelSample CurrentTravel()
        {
            return new TravelSample { X = Motor.X, Y = Motor.Y, Distance = Motor.DistanceTravelled, Facing = Motor.Facing };
        }

        internal bool SampleTravel(double age, out double x, out double y, out double distance, out int facing)
        {
            x = Motor.X;
            y = Motor.Y;
            distance = Motor.DistanceTravelled;
            facing = Motor.Facing;
            if (age <= 0 || travelCount == 0 || travelPlacement != Motor.PlacementSerial ||
                Motor.Mode != MotorMode.Moving || !Motor.MovedThisFrame || StageOut || IsSwinging || UnloadTimer > 0f)
                return false;

            // Respond on the very first frame after starting a walk.
            age = Math.Min(age, travelCount * .6);
            int recent = (int)age;
            double t = age - recent;
            TravelSample b = recent == 0 ? CurrentTravel() : travel[(travelHead - recent) & (HistoryLength - 1)];
            TravelSample a = travel[(travelHead - recent - 1) & (HistoryLength - 1)];
            x = b.X + (a.X - b.X) * t;
            y = b.Y + (a.Y - b.Y) * t;
            distance = b.Distance + (a.Distance - b.Distance) * t;
            facing = b.Facing;
            return true;
        }

        internal void CaptureDrawState()
        {
            if (travelPlacement != Motor.PlacementSerial || Motor.Mode != MotorMode.Moving || !Motor.MovedThisFrame)
            {
                travelPlacement = Motor.PlacementSerial;
                travelCount = 0;
            }
            travel[travelHead] = CurrentTravel();
            travelHead = (travelHead + 1) & (HistoryLength - 1);
            if (travelCount < 2 * HistoryLength) travelCount++;
            Motor.DrawFromX = Motor.X;
            Motor.DrawFromY = Motor.Y;
            DrawFromDistance = Motor.DistanceTravelled;
            DrawFromSwingTime = SwingTime;
        }

        public float WalkSpeed = 1.1111111f;
        public float ClimbSpeed = 0.6666667f;
        public float MineRate = 1f;
        public float MaxStamina = 100f;
        public float Stamina = 100f;
        public float StaminaRegen = 2f;
        public float StaminaPerStrike = 1f;
        public int Power = 3;
        /// <summary>Dynamite thrown so far, and the direction of the last one (unit, world): the picture plays a throw for each.</summary>
        public int Throws;
        public float ThrowDirX = 1f;
        public float ThrowDirY;
        /// <summary>Stage rules: down for the rest of the dig (the melt), nothing more is done.</summary>
        public bool StageOut;
        public double StageLastX;
        public double StageLastY;
        internal int StageLastPlacement;

        internal void RememberStagePosition()
        {
            StageLastX = Motor.X;
            StageLastY = Motor.Y;
            StageLastPlacement = Motor.PlacementSerial;
        }
        public string ToolId = "pickaxe";
        public int RangeLevel;

        public bool IsSwinging;
        public float SwingTime;
        public float SwingDuration = 1f;
        public bool ImpactDone;
        public long SwingTargetX;
        public long SwingTargetY;
        public MiningJob Job;
        public StrikeResult LastStrike;
        public bool ImpactThisFrame;
        public bool SwingFinishedThisFrame;
        public string LastStrikeIssue;

        public AnimState Anim;
        public float AnimClock;
        public float AimAngleDeg;
        public float UnloadTimer;
        public bool Visible;
        /// <summary>Stage rules, between digs: not drawn.</summary>
        public bool StageHidden;

        public double LastSurfaceTime = -1e9;
        public bool OnSurface;
        public double LastRareFindTime = -1e9;
        public double LastReturnTime = -1e9;
        public readonly MoodState Mood = new MoodState();
        public long LifetimeCellsMined;
        public long LifetimeStrikes;

        public abstract bool IsPlayer { get; }

        /// <summary>Load factor of the backpack (spec 7.3), applied once to walking and climbing and once to a jump's vx and vy.</summary>
        public double LoadMul
        {
            get { return Backpack != null ? Backpack.LoadMultiplier : 1.0; }
        }

        /// <summary>
        /// Walking speed with the load applied. WalkSpeed itself stays the upgraded base (path costs use the base).
        /// Only the miner the player drives is slowed: a loaded worker walking at x0.8 made the crew's round trips longer
        /// and moved the frozen balance targets, so workers keep WalkSpeed until the balance package decides (DECISIONS).
        /// </summary>
        public float EffectiveWalk
        {
            get { return IsPlayer ? WalkSpeed * (float)LoadMul : WalkSpeed; }
        }

        public float EffectiveClimb
        {
            get { return IsPlayer ? ClimbSpeed * (float)LoadMul : ClimbSpeed; }
        }

        /// <summary>What this agent may break: hardness against Power for the player; workers gate by level tier instead.</summary>
        public virtual MineGate Gate
        {
            get { return MineGate.Player(Power); }
        }

        public int PassengerId
        {
            get { return Id; }
        }

        public string Name(bool korean)
        {
            return korean ? NameKo : NameEn;
        }

        public WorldPoint Foot
        {
            get { return new WorldPoint(Motor.X, Motor.Y); }
        }

        public double DepthMeters
        {
            get { return Motor.Y < 0 ? -Motor.Y : 0.0; }
        }

        public float StaminaFraction
        {
            get { return MaxStamina <= 0 ? 0f : Stamina / MaxStamina; }
        }

        public WorldPoint ReachOrigin(GameWorld w)
        {
            return new WorldPoint(Motor.X, Motor.Y + w.Defs.Balance.reachOriginHeight);
        }

        public virtual void RegenStamina(float dt)
        {
            if (IsSwinging)
            { return; }
            Stamina = Math.Min(MaxStamina, Stamina + StaminaRegen * dt);
        }

        public bool HasStaminaForStrike
        {
            get { return ContinuousWork || (StageGate ? Stamina > 0f : Stamina + 1e-4f >= StaminaPerStrike); }
        }

        public bool CanStartMining
        {
            get { return !StageOut && HasStaminaForStrike && !Backpack.IsFull; }
        }

        /// <summary>Starts exactly one swing. Terrain is only touched at the impact moment.</summary>
        public void BeginSwing(GameWorld w, long targetX, long targetY)
        {
            if (w.StageRules && !CanStartMining)
            { return; }
            IsSwinging = true;
            SwingTime = 0f;
            // A new swing can begin on the step that ended the previous one.
            DrawFromSwingTime = 0f;
            ImpactDone = false;
            AimSwing(w, targetX, targetY);
            ToolDef tool = w.Defs.GetTool(ToolId);
            float rate = Math.Max(0.05f, MineRate * (tool != null ? tool.rateMultiplier : 1f));
            // Hard rock stretches a worker's swing (WP6u); the length is fixed here, so the view's phase never jumps.
            SwingDuration = w.HardRock.PlanSwing(this, 1f / rate, targetX, targetY);
            Anim = AnimState.Mine;
            LastStrikeIssue = null;
        }

        protected void AimSwing(GameWorld w, long targetX, long targetY)
        {
            if (w.ContinuousMining && IsPlayer && SwingTime > 0f && !ImpactDone &&
                (targetX != SwingTargetX || targetY != SwingTargetY))
            {
                float rate = Math.Max(.05f, MineRate * (w.Defs.GetTool(ToolId)?.rateMultiplier ?? 1f));
                SwingDuration = Math.Max(SwingDuration, w.HardRock.PlanSwing(this, 1f / rate, targetX, targetY));
            }
            SwingTargetX = targetX;
            SwingTargetY = targetY;
            WorldPoint o = ReachOrigin(w);
            double dx = (targetX + 0.5) * WorldConstants.CellSize - o.x;
            double dy = (targetY + 0.5) * WorldConstants.CellSize - o.y;
            if (Math.Abs(dx) > 0.005)
            {
                Motor.Facing = dx > 0 ? 1 : -1;
            }
            AimAngleDeg = (float)(Math.Atan2(dy, Math.Abs(dx)) * 180.0 / Math.PI);
        }

        public void CancelSwingBeforeImpact()
        {
            if (IsSwinging && !ImpactDone && Job == null)
            {
                IsSwinging = false;
            }
        }

        // Agents persist across digs. A job awaiting its next tick still points at the
        // old dig site and the same backpack that will be emptied for the next dig.
        internal void EndStageActions()
        {
            Job = null;
            IsSwinging = false;
            ImpactDone = false;
            ImpactThisFrame = false;
            SwingFinishedThisFrame = false;
            UnloadTimer = 0f;
        }

        /// <summary>Advances the swing; sets ImpactThisFrame / SwingFinishedThisFrame.</summary>
        public void UpdateSwing(GameWorld w, float dt)
        {
            ImpactThisFrame = false;
            SwingFinishedThisFrame = false;
            if (!IsSwinging)
            { return; }
            if (Job != null)
            {
                SwingTime += dt;
                if (w.Mining.StepJob(Job, 160000))
                {
                    LastStrike = Job.Result;
                    w.OnStrikeCompleted(this, Job.Shape, Job.Result);
                    Job = null;
                    ImpactThisFrame = true;
                    IsSwinging = false;
                    SwingFinishedThisFrame = true;
                }
                return;
            }
            SwingTime += dt;
            if (!ImpactDone && SwingTime >= SwingDuration * w.Defs.Balance.swingImpactFraction)
            {
                ImpactDone = true;
                DoImpact(w);
                if (Job != null)
                { return; }
                ImpactThisFrame = true;
            }
            if (SwingTime >= SwingDuration)
            {
                IsSwinging = false;
                SwingFinishedThisFrame = true;
            }
        }

        private void DoImpact(GameWorld w)
        {
            long hx;
            long hy;
            // Another miner can remove the target during wind-up, exposing
            // protected rock or the next stage. Validate before spending stamina.
            if (!MiningTargeting.ResolveImpactCell(w, this, SwingTargetX, SwingTargetY, out hx, out hy) ||
                (this is WorkerAgent miner && w.Crew.SignBlocksStrike(miner,hx,hy)) ||
                (w.StageRules && IsPlayer && !StageDigAim.Diggable(w, this, hx, hy)) ||
                (w.StageRules && this is WorkerAgent worker &&
                 w.Crew.Colony.BreaksIntoMelt(worker, hx, hy, w.Terrain.GetMaterial(hx, hy))))
            {
                LastStrikeIssue = "no_target";
                LastStrike = null;
                w.HardRock.SettleNoStrike(this);
                return;
            }
            ToolDef tool = w.Defs.GetTool(ToolId);
            MiningShape shape = MiningTargeting.BuildShape(w, this, tool, hx, hy);
            w.PlanExploreStrike(this, shape);
            if (!ContinuousWork) Stamina = Math.Max(0f, Stamina - w.PickCost(this));
            LifetimeStrikes++;
            if (LastStrike == null)
            {
                LastStrike = new StrikeResult(w.Defs.Materials.Count);
            }
            shape = w.Mining.FitToRoom(shape, Backpack);
            bool directPickaxe = IsPlayer && ToolId == "pickaxe";
            if (w.Mining.NeedsJob(shape))
            {
                Job = w.Mining.BeginJob(shape, Gate, Backpack, LastStrike, committed: w.StageRules, directPickaxe: directPickaxe);
                return;
            }
            StrikeResult r = w.Mining.Strike(shape, Gate, Backpack, LastStrike, committed: w.StageRules, directPickaxe: directPickaxe);
            w.OnStrikeCompleted(this, shape, r);
        }
    }

    /// <summary>Reach / line-of-sight rules shared by the player command and the worker job search.</summary>
    public static class MiningTargeting
    {
        public static int ToolSize(ToolDef tool, int rangeLevel)
        {
            if (tool == null || tool.sizes == null || tool.sizes.Length == 0)
            { return 1; }
            return tool.sizes[Math.Max(0, Math.Min(rangeLevel, tool.sizes.Length - 1))];
        }

        public static int ToolWidth(ToolDef tool, int rangeLevel)
        {
            if (tool == null || tool.widths == null || tool.widths.Length == 0)
            { return 3; }
            return tool.widths[Math.Max(0, Math.Min(rangeLevel, tool.widths.Length - 1))];
        }

        public static MiningShapeType ShapeOf(ToolDef tool)
        {
            if (tool == null || string.IsNullOrEmpty(tool.shape))
            { return MiningShapeType.Square; }
            if (tool.shape.Equals("Circle", StringComparison.OrdinalIgnoreCase))
            { return MiningShapeType.Circle; }
            if (tool.shape.Equals("Line", StringComparison.OrdinalIgnoreCase))
            { return MiningShapeType.Line; }
            return MiningShapeType.Square;
        }

        public static MiningShape BuildShape(GameWorld w, Agent a, ToolDef tool, long cx, long cy)
        {
            WorldPoint o = a.ReachOrigin(w);
            float dx = (float)((cx + 0.5) * WorldConstants.CellSize - o.x);
            float dy = (float)((cy + 0.5) * WorldConstants.CellSize - o.y);
            if (w.StageRules)
            {
                // One strike is a ragged circle; which of the 16 outlines depends on where it lands.
                int size = w.DigDiameterCm(a.RangeLevel, a.IsPlayer);
                int outline = (int)(((ulong)cx * 0x9E3779B97F4A7C15UL ^ (ulong)cy * 0xC2B2AE3D27D4EB4FUL) >> 60) + 1;
                return MiningShape.Make(MiningShapeType.Blob, size, outline, cx, cy, dx, dy);
            }
            return MiningShape.Make(ShapeOf(tool), ToolSize(tool, a.RangeLevel), ToolWidth(tool, a.RangeLevel), cx, cy, dx, dy);
        }

        /// <summary>From a foot position: is cell (cx,cy) within reach and the first solid cell along the line of sight?</summary>
        public static bool CanStrikeFrom(GameWorld w, double footX, double footY, long cx, long cy, out long hx, out long hy)
        {
            hx = cx;
            hy = cy;
            double ox = footX;
            double oy = footY + w.Defs.Balance.reachOriginHeight;
            double tx = (cx + 0.5) * WorldConstants.CellSize;
            double ty = (cy + 0.5) * WorldConstants.CellSize;
            double reach = w.Defs.Balance.reachMeters;
            double dx = tx - ox;
            double dy = ty - oy;
            if (dx * dx + dy * dy > (reach + 0.015) * (reach + 0.015))
            { return false; }
            double dist;
            if (!TerrainQuery.Raycast(w.Terrain, ox, oy, tx, ty, reach + 0.02, out hx, out hy, out dist))
            { return false; }
            return Math.Abs(hx - cx) <= 2 && Math.Abs(hy - cy) <= 2;
        }

        /// <summary>At impact time: the cell actually struck (first solid along the aim line within reach).</summary>
        public static bool ResolveImpactCell(GameWorld w, Agent a, long cx, long cy, out long hx, out long hy)
        {
            WorldPoint o = a.ReachOrigin(w);
            double tx = (cx + 0.5) * WorldConstants.CellSize;
            double ty = (cy + 0.5) * WorldConstants.CellSize;
            double dist;
            double reach = w.Defs.Balance.reachMeters + 0.02;
            if (!TerrainQuery.Raycast(w.Terrain, o.x, o.y, tx, ty, reach, out hx, out hy, out dist))
            {
                double dx = tx - o.x;
                double dy = ty - o.y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-6)
                { return false; }
                return TerrainQuery.Raycast(w.Terrain, o.x, o.y, o.x + dx / len * reach, o.y + dy / len * reach, reach, out hx, out hy, out dist);
            }
            return true;
        }
    }
}
