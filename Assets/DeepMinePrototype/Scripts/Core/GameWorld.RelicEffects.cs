using System;

namespace DeepMine
{
    // Permanent IDs, shared by the save, the book, reward receipts and the simulation.
    public static class RelicCatalog
    {
        public const int Count = 20;
        public const int Seed = 0, Strap = 1, Feather = 2, Wheel = 3,
            Hook = 4, Hammer = 5, Honey = 6, Bell = 7,
            Compass = 8, Scales = 9, Pinwheel = 10, Seal = 11,
            Glass = 12, Ember = 13, Lunch = 14, Boots = 15,
            Satchel = 16, Awl = 17, Star = 18, Heart = 19;

        private static readonly string[,] Labels =
        {
            { "석영 씨앗", "Quartz Seed", "水晶の種", "내 채굴 위력 +25%", "Your dig power +25%", "自分の採掘力 +25%" },
            { "낡은 가죽끈", "Worn Leather Strap", "古びた革ひも", "내 배낭 용량 +30%", "Backpack capacity +30%", "自分の容量 +30%" },
            { "구리 깃털", "Copper Feather", "銅の羽", "내 운반 속도 +25%", "Your haul speed +25%", "自分の運搬速度 +25%" },
            { "수레바퀴", "Cart Wheel", "荷車の車輪", "내 걷기 속도 +25%", "Walking speed +25%", "自分の歩行速度 +25%" },
            { "등반 갈고리", "Climbing Hook", "登り鉤", "내 등반 속도 +50%", "Climb speed +50%", "自分の登坂速度 +50%" },
            { "태엽 망치", "Clockwork Hammer", "ぜんまい槌", "채굴 속도 +30% · 연쇄 1회 추가", "Dig +30% · One extra chain hit", "採掘速度 +30%・連鎖 +1回" },
            { "꿀단지", "Honey Pot", "蜂蜜のつぼ", "내 경암 채굴 추가 시간 −35%", "Extra time on hard rock −35%", "自分の硬岩採掘時の追加時間 −35%" },
            { "은방울", "Silver Bell", "銀の鈴", "나와 인부의 배낭 하역 시간 0.01초", "You and your crew unload in 0.01 s", "自分と作業員の荷下ろし時間が0.01秒に" },
            { "호박 나침반", "Amber Compass", "琥珀の羅針盤", "채굴 범위 +1 · 탐지 거리 +50%", "Dig size +1 · Scan range +50%", "採掘範囲 +1・探知距離 +50%" },
            { "금빛 저울", "Golden Scales", "金の天秤", "모든 광물 판매가 +20%", "Mineral sale prices +20%", "全鉱物の売値 +20%" },
            { "바람개비", "Pinwheel", "風車", "인부 운반 속도 +25%", "Crew haul speed +25%", "作業員の運搬速度 +25%" },
            { "쌍개미 인장", "Twin Ant Seal", "双蟻の印章", "하급 확정 −1회 · 뽑기 −20% · 인부 판매 18회마다 동료 합류", "Basic guarantee −1 · Draws −20% · New ant per 18 crew sales", "下級確定 −1回・抽選 −20%・仲間の売却18回で新入り" },
            { "모래시계", "Hourglass", "砂時計", "투척 대기 −30% · 3인 연속 판매 시 12초간 채굴 +25%", "Cooldown −30% · 3 sellers give crew +25% for 12s", "投下間隔 −30%・3人の売却で12秒間採掘 +25%" },
            { "불꽃 수정", "Ember Crystal", "炎の結晶", "자동 투척 채굴 반경 +30%", "Auto mining radius +30%", "自動採掘の半径 +30%" },
            { "산호 도시락", "Coral Lunchbox", "珊瑚の弁当箱", "인부 채굴 위력 +30%", "Crew dig power +30%", "作業員の採掘力 +30%" },
            { "청금석 장화", "Lapis Boots", "瑠璃の長靴", "인부 등반 속도 +50%", "Crew climb speed +50%", "作業員の登坂速度 +50%" },
            { "거인 주머니", "Giant’s Satchel", "巨人の袋", "인부 배낭 용량 +40%", "Crew backpack capacity +40%", "作業員の容量 +40%" },
            { "흑요석 송곳", "Obsidian Awl", "黒曜石の錐", "인부 채굴 +40% · 얇은 벽 감지 두께 2배", "Crew dig +40% · Detect walls twice as thick", "仲間の採掘 +40%・壁の探知厚さ2倍" },
            { "새벽 별", "Morning Star", "明けの明星", "인부 채굴 범위 +2단계 (최대 22단계)", "Crew dig size +2 levels (max 22)", "作業員の採掘範囲 +2（上限22）" },
            { "유전의 심장", "Heart of the Oil Field", "油田の心臓", "광물 판매 수익 2배 · 획득 시 추가 정산", "Double sales · bonus on pickup", "鉱石売上2倍・入手時に追加精算" },
        };
        private static int Column(string language) => language == "ko" ? 0 : language == "ja" ? 2 : 1;
        public static int Grade(int id) => id / 4;
        public static string Name(int id, string language) => Labels[id, Column(language)];
        public static string Effect(int id, string language) => Labels[id, Column(language) + 3];
    }

