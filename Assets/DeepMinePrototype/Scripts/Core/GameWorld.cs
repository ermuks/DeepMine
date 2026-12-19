using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum RecallResult
    {
        Done,
        /// <summary>Not bought yet.</summary>
        Locked,
        /// <summary>Already standing at the camp with nothing to do: pressing again changes nothing.</summary>
        AtCamp,
        /// <summary>Unloading at a sale point: the sale finishes first.</summary>
        Busy
    }

    /// <summary>Why the last Hire call returned null (None after a hire).</summary>
    public enum HireRefusal
    {
        None,
        NotPending,
        NoRoom,
        CannotAfford,
        /// <summary>The price the caller showed is no longer the price (the crew changed): nothing was paid.</summary>
        PriceChanged
    }

    /// <summary>What hiring a resume gives (value type): the same numbers the hired worker gets, and the price charged.</summary>
    public struct HirePreview
    {
        public int Level;
        public int Tier;
        public float MineRate;
        public float WalkSpeedMps;
        public float ClimbSpeedMps;
        public float MaxStamina;
        public long BackpackGrams;
        public long CostCents;
    }

    public struct OutpostPlan
    {
        public double X;
        public double Y;
        public long Cost;
        public bool Valid;
        public string ReasonKey;
        /// <summary>Ground (10 cm cells) the outpost digs out of its own space when built, and the fee for it (part of Cost, not refunded).</summary>
        public int DigNavCells;
        public long DigCost;
    }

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
        /// <summary>No longer fed (workers have no hardness gate): the "too hard" hint stays quiet until WP2b reroutes it to levels.</summary>
        private long crewHardBlocked;
        /// <summary>
        /// Cells of crew strikes that hit rock their tools could not break, since the start. Workers have no hardness gate
        /// any more (D9 N9): only the player's power and infrastructure digs use it, so this stays 0 (WP2b reads LevelBlocked).
        /// </summary>
        public long CrewHardBlockedTotal;
        /// <summary>Cells of crew strikes their level did not allow yet (material or stratum tier), since the start.</summary>
        public long CrewLevelBlockedTotal;
        /// <summary>Crew strikes that broke nothing because of the level (a large tool's neighbours alone do not count).</summary>
        public long CrewLevelBlockedStrikes;
        private double crewHardCheckAt = 60.0;
        private double crewHardToastAt;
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
            Upgrades = new UpgradeService(defs, Wallet);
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
            Wallet.Set(b.startingMoneyCents, 0, 0);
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
            NewGameStage();
        }

        /// <summary>A player input that manages the mine (build, zone, order, hire...): counted for the automation comparison.</summary>
        public void NoteIntervention(InterventionKind k)
        {
            Interventions.Note(k, Clock.SimTime);
        }

        // ------------------------------------------------------------------ stats

        public void ApplyAllStats()
        {
            ApplyPlayerStats();
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                ApplyWorkerStats(Crew.Workers[i]);
            }
            if (Upgrades.Level("crew.recruit") > 0)
            {
                Recruitment.Unlock(Clock.SimTime);
            }
            if (StatsChanged != null)
            {
                StatsChanged();
            }
        }

        private float UpgradeOr(string id, float fallback)
        {
            return Defs.GetUpgrade(id) != null ? Upgrades.Value(id) : fallback;
        }

        /// <summary>The fastest game speed the player has unlocked (economy.speed): x1 in a new game, up to x10.</summary>
        public int UnlockedSpeed
        {
            get { return Math.Max(1, (int)UpgradeOr("economy.speed", 1f)); }
        }

        // Never bake the stage pace into saved resume rolls or upgrade levels.
        public float MovementSpeedFactor => stage != null && stage.movementSpeedFactor > 0f ? stage.movementSpeedFactor : 1f;

        public void ApplyPlayerStats()
        {
            BalanceData b = Defs.Balance;
            PlayerAgent p = Player;
            p.WalkSpeed = UpgradeOr("player.moveSpeed", b.playerMoveSpeed) * MovementSpeedFactor;
            p.ClimbSpeed = p.WalkSpeed * b.climbSpeedFactor * TrainingClimb(climbTraining);
            p.MineRate = EquippedRate(UpgradeOr("player.mineRate", b.playerMineRate));
            p.MaxStamina = EquippedStamina(UpgradeOr("player.maxStamina", b.playerMaxStamina));
            p.StaminaRegen = stage != null ? 0f : UpgradeOr("player.staminaRegen", b.staminaRegenPerSecond);
            p.StaminaPerStrike = b.staminaPerStrike * TrainingPickCost(pickRelief);
            p.WalkSpeed = EquippedWalk(p.WalkSpeed);
            if (HasRelic(RelicCatalog.Hook)) p.ClimbSpeed *= 1.5f;
            p.ClimbSpeed *= RushRate;
            p.StageGate = stage != null;
            p.ContinuousWork = ContinuousMining;
            if (ContinuousMining) p.Stamina = p.MaxStamina;
            if (!IsToolOwned(PlayerToolId))
            {
                PlayerToolId = "pickaxe";
            }
            p.ToolId = PlayerToolId;
            ToolDef tool = Defs.GetTool(p.ToolId);
            // Stage rules: no strength at all. The pickaxe breaks any ground (not a bridge or magma, 99); what it may dig is
            // the stage's depth, kept by the floor (MiningRights.FloorCellY) that the next stage's unlock lowers.
            int power = stage != null ? StagePickaxePower : (int)UpgradeOr("player.power", 3);
            p.Power = power + (tool != null ? tool.powerBonus : 0);
            p.RangeLevel = PlayerRange(Upgrades.Level("player.range"));
            p.Backpack.CapacityGrams = (long)UpgradeOr("player.backpack", b.playerBackpackGrams) * (stage != null ? Math.Max(1, stage.valueDivisor) : 1);
            p.Backpack.CapacityGrams = EquippedCapacity(p.Backpack.CapacityGrams, true);
            OutpostGear(p);
            ApplySupplies(p);
            p.AutoReturnUnlocked = Upgrades.Level("player.autoReturn") > 0;
            p.RecallUnlocked = Upgrades.Level("player.recall") > 0;
            if (p.Stamina > p.MaxStamina)
            {
                p.Stamina = p.MaxStamina;
            }
        }

        public string CrewToolId
        {
            get
            {
                string best = "pickaxe";
                for (int i = 0; i < Defs.Tools.Length; i++)
                {
                    ToolDef t = Defs.Tools[i];
                    if (t.crewUsable && IsToolOwned(t.id))
                    {
                        best = t.id;
                    }
                }
                return best;
            }
        }

        public void ApplyWorkerStats(WorkerAgent a)
        {
            BalanceData b = Defs.Balance;
            HirePreview s = TrainedStats(a);
            a.WalkSpeed = s.WalkSpeedMps;
            a.ClimbSpeed = s.ClimbSpeedMps;
            a.MineRate = s.MineRate;
            a.MaxStamina = s.MaxStamina;
            a.StaminaRegen = stage != null ? 0f : UpgradeOr("crew.staminaRegen", b.staminaRegenPerSecond);
            a.StaminaPerStrike = b.staminaPerStrike;
            a.ToolId = CrewToolId;
            // Power never gates workers (D9 N9, levels do): it is the hard-rock efficiency HardRockService reads (WP6u).
            a.Power = CrewLegacyPower();
            a.StageGate = stage != null;
            a.ContinuousWork = ContinuousMining;
            if (ContinuousMining) a.Stamina = a.MaxStamina;
            a.RangeLevel = BonusRange(Upgrades.Level("crew.range"), false);
            a.Backpack.CapacityGrams = s.BackpackGrams * (stage != null ? Math.Max(1, stage.valueDivisor) : 1);
            if (a.IsCartDriver) a.Backpack.CapacityGrams = Crew.CartCapacity(a, a.Backpack.CapacityGrams);
            ApplySupplies(a);
        }

        /// <summary>
        /// Every worker stat that depends on the resume (and the crew upgrades), in one place: ApplyWorkerStats and
        /// PreviewHire both read it, so a shown stat is the hired worker's stat (spec 4, RC-4). New resume or level
        /// dependent stats (WP4a jump, WP6u) belong here.
        /// </summary>
        private HirePreview WorkerStatsOf(Resume r)
        {
            BalanceData b = Defs.Balance;
            HirePreview s = new HirePreview();
            // Apply the same stage pace to current workers and hiring previews.
            // Skip the round trip through permille for unupgraded gear.
            float moveGear = UpgradeOr("crew.moveSpeed", 1000f);
            s.WalkSpeedMps = (moveGear == 1000f ? r.MoveSpeedMps : r.MoveSpeedMps * moveGear / 1000f) * MovementSpeedFactor;
            s.ClimbSpeedMps = s.WalkSpeedMps * b.climbSpeedFactor;
            s.MineRate = r.mineRate * UpgradeOr("crew.mineRate", 1000f) / 1000f;
            s.MaxStamina = r.maxStamina;
            s.BackpackGrams = EquippedCapacity((long)UpgradeOr("crew.backpack", b.workerBackpackGrams), false);
            if (HasRelic(RelicCatalog.Lunch)) s.MaxStamina *= 1.3f;
            if (HasRelic(RelicCatalog.Boots)) s.ClimbSpeedMps *= 1.5f;
            if (HasRelic(RelicCatalog.Awl)) s.MineRate *= 1.4f;
            // Don't compound the deepest speed boost with already-maxed boots.
            // Overshooting a short path segment makes a crew lose more time re-aiming
            // than it saves walking. Keep the equipped rate and cap only the bonus.
            float travel = Math.Min(RushRate, Math.Max(1f, 4000f / Math.Max(1f, moveGear)));
            s.WalkSpeedMps *= travel;
            s.ClimbSpeedMps *= travel;
            s.MineRate *= RushRate;
            ApplyCrewTraits(r, ref s);
            OutpostGear(ref s);
            return s;
        }

        /// <summary>The crew's tool power as it gated mining before levels: crew.power plus the crew tool's bonus.</summary>
        public int CrewLegacyPower()
        {
            ToolDef tool = Defs.GetTool(CrewToolId);
            return (int)UpgradeOr("crew.power", 3) + (tool != null ? tool.powerBonus : 0);
        }

        /// <summary>Sale price multiplier: the sell contract level times the market of the deepest zone reached.</summary>
        public decimal SellMultiplierPermille
        {
            get
            {
                long p = (long)Math.Max(1, (int)UpgradeOr("economy.sell", 1000)) * Upgrades.MarketPermille / 1000;
                // Haggling is the late sale ladder of the web: a second multiplier, so its levels stay worth the same share.
                p = p * Math.Max(1, (int)UpgradeOr("player.haggle", 1000)) / 1000;
                if (stage != null)
                {
                    p /= Math.Max(1, stage.valueDivisor);
                }
                // A small stage rate (e.g. 13‰) must keep its fraction all the way to the receipt.
                decimal rate = Math.Max(1L, Math.Min(int.MaxValue, p));
                if (HasRelic(RelicCatalog.Scales)) rate *= 1.2m;
                if (HasRelic(RelicCatalog.Heart)) rate *= 2m;
                return rate;
            }
        }

        /// <summary>Depth reached for the tiers and the market: the deepest mined ground or the miner's deepest point.</summary>
        public double ReachedDepthMeters
        {
            get { return Math.Max(MaxMinedDepthCells * WorldConstants.CellSize, MaxReachedDepthMeters); }
        }

        /// <summary>Keeps the upgrade service's depth and earner count current (prices and tier locks read them).</summary>
        public void SyncEconomy()
        {
            Upgrades.DepthMeters = ReachedDepthMeters;
            Upgrades.Earners = 1 + Crew.ActiveCount;
        }

        public bool IsToolOwned(string toolId)
        {
            ToolDef t = Defs.GetTool(toolId);
            if (t == null)
            { return false; }
            if (string.IsNullOrEmpty(t.unlockUpgrade))
            { return true; }
            return Upgrades.Level(t.unlockUpgrade) > 0;
        }

        public bool EquipPlayerTool(string toolId)
        {
            if (!IsToolOwned(toolId))
            { return false; }
            PlayerToolId = toolId;
            ApplyPlayerStats();
            return true;
        }

        private void OnUpgradePurchased(UpgradeDef d, int level)
        {
            ApplyAllStats();
            if (d.id == "crew.recruit")
            {
                GrantStarterWorker();
                RaiseToast("toast.recruit_unlocked", null);
            }
        }

        // ------------------------------------------------------------------ tick

        public void Tick(float dt)
        {
            if (dt <= 0f)
            { return; }
            FrameCount++;
            // The root and the animation sample the same pair of simulation steps.
            Player.CaptureDrawState();
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                Crew.Workers[i].CaptureDrawState();
            }
            if (Clock.SimTime >= crewHardCheckAt)
            {
                // The crew keeps hitting rock its tools cannot break (ore veins stop a pit going down): tell the player
                // what would help, once in a while, instead of letting the mine stop deepening without a word.
                crewHardCheckAt = Clock.SimTime + 60.0;
                if (crewHardBlocked >= 150 && Clock.SimTime >= crewHardToastAt)
                {
                    crewHardToastAt = Clock.SimTime + 300.0;
                    RaiseToast("toast.crew_too_hard", null);
                }
                crewHardBlocked = 0;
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

        // ------------------------------------------------------------------ hooks used by agents

        public PathQuery NewQuery(Agent a, int priority)
        {
            PathQuery q = new PathQuery();
            if (a is WorkerAgent) q.Barrier = StageRules ? CrewBarrier.WithCrewHeat(this) : CrewBarrier;
            q.StartNx = a.Motor.Nx;
            q.StartNy = a.Motor.Ny;
            q.WalkSpeed = a.WalkSpeed;
            q.ClimbSpeed = a.ClimbSpeed;
            q.Priority = priority;
            if (a.Backpack != null)
            {
                q.JumpClass = JumpPhysics.ClassOf(a.Backpack.MassGrams, a.Backpack.CapacityGrams);
            }
            q.AllowJumps = Clock.SimTime >= a.Motor.NoJumpUntil;
            return q;
        }

        /// <summary>Fastest reachable sale point (HQ or any outpost) - multi-goal search; or one specific facility.</summary>
        public PathQuery NewSalePointQuery(Agent a, Facility specific, int priority)
        {
            PathQuery q = NewQuery(a, priority);
            q.Mode = GoalMode.Predicate;
            // A cancelled walk can leave the feet a few cm outside while the nearest
            // node is inside. A zero-step success would fail the checkout forever.
            var origin = Nav.FootOf(q.StartNx, q.StartNy);
            bool needsStep = ReturningToPost && Facilities.SalePointAtFoot(a.Motor.X, a.Motor.Y) == null
                && Facilities.SalePointAtFoot(origin.x, origin.y) != null;
            q.GoalTest = (nx, ny) =>
            {
                if (needsStep && nx == q.StartNx && ny == q.StartNy) return false;
                WorldPoint f = Nav.FootOf(nx, ny);
                Facility at = Facilities.SalePointAtFoot(f.x, f.y);
                return at != null && (specific == null || at == specific);
            };
            q.HeuristicTarget = (nx, ny) =>
            {
                WorldPoint f = Nav.FootOf(nx, ny);
                if (specific != null)
                {
                    double dx = Math.Max(0.0, Math.Abs(f.x - specific.x) - specific.halfWidth);
                    double dy = f.y - specific.y;
                    return (float)Math.Sqrt(dx * dx + dy * dy);
                }
                return (float)Facilities.DistanceToNearestSalePoint(f.x, f.y);
            };
            q.MaxNodes = Defs.Balance.workerPathMaxNodes;
            if (specific == null && !needsStep)
            {
                SyncGoalField();
                q.UseGoalField = true;
            }
            IList<Facility> all = Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                if (!f.IsSalePoint || (specific != null && f != specific))
                { continue; }
                AddGoalClustersForFeet(q, f.x - f.halfWidth, f.y - 0.35, f.x + f.halfWidth, f.y + 0.6);
            }
            return q;
        }

        /// <summary>Keeps the planner's shared "any sale point" goal field in step with the facilities (cheap when unchanged).</summary>
        public void SyncGoalField()
        {
            UpdateFieldExtent();
            if (goalFieldFacilitiesVersion == Facilities.Version)
            { return; }
            goalFieldFacilitiesVersion = Facilities.Version;
            if (anySalePointTest == null)
            {
                anySalePointTest = (nx, ny) =>
                {
                    WorldPoint f = Nav.FootOf(nx, ny);
                    return Facilities.SalePointAtFoot(f.x, f.y) != null;
                };
            }
            PathQuery goal = new PathQuery();
            IList<Facility> all = Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                if (!f.IsSalePoint)
                { continue; }
                AddGoalClustersForFeet(goal, f.x - f.halfWidth, f.y - 0.35, f.x + f.halfWidth, f.y + 0.6);
            }
            Hierarchy.SetFieldGoal(anySalePointTest, goal.GoalClusters, goal.GoalBoxes);
        }

        /// <summary>
        /// Tells the planner where its goal field may grow: every column that has ever been dug and every opened cave (plus margin). Outside that box the ground is untouched (rock below y = 0 and closed caves nobody can reach yet).
        /// </summary>
        public void UpdateFieldExtent()
        {
            const int Margin = 4;
            int shift = WorldConstants.NavChunkShift;
            int x0 = int.MaxValue / 2;
            int x1 = int.MinValue / 2;
            int y0 = 0;
            int top = 0;
            if (Terrain.ModifiedMaxChunkX >= Terrain.ModifiedMinChunkX)
            {
                long cellX0 = (long)Terrain.ModifiedMinChunkX << WorldConstants.ChunkShift;
                long cellX1 = (((long)Terrain.ModifiedMaxChunkX + 1) << WorldConstants.ChunkShift) - 1;
                long cellY0 = (long)Terrain.ModifiedMinChunkY << WorldConstants.ChunkShift;
                x0 = ((int)DMath.FloorDiv(cellX0, WorldConstants.NavCellSize) >> shift) - Margin;
                x1 = ((int)DMath.FloorDiv(cellX1, WorldConstants.NavCellSize) >> shift) + Margin;
                y0 = ((int)DMath.FloorDiv(cellY0, WorldConstants.NavCellSize) >> shift) - 2;
            }
            if (Terrain.OpenedCaveMaxX >= Terrain.OpenedCaveMinX)
            {
                // An opened cave reaches past the dug chunks: the field must cover it like dug ground.
                x0 = Math.Min(x0, ((int)DMath.FloorDiv(Terrain.OpenedCaveMinX, WorldConstants.NavCellSize) >> shift) - Margin);
                x1 = Math.Max(x1, ((int)DMath.FloorDiv(Terrain.OpenedCaveMaxX, WorldConstants.NavCellSize) >> shift) + Margin);
                y0 = Math.Min(y0, ((int)DMath.FloorDiv(Terrain.OpenedCaveMinY, WorldConstants.NavCellSize) >> shift) - 2);
            }
            Hierarchy.SetFieldExtent(x0, x1, y0, top);
        }

        /// <summary>Forces the goal field to be rebuilt (after loading a save).</summary>
        public void InvalidateGoalField()
        {
            goalFieldFacilitiesVersion = int.MinValue;
        }

        /// <summary>Declares where goal nodes can be (foot-position rectangle) so long predicate queries can use the hierarchy.</summary>
        public void AddGoalClustersForFeet(PathQuery q, double x0, double y0, double x1, double y1)
        {
            if (q.GoalClusters == null)
            {
                q.GoalClusters = new List<long>(4);
            }
            int nx0;
            int ny0;
            int nx1;
            int ny1;
            Nav.NodeOfFoot(Math.Min(x0, x1), Math.Min(y0, y1), out nx0, out ny0);
            Nav.NodeOfFoot(Math.Max(x0, x1), Math.Max(y0, y1), out nx1, out ny1);
            if (q.GoalBoxes == null)
            {
                q.GoalBoxes = new List<int>(4);
            }
            q.GoalBoxes.Add(nx0 - 1);
            q.GoalBoxes.Add(ny0 - 1);
            q.GoalBoxes.Add(nx1 + 1);
            q.GoalBoxes.Add(ny1 + 1);
            int cx0 = (nx0 - 1) >> WorldConstants.NavChunkShift;
            int cx1 = (nx1 + 1) >> WorldConstants.NavChunkShift;
            int cy0 = (ny0 - 1) >> WorldConstants.NavChunkShift;
            int cy1 = (ny1 + 1) >> WorldConstants.NavChunkShift;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    long k = DMath.PackXY(cx, cy);
                    if (!q.GoalClusters.Contains(k))
                    {
                        q.GoalClusters.Add(k);
                    }
                }
            }
        }

        public void OnStrikeCompleted(Agent a, MiningShape shape, StrikeResult r)
        {
            if (r == null || r.InstantPaid)
            { return; }
            int previousFind = FindSerial;
            OnExploreStrike(a, shape, r);
            bool pay = r.PendingFind && FindSerial != previousFind;
            if (r.PendingFind && !pay)
            {
                // If a protected or changed face prevented the find, keep
                // the ordinary material actually mined instead.
                for (int i = 1; i < r.ByMaterial.Length; i++)
                    if (r.ByMaterial[i] > 0)
                        a.Backpack.Add((byte)i,r.ByMaterial[i],Defs.Materials.Get((byte)i).MassGrams);
            }
            r.PendingFind = false;
            if (ContinuousMining) ChargeAutoMining(a, r);
            if (stage != null && a.IsPlayer && r.Removed > 0 && r.MinCellY < StageDeepCellY)
                Crew.Colony.NotePlayerLead(a);
            NoteStageStrike(shape, r);
            if (stage != null && r.Removed > 0)
            {
                OnColonyStrike(a, shape, r);
                OnCrewStrike(a, shape, r);
                // Where someone stood and took ground: the crew's work front (workers out of work near them walk there).
                Crew.NoteWorkFront(a.Motor.Nx, a.Motor.Ny);
                if (a is WorkerAgent worker)
                {
                    RecordGearStrike(worker, shape, r);
                    worker.ShiftMinedGrams+=r.MassAdded;
                    Crew.Colony.NoteStrike(worker);
                }
            }
            a.LifetimeCellsMined += r.Removed;
            if (!a.IsPlayer && r.LevelBlocked > 0)
            {
                // A worker's HardBlocked is only foundations and bridges now: buying crew power would not help, so the
                // "too hard" hint stays quiet and the level count is kept apart (WP2b routes it).
                CrewLevelBlockedTotal += r.LevelBlocked;
                if (r.Removed == 0)
                {
                    CrewLevelBlockedStrikes++;
                }
            }
            if (r.Removed > 0)
            {
                // Thin walls and loose bits the strike left behind go with it.
                long bx0;
                long by0;
                long bx1;
                long by1;
                shape.Bounds(out bx0, out by0, out bx1, out by1);
                a.LifetimeCellsMined += Mining.Sweep(bx0, by0, bx1, by1, a.Gate, pay ? null : a.Backpack, committed: StageRules,
                    directPickaxe: a.IsPlayer && a.ToolId == "pickaxe", payout: pay ? r : null,
                    preserveMelt: StageRules && !a.IsPlayer && Generator.MagmaEnabled &&
                        by0 - Math.Max(Mining.SweepMarginCells, Mining.SweepThinCells + 2) - 1 <= -Generator.MagmaMinDepthCells
                        ? Generator.MagmaMaterial : WorldConstants.Air);
                RecordMiningDepth((bx0 + bx1) / 2, r.MinCellY);
                if (pay)
                {
                    var receipt = Sales.PayImpact(r, SellMultiplierPermille);
                    r.InstantPaid = true;
                    r.InstantCents = receipt.TotalCents;
                    RecordMiningIncome(receipt);
                    VeinPaid?.Invoke((shape.CenterX+.5)*WorldConstants.CellSize,
                        (shape.CenterY+.5)*WorldConstants.CellSize,receipt);
                }
            }
            if (r.BestMaterial != 0)
            {
                MaterialDef best = Defs.Materials.Get(r.BestMaterial);
                if (best != null && best.IsRare)
                {
                    a.LastRareFindTime = Clock.SimTime;
                    a.Mood.mood = Math.Min(100f, a.Mood.mood + 15f);
                    WorkerAgent wa = a as WorkerAgent;
                    if (wa != null)
                    {
                        Dialogue.InjectEvent("rare_find", wa);
                    }
                }
            }
            if (Struck != null)
            {
                Struck(a, shape, r);
            }
        }

        private void RecordMiningDepth(long x, long y)
        {
            if (y >= 0 || -y <= MaxMinedDepthCells) return;
            MaxMinedDepthCells = -y;
            FrontCellX = x;
            HasFront = true;
            if (!StageRules && !OilFieldReached && MaxMinedDepthCells >= (long)Math.Round(Defs.Balance.oilFieldDepthMeters * WorldConstants.CellsPerMeter))
            {
                OnOilFieldReached();
            }
        }

        private void RecordMiningIncome(SaleReceipt receipt)
        {
            if (StageRules && MineRunning && !HasRelic(RelicCatalog.Heart))
                PendingHeartSales += receipt.TotalCents;
            CountOilSold(receipt);
        }

        public SaleReceipt SellBackpack(Agent a, Facility f)
        {
            SaleReceipt r = Sales.SellAll(a.Backpack, SellMultiplierPermille);
            if (StageRules && r.CellsSold > 0)
            {
                OnColonySale(a, r, f);
                OnCrewSale(a, r);
                RecoverParts(a, r);
            }
            RecordMiningIncome(r);
            WorkerAgent wa = a as WorkerAgent;
            if (wa != null && r.CellsSold > 0 && stage == null)
            {
                // The only XP source: a worker's own confirmed sale (the backpack was emptied and paid in SellAll).
                SaleXp sx = Progression.ApplySale(wa, r);
                if (sx.MaxQualifiedTier > 0)
                {
                    // A tier reached while employed, sold: its recruit stage opens (D9 N11; max, never lowered).
                    Recruitment.RaiseStage(Defs.Progression.RecruitStageOfTier(sx.MaxQualifiedTier), Clock.SimTime);
                }
            }
            a.LastReturnTime = Clock.SimTime;
            if (f != null)
            {
                f.lastSaleAt = Clock.SimTime;
            }
            a.Mood.thirst = Math.Max(0f, a.Mood.thirst - 50f);
            if (Sold != null)
            {
                Sold(a, r, f);
            }
            return r;
        }

        public bool OilFieldReached
        {
            get { return OilFieldReachedAt >= 0; }
        }

        private void OnOilFieldReached()
        {
            OilFieldReachedAt = Clock.SimTime;
            RaiseToast("toast.oil_field", null);
            if (OilFieldReachedEvent != null)
            {
                OilFieldReachedEvent();
            }
        }

        /// <summary>Oil field cells in a sale (read from the receipt's lines: no allocation); the first crude oil sold is the milestone.</summary>
        private void CountOilSold(SaleReceipt r)
        {
            if (crudeId == 255)
            {
                byte id;
                crudeId = Defs.Materials.TryIdOf("CrudeOil", out id) ? id : (byte)254;
                shaleId = Defs.Materials.TryIdOf("OilShale", out id) ? id : (byte)254;
            }
            for (int i = 0; i < r.Lines.Count; i++)
            {
                byte m = r.Lines[i].Key;
                if (m == crudeId)
                {
                    CrudeCellsSold += r.Lines[i].Value;
                    OilCellsSold += r.Lines[i].Value;
                }
                else if (m == shaleId)
                {
                    OilCellsSold += r.Lines[i].Value;
                }
            }
            if (OilFirstSoldAt < 0 && CrudeCellsSold > 0)
            {
                OilFirstSoldAt = Clock.SimTime;
                RaiseToast("toast.oil_sold", null);
                if (OilSoldEvent != null)
                {
                    OilSoldEvent();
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

        public int ChunksPrefetched;

        /// <summary>
        /// Requests background generation of the unmodified underground chunks within job-search reach of every agent (after a
        /// load or a spawn). The startup profile showed the first crew tick after loading a save generating them synchronously
        /// on the main thread (deep profile: WorldGenerator.GenerateInto under Decide > BestTargetHere > GetMaterial). Occupancy
        /// of an unloaded chunk is analytic (solid below ground except cave cells) and its materials are generated deterministically:
        /// loading it earlier changes no cell any query sees, only when and on which thread the generation runs. A chunk the
        /// simulation needs before its background result arrives is still generated on demand, as before.
        /// </summary>
        public int PrefetchChunksNearAgents()
        {
            if (!Terrain.UseBackgroundThreads)
            { return 0; }
            // Before the first tick after a load the store's clock is still 0; requests stamp LastTouched with it.
            Terrain.Now = Clock.SimTime;
            int before = Terrain.InFlightCount;
            double r = Defs.Balance.reachMeters + Defs.Balance.reachOriginHeight + 0.5;
            HashSet<long> seen = new HashSet<long>();
            PrefetchAround(Player.Motor.X, Player.Motor.Y, r, seen);
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                PrefetchAround(a.Motor.X, a.Motor.Y, r, seen);
            }
            int requested = Terrain.InFlightCount - before;
            ChunksPrefetched += requested;
            return requested;
        }

        private int PrefetchAround(double x, double y, double r, HashSet<long> seen)
        {
            long y1 = Math.Min(DMath.CellOfMeters(y + r), -1);
            long y0 = DMath.CellOfMeters(y - r);
            if (y0 > y1)
            { return 0; }
            int cx0 = (int)(DMath.CellOfMeters(x - r) >> WorldConstants.ChunkShift);
            int cx1 = (int)(DMath.CellOfMeters(x + r) >> WorldConstants.ChunkShift);
            int cy0 = (int)(y0 >> WorldConstants.ChunkShift);
            int cy1 = (int)(y1 >> WorldConstants.ChunkShift);
            int requested = 0;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    ChunkCoord c = new ChunkCoord(cx, cy);
                    if (!seen.Add(c.Key))
                    { continue; }
                    TerrainChunk ch = Terrain.GetChunkOrNull(c);
                    if (ch != null && ch.Loaded)
                    { continue; }
                    if (!Terrain.RequestAsync(c))
                    {
                        requested++;
                    }
                }
            }
            return requested;
        }

        /// <summary>True for a cell of a facility foundation (see RestoreFoundations): nobody digs it.</summary>
        public bool IsProtectedCell(long x, long y)
        {
            if (ProtectionStale)
            {
                UpdateFoundationRects();
            }
            return Mining.IsProtected(x, y);
        }

        /// <summary>The protected rects are out of date: facilities changed.</summary>
        private bool ProtectionStale
        {
            get { return foundationVersion != Facilities.Version; }
        }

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

        /// <summary>
        /// Recomputes the protected rects: the strip of ground foundationDepthMeters deep under HQ, the upgrade terminal
        /// and every outpost. Cheap (a handful of facilities); called whenever the facility list changes.
        /// </summary>
        public void UpdateFoundationRects()
        {
            BalanceData b = Defs.Balance;
            foundationVersion = Facilities.Version;
            foundationRects.Clear();
            IList<Facility> all = Facilities.All;
            for (int i = 0; i < all.Count; i++)
            {
                Facility f = all[i];
                if (f.kind == FacilityKind.WorkLamp || f.kind == FacilityKind.SupplyCrate)
                { continue; }
                long x0;
                long y0;
                long x1;
                long y1;
                FoundationRect(f.kind, f.x, f.y, f.halfWidth, out x0, out y0, out x1, out y1);
                foundationRects.Add(x0);
                foundationRects.Add(y0);
                foundationRects.Add(x1);
                foundationRects.Add(y1);
            }
            // Bridge decks are protected like foundations, but kept out of foundationRects: RestoreFoundations never fills them.
            protectedRects.Clear();
            protectedRects.AddRange(foundationRects);
            AddBridgeRects(protectedRects);
            Mining.SetProtected(protectedRects);
        }

        /// <summary>
        /// The foundation of a facility as a rect of cells (inclusive). An outpost's is exactly as wide as its room, so
        /// it never closes a shaft beside the building; the surface camp's reaches foundationMarginMeters further.
        /// </summary>
        public void FoundationRect(FacilityKind kind, double x, double y, double halfWidth, out long x0, out long y0, out long x1, out long y1)
        {
            BalanceData b = Defs.Balance;
            double half = kind == FacilityKind.Outpost ? Math.Max(halfWidth, b.outpostWidthMeters * 0.5) : halfWidth + b.foundationMarginMeters;
            long depth = Math.Max(1, (long)Math.Round(b.foundationDepthMeters / WorldConstants.CellSize));
            y1 = (long)Math.Round(y / WorldConstants.CellSize) - 1;
            y0 = y1 - depth + 1;
            x0 = (long)Math.Floor((x - half) / WorldConstants.CellSize + 1e-6);
            x1 = (long)Math.Ceiling((x + half) / WorldConstants.CellSize - 1e-6) - 1;
        }

        /// <summary>
        /// Puts the ground back wherever a foundation has a hole (the world's original material there). A facility never hangs in the air and its sale point stays reachable: this is what makes a camp
        /// buildable on rough or missing floor, and what repairs a save whose camp was undermined. Returns the cells added.
        /// </summary>
        /// <summary>After the terrain was replaced (a load): every foundation is checked again by the next RestoreFoundations.</summary>
        public void ForgetFoundationChecks()
        {
            verifiedFoundations.Clear();
        }

        public long RestoreFoundations()
        {
            UpdateFoundationRects();
            byte fallback = 0;
            long restored = 0;
            Terrain.BeginBatch();
            try
            {
                for (int r = 0; r < foundationRects.Count; r += 4)
                {
                    long x0 = foundationRects[r];
                    long y0 = foundationRects[r + 1];
                    long x1 = foundationRects[r + 2];
                    long y1 = Math.Min(-1, foundationRects[r + 3]);
                    long stamp = ChunkStamp(x0, y0, x1, y1);
                    int known = VerifiedFoundation(x0, y0, x1, y1);
                    if (known >= 0 && verifiedFoundations[known + 4] == stamp)
                    { continue; }
                    for (long y = y0; y <= y1; y++)
                    {
                        for (long x = x0; x <= x1; x++)
                        {
                            if (Terrain.IsSolid(x, y))
                            { continue; }
                            byte mat = Generator.BaseMaterialAt(x, y);
                            if (mat == WorldConstants.Air)
                            {
                                if (fallback == 0)
                                {
                                    fallback = Generator.BaseMaterialAt(0, -1);
                                }
                                mat = fallback;
                            }
                            if (mat != WorldConstants.Air && Terrain.SetCell(x, y, mat))
                            {
                                restored++;
                            }
                        }
                    }
                    stamp = ChunkStamp(x0, y0, x1, y1);
                    if (known < 0)
                    {
                        verifiedFoundations.Add(x0);
                        verifiedFoundations.Add(y0);
                        verifiedFoundations.Add(x1);
                        verifiedFoundations.Add(y1);
                        verifiedFoundations.Add(stamp);
                    }
                    else
                    {
                        verifiedFoundations[known + 4] = stamp;
                    }
                }
            }
            finally
            {
                Terrain.EndBatch();
            }
            if (restored > 0)
            {
                FoundationCellsRestored += restored;
                Paths.ClearCache();
                InvalidateGoalField();
                FreeBuriedAgents();
            }
            return restored;
        }

        private int VerifiedFoundation(long x0, long y0, long x1, long y1)
        {
            for (int i = 0; i < verifiedFoundations.Count; i += 5)
            {
                if (verifiedFoundations[i] == x0 && verifiedFoundations[i + 1] == y0 && verifiedFoundations[i + 2] == x1 && verifiedFoundations[i + 3] == y1)
                { return i; }
            }
            return -1;
        }

        /// <summary>A stamp of the chunks under a rect (versions and load state): changes whenever a cell there may have changed.</summary>
        private long ChunkStamp(long x0, long y0, long x1, long y1)
        {
            ChunkCoord a = ChunkCoord.FromCell(x0, y0);
            ChunkCoord b = ChunkCoord.FromCell(x1, y1);
            long stamp = 17;
            for (int cy = a.y; cy <= b.y; cy++)
            {
                for (int cx = a.x; cx <= b.x; cx++)
                {
                    TerrainChunk ch = Terrain.GetChunkOrNull(new ChunkCoord(cx, cy));
                    // Made as the simulation counts it (TerrainStore.SimMade), not as the background threads happen to deliver.
                    long v = ch == null ? 0 : (Terrain.SimMade(new ChunkCoord(cx, cy), false) ? ch.Version * 2L + 1 : ch.Version * 2L);
                    stamp = stamp * 1000003L + v;
                }
            }
            return stamp;
        }

        /// <summary>Anyone standing where ground was just put back is moved to the nearest free spot.</summary>
        private void FreeBuriedAgents()
        {
            FreeIfBuried(Player);
            for (int i = 0; i < Crew.Workers.Count; i++)
            {
                WorkerAgent a = Crew.Workers[i];
                if (FreeIfBuried(a))
                {
                    Crew.ResetAfterRelocation(a);
                }
            }
        }

        private bool FreeIfBuried(Agent a)
        {
            if (a == null)
            { return false; }
            int nx;
            int ny;
            Nav.NodeOfFoot(a.Motor.X, a.Motor.Y, out nx, out ny);
            if (Nav.Fits(nx, ny))
            { return false; }
            int rx;
            int ry;
            if (!Nav.FindNearestValid(nx, ny, 80, out rx, out ry))
            { return false; }
            a.CancelSwingBeforeImpact();
            a.Motor.Isolated = false;
            a.Motor.PlaceAt(Nav, rx, ry);
            return true;
        }

        public bool FindStandNodeNear(double x, double y, out int nx, out int ny)
        {
            return FindStandNodeNear(x, y, 200, out nx, out ny);
        }

        /// <summary>maxDown: nav rows looked down through open air (stage 3b: the director's searches use a short one).</summary>
        public bool FindStandNodeNear(double x, double y, int maxDown, out int nx, out int ny)
        {
            int cx = NavGrid.NavOfMeters(x) - Nav.W / 2;
            int cy = NavGrid.NavOfMeters(y);
            if (Nav.OpenIsFrame)
            {
                // The frame holds a body anywhere in open space: someone put down is put on the ground under the place.
                for (int d = 0; d <= maxDown && Nav.Fits(cx, cy - d); d++)
                {
                    if (Nav.HasGround(cx, cy - d))
                    {
                        nx = cx;
                        ny = cy - d;
                        return true;
                    }
                }
            }
            for (int d = 0; d <= maxDown; d++)
            {
                NavFlags f = Nav.Flags(cx, cy - d);
                if ((f & NavFlags.Fit) == 0)
                { break; }
                if ((f & NavFlags.Support) != 0)
                {
                    nx = cx;
                    ny = cy - d;
                    return true;
                }
            }
            return Nav.FindNearestValid(cx, cy, 20, out nx, out ny);
        }

        public bool FindFreeNodeNear(int px, int py, int slot, out int gx, out int gy)
        {
            int ring = slot / 2 + 1;
            int dir = (slot % 2 == 0) ? 1 : -1;
            int offset = dir * (4 + ring * 5);
            if (Nav.FindNearestValid(px + offset, py, 12, out gx, out gy))
            { return true; }
            return Nav.FindNearestValid(px, py, 20, out gx, out gy);
        }

        public long RecallsUsed;

        /// <summary>
        /// The bought instant return ("player.recall"), for the main character only: every order is dropped (a route still
        /// being searched is cancelled, a lift place is given up) and the miner stands at the camp with the backpack as it
        /// was. There is no waiting time. It never sells: the backpack is sold by the usual order. Pressing it before it
        /// is bought, while a sale is being unloaded, or when the miner already stands there idle changes nothing.
        /// </summary>
        public RecallResult TryRecallPlayer()
        {
            PlayerAgent p = Player;
            if (!p.RecallUnlocked)
            { return RecallResult.Locked; }
            if (p.UnloadTimer > 0f)
            { return RecallResult.Busy; }
            int rx;
            int ry;
            HqNodeFor(p, out rx, out ry);
            if (p.Motor.Nx == rx && p.Motor.Ny == ry && p.Motor.Mode == MotorMode.Idle && p.Current == null && p.Queue.Count == 0 && !p.IsSwinging)
            { return RecallResult.AtCamp; }
            p.CancelAll(this);
            PlaceAtHQ(p);
            p.LastFailKey = null;
            RecallsUsed++;
            return RecallResult.Done;
        }

        /// <summary>The standing place at the camp an agent is put on (PlaceAtHQ, the instant return).</summary>
        private void HqNodeFor(Agent a, out int rx, out int ry)
        {
            Facility hq = Facilities.HQ;
            double x = hq != null ? hq.x - 0.6 + (a.Id % 5) * 0.3 : 0.0;
            int nx;
            int ny;
            Nav.NodeOfFoot(x, 0.0, out nx, out ny);
            if (!Nav.FindNearestValid(nx, 0, 60, out rx, out ry))
            {
                rx = nx;
                ry = 0;
            }
        }

        /// <summary>The melt reached the main character: everything carried is gone and the miner is back at the camp.</summary>
        public void LosePlayerToMagma()
        {
            PlayerAgent p = Player;
            if (stage != null)
            {
                CollapseInStage(p);
                return;
            }
            p.CancelAll(this);
            p.Backpack.Clear();
            PlaceAtHQ(p);
            p.LastFailKey = null;
            RaiseToast("toast.magma_player", null);
        }

        public void PlaceAtHQ(Agent a)
        {
            int rx;
            int ry;
            HqNodeFor(a, out rx, out ry);
            a.CancelSwingBeforeImpact();
            a.Motor.Isolated = false;
            a.Motor.Teleport(Nav, rx, ry);
        }

        // ------------------------------------------------------------------ hiring

        /// <summary>Hiring fee (grows with the crew) plus the new worker's equipment: hireGearPermille of the crew gear's per-earner price.</summary>
        public long CurrentHireCost => HireCostAtLevel(1);

        /// <summary>Crew size limit (Balance maxWorkers).</summary>
        public int MaxWorkers
        {
            get { return Math.Max(1, Defs.Balance.maxWorkers); }
        }

        /// <summary>
        /// How many more workers may be hired now: room under MaxWorkers (replacing frees the replaced worker's place), and
        /// under stage rules no more than the hires left in this round.
        /// </summary>
        public int WorkerRoom(WorkerAgent replacing)
        {
            int active = Crew.ActiveCount;
            if (replacing != null && !replacing.Dismissing)
            {
                active--;
            }
            int room = Math.Max(0, MaxWorkers - active);
            return Math.Min(room, HiresLeftThisRound);
        }

        /// <summary>
        /// The one price of a resume, shown and charged (design 5.2): fee x (1 + w x Cum(level) / Cum(10)) + gear. Level 1
        /// (and weight 0) is exactly CurrentHireCost. The gear part is the new worker's kit, not experience: not weighted.
        /// </summary>
        public long HireCostOf(Resume r)
        {
            return HireCostAtLevel(r != null ? r.Level : RecruitmentService.FirstStageLevel);
        }

        /// <summary>What a resume of this level costs now (the investor keeps this much back while a lane waits for the level).</summary>
        public long HireCostAtLevel(int level)
        {
            return HireCostAtLevel(level, HiringIndex);
        }

        // A dismissal must not reset the increasing campaign price. Earlier saves
        // and scripted crews may have fewer recorded arrivals than actual miners.
        public int HiringIndex => StageRules ? Math.Max(Recruitment.HiredCount, Crew.Count) : Crew.Count;

        /// <summary>Use HiringIndex + the number already quoted in this batch.</summary>
        public long HireCostAtLevel(int level, int crewCount)
        {
            int weight = Recruitment.HireLevelCostWeightPermille;
            long fee = Recruitment.HireCost(crewCount);
            int gear = Defs.Recruitment.hireGearPermille;
            bool plain = level <= 1 || weight <= 0;
            if (plain && gear <= 0)
            { return HireAfterSeal(fee); }
            double c = fee + (gear > 0 ? (double)Upgrades.GearCentsPerEarner * gear / 1000.0 : 0.0);
            if (!plain)
            {
                ProgressionRules rules = Defs.Progression;
                double experience = (double)rules.CumulativeXpMilli(level) / rules.CumulativeXpMilli(RecruitmentService.HireCostReferenceLevel);
                c += fee * (weight / 1000.0) * experience;
            }
            return HireAfterSeal(c >= 4e18 ? 4000000000000000000L : (long)Math.Round(c));
        }

        /// <summary>Level, tier, stats and price a hire of this resume gets now (no allocation).</summary>
        public HirePreview PreviewHire(Resume r)
        {
            HirePreview p = WorkerStatsOf(r);
            p.Level = Math.Max(1, Math.Min(Defs.Progression.MaxLevel, r.Level));
            p.Tier = Defs.Progression.TierOfLevel(p.Level);
            p.CostCents = HireCostOf(r);
            return p;
        }

        /// <summary>Why the last Hire returned null; None after a hire.</summary>
        public HireRefusal LastHireRefusal;

        public WorkerAgent Hire(Resume r)
        {
            return Hire(r, null);
        }

        /// <summary>Hires a pending resume at HireCostOf. replacing: the worker who will be dismissed for it (allowed at the crew limit).</summary>
        public WorkerAgent Hire(Resume r, WorkerAgent replacing)
        {
            return HireChecked(r, replacing, false, 0);
        }

        /// <summary>
        /// The player's hire: refused (PriceChanged, nothing paid) when shownCostCents is not the price any more, so the
        /// charge is always the number the player saw (N15-3: the crew can change between showing and clicking).
        /// </summary>
        public WorkerAgent Hire(Resume r, WorkerAgent replacing, long shownCostCents)
        {
            return HireChecked(r, replacing, true, shownCostCents);
        }

        private WorkerAgent HireChecked(Resume r, WorkerAgent replacing, bool checkShown, long shownCostCents)
        {
            if (!Recruitment.Pending.Contains(r))
            {
                LastHireRefusal = HireRefusal.NotPending;
                return null;
            }
            if (WorkerRoom(replacing) <= 0)
            {
                LastHireRefusal = HireRefusal.NoRoom;
                return null;
            }
            long cost = HireCostOf(r);
            if (checkShown && cost != shownCostCents)
            {
                LastHireRefusal = HireRefusal.PriceChanged;
                return null;
            }
            if (!Wallet.TrySpend(cost, SpendKind.Hire))
            {
                LastHireRefusal = HireRefusal.CannotAfford;
                return null;
            }
            LastHireRefusal = HireRefusal.None;
            Recruitment.Remove(r);
            return WelcomeHire(r);
        }

        // The same onboarding and save identity for legacy applicants and
        // depot workers. A crate has already been paid for, so no hire fee.
        private WorkerAgent WelcomeHire(Resume r)
        {
            Recruitment.HiredCount++;
            if (StageRules)
            {
                HiresThisRound++;
            }
            // Spawn starts the worker at the resume's level with no XP of its own (CrewManager.Spawn -> SetHired).
            WorkerAgent a = Crew.Spawn(r, 0);
            PlaceAtHQ(a);
            a.LastSurfaceTime = Clock.SimTime;
            // The lobby shows the hires beside the player. Do not also draw them
            // stacked at HQ until the next departure brings the whole crew out.
            if (ContinuousMining) StartNewEmployee(a);
            else if (StageRules && StagePhase == StagePhase.Hub) a.StageHidden = true;
            Dialogue.InjectEvent("new_hire", a);
            return a;
        }

        /// <summary>Highest recruit stage the qualified-sale markers prove (1 if none): the load check of the saved stage.</summary>
        public int StageOfQualifiedSales()
        {
            ProgressionRules rules = Defs.Progression;
            int stage = 1;
            for (int t = 1; t <= rules.MaxTier && t <= Progression.TierFirstQualifiedAt.Length; t++)
            {
                if (Progression.TierFirstQualifiedAt[t - 1] >= 0.0)
                {
                    stage = Math.Max(stage, rules.RecruitStageOfTier(t));
                }
            }
            return stage;
        }

        /// <summary>
        /// Game time this stage opened, derived from the qualified-sale markers (D11 L8: the one record of unlock times).
        /// Stage 1: 0. Not unlocked: -1. Unlocked by a saved stage without a marker: RecruitmentService.UnlockTimeUnknown.
        /// </summary>
        public double StageUnlockedAt(int stage)
        {
            if (stage <= 1)
            { return 0.0; }
            if (stage > Recruitment.UnlockedStage)
            { return Progression.NotYet; }
            ProgressionRules rules = Defs.Progression;
            double best = -1.0;
            for (int t = 1; t <= rules.MaxTier && t <= Progression.TierFirstQualifiedAt.Length; t++)
            {
                double q = Progression.TierFirstQualifiedAt[t - 1];
                if (q >= 0.0 && rules.RecruitStageOfTier(t) >= stage && (best < 0.0 || q < best))
                {
                    best = q;
                }
            }
            return best >= 0.0 ? best : RecruitmentService.UnlockTimeUnknown;
        }

        /// <summary>What opens the next recruit stage: a worker who reaches requiredLevel while employed sells tier ore. False at the last stage.</summary>
        public bool NextStageRequirement(out int tier, out int requiredLevel)
        {
            tier = 0;
            requiredLevel = 0;
            int next = Recruitment.UnlockedStage + 1;
            if (next > Recruitment.StageCount)
            { return false; }
            ProgressionRules rules = Defs.Progression;
            for (int t = 1; t <= rules.MaxTier; t++)
            {
                if (rules.RecruitStageOfTier(t) >= next)
                {
                    tier = t;
                    requiredLevel = rules.RequiredLevelOfTier(t);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Digs out a rect of cells (inclusive) for a structure and sweeps the hairline walls left along its edges.</summary>
        private void ExcavateAndTidy(long cx0, long cy0, long cx1, long cy1)
        {
            cy1 = Math.Min(-1, cy1);
            if (cy0 > cy1)
            { return; }
            Excavate(cx0, cy0, cx1, cy1);
            // Tunnels are dug by the centimetre and structures by the 10 cm: thin walls are left along the edges.
            const int Piece = 256;
            for (long y = cy0; y <= cy1; y += Piece)
            {
                long ye = Math.Min(cy1, y + Piece - 1);
                // Infrastructure digs are exempt from levels (nothing is sold from them: no backpack, no XP).
                Mining.Sweep(cx0 - 1, y, cx0 - 1, ye, MineGate.Unrestricted, null);
                Mining.Sweep(cx1 + 1, y, cx1 + 1, ye, MineGate.Unrestricted, null);
            }
            for (long x = cx0; x <= cx1; x += Piece)
            {
                long xe = Math.Min(cx1, x + Piece - 1);
                Mining.Sweep(x, cy0 - 1, xe, cy0 - 1, MineGate.Unrestricted, null);
                if (cy1 < -1)
                {
                    Mining.Sweep(x, cy1 + 1, xe, cy1 + 1, MineGate.Unrestricted, null);
                }
            }
        }

        /// <summary>Removes every solid cell of [x0..x1] x [y0..y1] (cells, inclusive; below the surface only). Returns the count.</summary>
        public long Excavate(long x0, long y0, long x1, long y1)
        {
            y1 = Math.Min(-1, y1);
            long removed = 0;
            if (y0 > y1 || x0 > x1)
            { return 0; }
            Terrain.BeginBatch();
            try
            {
                for (int ccy = (int)(y0 >> WorldConstants.ChunkShift); ccy <= (int)(y1 >> WorldConstants.ChunkShift); ccy++)
                {
                    for (int ccx = (int)(x0 >> WorldConstants.ChunkShift); ccx <= (int)(x1 >> WorldConstants.ChunkShift); ccx++)
                    {
                        ChunkCoord c = new ChunkCoord(ccx, ccy);
                        long ox = c.OriginCellX;
                        long oy = c.OriginCellY;
                        if (x0 <= ox && x1 >= ox + WorldConstants.ChunkMask && y0 <= oy && y1 >= oy + WorldConstants.ChunkMask)
                        {
                            TerrainChunk ch = Terrain.EnsureLoaded(c);
                            removed += ch.SolidCount;
                            Terrain.ClearChunk(ch);
                            continue;
                        }
                        long sx0 = Math.Max(x0, ox);
                        long sx1 = Math.Min(x1, ox + WorldConstants.ChunkMask);
                        long sy0 = Math.Max(y0, oy);
                        long sy1 = Math.Min(y1, oy + WorldConstants.ChunkMask);
                        for (long y = sy0; y <= sy1; y++)
                        {
                            for (long x = sx0; x <= sx1; x++)
                            {
                                if (Terrain.RemoveCell(x, y) != WorldConstants.Air)
                                {
                                    removed++;
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                Terrain.EndBatch();
            }
            Paths.ClearCache();
            return removed;
        }

        // ------------------------------------------------------------------ building: outposts

        public OutpostPlan PlanOutpost(WorldPoint p)
        {
            return PlanOutpost(p, false);
        }

        /// <summary>The room an outpost digs (cells, inclusive): its width on its floor, outpostHeightMeters tall.</summary>
        public void OutpostRoomCells(double x, double y, out long x0, out long y0, out long x1, out long y1)
        {
            BalanceData b = Defs.Balance;
            int half = (int)Math.Ceiling(b.outpostWidthMeters * 0.5 / WorldConstants.NavCellMeters);
            int height = (int)Math.Ceiling(b.outpostHeightMeters / WorldConstants.NavCellMeters);
            int cx = NavGrid.NavOfMeters(x);
            int floorRow = NavGrid.NavOfMeters(y);
            x0 = (long)(cx - half) * WorldConstants.NavCellSize;
            x1 = (long)(cx + half) * WorldConstants.NavCellSize - 1;
            y0 = (long)floorRow * WorldConstants.NavCellSize;
            y1 = (long)(floorRow + height) * WorldConstants.NavCellSize - 1;
        }

        /// <summary>ignoreMoney: the director plans before it pays; every other check applies.</summary>
        public OutpostPlan PlanOutpost(WorldPoint p, bool ignoreMoney)
        {
            return PlanOutpost(p, ignoreMoney, false);
        }

        /// <summary>
        /// ignoreWayIn: the room is already dug and its builders stand in it (the director's completion), so the solid way in
        /// beside it is not asked for again.
        /// </summary>
        public OutpostPlan PlanOutpost(WorldPoint p, bool ignoreMoney, bool ignoreWayIn)
        {
            return PlanOutpost(p, ignoreMoney, ignoreWayIn, 200);
        }

        /// <summary>maxDown: how far the standing-place search looks down through open air (nav rows).</summary>
        public OutpostPlan PlanOutpost(WorldPoint p, bool ignoreMoney, bool ignoreWayIn, int maxDown)
        {
            int nx;
            int ny;
            if (!FindStandNodeNear(p.x, p.y, maxDown, out nx, out ny))
            {
                OutpostPlan none = new OutpostPlan();
                none.Cost = Defs.Balance.outpostCostCents;
                none.ReasonKey = "build.blocked";
                return none;
            }
            WorldPoint foot = Nav.FootOf(nx, ny);
            return PlanOutpostAt(Math.Round(foot.x / WorldConstants.NavCellMeters) * WorldConstants.NavCellMeters, foot.y, ignoreMoney, ignoreWayIn);
        }

        /// <summary>
        /// An outpost whose floor is given (stage 3b: the director carves a sale point into the shaft wall at the face, where
        /// no standing place exists yet): every check of PlanOutpost but the snap to a standing place.
        /// </summary>
        public OutpostPlan PlanOutpostAt(double floorX, double floorY, bool ignoreMoney, bool ignoreWayIn)
        {
            OutpostPlan o = new OutpostPlan();
            BalanceData b = Defs.Balance;
            o.Cost = b.outpostCostCents;
            o.X = floorX;
            o.Y = floorY;
            if (Upgrades.Level("build.outpost") <= 0)
            {
                o.ReasonKey = "build.locked";
                return o;
            }
            if (o.Y > -1.0)
            {
                o.ReasonKey = "build.underground_only";
                return o;
            }
            int half = (int)Math.Ceiling(b.outpostWidthMeters * 0.5 / WorldConstants.NavCellMeters);
            int height = (int)Math.Ceiling(b.outpostHeightMeters / WorldConstants.NavCellMeters);
            int cx = NavGrid.NavOfMeters(o.X);
            int floorRow = NavGrid.NavOfMeters(o.Y);
            // Ground in the way is dug out when the outpost is built (for a fee), and the outpost makes its own floor
            // (RestoreFoundations): rough, sloped or missing ground never blocks it.
            for (int y = floorRow; y < floorRow + height; y++)
            {
                for (int x = cx - half; x < cx + half; x++)
                {
                    if (!Nav.IsOpenCell(x, y))
                    {
                        o.DigNavCells++;
                    }
                }
            }
            o.DigCost = o.DigNavCells * b.liftDigCostPerNavCellCents;
            o.Cost += o.DigCost;
            // The outpost digs its room and fills its foundation: neither may take a bridge's deck.
            if (BridgeInNavRect(cx - half, floorRow - (int)Math.Ceiling(b.foundationDepthMeters / WorldConstants.NavCellMeters), cx + half - 1, floorRow + height - 1))
            {
                o.ReasonKey = "build.overlap";
                return o;
            }
            for (int i = 0; i < Facilities.All.Count; i++)
            {
                Facility f = Facilities.All[i];
                if (Math.Abs(f.x - o.X) < f.halfWidth + b.outpostWidthMeters * 0.5 && Math.Abs(f.y - o.Y) < 2.5)
                {
                    o.ReasonKey = "build.overlap";
                    return o;
                }
                if (f.kind == FacilityKind.WorkLamp || f.kind == FacilityKind.SupplyCrate)
                { continue; }
                // Neither building may stand in, or have its floor made inside, the other's room or foundation.
                long fx0;
                long fy0;
                long fx1;
                long fy1;
                FoundationRect(f.kind, f.x, f.y, f.halfWidth, out fx0, out fy0, out fx1, out fy1);
                long nx0;
                long ny0;
                long nx1;
                long ny1;
                FoundationRect(FacilityKind.Outpost, o.X, o.Y, b.outpostWidthMeters * 0.5, out nx0, out ny0, out nx1, out ny1);
                long roomCells = (long)Math.Ceiling(Math.Max(b.outpostHeightMeters, 2.5) / WorldConstants.CellSize);
                if (nx0 <= fx1 && nx1 >= fx0 && ny0 <= fy1 + roomCells && ny1 + roomCells >= fy0)
                {
                    o.ReasonKey = "build.overlap";
                    return o;
                }
            }
            long rx0;
            long ry0;
            long rx1;
            long ry1;
            OutpostRoomCells(o.X, o.Y, out rx0, out ry0, out rx1, out ry1);
            long ox0;
            long oy0;
            long ox1;
            long oy1;
            FoundationRect(FacilityKind.Outpost, o.X, o.Y, b.outpostWidthMeters * 0.5, out ox0, out oy0, out ox1, out oy1);
            // The floor and the ways in on both sides must be real rock: a cave under them leaves a thin slab.
            long strip = (long)Math.Round(0.6 / WorldConstants.CellSize);
            long depth = (long)Math.Round(0.3 / WorldConstants.CellSize);
            if (RectHasCaveCell(ox0, oy0, ox1, oy1) || RectHasCaveCell(rx0 - strip, ry0 - depth, rx0 - 1, ry0 - 1) || RectHasCaveCell(rx1 + 1, ry0 - depth, rx1 + strip, ry0 - 1))
            {
                o.ReasonKey = "build.cave_floor";
                return o;
            }
            if (!ignoreWayIn && !MostlySolid(rx0 - strip, ry0 - depth, rx0 - 1, ry0 - 1) && !MostlySolid(rx1 + 1, ry0 - depth, rx1 + strip, ry0 - 1))
            {
                o.ReasonKey = "build.no_landing";
                return o;
            }
            if (!ignoreMoney && !Wallet.CanAfford(o.Cost))
            {
                o.ReasonKey = "build.no_money";
                return o;
            }
            o.Valid = true;
            return o;
        }

        /// <summary>True if any cave cell lies in the rect of cells (sampled every 2 cm; caves are blobs of a metre or more).</summary>
        public bool RectHasCaveCell(long x0, long y0, long x1, long y1)
        {
            if (!Generator.RectMayHaveCave(x0, y0, x1, y1))
            { return false; }
            for (long y = y0; y <= y1; y += 2)
            {
                for (long x = x0; x <= x1; x += 2)
                {
                    if (Generator.IsCaveCell(x, y))
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>At least half of the rect of cells is solid now (sampled every 5 cm): a floor to walk in on.</summary>
        private bool MostlySolid(long x0, long y0, long x1, long y1)
        {
            int solid = 0;
            int total = 0;
            for (long y = y0 + 2; y <= y1; y += 5)
            {
                for (long x = x0 + 2; x <= x1; x += 5)
                {
                    total++;
                    if (Terrain.IsSolid(x, y))
                    {
                        solid++;
                    }
                }
            }
            return total > 0 && solid * 2 >= total;
        }

        public Facility BuildOutpost(OutpostPlan o)
        {
            return BuildOutpost(o, false);
        }

        /// <summary>auto: built by the crew automation (Facility.auto, saved).</summary>
        public Facility BuildOutpost(OutpostPlan o, bool auto)
        {
            if (!o.Valid || !Wallet.TrySpend(o.Cost, SpendKind.Construction))
            { return null; }
            BalanceData b = Defs.Balance;
            if (o.DigNavCells > 0)
            {
                int half = (int)Math.Ceiling(b.outpostWidthMeters * 0.5 / WorldConstants.NavCellMeters);
                int height = (int)Math.Ceiling(b.outpostHeightMeters / WorldConstants.NavCellMeters);
                int cx = NavGrid.NavOfMeters(o.X);
                int floorRow = NavGrid.NavOfMeters(o.Y);
                ExcavateAndTidy((long)(cx - half) * WorldConstants.NavCellSize, (long)floorRow * WorldConstants.NavCellSize,
                    (long)(cx + half) * WorldConstants.NavCellSize - 1, (long)(floorRow + height) * WorldConstants.NavCellSize - 1);
            }
            // The digging fee is spent for good; demolition refunds the outpost itself.
            Facility f = Facilities.Add(FacilityKind.Outpost, o.X, o.Y, b.outpostWidthMeters * 0.5 - 0.2, o.Cost - o.DigCost, 0);
            f.auto = auto;
            f.lastSaleAt = Math.Max(1e-3, Clock.SimTime);
            Facilities.Add(FacilityKind.WorkLamp, o.X + b.outpostWidthMeters * 0.5 + 0.3, o.Y, 0.2, 0, 0);
            RestoreFoundations();
            Paths.ClearCache();
            return f;
        }

        public void DemolishOutpost(Facility f)
        {
            if (f == null || f.kind != FacilityKind.Outpost)
            { return; }
            Wallet.Refund(f.paidCents, SpendKind.Construction);
            Facilities.Remove(f);
            // The foundation goes with the building. It may hold ground that was put back for free when the outpost
            // was built: left behind it could be mined and sold, over and over.
            long x0;
            long y0;
            long x1;
            long y1;
            FoundationRect(f.kind, f.x, f.y, f.halfWidth, out x0, out y0, out x1, out y1);
            Excavate(x0, y0, x1, y1);
            RestoreFoundations();
            Paths.ClearCache();
        }
    }
}
