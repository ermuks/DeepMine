using System;
using System.Numerics;

namespace DeepMine
{
    public sealed partial class GameWorld
    {
        public void OnStrikeCompleted(Agent a, MiningShape shape, StrikeResult r)
        {
            if (r == null || r.DirectFindResolved)
            { return; }
            int previousFind = FindSerial;
            OnExploreStrike(a, shape, r);
            bool discovery = r.PendingFind && FindSerial != previousFind;
            if (r.PendingFind && !discovery)
            {
                // If a protected or changed face prevented the find, keep
                // the ordinary material actually mined instead.
                for (int i = 1; i < r.ByMaterial.Length; i++)
                    if (r.ByMaterial[i] > 0)
                        a.Backpack.Add((byte)i,r.ByMaterial[i],Defs.Materials.Get((byte)i).MassGrams);
            }
            r.PendingFind = false;
            if (ContinuousMining) ChargeAutoMining(a, r);
            if (stage != null && a.IsPlayer && r.Removed > 0 && r.MinCellY < StageDeepCellY)
                Crew.Colony.NotePlayerLead(a);
            NoteStageStrike(shape, r);
            if (stage != null && r.Removed > 0)
            {
                OnColonyStrike(a, shape, r);
                OnCrewStrike(a, shape, r);
                // Where someone stood and took ground: the crew's work front (workers out of work near them walk there).
                Crew.NoteWorkFront(a.Motor.Nx, a.Motor.Ny);
                if (a is WorkerAgent worker)
                {
                    RecordGearStrike(worker, shape, r);
                    worker.ShiftMinedGrams+=r.MassAdded;
                    Crew.Colony.NoteStrike(worker);
                }
            }
            a.LifetimeCellsMined += r.Removed;
            if (!a.IsPlayer && r.LevelBlocked > 0)
            {
                // A worker's HardBlocked is only foundations and bridges now: buying crew power would not help, so the
                // "too hard" hint stays quiet and the level count is kept apart (WP2b routes it).
                CrewLevelBlockedTotal += r.LevelBlocked;
                if (r.Removed == 0)
                {
                    CrewLevelBlockedStrikes++;
                }
            }
            if (r.Removed > 0)
            {
                // Thin walls and loose bits the strike left behind go with it.
                long bx0;
                long by0;
                long bx1;
                long by1;
                shape.Bounds(out bx0, out by0, out bx1, out by1);
                long beforeSweep = a.Backpack.MassGrams;
                a.LifetimeCellsMined += Mining.Sweep(bx0, by0, bx1, by1, a.Gate, discovery ? null : a.Backpack, committed: StageRules,
                    directPickaxe: a.IsPlayer && a.ToolId == "pickaxe", payout: discovery ? r : null,
                    preserveMelt: StageRules && !a.IsPlayer && Generator.MagmaEnabled &&
                        by0 - Math.Max(Mining.SweepMarginCells, Mining.SweepThinCells + 2) - 1 <= -Generator.MagmaMinDepthCells
                        ? Generator.MagmaMaterial : WorldConstants.Air);
                // Sweep puts loose ore directly into the bag, outside the strike result.
                // Count only this strike's gain so carried cargo cannot inflate a new day.
                if (OnShift && a is WorkerAgent miner)
                {
                    var row = ShiftRow(miner);
                    if (row != null) row.minedGrams += r.MassAdded + (a.Backpack.MassGrams - beforeSweep);
                }
                RecordMiningDepth((bx0 + bx1) / 2, r.MinCellY);
                if (discovery)
                {
                    // The primary cut, bonus cuts and loose ore were accumulated
                    // in the strike instead of the bag. Commit the entire hit once.
                    SaleReceipt receipt;
                    if (ContinuousMining)
                    {
                        receipt = Sales.Consignment(r.ByMaterial, SellMultiplierPermille);
                        foreach (var line in receipt.Lines)
                            a.Backpack.Add(line.Key, line.Value, Defs.Materials.Get(line.Key).MassGrams);
                        r.PackedFind = true;
                    }
                    else
                    {
                        receipt = SettleImpact(r);
                        r.InstantPaid = true;
                    }
                    r.InstantCents = receipt.TotalCents;
                    VeinPaid?.Invoke((shape.CenterX+.5)*WorldConstants.CellSize,
                        (shape.CenterY+.5)*WorldConstants.CellSize,receipt);
                }
            }
            if (r.BestMaterial != 0)
            {
                MaterialDef best = Defs.Materials.Get(r.BestMaterial);
                if (best != null && best.IsRare)
                {
                    a.LastRareFindTime = Clock.SimTime;
                    a.Mood.mood = Math.Min(100f, a.Mood.mood + 15f);
                    WorkerAgent wa = a as WorkerAgent;
                    if (wa != null)
                    {
                        Dialogue.InjectEvent("rare_find", wa);
                    }
                }
            }
            if (Struck != null)
            {
                Struck(a, shape, r);
            }
        }

        private void RecordMiningDepth(long x, long y)
        {
            if (y >= 0 || -y <= MaxMinedDepthCells) return;
            MaxMinedDepthCells = -y;
            FrontCellX = x;
            HasFront = true;
            if (!StageRules && !OilFieldReached && MaxMinedDepthCells >= (long)Math.Round(Defs.Balance.oilFieldDepthMeters * WorldConstants.CellsPerMeter))
            {
                OnOilFieldReached();
            }
        }

