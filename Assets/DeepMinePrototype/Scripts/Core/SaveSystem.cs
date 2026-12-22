using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using UnityEngine;

namespace DeepMine
{
    [Serializable]
    public class AgentSave
    {
        public double x;
        public double y;
        public int nx;
        public int ny;
        public float stamina;
        public long[] backpack;
        public MoodState mood;
        public double lastSurface;
        public long cellsMined;
    }

    [Serializable]
    public class WorkerSave
    {
        public string officeName;
        public bool favorite;
        public int stars, starXp;
        public int cartHauls;
        public StaffLoadout gear;
        public long cartGrams, cartRemainder;
        public long shiftMinedGrams, shiftSoldGrams;
        public int[] training;
        public int id;
        public Resume resume;
        public AgentSave agent;
        public int order;
        public bool stopped;
        public int team;
        public bool hasZone;
        public long zx0;
        public long zy0;
        public long zx1;
        public long zy1;
        public double anchorX;
        public double anchorY;
        public double hiredAt;
        public bool dismissing;
        public bool hasWorkSpot;
        public int workNx;
        public int workNy;
        public int buildSiteId = -1;
        public bool directed;
        public bool manualOrder;
        public int pendingAreaId = -1;
        public int areaId = -1;
        public float lastSaleLeg;
        public double tripStartAt = -1;
        public bool tripSold;
        /// <summary>Worker level; 0 = a save from before levels (migrated on load, see ProgressionMigration).</summary>
        public int level;
        public long xpMilli;
        public int startLevel;
        public long earnedXpMilli;
        public long soldGrams;
    }

    [Serializable]
    public class UpgradeLevelSave
    {
        public string id;
        public int level;
    }

    /// <summary>A lift of an older save: read only to pay back what it cost (lifts are gone).</summary>
    [Serializable]
    public class LiftSave
    {
        public int id;
        public bool vertical;
        public int nx0;
        public int ny0;
        public int nx1;
        public int ny1;
        public long paid;
        public bool auto;
    }

    [Serializable]
    public class BridgeSave
    {
        public int id;
        public int nx0;
        public int nx1;
        public int topNy;
        public long paid;
        public bool auto;
    }

    /// <summary>Older saves only: one 32 x 32 chunk of bought climbing frame, 32 rows of bits (read for the refund, never written).</summary>
    [Serializable]
    public class FootingSave
    {
        public int cx;
        public int cy;
        public int[] rows;
    }

    [Serializable]
    public class RungSave
    {
        public int id;
        /// <summary>Older saves only (1 rope, 0 straight footpath): both are read as cells of the frame.</summary>
        public int kind;
        public int nx0;
        public int ny0;
        public int nx1;
        public int ny1;
        public long paid;
        public bool auto;
    }

    [Serializable]
    public class ChunkSave
    {
        public int x;
        public int y;
        public bool allAir;
        public string rle;
    }

    [Serializable]
    public class SettingsSave
    {
        public int language;
        public bool dialogueBubbles = true;
        public bool autoReturn = true;
        public int zoomIndex = 3;
    }

