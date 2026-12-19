using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class DrawTests
    {
        private static GameWorld Office(int stage=1)
        {
            var w=TestWorlds.NewWithoutCaves(748);
            w.RestoreStage(stage,false,540,0,0);
            w.Wallet.Earn(1000000000);
            return w;
        }

        private static DrawReward[] Paid(GameWorld w,int tier=0,int count=1)
        {
            long quote=w.DrawCost(tier,count);
            var funds=w.Wallet.BalanceCents;
            Assert.IsTrue(w.TryDraw(tier,count,quote,out var result));
            Assert.AreEqual(funds-quote,w.Wallet.BalanceCents);
            Assert.AreEqual(count,result.Length);
            return result;
        }

        [Test]
        public void TenEqualsTenSinglesWithPriceLockedAndNoSecondStarter()
        {
            var bulk=Office();
            var one=Office();
            long quote=bulk.DrawCost(0,1);
            Assert.AreEqual(10*quote,bulk.DrawCost(0,10));
            var lot=Paid(bulk,0,10);
            int staff=0;
            foreach(var card in lot)
            {
                var test=Paid(one)[0];
                Assert.AreEqual(card.Item,test.Item);
                Assert.AreEqual(card.Quantity,test.Quantity);
                Assert.AreEqual(card.Guaranteed,test.Guaranteed);
                if(card.IsWorker) ++staff;
            }
            Assert.Greater(staff,0);
            Assert.AreEqual(staff,bulk.DrawHires);
            Assert.AreEqual(staff,bulk.Crew.ActiveCount);
            Assert.AreEqual(staff,one.Crew.ActiveCount);
            Assert.AreEqual(1,bulk.Upgrades.Level("crew.recruit"));
            Assert.AreEqual(one.DrawRemaining(0),bulk.DrawRemaining(0));
            Assert.Greater(bulk.DrawCost(0,1),quote);
            for(int i=0;i<SupplyCatalog.Count;i++) Assert.AreEqual(one.SupplyCount(i),bulk.SupplyCount(i));
        }

        [Test]
        public void RejectUnderfundedLockedInvalidOrStaleTransactionBeforeChangingAnything()
        {
            var w=Office();
            var funds=w.Wallet.BalanceCents;
            Assert.IsFalse(w.TryDraw(0,1,0,out _));
            Assert.IsFalse(w.TryDraw(0,2,-1,out _));
            Assert.IsFalse(w.TryDraw(1,10,w.DrawCost(1,10),out _));
            Assert.IsFalse(w.TryDraw(-1,1,-1,out _));
            Assert.AreEqual(funds,w.Wallet.BalanceCents);
            w.Wallet.BalanceCents=w.DrawCost(0,10)-1;
            Assert.IsFalse(w.TryDraw(0,10,w.DrawCost(0,10),out _));
            Assert.AreEqual(0,w.DrawCount);
            Assert.AreEqual(0,w.Crew.ActiveCount);
            Assert.AreEqual(10,w.DrawRemaining(0));
            for(int i=0;i<SupplyCatalog.Count;i++) Assert.AreEqual(0,w.SupplyCount(i));
        }

        [Test]
        public void CrossTierFirstGuaranteeThenIndependentCountersAndReload()
        {
            var w=Office(14);
            for(int i=0;i<10;i++) Paid(w,i%8);
            Assert.Greater(w.DrawHires,0);
            int before=w.DrawRemaining(0);
            Paid(w,7);
            Assert.AreEqual(before,w.DrawRemaining(0));
            var json=JsonUtility.ToJson(SaveSystem.Capture(w,null));
            var loaded=Office();
            SaveSystem.Apply(loaded,JsonUtility.FromJson<SaveData>(json));
            Assert.AreEqual(w.Crew.ActiveCount,loaded.Crew.ActiveCount);
            Assert.AreEqual(w.DrawCount,loaded.DrawCount);
            Assert.AreEqual(w.DrawHires,loaded.DrawHires);
            for(int t=0;t<8;t++)
            {
                Assert.AreEqual(w.DrawRemaining(t),loaded.DrawRemaining(t));
                Assert.AreEqual(w.DrawCost(t,1),loaded.DrawCost(t,1));
            }
            var a=Paid(w,7,10);
            var b=Paid(loaded,7,10);
            for(int i=0;i<10;i++) Assert.AreEqual(a[i].Item,b[i].Item);
            for(int i=0;i<SupplyCatalog.Count;i++) Assert.AreEqual(w.SupplyCount(i),loaded.SupplyCount(i));
        }

        [Test]
        public void AFullRosterCannotWasteAWorkerSlotAndKeepsPity()
        {
            var w=Office();
            int cap=w.Defs.Balance.maxWorkers;
            try
            {
                w.Defs.Balance.maxWorkers=1;
                Paid(w,0,10);
                Assert.AreEqual(1,w.DrawHires);
                Assert.AreEqual(0,w.DrawWorkerPercent(0));
                int left=w.DrawRemaining(0);
                foreach(var card in Paid(w,0,10)) Assert.IsFalse(card.IsWorker);
                Assert.AreEqual(left,w.DrawRemaining(0));
                Assert.AreEqual(1,w.Crew.ActiveCount);
            }
            finally { w.Defs.Balance.maxWorkers=cap; }
        }

        [Test]
        public void SealStillHelpsWithMaxOfficeAndNeverChangesAnExistingQuote()
        {
            var w=Office(14);
            w.Upgrades.SetLevel("crew.recruit",1);
            w.Upgrades.SetLevel("crew.slots",7);
            long quote=w.DrawCost(0,10);
            int before=w.DrawGuarantee(0);
            w.Relics[RelicCatalog.Seal].Owned=true;
            Assert.AreEqual(before-1,w.DrawGuarantee(0));
            Assert.AreEqual(quote*4/5,w.DrawCost(0,10));
            Assert.IsFalse(w.TryDraw(0,10,quote,out _));
            Assert.AreEqual(0,w.DrawCount);
            Assert.Greater(w.DrawCost(7,10),w.DrawCost(0,10));
            Assert.AreNotEqual(w.DrawStaminaRange(7),w.DrawStaminaRange(0));
        }

        [Test]
        public void ExistingOfficeWithNoDrawDataKeepsItsWorkersAndSavings()
        {
            var w=Office();
            DebugWorldTools.SpawnWorker(w,6,0);
            var s=SaveSystem.Capture(w,null);
            s.draws=null;
            s.supplies=null;
            var loaded=Office();
            SaveSystem.Apply(loaded,s);
            Assert.AreEqual(w.Wallet.BalanceCents,loaded.Wallet.BalanceCents);
            Assert.AreEqual(1,loaded.Crew.ActiveCount);
            Assert.AreEqual(10,loaded.DrawRemaining(0));
            Assert.AreEqual(-1,loaded.ActiveFood);
            Paid(loaded,0,10);
            Assert.AreEqual(1+loaded.DrawHires,loaded.Crew.ActiveCount);
        }

        [Test]
        public void SupplyOverflowRejectsTheWholeBundle()
        {
            var w=Office();
            for(int i=0;i<SupplyCatalog.Count;i++) Assert.IsTrue(w.AddSupply(i,int.MaxValue));
            var balance=w.Wallet.BalanceCents;
            Assert.IsFalse(w.TryDraw(0,10,w.DrawCost(0,10),out _));
            Assert.AreEqual(0,w.DrawCount);
            Assert.AreEqual(balance,w.Wallet.BalanceCents);
            Assert.AreEqual(0,w.Crew.ActiveCount);
        }

        [Test]
        public void VerifyPostedOddsAndMeasureLongRunWithGuarantees()
        {
            const int n=100000;
            for(int tier=0;tier<DrawCatalog.TierCount;tier++)
            {
                var bins=new int[SupplyCatalog.Count];
                int baseWorkers=0,all=0,miss=0,worst=0;
                int rate=DrawCatalog.WorkerPercent(tier);
                double sum=rate;
                for(int item=0;item<bins.Length;item++) sum+=DrawCatalog.ItemPercent(tier,item,rate);
                Assert.AreEqual(100d,sum,1e-7);
                for(int i=0;i<n;i++)
                {
                    int id=DrawCatalog.Roll(73159UL,i,tier,true,false);
                    if(id<0) ++baseWorkers; else ++bins[id];
                    int card=DrawCatalog.Roll(73159UL,i,tier,true,miss+1>=DrawCatalog.Guarantee(tier));
                    ++miss;
                    if(card<0) { ++all; worst=System.Math.Max(worst,miss); miss=0; }
                }
                Assert.LessOrEqual(worst,DrawCatalog.Guarantee(tier));
                Assert.AreEqual(rate,100.0*baseWorkers/n,.36);
                for(int i=0;i<bins.Length;i++)
                {
                    double p=DrawCatalog.ItemPercent(tier,i,rate)*.01;
                    Assert.AreEqual(n*p,bins[i],6*System.Math.Sqrt(n*p*(1-p)),"tier="+tier+" item="+i);
                }
                Debug.Log($"draw-sample tier={tier} base={baseWorkers} inclGuarantee={all} max={worst} mean={n/(double)all:F2}");
            }
        }
    }

    [StageRules]
    public sealed class SupplyTests
    {
        private static GameWorld Office()
        {
            var w=TestWorlds.NewWithoutCaves(775);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,5));
            DebugWorldTools.SpawnWorker(w,6,0);
            w.ApplyAllStats();
            return w;
        }

        [Test]
        public void CommonBatchIsAtomicAndMatchesProcessingIndividually()
        {
            var w=Office();
            var counts=new int[SupplyCatalog.Count];
            foreach(int id in new[]{0,12,13,14,21,23}) Assert.IsTrue(w.AddSupply(id,2));
            Assert.IsFalse(w.TryProcessSupplies(counts));
            counts[12]=counts[13]=2;
            foreach(int id in new[]{0,21,23})
            {
                counts[id]=2;
                Assert.IsFalse(w.TryProcessSupplies(counts));
                counts[id]=0;
            }
            w.AddSupply(13);
            Assert.IsFalse(w.TryProcessSupplies(counts));
            Assert.AreEqual(2,w.SupplyCount(12));
            var before=Reload(w);
            counts[13]=3;
            Assert.IsTrue(w.TryProcessSupplies(counts));
            Assert.IsFalse(w.TryProcessSupplies(counts));
            Assert.IsTrue(before.UseSupply(12,2));
            Assert.IsTrue(before.UseSupply(13,3));
            for(int i=0;i<3;i++) Assert.AreEqual(before.GearStock(i),w.GearStock(i));
            for(int i=0;i<SupplyCatalog.Count;i++) Assert.AreEqual(before.SupplyCount(i),w.SupplyCount(i));
            counts[12]=counts[13]=0;
            counts[17]=100_000_000;
            counts[18]=180_000_000;
            w.AddSupply(17,counts[17]);
            w.AddSupply(18,counts[18]);
            Assert.IsTrue(w.CanUseSupply(17,counts[17]) && w.CanUseSupply(18,counts[18]));
            Assert.IsFalse(w.TryProcessSupplies(counts),"Combined output exceeds storage");
            Assert.AreEqual(counts[17],w.SupplyCount(17));
        }

        private static GameWorld Reload(GameWorld w)
        {
            var game=TestWorlds.NewWithoutCaves(775);
            var json=JsonUtility.ToJson(SaveSystem.Capture(w,null));
            SaveSystem.Apply(game,JsonUtility.FromJson<SaveData>(json));
            return game;
        }

        [Test]
        public void LegacyReservationReturnsOneItemExactlyOnce()
        {
            var w=Office();
            w.AddSupply(7,2);
            var save=SaveSystem.Capture(w,null);
            save.supplies.packed=8;
            SaveSystem.Apply(w,save);
            Assert.AreEqual(3,w.SupplyCount(7));
            Assert.AreEqual(0,SaveSystem.Capture(w,null).supplies.packed);
            var loaded=Reload(w);
            Assert.AreEqual(3,loaded.SupplyCount(7));
            Assert.IsTrue(loaded.StartDispatch());
            Assert.AreEqual(3,loaded.SupplyCount(7));
            Assert.AreEqual(-1,loaded.ActiveFood);
        }

        [Test]
        public void NoFoodIsSpentWithoutARecipientOrOutsideOffice()
        {
            var w=Office();
            w.AddSupply(0,2);
            Assert.IsFalse(w.UseSupply(0));
            Assert.IsFalse(w.FeedWorker(null,0));
            Assert.IsTrue(w.StartDispatch());
            Assert.IsFalse(w.FeedWorker(w.Crew.Workers[0],0));
            Assert.AreEqual(2,w.SupplyCount(0));
        }

        [TestCase(0,25)]
        [TestCase(1,50)]
        [TestCase(2,55)]
        [TestCase(3,60)]
        [TestCase(4,70)]
        [TestCase(5,35)]
        [TestCase(6,105)]
        [TestCase(7,120)]
        [TestCase(8,135)]
        [TestCase(9,180)]
        [TestCase(10,220)]
        [TestCase(11,350)]
        public void FoodOnlyImprovesTheRecipientOnCompletedGrades(int id,int xp)
        {
            var w=Office();
            var a=w.Crew.Workers[0];
            var other=DebugWorldTools.SpawnWorker(w,7,0);
            var health=a.MaxStamina;
            var otherHealth=other.MaxStamina;
            var funds=w.Wallet.BalanceCents;
            Assert.AreEqual(xp,SupplyCatalog.FoodXp(id));
            Assert.IsTrue(w.AddSupply(id,2));
            Assert.AreEqual(xp,w.PreviewFoodXp(a,id,1));
            Assert.IsTrue(w.FeedWorker(a,id));
            Assert.AreEqual(1,w.SupplyCount(id));
            Assert.AreEqual(xp,a.StarXp);
            Assert.AreEqual(0,other.StarXp);
            Assert.AreEqual(funds,w.Wallet.BalanceCents);
            Assert.AreEqual(xp/100,w.Grade(a));
            Assert.AreEqual(health*(1f+.01f*(xp/100)),a.MaxStamina,1e-4);
            Assert.AreEqual(otherHealth,other.MaxStamina);
            var game=Reload(w);
            Assert.AreEqual(xp,game.Crew.Workers[0].StarXp);
            Assert.AreEqual(a.MaxStamina,game.Crew.Workers[0].MaxStamina,1e-4);
            Assert.AreEqual(0,game.Crew.Workers[1].StarXp);
            Assert.AreEqual(1,game.SupplyCount(id));
            Assert.IsTrue(game.StartDispatch());
            Assert.AreEqual(-1,game.ActiveFood);
            Assert.AreEqual(1,game.SupplyCount(id));
        }

        [TestCase(12,4,0,0)]
        [TestCase(13,0,3,0)]
        [TestCase(14,0,3,1)]
        [TestCase(15,2,1,1)]
        [TestCase(16,0,0,2)]
        [TestCase(17,12,0,0)]
        [TestCase(18,6,4,0)]
        [TestCase(19,0,6,2)]
        [TestCase(20,8,2,0)]
        [TestCase(21,0,0,5)]
        [TestCase(22,16,7,0)]
        [TestCase(23,16,8,3)]
        public void BulkMaterialsSettleExactlyOnceInSharedWorkshop(int id,int iron,int copper,int crystal)
        {
            var w=Office();
            var before=w.Wallet.BalanceCents;
            Assert.IsTrue(w.AddSupply(id,4));
            Assert.IsFalse(w.UseSupply(id,5));
            Assert.IsTrue(w.UseSupply(id));
            Assert.IsTrue(w.UseSupply(id,3));
            Assert.IsFalse(w.UseSupply(id));
            var loaded=Reload(w);
            Assert.AreEqual(0,loaded.SupplyCount(id));
            Assert.AreEqual(4*iron,loaded.GearStock(0));
            Assert.AreEqual(4*copper,loaded.GearStock(1));
            Assert.AreEqual(4*crystal,loaded.GearStock(2));
            Assert.AreEqual(before,loaded.Wallet.BalanceCents);
        }

        [Test]
        public void AConsumedLegacyMealFinishesItsOriginalShiftWithoutARefund()
        {
            var w=Office();
            w.AddSupply(0,1);
            Assert.IsTrue(w.StartDispatch());
            var saved=SaveSystem.Capture(w,null);
            saved.supplies.active=1;
            SaveSystem.Apply(w,saved);
            Assert.IsTrue(w.DispatchOnly);
            Assert.AreEqual(0,w.ActiveFood);
            Assert.AreEqual(1,w.SupplyCount(0));
            var before=w.Player.MaxStamina;
            var again=Reload(w);
            Assert.AreEqual(before,again.Player.MaxStamina,.001f);
            Assert.AreEqual(0,again.ActiveFood);
            Assert.AreEqual(1,again.SupplyCount(0));
            again.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(again,()=>again.StagePhase==StagePhase.Hub,30));
            Assert.AreEqual(-1,again.ActiveFood);
            Assert.AreEqual(1,again.SupplyCount(0));
            Assert.Less(again.Player.MaxStamina,before);
        }

        [Test]
        public void NoOverflowOrLossWhenStockOrWorkshopIsFull()
        {
            var w=Office();
            Assert.IsFalse(w.AddSupply(-1));
            Assert.IsFalse(w.AddSupply(SupplyCatalog.Count));
            Assert.IsFalse(w.AddSupply(0,-1));
            Assert.IsFalse(w.UseSupply(0,0));
            Assert.IsTrue(w.AddSupply(0,int.MaxValue));
            Assert.IsFalse(w.UseSupply(0));
            Assert.IsFalse(w.CanAddSupply(0));
            Assert.IsFalse(w.AddSupply(0));
            Assert.IsFalse(w.UseSupply(0));
            Assert.AreEqual(int.MaxValue,w.SupplyCount(0));
            Assert.IsTrue(w.AddSupply(12,2));
            var save=SaveSystem.Capture(w,null);
            save.workshop.iron=int.MaxValue-4;
            SaveSystem.Apply(w,save);
            Assert.IsFalse(w.UseSupply(12,2));
            Assert.AreEqual(2,w.SupplyCount(12));
            Assert.IsTrue(w.UseSupply(12));
            Assert.IsFalse(w.UseSupply(12));
            Assert.AreEqual(1,w.SupplyCount(12));
            Assert.AreEqual(int.MaxValue,w.GearStock(0));
        }
    }
}
