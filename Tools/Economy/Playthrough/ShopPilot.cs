using System;
using System.Numerics;

namespace DeepMine
{
    /// <summary>One repeatable buying strategy using only the same offers available in the hub.</summary>
    public sealed class ShopPilot
    {
        private readonly GameWorld w;
        public int Purchases { get; private set; }
        public int Hires { get; private set; }

        public ShopPilot(GameWorld world) { w = world; }

        // Larger weights make the shopper choose a benefit earlier when costs are similar.
        // All costs are fetched anew, including equipment, hire cost growth and sale caps.
        private static readonly (string id, double weight)[] Goals =
        {
            ("crew.recruit", 4.0), ("crew.slots", 1.3), ("economy.sell", 2.5),
            ("player.haggle", 1.6), ("crew.range", 2.2),
            ("crew.backpack", 1.9), ("crew.power", 1.6),
            ("crew.moveSpeed", 1.6), ("crew.carry", 1.0), ("crew.talent", 1.2)
        };

        private static readonly PlayerPage[] Pages = { PlayerPage.Pickaxe, PlayerPage.Boots, PlayerPage.Backpack };
        private static readonly StaffStat[] StaffGoals =
            { StaffStat.Mining, StaffStat.Capacity, StaffStat.Walk, StaffStat.Climb, StaffStat.Stamina };

        private static double Weight(PlayerSkill skill) => skill switch
        {
            PlayerSkill.Range => 3.0, PlayerSkill.Capacity => 2.5, PlayerSkill.Stamina => 2.0,
            PlayerSkill.Dynamite => 3.0, PlayerSkill.MiningSpeed => 1.6, _ => 1.25
        };

        private bool Buy(string id)
        {
            if (!w.Upgrades.TryBuy(id)) return false;
            Purchases++;
            return true;
        }

        // Take the best currently affordable applicant using the stats on the resume.
        private Resume BestHire(BigInteger budget)
        {
            if (w.WorkerRoom(null) <= 0) return null;
            Resume best = null;
            double score = double.NegativeInfinity;
            foreach (var r in w.Recruitment.Pending)
            {
                if (w.HireCostOf(r) > budget) continue;
                double value = r.maxStamina * Math.Sqrt(r.moveKmh * r.mineRate);
                if (value <= score) continue;
                best = r;
                score = value;
            }
            return best;
        }

        public void BuySpeed()
        {
            if (w.StagePhase != StagePhase.Hub) throw new InvalidOperationException("Speed outside hub");
            while (Buy("economy.speed")) { }
        }

        // Sample the same visible choices in both the console and Unity replay.
        // Lamp and wedge now follow the training nodes bought below.
        public void Shop()
        {
            if (w.StagePhase != StagePhase.Hub) throw new InvalidOperationException("Shop outside hub");
            // Depth opens each post. The full balance can be invested in workers and gear.
            while (true)
            {
                if (Buy("economy.speed")) continue;
                BigInteger budget = w.Wallet.BalanceCents;
                if (budget <= 0) break;
                // No direct purchases of legacy player levels. The notebook's open rows
                // and the quote on each employee's own card are the available offers.
                Resume hire = BestHire(budget);
                double priority = hire == null ? double.PositiveInfinity : w.HireCostOf(hire) / 2.0;
                string selected = null;
                foreach (var goal in Goals)
                {
                    UpgradeDef d = w.Defs.GetUpgrade(goal.id);
                    if (d == null || !w.Upgrades.ForSale(d)) continue;
                    long cost = w.Upgrades.NextCost(d);
                    if (cost < 0 || cost > budget) continue;
                    double rank = cost / goal.weight;
                    if (rank >= priority) continue;
                    priority = rank;
                    selected = goal.id;
                }
                PlayerNode next = null;
                foreach (var page in Pages)
                foreach (var node in PlayerTraining.Nodes(page))
                {
                    if (!w.TrainingOpen(node)) continue;
                    long price = w.TrainingCost(node);
                    double rank = price / Weight(node.Skill);
                    if (price < 0 || price > budget || rank >= priority) continue;
                    priority = rank;
                    next = node;
                }
                WorkerAgent worker = null;
                StaffStat stat = default;
                long quote = 0;
                foreach (var a in w.Crew.Workers)
                foreach (var goal in StaffGoals)
                {
                    long price = w.StaffPrice(a, goal);
                    double rank = price / (goal == StaffStat.Mining ? .6 : .35);
                    if (price < 0 || price > budget || rank >= priority) continue;
                    priority = rank;
                    worker = a;
                    stat = goal;
                    quote = price;
                }
                if (worker != null)
                {
                    if (!w.TrainStaff(worker, stat, quote)) throw new InvalidOperationException("Training rejected: " + stat);
                    Purchases++;
                    continue;
                }
                if (next != null)
                {
                    if (!w.BuyTraining(next)) throw new InvalidOperationException("Notebook purchase rejected: " + next.Skill);
                    Purchases++;
                    continue;
                }
                if (selected != null)
                {
                    if (!Buy(selected)) throw new InvalidOperationException("Purchase rejected: " + selected);
                    continue;
                }
                if (hire == null) break;
                if (w.Hire(hire) == null) throw new InvalidOperationException("Hire rejected: " + w.LastHireRefusal);
                Hires++;
            }
        }
    }
}
