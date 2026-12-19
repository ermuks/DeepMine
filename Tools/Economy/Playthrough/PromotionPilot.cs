using System;

namespace DeepMine
{
    // Optional office behaviour for --novice --promotions. The old hiring
    // policy remains available for comparisons with the historical ledger.
    internal sealed partial class NovicePilot
    {
        internal bool UseDepot;
        // Same roster, purchases and decisions as the manual control. Opt in
        // only for a run explicitly measuring the mixed food shortcut.
        private static readonly bool MixMeals = Environment.GetEnvironmentVariable("DEEP_MINE_MIX_MEALS")=="1";

        void VisitDepot()
        {
            int tier=0;
            while (w.DrawUnlocked(tier+1)) tier++;
            // Try the new crate and occasionally revisit a cheaper one.
            // Before the first hire, save up for the introductory ten-pack.
            bool starter=w.DrawHires==0;
            if(starter || shift%4==0) tier=0;
            var budget=starter ? w.Wallet.BalanceCents : w.Wallet.BalanceCents/3;
            int count=starter || w.DrawCost(tier,10)<=budget ? 10 : 1;
            long price=w.DrawCost(tier,count);
            if(price>budget) return;
            if(!w.TryDraw(tier,count,price,out var cards))
                throw new InvalidOperationException("Depot rejected an affordable draw");
            Note("draw",tier.ToString(),0,count,price);
            scenes++;
            buttons+=2;
            foreach(var card in cards)
            {
                if(!card.IsWorker) continue;
                recent=w.Crew.Workers.IndexOf(card.Worker);
                Hires++;
                Note("join",tier.ToString(),card.Worker.Id,card.Stars);
            }
            int[] parts=new int[SupplyCatalog.Count];
            int materials=0;
            for(int id=SupplyCatalog.FoodCount;id<SupplyCatalog.Count;id++)
            {
                if(!w.CanBatchSupply(id) || w.SupplyCount(id)==0) continue;
                parts[id]=w.SupplyCount(id);
                materials++;
            }
            if(materials>=2 && Environment.GetEnvironmentVariable("DEEP_MINE_BATCH_PARTS")=="1")
            {
                if(!w.TryProcessSupplies(parts)) throw new InvalidOperationException("Material preview changed");
                Note("process","common",0,materials);
                buttons+=2; // preview and confirm, rare materials still handled separately
            }
            for(int id=SupplyCatalog.FoodCount;id<SupplyCatalog.Count;id++)
            {
                int quantity=w.SupplyCount(id);
                if(quantity==0) continue;
                if(!w.UseSupply(id,quantity)) throw new InvalidOperationException("Processing failed");
                buttons+=2;
            }
        }

        void ReviewCrew()
        {
            int count=w.Crew.Count;
            if(count==0) return;
            // Revisit a favourite and one rotating colleague. Never promote
            // the same worker twice in one visit. Keep the usual book and
            // individual training expenses, plus an occasional gear purchase.
            var favourite=w.Crew.Workers[0];
            if(shift%3==0)
            {
                var owner=w.Crew.Workers[(shift/3-1)%count];
                var gear=(StaffGear)(1+(shift/3-1)%3);
                if(w.CanMakeGear(owner,gear))
                {
                    long price=w.GearPrice(owner,gear);
                    if(!w.MakeGear(owner,gear)) throw new InvalidOperationException("Gear purchase failed");
                    Bought("gear",gear.ToString(),price,owner.Id);
                    scenes++;
                }
            }
            TryAdvance(favourite);
            if(count>1) TryAdvance(w.Crew.Workers[1+(shift-1)%(count-1)]);
        }

        void TryAdvance(WorkerAgent a)
        {
            int target=w.PromotionXp(a);
            if(target==0 || (a.Stars==GameWorld.TopStars && a.StarXp>=target)) return;
            scenes++;
            if(MixMeals)
            {
                var plan=w.PlanMeal(a,true);
                int kinds=0;
                for(int id=0;id<SupplyCatalog.FoodCount;id++)
                    if(plan?.Count(id)>0) kinds++;
                if(kinds>1)
                {
                    if(!w.FeedMeal(a,plan)) throw new InvalidOperationException("Meal quote changed");
                    Note("meal","promotion",a.Id,plan.Quantity);
                    for(int id=0;id<SupplyCatalog.FoodCount;id++)
                        if(plan.Count(id)>0) Note("feed",id.ToString(),a.Id,plan.Count(id));
                    buttons+=3; // Preview, switch to promotion, apply once.
                }
            }
            for(int id=0;id<SupplyCatalog.FoodCount && a.StarXp<target;id++)
            {
                int n=w.FeedLimit(a,id);
                if(n==0) continue;
                if(w.PreviewFoodXp(a,id,n)<SupplyCatalog.FoodXp(id)*n) buttons++; // Confirm terminal XP loss.
                if(!w.FeedWorker(a,id,n)) throw new InvalidOperationException("Food quote changed");
                Note("feed",id.ToString(),a.Id,n);
                buttons+=n>1 ? 3 : 2;
            }
            if(a.Stars==GameWorld.TopStars) return;
            long fee=w.PromotionCost(a);
            if(!w.CanPromote(a))
            {
                bool parts=true;
                for(int i=0;i<3;i++) parts&=w.GearStock(i)>=w.PromotionNeed(a,i);
                Note("wait",a.StarXp<target?"xp":!parts?"parts":"cash",a.Id,a.Stars+1,fee);
                return;
            }
            var before=w.Wallet.BalanceCents;
            if(!w.Promote(a,fee) || before-w.Wallet.BalanceCents!=fee)
                throw new InvalidOperationException("Unexpected promotion charge");
            Note("promote","rank",a.Id,a.Stars,fee);
            buttons+=2;
        }
    }
}
