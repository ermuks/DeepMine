using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class ExpressRouteTests
    {
        private static GameWorld Create()
        {
            var w = new GameWorld(TestWorlds.Load(), 611, continuousMining:true);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            TestWorlds.AddEmployee(w);
            w.StartStage();
            DebugWorldTools.Carve(w, 4, -2.5, 5.9, -1.7);
            DebugWorldTools.Carve(w, 6.1, -2.5, 9, -1.7);
            var cut = MiningShape.Make(MiningShapeType.Square,80,1,600,-210,1,0);
            w.Mining.Strike(cut, w.Player.Gate, w.Player.Backpack, new StrikeResult(w.Defs.Materials.Count), true, true);
            Assert.AreEqual(1,w.PassageOpenings);
            return w;
        }

        private static void Move(GameWorld w, WorkerAgent a, double x)
        {
            var m = a.Motor;
            var steps = new List<PathStep>();
            w.Nav.NodeOfFoot(x,-2.5,out int end,out int y);
            int dx = end > m.Nx ? 1 : -1;
            for (int i=m.Nx; i!=end;)
            {
                i+=dx;
                Assert.IsTrue(w.Nav.IsValidNode(i,y));
                steps.Add(new PathStep { Nx=i, Ny=y, Kind=StepKind.Walk });
            }
            m.SetPath(w,a,steps);
            for (int i=0;i<600 && m.Mode==MotorMode.Moving;++i)
            {
                m.Update(w,a,1f/60);
                w.TickColony(1f/60);
            }
            Assert.AreEqual(end,m.Nx);
        }

        private static WorkerAgent Loaded(GameWorld w)
        {
            var worker=w.Crew.Workers[0];
            TestWorlds.PlaceAt(w,worker,5,-2.5);
            worker.Backpack.Add(w.Defs.Materials.IdOf("Soil"),1,150);
            w.TickColony(1f/60);
            return worker;
        }

        [Test]
        public void OneRewardPerOpeningAndOneActivationPerLoadWithRealDistance()
        {
            var w=Create();
            var a=Loaded(w);
            var cash=w.Wallet.BalanceCents;
            var epoch=a.Motor.PlacementSerial;
            Move(w,a,8);
            Assert.IsTrue(w.IsExpress(a));
            Assert.AreEqual(1,w.ExpressTrips);
            Assert.AreEqual(1,w.PassageCount);
            Assert.Greater(w.ExpressMeters,1);
            Assert.Less(w.ExpressMeters,3);
            Assert.Greater(w.ExpressSecondsSaved,.1);
            Assert.Greater(w.ExpressTravelSeconds,0);
            Move(w,a,5);
            Assert.AreEqual(1,w.ExpressTrips);
            Assert.AreEqual(cash,w.Wallet.BalanceCents);
            Assert.AreEqual(1,a.Backpack.TotalCells);
            Assert.AreEqual(epoch,a.Motor.PlacementSerial);
            a.Backpack.Clear();
            w.TickColony(1f/60);
            var before=w.ExpressMeters;
            Move(w,a,8);
            Assert.IsFalse(w.IsExpress(a));
            Assert.AreEqual(before,w.ExpressMeters);
            a.Backpack.Add(w.Defs.Materials.IdOf("Soil"),1,150);
            w.TickColony(1f/60);
            Move(w,a,5);
            Assert.AreEqual(2,w.ExpressTrips);
            Assert.AreEqual(1,w.PassageCount);
            Assert.AreEqual(1,w.Crosscuts);
        }

        [Test]
        public void SaveRetainsUsedGateWithoutRepayingItOrCountingPlacement()
        {
            var w=Create();
            var a=Loaded(w);
            TestWorlds.PlaceAt(w,a,8,-2.5);
            w.TickColony(1f/60);
            Assert.Zero(w.ExpressTrips);
            Move(w,a,5);
            var saved=JsonUtility.FromJson<ColonySave>(JsonUtility.ToJson(w.CaptureColony()));
            Assert.AreEqual(1,saved.expressGates.Length);
            var other=Create();
            other.RestoreColony(saved);
            var b=Loaded(other);
            Move(other,b,8);
            Assert.AreEqual(2,other.ExpressTrips);
            Assert.Greater(other.ExpressMeters,w.ExpressMeters);
            Assert.AreEqual(1,other.PassageCount);
            Assert.Zero(other.Crosscuts);
        }
    }
}
