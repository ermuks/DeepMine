using System;

namespace DeepMine
{
    public sealed partial class GameWorld
    {
        public const int TopStars = 5;
        public const int XpPerGrade = 100;
        private static readonly int[] GradeLimits = {10,20,30,50,100};
        private static readonly int[] OldThresholds = {100,300,700,1400};
        // Bonuses are additive in thousandths of the original equipped value.
        // Never compound level gains or reapply them to a loaded stat.
        private static readonly int[] RankBase = {1000,1400,2000,2800,4000};
        private static readonly int[] GradeStep = {10,8,7,7,8};
        // Fixed by destination rank. The same upgrade stays affordable for
        // later hires even after the mine and its payroll have grown.
        private const long FirstPromotionCents = 50L * 100;
        private const int PromotionPriceFactor = 100;
        private static readonly PartCost[] PromotionParts = {
            new(2,1,0), new(10,4,1), new(35,15,6), new(90,40,18)
        };

        private static void ApplyRank(ref HirePreview stats,int stars,int grade)
        {
            int i=Math.Max(1,Math.Min(stars,TopStars))-1;
            int scale=RankBase[i]+Math.Max(0,Math.Min(GradeLimits[i],grade))*GradeStep[i];
            if(scale==1000) return;
            stats.MaxStamina*=scale/1000f;
            stats.MineRate*=scale/1000f;
            stats.BackpackGrams=stats.BackpackGrams*scale/1000;
        }

        public int GradeCap(WorkerAgent a) => a!=null && a.Stars>=1 && a.Stars<=TopStars ? GradeLimits[a.Stars-1] : 0;
        // Total XP for this title, including the terminal 5-star track.
        public int PromotionXp(WorkerAgent a) => GradeCap(a)*XpPerGrade;
        public int Grade(WorkerAgent a) => a==null ? 0 : Math.Min(GradeCap(a),a.StarXp/XpPerGrade);
        public int GradeXp(WorkerAgent a) => a==null ? 0 : a.StarXp>=PromotionXp(a) ? XpPerGrade : a.StarXp%XpPerGrade;
        public int CarryXp(WorkerAgent a) => a!=null && a.Stars<TopStars ? Math.Max(0,a.StarXp-PromotionXp(a)) : 0;
        private int PromotionGap(WorkerAgent a) => PromotionXp(a)-a.StarXp;
        private int GradeGap(WorkerAgent a) => XpPerGrade-GradeXp(a);

        public long PromotionCost(WorkerAgent a)
        {
            if(a==null || a.Stars<1 || a.Stars>=TopStars) return -1;
            long fee=FirstPromotionCents;
            for(int rank=1;rank<a.Stars;rank++) fee=checked(fee*PromotionPriceFactor);
            return fee;
        }
        private static PartCost PromotionRecipe(WorkerAgent a) =>
            a!=null && a.Stars>=1 && a.Stars<TopStars ? PromotionParts[a.Stars-1] : default;

        public int PromotionNeed(WorkerAgent a,int part) => PromotionRecipe(a)[part];

        public bool CanPromote(WorkerAgent a)
        {
            if(!InOffice(a) || a.Stars>=TopStars || a.StarXp<PromotionXp(a) ||
                !Wallet.CanAfford(PromotionCost(a))) return false;
            return HasParts(PromotionRecipe(a));
        }

        public bool Promote(WorkerAgent a,long shownCost)
        {
            if(!CanPromote(a) || shownCost!=PromotionCost(a) ||
                !Wallet.TrySpend(shownCost,SpendKind.Upgrade)) return false;
            SpendParts(PromotionRecipe(a));
            a.StarXp=CarryXp(a);
            a.Stars++;
            RefreshAndRefill(a);
            StatsChanged?.Invoke();
            return true;
        }

        public double GradeValue(WorkerAgent a,StaffStat stat,int grade) =>
            a==null ? 0 : DisplayStat(TrainedStats(a,gradePreview:Math.Max(0,grade)),stat);

        public double PromotedValue(WorkerAgent a,StaffStat stat) =>
            a==null ? 0 : a.Stars==TopStars ? StaffValue(a,stat) :
                DisplayStat(TrainedStats(a,rankPreview:a.Stars+1,gradePreview:CarryXp(a)/XpPerGrade),stat);

        // Stop at the first promotion gate. The last portion is credited
        // in full across intermediate ranks. Five stars is the only ceiling.
        public int FeedLimit(WorkerAgent a,int id)
        {
            if(!InOffice(a) || !SupplyCatalog.IsFood(id)) return 0;
            int gap=PromotionGap(a);
            if(gap<=0) return 0;
            int xp=SupplyCatalog.FoodXp(id);
            return Math.Min(SupplyCount(id),1+(gap-1)/xp);
        }

        public int PreviewFoodXp(WorkerAgent a,int id,int count=1)
        {
            if(count<=0 || count>FeedLimit(a,id)) return 0;
            int gain=count*SupplyCatalog.FoodXp(id);
            return a.Stars==TopStars ? Math.Min(gain,PromotionGap(a)) : gain;
        }

