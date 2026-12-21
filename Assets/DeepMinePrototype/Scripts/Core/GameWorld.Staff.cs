using System;

namespace DeepMine
{
    // Numeric values index the worker's saved training levels. Append new stats.
    public enum StaffStat { Stamina = 0, Mining = 1, Walk = 2, Climb = 3, Capacity = 4 }

    public sealed partial class GameWorld
    {
        public const int StaffNameLimit = 16;
        public const int StaffMaxLevel = 10;
        private static readonly long[] TrainingBaseCents = { 75000, 95000, 65000, 65000, 85000 };

        private bool IsCurrentEmployee(WorkerAgent a) =>
            a != null && !a.Dismissing && !a.Dismissed && Crew.Get(a.Id) == a;

        private bool InOffice(WorkerAgent a) => StageRules && StagePhase == StagePhase.Hub && IsCurrentEmployee(a);

        // Rank gains and new inductees refill even in shifts with limited stamina.
        private void RefreshAndRefill(WorkerAgent worker)
        {
            ApplyWorkerStats(worker);
            worker.Stamina = worker.MaxStamina;
        }

        public bool SetStaffFavorite(WorkerAgent worker, bool favorite)
        {
            if (!InOffice(worker) || worker.Favorite == favorite) return false;
            worker.Favorite = favorite;
            return true;
        }

        private static string OfficeAlias(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string value = text.Trim();
            if (value.Length > StaffNameLimit) return null;
            // Names can also appear inside rich text outside the office.
            for (int i = 0; i < value.Length; ++i)
            {
                if (char.IsControl(value[i]) || value[i] == '<' || value[i] == '>') return null;
                if (!char.IsSurrogate(value[i])) continue;
                if (!char.IsSurrogatePair(value, i)) return null;
                i++;
            }
            return value;
        }

        public bool RenameStaff(WorkerAgent worker, string name)
        {
            if (!InOffice(worker)) return false;
            string value = OfficeAlias(name);
            if (value == null || value == worker.OfficeName) return false;
            worker.OfficeName = worker.NameKo = worker.NameEn = value;
            return true;
        }

        internal void RestoreStaff(WorkerAgent worker, string name, int[] levels)
        {
            string value = OfficeAlias(name);
            if (value != null) worker.OfficeName = worker.NameKo = worker.NameEn = value;
            if (levels == null || levels.Length == 0) return;
            worker.Training = new int[TrainingBaseCents.Length];
            for (int i = 0; i < Math.Min(levels.Length, worker.Training.Length); i++)
                worker.Training[i] = Math.Max(0, Math.Min(StaffMaxLevel, levels[i]));
            // RestoreAgent clamps the saved stamina against this maximum.
            ApplyWorkerStats(worker);
        }

        public int StaffLevel(WorkerAgent worker, StaffStat stat) =>
            worker?.Training != null && (uint)stat < worker.Training.Length ? worker.Training[(int)stat] : 0;

        private bool CanTrainStat(WorkerAgent worker, StaffStat stat) =>
            InOffice(worker) && (uint)stat < TrainingBaseCents.Length;

        public long StaffPrice(WorkerAgent worker, StaffStat stat)
        {
            if (!CanTrainStat(worker, stat)) return -1;
            int rank = StaffLevel(worker, stat);
            return rank < StaffMaxLevel ? RankPrice(stat, rank) : -1;
        }

        private static long RankPrice(StaffStat stat, int rank)
        {
            // A first lesson is a meaningful alternative to hiring. Higher ranks
            // converge to the original late-game prices without a depth surcharge.
            int advanced = Math.Max(0, rank - 2);
            double factor = Math.Pow(2.25, rank) * Math.Pow(1.30, advanced * (advanced + 1) / 2);
            double early = rank<=2 ? 4 : rank==3 ? 3 : rank==4 ? 2 : rank==5 ? 1.5 : 1;
            return (long)Math.Round(TrainingBaseCents[(int)stat] * factor * early);
        }

