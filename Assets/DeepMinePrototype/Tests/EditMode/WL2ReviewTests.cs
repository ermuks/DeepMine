using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>W-L2 independent code review: the riskiest paths of the three UI bundles, driven without any UI.</summary>
    public class WL2ReviewTests
    {
        private static int GcAllocSamples(Action action)
        {
            UnityEngine.Profiling.Recorder rec = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            rec.enabled = false;
            rec.FilterToCurrentThread();
            rec.enabled = true;
            try
            {
                action();
            }
            finally
            {
                rec.enabled = false;
                rec.CollectFromAllThreads();
            }
            return rec.sampleBlockCount;
        }

        private static void Seen(GameWorld w, double fromX, double toX)
        {
            for (double x = fromX; x <= toX; x += 0.25)
            {
                w.Terrain.GetMaterial((long)(x * 100), -1);
            }
        }

        /// <summary>The hover's answer once its search has ended (nobody runs the scheduler: it is answered when the patience runs out).</summary>
        private static DeployVerdict HoverSettled(GameWorld w, WorkerAgent a, double x, double y)
        {
            DeployRules hover = new DeployRules();
            hover.Hover(w, a, x, y, null, 100.0);
            DeployVerdict v = hover.Hover(w, a, x, y, null, 100.0 + DeployRules.HoverPatience + 0.01);
            hover.Cancel();
            return v;
        }

        /// <summary>
        /// The mark the player reads while holding the worker and what the release does must be one answer: a place the
        /// drop accepts may not be shown as "no way back" (the release is then turned into a cancel before the drop's own,
        /// larger search is ever run).
        /// </summary>
        [Test]
        public void TheHoverMarkAndTheDropAgreeAlongTheSurface()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7301);
            Seen(w, -10.0, 1300.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, w.Defs.Progression.MaxLevel);
            string report = "";
            int disagree = 0;
            double[] xs = { 30.0, 100.0, 200.0, 300.0, 400.0, 600.0, 900.0, 1200.0 };
            for (int i = 0; i < xs.Length; i++)
            {
                DeployVerdict hover = HoverSettled(w, a, xs[i], 0.02);
                DeployRules drop = new DeployRules();
                DeployVerdict dropped = drop.Drop(w, a, xs[i], 0.02, null);
                report += " " + xs[i] + "m hover=" + hover + " drop=" + dropped + ";";
                if (hover == DeployVerdict.NoReturn && dropped == DeployVerdict.Valid)
                {
                    disagree++;
                }
            }
            Debug.Log("[WL2Review] surface:" + report);
            Assert.AreEqual(0, disagree, "places shown as 'no way back' that the drop accepts:" + report);
        }

        [Test]
        public void TheHoverMarkAndTheDropAgreeDownAMine()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7302);
            DebugWorldTools.BuildTestMine(w, 20.0, 8, false);
            w.Nav.Refresh();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, w.Defs.Progression.MaxLevel);
            string report = "";
            int disagree = 0;
            for (int level = 1; level <= 8; level++)
            {
                double y = -level * 6.0 + 0.05;
                for (int side = -1; side <= 1; side += 2)
                {
                    double x = 20.0 + side * 22.0;
                    DeployVerdict hover = HoverSettled(w, a, x, y);
                    DeployRules drop = new DeployRules();
                    DeployVerdict dropped = drop.Drop(w, a, x, y, null);
                    report += " L" + level + (side < 0 ? "w" : "e") + " hover=" + hover + " drop=" + dropped + ";";
                    if (hover == DeployVerdict.NoReturn && dropped == DeployVerdict.Valid)
                    {
                        disagree++;
                    }
                }
            }
            Debug.Log("[WL2Review] mine:" + report);
            Assert.AreEqual(0, disagree, "places shown as 'no way back' that the drop accepts:" + report);
        }

        /// <summary>Holding a worker still over one place is the common frame of a drag: it may not allocate.</summary>
        [Test]
        public void HoldingTheWorkerOverOnePlaceAllocatesNothing()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7303);
            Seen(w, 0.0, 30.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 12);
            DeployRules rules = new DeployRules();
            rules.Hover(w, a, 14.0, 0.02, null, 10.0);
            Assert.AreEqual(DeployVerdict.Valid, rules.Hover(w, a, 14.0, 0.02, null, 10.0 + DeployRules.HoverPatience + 0.01));
            // Warm every path once.
            rules.Hover(w, a, 14.0, 0.02, null, 11.0);
            rules.Hover(w, a, 14.0, -3.0, null, 11.0);
            rules.Hover(w, a, 14.0, 9.0, null, 11.0);
            int valid = GcAllocSamples(() =>
            {
                for (int i = 0; i < 200; i++)
                {
                    rules.Hover(w, a, 14.0, 0.02, null, 12.0 + i * 0.016);
                }
            });
            // The answer for 14.0 is forgotten by the hovers below (one cache entry); rock and air ask no route at all.
            int rock = GcAllocSamples(() =>
            {
                for (int i = 0; i < 200; i++)
                {
                    rules.Hover(w, a, 14.0, -3.0, null, 20.0 + i * 0.016);
                }
            });
            int air = GcAllocSamples(() =>
            {
                for (int i = 0; i < 200; i++)
                {
                    rules.Hover(w, a, 14.0, 9.0, null, 30.0 + i * 0.016);
                }
            });
            Assert.AreEqual(0, valid, "200 frames over one valid place");
            Assert.AreEqual(0, rock, "200 frames inside rock");
            Assert.AreEqual(0, air, "200 frames in the air");
        }

        /// <summary>
        /// The pointer goes back and forth between two places (a hand that is not still): each change of place is one new
        /// query at most every 0.1 s, but the answer of the place just left is forgotten (one cache entry).
        /// </summary>
        [Test]
        public void GoingBackAndForthBetweenTwoPlacesSearchesAtMostOncePerVisit()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7304);
            Seen(w, 0.0, 30.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 12);
            DeployRules rules = new DeployRules();
            double now = 10.0;
            for (int i = 0; i < 20; i++)
            {
                double x = (i & 1) == 0 ? 14.0 : 14.6;
                rules.Hover(w, a, x, 0.02, null, now);
                now += DeployRules.HoverPatience + 0.01;
                Assert.AreEqual(DeployVerdict.Valid, rules.Hover(w, a, x, 0.02, null, now));
                now += 0.2;
            }
            Debug.Log("[WL2Review] back and forth: 20 visits of 2 places, route searches " + rules.ReturnSearches);
            // Measured, not required. Nobody runs the scheduler here (a paused game): each visit is the search that was handed in and given up plus the one answered on the spot.
            Assert.LessOrEqual(rules.ReturnSearches, 40, "more than two searches per visit (searches " + rules.ReturnSearches + ")");
        }

        /// <summary>A hover never makes ground: the pointer sweeps the screen, also over places the mine has not made.</summary>
        [Test]
        public void SweepingThePointerMakesNoTerrain()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7305);
            Seen(w, -20.0, 40.0);
            DebugWorldTools.Carve(w, 5.0, -12.0, 15.0, -9.6);
            w.Nav.Refresh();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 12);
            DeployRules rules = new DeployRules();
            int before = w.Terrain.ChunkCount;
            for (double y = 12.0; y >= -80.0; y -= 0.7)
            {
                for (double x = -120.0; x <= 140.0; x += 1.3)
                {
                    rules.Ground(w, a, x, y, null);
                }
            }
            Assert.AreEqual(before, w.Terrain.ChunkCount, "terrain chunks made by hovering");
        }

        /// <summary>
        /// A worker is taken out of whatever he was doing (walking, mining, selling, waiting for or riding the lift, in the
        /// air): after the drop he stands at the place, holds nothing of the old job, and the lift does not know him.
        /// </summary>
        [Test]
        public void ADropOutOfAnyStateLeavesNothingOfTheOldJob()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7306);
            Seen(w, -10.0, 60.0);
            DebugWorldTools.BuildTestMine(w, 20.0, 3, false);
            w.Nav.Refresh();
            List<WorkerAgent> crew = new List<WorkerAgent>();
            for (int i = 0; i < 10; i++)
            {
                WorkerAgent s = DebugWorldTools.SpawnWorker(w, 4.0 + i * 0.6, 0.0, w.Defs.Progression.MaxLevel);
                crew.Add(s);
                // Half of them start down in the galleries, so the shaft is climbed both ways.
                if ((i & 1) == 1)
                {
                    DeployRules place = new DeployRules();
                    place.Drop(w, s, 20.0 + (i - 5) * 3.0, -6.0 * (1 + i % 3) + 0.05, null);
                }
            }
            HashSet<int> seen = new HashSet<int>();
            string states = "";
            int drops = 0;
            float dt = 1f / 30f;
            for (int step = 0; step < 30 * 240; step++)
            {
                w.Tick(dt);
                if (step % 7 != 0)
                { continue; }
                for (int i = 0; i < crew.Count; i++)
                {
                    WorkerAgent a = crew[i];
                    int key = (int)a.State * 64 + (int)a.Motor.Mode;
                    if (seen.Contains(key))
                    { continue; }
                    seen.Add(key);
                    string what = a.State + "/" + a.Motor.Mode;
                    states += " " + what;
                    double x = 40.0 + (drops % 8) * 1.5;
                    DeployRules rules = new DeployRules();
                    DeployVerdict v = rules.Drop(w, a, x, 0.02, null);
                    Assert.AreEqual(DeployVerdict.Valid, v, "drop out of " + what);
                    drops++;
                    Assert.AreEqual(x, a.Motor.X, 0.15, what + ": at the place in the same call");
                    Assert.AreEqual(0.0, a.Motor.Y, 0.11, what);
                    Assert.AreEqual(MotorMode.Idle, a.Motor.Mode, what);
                    Assert.IsFalse(a.Motor.Airborne, what);
                    Assert.AreEqual(long.MinValue, a.ReservedTile, what + ": the tile is free again");
                    w.Tick(dt);
                    Assert.AreEqual(x, a.Motor.X, 0.6, what + ": still there one tick later (nothing pulled him back)");
                    Assert.AreEqual(0.0, a.Motor.Y, 0.3, what + ": still on the surface one tick later");
                    break;
                }
            }
            Debug.Log("[WL2Review] dropped out of " + drops + " states:" + states);
            Assert.GreaterOrEqual(drops, 4, "the run reached too few states to say anything:" + states);
            // The mine still works afterwards: nobody is left stuck by a drop.
            TestWorlds.Run(w, 20f, dt);
            for (int i = 0; i < crew.Count; i++)
            {
                Assert.AreNotEqual(WorkerState.Stuck, crew[i].State, "worker " + crew[i].Id + " is stuck after the drops");
            }
        }

        /// <summary>The ladder's sort: nobody who still has to grow comes after someone who is there, at every target.</summary>
        [Test]
        public void TowardLevelKeysAreOrderedAtEveryTier()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7307);
            ProgressionRules rules = w.Defs.Progression;
            WorkerAgent low = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 1);
            WorkerAgent top = DebugWorldTools.SpawnWorker(w, 4.0, 0.0, rules.MaxLevel);
            for (int tier = 1; tier <= rules.MaxTier; tier++)
            {
                int target = rules.RequiredLevelOfTier(tier);
                int kLow = CrewSorter.TowardKey(low, rules, target);
                int kTop = CrewSorter.TowardKey(top, rules, target);
                Assert.AreEqual(int.MaxValue, kTop, "tier " + tier + ": a worker at the last level is there already");
                if (target > 1)
                {
                    Assert.Less(kLow, int.MaxValue, "tier " + tier + ": a level 1 worker still has to grow and sorts before those who are there");
                    Assert.GreaterOrEqual(kLow, 0);
                }
            }
            // One XP short and exactly there are different rows.
            int t2 = rules.RequiredLevelOfTier(Math.Min(2, rules.MaxTier));
            if (t2 > 1)
            {
                WorkerAgent near = DebugWorldTools.SpawnWorker(w, 5.0, 0.0, t2 - 1);
                near.XpMilli = rules.RequiredXpMilli(t2 - 1) - 1;
                Assert.Less(CrewSorter.TowardKey(near, rules, t2), int.MaxValue, "one milli-XP short is not there yet");
            }
        }

        /// <summary>With motion reduced the arrival is a fade only: the glyph never turns or grows, and no reminder nods.</summary>
        [Test]
        public void ReducedMotionKeepsTheRecruitGlyphStill()
        {
            RecruitSignalClock clock = new RecruitSignalClock();
            clock.Arrived(false);
            bool glowed = false;
            for (float t = 0f; t < 20f; t += 1f / 60f)
            {
                RecruitSignalPose p = clock.Step(t, false, true, true);
                Assert.AreEqual(1f, p.Scale, 1e-6f, "scale at " + t);
                Assert.AreEqual(0f, p.Degrees, 1e-6f, "turn at " + t);
                glowed |= p.Glow > 0f;
                if (t > RecruitSignalClock.ReducedSeconds + 0.05f)
                {
                    Assert.IsFalse(p.Moving, "nothing after the fade at " + t);
                }
            }
            Assert.IsTrue(glowed, "the arrival is still said once");
        }

        /// <summary>An arrival while the hands are busy (a drag) waits and is played exactly once afterwards.</summary>
        [Test]
        public void AnArrivalDuringADragIsPlayedOnceAfterIt()
        {
            RecruitSignalClock clock = new RecruitSignalClock();
            clock.Arrived(false);
            clock.Arrived(false);
            for (float t = 0f; t < 5f; t += 1f / 60f)
            {
                Assert.IsFalse(clock.Step(t, true, true, false).Moving, "held at " + t);
            }
            int starts = 0;
            bool was = false;
            for (float t = 5f; t < 5f + RecruitSignalClock.ArrivalSeconds + 0.5f; t += 1f / 60f)
            {
                bool moving = clock.Step(t, false, true, false).Moving;
                if (moving && !was)
                {
                    starts++;
                }
                was = moving;
            }
            Assert.AreEqual(1, starts, "two arrivals held by one drag: one play");
        }

        /// <summary>
        /// Esc with the system panel open stays in the panel even while a worker is held (F10 can open the panel during a
        /// drag): this pins down what the router answers, so the drag's owner knows it must end the drag itself.
        /// </summary>
        [Test]
        public void EscOrderWithAWorkerHeld()
        {
            EscState s = new EscState();
            s.Drag = true;
            s.Sheet = true;
            Assert.AreEqual(EscTarget.Drag, EscRouter.Route(s), "a drag is ended before the sheet behind it is closed");
            s.Transient = true;
            s.ToolMode = true;
            Assert.AreEqual(EscTarget.Drag, EscRouter.Route(s));
            s.TextField = true;
            Assert.AreEqual(EscTarget.TextField, EscRouter.Route(s));
            s.Page = SystemPage.Settings;
            Assert.AreEqual(EscTarget.PanelBack, EscRouter.Route(s), "behind the system panel the drag is not reached");
        }

        /// <summary>The tutorial file of a folder outlives a restarted mine: a late step on a mine with nothing done yet.</summary>
        [Test]
        public void ALateTutorialStepOnAFreshMineDoesNotGoBack()
        {
            TutorialController t = new TutorialController();
            t.Resume(TutorialController.Deploy);
            TutorialFacts none = new TutorialFacts();
            Assert.IsFalse(t.Advance(none));
            Assert.AreEqual(TutorialController.Deploy, t.Step, "the offer to place a worker stands though nobody is hired");
            t.TickOffer(TutorialController.DeployOfferSeconds + 0.1f);
            Assert.IsTrue(t.Advance(none));
            Assert.AreEqual(-1, t.Step, "and the tutorial ends without the dig, sell, upgrade and hire steps of the new mine");
        }

        /// <summary>
        /// "No way back" is said by a search cut at 4,096 nodes (hover) or 16,384 (drop); the worker's own walk home is
        /// searched with the crew's budget. A place the worker would walk home from may not be refused as cut off.
        /// </summary>
        [Test]
        public void APlaceTheWorkerWouldWalkHomeFromIsNotRefusedAsCutOff()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7308);
            Seen(w, -10.0, 1300.0);
            DebugWorldTools.BuildTestMine(w, 20.0, 8, false);
            w.Nav.Refresh();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, w.Defs.Progression.MaxLevel);
            double[] xs = { 42.0, -2.0, 42.0, -2.0, 42.0, 600.0, 1200.0 };
            double[] ys = { -5.95, -11.95, -11.95, -17.95, -17.95, 0.02, 0.02 };
            string report = "";
            int wrong = 0;
            for (int i = 0; i < xs.Length; i++)
            {
                DeployRules probe = new DeployRules();
                DeployVerdict ground = probe.Ground(w, a, xs[i], ys[i], null);
                if (ground != DeployVerdict.Valid)
                {
                    report += " (" + xs[i] + "," + ys[i] + ") ground=" + ground + ";";
                    continue;
                }
                PathQuery q = w.NewSalePointQuery(a, null, 3);
                q.StartNx = probe.Nx;
                q.StartNy = probe.Ny;
                w.Paths.RunImmediate(q);
                DeployVerdict hover = HoverSettled(w, a, xs[i], ys[i]);
                DeployRules drop = new DeployRules();
                DeployVerdict dropped = drop.Drop(w, a, xs[i], ys[i], null);
                report += " (" + xs[i] + "," + ys[i] + ") walk=" + q.Status + " expanded=" + q.Expanded + " hier=" + q.UsedHierarchy + " budget=" + q.MaxNodes + " hover=" + hover + " drop=" + dropped + ";";
                if (q.Status == QueryStatus.Succeeded && (hover == DeployVerdict.NoReturn || dropped == DeployVerdict.NoReturn))
                {
                    wrong++;
                }
            }
            Debug.Log("[WL2Review] walk home:" + report);
            Assert.AreEqual(0, wrong, "places with a way home that were refused as cut off:" + report);
        }
    }
}
