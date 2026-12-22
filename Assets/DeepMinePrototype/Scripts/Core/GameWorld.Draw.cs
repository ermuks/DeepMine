using System;

namespace DeepMine
{
    public static class DrawCatalog
    {
        public const int TierCount=8;
        public const int FirstGuarantee=10;
        // The single supply draw follows the current layer automatically.
        // A band selects odds and stock only. It has no price or pity account.
        private static readonly int[] Opens={1,2,3,4,5,7,9,14};
        private static readonly int[] Limits={30,26,23,21,18,16,14,12};
        private static readonly int[] MaterialPacks={1,1,2,2,3,3,4,5};
        // Conditional on winning a worker. No change to item rolls, the
        // probability of a hire, or the guarantee counter.
        private static readonly int[,] RankWeights={
            {72,20,6,1,1}, {60,27,9,3,1}, {47,33,14,5,1}, {35,35,20,8,2},
            {24,35,25,12,4}, {12,31,32,18,7}, {5,22,35,26,12}, {2,10,30,40,18}
        };
        public static double StarPercent(int tier,int stars,int chance) =>
            (uint)tier<TierCount && stars>=1 && stars<=5 ? chance*RankWeights[tier,stars-1]/100.0 : 0;

        public static int RollStars(ulong seed,long serial,int tier)
        {
            int pick=new DeterministicRandom(DMath.Hash2(serial,tier,seed^0x57524B5354415253UL)).Range(0,100);
            for(int i=0;i<5;i++)
            {
                pick-=RankWeights[tier,i];
                if(pick<0) return i+1;
            }
            throw new InvalidOperationException("Invalid worker star weights");
        }
        private static readonly int[] Distribution={13,12,11,10,10,9,8,7,6,5,5,4};
        // Food has one current use, training. Introduce one portion per
        // quality and keep old save / art indices usable in the inventory.
        private static readonly int[] Meals={0,3,6,10,11};
        private static readonly int[,] StockWeights=BuildStockWeights();

        private static int[,] BuildStockWeights()
        {
            var weights=new int[TierCount,SupplyCatalog.Count];
            for(int tier=0;tier<TierCount;tier++)
            {
                // Iron, copper and crystal cover every recipe. The next
                // four layers each add one combined part and one meal.
                int pair=tier>=1 ? 18 : 12;       // gear wheel
                int screw=tier>=2 ? 19 : 13;      // silver screw
                int alloy=tier>=3 ? 22 : pair;    // alloy ingot
                int kit=tier>=4 ? 23 : alloy;     // precision tools
                int[] parts={12,13,screw,16,16,12,pair,screw,pair,16,alloy,kit};
                for(int i=0;i<Distribution.Length;i++)
                {
                    int weight=Distribution[i]*(7-tier)+Distribution[Distribution.Length-1-i]*tier;
                    int meal=Meals[Math.Min(tier,SupplyCatalog.Stars(i)-1)];
                    weights[tier,meal]+=weight;
                    weights[tier,parts[i]]+=weight;
                }
            }
            return weights;
        }
        public static int Band(int stage)
        {
            int rank=0;
            while(rank+1<Opens.Length && stage>=Opens[rank+1]) rank++;
            return rank;
        }
        public static int WorkerPercent(int tier) => 3+tier;
        public static int Guarantee(int tier) => Limits[tier];
        public static int Talent(int tier) => tier;
        public static int FoodPercent(int tier) => 65-5*tier;
        public static int Quantity(int tier,int item) => SupplyCatalog.IsFood(item) ? (tier>=5 ? 2:1) : MaterialPacks[tier];

        // Each category still totals 700. The odds panel and checkout
        // sample the same distribution with no extra random rolls.
        public static int Weight(int tier,int item) => StockWeights[tier,item];
        public static double ItemPercent(int tier,int item,int workerPercent)
        {
            int category=SupplyCatalog.IsFood(item) ? FoodPercent(tier) : 100-FoodPercent(tier);
            return (100-workerPercent)*category*Weight(tier,item)/70000.0;
        }
        // A signed item index keeps the preview, verification and checkout on
        // one stream. A worker consumes the whole slot and has no supply ID.
        public static int Roll(ulong siteSeed,long serial,int tier,bool hasRoom,bool guaranteed)
        {
            var random=new DeterministicRandom(DMath.Hash2(serial,tier,siteSeed^0x445241574d494e45UL));
            if (hasRoom && (guaranteed || random.Range(0,100)<WorkerPercent(tier))) return -1;
            int index=random.Range(0,100)<FoodPercent(tier) ? 0 : SupplyCatalog.FoodCount;
            int value=random.Range(0,700);
            for (int i=index;i<index+SupplyCatalog.FoodCount;i++)
            {
                value-=Weight(tier,i);
                if (value<0) return i;
            }
            throw new InvalidOperationException("Invalid supply distribution.");
        }
    }

