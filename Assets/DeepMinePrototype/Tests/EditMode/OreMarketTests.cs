using System;
using System.Numerics;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class OreMarketTests
    {
        private static GameWorld Mine(ulong seed = 611)
        {
            var w = new GameWorld(TestWorlds.Load(), seed, true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            TestWorlds.AddEmployee(w);
            return w;
        }

        private static void LoadOre(GameWorld w, Agent miner, byte id, int amount)
        {
            miner.Backpack.Add(id, amount, w.Defs.Materials.Get(id).MassGrams);
        }

        [Test]
        public void AtParIncludesExactPriceAcrossAllPagesAndPreservesUnsoldPremium()
        {
            var w=Mine();
            w.RestoreStage(14,false,0,-90000,0);
            var a=w.Crew.Workers[0];
            for (byte i=1;i<=12;++i) LoadOre(w,a,i,20000000);
            w.SellBackpack(a,w.StageSalePoint);
            Assert.Positive(w.Market.Premium().Sign);
            var state=SaveSystem.Capture(w,new SettingsSave());
            for (int i=1;i<=12;++i)
                state.market.history[i]=i%3==0 ? 9999 : i%3==1 ? 10000 : 10001;
            SaveSystem.Apply(w,state);
            var reference=Mine();
            SaveSystem.Apply(reference,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(state)));
            var cash=w.Wallet.BalanceCents;
            var income=w.Wallet.LifetimeEarnedCents;
            var all=w.MarketQuote();
            BigInteger expected=0, heldBonus=0;
            long grams=0;
            for(byte i=1;i<=12;++i)
            {
                if(i%3==0){heldBonus+=w.Market.Premium(i);continue;}
                grams+=w.Market.Grams(i);
                expected+=reference.SellStock(i);
            }
            Assert.AreEqual(grams,w.Market.GramsAtPar());
            Assert.AreEqual(8,w.Market.KindsAtPar());
            Assert.AreEqual(expected,w.MarketQuoteAtPar());
            Assert.AreEqual(expected,w.SellStockAtPar());
            Assert.AreEqual(income+expected,w.Wallet.LifetimeEarnedCents);
            Assert.AreEqual(cash+expected,w.Wallet.BalanceCents);
            Assert.AreEqual(reference.Wallet.BalanceCents,w.Wallet.BalanceCents);
            Assert.AreEqual(1,w.Market.Trades);
            Assert.AreEqual(all-expected,w.MarketQuote());
            Assert.AreEqual(heldBonus,w.Market.Premium());
            Assert.Positive(heldBonus.Sign);
            for(byte i=1;i<=12;++i) Assert.AreEqual(i%3==0?20000000:0,w.Market.Count(i));
            Assert.Zero(w.Market.KindsAtPar());
            Assert.Zero(w.SellStockAtPar().Sign);
            Assert.AreEqual(1,w.Market.Trades);
            var resumed=Mine();
            SaveSystem.Apply(resumed,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(
                SaveSystem.Capture(w,new SettingsSave()))));
            Assert.AreEqual(1,resumed.Market.Trades);
            Assert.Zero(resumed.SellStockAtPar().Sign);
            Assert.AreEqual(heldBonus,resumed.Market.Premium());
            Assert.AreEqual(all-expected,resumed.SellStock());
            Assert.AreEqual(cash+all,resumed.Wallet.BalanceCents);
            Assert.Zero(resumed.Market.Grams());
            Assert.Zero(resumed.Market.Premium().Sign);
        }

        [Test]
        public void ManyDeliveriesRemainInTheWarehouseUntilOneManualSale()
        {
            var w=Mine(1318);
            var earned=w.Wallet.LifetimeEarnedCents;
            for (int i=0;i<8;i++)
            {
                var worker=w.Crew.Workers[0];
                LoadOre(w,worker,1,50);
                w.SellBackpack(worker,w.StageSalePoint);
                w.Market.Advance(10);
            }
            Assert.AreEqual(8,w.Market.TickIndex);
            Assert.AreEqual(400,w.Market.Count(1));
            Assert.AreEqual(earned,w.Wallet.LifetimeEarnedCents);
            Assert.Zero(w.Market.Trades);
            var quote=w.MarketQuote();
            Assert.Positive(quote.Sign);
            Assert.AreEqual(quote,w.SellStock());
            Assert.AreEqual(earned+quote,w.Wallet.LifetimeEarnedCents);
            Assert.Zero(w.SellStockAtPar().Sign);
            Assert.Zero(w.Market.Grams());
            Assert.AreEqual(1,w.Market.Trades);
        }

        [Test]
        public void AtParIsOfficeOnlyAndDoesNotSellDiscountedOreToPayArrears()
        {
            var w=Mine();
            LoadOre(w,w.Player,1,1000);
            LoadOre(w,w.Player,2,1000);
            TestWorlds.DepositAtPost(w);
            var state=SaveSystem.Capture(w,new SettingsSave());
            state.market.history[1]=OreMarket.Ceiling;
            state.market.history[2]=OreMarket.Floor;
            SaveSystem.Apply(w,state);
            var due=w.MarketQuote(1);
            w.Wallet.ArrearsCents=due+1;
            var cash=w.Wallet.BalanceCents;
            Assert.AreEqual(due,w.SellStockAtPar());
            Assert.AreEqual(BigInteger.One,w.Wallet.ArrearsCents);
            Assert.AreEqual(cash,w.Wallet.BalanceCents);
            Assert.AreEqual(1000,w.Market.Count(2));
            state=SaveSystem.Capture(w,new SettingsSave());
            state.market.history[2]=OreMarket.Par;
            SaveSystem.Apply(w,state);
            Assert.Positive(w.MarketQuoteAtPar().Sign);
            w.StartStage();
            Assert.AreEqual(StagePhase.Running,w.StagePhase);
            Assert.Zero(w.SellStockAtPar().Sign);
            Assert.AreEqual(1000,w.Market.Count(2));
        }

        [Test]
        public void OnlyOfficeCheckoutEarnsCashAndEachMaterialPaysOnce()
        {
            var w = Mine();
            var cash = w.Wallet.BalanceCents;
            var income = w.Wallet.LifetimeEarnedCents;
            var worker = w.Crew.Workers[0];
            LoadOre(w,worker,1,500);
            LoadOre(w,w.Player,1,1500);
            LoadOre(w,w.Player,2,2000);
            var cargo = w.SellBackpack(worker,w.StageSalePoint);
            Assert.Greater(cargo.CellsSold,0);
            Assert.Zero(cargo.TotalCents.Sign);
            Assert.IsTrue(worker.Backpack.IsEmpty);
            TestWorlds.DepositAtPost(w);
            Assert.AreEqual(2000,w.Market.Count(1));
            Assert.AreEqual(2000,w.Market.Count(2));
            Assert.AreEqual(620000,w.Market.Grams());
            Assert.AreEqual(cash,w.Wallet.BalanceCents);
            Assert.AreEqual(income,w.Wallet.LifetimeEarnedCents);
            Assert.Zero(w.Sales.SalesCount);
            Assert.AreEqual(3*w.MarketUnitPrice(1),w.MarketQuote(1),"Exactly 3 visible kg");
            var one = w.MarketQuote(1);
            var two = w.MarketQuote(2);
            Assert.AreEqual(one+two,w.MarketQuote());
            Assert.AreEqual(BigInteger.Zero,w.SellStock(255));
            Assert.AreEqual(one,w.SellStock(1));
            Assert.AreEqual(cash+one,w.Wallet.BalanceCents);
            Assert.AreEqual(BigInteger.Zero,w.SellStock(1));
            Assert.AreEqual(two,w.SellStock());
            Assert.AreEqual(income+one+two,w.Wallet.LifetimeEarnedCents);
            Assert.AreEqual(2,w.Sales.SalesCount);
            Assert.Zero(w.Market.Grams());
            Assert.AreEqual(BigInteger.Zero,w.SellStock());
            Assert.AreEqual(2,w.Sales.SalesCount);
        }

        [Test]
        public void FieldBlastsAndLoadsMustWaitForTheOffice()
        {
            var w=Mine();
            w.StartStage();
            LoadOre(w,w.Player,2,20);
            var cash = w.Wallet.BalanceCents;
            SaleReceipt blast = null;
            w.AutoMiningPaid += (x,y,r) => blast = r;
            w.Dynamites.Add(new Dynamite { Thrower=w.Player, Resting=true, Fuse=0, X=9.505, Y=-1.505 });
            w.Tick(1f/60);
            Assert.NotNull(blast);
            Assert.Positive(blast.GramsSold);
            Assert.AreEqual(blast.GramsSold,w.Market.Grams());
            Assert.Zero(blast.TotalCents.Sign);
            Assert.Zero(w.SellStock().Sign);
            Assert.AreEqual(cash,w.Wallet.BalanceCents);
            Assert.AreEqual(20,w.Player.Backpack.Counts[2]);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 3));
            Assert.AreEqual(3200,w.Player.Backpack.MassGrams);
            Assert.AreEqual(blast.GramsSold,w.Market.Grams());
            Assert.AreEqual(3200, TestWorlds.DepositAtPost(w).GramsSold);
            Assert.AreEqual(blast.GramsSold+3200,w.Market.Grams());
            Assert.AreEqual(cash,w.Wallet.BalanceCents);
            var quote=w.MarketQuote();
            Assert.Positive(quote.Sign);
            Assert.AreEqual(quote,w.SellStock());
            Assert.AreEqual(cash+quote,w.Wallet.BalanceCents);
        }

        [Test]
        public void SavingMidQuoteKeepsHistoryStockAndFutureSequenceWithoutRetroactiveCash()
        {
            var w = Mine();
            LoadOre(w,w.Player,4,137);
            TestWorlds.DepositAtPost(w);
            w.Market.Advance(315.75);
            var save = SaveSystem.Capture(w,new SettingsSave());
            var copy = Mine();
            SaveSystem.Apply(copy,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)));
            Assert.AreEqual(4.25,copy.Market.SecondsLeft,.00001);
            Assert.AreEqual(w.MarketQuote(),copy.MarketQuote());
            Assert.AreEqual(137,copy.Market.Count(4));
            Assert.AreEqual(24,copy.Market.Samples);
            for (int ago=0;ago<24;++ago)
                Assert.AreEqual(w.Market.Rate(4,ago),copy.Market.Rate(4,ago));
            var cash=copy.Wallet.BalanceCents;
            copy.Market.Advance(4.24);
            Assert.AreEqual(31,copy.Market.TickIndex);
            copy.Market.Advance(.011);
            Assert.AreEqual(32,copy.Market.TickIndex);
            w.Market.Advance(4.251);
            for (int i=0; i<60; ++i)
            {
                w.Market.Advance(10);
                copy.Market.Advance(10);
                Assert.AreEqual(w.MarketQuote(),copy.MarketQuote());
            }
            Assert.AreEqual(cash,copy.Wallet.BalanceCents);
            copy.SellStock();
            var after=SaveSystem.Capture(copy,new SettingsSave());
            SaveSystem.Apply(w,after);
            Assert.Zero(w.Market.Grams());
            Assert.Zero(w.SellStock().Sign);
            Assert.AreEqual(copy.Wallet.BalanceCents,w.Wallet.BalanceCents);
            save.market=null;
            SaveSystem.Apply(w,save);
            Assert.Zero(w.Market.Grams());
            Assert.AreEqual(OreMarket.Par,w.Market.Rate(4));
            Assert.AreEqual(cash,w.Wallet.BalanceCents);
        }

        [Test]
        public void AccruedHaulBonusFollowsItsOreThroughSaveAndSplitSales()
        {
            var w=Mine();
            w.RestoreStage(14,false,0,-90000,0);
            Assert.AreEqual(50,w.BulkTargetTonnes);
            var worker=w.Crew.Workers[0];
            var balance=w.Wallet.BalanceCents;
            LoadOre(w,worker,1,20000000);
            LoadOre(w,worker,2,20000000);
            w.SellBackpack(worker,w.StageSalePoint);
            Assert.Positive(w.BulkPremium.Sign);
            Assert.AreEqual(w.BulkPremium,w.Market.Premium());
            Assert.AreEqual(balance,w.Wallet.BalanceCents);
            var copy=Mine();
            var data=SaveSystem.Capture(w,new SettingsSave());
            SaveSystem.Apply(copy,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)));
            Assert.AreEqual(w.Market.Premium(),copy.Market.Premium());
            var quote=copy.MarketQuote();
            Assert.AreEqual(quote,w.SellStock());
            var first=copy.SellStock(1);
            Assert.AreEqual(w.Market.Premium(1),BigInteger.Zero);
            Assert.Zero(copy.Market.Premium(1).Sign);
            Assert.Positive(copy.Market.Premium(2).Sign);
            Assert.AreEqual(quote,first+copy.SellStock());
            Assert.Zero(copy.Market.Premium().Sign);
            Assert.AreEqual(w.Wallet.BalanceCents,copy.Wallet.BalanceCents);
        }

        [TestCase(611)]
        [TestCase(1318)]
        [TestCase(2165)]
        [TestCase(34265)]
        [TestCase(974316)]
        public void FirstUnaidedTripOnlyPaysWhenTheManagerSells(int seed)
        {
            var w = Mine((ulong)seed);
            var cash = w.Wallet.BalanceCents;
            var income = w.Wallet.LifetimeEarnedCents;
            int frames = 0;
            while (w.CrewSales == 0 && frames < 150 * 60)
            {
                w.Market.Advance(1f / 60);
                w.Tick(1f / 60);
                ++frames;
            }
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.Zero(w.Player.LifetimeStrikes);
            Assert.Positive(w.CrewSales);
            Assert.AreEqual(income, w.Wallet.LifetimeEarnedCents);
            Assert.AreEqual(cash - w.Wallet.SpentBy[(int)SpendKind.Upkeep], w.Wallet.BalanceCents);
            var cargo = w.Market.Grams();
            var quote = w.MarketQuote();
            Assert.Positive(cargo);
            Assert.Positive(quote.Sign);
            Assert.AreEqual(quote, w.SellStock());
            Assert.AreEqual(income + quote, w.Wallet.LifetimeEarnedCents);
            Assert.Zero(w.Market.Grams());
            Assert.Zero(w.SellStock().Sign);
            Debug.Log($"[FirstTrip] seed={seed} seconds={frames/60d:F2} gramsRaw={cargo} cents={quote} upkeep={w.Wallet.SpentBy[(int)SpendKind.Upkeep]}");
        }

        [TestCase(611)]
        [TestCase(1318)]
        [TestCase(2165)]
        [TestCase(34265)]
        [TestCase(974316)]
        public void QuotesRespectBothBandsAndBreakAfterTwoCeilings(int seed)
        {
            var m = Mine((ulong)seed).Market;
            int spikes=0, crashes=0, prices=0, held=0, low=0;
            long total=0;
            for (int t=0;t<3600;++t)
            {
                m.Advance(10);
                for (byte id=1;id<=38;++id)
                {
                    if (id==18 || id==24) continue;
                    int p=m.Rate(id), old=m.Rate(id,1);
                    if (p<5000 || p>50000 || 4*p>old*5) Assert.Fail($"Invalid quote {old} to {p}");
                    if (p*5<old*4)
                    {
                        if (old!=50000 || p<10000 || p>20000) Assert.Fail($"Invalid crash {old} to {p}");
                        ++crashes;
                    }
                    if (p==50000)
                    {
                        ++spikes;
                        if (old==50000)
                        {
                            ++held;
                            if(m.Rate(id,2)==50000) Assert.Fail("Three ceiling quotes");
                        }
                    }
                    if (p==5000) ++low;
                    ++prices;
                    total+=p;
                }
            }
            Assert.Positive(low);
            Assert.Positive(crashes);
            Assert.Positive(held);
            Assert.AreEqual(3600,m.TickIndex);
            Debug.Log($"[OreMarket] seed={seed} prices={prices} mean={total/(double)prices/10000:F4} floor={low} ceiling={spikes} held={held} crashes={crashes}");
        }
    }
}