    [Serializable]
    public class SaveData
    {
        public const int CurrentVersion = 1;
        public int version = CurrentVersion;
        /// <summary>Terrain generation the stored chunks were dug from: 0 = before natural caves (carved in on load).</summary>
        public const int CaveGeneration = 1;
        public string savedAtUtc;
        public long seed;
        public int caves;
        public double simTime;
        public double gameMinutes;
        public string wallet;
        public string earned;
        public string spent;
        /// <summary>Economy schema of the upgrade levels (0 = before depth tiers; see EconomyMigration).</summary>
        public int economy;
        /// <summary>Worker level schema (0 = before levels; see ProgressionMigration). The version stays 1 (D9 N16).</summary>
        public int progression;
        /// <summary>First sale of each tier, overall and by a worker who reached it while employed (game time; -1 not yet, -2 inherited).</summary>
        public double[] tierFirstSoldAt;
        public double[] tierFirstQualifiedAt;
        /// <summary>Upkeep owed (cents); absent in older saves = nothing owed.</summary>
        public string arrears;
        public long maxMinedDepthCells;
        public long frontCellX;
        public bool hasFront;
        public double maxReachedDepth;
        public bool goalReached;
        // The classic depth goal in an older save is never evidence of a pipe installation.
        public bool oilPipeInstalled;
        public long relicSeed; // Zero in saves with the old, stage-assigned locations.
        public RelicState[] relics;
        public int relicMinedCm;
        public long relicExtraCells;
        public ColonySave colony;
        public ExplorationSave exploration;
        public int expeditionKit; // Only a legacy benefit, never a new selection.
        public int workerGradeVersion;
        public bool hasLeftOffice, skipCommute;
        public int pickRelief, climbTraining;
        public BasinSave basinProgress; // pre-integration saves only
        public OldNestSave nest; // read only for existing saves
        public DigProgress digProgress;
        public CrewLifeSave crewLife;
        public MineLampSave mineLamp;
        public ShiftCargoSave cargoRun;
        /// <summary>Stage rules (0 = a save from before them): the stage, whether its depth is dug, the deepest cell and the sale point.</summary>
        public int stageNumber;
        public bool stageCleared;
        public string pendingHeartSales;
        public OreMarketSave market;
        public WorkShiftSave workShift;
        public long stageDeepX;
        public long stageDeepY;
        public int stagePost;
        /// <summary>Hires made since the last dig ended (absent in older saves = 0: the round's hires are all left).</summary>
        public int stageHires;
        public WorkshopSave workshop;
        public DrawSave draws;
        public SupplySave supplies;
        public BakerySave bakery; // Migration only. All new saves use bathhouse.
        public BathhouseSave bathhouse;
        /// <summary>Highest stage paid for (absent in older saves = 0: they had no prices, see Apply).</summary>
        public int stageUnlocked;
        /// <summary>Table 2 introduced the longer depth bands. Earlier saves have 0 or 1.</summary>
        public const int LongStageBands = 2;
        public int stageTables;
        /// <summary>Oil field milestones (game time, -1 = not yet; absent in older saves = not yet).</summary>
        public double oilFieldReachedAt = -1;
        public double oilFirstSoldAt = -1;
        public long oilCellsSold;
        public long crudeCellsSold;
        public bool devToolsUsed;
        public string playerTool;
        public AgentSave player;
        public List<WorkerSave> workers = new List<WorkerSave>();
        public List<Resume> resumes = new List<Resume>();
        public bool recruitUnlocked;
        public double nextResumeAt;
        public int resumeSerial;
        public int hiredCount;
        /// <summary>Highest recruit stage unlocked; 0 = before stages (read as 1, then raised to what the qualified-sale markers prove).</summary>
        public int recruitStage;
        /// <summary>Resumes pushed out of the full queue since the player last acknowledged the count.</summary>
        public int resumeEvictedSinceAck;
        public int nextWorkerId;
        public List<UpgradeLevelSave> upgrades = new List<UpgradeLevelSave>();
        public List<Facility> facilities = new List<Facility>();
        public int nextFacilityId;
        /// <summary>Older saves only: never written.</summary>
        public List<LiftSave> lifts = new List<LiftSave>();
        public List<BridgeSave> bridges = new List<BridgeSave>();
        public List<RungSave> rungs = new List<RungSave>();
        public int nextRungId;
        public List<FootingSave> footing = new List<FootingSave>();
        public int nextBridgeId;
        public List<ChunkSave> chunks = new List<ChunkSave>();
        public SettingsSave settings = new SettingsSave();
        public ulong dialogueRng;
    }

    /// <summary>One kept save, as its file name tells it (nothing of the file is read).</summary>
    public struct SaveEntry
    {
        public string Slot;
        /// <summary>Local time it was written, yyyyMMdd-HHmmss: also the order of the list.</summary>
        public string Stamp;
        public int Day;
        public int Workers;
        public BigInteger Cents;
    }

    /// <summary>
    /// Versioned JSON save. Writes to a temp file then atomically replaces the slot, keeping a .bak of the previous save.
    /// Saving is a pure snapshot: it never pays, mines or changes simulation state.
    /// </summary>
    public static class SaveSystem
    {
        internal const string MainSlot = "slot0";

        /// <summary>What one nav cell of climbing frame cost while it was bought (footingCostPerCellCents then).</summary>
        private const long LegacyFootingCents = 100;
        public static string DefaultDirectory
        {
            get { return Path.Combine(Application.persistentDataPath, "saves"); }
        }

        public static string SlotPath(string dir, string slot)
        {
            return Path.Combine(dir, slot + ".json");
        }

        // ------------------------------------------------------------------ capture

