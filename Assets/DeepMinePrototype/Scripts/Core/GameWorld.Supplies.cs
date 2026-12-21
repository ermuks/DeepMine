using System;
using System.Collections.Generic;

namespace DeepMine
{
    // Item IDs are also save indices and atlas indices. Never reorder them.
    public static class SupplyCatalog
    {
        public const int FoodCount = 12, Count = 24;
        // One stable quality per SKU preserves existing stacks, recipes and
        // packed portions. Stars describe the item, not the enclosing crate.
        private static readonly int[] Quality = {
            1,2,2,2,2,1,3,3,3,4,4,5, 1,1,2,2,2,2,3,3,3,4,4,5
        };
        public const int MaxFoodXp=350;
        private static readonly int[] Experience = {25,50,55,60,70,35,105,120,135,180,220,MaxFoodXp};
        public static int Stars(int id) => (uint)id<Count ? Quality[id] : 0;
        public static int FoodXp(int id) => IsFood(id) ? Experience[id] : 0;

        private sealed class Entry
        {
            public readonly string ko, en, ja;
            public readonly int stamina, relief, pack, climb, speed, walk;
            public readonly int iron, copper, crystal;
            public Entry(string ko,string en,string ja,int stamina=0,int relief=0,int pack=0,
                int climb=0,int speed=0,int walk=0,int iron=0,int copper=0,int crystal=0)
            {
                this.ko=ko; this.en=en; this.ja=ja;
                this.stamina=stamina; this.relief=relief; this.pack=pack;
                this.climb=climb; this.speed=speed; this.walk=walk;
                this.iron=iron; this.copper=copper; this.crystal=crystal;
            }
        }

        private static readonly Entry[] Items = {
            new Entry("빵","Bread","パン",stamina:20),
            new Entry("수박","Watermelon","スイカ",relief:18),
            new Entry("멜론","Melon","メロン",pack:25),
            new Entry("딸기","Strawberry","イチゴ",climb:30),
            new Entry("초콜릿","Chocolate","チョコレート",speed:20),
            new Entry("쿠키","Cookie","クッキー",walk:14),
            new Entry("시금치 통조림","Canned spinach","ほうれん草缶",stamina:15,pack:18),
            new Entry("주먹밥","Rice ball","おにぎり",stamina:12,relief:12),
            new Entry("우유","Milk","牛乳",climb:20,walk:10),
            new Entry("꿀단지","Honey jar","はちみつ",speed:12,relief:10),
            new Entry("샌드위치","Sandwich","サンドイッチ",walk:10,pack:16,stamina:8),
            new Entry("광부 도시락","Miner’s lunch","鉱夫弁当",stamina:15,speed:15,pack:15),
            new Entry("철조각","Iron scrap","鉄片",iron:4),
            new Entry("구리선","Copper wire","銅線",copper:3),
            new Entry("금조각","Gold nugget","金片",copper:3,crystal:1),
            new Entry("연마제","Polish","研磨剤",iron:2,copper:1,crystal:1),
            new Entry("석영","Quartz","石英",crystal:2),
            new Entry("강철판","Steel plate","鋼板",iron:12),
            new Entry("톱니바퀴","Gear wheel","歯車",iron:6,copper:4),
            new Entry("은나사","Silver screw","銀ねじ",copper:6,crystal:2),
            new Entry("가죽끈","Leather strap","革ひも",iron:8,copper:2),
            new Entry("수정 조각","Crystal shard","水晶片",crystal:5),
            new Entry("합금괴","Alloy ingot","合金塊",iron:16,copper:7),
            new Entry("정밀 공구","Precision tools","精密工具",iron:16,copper:8,crystal:3)
        };

        private static string Local(string language,string ko,string en,string ja) =>
            language=="ko" ? ko : language=="ja" ? ja : en;
        public static bool IsFood(int id) => (uint)id<FoodCount;

        public static string Name(int id,string language)
        {
            if ((uint)id>=Count) return "";
            var d=Items[id];
            return Local(language,d.ko,d.en,d.ja);
        }

        public static int Part(int id,int part)
        {
            if ((uint)id>=Count) return 0;
            var d=Items[id];
            return part==0 ? d.iron : part==1 ? d.copper : part==2 ? d.crystal : 0;
        }

        // The receipt and the training screen use the same per-serving values.
        public static string Effect(int id,string language,string separator="  ·  ")
        {
            if ((uint)id>=Count) return "";
            var d=Items[id];
            if(IsFood(id)) return Local(language,"인부 경험치 +","Worker XP +","作業員経験値 +")+FoodXp(id);
            var lines=new List<string>(3);
            void Add(int value,string ko,string en,string ja)
            {
                if (value==0) return;
                string label=Local(language,ko,en,ja);
                lines.Add(label+" +"+value);
            }
            Add(d.iron,"철재","Iron","鉄材");
            Add(d.copper,"구리","Copper","銅");
            Add(d.crystal,"수정","Crystal","水晶");
            return string.Join(separator,lines);
        }

