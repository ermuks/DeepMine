using System;
using System.Numerics;

namespace DeepMine
{
    // Freeze all three ranks before a purchase. A recruit in a ten-pack
    // cannot teach a later card or change the price of the batch.
    public readonly struct CrewInduction
    {
        public readonly int Mining, Capacity, Stamina;
        public bool Active => Mining+Capacity+Stamina>0;
        public CrewInduction(int mining,int capacity,int stamina)
        {
            Mining=mining;
            Capacity=capacity;
            Stamina=stamina;
        }
    }

    public sealed partial class GameWorld
    {
        // Each deep post has a standing bulk order for the crew. The premium
        // covers the share above its tonnage at the shift's weighted mean
        // value, capped at half the regular proceeds. Recompute the cumulative
        // entitlement so split deliveries and cart hand-offs cannot stack it.
        public int BulkTargetTonnes => RushTier==3 ? 50 : RushTier==2 ? 25 : RushTier==1 ? 10 : 0;
        public long BulkSoldGrams { get; private set; }
        private BigInteger bulkRevenue;
        public BigInteger BulkPremium => PremiumFor(BulkSoldGrams,bulkRevenue);

        private BigInteger PremiumFor(long grams,BigInteger revenue)
        {
            long target=BulkTargetTonnes*1000000L*WorkshopScale;
            if(target<=0 || grams<=target || revenue<=0) return 0;
            return BigInteger.Min(revenue/2,revenue*(grams-target)/grams);
        }

        private void CreditBulkSale(SaleReceipt receipt)
        {
            if(BulkTargetTonnes==0 || receipt.GramsSold<=0) return;
            var paid=BulkPremium;
            BulkSoldGrams+=Math.Min(long.MaxValue-BulkSoldGrams,receipt.GramsSold);
            bulkRevenue+=ContinuousMining ? receipt.DeliveredValueCents : receipt.TotalCents;
            BigInteger extra=BulkPremium-paid;
            if(extra<=0) return;
            if(ContinuousMining)
            {
                Market.AddPremium(receipt,extra);
                RecordShiftPremium(extra);
                return;
            }
            Wallet.Earn(extra);
            receipt.TotalCents+=extra;
        }

        // Training is inherited separately by discipline. A strong pack
        // specialist cannot pass on an untrained mining skill. Only ordinary
        // ranks carry across, never gear, marks, personality or deliveries.
        public CrewInduction DrawInduction(int tier)
        {
            if(!StageRules || (uint)tier>=DrawCatalog.TierCount || StageNumber<6) return default;
            int depthLimit=Math.Min(4,(StageNumber-3)/2);
            int baseRank=Math.Max(0,tier-4);
            int mining=0,capacity=0,stamina=0;
            foreach(var mentor in Crew.Workers)
            {
                if(mentor.Dismissing || mentor.Dismissed) continue;
                mining=Math.Max(mining,StaffLevel(mentor,StaffStat.Mining));
                capacity=Math.Max(capacity,StaffLevel(mentor,StaffStat.Capacity));
                stamina=Math.Max(stamina,StaffLevel(mentor,StaffStat.Stamina));
            }
            int Entry(int best) => Math.Min(depthLimit,Math.Max(baseRank,best*2/5));
            return new CrewInduction(Entry(mining),Entry(capacity),Entry(stamina));
        }

        private void GiveInduction(WorkerAgent a,CrewInduction course)
        {
            if(!course.Active) return;
            a.Training=new int[TrainingBaseCents.Length];
            a.Training[(int)StaffStat.Mining]=course.Mining;
            a.Training[(int)StaffStat.Capacity]=course.Capacity;
            a.Training[(int)StaffStat.Stamina]=course.Stamina;
            RefreshAndRefill(a);
        }

        // Keep the original hiring curve for an expanding company, then
        // moderate supply prices. A retirement never resets lifetime hires.
        private long SupplyContract(int hires)
        {
            if(hires<=20) return Recruitment.HireCost(hires);
            int newer=hires-20;
            double cost=Recruitment.HireCost(20)*Math.Pow(1.35,Math.Min(4,newer))*
                Math.Pow(1.16,Math.Max(0,newer-4));
            return cost>=long.MaxValue/2 ? long.MaxValue/2 : (long)Math.Round(cost);
        }
    }
}
