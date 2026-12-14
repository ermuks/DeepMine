using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace DeepMine
{
    /// <summary>
    /// Economy measurement for the verification runs (Logs/Economy/ECONOMY_SPEC.md §7): one econ.csv row per sample with the
    /// money, the gross income of the last three game minutes, upkeep, spending by kind, purchases, and the time to the next
    /// purchase = the cheapest useful upgrade the mine may buy now (unlocked tier, requirement met) / the income per minute.
    /// Works with any data set (before the economy pass there are no tiers and no upkeep: those columns stay 0).
    /// </summary>
    public sealed partial class AutomationRunner
    {
        public sealed class EconomyProbe
        {
            /// <summary>Crew-side upgrades (the auto runs: nobody plays the miner).</summary>
            public static readonly string[] CrewUseful =
            {
                "crew.power", "crew.mineRate", "crew.backpack", "lift.length", "lift.speed", "crew.range", "crew.moveSpeed", "lift.capacity", "economy.sell"
            };
            /// <summary>Everything a player starting alone would look at in the first quarter hour.</summary>
            public static readonly string[] PlayerUseful =
            {
                "player.range", "player.backpack", "player.mineRate", "player.moveSpeed", "player.maxStamina", "player.staminaRegen", "player.power",
                "player.autoReturn", "player.recall", "crew.recruit", "economy.sell", "crew.backpack", "crew.range", "crew.mineRate", "crew.moveSpeed", "crew.power", "lift.unlock", "build.outpost"
            };
            public const string Header = "minute,money_cents,earned_cents,income_per_min_cents,upkeep_per_min_cents,wages_per_min_cents,lift_upkeep_per_min_cents,outpost_upkeep_per_min_cents,arrears_cents,waived_cents,net_per_min_cents,crew,depth_m,zone,market_permille,sell_permille,cheapest_id,cheapest_cost_cents,ttn_upgrade_min,hire_cost_cents,ttn_hire_min,available,locked,spent_upgrades_cents,spent_hires_cents,spent_construction_cents,spent_upkeep_cents,purchases_upgrades,purchases_hires,gear_per_earner_cents,next_id,next_cost_cents,ttn_next_min,account_cents";
            private readonly GameWorld w;
            private readonly string[] useful;
            private readonly double[] times = new double[64];
            private readonly double[] earned = new double[64];
            private int count;
            private readonly int upgrades0;
            private readonly int hires0;
            private readonly BigInteger[] spent0 = new BigInteger[(int)SpendKind.Count];
            public readonly StringBuilder Csv = new StringBuilder(Header + "\n");
            public string LastCheapest;
            public double LastTtn;

            public EconomyProbe(GameWorld world, bool player)
            {
                w = world;
                useful = player ? PlayerUseful : CrewUseful;
                upgrades0 = w.Upgrades.Purchases;
                hires0 = w.Recruitment.HiredCount;
                for (int i = 0; i < spent0.Length; i++)
                {
                    spent0[i] = w.Wallet.SpentBy[i];
                }
                // Balance runs: the progression log starts with the first probe of the run (targets.md 8.4).
                ProgressLog.Ensure(w);
            }

            /// <summary>Gross income per game minute over the last three minutes (or since the start when shorter, at least 30 s).</summary>
            private double Income(double now)
            {
                double e = (double)w.Wallet.LifetimeEarnedCents;
                if (count == times.Length)
                {
                    Array.Copy(times, 1, times, 0, count - 1);
                    Array.Copy(earned, 1, earned, 0, count - 1);
                    count--;
                }
                times[count] = now;
                earned[count] = e;
                count++;
                int k = 0;
                while (k < count - 1 && now - times[k + 1] >= 180.0)
                {
                    k++;
                }
                double span = now - times[k];
                if (span < 30.0)
                { return 0.0; }
                return (e - earned[k]) / span * 60.0;
            }

            public void Sample(double minute)
            {
                CultureInfo inv = CultureInfo.InvariantCulture;
                double now = w.Clock.SimTime;
                if (ProgressLog.Active != null)
                {
                    ProgressLog.Active.Tick();
                }
                double income = Income(now);
                w.SyncEconomy();
                w.Upkeep.Measure();
                long cheapest = -1;
                string cheapestId = "-";
                int available = 0;
                int locked = 0;
                for (int i = 0; i < useful.Length; i++)
                {
                    UpgradeDef d = w.Defs.GetUpgrade(useful[i]);
                    if (d == null || w.Upgrades.IsMaxed(d) || !w.Upgrades.RequirementMet(d))
                    { continue; }
                    // Closed by depth or because the level would change nothing yet (crew.power: hardness efficiency).
                    if (!w.Upgrades.ForSale(d))
                    {
                        locked++;
                        continue;
                    }
                    available++;
                    long c = w.Upgrades.NextCost(d);
                    if (c > 0 && (cheapest < 0 || c < cheapest))
                    {
                        cheapest = c;
                        cheapestId = d.id;
                    }
                }
                // The price of the resume a hire would take now (its level counts once the level weight is on).
                long hire = w.Upgrades.Level("crew.recruit") > 0 ? (w.Recruitment.Pending.Count > 0 ? w.HireCostOf(w.Recruitment.Pending[0]) : w.CurrentHireCost) : -1;
                double ttn = cheapest > 0 && income > 0.0 ? cheapest / income : -1.0;
                double ttnHire = hire > 0 && income > 0.0 ? hire / income : -1.0;
                // The next purchase that matters: the cheapest open level of the list (the scripted buyers buy those in order).
                string nextId = cheapestId;
                long nextCost = cheapest;
                double ttnNext = nextCost > 0 && income > 0.0 ? nextCost / income : -1.0;
                LastCheapest = nextId;
                LastTtn = ttnNext;
                long upkeep = w.Upkeep.TotalPerMin;
                Csv.Append(minute.ToString("0.00", inv)).Append(',').Append(w.Wallet.BalanceCents).Append(',').Append(w.Wallet.LifetimeEarnedCents).Append(',')
                    .Append(income.ToString("0", inv)).Append(',').Append(upkeep).Append(',').Append(w.Upkeep.WagesPerMin).Append(',').Append(w.Upkeep.LiftsPerMin).Append(',')
                    .Append(w.Upkeep.OutpostsPerMin).Append(',').Append(w.Wallet.ArrearsCents).Append(',').Append(w.Wallet.UpkeepWaivedCents).Append(',')
                    .Append((income - upkeep).ToString("0", inv)).Append(',').Append(w.Crew.Count).Append(',').Append(w.ReachedDepthMeters.ToString("0.00", inv)).Append(',')
                    .Append(w.Upgrades.CurrentZone).Append(',').Append(w.Upgrades.MarketPermille).Append(',').Append(w.SellMultiplierPermille).Append(',')
                    .Append(cheapestId).Append(',').Append(cheapest).Append(',').Append(ttn.ToString("0.000", inv)).Append(',').Append(hire).Append(',')
                    .Append(ttnHire.ToString("0.000", inv)).Append(',').Append(available).Append(',').Append(locked).Append(',')
                    .Append(w.Wallet.SpentBy[(int)SpendKind.Upgrade] - spent0[(int)SpendKind.Upgrade]).Append(',')
                    .Append(w.Wallet.SpentBy[(int)SpendKind.Hire] - spent0[(int)SpendKind.Hire]).Append(',')
                    .Append(w.Wallet.SpentBy[(int)SpendKind.Construction] - spent0[(int)SpendKind.Construction]).Append(',')
                    .Append(w.Wallet.SpentBy[(int)SpendKind.Upkeep] - spent0[(int)SpendKind.Upkeep]).Append(',')
                    .Append(w.Upgrades.Purchases - upgrades0).Append(',').Append(w.Recruitment.HiredCount - hires0).Append(',').Append(w.Upgrades.GearCentsPerEarner).Append(',')
                    .Append(nextId).Append(',').Append(nextCost).Append(',').Append(ttnNext.ToString("0.000", inv)).Append(',').Append(0).Append('\n');
            }
        }

        /// <summary>
        /// First-run shopper (-dmRunShop): like a player who opens the upgrade sheet whenever money comes in and buys the
        /// cheapest affordable useful thing (own kit, hiring unlock, crew kit, a hire up to -dmRunWorkers). Returns what was bought.
        /// </summary>
        private static string ShopCheapest(GameWorld w, int targetWorkers)
        {
            if (ProgressLog.Active != null)
            {
                ProgressLog.Active.Tick();
            }
            if (GameBootstrap.Arg("-dmStrategy") == "normal")
            {
                // targets.md 4.1: the crew limit grows with the recruit stage, so later stages still get hired.
                targetWorkers += 2 * (w.Recruitment.UnlockedStage - 1);
            }
            string bestId = null;
            long best = -1;
            for (int i = 0; i < EconomyProbe.PlayerUseful.Length; i++)
            {
                UpgradeDef d = w.Defs.GetUpgrade(EconomyProbe.PlayerUseful[i]);
                if (d == null || !w.Upgrades.CanBuy(d))
                { continue; }
                if (d.category == "Crew" && d.id != "crew.recruit" && w.Crew.Count == 0)
                { continue; }
                if ((d.id == "lift.unlock" || d.id == "build.outpost") && w.Crew.Count < 3)
                { continue; }
                long c = w.Upgrades.NextCost(d);
                if (best < 0 || c < best)
                {
                    best = c;
                    bestId = d.id;
                }
            }
            long hire = w.Upgrades.Level("crew.recruit") > 0 && w.Crew.Count < targetWorkers && w.Recruitment.Pending.Count > 0 ? w.HireCostOf(w.Recruitment.Pending[0]) : -1;
            if (hire > 0 && w.Wallet.CanAfford(hire) && (best < 0 || hire <= best))
            {
                if (w.Hire(w.Recruitment.Pending[0]) != null)
                { return "hire (crew " + w.Crew.Count + ")"; }
            }
            if (bestId != null && w.Upgrades.TryBuy(bestId))
            {
                w.ApplyAllStats();
                return bestId + " " + w.Upgrades.Level(bestId);
            }
            return null;
        }
    }
}
