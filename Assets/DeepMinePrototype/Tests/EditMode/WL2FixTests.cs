using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>W-L2 fix round: one test per High finding of the review that logic alone can show (H-1, H-3, H1).</summary>
    public class WL2FixTests
    {
        private static TutorialFacts Facts(bool dug, bool sold, bool upgraded, bool unlocked, bool hired)
        {
            TutorialFacts f = new TutorialFacts();
            f.Dug = dug;
            f.Sold = sold;
            f.Upgraded = upgraded;
            f.HireUnlocked = unlocked;
            f.Hired = hired;
            return f;
        }

        /// <summary>
        /// H-1. A player who never touches A, D or Space: the miner walks by right-click orders. The walk step ends by
        /// the distance walked, the jump step by the first dug cell, and every later step by its own fact.
        /// </summary>
        [Test]
        public void TheTutorialIsFinishedWithTheMouseAlone()
        {
            TutorialController t = new TutorialController();
            t.Start();
            TutorialFacts none = Facts(false, false, false, false, false);
            Assert.IsFalse(t.Advance(none));
            // The order walks him to the rock (no key held, no jump).
            t.NoteMoved(0.7);
            Assert.IsTrue(t.Advance(none));
            Assert.AreEqual(TutorialController.Dig, t.Step, "walked, nothing dug yet: the dig is shown (the jump step is passed over)");
            Assert.IsTrue(t.Advance(Facts(true, false, false, false, false)));
            Assert.AreEqual(TutorialController.Sell, t.Step, "the first dug cell passes the dig");
            Assert.IsTrue(t.Advance(Facts(true, true, false, false, false)));
            Assert.AreEqual(TutorialController.Upgrade, t.Step);
            Assert.IsTrue(t.Advance(Facts(true, true, true, false, false)));
            Assert.AreEqual(TutorialController.Unlock, t.Step);
            Assert.IsTrue(t.Advance(Facts(true, true, true, true, false)));
            Assert.AreEqual(TutorialController.Hire, t.Step);
            Assert.IsTrue(t.Advance(Facts(true, true, true, true, true)));
            Assert.AreEqual(TutorialController.Deploy, t.Step);
            t.NoteDeployed();
            Assert.IsTrue(t.Advance(Facts(true, true, true, true, true)));
            Assert.AreEqual(-1, t.Step, "over, without A, D or Space");
        }

        /// <summary>H-1. He dug the cell beside him without a step: the walk step waits for the walk to the sale point, then all four pass at once.</summary>
        [Test]
        public void DiggingWithoutWalkingWaitsOnlyForTheFirstWalk()
        {
            TutorialController t = new TutorialController();
            t.Start();
            TutorialFacts dug = Facts(true, false, false, false, false);
            Assert.IsFalse(t.Advance(dug), "not walked yet");
            t.NoteMoved(0.5);
            Assert.IsTrue(t.Advance(dug));
            Assert.AreEqual(TutorialController.Sell, t.Step);
        }

        /// <summary>H-1, changed: nobody jumps any more (the right button walks, the wall is climbed), so the jump step is passed over at once.</summary>
        [Test]
        public void TheJumpStepIsPassedOver()
        {
            TutorialController t = new TutorialController();
            t.Start();
            t.NoteMoved(3.0);
            TutorialFacts none = Facts(false, false, false, false, false);
            Assert.IsTrue(t.Advance(none));
            Assert.AreEqual(TutorialController.Dig, t.Step);
        }

        /// <summary>
        /// H-3. The three positions of "camera follow" are three cameras: walking at 10/9 m/s the view trails by the dead
        /// zone (1 % of 9.6 m = 0.096 m) plus v / k: 0.3738 m loose (k 4), 0.2349 m normal (k 8), 0.1886 m tight (k 12).
        /// The damping is the one the camera controller hands over every frame (DeviceSettings.FollowDampingNow).
        /// </summary>
        [Test]
        public void EachCameraFollowSettingGivesItsOwnLag()
        {
            double[] lag = new double[3];
            double[] expected = { 0.096 + (10.0 / 9.0) / 4.0, 0.096 + (10.0 / 9.0) / 8.0, 0.096 + (10.0 / 9.0) / 12.0 };
            try
            {
                for (int s = 0; s < 3; s++)
                {
                    DeviceSettings.Reset();
                    DeviceSettings.CameraFollow = s;
                    FollowCameraInput i = new FollowCameraInput();
                    i.ViewWidth = 9.6;
                    i.ViewHeight = 5.4;
                    i.HalfBody = 0.6;
                    i.HalfWidth = 0.2;
                    i.Facing = 1;
                    i.Damping = DeviceSettings.FollowDampingNow;
                    FollowCamera cam = new FollowCamera();
                    cam.Snap(in i);
                    double still = cam.OutX - i.X;
                    for (int f = 0; f < 60 * 20; f++)
                    {
                        i.X += (10.0 / 9.0) / 60.0;
                        cam.Step(in i, 1f / 60f);
                    }
                    // What the view is behind where it would stand were the miner still, facing the same way.
                    FollowCamera rest = new FollowCamera();
                    rest.Snap(in i);
                    lag[s] = (rest.OutX - i.X) - (cam.OutX - i.X);
                    Assert.AreEqual(0.0, still - (rest.OutX - i.X), 1e-9, "the resting frame does not depend on where he is");
                }
            }
            finally
            {
                DeviceSettings.Reset();
            }
            string report = "loose " + lag[0].ToString("0.0000") + " normal " + lag[1].ToString("0.0000") + " tight " + lag[2].ToString("0.0000");
            UnityEngine.Debug.Log("[WL2Fix] camera follow lag (m): " + report);
            Assert.Greater(lag[0], lag[1] + 0.05, report);
            Assert.Greater(lag[1], lag[2] + 0.02, report);
            for (int s = 0; s < 3; s++)
            {
                Assert.AreEqual(expected[s], lag[s], 0.005, "setting " + s + ": " + report);
            }
        }

        /// <summary>H1. A search that ran out of budget knows nothing; only one that ended under it says "no way back".</summary>
        [Test]
        public void ASearchCutAtItsBudgetIsNotNoWayBack()
        {
            PathQuery q = new PathQuery();
            q.MaxNodes = 4096;
            q.Status = QueryStatus.Failed;
            q.Expanded = 4096;
            Assert.AreEqual(DeployVerdict.Pending, DeployRules.Answer(q), "cut at the budget");
            q.Expanded = 5000;
            Assert.AreEqual(DeployVerdict.Pending, DeployRules.Answer(q), "over it (a rebuilt region counts in one piece)");
            q.Expanded = 310;
            Assert.AreEqual(DeployVerdict.NoReturn, DeployRules.Answer(q), "everything reachable was looked at");
            q.Status = QueryStatus.Succeeded;
            Assert.AreEqual(DeployVerdict.Valid, DeployRules.Answer(q));
        }

        /// <summary>
        /// H1. Held over a far place for longer than the hover's patience: the mark stays "not known" (never "no way
        /// back"), stays so on later frames without a new search, and the drop there puts the worker down.
        /// </summary>
        [Test]
        public void AFarPlaceHeldForLongIsStillDroppedOn()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7301);
            for (double x = -10.0; x <= 1300.0; x += 0.25)
            {
                w.Terrain.GetMaterial((long)(x * 100), -1);
            }
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, w.Defs.Progression.MaxLevel);
            DeployRules rules = new DeployRules();
            rules.Hover(w, a, 900.0, 0.02, null, 100.0);
            DeployVerdict held = rules.Hover(w, a, 900.0, 0.02, null, 100.0 + DeployRules.HoverPatience + 0.01);
            Assert.AreEqual(DeployVerdict.Pending, held, "the 4,096-node search was cut: not known");
            long searches = rules.ReturnSearches;
            for (int f = 0; f < 120; f++)
            {
                Assert.AreEqual(DeployVerdict.Pending, rules.Hover(w, a, 900.0, 0.02, null, 101.0 + f / 60.0));
            }
            Assert.AreEqual(searches, rules.ReturnSearches, "the answer is kept: two seconds of holding start no search");
            // DragDeploy.TickWorld hands Pending and NoReturn to the drop; the release rule itself is unchanged.
            Assert.AreEqual(DeployRelease.Drop, DeployRules.Release(true, false, false, DeployVerdict.Valid));
            Assert.AreEqual(DeployVerdict.Valid, rules.Drop(w, a, 900.0, 0.02, null), "the drop's own search finds the way home");
            Assert.AreEqual(900.0, a.Motor.X, 0.15);
        }

        /// <summary>H1. A sealed room is still refused, by the hover and by the drop: the fix did not turn "none" into "not known".</summary>
        [Test]
        public void ASealedRoomIsStillNoWayBack()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7309);
            for (double x = -60.0; x <= 40.0; x += 0.25)
            {
                w.Terrain.GetMaterial((long)(x * 100), -1);
            }
            w.Excavate(-3200, -1200, -2800, -960);
            w.Nav.Refresh();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, w.Defs.Progression.MaxLevel);
            DeployRules rules = new DeployRules();
            DeployVerdict ground = rules.Ground(w, a, -30.0, -11.95, null);
            Assert.AreEqual(DeployVerdict.Valid, ground, "the room's floor can be stood on");
            rules.Hover(w, a, -30.0, -11.95, null, 100.0);
            Assert.AreEqual(DeployVerdict.NoReturn, rules.Hover(w, a, -30.0, -11.95, null, 100.0 + DeployRules.HoverPatience + 0.01));
            Assert.AreEqual(DeployVerdict.NoReturn, rules.Drop(w, a, -30.0, -11.95, null));
        }
    }
}