        // Sum the same individually rounded cent prices a series of clicks
        // would charge. A quote names just one employee and one stat.
        public long StaffBatchPrice(WorkerAgent worker, StaffStat stat, out int count)
        {
            count = 0;
            if (!CanTrainStat(worker, stat)) return -1;
            long total = 0;
            for (int rank = StaffLevel(worker, stat); rank < StaffMaxLevel; rank++)
            {
                long price = RankPrice(stat, rank);
                if (!Wallet.CanAfford(total + price)) break;
                total += price;
                count++;
            }
            return count > 0 ? total : -1;
        }

        // A rank adds a fixed share of the equipped stat. Calculate from the
        // original roll every time, including relics, mastery and rush bonuses.
        private HirePreview TrainedStats(WorkerAgent worker, StaffStat? next = null, int steps = 0,int rankPreview=0,int gradePreview=-1)
        {
            var stats = WorkerStatsOf(worker.Resume);
            if (GearMarks(worker,StaffGear.Pick)==2) stats.MineRate *= 1.12f;
            if (GearMarks(worker,StaffGear.Survey)==2) stats.BackpackGrams += stats.BackpackGrams * 15 / 100;
            ApplyRank(ref stats,rankPreview>0 ? rankPreview : worker.Stars,gradePreview>=0 ? gradePreview : Grade(worker));
            if (worker.Training == null && !next.HasValue) return stats;
            int Rank(StaffStat stat)
            {
                int level = StaffLevel(worker, stat);
                return next == stat ? level + Math.Min(StaffMaxLevel - level, Math.Max(0, steps)) : level;
            }
            stats.MaxStamina *= 1f + .25f * Rank(StaffStat.Stamina);
            stats.MineRate *= 1f + .20f * Rank(StaffStat.Mining);
            // Add personal technique to the base gait. Multiplying it into the
            // endgame 4x boots + rush stacked traversal up to 8.8x base and
            // risked overshooting short final approaches to a working face.
            float baseWalk = worker.Resume.MoveSpeedMps * MovementSpeedFactor;
            stats.WalkSpeedMps += baseWalk * .10f * Rank(StaffStat.Walk);
            stats.ClimbSpeedMps += baseWalk * Defs.Balance.climbSpeedFactor * .12f * Rank(StaffStat.Climb);
            stats.BackpackGrams += stats.BackpackGrams * 3 * Rank(StaffStat.Capacity) / 10;
            return stats;
        }

        // Display units: stamina, strikes/s, m/s, m/s, kg. Stage storage scales
        // grams internally, so both previews use the unscaled quantity here.
        public double StaffValue(WorkerAgent worker, StaffStat stat, bool next = false) =>
            StaffValue(worker, stat, next ? 1 : 0);

        public double StaffValue(WorkerAgent worker, StaffStat stat, int steps)
        {
            if (worker == null) return 0;
            return DisplayStat(TrainedStats(worker, stat, steps),stat);
        }

        private static double DisplayStat(HirePreview value,StaffStat stat)
        {
            switch (stat)
            {
                case StaffStat.Stamina: return value.MaxStamina;
                case StaffStat.Mining: return value.MineRate;
                case StaffStat.Walk: return value.WalkSpeedMps;
                case StaffStat.Climb: return value.ClimbSpeedMps;
                case StaffStat.Capacity: return value.BackpackGrams / 1000d;
                default: return 0;
            }
        }

        public bool TrainStaff(WorkerAgent worker, StaffStat stat, long shownPrice)
        {
            long price = StaffPrice(worker, stat);
            return price > 0 && price == shownPrice && PurchaseStaff(worker, stat, 1, price);
        }

        public bool TrainStaffBatch(WorkerAgent worker, StaffStat stat, int shownCount, long shownPrice)
        {
            long price = StaffBatchPrice(worker, stat, out int count);
            return count > 0 && shownCount == count && price == shownPrice &&
                PurchaseStaff(worker, stat, count, price);
        }

        private bool PurchaseStaff(WorkerAgent worker, StaffStat stat, int count, long price)
        {
            if (!Wallet.TrySpend(price, SpendKind.Upgrade)) return false;
            if (worker.Training == null) worker.Training = new int[TrainingBaseCents.Length];
            worker.Training[(int)stat] += count;
            Upgrades.Purchases += count;
            ApplyWorkerStats(worker);
            StatsChanged?.Invoke();
            return true;
        }
    }
}