        public bool FeedWorker(WorkerAgent a,int id,int count=1)
        {
            int gain=PreviewFoodXp(a,id,count);
            if(gain<=0) return false;
            supplies[id]-=count;
            ApplyStarXp(a,gain);
            return true;
        }

        private void ApplyStarXp(WorkerAgent a,int gain)
        {
            int previous=Grade(a);
            a.StarXp+=gain;
            if(Grade(a)!=previous) RefreshAndRefill(a);
            StatsChanged?.Invoke();
        }

        // A preview belongs to one worker, grade and stock snapshot. No
        // reservation is made and an old preview can never spend a new item.
        public sealed class MealPlan
        {
            internal readonly WorkerAgent Worker;
            internal readonly int Stars,Xp;
            internal readonly int[] Stock=new int[SupplyCatalog.FoodCount];
            internal readonly int[] Used=new int[SupplyCatalog.FoodCount];
            public readonly bool ToPromotion;
            public readonly int Gain;
            public int Quantity { get; internal set; }
            public int Count(int id) => SupplyCatalog.IsFood(id) ? Used[id] : 0;

            internal MealPlan(WorkerAgent worker,bool promotion,int gain)
            {
                Worker=worker;
                Xp=worker.StarXp;
                Stars=worker.Stars;
                ToPromotion=promotion;
                Gain=gain;
            }
        }

        private const int MealPlanMaxStars = 3;
        public static bool IsMealIngredient(int id) =>
            SupplyCatalog.IsFood(id) && SupplyCatalog.Stars(id)<=MealPlanMaxStars;

        // Bounded subset sum, computed only on explicit preview. Make the
        // smallest XP bundle reaching the target, preferring common food on
        // ties. If short, offer attainable progress. Never discard XP at 5★.
        public MealPlan PlanMeal(WorkerAgent a,bool toPromotion)
        {
            if(!InOffice(a)) return null;
            int room=PromotionGap(a);
            if(room<=0) return null;
            int goal=toPromotion ? room : GradeGap(a);
            int cap=goal+SupplyCatalog.MaxFoodXp-1;
            if(a.Stars==TopStars) cap=Math.Min(room,cap);
            var source=new byte[cap+1]; // one-based food id
            var copies=new ushort[cap+1];
            int best=0;
            for(int stars=1;stars<=MealPlanMaxStars && source[goal]==0;stars++)
            for(int id=0;id<SupplyCatalog.FoodCount && source[goal]==0;id++)
            {
                int stock=SupplyCount(id);
                if(stock==0 || SupplyCatalog.Stars(id)!=stars) continue;
                int xp=SupplyCatalog.FoodXp(id);
                for(int sum=xp;sum<=cap;sum++)
                {
                    int prior=sum-xp;
                    if(source[sum]!=0 || (prior>0 && source[prior]==0)) continue;
                    int n=source[prior]==id+1 ? copies[prior]+1 : 1;
                    if(n>stock) continue;
                    source[sum]=(byte)(id+1);
                    copies[sum]=(ushort)n;
                    if(best<goal ? sum>best : sum>=goal && sum<best) best=sum;
                }
            }
            if(best==0) return null;
            var plan=new MealPlan(a,toPromotion,best);
            Array.Copy(supplies,plan.Stock,plan.Stock.Length);
            for(int sum=best;sum>0;)
            {
                int id=source[sum]-1;
                plan.Used[id]=copies[sum];
                plan.Quantity+=copies[sum];
                sum-=copies[sum]*SupplyCatalog.FoodXp(id);
            }
            return plan;
        }

        public bool FeedMeal(WorkerAgent a,MealPlan plan)
        {
            if(plan==null || !InOffice(a) || plan.Worker!=a ||
                plan.Xp!=a.StarXp || plan.Stars!=a.Stars) return false;
            for(int i=0;i<plan.Stock.Length;i++)
                if(supplies[i]!=plan.Stock[i]) return false;
            for(int i=0;i<plan.Stock.Length;i++) supplies[i]-=plan.Used[i];
            ApplyStarXp(a,plan.Gain);
            return true;
        }

        // Older workers have no grade fields. Never reinterpret their
        // existing career level or training ranks as star experience.
        internal void RestoreRank(WorkerAgent a,WorkerSave s,bool legacy)
        {
            a.Stars=Math.Max(1,Math.Min(TopStars,s.stars));
            int goal=PromotionXp(a);
            int xp=s.stars<=0 ? 0 : Math.Max(0,s.starXp);
            if(legacy)
            {
                // Convert the fraction already earned, not the old absolute
                // threshold. Only the final food's excess carries over in XP.
                if(a.Stars==TopStars) xp=0;
                else
                {
                    int old=OldThresholds[a.Stars-1];
                    int surplus=a.Stars==TopStars-1 ? 0 : Math.Min(SupplyCatalog.MaxFoodXp-1,Math.Max(0,xp-old));
                    xp=Math.Min(old,xp)*goal/old+surplus;
                }
            }
            int max=goal+(a.Stars<TopStars ? SupplyCatalog.MaxFoodXp-1 : 0);
            a.StarXp=Math.Min(max,xp);
            ApplyWorkerStats(a);
        }
    }
}