    [Serializable]
    public sealed class DrawSave
    {
        public long count;
        public int hired;
        public int[] misses;
    }

    public sealed class DrawReward
    {
        public int Item=-1,Quantity=1;
        public WorkerAgent Worker;
        public bool IsWorker => Worker!=null;
        public bool Guaranteed;
        public int Stars => IsWorker ? Worker.Stars : SupplyCatalog.Stars(Item);
        internal int RolledRank;
    }

    public sealed partial class GameWorld
    {
        private int drawMisses;
        private bool payingDraw;
        public long DrawCount { get; private set; }
        public int DrawHires { get; private set; }
        public int DrawBand => DrawCatalog.Band(StageNumber);
        public bool DrawUnlocked(int tier) => StageRules && tier==0;

        // Spread one contract step over the same ten orders as the first
        // guarantee. A random hire never changes the remaining unit prices
        // of a quoted batch. Non-draw hires and retirements keep their history.
        public long DrawUnitAfter(int orders)
        {
            if (orders<0 || DrawCount>long.MaxValue-orders) return -1;
            long serial=DrawCount+orders;
            int period=DrawCatalog.FirstGuarantee;
            long index=Math.Max(1,HiringIndex-DrawHires)+serial/period;
            int contract=(int)Math.Min(index,int.MaxValue-1);
            decimal lower=SupplyContract(contract);
            decimal upper=SupplyContract(contract+1);
            decimal price=(lower+(upper-lower)*(serial%period)/period)/25m;
            // Saturated legacy hire fees must not create a flat-price shop.
            if (lower==upper) price+=2m*serial;
            if (price>long.MaxValue) return -1;
            return HireAfterSeal(Math.Max(1,(long)Math.Round(price,MidpointRounding.AwayFromZero)));
        }

        public long DrawCost(int tier,int count)
        {
            if (tier!=0 || (count!=1 && count!=10) || DrawCount>long.MaxValue-count) return -1;
            long total=0;
            for(int i=0;i<count;i++)
            {
                long price=DrawUnitAfter(i);
                if(price<1 || total>long.MaxValue-price) return -1;
                total+=price;
            }
            return total;
        }

        internal int DrawLimit(int tier,int slots)
        {
            // A purchased office level must improve the visible guarantee
            // even at depth, where proportional rounding used to tie levels.
            var levels=Defs.GetUpgrade("crew.slots")?.values;
            int rank=0;
            while(levels!=null && rank+1<levels.Length && levels[rank+1]<=slots) rank++;
            int reduction=Math.Min(9,Math.Max(0,slots-1));
            int limit=DrawCatalog.Guarantee(tier);
            int saving=Math.Max(rank,(int)Math.Ceiling(limit*reduction/30.0));
            return Math.Max(1,limit-saving-(HasRelic(RelicCatalog.Seal) ? 1 : 0));
        }
        public int DrawGuarantee(int tier) => DrawLimit(DrawBand,(int)UpgradeOr("crew.slots",1f));

        private int DrawTalent(int tier) => Upgrades.Level("crew.talent")+DrawCatalog.Talent(tier);
        public string DrawStaminaRange(int tier)
        {
            var rd=Defs.Recruitment;
            float delta=(rd.staminaMax-rd.staminaMin)*(rd.talentShiftPerLevel*DrawTalent(tier));
            return Math.Round(rd.staminaMin+delta)+"–"+Math.Round(rd.staminaMax+delta);
        }

        private int ToGuarantee(int misses,long count,int hires)
        {
            int left=Math.Max(1,DrawGuarantee(0)-misses);
            if (hires==0) left=Math.Min(left,Math.Max(1,DrawCatalog.FirstGuarantee-(int)Math.Min(count,DrawCatalog.FirstGuarantee)));
            return left;
        }
        public int DrawRemaining(int tier) => ToGuarantee(drawMisses,DrawCount,DrawHires);
        public int DrawWorkerPercent(int tier) => Crew.ActiveCount>=MaxWorkers ? 0 :
            DrawRemaining(tier)==1 ? 100 : DrawCatalog.WorkerPercent(DrawBand);

        public bool CanDraw(int tier,int count) => TryQuoteDraw(tier,count,out _);

        private bool TryQuoteDraw(int tier,int count,out long due)
        {
            due=0;
            if (payingDraw || StagePhase!=StagePhase.Hub || !DrawUnlocked(tier)) return false;
            due=DrawCost(tier,count);
            return due>0 && Wallet.CanAfford(due);
        }

