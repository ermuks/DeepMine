using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class StarTests
    {
        private static GameWorld Office(int count=2)
        {
            var w=TestWorlds.New(775);
            w.RestoreStage(1,false,540,0,0);
            w.Upgrades.SetLevel("crew.recruit",1);
            for(int i=0;i<count;i++) DebugWorldTools.SpawnWorker(w,6,0);
            w.Wallet.Earn(200000000000L);
            w.ApplyAllStats();
            return w;
        }

        private static void Reload(GameWorld w)
        {
            var data=JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w,null)));
            SaveSystem.Apply(w,data);
        }

        [Test]
        public void MealPlansRespectExactQuantitiesOneWorkerAndOneCommit()
        {
            var w=Office();
            var a=w.Crew.Workers[0];
            Assert.IsNull(w.PlanMeal(a,false));
            for(int i=9;i<12;i++) w.AddSupply(i,4);
            Assert.IsNull(w.PlanMeal(a,true),"Rare food must always be explicitly selected");
            w.AddSupply(0,2);
            w.AddSupply(1,1);
            w.AddSupply(6,2);
            var plan=w.PlanMeal(a,false);
            Assert.AreEqual(100,plan.Gain);
            Assert.AreEqual(3,plan.Quantity);
            Assert.AreEqual(2,plan.Count(0));
            Assert.AreEqual(1,plan.Count(1));
            Assert.IsFalse(w.FeedMeal(w.Crew.Workers[1],plan));
            w.AddSupply(0,1);
            Assert.IsFalse(w.FeedMeal(a,plan),"A stock change invalidates the quote");
            Assert.AreEqual(0,a.StarXp);
            Assert.AreEqual(3,w.SupplyCount(0));
            plan=w.PlanMeal(a,false);
            var before=a.MineRate;
            Assert.IsTrue(w.FeedMeal(a,plan));
            Assert.IsFalse(w.FeedMeal(a,plan));
            Assert.AreEqual(100,a.StarXp);
            Assert.AreEqual(1,w.SupplyCount(0));
            Assert.Zero(w.SupplyCount(1));
            Assert.Greater(a.MineRate,before);
            var bulk=w.PlanMeal(a,true);
            Assert.AreEqual(235,bulk.Gain);
            Assert.IsTrue(w.FeedMeal(a,bulk));
            Reload(w);
            Assert.AreEqual(335,w.Crew.Workers[0].StarXp);
            Assert.Zero(w.Crew.Workers[1].StarXp);
            for(int i=9;i<12;i++) Assert.AreEqual(4,w.SupplyCount(i));
        }

        [Test]
        public void MealStopsAtPromotionAndNeverAutomaticallyDiscardsXp()
        {
            var w=Office();
            var data=SaveSystem.Capture(w,null);
            data.workers[0].stars=1;
            data.workers[0].starXp=900;
            data.workers[1].stars=5;
            data.workers[1].starXp=9899;
            SaveSystem.Apply(w,data);
            var junior=w.Crew.Workers[0];
            var director=w.Crew.Workers[1];
            w.AddSupply(6,4);
            Assert.IsNull(w.PlanMeal(director,true));
            var bundle=w.PlanMeal(junior,true);
            Assert.AreEqual(105,bundle.Gain);
            Assert.IsTrue(w.FeedMeal(junior,bundle));
            Assert.AreEqual(5,w.CarryXp(junior));
            Assert.IsNull(w.PlanMeal(junior,false));
            w.AddSupply(0,int.MaxValue);
            var safe=w.PlanMeal(director,true);
            Assert.AreEqual(4,safe.Count(0));
            Assert.IsTrue(w.FeedMeal(director,safe));
            Assert.AreEqual(9999,director.StarXp);
            Assert.AreEqual(3,w.SupplyCount(6));
            Assert.IsNull(w.PlanMeal(director,false));
            Assert.AreEqual(1,w.PreviewFoodXp(director,6),"Manual overflow confirmation is still available");
        }

        [Test]
        public void PromotionHasFixedQuotesAndRequiresTheLastCent()
        {
            var w=Office(1);
            long[] prices={5_000L,500_000L,50_000_000L,5_000_000_000L};
            long last=0;
            foreach(long price in prices)
            {
                var data=SaveSystem.Capture(w,null);
                data.workshop.iron=data.workshop.copper=data.workshop.crystal=1000;
                data.workers[0].starXp=w.PromotionXp(w.Crew.Workers[0]);
                SaveSystem.Apply(w,data);
                var a=w.Crew.Workers[0];
                int xp=a.StarXp, rank=a.Stars;
                Assert.AreEqual(price,w.PromotionCost(a));
                if(last>0) Assert.AreEqual(100*last,price);
                w.Wallet.BalanceCents=price-1;
                Assert.IsFalse(w.CanPromote(a));
                Assert.IsFalse(w.Promote(a,price));
                Assert.AreEqual(price-1,(long)w.Wallet.BalanceCents);
                Assert.AreEqual(xp,a.StarXp);
                Assert.AreEqual(rank,a.Stars);
                for(int part=0;part<3;part++) Assert.AreEqual(1000,w.GearStock(part));
                w.Wallet.Earn(1);
                Assert.IsFalse(w.Promote(a,last));
                Assert.IsTrue(w.Promote(a,price));
                Assert.AreEqual(0,(long)w.Wallet.BalanceCents);
                Assert.AreEqual(rank+1,a.Stars);
                last=price;
            }
            Assert.AreEqual(-1,w.PromotionCost(w.Crew.Workers[0]));
            Assert.AreEqual(-1,w.PromotionCost(null));
        }

        [Test]
        public void OldSavePreservesWorkerIdentityAndDoesNotRequireFoodForWork()
        {
            var w=Office(1);
            var a=w.Crew.Workers[0];
            Assert.IsTrue(w.RenameStaff(a,"금동이"));
            Assert.IsTrue(w.SetStaffFavorite(a,true));
            Assert.IsTrue(w.TrainStaff(a,StaffStat.Capacity,w.StaffPrice(a,StaffStat.Capacity)));
            double oldCapacity=w.StaffValue(a,StaffStat.Capacity);
            var save=SaveSystem.Capture(w,null);
            save.workers[0].stars=0;
            SaveSystem.Apply(w,save);
            a=w.Crew.Workers[0];
            Assert.AreEqual(1,a.Stars);
            Assert.AreEqual(0,a.StarXp);
            Assert.IsTrue(a.Favorite);
            Assert.AreEqual("금동이",a.Name(true));
            Assert.AreEqual(oldCapacity,w.StaffValue(a,StaffStat.Capacity));
            for(int i=0;i<9;i++)
            {
                Assert.IsTrue(w.StartDispatch());
                Assert.IsFalse(a.StageOut || a.StageHidden);
                Assert.AreEqual(0,w.SupplyCount(0));
                Assert.AreEqual(a.MaxStamina,a.Stamina);
                w.RequestStageEnd();
                Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,15));
            }
        }

        [Test]
        public void MaximumBatchStopsAtEachTitleAndOnlyTruncatesAtTheLastGrade()
        {
            var w=Office();
            Assert.IsTrue(w.AddSupply(11,64));
            var save=SaveSystem.Capture(w,null);
            save.workshop.iron=save.workshop.copper=save.workshop.crystal=1000;
            SaveSystem.Apply(w,save);
            int[] caps={10,20,30,50,100}, portions={3,6,9,14}, carry={50,150,300,200};
            for(int i=0;i<4;i++)
            {
                var a=w.Crew.Workers[0];
                Assert.AreEqual(caps[i],w.GradeCap(a));
                Assert.AreEqual(portions[i],w.FeedLimit(a,11));
                Assert.IsFalse(w.FeedWorker(a,11,portions[i]+1));
                Assert.IsTrue(w.FeedWorker(a,11,portions[i]));
                Assert.AreEqual(caps[i],w.Grade(a));
                Assert.AreEqual(100,w.GradeXp(a));
                Assert.AreEqual(carry[i],w.CarryXp(a));
                Assert.IsFalse(w.FeedWorker(a,11));
                Reload(w);
                a=w.Crew.Workers[0];
                double next=w.PromotedValue(a,StaffStat.Mining);
                Assert.IsTrue(w.Promote(a,w.PromotionCost(a)));
                Assert.AreEqual(carry[i],a.StarXp);
                Assert.AreEqual(carry[i]/100,w.Grade(a));
                Assert.AreEqual(next,a.MineRate,1e-4);
            }
            var lead=w.Crew.Workers[0];
            Assert.AreEqual(5,lead.Stars);
            Assert.AreEqual(28,w.FeedLimit(lead,11));
            Assert.IsTrue(w.AddSupply(0,1));
            Assert.IsTrue(w.FeedWorker(lead,0));
            Assert.AreEqual(9775,w.PreviewFoodXp(lead,11,28));
            Assert.IsTrue(w.FeedWorker(lead,11,28));
            Assert.AreEqual(100,w.Grade(lead));
            Assert.AreEqual(0,w.CarryXp(lead));
            Assert.AreEqual(0,w.PromotionNeed(lead,0));
            Assert.IsFalse(w.CanPromote(lead));
            Assert.IsFalse(w.FeedWorker(lead,11));
            Assert.AreEqual(4,w.SupplyCount(11));
            Assert.AreEqual(0,w.Crew.Workers[1].StarXp);
            Reload(w);
            Assert.AreEqual(10000,w.Crew.Workers[0].StarXp);
        }

        [TestCase(1,50,500)]
        [TestCase(1,149,1049)]
        [TestCase(2,150,1000)]
        [TestCase(3,700,3000)]
        [TestCase(4,1400,5000)]
        [TestCase(5,0,0)]
        public void OldStarProgressMigratesOnce(int stars,int oldXp,int expected)
        {
            var w=Office(1);
            var save=SaveSystem.Capture(w,null);
            save.workerGradeVersion=0;
            save.workers[0].stars=stars;
            save.workers[0].starXp=oldXp;
            SaveSystem.Apply(w,save);
            for(int i=0;i<2;i++)
            {
                var worker=w.Crew.Workers[0];
                Assert.AreEqual(stars,worker.Stars);
                Assert.AreEqual(expected,worker.StarXp);
                Reload(w);
            }
        }

        [TestCase(1,10)]
        [TestCase(2,20)]
        [TestCase(3,30)]
        [TestCase(4,50)]
        [TestCase(5,100)]
        public void AllGradesNeedOneHundredAndImproveRealStats(int stars,int cap)
        {
            var w=Office(1);
            var save=SaveSystem.Capture(w,null);
            save.workers[0].stars=stars;
            save.workers[0].starXp=0;
            SaveSystem.Apply(w,save);
            var worker=w.Crew.Workers[0];
            Assert.IsTrue(w.AddSupply(0,4*cap+1));
            for(int grade=1;grade<=cap;grade++)
            {
                float rate=worker.MineRate, hp=worker.MaxStamina;
                long grams=worker.Backpack.CapacityGrams;
                var expected=w.GradeValue(worker,StaffStat.Mining,grade);
                Assert.IsTrue(w.FeedWorker(worker,0,3));
                Assert.AreEqual(grade-1,w.Grade(worker));
                Assert.AreEqual(75,w.GradeXp(worker));
                Assert.AreEqual(rate,worker.MineRate);
                Assert.IsTrue(w.FeedWorker(worker,0));
                Assert.AreEqual(grade,w.Grade(worker));
                Assert.Greater(worker.MineRate,rate);
                Assert.Greater(worker.MaxStamina,hp);
                Assert.Greater(worker.Backpack.CapacityGrams,grams);
                Assert.AreEqual(expected,worker.MineRate,1e-4);
                Assert.AreEqual(grade==cap?100:0,w.GradeXp(worker));
            }
            Assert.IsFalse(w.FeedWorker(worker,0));
            Assert.AreEqual(1,w.SupplyCount(0));
        }

        [Test]
        public void ExactGradeRollSurvivesSplitBatchAndSave()
        {
            var a=Office(0);
            var b=Office(0);
            Assert.IsTrue(a.TryDraw(0,10,a.DrawCost(0,10),out var batch));
            for(int i=0;i<10;i++)
            {
                Assert.IsTrue(b.TryDraw(0,1,b.DrawCost(0,1),out var solo));
                Assert.AreEqual(batch[i].Stars,solo[0].Stars);
                Assert.AreEqual(batch[i].IsWorker,solo[0].IsWorker);
                if(!batch[i].IsWorker) Assert.AreEqual(SupplyCatalog.Stars(batch[i].Item),batch[i].Stars);
            }
            Reload(b);
            Assert.AreEqual(a.DrawHires,b.Crew.ActiveCount);
            for(int i=0;i<a.Crew.Count;i++) Assert.AreEqual(a.Crew.Workers[i].Stars,b.Crew.Workers[i].Stars);
        }

        [Test]
        public void InsufficientMaterialsAndWrongWorkerAreNeverCharged()
        {
            var w=Office();
            var other=Office(1).Crew.Workers[0];
            var a=w.Crew.Workers[0];
            w.AddSupply(0,41);
            Assert.IsFalse(w.FeedWorker(other,0));
            Assert.IsFalse(w.FeedWorker(a,0,int.MaxValue));
            Assert.IsFalse(w.FeedWorker(a,0,-1));
            Assert.IsTrue(w.FeedWorker(a,0,40));
            var balance=w.Wallet.BalanceCents;
            Assert.IsFalse(w.Promote(a,w.PromotionCost(a)));
            Assert.AreEqual(balance,w.Wallet.BalanceCents);
            Assert.AreEqual(1,w.SupplyCount(0));
            Assert.AreEqual(1000,a.StarXp);
        }

        [Test]
        public void PromotionIsPaidOnceAndPreservesIdentityGearAndTraining()
        {
            var w=Office(2);
            var lead=w.Crew.Workers[0];
            w.RenameStaff(lead,"별이");
            w.SetStaffFavorite(lead,true);
            w.TrainStaff(lead,StaffStat.Mining,w.StaffPrice(lead,StaffStat.Mining));
            var d=SaveSystem.Capture(w,null);
            d.workshop.iron=d.workshop.copper=d.workshop.crystal=1000;
            SaveSystem.Apply(w,d);
            lead=w.Crew.Workers[0];
            Assert.IsTrue(w.MakeGear(lead,StaffGear.Pick));
            Assert.IsFalse(w.CanPromote(lead));
            double colleague=w.StaffValue(w.Crew.Workers[1],StaffStat.Mining);
            for(int rank=1;rank<5;rank++)
            {
                d=SaveSystem.Capture(w,null);
                d.workers[0].starXp=w.PromotionXp(lead);
                SaveSystem.Apply(w,d);
                lead=w.Crew.Workers[0];
                double before=w.StaffValue(lead,StaffStat.Mining);
                var funds=w.Wallet.BalanceCents;
                long price=w.PromotionCost(lead);
                int stock=w.GearStock(0),iron=w.PromotionNeed(lead,0);
                Assert.IsFalse(w.Promote(lead,price-1));
                Assert.AreEqual(stock,w.GearStock(0));
                var max=w.PromotedValue(lead,StaffStat.Stamina);
                var rate=w.PromotedValue(lead,StaffStat.Mining);
                var bag=w.PromotedValue(lead,StaffStat.Capacity);
                Assert.IsTrue(w.Promote(lead,price));
                Assert.IsFalse(w.Promote(lead,price));
                Assert.AreEqual(funds-price,w.Wallet.BalanceCents);
                Assert.AreEqual(stock-iron,w.GearStock(0));
                Assert.AreEqual(rank+1,lead.Stars);
                Assert.AreEqual(0,lead.StarXp);
                Assert.Greater(rate,before*1.25);
                Assert.AreEqual(rate,lead.MineRate,1e-4);
                Assert.AreEqual(max,lead.MaxStamina,1e-4);
                Assert.AreEqual(bag,w.StaffValue(lead,StaffStat.Capacity));
                Reload(w);
                lead=w.Crew.Workers[0];
                Assert.AreEqual(rate,lead.MineRate,1e-4);
                Assert.AreEqual(rank+1,lead.Stars);
                Assert.AreEqual("별이",lead.Name(true));
                Assert.IsTrue(lead.Favorite);
                Assert.AreEqual(1,w.StaffLevel(lead,StaffStat.Mining));
                Assert.AreEqual(1,w.GearLevel(lead,StaffGear.Pick));
            }
            Assert.AreEqual(colleague,w.StaffValue(w.Crew.Workers[1],StaffStat.Mining));
            Assert.IsFalse(w.CanPromote(lead));
        }

        [Test]
        public void StarOddsIncludeWorkerGateAndCoverExactlyTheListedRolls()
        {
            for(int t=0;t<8;t++)
            {
                foreach(int chance in new[]{0,DrawCatalog.WorkerPercent(t),100})
                {
                    double total=0;
                    for(int rank=1;rank<=5;rank++) total+=DrawCatalog.StarPercent(t,rank,chance);
                    Assert.AreEqual(chance,total,1e-8);
                }
                int[] seen=new int[6];
                for(int i=0;i<100000;i++) seen[DrawCatalog.RollStars(775,i,t)]++;
                for(int rank=1;rank<=5;rank++)
                {
                    double p=DrawCatalog.StarPercent(t,rank,100)/100;
                    Assert.AreEqual(100000*p,seen[rank],6*Math.Sqrt(100000*p*(1-p)));
                }
                Debug.Log($"star-sample tier={t} ranks={string.Join("/",seen)}");
            }
            for(int i=0;i<SupplyCatalog.Count;i++)
            {
                Assert.That(SupplyCatalog.Stars(i),Is.InRange(1,5));
                if(SupplyCatalog.IsFood(i))
                {
                    Assert.Greater(SupplyCatalog.FoodXp(i),0);
                    for(int j=0;j<i;j++)
                    {
                        Assert.AreNotEqual(SupplyCatalog.FoodXp(i),SupplyCatalog.FoodXp(j));
                        Assert.GreaterOrEqual((SupplyCatalog.FoodXp(i)-SupplyCatalog.FoodXp(j))*
                            (SupplyCatalog.Stars(i)-SupplyCatalog.Stars(j)),0);
                    }
                }
            }
        }
    }
}