        // Existing runs can finish with the bonus they already consumed.
        // New uses are training transactions only.
        internal static void ApplyLegacyMeal(int id,Agent a)
        {
            if (!IsFood(id)) return;
            var d=Items[id];
            a.MaxStamina*=1f+d.stamina/100f;
            a.StaminaPerStrike*=1f-d.relief/100f;
            a.MineRate*=1f+d.speed/100f;
            a.WalkSpeed*=1f+d.walk/100f;
            a.ClimbSpeed*=1f+d.climb/100f;
            if (d.pack>0) a.Backpack.CapacityGrams+=a.Backpack.CapacityGrams*d.pack/100;
        }
    }

    [Serializable]
    public sealed class SupplySave
    {
        public int[] stock;
        // One-based fields keep an absent field in an old save empty.
        public int packed, active;
    }

    public sealed partial class GameWorld
    {
        private readonly int[] supplies=new int[SupplyCatalog.Count];
        public int ActiveFood { get; private set; } = -1;
        public int SupplyCount(int id) => (uint)id<supplies.Length ? supplies[id] : 0;
        public bool CanAddSupply(int id,int quantity=1) => (uint)id<supplies.Length &&
            quantity>0 && (long)supplies[id]+quantity<=int.MaxValue;

        public bool AddSupply(int id,int quantity=1)
        {
            if(!CanAddSupply(id,quantity)) return false;
            supplies[id]+=quantity;
            return true;
        }

        // Processing is for materials. Food requires an explicit recipient.
        public bool CanUseSupply(int id,int quantity=1)
        {
            if(!StageRules || StagePhase!=StagePhase.Hub || (uint)id>=supplies.Length ||
                SupplyCatalog.IsFood(id) || quantity<=0 || quantity>supplies[id]) return false;
            for(int p=0;p<3;p++)
                if((long)SupplyCatalog.Part(id,p)*quantity+GearStock(p)>int.MaxValue) return false;
            return true;
        }

        public bool UseSupply(int id,int quantity=1)
        {
            if(!CanUseSupply(id,quantity)) return false;
            ProcessMaterial(id,quantity);
            return true;
        }

        // Only these common materials are dedicated to processing. Food and
        // rare components always require their own explicit choice.
        public bool CanBatchSupply(int id) => id>=SupplyCatalog.FoodCount && id<SupplyCatalog.Count &&
            SupplyCatalog.Stars(id)<=3;

        public bool CanProcessSupplies(int[] counts)
        {
            if(!StageRules || StagePhase!=StagePhase.Hub || counts==null || counts.Length!=supplies.Length) return false;
            long iron=GearStock(0),copper=GearStock(1),crystal=GearStock(2);
            bool any=false;
            for(int i=0;i<counts.Length;i++)
            {
                int n=counts[i];
                if(n==0) continue;
                if(n<0 || !CanBatchSupply(i) || n!=supplies[i]) return false;
                any=true;
                AddProcessedParts(i,n,ref iron,ref copper,ref crystal);
            }
            return any && iron<=int.MaxValue && copper<=int.MaxValue && crystal<=int.MaxValue;
        }

        public bool TryProcessSupplies(int[] counts)
        {
            if(!CanProcessSupplies(counts)) return false;
            for(int i=SupplyCatalog.FoodCount;i<counts.Length;i++)
                if(counts[i]>0) ProcessMaterial(i,counts[i]);
            return true;
        }

        private void ProcessMaterial(int id,int quantity)
        {
            supplies[id]-=quantity;
            AddProcessedParts(id,quantity,ref shop.iron,ref shop.copper,ref shop.crystal);
        }

        // Preview into local totals and commit to stock with the same wide arithmetic.
        private static void AddProcessedParts(int id,int quantity,ref long iron,ref long copper,ref long crystal)
        {
            iron+=(long)SupplyCatalog.Part(id,0)*quantity;
            copper+=(long)SupplyCatalog.Part(id,1)*quantity;
            crystal+=(long)SupplyCatalog.Part(id,2)*quantity;
        }

        internal SupplySave CaptureSupplies() => new SupplySave {
            stock=(int[])supplies.Clone(), active=ActiveFood+1
        };

        internal void RestoreSupplies(SupplySave save,bool running)
        {
            Array.Clear(supplies,0,supplies.Length);
            if(save?.stock!=null)
                for(int i=0;i<Math.Min(supplies.Length,save.stock.Length);i++)
                    supplies[i]=Math.Max(0,save.stock[i]);
            // The old reservation was already removed from inventory.
            // Return exactly that serving. A used meal is never refunded.
            int packed=(save?.packed ?? 0)-1, active=(save?.active ?? 0)-1;
            if(SupplyCatalog.IsFood(packed) && supplies[packed]<int.MaxValue) supplies[packed]++;
            ActiveFood=running && SupplyCatalog.IsFood(active) ? active : -1;
        }

        internal void FinishSupplies()
        {
            if (ActiveFood<0) return;
            ActiveFood=-1;
            ApplyAllStats();
            foreach (var a in Crew.Workers) a.Stamina=Math.Min(a.Stamina,a.MaxStamina);
        }

        // Call once after rebuilding this miner's permanent stats.
        internal void ApplySupplies(Agent a) => SupplyCatalog.ApplyLegacyMeal(ActiveFood,a);
    }
}
