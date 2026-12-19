using System.Diagnostics;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Stage rules, a loose left click: the click is read as the ground it was meant for (StageDigAim). Before, a click
    /// more than 8 cm (8 cells) from a face was refused or left an order nobody carried out.
    /// </summary>
    [StageRules]
    public class StageDigAimTests
    {
        private const double PitX = 40.0;
        private const double Half = 0.45;

        [Test]
        public void HotFaceWarningFollowsTheLastRealCellAndNeverCoolsOrBlocksIt()
        {
            var w=TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(7,false,540,-25000,0);
            w.StartStage();
            long x=800,y=-25001;
            byte melt=w.Generator.MagmaMaterial;
            Assert.IsTrue(w.Terrain.ReplaceCell(x,y,melt));
            var single=MiningShape.Make(MiningShapeType.Square,1,1,x,y+1,0,-1);
            var safe=MiningShape.Make(MiningShapeType.Square,1,1,x,y+2,0,-1);
            Assert.IsFalse(StageDigAim.OpensMagma(w,safe));
            Assert.IsTrue(StageDigAim.OpensMagma(w,single));
            Assert.IsTrue(StageDigAim.Diggable(w,w.Player,x,y+1));
            Assert.AreEqual(melt,w.Terrain.GetMaterial(x,y));
            w.Terrain.ReplaceCell(x,y,w.Generator.MagmaShellMaterial);
            Assert.IsFalse(StageDigAim.OpensMagma(w,single));
        }

        /// <summary>A pit 0.9 m wide, its bottom at -depth, with my miner standing in the middle of it.</summary>
        private static GameWorld Pit(double depth, out PlayerAgent p)
        {
            GameWorld w = TestWorlds.New();
            p = w.Player;
            DebugWorldTools.Carve(w, PitX - Half, -depth, PitX + Half, 0.5);
            TestWorlds.PlaceAt(w, p, PitX, -depth);
            TestWorlds.Run(w, 0.3f);
            return w;
        }

        private static bool Resolve(GameWorld w, PlayerAgent p, double x, double y, out long tx, out long ty, out DigAimBlock why)
        {
            long bx;
            long by;
            return StageDigAim.Resolve(w, p, x, y, out tx, out ty, out why, out bx, out by);
        }

        private static double Dist(double x, double y, long cx, long cy)
        {
            double dx = (cx + 0.5) * 0.01 - x;
            double dy = (cy + 0.5) * 0.01 - y;
            return System.Math.Sqrt(dx * dx + dy * dy);
        }

        // The room is 8 m across. A detour via a solid side wall would still hit the
        // correct ceiling eventually, so measure the trip as well as the impact.
        [TestCase(-1.6, 40.0, 0.0, 0.0, 0.0, TestName = "CeilingInReachNeedsNoStep")]
        [TestCase(-1.6, 40.0, 0.8, 0.0, 0.3, TestName = "CeilingToTheSideNeedsOnlyAShortWalk")]
        [TestCase(-2.4, 40.1, 0.0, 0.6, 0.6, TestName = "CeilingAboveEvenFloorClimbsStraightUp")]
        [TestCase(-2.4, 40.0, 0.0, 0.6, 0.7, TestName = "CeilingAboveEvenFloorJoinsTheAdjacentColumn")]
        [TestCase(-2.5, 40.0, 0.0, 0.7, 0.8, TestName = "CeilingAboveOddFloorUsesTheFirstClimbStep")]
        public void MiningACeilingUsesTheNearestReachableStance(double floor, double startX, double offset,
            double rise, double maxTravel)
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            const double ceiling = -0.4;
            DebugWorldTools.Carve(w, PitX - 4, floor, PitX + 4, ceiling);
            TestWorlds.PlaceAt(w, p, startX, floor);
            TestWorlds.Run(w, 0.3f);
            AgentMotor m = p.Motor;
            Assert.AreEqual(startX, m.X, 0.001);
            Assert.AreEqual(floor, m.Y, 0.001);
            Assert.IsTrue(w.Nav.HasGround(m.Nx, m.Ny));
            double x = startX + offset + 0.005;
            double y = ceiling + 0.005;
            Assert.IsTrue(Resolve(w, p, x, y, out long tx, out long ty, out DigAimBlock why), why.ToString());
            Assert.AreEqual(DMath.CellOfMeters(x), tx);
            Assert.AreEqual(DMath.CellOfMeters(y), ty);
            double before = m.DistanceTravelled;
            long removed = 0;
            long hitX = 0, hitY = 0;
            w.Struck += (agent, shape, result) =>
            {
                if (agent != p) return;
                removed = result.Removed;
                hitX = shape.CenterX;
                hitY = shape.CenterY;
            };
            PlayerCommand order = p.EnqueueAimedMine(tx, ty, x, y);
            Assert.IsNotNull(order);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.IsSwinging || order.FailKey != null, 15f), "never started the swing");
            Assert.IsNull(order.FailKey);
            double travel = m.DistanceTravelled - before;
            TestContext.WriteLine($"Foot ({startX:F2}, {floor:F2}) to ({m.X:F2}, {m.Y:F2}), travel {travel:F2} m");
            Assert.LessOrEqual(travel, maxTravel + 0.001, "detour to the side wall");
            Assert.AreEqual(floor + rise, m.Y, 0.001);
            Assert.IsFalse(m.Airborne);
            Assert.IsTrue(m.OnSupportedNode(w));
            Assert.IsTrue(MiningTargeting.CanStrikeFrom(w, m.X, m.Y, tx, ty, out _, out _));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => removed > 0, 2f));
            Assert.AreEqual(tx, hitX);
            Assert.AreEqual(ty, hitY);
        }

        [Test]
        public void AClickInThePitsAirDigsTheWallBesideItWithoutAStep()
        {
            PlayerAgent p;
            GameWorld w = Pit(0.7, out p);
            double x = p.Motor.X - 0.25;
            double y = p.Motor.Y + 0.35;
            long ox;
            long oy;
            Assert.IsFalse(TerrainQuery.FindNearestExposed(w.Terrain, DMath.CellOfMeters(x), DMath.CellOfMeters(y), 8, out ox, out oy), "the old 8-cell snap found nothing here (the reported refusal)");
            long tx;
            long ty;
            DigAimBlock why;
            Assert.IsTrue(Resolve(w, p, x, y, out tx, out ty, out why), why.ToString());
            Assert.IsTrue(StageDigAim.IsTarget(w, p, tx, ty));
            Assert.LessOrEqual(Dist(x, y, tx, ty), 0.35, "ground near the click, not somewhere else");
            Assert.Less((tx + 0.5) * 0.01, p.Motor.X - 0.2, "on the side that was clicked");
            long hx;
            long hy;
            Assert.IsTrue(MiningTargeting.CanStrikeFrom(w, p.Motor.X, p.Motor.Y, tx, ty, out hx, out hy), "struck from where he stands");
        }

        /// <summary>
        /// Reported 2026-12-12: from the bottom of a pit, a click inside the wall but nearer the surface than the wall's
        /// face picked the surface, and the miner climbed out instead of digging the wall he faced.
        /// </summary>
        [Test]
        public void AClickDeepInTheWallDigsTheWallHeFacesNotTheSurfaceAboveIt()
        {
            PlayerAgent p;
            GameWorld w = Pit(1.2, out p);
            double x = PitX + Half + 0.5;
            double y = -0.3;
            long tx;
            long ty;
            DigAimBlock why;
            Assert.IsTrue(Resolve(w, p, x, y, out tx, out ty, out why), why.ToString());
            Assert.IsTrue(StageDigAim.IsTarget(w, p, tx, ty));
            Assert.LessOrEqual((tx + 0.5) * 0.01, PitX + Half + 0.15, "the pit's wall, not ground beyond it");
            Assert.Less((ty + 0.5) * 0.01, -0.1, "not the surface above the click");
        }

        /// <summary>
        /// Reported 2026-12-12 (the real save): a wall 40 cm from the miner, behind a pocket no body fits in, was refused
        /// with fail.unreachable click after click. He digs toward it: the ground in the way is struck.
        /// </summary>
        [Test]
        public void GroundCloseByThatNobodyCanStandToStrikeIsDugToward()
        {
            PlayerAgent p;
            GameWorld w = Pit(1.5, out p);
            // A pocket 35 cm wide and 30 cm tall, 20 cm inside the pit's right wall, level with his knees.
            DebugWorldTools.Carve(w, PitX + Half + 0.2, -1.4, PitX + Half + 0.55, -1.1);
            TestWorlds.Run(w, 0.2f);
            long wallX = DMath.CellOfMeters(PitX + Half + 0.4);
            long wallY = DMath.CellOfMeters(-1.25);
            Assert.IsFalse(w.Terrain.IsSolid(wallX, wallY), "setup: inside the pocket");
            while (!w.Terrain.IsSolid(wallX, wallY))
            {
                wallX++;
            }
            Assert.IsTrue(StageDigAim.IsTarget(w, p, wallX, wallY), "setup: the pocket's far wall is open ground");
            Assert.IsFalse(StageDigAim.HasStandSpot(w, wallX, wallY), "setup: nobody can stand to strike it");
            long tx;
            long ty;
            DigAimBlock why;
            Assert.IsTrue(Resolve(w, p, (wallX + 0.5) * 0.01, (wallY + 0.5) * 0.01, out tx, out ty, out why), why.ToString());
            long hx;
            long hy;
            Assert.IsTrue(MiningTargeting.CanStrikeFrom(w, p.Motor.X, p.Motor.Y, tx, ty, out hx, out hy), "the ring is on ground he strikes from here");
            long removed = 0;
            string failed = null;
            w.Struck += (a, shape, r) => { removed += a == p ? r.Removed : 0; };
            p.CommandFailed += c => { failed = c.FailKey; };
            // The order as the old ring gave it (the far wall itself): carried out, not refused.
            Assert.IsNotNull(p.EnqueueAimedMine(wallX, wallY, (wallX + 0.5) * 0.01, (wallY + 0.5) * 0.01));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => removed > 0 || failed != null, 4f));
            Assert.IsNull(failed);
            Assert.Greater(removed, 0);
        }

        [Test]
        public void AClickUnderTheFloorDigsTheGroundAboveIt()
        {
            GameWorld probe = TestWorlds.New();
            double depth = -probe.StageFloorCellY * 0.01;
            PlayerAgent p;
            GameWorld w = Pit(depth, out p);
            long floor = w.Rights.FloorCellY;
            Assert.AreNotEqual(long.MinValue, floor);
            double x = p.Motor.X - 0.3;
            double y = floor * 0.01 - 0.12;
            Assert.Less(DMath.CellOfMeters(y), floor, "the click is under the floor");
            long tx;
            long ty;
            DigAimBlock why;
            Assert.IsTrue(Resolve(w, p, x, y, out tx, out ty, out why), why.ToString());
            Assert.GreaterOrEqual(ty, floor, "never the ground under the floor");
            Assert.IsTrue(StageDigAim.IsTarget(w, p, tx, ty));
        }

        [Test]
        public void WhenOnlyTheFloorIsNearTheClickItIsRefusedForTheFloor()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            long floor = w.Rights.FloorCellY;
            double fy = floor * 0.01;
            DebugWorldTools.Carve(w, PitX - 1.6, fy, PitX + 1.6, 0.5);
            TestWorlds.PlaceAt(w, p, PitX, fy);
            TestWorlds.Run(w, 0.3f);
            long tx;
            long ty;
            long bx;
            long by;
            DigAimBlock why;
            Assert.IsFalse(StageDigAim.Resolve(w, p, PitX + 1.0, fy - 0.2, out tx, out ty, out why, out bx, out by));
            Assert.AreEqual(DigAimBlock.Floor, why);
            Assert.AreEqual("fail.too_hard", StageDigAim.FailKey(why), "the word names the next stage's unlock");
            Assert.Less(by, floor, "the reason is shown on the floor's ground");
        }

        [Test]
        public void AClickOnTheMinerDigsUnderHisBoots()
        {
            PlayerAgent p;
            GameWorld w = Pit(0.7, out p);
            long footX = DMath.CellOfMeters(p.Motor.X);
            long footY = DMath.CellOfMeters(p.Motor.Y);
            double[] heights = { 0.1, 0.5, 0.9, 1.1 };
            for (int i = 0; i < heights.Length; i++)
            {
                long tx;
                long ty;
                DigAimBlock why;
                Assert.IsTrue(Resolve(w, p, p.Motor.X + 0.03, p.Motor.Y + heights[i], out tx, out ty, out why), heights[i] + " " + why);
                Assert.Less(ty, footY + 1, "under the boots (" + heights[i] + ")");
                Assert.LessOrEqual(System.Math.Abs(tx - footX), 10, "straight down (" + heights[i] + ")");
            }
        }

        [Test]
        public void AnExactClickOnTheFaceIsKept()
        {
            PlayerAgent p;
            GameWorld w = Pit(0.7, out p);
            long wallX = DMath.CellOfMeters(PitX - Half) - 1;
            long wallY = DMath.CellOfMeters(p.Motor.Y + 0.4);
            Assert.IsTrue(StageDigAim.IsTarget(w, p, wallX, wallY));
            long tx;
            long ty;
            DigAimBlock why;
            Assert.IsTrue(Resolve(w, p, (wallX + 0.5) * 0.01, (wallY + 0.5) * 0.01, out tx, out ty, out why));
            Assert.AreEqual(wallX, tx);
            Assert.AreEqual(wallY, ty);
        }

        [Test]
        public void TheSkyIsRefusedAsNoGround()
        {
            PlayerAgent p;
            GameWorld w = Pit(0.7, out p);
            long tx;
            long ty;
            DigAimBlock why;
            Assert.IsFalse(Resolve(w, p, PitX + 3.0, 2.0, out tx, out ty, out why));
            Assert.AreEqual(DigAimBlock.Nothing, why);
            Assert.AreEqual("fail.no_ground", StageDigAim.FailKey(why));
        }

        [Test]
        public void TheCampsFoundationIsNeverPickedButTheGroundBesideItIs()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            Facility camp = w.StageSalePoint;
            Assert.IsNotNull(camp);
            long y = DMath.CellOfMeters(-0.3);
            long last = long.MinValue;
            for (long x = DMath.CellOfMeters(camp.x - 3.0); x < DMath.CellOfMeters(camp.x + 3.0); x++)
            {
                if (w.IsProtectedCell(x, y))
                {
                    last = x;
                }
            }
            Assume.That(last != long.MinValue, "this camp keeps no foundation 30 cm down");
            double edge = (last + 1) * 0.01;
            DebugWorldTools.Carve(w, edge, -0.7, edge + 0.9, 0.5);
            TestWorlds.PlaceAt(w, p, edge + Half, -0.7);
            TestWorlds.Run(w, 0.3f);
            // The screenshot's click: in the dark beside the pit, on the foundation's side, a little into it.
            double[] xs = { edge - 0.02, edge - 0.1, edge + 0.15 };
            double[] ys = { -0.35, -0.5, -0.4 };
            for (int i = 0; i < xs.Length; i++)
            {
                long tx;
                long ty;
                long bx;
                long by;
                DigAimBlock why;
                bool ok = StageDigAim.Resolve(w, p, xs[i], ys[i], out tx, out ty, out why, out bx, out by);
                Assert.IsTrue(ok, i + " " + why);
                Assert.IsFalse(w.IsProtectedCell(tx, ty), "never the foundation (" + i + ")");
                Assert.IsTrue(StageDigAim.IsTarget(w, p, tx, ty));
                Assert.LessOrEqual(Dist(xs[i], ys[i], tx, ty), 0.5, "near the click (" + i + ")");
            }
        }

        [Test]
        public void ALooseClickThroughTheQueueDigsTheGroundItShowed()
        {
            PlayerAgent p;
            GameWorld w = Pit(0.7, out p);
            double x = p.Motor.X + 0.28;
            double y = p.Motor.Y + 0.45;
            long tx;
            long ty;
            DigAimBlock why;
            Assert.IsTrue(Resolve(w, p, x, y, out tx, out ty, out why));
            long removed = 0;
            long sx = 0;
            long sy = 0;
            w.Struck += (a, shape, r) =>
            {
                if (a == p && r.Removed > 0 && removed == 0)
                {
                    removed = r.Removed;
                    sx = shape.CenterX;
                    sy = shape.CenterY;
                }
            };
            Assert.IsNotNull(p.EnqueueAimedMine(tx, ty, x, y));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => removed > 0, 4f), "one click, one strike that takes ground");
            Assert.LessOrEqual(System.Math.Abs(sx - tx), 2, "where the ring was (x)");
            Assert.LessOrEqual(System.Math.Abs(sy - ty), 2, "where the ring was (y)");
            TestWorlds.Run(w, 1f);
            Assert.IsNull(p.Current, "nothing left waiting");
            Assert.AreEqual(0, p.Queue.Count);
        }

        [Test]
        public void GroundNobodyCanStandToStrikeFailsAtOnceWithoutASearch()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            // A 20 cm pocket 1 m down, far from the miner: no body fits in it, and nothing within reach of it stands.
            long px0 = DMath.CellOfMeters(PitX + 5.0);
            long py0 = DMath.CellOfMeters(-1.0);
            for (long j = 0; j < 20; j++)
            {
                for (long i = 0; i < 20; i++)
                {
                    w.Terrain.RemoveCell(px0 + i, py0 + j);
                }
            }
            TestWorlds.PlaceAt(w, p, PitX, 0.0);
            TestWorlds.Run(w, 0.3f);
            long wallX = px0 - 1;
            long wallY = py0 + 10;
            Assert.IsTrue(StageDigAim.IsTarget(w, p, wallX, wallY));
            Assert.IsFalse(StageDigAim.HasStandSpot(w, wallX, wallY));
            long tx;
            long ty;
            DigAimBlock why;
            Assert.IsFalse(Resolve(w, p, (px0 + 10) * 0.01, (py0 + 10) * 0.01, out tx, out ty, out why), "a click in the pocket is refused at once");
            Assert.AreEqual(DigAimBlock.Unreachable, why);
            string failed = null;
            p.CommandFailed += c => { failed = c.FailKey; };
            Assert.IsNotNull(p.EnqueueAimedMine(wallX, wallY, (wallX + 0.5) * 0.01, (wallY + 0.5) * 0.01));
            TestWorlds.Run(w, 2f / 60f);
            Assert.AreEqual("fail.unreachable", failed, "the order ends on its first tick");
            Assert.IsNull(p.Current, "no path search left running");
        }

        /// <summary>
        /// Reported by the economy probe (seed 20261127): from a shallow pit the miner dug, a click on ground within his
        /// reach was refused with fail.unreachable (no valid node in HasStandSpot's box), every click, for the rest of
        /// the stage. Ground the swing reaches from where he stands is struck, whatever the nodes around it say.
        /// </summary>
        [Test]
        public void FromAShallowPitGroundInReachIsStruckNotRefused([Values(0.07, 0.12, 0.2)] double depth, [Values(0.3, 0.6, 1.0)] double width)
        {
            GameWorld w = TestWorlds.New(20261127);
            PlayerAgent p = w.Player;
            DebugWorldTools.Carve(w, PitX - width * 0.5, -depth, PitX + width * 0.5, 0.5);
            TestWorlds.PlaceAt(w, p, PitX, -depth);
            TestWorlds.Run(w, 0.5f);
            string failed = null;
            p.CommandFailed += c => { failed = c.FailKey; };
            int tried = 0;
            int refused = 0;
            string detail = "";
            double[] dxs = { -0.35, -0.2, 0.2, 0.35, 0.0 };
            double[] dys = { -0.15, -0.25, -0.25, -0.15, -0.3 };
            for (int i = 0; i < dxs.Length; i++)
            {
                double x = p.Motor.X + dxs[i];
                double y = p.Motor.Y + dys[i];
                long tx;
                long ty;
                DigAimBlock why;
                if (!Resolve(w, p, x, y, out tx, out ty, out why))
                { continue; }
                long hx;
                long hy;
                if (!MiningTargeting.ResolveImpactCell(w, p, tx, ty, out hx, out hy) || System.Math.Abs(hx - tx) > 12 || System.Math.Abs(hy - ty) > 12)
                { continue; }
                tried++;
                failed = null;
                long swings = p.SwingsExecuted;
                p.Stamina = p.MaxStamina;
                p.CancelAll(w);
                Assert.IsNotNull(p.EnqueueAimedMine(tx, ty, x, y));
                TestWorlds.RunUntil(w, () => p.SwingsExecuted > swings || failed != null, 2f);
                if (p.SwingsExecuted == swings)
                {
                    refused++;
                    detail += " (" + dxs[i] + "," + dys[i] + ")->" + (failed ?? p.Current?.Phase.ToString());
                }
                TestWorlds.Run(w, 1f);
            }
            Assert.Greater(tried, 0, "some ground in reach");
            Assert.AreEqual(0, refused, "foot " + p.Motor.X.ToString("0.00") + "," + p.Motor.Y.ToString("0.00") + detail);
        }

        /// <summary>
        /// The probe's case in its simplest form: a cell he can swing at from where he stands, behind a lip (the swing lands
        /// a few cm short), that no node sees straight. Before: fail.unreachable at once, every click. Now: one swing, on
        /// the lip, and the ring says so.
        /// </summary>
        [Test]
        public void GroundBehindALipInReachIsStruckNotRefused()
        {
            PlayerAgent p;
            GameWorld w = Pit(0.12, out p);
            // A notch 8 cm deep and 3 cm tall in the right wall, 2 cm above the pit's floor.
            double wall = PitX + Half;
            double floorY = p.Motor.Y;
            DebugWorldTools.Carve(w, wall, floorY + 0.02, wall + 0.08, floorY + 0.05);
            long tx = DMath.CellOfMeters(wall + 0.08);
            long ty = DMath.CellOfMeters(floorY + 0.035);
            Assert.IsTrue(StageDigAim.IsTarget(w, p, tx, ty), "the back of the notch is open ground");
            long ax;
            long ay;
            Assert.IsFalse(MiningTargeting.CanStrikeFrom(w, p.Motor.X, p.Motor.Y, tx, ty, out ax, out ay), "a lip is in the way");
            Assert.IsFalse(StageDigAim.HasStandSpot(w, tx, ty), "no node sees it straight (the refused case)");
            long hx;
            long hy;
            Assert.IsTrue(StageDigAim.SwingLandsNear(w, p, tx, ty, out hx, out hy), "but a swing at it lands close by");
            long rx;
            long ry;
            DigAimBlock why;
            Assert.IsTrue(Resolve(w, p, (tx + 0.5) * 0.01, (ty + 0.5) * 0.01, out rx, out ry, out why), why.ToString());
            Assert.IsTrue(MiningTargeting.CanStrikeFrom(w, p.Motor.X, p.Motor.Y, rx, ry, out ax, out ay), "the ring sits where the swing lands");
            string failed = null;
            p.CommandFailed += c => { failed = c.FailKey; };
            // The order as the probe gave it: the notch's back cell itself.
            Assert.IsNotNull(p.EnqueueAimedMine(tx, ty, (tx + 0.5) * 0.01, (ty + 0.5) * 0.01));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.SwingsExecuted > 0 || failed != null, 2f));
            Assert.IsNull(failed, "not refused");
            Assert.AreEqual(1, p.SwingsExecuted);
        }

        [Test]
        public void ASealedRoomWithValidFootingShowsTheEntranceOnMySide()
        {
            var w = Pit(2.4, out var p);
            DebugWorldTools.Carve(w, PitX + .65, -2.5, PitX + 2, -.9);
            TestWorlds.Run(w, .2f);
            const long wallX = 4064, wallY = -190;
            Assert.IsTrue(StageDigAim.HasStandSpot(w, wallX, wallY), "the sealed room fits a miner");
            Assert.IsFalse(StageDigAim.HasStandSpot(w, wallX, wallY, p));
            Assert.IsTrue(Resolve(w, p, 40.645, -1.895, out long tx, out long ty, out var why), why.ToString());
            Assert.Less(tx, wallX);
            Assert.IsTrue(StageDigAim.IsTarget(w, p, tx, ty));
            Assert.IsTrue(MiningTargeting.CanStrikeFrom(w, p.Motor.X, p.Motor.Y, tx, ty, out _, out _));
            Assert.NotNull(p.ClickMine(w, 40.645, -1.895));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0, 8));
            Assert.IsNull(p.LastFailKey);
            Assert.IsFalse(w.Terrain.IsSolid(wallX, wallY));
        }

        [TestCase(41.205, -1.395, false)]
        [TestCase(40.005, -.795, true)]
        [TestCase(40.005, -.005, true)]
        public void BuriedClickWidensTheRouteAndStopsAtTheRequestedCell(double x, double y, bool ceiling)
        {
            var w = TestWorlds.New();
            var p = w.Player;
            if (ceiling) DebugWorldTools.Carve(w, PitX - 2, -2.6, PitX + 2, -1.2);
            else DebugWorldTools.Carve(w, PitX - Half, -2, PitX + Half, .1);
            TestWorlds.PlaceAt(w, p, PitX, ceiling ? -2.6 : -2);
            TestWorlds.Run(w, .3f);
            p.Stamina = p.MaxStamina = 1000;
            p.Backpack.CapacityGrams *= 100;
            long cx = DMath.CellOfMeters(x), cy = DMath.CellOfMeters(y);
            Assert.NotNull(p.ClickMine(w, x, y));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0 && !p.IsSwinging, 60));
            Assert.IsFalse(w.Terrain.IsSolid(cx, cy));
            Assert.Greater(p.LifetimeStrikes, 1);
            Assert.Less(p.Stamina, p.MaxStamina);
            Assert.IsNull(p.LastFailKey);
            var strikes = p.LifetimeStrikes;
            TestWorlds.Run(w, 2);
            Assert.AreEqual(strikes, p.LifetimeStrikes);
        }

        [Test]
        public void DiagonalTunnelOpensTheLipWhenTheCenterIsJustBeyondReach()
        {
            var w = Pit(2.5, out var p);
            p.Stamina = p.MaxStamina = 10000;
            p.Backpack.CapacityGrams *= 1000;
            double x = PitX + Half + 2.1;
            const double y = -2.55;
            Assert.NotNull(p.ClickMine(w, x, y));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0, 240, 1f / 30));
            Assert.IsNull(p.LastFailKey);
            Assert.IsFalse(w.Terrain.IsSolid(DMath.CellOfMeters(x), DMath.CellOfMeters(y)));
        }

        [Test]
        public void RapidClicksOnOneFaceLandBeforeTheClicksStop()
        {
            var w = Pit(2, out var p);
            const float dt = 1f/60;
            int clicks = 0;
            for (int frame=0;frame<120 && p.LifetimeStrikes==0;frame++)
            {
                if (frame%4==0)
                {
                    // A real cursor shifts a few cells, even on the same wall.
                    double y = -1.395 + ((clicks++ & 1)==0 ? .02 : -.02);
                    Assert.NotNull(p.ClickMine(w,PitX+Half+.005,y));
                    Assert.LessOrEqual(p.PendingCount,2);
                }
                w.Tick(dt);
            }
            TestContext.WriteLine($"Clicks={clicks}, swings={p.SwingsExecuted}, strikes={p.LifetimeStrikes}");
            Assert.Greater(clicks,1);
            Assert.AreEqual(1,p.LifetimeStrikes,"Continuous clicking reset every wind-up");
            Assert.AreEqual(1,p.SwingsExecuted);
            Assert.IsFalse(w.Terrain.IsSolid(4045,-138));
            Assert.IsNull(p.LastFailKey);
        }

        [Test]
        public void RapidSwitchBetweenReachableWallsSteersOneSwingWithoutAnOldFollowUp()
        {
            var w=Pit(2,out var p);
            const double y=-1.395;
            const double right=PitX+Half+.005, left=PitX-Half-.005;
            var swing=p.ClickMine(w,right,y);
            Assert.NotNull(swing);
            TestWorlds.Run(w,.1f);
            Assert.IsTrue(p.IsSwinging && !p.ImpactDone);
            Assert.NotNull(p.ClickMine(w,right,y));
            Assert.AreEqual(1,p.Queue.Count);
            bool toLeft=false;
            for (int i=0;i<120 && p.LifetimeStrikes==0;i++)
            {
                if (i%3==0)
                {
                    toLeft=!toLeft;
                    double x=toLeft ? left : right;
                    float elapsed=p.SwingTime;
                    Assert.AreSame(swing,p.ClickMine(w,x,y));
                    Assert.AreEqual(elapsed,p.SwingTime);
                    Assert.AreEqual(DMath.CellOfMeters(x),p.SwingTargetX);
                    Assert.AreEqual(toLeft ? -1 : 1,p.Motor.Facing);
                    Assert.Zero(p.Queue.Count);
                }
                w.Tick(1f/60);
            }
            Assert.AreEqual(1,p.LifetimeStrikes);
            Assert.AreEqual(1,p.SwingsExecuted);
            Assert.IsFalse(w.Terrain.IsSolid(DMath.CellOfMeters(toLeft ? left : right),DMath.CellOfMeters(y)));
            Assert.IsTrue(w.Terrain.IsSolid(DMath.CellOfMeters(toLeft ? right : left),DMath.CellOfMeters(y)));
            TestWorlds.Run(w,2);
            Assert.AreEqual(1,p.LifetimeStrikes);
            Assert.Zero(p.PendingCount);
        }

        [Test]
        public void RepeatingTheSameClickDuringWindUpQueuesJustOneFreshSwing()
        {
            var w = TestWorlds.New();
            var p = w.Player;
            DebugWorldTools.Carve(w, PitX - 4, -1.6, PitX + 4, -.4);
            TestWorlds.PlaceAt(w, p, PitX, -1.6);
            TestWorlds.Run(w, .3f);
            Assert.NotNull(p.ClickMine(w, 40.005, -.395));
            TestWorlds.Run(w, .1f);
            Assert.IsTrue(p.IsSwinging && !p.ImpactDone);
            Assert.NotNull(p.ClickMine(w, 40.005, -.395));
            Assert.NotNull(p.ClickMine(w, 40.005, -.395));
            Assert.AreEqual(1, p.Queue.Count);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0 && !p.IsSwinging, 8));
            Assert.AreEqual(2, p.LifetimeStrikes);
            Assert.IsNull(p.LastFailKey);
        }

        [Test]
        public void ARejectedFloorClickKeepsTheGoodOrderAndTheLastStaminaBuysOneStrike()
        {
            var w = TestWorlds.New();
            var p = w.Player;
            double floor = w.StageFloorCellY * .01;
            DebugWorldTools.Carve(w, PitX - 2, floor, PitX + 2, .5);
            TestWorlds.PlaceAt(w, p, PitX + 1.7, floor);
            TestWorlds.Run(w, .3f);
            p.Stamina = .01f;
            var good = p.ClickMine(w, PitX + 2.5, floor + .6);
            Assert.NotNull(good);
            Assert.IsNull(p.ClickMine(w, PitX, floor - .25));
            Assert.IsNull(p.ClickMine(w, PitX, 3));
            Assert.AreSame(good, p.Queue[0]);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.PendingCount == 0, 4));
            Assert.AreEqual(1, p.LifetimeStrikes);
            Assert.AreEqual(0, p.Stamina);
            Assert.IsNull(p.LastFailKey);
            Assert.IsTrue(w.Terrain.IsSolid(4000, w.StageFloorCellY - 1));
        }

        [Test]
        public void AnotherMinerClearingTheDestinationCancelsTheWalkSilently()
        {
            var w = TestWorlds.New();
            var p = w.Player;
            TestWorlds.PlaceAt(w, p, PitX, 0);
            TestWorlds.Run(w, .3f);
            var c = p.ClickMine(w, PitX + 5.005, -.005);
            Assert.NotNull(c);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => c.Phase == CommandPhase.Moving, 3));
            w.Terrain.RemoveCell(4500, -1);
            TestWorlds.Run(w, .3f);
            Assert.Zero(p.PendingCount);
            Assert.Zero(p.LifetimeStrikes);
            Assert.IsNull(p.LastFailKey);
            Assert.Less(p.Motor.X, PitX + 1);
        }

        [Test]
        public void AResolveCostsLittleWhereverThePointerIs()
        {
            PlayerAgent p;
            GameWorld w = Pit(0.7, out p);
            double[] xs = { PitX - 0.25, PitX + 3.0, PitX + 6.0, PitX + 0.6, PitX };
            double[] ys = { -0.35, 2.0, -1.2, -0.4, -0.7 + 0.5 };
            string[] names = { "pit air", "sky", "deep rock", "inside the wall", "on the miner" };
            for (int k = 0; k < xs.Length; k++)
            {
                long tx;
                long ty;
                DigAimBlock why;
                Resolve(w, p, xs[k], ys[k], out tx, out ty, out why);
                Stopwatch sw = Stopwatch.StartNew();
                const int n = 200;
                for (int i = 0; i < n; i++)
                {
                    Resolve(w, p, xs[k] + (i % 5) * 0.01, ys[k], out tx, out ty, out why);
                }
                double ms = sw.Elapsed.TotalMilliseconds / n;
                TestContext.WriteLine(names[k] + ": " + ms.ToString("0.000") + " ms per resolve");
                Assert.Less(ms, 2.0, names[k] + " (one resolve per click, or per pointer cell for the ring)");
            }
        }
    }
}
