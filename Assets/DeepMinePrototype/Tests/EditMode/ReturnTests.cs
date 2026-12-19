using NUnit.Framework;
using UnityEngine;
using System.Numerics;

namespace DeepMine.Tests
{
    [StageRules]
    public class ReturnTests
    {
        private static void Load(GameWorld w,Agent a,long cells)
        {
            byte id=w.Defs.Materials.IdOf("Soil");
            a.Backpack.Add(id,cells,w.Defs.Materials.Get(id).MassGrams);
        }

        private static GameWorld Copy(GameWorld w)
        {
            var copy=TestWorlds.NewWithoutCaves(611);
            var json=JsonUtility.ToJson(SaveSystem.Capture(w,new SettingsSave()));
            SaveSystem.Apply(copy,JsonUtility.FromJson<SaveData>(json));
            return copy;
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void CancelThenFinishJustOutsideThePostSellsOnce(int side)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            var p=w.Player;
            TestWorlds.PlaceAt(w,p,side*2.0,0);
            p.Motor.X=side*2.03;
            Load(w,p,700);
            Assert.IsFalse(w.PlayerAtStageSalePoint);
            var target=w.Wallet.BalanceCents+w.UnsoldCents;
            w.RequestStageEnd();
            w.CancelReturn();
            Assert.IsFalse(w.ReturningToPost);
            Assert.AreEqual(1,w.LoadedBags);
            Assert.AreEqual(target,w.Wallet.BalanceCents+w.UnsoldCents);
            w.RequestStageEnd();
            w.Tick(1f/60);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.AreEqual(target,w.Wallet.BalanceCents);
            Assert.Zero(w.LoadedBags);
        }

        [Test]
        public void FinishPaysEachExhaustedMinerExactlyOnceWithoutWalking()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            var a=DebugWorldTools.SpawnWorker(w,10,0);
            w.Crew.StageBegin(a);
            TestWorlds.PlaceAt(w,w.Player,7,0);
            Load(w,a,17); Load(w,w.Player,2100);
            w.Player.Stamina=a.Stamina=0;
            var before=w.Wallet.BalanceCents;
            var due=w.UnsoldCents;
            var playerX=w.Player.Motor.X;
            var workerX=a.Motor.X;
            int playerSales=0,workerSales=0;
            w.Sold+=(who,receipt,post)=>{
                Assert.IsNull(w.Facilities.SalePointAtFoot(who.Motor.X,who.Motor.Y));
                if(who==w.Player)
                {
                    Assert.AreEqual(2100,receipt.CellsSold);
                    playerSales++;
                }
                else
                {
                    Assert.AreSame(a,who);
                    Assert.AreEqual(17,receipt.CellsSold);
                    workerSales++;
                }
            };
            long mined=w.Terrain.TotalCellsRemoved;
            w.RequestStageEnd(); w.RequestStageEnd();
            Assert.IsTrue(w.ReturningToPost);
            Assert.AreEqual(before,w.Wallet.BalanceCents);
            Assert.AreEqual(2,w.LoadedBags);
            w.Tick(1f/60);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.AreEqual(StageEnd.Returned,w.LastStageEnd);
            Assert.AreEqual(playerX,w.Player.Motor.X,.001);
            Assert.AreEqual(workerX,a.Motor.X,.001);
            w.RequestStageEnd();
            TestWorlds.Run(w,.3f);
            Assert.Zero(w.LoadedBags);
            Assert.IsFalse(w.ReturningToPost);
            Assert.AreEqual(1,playerSales);
            Assert.AreEqual(1,workerSales);
            Assert.AreEqual(mined,w.Terrain.TotalCellsRemoved);
            Assert.AreEqual(before+due,w.Wallet.BalanceCents);
            Assert.AreEqual(due,w.StageEarnedCents);
            Assert.AreEqual(w.Wallet.BalanceCents,Copy(w).Wallet.BalanceCents);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ResumeSaleOrLoadedShiftDoesNotRestartOrPayTwice(bool returning)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("player.dynamite",1);
            TestWorlds.Run(w,4);
            var a=DebugWorldTools.SpawnWorker(w,11,0);
            w.Crew.StageBegin(a);
            TestWorlds.PlaceAt(w,w.Player,8,0);
            Load(w,a,20); Load(w,w.Player,18);
            w.Player.Stamina=1f;
            // Save between the finish request and its first settlement tick.
            if (returning) w.RequestStageEnd();
            var due=w.UnsoldCents;
            var before=w.Wallet.BalanceCents;
            var loaded=Copy(Copy(w));
            Assert.AreEqual(due,loaded.UnsoldCents);
            Assert.AreEqual(2,loaded.LoadedBags);
            Assert.AreEqual(w.Player.Stamina,loaded.Player.Stamina,.001);
            Assert.AreEqual(before,loaded.Wallet.BalanceCents);
            Assert.AreEqual(w.AutoMiningTimeLeft,loaded.AutoMiningTimeLeft,.001);
            Assert.AreEqual(returning,loaded.ReturningToPost);
            Assert.AreEqual(StagePhase.Running,loaded.StagePhase);
            if (!returning) loaded.RequestStageEnd();
            loaded.Tick(1f/60);
            Assert.AreEqual(StagePhase.Hub,loaded.StagePhase);
            Assert.AreEqual(before+due,loaded.Wallet.BalanceCents);
            var post=Copy(loaded);
            Assert.Zero(post.LoadedBags);
            Assert.AreEqual(before+due,post.Wallet.BalanceCents);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FullOrExhaustedBagSettlesInTheFieldEvenWithoutANewSwing(bool exhausted)
        {
            var w=TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(w,11,-2.5,13,-1);
            var p=w.Player;
            TestWorlds.PlaceAt(w,p,12,-2.5);
            Assert.IsFalse(w.PlayerAtStageSalePoint);
            long grams=w.Defs.Materials.Get(w.Defs.Materials.IdOf("Soil")).MassGrams;
            Load(w,p,exhausted ? 3 : p.Backpack.CapacityGrams/grams+1);
            Assert.AreEqual(!exhausted,p.Backpack.IsFull);
            if(exhausted) p.Stamina=0;
            var before=w.Wallet.BalanceCents;
            var due=w.UnsoldCents;
            int sales=0;
            w.Sold+=(who,r,post)=>{
                Assert.AreSame(p,who);
                Assert.IsNull(post);
                Assert.AreEqual(due,r.TotalCents);
                sales++;
            };
            w.Tick(1f/60);
            Assert.AreEqual(1,sales);
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.AreEqual(before+due,w.Wallet.BalanceCents);
            Assert.IsFalse(w.ReturningToPost);
            Assert.AreEqual(0,p.PendingCount);
            Assert.IsFalse(p.ReadyToStrike(w));
            TestWorlds.Run(w,w.UnloadSeconds+.05f);
            Assert.AreEqual(!exhausted,p.ReadyToStrike(w));
            if(exhausted) Assert.Zero(p.Stamina);
            p.IssueSell(w,null);
            w.RequestStageEnd();
            w.Tick(1f/60);
            Assert.AreEqual(StagePhase.Hub,w.StagePhase);
            Assert.AreEqual(1,sales);
            Assert.AreEqual(before+due,w.Wallet.BalanceCents);
        }

