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
            { "낡은 가죽끈", "Worn Leather Strap", "古びた革ひも", "내 배낭 용량 +25%", "Backpack capacity +25%", "自分の容量 +25%" },
            { "구리 깃털", "Copper Feather", "銅の羽", "내 운반 속도 +25%", "Your haul speed +25%", "自分の運搬速度 +25%" },
            { "수레바퀴", "Cart Wheel", "荷車の車輪", "내 걷기 속도 +25%", "Walking speed +25%", "自分の歩行速度 +25%" },
            { "등반 갈고리", "Climbing Hook", "登り鉤", "내 등반 속도 +25%", "Climb speed +25%", "自分の登坂速度 +25%" },
            { "태엽 망치", "Clockwork Hammer", "ぜんまい槌", "내 채굴 속도 +20% · 연쇄 +1회", "Your dig speed +20% · Extra chain hit", "自分の採掘速度 +20%・連鎖 +1回" },
            { "꿀단지", "Honey Pot", "蜂蜜のつぼ", "경암 채굴 추가 시간 −25%", "Hard rock delay −25%", "硬岩の追加時間 −25%" },
            { "은방울", "Silver Bell", "銀の鈴", "전원 하역 시간 −25%", "All unloading times −25%", "全員の荷下ろし時間 −25%" },
            { "호박 나침반", "Amber Compass", "琥珀の羅針盤", "내 채굴 범위 +1 · 탐지 거리 +25%", "Your dig size +1 · Scan range +25%", "自分の採掘範囲 +1・探知距離 +25%" },
            { "금빛 저울", "Golden Scales", "金の天秤", "모든 광물 판매가 +20%", "Mineral sale prices +20%", "全鉱物の売値 +20%" },
            { "바람개비", "Pinwheel", "風車", "인부 운반 속도 +25%", "Crew haul speed +25%", "作業員の運搬速度 +25%" },
            { "쌍개미 인장", "Twin Ant Seal", "双蟻の印章", "인부 확정 −1회 · 뽑기 −20%", "Hire guarantee −1 · Draws −20%", "加入確定 −1回・抽選 −20%" },
            { "모래시계", "Hourglass", "砂時計", "투척 대기 −15% · 3인 연속 입고 시 12초간 인부 채굴 +25%", "Cooldown −15% · Three depositors give crew +25% for 12s", "投下間隔 −15%・3人の入庫で12秒間採掘 +25%" },
            { "불꽃 수정", "Ember Crystal", "炎の結晶", "자동 투척 채굴 반경 +12%", "Auto mining radius +12%", "自動採掘の半径 +12%" },
            { "산호 도시락", "Coral Lunchbox", "珊瑚の弁当箱", "인부 채굴 위력 +25%", "Crew dig power +25%", "作業員の採掘力 +25%" },
            { "청금석 장화", "Lapis Boots", "瑠璃の長靴", "인부 등반 속도 +25%", "Crew climb speed +25%", "作業員の登坂速度 +25%" },
            { "거인 주머니", "Giant’s Satchel", "巨人の袋", "인부 배낭 용량 +25%", "Crew backpack capacity +25%", "作業員の容量 +25%" },
            { "흑요석 송곳", "Obsidian Awl", "黒曜石の錐", "인부 채굴 속도 +25% · 얇은 벽 감지 +7 cm", "Crew dig speed +25% · Wall sensing +7 cm", "仲間の採掘速度 +25%・壁の探知 +7 cm" },
            { "새벽 별", "Morning Star", "明けの明星", "인부 채굴 범위 +1단계", "Crew dig size +1 level", "作業員の採掘範囲 +1" },
            { "유전의 심장", "Heart of the Oil Field", "油田の心臓", "광물 판매가 +20%", "Mineral sale prices +20%", "鉱石売上 +20%" },
        };
        private static int Column(string language) => language == "ko" ? 0 : language == "ja" ? 2 : 1;
        public static int Grade(int id) => id / 4;
        public static string Name(int id, string language) => Labels[id, Column(language)];
        public static string Effect(int id, string language) => Labels[id, Column(language) + 3];
    }

    public sealed partial class GameWorld
    {
        private void ApplyRelic(int id)
        {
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
        internal float EquippedRate(float rate) => (HasRelic(RelicCatalog.Hammer) ? rate * 1.2f : rate) * RushRate;
        internal float EquippedDrain(float rate, bool player) =>
            HasRelic(player ? RelicCatalog.Feather : RelicCatalog.Pinwheel) ? rate * .5f : rate;
        internal long EquippedCapacity(long grams, bool player)
        {
            if (player && HasRelic(RelicCatalog.Strap)) grams += grams / 4;
            if (!player && HasRelic(RelicCatalog.Satchel)) grams += grams / 4;
            return grams * RushLoad;
        }
        internal float EquippedInterval(float period) => Math.Max(.1f, HasRelic(RelicCatalog.Glass) ? period * .85f : period);
        internal float EquippedRadius(float radius) => HasRelic(RelicCatalog.Ember) ? radius * 1.12f : radius;

        // The unload state needs a positive timer to settle on the next simulation tick.
        public float UnloadSeconds => Defs.Balance.unloadSeconds * (HasRelic(RelicCatalog.Bell) ? .75f : 1f);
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
            int relic = player ? (HasRelic(RelicCatalog.Compass) ? 1 : 0) : (HasRelic(RelicCatalog.Star) ? 1 : 0);
            return Math.Min(stage.digSizes.Length - 1, Math.Min(20, level + RushTier) + relic);
        }
    }
}
