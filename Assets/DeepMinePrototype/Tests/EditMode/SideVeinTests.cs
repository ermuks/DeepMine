using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class SideVeinTests
    {
        public static DigFind FindTip(GameWorld w, int sign, int remaining)
        {
            w.TickExploration(1);
            foreach (var f in w.LocalFinds)
                if (f.Side.Sign == sign && f.Side.Remaining == remaining) return f;
            Assert.Fail($"No side {sign} with {remaining} bites at {w.Player.Motor.X:F2},{w.Player.Motor.Y:F2}");
            return default;
        }

        public static void MineAt(GameWorld w, double x, double y)
        {
            var p=w.Player;
            Assert.IsTrue(StageDigAim.Resolve(w,p,x,y,out var tx,out var ty,out var reason,out _,out _),
                $"Aim at {x:F3},{y:F3} failed: {reason}");
            Assert.NotNull(p.EnqueueAimedMine(tx,ty,x,y));
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.PendingCount==0 && !p.IsSwinging,12));
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void OrdinaryClicksOpenOnlyTheChosenSideUntilThePocket(int sign)
        {
            var w=TestWorlds.NewWithoutCaves(20261127);
            var p=w.Player;
            var other=FindTip(w,-sign,3);
            var first=FindTip(w,sign,3);
            var wallet=w.Wallet.BalanceCents;
            int before=0;
            for (int i=3;i>=1;i--)
            {
                Assert.IsTrue(p.CanStartMining);
                var f=FindTip(w,sign,i);
                Assert.AreEqual(first.Side.Wet,f.Side.Wet);
                if (i<3) Assert.Greater((f.X-first.X)*sign,0);
                MineAt(w,(f.X+.5)*.01,(f.Y+.5)*.01);
                Assert.AreEqual(4-i,sign<0 ? w.LeftVeinFinds : w.RightVeinFinds,
                    $"Tip {f.X},{f.Y} at {p.Motor.X:F2},{p.Motor.Y:F2}, {w.LastFind.X},{w.LastFind.Y} {p.LastFailKey}");
                Assert.IsFalse(w.Terrain.IsSolid(f.X,f.Y));
                if (f.Side.FromY < 0)
                    Assert.IsFalse(w.Terrain.IsSolid((f.X+f.Side.FromX)/2,(f.Y+f.Side.FromY)/2),
                        "Following a visible streak must also break the short lip left by the prior chip");
                Assert.IsTrue(w.Terrain.IsSolid(other.X,other.Y));
                Assert.Zero(sign<0 ? w.RightVeinFinds : w.LeftVeinFinds);
                Assert.Greater(w.SideVeinCells,before);
                Assert.Greater(w.Wallet.BalanceCents,wallet);
                wallet=w.Wallet.BalanceCents;
                Assert.IsTrue(p.Backpack.IsEmpty);
                before=w.SideVeinCells;
            }
            Assert.AreEqual(first.Side.Wet?1:0,w.Exploration.Springs);
            Assert.IsFalse(w.DevToolsUsed);
        }

        [Test]
        public void WaitingOrAimingStraightDownDoesNotOpenEitherSide()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            var left=FindTip(w,-1,3);
            var right=FindTip(w,1,3);
            TestWorlds.Run(w,10);
            Assert.Zero(w.Terrain.TotalCellsRemoved);
            MineAt(w,5.4,-.05);
            Assert.Greater(w.StageDeepMeters,0);
            Assert.IsTrue(w.Terrain.IsSolid(left.X,left.Y));
            Assert.IsTrue(w.Terrain.IsSolid(right.X,right.Y));
            Assert.Zero(w.LeftVeinFinds+w.RightVeinFinds);
        }

        [Test]
        public void SideProgressSurvivesSavingAndWorkerHitsCannotClaimIt()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            var f=FindTip(w,-1,3);
            MineAt(w,(f.X+.5)*.01,(f.Y+.5)*.01);
            var next=FindTip(w,-1,2);
            var saved=JsonUtility.ToJson(SaveSystem.Capture(w,null));
            var fresh=TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(fresh,JsonUtility.FromJson<SaveData>(saved));
            Assert.AreEqual(1,fresh.LeftVeinFinds);
            Assert.AreEqual(w.SideVeinCells,fresh.SideVeinCells);
            Assert.IsFalse(fresh.Terrain.IsSolid(f.X,f.Y));
            Assert.IsTrue(fresh.Terrain.IsSolid(next.X,next.Y));
            var worker=DebugWorldTools.SpawnWorker(w,4.5,0);
            w.Crew.StageBegin(worker);
            var cut=MiningShape.Make(MiningShapeType.Blob,15,1,next.X,next.Y,-1,0);
            var hit=w.Mining.Strike(cut,worker.Gate,worker.Backpack,new StrikeResult(w.Defs.Materials.Count),true,false);
            w.OnStrikeCompleted(worker,cut,hit);
            Assert.Positive(hit.Removed);
            Assert.AreEqual(1,w.LeftVeinFinds);
            w.TickExploration(1);
            foreach (var marker in w.LocalFinds) Assert.AreNotEqual(-1,marker.Side.Sign);
        }
    }
}
