using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepMine
{
    /// <summary>One permanent find per ID. FindAtCm is independent of terrain position.</summary>
    [Serializable]
    public sealed class RelicState
    {
        public int Id;
        public int FindAtCm;
        public long BuriedX, BuriedY; // Legacy save records only.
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
        // Existing campaign probes subscribe to this hook. No pickup credits cash.
        public event Action<System.Numerics.BigInteger> RelicBonusPaid { add { } remove { } }

        // Run after this tick's removals and sales, before checking for the
        // end of a shift. The terrain probe must never mutate mining stats.
        internal void ClaimRevealedRelics(bool notify = true)
        {
            if (!StageRules) return;
            for (int i = 0; i < Relics.Length; ++i)
            {
                var site = Relics[i];
                if (site == null || !site.Revealed || site.Owned) continue;
                CollectRelic(i, notify);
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

        public bool CollectRelic(int id) => CollectRelic(id, true);

        private bool CollectRelic(int id, bool notify)
        {
            if (!StageRules || (uint)id >= (uint)Relics.Length) return false;
            RelicState r = Relics[id];
            if (r == null || !r.Revealed || r.Owned) return false;
            r.ValueBefore = RelicReceiptValue(id);
            r.Owned = true;
            ApplyRelic(id);
            r.ValueAfter = RelicReceiptValue(id);
            if (r.ValueBefore == null || r.ValueAfter == null)
                r.ValueBefore = r.ValueAfter = null;
            r.PendingOrder = ++pendingRelicCount;
            if (notify) relicNotices |= 1 << id;
            if (r.FindAtCm == nextFindCm) RefreshNextRelic();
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
                case RelicCatalog.Heart:
                case RelicCatalog.Scales: return Number(SellMultiplierPermille);
                case RelicCatalog.Seal: return Number(DrawGuarantee(0));
                case RelicCatalog.Glass: return AutoDynamiteUnlocked ? Number((decimal)DynamiteIntervalSeconds) : null;
                case RelicCatalog.Ember: return AutoDynamiteUnlocked ? Number((decimal)DynamiteRadiusMeters) : null;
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

        internal void RestoreRelics(RelicState[] saved, ulong siteSeed, long depthY = 0, long extraCells = 0)
        {
            if (!StageRules) return;
            RelicSeed = siteSeed != 0 ? siteSeed : Seed != 0 ? Seed : 0x52454C49UL;
            reservoirCm = Math.Max(1, (int)Math.Round(Defs.Balance.oilFieldDepthMeters * WorldConstants.CellsPerMeter));
            RelicMinedCm = (int)-Math.Max(-reservoirCm, Math.Min(0, depthY));
            RelicExtraCells = Math.Max(0, Math.Min((long)reservoirCm * WorldConstants.CellsPerMeter, extraCells));
            Array.Clear(Relics, 0, Relics.Length);
            pendingRelicCount = 0;
            relicNotices = 0;
            if (saved != null)
            {
                foreach (RelicState entry in saved)
                {
                    if (entry == null || (uint)entry.Id >= (uint)Relics.Length) continue;
                    RelicState r = entry.Copy();
                    r.Revealed |= r.Owned;
                    if (!r.Revealed && (r.FindAtCm <= ExcavatedCm || r.FindAtCm > reservoirCm * 2))
                        r.FindAtCm = 0;
                    if (r.FindAtCm == 0 && r.Owned) r.ClearReceipt(); // Old values described pre-market bonuses.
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

            for (int i = 0; i < Relics.Length; ++i)
                Relics[i] ??= new RelicState { Id = i };
            PlanRelics();
            Mining.RockMined = OnRockMined;
        }

        private static bool ReceiptNumber(string s) =>
            decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _) ||
            System.Numerics.BigInteger.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out _);

        private int reservoirCm;
        private int nextFindCm;
        internal int RelicMinedCm { get; private set; }
        // Pre-migration saves and a final cave crossing can leave finds beyond
        // the deepest actual cut. Only new rock removed after reaching oil counts
        // toward these, at a reference tunnel width of one metre.
        internal long RelicExtraCells { get; private set; }
        private int ExcavatedCm => RelicMinedCm + (int)(RelicExtraCells / WorldConstants.CellsPerMeter);

        public bool NextRelicSignal(out int metres)
        {
            metres = 0;
            if (!StageRules || nextFindCm == int.MaxValue || SurveyRadius <= 0) return false;
            int left = nextFindCm - ExcavatedCm;
            if (left <= 0 || left > SurveyRadius * WorldConstants.CellsPerMeter) return false;
            metres = (left + WorldConstants.CellsPerMeter - 1) / WorldConstants.CellsPerMeter;
            return true;
        }

        private void PlanRelics()
        {
            var hidden = new List<RelicState>();
            foreach (var r in Relics)
                if (!r.Revealed && r.FindAtCm <= 0) hidden.Add(r);

            // An independent shuffled bag and a jittered point in each stratum.
            // Keep a small gap at both edges so two adjacent awards cannot coincide.
            var rng = new DeterministicRandom(DMath.Hash2(0x52454C49, hidden.Count, RelicSeed));
            for (int i = hidden.Count - 1; i > 0; --i)
            {
                int j = rng.Range(0, i + 1);
                (hidden[i], hidden[j]) = (hidden[j], hidden[i]);
            }
            int room = Math.Max(reservoirCm - RelicMinedCm, hidden.Count * 5 * WorldConstants.CellsPerMeter);
            for (int i = 0; i < hidden.Count; ++i)
            {
                int begin = room * i / hidden.Count, end = room * (i + 1) / hidden.Count;
                int gap = Math.Max(1, (end - begin) / 10);
                hidden[i].FindAtCm = RelicMinedCm + rng.Range(begin + gap, end - gap + 1);
            }
            RefreshNextRelic();
        }

        private void RefreshNextRelic()
        {
            nextFindCm = int.MaxValue;
            foreach (var r in Relics)
                if (!r.Revealed && r.FindAtCm < nextFindCm) nextFindCm = r.FindAtCm;
        }

        // MiningService only reports actual removals, never camera movement, cave
        // crossings, tool reach, empty strikes, depots or world-generation carves.
        private void OnRockMined(long y, int count)
        {
            if (nextFindCm == int.MaxValue || y >= 0 || count <= 0 || !MineRunning) return;
            if (OilFieldReached || RelicMinedCm >= reservoirCm)
                RelicExtraCells += count;
            else if (-y > RelicMinedCm)
                RelicMinedCm = (int)Math.Min(reservoirCm, -y);
            else return;
            int now = ExcavatedCm;
            if (now < nextFindCm) return;
            foreach (var r in Relics)
            {
                if (r.Revealed || r.FindAtCm > now) continue;
                r.Revealed = true;
                r.Y = y;
            }
            RefreshNextRelic();
        }
    }
}
