using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>
    /// The whole simulation (no MonoBehaviour). The scene bootstrap owns one instance and presentation reads from it.
    /// Tests construct it directly with the same data files.
    /// </summary>
    public sealed partial class GameWorld
    {
        public readonly GameDefinitions Defs;
        public readonly ulong Seed;
        public readonly SimulationClock Clock = new SimulationClock();
        public readonly WorldGenerator Generator;
        public readonly TerrainStore Terrain;
        public readonly NavGrid Nav;
        public readonly PathEngine Engine;
        public readonly HierarchicalPlanner Hierarchy;
        public readonly PathScheduler Paths;
        /// <summary>The one mining eligibility rule (player hardness, worker level tier and stratum).</summary>
        public readonly MiningRights Rights;
        /// <summary>Worker levels and XP: the only writer of a worker's level, fed by its own sales.</summary>
        public readonly Progression Progression;
        public readonly MiningService Mining;
        public readonly Wallet Wallet = new Wallet();
        public readonly SaleService Sales;
        public readonly OreMarket Market;
        public readonly UpgradeService Upgrades;
        /// <summary>Hard-rock swing timing and the crew.power sale gate (WP6u).</summary>
        public readonly HardRockService HardRock;
        /// <summary>Running costs: wages, sale point upkeep (Balance.json "economy").</summary>
        public readonly UpkeepService Upkeep;
        public readonly FacilityManager Facilities = new FacilityManager();
        public readonly PlayerAgent Player = new PlayerAgent();
        public readonly CrewManager Crew;
        /// <summary>Shared ray hits for job evaluation (per stand node, dropped on nearby terrain edits).</summary>
        public readonly JobRayCache JobRays;
        public readonly RecruitmentService Recruitment;
        public readonly EnvironmentState Environment;
        public readonly ConversationDirector Dialogue;
        public readonly MagmaSim Magma;
        /// <summary>Player interventions (counted for the before/after-automation comparison).</summary>
        public readonly InterventionCounter Interventions = new InterventionCounter();

        public string PlayerToolId = "pickaxe";
        public long MaxMinedDepthCells;
        /// <summary>
        /// The dig front: the column (cell x) where the deepest cell of the mine was mined. Workers on free work gather
        /// around it (Balance.workerAutoSiteBias), so a crew left alone takes one pit down instead of scraping the whole
        /// surface. HasFront is false until something has been mined (and for saves from before this was kept).
        /// </summary>
        public long FrontCellX;
        public bool HasFront;
        /// <summary>Half the width of the ground around the front that counts as 'at the front': it grows with the crew.</summary>
        public double FrontHalfMeters = 0.85;
        private int frontCrewCount = -1;
        /// <summary>
        /// Cells of crew strikes that hit rock their tools could not break, since the start. Workers have no hardness gate
        /// any more (D9 N9): only the player's power and infrastructure digs use it, so this stays 0 (WP2b reads LevelBlocked).
        /// </summary>
        public long CrewHardBlockedTotal;
        /// <summary>Cells of crew strikes their level did not allow yet (material or stratum tier), since the start.</summary>
        public long CrewLevelBlockedTotal;
        /// <summary>Crew strikes that broke nothing because of the level (a large tool's neighbours alone do not count).</summary>
        public long CrewLevelBlockedStrikes;
        public double MaxReachedDepthMeters;
        public bool GoalReached;
        /// <summary>The oil field (유전, oilFieldDepthMeters): first mined cell that deep (game time, -1 = not yet).</summary>
        public double OilFieldReachedAt = -1;
        /// <summary>First sale of crude oil (game time, -1 = not yet): the crew mined the oil field and sold its oil.</summary>
        public double OilFirstSoldAt = -1;
        /// <summary>Oil field cells sold (crude oil and oil shale) and crude oil cells alone.</summary>
        public long OilCellsSold;
        public long CrudeCellsSold;
        public event Action OilFieldReachedEvent;
        public event Action OilSoldEvent;
        private byte crudeId = 255;
        private byte shaleId = 255;
        public bool DevToolsUsed;
        public long FrameCount;
        public double PathMsTotal;
        public double PathMsLastTick;
        private int goalFieldFacilitiesVersion = int.MinValue;
        private Func<int, int, bool> anySalePointTest;

        public event Action<Agent, MiningShape, StrikeResult> Struck;
        public event Action<Agent, SaleReceipt, Facility> Sold;
        public event Action<string, string> Toast;
        public event Action GoalReachedEvent;
        public event Action StatsChanged;

        // ------------------------------------------------------------------ facility foundations

        private readonly List<long> foundationRects = new List<long>();
        private readonly List<long> protectedRects = new List<long>();
        /// <summary>
        /// Foundation rects found whole by the last RestoreFoundations (x0, y0, x1, y1, stamp of the chunks under them): a rect
        /// whose chunks did not change since is skipped (foundations are protected, so only digging by a build can open
        /// them). Every build calls RestoreFoundations; walking all foundation cells each time cost ~10 ms per build
        /// in a deep mine with many sale points.
        /// </summary>
        private readonly List<long> verifiedFoundations = new List<long>();
        private int foundationVersion = -1;
        /// <summary>Cells of ground put back under facilities so far (saves made before foundations existed).</summary>
        public long FoundationCellsRestored;

        public GameWorld(GameDefinitions defs, ulong seed, bool continuousMining = false)
        {
            Defs = defs;
            Seed = seed;
            BalanceData b = defs.Balance;
            Clock.EnvironmentMinutesPerRealSecond = b.environmentMinutesPerRealSecond;
            Generator = new WorldGenerator(seed, defs.WorldGen, defs.Materials);
            Rights = new MiningRights(defs.Progression, defs.Materials, Generator);
            Progression = new Progression(this, defs.Progression);
            Terrain = new TerrainStore(Generator, defs.Materials.Count);
            InitStage(b);
            ContinuousMining = continuousMining && stage != null;
            // Stage rules let a character through much smaller holes; its picture keeps its size.
            int wNav = Math.Max(1, (int)Math.Round((stage != null ? stage.fitWidthMeters : b.agentWidthMeters) / WorldConstants.NavCellMeters));
            int hNav = Math.Max(1, (int)Math.Round((stage != null ? stage.fitHeightMeters : b.agentHeightMeters) / WorldConstants.NavCellMeters));
            Nav = new NavGrid(Terrain, wNav, hNav);
            Nav.OpenIsFrame = b.frameEverywhere;
            if (b.aiJumpEdges)
            {
                // Jump edges of the path graph (WP5): same physics as Space.
                Nav.Jumps = new JumpEdgeRules(b.JumpCfg, b.jumpPlanMaxDropMeters, wNav, hNav);
                Nav.Jumps.Attach(Nav);
            }
            Engine = new PathEngine(Nav);
            Engine.Gravity = b.gravity;
            Engine.MaxFallSpeed = b.maxFallSpeed;
            Hierarchy = new HierarchicalPlanner(Nav, Engine, b.playerMoveSpeed * MovementSpeedFactor, b.climbSpeedFactor);
            Paths = new PathScheduler(Engine, Nav, Hierarchy);
            Paths.BudgetPerFrame = b.pathExpansionsPerFrame;
            Mining = new MiningService(Terrain, defs.Materials, Rights);
            Mining.IsDirectFind = IsDirectFind;
            Mining.SweepThinCells = b.sweepThinCells;
            Mining.SweepMarginCells = b.sweepMarginCells;
            Sales = new SaleService(defs.Materials, Wallet);
            Market = new OreMarket(defs.Materials, seed);
            Upgrades = new UpgradeService(defs, Wallet, ContinuousMining);
            HardRock = new HardRockService(this);
            Upgrades.EffectGate = HardRock;
            HardRock.Configure(b.workerHardStepPermille, b.workerHardCapPermille, b.workerHardRepayPermille, b.workerHardDebtCapPermille, b.workerHardSellMinPermille, b.workerHardSampleMinCells);
            Crew = new CrewManager(this);
            JobRays = new JobRayCache(Terrain);
            Crew.TileCells = Math.Max(10, b.workerReservationTileCells);
            Magma = new MagmaSim(this, defs.WorldGen != null ? defs.WorldGen.magma : null);
            Upkeep = new UpkeepService(this);
            Recruitment = new RecruitmentService(defs, seed);
            Environment = new EnvironmentState(seed);
            Environment.SunriseHour = b.sunriseHour;
            Environment.SunsetHour = b.sunsetHour;
            using (StartupProfiler.Measure(ProfScope.DialogueCompile))
            {
                Dialogue = new ConversationDirector(this, seed);
            }
            Player.Id = 1;
            Player.NameKo = "사장님";
            Player.NameEn = "Boss";
            Player.Variant = 0;
            Player.Backpack = new Backpack(defs.Materials.Count, b.playerBackpackGrams);
            Player.QueueLimit = b.playerQueueLimit;
            Upgrades.Purchased += OnUpgradePurchased;
            Crew.WorkerLeavingToUnload += a => Dialogue.InjectEvent("leave_unload", a);
            Crew.WorkerArrivedFromSale += a => Dialogue.InjectEvent("arrival", a);
            Crew.WorkerRescued += (a, reason) => RaiseToast("toast.rescued", a.Name(Defs.Loc.IsKorean));
            Crew.ZoneReleased += (a, reason) =>
            {
                // Areas the director gave end all the time (the shaft goes down step by step): no toast for those.
                if (!a.Directed)
                {
                    RaiseToast("toast.zone_" + reason, a.Name(Defs.Loc.IsKorean));
                }
            };
            Crew.WorkerDismissed += a => RaiseToast("toast.dismissed", a.Name(Defs.Loc.IsKorean));
            Recruitment.ResumeArrived += r => RaiseToast("toast.resume", r.Name(Defs.ResumeText, Defs.Loc.IsKorean));
        }

        // ------------------------------------------------------------------ setup

        public void NewGame(ulong relicSeed = 0)
        {
            BalanceData b = Defs.Balance;
            Clock.SimTime = 0;
            Clock.GameMinutes = b.startHour * 60.0;
            // The continuous campaign starts solo. Historical modes use their original endowment.
            Wallet.Set(ContinuousMining ? 0 : b.startingMoneyCents, 0, 0);
            Facilities.Clear();
            Facilities.Add(FacilityKind.HQ, 0.0, 0.0, 2.0, 0, 0);
            // Stage rules buy skills on the screen between digs: no upgrade station stands on the surface.
            if (stage == null)
            {
                Facilities.Add(FacilityKind.UpgradeTerminal, 3.4, 0.0, 0.9, 0, 0);
            }
            Facilities.Add(FacilityKind.SupplyCrate, -2.6, 0.0, 0.3, 0, 0);
            ClearBridges();
            UpdateFoundationRects();
            RestoreRelics(null, relicSeed);
            RestoreColony(null);
            RestoreExploration(null);
            RestoreMineLamp(null);
            RestoreLegacyTool(-1);
            RestoreDigProgress(null);
            RestoreCrewLife(null);
            RestoreDraws(null);
            RestoreSupplies(null,false);
            RestoreBathhouse(null);
            ApplyAllStats();
            Player.Stamina = Player.MaxStamina;
            int sx;
            int sy;
            // Beside the camp, not on it: the ground under the facilities is their foundation and cannot be dug.
            Nav.NodeOfFoot(5.4, 0.0, out sx, out sy);
            Player.Motor.PlaceAt(Nav, sx, 0);
            Player.LastSurfaceTime = 0;
            Environment.Update(Clock.GameMinutes);
            Interventions.Clear();
            GoalReached = false;
            OilFieldReachedAt = -1;
            OilFirstSoldAt = -1;
            OilCellsSold = 0;
            CrudeCellsSold = 0;
            Progression.ResetMarkers(0);
            verifiedFoundations.Clear();
            ResetShiftCalendar();
            NewGameStage();
        }

        /// <summary>A player input that manages the mine (build, zone, order, hire...): counted for the automation comparison.</summary>
        public void NoteIntervention(InterventionKind k)
        {
            Interventions.Note(k, Clock.SimTime);
        }

        // ------------------------------------------------------------------ tick

        public void Tick(float dt)
        {
            if (dt <= 0f || (TimedShifts && !OnShift))
            { return; }
            FrameCount++;
            // The root and the animation sample the same pair of simulation steps.
            Player.CaptureDrawState();
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                Crew.Workers[i].CaptureDrawState();
            }
            if (Crew.Count != frontCrewCount)
            {
                frontCrewCount = Crew.Count;
                FrontHalfMeters = 0.6 + 0.25 * Math.Sqrt(Crew.Count);
            }
            if (stage != null && !MineRunning)
            { return; }
            if (ProtectionStale)
            {
                // A facility was added or removed without going through the build methods (debug tools).
                UpdateFoundationRects();
            }
            Clock.AdvanceExact(dt);
            double now = Clock.SimTime;
            SyncEconomy();
            Upkeep.Tick(now);
            Terrain.Now = now;
            Paths.Now = now;
            UpdateFieldExtent();
            using (StartupProfiler.Measure(ProfScope.SimTerrainIntegrate))
            {
                Terrain.IntegrateCompleted(12);
            }
            Environment.Update(Clock.GameMinutes);
            using (StartupProfiler.Measure(ProfScope.SimAgents))
            {
                if (!DispatchOnly)
                {
                    if (ReturningToPost) TickPlayerReturn(dt);
                    else Player.Tick(this, dt);
                    UpdateSurfaceFlag(Player);
                    UpdateProgress();
                }
            }
            using (StartupProfiler.Measure(ProfScope.SimCrew))
            {
                if (!ContinuousMining && ReturningToPost) Crew.TickReturn(dt);
                else
                {
                    TickCrewLife(dt);
                    Crew.Tick(dt);
                }
                TickColony(dt);
                TickExploration(dt);
                for (int i = 0; i < Crew.Workers.Count; i++)
                {
                    UpdateSurfaceFlag(Crew.Workers[i]);
                }
            }
            using (StartupProfiler.Measure(ProfScope.SimDirector))
            {
                if (stage != null)
                {
                    TickDynamite(dt);
                    ClaimRevealedRelics();
                    TickStage(dt);
                    if (!MineRunning)
                    { return; }
                }
            }
            using (StartupProfiler.Measure(ProfScope.SimMagma))
            {
                Magma.Tick(now);
            }
            // A collapse on the crossing step takes precedence over progress.
            if (caveCrossings.Count != 0 && MineRunning && !StageCleared)
                ResolveCaveCrossings();
            if (ContinuousMining) UpdateContinuousMine();
            StartupProfiler.Scope pathsScope = StartupProfiler.Measure(ProfScope.SimPaths);
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Paths.Tick();
            // Memory stays bounded on long sessions: rarely used nav chunks and planner clusters are dropped (rebuilt on demand).
            // Ages are counted in sim time (0.1 s), so the protection window does not depend on the frame rate.
            int ageNow = (int)(now * 10.0);
            Nav.Epoch = ageNow;
            Hierarchy.AgeClock = ageNow;
            Nav.EvictChunks(1024);
            Hierarchy.EvictClusters(256);
            PathMsLastTick = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            PathMsTotal += PathMsLastTick;
            pathsScope.Dispose();
            if (stage == null)
            {
                Recruitment.Tick(now, UpgradeOr("crew.resumeRate", 1f), Upgrades.Level("crew.talent"));
            }
            using (StartupProfiler.Measure(ProfScope.SimDialogue))
            {
                Dialogue.Tick(dt);
            }
            if (FrameCount % 300 == 0)
            {
                Terrain.EvictPristine(now - 20.0, null);
            }
        }

        private void UpdateSurfaceFlag(Agent a)
        {
            a.OnSurface = a.Motor.Y >= -0.5;
            if (a.OnSurface)
            {
                a.LastSurfaceTime = Clock.SimTime;
            }
        }

        private void UpdateProgress()
        {
            double depth = Player.DepthMeters;
            if (depth > MaxReachedDepthMeters)
            {
                MaxReachedDepthMeters = depth;
            }
            if (!StageRules && !GoalReached && Player.Motor.Y <= -WorldConstants.TargetDepthMeters && !Player.Motor.Airborne)
            {
                GoalReached = true;
                if (GoalReachedEvent != null)
                {
                    GoalReachedEvent();
                }
            }
        }

        public void RaiseToast(string key, string arg)
        {
            if (Toast != null)
            {
                Toast(key, arg);
            }
        }
    }
}
