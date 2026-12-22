using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum StagePhase
    {
        /// <summary>The dig is on: the world ticks.</summary>
        Running = 0,
        /// <summary>Between digs, at the sale point: the world stands still.</summary>
        Hub = 1
    }

    public enum StageEnd
    {
        None = 0,
        /// <summary>Nobody has stamina or a load left.</summary>
        Exhausted = 1,
        /// <summary>The player closed the dig at the sale point.</summary>
        Returned = 2,
        /// <summary>The melt reached the player: what was carried is gone.</summary>
        Collapsed = 3
    }

    /// <summary>
    /// Stage rules (Balance.stage): a stage is one dig from its sale point. Stamina does not come back, a loaded backpack
    /// costs stamina every second on the move, and once the mine is as deep as the stage's goal the next dig starts from a
    /// new sale point down there, standing on a floor laid across what was dug.
    /// </summary>
    public sealed partial class GameWorld
    {
        private StageDef stage;
        public int StageNumber = 1;
        public StagePhase StagePhase;
        /// <summary>The goal depth of StageNumber has been dug: the next stage can be unlocked.</summary>
        public bool StageCleared;
        /// <summary>Highest stage paid for (1 = only the first). The next dig goes a stage down only into one paid for.</summary>
        public int StageUnlocked = 1;
        /// <summary>Pickaxe strength each stage's ground needs (index = stage), filled as far as asked.</summary>
        private readonly System.Collections.Generic.List<int> stagePower = new System.Collections.Generic.List<int>();
        public StageEnd LastStageEnd;
        /// <summary>Deepest cell mined in this world (cells, negative down) and the column it was in.</summary>
        public long StageDeepCellY;
        public long StageDeepCellX;
        /// <summary>Id of the sale point this stage starts from (0: the camp on the surface).</summary>
        public int StagePostId;
        public int StageRuns;
        // A new mine starts underground. Only leaving the office counts towards
        // the next visit. StageRuns alone is lost when a normal save is loaded.
        private bool hasLeftOffice;
        private bool skipCommute;
        public bool HasLeftOffice => hasLeftOffice;
        public bool CanSkipCommute => StageRules && (hasLeftOffice || StageNumber > 1);
        public bool SkipCommute
        {
            get => skipCommute;
            set => skipCommute = CanSkipCommute && value;
        }

        internal void RestoreCommute(bool departed, bool skip)
        {
            hasLeftOffice = departed;
            SkipCommute = skip;
        }

        // A single reusable sign. Its placement belongs to the current mine,
        // while the purchase survives relocating the sale post.
        public long SignCostCents => 2_500_000L;
        public int SignRadiusCells => 125;
        public bool SignOwned { get; private set; }
        public long SignX { get; private set; }
        public long SignY { get; private set; }
        private int signStage;
        public bool SignPlaced => SignOwned && signStage > 0 && (ContinuousMining || signStage == StageNumber);
        public CrewBarrier CrewBarrier => SignPlaced
            ? new CrewBarrier((SignX+.5)*WorldConstants.CellSize, (SignY+.5)*WorldConstants.CellSize,
                SignRadiusCells*WorldConstants.CellSize) : default;

        public bool SignOverlaps(double x, double y, double radius)
        {
            if (!SignPlaced) return false;
            double dx = x-(SignX+.5)*WorldConstants.CellSize, dy = y-(SignY+.5)*WorldConstants.CellSize;
            double reach = SignRadiusCells*WorldConstants.CellSize+radius;
            return dx*dx+dy*dy <= reach*reach;
        }

        public bool CanBuySign => StageRules && StageNumber >= 6 && !SignOwned &&
            StagePhase == StagePhase.Hub && Wallet.CanAfford(SignCostCents);

        public bool BuySign()
        {
            if (!CanBuySign || !Wallet.TrySpend(SignCostCents,SpendKind.Upgrade)) return false;
            SignOwned = true;
            return true;
        }

        public bool CanPlaceSign(long x, long y)
        {
            if (!StageRules || StagePhase != StagePhase.Running || ReturningToPost || !SignOwned ||
                SignPlaced || StageNumber < 6 || y >= 0 || y < StageFloorCellY ||
                x < int.MinValue || x > int.MaxValue) return false;
            var ch = Terrain.GetChunkOrNull(ChunkCoord.FromCell(x,y));
            if (ch == null || !ch.Loaded || Terrain.IsSolid(x,y)) return false;
            foreach (var f in Facilities.All)
            {
                if (!f.IsSalePoint) continue;
                double dx = (x+.5)*WorldConstants.CellSize-f.x, dy = (y+.5)*WorldConstants.CellSize-f.y;
                if (dx*dx + dy*dy < 1.75*1.75) return false;
            }
            return true;
        }

        public bool PlaceSign(long x, long y)
        {
            if (!CanPlaceSign(x,y)) return false;
            SignX = x;
            SignY = y;
            signStage = StageNumber;
            if (CrewOrderNow == CrewOrder.Rally &&
                CrewBarrier.Contains((CrewRallyX+.5)*WorldConstants.CellSize,(CrewRallyY+.5)*WorldConstants.CellSize))
                SetCrewOrder(CrewOrder.Down);
            Crew.OnSignChanged();
            return true;
        }

        public bool RemoveSign()
        {
            if (!SignPlaced || StagePhase != StagePhase.Running || ReturningToPost) return false;
            ClearSignPlacement();
            Crew.OnSignChanged();
            return true;
        }

        private void ClearSignPlacement()
        {
            signStage = 0;
            SignX = SignY = 0;
        }

        /// <summary>Money earned since the dig began (for the screen between digs).</summary>
        public System.Numerics.BigInteger StageEarnedCents;
        private System.Numerics.BigInteger stageEarnedAtStart;
        private float stageDoneFor;
        private bool stageEndAsked;
        public event Action StageStarted;
        public event Action<StageEnd> StageEnded;

        public bool StageRules
        {
            get { return stage != null; }
        }

        public StageDef Stage
        {
            get { return stage; }
        }

        /// <summary>The first depth band that reaches the oil field. Zero in the classic mine.</summary>
        public int FinalStageNumber { get; private set; }
        public bool FinalStage => StageRules && StageNumber >= FinalStageNumber;
        public bool OilPipeInstalled => StageRules && GoalReached;
        public bool CanInstallOilPipe => FinalStage && StagePhase == StagePhase.Hub &&
            StageCleared && OilFieldReached && !OilPipeInstalled && !ShiftPending;

        /// <summary>The wellhead taps the reservoir under the last diggable row.
        /// The discovery and this free, permanent installation are separate milestones.
        /// No oil is added to the backpack or booked as a sale.</summary>
        public bool InstallOilPipe()
        {
            if (!CanInstallOilPipe) return false;
            GoalReached = true;
            RememberFirstOil();
            return true;
        }

        /// <summary>Depth (m) the mine must reach to clear a stage (1-based); 0 for stage 0 (the surface).</summary>
        public double StageDepthOf(int number)
        {
            if (stage == null || number <= 0)
            { return 0.0; }
            float[] d = stage.depths;
            if (d == null || d.Length == 0)
            { return number * (double)stage.depthStepAfter; }
            if (number <= d.Length)
            { return d[number - 1]; }
            return d[d.Length - 1] + (number - d.Length) * (double)stage.depthStepAfter;
        }

        public double StageGoalDepth
        {
            get { return FinalStage ? Defs.Balance.oilFieldDepthMeters : StageDepthOf(StageNumber); }
        }

        public double StageBaseDepth
        {
            get { return StageDepthOf(StageNumber - 1); }
        }

        public double StageDeepMeters
        {
            get { return -StageDeepCellY * WorldConstants.CellSize; }
        }

        /// <summary>How far the dig is toward this stage's goal, 0..1.</summary>
        public float StageProgress
        {
            get
            {
                // A mine from the shorter stage table may have a post between today's goals.
                Facility post = StagePostId != 0 ? Facilities.Get(StagePostId) : null;
                double a = post != null ? -post.y : StageBaseDepth;
                double b = StageGoalDepth;
                return b <= a ? 1f : (float)Math.Max(0.0, Math.Min(1.0, (StageDeepMeters - a) / (b - a)));
            }
        }

        public Facility StageSalePoint
        {
            get
            {
                Facility f = StagePostId != 0 ? Facilities.Get(StagePostId) : null;
                return f != null ? f : Facilities.HQ;
            }
        }

        /// <summary>
        /// Stage rules: the hiring skill comes with its first worker, free, at once: the plainest one a resume can be
        /// (level 1, the lowest stats). Between digs he waits out of sight with the rest of the crew; the next dig takes
        /// him down. Only for an empty crew, so a save that already has workers gets no extra one.
        /// </summary>
        private void GrantStarterWorker()
        {
            if (stage == null || Crew.Count > 0)
            { return; }
            RecruitmentData rd = Defs.Recruitment;
            Resume r = Recruitment.Generate(++Recruitment.Serial, 0, Clock.SimTime, 1);
            r.mineRate = rd.mineRateMin;
            r.moveKmh = rd.moveKmhMin;
            r.maxStamina = rd.staminaMin;
            r.level = Recruitment.LevelMin(1);
            Recruitment.HiredCount++;
            WorkerAgent a = Crew.Spawn(r, 0);
            PlaceAtHQ(a);
            a.LastSurfaceTime = Clock.SimTime;
            a.Backpack.Clear();
            Crew.StageCollapse(a);
            a.StageHidden = true;
            Dialogue.InjectEvent("new_hire", a);
        }

        /// <summary>
        /// Stage rules: how many workers may be hired after each dig (the crew-size skill: 1, then 2, 3 ...; none before
        /// hiring is unlocked). The crew itself has no cap here, only MaxWorkers.
        /// </summary>
        public int HiresPerRound
        {
            get
            {
                if (stage == null) return int.MaxValue;
                if (Upgrades.Level("crew.recruit") == 0) return 0;
                int hires = Math.Max(1, (int)UpgradeOr("crew.slots", 1f));
                return HiresWithSeal(hires);
            }
        }

        /// <summary>Hires made since the last dig ended (the free starter worker does not count). Saved: a reload gives no extra hires.</summary>
        public int HiresThisRound;

        public int HiresLeftThisRound
        {
            get { return stage == null ? int.MaxValue : Math.Max(0, HiresPerRound - HiresThisRound); }
        }

        /// <summary>What opening stage `number` costs (cents); 0 for the first.</summary>
        public long StageUnlockCost(int number)
        {
            if (ContinuousMining || stage == null || number <= 1)
            { return 0; }
            long[] table = stage.unlockCents;
            if (table == null || table.Length == 0)
            { return 0; }
            int i = number - 2;
            if (i < table.Length)
            { return table[i]; }
            if (stage.unlockGrowthAfter <= 1f)
            { return table[table.Length - 1]; }
            double c = table[table.Length - 1];
            double growth = stage.unlockGrowthAfter;
            for (int k = table.Length; k <= i && c < EconomyPrice.MaxCents; k++)
            {
                c *= growth;
            }
            return EconomyPrice.RoundCents(c);
        }

        /// <summary>The stage after this one is paid for: the next dig goes down into it.</summary>
        public bool NextStageUnlocked
        {
            get { return !FinalStage && StageUnlocked > StageNumber; }
        }

        /// <summary>Between digs, this stage's depth dug and the next one not yet paid for.</summary>
        public bool CanUnlockNextStage
        {
            get { return !ContinuousMining && stage != null && !FinalStage && StagePhase == StagePhase.Hub && StageCleared && !NextStageUnlocked; }
        }

        /// <summary>Pays for the next stage (between digs, once this one is cleared). The next dig goes down into it.</summary>
        public bool UnlockNextStage()
        {
            if (!CanUnlockNextStage)
            { return false; }
            if (!Wallet.TrySpend(StageUnlockCost(StageNumber + 1), SpendKind.Upgrade))
            { return false; }
            StageUnlocked = StageNumber + 1;
            return true;
        }

        /// <summary>
        /// The pickaxe strength stage `number` needs: the hardest breakable ground any stage up to it reaches (its strata,
        /// deposits, magma shells and geodes, read from WorldGen; at least 2, at most 12).
        /// </summary>
        public int StagePower(int number)
        {
            number = Math.Max(1, number);
            while (stagePower.Count <= number)
            {
                int n = stagePower.Count;
                int before = n > 1 ? stagePower[n - 1] : 2;
                int[] table = stage != null ? stage.powers : null;
                int listed = n > 0 && table != null && table.Length > 0 ? table[Math.Min(n, table.Length) - 1] : 2;
                stagePower.Add(n == 0 ? 2 : Math.Max(Math.Max(before, listed), BandPower(StageDepthOf(n - 1), StageDepthOf(n))));
            }
            return stagePower[number];
        }

        private int BandPower(double a, double b)
        {
            WorldGenData g = Defs.WorldGen;
            int h = 2;
            if (g.strata != null)
            {
                double top = 0.0;
                for (int i = 0; i < g.strata.Length; i++)
                {
                    StratumDef s = g.strata[i];
                    if (top < b && s.maxDepth > a)
                    {
                        h = Math.Max(h, HardnessOf(s.material));
                    }
                    top = s.maxDepth;
                }
            }
            if (g.deposits != null)
            {
                for (int i = 0; i < g.deposits.Length; i++)
                {
                    DepositDef d = g.deposits[i];
                    if (d.minDepth < b && d.maxDepth > a)
                    {
                        h = Math.Max(h, HardnessOf(d.material));
                    }
                }
            }
            if (g.magma != null && g.magma.enabled && b > g.magma.minDepth)
            {
                h = Math.Max(h, HardnessOf(g.magma.shell));
            }
            if (g.caves != null && g.caves.enabled && g.caves.geodeChance > 0f && b > g.caves.geodeMinDepth && a < g.caves.geodeMaxDepth)
            {
                h = Math.Max(h, Math.Max(HardnessOf(g.caves.geodeShell), HardnessOf(g.caves.geodeCrystal)));
            }
            return Math.Min(12, h);
        }

        /// <summary>Hardness of a material by key; 0 for an unknown one and for what no pickaxe breaks (99: bridges, magma).</summary>
        private int HardnessOf(string key)
        {
            byte id;
            if (string.IsNullOrEmpty(key) || !Defs.Materials.TryIdOf(key, out id))
            { return 0; }
            MaterialDef m = Defs.Materials.Get(id);
            return m == null || m.Hardness >= 99 ? 0 : m.Hardness;
        }

        internal float CarryDrain(Agent a)
        {
            float rate = UpgradeOr(a.IsPlayer ? "player.carry" : "crew.carry", stage.carryDrainPerSecond);
            if (a is WorkerAgent worker)
            {
                if (worker.IsCartDriver) rate *= 1f - CartDrainDiscount(Crew.DriverRank(worker)) / 100f;
                if (GearMarks(worker,StaffGear.Cart)==2) rate *= .75f;
            }
            return EquippedDrain(rate, a.IsPlayer);
        }

        private void InitStage(BalanceData b)
        {
            stage = b.stage != null && b.stage.enabled ? b.stage : null;
            Fmt.MassDivisor = stage != null ? Math.Max(1, stage.valueDivisor) : 1;
            if (stage == null) return;
            int bands = stage.depths != null ? stage.depths.Length : 0;
            for (int i = 1; i <= bands; i++)
            {
                if (StageDepthOf(i) < b.oilFieldDepthMeters) continue;
                FinalStageNumber = i;
                return;
            }
            double tail = b.oilFieldDepthMeters - StageDepthOf(bands);
            FinalStageNumber = bands + Math.Max(1, (int)Math.Ceiling(tail / Math.Max(1.0, stage.depthStepAfter)));
        }

        private void NewGameStage()
        {
            recovery.Clear();
            shop = new WorkshopSave();
            SignOwned = false;
            ClearSignPlacement();
            StageNumber = 1;
            StageUnlocked = 1;
            StagePhase = StagePhase.Running;
            StageCleared = false;
            LastStageEnd = StageEnd.None;
            StageDeepCellY = 0;
            StageDeepCellX = 0;
            StagePostId = 0;
            StageRuns = 0;
            RestoreCommute(false, false);
            HiresThisRound = 0;
            stageDoneFor = 0f;
            stageEndAsked = false;
            if (stage == null)
            { return; }
            if (ContinuousMining)
            {
                GrantStarterWorker();
                BeginStageRun();
                EnterOffice(StageEnd.None);
            }
            else BeginStageRun();
        }

        /// <summary>Ordinary saves open at the post. An interrupted delivery keeps every bag at its saved position.</summary>
        public void RestoreStage(int number, bool cleared, long deepX, long deepY, int postId, bool pipeInstalled = false, bool keepCargo = false)
        {
            if (stage == null)
            { return; }
            StageNumber = Math.Min(FinalStageNumber, Math.Max(1, number));
            if (!SignPlaced || StageNumber < 6 || SignY >= 0 || SignY < StageFloorCellY ||
                SignX < int.MinValue || SignX > int.MaxValue) ClearSignPlacement();
            // A mine from a longer depth band may have already passed this objective.
            // Preserve actual depth and the paid unlocks without requiring another hit below the new floor.
            StageCleared = cleared || deepY <= StageFloorCellY;
            UnlockBreakthrough();
            StageDeepCellX = deepX;
            StageDeepCellY = deepY;
            StagePostId = postId;
            if (FinalStage)
            {
                StageCleared |= number > FinalStageNumber;
                if (StageCleared && !OilFieldReached) OilFieldReachedAt = Clock.SimTime;
            }
            // Keep the last station when it is playable. If an older mine has a deeper
            // station, re-enter through the nearest existing one above this objective.
            var post = Facilities.Get(postId);
            if (post == null || -post.y >= StageGoalDepth)
            {
                StagePostId = 0;
                double bestDepth = 0;
                foreach (var f in Facilities.All)
                {
                    if (!f.IsSalePoint || -f.y <= bestDepth || -f.y >= StageGoalDepth) continue;
                    StagePostId = f.id;
                    bestDepth = -f.y;
                }
            }
            GoalReached = FinalStage && StageCleared && pipeInstalled;
            shop.dispatch = shop.joined = false;
            Player.StageHidden = false;
            Rights.FloorCellY = StageFloorCellY;
            StagePhase = StagePhase.Hub;
            stageEndAsked = false;
            LastStageEnd = StageEnd.None;
            StageEarnedCents = 0;
            ResetAutoDynamite();
            // A mine saved before the upgrade station was taken away loses it here.
            for (int i = Facilities.All.Count - 1; i >= 0; i--)
            {
                if (Facilities.All[i].kind == FacilityKind.UpgradeTerminal)
                {
                    Facilities.Remove(Facilities.All[i]);
                }
            }
            if (!keepCargo) Player.Backpack.Clear();
            Player.StageOut = false;
            Player.Motor.Sinks = true;
            // RestoreAgent has already positioned the existing player at the saved face.
            // Only BeginStageRun takes the miner to the new shift's departure point.
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                if (!keepCargo) a.Backpack.Clear();
                Crew.StageCollapse(a);
                a.StageHidden = true;
            }
            if (Upgrades.Level("crew.recruit") > 0 && Recruitment.Pending.Count == 0)
            {
                Recruitment.FillStage(stage.resumeCount, Upgrades.Level("crew.talent"), Clock.SimTime);
            }
        }

        /// <summary>A strike landed (pick or dynamite): the deepest cell it took counts toward the goal.</summary>
        private void NoteStageStrike(MiningShape shape, StrikeResult r)
        {
            if (stage == null || r.Removed <= 0 || r.MinCellY >= StageDeepCellY)
            { return; }
            RecordStageDepth(shape.CenterX, r.MinCellY);
        }

        private void RecordStageDepth(long x, long y)
        {
            StageDeepCellY = y;
            StageDeepCellX = x;
            if (!StageCleared && StageDeepCellY <= StageFloorCellY)
            {
                StageCleared = true;
                UnlockBreakthrough();
                // Strikes and real descents through open caves share the same gate.
                // The boundary marks the top of the reservoir. No random vein is required.
                if (!FinalStage) RaiseToast("toast.stage_clear", null);
                else if (!OilFieldReached) OnOilFieldReached();
            }
        }

        // A natural void has no rock to strike at the threshold. Count a
        // miner's crossing only, without inventing a cut, ore or a deeper post.
        private readonly List<(Agent miner, long x)> caveCrossings = new List<(Agent, long)>();
        private bool checkResumedCave;

        private void CheckCaveCrossing(Agent a)
        {
            if (StageCleared || ReturningToPost || (a.IsPlayer && DispatchOnly) ||
                a.StageOut || a.StageHidden || a.Motor.Isolated || !Generator.CavesEnabled ||
                a.StageLastPlacement != a.Motor.PlacementSerial) return;
            long floor = Rights.FloorCellY;
            double line = floor * WorldConstants.CellSize;
            if (a.Motor.Y > line) return;
            bool resume = checkResumedCave && a.StageLastY <= line;
            if (!resume && (a.StageLastY <= line || !a.Motor.MovedThisFrame)) return;
            double fraction = resume ? 0 : (a.StageLastY - line) / (a.StageLastY - a.Motor.Y);
            long x = DMath.CellOfMeters(a.StageLastX + (a.Motor.X - a.StageLastX) * fraction);
            if (!Generator.CaveAt(Generator.CaveRegionX(x), Generator.CaveRegionY(floor), out var cave) ||
                !Generator.InCave(ref cave, x, floor) || !Terrain.IsCaveOpened(cave.Key) ||
                Terrain.IsSolid(x, floor)) return;
            if (resume)
            {
                // A saved trip may predate the crossing rule. Require an
                // unbroken column in the same opened cave, never a sealed room.
                long feet = DMath.CellOfMeters(a.StageLastY);
                if (feet < cave.MinY) return;
                for (long y = feet; y < floor; ++y)
                    if (!Generator.InCave(ref cave, x, y) || Terrain.IsSolid(x, y)) return;
            }
            caveCrossings.Add((a, x));
        }

        private void ResolveCaveCrossings()
        {
            foreach (var crossing in caveCrossings)
            {
                var a = crossing.miner;
                if (a.StageOut || a.StageHidden || a.Motor.PlacementSerial != a.StageLastPlacement ||
                    Magma.Reaches(a.Motor.X, a.Motor.Y)) continue;
                RecordStageDepth(crossing.x, StageFloorCellY);
                break;
            }
            caveCrossings.Clear();
        }

        /// <summary>Start the next dig from the deepest open post.</summary>
        public void StartStage()
        {
            if (stage == null || StagePhase != StagePhase.Hub)
            { return; }
            UnlockBreakthrough();
            if (ContinuousMining)
            {
                if (!TimedShifts || OnShift || BeginWorkShift()) EnterField(false);
                return;
            }
            if (StageCleared && NextStageUnlocked)
            {
                ClearSignPlacement();
                StageNumber++;
                StageCleared = false;
                BuildStagePost();
            }
            hasLeftOffice = true;
            StagePhase = StagePhase.Running;
            BeginStageRun();
        }

        /// <summary>Stage rules: the pickaxe's power, above every ground's hardness and below the never-dug 99.</summary>
        public const int StagePickaxePower = 98;

        /// <summary>The row under the stage's goal depth: everything below it belongs to the next stage and is not dug.</summary>
        public long StageFloorCellY
        {
            get { return -(long)Math.Round(StageGoalDepth * WorldConstants.CellsPerMeter); }
        }

        private void BeginStageRun()
        {
            checkResumedCave = false;
            CartLoads = 0;
            Rights.FloorCellY = StageFloorCellY;
            StageRuns++;
            BeginCrewLife();
            stageDoneFor = 0f;
            stageEndAsked = false;
            LastStageEndIdleWorkers = 0;
            stageEarnedAtStart = Wallet.LifetimeEarnedCents;
            PendingHeartSales = 0;
            StageEarnedCents = 0;
            ApplyAllStats();
            PlayerAgent p = Player;
            p.CancelAll(this);
            p.Backpack.Clear();
            p.Stamina = p.MaxStamina;
            p.StageOut = false;
            ResetAutoDynamite(departing: true);
            int sx;
            int sy;
            StageStartNode(out sx, out sy);
            p.Motor.Isolated = false;
            p.Motor.Sinks = true;
            p.Motor.Teleport(Nav, sx, sy);
            p.RememberStagePosition();
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                a.Backpack.Clear();
                a.Stamina = a.MaxStamina;
                a.StageOut = false;
                a.StageHidden = false;
                a.Motor.Isolated = false;
                a.Motor.Teleport(Nav, sx, sy);
                a.RememberStagePosition();
                Crew.StageBegin(a);
            }
            Paths.ClearCache();
            BeginCart();
            if (StageStarted != null)
            {
                StageStarted();
            }
        }

        /// <summary>Where everyone stands when a dig begins: beside the stage's sale point.</summary>
        private void StageStartNode(out int rx, out int ry)
        {
            Facility f = StageSalePoint;
            double x = f != null ? f.x + (f.kind == FacilityKind.HQ ? 5.4 : 1.6) : 5.4;
            double y = f != null ? f.y : 0.0;
            int nx;
            int ny;
            Nav.NodeOfFoot(x, y, out nx, out ny);
            if (!Nav.FindNearestValid(nx, ny, 60, out rx, out ry))
            {
                rx = nx;
                ry = ny;
            }
            // A mined-out platform edge still counts as a valid grip. After
            // an accident it must not drop the next shift into the same hole
            // before anyone has issued a command. Use existing footing only.
            if (f != null && f.kind == FacilityKind.Outpost && !Nav.HasGround(rx, ry) &&
                hazardStage == StageNumber && Clock.SimTime < avoidHeatUntil &&
                Math.Abs(Nav.FootOf(rx, ry).x - (hazardX + .5) * WorldConstants.CellSize) <= Defs.Balance.agentWidthMeters)
            {
                Nav.NodeOfFoot(f.x, f.y, out int center, out int level);
                for (int i = nx; i >= center; --i)
                {
                    if (!Nav.HasGround(i, level)) continue;
                    rx = i;
                    ry = level;
                    break;
                }
            }
        }

        // All candidate rooms must contain the actual shaft. The nearest melt on either
        // side therefore bounds every possible centre. Scan that span once, including
        // the slab and one intact cell between the excavation and the melt.
        private bool TryStagePostSite(ref long centre, long half, long bottom, long top, out bool tidy)
        {
            tidy = true;
            if (!Generator.MagmaEnabled) return true;
            long shaft = StageDeepCellX;
            long min = shaft - half + 1, max = shaft + half;
            // The normal edge sweep can also remove loose rock outside the room.
            int margin = Math.Max(Mining.SweepMarginCells, Mining.SweepThinCells + 2) + 2;
            long left = min - half - margin, right = max + half - 1 + margin;
            byte hot = Generator.MagmaMaterial;
            for (long y = bottom - 1; y <= top + margin;)
            {
                long endY = Math.Min(y | WorldConstants.ChunkMask, top + margin);
                for (long x = left; x <= right;)
                {
                    long endX = Math.Min(x | WorldConstants.ChunkMask, right);
                    ChunkCoord cc = ChunkCoord.FromCell(x, y);
                    // The generator is only a broad filter. Melt can have moved or crusted in a saved mine.
                    if (Terrain.IsModified(cc) || Generator.RectMayHaveMagma(x, y, endX, endY))
                    {
                        TerrainChunk chunk = Terrain.EnsureLoaded(cc);
                        if (!chunk.AllAir && chunk.Histogram[hot] != 0)
                        {
                            for (long py = y; py <= endY; ++py)
                            {
                                int row = (int)(py & WorldConstants.ChunkMask) << WorldConstants.ChunkShift;
                                for (long px = x; px <= endX; ++px)
                                {
                                    if (chunk.Cells[row | (int)(px & WorldConstants.ChunkMask)] != hot) continue;
                                    if (px >= centre - half - margin && px < centre + half + margin) tidy = false;
                                    if (py > top + 1) continue;
                                    if (px <= shaft) min = Math.Max(min, px + half + 2);
                                    else max = Math.Min(max, px - half - 1);
                                    if (min > max) return false;
                                }
                            }
                        }
                    }
                    x = endX + 1;
                }
                y = endY + 1;
            }
            const int step = WorldConstants.NavCellSize;
            min = -DMath.FloorDiv(-min, step) * step;
            max = DMath.FloorDiv(max, step) * step;
            if (min > max) return false;
            centre = Math.Max(min, Math.Min(max, centre));
            return true;
        }

        /// <summary>
        /// The next stage's sale point: a room across the dug column at the depth of the goal just reached, with a floor
        /// laid under it (the pit below stays as it was dug).
        /// </summary>
        private void BuildStagePost()
        {
            double depth = StageBaseDepth;
            double cx = Math.Round(StageDeepCellX * WorldConstants.CellSize * 10.0) / 10.0;
            long half = (long)Math.Round(stage.platformWidthMeters * 0.5 * WorldConstants.CellsPerMeter);
            long centre = (long)Math.Round(cx * WorldConstants.CellsPerMeter);
            long floorY = -(long)Math.Round(depth * WorldConstants.CellsPerMeter);
            long top = floorY + (long)Math.Round(stage.platformHeightMeters * WorldConstants.CellsPerMeter) - 1;
            long thick = Math.Max(10L, (long)Math.Round(stage.platformFloorMeters * WorldConstants.CellsPerMeter));
            if (!TryStagePostSite(ref centre, half, floorY - thick, top, out bool tidy))
            {
                // The new depth is unlocked. Keep the previous station and shaft intact
                // instead of opening the seam or trying to build again on every shift.
                Paths.ClearCache();
                Crew.ClearWorkFront();
                return;
            }
            cx = (double)centre / WorldConstants.CellsPerMeter;
            if (tidy) ExcavateAndTidy(centre - half, floorY, centre + half - 1, Math.Min(-1L, top));
            else Excavate(centre - half, floorY, centre + half - 1, Math.Min(-1L, top));
            byte mat = Generator.MaterialAt(centre - half - 4, floorY - thick - 4);
            if (mat == WorldConstants.Air || mat == Generator.MagmaMaterial)
            {
                mat = Defs.Materials.IdOf("Stone");
            }
            Terrain.BeginBatch();
            try
            {
            for (long y = floorY - thick; !ContinuousMining && y < floorY; y++)
                {
                    for (long x = centre - half; x < centre + half; x++)
                    {
                        Terrain.SetCell(x, y, mat);
                    }
                }
            }
            finally
            {
                Terrain.EndBatch();
            }
            Facility f = Facilities.Add(FacilityKind.Outpost, cx - 1.2, -depth, Defs.Balance.outpostWidthMeters * 0.5 - 0.2, 0, 0);
            f.lastSaleAt = Math.Max(1e-3, Clock.SimTime);
            Facilities.Add(FacilityKind.WorkLamp, cx + 1.0, -depth, 0.2, 0, 0);
            StagePostId = f.id;
            RestoreFoundations();
            BuildStarterGallery(centre, floorY);
            Paths.ClearCache();
            // A new stage starts from its own sale point: the places where the stage above was dug are no front any more.
            Crew.ClearWorkFront();
        }

        /// <summary>Resolve committed work, then settle the whole shift in place.</summary>
        public void RequestStageEnd()
        {
            if (stage == null || StagePhase != StagePhase.Running || stageEndAsked) return;
            PrepareReturn();
        }

        public bool PlayerAtStageSalePoint
        {
            get { return Facilities.SalePointAtFoot(Player.Motor.X, Player.Motor.Y) != null; }
        }

        /// <summary>The melt reached a character: it falls where it stands, what it carried is gone, nobody is lost for good.</summary>
        public void CollapseInStage(Agent a)
        {
            if (a.StageOut)
            { return; }
            MarkCrewHazard(a);
            a.StageOut = true;
            a.Backpack.Clear();
            a.Stamina = 0f;
            a.CancelSwingBeforeImpact();
            WorkerAgent wa = a as WorkerAgent;
            if (wa != null)
            {
                Crew.StageCollapse(wa);
                if (ContinuousMining) BeginRecovery(wa);
                RaiseToast("toast.stage_down", wa.Name(Defs.Loc.IsKorean));
                return;
            }
            Player.CancelAll(this);
            if (ContinuousMining) EnterOffice(StageEnd.Collapsed);
            else EndStage(StageEnd.Collapsed);
        }

        private static bool StageSpent(Agent a)
        {
            return a.StageOut || (!a.HasStaminaForStrike && a.Backpack.IsEmpty && !a.IsSwinging && a.Job == null);
        }

        /// <summary>
        /// A worker the dig no longer waits for: spent, or out of work for good (stamina left, nothing carried, no ground
        /// it can find or reach for stage.noWorkEndSeconds). One that walks, searches, waits for a route or carries
        /// anything is never done.
        /// </summary>
        private bool StageWorkerDone(WorkerAgent a)
        {
            if (StageSpent(a))
            { return true; }
            float wait = stage.noWorkEndSeconds > 0f ? stage.noWorkEndSeconds : 60f;
            return Crew.OutOfWork(a, wait);
        }

        /// <summary>Workers that had stamina left when the last dig closed by itself (they had no work): 0 when everyone was spent.</summary>
        public int LastStageEndIdleWorkers;

        private void TickStage(float dt)
        {
            if (ContinuousMining) { TickContinuousStage(); return; }
            if (stage == null || StagePhase != StagePhase.Running)
            { return; }
            Rights.FloorCellY = StageFloorCellY;
            StageEarnedCents = Wallet.LifetimeEarnedCents - stageEarnedAtStart;
            caveCrossings.Clear();
            PlayerAgent p = Player;
            DrainCarrying(p, dt);
            if (!ReturningToPost && !p.Backpack.IsEmpty && !p.IsSwinging && p.Job==null)
            {
                // A resumed full bag or the last point spent walking must
                // also settle without requiring another strike.
                if (p.Backpack.IsFull || !p.HasStaminaForStrike) SettleFieldBag();
                else if (PlayerAtStageSalePoint) SellBackpack(p,StageSalePoint);
            }
            // My miner decides for itself: while it has stamina or a load the dig stays open, whatever the crew does.
            bool all = StageSpent(p) && Dynamites.Count == 0;
            int idle = 0;
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                DrainCarrying(a, dt);
                bool done = StageWorkerDone(a);
                all &= done;
                if (done && !StageSpent(a))
                {
                    idle++;
                }
            }
            checkResumedCave = false;
            if (stageEndAsked)
            {
                if (CanCompleteReturn()) EndStage(StageEnd.Returned);
                return;
            }
            stageDoneFor = all ? stageDoneFor + dt : 0f;
            if (all && stageDoneFor >= stage.endDelaySeconds)
            {
                // Nobody done carries anything (spent means an empty backpack, out of work as well): closing loses no load.
                LastStageEndIdleWorkers = idle;
                EndStage(StageEnd.Exhausted);
            }
        }

        /// <summary>The carrying cost is a fixed rate for any nonempty load, even above 100%.</summary>
        private void DrainCarrying(Agent a, float dt)
        {
            double x = a.Motor.X;
            double y = a.Motor.Y;
            bool moved = Math.Abs(x - a.StageLastX) > 1e-4 || Math.Abs(y - a.StageLastY) > 1e-4;
            if (y < a.StageLastY || checkResumedCave) CheckCaveCrossing(a);
            a.RememberStagePosition();
            if (ContinuousMining || !moved || a.StageOut || a.Backpack.IsEmpty || a.Stamina <= 0f)
            { return; }
            a.Stamina = Math.Max(0f, a.Stamina - CarryDrain(a) * dt);
        }

        private void EndStage(StageEnd why)
        {
            if (StagePhase != StagePhase.Running)
            { return; }
            if (why == StageEnd.Returned) SettleShiftBags();
            stageEndAsked = false;
            StagePhase = StagePhase.Hub;
            LastStageEnd = why;
            FinishCart();
            FinishSupplies();
            // A stick still in the air does not wait for the next dig.
            ResetAutoDynamite();
            StageEarnedCents = Wallet.LifetimeEarnedCents - stageEarnedAtStart;
            Player.CancelAll(this);
            Player.EndStageActions();
            Player.StrikeLockUntil = double.NegativeInfinity;
            // The final sale is already committed on voluntary return.
            Player.Backpack.Clear();
            // The hub looks at the actual last position, including a stop between nodes.
            Player.StageOut = false;
            Player.Motor.Isolated = false;
            Player.Motor.Stop(this, Player);
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                a.Backpack.Clear();
                Crew.StageCollapse(a);
                a.StageHidden = true;
            }
            // Every dig that ends opens a new round of hiring: a fresh pile of resumes and the full number of hires.
            HiresThisRound = 0;
            if (Upgrades.Level("crew.recruit") > 0)
            {
                Recruitment.FillStage(stage.resumeCount, Upgrades.Level("crew.talent"), Clock.SimTime);
            }
            if (StageEnded != null)
            {
                StageEnded(why);
            }
        }
    }
}
