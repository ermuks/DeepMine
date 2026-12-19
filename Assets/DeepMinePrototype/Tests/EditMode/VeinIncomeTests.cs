using System.Numerics;
using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public class VeinIncomeTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void AFracturePaysOnlyItsOwnRockEvenBesideMatchingCargo(bool sliced)
        {
            var w = TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("economy.sell", 2);
            var p = w.Player;
            var bag = p.Backpack;
            var soil = w.Defs.Materials.IdOf("Soil");
            bag.Add(soil, 17, w.Defs.Materials.Get(soil).MassGrams);
            long grams = bag.MassGrams;
            bag.CapacityGrams = grams + 1;
            var cargo = (long[])bag.Counts.Clone();
            var oldValue = w.Sales.Quote(bag, w.SellMultiplierPermille);
            var balance = w.Wallet.BalanceCents;
            var lifetime = w.Wallet.LifetimeEarnedCents;
            var hauls = w.ColonyHauls;
            var sales = w.Sales.SalesCount;
            SaleReceipt receipt = null;
            int payments = 0;
            w.VeinPaid += (x, y, r) => { payments++; receipt = r; };
            var shape = MiningShape.Make(MiningShapeType.Blob, 16, 2, 556, -17, 0, -1);
            w.PlanExploreStrike(p, shape);
            Assert.AreEqual(FindKind.Seam, w.ExploreAimFind(shape).Kind);
            var hit = new StrikeResult(w.Defs.Materials.Count);
            if (sliced)
            {
                var job = w.Mining.BeginJob(shape, p.Gate, bag, hit, true, true);
                int steps = 0;
                while (!w.Mining.StepJob(job, 16))
                {
                    Assert.Less(++steps, 200);
                    Assert.Zero(payments);
                    Assert.AreEqual(balance, w.Wallet.BalanceCents);
                    CollectionAssert.AreEqual(cargo, bag.Counts);
                }
                Assert.Positive(steps);
            }
            else w.Mining.Strike(shape, p.Gate, bag, hit, true, true);
            w.OnStrikeCompleted(p, shape, hit);
            Assert.AreEqual(1, payments);
            Assert.IsTrue(hit.InstantPaid);
            Assert.Positive(w.Exploration.BonusCells);
            Assert.AreEqual(w.Mining.TotalCellsMined + w.Mining.TotalCellsSwept, receipt.CellsSold);
            Assert.AreEqual(hit.MassAdded, receipt.GramsSold);
            BigInteger expected = 0;
            long cells = 0;
            foreach (var line in receipt.Lines)
            {
                cells += line.Value;
                expected += SaleService.PriceOf(w.Defs.Materials.Get(line.Key), line.Value, w.SellMultiplierPermille);
            }
            Assert.AreEqual(hit.Removed, cells);
            Assert.Greater(expected, BigInteger.Zero);
            Assert.AreEqual(expected, hit.InstantCents);
            Assert.AreEqual(expected, receipt.TotalCents);
            Assert.AreEqual(expected, w.Wallet.LifetimeEarnedCents - lifetime);
            Assert.AreEqual(balance + expected, w.Wallet.BalanceCents);
            w.Tick(1f / 60f); // Stage totals refresh at the end of the simulation tick.
            Assert.AreEqual(expected, w.StageEarnedCents);
            Assert.AreEqual(hauls, w.ColonyHauls);
            Assert.AreEqual(sales, w.Sales.SalesCount);
            Assert.AreEqual(grams, bag.MassGrams);
            CollectionAssert.AreEqual(cargo, bag.Counts);
            w.OnStrikeCompleted(p, shape, hit);
            Assert.AreEqual(balance + expected, w.Wallet.BalanceCents);
            var save = SaveSystem.Capture(w, new SettingsSave());
            Assert.AreEqual(expected.ToString(), save.pendingHeartSales);
            var copy = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(copy, save);
            Assert.AreEqual(balance + expected, copy.Wallet.BalanceCents);
            Assert.AreEqual(oldValue, w.SellBackpack(p, w.StageSalePoint).TotalCents);
            Assert.AreEqual(balance + expected + oldValue, w.Wallet.BalanceCents);
            Assert.AreEqual(1, payments);
            Assert.AreEqual(sales + 1, w.Sales.SalesCount);

            // The reusable result must not carry a payout into a miss or an ordinary strike.
            w.PlanExploreStrike(p, shape);
            w.Mining.Strike(shape, p.Gate, bag, hit, true, true);
            w.OnStrikeCompleted(p, shape, hit);
            Assert.Zero(hit.Removed);
            Assert.IsFalse(hit.InstantPaid);
            Assert.AreEqual(BigInteger.Zero, hit.InstantCents);
            shape = MiningShape.Make(MiningShapeType.Blob, 16, 2, 1200, -70, 0, -1);
            w.PlanExploreStrike(p, shape);
            Assert.AreEqual(FindKind.None, w.ExploreAimFind(shape).Kind);
            w.Mining.Strike(shape, p.Gate, bag, hit, true, true);
            w.OnStrikeCompleted(p, shape, hit);
            Assert.Greater(bag.MassGrams, bag.CapacityGrams);
            Assert.IsFalse(hit.InstantPaid);
            Assert.AreEqual(1, payments);
            Assert.AreEqual(balance + expected + oldValue, w.Wallet.BalanceCents);
        }
    }
}
