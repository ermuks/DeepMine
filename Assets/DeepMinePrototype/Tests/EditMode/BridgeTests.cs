using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// Bridges: a plank deck over open air that characters walk across. The test mine is a pit open to the sky
    /// (x 30..42, 6 m deep) with a 20 m deep chasm in the middle of its floor (x 33..39): the two ledges either side of the
    /// chasm are linked only through the chasm's bottom until a bridge spans it at the ledges' height.
    /// </summary>
    [BareGround]
    public class BridgeTests
    {
        private const double LedgeY = -6.0;
        private const double LeftX = 31.5;
        private const double RightX = 40.5;

        private static GameWorld Mine()
        {
            GameWorld w = TestWorlds.New();
            DebugWorldTools.Carve(w, 30.0, LedgeY, 42.0, 0.0);
            DebugWorldTools.Carve(w, 33.0, -26.0, 39.0, LedgeY);
            w.Wallet.Earn(10000000);
            TestWorlds.PlaceAt(w, w.Player, LeftX, LedgeY);
            return w;
        }

        private static BridgePlan Span(GameWorld w)
        {
            return w.PlanBridge(new WorldPoint(32.9, LedgeY), new WorldPoint(39.1, LedgeY), true);
        }

        private static int DeckCells(GameWorld w, Bridge b)
        {
            long x0;
            long y0;
            long x1;
            long y1;
            w.BridgeCells(b.Nx0, b.Nx1, b.TopNy, out x0, out y0, out x1, out y1);
            int n = 0;
            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    if (w.IsBridgeCell(x, y))
                    {
                        n++;
                    }
                }
            }
            return n;
        }

        /// <summary>Lowest and highest row of the route my miner has now (its current node included).</summary>
        private static void RouteRows(GameWorld w, out int lo, out int hi)
        {
            AgentMotor m = w.Player.Motor;
            lo = m.Ny;
            hi = m.Ny;
            for (int i = 0; i < m.Path.Count; i++)
            {
                lo = Mathf.Min(lo, m.Path[i].Ny);
                hi = Mathf.Max(hi, m.Path[i].Ny);
            }
        }

        [Test]
        public void ABridgeLinksTheLedgesAndIsWalkedAcross()
        {
            GameWorld w = Mine();
            PlayerAgent p = w.Player;
            // Without a bridge the way across goes down the chasm: the route is asked for first, so every cache
            // (paths, planner clusters, goal field) holds the world without the deck when it is built.
            p.IssueMove(w, RightX, LedgeY);
            TestWorlds.Run(w, 1.5f, 1f / 30f);
            int lo;
            int hi;
            RouteRows(w, out lo, out hi);
            Assert.Less(lo, -80, "without a bridge the route goes down into the chasm (lowest row " + lo + ")");
            p.CancelAll(w);
            TestWorlds.PlaceAt(w, p, LeftX, LedgeY);
            TestWorlds.Run(w, 0.2f, 1f / 30f);

            BridgePlan plan = Span(w);
            Assert.IsTrue(plan.Valid, "plan: " + plan.ReasonKey);
            Assert.AreEqual(330, plan.Nx0, "the ledge's ground at the start was trimmed off");
            Assert.AreEqual(389, plan.Nx1, "the ledge's ground at the end was trimmed off");
            Assert.AreEqual(-60, plan.TopNy);
            Assert.AreEqual(6.0, plan.LengthMeters, 1e-6);
            Assert.AreEqual(24000, plan.Cost, "$40 a metre");
            System.Numerics.BigInteger before = w.Wallet.BalanceCents;
            Bridge b = w.BuildBridge(plan);
            Assert.IsNotNull(b);
            Assert.AreEqual(before - 24000, w.Wallet.BalanceCents, "the bridge was paid for");
            Assert.AreEqual(600 * 8, DeckCells(w, b), "6 m of deck, 8 cm thick");
            Assert.IsTrue(w.Nav.HasFloor(360, -60), "the deck is a floor to the navigation at once");

            p.IssueMove(w, RightX, LedgeY);
            double minY = p.Motor.Y;
            double maxY = p.Motor.Y;
            bool crossed = false;
            bool arrived = TestWorlds.RunUntil(w, () =>
            {
                minY = System.Math.Min(minY, p.Motor.Y);
                maxY = System.Math.Max(maxY, p.Motor.Y);
                crossed |= p.Motor.X > 35.5 && p.Motor.X < 36.5 && System.Math.Abs(p.Motor.Y - LedgeY) < 0.05;
                return System.Math.Abs(p.Motor.X - RightX) < 0.3 && p.Motor.Mode == MotorMode.Idle && p.Current == null;
            }, 30f, 1f / 30f);
            Assert.IsTrue(arrived, "my miner reached the other ledge (at " + p.Motor.X + ", " + p.Motor.Y + ", " + p.LastFailKey + ")");
            Assert.IsTrue(crossed, "it walked over the middle of the deck");
            Assert.Greater(minY, LedgeY - 2.0, "it never went down the chasm");
            Assert.Less(maxY, LedgeY + 2.0, "it never climbed out of the pit");
        }

        [Test]
        public void InvalidBridgesAreRefusedWithTheReasonAndCostNothing()
        {
            GameWorld w = Mine();
            // A second hole 3 m of rock away from the pit, and a pit too wide for one bridge.
            DebugWorldTools.Carve(w, 45.0, -4.0, 47.0, -2.0);
            DebugWorldTools.Carve(w, 50.0, -4.0, 64.0, 0.0);
            System.Numerics.BigInteger cash = w.Wallet.BalanceCents;
            BridgePlan blocked = w.PlanBridge(new WorldPoint(41.0, -3.0), new WorldPoint(46.0, -3.0), true);
            Assert.AreEqual("build.bridge_blocked", blocked.ReasonKey, "rock between the two holes");
            BridgePlan dangling = w.PlanBridge(new WorldPoint(32.9, LedgeY), new WorldPoint(36.0, LedgeY), true);
            Assert.AreEqual("build.bridge_ends", dangling.ReasonKey, "the far end hangs in the middle of the chasm");
            BridgePlan tooLong = w.PlanBridge(new WorldPoint(50.2, -2.0), new WorldPoint(63.8, -2.0), true);
            Assert.AreEqual("build.bridge_long", tooLong.ReasonKey, "13.7 m over a 12 m limit");
            BridgePlan tooShort = w.PlanBridge(new WorldPoint(32.9, LedgeY), new WorldPoint(33.2, LedgeY), true);
            Assert.AreEqual("build.bridge_short", tooShort.ReasonKey);
            TestWorlds.PlaceAt(w, w.Player, 36.0, LedgeY - 0.6);
            w.Player.Motor.Y = LedgeY - 0.6;
            BridgePlan body = Span(w);
            Assert.AreEqual("build.bridge_body", body.ReasonKey, "my miner's body is where the deck would go");
            TestWorlds.PlaceAt(w, w.Player, LeftX, LedgeY);
            w.Wallet.BalanceCents = 23999;
            BridgePlan poor = Span(w);
            Assert.AreEqual("build.no_money", poor.ReasonKey, "$239.99 is short of $240");
            BridgePlan[] refused = { blocked, dangling, tooLong, tooShort, body, poor };
            for (int i = 0; i < refused.Length; i++)
            {
                Assert.IsFalse(refused[i].Valid);
                Assert.IsNull(w.BuildBridge(refused[i]), "a refused plan builds nothing (" + refused[i].ReasonKey + ")");
            }
            Assert.AreEqual(23999, (long)w.Wallet.BalanceCents, "nothing was paid");
            Assert.AreEqual(0, w.Bridges.Count);
            Assert.AreEqual(0, TestWorlds.SolidCount(w, 3300, -608, 3899, -601), "no plank was laid");
            w.Wallet.BalanceCents = cash;
            Bridge first = w.BuildBridge(Span(w));
            Assert.IsNotNull(first);
            Assert.AreEqual("build.overlap", Span(w).ReasonKey, "a second deck on the first one");
        }

        [Test]
        public void NobodyDigsTheDeck()
        {
            GameWorld w = Mine();
            Bridge b = w.BuildBridge(Span(w));
            Assert.IsNotNull(b);
            int cells = DeckCells(w, b);
            long x0;
            long y0;
            long x1;
            long y1;
            w.BridgeCells(b.Nx0, b.Nx1, b.TopNy, out x0, out y0, out x1, out y1);
            Assert.IsTrue(w.Mining.IsProtected(x0 + 50, y0), "the deck is protected like a foundation");
            // A strike far stronger than any tool, centred on the deck, and the sweep after it.
            Backpack bag = new Backpack(w.Defs.Materials.Count, long.MaxValue / 4);
            StrikeResult r = w.Mining.Strike(MiningShape.Make(MiningShapeType.Circle, 40, 1, (x0 + x1) / 2, y0, 1f, 0f), int.MaxValue, bag, new StrikeResult(w.Defs.Materials.Count));
            w.Mining.Sweep(x0 - 40, y0 - 40, x1 + 40, y1 + 40, int.MaxValue, bag);
            Assert.AreEqual(0, r.ByMaterial[w.BridgeMaterial], "no plank in the backpack");
            Assert.AreEqual(cells, DeckCells(w, b), "the strike and the sweep left the deck");
            w.RestoreFoundations();
            Assert.AreEqual(cells, DeckCells(w, b), "putting foundations back leaves the deck");
            // My miner digging right at it: refused with its own reason.
            PlayerAgent p = w.Player;
            p.EnqueueMine(x0 + 30, y1);
            TestWorlds.Run(w, 3f, 1f / 30f);
            Assert.AreEqual(cells, DeckCells(w, b), "my miner's strike left the deck");
            // Workers set to dig an area that holds the deck and the ledges around it.
            for (int i = 0; i < 4; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, i < 2 ? 31.0 + i : 38.0 + i, LedgeY);
                w.Crew.SetZone(a, 3150, -700, 4100, -560);
            }
            long minedBefore = 0;
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                minedBefore += w.Crew.Workers[i].LifetimeCellsMined;
            }
            TestWorlds.Run(w, 40f, 1f / 30f);
            long mined = -minedBefore;
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                mined += w.Crew.Workers[i].LifetimeCellsMined;
            }
            Assert.Greater(mined, 0, "the workers did dig around it");
            Assert.AreEqual(cells, DeckCells(w, b), "the workers left the deck");
        }

        [Test]
        public void DemolishRefundsEverythingAndTheWayAcrossIsGone()
        {
            GameWorld w = Mine();
            System.Numerics.BigInteger cash = w.Wallet.BalanceCents;
            Bridge b = w.BuildBridge(Span(w));
            Assert.IsNotNull(b);
            PlayerAgent p = w.Player;
            // A route over the deck is planned and cached before the deck goes.
            p.IssueMove(w, RightX, LedgeY);
            TestWorlds.Run(w, 0.5f, 1f / 30f);
            p.CancelAll(w);
            TestWorlds.PlaceAt(w, p, LeftX, LedgeY);
            w.DemolishBridge(b);
            Assert.AreEqual(cash, w.Wallet.BalanceCents, "100 % refund");
            Assert.AreEqual(0, w.Bridges.Count);
            Assert.AreEqual(0, TestWorlds.SolidCount(w, 3300, -608, 3899, -601), "the planks are air again");
            Assert.IsFalse(w.Mining.IsProtected(3600, -605), "nothing protected is left there");
            Assert.IsFalse(w.Nav.HasFloor(360, -60), "no floor over the chasm");
            p.IssueMove(w, RightX, LedgeY);
            TestWorlds.Run(w, 1.5f, 1f / 30f);
            int lo;
            int hi;
            RouteRows(w, out lo, out hi);
            Assert.Less(lo, -80, "the way across goes down the chasm again (lowest row " + lo + ")");
        }

        [Test]
        public void SaveAndLoadKeepTheBridgeAndItsProtection()
        {
            GameWorld a = Mine();
            SaveData without = SaveSystem.Capture(a, new SettingsSave());
            Bridge b = a.BuildBridge(Span(a));
            Assert.IsNotNull(b);
            SaveData data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(a, new SettingsSave())));
            GameWorld c = new GameWorld(TestWorlds.Load(), (ulong)data.seed);
            c.Terrain.UseBackgroundThreads = false;
            c.NewGame();
            SaveSystem.Apply(c, data);
            Assert.AreEqual(1, c.Bridges.Count);
            Bridge back = c.Bridges[0];
            Assert.AreEqual(b.Id, back.Id);
            Assert.AreEqual(b.Nx0, back.Nx0);
            Assert.AreEqual(b.Nx1, back.Nx1);
            Assert.AreEqual(b.TopNy, back.TopNy);
            Assert.AreEqual(b.PaidCents, back.PaidCents);
            Assert.AreEqual(DeckCells(a, b), DeckCells(c, back), "the planks came back with the chunks");
            Assert.IsTrue(c.Mining.IsProtected(3600, -605), "and stay protected");
            Assert.IsTrue(c.Nav.HasFloor(360, -60));
            Assert.AreEqual(b.Id + 1, c.NextBridgeId);
            // A save from before bridges (no list at all) loads with none.
            string old = JsonUtility.ToJson(without).Replace("\"bridges\":[],", "");
            Assert.IsFalse(old.Contains("\"bridges\""));
            SaveData oldData = JsonUtility.FromJson<SaveData>(old);
            GameWorld d = new GameWorld(TestWorlds.Load(), (ulong)oldData.seed);
            d.Terrain.UseBackgroundThreads = false;
            d.NewGame();
            SaveSystem.Apply(d, oldData);
            Assert.AreEqual(0, d.Bridges.Count);
            Assert.IsFalse(d.Mining.IsProtected(3600, -605));
        }
    }
}
