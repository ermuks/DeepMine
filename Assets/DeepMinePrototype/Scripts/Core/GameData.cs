using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    // ------------------------------------------------------------------------------------------------
    // JSON data contracts (JsonUtility). Every number here is a tuning value, not a confirmed design value,
    // unless the design document fixed it (1 cm cells, 4 km/h base speed, 1 strike per click, 100,000 m goal).
    // ------------------------------------------------------------------------------------------------

    [Serializable]
    public class MaterialCatalogData
    {
        public string note;
        public float cellSizeMeters;
        public int airId;
        public MaterialEntry[] materials;
    }

    [Serializable]
    public class MaterialEntry
    {
        public int id;
        public string key;
        public string displayNameKo;
        public long massGramsPerCell;
        public long sellCentsPerCell;
        public int hardnessTier;
        public string[] textures;
        public string icon;
        /// <summary>Plain host rock (never the rare find of a stage), and its tone on the map ("#RRGGBB", empty: the built-in table).</summary>
        public bool rock;
        public string mapColor;
    }

    /// <summary>
    /// Stage rules. A stage is one dig from its sale point: stamina never comes back, carrying costs stamina every second,
    /// and the stage after it opens once the mine is goal metres deeper. Cells are 1 cm, so a stage strike is counted in
    /// tens of centimetres: backpacks hold valueDivisor times their grams and a cell sells for 1/valueDivisor of its price.
    /// </summary>
    [Serializable]
    public sealed class StageDef
    {
        public bool enabled;
        /// <summary>Stage walking and climbing only. Resume rolls and upgrade tables keep their original units.</summary>
        public float movementSpeedFactor = 1f;
        /// <summary>Depth (m) each stage must reach, counted from the surface; past the table every stage adds depthStepAfter.</summary>
        public float[] depths = new float[] { 5f, 16f, 40f, 80f, 150f, 240f, 320f, 400f, 500f, 600f, 700f };
        public float depthStepAfter = 100f;
        /// <summary>Stamina lost per second of moving with anything in the backpack (before upgrades).</summary>
        public float carryDrainPerSecond = 1f;
        public float platformWidthMeters = 6f;
        public float platformHeightMeters = 2.4f;
        public float platformFloorMeters = 0.6f;
        public int resumeCount = 10;
        /// <summary>The space a character needs (nav fit); the picture keeps its size.</summary>
        public float fitWidthMeters = 0.3f;
        public float fitHeightMeters = 0.8f;
        /// <summary>Diameter (cm) of one strike per range level: a circle with a ragged rim.</summary>
        public int[] digSizes = new int[] { 10, 12, 15, 19, 24, 30, 37, 45, 54, 64, 75, 87, 100, 114, 129, 145, 162, 180, 199, 219, 240 };
        public int valueDivisor = 100;
        public int dynamiteRadiusCells = 45;
        public float dynamiteThrowSpeed = 7f;
        public float dynamiteFuseSeconds = 1.6f;
        /// <summary>Seconds after the last character is done before the stage closes by itself.</summary>
        public float endDelaySeconds = 1.5f;
        /// <summary>
        /// A worker with stamina left, nothing on its back and no work anywhere (CrewManager's recovery found none) counts
        /// as done for the dig after this many seconds without work. It keeps looking in that time and goes back to work
        /// if ground opens up.
        /// </summary>
        public float noWorkEndSeconds = 60f;
        /// <summary>
        /// Stage entry costs in cents, starting with stage 2. Prices level off when
        /// successive 100 m bands have the same ore pool and similar sale values.
        /// </summary>
        public long[] unlockCents = new long[] {
            15_000, 150_000, 1_200_000, 15_000_000, 150_000_000,
            3_500_000_000, 45_000_000_000, 100_000_000_000, 140_000_000_000, 160_000_000_000,
            180_000_000_000, 190_000_000_000, 200_000_000_000, 210_000_000_000, 220_000_000_000,
            225_000_000_000, 230_000_000_000, 235_000_000_000, 240_000_000_000, 245_000_000_000,
            250_000_000_000
        };
        public float unlockGrowthAfter = 1f;
        /// <summary>
        /// Pickaxe strength per stage (index 0 = stage 1; past the table the last value): 2 loose ground, 3 stone, 4 the
        /// first ores, and up. A stage whose ground is harder (WorldGen) gets that hardness instead.
        /// </summary>
        public int[] powers = new int[] { 2, 3, 4, 5, 6, 7, 9, 10, 12 };
    }

    [Serializable]
    public class BalanceData
    {
        public long startingMoneyCents = 2000;
        public long defaultWorldSeed = 20261127;

        public float playerMoveSpeed = 1.1111111f;
        public float climbSpeedFactor = 0.6f;
        public float gravity = 9.8f;
        public float maxFallSpeed = 14f;
        public float playerMineRate = 1f;
        public float playerMaxStamina = 100f;
        public float staminaPerStrike = 1f;
        public float staminaRegenPerSecond = 2f;
        public long playerBackpackGrams = 2000;
        public float reachMeters = 1.0f;
        public float reachOriginHeight = 0.9f;
        public float swingImpactFraction = 0.55f;
        public int playerQueueLimit = 16;
        public float unloadSeconds = 0.8f;
        /// <summary>Hard rock (WP6u): a worker's swing takes 1000 + step x (hardness - crew power) permille, capped.</summary>
        public int workerHardStepPermille = 500;
        public int workerHardCapPermille = 4000;
        /// <summary>One swing repays at most this share of its planned length of the carried time.</summary>
        public int workerHardRepayPermille = 500;
        public int workerHardDebtCapPermille = 4000;
        /// <summary>crew.power sells only while its next level cuts the crew's recent mining time by this much.</summary>
        public int workerHardSellMinPermille = 10;
        public int workerHardSampleMinCells = 500;
        /// <summary>
        /// Body box of every character. The art is drawn 1.8 m tall; it is shown scaled by VisualScale, so a smaller body
        /// needs smaller tunnels and still matches what is on screen.
        /// </summary>
        public float agentWidthMeters = 0.4f;
        public float agentHeightMeters = 1.2f;
        public const float ArtHeightMeters = 1.8f;

        public float VisualScale
        {
            get { return agentHeightMeters / ArtHeightMeters; }
        }

        /// <summary>Jump (design Logs/Overhaul_v5/design/wp4a_input_motor.md section 4). gravity and maxFallSpeed above shape it too.</summary>
        public float jumpApexMeters = 0.5f;
        public float jumpDistanceMeters = 2.0f;
        /// <summary>"Binary" or "Continuous" (JumpPhysics.HopRecovery).</summary>
        public string jumpHopRecovery = "Binary";
        public float jumpHopCapacityJumps = 2f;
        /// <summary>Simulation seconds after leaving an edge in which Space still takes off (player only).</summary>
        public float playerCoyoteSeconds = 0.08f;
        /// <summary>Real seconds a Space press is remembered (landing, end of a climb step).</summary>
        public float jumpBufferSeconds = 0.12f;
        /// <summary>Simulation seconds A/D must push a wall before my miner climbs it.</summary>
        public float wallClimbHoldSeconds = 0.15f;
        /// <summary>A hop shortened by hop debt that would land this much lower than the full jump waits at the edge instead.</summary>
        public float jumpCrouchDropMeters = 0.3f;
        public float jumpCrouchTraceMeters = 4.0f;
        /// <summary>
        /// Routes may jump (workers and my miner's right-click route). False (the game now): the path graph has ground and
        /// wall moves only, since dug space is climbed anywhere; nobody jumps.
        /// </summary>
        public bool aiJumpEdges = false;
        /// <summary>A route jump may land at most this far below its take-off (deeper is an ordinary drop).</summary>
        public float jumpPlanMaxDropMeters = 1.0f;
        /// <summary>Longest wait at a take-off node for the hop rule before the route is given up and planned again.</summary>
        public float aiJumpWaitTimeoutSeconds = 8f;
        /// <summary>Queued orders go on this long after the last A/D/Space, unless my miner walked further than the max away.</summary>
        public float playerResumeDelaySeconds = 0.5f;
        public float playerResumeMaxMeters = 3.0f;

        [NonSerialized] private JumpConfig jumpCfg;
        [NonSerialized] private bool jumpCfgBuilt;

        /// <summary>Built once from the keys above; bad data logs an error and falls back to the defaults (never a silent zero).</summary>
        public JumpConfig JumpCfg
        {
            get
            {
                if (!jumpCfgBuilt)
                {
                    BuildJumpConfig();
                }
                return jumpCfg;
            }
        }

        public void BuildJumpConfig()
        {
            jumpCfgBuilt = true;
            HopRecovery mode = HopRecovery.Binary;
            if (string.Equals(jumpHopRecovery, "Continuous", StringComparison.OrdinalIgnoreCase))
            {
                mode = HopRecovery.Continuous;
            }
            else if (!string.Equals(jumpHopRecovery, "Binary", StringComparison.OrdinalIgnoreCase))
            {
                UnityEngine.Debug.LogError("Balance.json jumpHopRecovery must be Binary or Continuous, not '" + jumpHopRecovery + "'. Using Binary.");
            }
            string error;
            if (!JumpConfig.TryCreate(jumpApexMeters, jumpDistanceMeters, 0.0, gravity, maxFallSpeed, mode, jumpHopCapacityJumps, out jumpCfg, out error))
            {
                UnityEngine.Debug.LogError("Balance.json jump values rejected (" + error + "). Using the defaults.");
                jumpCfg = JumpConfig.Create(JumpPhysics.DefaultApexMeters, JumpPhysics.DefaultFlatDistanceMeters, 0.0, 9.8, 14.0, HopRecovery.Binary, JumpPhysics.DefaultHopCapacityJumps);
            }
        }

        public long workerBackpackGrams = 5000;
        /// <summary>Seconds of simulation time between two uses of the bought instant return.</summary>
        /// <summary>Most workers the crew can have (hiring and dev spawns stop there; replacing a worker is still allowed).</summary>
        public int maxWorkers = 1000;
        /// <summary>Dig order (right click on ground): half-size of the square of ground around the click that the player clears.</summary>
        public float playerDigRadiusMeters = 0.3f;
        /// <summary>
        /// After every strike, leftovers near it are cleaned up: walls and spikes at most sweepThinCells thick, and pieces
        /// of ground no longer attached to anything within sweepMarginCells of the strike. 0 thin cells = off.
        /// </summary>
        public int sweepThinCells = 3;
        public int sweepMarginCells = 16;
        /// <summary>Building a lift digs out its shaft: non-refundable fee per 10 cm x 10 cm of ground in the way.</summary>
        public long liftDigCostPerNavCellCents = 20;
        /// <summary>Most ground (10 cm cells) one lift may dig out; longer shafts through rock are built in parts or dug first.</summary>
        public int liftDigMaxNavCells = 60000;
        /// <summary>
        /// Ground this deep under HQ, the upgrade terminal and every outpost (and foundationMarginMeters to each side) is
        /// the facility's foundation: nobody can dig it, and it is put back where it is missing.
        /// </summary>
        public float foundationDepthMeters = 0.6f;
        public float foundationMarginMeters = 0.4f;
        /// <summary>Ground closer to open space than revealNearMeters is fully visible; beyond revealFarMeters it is dark.</summary>
        public float revealNearMeters = 0.35f;
        public float revealFarMeters = 0.9f;
        /// <summary>Screen-edge camera scrolling: band width in pixels and speed in screen heights per second.</summary>
        public float edgeScrollPixels = 12f;
        public float edgeScrollScreensPerSecond = 0.9f;
        public int workerReservationTileCells = 40;
        public int workerJobSearchNodes = 4000;
        public float workerDecisionInterval = 0.35f;
        public float workerStuckRescueSeconds = 45f;
        /// <summary>A worker called to my miner and given no order goes back to work after this long.</summary>
        public float workerCallWaitSeconds = 25f;
        /// <summary>Free work (Auto): how much one metre of depth is worth when choosing what to dig (0 = nearest only).</summary>
        public float workerAutoDepthBias = 3f;
        /// <summary>Free work: how many places a job search compares before choosing (other orders: 5).</summary>
        public int workerAutoCandidates = 24;
        /// <summary>Free work: what one metre to the side of the dig front costs when choosing what to dig (0 = anywhere).</summary>
        public float workerAutoSiteBias = 2f;
        /// <summary>Free work: after this many sale trips a worker looks round for better ground instead of going on at its spot (0 = never).</summary>
        public int workerAutoLookEveryTrips = 3;

        public float environmentMinutesPerRealSecond = 5f;
        public float startHour = 7f;
        public float sunriseHour = 6f;
        public float sunsetHour = 18f;

        public float liftDwellSeconds = 0.8f;
        public float liftPlatformWidthMeters = 3.0f;
        public float liftMinLengthMeters = 1.0f;
        public long liftBaseCostCents = 50000;
        public long liftCostPerMeterCents = 5000;
        public float liftClearanceHeightMeters = 1.9f;
        public float liftWaitTimeoutSeconds = 40f;

        public long outpostCostCents = 300000;
        public float outpostWidthMeters = 2.8f;
        public float outpostHeightMeters = 2.2f;

        /// <summary>A bridge: a plank deck over open air that characters walk on. Price per metre (length rounded up to 10 cm), at least the minimum.</summary>
        public long bridgeCostPerMeterCents = 4000;
        public long bridgeMinCostCents = 4000;
        public float bridgeMinLengthMeters = 0.5f;
        public float bridgeMaxLengthMeters = 12f;
        /// <summary>Deck thickness in 1 cm cells: the top part of one 10 cm nav row, so the whole row is closed and its top is a floor.</summary>
        public int bridgeThicknessCells = 8;
        /// <summary>Each end must have a standing place (ground, or another bridge) this close to it.</summary>
        public float bridgeEndReachMeters = 0.3f;
        /// <summary>All open space below the surface carries the climbing frame (NavGrid.OpenIsFrame). Off only for tests of the bare motor.</summary>
        public bool frameEverywhere = true;
        /// <summary>The stage rules (one dig per stamina bar, a sale point per stage). Null or off: the endless mine of before.</summary>
        public StageDef stage;

        public float[] zoomPixelsPerCell = new float[] { 6f, 4f, 3f, 2f, 1f, 0.5f, 0.25f };
        /// <summary>Used only when the camp picture cannot decide (no camp): a new mine otherwise picks the closest zoom that shows the whole camp.</summary>
        public int defaultZoomIndex = 4;
        public int referenceWidth = 1920;
        public int referenceHeight = 1280;

        public int maxParticles = 320;
        public int pathExpansionsPerFrame = 16000;
        public int playerPathMaxNodes = 250000;
        public int workerPathMaxNodes = 60000;
        public float autosaveSeconds = 120f;
        /// <summary>Crew automation (MineDirector): tick, budgets, thresholds. See Logs/Automation/AUTOMATION_SPEC.md section 2.6.</summary>
        public AutomationBalance automation = new AutomationBalance();
        public float oilFieldDepthMeters = 1000f;
        /// <summary>Running costs (wages, lift operation, sale point upkeep). All zero = no upkeep (data before the economy pass).</summary>
        public EconomyBalance economy = new EconomyBalance();
    }

    /// <summary>
    /// Upkeep, per game minute: every worker costs wageBaseCents + wageGearPermille of the crew gear's per-earner price; a lift
    /// costs liftWagesPer100m wages per 100 m, a sale point outpostWages wages. Billed every upkeepEverySeconds. The wallet
    /// never goes below zero: what it cannot pay is owed (at most arrearsCapMinutes of upkeep, the rest is waived) and paid
    /// from the next sales. See Logs/Economy/ECONOMY_SPEC.md.
    /// </summary>
    [Serializable]
    public class EconomyBalance
    {
        public float upkeepEverySeconds = 10f;
        public long wageBaseCents;
        public int wageGearPermille;
        public float liftWagesPer100m;
        public float outpostWages;
        public float arrearsCapMinutes = 1f;
        /// <summary>The automation keeps this many minutes of upkeep in the wallet.</summary>
        public float upkeepReserveMinutes = 1f;
    }

    /// <summary>Tuning of the crew automation. Times are simulation seconds, lengths metres, shares 0..1.</summary>
    [Serializable]
    public class AutomationBalance
    {
        public float tickSeconds = 0.5f;
        public int patchSamplesPerTick = 24;
        public int planCallsPerTick = 6;
        public int probeQueriesPerTick = 1;
        public int assignPerTick = 8;
        public float shaftWidthMeters = 3f;
        public float shaftZoneStepMeters = 6f;
        public int shaftFaceWorkersPerLane = 4;
        public int shaftMaxLanes = 2;
        public float shaftStartSearchMeters = 30f;
        public float shaftHqClearMeters = 4f;
        public float shaftProbeDepthMeters = 40f;
        public float landingDepthMeters = 1.5f;
        public float landingHeightMeters = 2f;
        public float landingFloorMeters = 0.3f;
        public int landingMinNodes = 3;
        public float landingSpacingMinMeters = 8f;
        public float landingSpacingMaxDepth = 40f;
        public float landingSpacingMaxProfit = 24f;
        public float liftGapOnDepth = 10f;
        public float liftGapOnProfit = 20f;
        public float liftGapOff = 5f;
        public float liftGapHold = 60f;
        public float liftCooldown = 90f;
        public float liftNewClimbShare = 0.12f;
        public float liftNewHaulPerTrip = 40f;
        public float liftNewHold = 120f;
        public float queueOnFactor = 1.5f;
        public float queueOffFactor = 0.5f;
        public float queueHold = 300f;
        public float saleLegOnDepth = 35f;
        public float saleLegOnProfit = 45f;
        public float saleLegOff = 20f;
        public float saleLegHold = 120f;
        public float saleGapMin = 15f;
        /// <summary>Stage 3b: a sale point is kept within this many metres above the active shaft face (0 = off).</summary>
        public float faceSaleGapMeters = 12f;
        /// <summary>Stage 3b: a face sale point must be reached from the face on foot within this many seconds.</summary>
        public float faceSaleMaxRouteSeconds = 45f;
        /// <summary>Stage 3b: the shaft bottom passes rock floating in the lane only after standing still this long (s).</summary>
        public float remnantWaitSeconds = 240f;
        /// <summary>Stage 3b: seconds after the face reached a landing's floor before the director helps clear its alcove (0 = off).</summary>
        public float alcoveAssistSeconds = 60f;
        /// <summary>Stage 4: an auto sale point nobody sold at for this many game minutes (0: never retired) ...</summary>
        public float retireIdleMinutes = 20f;
        /// <summary>... and that lies this many metres above the deepest dug ground is taken down (MineDirector.TickRetire).</summary>
        public float retireAboveFaceMeters = 60f;
        public float outpostCooldown = 180f;
        public float detourOn = 1.8f;
        public float detourOff = 1.3f;
        public float bridgeCooldown = 300f;
        public float areaPatchMeters = 2f;
        public int areaMaxPatchesW = 4;
        public int areaMaxPatchesH = 2;
        public int areaWorkers = 4;
        public float areaReachDepth = 12f;
        public float areaReachProfit = 40f;
        public float areaMinDwellSeconds = 120f;
        public float shaftShareDepth = 0.5f;
        public float shaftShareProfit = 0.2f;
        public int shaftMinWorkers = 2;
        public float siteLiftBaseSeconds = 30f;
        public float siteLiftPerMeterSeconds = 0.6f;
        public float siteOutpostSeconds = 45f;
        public float siteBridgeBaseSeconds = 10f;
        public float siteBridgePerMeterSeconds = 1.5f;
        public int siteMaxBuildersLift = 4;
        public int siteMaxBuildersOutpost = 3;
        public int siteMaxBuildersBridge = 2;
        public float siteStallSeconds = 120f;
        public float siteAccessTimeout = 180f;
        public float siteBudgetSwitchSeconds = 300f;
        public float candidateBlacklistSeconds = 600f;
        public float[] backoffSeconds = new float[] { 30f, 60f, 120f, 240f, 600f };
        public float liftHoldTimeout = 30f;
        public float watchdogSeconds = 600f;
        public int budgetPercentDefault = 40;
        public int reserveMinutesDefault = 0;
        public float budgetCapMinutes = 20f;
        public float investEverySeconds = 10f;
        public float paybackMinutesDepth = 20f;
        public float paybackMinutesProfit = 10f;
        /// <summary>
        /// Economy: while the automation's account is nearly full (surplusAccountShare of its cap) the investor accepts this
        /// many times the payback limit, so a full account buys smaller gains instead of idling. 1 = off (data without it).
        /// </summary>
        public float surplusPaybackFactor = 1f;
        public float surplusAccountShare = 0.8f;
        /// <summary>Economy: when nothing pays back within the limit, the best level that pays back within this many times it (1 = off).</summary>
        public float idlePaybackFactor = 1f;
        // ---- stage 2 (work areas, outposts, bridges, access, widening, pre-dig)
        /// <summary>An area whose ground did not shrink for this long is closed (and its place blacklisted for a while).</summary>
        public float areaStallSeconds = 300f;
        /// <summary>No gallery stays open longer than this: the plan is re-read from the ore field.</summary>
        public float areaMaxSeconds = 900f;
        /// <summary>A worker given an area while digging switches at its next sale, or after this long at the latest.</summary>
        public float areaPendingSeconds = 60f;
        /// <summary>Gallery workers sent to help dig a landing alcove once the shaft has reached it.</summary>
        public int alcoveHelpers = 2;
        /// <summary>Before galleries have a landing to grow from, the shaft crew may grow to this times shaftFaceWorkersPerLane.</summary>
        public float earlyShaftFactor = 2f;
        /// <summary>Shaft start score lost per metre between the lane and the camp (stage 3b: 3, was a fixed 0.8; the lane 16 m from the camp cost the early haul).</summary>
        public float shaftStartDistanceWeight = 3f;
        /// <summary>Depth first: the shaft wants more face workers than a lane holds for this long -> second lane.</summary>
        public float widenFaceHoldSeconds = 600f;
        public float probeTimeoutSeconds = 60f;
        public float accessProbeEvery = 30f;
        public float bridgeGapMinMeters = 0.5f;
        /// <summary>Lift space dug ahead per director tick while the builders work (nav rows of 10 cm).</summary>
        public int preDigRowsPerTick = 2;
        public int preDigMaxRowsPerTick = 4;
    }

    [Serializable]
    public class ToolDef
    {
        public string id;
        public string nameKey;
        public string sprite;
        public string shape;
        public int[] sizes;
        public int[] widths;
        public int powerBonus;
        public float rateMultiplier = 1f;
        public string unlockUpgrade;
        public bool crewUsable;
    }

    [Serializable]
    public class ToolTable
    {
        public ToolDef[] tools;
    }

    [Serializable]
    public class UpgradeDef
    {
        public string id;
        public string category;
        public string nameKey;
        public string descKey;
        public string icon;
        public string unit;
        public float[] values;
        public long[] costs;
        public string requires;
        public int requiresLevel;
        /// <summary>Depth tier of each purchase (zones[L] = zone index needed to buy level L+1); empty = no depth gate.</summary>
        public int[] zones;
        /// <summary>The price is per earner: costs[L] x (1 + workers). Equipment for the whole crew, contracts for every seller.</summary>
        public bool perEarner;
        /// <summary>Crew gear: a new hire is equipped with it (part of the hire price and of the wage).</summary>
        public bool gear;
        /// <summary>No longer sold (stage rules): kept so that what reads it finds level 0, never offered or bought.</summary>
        public bool retired;
        /// <summary>Sheet group: recruit, carry, mining, body (display only).</summary>
        public string group;
        /// <summary>The upgrade web: the nodes this one hangs from. One of them owned opens it (with "requires", which must hold as well).</summary>
        public string[] from;
        /// <summary>The upgrade web: column and row of its node (row grows downward); empty = not in the web.</summary>
        public float[] web;
        /// <summary>The skill web's later tiles of this skill (5 levels each after the first), as x,y pairs.</summary>
        public float[] webMore;
        /// <summary>Sales stop at this level; levels already bought stay (-1 = no cap).</summary>
        public int maxBuyLevel = -1;
        /// <summary>The skill web: what a later tile of the chain waits for besides the tile before it (see SkillNeed).</summary>
        public SkillNeed[] needs;
    }

    /// <summary>
    /// A later tile of a skill's chain (5 levels each) is sold only once another skill has reached a level: the first level
    /// of tile `tier` (0 = levels 1-5, 1 = levels 6-10, ...) waits for skill `id` at `level`.
    /// </summary>
    [Serializable]
    public class SkillNeed
    {
        public int tier;
        public string id;
        public int level;
    }

    /// <summary>A depth zone: tier levels unlock and the market pays more once the mine reaches its top.</summary>
    [Serializable]
    public class ZoneDef
    {
        public float depth;
        public string key;
        public int marketPermille = 1000;
    }

    [Serializable]
    public class UpgradeTable
    {
        public ZoneDef[] zones;
        public UpgradeDef[] upgrades;
    }

    [Serializable]
    public class StratumDef
    {
        public string material;
        public float maxDepth;
        public float jitterMeters;
        public int jitterScale = 128;
    }

    [Serializable]
    public class DepositDef
    {
        public string material;
        public float minDepth;
        public float maxDepth;
        public float fadeMeters = 1f;
        public float threshold = 0.5f;
        public int scaleX = 64;
        public int scaleY = 32;
        public int detailScale = 8;
        public float detailWeight = 0.3f;
    }

    /// <summary>Natural caves: at most one per cell of a coarse region grid (see WorldGenerator.CaveAt). Lengths in metres.</summary>
    [Serializable]
    public class CaveGenDef
    {
        public bool enabled = true;
        public float regionWidth = 20f;
        public float regionHeight = 11f;
        public float chance = 0.9f;
        public float marginMeters = 1.5f;
        public float minDepth = 6f;
        public float campHalfWidth = 20f;
        public float campDepth = 20f;
        public float radiusXMin = 1.5f;
        public float radiusXMax = 5f;
        public float radiusYMin = 1f;
        public float radiusYMax = 2.5f;
        public float wobble = 0.22f;
        /// <summary>Geodes: between these depths some caves are near-round hollows lined with crystal inside a shell.</summary>
        public float geodeMinDepth = 0f;
        public float geodeMaxDepth = 0f;
        public float geodeChance = 0f;
        public float geodeRadiusMin = 1.6f;
        public float geodeRadiusMax = 2.3f;
        /// <summary>How far the hollow is from a circle: its width and height differ by up to this fraction.</summary>
        public float geodeSquash = 0.12f;
        public float geodeCrystalMeters = 0.35f;
        public float geodeShellMeters = 0.55f;
        public string geodeShell = "";
        public string geodeCrystal = "";
    }

    /// <summary>
    /// Magma bodies: long flat lenses of liquid rock, full to the wall (no air inside), each wrapped in a shell. One per
    /// region at most. Magma that comes to touch air crusts over into the shell rock after crustMin..crustMax seconds.
    /// </summary>
    [Serializable]
    public class MagmaGenDef
    {
        public bool enabled = false;
        public float minDepth = 245f;
        public float regionWidth = 64f;
        public float regionHeight = 24f;
        public float chance = 0.45f;
        public float marginMeters = 2f;
        public float radiusXMin = 8f;
        public float radiusXMax = 22f;
        public float radiusYMin = 1.2f;
        public float radiusYMax = 2.8f;
        public float wobble = 0.2f;
        public float shellMeters = 0.8f;
        public string material = "Magma";
        public string shell = "Obsidian";
        public float crustMinSeconds = 40f;
        public float crustMaxSeconds = 90f;
    }

    [Serializable]
    public class WorldGenData
    {
        public StratumDef[] strata;
        public DepositDef[] deposits;
        public CaveGenDef caves;
        public MagmaGenDef magma;
    }

    /// <summary>Data/Progression.json: worker levels, XP per kg and mining tiers (validated by ProgressionRules.Build).</summary>
    [Serializable]
    public class ProgressionData
    {
        public int schema;
        public int maxTier;
        public int maxLevel;
        public ProgressionCurveDef curve;
        public ProgressionTierDef[] tiers;
        public ProgressionMaterialDef[] materials;
        public ProgressionStratumDef[] strata;
        public ProgressionLegacyDef legacy;
    }

    [Serializable]
    public class ProgressionCurveDef
    {
        public int @base;
        public double ratio;
        public int step;
        public int roundTo;
        public string rounding;
    }

    [Serializable]
    public class ProgressionTierDef
    {
        public int tier;
        public int xpPerKg;
        public int requiredLevel;
        public int recruitStage;
    }

    [Serializable]
    public class ProgressionMaterialDef
    {
        public string key;
        public int tier;
    }

    [Serializable]
    public class ProgressionStratumDef
    {
        public string material;
        public int tier;
    }

    [Serializable]
    public class ProgressionLegacyDef
    {
        public ProgressionHardnessDef[] hardnessFloor;
    }

    [Serializable]
    public class ProgressionHardnessDef
    {
        public string key;
        public int hardness;
    }

    [Serializable]
    public class RecruitmentData
    {
        public bool firstResumeImmediately = true;
        public float baseIntervalSeconds = 300f;
        public int maxPendingResumes = 12;
        public long hireBaseCostCents = 25000;
        public int hireCostGrowthPermille = 1120;
        /// <summary>A hire also pays this permille of the crew gear's per-earner price (0 = fee only).</summary>
        public int hireGearPermille;
        public float mineRateMin = 0.5f;
        public float mineRateMax = 2.0f;
        public float moveKmhMin = 3f;
        public float moveKmhMax = 7f;
        public float staminaMin = 50f;
        public float staminaMax = 200f;
        public float talentShiftPerLevel = 0.1f;
        public int ageMin = 19;
        public int ageMax = 63;
    }

    [Serializable]
    public class LocList
    {
        public string[] ko;
        public string[] en;

        public int Count
        {
            get { return ko == null ? 0 : ko.Length; }
        }

        public string Get(int index, bool korean)
        {
            string[] arr = korean ? ko : en;
            if (arr == null || arr.Length == 0)
            { return string.Empty; }
            if (index < 0)
            {
                index = 0;
            }
            return arr[index % arr.Length];
        }
    }

    [Serializable]
    public class ResumeTextData
    {
        public LocList surnames;
        public LocList givenNames;
        public LocList schools;
        public LocList majors;
        public LocList hobbies;
        public LocList skills;
        public LocList families;
        public LocList previousJobs;
        public LocList motivations;
        public LocList foods;
        public LocList drinks;
        public LocList games;
    }

    [Serializable]
    public class LocEntry
    {
        public string key;
        public string ko;
        public string en;
        /// <summary>Japanese; empty falls back to English.</summary>
        public string ja;
    }

    [Serializable]
    public class LocTable
    {
        public LocEntry[] entries;
    }

    [Serializable]
    public class DialogueMoveDef
    {
        public string id;
        public string topic;
        public string intent;
        public string[] after;
        public string trigger;
        public string speaker;
        public string[] cond;
        public string[] set;
        public float weight = 1f;
        public bool ends;
        public string[] ko;
        public string[] en;
    }

    [Serializable]
    public class DialogueTopicDef
    {
        public string id;
        public float baseWeight = 1f;
        public string[] boost;
        public int minParticipants = 1;
    }

    [Serializable]
    public class DialogueData
    {
        public DialogueTopicDef[] topics;
        public DialogueMoveDef[] moves;
    }

    public enum Language
    {
        Korean = 0,
        English = 1,
        Japanese = 2
    }

    /// <summary>Key/value UI strings for Korean and English.</summary>
    public sealed class Localization
    {
        private readonly Dictionary<string, LocEntry> entries = new Dictionary<string, LocEntry>();
        public Language Current = Language.Korean;

        public bool IsKorean
        {
            get { return Current == Language.Korean; }
        }

        public void Load(LocTable table)
        {
            if (table == null || table.entries == null)
            { return; }
            for (int i = 0; i < table.entries.Length; i++)
            {
                LocEntry e = table.entries[i];
                if (e == null || string.IsNullOrEmpty(e.key))
                { continue; }
                entries[e.key] = e;
            }
        }

        public bool Has(string key)
        {
            return key != null && entries.ContainsKey(key);
        }

        public string T(string key)
        {
            LocEntry e;
            if (key == null || !entries.TryGetValue(key, out e))
            { return key ?? string.Empty; }
            string s = Current == Language.Korean ? e.ko : (Current == Language.Japanese ? e.ja : e.en);
            if (string.IsNullOrEmpty(s))
            {
                s = e.en;
            }
            if (string.IsNullOrEmpty(s))
            {
                s = e.ko;
            }
            return s ?? key;
        }

        public string F(string key, params object[] args)
        {
            string fmt = T(key);
            try
            {
                return string.Format(fmt, args);
            }
            catch (FormatException)
            {
                return fmt;
            }
        }
    }

    /// <summary>Parsed, indexed game definitions. Built from JSON text so tests can load the same files as the game.</summary>
    public sealed class GameDefinitions
    {
        public BalanceData Balance;
        public MaterialDatabase Materials;
        public ToolDef[] Tools;
        public UpgradeDef[] Upgrades;
        /// <summary>Depth zones (tiers, market); one zone at 0 m when the data has none.</summary>
        public ZoneDef[] Zones;
        public WorldGenData WorldGen;
        public RecruitmentData Recruitment;
        public ResumeTextData ResumeText;
        public DialogueData Dialogue;
        /// <summary>Worker levels, XP and mining tiers (Data/Progression.json).</summary>
        public ProgressionRules Progression;
        public Localization Loc = new Localization();

        private readonly Dictionary<string, ToolDef> toolsById = new Dictionary<string, ToolDef>();
        private readonly Dictionary<string, UpgradeDef> upgradesById = new Dictionary<string, UpgradeDef>();

        public static GameDefinitions FromJson(string balance, string materials, string tools, string upgrades, string worldGen, string recruitment, string resumeText, string dialogue, string localization, string progression)
        {
            GameDefinitions d = new GameDefinitions();
            d.Balance = Parse<BalanceData>(balance) ?? new BalanceData();
            MaterialCatalogData mat = Parse<MaterialCatalogData>(materials);
            if (mat == null)
            {
                throw new InvalidOperationException("MaterialCatalog.json is missing or invalid.");
            }
            LocTable loc = Parse<LocTable>(localization);
            d.Loc.Load(loc);
            d.Materials = MaterialDatabase.Build(mat, d.Loc);
            ToolTable tt = Parse<ToolTable>(tools);
            d.Tools = tt != null && tt.tools != null ? tt.tools : new ToolDef[0];
            UpgradeTable ut = Parse<UpgradeTable>(upgrades);
            d.Upgrades = ut != null && ut.upgrades != null ? ut.upgrades : new UpgradeDef[0];
            d.Zones = ut != null && ut.zones != null && ut.zones.Length > 0 ? ut.zones : new ZoneDef[] { new ZoneDef() };
            d.WorldGen = Parse<WorldGenData>(worldGen) ?? new WorldGenData();
            d.Recruitment = Parse<RecruitmentData>(recruitment) ?? new RecruitmentData();
            d.ResumeText = Parse<ResumeTextData>(resumeText) ?? new ResumeTextData();
            d.Dialogue = Parse<DialogueData>(dialogue) ?? new DialogueData();
            // No silent defaults: a missing or inconsistent progression table would leave materials nobody may mine.
            d.Progression = ProgressionRules.Build(Parse<ProgressionData>(progression), d.Materials, d.WorldGen);
            for (int i = 0; i < d.Tools.Length; i++)
            {
                d.toolsById[d.Tools[i].id] = d.Tools[i];
            }
            for (int i = 0; i < d.Upgrades.Length; i++)
            {
                d.upgradesById[d.Upgrades[i].id] = d.Upgrades[i];
            }
            return d;
        }

        private static T Parse<T>(string json) where T : class
        {
            if (string.IsNullOrEmpty(json))
            { return null; }
            return JsonUtility.FromJson<T>(json);
        }

        public ToolDef GetTool(string id)
        {
            ToolDef t;
            if (id != null && toolsById.TryGetValue(id, out t))
            { return t; }
            return Tools.Length > 0 ? Tools[0] : null;
        }

        public UpgradeDef GetUpgrade(string id)
        {
            UpgradeDef u;
            if (id != null && upgradesById.TryGetValue(id, out u))
            { return u; }
            return null;
        }
    }
}
