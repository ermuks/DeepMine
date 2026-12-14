using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>UI-B: what the upgrade rows, the crew ladder, the resume sheet and the block messages decide to show.</summary>
    [SpecData]
    public class UiBPanelTests
    {
        private static UpgradeRowView Row(GameWorld w, string id)
        {
            return UpgradeRowLogic.Read(w, w.Defs.GetUpgrade(id));
        }

        [Test]
        public void RowLooksBuyableExactlyWhenAClickBuys()
        {
            // RV-1: over every row and several worlds, "affordable" is CanBuy and nothing else.
            GameWorld rich = HardKit.World(9101);
            GameWorld poor = TestWorlds.NewWithoutCaves(9102);
            poor.Wallet.Set(0, 0, 0);
            GameWorld[] worlds = { rich, poor };
            for (int k = 0; k < worlds.Length; k++)
            {
                GameWorld w = worlds[k];
                UpgradeDef[] defs = w.Defs.Upgrades;
                for (int i = 0; i < defs.Length; i++)
                {
                    UpgradeRowView v = UpgradeRowLogic.Read(w, defs[i]);
                    Assert.AreEqual(w.Upgrades.CanBuy(defs[i]), v.State == UpgradeRowView.Affordable, defs[i].id + " world " + k);
                    if (v.State == UpgradeRowView.Affordable || v.State == UpgradeRowView.Short)
                    {
                        Assert.IsTrue(w.Upgrades.ForSale(defs[i]), defs[i].id + " is shown with a price button but is not for sale");
                    }
                    else
                    {
                        Assert.IsFalse(w.Upgrades.ForSale(defs[i]), defs[i].id + " is for sale but shown closed");
                    }
                }
            }
        }

        [Test]
        public void RowStatesFromTheShop()
        {
            GameWorld w = HardKit.World(9103);
            // Maxed.
            Assert.AreEqual(UpgradeRowView.Done, Row(w, "crew.recruit").State);
            Assert.AreEqual(0, Row(w, "crew.recruit").Cost);
            // Affordable, then the same row without money.
            Assert.AreEqual(UpgradeRowView.Affordable, Row(w, "crew.mineRate").State);
            Assert.Greater(Row(w, "crew.mineRate").Cost, 0);
            w.Wallet.Set(0, 0, 0);
            Assert.AreEqual(UpgradeRowView.Short, Row(w, "crew.mineRate").State);
            // A row without money in a new game is short, never locked.
            GameWorld fresh = TestWorlds.NewWithoutCaves(9104);
            fresh.Wallet.Set(0, 0, 0);
            UpgradeRowView recruit = Row(fresh, "crew.recruit");
            Assert.AreEqual(UpgradeRowView.Short, recruit.State);
            Assert.IsFalse(recruit.Locked);
            // Crew rows wait for hiring.
            Assert.AreEqual(UpgradeRowView.Requires, Row(fresh, "crew.mineRate").State);
        }

        [Test]
        public void PowerRowStates()
        {
            GameWorld w = HardKit.World(9105);
            HardRockService s = HardKit.Of(w);
            byte stone = HardKit.Mat(w, "Stone");
            byte basalt = HardKit.Mat(w, "Basalt");
            byte copper = HardKit.Mat(w, "CopperOre");
            Assert.IsTrue(UpgradeRowLogic.IsPowerRow(w.Defs.GetUpgrade("crew.power")));
            Assert.IsFalse(UpgradeRowLogic.IsPowerRow(w.Defs.GetUpgrade("crew.mineRate")));
            // Nothing mined: closed, with money. Never "affordable".
            UpgradeRowView v = Row(w, "crew.power");
            Assert.AreNotEqual(UpgradeRowView.Affordable, v.State);
            Assert.AreNotEqual(UpgradeRowView.Short, v.State);
            Assert.Greater(v.Cost, 0, "a closed row keeps its price");
            // Marginal.
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 20);
            w.MaxMinedDepthCells = 2000;
            s.AddMined(stone, 990);
            s.AddMined(copper, 10);
            s.ForceSnapshot();
            v = Row(w, "crew.power");
            Assert.AreEqual(UpgradeRowView.Marginal, v.State);
            Assert.AreEqual(copper, v.Power.Material);
            Assert.IsTrue(v.Locked);
            // On sale: x0.5 -> x0.67 on basalt.
            s.ClearMix();
            s.AddMined(basalt, 600);
            s.ForceSnapshot();
            UpgradeRowView sale = Row(w, "crew.power");
            Assert.AreEqual(UpgradeRowView.Affordable, sale.State);
            Assert.IsFalse(sale.Same(v), "the row changed: it is written again");
            Assert.AreEqual("×0.5", UpgradeRowLogic.Speed(sale.Power.SpeedNowPermille));
            Assert.AreEqual("×0.67", UpgradeRowLogic.Speed(sale.Power.SpeedNextPermille));
            w.Wallet.Set(0, 0, 0);
            Assert.AreEqual(UpgradeRowView.Short, Row(w, "crew.power").State);
        }

        [Test]
        public void PowerRowSaysLevelDepthOrDone()
        {
            GameWorld w = HardKit.World(9106);
            HardRockService s = HardKit.Of(w);
            byte stone = HardKit.Mat(w, "Stone");
            byte basalt = HardKit.Mat(w, "Basalt");
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 30);
            w.Upgrades.SetLevel("crew.power", 1);
            w.MaxMinedDepthCells = 20000;
            // The shop's own depth rule is met here: what is left is the crew's level.
            w.Upgrades.DepthMeters = 5000.0;
            s.AddMined(stone, 400);
            s.AddMined(HardKit.Mat(w, "CopperOre"), 100);
            s.AddMined(HardKit.Mat(w, "IronOre"), 100);
            s.ForceSnapshot();
            UpgradeRowView v = Row(w, "crew.power");
            Assert.AreEqual(UpgradeRowView.LevelLocked, v.State);
            Assert.AreEqual(40, v.Power.NeedLevel);
            Assert.AreEqual(HardKit.Mat(w, "SilverOre"), v.Power.Material);
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 50);
            w.Upgrades.SetLevel("crew.power", 3);
            w.MaxMinedDepthCells = 40000;
            s.ClearMix();
            s.AddMined(basalt, 400);
            s.AddMined(stone, 200);
            s.ForceSnapshot();
            v = Row(w, "crew.power");
            Assert.AreEqual(UpgradeRowView.DepthLocked, v.State);
            Assert.AreEqual(1000.0, v.NeedDepthMeters, 1e-3);
            w.Upgrades.SetLevel("crew.power", 9);
            v = Row(w, "crew.power");
            Assert.AreEqual(UpgradeRowView.Done, v.State);
            Assert.IsFalse(v.Locked);
        }

        [Test]
        public void NothingChangedMeansNothingWritten()
        {
            GameWorld w = HardKit.World(9107);
            HardRockService s = HardKit.Of(w);
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 20);
            s.AddMined(HardKit.Mat(w, "Basalt"), 600);
            s.ForceSnapshot();
            UpgradeDef[] defs = w.Defs.Upgrades;
            UpgradeRowView[] first = new UpgradeRowView[defs.Length];
            for (int i = 0; i < defs.Length; i++)
            {
                first[i] = UpgradeRowLogic.Read(w, defs[i]);
            }
            for (int pass = 0; pass < 50; pass++)
            {
                for (int i = 0; i < defs.Length; i++)
                {
                    Assert.IsTrue(first[i].Same(UpgradeRowLogic.Read(w, defs[i])), defs[i].id);
                }
            }
            // A purchase changes exactly what it should.
            UpgradeRowView before = Row(w, "crew.mineRate");
            Assert.IsTrue(w.Upgrades.TryBuy("crew.mineRate"));
            Assert.IsFalse(before.Same(Row(w, "crew.mineRate")));
            // The power row's key is the service's version.
            UpgradeRowView p = Row(w, "crew.power");
            Assert.AreEqual(s.PowerRowVersion, p.Version);
            Assert.AreEqual(0, Row(w, "crew.mineRate").Version);
            s.ClearMix();
            s.AddMined(HardKit.Mat(w, "Stone"), 600);
            s.ForceSnapshot();
            Assert.IsFalse(p.Same(Row(w, "crew.power")));
        }

        [Test]
        public void ChipAndGaps()
        {
            GameWorld w = HardKit.World(9108);
            UpgradeDef power = w.Defs.GetUpgrade("crew.power");
            Assert.AreEqual("0/" + w.Upgrades.ShownMaxLevel(power), UpgradeRowLogic.LevelChip(w.Upgrades, power));
            w.Upgrades.SetLevel("crew.power", 2);
            Assert.AreEqual("2/" + w.Upgrades.ShownMaxLevel(power), UpgradeRowLogic.LevelChip(w.Upgrades, power));
            UpgradeDef a = new UpgradeDef();
            a.category = "Crew";
            a.group = "recruit";
            UpgradeDef b = new UpgradeDef();
            b.category = "Crew";
            b.group = "recruit";
            UpgradeDef c = new UpgradeDef();
            c.category = "Crew";
            c.group = "gear";
            UpgradeDef d = new UpgradeDef();
            d.category = "Tools";
            Assert.IsFalse(UpgradeRowLogic.GapBefore(null, a));
            Assert.IsFalse(UpgradeRowLogic.GapBefore(a, b));
            Assert.IsTrue(UpgradeRowLogic.GapBefore(b, c));
            Assert.IsFalse(UpgradeRowLogic.GapBefore(d, d), "no group at all: no gap");
            UpgradeDef[] list = { a, d, b, c };
            Assert.AreEqual(1, UpgradeRowLogic.GapsIn(list, "Crew", null));
            Assert.AreEqual(0, UpgradeRowLogic.GapsIn(list, "Tools", null));
            Assert.AreEqual(2, UpgradeRowLogic.GapsIn(list, "Crew", "Tools"), "folded rows first, then a gap to the tab's own");
        }

        [Test]
        public void LadderFollowsCrewAndStage()
        {
            GameWorld w = HardKit.World(9109);
            ProgressionRules rules = w.Defs.Progression;
            CrewLadderView v = CrewLadderLogic.Read(w);
            Assert.AreEqual(0, v.CrewTier, "nobody hired");
            Assert.AreEqual(CrewLadderLogic.TierOfStage(rules, w.Recruitment.UnlockedStage), v.RecruitTier);
            Assert.AreEqual("Soil", CrewLadderLogic.OreKeyOfTier(1));
            Assert.AreEqual("Obsidian", CrewLadderLogic.OreKeyOfTier(rules.MaxTier));
            for (int t = 1; t <= rules.MaxTier; t++)
            {
                Assert.IsNotNull(CrewLadderLogic.OreOfTier(w.Defs, t), "tier " + t + " has its ore");
            }
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, 1);
            v = CrewLadderLogic.Read(w);
            Assert.AreEqual(1, v.CrewTier);
            Assert.AreEqual(1, v.CrewBestLevel);
            Assert.AreEqual(0, v.ProgressPercent);
            int tier;
            int level;
            if (w.NextStageRequirement(out tier, out level))
            {
                Assert.AreEqual(tier, v.NextTier);
                Assert.AreEqual(level, v.NextLevel);
                Assert.IsFalse(v.Leveled);
                Assert.IsFalse(v.Carrying);
            }
            DebugWorldTools.SpawnWorker(w, 60.0, 0.0, rules.RequiredLevelOfTier(3) + 5);
            CrewLadderView later = CrewLadderLogic.Read(w);
            Assert.AreEqual(3, later.CrewTier);
            Assert.AreEqual(50, later.ProgressPercent);
            Assert.IsFalse(v.Same(later));
            Assert.IsTrue(later.Same(CrewLadderLogic.Read(w)));
        }

        [Test]
        public void HeaderShowsStoppedNotAFrozenClock()
        {
            // QA-3.
            Assert.AreEqual(RecruitHeaderKind.Full, RecruitSheetLogic.Header(ResumeQueueState.Stopped, true, 0.0));
            Assert.AreEqual(RecruitHeaderKind.Full, RecruitSheetLogic.Header(ResumeQueueState.Stopped, true, -50.0));
            Assert.AreEqual(RecruitHeaderKind.Full, RecruitSheetLogic.Header(ResumeQueueState.Stopped, false, 12.0));
            Assert.AreEqual(RecruitHeaderKind.HeldAtZero, RecruitSheetLogic.Header(ResumeQueueState.FullEvictable, true, 0.0));
            Assert.AreEqual(RecruitHeaderKind.Timer, RecruitSheetLogic.Header(ResumeQueueState.FullEvictable, true, 3.2));
            Assert.AreEqual(RecruitHeaderKind.Timer, RecruitSheetLogic.Header(ResumeQueueState.FullEvictable, false, 0.0));
            Assert.AreEqual(RecruitHeaderKind.Timer, RecruitSheetLogic.Header(ResumeQueueState.Open, true, 0.0));
            Assert.AreEqual(RecruitHeaderKind.Unknown, RecruitSheetLogic.Header(ResumeQueueState.Open, true, double.MaxValue));
            Assert.AreEqual(4, RecruitSheetLogic.Seconds(3.2));
            Assert.AreEqual(0, RecruitSheetLogic.Seconds(-9.0));
        }

        private static RecruitmentService FullQueue(GameWorld w, out double now)
        {
            RecruitmentService r = w.Recruitment;
            now = 1000.0;
            r.Unlock(now);
            int max = w.Defs.Recruitment.maxPendingResumes;
            for (int i = 0; i < max * 4 && r.Pending.Count < max; i++)
            {
                r.Tick(now, 1f, 0);
                now += 100000.0;
            }
            Assert.AreEqual(max, r.Pending.Count);
            return r;
        }

        [Test]
        public void QueueStatesAndTheOpenScreenHold()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(9110);
            double now;
            RecruitmentService r = FullQueue(w, out now);
            int max = r.Pending.Count;
            // All unseen: stopped, and the header says so however long it lasts.
            r.Tick(now, 1f, 0);
            Assert.AreEqual(ResumeQueueState.Stopped, r.QueueState());
            Assert.AreEqual(RecruitHeaderKind.Full, RecruitSheetLogic.Header(r.QueueState(), true, r.NextResumeAt - now));
            Assert.AreEqual(max, r.UnseenCount());
            // One looked at: it may be pushed out; the open screen holds the list.
            Assert.IsTrue(r.MarkSeen(r.Pending[0]));
            Assert.IsFalse(r.MarkSeen(r.Pending[0]), "seen once");
            Assert.AreEqual(ResumeQueueState.FullEvictable, r.QueueState());
            int firstSerial = r.Pending[0].serial;
            for (int i = 0; i < 6; i++)
            {
                now += 100000.0;
                r.HoldArrivals(now);
                r.Tick(now, 1f, 0);
            }
            Assert.AreEqual(max, r.Pending.Count);
            Assert.AreEqual(firstSerial, r.Pending[0].serial, "nothing left while the screen was open");
            Assert.AreEqual(0, r.EvictedSinceAck);
            Assert.AreEqual(RecruitHeaderKind.HeldAtZero, RecruitSheetLogic.Header(r.QueueState(), true, r.NextResumeAt - now));
            // Closed: the waiting arrival comes, one resume leaves and is counted until acknowledged.
            r.ReleaseArrivals();
            int arrived = 0;
            r.ResumeArrived += delegate(Resume x) { arrived++; };
            now += 1.0;
            r.Tick(now, 1f, 0);
            Assert.AreEqual(1, arrived);
            Assert.AreEqual(1, r.EvictedSinceAck);
            Assert.AreNotEqual(firstSerial, r.Pending[0].serial);
            r.AcknowledgeEvictions();
            Assert.AreEqual(0, r.EvictedSinceAck);
        }

        [Test]
        public void SignatureAndNeighbour()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(9111);
            double now;
            RecruitmentService r = FullQueue(w, out now);
            List<Resume> p = r.Pending;
            int s0 = RecruitSheetLogic.Signature(p, p[0]);
            Assert.AreEqual(s0, RecruitSheetLogic.Signature(p, p[0]), "the same list: no card is built again");
            Assert.AreNotEqual(s0, RecruitSheetLogic.Signature(p, p[1]));
            r.MarkSeen(p[3]);
            int s1 = RecruitSheetLogic.Signature(p, p[0]);
            Assert.AreNotEqual(s0, s1, "seen changes a card");
            p[4].onHold = true;
            Assert.AreNotEqual(s1, RecruitSheetLogic.Signature(p, p[0]));
            Assert.AreSame(p[1], RecruitSheetLogic.Neighbour(p, p[0]));
            Assert.AreSame(p[p.Count - 2], RecruitSheetLogic.Neighbour(p, p[p.Count - 1]));
            Assert.IsNull(RecruitSheetLogic.Neighbour(p, new Resume()));
            List<Resume> one = new List<Resume>();
            one.Add(p[0]);
            Assert.IsNull(RecruitSheetLogic.Neighbour(one, p[0]));
        }

        [Test]
        public void ShownResumeIsSeenAfterOneReadableSecond()
        {
            ResumeReadTimer t = new ResumeReadTimer();
            Resume a = new Resume();
            a.serial = 1;
            Resume b = new Resume();
            b.serial = 2;
            Assert.IsFalse(t.Tick(null, true, 1f));
            // T1: 0.5 s is not enough; T2: covered time does not count; the rest adds up.
            Assert.IsFalse(t.Tick(a, true, 0.5f));
            Assert.IsFalse(t.Tick(a, false, 5f));
            Assert.AreEqual(0.5f, t.Seconds, 1e-5f);
            Assert.IsFalse(t.Tick(a, true, 0.4f));
            Assert.IsTrue(t.Tick(a, true, 0.2f));
            // T3: another resume starts from nothing.
            Assert.IsFalse(t.Tick(b, true, 0.9f));
            Assert.IsTrue(t.Tick(b, true, 0.1f));
            // T4: a seen resume asks for nothing.
            a.seen = true;
            Assert.IsFalse(t.Tick(a, true, 3f));
        }

        [Test]
        public void ArrivalSignalCurve()
        {
            Assert.AreEqual(1f, RecruitSignalClock.ArrivalScale(0f), 1e-4f);
            Assert.AreEqual(1.13f, RecruitSignalClock.ArrivalScale(0.2f), 1e-4f);
            Assert.AreEqual(1.12f, RecruitSignalClock.ArrivalScale(0.17f), 0.006f);
            Assert.AreEqual(-7f, RecruitSignalClock.ArrivalDegrees(0.17f), 1e-3f);
            Assert.AreEqual(0.90f, RecruitSignalClock.ArrivalGlow(0.17f), 0.01f);
            Assert.AreEqual(1.05f, RecruitSignalClock.ArrivalScale(0.38f), 0.01f);
            Assert.AreEqual(7f, RecruitSignalClock.ArrivalDegrees(0.38f), 1e-3f);
            Assert.AreEqual(0.68f, RecruitSignalClock.ArrivalGlow(0.38f), 0.02f);
            Assert.AreEqual(0.98f, RecruitSignalClock.ArrivalScale(0.6f), 0.006f);
            Assert.AreEqual(-4f, RecruitSignalClock.ArrivalDegrees(0.6f), 1e-3f);
            Assert.AreEqual(0.25f, RecruitSignalClock.ArrivalGlow(0.6f), 0.02f);
            Assert.AreEqual(1f, RecruitSignalClock.ArrivalScale(0.85f), 1e-4f);
            Assert.AreEqual(0f, RecruitSignalClock.ArrivalDegrees(0.85f), 1e-4f);
            Assert.AreEqual(0f, RecruitSignalClock.ArrivalGlow(0.85f), 1e-4f);
            for (float t = 0f; t <= 0.85f; t += 0.01f)
            {
                Assert.LessOrEqual(RecruitSignalClock.ArrivalScale(t), 1.1301f);
                Assert.LessOrEqual(System.Math.Abs(RecruitSignalClock.ArrivalDegrees(t)), 7.001f);
            }
        }

        [Test]
        public void ArrivalSignalPlaysOnceWaitsWhileBusyAndReminds()
        {
            RecruitSignalClock c = new RecruitSignalClock();
            Assert.IsFalse(c.Step(0f, false, false, false).Moving, "nothing arrived");
            // Busy: held, then played once.
            c.Arrived(false);
            Assert.IsFalse(c.Step(1f, true, true, false).Moving);
            Assert.IsTrue(c.Queued);
            RecruitSignalPose p = c.Step(2f, false, true, false);
            Assert.IsTrue(p.Moving);
            Assert.AreEqual(2f, c.PlayAt, 1e-5f);
            // A second arrival inside the play does not restart it.
            c.Arrived(false);
            p = c.Step(2.2f, false, true, false);
            Assert.AreEqual(1.13f, p.Scale, 1e-3f);
            Assert.AreEqual(2f, c.PlayAt, 1e-5f);
            Assert.IsFalse(c.Queued);
            // Rest after 0.85 s.
            p = c.Step(2.9f, false, true, false);
            Assert.IsFalse(p.Moving);
            Assert.AreEqual(1f, p.Scale, 1e-5f);
            Assert.AreEqual(0f, p.Glow, 1e-5f);
            // Reminders at 3, 6 and 12 s while unread; none in between, none after, none once read.
            p = c.Step(2f + 3.3f, false, true, false);
            Assert.IsTrue(p.Moving);
            Assert.AreEqual(RecruitSignalClock.ReminderScale, p.Scale, 1e-3f);
            Assert.LessOrEqual(p.Glow, RecruitSignalClock.ReminderGlow + 1e-4f);
            Assert.IsFalse(c.Step(2f + 4.5f, false, true, false).Moving);
            Assert.IsTrue(c.Step(2f + 6.1f, false, true, false).Moving);
            Assert.IsFalse(c.Step(2f + 6.1f, false, false, false).Moving, "read: no reminder");
            Assert.IsFalse(c.Step(2f + 6.1f, true, true, false).Moving, "busy: no reminder");
            Assert.IsTrue(c.Step(2f + 12.2f, false, true, false).Moving);
            Assert.IsFalse(c.Step(2f + 13f, false, true, false).Moving);
            Assert.IsFalse(c.Step(2f + 60f, false, true, false).Moving, "still after the third");
            // The open resume screen: the card's dot says it, the rail stays still.
            RecruitSignalClock q = new RecruitSignalClock();
            q.Arrived(true);
            Assert.IsFalse(q.Step(1f, false, true, false).Moving);
        }

        [Test]
        public void ReducedMotionIsAShortFadeOnly()
        {
            RecruitSignalClock c = new RecruitSignalClock();
            c.Arrived(false);
            RecruitSignalPose p = c.Step(5f, false, true, true);
            Assert.IsTrue(p.Moving);
            Assert.AreEqual(1f, p.Scale, 1e-5f);
            Assert.AreEqual(0f, p.Degrees, 1e-5f);
            Assert.AreEqual(0.9f, p.Glow, 1e-4f);
            p = c.Step(5.1f, false, true, true);
            Assert.AreEqual(0.45f, p.Glow, 1e-3f);
            Assert.AreEqual(1f, p.Scale, 1e-5f);
            Assert.IsFalse(c.Step(5.25f, false, true, true).Moving);
            Assert.IsFalse(c.Step(8.3f, false, true, true).Moving, "no reminder nods");
        }

        [Test]
        public void BadgeViewComparesBothChannels()
        {
            RecruitBadgeView a = new RecruitBadgeView();
            RecruitBadgeView b = new RecruitBadgeView();
            Assert.IsTrue(a.Same(b));
            b.Square = true;
            Assert.IsFalse(a.Same(b));
            b.Square = false;
            b.Unseen = true;
            Assert.IsFalse(a.Same(b));
        }

        private static bool SolidNear(GameWorld w, out long x, out long y)
        {
            x = 60;
            for (y = -60; y <= 60; y++)
            {
                // An air cell: the terrain only lets a test put ground where there is none.
                if (w.Terrain.GetMaterial(x, y) == WorldConstants.Air)
                { return true; }
            }
            return false;
        }

        [Test]
        public void BlockMessageNamesItsCause()
        {
            GameWorld w = HardKit.World(9112);
            long x;
            long y;
            Assert.IsTrue(SolidNear(w, out x, out y));
            ProgressionRules rules = w.Defs.Progression;
            // My miner on rock harder than the tool: the strength needed.
            byte hard = 0;
            for (int m = 1; m <= w.Defs.Materials.MaxId; m++)
            {
                MaterialDef d = w.Defs.Materials.Get((byte)m);
                if (d != null && d.Hardness > w.Player.Power && rules.TierOf((byte)m) != ProgressionRules.NeverTier)
                {
                    hard = (byte)m;
                    break;
                }
            }
            Assert.AreNotEqual(0, hard, "some ore is harder than the first tool");
            Assert.IsTrue(w.Terrain.SetCell(x, y, hard));
            BlockMessage msg = BlockMessageLogic.Select(w, true, 1, 0, x, y);
            Assert.AreEqual(BlockMessageKind.NeedPower, msg.Kind);
            Assert.AreEqual(w.Defs.Materials.Get(hard).Hardness, msg.Need);
            Assert.AreEqual(0, msg.Tier);
            Assert.AreEqual(BlockMessageKind.None, BlockMessageLogic.Select(w, true, 0, 0, x, y).Kind, "nothing was too hard");
            Assert.AreEqual(BlockMessageKind.None, BlockMessageLogic.Select(w, true, 0, 3, x, y).Kind, "a level block is never my miner's");
            // A worker on the same cell: the level, with the tier's ore. Never the strength.
            int tier = rules.TierOf(hard);
            int stratum = w.Rights.StratumTier(x, y);
            if (stratum != ProgressionRules.NeverTier && stratum > tier)
            {
                tier = stratum;
            }
            msg = BlockMessageLogic.Select(w, false, 0, 2, x, y);
            Assert.AreEqual(BlockMessageKind.NeedLevel, msg.Kind);
            Assert.AreEqual(tier, msg.Tier);
            Assert.AreEqual(rules.RequiredLevelOfTier(tier), msg.Need);
            Assert.AreEqual(BlockMessageKind.None, BlockMessageLogic.Select(w, false, 4, 0, x, y).Kind, "hard rock is no level block");
            // Soft ground my tool can break: no strength message. Air: nothing at all.
            Assert.IsTrue(w.Terrain.SetCell(x + 1, y, HardKit.Mat(w, "Soil")));
            Assert.AreEqual(BlockMessageKind.None, BlockMessageLogic.Select(w, true, 1, 0, x + 1, y).Kind);
            Assert.AreEqual(BlockMessageKind.None, BlockMessageLogic.Select(w, true, 1, 0, x + 2, y).Kind);
            Assert.AreEqual(BlockMessageKind.None, BlockMessageLogic.Select(w, false, 0, 1, x + 2, y).Kind);
        }
    }
}
