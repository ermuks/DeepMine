using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace DeepMine
{
    // Snapshot identifiers and names survive changes to the roster. The two
    // masses describe different work on the same ore and must never be added.
    [Serializable]
    public sealed class ShiftWorkerData
    {
        public int serial, handoffs, deliveries, masteryBefore, masteryAfter;
        public string nameKo, nameEn;
        public long minedGrams, depositedGrams, cartGrams;
        public bool cartDriver;

        internal ShiftWorkerData Copy() => (ShiftWorkerData)MemberwiseClone();
    }

    [Serializable]
    public sealed class ShiftLedgerData
    {
        public bool closed;
        public double startMeters, endMeters;
        public int startRelics, newRelics;
        public long depositedGrams;
        public long[] cells;
        public string premium, closing;
        public ShiftWorkerData[] workers;

        public BigInteger ClosingCents => ReadCents(closing);

        internal static BigInteger ReadCents(string cents) =>
            BigInteger.TryParse(cents, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? value : BigInteger.Zero;

        internal ShiftLedgerData Copy()
        {
            var snapshot = (ShiftLedgerData)MemberwiseClone();
            snapshot.cells = (long[])cells.Clone();
            snapshot.workers = Array.ConvertAll(workers, row => row.Copy());
            return snapshot;
        }
    }

    public sealed partial class GameWorld
    {
        public ShiftLedgerData ShiftLedger { get; private set; }
        private readonly Dictionary<int, ShiftWorkerData> shiftRows = new Dictionary<int, ShiftWorkerData>();

        internal ShiftLedgerData CaptureShiftLedger() => ShiftLedger?.Copy();

        internal void RestoreShiftLedger(ShiftLedgerData data)
        {
            shiftRows.Clear();
            ShiftLedger = null;
            // Unity may supply an empty nested object when reading an older save.
            if (data?.cells == null || data.cells.Length == 0 || data.workers == null ||
                Array.Exists(data.workers, row => row == null)) return;
            ShiftLedger = data.Copy();
            if (ShiftLedger.cells.Length != Defs.Materials.Count)
                Array.Resize(ref ShiftLedger.cells, Defs.Materials.Count);
            foreach (var row in ShiftLedger.workers) shiftRows[row.serial] = row;
        }

        internal void BeginShiftLedger()
        {
            shiftRows.Clear();
            ShiftLedger = new ShiftLedgerData {
                startMeters = StageDeepMeters, startRelics = RelicCount,
                cells = new long[Defs.Materials.Count], workers = Array.Empty<ShiftWorkerData>()
            };
            foreach (var worker in Crew.Workers) ShiftRow(worker);
        }

        // Lazy insertion handles hiring while the crew is already in the mine.
        private ShiftWorkerData ShiftRow(WorkerAgent worker)
        {
            if (ShiftLedger == null || ShiftLedger.closed || worker?.Resume == null) return null;
            int serial = worker.Resume.serial;
            if (!shiftRows.TryGetValue(serial, out var row))
            {
                int mastery = CrewMastery(worker.Resume);
                row = new ShiftWorkerData {
                    serial = serial, nameKo = worker.NameKo, nameEn = worker.NameEn,
                    masteryBefore = mastery, masteryAfter = mastery
                };
                shiftRows.Add(serial, row);
                int index = ShiftLedger.workers.Length;
                Array.Resize(ref ShiftLedger.workers, index + 1);
                ShiftLedger.workers[index] = row;
            }
            row.cartDriver |= worker.IsCartDriver;
            return row;
        }

        // Record only market deposits. Handoffs, sales of carried-over stock
        // and cargo still on the road cannot inflate today's consignment.
        private void RecordShiftDeposit(SaleReceipt receipt, WorkerAgent worker = null, bool hauled = false)
        {
            var ledger = ShiftLedger;
            if (ledger == null || ledger.closed || receipt.CellsSold <= 0) return;
            long grams = 0;
            foreach (var line in receipt.Lines)
            {
                var material = Defs.Materials.Get(line.Key);
                if (line.Key == 0 || material == null || material.SellCents <= 0) continue;
                ledger.cells[line.Key] += line.Value;
                grams += line.Value * material.MassGrams;
            }
            ledger.depositedGrams += grams;
            var row = ShiftRow(worker);
            if (row == null) return;
            ++row.deliveries;
            row.depositedGrams += grams;
            if (hauled) row.cartGrams += grams;
        }

        private void RecordShiftPremium(BigInteger amount)
        {
            if (ShiftLedger == null || ShiftLedger.closed) return;
            ShiftLedger.premium = (ShiftLedgerData.ReadCents(ShiftLedger.premium) + amount)
                .ToString(CultureInfo.InvariantCulture);
        }

        internal void CloseShiftLedger()
        {
            var ledger = ShiftLedger;
            if (ledger == null || ledger.closed) return;
            ledger.endMeters = StageDeepMeters;
            ledger.newRelics = Math.Max(0, RelicCount - ledger.startRelics);
            // Estimate values the day's receipts at one closing quote, using
            // normal per-material rounding. Nothing here touches cash or stock.
            var batch = new Backpack(ledger.cells.Length, long.MaxValue);
            Array.Copy(ledger.cells, batch.Counts, ledger.cells.Length);
            var quote = Market.Estimate(batch, SellMultiplierPermille) + ShiftLedgerData.ReadCents(ledger.premium);
            ledger.closing = quote.ToString(CultureInfo.InvariantCulture);
            // Highlight changes without ranking miners against cart drivers.
            Array.Sort(ledger.workers, (a, b) => {
                int order = (b.masteryAfter > b.masteryBefore).CompareTo(a.masteryAfter > a.masteryBefore);
                if (order != 0) return order;
                order = Worked(b).CompareTo(Worked(a));
                return order != 0 ? order : a.serial.CompareTo(b.serial);
            });
            ledger.closed = true;
        }

        private static bool Worked(ShiftWorkerData row) =>
            row.minedGrams > 0 || row.handoffs > 0 || row.depositedGrams > 0;
    }
}