        public static SaveData Capture(GameWorld w, SettingsSave settings)
        {
            SaveData d = new SaveData();
            d.savedAtUtc = DateTime.UtcNow.ToString("o");
            d.seed = (long)w.Seed;
            d.caves = SaveData.CaveGeneration;
            d.simTime = w.Clock.SimTime;
            d.gameMinutes = w.Clock.GameMinutes;
            d.wallet = w.Wallet.BalanceCents.ToString();
            d.earned = w.Wallet.LifetimeEarnedCents.ToString();
            d.spent = w.Wallet.LifetimeSpentCents.ToString();
            d.economy = EconomyMigration.Schema;
            d.progression = ProgressionMigration.Schema;
            d.tierFirstSoldAt = (double[])w.Progression.TierFirstSoldAt.Clone();
            d.tierFirstQualifiedAt = (double[])w.Progression.TierFirstQualifiedAt.Clone();
            d.arrears = w.Wallet.ArrearsCents.ToString();
            d.maxMinedDepthCells = w.MaxMinedDepthCells;
            d.frontCellX = w.FrontCellX;
            d.hasFront = w.HasFront;
            d.maxReachedDepth = w.MaxReachedDepthMeters;
            d.goalReached = w.GoalReached;
            d.oilPipeInstalled = w.OilPipeInstalled;
            d.relics = w.CaptureRelics();
            d.relicMinedCm = w.RelicMinedCm;
            d.relicExtraCells = w.RelicExtraCells;
            d.colony = w.CaptureColony();
            d.exploration = w.CaptureExploration();
            d.expeditionKit = w.LegacyToolId;
            d.workerGradeVersion = 1;
            d.hasLeftOffice = w.CanSkipCommute;
            d.pickRelief = w.TrainingLevel(PlayerSkill.Efficiency);
            d.climbTraining = w.TrainingLevel(PlayerSkill.ClimbSpeed);
            d.skipCommute = w.SkipCommute;
            d.digProgress = w.CaptureDigProgress();
            d.crewLife = w.CaptureCrewLife();
            d.relicSeed = unchecked((long)w.RelicSeed);
            d.stageNumber = w.StageNumber;
            d.mineLamp = w.CaptureMineLamp();
            d.cargoRun = w.CaptureCargoRun();
            d.workshop = w.CaptureWorkshop();
            d.draws = w.CaptureDraws();
            d.supplies = w.CaptureSupplies();
            d.bathhouse = w.CaptureBathhouse();
            d.stageCleared = w.StageCleared;
            d.pendingHeartSales = w.PendingHeartSales.ToString();
            d.market = w.Market.Capture();
            d.workShift = w.CaptureWorkShift();
            d.stageDeepX = w.StageDeepCellX;
            d.stageDeepY = w.StageDeepCellY;
            d.stagePost = w.StagePostId;
            d.stageHires = w.HiresThisRound;
            d.stageUnlocked = w.StageUnlocked;
            d.stageTables = SaveData.LongStageBands;
            d.oilFieldReachedAt = w.OilFieldReachedAt;
            d.oilFirstSoldAt = w.OilFirstSoldAt;
            d.oilCellsSold = w.OilCellsSold;
            d.crudeCellsSold = w.CrudeCellsSold;
            d.devToolsUsed = w.DevToolsUsed;
            d.playerTool = w.PlayerToolId;
            d.player = CaptureAgent(w.Player);
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                WorkerSave s = new WorkerSave();
                s.id = a.Id;
                s.officeName = a.OfficeName;
                s.favorite = a.Favorite;
                s.stars=a.Stars;
                s.starXp=a.StarXp;
                s.cartHauls = a.CartHauls;
                s.gear = a.Loadout?.Copy(!a.Backpack.IsEmpty);
                s.cartGrams = a.CartHaulGrams;
                s.shiftMinedGrams = a.ShiftMinedGrams;
                s.shiftSoldGrams = a.ShiftSoldGrams;
                s.cartRemainder = a.CartGramRemainder;
                s.training = a.Training == null ? null : (int[])a.Training.Clone();
                s.resume = a.Resume;
                s.agent = CaptureAgent(a);
                s.order = (int)a.Order;
                s.stopped = a.OrderStopped;
                s.team = a.Team;
                s.hasZone = a.HasZone;
                s.zx0 = a.ZoneMinX;
                s.zy0 = a.ZoneMinY;
                s.zx1 = a.ZoneMaxX;
                s.zy1 = a.ZoneMaxY;
                s.anchorX = a.AnchorX;
                s.anchorY = a.AnchorY;
                s.hiredAt = a.HiredAt;
                s.dismissing = a.Dismissing;
                s.hasWorkSpot = a.HasWorkSpot;
                s.workNx = a.WorkNx;
                s.workNy = a.WorkNy;
                s.directed = a.Directed;
                s.manualOrder = a.ManualOrder;
                s.pendingAreaId = a.PendingAreaId;
                s.areaId = a.AreaId;
                s.lastSaleLeg = a.LastSaleLeg;
                s.tripStartAt = a.TripStartAt;
                s.tripSold = a.TripSold;
                s.level = a.Level;
                s.xpMilli = a.XpMilli;
                s.startLevel = a.StartLevel;
                s.earnedXpMilli = a.EarnedXpMilli;
                s.soldGrams = a.SoldGrams;
                d.workers.Add(s);
            }
            d.nextWorkerId = w.Crew.NextId;
            d.resumes.AddRange(w.Recruitment.Pending);
            d.recruitUnlocked = w.Recruitment.Unlocked;
            d.nextResumeAt = w.Recruitment.NextResumeAt;
            d.resumeSerial = w.Recruitment.Serial;
            d.hiredCount = w.Recruitment.HiredCount;
            d.recruitStage = w.Recruitment.UnlockedStage;
            d.resumeEvictedSinceAck = w.Recruitment.EvictedSinceAck;
            foreach (KeyValuePair<string, int> kv in w.Upgrades.AllLevels)
            {
                d.upgrades.Add(new UpgradeLevelSave { id = kv.Key, level = kv.Value });
            }
            d.facilities.AddRange(w.Facilities.All);
            d.nextFacilityId = w.Facilities.NextId;
            for (int i = 0; i < w.Bridges.Count; i++)
            {
                Bridge b = w.Bridges[i];
                d.bridges.Add(new BridgeSave { id = b.Id, nx0 = b.Nx0, nx1 = b.Nx1, topNy = b.TopNy, paid = b.PaidCents, auto = b.AutoBuilt });
            }
            d.nextBridgeId = w.NextBridgeId;
            foreach (TerrainChunk ch in w.Terrain.AllChunks)
            {
                if (!ch.Modified || !ch.Loaded)
                { continue; }
                ChunkSave cs = new ChunkSave();
                cs.x = ch.Coord.x;
                cs.y = ch.Coord.y;
                cs.allAir = ch.AllAir;
                cs.rle = ch.AllAir ? null : Convert.ToBase64String(Rle.Encode(ch.Cells));
                d.chunks.Add(cs);
            }
            d.settings = settings ?? new SettingsSave();
            d.dialogueRng = w.Dialogue.Rng.State;
            return d;
        }

