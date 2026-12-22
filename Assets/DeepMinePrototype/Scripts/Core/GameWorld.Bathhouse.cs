using System;

namespace DeepMine
{
    [Serializable]
    public sealed class BathhouseSave
    {
        public int format;
        public int level;
        public long reserveXp;
        public double progress;
    }

    // Read-only compatibility with saves from the bakery prototype.
    [Serializable]
    public sealed class BakerySave
    {
        public int level;
        public int[] stock;
        public double progress;
    }

    public sealed partial class GameWorld
    {
        public const int BathhouseMaxLevel = 5;
        private static readonly int[] BathRewards = {25,60,120,220,350};
        private static readonly int[] BathDepths = {0,50,200,400,600};
        private static readonly int[] BathSeconds = {300,240,180,120,60};
        private static readonly long[] BathPrices = {0,500_000,50_000_000,5_000_000_000,50_000_000_000};
        private double bathProgress;
        private bool bathPayment;
        public int BathhouseLevel { get; private set; } = 1;
        public long BathReserveXp { get; private set; }
        private static bool ValidBathLevel(int level) => level >= 1 && level <= BathhouseMaxLevel;
        public static int BathhouseXp(int level) => ValidBathLevel(level) ? BathRewards[level-1] : 0;
        public static double BathhouseInterval(int level) => ValidBathLevel(level) ? BathSeconds[level-1] : 0;
        public static int BathhouseDepth(int level) => ValidBathLevel(level) ? BathDepths[level-1] : -1;
        public static long BathhouseCost(int level) => ValidBathLevel(level) ? BathPrices[level-1] : -1;
        public double BathhouseSecondsLeft => (1 - bathProgress) * BathhouseInterval(BathhouseLevel);

        // One shared spring. Only the unscaled, active frame clock advances it.
        public void AdvanceBathhouse(double activeSeconds)
        {
            if (!ContinuousMining || !MineRunning || Clock.Paused || !(activeSeconds > 0) || double.IsInfinity(activeSeconds)) return;
            double progress = bathProgress + activeSeconds / BathhouseInterval(BathhouseLevel);
            double cycles = Math.Floor(progress + 1e-10);
            bathProgress = Math.Max(0, progress - cycles);
            if (cycles < 1 || BathReserveXp == long.MaxValue) return;
            int reward = BathhouseXp(BathhouseLevel);
            long space = long.MaxValue - BathReserveXp;
            BathReserveXp = cycles >= long.MaxValue || (long)cycles > space / reward
                ? long.MaxValue : BathReserveXp + (long)cycles * reward;
            StatsChanged?.Invoke();
        }

        public bool CanUpgradeBathhouse => !bathPayment && ContinuousMining &&
            StagePhase == StagePhase.Hub && BathhouseLevel < BathhouseMaxLevel &&
            StageDeepMeters >= BathhouseDepth(BathhouseLevel+1) && Wallet.CanAfford(BathhouseCost(BathhouseLevel+1));

        public bool UpgradeBathhouse(int shownLevel, long shownCost)
        {
            if (!CanUpgradeBathhouse || shownLevel != BathhouseLevel || shownCost != BathhouseCost(shownLevel+1))
                return false;
            bathPayment = true;
            try
            {
                if (!Wallet.TrySpend(shownCost, SpendKind.Upgrade)) return false;
                // The fill fraction and accumulated rest XP survive a renovation.
                BathhouseLevel++;
                StatsChanged?.Invoke();
                return true;
            }
            finally { bathPayment = false; }
        }

        public int PreviewBathXp(WorkerAgent worker, bool toPromotion)
        {
            if (!ContinuousMining || !InOffice(worker)) return 0;
            int gap = PromotionGap(worker);
            if (gap <= 0) return 0;
            if (!toPromotion) gap = Math.Min(gap, GradeGap(worker));
            return (int)Math.Min(BathReserveXp, gap);
        }

        public bool TakeBath(WorkerAgent worker, bool toPromotion, int shownXp)
        {
            if (shownXp <= 0 || PreviewBathXp(worker, toPromotion) != shownXp) return false;
            BathReserveXp -= shownXp;
            ApplyStarXp(worker, shownXp);
            return true;
        }

        internal BathhouseSave CaptureBathhouse() => new BathhouseSave
        {
            format = 1, level = BathhouseLevel, progress = bathProgress, reserveXp = BathReserveXp
        };

        // JsonUtility may materialize an empty nested object even for a missing field.
        // A real new record, including an empty reserve, must win over legacy stock.
        internal void RestoreBathhouse(BathhouseSave saved, BakerySave legacy = null)
        {
            bool current = saved != null && (saved.format > 0 || saved.level > 0);
            int level = current ? saved.level : legacy?.level ?? 1;
            double fraction = current ? saved.progress : legacy?.progress ?? 0;
            BathhouseLevel = ValidBathLevel(level) ? level : 1;
            bathProgress = fraction >= 0 && fraction < 1 ? fraction : 0;
            BathReserveXp = current ? Math.Max(0L, saved.reserveXp) : 0;
            if (current || legacy?.stock == null) return;
            // Freeze conversion values even if future bath rewards change.
            int[] oldXp = {25,60,120,220,350};
            for (int i = 0; i < Math.Min(oldXp.Length, legacy.stock.Length); i++)
                BathReserveXp += (long)Math.Max(legacy.stock[i], 0) * oldXp[i];
        }
    }
}
