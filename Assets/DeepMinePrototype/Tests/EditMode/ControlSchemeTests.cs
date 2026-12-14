using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// The select / area controls and the bought instant return, checked at the level of their functions: no window, no
    /// mouse. What the real buttons do with these functions is checked by the -dmInputRun build run.
    /// </summary>
    public class ControlSchemeTests
    {
        [Test]
        public void APressIsAClickUntilItHasMovedSixPixels()
        {
            PointerGesture g = new PointerGesture();
            g.Begin(new Vector2(100f, 100f));
            Assert.AreEqual(Vector2.zero, g.Move(new Vector2(103f, 102f)), "a few pixels of hand tremor move nothing");
            Assert.IsFalse(g.Dragging);
            Assert.IsTrue(g.End(), "released without a drag: a click");
            Assert.IsFalse(g.Active);

            g.Begin(new Vector2(100f, 100f));
            Assert.AreEqual(Vector2.zero, g.Move(new Vector2(104f, 100f)));
            Vector2 first = g.Move(new Vector2(110f, 100f));
            Assert.IsTrue(g.Dragging);
            Assert.AreEqual(new Vector2(10f, 0f), first, "the drag starts with the whole way from the press, so the ground stays under the pointer");
            Assert.AreEqual(new Vector2(-9f, 5f), g.Move(new Vector2(101f, 105f)), "coming back near the start is still a drag");
            Assert.IsFalse(g.End(), "a drag never ends as a click");

            Assert.AreEqual(Vector2.zero, g.Move(new Vector2(500f, 500f)), "no press, no movement");
            Assert.IsFalse(g.End());
            g.Begin(new Vector2(0f, 0f));
            g.Cancel();
            Assert.IsFalse(g.End(), "a cancelled press is not a click");
        }

        [Test]
        public void TheCampPictureHoldsTheCameraOnlyWhileItFitsAndTheMinerIsInIt()
        {
            const double min = -3.8;
            const double max = 7.8;
            double tx;
            double ty;
            CameraController.FollowTarget(5.4, 0.0, 0.9, min, max, 12.8, 7.2, out tx, out ty);
            Assert.AreEqual(2.0, tx, 1e-9, "on the surface inside the camp the view rests on the middle of the camp");
            Assert.AreEqual((0.5 - CameraController.GroundLineFraction) * 7.2, ty, 1e-9);
            CameraController.FollowTarget(-2.0, 0.0, 0.9, min, max, 12.8, 7.2, out tx, out ty);
            Assert.AreEqual(2.0, tx, 1e-9, "anywhere in the camp gives the same picture: walking to the sale bay does not move it");

            CameraController.FollowTarget(5.4, 0.0, 0.9, min, max, 9.6, 5.4, out tx, out ty);
            Assert.AreEqual(5.4, tx, 1e-9, "a view too narrow for the camp follows the miner");
            Assert.AreEqual(0.9, ty, 1e-9);

            CameraController.FollowTarget(6.0, -0.3 - CameraController.CampBlendMeters, 0.9, min, max, 12.8, 7.2, out tx, out ty);
            Assert.AreEqual(6.0, tx, 1e-9, "dug in deep enough, the view is on the miner");
            Assert.AreEqual(-0.3 - CameraController.CampBlendMeters + 0.9, ty, 1e-9);
            CameraController.FollowTarget(max + CameraController.CampBlendMeters + 1.0, 0.0, 0.9, min, max, 12.8, 7.2, out tx, out ty);
            Assert.AreEqual(max + CameraController.CampBlendMeters + 1.0, tx, 1e-9, "walked away from the camp, the view is on the miner");

            double lastX = 2.0;
            for (int i = 1; i <= 30; i++)
            {
                CameraController.FollowTarget(6.0, -0.3 - i * 0.1, 0.9, min, max, 12.8, 7.2, out tx, out ty);
                Assert.GreaterOrEqual(tx, lastX - 1e-9, "the view slides toward the miner as they dig down, never back");
                Assert.Less(tx - lastX, 0.5, "and never jumps");
                lastX = tx;
            }
        }

        [Test]
        public void ANewMineOpensOnTheClosestZoomThatShowsTheWholeCamp()
        {
            float[] levels = { 6f, 4f, 3f, 2f, 1f, 0.5f, 0.25f };
            const float frame = 11.6f;
            Assert.AreEqual(4, CameraController.DefaultZoomIndexFor(1920, frame, levels, 3), "1920 wide: 2 px per cm shows only 9.6 m, 1 px per cm shows 19.2 m");
            Assert.AreEqual(3, CameraController.DefaultZoomIndexFor(2560, frame, levels, 3), "2560 wide: 2 px per cm shows 12.8 m");
            Assert.AreEqual(2, CameraController.DefaultZoomIndexFor(3840, frame, levels, 3));
            Assert.AreEqual(4, CameraController.DefaultZoomIndexFor(1280, frame, levels, 3));
            Assert.AreEqual(3, CameraController.DefaultZoomIndexFor(1920, 0f, levels, 3), "no camp to frame: the data default");
            GameWorld w = TestWorlds.New();
            Assert.AreEqual(4, w.Defs.Balance.defaultZoomIndex);
        }

        [Test]
        public void InstantReturnIsBoughtBringsTheMinerHomeWithTheBackpackAndHasNoWaitingTime()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            UpgradeDef def = w.Defs.GetUpgrade("player.recall");
            Assert.IsNotNull(def, "the instant return is an upgrade in the data");
            Assert.AreEqual("Player", def.category);
            Assert.Greater(w.Upgrades.NextCost(def), 0);
            TestWorlds.PlaceAt(w, p, 14.0, 0.0);
            double awayX = p.Motor.X;
            Assert.AreEqual(RecallResult.Locked, w.TryRecallPlayer());
            Assert.AreEqual(awayX, p.Motor.X, 1e-9, "not bought: nothing happens");

            w.Wallet.Earn(100000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.recall"));
            w.ApplyAllStats();
            Assert.IsTrue(p.RecallUnlocked);
            long massBefore = p.Backpack.MassGrams;
            Assert.AreEqual(RecallResult.Done, w.TryRecallPlayer());
            Facility hq = w.Facilities.HQ;
            Assert.Less(System.Math.Abs(p.Motor.X - hq.x), 1.5, "at the camp");
            Assert.AreEqual(0.0, p.Motor.Y, 1e-6);
            Assert.AreEqual(massBefore, p.Backpack.MassGrams, "the backpack is as it was");
            Assert.IsNotNull(w.Facilities.SalePointAtFoot(p.Motor.X, p.Motor.Y), "and the miner stands where the backpack can be sold");

            double homeX = p.Motor.X;
            double homeY = p.Motor.Y;
            long sales = w.Sales.SalesCount;
            for (int i = 0; i < 20; i++)
            {
                Assert.AreEqual(RecallResult.AtCamp, w.TryRecallPlayer(), "pressed again while standing there: nothing to do");
                w.Tick(1f / 60f);
            }
            Assert.AreEqual(homeX, p.Motor.X, 1e-9, "pressing it over and over moves nothing");
            Assert.AreEqual(homeY, p.Motor.Y, 1e-9);
            Assert.AreEqual(1, w.RecallsUsed, "and counts once");
            Assert.AreEqual(sales, w.Sales.SalesCount, "the return itself sells nothing");
            Assert.AreEqual(massBefore, p.Backpack.MassGrams);

            // No waiting time: away again, and it works at once.
            TestWorlds.PlaceAt(w, p, 14.0, 0.0);
            Assert.AreEqual(RecallResult.Done, w.TryRecallPlayer());
            Assert.AreEqual(2, w.RecallsUsed);
            Assert.Less(System.Math.Abs(p.Motor.X - hq.x), 1.5);
        }

        [Test]
        public void InstantReturnWaitsForASaleBeingUnloaded()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            w.Wallet.Earn(100000000L);
            Assert.IsTrue(DebugWorldTools.BuyWithChain(w, "player.recall"));
            w.ApplyAllStats();
            TestWorlds.PlaceAt(w, p, 14.0, 0.0);
            p.UnloadTimer = 0.5f;
            double x = p.Motor.X;
            Assert.AreEqual(RecallResult.Busy, w.TryRecallPlayer(), "a sale in progress finishes first");
            Assert.AreEqual(x, p.Motor.X, 1e-9);
            Assert.AreEqual(0, w.RecallsUsed);
        }

        [Test]
        public void ARouteStillBeingSearchedWhenTheMinerReturnsIsDroppedForGood()
        {
            GameWorld w = TestWorlds.New();
            PlayerAgent p = w.Player;
            w.Upgrades.SetLevel("player.recall", 1);
            w.ApplyAllStats();
            TestWorlds.PlaceAt(w, p, 12.0, 0.0);
            // The order is given and the return follows before the route search has had a single tick.
            p.IssueMove(w, 40.0, 0.5);
            w.Tick(1f / 60f);
            Assert.IsNotNull(p.Current, "the move order is under way");
            PathQuery query = p.Current.Query;
            Assert.AreEqual(RecallResult.Done, w.TryRecallPlayer());
            Assert.IsNull(p.Current);
            Assert.AreEqual(0, p.Queue.Count);
            double homeX = p.Motor.X;
            double homeY = p.Motor.Y;
            TestWorlds.Run(w, 5f);
            Assert.AreEqual(homeX, p.Motor.X, 1e-9, "whatever the old search found later, nobody walks it");
            Assert.AreEqual(homeY, p.Motor.Y, 1e-9);
            Assert.IsNull(p.Current);
            Assert.AreEqual(MotorMode.Idle, p.Motor.Mode);
            if (query != null)
            {
                Assert.IsTrue(query.Status == QueryStatus.Cancelled || query.Status == QueryStatus.Succeeded || query.Status == QueryStatus.Failed, "the old search is over one way or another");
            }

            // The same with a walk already begun: the miner is on the way when the return is pressed.
            TestWorlds.PlaceAt(w, p, 12.0, 0.0);
            p.IssueMove(w, 30.0, 0.5);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.Mode == MotorMode.Moving, 5f), "walking");
            Assert.AreEqual(RecallResult.Done, w.TryRecallPlayer());
            homeX = p.Motor.X;
            TestWorlds.Run(w, 3f);
            Assert.AreEqual(homeX, p.Motor.X, 1e-9, "the walk that was under way does not continue from the camp");

            // And a new order given right after the return starts from the camp.
            p.IssueMove(w, homeX + 3.0, 0.5);
            Assert.IsTrue(TestWorlds.RunUntil(w, () => p.Motor.X > homeX + 2.0, 20f), "a new order is carried out from where the miner now stands");
        }

        [Test]
        public void SurfaceLampsAreOffInDaylightAndFullyOnAtNight()
        {
            Assert.AreEqual(0f, FacilityRenderer.NightLamp(1f));
            Assert.AreEqual(0f, FacilityRenderer.NightLamp(0.6f));
            Assert.AreEqual(1f, FacilityRenderer.NightLamp(0.2f));
            Assert.AreEqual(1f, FacilityRenderer.NightLamp(0f));
            float last = 0f;
            for (float d = 0.6f; d >= 0.2f; d -= 0.02f)
            {
                float v = FacilityRenderer.NightLamp(d);
                Assert.GreaterOrEqual(v, last, "they come on steadily through dusk");
                last = v;
            }
        }

        [Test]
        public void AWorkAreaIsSetAndTakenAwayPerWorker()
        {
            GameWorld w = TestWorlds.New();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 6.0, 0.0);
            WorkerAgent b = DebugWorldTools.SpawnWorker(w, 7.0, 0.0);
            w.Crew.SetZone(a, 900, -300, 500, -50);
            Assert.IsTrue(a.HasZone);
            Assert.IsFalse(b.HasZone, "only the worker the area was drawn for");
            Assert.AreEqual(500, a.ZoneMinX, "the corners may be dragged in any order");
            Assert.AreEqual(900, a.ZoneMaxX);
            Assert.AreEqual(-300, a.ZoneMinY);
            Assert.AreEqual(WorkOrderMode.Zone, a.Order);
            w.Crew.SetOrder(a, WorkOrderMode.Auto);
            Assert.IsFalse(a.HasZone, "clearing the area puts the worker back on their own choice of ground");
        }
    }
}