        private static AgentSave CaptureAgent(Agent a)
        {
            AgentSave s = new AgentSave();
            s.x = a.Motor.X;
            s.y = a.Motor.Y;
            s.nx = a.Motor.Nx;
            s.ny = a.Motor.Ny;
            s.stamina = a.Stamina;
            s.backpack = (long[])a.Backpack.Counts.Clone();
            s.mood = a.Mood;
            s.lastSurface = a.LastSurfaceTime;
            s.cellsMined = a.LifetimeCellsMined;
            return s;
        }

        // ------------------------------------------------------------------ apply

        /// <summary>Rebuilds a freshly constructed world (same seed) from save data. Paths, reservations and visuals are rebuilt.</summary>
        public static void Apply(GameWorld w, SaveData d)
        {
            if (d.version > SaveData.CurrentVersion)
            {
                throw new InvalidDataException("Save version " + d.version + " is newer than supported " + SaveData.CurrentVersion);
            }
            w.Terrain.ResetAll();
            w.Nav.Clear();
            w.Hierarchy.Clear();
            w.InvalidateGoalField();
            bool carve = d.caves < SaveData.CaveGeneration;
            for (int i = 0; i < d.chunks.Count; i++)
            {
                ChunkSave cs = d.chunks[i];
                byte[] cells = cs.allAir || string.IsNullOrEmpty(cs.rle) ? null : Rle.Decode(Convert.FromBase64String(cs.rle), WorldConstants.ChunkCellCount);
                w.Terrain.RestoreModified(new ChunkCoord(cs.x, cs.y), cells, w.BridgeMaterial, carve);
            }
            w.Terrain.RebuildOpenedCaves();
            w.Clock.SimTime = d.simTime;
            w.Clock.GameMinutes = d.gameMinutes;
            w.Magma.Rebuild(d.simTime);
            w.Wallet.Set(BigInteger.Parse(d.wallet ?? "0"), BigInteger.Parse(d.earned ?? "0"), BigInteger.Parse(d.spent ?? "0"));
            w.MaxMinedDepthCells = d.maxMinedDepthCells;
            w.FrontCellX = d.frontCellX;
            w.HasFront = d.hasFront;
            w.MaxReachedDepthMeters = d.maxReachedDepth;
            w.GoalReached = !w.StageRules && d.goalReached;
            w.OilFieldReachedAt = d.oilFieldReachedAt;
            w.OilFirstSoldAt = d.oilFirstSoldAt;
            w.OilCellsSold = d.oilCellsSold;
            w.CrudeCellsSold = d.crudeCellsSold;
            w.DevToolsUsed = d.devToolsUsed;
            w.Upgrades.ClearAll();
            w.RestoreTraining(d.pickRelief, d.climbTraining);
            int oldCharges = 0;
            int oldRoundLimit = 0;
            for (int i = 0; i < d.upgrades.Count; i++)
            {
                var entry = d.upgrades[i];
                if (entry.id == "player.dynamite") oldCharges = Math.Min(entry.level, 10);
                if (entry.id == "crew.slots") oldRoundLimit = entry.level;
                w.Upgrades.SetLevel(entry.id, entry.level);
            }
            if (w.StageRules)
            {
                // Old saves stored starter charges. Keep a single unlock and alternate
                // excess purchases between faster automatic mining and a wider area.
                if (oldCharges > 1)
                {
                    w.Upgrades.SetLevel("player.dynamiteInterval", Math.Max(w.Upgrades.Level("player.dynamiteInterval"), oldCharges / 2));
                    w.Upgrades.SetLevel("player.dynamiteRadius", Math.Max(w.Upgrades.Level("player.dynamiteRadius"), (oldCharges - 1) / 2));
                }
                // Historical costs in cents, independent of the new price curve.
                // The saved levels are now capped, so a new save cannot refund these twice.
                long refund = oldRoundLimit >= 10 ? 3650000L : oldRoundLimit == 9 ? 2050000L : oldRoundLimit == 8 ? 850000L : 0L;
                if (w.Upgrades.Level("crew.dynamite") > 0)
                {
                    refund += 1000000L;
                    w.Upgrades.SetLevel("crew.dynamite", 0);
                }
                if (refund > 0) w.Wallet.Refund(refund, SpendKind.Upgrade);
            }
            if (w.StageRules && w.Upgrades.Level("player.power") > 0)
            {
                // The pickaxe's strength comes with the stage now, not from a skill: what was paid for it comes back.
                UpgradeDef power = w.Defs.GetUpgrade("player.power");
                long paid = 0;
                for (int i = 0; power != null && power.costs != null && i < w.Upgrades.Level("player.power") && i < power.costs.Length; i++)
                {
                    paid += power.costs[i];
                }
                w.Upgrades.SetLevel("player.power", 0);
                if (paid > 0)
                {
                    w.Wallet.Refund(paid, SpendKind.Upgrade);
                }
            }
            BigInteger arrears;
            w.Wallet.ArrearsCents = !string.IsNullOrEmpty(d.arrears) && BigInteger.TryParse(d.arrears, out arrears) && arrears > 0 ? arrears : BigInteger.Zero;
            EconomyMigration.Apply(w, d.economy);
            w.PlayerToolId = string.IsNullOrEmpty(d.playerTool) ? "pickaxe" : d.playerTool;
            w.Facilities.Clear();
            for (int i = 0; i < d.facilities.Count; i++)
            {
                Facility f = d.facilities[i];
                Facility added = w.Facilities.Add(f.kind, f.x, f.y, f.halfWidth, f.paidCents, f.id);
                added.auto = f.auto;
                added.lastSaleAt = f.lastSaleAt;
            }
            w.Facilities.NextId = Math.Max(w.Facilities.NextId, d.nextFacilityId);
            if (d.lifts != null)
            {
                // Lifts of older saves: they are gone, so what was paid for them comes back.
                for (int i = 0; i < d.lifts.Count; i++)
                {
                    if (d.lifts[i].paid > 0)
                    {
                        w.Wallet.Refund(d.lifts[i].paid, SpendKind.Construction);
                    }
                }
            }
            // Saves from before bridges have no list: nothing to restore. The planks themselves are in the chunks.
            w.ClearBridges();
            if (d.bridges != null)
            {
                for (int i = 0; i < d.bridges.Count; i++)
                {
                    BridgeSave b = d.bridges[i];
                    w.RestoreBridge(b.id, b.nx0, b.nx1, b.topNy, b.paid, b.auto);
                }
            }
            w.NextBridgeId = Math.Max(w.NextBridgeId, d.nextBridgeId);
            if (d.rungs != null)
            {
                // Ropes and footpaths of still older saves: the same refund.
                for (int i = 0; i < d.rungs.Count; i++)
                {
                    if (d.rungs[i].paid > 0)
                    {
                        w.Wallet.Refund(d.rungs[i].paid, SpendKind.Construction);
                    }
                }
            }
            // Saves from when the climbing frame was bought by the cell: it stands everywhere now, so what was paid comes back.
            if (d.footing != null && d.footing.Count > 0)
            {
                long cells = 0;
                for (int i = 0; i < d.footing.Count; i++)
                {
                    int[] rows = d.footing[i].rows;
                    for (int r = 0; rows != null && r < rows.Length; r++)
                    {
                        for (uint bits = (uint)rows[r]; bits != 0u; bits &= bits - 1u)
                        {
                            cells++;
                        }
                    }
                }
                w.Wallet.Refund(cells * LegacyFootingCents, SpendKind.Construction);
            }
            // Before anyone is placed: a camp whose ground was dug away (saves from before foundations) gets it back.
            w.ForgetFoundationChecks();
            w.RestoreFoundations();
            w.Recruitment.Pending.Clear();
            w.Recruitment.Pending.AddRange(d.resumes);
            w.Recruitment.Unlocked = d.recruitUnlocked;
            w.Recruitment.NextResumeAt = d.recruitUnlocked ? d.nextResumeAt : double.MaxValue;
            w.Recruitment.Serial = d.resumeSerial;
            w.Recruitment.HiredCount = d.hiredCount;
            // Stage depth may include an open cave or omit the sweep of a strike.
            // Only position-based legacy saves lack an exact excavation depth.
            long relicY = d.relics != null && Array.Exists(d.relics, r => r != null && r.FindAtCm > 0)
                ? -(long)Math.Max(0, d.relicMinedCm) : d.stageDeepY;
            w.RestoreRelics(d.relics, unchecked((ulong)d.relicSeed), relicY, d.relicExtraCells);
            w.RestoreColony(d.colony);
            w.RestoreExploration(d.exploration);
            w.RestoreLegacyTool(d.stageNumber >= 2 || d.workerGradeVersion > 0 ? d.expeditionKit : -1);
            w.RestoreDigProgress(d.digProgress, d.nest, d.basinProgress);
            w.RestoreCrewLife(d.crewLife);
            w.RestoreDraws(d.draws);
            w.RestoreSupplies(d.supplies,d.cargoRun!=null && d.cargoRun.run>0);
            w.RestoreBathhouse(d.bathhouse, d.bakery);
            w.ApplyAllStats();
            // Upgrades and tools are back: an old save's crew power decides its workers' start level (once; the next save stores levels).
            int legacyStart = ProgressionMigration.Begin(w, d);
            // After the markers: a save without the stage gets what its qualified sales prove (a migration proves none, D9 N3).
            w.Recruitment.RestoreStage(d.recruitStage, w.StageOfQualifiedSales());
            w.Recruitment.EvictedSinceAck = Math.Max(0, d.resumeEvictedSinceAck);
            RestoreAgent(w, w.Player, d.player);
            w.Crew.Clear();
            w.Dialogue.ClearAll();
            for (int i = 0; i < d.workers.Count; i++)
            {
                WorkerSave s = d.workers[i];
                WorkerAgent a = w.Crew.Spawn(s.resume, s.id);
                a.Favorite = s.favorite;
                w.RestoreRank(a,s,d.workerGradeVersion < 1);
                a.CartHauls = Math.Max(0,s.cartHauls);
                a.Loadout = s.gear?.Copy(true);
                a.CartHaulGrams = Math.Max(0,s.cartGrams);
                a.ShiftMinedGrams = Math.Max(0,s.shiftMinedGrams);
                a.ShiftSoldGrams = Math.Max(0,s.shiftSoldGrams);
                a.CartGramRemainder = Math.Max(0,s.cartRemainder) % Math.Max(1,w.Stage?.valueDivisor ?? 1);
                w.RestoreStaff(a, s.officeName, s.training);
                a.Order = (WorkOrderMode)s.order;
                a.OrderStopped = s.stopped;
                a.Team = s.team;
                a.HasZone = s.hasZone;
                a.ZoneMinX = s.zx0;
                a.ZoneMinY = s.zy0;
                a.ZoneMaxX = s.zx1;
                a.ZoneMaxY = s.zy1;
                a.AnchorX = s.anchorX;
                a.AnchorY = s.anchorY;
                a.HiredAt = s.hiredAt;
                a.HasWorkSpot = s.hasWorkSpot;
                a.WorkNx = s.workNx;
                a.WorkNy = s.workNy;
                a.Directed = s.directed;
                a.ManualOrder = s.manualOrder;
                a.PendingAreaId = s.pendingAreaId;
                a.AreaId = s.areaId;
                a.LastSaleLeg = s.lastSaleLeg;
                a.TripStartAt = s.tripStartAt;
                a.TripSold = s.tripSold;
                RestoreAgent(w, a, s.agent);
                ProgressionMigration.RestoreWorker(w, a, s, legacyStart);
                if (s.dismissing)
                {
                    w.Crew.Dismiss(a);
                }
                else if (a.OrderStopped)
                {
                    w.Crew.SetState(a, WorkerState.Stopped);
                }
            }
            w.Crew.NextId = Math.Max(w.Crew.NextId, d.nextWorkerId);
            w.UpdateFoundationRects();
            if (d.dialogueRng != 0)
            {
                w.Dialogue.Rng.State = d.dialogueRng;
            }
            w.Paths.ClearCache();
            w.Environment.Update(w.Clock.GameMinutes);
            w.SyncEconomy();
            // Keep purchases by number, including the free unlocks from before stage prices.
            // Only the active objective changes. Never move the mine or build a post below
            // the deepest strike just because an old, shallower objective was cleared.
            int number = Math.Max(1, d.stageNumber);
            bool cleared = d.stageCleared;
            int unlocked = d.stageUnlocked > 0 ? d.stageUnlocked : number + (cleared ? 1 : 0);
            if (w.StageRules && d.stageTables < SaveData.LongStageBands && number >= 3)
            {
                int previous = number;
                number = 3; // Even the old third-stage post exceeded today's first two goals.
                double cells = -(double)d.stageDeepY;
                while (number < previous && cells > Math.Round(w.StageDepthOf(number) * WorldConstants.CellsPerMeter))
                    ++number;
                cleared = cells >= Math.Round(w.StageDepthOf(number) * WorldConstants.CellsPerMeter);
            }
            // Unity materializes empty nested classes even if Capture returned null.
            // Only a saved departure has a positive run number.
            var interrupted = d.cargoRun != null && d.cargoRun.run > 0 ? d.cargoRun : null;
            bool carryOn = w.StageRules && (w.LoadedBags > 0 || interrupted != null);
            w.RestoreStage(number, cleared, d.stageDeepX, d.stageDeepY, d.stagePost, d.oilPipeInstalled, carryOn);
            w.RestoreWorkshop(d.workshop,carryOn);
            // Older interrupted saves can prove a second run even on stage one.
            w.RestoreCommute(d.hasLeftOffice || interrupted?.run > 1, d.skipCommute);
            w.RestoreMineLamp(d.mineLamp);
            w.Market.Restore(d.market);
            w.Sales.SalesCount = w.Market.Trades;
            w.PendingHeartSales = !w.ContinuousMining && !w.HasRelic(RelicCatalog.Heart) && BigInteger.TryParse(d.pendingHeartSales, out var previousSales)
                ? BigInteger.Max(0, BigInteger.Min(w.Wallet.LifetimeEarnedCents, previousSales)) : BigInteger.Zero;
            w.HiresThisRound = Math.Max(0, d.stageHires);
            if (w.StageRules) unlocked = Math.Min(unlocked, w.FinalStageNumber);
            w.StageUnlocked = Math.Max(w.StageNumber, unlocked);
            w.UnlockBreakthrough();
            w.ApplyAllStats();
            if (carryOn || w.ContinuousMining) w.ResumeCargoRun(interrupted);
            w.ClaimRevealedRelics(notify:false);
            w.RestoreWorkShift(d.workShift);
        }

