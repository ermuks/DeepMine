using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepMine
{
    public enum PlayerPage { Pickaxe, Boots, Backpack }
    public enum PlayerSkill { Range, Efficiency, MiningSpeed, MoveSpeed, ClimbSpeed, Carry, Capacity, Dynamite, Stamina }

    // A single permanent purchase. A paired row is an AND gate, never a mutually exclusive choice.
    public sealed class PlayerNode
    {
        public readonly PlayerPage Page;
        public readonly PlayerSkill Skill;
        public readonly int Level, Row, Column, Index;
        public string Id => PlayerTraining.Id(Skill);

        internal PlayerNode(PlayerPage page, PlayerSkill skill, int level, int row, int column, int index)
        {
            Page = page;
            Skill = skill;
            Level = level;
            Row = row;
            Column = column;
            Index = index;
        }
    }

    public static class PlayerTraining
    {
        public const int MaxRank = 10;

        // Preserve the original value tables and saved levels. Group their historical
        // price steps into ten purchases rather than discarding a partially paid step.
        private static readonly int[] Range = { 0, 1, 3, 5, 7, 9, 11, 13, 15, 17, 20 };
        private static readonly int[] Capacity = { 0, 1, 2, 3, 4, 5, 7, 9, 11, 13, 15 };
        internal static readonly int[] Radius = { 0, 0, 1, 1, 2, 2, 3, 4, 5, 6, 7 };
        internal static readonly int[] Interval = { 0, 0, 0, 1, 1, 2, 3, 4, 5, 6, 7 };
        internal const string RadiusId = "player.dynamiteRadius";
        internal const string IntervalId = "player.dynamiteInterval";

        private static readonly string[] Ids =
        {
            "player.range", "player.efficiency", "player.mineRate", "player.moveSpeed", "player.climbSpeed",
            "player.carry", "player.backpack", "player.dynamite", "player.maxStamina"
        };

        // These were missing from the old price tables (or stopped selling at rank 5).
        // All costs are cents. Their growth follows the successive stages' bands.
        private static readonly long[] EfficiencyCosts =
            { 17000, 160000, 750000, 1800000, 32000000, 620000000, 12000000000, 95000000000, 470000000000, 1600000000000 };
        private static readonly long[] ClimbCosts =
            { 160000, 510000, 9200000, 160000000, 2900000000, 14000000000, 67000000000, 320000000000, 1200000000000, 4800000000000 };
        private static readonly long[] SpeedExtra =
            { 31000000000, 150000000000, 720000000000, 3500000000000, 16000000000000 };
        private static readonly long[] CarryExtra =
            { 3100000000, 19000000000, 110000000000, 640000000000, 3600000000000 };
        private static readonly long[] RateExtra =
            { 18500000000, 95000000000, 470000000000, 2100000000000, 9300000000000 };
        private static readonly long[] StaminaExtra =
            { 8500000000, 39000000000, 175000000000, 790000000000, 3550000000000 };

        private static readonly PlayerNode[][] Pages =
        {
            Build(PlayerPage.Pickaxe, PlayerSkill.Range, PlayerSkill.Efficiency, PlayerSkill.MiningSpeed),
            Build(PlayerPage.Boots, PlayerSkill.MoveSpeed, PlayerSkill.ClimbSpeed, PlayerSkill.Carry),
            Build(PlayerPage.Backpack, PlayerSkill.Stamina, PlayerSkill.Capacity, PlayerSkill.Dynamite)
        };

        public static PlayerNode[] Nodes(PlayerPage page) => Pages[(int)page];
        public static string Id(PlayerSkill skill) => Ids[(int)skill];
        public static bool Replaces(string id) => id == RadiusId || id == IntervalId || Array.IndexOf(Ids, id) >= 0;

        private static PlayerNode[] Build(PlayerPage page, PlayerSkill a, PlayerSkill b, PlayerSkill c)
        {
            var list = new List<PlayerNode>(30);
            var levels = new int[Ids.Length];
            int row = 0;
            void Add(PlayerSkill skill, int column) =>
                list.Add(new PlayerNode(page, skill, ++levels[(int)skill], row, column, list.Count));
            void Single(PlayerSkill skill) { Add(skill, 0); row++; }
            void Pair(PlayerSkill left, PlayerSkill right) { Add(left, -1); Add(right, 1); row++; }

            if (page == PlayerPage.Backpack)
            {
                // Stamina opens recruitment. Two early packs before the first automatic
                // tool keep its much higher price from blocking a new miner's haul.
                Single(a);
                Pair(b, a);
                Single(b);
                for (int i = 2; i < MaxRank; i++) { Single(c); Pair(b, a); }
                Single(c);
                Single(c);
            }
            else
            {
                for (int i = 0; i < MaxRank; i += 2)
                {
                    Single(a);
                    Pair(b, c);
                    Single(a);
                    if (i % 4 == 0) { Single(b); Single(c); }
                    else Pair(b, c);
                }
            }
            return list.ToArray();
        }

        internal static int Raw(PlayerSkill skill, int rank) =>
            skill == PlayerSkill.Range ? Range[rank] :
            skill == PlayerSkill.Capacity ? Capacity[rank] : rank;

        internal static long ExtraCost(PlayerSkill skill, int rank)
        {
            switch (skill)
            {
                case PlayerSkill.Efficiency: return EfficiencyCosts[rank - 1];
                case PlayerSkill.ClimbSpeed: return ClimbCosts[rank - 1];
                case PlayerSkill.MoveSpeed: return SpeedExtra[rank - 6];
                case PlayerSkill.Carry: return CarryExtra[rank - 6];
                case PlayerSkill.MiningSpeed: return RateExtra[rank - 6];
                case PlayerSkill.Stamina: return StaminaExtra[rank - 6];
                default: throw new ArgumentOutOfRangeException(nameof(skill));
            }
        }
    }

    public sealed partial class GameWorld
    {
        private int pickRelief, climbTraining;
        internal void RestoreTraining(int relief, int climbing)
        {
            pickRelief = Math.Max(0, Math.Min(PlayerTraining.MaxRank, relief));
            climbTraining = Math.Max(0, Math.Min(PlayerTraining.MaxRank, climbing));
        }

        private static float TrainingClimb(int level) => 1f + level * .08f;
        private static float TrainingPickCost(int level) => 1f - level * .05f;

        // Save slots and prices are stable. In a continuous mine MaxStamina
        // carries the equipped power of the old endurance slot, never a budget.
        // It includes the resume roll, rank, training, relics and legacy gear.
        private static int HardReliefPercent(int level) => 7 * level;
        public static int PickReliefPercent(int rank) => 18 * Math.Min(3, Math.Max(0, rank));
        public static int HaulPercent(float previousCost) =>
            (int)Math.Round(50f * (1f - Math.Max(0f, Math.Min(1f, previousCost))), MidpointRounding.AwayFromZero);

        internal float LoadedTravelFactor(Agent miner)
        {
            if (!ContinuousMining || miner == null || miner.Backpack.IsEmpty || miner.StageOut || miner.StageHidden)
                return 1f;
            int speed = HaulPercent(UpgradeOr(miner.IsPlayer ? "player.carry" : "crew.carry", 1f));
            if (miner is WorkerAgent worker)
            {
                if (worker.IsCartDriver) speed += CartDrainDiscount(Crew.DriverRank(worker));
                if (GearMarks(worker, StaffGear.Cart) == 2) speed += 25;
            }
            if (HasRelic(miner.IsPlayer ? RelicCatalog.Feather : RelicCatalog.Pinwheel)) speed += 25;
            return 1f + .01f * speed;
        }

        // Ordinary soil costs a base swing. Rock adds a recoverable time
        // penalty on the face being worked, never a minimum power check.
        // More power also speeds soft cuts, with diminishing returns so a
        // promoted crew member's rank and swing speed don't compound forever.
        internal float ContinuousSwingSeconds(Agent miner, float seconds, int hardness)
        {
            float power = Math.Max(50f, miner.MaxStamina);
            float rate = PowerTempo(power);
            if (Clock.SimTime < Exploration.SpringUntil) rate *= 1.25f;
            if (miner is WorkerAgent digger && IsExpressDigging(digger))
                rate *= 1f + .01f * ExpressDigPercent;
            float extra = Math.Max(0, hardness - 2) * (miner.IsPlayer ? .20f : .45f);
            if (extra > 0)
            {
                extra *= 100f / (power + 50f);
                if (miner.IsPlayer)
                {
                    extra *= 1f - .01f * HardReliefPercent(pickRelief);
                    if (HasRelic(RelicCatalog.Honey)) extra *= .75f;
                }
                else if (miner is WorkerAgent worker)
                    extra *= 1f - .01f * PickReliefPercent(GearRank(worker, StaffGear.Pick));
            }
            float duration = seconds * (1f + Math.Min(3f, extra)) / rate;
            return miner.IsPlayer ? duration : WorkerDuration(duration);
        }

        private static float PowerTempo(float power) => 1f + .5f * (power - 50f) / (power + 50f);

        // Stable reference for the office: soft ground without temporary springs or local haul bonuses.
        public double StaffSwingRate(double rate, double power) => !ContinuousMining || rate <= 0 ? rate :
            1d / WorkerDuration(1f / (float)rate / PowerTempo(Math.Max(50f, (float)power)));

        private static float WorkerDuration(float duration)
        {
            // The 60 Hz simulation can commit one aimed strike per step. Above
            // half that rate, smoothly approach 60 instead of wasting all
            // further upgrades on swings shorter than a tick. Match the value
            // and slope at 30 strikes/s, after applying the rock penalty.
            const float halfHz = 30f;
            if (duration >= 1f / halfHz) return duration;
            return 1f / (halfHz * (2f - halfHz * duration));
        }

        // Permanent attachments share the ten existing ranks and their cost.
        // The workshop preview and the actual strike read the same values.
        private static readonly int[] WedgeSizes = { 0, 32, 40, 50, 62, 74, 80, 86, 92, 96, 100 };
        public int WedgeDiameter(int rank) => rank == 0 && legacyTool == 0 ? 30 : WedgeSizes[rank];
        public int ScanBoost(int rank) => rank > 0 ? 45 + 5 * rank : legacyTool == 1 ? 50 : 0;
        public int SignalBoost(int rank) => rank > 0 ? 20 + 5 * rank : legacyTool == 1 ? 25 : 0;

        public int TrainingLevel(PlayerSkill skill)
        {
            if (skill == PlayerSkill.Efficiency) return pickRelief;
            if (skill == PlayerSkill.ClimbSpeed) return climbTraining;
            int raw = Upgrades.Level(PlayerTraining.Id(skill));
            if (raw == 0) return 0;
            int rank = PlayerTraining.MaxRank;
            if (skill == PlayerSkill.Dynamite)
            {
                int radius = Upgrades.Level(PlayerTraining.RadiusId);
                int interval = Upgrades.Level(PlayerTraining.IntervalId);
                while (PlayerTraining.Radius[rank] > radius || PlayerTraining.Interval[rank] > interval) rank--;
            }
            else while (PlayerTraining.Raw(skill, rank) > raw) rank--;
            return rank;
        }

        public bool TrainingOwned(PlayerNode node) => node != null && TrainingLevel(node.Skill) >= node.Level;

        public PlayerNode TrainingMissing(PlayerNode node)
        {
            if (node == null) return null;
            // Saves from the previous web can own later ranks but have gaps above
            // them. Keep the benefit and require every gap before a new lower row.
            foreach (var earlier in PlayerTraining.Nodes(node.Page))
            {
                if (earlier.Row >= node.Row) break;
                if (!TrainingOwned(earlier)) return earlier;
            }
            return null;
        }

        public bool TrainingOpen(PlayerNode node) => StageRules && node != null &&
            !TrainingOwned(node) && TrainingMissing(node) == null;

        private long Unpaid(string id, int start, int end)
        {
            long total = 0;
            var prices = Defs.GetUpgrade(id).costs;
            for (int i = Math.Max(start, Upgrades.Level(id)); i < end; i++) total += prices[i];
            return total;
        }

        public long TrainingCost(PlayerNode node)
        {
            if (node == null || TrainingOwned(node)) return 0;
            int rank = node.Level;
            var skill = node.Skill;
            if (skill == PlayerSkill.Dynamite)
            {
                if (rank == 1) return Unpaid(node.Id, 0, 1);
                return Unpaid(PlayerTraining.RadiusId, PlayerTraining.Radius[rank - 1], PlayerTraining.Radius[rank]) +
                       Unpaid(PlayerTraining.IntervalId, PlayerTraining.Interval[rank - 1], PlayerTraining.Interval[rank]);
            }
            int to = PlayerTraining.Raw(skill, rank);
            if (skill == PlayerSkill.Efficiency || skill == PlayerSkill.ClimbSpeed ||
                to > Defs.GetUpgrade(node.Id).costs.Length) return PlayerTraining.ExtraCost(skill, rank);
            return Unpaid(node.Id, PlayerTraining.Raw(skill, rank - 1), to);
        }

        public bool BuyTraining(PlayerNode node)
        {
            if (StagePhase != StagePhase.Hub || !TrainingOpen(node)) return false;
            long cost = TrainingCost(node);
            if (cost <= 0 || !Wallet.TrySpend(cost, SpendKind.Upgrade)) return false;
            int rank = node.Level;
            switch (node.Skill)
            {
                case PlayerSkill.ClimbSpeed: climbTraining = rank; break;
                case PlayerSkill.Efficiency: pickRelief = rank; break;
                case PlayerSkill.Dynamite:
                    Upgrades.SetLevel(node.Id, 1);
                    Upgrades.SetLevel(PlayerTraining.RadiusId, Math.Max(Upgrades.Level(PlayerTraining.RadiusId), PlayerTraining.Radius[rank]));
                    Upgrades.SetLevel(PlayerTraining.IntervalId, Math.Max(Upgrades.Level(PlayerTraining.IntervalId), PlayerTraining.Interval[rank]));
                    break;
                default: Upgrades.SetLevel(node.Id, PlayerTraining.Raw(node.Skill, rank)); break;
            }
            Upgrades.Purchases++;
            ApplyAllStats();
            return true;
        }

        // Leave a real last purchase in the 900 m rush. The old 20-step clamp
        // flattened the last three levels, while the table still has room for
        // the last pickaxe step and the compass. The worker clamp is unchanged.
        private int PlayerRange(int raw)
        {
            int range = BonusRange(raw, true);
            if (StageRules && RushTier > 0 && raw == 20) range = Math.Min(stage.digSizes.Length - 1, range + 1);
            return range;
        }

        private static string TrainingNumber(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
        private string TrainingValue(PlayerNode node, int rank)
        {
            var skill = node.Skill;
            int raw = PlayerTraining.Raw(skill, rank);
            // Incomplete historical steps must preview the actual before value.
            if (skill == PlayerSkill.Range || skill == PlayerSkill.Capacity)
            {
                int paid = Upgrades.Level(node.Id);
                int from = PlayerTraining.Raw(skill, node.Level - 1);
                int to = PlayerTraining.Raw(skill, node.Level);
                if (paid > from && paid < to && raw == from) raw = paid;
            }
            switch (skill)
            {
                case PlayerSkill.Range:
                    return stage.digSizes[PlayerRange(raw)] + " cm";
                case PlayerSkill.Efficiency:
                    if (ContinuousMining) return "−" + HardReliefPercent(rank) + "%";
                    return TrainingNumber(Defs.Balance.staminaPerStrike * TrainingPickCost(rank));
                case PlayerSkill.ClimbSpeed:
                    float speed = UpgradeOr("player.moveSpeed", Defs.Balance.playerMoveSpeed) *
                        MovementSpeedFactor * Defs.Balance.climbSpeedFactor * TrainingClimb(rank);
                    if (HasRelic(RelicCatalog.Hook)) speed *= 1.25f;
                    return TrainingNumber(speed * RushRate * (1f + .1f * LegacyBonus(5))) + " m/s";
                case PlayerSkill.Dynamite:
                    if (rank == 0) return "—";
                    int r = PlayerTraining.Radius[rank], i = PlayerTraining.Interval[rank];
                    if (node.Level == TrainingLevel(skill) + 1)
                    {
                        r = Math.Max(r, Upgrades.Level(PlayerTraining.RadiusId));
                        i = Math.Max(i, Upgrades.Level(PlayerTraining.IntervalId));
                    }
                    float radius = EquippedRadius(Defs.GetUpgrade(PlayerTraining.RadiusId).values[r]);
                    float seconds = EquippedInterval(Defs.GetUpgrade(PlayerTraining.IntervalId).values[i]);
                    return TrainingNumber(radius) + " m · " + TrainingNumber(seconds) + " s";
            }
            float v = Upgrades.ValueAt(Defs.GetUpgrade(node.Id), raw);
            switch (skill)
            {
                case PlayerSkill.Capacity:
                    int divisor = Math.Max(1, stage.valueDivisor);
                    long grams = EquippedCapacity((long)v * divisor, true);
                    grams += grams * LegacyBonus(0) / 10;
                    return TrainingNumber(grams / (1000f * divisor)) + " kg";
                case PlayerSkill.Stamina:
                    return TrainingNumber(EquippedStamina(v) * (1 + .08f * LegacyBonus(1)));
                case PlayerSkill.MoveSpeed:
                    return TrainingNumber(EquippedWalk(v * MovementSpeedFactor)) + " m/s";
                case PlayerSkill.Carry:
                    if (ContinuousMining) return "+" + HaulPercent(v) + "%";
                    return TrainingNumber(EquippedDrain(v, true)) + "/s";
                case PlayerSkill.MiningSpeed:
                    return TrainingNumber(EquippedRate(v) * (1 + .06f * LegacyBonus(4))) + "/s";
                default: throw new ArgumentOutOfRangeException(nameof(node));
            }
        }

        // Compare the preceding paid rank with the same equipment and relics.
        public long PreviousPackCapacity
        {
            get
            {
                int rank = TrainingLevel(PlayerSkill.Capacity);
                if (rank == 0) return Player.Backpack.CapacityGrams;
                var pack = Defs.GetUpgrade(PlayerTraining.Id(PlayerSkill.Capacity));
                int raw = PlayerTraining.Raw(PlayerSkill.Capacity, rank - 1);
                long grams = EquippedCapacity((long)Upgrades.ValueAt(pack, raw) * Math.Max(1, stage.valueDivisor), true);
                return grams + grams * LegacyBonus(0) / 10;
            }
        }

        public string TrainingEffect(PlayerNode node) =>
            TrainingValue(node, node.Level - 1) + " → " + TrainingValue(node, node.Level);
    }
}