    public sealed partial class GameWorld
    {
        // Count actual sales up to the discovery tick. The Heart pays the
        // accumulated difference once, then doubles new receipts at source.
        internal System.Numerics.BigInteger PendingHeartSales;

        private void ApplyRelic(int id)
        {
            if (id == RelicCatalog.Heart)
            {
                Wallet.Earn(PendingHeartSales);
                StageEarnedCents += PendingHeartSales;
                PendingHeartSales = 0;
            }
            if (ContinuousMining)
            {
                ApplyAllStats();
                return;
            }
            // Legacy shifts grant the difference only during live pickup.
            float previous = Player.MaxStamina;
            if (id == RelicCatalog.Lunch)
            {
                foreach (var worker in Crew.Workers)
                    if (!worker.StageOut && worker.Stamina > 0)
                        worker.Stamina += TrainedStats(worker).MaxStamina - worker.MaxStamina;
            }
            ApplyAllStats();
            if (id == RelicCatalog.Seed && !Player.StageOut && Player.Stamina > 0)
                Player.Stamina += Player.MaxStamina - previous;
        }

        private long HireAfterSeal(long cost) => HasRelic(RelicCatalog.Seal) ? cost - cost / 5 : cost;

        // Both the skill card and the mine use these conversions. Buying a skill
        // changes the base level. Relics and the deep-stage bonus stay separate.
        internal int HiresWithSeal(int slots) =>
            Math.Min(stage.resumeCount, slots + (HasRelic(RelicCatalog.Seal) ? 1 : 0));
        internal float EquippedStamina(float value) => HasRelic(RelicCatalog.Seed) ? value * 1.25f : value;
        internal float EquippedWalk(float speed) => (HasRelic(RelicCatalog.Wheel) ? speed * 1.25f : speed) * RushRate;
        internal float EquippedRate(float rate) => (HasRelic(RelicCatalog.Hammer) ? rate * 1.3f : rate) * RushRate;
        internal float EquippedDrain(float rate, bool player) =>
            HasRelic(player ? RelicCatalog.Feather : RelicCatalog.Pinwheel) ? rate * .5f : rate;
        internal long EquippedCapacity(long grams, bool player)
        {
            if (player && HasRelic(RelicCatalog.Strap)) grams += grams * 3 / 10;
            if (!player && HasRelic(RelicCatalog.Satchel)) grams += grams * 4 / 10;
            return grams * RushLoad;
        }
        internal float EquippedInterval(float period) => Math.Max(.1f, HasRelic(RelicCatalog.Glass) ? period * .7f : period);
        internal float EquippedRadius(float radius) => HasRelic(RelicCatalog.Ember) ? radius * 1.3f : radius;

        // The unload state needs a positive timer to settle on the next simulation tick.
        public float UnloadSeconds => HasRelic(RelicCatalog.Bell) ? .01f : Defs.Balance.unloadSeconds;
        // Keep the inclusive threshold exact on Mono as well as .NET (17.5 out of 50).
        public float PickCost(Agent miner) =>
            ContinuousMining ? 0f :
            miner.IsPlayer && HasRelic(RelicCatalog.Honey) && miner.Stamina * 100f <= miner.MaxStamina * 35f
                ? miner.StaminaPerStrike * .5f : miner.StaminaPerStrike;

        // A crew reaching the reservoir still has to cut every cell. Higher output
        // is matched with bigger loads so miners don't just make more return trips.
        public const int BreakthroughDepth = 700;
        internal void UnlockBreakthrough()
        {
            if (StageRules && StageCleared && !FinalStage &&
                StageUnlockCost(StageNumber + 1) == 0)
                StageUnlocked = Math.Max(StageUnlocked, StageNumber + 1);
        }
        public int RushTier => !StageRules || StageBaseDepth < BreakthroughDepth ? 0 :
            Math.Min(3, 1 + (int)((StageBaseDepth - BreakthroughDepth) / 100));
        public float RushRate => 1f + RushTier * .5f;
        private int RushLoad => 1 + RushTier;

        // An untrained worker must clear a 20 cm body on a 10 cm grid.
        // Keep each paid step distinct and meet the normal curve at rank 10.
        private static readonly int[] StarterCrewDiameterCm = { 30, 32, 35, 38, 41, 45, 49, 54, 60, 67 };
        internal int DigDiameterCm(int effectiveLevel, bool player)
        {
            int index = Math.Max(0, Math.Min(effectiveLevel, stage.digSizes.Length - 1));
            return ContinuousMining && !player && index < StarterCrewDiameterCm.Length
                ? StarterCrewDiameterCm[index] : stage.digSizes[index];
        }

        internal int BonusRange(int level, bool player)
        {
            if (!StageRules) return level;
            int relic = player ? (HasRelic(RelicCatalog.Compass) ? 1 : 0) : (HasRelic(RelicCatalog.Star) ? 2 : 0);
            return Math.Min(stage.digSizes.Length - 1, Math.Min(20, level + RushTier) + relic);
        }
    }
}
