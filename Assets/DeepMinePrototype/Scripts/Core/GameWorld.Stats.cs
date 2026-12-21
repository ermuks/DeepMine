using System;

namespace DeepMine
{
    public sealed partial class GameWorld
    {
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
            if (HasRelic(RelicCatalog.Hook)) p.ClimbSpeed *= 1.25f;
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

        // Keep the original crew.range purchase and save key. The speed bonus
        // uses paid levels only. Rush and the relic already grant their own effects.
        internal float CrewMiningFactor(int level) => ContinuousMining ? 1f + .1f * level : 1f;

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
            if (HasRelic(RelicCatalog.Lunch)) s.MaxStamina *= 1.25f;
            if (HasRelic(RelicCatalog.Boots)) s.ClimbSpeedMps *= 1.25f;
            if (HasRelic(RelicCatalog.Awl)) s.MineRate *= 1.25f;
            // Don't compound the deepest speed boost with already-maxed boots.
            // Overshooting a short path segment makes a crew lose more time re-aiming
            // than it saves walking. Keep the equipped rate and cap only the bonus.
            float travel = Math.Min(RushRate, Math.Max(1f, 4000f / Math.Max(1f, moveGear)));
            s.WalkSpeedMps *= travel;
            s.ClimbSpeedMps *= travel;
            s.MineRate *= RushRate;
            s.MineRate *= CrewMiningFactor(Upgrades.Level("crew.range"));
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
                if (HasRelic(RelicCatalog.Heart)) rate *= 1.2m;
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
    }
}
