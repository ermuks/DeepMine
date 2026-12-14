using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>WP7a (storyboard S1): the crew list's order and what a row writes of a worker's progress.</summary>
    public class WL2UiA_CrewRowTests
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

        private static List<WorkerAgent> Crew(GameWorld w, params int[] levels)
        {
            for (int i = 0; i < levels.Length; i++)
            {
                DebugWorldTools.SpawnWorker(w, 3.0 + i * 0.5, 0.0, levels[i]);
            }
            return w.Crew.Workers;
        }

        private static string Levels(List<WorkerAgent> list)
        {
            string s = "";
            for (int i = 0; i < list.Count; i++)
            {
                s += (i > 0 ? "," : "") + list[i].Level;
            }
            return s;
        }

        [Test]
        public void LevelHighFirstIsTheOrderAndTiesKeepHiringOrder()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7101);
            List<WorkerAgent> crew = Crew(w, 5, 30, 12, 30, 1, 12);
            CrewSorter sorter = new CrewSorter();
            List<WorkerAgent> order = new List<WorkerAgent>();
            sorter.Sort(crew, CrewSorter.LevelDesc, true, w.Defs.Progression, order);
            Assert.AreEqual("30,30,12,12,5,1", Levels(order));
            Assert.Less(order[0].Id, order[1].Id, "equal levels: the earlier hire is above");
            Assert.Less(order[2].Id, order[3].Id, "equal levels: the earlier hire is above");
            sorter.Sort(crew, CrewSorter.LevelAsc, true, w.Defs.Progression, order);
            Assert.AreEqual("1,5,12,12,30,30", Levels(order));
            Assert.Less(order[2].Id, order[3].Id, "ties are by id in the rising order too");
        }

        [Test]
        public void TheOrderDoesNotDependOnTheInputOrderOrOnSortingAgain()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7102);
            List<WorkerAgent> crew = Crew(w, 9, 9, 9, 3, 9, 20, 9, 9, 3, 9, 9, 9);
            CrewSorter sorter = new CrewSorter();
            List<WorkerAgent> first = new List<WorkerAgent>();
            List<WorkerAgent> again = new List<WorkerAgent>();
            for (int mode = 0; mode < CrewSorter.Count; mode++)
            {
                sorter.Sort(crew, mode, true, w.Defs.Progression, first);
                List<WorkerAgent> reversed = new List<WorkerAgent>(crew);
                reversed.Reverse();
                sorter.Sort(reversed, mode, true, w.Defs.Progression, again);
                CollectionAssert.AreEqual(first, again, "sort " + mode + " gives one order whatever order the crew came in");
                sorter.Sort(first, mode, true, w.Defs.Progression, again);
                CollectionAssert.AreEqual(first, again, "sorting the sorted list changes nothing (sort " + mode + ")");
            }
        }

        [Test]
        public void HiringOrderAndNextLevelUpOrders()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7103);
            ProgressionRules rules = w.Defs.Progression;
            List<WorkerAgent> crew = Crew(w, 4, rules.MaxLevel, 4, 10);
            crew[0].XpMilli = rules.RequiredXpMilli(4) / 4;
            crew[2].XpMilli = rules.RequiredXpMilli(4) * 3 / 4;
            CrewSorter sorter = new CrewSorter();
            List<WorkerAgent> order = new List<WorkerAgent>();
            sorter.Sort(crew, CrewSorter.Hired, true, rules, order);
            for (int i = 1; i < order.Count; i++)
            {
                Assert.Less(order[i - 1].Id, order[i].Id);
            }
            sorter.Sort(crew, CrewSorter.LevelUpSoon, true, rules, order);
            Assert.AreSame(crew[2], order[0], "three quarters of level 4 done: the nearest to a level-up");
            Assert.AreSame(crew[1], order[order.Count - 1], "the worker at the last level has no next one: last");
            Assert.IsTrue(CrewSorter.FollowsLevel(CrewSorter.LevelDesc) && CrewSorter.FollowsLevel(CrewSorter.LevelUpSoon));
            Assert.IsFalse(CrewSorter.FollowsLevel(CrewSorter.Name) || CrewSorter.FollowsLevel(CrewSorter.Hired));
        }

        [Test]
        public void TowardLevelPutsTheNearestFirstAndTheQualifiedLast()
        {
            // The upgrade ladder's tile (S5 4, integration): least XP left to that ore's level first, qualified workers last.
            GameWorld w = TestWorlds.NewWithoutCaves(7104);
            ProgressionRules rules = w.Defs.Progression;
            int target = rules.RequiredLevelOfTier(3);
            Assert.Greater(target, 3, "tier 3 needs a level above the test's low worker");
            List<WorkerAgent> crew = Crew(w, target - 1, target + 2, 2, target - 1, target);
            for (int i = 0; i < crew.Count; i++)
            {
                crew[i].XpMilli = 0;
            }
            crew[3].XpMilli = rules.RequiredXpMilli(target - 1) / 2;
            CrewSorter sorter = new CrewSorter();
            sorter.TargetLevel = target;
            List<WorkerAgent> order = new List<WorkerAgent>();
            sorter.Sort(crew, CrewSorter.TowardLevel, true, rules, order);
            Assert.AreSame(crew[3], order[0], "half of the last level done: the nearest");
            Assert.AreSame(crew[0], order[1]);
            Assert.AreSame(crew[2], order[2], "level 2 has the most left");
            Assert.AreSame(crew[1], order[3], "already there: after everyone who is not, by id");
            Assert.AreSame(crew[4], order[4]);
            Assert.IsTrue(CrewSorter.FollowsLevel(CrewSorter.TowardLevel));
        }

        [Test]
        public void ARowWritesOnlyWhatChangedAndUnchangedDataAllocatesNothing()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7104);
            ProgressionRules rules = w.Defs.Progression;
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 19);
            CrewRowShown shown = new CrewRowShown();
            shown.Reset();
            CrewRowChange first = CrewRowModel.Update(ref shown, a, rules);
            Assert.AreEqual(CrewRowChange.Level | CrewRowChange.Xp | CrewRowChange.Tier, first, "a row that takes a worker writes all three, with no level-up light");
            Assert.AreEqual(CrewRowChange.None, CrewRowModel.Update(ref shown, a, rules), "the same data again: nothing to write");
            // Warm the level text, then: 1,000 binds of unchanged data and the cached text allocate nothing.
            string text = CrewRowModel.LevelText(a.Level);
            CrewRowChange seen = CrewRowChange.None;
            int samples = GcAllocSamples(() =>
            {
                for (int i = 0; i < 1000; i++)
                {
                    seen |= CrewRowModel.Update(ref shown, a, rules);
                    text = CrewRowModel.LevelText(a.Level);
                }
            });
            Assert.AreEqual(CrewRowChange.None, seen);
            Assert.AreEqual(0, samples, "no allocation while nothing changed");
            Assert.AreSame(text, CrewRowModel.LevelText(19));
            Assert.AreEqual("19", text);
        }

        [Test]
        public void ALevelUpLightsTheNumberAndANewOreStagePopsOnce()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7105);
            ProgressionRules rules = w.Defs.Progression;
            int stageLevel = rules.RequiredLevelOfTier(3);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, stageLevel - 2);
            CrewRowShown shown = new CrewRowShown();
            shown.Reset();
            CrewRowModel.Update(ref shown, a, rules);
            // Less than one pixel of the bar: not written.
            a.XpMilli = rules.RequiredXpMilli(a.Level) / (CrewRowModel.XpSteps * 2);
            Assert.AreEqual(CrewRowChange.None, CrewRowModel.Update(ref shown, a, rules));
            a.XpMilli = rules.RequiredXpMilli(a.Level) / 2;
            Assert.AreEqual(CrewRowChange.Xp, CrewRowModel.Update(ref shown, a, rules));
            Assert.AreEqual(CrewRowModel.XpSteps / 2, shown.XpStep);
            w.Progression.SetHired(a, stageLevel - 1);
            CrewRowChange up = CrewRowModel.Update(ref shown, a, rules);
            Assert.IsTrue((up & CrewRowChange.LevelUp) != 0, "one level up, same stage: the number is lit");
            Assert.IsTrue((up & CrewRowChange.Tier) == 0, "the ore does not change inside a stage");
            w.Progression.SetHired(a, stageLevel);
            up = CrewRowModel.Update(ref shown, a, rules);
            Assert.IsTrue((up & CrewRowChange.LevelUp) != 0 && (up & CrewRowChange.TierUp) != 0, "the stage level: number and ore");
            Assert.AreEqual(CrewRowChange.None, CrewRowModel.Update(ref shown, a, rules), "and only once");
            // Another worker in the same row is not a level-up of the first.
            WorkerAgent other = DebugWorldTools.SpawnWorker(w, 4.0, 0.0, stageLevel + 5);
            shown.Reset();
            CrewRowChange rebound = CrewRowModel.Update(ref shown, other, rules);
            Assert.IsTrue((rebound & (CrewRowChange.LevelUp | CrewRowChange.TierUp)) == 0, "a row that takes another worker lights nothing");
            WorkerAgent top = DebugWorldTools.SpawnWorker(w, 5.0, 0.0, rules.MaxLevel);
            Assert.AreEqual(CrewRowModel.XpSteps, CrewRowModel.XpStep(top, rules), "the last level: the bar stays full");
        }
    }

    /// <summary>WP7c (storyboard S3, S3b): where a dragged worker may be put, what a drop does, and what a cancel leaves alone.</summary>
    [SpecData]
    public class WL2UiA_DragDeployTests
    {
        private sealed class NothingSeen : IDeployReveal
        {
            public bool IsRevealed(long cellX, long cellY)
            {
                return false;
            }
        }

        private static string Snapshot(GameWorld w, WorkerAgent a)
        {
            return a.Motor.Nx + "," + a.Motor.Ny + " " + a.State + " " + a.Order + " stop " + a.OrderStopped + " manual " + a.ManualOrder + " free " + a.Backpack.FreeGrams + " lv " + a.Level + " xp " + a.XpMilli + " st " + a.Stamina + " orders " + w.Interventions.Total[(int)InterventionKind.Order];
        }

        /// <summary>In the game the ground on screen has been made by the time it is drawn; a bare test world makes it on demand.</summary>
        private static void Seen(GameWorld w, double fromX, double toX)
        {
            for (double x = fromX; x <= toX; x += 0.25)
            {
                w.Terrain.GetMaterial((long)(x * 100), -1);
            }
        }

        /// <summary>A closed room with a floor at floorY (metres), 4 m wide and 2.4 m high, left of the camp.</summary>
        private static void Room(GameWorld w, double x0, double floorY)
        {
            w.Excavate((long)(x0 * 100), (long)(floorY * 100), (long)((x0 + 4.0) * 100), (long)((floorY + 2.4) * 100));
            w.Nav.Refresh();
        }

        [Test]
        public void ADropOnOpenGroundPutsTheWorkerThereAtOnceWithEverythingKept()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7201);
            Seen(w, 0.0, 20.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 12);
            w.Crew.StopWork(a);
            a.Stamina = a.MaxStamina * 0.5f;
            long free = a.Backpack.FreeGrams;
            long xp = a.XpMilli;
            float stamina = a.Stamina;
            long orders = w.Interventions.Total[(int)InterventionKind.Order];
            DeployRules rules = new DeployRules();
            Assert.AreEqual(DeployVerdict.Valid, rules.Drop(w, a, 9.0, 0.02, null));
            Assert.AreEqual(9.0, a.Motor.X, 0.15, "at the drop point in the same call");
            Assert.AreEqual(0.0, a.Motor.Y, 0.11);
            Assert.AreEqual(MotorMode.Idle, a.Motor.Mode);
            Assert.AreEqual(free, a.Backpack.FreeGrams);
            Assert.AreEqual(12, a.Level);
            Assert.AreEqual(xp, a.XpMilli);
            Assert.AreEqual(stamina, a.Stamina);
            Assert.IsFalse(a.OrderStopped, "put somewhere = work there: the stop order is over");
            Assert.AreEqual(WorkOrderMode.Nearby, a.Order);
            Assert.IsTrue(a.ManualOrder && !a.Directed, "a player order: the director leaves this worker alone");
            Assert.AreEqual(a.Motor.X, a.AnchorX, 1e-9, "nearby = near the drop point");
            Assert.AreEqual(long.MinValue, a.ReservedTile);
            Assert.IsNull(a.Query);
            Assert.AreEqual(orders + 1, w.Interventions.Total[(int)InterventionKind.Order], "counted as one order of the player");
        }

        [Test]
        public void ThePointerMayBeJustInsideTheFloorOrALittleAboveIt()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7202);
            Seen(w, 0.0, 20.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 12);
            DeployRules rules = new DeployRules();
            Assert.AreEqual(DeployVerdict.Valid, rules.Ground(w, a, 9.0, -0.15, null), "0.15 m into the floor: snapped up onto it");
            Assert.AreEqual(0, rules.Ny);
            Assert.AreEqual(DeployVerdict.Valid, rules.Ground(w, a, 9.0, 1.5, null), "1.5 m above the floor: snapped down onto it");
            Assert.AreEqual(0, rules.Ny);
            Assert.AreEqual(DeployVerdict.Air, rules.Ground(w, a, 9.0, 6.0, null), "high in the air: nowhere to stand");
        }

        [Test]
        public void SolidRockUnseenRockAndPlacesOffTheMineAreRefusedAndChangeNothing()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7203);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 12);
            string before = Snapshot(w, a);
            DeployRules rules = new DeployRules();
            // Rock the mine has made (as beside any dug place); rock that was never made is the third case below.
            Assert.AreNotEqual(WorldConstants.Air, w.Terrain.GetMaterial(900, -300));
            Assert.AreEqual(DeployVerdict.Terrain, rules.Drop(w, a, 9.0, -3.0, null), "inside rock");
            Assert.AreEqual(DeployVerdict.Unexplored, rules.Drop(w, a, 9.0, -3.0, new NothingSeen()), "inside rock nobody has seen");
            Assert.AreEqual(DeployVerdict.Unexplored, rules.Drop(w, a, 5.0e6, -40.0, null), "far off anything that was ever loaded");
            Assert.AreEqual(DeployVerdict.Air, rules.Drop(w, a, double.NaN, 0.0, null));
            Assert.AreEqual(before, Snapshot(w, a), "a refused drop changes nothing");
        }

        [Test]
        public void GroundOverTheWorkersLevelAndASealedRoomAreRefused()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7205);
            ProgressionRules prog = w.Defs.Progression;
            // The first depth whose stratum asks for more than a new worker's stage.
            double floorY = 0.0;
            byte tier = 0;
            for (int d = 2; d < 400 && tier < 2; d++)
            {
                floorY = -d;
                tier = w.Progression.StratumTier(-3000, (long)(floorY * 100) - 1);
            }
            Assert.GreaterOrEqual(tier, 2, "the mine has a second stratum within 400 m");
            Room(w, -32.0, floorY);
            WorkerAgent low = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 1);
            WorkerAgent high = DebugWorldTools.SpawnWorker(w, 4.0, 0.0, prog.MaxLevel);
            string lowBefore = Snapshot(w, low);
            string highBefore = Snapshot(w, high);
            DeployRules rules = new DeployRules();
            Assert.AreEqual(DeployVerdict.Level, rules.Drop(w, low, -30.0, floorY + 0.05, null), "a level 1 worker in tier " + tier + " ground");
            Assert.AreEqual(prog.RequiredLevelOfTier(tier), rules.NeedLevel, "the refusal names the level that ground asks for");
            Assert.AreEqual(lowBefore, Snapshot(w, low));
            Assert.AreEqual(DeployVerdict.NoReturn, rules.Drop(w, high, -30.0, floorY + 0.05, null), "the room has no way out: no way back to a sale point");
            Assert.AreEqual(highBefore, Snapshot(w, high));
        }

        [Test]
        public void ADropLetsGoOfASaleAStopAndADismissedWorkerIsNeverMoved()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7206);
            Seen(w, 0.0, 20.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 12);
            // In the middle of unloading at the camp: the sale is abandoned, the pack is not paid for.
            w.Crew.SetState(a, WorkerState.Selling);
            a.UnloadTimer = 1f;
            System.Numerics.BigInteger money = w.Wallet.BalanceCents;
            long free = a.Backpack.FreeGrams;
            DeployRules rules = new DeployRules();
            Assert.AreEqual(DeployVerdict.Valid, rules.Drop(w, a, 9.0, 0.02, null));
            Assert.AreEqual(0f, a.UnloadTimer);
            Assert.AreNotEqual(WorkerState.Selling, a.State);
            Assert.AreEqual(money, w.Wallet.BalanceCents, "no money for a sale that did not finish");
            Assert.AreEqual(free, a.Backpack.FreeGrams);
            for (int i = 0; i < 20; i++)
            {
                w.Crew.Tick(0.05f);
            }
            Assert.AreEqual(money, w.Wallet.BalanceCents, "and none later");
            WorkerAgent leaving = DebugWorldTools.SpawnWorker(w, 4.0, 0.0, 12);
            w.Crew.Dismiss(leaving);
            string before = leaving.Motor.Nx + "," + leaving.Motor.Ny;
            Assert.AreEqual(DeployVerdict.Air, rules.Drop(w, leaving, 9.0, 0.02, null), "a worker who is leaving is not placed");
            Assert.IsFalse(w.Crew.TeleportTo(leaving, a.Motor.Nx, a.Motor.Ny));
            Assert.AreEqual(before, leaving.Motor.Nx + "," + leaving.Motor.Ny);
            Assert.IsFalse(w.Crew.TeleportTo(a, a.Motor.Nx, a.Motor.Ny - 30), "a node inside rock is refused by the move itself");
        }

        [Test]
        public void HoveringSearchesOncePerPlaceAndACancelLeavesTheWorkerAlone()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(7207);
            Seen(w, 0.0, 20.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, 3.0, 0.0, 12);
            w.Crew.StopWork(a);
            string before = Snapshot(w, a);
            DeployRules rules = new DeployRules();
            // Nobody runs the path scheduler here (as in a paused game): the answer comes when the patience runs out.
            DeployVerdict v = rules.Hover(w, a, 14.0, 0.02, null, 10.0);
            Assert.IsTrue(v == DeployVerdict.Pending || v == DeployVerdict.Valid, "a new place: judged at once or pending, never refused (" + v + ")");
            v = rules.Hover(w, a, 14.0, 0.02, null, 10.0 + DeployRules.HoverPatience + 0.01);
            Assert.AreEqual(DeployVerdict.Valid, v);
            long searches = rules.ReturnSearches;
            Assert.LessOrEqual(searches, 2);
            for (int i = 0; i < 50; i++)
            {
                Assert.AreEqual(DeployVerdict.Valid, rules.Hover(w, a, 14.0, 0.02, null, 11.0 + i * 0.016));
            }
            Assert.AreEqual(searches, rules.ReturnSearches, "the same place asks nothing again");
            // A new place within 0.1 s of the last search waits its turn (10 Hz), then is answered.
            DeployVerdict next = rules.Hover(w, a, 16.0, 0.02, null, 20.0);
            next = rules.Hover(w, a, 17.0, 0.02, null, 20.01);
            Assert.AreEqual(DeployVerdict.Pending, next, "a second new place 10 ms later: not searched yet");
            rules.Cancel();
            Assert.AreEqual(before, Snapshot(w, a), "holding a worker over the world and letting go of the drag changes nothing");
        }

        [Test]
        public void TheGestureAndTheReleaseRules()
        {
            Assert.AreEqual(DeployGesture.Undecided, DeployRules.Classify(new Vector2(5f, 0f), DragDeploy.StartPixels), "under 6 px: still a click");
            Assert.AreEqual(DeployGesture.Deploy, DeployRules.Classify(new Vector2(-8f, 3f), DragDeploy.StartPixels), "sideways: the worker is taken");
            Assert.AreEqual(DeployGesture.Scroll, DeployRules.Classify(new Vector2(2f, -9f), DragDeploy.StartPixels), "up or down: the list scrolls");
            Assert.AreEqual(DeployGesture.Scroll, DeployRules.Classify(new Vector2(6f, 6f), DragDeploy.StartPixels), "a diagonal is not sideways");
            Assert.AreEqual(DeployRelease.Drop, DeployRules.Release(true, false, false, DeployVerdict.Valid));
            Assert.AreEqual(DeployRelease.Cancel, DeployRules.Release(false, false, false, DeployVerdict.Valid), "never left the sheet");
            Assert.AreEqual(DeployRelease.Cancel, DeployRules.Release(true, true, false, DeployVerdict.Valid), "on the origin strip");
            Assert.AreEqual(DeployRelease.Cancel, DeployRules.Release(true, false, true, DeployVerdict.Valid), "Esc or right click");
            for (int v = 1; v <= (int)DeployVerdict.Air; v++)
            {
                Assert.AreEqual(DeployRelease.Cancel, DeployRules.Release(true, false, false, (DeployVerdict)v), "a refused place (" + (DeployVerdict)v + ")");
            }
        }
    }
}
