using NUnit.Framework;

namespace DeepMine.Tests
{
    public class NavigationTests
    {
        [Test, StageRules]
        public void CrewCanClimbDownToASidePassageAboveABlockedDrop()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            w.Excavate(1000, -31000, 1079, -30000);
            w.Excavate(1000, -30600, 1459, -30401);
            var worker = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            PathQuery Route(Agent miner, double x, double y)
            {
                var q = w.NewQuery(miner, 0);
                q.Mode = GoalMode.Node;
                w.Nav.NodeOfFoot(10.4, -302, out q.StartNx, out q.StartNy);
                w.Nav.NodeOfFoot(x, y, out q.GoalNx, out q.GoalNy);
                w.Paths.RunImmediate(q);
                return q;
            }

            PathQuery clear = Route(worker, 10.4, -310);
            Assert.AreEqual(QueryStatus.Succeeded, clear.Status);
            Assert.AreEqual(StepKind.Fall, clear.Steps[0].Kind);
            for (int x = 1000; x < 1080; ++x)
                w.Terrain.ReplaceCell(x, -31001, w.Generator.MagmaMaterial);
            Assert.Greater(w.Magma.ActiveCount, 0);
            Assert.AreEqual(QueryStatus.Failed, Route(worker, 10.4, -310).Status);
            PathQuery detour = Route(worker, 14, -306);
            Assert.AreEqual(QueryStatus.Succeeded, detour.Status, detour.FailReason);
            WorldPoint last = w.Nav.FootOf(detour.StartNx, detour.StartNy);
            bool descended = false;
            foreach (var step in detour.Steps)
            {
                var next = w.Nav.FootOf(step.Nx, step.Ny);
                Assert.IsFalse(detour.Barrier.BlocksStep(last.x, last.y, next.x, next.y, step.Kind));
                Assert.Greater(next.y, -309);
                if (next.y < last.y && step.Kind == StepKind.Climb) descended = true;
                last = next;
            }
            Assert.IsTrue(descended);
            PathQuery direct = Route(w.Player, 10.4, -310);
            Assert.AreEqual(QueryStatus.Succeeded, direct.Status);
            Assert.AreEqual(StepKind.Fall, direct.Steps[0].Kind);
        }

        [Test]
        public void CrewBarrierChecksLongCrossingsAndTheActualPathOfAFall()
        {
            CrewBarrier sign = new CrewBarrier(0, 0, 1.25);
            Assert.IsFalse(default(CrewBarrier).Contains(0, 0));
            Assert.IsTrue(sign.Contains(1.25, 0));
            Assert.IsTrue(sign.Blocks(-2, 0, 2, 0));
            Assert.IsFalse(sign.Blocks(-2, 1.3, 2, 1.3));
            Assert.IsFalse(sign.Blocks(0, 0, 2, 0));
            Assert.IsTrue(sign.Blocks(2, 0, 0, 0));
            Assert.IsTrue(sign.BlocksStep(-4, 3, 0, -3, StepKind.Fall));
            Assert.IsFalse(sign.BlocksStep(-3, 3, 3, -3, StepKind.Fall));
        }

        [Test]
        public void CrewDetoursAroundSignWithoutChangingTheCachedPlayerRoute()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(644);
            DebugWorldTools.Carve(w, 6, -8, 18, -1);
            CrewBarrier sign = new CrewBarrier(12, -8, 1.25);
            PathQuery Route(CrewBarrier barrier)
            {
                PathQuery q = w.NewQuery(w.Player, 0);
                q.Mode = GoalMode.Node;
                q.Barrier = barrier;
                w.Nav.NodeOfFoot(8, -8, out q.StartNx, out q.StartNy);
                w.Nav.NodeOfFoot(16, -8, out q.GoalNx, out q.GoalNy);
                w.Paths.RunImmediate(q);
                Assert.AreEqual(QueryStatus.Succeeded, q.Status, q.FailReason);
                return q;
            }