        [Test]
        public void ManualPartialSaleKeepsTheMovementOrderAndOnlyDelaysTheNextStrike()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            var p=w.Player;
            TestWorlds.PlaceAt(w,p,7,0);
            Load(w,p,3);
            Assert.IsFalse(p.Backpack.IsFull);
            var before=w.Wallet.BalanceCents;
            var due=w.UnsoldCents;
            int sales=0;
            w.Sold+=(who,r,post)=>sales++;
            TestWorlds.Run(w,.2f);
            Assert.Zero(sales,"An ordinary partial bag stays loaded away from the post");
            double start=p.Motor.X;
            p.IssueMove(w,10,0);
            p.IssueSell(w,null);
            Assert.AreEqual(1,p.PendingCount);
            Assert.AreEqual(PlayerCommandType.Move,p.Queue[0].Type);
            Assert.AreEqual(1,sales);
            Assert.AreEqual(before+due,w.Wallet.BalanceCents);
            Assert.IsTrue(p.Backpack.IsEmpty);
            double ready=w.Clock.SimTime+w.UnloadSeconds;
            Assert.AreEqual(ready,p.StrikeLockUntil,.0001);
            TestWorlds.Run(w,w.UnloadSeconds*.5f);
            p.IssueSell(w,w.Facilities.HQ);
            Assert.AreEqual(ready,p.StrikeLockUntil,.0001,"An empty sale must not extend the lock");
            Assert.IsFalse(p.ReadyToStrike(w));
            Assert.Greater(p.Motor.X,start,"Unloading must not freeze movement");
            TestWorlds.Run(w,w.UnloadSeconds*.5f+.05f);
            Assert.IsTrue(p.ReadyToStrike(w));
            Assert.AreEqual(1,sales);
            Assert.AreEqual(before+due,w.Wallet.BalanceCents);
        }

        [Test]
        public void ReturnNeverRenewsAutoMiningAndInFlightReceiptIsRetained()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.Upgrades.SetLevel("player.dynamite",1);
            TestWorlds.Run(w,18.3f);
            Assert.AreEqual(1,w.Dynamites.Count);
            var copy=Copy(w);
            Assert.AreEqual(1,copy.Dynamites.Count);
            Assert.AreEqual(w.AutoMiningTimeLeft,copy.AutoMiningTimeLeft,.001);
            var balance=copy.Wallet.BalanceCents;
            BigInteger auto=0;
            copy.AutoMiningPaid+=(x,y,r)=>auto+=r.TotalCents;
            copy.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(copy,()=>copy.StagePhase==StagePhase.Hub,5));
            Assert.IsTrue(auto>0);
            Assert.AreEqual(auto+balance,copy.Wallet.BalanceCents);
            Assert.AreEqual(1,copy.DynamiteBlasts);
            Assert.AreEqual(0,Copy(copy).Dynamites.Count);
        }
    }
}
