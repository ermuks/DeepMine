using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Facility foundations: the ground under HQ, the terminal and every outpost cannot be dug, comes back where it is
    /// missing (old saves, removed lifts), and lets an outpost stand on rough or missing floor.
    /// </summary>
    public class FoundationTests
    {
        private static long FoundationSolid(GameWorld w, Facility f)
        {
            long x0;
            long y0;
            long x1;
            long y1;
            w.FoundationRect(f.kind, f.x, f.y, f.halfWidth, out x0, out y0, out x1, out y1);
            return TestWorlds.SolidCount(w, x0, y0, x1, y1);
        }

        private static long FoundationArea(GameWorld w, Facility f)
        {
            long x0;
            long y0;
            long x1;
            long y1;
            w.FoundationRect(f.kind, f.x, f.y, f.halfWidth, out x0, out y0, out x1, out y1);
            return (x1 - x0 + 1) * (y1 - y0 + 1);
        }

        [Test]
        public void NobodyDigsTheGroundUnderHQ()
        {
            GameWorld w = TestWorlds.New();
            Facility hq = w.Facilities.HQ;
            long before = FoundationSolid(w, hq);
            Assert.AreEqual(FoundationArea(w, hq), before, "pristine ground under HQ");
            Assert.IsTrue(w.IsProtectedCell(0, -1));
            Assert.IsTrue(w.IsProtectedCell(0, -60));
            Assert.IsFalse(w.IsProtectedCell(0, -61), "below the foundation the ground is ordinary");
            Assert.IsFalse(w.IsProtectedCell(900, -1), "away from the camp the ground is ordinary");
            // The biggest strike there is, straight into the foundation, with all the power in the world.
            Backpack bag = new Backpack(w.Defs.Materials.Count, long.MaxValue / 4);
            StrikeResult result = new StrikeResult(w.Defs.Materials.Count);
            MiningShape shape = MiningShape.Make(MiningShapeType.Square, 97, 97, 0, -30, 1f, 0f);
            w.Mining.Strike(shape, int.MaxValue, bag, result);
            Assert.AreEqual(before, FoundationSolid(w, hq), "a strike takes nothing of the foundation");
            Assert.Greater(result.Removed, 0, "the ground below it is dug as usual");
            // The clean-up after a strike must not take it either (a foundation over a pit is thin and looks loose).
            DebugWorldTools.Carve(w, -8.0, -6.0, 8.0, -0.6);
            long kept = FoundationSolid(w, hq);
            w.Mining.Sweep(-300, -70, 300, -50, int.MaxValue, bag);
            w.Mining.Sweep(-300, -70, 300, -50, int.MaxValue, null);
            Assert.AreEqual(kept, FoundationSolid(w, hq), "a sweep takes nothing of the foundation");
        }

        [Test]
        public void PlayerDigCommandLeavesTheFoundationAlone()
        {
            GameWorld w = TestWorlds.New();
            Facility hq = w.Facilities.HQ;
            long before = FoundationSolid(w, hq);
            w.Player.IssueDig(w, 0.0, -0.3);
            TestWorlds.Run(w, 20f, 1f / 30f);
            Assert.AreEqual(before, FoundationSolid(w, hq));
            Assert.AreEqual(0, w.Player.PendingCount, "the command ends instead of swinging at the foundation forever");
        }

        [Test]
        public void UnderminedCampIsRepairedOnLoad()
        {
            GameWorld w = TestWorlds.New();
            w.Recruitment.Unlocked = true;
            Facility hq = w.Facilities.HQ;
            // The whole ground under the camp is gone (a save made before foundations existed).
            DebugWorldTools.Carve(w, -14.0, -5.0, 6.0, 0.0);
            Assert.AreEqual(0, FoundationSolid(w, hq));
            SaveData save = SaveSystem.Capture(w, new SettingsSave());
            GameWorld w2 = new GameWorld(TestWorlds.Load(), 12345);
            w2.Terrain.UseBackgroundThreads = false;
            w2.NewGame();
            SaveSystem.Apply(w2, save);
            Facility hq2 = w2.Facilities.HQ;
            Assert.AreEqual(FoundationArea(w2, hq2), FoundationSolid(w2, hq2), "the foundation is back");
            Assert.Greater(w2.FoundationCellsRestored, 0);
            Assert.AreEqual(0, TestWorlds.SolidCount(w2, -1000, -400, -500, -100), "the rest of the pit stays dug");
            // The player stands on something and HQ can be reached again.
            int nx;
            int ny;
            w2.Nav.NodeOfFoot(w2.Player.Motor.X, w2.Player.Motor.Y, out nx, out ny);
            Assert.IsTrue(w2.Nav.IsValidNode(nx, ny));
            w2.PlaceAtHQ(w2.Player);
            PathQuery q = w2.NewSalePointQuery(w2.Player, null, 7);
            w2.Paths.Submit(q);
            Assert.IsTrue(TestWorlds.RunUntil(w2, () => q.IsDone, 20f));
            Assert.AreEqual(QueryStatus.Succeeded, q.Status, "the sale point is reachable from the rescue spot");
            // Loading it again changes nothing more.
            long again = w2.RestoreFoundations();
            Assert.AreEqual(0, again);
        }

        [Test]
        public void OutpostStandsOnRoughOrMissingFloor()
        {
            GameWorld w = TestWorlds.New();
            w.Upgrades.SetLevel("build.outpost", 1);
            w.Wallet.Set(100000000, 0, 0);
            // A cave whose floor is a narrow ledge with a pit on both sides under the room. The cave floor to the left of the
            // room stays: an outpost needs ground beside it to walk in on (PlanOutpost refuses build.no_landing otherwise).
            DebugWorldTools.Carve(w, 30.0, -12.0, 40.0, -8.0);
            DebugWorldTools.Carve(w, 33.7, -16.0, 34.6, -12.0);
            DebugWorldTools.Carve(w, 35.4, -16.0, 40.0, -12.0);
            OutpostPlan plan = w.PlanOutpost(new WorldPoint(35.0, -11.0));
            Assert.IsTrue(plan.Valid, plan.ReasonKey);
            Assert.AreEqual(0, plan.DigNavCells, "the cave is open: nothing to dig");
            Facility f = w.BuildOutpost(plan);
            Assert.IsNotNull(f);
            Assert.AreEqual(FoundationArea(w, f), FoundationSolid(w, f), "the outpost made its own floor over the pits");
            int nx;
            int ny;
            w.Nav.NodeOfFoot(f.x - 1.0, f.y, out nx, out ny);
            Assert.IsTrue(w.Nav.HasFloor(nx, ny), "its floor can be stood on to the left");
            w.Nav.NodeOfFoot(f.x + 0.8, f.y, out nx, out ny);
            Assert.IsTrue(w.Nav.HasFloor(nx, ny), "and to the right");

            // Ground in the way is dug out for a fee that demolition does not refund.
            DebugWorldTools.Carve(w, 60.0, -12.0, 62.0, -10.6);
            OutpostPlan tight = w.PlanOutpost(new WorldPoint(61.0, -11.0));
            Assert.IsTrue(tight.Valid, tight.ReasonKey);
            Assert.Greater(tight.DigNavCells, 0);
            Assert.AreEqual(tight.DigNavCells * w.Defs.Balance.liftDigCostPerNavCellCents, tight.DigCost);
            Assert.AreEqual(w.Defs.Balance.outpostCostCents + tight.DigCost, tight.Cost);
            System.Numerics.BigInteger money = w.Wallet.BalanceCents;
            Facility g = w.BuildOutpost(tight);
            Assert.IsNotNull(g);
            Assert.AreEqual(money - tight.Cost, w.Wallet.BalanceCents);
            BalanceData b = w.Defs.Balance;
            Assert.AreEqual(0, TestWorlds.SolidCount(w, DMath.CellOfMeters(g.x - b.outpostWidthMeters * 0.5), DMath.CellOfMeters(g.y),
                DMath.CellOfMeters(g.x + b.outpostWidthMeters * 0.5) - 1, DMath.CellOfMeters(g.y + b.outpostHeightMeters) - 1), "its space is dug out");
            // Too close to it (their foundations would run into each other): refused.
            OutpostPlan beside = w.PlanOutpost(new WorldPoint(g.x + 2.9, g.y + 0.5));
            Assert.IsFalse(beside.Valid && System.Math.Abs(beside.X - g.x) < 2.8 + 1e-6, "no outpost inside another one's foundation");
            w.DemolishOutpost(g);
            Assert.AreEqual(money - tight.DigCost, w.Wallet.BalanceCents);
            Assert.AreEqual(0, FoundationSolid(w, g), "the foundation goes with the building: ground put back for free is never left to be mined");
            Assert.AreEqual(FoundationArea(w, f), FoundationSolid(w, f), "the other outpost keeps its own");
            Assert.IsFalse(w.IsProtectedCell(DMath.CellOfMeters(g.x), DMath.CellOfMeters(g.y) - 1), "a demolished outpost protects nothing");
        }
    }
}
