using System;

namespace DeepMine
{
    public static class DrawCatalog
    {
        public const int TierCount=8;
        public const int FirstGuarantee=10;
        private static readonly string[,] Titles={
            {"하급","Basic","下級"}, {"중급","Standard","中級"}, {"고급","Premium","上級"},
            {"스페셜","Special","スペシャル"}, {"에픽","Epic","エピック"},
            {"레전더리","Legendary","レジェンド"}, {"신화","Mythic","神話"},
            {"심연의 왕관","Abyssal Crown","深淵の王冠"}
        };
        private static readonly int[] Opens={1,2,3,4,5,7,9,14};
        private static readonly int[] Limits={30,26,23,21,18,16,14,12};
        private static readonly int[] PriceFactors={100,128,157,192,225,260,295,330};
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
        public static string Name(int tier,string language) => Titles[tier,language=="ko"?0:language=="ja"?2:1];
        public static int Stage(int tier) => Opens[tier];
        public static int WorkerPercent(int tier) => 3+tier;
        public static int Guarantee(int tier) => Limits[tier];
        public static int Talent(int tier) => tier;
        public static int FoodPercent(int tier) => 65-5*tier;
        public static int Quantity(int tier,int item) => SupplyCatalog.IsFood(item) ? (tier>=5 ? 2:1) : MaterialPacks[tier];
        internal static int PriceFactor(int tier) => PriceFactors[tier];

        // Conditional on the category. Rotate the balance towards the rarer
        // materials and full meals in the upper tiers. Each row totals 700.
        public static int Weight(int tier,int item)
        {
            int i=item%SupplyCatalog.FoodCount;
            return Distribution[i]*(7-tier)+Distribution[11-i]*tier;
        }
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
        private readonly int[] drawMisses=new int[DrawCatalog.TierCount];
        private bool payingDraw;
        public long DrawCount { get; private set; }
        public int DrawHires { get; private set; }
        public bool DrawUnlocked(int tier) => StageRules && (uint)tier<DrawCatalog.TierCount &&
            StageNumber>=DrawCatalog.Stage(tier);

        // Contracts scale with lifetime hires so discarding a worker cannot
        // discount the next crate. A displayed ten-pack is one fixed quote.
        public long DrawCost(int tier,int count)
        {
            if ((uint)tier>=DrawCatalog.TierCount || (count!=1 && count!=10)) return -1;
            long baseFee=HireAfterSeal(SupplyContract());
            long unit=(long)Math.Min(long.MaxValue/10,Math.Round(
                (decimal)baseFee*DrawCatalog.PriceFactor(tier)/2500m,MidpointRounding.AwayFromZero));
            return Math.Max(1,unit)*count;
        }

        // Old office size upgrades retain a use on every tier. An additional
        // slot removes one basic draw or a proportional number on rarer tiers.
        internal int DrawLimit(int tier,int slots)
        {
            // The seal must still help when all nine reductions have been
            // purchased. The old resume board's ten-paper limit is unrelated.
            int reduction=Math.Min(9,Math.Max(0,slots-1))+(HasRelic(RelicCatalog.Seal) ? 1 : 0);
            int limit=DrawCatalog.Guarantee(tier);
            return limit-(int)Math.Ceiling(limit*reduction/30.0);
        }
        public int DrawGuarantee(int tier) => DrawLimit(tier,(int)UpgradeOr("crew.slots",1f));

        private int DrawTalent(int tier) => Upgrades.Level("crew.talent")+DrawCatalog.Talent(tier);
        public string DrawStaminaRange(int tier)
        {
            var rd=Defs.Recruitment;
            float delta=(rd.staminaMax-rd.staminaMin)*(rd.talentShiftPerLevel*DrawTalent(tier));
            return Math.Round(rd.staminaMin+delta)+"–"+Math.Round(rd.staminaMax+delta);
        }

