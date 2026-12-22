using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class RelayTests
    {
        private static GameWorld Shaft(int stock=2,bool manual=true)
        {
            var w=new GameWorld(TestWorlds.Load(),611,continuousMining:true);
            w.Terrain.UseBackgroundThreads=false;
            w.NewGame();
            TestWorlds.AddEmployee(w);
            w.StageNumber=11;
            w.Rights.FloorCellY=w.StageFloorCellY;
            w.StageDeepCellX=4000;
            w.StageDeepCellY=-65500;
            w.StagePostId=w.Facilities.Add(FacilityKind.Outpost,40,-600,1,0,0).id;
            DebugWorldTools.Carve(w,39,-649.9,41,-598);
            // Building the next outpost restores the old dock's solid base.
            // Leave a side exit around it, as in a playable shaft.
            DebugWorldTools.Carve(w,39,-603,44,-598);
            DebugWorldTools.Carve(w,39,-700,41,-650.1);
            w.Wallet.Earn(w.SignCostCents);
            Assert.IsTrue(w.BuySign());
            w.StartStage();
            if (manual)
            {
                var cut=MiningShape.Make(MiningShapeType.Square,80,1,4000,-65000,1,0);
                w.Mining.Strike(cut,w.Player.Gate,w.Player.Backpack,new StrikeResult(w.Defs.Materials.Count),true,true);
                Assert.AreEqual(1,w.PassageOpenings);
                Assert.AreEqual(1,w.CaptureColony().cutSpans.Length);
            }
            else DebugWorldTools.Carve(w,39,-651,41,-649);
            var a=w.Crew.Workers[0];
            TestWorlds.PlaceAt(w,a,40,-600);
            for (int i=0;i<stock;i++)
            {
                a.Backpack.Add(w.Defs.Materials.IdOf("Soil"),1,150);
                w.SellBackpack(a,w.StageSalePoint);
            }
            Assert.AreEqual(stock,w.CaptureColony().relayStock);
            w.StageDeepCellY=w.StageFloorCellY;
            w.StageCleared=true;
            w.Tick(1f/60);
            Assert.AreEqual(700,w.StageBaseDepth);
            return w;
        }

        private static void Advance(GameWorld w,int seconds)
        {
            for(int i=0;i<seconds*60;i++)
            {
                w.Clock.AdvanceExact(1d/60);
                w.TickColony(1f/60);
            }
        }

        [Test]
        public void LoadedSledUsesLastLayersCutBeforeApplyingPowerWithoutMintingCash()
        {
            var w=Shaft();
            var wallet=w.Wallet.BalanceCents;
            var ordinary=w.ColonyHauls;
            Advance(w,10);
            Assert.IsTrue(w.RelayActive);
            Assert.Greater(w.RelayProgress,.1);
            Assert.Zero(w.RelayCrossings);
            Assert.Zero(w.ExpressDigPercent);
            Advance(w,12);
            Assert.AreEqual(1,w.RelayCrossings);
            Assert.AreEqual(650,w.RelayLastGateDepth,1);
            Assert.Zero(w.ExpressDigPercent);
            Advance(w,20);
            Assert.AreEqual(1,w.RelayLoads);
            Assert.AreEqual(50,w.ExpressDigPercent);
            Assert.GreaterOrEqual(w.RelayLastDistance,100);
            Advance(w,100);
            Assert.IsFalse(w.RelayActive);
            Assert.AreEqual(2,w.RelayCrossings);
            Assert.AreEqual(2,w.RelayLoads);
            Assert.AreEqual(75,w.ExpressDigPercent);
            Assert.AreEqual(ordinary,w.ColonyHauls);
            Assert.AreEqual(wallet,w.Wallet.BalanceCents);
            Assert.Zero(w.ExpressTrips);
            Assert.Zero(w.PassageCount);
            Assert.Zero(w.CaptureColony().relayStock);
        }

        [TestCase(0,true)]
        [TestCase(2,false)]
        public void NoFreeCableOnEmptyPostOrNaturalShaft(int stock,bool manual)
        {
            var w=Shaft(stock,manual);
            Advance(w,100);
            Assert.IsFalse(w.RelayActive);
            Assert.Zero(w.RelayLoads);
            Assert.Zero(w.ExpressDigPercent);
        }

        [Test]
        public void SignAfterDispatchBreaksTheTripAndRemovalRestartsAtSource()
        {
            var w=Shaft(1);
            Advance(w,8);
            Assert.IsTrue(w.RelayActive);
            Assert.IsTrue(w.PlaceSign(4000,-65000));
            Advance(w,42);
            Assert.Zero(w.RelayCrossings);
            Assert.Zero(w.RelayLoads);
            Assert.Zero(w.ExpressDigPercent);
            Assert.IsTrue(w.RemoveSign());
            Advance(w,13);
            Assert.Zero(w.RelayLoads);
            Advance(w,48);
            Assert.AreEqual(1,w.RelayLoads);
            Assert.AreEqual(50,w.ExpressDigPercent);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NewObstructionBeyondTheGateNeverDelivers(bool molten)
        {
            var w=Shaft();
            Advance(w,22);
            Assert.AreEqual(1,w.RelayCrossings);
            var material=molten?w.Generator.MagmaMaterial:w.Defs.Materials.IdOf("Stone");
            for(int x=3850;x<4150;x++) w.Terrain.SetCell(x,-68000,material);
            Advance(w,70);
            Assert.Zero(w.RelayLoads);
            Assert.Zero(w.ExpressDigPercent);
            Assert.AreEqual(material,w.Terrain.GetMaterial(4000,-68000));
        }

        [Test]
        public void MidTripSaveResumesOnlyTheUnfinishedSupply()
        {
            var w=Shaft();
            Advance(w,47);
            Assert.AreEqual(1,w.RelayLoads);
            double at=w.RelayProgress;
            Assert.Greater(at,0);
            var saved=JsonUtility.FromJson<ColonySave>(JsonUtility.ToJson(w.CaptureColony()));
            var copy=Shaft();
            copy.RestoreColony(saved);
            Assert.AreEqual(at,copy.RelayProgress,.00001);
            Assert.AreEqual(50,copy.ExpressDigPercent);
            Advance(copy,100);
            Assert.AreEqual(2,copy.RelayLoads);
            Assert.AreEqual(1,copy.RelayCrossings);
            Assert.AreEqual(75,copy.ExpressDigPercent);
            Assert.AreEqual(1,w.RelayLoads);
            copy.RestoreColony(copy.CaptureColony());
            Advance(copy,80);
            Assert.Zero(copy.RelayCrossings);
            Assert.AreEqual(2,copy.RelayLoads);
        }
    }
}