            PathQuery direct = Route(default);
            PathQuery detour = Route(sign);
            Assert.IsFalse(detour.FromCache);
            Assert.Greater(detour.CostSeconds, direct.CostSeconds);
            WorldPoint previous = w.Nav.FootOf(detour.StartNx, detour.StartNy);
            foreach (PathStep step in detour.Steps)
            {
                WorldPoint next = w.Nav.FootOf(step.Nx, step.Ny);
                Assert.IsFalse(sign.BlocksStep(previous.x, previous.y, next.x, next.y, step.Kind), step.ToString());
                previous = next;
            }
            PathQuery player = Route(default);
            Assert.IsTrue(player.FromCache);
            Assert.AreEqual(direct.CostSeconds, player.CostSeconds);
        }

        [Test]
        public void CrewCanLeaveANewSignButCannotChooseAStationInsideIt()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(645);
            DebugWorldTools.Carve(w, 6, -8, 18, -1);
            CrewBarrier sign = new CrewBarrier(12, -8, 1.25);
            PathQuery escape = w.NewQuery(w.Player, 0);
            escape.Barrier = sign;
            w.Nav.NodeOfFoot(12, -8, out escape.StartNx, out escape.StartNy);
            escape.Mode = GoalMode.Predicate;
            escape.GoalTest = (nx, ny) => true;
            w.Paths.RunImmediate(escape);
            Assert.AreEqual(QueryStatus.Succeeded, escape.Status);
            WorldPoint end = w.Nav.FootOf(escape.EndNx, escape.EndNy);
            Assert.IsFalse(sign.Contains(end.x, end.y));
            PathQuery back = w.NewQuery(w.Player, 0);
            back.Barrier = sign;
            back.Mode = GoalMode.Node;
            back.StartNx = escape.EndNx;
            back.StartNy = escape.EndNy;
            back.GoalNx = escape.StartNx;
            back.GoalNy = escape.StartNy;
            w.Paths.RunImmediate(back);
            Assert.AreEqual(QueryStatus.Failed, back.Status);
            Assert.IsEmpty(back.Steps);
        }

        private struct WallEdges : INavEdgeSink
        {
            public System.Collections.Generic.List<NavEdge> Moves;
            public void OnEdge(ref NavEdge edge) => Moves.Add(edge);
        }

        [Test]
        public void ShaftRaysRespectProbeOrderScanLimitsAndNewFloors()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(643);
            DebugWorldTools.Carve(w, -2.56, -32.0, 5.12, 0.0);
            var edges = new WallEdges { Moves = new System.Collections.Generic.List<NavEdge>() };
            NavEdges.Ground(w.Nav, w.Engine, 8, -120, ref edges);
            Assert.AreEqual(8, edges.Moves.Count);
            int[] xs = { 7, 9, 8, 6, 10, 6, 8, 10 };
            for (int i = 0; i < xs.Length; i++)
            {
                Assert.AreEqual(xs[i], edges.Moves[i].Tx);
                Assert.AreEqual(i < 3 ? -320 : i < 5 ? -120 : -118, edges.Moves[i].Ty);
                Assert.AreEqual(i < 3 ? StepKind.Fall : StepKind.Climb, edges.Moves[i].Kind);
            }
            Assert.IsFalse(w.Nav.FindLanding(8, -120, 199, out _));
            Assert.IsTrue(w.Nav.FindLanding(8, -120, 200, out int floor));
            Assert.AreEqual(-320, floor);
            Assert.IsTrue(w.Terrain.SetCell(80, -2200, w.Defs.Materials.IdOf("Stone")));
            Assert.IsFalse(w.Nav.FindLanding(8, -120, 98, out _));
            Assert.IsTrue(w.Nav.FindLanding(8, -120, 99, out int higher));
            Assert.AreEqual(-219, higher);
        }

        [Test]
        public void WalkSpeedIsFourKmPerHour()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            Assert.AreEqual(1.1111111f, p.WalkSpeed, 1e-5f);
            int sx = p.Motor.Nx;
            int sy = p.Motor.Ny;
            PathQuery q = w.NewQuery(p, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = sx + 60;
            q.GoalNy = sy;
            w.Paths.RunImmediate(q);
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            p.Motor.SetPath(w, p, q.Steps);
            double x0 = p.Motor.X;
            for (int i = 0; i < 60; i++)
            {
                p.Motor.Update(w, p, 1f / 60f);
            }
            Assert.AreEqual(1.1111, p.Motor.X - x0, 0.003, "4 km/h = 1.111 m per real second");
        }

        [Test]
        public void NarrowShaftIsNotPassableWideOneIs()
        {
            GameWorld w = TestWorlds.New();
            DebugWorldTools.Carve(w, 5.0, -4.0, 5.35, 0.0);
            DebugWorldTools.Carve(w, 4.0, -6.0, 7.0, -4.0);
            TestWorlds.PlaceAt(w, w.Player, 3.0, 0.0);
            int gx;
            int gy;
            w.Nav.NodeOfFoot(5.5, -6.0, out gx, out gy);
            Assert.IsTrue(w.Nav.IsValidNode(gx, gy), "room floor is a valid node");
            PathQuery q = w.NewQuery(w.Player, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            q.MaxNodes = 30000;
            w.Paths.RunImmediate(q);
            Assert.AreEqual(QueryStatus.Failed, q.Status, "a 35 cm shaft is narrower than the 40 cm body");
            DebugWorldTools.Carve(w, 5.0, -4.0, 5.85, 0.0);
            PathQuery q2 = w.NewQuery(w.Player, 0);
            q2.Mode = GoalMode.Node;
            q2.GoalNx = gx;
            q2.GoalNy = gy;
            q2.MaxNodes = 30000;
            w.Paths.RunImmediate(q2);
            Assert.AreEqual(QueryStatus.Succeeded, q2.Status, "an 85 cm shaft is passable");
        }

        [Test]
        public void JarShapedCavityHasAWayOut()
        {
            GameWorld w = TestWorlds.New();
            DebugWorldTools.Carve(w, 10.0, -9.0, 16.0, -5.0);
            DebugWorldTools.Carve(w, 12.6, -5.0, 13.4, 0.0);
            TestWorlds.PlaceAt(w, w.Player, 10.5, -9.0);
            Assert.Less(w.Player.Motor.Y, -8.5);
            int gx;
            int gy;
            w.Nav.NodeOfFoot(20.0, 0.0, out gx, out gy);
            PathQuery q = w.NewQuery(w.Player, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            w.Paths.RunImmediate(q);
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            bool climbed = false;
            for (int i = 0; i < q.Steps.Count; i++)
            {
                if (q.Steps[i].Kind == StepKind.Climb)
                {
                    climbed = true;
                }
            }
            Assert.IsTrue(climbed, "the route climbs walls/ceiling");
            w.Player.Motor.SetPath(w, w.Player, q.Steps);
            bool arrived = TestWorlds.RunUntil(w, () => w.Player.Motor.Arrived, 90f);
            Assert.IsTrue(arrived, "agent actually walks/climbs out of the jar");
            Assert.AreEqual(0.0, w.Player.Motor.Y, 0.001);
        }

        [Test]
        [BareGround]
        public void AgentFallsWithoutDamageWhenFloorIsMined()
        {
            GameWorld w = TestWorlds.New();
            TestWorlds.PlaceAt(w, w.Player, 30.0, 0.0);
            float stamina = w.Player.Stamina;
            DebugWorldTools.Carve(w, 29.4, -2.0, 30.6, 0.0);
            TestWorlds.Run(w, 2f);
            Assert.AreEqual(MotorMode.Idle, w.Player.Motor.Mode);
            Assert.AreEqual(-2.0, w.Player.Motor.Y, 0.001);
            Assert.AreEqual(stamina, w.Player.Stamina, 0.001f, "no fall damage or stamina loss");
        }

        [Test]
        public void PathfindingRespectsClearanceEverywhereOnRoute()
        {
            GameWorld w = TestWorlds.New();
            DebugWorldTools.Carve(w, -8.0, -3.0, -2.0, -1.0);
            DebugWorldTools.Carve(w, -3.0, -1.0, -2.0, 0.0);
            TestWorlds.PlaceAt(w, w.Player, -2.5, 0.0);
            int gx;
            int gy;
            w.Nav.NodeOfFoot(-7.0, -3.0, out gx, out gy);
            PathQuery q = w.NewQuery(w.Player, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = gx;
            q.GoalNy = gy;
            w.Paths.RunImmediate(q);
            Assert.AreEqual(QueryStatus.Succeeded, q.Status);
            for (int i = 0; i < q.Steps.Count; i++)
            {
                PathStep s = q.Steps[i];
                Assert.IsTrue(w.Nav.Fits(s.Nx, s.Ny), "body overlaps terrain at step " + i);
                long x0 = (long)s.Nx * 10;
                long y0 = (long)s.Ny * 10;
                Assert.IsTrue(w.Terrain.IsRegionAllAir(x0, y0, w.Nav.W * 10, w.Nav.H * 10), "1 cm clearance violated at step " + i);
            }
        }
    }

    public class PlayerCommandTests
    {
        private static GameWorld Fresh()
        {
            GameWorld w = TestWorlds.New();
            w.Player.Backpack.CapacityGrams = 100000;
            return w;
        }

        [Test]
        public void OneRightClickIsExactlyOneSwing()
        {
            GameWorld w = Fresh();
            PlayerAgent p = w.Player;
            long tx = DMath.CellOfMeters(p.Motor.X) + 25;
            Assert.IsTrue(p.EnqueueMine(tx, -1));
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(1, p.SwingsExecuted);
            Assert.AreEqual(1, p.ImpactsExecuted);
            Assert.AreEqual(1, p.Backpack.TotalCells);
            Assert.IsFalse(w.Terrain.IsSolid(tx, -1));
            TestWorlds.Run(w, 5f);
            Assert.AreEqual(1, p.SwingsExecuted, "holding nothing / waiting never mines again");
            Assert.AreEqual(1, p.Backpack.TotalCells);
        }

        [Test]
        public void TerrainIsRemovedOnlyAtTheImpactFrame()
        {
            GameWorld w = Fresh();
            PlayerAgent p = w.Player;
            long tx = DMath.CellOfMeters(p.Motor.X) + 25;
            p.EnqueueMine(tx, -1);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.IsSwinging, 3f));
            Assert.IsTrue(w.Terrain.IsSolid(tx, -1), "swing started but impact not reached yet");
            float impactAt = p.SwingDuration * w.Defs.Balance.swingImpactFraction;
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.ImpactDone, 2f));
            Assert.GreaterOrEqual(p.SwingTime, impactAt - 1e-3f);
            Assert.IsFalse(w.Terrain.IsSolid(tx, -1));
        }

        [Test]
        public void CancelBeforeImpactRemovesNothing()
        {
            GameWorld w = Fresh();
            PlayerAgent p = w.Player;
            long tx = DMath.CellOfMeters(p.Motor.X) + 25;
            p.EnqueueMine(tx, -1);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.IsSwinging, 3f));
            p.CancelAll(w);
            TestWorlds.Run(w, 3f);
            Assert.IsTrue(w.Terrain.IsSolid(tx, -1));
            Assert.AreEqual(0, p.Backpack.TotalCells);
            Assert.AreEqual(0, p.ImpactsExecuted);
        }

        [Test]
        public void ClickingTheSameCellTwicePaysThatCellOnce()
        {
            GameWorld w = Fresh();
            PlayerAgent p = w.Player;
            long tx = DMath.CellOfMeters(p.Motor.X) + 25;
            p.EnqueueMine(tx, -1);
            p.EnqueueMine(tx, -1);
            TestWorlds.Run(w, 6f);
            Assert.AreEqual(2, p.SwingsExecuted, "two clicks = two swings");
            Assert.AreEqual(2, p.Backpack.TotalCells, "two distinct cells, the clicked one only once");
            Assert.IsFalse(w.Terrain.IsSolid(tx, -1));
        }

        [Test]
        public void FirstRangeUpgradeIncreasesRemovedArea()
        {
            GameWorld w = Fresh();
            PlayerAgent p = w.Player;
            Assert.IsTrue(w.Upgrades.TryBuy("player.range"));
            p.Backpack.CapacityGrams = 100000;
            long tx = DMath.CellOfMeters(p.Motor.X) + 30;
            long before = TestWorlds.SolidCount(w, tx - 1, -2, tx + 1, 0);
            Assert.AreEqual(6, before);
            p.EnqueueMine(tx, -1);
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(1, p.SwingsExecuted);
            Assert.AreEqual(6, p.Backpack.TotalCells, "3x3 footprint at the surface removes the 6 solid cells");
            Assert.AreEqual(0, TestWorlds.SolidCount(w, tx - 1, -2, tx + 1, 0));
        }

        [Test]
        public void UnexposedTargetIsRejectedWithoutSwinging()
        {
            GameWorld w = Fresh();
            // 15 m down under the camp, where no cave is: no open face within the 6 m a click may be turned to.
            w.Player.EnqueueMine(0, -1500);
            TestWorlds.Run(w, 2f);
            Assert.AreEqual(0, w.Player.SwingsExecuted);
            Assert.AreEqual("fail.not_exposed", w.Player.LastFailKey);
        }

        [Test]
        public void QueueLimitIsEnforced()
        {
            GameWorld w = Fresh();
            for (int i = 0; i < w.Player.QueueLimit; i++)
            {
                Assert.IsTrue(w.Player.EnqueueMine(-100 + i, -1));
            }
            Assert.IsFalse(w.Player.EnqueueMine(50, -1));
        }

        [Test]
        public void StaminaIsSpentOnlyWhileMiningAndRegenerates()
        {
            GameWorld w = Fresh();
            PlayerAgent p = w.Player;
            p.Stamina = 0.2f;
            long tx = DMath.CellOfMeters(p.Motor.X) + 25;
            p.EnqueueMine(tx, -1);
            w.Tick(1f / 60f);
            Assert.IsFalse(p.IsSwinging, "not enough stamina yet");
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(1, p.ImpactsExecuted);
            float s = p.Stamina;
            TestWorlds.Run(w, 1f);
            Assert.Greater(p.Stamina, s, "regenerates while idle");
        }

        [Test]
        public void SellAtHqPaysExactQuote()
        {
            GameWorld w = Fresh();
            PlayerAgent p = w.Player;
            for (int i = 0; i < 4; i++)
            {
                p.EnqueueMine(DMath.CellOfMeters(p.Motor.X) + 20 + i * 3, -1);
            }
            TestWorlds.Run(w, 8f);
            Assert.Greater(p.Backpack.TotalCells, 0);
            BigIntegerHolder quote = new BigIntegerHolder(w.Sales.Quote(p.Backpack, w.SellMultiplierPermille));
            System.Numerics.BigInteger before = w.Wallet.BalanceCents;
            p.IssueSell(w, w.Facilities.HQ);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Backpack.IsEmpty, 20f));
            Assert.AreEqual(before + quote.Value, w.Wallet.BalanceCents);
        }

        private sealed class BigIntegerHolder
        {
            public readonly System.Numerics.BigInteger Value;

            public BigIntegerHolder(System.Numerics.BigInteger v)
            {
                Value = v;
            }
        }
    }
}
