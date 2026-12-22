using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class BathhouseTests
    {
        private static GameWorld Office()
        {
            var w=new GameWorld(TestWorlds.Load(),611,continuousMining:true);
            w.Terrain.UseBackgroundThreads=false;
            w.NewGame(611);
            TestWorlds.AddEmployee(w);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            return w;
        }

        private static GameWorld WithReserve(int level,long xp=0)
        {
            var w=Office();
            var save=SaveSystem.Capture(w,null);
            save.bathhouse=new BathhouseSave{format=1,level=level,reserveXp=xp};
            SaveSystem.Apply(w,save);
            return w;
        }

        private static void Reload(GameWorld w)
        {
            var save=SaveSystem.Capture(w,null);
            Assert.IsNull(save.bakery,"The legacy inventory cannot be issued again");
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)));
        }

        // Remove the actual JSON field. A zero-initialized embedded object
        // is not the same input as a file from before the feature existed.
        private static string Omit(string json,string field,object value)
        {
            string key="\""+field+"\":";
            foreach(string text in new[]{JsonUtility.ToJson(value),"null","{}"})
                json=json.Replace(","+key+text,"").Replace(key+text+",","");
            StringAssert.DoesNotContain(key,json);
            return json;
        }

        [Test]
        public void UpgradesKeepTheMeasuredDepthPriceAndActiveTimeSchedule()
        {
            int[] depths={0,50,200,400,600};
            long[] cents={0,500_000,50_000_000,5_000_000_000,50_000_000_000};
            Assert.AreEqual(depths.Length,GameWorld.BathhouseMaxLevel);
            for(int i=0;i<depths.Length;i++)
            {
                Assert.AreEqual(depths[i],GameWorld.BathhouseDepth(i+1));
                Assert.AreEqual(cents[i],GameWorld.BathhouseCost(i+1));
                Assert.AreEqual(300d-60d*i,GameWorld.BathhouseInterval(i+1));
            }
        }

        [TestCase(1,25)]
        [TestCase(2,60)]
        [TestCase(3,120)]
        [TestCase(4,220)]
        [TestCase(5,350)]
        public void OnlyWholeIntervalsCreditTheReserve(int level,int xp)
        {
            var w=WithReserve(level);
            Assert.AreEqual(xp,GameWorld.BathhouseXp(level));
            double seconds=GameWorld.BathhouseInterval(level);
            Assert.AreEqual(seconds,w.BathhouseSecondsLeft,1e-8);
            w.AdvanceBathhouse(seconds-.125);
            Assert.Zero(w.BathReserveXp);
            Assert.AreEqual(.125,w.BathhouseSecondsLeft,1e-8);
            w.AdvanceBathhouse(.125);
            Assert.AreEqual(xp,w.BathReserveXp);
            Assert.AreEqual(seconds,w.BathhouseSecondsLeft,1e-8);
            w.AdvanceBathhouse(2.25*seconds);
            Assert.AreEqual(3*xp,w.BathReserveXp);
            Assert.AreEqual(.75*seconds,w.BathhouseSecondsLeft,1e-8);
            Assert.Zero(w.Crew.Workers[0].StarXp,"Allocation requires an explicit decision");
            Assert.Zero(w.SupplyCount(0));
        }

        [TestCase(1)]
        [TestCase(3)]
        [TestCase(10)]
        public void ActiveTimeIsIndependentOfTheSimulationClock(int speed)
        {
            var w=WithReserve(5);
            const int hz=60;
            for(int frame=1;frame<=3*60*hz;frame++)
            {
                w.Clock.AdvanceExact((double)speed/hz);
                w.AdvanceBathhouse(1d/hz);
                if(frame%(60*hz)==0 || frame%(60*hz)==60*hz-1)
                {
                    int cycles=frame/(60*hz);
                    Assert.AreEqual(350L*cycles,w.BathReserveXp,"Frame "+frame);
                    Assert.AreEqual((cycles+1)*60d-(double)frame/hz,w.BathhouseSecondsLeft,1e-7);
                }
            }
            Assert.AreEqual(180d*speed,w.Clock.SimTime,1e-6);
        }

        [Test]
        public void PricesDepthAndStaleQuotesAreCheckedBeforeEveryUpgrade()
        {
            var w=Office();
            Assert.AreEqual(1,w.BathhouseLevel);
            Assert.AreEqual(0,GameWorld.BathhouseCost(1));
            var spent=w.Wallet.LifetimeSpentCents;
            for(int level=2;level<=5;level++)
            {
                long fee=GameWorld.BathhouseCost(level);
                int depth=GameWorld.BathhouseDepth(level);
                Assert.Greater(fee,0);
                Assert.Greater(depth,0);
                w.Wallet.BalanceCents=fee;
                w.StageDeepCellY=1L-(long)depth*WorldConstants.CellsPerMeter;
                Assert.IsFalse(w.CanUpgradeBathhouse,"One centimetre short");
                Assert.IsFalse(w.UpgradeBathhouse(level-1,fee));
                w.StageDeepCellY--;
                w.Wallet.BalanceCents=fee-1;
                Assert.IsFalse(w.CanUpgradeBathhouse,"One cent short");
                Assert.IsFalse(w.UpgradeBathhouse(level-1,fee));
                Assert.AreEqual(fee-1,(long)w.Wallet.BalanceCents);
                w.Wallet.BalanceCents=fee;
                Assert.IsTrue(w.CanUpgradeBathhouse);
                Assert.IsFalse(w.UpgradeBathhouse(level,fee));
                Assert.IsFalse(w.UpgradeBathhouse(level-1,fee-1));
                Assert.AreEqual(spent,w.Wallet.LifetimeSpentCents);
                Assert.IsTrue(w.UpgradeBathhouse(level-1,fee));
                Assert.AreEqual(level,w.BathhouseLevel);
                spent+=fee;
                Assert.AreEqual(spent,w.Wallet.LifetimeSpentCents);
                Assert.AreEqual(0,(long)w.Wallet.BalanceCents);
                Assert.IsFalse(w.UpgradeBathhouse(level-1,fee));
            }
            w.Wallet.BalanceCents=long.MaxValue;
            Assert.IsFalse(w.CanUpgradeBathhouse);
            Assert.IsFalse(w.UpgradeBathhouse(5,0));
            Assert.AreEqual(spent,w.Wallet.LifetimeSpentCents);
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void UpgradingPreservesTheFractionAndCreditsTheNewRateAtCompletion(int level)
        {
            var w=WithReserve(level-1,713);
            w.AdvanceBathhouse(GameWorld.BathhouseInterval(level-1)*.75);
            long fee=GameWorld.BathhouseCost(level);
            w.Wallet.BalanceCents=fee;
            w.StageDeepCellY=-(long)GameWorld.BathhouseDepth(level)*WorldConstants.CellsPerMeter;
            Assert.IsTrue(w.UpgradeBathhouse(level-1,fee));
            Assert.AreEqual(713,w.BathReserveXp);
            double next=GameWorld.BathhouseInterval(level)*.25;
            Assert.AreEqual(next,w.BathhouseSecondsLeft,1e-8);
            w.AdvanceBathhouse(next-.125);
            Assert.AreEqual(713,w.BathReserveXp);
            w.AdvanceBathhouse(.125);
            Assert.AreEqual(713+GameWorld.BathhouseXp(level),w.BathReserveXp);
        }

        [Test]
        public void SaveAndPauseDoNotDuplicateANearlyFinishedInterval()
        {
            var w=WithReserve(5,700);
            w.AdvanceBathhouse(59.75);
            var data=SaveSystem.Capture(w,null);
            data.bathhouse.reserveXp=0;
            Assert.AreEqual(700,w.BathReserveXp);
            data.bathhouse.reserveXp=700;
            data.savedAtUtc="2000-01-01T00:00:00Z";
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)));
            w.Clock.Paused=true;
            w.AdvanceBathhouse(86400);
            Assert.AreEqual(.25,w.BathhouseSecondsLeft,1e-6);
            Assert.AreEqual(700,w.BathReserveXp);
            w.Clock.Paused=false;
            w.AdvanceBathhouse(.25);
            Reload(w);
            Assert.AreEqual(1050,w.BathReserveXp);
            Assert.AreEqual(60d,w.BathhouseSecondsLeft,1e-6);
            w.AdvanceBathhouse(0);
            Assert.AreEqual(1050,w.BathReserveXp);
        }

        [Test]
        public void ReentrantWalletNotificationsCannotBuyTwoLevels()
        {
            var w=Office();
            long price=GameWorld.BathhouseCost(2);
            w.Wallet.BalanceCents=GameWorld.BathhouseCost(3)+2*price;
            w.StageDeepCellY=-(long)GameWorld.BathhouseDepth(3)*WorldConstants.CellsPerMeter;
            bool attempted=false,second=false;
            w.Wallet.Changed+=()=>{
                if(attempted) return;
                attempted=true;
                second=w.UpgradeBathhouse(1,price);
            };
            var start=w.Wallet.BalanceCents;
            Assert.IsTrue(w.UpgradeBathhouse(1,price));
            Assert.IsTrue(attempted);
            Assert.IsFalse(second);
            Assert.AreEqual(2,w.BathhouseLevel);
            Assert.AreEqual(start-price,w.Wallet.BalanceCents);
        }

        [Test]
        public void NewCampaignResetsBothProgressAndReserve()
        {
            var w=WithReserve(5,100);
            w.AdvanceBathhouse(30);
            w.NewGame(611);
            Assert.AreEqual(1,w.BathhouseLevel);
            Assert.AreEqual(300d,w.BathhouseSecondsLeft,1e-8);
            Assert.Zero(w.BathReserveXp);
        }

        private static string PreviousJson(GameWorld w,BakerySave legacy)
        {
            var save=SaveSystem.Capture(w,null);
            save.bathhouse=null;
            save.bakery=legacy??new BakerySave();
            string json=JsonUtility.ToJson(save);
            // Some Unity serializers materialize a null nested class with
            // zero fields. A historical file lacks the entire field.
            json=Omit(json,"bathhouse",new BathhouseSave());
            return legacy==null ? Omit(json,"bakery",save.bakery) : json;
        }

        [Test]
        public void OldSavesWithoutEitherFacilityKeepTheirSupplyItems()
        {
            var w=WithReserve(5,17);
            Assert.IsTrue(w.AddSupply(0,6));
            Assert.IsTrue(w.AddSupply(11,3));
            string old=PreviousJson(w,null);
            foreach(var target in new[]{Office(),w})
            {
                SaveSystem.Apply(target,JsonUtility.FromJson<SaveData>(old));
                Reload(target);
                Assert.AreEqual(1,target.BathhouseLevel);
                Assert.AreEqual(300d,target.BathhouseSecondsLeft,1e-8);
                Assert.Zero(target.BathReserveXp);
                Assert.AreEqual(6,target.SupplyCount(0));
                Assert.AreEqual(3,target.SupplyCount(11));
            }
        }

        [Test]
        public void LegacyJsonConvertsEveryBreadOnceAndResumesTheOriginalFraction()
        {
            var source=Office();
            Assert.IsTrue(source.AddSupply(0,4));
            Assert.IsTrue(source.AddSupply(11,9));
            var legacy=new BakerySave{level=5,progress=.75,stock=new[]{1,2,3,4,5}};
            var old=PreviousJson(source,legacy);
            var w=Office();
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(old));
            const long expected=25+2*60+3*120+4*220+5*350;
            Assert.AreEqual(expected,w.BathReserveXp);
            Assert.AreEqual(5,w.BathhouseLevel);
            Assert.AreEqual(15d,w.BathhouseSecondsLeft,1e-8);
            var captured=SaveSystem.Capture(w,null);
            Assert.IsNull(captured.bakery);
            Assert.AreEqual(1,captured.bathhouse.format);
            Assert.AreEqual(expected,captured.bathhouse.reserveXp);
            Assert.IsTrue(w.TakeBath(w.Crew.Workers[0],false,100));
            Reload(w);
            w.AdvanceBathhouse(15);
            Reload(w);
            Assert.AreEqual(expected-100+350,w.BathReserveXp);
            Assert.AreEqual(100,w.Crew.Workers[0].StarXp);
            Assert.AreEqual(4,w.SupplyCount(0));
            Assert.AreEqual(9,w.SupplyCount(11));
        }

        [Test]
        public void LargeAndDamagedLegacyStacksNeverWrapOrCreditUnknownItems()
        {
            var w=Office();
            var legacy=new BakerySave{level=4,progress=1.5,
                stock=new[]{int.MaxValue,int.MaxValue,int.MaxValue,int.MaxValue,int.MaxValue,100}};
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(PreviousJson(w,legacy)));
            Reload(w);
            Assert.AreEqual(775L*int.MaxValue,w.BathReserveXp);
            Assert.AreEqual(120d,w.BathhouseSecondsLeft,1e-8);
            legacy.stock=new[]{-2,4};
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(PreviousJson(w,legacy)));
            Assert.AreEqual(4*60,w.BathReserveXp);
            legacy.stock=null;
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(PreviousJson(w,legacy)));
            Assert.Zero(w.BathReserveXp);
        }

        [TestCase(1,1,0)]
        [TestCase(1,0,75)]
        [TestCase(0,3,145)]
        public void NewDataWinsEvenIfTheBakeryStillHasBread(int format,int level,int reserve)
        {
            var w=Office();
            var save=SaveSystem.Capture(w,null);
            save.bakery=new BakerySave{level=5,stock=new[]{0,0,0,0,1},progress=.75};
            save.bathhouse=new BathhouseSave{format=format,level=level,reserveXp=reserve,progress=.25};
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)));
            Reload(w);
            Assert.AreEqual(Math.Max(1,level),w.BathhouseLevel);
            Assert.AreEqual(reserve,w.BathReserveXp);
            Assert.AreEqual(.75*GameWorld.BathhouseInterval(w.BathhouseLevel),w.BathhouseSecondsLeft,1e-8);
        }

        [TestCase(-1d)]
        [TestCase(1d)]
        [TestCase(17d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void CorruptProgressCannotGenerateXp(double progress)
        {
            var w=Office();
            var data=SaveSystem.Capture(w,null);
            data.bathhouse.level=3;
            data.bathhouse.progress=progress;
            data.bathhouse.reserveXp=-50;
            SaveSystem.Apply(w,data);
            Assert.Zero(w.BathReserveXp);
            Assert.AreEqual(180d,w.BathhouseSecondsLeft,1e-8);
            w.AdvanceBathhouse(.5);
            Assert.Zero(w.BathReserveXp);
        }

        [Test]
        public void InvalidTimeIsIgnoredAndLargeGainsSaturateInsteadOfWrapping()
        {
            var w=WithReserve(5);
            foreach(double bad in new[]{0d,-1d,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
                w.AdvanceBathhouse(bad);
            Assert.AreEqual(60d,w.BathhouseSecondsLeft);
            Assert.Zero(w.BathReserveXp);
            w.AdvanceBathhouse(86400);
            Assert.AreEqual(1440L*350,w.BathReserveXp);
            w.AdvanceBathhouse(60d*int.MaxValue);
            Assert.AreEqual((1440L+int.MaxValue)*350,w.BathReserveXp);
            w.AdvanceBathhouse(1e22);
            Assert.AreEqual(long.MaxValue,w.BathReserveXp);
            Reload(w);
            w.AdvanceBathhouse(60);
            Assert.AreEqual(long.MaxValue,w.BathReserveXp);
            var a=w.Crew.Workers[0];
            Assert.AreEqual(100,w.PreviewBathXp(a,false));
            Assert.IsTrue(w.TakeBath(a,false,100));
            Assert.AreEqual(long.MaxValue-100,w.BathReserveXp);
            w.AdvanceBathhouse(60);
            Assert.AreEqual(long.MaxValue,w.BathReserveXp);
        }

        [Test]
        public void APartialVisitAndOneMoreCycleGiveExactlyOneGradeWithoutUsingFood()
        {
            var w=Office();
            var a=w.Crew.Workers[0];
            Assert.IsTrue(w.AddSupply(0,2));
            Assert.Zero(w.PreviewBathXp(a,false));
            Assert.IsFalse(w.TakeBath(a,false,0));
            w.AdvanceBathhouse(900);
            Assert.AreEqual(75,w.PreviewBathXp(a,false));
            Assert.AreEqual(75,w.PreviewBathXp(a,true));
            Assert.IsTrue(w.TakeBath(a,true,75));
            Assert.AreEqual(75,a.StarXp);
            Assert.Zero(w.Grade(a));
            Assert.Zero(w.BathReserveXp);
            double power=a.MaxStamina,rate=a.MineRate;
            long pack=a.Backpack.CapacityGrams;
            double nextPower=w.GradeValue(a,StaffStat.Stamina,1);
            double nextRate=w.GradeValue(a,StaffStat.Mining,1);
            double nextPack=w.GradeValue(a,StaffStat.Capacity,1);
            w.AdvanceBathhouse(300);
            Assert.IsTrue(w.TakeBath(a,false,25));
            Assert.AreEqual(100,a.StarXp);
            Assert.AreEqual(1,w.Grade(a));
            Assert.Greater(a.MaxStamina,power);
            Assert.Greater(a.MineRate,rate);
            Assert.Greater(a.Backpack.CapacityGrams,pack);
            Assert.AreEqual(nextPower,a.MaxStamina,1e-5);
            Assert.AreEqual(nextRate,a.MineRate,1e-5);
            Assert.AreEqual(nextPack,a.Backpack.CapacityGrams/(1000d*Math.Max(1,w.Stage.valueDivisor)),1e-6);
            Assert.AreEqual(2,w.SupplyCount(0));
        }

        [TestCase(1,1000)]
        [TestCase(2,2000)]
        [TestCase(3,3000)]
        [TestCase(4,5000)]
        [TestCase(5,10000)]
        public void GradeAndTitleQuotesStopAtTheirOwnBoundaries(int stars,int cap)
        {
            var w=Office();
            var save=SaveSystem.Capture(w,null);
            save.workers[0].stars=stars;
            save.workers[0].starXp=cap-130;
            save.bathhouse.reserveXp=350;
            SaveSystem.Apply(w,save);
            var a=w.Crew.Workers[0];
            Assert.AreEqual(30,w.PreviewBathXp(a,false));
            Assert.AreEqual(130,w.PreviewBathXp(a,true));
            Assert.IsFalse(w.TakeBath(a,false,130));
            Assert.IsFalse(w.TakeBath(a,true,30));
            Assert.AreEqual(350,w.BathReserveXp);
            Assert.IsTrue(w.TakeBath(a,false,30));
            Assert.AreEqual(cap-100,a.StarXp);
            Assert.AreEqual(100,w.PreviewBathXp(a,false));
            Assert.AreEqual(100,w.PreviewBathXp(a,true));
            Assert.IsTrue(w.TakeBath(a,true,100));
            Assert.AreEqual(cap,a.StarXp);
            Assert.AreEqual(stars,a.Stars);
            Assert.Zero(w.CarryXp(a));
            Assert.AreEqual(220,w.BathReserveXp);
            Assert.Zero(w.PreviewBathXp(a,true));
            Assert.Zero(w.PreviewBathXp(a,false));
            Assert.IsFalse(w.TakeBath(a,false,0));
            Assert.IsFalse(w.TakeBath(a,true,100));
            Assert.AreEqual(220,w.BathReserveXp);
        }

        [Test]
        public void ExpiredQuotesNeverConsumeOrReassignXp()
        {
            var w=WithReserve(1,75);
            var a=w.Crew.Workers[0];
            var b=DebugWorldTools.SpawnWorker(w,6,0);
            int old=w.PreviewBathXp(a,false);
            Assert.AreEqual(75,old);
            w.AdvanceBathhouse(300);
            Assert.IsFalse(w.TakeBath(a,false,old),"A new interval changed the quote");
            Assert.AreEqual(100,w.PreviewBathXp(a,false));
            Assert.IsTrue(w.AddSupply(0,1));
            Assert.IsTrue(w.FeedWorker(a,0));
            Assert.IsFalse(w.TakeBath(a,false,100),"Food already supplied part of this grade");
            Assert.AreEqual(100,w.BathReserveXp);
            int other=w.PreviewBathXp(b,true);
            Assert.IsTrue(w.TakeBath(a,false,75));
            Assert.AreEqual(100,a.StarXp);
            Assert.IsFalse(w.TakeBath(b,true,other),"The shared reserve shrank");
            Assert.AreEqual(25,w.BathReserveXp);
            Assert.Zero(b.StarXp);
            Assert.IsFalse(w.TakeBath(null,true,25));
            Assert.IsFalse(w.TakeBath(b,true,-1));
            Assert.IsFalse(w.TakeBath(b,true,0));
            Assert.IsFalse(w.TakeBath(b,true,24));
            w.Crew.Dismiss(b);
            Assert.Zero(w.PreviewBathXp(b,true));
            Assert.IsFalse(w.TakeBath(b,true,25));
            Assert.AreEqual(25,w.BathReserveXp);
        }

        [Test]
        public void TheManagerChoosesOneRecipientAndStillApprovesThePromotion()
        {
            var w=WithReserve(5,1050);
            var a=w.Crew.Workers[0];
            var b=DebugWorldTools.SpawnWorker(w,6,0);
            Assert.IsTrue(w.AddSupply(11,7));
            Assert.IsTrue(w.AddSupply(12,1));
            Assert.IsTrue(w.UseSupply(12));
            Assert.IsTrue(w.AddSupply(13,1));
            Assert.IsTrue(w.UseSupply(13));
            w.Wallet.BalanceCents=5000;
            Assert.AreEqual(1000,w.PreviewBathXp(b,true));
            Assert.IsFalse(w.TakeBath(b,true,1050));
            Assert.IsTrue(w.TakeBath(b,true,1000));
            Assert.Zero(a.StarXp);
            Assert.AreEqual(1,b.Stars);
            Assert.AreEqual(1000,b.StarXp);
            Assert.Zero(w.CarryXp(b));
            Assert.AreEqual(7,w.SupplyCount(11));
            Assert.AreEqual(50,w.BathReserveXp);
            Assert.AreEqual(5000,(long)w.Wallet.BalanceCents);
            Assert.IsTrue(w.Promote(b,5000));
            Reload(w);
            Assert.IsFalse(w.TakeBath(b,true,50),"Stale worker object");
            Assert.AreEqual(2,w.Crew.Workers[1].Stars);
            Assert.Zero(w.Crew.Workers[1].StarXp);
            Assert.AreEqual(50,w.BathReserveXp);
            Assert.AreEqual(0,(long)w.Wallet.BalanceCents);
            Assert.IsTrue(w.TakeBath(w.Crew.Workers[0],false,50));
            Assert.Zero(w.BathReserveXp);
        }

        [Test]
        public void AFinalGradeUsesOnlyTheRemainingXpAndLeavesTheRestForOthers()
        {
            var w=WithReserve(5,350);
            var save=SaveSystem.Capture(w,null);
            save.workers[0].stars=5;
            save.workers[0].starXp=9980;
            SaveSystem.Apply(w,save);
            var a=w.Crew.Workers[0];
            Assert.AreEqual(20,w.PreviewBathXp(a,false));
            Assert.AreEqual(20,w.PreviewBathXp(a,true));
            Assert.IsFalse(w.TakeBath(a,true,350));
            Assert.IsTrue(w.TakeBath(a,true,20));
            Assert.AreEqual(10000,a.StarXp);
            Assert.IsFalse(w.TakeBath(a,true,20));
            Assert.AreEqual(330,w.BathReserveXp);
        }

        [Test]
        public void WorkContinuesOnDispatchButOfficeActionsAreBlocked()
        {
            var w=Office();
            w.Wallet.BalanceCents=GameWorld.BathhouseCost(2);
            w.StageDeepCellY=-(long)GameWorld.BathhouseDepth(2)*WorldConstants.CellsPerMeter;
            Assert.IsTrue(w.CanUpgradeBathhouse);
            Assert.IsTrue(w.StartDispatch());
            w.AdvanceBathhouse(300);
            Assert.AreEqual(25,w.BathReserveXp);
            Assert.IsFalse(w.CanUpgradeBathhouse);
            Assert.IsFalse(w.UpgradeBathhouse(1,GameWorld.BathhouseCost(2)));
            Assert.Zero(w.PreviewBathXp(w.Crew.Workers[0],false));
            Assert.IsFalse(w.TakeBath(w.Crew.Workers[0],false,25));
        }

        [Test]
        public void ProductionCannotChangeTheNextDrawOrSupplyInventory()
        {
            var plain=Office();
            var bathhouse=Office();
            plain.Wallet.BalanceCents=bathhouse.Wallet.BalanceCents=1_000_000_000;
            bathhouse.AdvanceBathhouse(3600);
            Assert.AreEqual(300,bathhouse.BathReserveXp);
            Assert.AreEqual(plain.DrawCount,bathhouse.DrawCount);
            Assert.AreEqual(plain.DrawRemaining(0),bathhouse.DrawRemaining(0));
            long quote=plain.DrawCost(0,10);
            Assert.AreEqual(quote,bathhouse.DrawCost(0,10));
            Assert.IsTrue(plain.TryDraw(0,10,quote,out var control));
            Assert.IsTrue(bathhouse.TryDraw(0,10,quote,out var trial));
            for(int i=0;i<10;i++)
            {
                Assert.AreEqual(control[i].Item,trial[i].Item);
                Assert.AreEqual(control[i].Quantity,trial[i].Quantity);
                Assert.AreEqual(control[i].Guaranteed,trial[i].Guaranteed);
                Assert.AreEqual(control[i].Stars,trial[i].Stars);
            }
            for(int id=0;id<SupplyCatalog.Count;id++)
                Assert.AreEqual(plain.SupplyCount(id),bathhouse.SupplyCount(id));
            Assert.AreEqual(plain.Wallet.BalanceCents,bathhouse.Wallet.BalanceCents);
        }
    }
}
