using System;
using System.Globalization;
using System.Numerics;

namespace DeepMine
{
    [Serializable]
    public sealed class OreMarketSave
    {
        public long[] cells;
        public string[] premiums;
        public int[] history;
        public int samples;
        public long ticker, randomState, trades;
        public double elapsed;
    }

    // Rates use basis points of a material's reference price. Keep tradeable
    // stock in cells, so neither partial deliveries nor UI rounding lose ore.
    public sealed class OreMarket
    {
        public const int Par = 10000, Floor = 5000, Ceiling = 50000, HistorySize = 24;
        public const double Interval = 10;
        private readonly MaterialDatabase materials;
        private readonly DeterministicRandom random;
        private readonly ulong seed;
        private readonly long[] cells;
        private readonly BigInteger[] premiums;
        private readonly int[] history;
        private int head;
        private double elapsed;
        public int Revision { get; private set; }
        public long TickIndex { get; private set; }
        public int Samples { get; private set; }
        public double SecondsLeft => Interval - elapsed;
        public long Trades { get; private set; }

        public OreMarket(MaterialDatabase database, ulong worldSeed)
        {
            materials = database;
            seed = worldSeed ^ 0x9A08E22BDEA5B10FUL;
            random = new DeterministicRandom(seed);
            cells = new long[database.Count];
            premiums = new BigInteger[cells.Length];
            history = new int[cells.Length * HistorySize];
            Restore(null);
        }

        private bool Listed(int id) => id > 0 && id < cells.Length && materials.Get((byte)id)?.SellCents > 0;
        public long Count(byte id) => id < cells.Length ? cells[id] : 0;
        public long Grams(byte id = 0)
        {
            if (id != 0) return Listed(id) ? cells[id] * materials.Get(id).MassGrams : 0;
            long grams = 0;
            for (int i = 1; i < cells.Length; ++i)
                if (cells[i] > 0) grams += Grams((byte)i);
            return grams;
        }

        public BigInteger Premium(byte id = 0)
        {
            if (id != 0) return Listed(id) ? premiums[id] : BigInteger.Zero;
            BigInteger amount = 0;
            for (int i = 1; i < cells.Length; ++i) amount += premiums[i];
            return amount;
        }

        public int Rate(byte id, int ago = 0)
        {
            if (id >= cells.Length) return Par;
            ago = Math.Max(0, Math.Min(Samples - 1, ago));
            return history[((head + HistorySize - ago) % HistorySize) * cells.Length + id];
        }

