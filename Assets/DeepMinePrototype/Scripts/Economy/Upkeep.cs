using System;
using System.Numerics;

namespace DeepMine
{
    /// <summary>
    /// Running costs of the mine (Balance.json "economy", Logs/Economy/ECONOMY_SPEC.md §3): wages per worker (a base plus a
    /// share of the crew gear's per-earner price: better equipped miners cost more), lift operation per 100 m of lift and
    /// upkeep per sale point, both counted in wages. Billed every upkeepEverySeconds of game time. The floor: the wallet never
    /// goes below zero; a bill it cannot pay is owed (at most arrearsCapMinutes of upkeep, the rest waived) and paid first from
    /// the next sales, while the crew works on. So a broke mine earns its way out instead of sinking into debt.
    /// </summary>
    public sealed class UpkeepService
    {
        private readonly GameWorld w;
        private double nextBillAt = -1.0;
        private double lastBillAt = -1.0;
        /// <summary>Per game minute, from the last bill (cents).</summary>
        public long WagesPerMin;
        public long LiftsPerMin;
        public long OutpostsPerMin;
        public long WagePerWorker;
        public int Workers;
        public double LiftMeters;
        public int Outposts;
        /// <summary>Upkeep billed this session (paid now or owed).</summary>
        public BigInteger BilledCents;
        public int Bills;
        public int ShortBills;

        public UpkeepService(GameWorld world)
        {
            w = world;
        }

        public long TotalPerMin
        {
            get { return WagesPerMin + LiftsPerMin + OutpostsPerMin; }
        }

        public bool Enabled
        {
            get
            {
                EconomyBalance e = w.Defs.Balance.economy;
                return e != null && (e.wageBaseCents > 0 || e.wageGearPermille > 0);
            }
        }

        /// <summary>The per-minute rates for the mine as it is now (also used by the tooltip between bills).</summary>
        public void Measure()
        {
            EconomyBalance e = w.Defs.Balance.economy;
            if (e == null || !Enabled)
            {
                WagesPerMin = 0;
                LiftsPerMin = 0;
                OutpostsPerMin = 0;
                WagePerWorker = 0;
                return;
            }
            double wage = e.wageBaseCents + (double)w.Upgrades.GearCentsPerEarner * e.wageGearPermille / 1000.0;
            Workers = w.Crew.ActiveCount;
            double meters = 0.0;
            LiftMeters = meters;
            int outposts = 0;
            for (int i = 0; i < w.Facilities.All.Count; i++)
            {
                if (w.Facilities.All[i].kind == FacilityKind.Outpost)
                {
                    outposts++;
                }
            }
            Outposts = outposts;
            WagePerWorker = Clamp(wage);
            WagesPerMin = Clamp(wage * Workers);
            LiftsPerMin = Clamp(wage * e.liftWagesPer100m * meters / 100.0);
            OutpostsPerMin = Clamp(wage * e.outpostWages * outposts);
        }

        private static long Clamp(double v)
        {
            if (v <= 0.0)
            { return 0; }
            return v >= 4e18 ? 4000000000000000000L : (long)Math.Round(v);
        }

        public void Tick(double now)
        {
            if (!Enabled)
            { return; }
            EconomyBalance e = w.Defs.Balance.economy;
            double every = Math.Max(1.0, e.upkeepEverySeconds);
            if (nextBillAt < 0.0)
            {
                nextBillAt = now + every;
                lastBillAt = now;
                return;
            }
            if (now < nextBillAt)
            { return; }
            double span = Math.Min(now - lastBillAt, every * 6.0);
            lastBillAt = now;
            nextBillAt = now + every;
            Measure();
            long bill = Clamp(TotalPerMin * span / 60.0);
            if (bill <= 0)
            { return; }
            BigInteger cap = new BigInteger(Clamp(TotalPerMin * Math.Max(0.0, e.arrearsCapMinutes)));
            BigInteger paid = w.Wallet.PayUpkeep(bill, cap);
            BilledCents += bill;
            Bills++;
            if (paid < bill)
            {
                ShortBills++;
            }
        }

        /// <summary>The automation keeps this much in the wallet for the next bills.</summary>
        public long ReserveCents
        {
            get
            {
                EconomyBalance e = w.Defs.Balance.economy;
                if (e == null || !Enabled)
                { return 0; }
                return Clamp(TotalPerMin * Math.Max(0f, e.upkeepReserveMinutes));
            }
        }

        public void Reset()
        {
            nextBillAt = -1.0;
            lastBillAt = -1.0;
        }
    }
}