        private int ToGuarantee(int tier,int misses,long count,int hires)
        {
            int left=Math.Max(1,DrawGuarantee(tier)-misses);
            if (hires==0) left=Math.Min(left,Math.Max(1,DrawCatalog.FirstGuarantee-(int)Math.Min(count,DrawCatalog.FirstGuarantee)));
            return left;
        }
        public int DrawRemaining(int tier) => ToGuarantee(tier,drawMisses[tier],DrawCount,DrawHires);
        public int DrawWorkerPercent(int tier) => Crew.ActiveCount>=MaxWorkers ? 0 :
            DrawRemaining(tier)==1 ? 100 : DrawCatalog.WorkerPercent(tier);

        public bool CanDraw(int tier,int count)
        {
            if (payingDraw || StagePhase!=StagePhase.Hub || !DrawUnlocked(tier) ||
                (count!=1 && count!=10) || DrawCount>long.MaxValue-count) return false;
            return Wallet.CanAfford(DrawCost(tier,count));
        }

        public bool TryDraw(int tier,int count,long shownCost,out DrawReward[] cards)
        {
            cards=Array.Empty<DrawReward>();
            if (!CanDraw(tier,count) || shownCost!=DrawCost(tier,count)) return false;
            // Roll and validate the whole lot before a single debit. No second
            // RNG effect on mining, and reloading the save cannot reroll it.
            var result=new DrawReward[count];
            int[] incoming=new int[SupplyCatalog.Count];
            int hired=0, misses=drawMisses[tier];
            int room=Math.Max(0,MaxWorkers-Crew.ActiveCount);
            for(int i=0;i<count;i++)
            {
                var reward=result[i]=new DrawReward();
                bool guaranteed=ToGuarantee(tier,misses,DrawCount+i,DrawHires+hired)==1;
                int id=reward.Item=DrawCatalog.Roll(RelicSeed,DrawCount+i,tier,hired<room,guaranteed);
                if (id<0)
                {
                    reward.Guaranteed=guaranteed;
                    reward.RolledRank=DrawCatalog.RollStars(RelicSeed,DrawCount+i,tier);
                    ++hired;
                    misses=0;
                }
                else
                {
                    if(hired<room) ++misses;
                    reward.Quantity=DrawCatalog.Quantity(tier,id);
                    incoming[id]+=reward.Quantity;
                    if(!CanAddSupply(id,incoming[id])) return false;
                }
            }
            if (Recruitment.Serial>int.MaxValue-hired || DrawHires>int.MaxValue-hired) return false;
            CrewInduction induction=hired>0 ? DrawInduction(tier) : default;
            payingDraw=true;
            try
            {
                if (!Wallet.TrySpend(shownCost,SpendKind.Other)) return false;
                DrawCount+=count;
                DrawHires+=hired;
                drawMisses[tier]=misses;
                if (hired>0 && Upgrades.Level("crew.recruit")==0)
                {
                    Upgrades.SetLevel("crew.recruit",1);
                    Recruitment.Unlock(Clock.SimTime);
                }
                foreach(var reward in result)
                {
                    if (reward.Item>=0)
                    {
                        AddSupply(reward.Item,reward.Quantity);
                        continue;
                    }
                    int talent=DrawTalent(tier);
                    Resume r=Recruitment.Generate(++Recruitment.Serial,talent,Clock.SimTime,1);
                    reward.Worker=WelcomeHire(r);
                    reward.Worker.Stars=reward.RolledRank;
                    if(!induction.Active && reward.RolledRank>1)
                    {
                        ApplyWorkerStats(reward.Worker);
                        reward.Worker.Stamina=reward.Worker.MaxStamina;
                    }
                    GiveInduction(reward.Worker,induction);
                }
                cards=result;
                StatsChanged?.Invoke();
                return true;
            }
            finally { payingDraw=false; }
        }

        internal DrawSave CaptureDraws() => new DrawSave
        {
            count=DrawCount, hired=DrawHires, misses=(int[])drawMisses.Clone()
        };

        internal void RestoreDraws(DrawSave save)
        {
            DrawCount=Math.Max(0,save?.count ?? 0);
            DrawHires=Math.Max(0,(int)Math.Min(DrawCount,save?.hired ?? 0));
            for (int i=0;i<drawMisses.Length;i++)
                drawMisses[i]=save?.misses!=null && i<save.misses.Length ?
                    Math.Min(DrawCatalog.Guarantee(i)-1,Math.Max(0,save.misses[i])) : 0;
        }
    }
}
