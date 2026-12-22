using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    public class DialogueTests
    {
        [Test]
        public void KoreanParticlesFollowFinalConsonant()
        {
            Assert.AreEqual("피자가", KoreanText.Attach("피자", "이/가"));
            Assert.AreEqual("김밥이", KoreanText.Attach("김밥", "이/가"));
            Assert.AreEqual("햄버거를", KoreanText.Attach("햄버거", "을/를"));
            Assert.AreEqual("삼겹살을", KoreanText.Attach("삼겹살", "을/를"));
            Assert.AreEqual("물로", KoreanText.Attach("물", "으로/로"));
            Assert.AreEqual("밥으로", KoreanText.Attach("밥", "으로/로"));
            Assert.AreEqual("민수예요", KoreanText.Attach("민수", "이에요/예요"));
            Assert.AreEqual("철민이에요", KoreanText.Attach("철민", "이에요/예요"));
        }

        private static List<WorkerAgent> Group(GameWorld w, int count)
        {
            List<WorkerAgent> g = new List<WorkerAgent>();
            for (int i = 0; i < count; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, 6.0 + i * 0.7, 0.0);
                w.Crew.StopWork(a);
                g.Add(a);
            }
            w.Tick(0.6f);
            return g;
        }

        private static List<DialogueLine> Collect(GameWorld w, float seconds)
        {
            List<DialogueLine> lines = new List<DialogueLine>();
            System.Action<DialogueLine> h = l => lines.Add(l);
            w.Dialogue.LineSpoken += h;
            TestWorlds.Run(w, seconds, 1f / 20f);
            w.Dialogue.LineSpoken -= h;
            return lines;
        }

        [Test]
        public void SampleConversationFlowIsReproduced()
        {
            GameWorld w = TestWorlds.New(5);
            List<WorkerAgent> g = Group(w, 2);
            foreach (WorkerAgent a in g)
            {
                a.Mood.hunger = 90f;
            }
            w.Dialogue.MinCooldown = 1e6f;
            w.Dialogue.MaxCooldown = 1e6f;
            DialogueSession s = w.Dialogue.ForceSession(g, "food");
            List<DialogueLine> first = Collect(w, 16f);
            Assert.GreaterOrEqual(first.Count, 3);
            Assert.AreEqual("complain_hunger", first[0].Intent);
            Assert.IsTrue(s.Memory.ContainsKey("food") || s.Ending, "topic memory is kept");
        }

        [Test]
        public void LeaveLineOnlyWhenBackpackReallyIs99Percent()
        {
            Assert.IsFalse(LeaveLineSpoken(0.5f));
            Assert.IsTrue(LeaveLineSpoken(0.995f));
        }

        private static bool LeaveLineSpoken(float fill)
        {
            GameWorld w = TestWorlds.New(9);
            List<WorkerAgent> g = Group(w, 2);
            WorkerAgent a = g[0];
            byte soil = w.Defs.Materials.IdOf("Soil");
            long cap = a.Backpack.CapacityGrams;
            long cells = (long)(cap * fill / 150.0);
            a.Backpack.Add(soil, cells, 150);
            a.Backpack.CapacityGrams = (long)(a.Backpack.MassGrams / fill);
            w.Dialogue.ForceSession(g, "mining");
            w.Dialogue.InjectEvent("leave_unload", a);
            List<DialogueLine> lines = Collect(w, 3f);
            foreach (DialogueLine l in lines)
            {
                if (l.MoveId == "ev_leave_full")
                {
                    Assert.AreEqual(a.Id, l.SpeakerId);
                    Assert.GreaterOrEqual(a.Backpack.Fill01, 0.99f);
                    return true;
                }
            }
            return false;
        }

        [Test]
        public void RainWarningNeverSpokenOnDryDays()
        {
            int rainy = 0;
            for (int seed = 1; seed <= 6; seed++)
            {
                Assert.AreEqual(0, CountRainWarnings(seed, false), "no present-tense rain talk without rain");
                rainy += CountRainWarnings(seed, true);
            }
            Assert.Greater(rainy, 0, "rain warning appears when it rains and the speaker was on the surface");
        }

        private static int CountRainWarnings(int seed, bool raining)
        {
            GameWorld w = TestWorlds.New((ulong)seed);
            long segment = 1;
            while ((w.Environment.WeatherAtSegment(segment) == WeatherKind.Rain) != raining || (w.Environment.WeatherAtSegment(segment - 1) == WeatherKind.Rain) != raining)
            {
                segment++;
            }
            w.Clock.GameMinutes = segment * EnvironmentState.SegmentMinutes + 60.0;
            List<WorkerAgent> g = Group(w, 3);
            Assert.AreEqual(raining, w.Environment.IsRaining);
            WorkerAgent leaver = g[0];
            leaver.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 34, 150);
            leaver.Backpack.CapacityGrams = leaver.Backpack.MassGrams;
            w.Dialogue.ForceSession(g, "mining");
            w.Dialogue.InjectEvent("leave_unload", leaver);
            int count = 0;
            foreach (DialogueLine l in Collect(w, 12f))
            {
                if (l.MoveId == "ev_rain_warn")
                {
                    count++;
                }
            }
            return count;
        }

        [Test]
        public void JoinerNeverUsesMemoryItDidNotHear()
        {
            for (int seed = 1; seed <= 5; seed++)
            {
                GameWorld w = TestWorlds.New((ulong)(30 + seed));
                List<WorkerAgent> g = Group(w, 3);
                WorkerAgent joiner = g[2];
                List<WorkerAgent> pair = new List<WorkerAgent> { g[0], g[1] };
                foreach (WorkerAgent a in pair)
                {
                    a.Mood.hunger = 95f;
                }
                DialogueSession s = w.Dialogue.ForceSession(pair, "food");
                TestWorlds.RunUntil(w, () => s.Memory.ContainsKey("drink") || s.Ending || !w.Dialogue.Sessions.Contains(s), 30f, 1f / 20f);
                if (!s.Memory.ContainsKey("food"))
                { continue; }
                Assert.IsFalse(s.Heard(joiner.Id, "food"));
                List<DialogueLine> after = new List<DialogueLine>();
                w.Dialogue.LineSpoken += l => after.Add(l);
                w.Dialogue.InjectEvent("arrival", joiner);
                TestWorlds.Run(w, 15f, 1f / 20f);
                bool heardViaInvite = false;
                foreach (DialogueLine l in after)
                {
                    if (l.Intent == "invite")
                    {
                        heardViaInvite = true;
                    }
                    if (l.SpeakerId == joiner.Id && !heardViaInvite)
                    {
                        Assert.IsFalse(l.Text.Contains(s.Memory["food"]), "joiner mentioned food it never heard: " + l.Text);
                    }
                }
            }
        }

        [Test]
        public void ArrivalBurstsDoNotInterruptRepliesOrBypassTheRestPeriod()
        {
            var w = TestWorlds.New(611);
            var g = Group(w, 2);
            w.Dialogue.ClearAll();
            w.Dialogue.MinCooldown = w.Dialogue.MaxCooldown = 60;
            var s = w.Dialogue.ForceSession(g, "greeting");
            int start = w.Dialogue.Log.Count;
            for (int i = 0; i < 300; ++i)
            {
                w.Dialogue.InjectEvent("arrival", g[i % 2]);
                w.Dialogue.Tick(.05f);
                w.Clock.SimTime += .05;
            }
            Assert.AreEqual(start + 2, w.Dialogue.Log.Count);
            Assert.AreEqual(0, w.Dialogue.Sessions.Count);
            var first = w.Dialogue.Log[start];
            var reply = w.Dialogue.Log[start + 1];
            Assert.AreEqual("ev_arrival", first.MoveId);
            Assert.AreEqual(g[0].Id, first.SpeakerId);
            Assert.AreEqual("ev_welcome", reply.MoveId);
            Assert.AreEqual(g[1].Id, reply.SpeakerId);
            Assert.AreEqual(s.Id, reply.SessionId);
            Assert.GreaterOrEqual(reply.Time - first.Time, first.Duration);
        }

        [TestCase(Language.Korean)]
        [TestCase(Language.English)]
        public void SmallTalkReusesHeardWordsAndStopsOnTopic(Language language)
        {
            var w = TestWorlds.New(1318);
            var g = Group(w, 2);
            var d = w.Dialogue;
            d.ClearAll();
            d.MaxSessions = 1;
            var previous = w.Defs.Loc.Current;
            try
            {
                w.Defs.Loc.Current = language;
                foreach (var words in w.Defs.Dialogue.words)
                {
                    Assert.Greater(words.Count, 1, words.id);
                    Assert.AreEqual(words.Count, words.en.Length, words.id);
                    Assert.AreEqual(words.Count, new HashSet<string>(words.ko).Count, words.id);
                    Assert.AreEqual(words.Count, new HashSet<string>(words.en).Count, words.id);
                }
                var food = new HashSet<string>();
                string lastFood = null;
                foreach (string topic in new[] { "food", "mining", "break", "hobby", "monologue" })
                {
                    for (int i = 0; i < 48; i++)
                    {
                        var s = d.ForceSession(topic == "monologue" ? g.GetRange(0, 1) : g, topic);
                        int speaker = -1;
                        for (int k = 0; k < 3 && !s.Ending; k++)
                        {
                            w.Clock.SimTime = s.NextLineAt;
                            d.Tick(.05f);
                            Assert.AreEqual(k + 1, s.Turn, topic);
                            var line = d.Log[d.Log.Count - 1];
                            Assert.AreEqual(s.Id, line.SessionId);
                            Assert.AreEqual(topic, line.Topic);
                            Assert.AreNotEqual(speaker, line.SpeakerId);
                            speaker = line.SpeakerId;
                            Assert.IsNotEmpty(line.Text);
                            StringAssert.DoesNotContain("{", line.Text);
                            StringAssert.DoesNotContain("}", line.Text);
                            if (topic != "food" || k == 2) continue;
                            string key = k == 0 ? "food" : "drink";
                            StringAssert.Contains(s.Memory[key], line.Text);
                            foreach (var a in g) Assert.IsTrue(s.Heard(a.Id, key));
                            if (k == 0)
                            {
                                Assert.AreNotEqual(lastFood, s.Memory[key]);
                                food.Add(lastFood = s.Memory[key]);
                            }
                        }
                        Assert.IsTrue(s.Ending);
                        if (topic == "monologue") Assert.AreEqual(1, s.Turn);
                        else Assert.That(s.Turn, Is.InRange(2, 3));
                        if (topic == "food") Assert.AreEqual(3, s.Turn);
                    }
                }
                Assert.Greater(food.Count, 15, "Use more than the old 15-food list.");
            }
            finally { w.Defs.Loc.Current = previous; }
        }

        [Test]
        public void GroupsAreSmallAndBudgeted()
        {
            GameWorld w = TestWorlds.New(4);
            for (int i = 0; i < 40; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, 5.0 + (i % 8) * 0.3, 0.0);
                w.Crew.StopWork(a);
            }
            for (int i = 0; i < 40 * 20; i++)
            {
                w.Tick(0.05f);
                Assert.LessOrEqual(w.Dialogue.Sessions.Count, w.Dialogue.MaxSessions);
                foreach (DialogueSession s in w.Dialogue.Sessions)
                {
                    Assert.LessOrEqual(s.Participants.Count, 5);
                    HashSet<string> seen = new HashSet<string>();
                    foreach (string id in s.UsedMoves)
                    {
                        Assert.IsTrue(seen.Add(id));
                    }
                }
            }
            Assert.Greater(w.Dialogue.LinesSpoken, 0);
        }
    }

    public class SaveLoadTests
    {
        [Test]
        public void SaveRoundTripRestoresWorldExactly()
        {
            GameWorld a = TestWorlds.New(77);
            a.Wallet.Earn(500000000);
            a.Upgrades.TryBuy("player.range");
            a.Upgrades.TryBuy("crew.recruit");
            a.ApplyAllStats();
            a.Tick(0.1f);
            a.Recruitment.Pending.Add(a.Recruitment.Generate(50, 2, 1.0));
            WorkerAgent hired = a.Hire(a.Recruitment.Pending[0]);
            Assert.IsNotNull(hired);
            DebugWorldTools.Carve(a, 20.0, -12.0, 23.4, 0.0);
            Backpack bag = a.Player.Backpack;
            a.Mining.Strike(MiningShape.Make(MiningShapeType.Circle, 30, 1, -500, -300, 1, 0), 10, bag, new StrikeResult(a.Defs.Materials.Count));
            a.Clock.GameMinutes = 3333.0;
            a.Environment.Update(a.Clock.GameMinutes);

            SaveData data = SaveSystem.Capture(a, new SettingsSave());
            string json = JsonUtility.ToJson(data);
            SaveData parsed = JsonUtility.FromJson<SaveData>(json);
            GameWorld b = new GameWorld(TestWorlds.Load(), (ulong)parsed.seed);
            b.Terrain.UseBackgroundThreads = false;
            b.NewGame();
            SaveSystem.Apply(b, parsed);

            Assert.AreEqual(a.Wallet.BalanceCents, b.Wallet.BalanceCents);
            Assert.AreEqual(a.Upgrades.Level("player.range"), b.Upgrades.Level("player.range"));
            Assert.AreEqual(a.Crew.Count, b.Crew.Count);
            Assert.AreEqual(JsonUtility.ToJson(hired.Resume), JsonUtility.ToJson(b.Crew.Workers[0].Resume), "resume rolls are not re-randomised");
            Assert.AreEqual(JsonUtility.ToJson(a.Recruitment.Pending.Count > 0 ? a.Recruitment.Pending[0] : null), JsonUtility.ToJson(b.Recruitment.Pending.Count > 0 ? b.Recruitment.Pending[0] : null));
            Assert.AreEqual(a.Environment.Current, b.Environment.Current);
            Assert.AreEqual(a.Clock.Day, b.Clock.Day);
            CollectionAssert.AreEqual(a.Player.Backpack.Counts, b.Player.Backpack.Counts);
            Assert.AreEqual(a.Sales.Quote(a.Player.Backpack, a.SellMultiplierPermille), b.Sales.Quote(b.Player.Backpack, b.SellMultiplierPermille));
            foreach (TerrainChunk ch in a.Terrain.AllChunks)
            {
                if (!ch.Modified)
                { continue; }
                for (int i = 0; i < WorldConstants.ChunkCellCount; i += 13)
                {
                    long x = ch.Coord.OriginCellX + (i & 255);
                    long y = ch.Coord.OriginCellY + (i >> 8);
                    Assert.AreEqual(a.Terrain.GetMaterial(x, y), b.Terrain.GetMaterial(x, y));
                }
            }
            Assert.AreEqual(a.Player.Motor.Nx, b.Player.Motor.Nx);
            Assert.AreEqual(a.Player.Motor.Ny, b.Player.Motor.Ny);
        }

        [Test]
        public void AtomicWriteKeepsBackup()
        {
            string dir = Path.Combine(Path.GetTempPath(), "deepmine_test_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                GameWorld w = TestWorlds.New();
                SaveSystem.WriteAtomic(dir, "slot0", SaveSystem.Capture(w, null));
                w.Wallet.Earn(12345);
                SaveSystem.WriteAtomic(dir, "slot0", SaveSystem.Capture(w, null));
                Assert.IsTrue(File.Exists(Path.Combine(dir, "slot0.json")));
                Assert.IsTrue(File.Exists(Path.Combine(dir, "slot0.json.bak")));
                Assert.IsFalse(File.Exists(Path.Combine(dir, "slot0.json.tmp")));
                SaveData d = SaveSystem.Read(dir, "slot0");
                Assert.AreEqual(w.Wallet.BalanceCents.ToString(), d.wallet);
                File.WriteAllText(Path.Combine(dir, "slot0.json"), "{ broken");
                SaveData fallback = SaveSystem.Read(dir, "slot0");
                Assert.IsNotNull(fallback, "a corrupted main save falls back to the backup");
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }

        [Test]
        public void RleRoundTrip()
        {
            byte[] data = new byte[WorldConstants.ChunkCellCount];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = (byte)((i / 700) % 3 == 0 ? 0 : (i % 17));
            }
            CollectionAssert.AreEqual(data, Rle.Decode(Rle.Encode(data), data.Length));
        }
    }
}