        // Called once per active rendered frame, independent of simulation speed.
        public void Advance(double seconds)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds)) return;
            elapsed += seconds;
            while (elapsed >= Interval)
            {
                elapsed -= Interval;
                int next = (head + 1) % HistorySize;
                for (int m = 1; m < cells.Length; ++m)
                {
                    if (!Listed(m)) continue;
                    byte id = (byte)m;
                    int price = Rate(id);
                    int updated;
                    // A ceiling break is the only exception to the normal move.
                    // Two consecutive ceiling quotes always break on the next tick.
                    if (price == Ceiling && (Rate(id, 1) == Ceiling || random.Chance(.20)))
                        updated = random.Range(Par, 2 * Par + 1);
                    else
                    {
                        int move = random.Range(-2000, 2501);
                        // At the lower end, push negative moves a little further
                        // into their range without exceeding a 20% fall.
                        if (move < 0)
                            move -= (Ceiling - price) * (2000 + move) / ((Ceiling - Floor) * 10);
                        updated = (price * (Par + move) + Par / 2) / Par;
                        int minimum = Math.Max(Floor, (price * 4 + 4) / 5);
                        int maximum = Math.Min(Ceiling, price * 5 / 4);
                        updated = Math.Max(minimum, Math.Min(maximum, updated));
                    }
                    history[next * cells.Length + m] = updated;
                }
                head = next;
                Samples = Math.Min(HistorySize, Samples + 1);
                ++TickIndex;
                ++Revision;
            }
        }

        internal void Deposit(SaleReceipt cargo)
        {
            if (cargo.CellsSold <= 0) return;
            foreach (var line in cargo.Lines)
                if (Listed(line.Key)) cells[line.Key] = checked(cells[line.Key] + line.Value);
            ++Revision;
        }

        // The tonnage award is earned by the crew on arrival. Attach it to
        // their actual shipment, and release it only with that material.
        internal void AddPremium(SaleReceipt cargo, BigInteger award)
        {
            long remaining = 0;
            foreach (var line in cargo.Lines)
                if (Listed(line.Key)) remaining += line.Value * materials.Get(line.Key).MassGrams;
            foreach (var line in cargo.Lines)
            {
                if (!Listed(line.Key)) continue;
                long grams = line.Value * materials.Get(line.Key).MassGrams;
                var share = award * grams / remaining;
                premiums[line.Key] += share;
                award -= share;
                remaining -= grams;
            }
        }

        // One final cent rounding per material. Quote and checkout use the
        // exact same formula; a displayed per-kg price is never multiplied back.
        private BigInteger Value(byte id, long quantity, long divisor, decimal multiplier)
        {
            BigInteger basis = (BigInteger)quantity * materials.Get(id).SellCents *
                (long)(multiplier * 10000m) * Rate(id);
            long denominator = 10000000L * Par * divisor;
            return BigInteger.Max(BigInteger.One, (basis + denominator / 2) / denominator);
        }

        internal BigInteger PerKg(byte id, decimal multiplier, long scale) => Listed(id)
            ? Value(id, 1000L * scale, materials.Get(id).MassGrams, multiplier) : 0;

        public BigInteger Estimate(Backpack bag, decimal multiplier)
        {
            BigInteger total = 0;
            for (int id = 1; id < bag.Counts.Length; ++id)
                if (bag.Counts[id] > 0 && Listed(id))
                    total += Value((byte)id, bag.Counts[id], 1, multiplier);
            return total;
        }

        public BigInteger Quote(byte id, decimal multiplier)
        {
            if (id == 0)
            {
                BigInteger total = 0;
                for (int m = 1; m < cells.Length; ++m)
                    if (cells[m] > 0) total += Quote((byte)m, multiplier);
                return total;
            }
            return Count(id) > 0 ? Value(id, cells[id], 1, multiplier) + premiums[id] : 0;
        }

        // Eligibility uses the market rate, never the rounded display price,
        // the delivery premium or a player's permanent sale upgrades.
        private bool InParBasket(byte id) => Count(id) > 0 && Rate(id) >= Par;

        public int KindsAtPar()
        {
            int count = 0;
            for (int i = 1; i < cells.Length; ++i)
                if (InParBasket((byte)i)) ++count;
            return count;
        }

        public long GramsAtPar()
        {
            long grams = 0;
            for (int i = 1; i < cells.Length; ++i)
                if (InParBasket((byte)i)) grams += Grams((byte)i);
            return grams;
        }

        internal BigInteger QuoteAtPar(decimal multiplier)
        {
            BigInteger total = 0;
            for (int i = 1; i < cells.Length; ++i)
                if (InParBasket((byte)i)) total += Quote((byte)i, multiplier);
            return total;
        }

        internal SaleReceipt Checkout(byte id, decimal multiplier, bool onlyAtPar = false)
        {
            var receipt = new SaleReceipt();
            for (int m = 1; m < cells.Length; ++m)
            {
                if (cells[m] <= 0 || (id != 0 && id != m)) continue;
                if (onlyAtPar && !InParBasket((byte)m)) continue;
                receipt.TotalCents += Quote((byte)m, multiplier);
                receipt.GramsSold += Grams((byte)m);
                receipt.CellsSold += cells[m];
                receipt.Lines.Add(new System.Collections.Generic.KeyValuePair<byte,long>((byte)m, cells[m]));
                cells[m] = 0;
                premiums[m] = 0;
            }
            if (receipt.CellsSold > 0) { ++Trades; ++Revision; }
            return receipt;
        }

        internal OreMarketSave Capture()
        {
            var state = new OreMarketSave {
                cells = (long[])cells.Clone(), premiums = new string[cells.Length],
                history = new int[cells.Length * Samples], samples = Samples,
                ticker = TickIndex, randomState = unchecked((long)random.State), elapsed = elapsed, trades = Trades
            };
            for (int i = 1; i < cells.Length; ++i)
            {
                if (premiums[i] > 0) state.premiums[i] = premiums[i].ToString(CultureInfo.InvariantCulture);
                for (int ago = 0; ago < Samples; ++ago)
                    state.history[ago * cells.Length + i] = Rate((byte)i, ago);
            }
            return state;
        }

        internal void Restore(OreMarketSave state)
        {
            head = 0;
            int width = state?.cells?.Length ?? 0;
            bool valid = width > 0 && state.samples >= 1 && state.samples <= HistorySize &&
                state.history?.Length == (long)width * state.samples;
            Samples = valid ? state.samples : 1;
            TickIndex = valid ? Math.Max(0, state.ticker) : 0;
            Trades = state != null ? Math.Max(0, state.trades) : 0;
            elapsed = valid && state.elapsed >= 0 && state.elapsed < Interval ? state.elapsed : 0;
            random.State = valid ? unchecked((ulong)state.randomState) : new DeterministicRandom(seed).State;
            for (int i = 0; i < cells.Length; ++i)
            {
                cells[i] = i < width && Listed(i) ? Math.Max(0, state.cells[i]) : 0;
                premiums[i] = 0;
                if (cells[i] > 0 && state.premiums != null && i < state.premiums.Length &&
                    BigInteger.TryParse(state.premiums[i], NumberStyles.None, CultureInfo.InvariantCulture, out var p))
                    premiums[i] = p;
                for (int ago = 0; ago < Samples; ++ago)
                {
                    int price = valid && i < width ? state.history[ago * width + i] : Par;
                    history[((HistorySize - ago) % HistorySize) * cells.Length + i] =
                        price >= Floor && price <= Ceiling ? price : Par;
                }
            }
            ++Revision;
        }
    }
}
