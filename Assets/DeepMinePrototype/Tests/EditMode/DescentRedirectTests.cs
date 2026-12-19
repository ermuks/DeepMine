using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class DescentRedirectTests
    {
        private const double X = 40.0, Ceiling = -1.0, Floor = -9.0;
        private const float Dt = 1f / 60;

        [Test]
        public void LowCeilingAllowsLeavingTheHeatMarginWithoutReenteringIt()
        {
            var w = TestWorlds.NewWithoutCaves(2165);
            w.RestoreStage(8, false, 840, -32900, 0);
            w.StartStage();
            // A stage uses the navigation box (0.8 m), not the sprite's
            // 1.2 m height. Leave no room to climb over the margin.
            DebugWorldTools.Carve(w, 37, -326, 41, -326 + w.Nav.H * WorldConstants.NavCellMeters + .01);
            w.Terrain.ReplaceCell(4000, -32608, w.Generator.MagmaMaterial);
            w.Terrain.RemoveCell(4000, -32607);
            var p = w.Player;
            TestWorlds.PlaceAt(w, p, X, -326);
            Assert.AreEqual(-326, p.Motor.Y, .01);
            Assert.IsFalse(w.Nav.IsValidNode(p.Motor.Nx, p.Motor.Ny + 1));
            Assert.Greater(w.Magma.ActiveCount, 0);
            Assert.IsFalse(w.Magma.Reaches(X, -326));
            p.IssueMove(w, 38, -326);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0, 4));
            Assert.AreEqual(38, p.Motor.X, .11);
            Assert.Greater(w.Magma.ActiveCount, 0);
            p.IssueMove(w, X, -326);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0, 4));
            Assert.Less(p.Motor.X, 39.9);
            Assert.IsFalse(p.StageOut);
        }

        [Test]
        public void TraverseOverExposedMeltHoldsHeightUntilADownwardOrder()
        {
            var w = TestWorlds.NewWithoutCaves(2165);
            w.RestoreStage(8, false, 840, -32900, 0);
            w.StartStage();
            DebugWorldTools.Carve(w, 38, -331, 45, -322);
            w.Terrain.SetCell(4200, -32800, w.Generator.MagmaMaterial);
            Assert.Greater(w.Magma.ActiveCount, 0);
            var p = w.Player;
            TestWorlds.PlaceAt(w, p, X, -326);
            p.IssueMove(w, X + 2, -326);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0, 6));
            TestWorlds.Run(w, .35f);
            Assert.AreEqual(X + 2, p.Motor.X, .11);
            Assert.AreEqual(-326, p.Motor.Y, .11);
            Assert.IsFalse(p.Motor.SinkPending(w.Nav));
            p.IssueMove(w, X + 2, -330);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.Y < -327, 5));
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void LateralOrderClimbsOutOfALipAndHoldsWhenTheFloorGoes(int direction)
        {
            var w = TestWorlds.NewWithoutCaves(2165);
            w.RestoreStage(8, false, 840, -32900, 0);
            w.StartStage();
            DebugWorldTools.Carve(w, 36, -325.5, 44, -322);
            DebugWorldTools.Carve(w, 39.5, -326, 40.5, -325);
            w.Terrain.ReplaceCell(4000, -32601, w.Generator.MagmaShellMaterial);
            var p = w.Player;
            TestWorlds.PlaceAt(w, p, X, -326);
            double target = X + 2 * direction;
            p.IssueMove(w, target, -326);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0, 6));
            Assert.AreEqual(target, p.Motor.X, .11);
            Assert.GreaterOrEqual(p.Motor.Y, -325.51);
            DebugWorldTools.Carve(w, target - 1, -330, target + 1, -324);
            TestWorlds.Run(w, .5f);
            Assert.GreaterOrEqual(p.Motor.Y, -325.51);
            p.IssueMove(w, target, -329);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.Y < -327, 5));
        }

        private static GameWorld Chamber(double x = X)
        {
            var w = TestWorlds.NewWithoutCaves(20261127);
            w.RestoreStage(2, false, 540, -300, 0);
            w.StartStage();
            DebugWorldTools.Carve(w, X - 3, Floor, X + 3, Ceiling);
            TestWorlds.PlaceAt(w, w.Player, x, -4);
            Assert.IsTrue(w.Player.Motor.Sinks && !w.Nav.HasGround(w.Player.Motor.Nx, w.Player.Motor.Ny));
            return w;
        }

        [Test]
        public void CancellingADiagonalWalkDoesNotLeaveAPermanentPendingDescent()
        {
            var w=Chamber();
            var a=w.Player;
            var m=a.Motor;
            m.SetPath(w,a,new List<PathStep>{new PathStep {Nx=m.Nx+1,Ny=m.Ny-1,Kind=StepKind.Walk}});
            m.UpdateDirect(w,a,.001f);
            m.StopOnSegment(w,a,false);
            m.UpdateDirect(w,a,Dt);
            Assert.AreEqual(MotorMode.Idle,m.Mode);
            Assert.IsTrue(m.Settled);
            Assert.IsFalse(m.SinkPending(w.Nav));
        }

        private static void CheckOverheadClick(GameWorld w, double x)
        {
            var p = w.Player;
            var m = p.Motor;
            int placed = m.PlacementSerial;
            double startY = m.Y;
            var cmd = p.ClickMine(w, x, Ceiling + .005);
            Assert.NotNull(cmd);
            Assert.AreEqual(startY, m.Y, 1e-8, "No position snap on click");
            w.Tick(Dt);
            Assert.GreaterOrEqual(m.Y, startY - 1e-6, "Still descending despite an available grip");
            Assert.LessOrEqual(m.Y - startY, p.EffectiveWalk * Dt + 1e-6, "Instant relocation");
            double low = m.Y;
            Assert.IsTrue(TestWorlds.RunUntil(w, () =>
            {
                low = Math.Min(low, m.Y);
                return p.IsSwinging || cmd.FailKey != null;
            }, 5));
            Assert.IsNull(cmd.FailKey);
            Assert.GreaterOrEqual(low, startY - WorldConstants.NavCellMeters, "Detour to the bottom");
            Assert.AreEqual(placed, m.PlacementSerial);
            Assert.IsTrue(m.Settled && m.OnSupportedNode(w));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.LifetimeStrikes > 0, 2));
            Assert.IsFalse(w.Terrain.IsSolid(DMath.CellOfMeters(x), DMath.CellOfMeters(Ceiling + .005)));
            Assert.AreEqual(1, p.LifetimeStrikes);
        }

        [Test]
        public void ChangingToTheSideWallDoesNotDropToTheBottomFirst()
        {
            var w = Chamber();
            var p = w.Player;
            var first = p.ClickMine(w, X+.005, Ceiling+.005,10);
            Assert.NotNull(first);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.IsSwinging,3));
            Assert.IsFalse(p.ImpactDone);
            double height = p.Motor.Y;
            var next = p.ClickMine(w, X+3.005, height+.005,10);
            Assert.NotNull(next);
            double minimumY=height;
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>
            {
                minimumY=Math.Min(minimumY,p.Motor.Y);
                return p.IsSwinging && p.Current==next;
            },3));
            Assert.Greater(minimumY,height-1);
            Assert.IsTrue(w.Terrain.IsSolid(DMath.CellOfMeters(X+.005), DMath.CellOfMeters(Ceiling+.005)));
            Assert.Zero(p.LifetimeStrikes);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.LifetimeStrikes>0,2));
            Assert.IsNull(p.LastFailKey);
        }

        [Test]
        public void RepeatingTravelDoesNotRebuildTheCurrentApproach()
        {
            var w=Chamber();
            var p=w.Player;
            var order=p.ClickMine(w,X+.005,Ceiling+.005,10);
            Assert.NotNull(order);
            for(int i=0;i<32;i++)
            {
                w.Tick(Dt);
                Assert.AreSame(order,p.ClickMine(w,X+.005,Ceiling+.005,10));
                Assert.Zero(p.Queue.Count);
            }
            Assert.Greater(p.Motor.Y,-3.2);
        }

        [Test]
        public void RapidNeighboringClicksKeepClimbingAndStrikeTheCeiling()
        {
            var w=Chamber();
            var p=w.Player;
            int clicks=0;
            for (int frame=0;frame<300 && p.LifetimeStrikes==0;frame++)
            {
                if (frame%4==0)
                {
                    double x=X+.005+((clicks++ & 1)==0 ? .02 : -.02);
                    Assert.NotNull(p.ClickMine(w,x,Ceiling+.005,10));
                    Assert.LessOrEqual(p.PendingCount,2);
                }
                w.Tick(Dt);
            }
            TestContext.WriteLine($"Clicks={clicks}, height={p.Motor.Y}, swings={p.SwingsExecuted}, strikes={p.LifetimeStrikes}");
            Assert.AreEqual(1,p.LifetimeStrikes);
            Assert.IsNull(p.LastFailKey);
        }

        [Test]
        public void OverheadStrikeLeavesABriefGripThenOrdinarySinkingResumes()
        {
            var w=Chamber();
            var p=w.Player;
            Assert.NotNull(p.ClickMine(w,X+.005,Ceiling+.005,10));
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.LifetimeStrikes>0 && !p.IsSwinging,5));
            double at=p.Motor.Y;
            TestWorlds.Run(w,1,Dt);
            Assert.AreEqual(at,p.Motor.Y,.001);
            Assert.Zero(p.PendingCount);
            TestWorlds.Run(w,1,Dt);
            Assert.Less(p.Motor.Y,at-.2);
        }

        [Test]
        public void CancellingRecoveryPreservesPaymentAndStrikeCooldown()
        {
            var w=Chamber();
            var p=w.Player;
            Assert.NotNull(p.ClickMine(w,X+.005,Ceiling+.005,10));
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.LifetimeStrikes>0,5));
            Assert.IsTrue(p.IsSwinging && p.ImpactDone);
            double stamina=p.Stamina;
            Assert.NotNull(p.ClickMine(w,X+3.005,p.Motor.Y+.005,10));
            Assert.IsFalse(p.IsSwinging);
            Assert.Greater(p.StrikeLockUntil,w.Clock.SimTime);
            Assert.AreEqual(stamina,p.Stamina);
            Assert.AreEqual(1,p.LifetimeStrikes);
            Assert.IsFalse(p.ReadyToStrike(w));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AFullBagPaysOnSiteAndOnlyStaminaCanEndTheRepeat(bool lastStamina)
        {
            var w=Chamber();
            var p=w.Player;
            p.Backpack.CapacityGrams=1;
            var balance=w.Wallet.BalanceCents;
            var quoted=System.Numerics.BigInteger.Zero;
            int sales=0;
            long sold=0;
            w.Struck+=(a,shape,hit)=>
            {
                if(a!=p) return;
                Assert.Greater(p.Backpack.MassGrams,p.Backpack.CapacityGrams);
                quoted+=w.Sales.Quote(p.Backpack,w.SellMultiplierPermille);
            };
            w.Sold+=(a,receipt,facility)=>
            {
                if(a!=p) return;
                Assert.IsNull(facility,"No trip back to the post");
                sales++;
                sold+=receipt.CellsSold;
            };
            Assert.NotNull(p.ClickMine(w,X+.005,Ceiling+.005,10));
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.IsSwinging,5));
            if(lastStamina) p.Stamina=.01f;
            var repeat=p.ClickMine(w,X+.005,Ceiling+.005,10);
            Assert.NotNull(repeat);
            Assert.AreEqual(1,p.Queue.Count);
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.LifetimeStrikes>0,2));
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.AreEqual(1,sales);
            Assert.IsTrue(quoted>0);
            Assert.AreEqual(balance+quoted,w.Wallet.BalanceCents);
            Assert.AreEqual(!lastStamina,p.Queue.Contains(repeat));
            double ready=p.StrikeLockUntil;
            Assert.Greater(ready,w.Clock.SimTime);
            Assert.IsFalse(p.ReadyToStrike(w));
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.Clock.SimTime>=ready,3));
            Assert.AreEqual(1,p.LifetimeStrikes,"A repeat must respect unloading time");
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>p.PendingCount==0 && !p.IsSwinging,5));
            Assert.AreEqual(lastStamina ? 1 : 2,p.LifetimeStrikes);
            Assert.AreEqual(p.LifetimeStrikes,sales);
            Assert.AreEqual(p.LifetimeCellsMined,sold);
            Assert.AreEqual(balance+quoted,w.Wallet.BalanceCents);
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.IsNull(p.LastFailKey);
        }

        [TestCase(40.0)]
        [TestCase(40.1)]
        public void MidStepCeilingClickRetracesAndMinesFromTheWall(double x)
        {
            var w = Chamber(x);
            w.Tick(Dt);
            Assert.IsTrue(w.Player.Motor.HasSegment);
            CheckOverheadClick(w, x + .005);
        }

        [Test]
        public void CancelledRouteDropCanCatchTheWallBeforeTheFloor()
        {
            var w = Chamber();
            var p = w.Player;
            var m = p.Motor;
            m.SetPath(w, p, new List<PathStep> {
                new PathStep { Kind = StepKind.Fall, Nx = m.Nx, Ny = NavGrid.NavOfMeters(Floor) }
            });
            TestWorlds.Run(w, .3f);
            Assert.IsTrue(m.HasPath && m.Mode == MotorMode.Falling && m.FallVy > 0);
            CheckOverheadClick(w, X + .305);
        }

        [Test]
        public void UpwardMoveUsesClickedWallAndReleasingItRestoresIdleDescent()
        {
            var w = Chamber();
            var p = w.Player;
            w.Tick(Dt);
            p.IssueMove(w, X, -2.8);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0, 3));
            Assert.IsNull(p.LastFailKey);
            Assert.AreEqual(-2.8, p.Motor.Y, .11);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.Y <= Floor + .001, 4));
        }

        [Test]
        public void CancellingTheClimbReleasesTheGrip()
        {
            var w = Chamber();
            var p = w.Player;
            Assert.NotNull(p.ClickMine(w, X + .005, Ceiling + .005));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.Y > -3.8, 1));
            p.CancelAll(w);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.Y <= Floor + .001, 4));
            Assert.Zero(p.LifetimeStrikes);
        }

        [Test]
        public void NoSupportMeansNoAirborneGrip()
        {
            var w = Chamber();
            var p = w.Player;
            var m = p.Motor;
            w.Nav.OpenIsFrame = false;
            w.Nav.Clear();
            Assert.IsFalse(m.OnSupportedNode(w));
            w.Tick(Dt);
            Assert.AreEqual(MotorMode.Falling, m.Mode);
            double before = m.Y;
            p.IssueMove(w, X, -2.8);
            TestWorlds.Run(w, .2f);
            Assert.AreEqual(MotorMode.Falling, m.Mode);
            Assert.Less(m.Y, before - .1);
            Assert.Zero(p.LifetimeStrikes);
        }
    }
}