        private static void RestoreAgent(GameWorld w, Agent a, AgentSave s)
        {
            if (s == null)
            { return; }
            a.Backpack.CopyFrom(s.backpack, w.Defs.Materials);
            a.Stamina = Math.Min(a.MaxStamina, s.stamina);
            if (s.mood != null)
            {
                a.Mood.hunger = s.mood.hunger;
                a.Mood.thirst = s.mood.thirst;
                a.Mood.fatigue = s.mood.fatigue;
                a.Mood.boredom = s.mood.boredom;
                a.Mood.mood = s.mood.mood;
                a.Mood.interest = s.mood.interest;
            }
            a.LastSurfaceTime = s.lastSurface;
            a.LifetimeCellsMined = s.cellsMined;
            int nx = s.nx;
            int ny = s.ny;
            if (!w.Nav.IsValidNode(nx, ny))
            {
                int rx;
                int ry;
                if (w.Nav.FindNearestValid(nx, ny, 30, out rx, out ry))
                {
                    nx = rx;
                    ny = ry;
                }
            }
            a.Motor.PlaceAt(w.Nav, nx, ny);
            // The lobby can show the last sub-node position without changing the departure
            // node of the next shift. Keep the repaired node for missing or invalid saves.
            if (w.StageRules && a.IsPlayer && nx == s.nx && ny == s.ny &&
                Math.Abs(s.x - a.Motor.X) <= 2.0 && Math.Abs(s.y - a.Motor.Y) <= 2.0)
            {
                a.Motor.X = s.x;
                a.Motor.Y = s.y;
            }
        }