        // Validate the whole batch before a single debit. The serial is only
        // advanced on payment, so reloading cannot reroll a failed order.
        private bool RollDrawBatch(int band,DrawReward[] result,out int hired,out int misses)
        {
            int[] incoming=new int[SupplyCatalog.Count];
            hired=0;
            misses=drawMisses;
            int room=Math.Max(0,MaxWorkers-Crew.ActiveCount);
            for(int i=0;i<result.Length;i++)
            {
                var reward=result[i]=new DrawReward();
                bool guaranteed=ToGuarantee(misses,DrawCount+i,DrawHires+hired)==1;
                int id=reward.Item=DrawCatalog.Roll(RelicSeed,DrawCount+i,band,hired<room,guaranteed);
                if (id<0)
                {
                    reward.Guaranteed=guaranteed;
                    reward.RolledRank=DrawCatalog.RollStars(RelicSeed,DrawCount+i,band);
                    ++hired;
                    misses=0;
                }
                else
                {
                    if(hired<room) ++misses;
                    reward.Quantity=DrawCatalog.Quantity(band,id);
                    incoming[id]+=reward.Quantity;
                    if(!CanAddSupply(id,incoming[id])) return false;
                }
            }
            return Recruitment.Serial<=int.MaxValue-hired && DrawHires<=int.MaxValue-hired;
        }

        private void GrantDrawReward(DrawReward reward,int band,CrewInduction induction)
        {
            if (reward.Item>=0)
            {
                AddSupply(reward.Item,reward.Quantity);
                return;
            }
            int talent=DrawTalent(band);
            Resume r=Recruitment.Generate(++Recruitment.Serial,talent,Clock.SimTime,1);
            if (ContinuousMining) ChooseDrawName(r);
            reward.Worker=WelcomeHire(r);
            reward.Worker.Stars=reward.RolledRank;
            if(!induction.Active && reward.RolledRank>1) RefreshAndRefill(reward.Worker);
            GiveInduction(reward.Worker,induction);
        }

        // The terrain seed is normally fixed. Use the mine's saved random seed
        // for names only, without consuming any stat, supply or price rolls.
        private void ChooseDrawName(Resume resume)
        {
            var names = Defs.ResumeText;
            int family = names.surnames?.Count ?? 0;
            int given = names.givenNames?.Count ?? 0;
            if (family == 0 || given == 0) return;
            int count = family * given;
            var random = new DeterministicRandom(DMath.Hash2(resume.serial, 0x4E414D45, RelicSeed));
            int first = random.Range(0, count);
            // Prefer a distinct display name on the current roster. Exhausting
            // the name pool must never prevent a hire.
            for (int i = 0; i < count; ++i)
            {
                int index = (first + i) % count;
                resume.surname = index / given;
                resume.givenName = index % given;
                string name = resume.Name(names, true);
                if (!Crew.Workers.Exists(worker => worker.NameKo == name)) return;
            }
        }

        public bool TryDraw(int tier,int count,long shownCost,out DrawReward[] cards)
        {
            cards=Array.Empty<DrawReward>();
            if (!TryQuoteDraw(tier,count,out long due) || shownCost!=due) return false;
            var result=new DrawReward[count];
            int band=DrawBand;
            if (!RollDrawBatch(band,result,out int hired,out int misses)) return false;
            CrewInduction induction=hired>0 ? DrawInduction(band) : default;
            payingDraw=true;
            try
            {
                if (!Wallet.TrySpend(shownCost,SpendKind.Other)) return false;
                DrawCount+=count;
                DrawHires+=hired;
                drawMisses=misses;
                if (hired>0 && Upgrades.Level("crew.recruit")==0)
                {
                    Upgrades.SetLevel("crew.recruit",1);
                    Recruitment.Unlock(Clock.SimTime);
                }
                foreach(var reward in result) GrantDrawReward(reward,band,induction);
                cards=result;
                StatsChanged?.Invoke();
                return true;
            }
            finally { payingDraw=false; }
        }

        internal DrawSave CaptureDraws() => new DrawSave
        {
            count=DrawCount, hired=DrawHires, misses=new[]{drawMisses}
        };

        internal void RestoreDraws(DrawSave save)
        {
            DrawCount=Math.Max(0,save?.count ?? 0);
            DrawHires=Math.Max(0,(int)Math.Min(DrawCount,save?.hired ?? 0));
            // Old saves held one count per box. Credit all outstanding
            // misses once, capped at the next guaranteed hire.
            drawMisses=0;
            if(save?.misses==null) return;
            for(int i=0;i<Math.Min(save.misses.Length,DrawCatalog.TierCount);i++)
                drawMisses=Math.Min(DrawCatalog.Guarantee(0)-1,
                    drawMisses+Math.Min(DrawCatalog.Guarantee(i)-1,Math.Max(0,save.misses[i])));
        }
    }
}
