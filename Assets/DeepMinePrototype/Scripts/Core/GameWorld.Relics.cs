using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepMine
{
    /// <summary>Terrain cells, not metres. The find stays where it first surfaced, even across shifts.</summary>
    [Serializable]
    public sealed class RelicState
    {
        public int Id;
        public long BuriedX, BuriedY;
        public long X, Y;
        public bool Revealed, Owned;

        // Zero also means a previously owned relic from a save without receipts.
        // These are acquisition-time values. Labels and units belong to the current UI.
        public int PendingOrder;
        public string ValueBefore, ValueAfter;

        internal RelicState Copy() => (RelicState)MemberwiseClone();

        internal void ClearReceipt()
        {
            PendingOrder = 0;
            ValueBefore = ValueAfter = null;
        }
    }

    public sealed partial class GameWorld
    {
        public readonly RelicState[] Relics = new RelicState[RelicCatalog.Count];
        public ulong RelicSeed { get; private set; }
        private int pendingRelicCount;
        // Short-lived HUD notifications are distinct from saved, ordered
        // acquisition receipts. Loading a save must not play the pickup twice.
        private int relicNotices;
        public event Action<System.Numerics.BigInteger> RelicBonusPaid;

        // Run after this tick's removals and sales, before checking for the
        // end of a shift. The terrain probe must never mutate mining stats.
        internal void ClaimRevealedRelics(bool notify = true)
        {
            if (!StageRules) return;
            for (int i = 0; i < Relics.Length; ++i)
            {
                var site = Relics[i];
                if (site == null || !site.Revealed || site.Owned) continue;
                if (CollectRelic(i) && notify) relicNotices |= 1 << i;
            }
        }

        internal int TakeRelicNotices()
        {
            int batch = relicNotices;
            relicNotices = 0;
            return batch;
        }

        public bool HasRelic(int id)
        {
            return (uint)id < (uint)Relics.Length && Relics[id] != null && Relics[id].Owned;
        }

        public int RelicCount
        {
            get
            {
                int owned = 0;
                for (int i = 0; i < Relics.Length; ++i)
                    if (HasRelic(i)) ++owned;
                return owned;
            }
        }

        public bool CollectRelic(int id)
        {
            if (!StageRules || (uint)id >= (uint)Relics.Length) return false;
            RelicState r = Relics[id];
            if (r == null || !r.Revealed || r.Owned) return false;
            var balance = Wallet.BalanceCents;
            r.ValueBefore = RelicReceiptValue(id);
            r.Owned = true;
            ApplyRelic(id);
            r.ValueAfter = id == RelicCatalog.Heart
                ? (Wallet.BalanceCents - balance).ToString(CultureInfo.InvariantCulture)
                : RelicReceiptValue(id);
            if (r.ValueBefore == null || r.ValueAfter == null)
                r.ValueBefore = r.ValueAfter = null;
            r.PendingOrder = ++pendingRelicCount;
            if (id == RelicCatalog.Heart && Wallet.BalanceCents > balance)
                RelicBonusPaid?.Invoke(Wallet.BalanceCents - balance);
            return true;
        }

        // Only acknowledge the presentation. Ownership and awards are final at pickup.
        public void AcknowledgeRelics()
        {
            foreach (var r in Relics) r?.ClearReceipt();
            pendingRelicCount = 0;
            relicNotices = 0;
        }

        private string RelicReceiptValue(int id)
        {
            string Number(decimal n) => n.ToString("0.######", CultureInfo.InvariantCulture);
            string Capacity(Agent a) => Number(a.Backpack.CapacityGrams / (1000m * Math.Max(1, stage.valueDivisor)));
            string Size(Agent a) => Number(DigDiameterCm(a.RangeLevel, a.IsPlayer));
            switch (id)
            {
                case RelicCatalog.Seed: return Number((decimal)Player.MaxStamina);
                case RelicCatalog.Strap: return Capacity(Player);
                case RelicCatalog.Wheel: return Number((decimal)Player.WalkSpeed);
                case RelicCatalog.Hook: return Number((decimal)Player.ClimbSpeed);
                case RelicCatalog.Hammer: return Number((decimal)Player.MineRate);
                case RelicCatalog.Bell: return Number((decimal)UnloadSeconds);
                case RelicCatalog.Compass: return Size(Player);
                case RelicCatalog.Scales: return Number(SellMultiplierPermille);
                case RelicCatalog.Seal: return Number(DrawGuarantee(0));
                case RelicCatalog.Glass: return AutoDynamiteUnlocked ? Number((decimal)DynamiteIntervalSeconds) : null;
                case RelicCatalog.Ember: return AutoDynamiteUnlocked ? Number((decimal)DynamiteRadiusMeters) : null;
                case RelicCatalog.Heart: return "0";
                case RelicCatalog.Satchel:
                case RelicCatalog.Star:
                    // Only show a concrete crew stat if it describes every hired worker.
                    string shared = null;
                    foreach (var worker in Crew.Workers)
                    {
                        string value = id == RelicCatalog.Satchel ? Capacity(worker) : Size(worker);
                        if (shared != null && shared != value) return null;
                        shared = value;
                    }
                    return shared;
                default: return null;
            }
        }

        internal RelicState[] CaptureRelics()
        {
            if (!StageRules) return null;
            var saved = new RelicState[Relics.Length];
            for (int i = 0; i < saved.Length; ++i) saved[i] = Relics[i].Copy();
            return saved;
        }

        // Each ID gets an independent stream. Old saves keep every known find;
        // only their undiscovered stage-assigned sites need to be rolled again.
        internal void RestoreRelics(RelicState[] saved, ulong siteSeed)
        {
            if (!StageRules) return;
            RelicSeed = siteSeed != 0 ? siteSeed : Seed != 0 ? Seed : 0x52454C49UL;
            Array.Clear(Relics, 0, Relics.Length);
            pendingRelicCount = 0;
            relicNotices = 0;
            if (saved != null)
            {
                foreach (RelicState entry in saved)
                {
                    if (entry == null || (uint)entry.Id >= (uint)Relics.Length || entry.BuriedY >= 0) continue;
                    if (siteSeed == 0 && !entry.Revealed && !entry.Owned) continue;
                    RelicState r = entry.Copy();
                    r.Revealed |= r.Owned;
                    Relics[r.Id] = r;
                }
                // Normalize only the final copy of each ID. Duplicate or sparse ranks
                // must not hide another receipt, resurrect ownership or cause overflow.
                var receipts = new List<RelicState>();
                foreach (var r in Relics)
                {
                    if (r == null) continue;
                    if (!r.Owned || r.PendingOrder <= 0)
                    {
                        r.ClearReceipt();
                        continue;
                    }
                    if (!ReceiptNumber(r.ValueBefore) || !ReceiptNumber(r.ValueAfter))
                        r.ValueBefore = r.ValueAfter = null;
                    receipts.Add(r);
                }
                receipts.Sort((a, b) => a.PendingOrder != b.PendingOrder
                    ? a.PendingOrder.CompareTo(b.PendingOrder) : a.Id.CompareTo(b.Id));
                foreach (var r in receipts) r.PendingOrder = ++pendingRelicCount;
            }

            EnsureRelicGround();
            Mining.Relics = Relics;
        }

        private static bool ReceiptNumber(string s) =>
            decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _) ||
            System.Numerics.BigInteger.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out _);

        // The world has no horizontal edge. Sample around the starting shaft,
        // all the way to the reservoir, without depth bands or rarity restrictions.
        private RelicState RollSite(int id, int depth)
        {
            const int halfWidth = 20 * WorldConstants.CellsPerMeter;
            var rng = new DeterministicRandom(DMath.Hash2(id, 0x52454C49, RelicSeed));
            var r = new RelicState { Id = id };
            for (int attempt = 0; attempt < 128; ++attempt)
            {
                r.BuriedX = 540 + rng.Range(-halfWidth, halfWidth + 1);
                r.BuriedY = -rng.Range(1, depth + 1);
                if (ValidRelicGround(r, r.BuriedX, r.BuriedY)) break;
            }
            return r;
        }

        // Only a missing or physically destroyed site needs repair. Excavating
        // a sales post must never reveal a relic or reroll the rest of the mine.
        private void EnsureRelicGround()
        {
            int depth = Math.Max(1, (int)Math.Round(Defs.Balance.oilFieldDepthMeters * WorldConstants.CellsPerMeter));
            for (int i = 0; i < Relics.Length; ++i)
            {
                RelicState r = Relics[i] ?? (Relics[i] = RollSite(i, depth));
                if (r.Revealed) continue;
                long y = Math.Max(-depth, Math.Min(-1L, r.BuriedY));
                long x = r.BuriedX;
                for (int n = 1; !ValidRelicGround(r, x, y); ++n)
                {
                    // Alternate sides in half-metre steps. Widen the search past even a cleared mine.
                    x = r.BuriedX + (n % 2 == 0 ? -1L : 1L) * ((n + 1L) / 2L) * (WorldConstants.CellsPerMeter / 2);
                }
                r.X = r.BuriedX = x;
                r.Y = r.BuriedY = y;
            }
        }

        private bool ValidRelicGround(RelicState r, long x, long y)
        {
            if (Mining.IsProtected(x, y)) return false;
            for (int i = 0; i < Relics.Length; ++i)
            {
                RelicState other = Relics[i];
                if (other == null || other == r) continue;
                // Keep neighbouring discovery radii from overlapping.
                const long gap = 2 * RelicProbe.PickRadius;
                long dx = x - other.BuriedX, dy = y - other.BuriedY;
                if (dx * dx + dy * dy <= gap * gap) return false;
            }
            // Avoid synchronously generating a full chunk at every depth on startup.
            byte material = Terrain.IsModified(ChunkCoord.FromCell(x, y)) ? Terrain.GetMaterial(x, y) : Generator.MaterialAt(x, y);
            return material != WorldConstants.Air && Defs.Materials.Get(material).Hardness < 99 && !Generator.NextToMelt(x, y);
        }
    }

    /// <summary>Reject unrelated sites once per strike. No cell lists, per-cell allocations or polling the terrain.</summary>
    internal struct RelicProbe
    {
        internal const long PickRadius = 10L * WorldConstants.CellsPerMeter;
        private readonly RelicState[] sites;
        private readonly long radius;
        private int first;
        private readonly int end;

        internal bool Active => first < end;

        internal RelicProbe(RelicState[] sites, bool playerPick, long x0, long y0, long x1, long y1)
        {
            this.sites = sites;
            radius = playerPick ? PickRadius : 0L;
            first = end = 0;
            if (sites == null) return;
            for (int i = 0; i < sites.Length; ++i)
            {
                RelicState r = sites[i];
                if (r.Revealed || x0 > r.X + radius || x1 < r.X - radius || y0 > r.Y + radius || y1 < r.Y - radius) continue;
                if (end == 0) first = i;
                end = i + 1;
            }
        }

        internal void Removed(long x, long y)
        {
            for (int i = first; i < end; ++i)
            {
                RelicState r = sites[i];
                if (r.Revealed) continue;
                long dx = x - r.X, dy = y - r.Y;
                if (dx * dx + dy * dy > radius * radius) continue;
                r.X = x;
                r.Y = y;
                r.Revealed = true;
            }
            while (first < end && sites[first].Revealed) ++first;
        }
    }
}