        // ------------------------------------------------------------------ files

        public static void WriteAtomic(string dir, string slot, SaveData d)
        {
            Directory.CreateDirectory(dir);
            string main = SlotPath(dir, slot);
            string tmp = main + ".tmp";
            string bak = main + ".bak";
            string json = JsonUtility.ToJson(d);
            File.WriteAllText(tmp, json);
            if (File.Exists(main))
            {
                File.Replace(tmp, main, bak);
            }
            else
            {
                File.Move(tmp, main);
            }
        }

        public static SaveData Read(string dir, string slot)
        {
            string main = SlotPath(dir, slot);
            SaveData pre;
            if (TakePrefetch(main, out pre))
            { return pre; }
            SaveData d = TryRead(main, null);
            if (d == null)
            {
                d = TryRead(main + ".bak", null);
            }
            return d;
        }

        /// <summary>Reads one save file. job == null: main thread (profiler ticks, warnings logged); else a prefetch job.</summary>
        private static SaveData TryRead(string path, PrefetchJob job)
        {
            if (!File.Exists(path))
            { return null; }
            try
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                string json = File.ReadAllText(path);
                long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                // JsonUtility may be used from background threads (SaveData is a plain serializable class).
                SaveData d = JsonUtility.FromJson<SaveData>(json);
                long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
                if (job == null)
                {
                    StartupProfiler.AddTicks(ProfScope.SaveFileRead, t1 - t0);
                    StartupProfiler.AddTicks(ProfScope.SaveParse, t2 - t1);
                }
                else
                {
                    job.ReadMs += (t1 - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    job.ParseMs += (t2 - t1) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                }
                if (d == null || d.player == null)
                { return null; }
                return d;
            }
            catch (Exception e)
            {
                string msg = "[DeepMine] Save read failed: " + path + " " + e.Message;
                if (job == null)
                {
                    Debug.LogWarning(msg);
                }
                else
                {
                    job.Warnings.Add(msg);
                }
                return null;
            }
        }

