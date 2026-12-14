using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>What one mining rule says about one cell for one striker.</summary>
    public enum MineVerdict : byte
    {
        Allowed = 0,
        /// <summary>A worker whose level tier is below the material's or the stratum's tier.</summary>
        LevelBlocked = 1,
        /// <summary>Harder than the player's (or an infrastructure dig's) power.</summary>
        HardBlocked = 2,
        /// <summary>Air, or a material no worker ever mines (bridge planks).</summary>
        Never = 3
    }

    /// <summary>
    /// Who strikes, copied by value into strikes and large jobs (D9 N12). The player keeps the hardness rule
    /// (Hardness &lt;= Power); a worker is gated by its level tier only (D9 N9).
    /// </summary>
    public struct MineGate
    {
        public readonly bool IsPlayer;
        public readonly int Power;
        public readonly byte Tier;

        private MineGate(bool isPlayer, int power, byte tier)
        {
            IsPlayer = isPlayer;
            Power = power;
            Tier = tier;
        }

        public static MineGate Player(int power)
        {
            return new MineGate(true, power, 0);
        }

        public static MineGate Worker(int tier)
        {
            return new MineGate(false, 0, (byte)Math.Max(0, Math.Min(ProgressionRules.NeverTier - 1, tier)));
        }

        /// <summary>Infrastructure digs (lift shafts, outposts): everything but protected cells.</summary>
        public static MineGate Unrestricted
        {
            get { return Player(int.MaxValue); }
        }

        /// <summary>Cache key: hardness gates and tier gates never share an entry.</summary>
        public long Key
        {
            get { return IsPlayer ? (1L << 40) | (uint)Power : Tier; }
        }
    }

    /// <summary>
    /// The one eligibility rule every mining path uses (job choice, strike, large job, whole-chunk shortcut, sweep, area
    /// scans, manual areas). Immutable per world, so any thread may read it. Protection of facility foundations stays a
    /// separate spatial check (MiningService.IsProtected).
    /// </summary>
    public sealed class MiningRights
    {
        private readonly int[] hardnessById;
        private readonly byte[] tierById;
        private readonly WorldGenerator gen;
        private readonly long[] bandLo;
        private readonly long[] bandHi;
        private readonly byte[] stratumTier;
        private readonly int strataCount;
        /// <summary>Highest stratum tier: a worker of this tier or above never needs the stratum test.</summary>
        public readonly byte MaxStratumTier;

        public MiningRights(ProgressionRules rules, MaterialDatabase materials, WorldGenerator generator)
        {
            gen = generator;
            hardnessById = new int[materials.Count];
            tierById = new byte[materials.Count];
            for (int m = 0; m < materials.Count; m++)
            {
                MaterialDef d = materials.Get((byte)m);
                hardnessById[m] = d != null ? d.Hardness : int.MaxValue;
                tierById[m] = m == WorldConstants.Air ? ProgressionRules.NeverTier : rules.TierOf((byte)m);
            }
            strataCount = generator.StratumCount;
            bandLo = new long[strataCount];
            bandHi = new long[strataCount];
            stratumTier = new byte[strataCount];
            bool fromData = rules.StratumCount == strataCount;
            byte max = 0;
            for (int k = 0; k < strataCount; k++)
            {
                generator.StratumBand(k, out bandLo[k], out bandHi[k]);
                byte t = fromData ? rules.StratumTierAt(k) : rules.TierOf(generator.StratumMaterial(k));
                if (t == ProgressionRules.NeverTier)
                {
                    // A generator without strata data (synthetic worlds): its rock is the material's own tier.
                    t = (byte)rules.MaxTier;
                }
                stratumTier[k] = t;
                if (t > max)
                {
                    max = t;
                }
            }
            MaxStratumTier = max;
        }

        /// <summary>
        /// Stage rules: no cell below this row is dug by anyone (the next stage's ground opens with its unlock), and the
        /// player's pickaxe has no hardness: what lies above the floor gives. long.MinValue: no floor (free play).
        /// </summary>
        public long FloorCellY = long.MinValue;

        public MineVerdict Check(MineGate g, byte mat, long x, long y)
        {
            if (mat == WorldConstants.Air || mat >= tierById.Length)
            { return MineVerdict.Never; }
            if (y < FloorCellY)
            { return g.IsPlayer ? MineVerdict.HardBlocked : MineVerdict.Never; }
            if (g.IsPlayer)
            { return FloorCellY != long.MinValue || hardnessById[mat] <= g.Power ? MineVerdict.Allowed : MineVerdict.HardBlocked; }
            byte t = tierById[mat];
            if (t == ProgressionRules.NeverTier)
            { return MineVerdict.Never; }
            if (t > g.Tier)
            { return MineVerdict.LevelBlocked; }
            // The crew never cuts the last cell in front of melt: only the player may open a magma body.
            if (gen != null && gen.NextToMelt(x, y))
            { return MineVerdict.Never; }
            if (g.Tier >= MaxStratumTier)
            { return MineVerdict.Allowed; }
            // The stratum goes by position: a soft pocket inside a deeper stratum is not a way round the level.
            return StratumTier(x, y) > g.Tier ? MineVerdict.LevelBlocked : MineVerdict.Allowed;
        }

        public bool Allows(MineGate g, byte mat, long x, long y)
        {
            return Check(g, mat, x, y) == MineVerdict.Allowed;
        }

        public byte TierOf(byte mat)
        {
            return mat < tierById.Length ? tierById[mat] : ProgressionRules.NeverTier;
        }

        /// <summary>
        /// Tier of the stratum a cell lies in (0 above ground). Exactly the generator's choice (first stratum whose
        /// jittered boundary is below the cell), but the jitter noise is only evaluated inside a boundary band whose two
        /// sides differ in tier.
        /// </summary>
        public byte StratumTier(long x, long y)
        {
            if (y >= 0)
            { return 0; }
            long depth = -y;
            for (int k = 0; k < strataCount; k++)
            {
                if (depth >= bandHi[k])
                { continue; }
                byte t = stratumTier[k];
                if (depth < bandLo[k] || k == strataCount - 1)
                { return t; }
                if (t == stratumTier[k + 1] && depth < bandLo[k + 1])
                { return t; }
                if (depth < gen.StratumBoundary(k, x))
                { return t; }
            }
            return strataCount > 0 ? stratumTier[strataCount - 1] : (byte)0;
        }

        /// <summary>Highest stratum tier that can occur anywhere between the surface and this depth (cells, bands included).</summary>
        public byte MaxStratumTierAbove(long depthCells)
        {
            byte m = 0;
            if (depthCells <= 0)
            { return m; }
            for (int k = 0; k < strataCount; k++)
            {
                // Stratum k only starts below the shallowest possible boundary of the one above it.
                long top = k == 0 ? 0 : bandLo[k - 1];
                if (depthCells > top && stratumTier[k] > m)
                {
                    m = stratumTier[k];
                }
            }
            return m;
        }
    }

    /// <summary>XP and level change of one sale (value type: no allocation per sale).</summary>
    public struct SaleXp
    {
        public long XpMilli;
        public long Grams;
        public int LevelFrom;
        public int LevelTo;
        /// <summary>Highest material tier in the sale (0 none).</summary>
        public int MaxTierSold;
        /// <summary>
        /// Highest tier sold that the worker became eligible for while employed (start level &lt; required level &lt;= level
        /// before the sale; 0 none): the recruit stage input (D9 N3/N11).
        /// </summary>
        public int MaxQualifiedTier;
    }

    /// <summary>
    /// Immutable progression tables built once from Data/Progression.json: XP curve (milli-XP, exact integers), level tiers,
    /// material and stratum tiers, XP per kg. Validation throws: no silent defaults.
    /// </summary>
    public sealed class ProgressionRules
    {
        /// <summary>1 XP = 1,000 milli-XP: grams x XP per kg is then exact.</summary>
        public const long MilliPerXp = 1000;
        public const byte NeverTier = 255;
        /// <summary>2^53: JSON numbers (doubles, Node tools) carry every integer below it exactly.</summary>
        public const long JsonSafeLimit = 9007199254740992L;
        public readonly int MaxLevel;
        public readonly int MaxTier;
        private readonly long[] reqMilli;
        private readonly long[] cumMilli;
        private readonly byte[] tierByLevel;
        private readonly int[] requiredLevelByTier;
        private readonly int[] recruitStageByTier;
        private readonly int[] xpPerKgByTier;
        private readonly byte[] tierById;
        private readonly int[] xpPerKgById;
        private readonly long[] massById;
        private readonly int[] legacyHardnessById;
        private readonly byte[] stratumTier;

        private ProgressionRules(int maxLevel, int maxTier, int materialCount, int strata)
        {
            MaxLevel = maxLevel;
            MaxTier = maxTier;
            reqMilli = new long[maxLevel + 1];
            cumMilli = new long[maxLevel + 2];
            tierByLevel = new byte[maxLevel + 1];
            requiredLevelByTier = new int[maxTier + 1];
            recruitStageByTier = new int[maxTier + 1];
            xpPerKgByTier = new int[maxTier + 1];
            tierById = new byte[materialCount];
            xpPerKgById = new int[materialCount];
            massById = new long[materialCount];
            legacyHardnessById = new int[materialCount];
            stratumTier = new byte[strata];
        }

        public static ProgressionRules Build(ProgressionData p, MaterialDatabase materials, WorldGenData worldGen)
        {
            if (p == null)
            {
                throw new InvalidOperationException("Progression.json is missing or invalid.");
            }
            if (p.schema != 1)
            {
                throw new InvalidOperationException("Progression.json schema " + p.schema + " is not supported.");
            }
            if (p.maxTier < 1 || p.maxTier > 30 || p.tiers == null || p.tiers.Length != p.maxTier)
            {
                throw new InvalidOperationException("Progression.json: maxTier must be 1..30 and match the tiers list.");
            }
            if (p.maxLevel < 2 || p.maxLevel > 10000)
            {
                throw new InvalidOperationException("Progression.json: maxLevel must be 2..10000.");
            }
            StratumDef[] wgStrata = worldGen != null && worldGen.strata != null ? worldGen.strata : new StratumDef[0];
            ProgressionStratumDef[] pStrata = p.strata ?? new ProgressionStratumDef[0];
            if (pStrata.Length != wgStrata.Length)
            {
                throw new InvalidOperationException("Progression.json: strata must list every WorldGen.json stratum in order (" + wgStrata.Length + ").");
            }
            ProgressionRules r = new ProgressionRules(p.maxLevel, p.maxTier, materials.Count, pStrata.Length);
            for (int i = 0; i < p.tiers.Length; i++)
            {
                ProgressionTierDef t = p.tiers[i];
                if (t == null || t.tier != i + 1 || t.xpPerKg < 1 || t.requiredLevel < 1 || t.requiredLevel > p.maxLevel || t.recruitStage < 1)
                {
                    throw new InvalidOperationException("Progression.json: tier " + (i + 1) + " is invalid.");
                }
                if (i == 0 && t.requiredLevel != 1)
                {
                    throw new InvalidOperationException("Progression.json: tier 1 must need level 1.");
                }
                if (i > 0 && (t.requiredLevel <= p.tiers[i - 1].requiredLevel || t.xpPerKg < p.tiers[i - 1].xpPerKg))
                {
                    throw new InvalidOperationException("Progression.json: tier " + t.tier + " must need a higher level and give at least the XP of the tier below.");
                }
                r.requiredLevelByTier[t.tier] = t.requiredLevel;
                r.recruitStageByTier[t.tier] = t.recruitStage;
                r.xpPerKgByTier[t.tier] = t.xpPerKg;
            }
            int tier = 1;
            for (int l = 1; l <= p.maxLevel; l++)
            {
                while (tier < p.maxTier && r.requiredLevelByTier[tier + 1] <= l)
                {
                    tier++;
                }
                r.tierByLevel[l] = (byte)tier;
            }
            r.tierByLevel[0] = 1;
            BuildCurve(r, p.curve);
            for (int m = 0; m < materials.Count; m++)
            {
                r.tierById[m] = NeverTier;
                MaterialDef d = materials.Get((byte)m);
                r.massById[m] = d != null ? d.MassGrams : 0;
                r.legacyHardnessById[m] = d != null ? d.Hardness : int.MaxValue;
            }
            ProgressionMaterialDef[] list = p.materials ?? new ProgressionMaterialDef[0];
            bool[] listed = new bool[materials.Count];
            for (int i = 0; i < list.Length; i++)
            {
                byte id;
                if (list[i] == null || !materials.TryIdOf(list[i].key, out id) || id == WorldConstants.Air)
                {
                    throw new InvalidOperationException("Progression.json: unknown material " + (list[i] != null ? list[i].key : "null") + ".");
                }
                if (listed[id])
                {
                    throw new InvalidOperationException("Progression.json: material " + list[i].key + " is listed twice.");
                }
                if (list[i].tier < 0 || list[i].tier > p.maxTier)
                {
                    throw new InvalidOperationException("Progression.json: material " + list[i].key + " has tier " + list[i].tier + ".");
                }
                listed[id] = true;
                r.tierById[id] = list[i].tier == 0 ? NeverTier : (byte)list[i].tier;
                r.xpPerKgById[id] = list[i].tier == 0 ? 0 : r.xpPerKgByTier[list[i].tier];
            }
            for (int m = 1; m < materials.Count; m++)
            {
                MaterialDef d = materials.Get((byte)m);
                if (d != null && d.SellCents > 0 && !listed[m])
                {
                    // A sellable material without a tier would be one nobody may ever mine.
                    throw new InvalidOperationException("Progression.json: material " + d.Key + " has no tier.");
                }
            }
            for (int k = 0; k < pStrata.Length; k++)
            {
                ProgressionStratumDef s = pStrata[k];
                if (s == null || !string.Equals(s.material, wgStrata[k].material, StringComparison.OrdinalIgnoreCase) || s.tier < 1 || s.tier > p.maxTier)
                {
                    throw new InvalidOperationException("Progression.json: stratum " + k + " must be " + wgStrata[k].material + " with a tier 1.." + p.maxTier + ".");
                }
                r.stratumTier[k] = (byte)s.tier;
            }
            ProgressionHardnessDef[] floors = p.legacy != null && p.legacy.hardnessFloor != null ? p.legacy.hardnessFloor : new ProgressionHardnessDef[0];
            for (int i = 0; i < floors.Length; i++)
            {
                byte id;
                if (floors[i] == null || !materials.TryIdOf(floors[i].key, out id) || floors[i].hardness < 1)
                {
                    throw new InvalidOperationException("Progression.json: legacy hardness floor " + (floors[i] != null ? floors[i].key : "null") + " is invalid.");
                }
                r.legacyHardnessById[id] = Math.Max(r.legacyHardnessById[id], floors[i].hardness);
            }
            return r;
        }

        private static void BuildCurve(ProgressionRules r, ProgressionCurveDef c)
        {
            if (c == null || c.@base < 1 || c.ratio < 1.0 || c.step < 1 || c.roundTo < 1 || c.rounding != "halfUp")
            {
                throw new InvalidOperationException("Progression.json: curve needs base >= 1, ratio >= 1, step >= 1, roundTo >= 1, rounding \"halfUp\".");
            }
            r.cumMilli[1] = 0;
            for (int l = 1; l <= r.MaxLevel; l++)
            {
                // Round to the nearest roundTo, exact halves up (spec 3.2). Exact for every level the data allows (doubles
                // are exact to the needed digits up to level ~270; the cap check below stops long before).
                double v = c.@base * Math.Pow(c.ratio, (l - 1) / (double)c.step);
                double rounded = Math.Floor(v / c.roundTo + 0.5) * c.roundTo;
                if (!(rounded >= 1.0) || rounded * MilliPerXp >= JsonSafeLimit)
                {
                    throw new InvalidOperationException("Progression.json: XP of level " + l + " is out of range; lower maxLevel.");
                }
                r.reqMilli[l] = (long)rounded * MilliPerXp;
                r.cumMilli[l + 1] = r.cumMilli[l] + r.reqMilli[l];
                if (r.cumMilli[l + 1] >= JsonSafeLimit)
                {
                    throw new InvalidOperationException("Progression.json: total XP up to level " + (l + 1) + " exceeds 2^53 milli-XP; lower maxLevel.");
                }
            }
            r.reqMilli[0] = r.reqMilli[1];
            r.cumMilli[0] = 0;
        }

        private int ClampLevel(int level)
        {
            return level < 1 ? 1 : (level > MaxLevel ? MaxLevel : level);
        }

        /// <summary>XP needed to go from this level to the next (milli-XP). At the cap: the bar that stays full.</summary>
        public long RequiredXpMilli(int level)
        {
            return reqMilli[ClampLevel(level)];
        }

        /// <summary>Total XP from level 1 to reach this level (milli-XP); level may be MaxLevel + 1.</summary>
        public long CumulativeXpMilli(int level)
        {
            return cumMilli[level < 1 ? 1 : (level > MaxLevel + 1 ? MaxLevel + 1 : level)];
        }

        public int TierOfLevel(int level)
        {
            return tierByLevel[ClampLevel(level)];
        }

        public int RequiredLevelOfTier(int tier)
        {
            return requiredLevelByTier[tier < 1 ? 1 : (tier > MaxTier ? MaxTier : tier)];
        }

        public int RecruitStageOfTier(int tier)
        {
            return recruitStageByTier[tier < 1 ? 1 : (tier > MaxTier ? MaxTier : tier)];
        }

        public int XpPerKgOfTier(int tier)
        {
            return tier < 1 || tier > MaxTier ? 0 : xpPerKgByTier[tier];
        }

        /// <summary>Material tier (1..MaxTier), or NeverTier for air and materials no worker mines.</summary>
        public byte TierOf(byte mat)
        {
            return mat < tierById.Length ? tierById[mat] : NeverTier;
        }

        public int XpPerKgOf(byte mat)
        {
            return mat < xpPerKgById.Length ? xpPerKgById[mat] : 0;
        }

        /// <summary>Hardness the save migration uses: a material's own, raised where it only lies under harder rock.</summary>
        public int LegacyHardnessOf(byte mat)
        {
            return mat < legacyHardnessById.Length ? legacyHardnessById[mat] : int.MaxValue;
        }

        public int StratumCount
        {
            get { return stratumTier.Length; }
        }

        public byte StratumTierAt(int k)
        {
            return stratumTier[k];
        }

        public int MaterialCount
        {
            get { return tierById.Length; }
        }

        /// <summary>XP for sold grams of a tier (milli-XP, exact): 1 kg at 1 XP/kg = 1,000 milli-XP.</summary>
        public long XpMilliForGrams(int tier, long grams)
        {
            return DMath.SaturatingMul(Math.Max(0L, grams), XpPerKgOfTier(tier));
        }

        /// <summary>Carries XP over level boundaries (several levels at once). No events, no allocation.</summary>
        public void Advance(ref int level, ref long xpMilli)
        {
            level = ClampLevel(level);
            if (xpMilli < 0)
            {
                xpMilli = 0;
            }
            while (level < MaxLevel && xpMilli >= reqMilli[level])
            {
                xpMilli -= reqMilli[level];
                level++;
            }
            if (level == MaxLevel && xpMilli > reqMilli[MaxLevel])
            {
                // The last level has no next one: the bar stops full.
                xpMilli = reqMilli[MaxLevel];
            }
        }

        public long MassOf(byte mat)
        {
            return mat < massById.Length ? massById[mat] : 0;
        }
    }

    /// <summary>
    /// Per-world worker progression: the only writer of WorkerAgent.Level / XpMilli / StartLevel / EarnedXpMilli /
    /// SoldGrams (hire, sale, load). XP comes only from a worker's own confirmed sale (GameWorld.SellBackpack).
    /// </summary>
    public sealed class Progression
    {
        public const double NotYet = -1.0;
        /// <summary>Marker of a tier the old save had already reached (no first-sale event replays for it).</summary>
        public const double Inherited = -2.0;
        public readonly ProgressionRules Rules;
        private readonly GameWorld w;
        /// <summary>Game time of the first sale of each tier (index tier - 1), NotYet or Inherited.</summary>
        public readonly double[] TierFirstSoldAt;
        /// <summary>Game time of the first sale of each tier by a worker who reached that tier while employed.</summary>
        public readonly double[] TierFirstQualifiedAt;
        /// <summary>The last worker sale (read by subscribers of Sold; a value copy, never null).</summary>
        public SaleXp LastSale;
        /// <summary>A sale raised a worker's level (once per sale, however many levels).</summary>
        public event Action<WorkerAgent, int, int> LevelUp;
        /// <summary>First sale of a tier in this game; or its first sale by a worker who qualified for it while employed (true).</summary>
        public event Action<int, WorkerAgent, bool> FirstTierSale;

        public Progression(GameWorld world, ProgressionRules rules)
        {
            w = world;
            Rules = rules;
            TierFirstSoldAt = new double[rules.MaxTier];
            TierFirstQualifiedAt = new double[rules.MaxTier];
            ResetMarkers(0);
        }

        /// <summary>Clears the first-sale markers; tiers up to inheritedThroughTier count as reached by an old save.</summary>
        public void ResetMarkers(int inheritedThroughTier)
        {
            for (int t = 0; t < TierFirstSoldAt.Length; t++)
            {
                TierFirstSoldAt[t] = t < inheritedThroughTier ? Inherited : NotYet;
                TierFirstQualifiedAt[t] = NotYet;
            }
        }

        /// <summary>Saved markers; missing or short arrays read as NotYet.</summary>
        public void RestoreMarkers(double[] sold, double[] qualified)
        {
            for (int t = 0; t < TierFirstSoldAt.Length; t++)
            {
                TierFirstSoldAt[t] = sold != null && t < sold.Length ? sold[t] : NotYet;
                TierFirstQualifiedAt[t] = qualified != null && t < qualified.Length ? qualified[t] : NotYet;
            }
        }

        /// <summary>A hire (or a migrated worker): starts at this level with no XP of its own.</summary>
        public void SetHired(WorkerAgent a, int level)
        {
            int l = Math.Max(1, Math.Min(Rules.MaxLevel, level));
            a.Level = l;
            a.StartLevel = l;
            a.XpMilli = 0;
            a.EarnedXpMilli = 0;
            a.SoldGrams = 0;
            a.Tier = (byte)Rules.TierOfLevel(l);
        }

        /// <summary>Saved values; a curve changed since the save is carried over silently (the next save stores the result).</summary>
        public void Restore(WorkerAgent a, int level, long xpMilli, int startLevel, long earnedXpMilli, long soldGrams)
        {
            int l = Math.Max(1, Math.Min(Rules.MaxLevel, level));
            long xp = Math.Max(0L, xpMilli);
            Rules.Advance(ref l, ref xp);
            a.Level = l;
            a.XpMilli = xp;
            a.StartLevel = startLevel < 1 || startLevel > l ? l : startLevel;
            a.EarnedXpMilli = Math.Max(0L, earnedXpMilli);
            a.SoldGrams = Math.Max(0L, soldGrams);
            a.Tier = (byte)Rules.TierOfLevel(l);
        }

        /// <summary>
        /// A worker's confirmed sale (the receipt of SaleService.SellAll, backpack already emptied): sold kg x XP per kg of
        /// each material's tier, exact; several level-ups and carry-over at once. Then LevelUp and FirstTierSale.
        /// </summary>
        public SaleXp ApplySale(WorkerAgent a, SaleReceipt r)
        {
            SaleXp s = new SaleXp();
            s.LevelFrom = a.Level;
            s.LevelTo = a.Level;
            if (r == null || r.CellsSold <= 0)
            {
                LastSale = s;
                return s;
            }
            int preLevel = a.Level;
            int soldMask = 0;
            int qualifiedMask = 0;
            long gain = 0;
            long grams = 0;
            for (int i = 0; i < r.Lines.Count; i++)
            {
                byte mat = r.Lines[i].Key;
                long count = r.Lines[i].Value;
                if (count <= 0)
                { continue; }
                long g = DMath.SaturatingMul(count, Rules.MassOf(mat));
                grams = DMath.SaturatingAdd(grams, g);
                byte tier = Rules.TierOf(mat);
                if (tier == ProgressionRules.NeverTier)
                { continue; }
                gain = DMath.SaturatingAdd(gain, Rules.XpMilliForGrams(tier, g));
                soldMask |= 1 << (tier - 1);
                int req = Rules.RequiredLevelOfTier(tier);
                if (a.StartLevel < req && req <= preLevel)
                {
                    // Reached while employed (not at hire, not a migrated load): this sale counts for the recruit stages.
                    qualifiedMask |= 1 << (tier - 1);
                }
            }
            a.XpMilli = DMath.SaturatingAdd(a.XpMilli, gain);
            a.EarnedXpMilli = DMath.SaturatingAdd(a.EarnedXpMilli, gain);
            a.SoldGrams = DMath.SaturatingAdd(a.SoldGrams, grams);
            int level = a.Level;
            long xp = a.XpMilli;
            Rules.Advance(ref level, ref xp);
            a.Level = level;
            a.XpMilli = xp;
            a.Tier = (byte)Rules.TierOfLevel(level);
            s.XpMilli = gain;
            s.Grams = grams;
            s.LevelTo = level;
            s.MaxTierSold = HighestBit(soldMask);
            s.MaxQualifiedTier = HighestBit(qualifiedMask);
            LastSale = s;
            if (level > preLevel && LevelUp != null)
            {
                LevelUp(a, preLevel, level);
            }
            for (int t = 1; t <= Rules.MaxTier; t++)
            {
                int bit = 1 << (t - 1);
                if ((soldMask & bit) == 0)
                { continue; }
                bool qualified = (qualifiedMask & bit) != 0;
                if (TierFirstSoldAt[t - 1] == NotYet)
                {
                    TierFirstSoldAt[t - 1] = w.Clock.SimTime;
                    if (qualified)
                    {
                        TierFirstQualifiedAt[t - 1] = w.Clock.SimTime;
                    }
                    if (FirstTierSale != null)
                    {
                        FirstTierSale(t, a, qualified);
                    }
                    continue;
                }
                if (qualified && TierFirstQualifiedAt[t - 1] == NotYet)
                {
                    TierFirstQualifiedAt[t - 1] = w.Clock.SimTime;
                    if (FirstTierSale != null)
                    {
                        FirstTierSale(t, a, true);
                    }
                }
            }
            return s;
        }

        private static int HighestBit(int mask)
        {
            int t = 0;
            while (mask != 0)
            {
                mask >>= 1;
                t++;
            }
            return t;
        }

        /// <summary>Workers staying in the crew (not walking out after a dismissal) whose tier is at least this one. O(crew).</summary>
        public int CountEligible(int tier)
        {
            int n = 0;
            List<WorkerAgent> list = w.Crew.Workers;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].Dismissing && list[i].Tier >= tier)
                {
                    n++;
                }
            }
            return n;
        }

        public MineVerdict CanMine(WorkerAgent a, long x, long y, byte mat)
        {
            return w.Rights.Check(a.Gate, mat, x, y);
        }

        public byte TierOf(byte mat)
        {
            return Rules.TierOf(mat);
        }

        public byte StratumTier(long x, long y)
        {
            return w.Rights.StratumTier(x, y);
        }

        public long RequiredXpMilli(int level)
        {
            return Rules.RequiredXpMilli(level);
        }
    }
}
