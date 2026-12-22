using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace DeepMine
{
    // Capped price calculations share an upper limit. Wallet totals stay unbounded.
    internal static class EconomyPrice
    {
        internal const long MaxCents = 4_000_000_000_000_000_000L;

        internal static long RoundCents(double cents) =>
            cents >= MaxCents ? MaxCents : (long)Math.Round(cents);
    }

    /// <summary>What money was spent on (economy measurement, the money tooltip).</summary>
    public enum SpendKind
    {
        Other = 0,
        Upgrade = 1,
        Hire = 2,
        Construction = 3,
        Upkeep = 4,
        Count = 5
    }

    /// <summary>Money in integer cents. Balance and lifetime totals are BigInteger so they can never overflow.</summary>
    public sealed class Wallet
    {
        public BigInteger BalanceCents;
        public BigInteger LifetimeEarnedCents;
        public BigInteger LifetimeSpentCents;
        /// <summary>Spent this session by kind (not saved; refunds are taken off their kind).</summary>
        public readonly BigInteger[] SpentBy = new BigInteger[(int)SpendKind.Count];
        /// <summary>Upkeep owed because the wallet was empty; paid first from the next income. Never more than the cap.</summary>
        public BigInteger ArrearsCents;
        /// <summary>Upkeep that was over the arrears cap and was waived (the floor: no debt spiral).</summary>
        public BigInteger UpkeepWaivedCents;

        public event Action Changed;

        public bool CanAfford(long cents)
        {
            return BalanceCents >= cents;
        }

        public void Earn(BigInteger cents)
        {
            if (cents <= 0)
            { return; }
            LifetimeEarnedCents += cents;
            if (ArrearsCents > 0)
            {
                // Owed upkeep is paid first from what comes in.
                BigInteger pay = BigInteger.Min(ArrearsCents, cents);
                ArrearsCents -= pay;
                cents -= pay;
                RecordSpend(SpendKind.Upkeep, pay);
            }
            BalanceCents += cents;
            Raise();
        }

        public bool TrySpend(long cents)
        {
            return TrySpend(cents, SpendKind.Other);
        }

        public bool TrySpend(long cents, SpendKind kind)
        {
            if (cents < 0 || BalanceCents < cents)
            { return false; }
            BalanceCents -= cents;
            RecordSpend(kind, cents);
            Raise();
            return true;
        }

        public void Refund(long cents)
        {
            Refund(cents, SpendKind.Other);
        }

        public void Refund(long cents, SpendKind kind)
        {
            if (cents <= 0)
            { return; }
            BalanceCents += cents;
            RecordSpend(kind, -cents);
            Raise();
        }

        // Refunds reverse the original category. Notify observers only after the full transaction.
        private void RecordSpend(SpendKind kind, BigInteger delta)
        {
            LifetimeSpentCents += delta;
            SpentBy[(int)kind] += delta;
        }

        /// <summary>
        /// Pays an upkeep bill. The balance never goes below zero: what is missing is owed (paid first from the next income),
        /// and the owed amount never exceeds cap: the rest is waived. Returns the part paid now.
        /// </summary>
        public BigInteger PayUpkeep(BigInteger bill, BigInteger cap)
        {
            if (bill <= 0)
            { return BigInteger.Zero; }
            BigInteger paid = BigInteger.Min(bill, BalanceCents);
            if (paid > 0)
            {
                BalanceCents -= paid;
                RecordSpend(SpendKind.Upkeep, paid);
            }
            BigInteger owed = ArrearsCents + bill - paid;
            if (owed > cap)
            {
                BigInteger limit = BigInteger.Max(BigInteger.Zero, cap);
                UpkeepWaivedCents += owed - limit;
                owed = limit;
            }
            ArrearsCents = owed;
            Raise();
            return paid;
        }

        public void Set(BigInteger balance, BigInteger earned, BigInteger spent)
        {
            BalanceCents = balance;
            LifetimeEarnedCents = earned;
            LifetimeSpentCents = spent;
            Raise();
        }

        private void Raise()
        {
            if (Changed != null)
            {
                Changed();
            }
        }
    }

    public sealed class SaleReceipt
    {
        public BigInteger TotalCents;
        public BigInteger DeliveredValueCents;
        public long CellsSold;
        public long GramsSold;
        public readonly List<KeyValuePair<byte, long>> Lines = new List<KeyValuePair<byte, long>>();
    }

    /// <summary>Sells backpack contents at a camp. Exact per-material count x unit price x multiplier, paid exactly once.</summary>
    public sealed class SaleService
    {
        private readonly MaterialDatabase materials;
        private readonly Wallet wallet;
        public long SalesCount;

        public SaleService(MaterialDatabase materials, Wallet wallet)
        {
            this.materials = materials;
            this.wallet = wallet;
        }

        public static BigInteger PriceOf(MaterialDef def, long count, decimal multiplierPermille)
        {
            // Basis points keep the 20% relic boost exact even at the lowest contract tiers.
            return (new BigInteger(count) * def.SellCents * (long)(multiplierPermille * 10m)) / 10000;
        }

        public BigInteger Quote(Backpack bag, decimal multiplierPermille)
        {
            BigInteger total = BigInteger.Zero;
            for (int m = 1; m < bag.Counts.Length; m++)
            {
                if (bag.Counts[m] <= 0)
                { continue; }
                total += PriceOf(materials.Get((byte)m), bag.Counts[m], multiplierPermille);
            }
            return total;
        }

        /// <summary>Sells everything. The backpack is emptied in the same step the money is paid.</summary>
        public SaleReceipt SellAll(Backpack bag, decimal multiplierPermille)
        {
            SaleReceipt r = ReceiptFor(bag.Counts, multiplierPermille);
            bag.Clear();
            if (r.CellsSold > 0)
            {
                wallet.Earn(r.TotalCents);
                SalesCount++;
            }
            return r;
        }

        internal SaleReceipt Unload(Backpack bag, decimal multiplierPermille)
        {
            var cargo = Consignment(bag.Counts, multiplierPermille);
            bag.Clear();
            return cargo;
        }

        internal SaleReceipt Consignment(long[] counts, decimal multiplierPermille)
        {
            var cargo = ReceiptFor(counts, multiplierPermille);
            cargo.DeliveredValueCents = cargo.TotalCents;
            cargo.TotalCents = 0;
            return cargo;
        }

        // No camp visit, delivery or sale tutorial credit for automatic excavation.
        internal SaleReceipt PayImpact(StrikeResult mined, decimal multiplierPermille)
        {
            SaleReceipt r = ReceiptFor(mined.ByMaterial, multiplierPermille);
            if (r.CellsSold > 0) wallet.Earn(r.TotalCents);
            return r;
        }

        private SaleReceipt ReceiptFor(long[] counts, decimal multiplierPermille)
        {
            SaleReceipt r = new SaleReceipt();
            for (int m = 1; m < counts.Length; m++)
            {
                long count = counts[m];
                if (count <= 0)
                { continue; }
                AddLine(r, (byte)m, materials.Get((byte)m), count, multiplierPermille);
            }
            return r;
        }

        private static void AddLine(SaleReceipt receipt, byte material, MaterialDef def, long count, decimal multiplierPermille)
        {
            receipt.TotalCents += PriceOf(def, count, multiplierPermille);
            receipt.CellsSold += count;
            receipt.GramsSold += count * def.MassGrams;
            receipt.Lines.Add(new KeyValuePair<byte, long>(material, count));
        }

        /// <summary>Sells a specific amount of one material (partial sale).</summary>
        public SaleReceipt SellMaterial(Backpack bag, byte material, long count, decimal multiplierPermille)
        {
            SaleReceipt r = new SaleReceipt();
            MaterialDef def = materials.Get(material);
            if (def == null || material == WorldConstants.Air)
            { return r; }
            count = Math.Min(count, bag.Counts[material]);
            if (count <= 0)
            { return r; }
            bag.Remove(material, count, def.MassGrams);
            AddLine(r, material, def, count, multiplierPermille);
            wallet.Earn(r.TotalCents);
            SalesCount++;
            return r;
        }
    }

    /// <summary>
    /// A rule that keeps an upgrade off sale while its next level would do nothing for the mine as it is worked now
    /// (HardRockService: crew.power). One hook, so the sheet, the investor and the runners cannot disagree.
    /// </summary>
    public interface IUpgradeGate
    {
        bool Locked(UpgradeDef d);
    }

    /// <summary>Permanent upgrades. Level 0 = base value. Buying never invalidates a lower investment.</summary>
    public sealed class UpgradeService
    {
        private readonly GameDefinitions defs;
        private readonly Wallet wallet;
        private readonly Dictionary<string, int> levels = new Dictionary<string, int>();
        /// <summary>Depth reached (m): tier levels of deeper zones stay locked. Set by the world every tick.</summary>
        public double DepthMeters;
        /// <summary>Earners (the miner + every active worker): per-earner prices are multiplied by this.</summary>
        public int Earners = 1;
        private long gearPerEarner = -1;
        /// <summary>Set once by the world (null = no effect rule, as in bare economy tests).</summary>
        public IUpgradeGate EffectGate;
        /// <summary>Sale caps by id (UpgradeDef.maxBuyLevel); null while no upgrade has one.</summary>
        private Dictionary<string, int> saleCaps;

        public event Action<UpgradeDef, int> Purchased;

        private readonly bool continuousMining;

        public UpgradeService(GameDefinitions defs, Wallet wallet, bool continuousMining = false)
        {
            this.continuousMining = continuousMining;
            this.defs = defs;
            this.wallet = wallet;
            // Sale caps come from the data (UpgradeDef.maxBuyLevel, -1 = none).
            for (int i = 0; i < defs.Upgrades.Length; i++)
            {
                SetSaleCap(defs.Upgrades[i].id, defs.Upgrades[i].maxBuyLevel);
            }
        }

        /// <summary>Stops the sale of an upgrade at a level (negative = no cap). Levels already owned are kept.</summary>
        public void SetSaleCap(string id, int level)
        {
            if (level < 0)
            {
                if (saleCaps != null)
                {
                    saleCaps.Remove(id);
                }
                return;
            }
            if (saleCaps == null)
            {
                saleCaps = new Dictionary<string, int>();
            }
            saleCaps[id] = level;
        }

        /// <summary>The last level that is sold: the value table's end, or the sale cap below it.</summary>
        public int SaleCap(UpgradeDef d)
        {
            int max = MaxLevel(d);
            int cap;
            if (saleCaps == null || !saleCaps.TryGetValue(d.id, out cap))
            { return max; }
            return Math.Min(cap, max);
        }

        /// <summary>The level chip's denominator: never below the level owned ("9/9" for a save above the cap).</summary>
        public int ShownMaxLevel(UpgradeDef d)
        {
            return Math.Max(Level(d.id), SaleCap(d));
        }

        public ZoneDef[] Zones
        {
            get { return defs.Zones; }
        }

        /// <summary>Index of the deepest zone whose top is at or above depth (0 when there are no zones).</summary>
        public static int ZoneIndexAt(ZoneDef[] zones, double depth)
        {
            int z = 0;
            if (zones == null)
            { return 0; }
            for (int i = 1; i < zones.Length; i++)
            {
                if (depth + 1e-6 >= zones[i].depth)
                {
                    z = i;
                }
            }
            return z;
        }

        public int CurrentZone
        {
            get { return ZoneIndexAt(defs.Zones, DepthMeters); }
        }

        /// <summary>Market price multiplier of the zone reached (permille).</summary>
        public int MarketPermille
        {
            get
            {
                ZoneDef[] z = defs.Zones;
                if (z == null || z.Length == 0)
                { return 1000; }
                return Math.Max(1, z[ZoneIndexAt(z, DepthMeters)].marketPermille);
            }
        }

        /// <summary>Zone index needed for the next level (0 = none).</summary>
        public int RequiredZone(UpgradeDef d)
        {
            int l = Level(d.id);
            if (d.zones == null || l >= d.zones.Length)
            { return 0; }
            return Math.Max(0, Math.Min(d.zones[l], defs.Zones.Length - 1));
        }

        /// <summary>Depth (m) the mine must reach before the next level can be bought.</summary>
        public double RequiredDepthMeters(UpgradeDef d)
        {
            return defs.Zones[RequiredZone(d)].depth;
        }

        /// <summary>The next level belongs to a deeper tier than the mine has reached.</summary>
        public bool DepthLocked(UpgradeDef d)
        {
            return !IsMaxed(d) && RequiredDepthMeters(d) > DepthMeters + 1e-6;
        }

        /// <summary>Price of the next level for one earner (the table value).</summary>
        public long UnitCost(UpgradeDef d)
        {
            int l = Level(d.id);
            if (d.costs == null || l >= d.costs.Length || IsMaxed(d))
            { return -1; }
            return d.costs[l];
        }

        /// <summary>
        /// What one more worker must be equipped with: the per-earner prices of every crew gear level bought so far (cached,
        /// recomputed after a purchase or a level change).
        /// </summary>
        public long GearCentsPerEarner
        {
            get
            {
                if (gearPerEarner >= 0)
                { return gearPerEarner; }
                double sum = 0.0;
                for (int i = 0; i < defs.Upgrades.Length; i++)
                {
                    UpgradeDef d = defs.Upgrades[i];
                    if (!d.gear || d.costs == null)
                    { continue; }
                    int l = Math.Min(Level(d.id), d.costs.Length);
                    for (int k = 0; k < l; k++)
                    {
                        sum += d.costs[k];
                    }
                }
                gearPerEarner = sum >= EconomyPrice.MaxCents ? EconomyPrice.MaxCents : (long)sum;
                return gearPerEarner;
            }
        }

        public int Level(string id)
        {
            int l;
            return levels.TryGetValue(id, out l) ? l : 0;
        }

        public void SetLevel(string id, int level)
        {
            UpgradeDef d = defs.GetUpgrade(id);
            if (d == null)
            { return; }
            levels[id] = Math.Max(0, Math.Min(level, MaxLevel(d)));
            gearPerEarner = -1;
        }

        public static int MaxLevel(UpgradeDef d)
        {
            return d.values == null ? 0 : d.values.Length - 1;
        }

        public float Value(string id)
        {
            UpgradeDef d = defs.GetUpgrade(id);
            if (d == null || d.values == null || d.values.Length == 0)
            { return 0f; }
            int l = Math.Min(Level(id), d.values.Length - 1);
            return ValueAt(d, l);
        }

        // Only change the initial pack in the live mine. The legacy campaign
        // and previously purchased ranks keep their original data.
        public float ValueAt(UpgradeDef d, int level) =>
            continuousMining && level == 0 && d.id == "player.backpack" ? 5000f : d.values[level];

        public float NextValue(UpgradeDef d)
        {
            int l = Level(d.id);
            if (d.values == null || l + 1 >= d.values.Length)
            { return Value(d.id); }
            return d.values[l + 1];
        }

        /// <summary>Nothing more is sold: the table ended, or the sale cap was reached (owned levels above it stay).</summary>
        public bool IsMaxed(UpgradeDef d)
        {
            return Level(d.id) >= SaleCap(d);
        }

        /// <summary>Price of the next level: the table value, times the earners for per-earner upgrades (-1 = maxed).</summary>
        public long NextCost(UpgradeDef d)
        {
            long unit = UnitCost(d);
            if (unit < 0 || !d.perEarner)
            { return unit; }
            int earners = Math.Max(1, Earners);
            return (double)unit * earners >= EconomyPrice.MaxCents ? EconomyPrice.MaxCents : unit * earners;
        }

        // Tiles and needs use zero-based indices. Owned levels start at zero.
        // The first three tiles contain three purchases, the next three two, then one each.
        public static int TierForNext(int owned)
        {
            if (owned < 9) return owned / 3;
            if (owned < 15) return 3 + (owned - 9) / 2;
            return 6 + (owned - 15);
        }

        public static int FirstLevelOfTier(int tier)
        {
            if (tier < 3) return 1 + tier * 3;
            if (tier < 6) return 10 + (tier - 3) * 2;
            return 16 + (tier - 6);
        }

        public static int TierCount(int levels) => levels > 0 ? TierForNext(levels - 1) + 1 : 0;

        /// <summary>The web lets the next level be bought: "requires", one "from" parent owned, the needs of its tile.</summary>
        public bool RequirementMet(UpgradeDef d) => !FirstUnmet(d, out _, out _);

        /// <summary>
        /// What the next level still waits for, in the order the player is told: "requires" at its level, a "from" parent
        /// (the first one, level 1), then a need of the tile the next level is on. False when nothing is missing.
        /// </summary>
        public bool FirstUnmet(UpgradeDef d, out string id, out int level)
        {
            id = null;
            level = 0;
            if (!string.IsNullOrEmpty(d.requires) && Level(d.requires) < Math.Max(1, d.requiresLevel))
            {
                id = d.requires;
                level = Math.Max(1, d.requiresLevel);
                return true;
            }
            if (d.from != null && d.from.Length > 0)
            {
                bool owned = false;
                for (int i = 0; i < d.from.Length && !owned; i++)
                {
                    owned = Level(d.from[i]) > 0;
                }
                if (!owned)
                {
                    id = d.from[0];
                    level = 1;
                    return true;
                }
            }
            if (d.needs == null)
            { return false; }
            int tier = TierForNext(Level(d.id));
            for (int i = 0; i < d.needs.Length; i++)
            {
                SkillNeed n = d.needs[i];
                if (n == null || n.tier != tier || string.IsNullOrEmpty(n.id) || Level(n.id) >= n.level)
                { continue; }
                id = n.id;
                level = n.level;
                return true;
            }
            return false;
        }

        /// <summary>The next level would change nothing in the mine as it is worked now (see IUpgradeGate).</summary>
        public bool EffectLocked(UpgradeDef d)
        {
            return EffectGate != null && EffectGate.Locked(d);
        }

        /// <summary>The one answer to "is the next level on sale": every buyer and every display asks this.</summary>
        public bool ForSale(UpgradeDef d)
        {
            return !d.retired && !IsMaxed(d) && RequirementMet(d) && !DepthLocked(d) && !EffectLocked(d);
        }

        public bool CanBuy(UpgradeDef d) => TryQuoteUpgrade(d, out _);

        private bool TryQuoteUpgrade(UpgradeDef d, out long cost)
        {
            cost = ForSale(d) ? NextCost(d) : -1;
            return cost >= 0 && wallet.CanAfford(cost);
        }

        public bool TryBuy(string id)
        {
            UpgradeDef d = defs.GetUpgrade(id);
            if (d == null || !TryQuoteUpgrade(d, out long cost))
            { return false; }
            if (!wallet.TrySpend(cost, SpendKind.Upgrade))
            { return false; }
            levels[id] = Level(id) + 1;
            gearPerEarner = -1;
            Purchases++;
            if (Purchased != null)
            {
                Purchased(d, levels[id]);
            }
            return true;
        }

        public IEnumerable<KeyValuePair<string, int>> AllLevels
        {
            get { return levels; }
        }

        public void ClearAll()
        {
            levels.Clear();
            gearPerEarner = -1;
        }

        /// <summary>Levels bought this session (economy measurement).</summary>
        public int Purchases;
    }

    public static class Fmt
    {
        private static readonly string[] Suffixes = { "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc" };

        public static string Money(BigInteger cents)
        {
            bool neg = cents < 0;
            if (neg)
            {
                cents = -cents;
            }
            string s;
            if (cents < 100000000)
            {
                long c = (long)cents;
                s = "$" + (c / 100).ToString("N0", CultureInfo.InvariantCulture) + "." + (c % 100).ToString("00");
            }
            else
            {
                s = "$" + Compact(cents / 100);
            }
            return neg ? "-" + s : s;
        }

        public static string Money(long cents)
        {
            return Money(new BigInteger(cents));
        }

        public static string Compact(BigInteger v)
        {
            if (v < 1000)
            { return v.ToString(CultureInfo.InvariantCulture); }
            int idx = 0;
            BigInteger whole = v;
            BigInteger div = 1;
            while (whole >= 1000 && idx < Suffixes.Length - 1)
            {
                whole /= 1000;
                div *= 1000;
                idx++;
            }
            double frac = (double)(v * 100 / div) / 100.0;
            return frac.ToString(frac >= 100 ? "0" : (frac >= 10 ? "0.0" : "0.00"), CultureInfo.InvariantCulture) + Suffixes[idx];
        }

        /// <summary>Stage rules count a backpack in valueDivisor times its grams (cells are 1 cm): shown masses are divided back.</summary>
        public static int MassDivisor = 1;

        public static string Mass(long grams)
        {
            grams /= Math.Max(1, MassDivisor);
            if (grams < 1000)
            { return grams + " g"; }
            if (grams < 1000000)
            { return (grams / 1000.0).ToString(grams < 10000 ? "0.00" : "0.0", CultureInfo.InvariantCulture) + " kg"; }
            double t = grams / 1000000.0;
            if (t < 1000)
            { return t.ToString(t < 10 ? "0.00" : "0.0", CultureInfo.InvariantCulture) + " t"; }
            return Compact(new BigInteger(t)) + " t";
        }

        public static string Depth(double meters)
        {
            if (meters < 1000)
            { return meters.ToString("0.00", CultureInfo.InvariantCulture) + " m"; }
            return (meters / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " km";
        }

        public static string Count(long v)
        {
            return Compact(new BigInteger(v));
        }
    }
}