        // ------------------------------------------------------------------ startup prefetch

        /// <summary>One background read: everything the thread writes stays in its own job, so a dropped job cannot leak.</summary>
        private sealed class PrefetchJob
        {
            public string Path;
            public System.Threading.Thread Thread;
            public SaveData Result;
            public readonly List<string> Warnings = new List<string>();
            public double ReadMs;
            public double ParseMs;
        }

        private static PrefetchJob prefetchJob;
        public static bool PrefetchUsed;
        public static double PrefetchReadMs;
        public static double PrefetchParseMs;

        /// <summary>
        /// Reads and parses the save the game will load on a background thread while the engine is still loading the scene, so
        /// GameBootstrap.Awake gets it without reading on the main thread. Same file, same parser and the same main/.bak order as
        /// Read; Read only takes the result when it asks for that very file. -dmNoSavePrefetch turns it off (A/B).
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void PrefetchAtStartup()
        {
            DiscardPrefetch();
            PrefetchUsed = false;
            PrefetchReadMs = 0.0;
            PrefetchParseMs = 0.0;
            if (GameBootstrap.HasArg("-dmNewGame") || GameBootstrap.HasArg("-dmMakeSave") || GameBootstrap.HasArg("-dmNoSavePrefetch"))
            { return; }
            string main;
            try
            {
                string dir = GameBootstrap.Arg("-dmSaveDir");
                if (string.IsNullOrEmpty(dir))
                {
                    dir = DefaultDirectory;
                }
                main = SlotPath(dir, MainSlot);
                if (!File.Exists(main) && !File.Exists(main + ".bak"))
                { return; }
            }
            catch (Exception)
            {
                return;
            }
            BeginPrefetch(main);
        }

        /// <summary>Starts reading and parsing this save file (main path; .bak as fallback, like Read) on a background thread.</summary>
        public static void BeginPrefetch(string main)
        {
            DiscardPrefetch();
            PrefetchJob job = new PrefetchJob();
            job.Path = main;
            System.Threading.Thread t = new System.Threading.Thread(() =>
            {
                SaveData d = TryRead(main, job);
                if (d == null)
                {
                    d = TryRead(main + ".bak", job);
                }
                job.Result = d;
            });
            t.IsBackground = true;
            t.Name = "DeepMine save prefetch";
            job.Thread = t;
            prefetchJob = job;
            t.Start();
        }

