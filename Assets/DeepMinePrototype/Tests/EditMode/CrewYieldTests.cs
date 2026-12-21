using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class CrewYieldTests
    {
        // Real checkpoint and dispatch, with funds, office upgrades and a
        // completed previous floor prepared. No player swings or seeded loot.
        private static void Recruit(GameWorld w,int tier)
        {
            Assert.AreEqual(tier,w.DrawBand);
            int start=w.Crew.ActiveCount;
            for(int i=0;i<w.DrawGuarantee(0);i++)
            {
                Assert.IsTrue(w.TryDraw(0,1,w.DrawCost(0,1),out _));
                if (w.Crew.ActiveCount>start) return;
            }
            Assert.Fail("Missed the listed guarantee");
        }

        private static GameWorld Prepare(ulong seed,int stage,int staff,bool addOne)
        {
            var w=TestWorlds.New(seed);
            int previous=System.Math.Max(1,stage-1);
            w.RestoreStage(previous,stage>1,540,-(long)(w.StageDepthOf(stage-1)*100),0);
            w.StageUnlocked=stage;
            w.Wallet.Earn(new System.Numerics.BigInteger(long.MaxValue)*100);
            int tier=w.DrawBand;
            int rank=stage>=11 ? 10 : stage>=7 ? 5 : 0;
            foreach(var id in new[]{"crew.range","crew.backpack","crew.moveSpeed","crew.mineRate","crew.talent"})
            {
                var d=w.Defs.GetUpgrade(id);
                if(d!=null) w.Upgrades.SetLevel(id,System.Math.Min(rank,UpgradeService.MaxLevel(d)));
            }
            for(int i=0;i<staff;i++) Recruit(w,tier);
            foreach(var a in w.Crew.Workers)
                foreach(var stat in new[]{StaffStat.Stamina,StaffStat.Mining,StaffStat.Capacity})
                    for(int j=w.StaffLevel(a,stat);j<rank;j++) Assert.IsTrue(w.TrainStaff(a,stat,w.StaffPrice(a,stat)));
            if(addOne) Recruit(w,tier);
            // Both comparison groups start with the same personal collection cart.
            var save=SaveSystem.Capture(w,null);
            save.workshop.iron+=3;
            save.workshop.copper+=3;
            SaveSystem.Apply(w,save);
            Assert.IsTrue(w.MakeGear(w.Crew.Workers[0],StaffGear.Cart));
            return w;
        }

        [Test]
        public void IndividualTeachingOnlyTransfersWhatTheCrewHasLearned()
        {
            var w=Prepare(917,14,1,false);
            var veteran=w.Crew.Workers[0];
            Assert.IsTrue(w.TrainStaff(veteran,StaffStat.Walk,w.StaffPrice(veteran,StaffStat.Walk)));
            var offer=w.DrawInduction(6);
            Assert.AreEqual(4,offer.Mining);
            Assert.AreEqual(4,offer.Capacity);
            Assert.AreEqual(4,offer.Stamina);
            Recruit(w,6);
            var rookie=w.Crew.Workers[1];
            Assert.AreEqual(0,w.StaffLevel(rookie,StaffStat.Walk));
            Assert.AreEqual(0,w.StaffLevel(rookie,StaffStat.Climb));
            Assert.AreEqual(10,w.StaffLevel(veteran,StaffStat.Mining));
            Assert.AreEqual(4,w.StaffLevel(rookie,StaffStat.Mining));
            Assert.AreEqual(StaffGear.None,rookie.EquippedGear);
            Assert.AreEqual(4,w.StaffLevel(rookie,StaffStat.Capacity));
            Assert.AreEqual(4,w.StaffLevel(rookie,StaffStat.Stamina));
            Assert.AreEqual(rookie.MaxStamina,rookie.Stamina);
            var data=SaveSystem.Capture(w,null);
            SaveSystem.Apply(w,data);
            Assert.AreEqual(4,w.StaffLevel(w.Crew.Workers[1],StaffStat.Mining));
            Assert.AreEqual(10,w.StaffLevel(w.Crew.Workers[0],StaffStat.Mining));
        }

        [Test]
        public void LatePricesAndTrainingStayBoundedAndNeverRewardRetirement()
        {
            var w=Prepare(715,1,1,false);
            Assert.IsFalse(w.DrawInduction(0).Active);
            w.RestoreStage(14,true,540,-100000,0,true);
            Assert.AreEqual(3,w.DrawInduction(7).Capacity);
            Assert.AreEqual(0,w.DrawInduction(0).Mining);
            var lead=w.Crew.Workers[0];
            for(int i=0;i<10;i++) Assert.IsTrue(w.TrainStaff(lead,StaffStat.Mining,w.StaffPrice(lead,StaffStat.Mining)));
            Assert.AreEqual(4,w.DrawInduction(7).Mining);
            Assert.AreEqual(3,w.DrawInduction(7).Stamina);
            w.Recruitment.HiredCount=20;
            long atTwenty=w.DrawCost(0,10);
            w.Recruitment.HiredCount=25;
            long atTwentyFive=w.DrawCost(0,10);
            Assert.Greater(atTwentyFive,atTwenty);
            Assert.Less(atTwentyFive,atTwenty*4);
            w.Recruitment.HiredCount=1000;
            Assert.Greater(w.DrawCost(0,10),atTwentyFive);
            Assert.Greater(w.DrawUnitAfter(1),w.DrawUnitAfter(0));
        }

        [Test]
        public void BulkOrdersOnlyPayDeliveredCrewOreOnceEvenAcrossReloads()
        {
            var w=Prepare(775,14,2,false);
            w.StartStage();
            Assert.AreEqual(50,w.BulkTargetTonnes);
            byte stone=w.Defs.Materials.IdOf("Stone");
            long mass=w.Defs.Materials.Get(stone).MassGrams;
            long target=50000000L*w.Defs.Balance.stage.valueDivisor;
            long load=(target/5+mass-1)/mass;
            var post=w.StageSalePoint;
            w.Player.Backpack.Add(stone,load*6,mass);
            var playerQuote=w.UnsoldCents;
            Assert.AreEqual(playerQuote,w.SellBackpack(w.Player,post).TotalCents);
            Assert.AreEqual(0,w.BulkSoldGrams);
            var a=w.Crew.Workers[0];
            a.Backpack.Add(stone,load*4,mass);
            var gross=w.SellBackpack(a,post).TotalCents;
            Assert.AreEqual(System.Numerics.BigInteger.Zero,w.BulkPremium);
            a.Backpack.Add(stone,load*2,mass);
            var expected=w.UnsoldCents;
            var before=w.Wallet.BalanceCents;
            var receipt=w.SellBackpack(a,post);
            Assert.AreEqual(expected,receipt.TotalCents);
            Assert.AreEqual(before+expected,w.Wallet.BalanceCents);
            var premium=w.BulkPremium;
            Assert.IsTrue(premium>0);
            gross+=receipt.TotalCents-premium;
            Assert.AreEqual(gross*(load*6*mass-target)/(load*6*mass),premium);
            var data=SaveSystem.Capture(w,null);
            SaveSystem.Apply(w,data);
            Assert.AreEqual(premium,w.BulkPremium);
            Assert.AreEqual(before+expected,w.Wallet.BalanceCents);
            if(w.StagePhase==StagePhase.Hub) w.StartStage();
            else
            {
                w.RequestStageEnd();
                Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,40));
                w.StartStage();
            }
            Assert.AreEqual(0,w.BulkSoldGrams);
            var other=w.Crew.Workers[1];
            other.Backpack.Add(stone,load*6,mass);
            w.SellBackpack(other,w.StageSalePoint);
            Assert.AreEqual(premium,w.BulkPremium);
            other.Backpack.Add(stone,load*10,mass);
            var quoted=w.Sales.Quote(other.Backpack,w.SellMultiplierPermille);
            w.SellBackpack(other,w.StageSalePoint);
            Assert.AreEqual((gross+quoted)/2,w.BulkPremium);
            var after=w.Wallet.BalanceCents;
            w.SellBackpack(other,w.StageSalePoint);
            Assert.AreEqual(after,w.Wallet.BalanceCents);
        }

        // A high-volume full dispatch gets its own test case and timeout.
        public static System.Collections.IEnumerable PairedInputs()
        {
            foreach(int stage in new[]{1,8,14})
            foreach(int seed in new[]{775,1747,8741})
            for(int extra=0;extra<=1;extra++)
                yield return new TestCaseData(stage,stage==1?1:stage==8?12:20,seed,extra);
        }

        [TestCaseSource(nameof(PairedInputs)),Category("CrewPerformance")]
        public void PairedDispatch(int stage,int crew,int worldSeed,int extra)
        {
            ulong seed=(ulong)worldSeed;
            {
                var w=Prepare(seed,stage,crew,extra==1);
                int n=w.Crew.ActiveCount;
                Assert.AreEqual(crew+extra,n);
                long cells=0,grams=0;
                var income=System.Numerics.BigInteger.Zero;
                w.Sold+=(a,r,f)=>{
                    if(a is WorkerAgent) { cells+=r.CellsSold; grams+=r.GramsSold; income+=r.TotalCents; }
                };
                Assert.IsTrue(w.StartDispatch());
                Assert.AreEqual(stage,w.StageNumber);
                var rookie=w.Crew.Workers[n-1];
                for(int i=0;i<3600 && w.StagePhase==StagePhase.Running;i++) w.Tick(1f/60);
                if(w.StagePhase==StagePhase.Running) w.RequestStageEnd();
                Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,60));
                Debug.Log($"dispatch stage={stage} seed={seed} crew={n} cells={cells} grams={grams} cents={income} trips={w.CartTrips} depth={w.StageDeepMeters:F2} rate={rookie.MineRate:F2} stamina={rookie.MaxStamina:F0} personal={rookie.LifetimeCellsMined} gramsMined={rookie.ShiftMinedGrams} bonus={w.BulkPremium}");
                if(stage==14) Assert.AreEqual(grams,w.BulkSoldGrams);
                else Assert.AreEqual(System.Numerics.BigInteger.Zero,w.BulkPremium);
                long settled=0;
                foreach(var a in w.Crew.Workers) settled+=a.ShiftSoldGrams;
                Assert.AreEqual(grams,settled);
                Assert.Greater(cells,0);
                if(stage==1 && extra==1)
                {
                    var data=SaveSystem.Capture(w,null);
                    long mined=rookie.ShiftMinedGrams;
                    Assert.Greater(mined,0);
                    SaveSystem.Apply(w,data);
                    var restored=w.Crew.Workers[n-1];
                    Assert.AreEqual(mined,restored.ShiftMinedGrams);
                    Assert.IsTrue(w.StartDispatch());
                    Assert.AreEqual(0,restored.ShiftMinedGrams);
                    Assert.AreEqual(0,restored.ShiftSoldGrams);
                }
            }
        }
    }
}
