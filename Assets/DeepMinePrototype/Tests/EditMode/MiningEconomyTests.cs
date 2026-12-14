using System.Numerics;
using NUnit.Framework;

namespace DeepMine.Tests
{
    public class MiningTests
    {
        private static MiningShape Square(int size, long x, long y)
        {
            return MiningShape.Make(MiningShapeType.Square, size, 1, x, y, 1f, 0f);
        }

        [Test]
        public void SingleCellStrikeRemovesExactlyOneCell()
        {
            GameWorld w = TestWorlds.New();
            Backpack bag = new Backpack(w.Defs.Materials.Count, 100000);
            byte mat = w.Terrain.GetMaterial(1010, -1);
            StrikeResult r = w.Mining.Strike(Square(1, 1010, -1), 3, bag, new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(1, r.Removed);
            Assert.AreEqual(1, bag.Counts[mat]);
            Assert.AreEqual(w.Defs.Materials.Get(mat).MassGrams, bag.MassGrams);
            Assert.IsFalse(w.Terrain.IsSolid(1010, -1));
            Assert.IsTrue(w.Terrain.IsSolid(11, -1));
            Assert.IsTrue(w.Terrain.IsSolid(1010, -2));
        }

        [Test]
        public void SameCellTwiceIsPaidOnce()
        {
            GameWorld w = TestWorlds.New();
            Backpack a = new Backpack(w.Defs.Materials.Count, 100000);
            Backpack b = new Backpack(w.Defs.Materials.Count, 100000);
            StrikeResult r1 = w.Mining.Strike(Square(1, 1020, -5), 3, a, new StrikeResult(w.Defs.Materials.Count));
            StrikeResult r2 = w.Mining.Strike(Square(1, 1020, -5), 3, b, new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(1, r1.Removed);
            Assert.AreEqual(0, r2.Removed);
            Assert.AreEqual(0, b.TotalCells);
            Assert.AreEqual(1, a.TotalCells + b.TotalCells);
        }

        [Test]
        public void OnlyCellsThatFitAreRemoved()
        {
            GameWorld w = TestWorlds.New();
            byte soil = w.Defs.Materials.IdOf("Soil");
            long mass = w.Defs.Materials.Get(soil).MassGrams;
            Backpack bag = new Backpack(w.Defs.Materials.Count, mass * 2 + 10);
            long before = TestWorlds.SolidCount(w, 1047, -10, 1053, -4);
            StrikeResult r = w.Mining.Strike(Square(7, 1050, -7), 3, bag, new StrikeResult(w.Defs.Materials.Count));
            long after = TestWorlds.SolidCount(w, 1047, -10, 1053, -4);
            Assert.AreEqual(bag.TotalCells, before - after, "removed cells == cells in backpack (nothing lost)");
            Assert.LessOrEqual(bag.MassGrams, bag.CapacityGrams);
            Assert.Greater(r.CapacityBlocked, 0);
            Assert.AreEqual(r.Removed, (int)(before - after));
        }

        [Test]
        public void HardCellsNeedPower()
        {
            GameWorld w = TestWorlds.New();
            Backpack bag = new Backpack(w.Defs.Materials.Count, 100000);
            StrikeResult r = w.Mining.Strike(Square(3, 0, -30), 0, bag, new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(0, r.Removed);
            Assert.AreEqual(9, r.HardBlocked);
            Assert.IsTrue(w.Terrain.IsSolid(0, -30));
        }

        [Test]
        public void StrikeAcrossNegativeChunkBoundary()
        {
            GameWorld w = TestWorlds.New();
            Backpack bag = new Backpack(w.Defs.Materials.Count, 10000000);
            StrikeResult r = w.Mining.Strike(Square(5, 0, -256), 3, bag, new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(25, r.Removed);
            for (long y = -258; y <= -254; y++)
            {
                for (long x = -2; x <= 2; x++)
                {
                    Assert.IsFalse(w.Terrain.IsSolid(x, y), "cell " + x + "," + y);
                }
            }
            Assert.IsTrue(w.Terrain.IsSolid(-3, -256));
            Assert.IsTrue(w.Terrain.IsSolid(3, -256));
            Assert.IsTrue(w.Terrain.IsModified(new ChunkCoord(-1, -2)));
            Assert.IsTrue(w.Terrain.IsModified(new ChunkCoord(0, -1)));
        }

        [Test]
        public void LargeCircleJobMatchesBruteForceCountsAndNeverPaysTwice()
        {
            GameWorld w = TestWorlds.New();
            int radius = 700;
            long cx = -3000;
            long cy = -1500;
            MiningShape shape = MiningShape.Make(MiningShapeType.Circle, radius, 1, cx, cy, 1f, 0f);
            Assert.IsTrue(w.Mining.NeedsJob(shape));
            int matCount = w.Defs.Materials.Count;
            long[] expected = new long[matCount];
            long expectedTotal = 0;
            long minX;
            long minY;
            long maxX;
            long maxY;
            shape.Bounds(out minX, out minY, out maxX, out maxY);
            for (int ccy = (int)(minY >> 8); ccy <= (int)(maxY >> 8); ccy++)
            {
                for (int ccx = (int)(minX >> 8); ccx <= (int)(maxX >> 8); ccx++)
                {
                    ChunkCoord c = new ChunkCoord(ccx, ccy);
                    ChunkGenResult gen = w.Generator.Generate(c);
                    for (int i = 0; i < WorldConstants.ChunkCellCount; i++)
                    {
                        long x = c.OriginCellX + (i & 255);
                        long y = c.OriginCellY + (i >> 8);
                        if (!shape.Contains(x, y))
                        { continue; }
                        byte m = gen.Cells[i];
                        if (m == 0)
                        { continue; }
                        expected[m]++;
                        expectedTotal++;
                    }
                }
            }
            Backpack bag = new Backpack(matCount, long.MaxValue / 4);
            MiningJob job = w.Mining.BeginJob(shape, 20, bag, new StrikeResult(matCount));
            int frames = 0;
            while (!w.Mining.StepJob(job, 200000))
            {
                frames++;
                Assert.Less(frames, 1000);
            }
            Assert.Greater(frames, 1, "large job is split over several frames");
            Assert.AreEqual(expectedTotal, job.Result.Removed);
            for (int m = 1; m < matCount; m++)
            {
                Assert.AreEqual(expected[m], bag.Counts[m], "material " + m);
            }
            MiningJob again = w.Mining.BeginJob(shape, 20, bag, new StrikeResult(matCount));
            while (!w.Mining.StepJob(again, 200000))
            {
            }
            Assert.AreEqual(0, again.Result.Removed, "already mined area is never paid again");
        }
    }

    public class EconomyTests
    {
        [Test]
        public void SaleIsExactAndPaidOnce()
        {
            GameWorld w = TestWorlds.New();
            MaterialDatabase m = w.Defs.Materials;
            byte soil = m.IdOf("Soil");
            byte coal = m.IdOf("Coal");
            Backpack bag = new Backpack(m.Count, 1000000);
            bag.Add(soil, 10, m.Get(soil).MassGrams);
            bag.Add(coal, 3, m.Get(coal).MassGrams);
            BigInteger before = w.Wallet.BalanceCents;
            SaleReceipt r = w.Sales.SellAll(bag, 1000);
            // Soil 150 and coal 1,600 a cell (geology overhaul 2026-12-10).
            Assert.AreEqual(new BigInteger(10 * 150 + 3 * 1600), r.TotalCents);
            Assert.AreEqual(before + r.TotalCents, w.Wallet.BalanceCents);
            Assert.AreEqual(0, bag.MassGrams);
            Assert.AreEqual(0, bag.TotalCells);
            SaleReceipt again = w.Sales.SellAll(bag, 1000);
            Assert.AreEqual(BigInteger.Zero, again.TotalCents);
            Assert.AreEqual(before + r.TotalCents, w.Wallet.BalanceCents);
        }

        [Test]
        public void SaleMultiplierAndPartialSale()
        {
            GameWorld w = TestWorlds.New();
            MaterialDatabase m = w.Defs.Materials;
            byte stone = m.IdOf("Stone");
            Backpack bag = new Backpack(m.Count, 1000000);
            bag.Add(stone, 7, m.Get(stone).MassGrams);
            SaleReceipt part = w.Sales.SellMaterial(bag, stone, 3, 1500);
            Assert.AreEqual(new BigInteger(3 * 540 * 1500 / 1000), part.TotalCents);
            Assert.AreEqual(4, bag.Counts[stone]);
            Assert.AreEqual(4 * m.Get(stone).MassGrams, bag.MassGrams);
        }

        [Test]
        public void WalletNeverOverflows()
        {
            Wallet wallet = new Wallet();
            wallet.Earn(long.MaxValue);
            wallet.Earn(long.MaxValue);
            Assert.AreEqual(new BigInteger(long.MaxValue) * 2, wallet.BalanceCents);
            Assert.IsTrue(wallet.CanAfford(long.MaxValue));
        }

        [Test]
        public void FirstRangeUpgradeAffordableBeforeFirstSaleAndIsPermanent()
        {
            GameWorld w = TestWorlds.New();
            UpgradeDef range = w.Defs.GetUpgrade("player.range");
            Assert.IsTrue(w.Upgrades.CanBuy(range), "starting money covers the first area upgrade");
            Assert.IsTrue(w.Upgrades.TryBuy("player.range"));
            Assert.AreEqual(1, w.Player.RangeLevel);
            Assert.AreEqual(3, MiningTargeting.ToolSize(w.Defs.GetTool("pickaxe"), w.Player.RangeLevel));
            Assert.AreEqual(1, w.Upgrades.Level("player.range"));
        }
    }
}