        /// <summary>Drops a prefetch nobody asked for (new game, tests); a running read finishes into its own job and is ignored.</summary>
        public static void DiscardPrefetch()
        {
            prefetchJob = null;
        }

        /// <summary>Hands over a finished (or waits for a running) prefetch of exactly this file. Any other file: false.</summary>
        private static bool TakePrefetch(string mainPath, out SaveData d)
        {
            d = null;
            PrefetchJob job = prefetchJob;
            if (job == null || mainPath != job.Path)
            { return false; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            job.Thread.Join();
            StartupProfiler.AddTicks(ProfScope.SaveWait, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            // Same warnings, in the same main-then-.bak order, as a direct Read would log.
            for (int i = 0; i < job.Warnings.Count; i++)
            {
                Debug.LogWarning(job.Warnings[i]);
            }
            d = job.Result;
            PrefetchReadMs = job.ReadMs;
            PrefetchParseMs = job.ParseMs;
            prefetchJob = null;
            PrefetchUsed = true;
            return true;
        }

        // ------------------------------------------------------------------ kept saves

        private const string KeptPrefix = "save-";

        /// <summary>
        /// Name of a save the player keeps: save-&lt;date&gt;-&lt;time&gt;-d&lt;day&gt;-w&lt;workers&gt;-m&lt;cents&gt;. The list is made
        /// from the names alone, and the folder reads the same way in a file browser.
        /// </summary>
        public static string KeptSlot(DateTime now, int day, int workers, BigInteger cents)
        {
            if (cents < 0)
            {
                cents = BigInteger.Zero;
            }
            return KeptPrefix + now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-d" + day + "-w" + workers + "-m" + cents.ToString();
        }

        public static bool ParseKept(string slot, out SaveEntry e)
        {
            e = new SaveEntry();
            string[] parts = slot.Split('-');
            if (parts.Length != 6 || parts[0] != "save" || parts[1].Length != 8 || parts[2].Length != 6)
            { return false; }
            if (parts[3].Length < 2 || parts[4].Length < 2 || parts[5].Length < 2 || parts[3][0] != 'd' || parts[4][0] != 'w' || parts[5][0] != 'm')
            { return false; }
            if (!int.TryParse(parts[3].Substring(1), out e.Day) || !int.TryParse(parts[4].Substring(1), out e.Workers) || !BigInteger.TryParse(parts[5].Substring(1), out e.Cents))
            { return false; }
            e.Slot = slot;
            e.Stamp = parts[1] + "-" + parts[2];
            return true;
        }

        /// <summary>The kept saves of a folder, newest first.</summary>
        public static void ListKept(string dir, List<SaveEntry> into)
        {
            into.Clear();
            if (!Directory.Exists(dir))
            { return; }
            string[] files = Directory.GetFiles(dir, KeptPrefix + "*.json");
            for (int i = 0; i < files.Length; i++)
            {
                SaveEntry e;
                if (ParseKept(Path.GetFileNameWithoutExtension(files[i]), out e))
                {
                    into.Add(e);
                }
            }
            into.Sort(NewestFirst);
        }

        private static int NewestFirst(SaveEntry a, SaveEntry b)
        {
            return string.CompareOrdinal(b.Stamp, a.Stamp);
        }

        /// <summary>Removes one kept save and its backup. Only names of kept saves are taken: never the running slot.</summary>
        public static bool DeleteKept(string dir, string slot)
        {
            SaveEntry e;
            if (!ParseKept(slot, out e))
            { return false; }
            string main = SlotPath(dir, slot);
            if (File.Exists(main + ".bak"))
            {
                File.Delete(main + ".bak");
            }
            if (!File.Exists(main))
            { return false; }
            File.Delete(main);
            return true;
        }

        public static bool Exists(string dir, string slot)
        {
            return File.Exists(SlotPath(dir, slot)) || File.Exists(SlotPath(dir, slot) + ".bak");
        }
    }

    /// <summary>Byte run-length encoding (varint run length + value). Mined chunks are mostly long air runs.</summary>
    public static class Rle
    {
        public static byte[] Encode(byte[] data)
        {
            List<byte> output = new List<byte>(1024);
            int i = 0;
            while (i < data.Length)
            {
                byte v = data[i];
                int run = 1;
                while (i + run < data.Length && data[i + run] == v)
                {
                    run++;
                }
                uint r = (uint)run;
                while (r >= 0x80)
                {
                    output.Add((byte)(r | 0x80));
                    r >>= 7;
                }
                output.Add((byte)r);
                output.Add(v);
                i += run;
            }
            return output.ToArray();
        }

        public static byte[] Decode(byte[] data, int expectedLength)
        {
            byte[] output = new byte[expectedLength];
            int o = 0;
            int i = 0;
            while (i < data.Length && o < expectedLength)
            {
                uint run = 0;
                int shift = 0;
                while (true)
                {
                    byte b = data[i++];
                    run |= (uint)(b & 0x7F) << shift;
                    if ((b & 0x80) == 0)
                    { break; }
                    shift += 7;
                }
                byte v = data[i++];
                int end = Math.Min(expectedLength, o + (int)run);
                for (; o < end; o++)
                {
                    output[o] = v;
                }
            }
            if (o != expectedLength)
            {
                throw new InvalidDataException("RLE chunk length mismatch.");
            }
            return output;
        }
    }
}
