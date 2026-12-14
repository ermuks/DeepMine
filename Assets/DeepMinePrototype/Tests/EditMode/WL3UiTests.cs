using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DeepMine.Tests
{
    /// <summary>W-L3 UI backlog pass: the timing rules of the new cues, and the drop's way-back search in real mines.</summary>
    public class WL3UiCueTests
    {
        [Test]
        public void TheGuideLeavesOnlyForAFarCueAndOnlyOnce()
        {
            Assert.IsFalse(CueGuide.Wanted(new Vector2(900f, 500f), new Vector2(1100f, 600f)), "a cue beside my miner needs no arrow");
            Assert.IsTrue(CueGuide.Wanted(new Vector2(1470f, 620f), new Vector2(400f, 700f)), "the sale tag 1,070 px away does");
            float along;
            float alpha;
            Assert.IsTrue(CueGuide.Pose(0.1f, false, out along, out alpha));
            Assert.AreEqual(0f, alpha, "nothing is shown while the result of the last action is being seen");
            Assert.IsTrue(CueGuide.Pose(CueGuide.Delay + 0.35f, false, out along, out alpha));
            Assert.AreEqual(0.5f, along, 1e-4f, "half way at half time");
            Assert.AreEqual(1f, alpha, 1e-4f);
            float last = -1f;
            for (float t = CueGuide.Delay; t < CueGuide.Delay + CueGuide.Travel; t += 0.01f)
            {
                Assert.IsTrue(CueGuide.Pose(t, false, out along, out alpha));
                Assert.GreaterOrEqual(along, last, "it never goes back");
                last = along;
            }
            Assert.IsFalse(CueGuide.Pose(CueGuide.Delay + CueGuide.Travel + 0.001f, false, out along, out alpha), "over after its one run");
            Assert.AreEqual(0f, alpha);
        }

        [Test]
        public void WithMotionReducedTheGuideStandsStill()
        {
            float along;
            float alpha;
            for (float t = 0f; t < CueGuide.Delay + CueGuide.StillHold; t += 0.05f)
            {
                Assert.IsTrue(CueGuide.Pose(t, true, out along, out alpha));
                Assert.AreEqual(0f, along, "no travel");
            }
            Assert.IsTrue(CueGuide.Pose(CueGuide.Delay + 0.5f, true, out along, out alpha));
            Assert.AreEqual(1f, alpha, 1e-4f);
            Assert.IsFalse(CueGuide.Pose(CueGuide.Delay + CueGuide.StillHold, true, out along, out alpha));
        }

        [Test]
        public void TheShownDragRunsThreeTimesAndStops()
        {
            float along;
            float alpha;
            int starts = 0;
            bool wasAtRow = false;
            float t = 0f;
            for (; t < 60f; t += 1f / 60f)
            {
                if (!DeployDemo.Pose(t, out along, out alpha))
                { break; }
                bool atRow = along == 0f && alpha > 0f;
                if (atRow && !wasAtRow)
                {
                    starts++;
                }
                wasAtRow = atRow;
                Assert.IsTrue(along >= 0f && along <= 1f && alpha >= 0f && alpha <= 1f);
            }
            Assert.AreEqual(DeployDemo.Loops, starts, "three runs from the row");
            Assert.AreEqual(DeployDemo.Total, t, 0.05f, "then nothing more");
            Assert.LessOrEqual(DeployDemo.Total, 8f, "the whole demonstration is short");
            Assert.IsTrue(DeployDemo.Pose(DeployDemo.Appear + DeployDemo.Travel * 0.5f, out along, out alpha));
            Assert.AreEqual(0.5f, along, 1e-4f);
            Assert.AreEqual(0.8f, DeployDemo.Travel, 1e-6f, "storyboard S3 frame 6: 0.8 s on its way");
        }

        [Test]
        public void AMovedRowSettlesFromTheSideItCameFrom()
        {
            Assert.AreEqual(-1, CrewRowSlide.Direction(7, 2), "up the list: from below");
            Assert.AreEqual(1, CrewRowSlide.Direction(2, 7));
            Assert.AreEqual(0, CrewRowSlide.Direction(3, 3));
            Assert.AreEqual(-CrewRowSlide.Pixels, CrewRowSlide.Offset(-1, 0f, false));
            Assert.AreEqual(CrewRowSlide.Pixels, CrewRowSlide.Offset(1, 0f, false));
            Assert.AreEqual(0f, CrewRowSlide.Offset(-1, CrewRowSlide.Seconds, false), "in place after 0.18 s");
            Assert.AreEqual(0f, CrewRowSlide.Offset(-1, 0f, true), "never with motion reduced");
            Assert.AreEqual(0f, CrewRowSlide.Offset(0, 0f, false));
            Assert.Less(CrewRowSlide.Pixels, 24f, "shorter than half a row: no row is drawn over its neighbour's text");
            float last = CrewRowSlide.Pixels + 1f;
            for (float t = 0f; t <= CrewRowSlide.Seconds; t += 0.01f)
            {
                float o = CrewRowSlide.Offset(1, t, false);
                Assert.LessOrEqual(o, last);
                Assert.AreEqual(Mathf.Round(o), o, "whole pixels");
                last = o;
            }
        }

        [Test]
        public void AStageIsAnnouncedOnceAndNotWhenSomebodyHiredHasIt()
        {
            CrewTierFirst first = new CrewTierFirst();
            first.Reset(1);
            Assert.IsFalse(first.Candidate(1, 1), "a level-up inside a stage");
            Assert.IsTrue(first.Candidate(1, 2));
            Assert.IsTrue(first.Reached(2, 1), "first worker grown into stage 2");
            Assert.IsFalse(first.Candidate(1, 2), "the second one into stage 2 says nothing");
            // A Lv 30 worker was hired meanwhile (stage 4): growing into 3 is not news, and neither is 4 later.
            Assert.IsTrue(first.Candidate(2, 3));
            Assert.IsFalse(first.Reached(3, 4));
            Assert.AreEqual(4, first.Best);
            Assert.IsFalse(first.Candidate(3, 4));
            Assert.IsTrue(first.Candidate(4, 5));
            Assert.IsTrue(first.Reached(5, 4));
            // A mine loaded with a stage-3 crew starts from there.
            first.Reset(3);
            Assert.IsFalse(first.Candidate(2, 3));
        }

        [Test]
        public void ARestartedMineStartsARunningTutorialOver()
        {
            Assert.AreEqual(TutorialController.Move, TutorialController.AfterRestart(TutorialController.Deploy));
            Assert.AreEqual(TutorialController.Move, TutorialController.AfterRestart(TutorialController.Move));
            Assert.AreEqual(-1, TutorialController.AfterRestart(-1), "a finished tutorial stays finished");
            // The machine at step 0 on a fresh mine asks for the walk first.
            TutorialController t = new TutorialController();
            t.Resume(TutorialController.AfterRestart(TutorialController.Hire));
            Assert.IsFalse(t.Advance(new TutorialFacts()));
            Assert.AreEqual(TutorialController.Move, t.Step);
        }
    }

    public class WL3DropSearchTests
    {
        private static string Ms(double ms)
        {
            return ms.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private static double Search(GameWorld w, WorkerAgent a, int nx, int ny, int maxNodes, out PathQuery done)
        {
            PathQuery q = w.NewSalePointQuery(a, null, 3);
            q.StartNx = nx;
            q.StartNy = ny;
            if (maxNodes > 0)
            {
                q.MaxNodes = maxNodes;
            }
            Stopwatch sw = Stopwatch.StartNew();
            w.Paths.RunImmediate(q);
            sw.Stop();
            done = q;
            return sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// A release where the drop's search was cut is neither a drop nor "no way back": the worker's own search, run by
        /// the scheduler over the next frames, decides. Until then nothing has changed.
        /// </summary>
        [Test]
        public void ADropCutAtItsBudgetWaitsForTheWorkersOwnSearch()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7302);
            DebugWorldTools.BuildTestMine(w, 20.0, 8, false);
            w.Nav.Refresh();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, w.Defs.Progression.MaxLevel);
            string report = "";
            int pendingSeen = 0;
            for (int level = 1; level <= 8; level++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    double x = 20.0 + side * 22.0;
                    double y = -level * 6.0 + 0.05;
                    double x0 = a.Motor.X;
                    double y0 = a.Motor.Y;
                    DeployRules rules = new DeployRules();
                    DeployVerdict drop = rules.Drop(w, a, x, y, null);
                    if (drop != DeployVerdict.Pending)
                    {
                        report += " L" + level + (side < 0 ? "w" : "e") + "=" + drop + ";";
                        continue;
                    }
                    pendingSeen++;
                    Assert.AreEqual(x0, a.Motor.X, 1e-9, "a cut search moves nobody");
                    Assert.AreEqual(y0, a.Motor.Y, 1e-9);
                    rules.BeginResolve(w, a, 100.0);
                    Assert.AreEqual(DeployVerdict.Pending, rules.Resolve(w, a, 100.0), "not answered in the frame of the release");
                    Assert.AreEqual(x0, a.Motor.X, 1e-9);
                    // Nobody ticks the mine here (a paused game): answered once the patience is over.
                    DeployVerdict final = rules.Resolve(w, a, 100.0 + DeployRules.HoverPatience + 0.01);
                    Assert.IsTrue(final == DeployVerdict.Valid || final == DeployVerdict.NoReturn, "settled: " + final);
                    if (final == DeployVerdict.Valid)
                    {
                        WorldPoint foot = w.Nav.FootOf(rules.Nx, rules.Ny);
                        Assert.AreEqual(foot.x, a.Motor.X, 0.06, "he stands on the place");
                        Assert.AreEqual(foot.y, a.Motor.Y, 0.06);
                    }
                    else
                    {
                        Assert.AreEqual(x0, a.Motor.X, 1e-9, "refused: where he was");
                    }
                    Assert.AreEqual(DeployVerdict.NoReturn, rules.Resolve(w, a, 200.0), "nothing left to resolve afterwards");
                    report += " L" + level + (side < 0 ? "w" : "e") + "=Pending->" + final + ";";
                }
            }
            Debug.Log("[WL3Drop] cold test mine:" + report);
            if (pendingSeen == 0)
            {
                Assert.Inconclusive("no place of this mine was cut at the drop's budget:" + report);
            }
        }

        [Test]
        public void ARunningMineAnswersTheHeldDropWithoutWaitingOutThePatience()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7303);
            DebugWorldTools.BuildTestMine(w, 20.0, 2, false);
            w.Nav.Refresh();
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, w.Defs.Progression.MaxLevel);
            DeployRules rules = new DeployRules();
            // 8 m beside the test mine's shaft (centred at x = 20 m).
            double x = 20.0 + 8.0;
            Assert.AreEqual(DeployVerdict.Valid, rules.Ground(w, a, x, -11.95, null));
            rules.BeginResolve(w, a, 50.0);
            DeployVerdict v = DeployVerdict.Pending;
            for (int i = 0; i < 120 && v == DeployVerdict.Pending; i++)
            {
                w.Tick(1f / 60f);
                v = rules.Resolve(w, a, 50.0 + i * 0.0001);
            }
            Assert.AreEqual(DeployVerdict.Valid, v, "the scheduler ran the search within the mine's own ticks");
            Assert.AreEqual(x, a.Motor.X, 0.3);
        }
    }
}
