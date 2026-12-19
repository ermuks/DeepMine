using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class PassageRouteTests
    {
        private const ulong Seed=611;
        private const int Cells=17;

        private static string MidShift()
        {
            var w=TestWorlds.NewWithoutCaves(Seed);
            w.RestoreStage(4,false,1400,-3000,0);
            w.StartStage();
            // The only exit is the left shaft. The high arm goes around the
            // pillar and rejoins the low arm before the shaft, not above it.
            DebugWorldTools.Carve(w,5,-30,6,0);
            DebugWorldTools.Carve(w,5,-30,9.9,-29.2);
            DebugWorldTools.Carve(w,10.1,-30,17,-29.2);
            DebugWorldTools.Carve(w,7,-30,8,-25);
            DebugWorldTools.Carve(w,7,-26,17,-25);
            DebugWorldTools.Carve(w,16,-30,17,-25);
            TestWorlds.PlaceAt(w,w.Player,9.55,-30);
            var a=DebugWorldTools.SpawnWorker(w,14,-30);
            TestWorlds.PlaceAt(w,a,14,-30);
            w.Crew.StageBegin(a);
            byte soil=w.Defs.Materials.IdOf("Soil");
            a.Backpack.Add(soil,Cells,w.Defs.Materials.Get(soil).MassGrams);
            return JsonUtility.ToJson(SaveSystem.Capture(w,new SettingsSave()));
        }

        private static (double meters, double seconds) Deliver(string original,bool cut)
        {
            var w=TestWorlds.NewWithoutCaves(Seed);
            SaveSystem.Apply(w,JsonUtility.FromJson<SaveData>(original));
            Assert.AreEqual(StagePhase.Running,w.StagePhase);
            var a=w.Crew.Workers[0];
            Assert.AreEqual(Cells,a.Backpack.TotalCells);
            Assert.AreEqual(14,a.Motor.X,.15);
            Assert.AreEqual(-30,a.Motor.Y,.15);
            Assert.IsTrue(w.Terrain.IsSolid(1000,-2960));
            var before=w.Wallet.BalanceCents;
            var upkeep=w.Wallet.SpentBy[(int)SpendKind.Upkeep];
            var earned=w.Wallet.LifetimeEarnedCents;
            if(cut)
            {
                var hit=MiningShape.Make(MiningShapeType.Square,80,1,1000,-2960,1,0);
                var result=new StrikeResult(w.Defs.Materials.Count);
                w.Mining.Strike(hit,w.Player.Gate,w.Player.Backpack,result,true,true);
                Assert.Positive(result.Removed);
                Assert.AreEqual(1,w.PassageOpenings);
            }
            Assert.AreEqual(before,w.Wallet.BalanceCents);
            var due=w.UnsoldCents;
            int receipts=0;
            bool upper=false,lower=false;
            double meters=0,soldAt=0;
            w.Sold+=(who,receipt,post)=>{
                if(who!=a)return;
                Assert.NotNull(w.Facilities.SalePointAtFoot(a.Motor.X,a.Motor.Y));
                Assert.AreEqual(Cells,receipt.CellsSold);
                soldAt=w.Clock.SimTime;
                receipts++;
            };
            // End-of-shift settlement is immediate. Fill the test bag exactly
            // with its original 17 cells so the ordinary delivery AI must walk.
            a.Backpack.CapacityGrams=a.Backpack.MassGrams;
            Assert.IsTrue(a.Backpack.IsFull);
            double start=w.Clock.SimTime;
            const float dt=1f/60;
            for(int i=0;i<180*60 && receipts==0;i++)
            {
                double x=a.Motor.X,y=a.Motor.Y;
                w.Tick(dt);
                if(receipts>0)break;
                double dx=a.Motor.X-x,dy=a.Motor.Y-y;
                double step=Math.Sqrt(dx*dx+dy*dy);
                Assert.Less(step,.5,"Discontinuous movement before unloading");
                meters+=step;
                if(Math.Abs(a.Motor.X-10)<.2)
                {
                    upper|=a.Motor.Y>-27;
                    lower|=a.Motor.Y<-29;
                }
            }
            Assert.AreEqual(1,receipts,$"cut={cut}, stopped at {a.Motor.X}, {a.Motor.Y}");
            Assert.AreEqual(!cut,upper);
            Assert.AreEqual(cut,lower);
            Assert.AreEqual(cut?1:0,w.PassageCount);
            if(cut)Assert.AreEqual(a.Id,w.LatestPassage.WorkerId);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,120));
            Assert.AreEqual(1,receipts);
            var costs=w.Wallet.SpentBy[(int)SpendKind.Upkeep]-upkeep;
            Assert.AreEqual(due,w.Wallet.LifetimeEarnedCents-earned);
            Assert.AreEqual(before+due-costs,w.Wallet.BalanceCents);
            TestContext.WriteLine($"cut={cut} haul={meters:F2}m sale={soldAt-start:F2}s cells={Cells} upkeep={costs} due={due}");
            return (meters,soldAt-start);
        }

        [Test]
        public void SameThirtyMeterSaveMinerChoosesDirectArmAndSellsSooner()
        {
            string save=MidShift();
            var closed=Deliver(save,false);
            var opened=Deliver(save,true);
            Assert.Less(opened.meters,closed.meters);
            Assert.Less(opened.seconds,closed.seconds);
        }
    }
}