        public BigInteger MarketUnitPrice(byte id) => Market.PerKg(id, SellMultiplierPermille, WorkshopScale);
        public BigInteger MarketQuote(byte id = 0) => Market.Quote(id, SellMultiplierPermille);

        public BigInteger MarketQuoteAtPar() => Market.QuoteAtPar(SellMultiplierPermille);
        public BigInteger SellStockAtPar() => SellStock(0, true);
        public BigInteger SellStock(byte id = 0) => SellStock(id, false);

        private BigInteger SellStock(byte id, bool onlyAtPar)
        {
            if (!ContinuousMining || StagePhase != StagePhase.Hub) return BigInteger.Zero;
            var trade = Market.Checkout(id, SellMultiplierPermille, onlyAtPar);
            if (trade.CellsSold <= 0) return BigInteger.Zero;
            ++Sales.SalesCount;
            Wallet.Earn(trade.TotalCents);
            StageEarnedCents = Wallet.LifetimeEarnedCents - stageEarnedAtStart;
            CountOilSold(trade);
            return trade.TotalCents;
        }

        // Remote blasts (and legacy payouts) do not credit an in-person haul.
        private SaleReceipt SettleImpact(StrikeResult strike)
        {
            if (ContinuousMining)
            {
                var cargo = Sales.Consignment(strike.ByMaterial, SellMultiplierPermille);
                Market.Deposit(cargo);
                RecordShiftDeposit(cargo);
                return cargo;
            }
            var paid = Sales.PayImpact(strike, SellMultiplierPermille);
            RecordMiningIncome(paid);
            return paid;
        }

        // Historical campaign replays settle on delivery and retain the old ledger.
        internal BigInteger PendingHeartSales;
        private void RecordMiningIncome(SaleReceipt receipt)
        {
            if (StageRules && MineRunning && !HasRelic(RelicCatalog.Heart))
                PendingHeartSales += receipt.TotalCents;
            CountOilSold(receipt);
        }

        public SaleReceipt SellBackpack(Agent a, Facility f)
        {
            // Recheck at the end of the unload animation. The post can move
            // while a delivery is in progress. Never empty the bag remotely.
            if (ContinuousMining && a.IsPlayer && (StagePhase != StagePhase.Running || DispatchOnly ||
                a.StageHidden || a.StageOut || ReturningToPost || f == null ||
                Facilities.SalePointAtFoot(a.Motor.X, a.Motor.Y) != f))
                return new SaleReceipt();
            SaleReceipt r = ContinuousMining ? Sales.Unload(a.Backpack, SellMultiplierPermille)
                : Sales.SellAll(a.Backpack, SellMultiplierPermille);
            WorkerAgent wa = a as WorkerAgent;
            int previousHauls = wa?.CartHauls ?? 0;
            if (ContinuousMining) Market.Deposit(r);
            if (StageRules && r.CellsSold > 0)
            {
                OnColonySale(a, r, f);
                OnCrewSale(a, r);
                RecoverParts(a, r);
            }
            if (ContinuousMining) RecordShiftDeposit(r, wa, wa != null && wa.CartHauls > previousHauls);
            else RecordMiningIncome(r);
            if (wa != null && r.CellsSold > 0 && stage == null)
            {
                // The only XP source: a worker's own confirmed sale (the backpack was emptied and paid in SellAll).
                SaleXp sx = Progression.ApplySale(wa, r);
                if (sx.MaxQualifiedTier > 0)
                {
                    // A tier reached while employed, sold: its recruit stage opens (D9 N11; max, never lowered).
                    Recruitment.RaiseStage(Defs.Progression.RecruitStageOfTier(sx.MaxQualifiedTier), Clock.SimTime);
                }
            }
            a.LastReturnTime = Clock.SimTime;
            if (f != null)
            {
                f.lastSaleAt = Clock.SimTime;
            }
            a.Mood.thirst = Math.Max(0f, a.Mood.thirst - 50f);
            if (Sold != null)
            {
                Sold(a, r, f);
            }
            return r;
        }

        public bool OilFieldReached
        {
            get { return OilFieldReachedAt >= 0; }
        }

        private void OnOilFieldReached()
        {
            OilFieldReachedAt = Clock.SimTime;
            RaiseToast("toast.oil_field", null);
            if (OilFieldReachedEvent != null)
            {
                OilFieldReachedEvent();
            }
        }

        /// <summary>Oil field cells in a sale (read from the receipt's lines: no allocation); the first crude oil sold is the milestone.</summary>
        private void CountOilSold(SaleReceipt r)
        {
            if (crudeId == 255)
            {
                byte id;
                crudeId = Defs.Materials.TryIdOf("CrudeOil", out id) ? id : (byte)254;
                shaleId = Defs.Materials.TryIdOf("OilShale", out id) ? id : (byte)254;
            }
            for (int i = 0; i < r.Lines.Count; i++)
            {
                byte m = r.Lines[i].Key;
                if (m == crudeId)
                {
                    CrudeCellsSold += r.Lines[i].Value;
                    OilCellsSold += r.Lines[i].Value;
                }
                else if (m == shaleId)
                {
                    OilCellsSold += r.Lines[i].Value;
                }
            }
            if (OilFirstSoldAt < 0 && CrudeCellsSold > 0)
            {
                OilFirstSoldAt = Clock.SimTime;
                RaiseToast("toast.oil_sold", null);
                if (OilSoldEvent != null)
                {
                    OilSoldEvent();
                }
            }
        }
    }
}
