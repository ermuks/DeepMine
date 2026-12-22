using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DeepMine
{
    public sealed class DialogueLine
    {
        public double Time;
        public int SessionId;
        public int SpeakerId;
        public string SpeakerName;
        public string Text;
        public string Intent;
        public string Topic;
        public string MoveId;
        public float Duration;
        public bool Monologue;
    }

    public sealed class DialogueSession
    {
        public int Id;
        public readonly List<WorkerAgent> Participants = new List<WorkerAgent>();
        public string Topic;
        public string LastIntent;
        public int LastSpeakerId = -1;
        public int PrevSpeakerId = -1;
        public int AddresseeId = -1;
        public int Turn;
        public double NextLineAt;
        public double StartedAt;
        public bool Ending;
        public readonly Dictionary<string, string> Memory = new Dictionary<string, string>();
        public readonly Dictionary<string, HashSet<int>> HeardBy = new Dictionary<string, HashSet<int>>();
        public readonly HashSet<string> UsedMoves = new HashSet<string>();
        internal string Trigger;
        internal WorkerAgent Actor;
        public readonly HashSet<int> Newcomers = new HashSet<int>();

        public bool Contains(WorkerAgent a)
        {
            return Participants.Contains(a);
        }

        public bool Heard(int workerId, string key)
        {
            HashSet<int> set;
            return Memory.ContainsKey(key) && HeardBy.TryGetValue(key, out set) && set.Contains(workerId);
        }
    }

    /// <summary>
    /// Short ambient exchanges. A move is indexed by its preceding intent or its
    /// event. Keywords are drawn only when speaking and shared with listeners.
    /// </summary>
    public sealed class ConversationDirector
    {
        private sealed class Cond
        {
            public string Subject;
            public string Name;
            public string Op;
            public float Value;
            public bool Negate;
        }

        private sealed class WordBank
        {
            public DialogueWords Words;
            public int Last = -1;
        }

        private struct Part
        {
            public string Literal, Token, Particle;
        }

        private sealed class Move
        {
            public DialogueMoveDef Def;
            public Cond[] Conds;
            public WordBank Bank;
            public string[] RequiredWords;
            public Part[][] Korean, English;
            public int LastTemplate = -1;
        }

        private readonly GameWorld w;
        private readonly Dictionary<string, List<Move>> byIntent = new Dictionary<string, List<Move>>();
        private readonly Dictionary<string, List<Move>> byTrigger = new Dictionary<string, List<Move>>();
        private readonly DialogueTopicDef[] topics;
        private readonly Cond[][] boosts;
        private readonly StringBuilder lineBuffer = new StringBuilder(96);
        private readonly List<WorkerAgent> groupScratch = new List<WorkerAgent>(4);
        private string lastTopic;
        public readonly List<DialogueSession> Sessions = new List<DialogueSession>();
        private readonly Dictionary<int, DialogueSession> sessionOf = new Dictionary<int, DialogueSession>();
        private readonly Dictionary<int, double> cooldownUntil = new Dictionary<int, double>();
        private readonly Dictionary<long, float> intimacy = new Dictionary<long, float>();
        private readonly Queue<string> recentTexts = new Queue<string>();
        private readonly HashSet<string> recentSet = new HashSet<string>();
        public readonly List<DialogueLine> Log = new List<DialogueLine>();
        private readonly List<WorkerAgent> nearScratch = new List<WorkerAgent>();
        private readonly List<KeyValuePair<Move, WorkerAgent>> candScratch = new List<KeyValuePair<Move, WorkerAgent>>();
        private readonly List<float> weightScratch = new List<float>();
        public DeterministicRandom Rng;
        private int nextSessionId = 1;
        private double nextStartCheck;
        private double nextMoodTick;
        private int scanCursor;

        public bool Enabled = true;
        public int MaxSessions = 6;
        public float GroupRadius = 4.5f;
        public float MinCooldown = 60f;
        public float MaxCooldown = 180f;
        public float MonologueChance = 0.04f;
        public int LogCapacity = 400;
        public long LinesSpoken;
        public long RepeatsAvoided;

        public event Action<DialogueLine> LineSpoken;

        public ConversationDirector(GameWorld world, ulong seed)
        {
            w = world;
            Rng = new DeterministicRandom(seed ^ 0xD1A10UL);
            DialogueData data = world.Defs.Dialogue;
            topics = data?.topics ?? Array.Empty<DialogueTopicDef>();
            boosts = new Cond[topics.Length][];
            for (int i = 0; i < topics.Length; ++i)
                boosts[i] = Conditions(topics[i].boost);

            var banks = new Dictionary<string, WordBank>();
            foreach (var words in data?.words ?? Array.Empty<DialogueWords>())
                banks.Add(words.id, new WordBank { Words = words });

            foreach (var def in data?.moves ?? Array.Empty<DialogueMoveDef>())
            {
                var required = new HashSet<string>();
                var move = new Move
                {
                    Def = def,
                    Conds = Conditions(def.cond),
                    Bank = string.IsNullOrEmpty(def.word) ? null : banks[def.word],
                    Korean = Compile(def.ko, banks, required),
                    English = Compile(def.en, banks, required)
                };
                if (move.Bank != null) required.Remove(def.word);
                move.RequiredWords = new string[required.Count];
                required.CopyTo(move.RequiredWords);
                if (!string.IsNullOrEmpty(def.trigger)) Index(byTrigger, def.trigger, move);
                else foreach (var key in def.after) Index(byIntent, key, move);
                MoveCount++;
            }
        }

        public int MoveCount { get; }

        private static Cond[] Conditions(string[] values) =>
            values == null ? Array.Empty<Cond>() : Array.ConvertAll(values, ParseCond);

        private static void Index(Dictionary<string, List<Move>> index, string key, Move move)
        {
            if (!index.TryGetValue(key, out var list)) index.Add(key, list = new List<Move>());
            list.Add(move);
        }

        // Split placeholders once at load. There is no list of word combinations.
        private static Part[][] Compile(string[] templates, Dictionary<string, WordBank> banks, HashSet<string> required)
        {
            if (templates == null) return Array.Empty<Part[]>();
            var result = new Part[templates.Length][];
            for (int t = 0; t < templates.Length; ++t)
            {
                string text = templates[t];
                var parts = new List<Part>();
                int pos = 0;
                while (pos < text.Length)
                {
                    int start = text.IndexOf('{', pos);
                    if (start < 0)
                    {
                        parts.Add(new Part { Literal = text.Substring(pos) });
                        break;
                    }
                    int end = text.IndexOf('}', start + 1);
                    if (end < 0) throw new FormatException("Invalid dialogue template " + text);
                    string slot = text.Substring(start + 1, end - start - 1);
                    int bar = slot.IndexOf('|');
                    string token = bar < 0 ? slot : slot.Substring(0, bar);
                    if (banks.ContainsKey(token)) required.Add(token);
                    parts.Add(new Part { Literal = text.Substring(pos, start - pos), Token = token,
                        Particle = bar < 0 ? null : slot.Substring(bar + 1) });
                    pos = end + 1;
                }
                result[t] = parts.ToArray();
            }
            return result;
        }

        private static Cond ParseCond(string s)
        {
            Cond c = new Cond();
            s = s.Trim();
            if (s.StartsWith("!"))
            {
                c.Negate = true;
                s = s.Substring(1);
            }
            string[] ops = { ">=", "<=", "==", "!=", ">", "<" };
            string lhs = s;
            for (int i = 0; i < ops.Length; i++)
            {
                int k = s.IndexOf(ops[i], StringComparison.Ordinal);
                if (k > 0)
                {
                    lhs = s.Substring(0, k);
                    c.Op = ops[i];
                    float.TryParse(s.Substring(k + ops[i].Length), NumberStyles.Float, CultureInfo.InvariantCulture, out c.Value);
                    break;
                }
            }
            int dot = lhs.IndexOf('.');
            c.Subject = dot > 0 ? lhs.Substring(0, dot) : "world";
            c.Name = dot > 0 ? lhs.Substring(dot + 1) : lhs;
            return c;
        }

        // ------------------------------------------------------------------ state readers

        private float Number(WorkerAgent a, string name)
        {
            switch (name)
            {
                case "hunger":
                    return a.Mood.hunger;
                case "thirst":
                    return a.Mood.thirst;
                case "fatigue":
                    return a.Mood.fatigue;
                case "boredom":
                    return a.Mood.boredom;
                case "mood":
                    return a.Mood.mood;
                case "interest":
                    return a.Mood.interest;
                case "backpack":
                    return a.Backpack.Fill01;
                case "stamina":
                    return a.StaminaFraction;
                case "depth":
                    return (float)a.DepthMeters;
                case "age":
                    return a.Resume != null ? a.Resume.age : 30;
                case "minutesHired":
                    return (float)((w.Clock.SimTime - a.HiredAt) / 60.0);
                default:
                    return 0f;
            }
        }

        private bool Flag(WorkerAgent a, string name, DialogueSession s)
        {
            switch (name)
            {
                case "surface":
                    return a.OnSurface;
                case "underground":
                    return !a.OnSurface;
                case "knowsRain":
                    return w.Environment.IsRaining && (a.OnSurface || w.Clock.SimTime - a.LastSurfaceTime < 150.0);
                case "knowsSnow":
                    return w.Environment.IsSnowing && (a.OnSurface || w.Clock.SimTime - a.LastSurfaceTime < 150.0);
                case "recentSurface":
                    return a.OnSurface || w.Clock.SimTime - a.LastSurfaceTime < 150.0;
                case "justReturned":
                    return w.Clock.SimTime - a.LastReturnTime < 25.0;
                case "recentRare":
                    return w.Clock.SimTime - a.LastRareFindTime < 40.0;
                case "mining":
                    return a.State == WorkerState.Mining;
                case "newbie":
                    return w.Clock.SimTime - a.HiredAt < 600.0;
                case "veteran":
                    return w.Clock.SimTime - a.HiredAt > 1800.0;
                case "newcomer":
                    return s != null && s.Newcomers.Contains(a.Id);
                case "leaving":
                    return a.State == WorkerState.ReturningToCamp;
                default:
                    return false;
            }
        }

        private bool WorldFlag(string name)
        {
            switch (name)
            {
                case "raining":
                    return w.Environment.IsRaining;
                case "snowing":
                    return w.Environment.IsSnowing;
                case "fog":
                    return w.Environment.FogIntensity > 0.4f;
                case "night":
                    return !w.Environment.IsDay;
                case "day":
                    return w.Environment.IsDay;
                case "clear":
                    return w.Environment.Current == WeatherKind.Clear;
                default:
                    return false;
            }
        }

        private float WorldNumber(string name)
        {
            switch (name)
            {
                case "hour":
                    return (float)w.Clock.HourOfDay;
                case "crew":
                    return w.Crew.Count;
                default:
                    return 0f;
            }
        }

        private static bool Compare(float v, string op, float target)
        {
            switch (op)
            {
                case ">=":
                    return v >= target;
                case "<=":
                    return v <= target;
                case ">":
                    return v > target;
                case "<":
                    return v < target;
                case "==":
                    return Math.Abs(v - target) < 1e-4f;
                case "!=":
                    return Math.Abs(v - target) >= 1e-4f;
                default:
                    return v != 0f;
            }
        }

        private bool Check(Cond c, WorkerAgent self, WorkerAgent other, DialogueSession s)
        {
            bool result;
            switch (c.Subject)
            {
                case "self":
                case "other":
                {
                    WorkerAgent a = c.Subject == "self" ? self : other;
                    if (a == null)
                    {
                        result = false;
                        break;
                    }
                    result = c.Op == null ? Flag(a, c.Name, s) : Compare(Number(a, c.Name), c.Op, c.Value);
                    break;
                }
                case "mem":
                    result = s != null && s.Heard(self.Id, c.Name);
                    break;
                case "session":
                    result = s != null && c.Name == "size" && Compare(s.Participants.Count, c.Op, c.Value);
                    break;
                case "pair":
                    result = other != null && Compare(Intimacy(self.Id, other.Id), c.Op, c.Value);
                    break;
                default:
                    result = c.Op == null ? WorldFlag(c.Name) : Compare(WorldNumber(c.Name), c.Op, c.Value);
                    break;
            }
            return c.Negate ? !result : result;
        }

        public float Intimacy(int a, int b)
        {
            long key = a < b ? DMath.PackXY(a, b) : DMath.PackXY(b, a);
            float v;
            return intimacy.TryGetValue(key, out v) ? v : 10f;
        }

        private void AddIntimacy(int a, int b, float amount)
        {
            long key = a < b ? DMath.PackXY(a, b) : DMath.PackXY(b, a);
            intimacy[key] = Math.Min(100f, Intimacy(a, b) + amount);
        }

        // ------------------------------------------------------------------ public event injection

        public DialogueSession SessionOf(WorkerAgent a)
        {
            DialogueSession s;
            sessionOf.TryGetValue(a.Id, out s);
            return s;
        }

        public void InjectEvent(string trigger, WorkerAgent actor)
        {
            if (!Enabled || actor == null || actor.Dismissed || !byTrigger.ContainsKey(trigger)) return;
            DialogueSession s = SessionOf(actor);
            if (s == null)
            {
                if (trigger == "leave_unload" || Sessions.Count >= MaxSessions) return;
                bool routine = trigger == "arrival";
                double now = w.Clock.SimTime;
                if (routine && OnCooldown(actor, now)) return;
                nearScratch.Clear();
                w.Crew.QueryNear(actor.Motor.X, actor.Motor.Y, GroupRadius + 1f, nearScratch);
                groupScratch.Clear();
                groupScratch.Add(actor);
                foreach (var neighbor in nearScratch)
                {
                    if (neighbor == actor || neighbor.Dismissing || neighbor.Dismissed) continue;
                    var nearby = SessionOf(neighbor);
                    if (nearby != null)
                    {
                        // Listen without replacing the subject or restarting the timer.
                        if (routine && !nearby.Ending && nearby.Topic != "monologue" && nearby.Participants.Count < 5)
                        {
                            Join(nearby, actor);
                            return;
                        }
                        continue;
                    }
                    if (routine && OnCooldown(neighbor, now)) continue;
                    groupScratch.Add(neighbor);
                    if (groupScratch.Count == 4) break;
                }
                if (groupScratch.Count < 2) return;
                s = StartSession(groupScratch, trigger == "rare_find" ? "mining" : "greeting");
            }
            // A burst of arrivals can start one exchange, never a queue of interruptions.
            if (s.Ending || s.Turn != 0 || s.Trigger != null || s.Topic == "monologue") return;
            s.Trigger = trigger;
            s.Actor = actor;
            s.NextLineAt = Math.Min(s.NextLineAt, w.Clock.SimTime + 0.8);
        }

        private void Join(DialogueSession s, WorkerAgent a)
        {
            if (s.Contains(a))
            { return; }
            s.Participants.Add(a);
            s.Newcomers.Add(a.Id);
            sessionOf[a.Id] = s;
        }

        public DialogueSession ForceSession(List<WorkerAgent> group, string topic)
        {
            for (int i = 0; i < group.Count; i++)
            {
                DialogueSession old = SessionOf(group[i]);
                if (old != null)
                {
                    EndSession(old, false);
                }
            }
            DialogueSession s = StartSession(group, topic);
            s.NextLineAt = w.Clock.SimTime;
            return s;
        }

        // ------------------------------------------------------------------ tick

        public void Tick(float dt)
        {
            double now = w.Clock.SimTime;
            if (now >= nextMoodTick)
            {
                UpdateMoods((float)(now - nextMoodTick + 1.0));
                nextMoodTick = now + 1.0;
            }
            if (!Enabled)
            { return; }
            if (now >= nextStartCheck)
            {
                nextStartCheck = now + 1.25;
                TryStartSessions(now);
            }
            for (int i = Sessions.Count - 1; i >= 0; i--)
            {
                DialogueSession s = Sessions[i];
                PruneParticipants(s);
                if (s.Participants.Count == 0 || (s.Participants.Count < 2 && s.Trigger == null && !s.Ending && s.Turn > 0 && s.Topic != "monologue"))
                {
                    EndSession(s, true);
                    continue;
                }
                if (now < s.NextLineAt)
                { continue; }
                if (s.Ending)
                {
                    EndSession(s, true);
                    continue;
                }
                if (!SpeakNext(s, now))
                {
                    EndSession(s, true);
                }
            }
        }

        private void PruneParticipants(DialogueSession s)
        {
            for (int i = s.Participants.Count - 1; i >= 0; i--)
            {
                WorkerAgent a = s.Participants[i];
                if (a.Dismissed)
                {
                    s.Participants.RemoveAt(i);
                    sessionOf.Remove(a.Id);
                    continue;
                }
                if (a.State == WorkerState.ReturningToCamp && s.LastSpeakerId != a.Id && s.Trigger == null && s.Participants.Count > 1)
                {
                    double dx = a.Motor.X - s.Participants[(i + 1) % s.Participants.Count].Motor.X;
                    double dy = a.Motor.Y - s.Participants[(i + 1) % s.Participants.Count].Motor.Y;
                    if (dx * dx + dy * dy > 64.0)
                    {
                        s.Participants.RemoveAt(i);
                        sessionOf.Remove(a.Id);
                        SetCooldown(a);
                    }
                }
            }
        }

        private void UpdateMoods(float dt)
        {
            double hour = w.Clock.HourOfDay;
            float mealHunger = (float)(Math.Max(0.0, 1.0 - Math.Abs(hour - 11.5) / 3.0) + Math.Max(0.0, 1.0 - Math.Abs(hour - 18.5) / 3.0));
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                MoodState m = a.Mood;
                float personal = (a.Id % 7) * 3f;
                m.hunger = Clamp(m.hunger + (25f + mealHunger * 70f + personal - m.hunger) * 0.05f * dt);
                bool working = a.State == WorkerState.Mining;
                m.thirst = Clamp(m.thirst + (working ? 0.6f : -0.2f) * dt);
                m.fatigue = Clamp(m.fatigue + (working ? 0.35f : -0.5f) * dt);
                m.boredom = Clamp(m.boredom + (working ? 0.25f : 0.05f) * dt);
                m.mood = Clamp(m.mood + (60f - m.mood) * 0.01f * dt);
                m.interest = Clamp(m.interest + (40f - m.interest) * 0.01f * dt);
            }
        }

        private static float Clamp(float v)
        {
            return v < 0f ? 0f : (v > 100f ? 100f : v);
        }

        private bool OnCooldown(WorkerAgent a, double now)
        {
            double until;
            return cooldownUntil.TryGetValue(a.Id, out until) && now < until;
        }

        private void SetCooldown(WorkerAgent a)
        {
            cooldownUntil[a.Id] = w.Clock.SimTime + Rng.Range(MinCooldown, MaxCooldown);
        }

        private void TryStartSessions(double now)
        {
            List<WorkerAgent> crew = w.Crew.Workers;
            if (crew.Count == 0 || Sessions.Count >= MaxSessions)
            { return; }
            int checks = Math.Min(crew.Count, 24);
            for (int c = 0; c < checks && Sessions.Count < MaxSessions; c++)
            {
                scanCursor = (scanCursor + 1) % crew.Count;
                WorkerAgent a = crew[scanCursor];
                if (a.Dismissing || SessionOf(a) != null || OnCooldown(a, now))
                { continue; }
                if (Rng.NextDouble() > 0.35)
                { continue; }
                nearScratch.Clear();
                w.Crew.QueryNear(a.Motor.X, a.Motor.Y, GroupRadius, nearScratch);
                var group = groupScratch;
                group.Clear();
                group.Add(a);
                for (int i = 0; i < nearScratch.Count && group.Count < 4; i++)
                {
                    WorkerAgent n = nearScratch[i];
                    if (n == a || n.Dismissing || SessionOf(n) != null || OnCooldown(n, now))
                    { continue; }
                    group.Add(n);
                }
                if (group.Count >= 2)
                {
                    StartSession(group, PickTopic(group));
                }
                else if (Rng.Chance(MonologueChance))
                {
                    StartSession(group, "monologue");
                }
                else
                {
                    cooldownUntil[a.Id] = now + Rng.Range(10f, 30f);
                }
            }
        }

        private string PickTopic(List<WorkerAgent> group)
        {
            if (topics.Length == 0)
            { return "smalltalk"; }
            float total = 0f;
            weightScratch.Clear();
            for (int i = 0; i < topics.Length; i++)
            {
                DialogueTopicDef t = topics[i];
                if ((topics.Length > 1 && t.id == lastTopic) || group.Count < t.minParticipants)
                {
                    weightScratch.Add(0f);
                    continue;
                }
                float wgt = t.baseWeight;
                foreach (Cond c in boosts[i])
                {
                    for (int g = 0; g < group.Count; g++)
                    {
                        if (Check(c, group[g], null, null))
                        {
                            wgt += t.baseWeight;
                            break;
                        }
                    }
                }
                weightScratch.Add(wgt);
                total += wgt;
            }
            double r = Rng.NextDouble() * total;
            for (int i = 0; i < topics.Length; i++)
            {
                r -= weightScratch[i];
                if (r <= 0 && weightScratch[i] > 0f)
                { return lastTopic = topics[i].id; }
            }
            return topics[0].id;
        }

        private DialogueSession StartSession(List<WorkerAgent> group, string topic)
        {
            DialogueSession s = new DialogueSession();
            s.Id = nextSessionId++;
            s.Topic = topic;
            s.StartedAt = w.Clock.SimTime;
            s.NextLineAt = w.Clock.SimTime + Rng.Range(0.2f, 1.2f);
            for (int i = 0; i < group.Count; i++)
            {
                s.Participants.Add(group[i]);
                sessionOf[group[i].Id] = s;
            }
            Sessions.Add(s);
            return s;
        }

        private void EndSession(DialogueSession s, bool cooldown)
        {
            for (int i = 0; i < s.Participants.Count; i++)
            {
                WorkerAgent a = s.Participants[i];
                sessionOf.Remove(a.Id);
                if (cooldown)
                {
                    SetCooldown(a);
                    a.Mood.boredom = Clamp(a.Mood.boredom - 25f);
                }
            }
            Sessions.Remove(s);
        }

        // ------------------------------------------------------------------ line selection

        private WorkerAgent FindById(DialogueSession s, int id)
        {
            for (int i = 0; i < s.Participants.Count; i++)
            {
                if (s.Participants[i].Id == id)
                { return s.Participants[i]; }
            }
            return null;
        }

        private bool SpeakerAllowed(Move m, DialogueSession s, WorkerAgent speaker, WorkerAgent actor, out WorkerAgent other)
        {
            DialogueMoveDef d = m.Def;
            string rule = string.IsNullOrEmpty(d.speaker) ? "other" : d.speaker;
            other = FindById(s, s.LastSpeakerId);
            if (other == speaker)
            {
                other = FindById(s, s.PrevSpeakerId);
            }
            switch (rule)
            {
                case "actor":
                    if (speaker != actor)
                    { return false; }
                    break;
                case "addressee":
                    if (speaker.Id != s.AddresseeId)
                    { return false; }
                    break;
                case "any":
                    break;
                default:
                    if (s.Topic != "monologue" && speaker.Id == s.LastSpeakerId)
                    { return false; }
                    break;
            }
            foreach (string key in m.RequiredWords)
                if (!s.Heard(speaker.Id, key)) return false;
            for (int i = 0; i < m.Conds.Length; i++)
            {
                if (!Check(m.Conds[i], speaker, other, s))
                { return false; }
            }
            return true;
        }

        private bool SpeakNext(DialogueSession s, double now)
        {
            string trigger = s.Trigger;
            WorkerAgent actor = s.Actor;
            s.Trigger = null;
            s.Actor = null;
            if (actor != null && !actor.Dismissed && s.Contains(actor) &&
                TrySpeak(s, now, byTrigger[trigger], actor)) return true;
            return byIntent.TryGetValue(s.LastIntent ?? "start", out var choices) &&
                TrySpeak(s, now, choices, null);
        }

        private bool TrySpeak(DialogueSession s, double now, List<Move> choices, WorkerAgent actor)
        {
            candScratch.Clear();
            weightScratch.Clear();
            float total = 0f;
            foreach (Move m in choices)
            {
                if (m.Def.topic != "any" && m.Def.topic != s.Topic) continue;
                for (int p = 0; p < s.Participants.Count; p++)
                {
                    WorkerAgent speaker = s.Participants[p];
                    WorkerAgent other;
                    if (!SpeakerAllowed(m, s, speaker, actor, out other))
                    { continue; }
                    float wgt = Math.Max(0.01f, m.Def.weight);
                    candScratch.Add(new KeyValuePair<Move, WorkerAgent>(m, speaker));
                    weightScratch.Add(wgt);
                    total += wgt;
                }
            }
            if (candScratch.Count == 0)
            { return false; }
            for (int attempt = 0; attempt < 4; attempt++)
            {
                double r = Rng.NextDouble() * total;
                int pick = candScratch.Count - 1;
                for (int i = 0; i < candScratch.Count; i++)
                {
                    r -= weightScratch[i];
                    if (r <= 0)
                    {
                        pick = i;
                        break;
                    }
                }
                Move m = candScratch[pick].Key;
                WorkerAgent speaker = candScratch[pick].Value;
                bool ko = w.Defs.Loc.IsKorean;
                var lines = ko ? m.Korean : m.English;
                if (lines.Length == 0) lines = ko ? m.English : m.Korean;
                if (lines.Length == 0) continue;
                int template = PickIndex(lines.Length, m.LastTemplate);
                var bank = m.Bank;
                int word = bank == null ? -1 : PickIndex(bank.Words.Count, bank.Last);
                string value = bank?.Words.Get(word, ko);
                string text = Render(lines[template], s, speaker, m.Def.word, value, ko);
                if (text == null)
                { continue; }
                if (recentSet.Contains(text) && attempt < 3)
                {
                    RepeatsAvoided++;
                    continue;
                }
                m.LastTemplate = template;
                if (bank != null) bank.Last = word;
                Commit(s, m, speaker, text, value, now);
                return true;
            }
            return false;
        }

        // Draw uniformly from all indices except the previous choice, in one roll.
        private int PickIndex(int count, int previous)
        {
            if (count <= 1) return 0;
            if (previous < 0 || previous >= count) return Rng.Range(0, count);
            int index = Rng.Range(0, count - 1);
            return index < previous ? index : index + 1;
        }

        private string Render(Part[] parts, DialogueSession s, WorkerAgent speaker, string key, string word, bool ko)
        {
            if (parts.Length == 1 && parts[0].Token == null) return parts[0].Literal;
            var other = FindById(s, s.LastSpeakerId);
            lineBuffer.Clear();
            foreach (Part part in parts)
            {
                lineBuffer.Append(part.Literal);
                if (part.Token == null) continue;
                string value = part.Token == key ? word : Resolve(part.Token, s, speaker, other, ko);
                if (string.IsNullOrEmpty(value)) return null;
                lineBuffer.Append(ko && part.Particle != null ? KoreanText.Attach(value, part.Particle) : value);
            }
            return lineBuffer.ToString();
        }

        private string Resolve(string token, DialogueSession s, WorkerAgent self, WorkerAgent other, bool ko)
        {
            if (s.Memory.TryGetValue(token, out var v)) return v;
            ResumeTextData t = w.Defs.ResumeText;
            switch (token)
            {
                case "self":
                    return self.Name(ko);
                case "other":
                    return other != null ? other.Name(ko) : null;
                case "self.hobby":
                    return t.hobbies != null ? t.hobbies.Get(self.Resume.hobby, ko) : null;
                case "other.hobby":
                    return other != null && t.hobbies != null ? t.hobbies.Get(other.Resume.hobby, ko) : null;
                case "self.school":
                    return t.schools != null ? t.schools.Get(self.Resume.school, ko) : null;
                case "self.major":
                    return t.majors != null ? t.majors.Get(self.Resume.major, ko) : null;
                case "self.skill":
                    return t.skills != null ? t.skills.Get(self.Resume.skill, ko) : null;
                case "self.family":
                    return t.families != null ? t.families.Get(self.Resume.family, ko) : null;
                case "self.prevjob":
                    return t.previousJobs != null ? t.previousJobs.Get(self.Resume.previousJob, ko) : null;
                case "depth":
                    return Fmt.Depth(self.DepthMeters);
                case "crew":
                    return w.Crew.Count.ToString(CultureInfo.InvariantCulture);
                case "time":
                    return w.Clock.FormatGameTime().Substring(8);
                case "player":
                    return ko ? "사장님" : "the boss";
                case "lastmat":
                {
                    MaterialDef d = w.Defs.Materials.Get(self.LastStrike != null ? self.LastStrike.BestMaterial : (byte)0);
                    return d != null && d.Id != 0 ? d.Name(ko) : null;
                }
                default:
                    return null;
            }
        }

        private void Commit(DialogueSession s, Move m, WorkerAgent speaker, string text, string word, double now)
        {
            if (word != null)
            {
                s.Memory[m.Def.word] = word;
                var listeners = new HashSet<int>();
                foreach (var worker in s.Participants) listeners.Add(worker.Id);
                s.HeardBy[m.Def.word] = listeners;
            }
            if (s.LastSpeakerId >= 0 && s.LastSpeakerId != speaker.Id)
            {
                AddIntimacy(s.LastSpeakerId, speaker.Id, 0.8f);
            }
            s.UsedMoves.Add(m.Def.id);
            s.AddresseeId = s.LastSpeakerId;
            s.PrevSpeakerId = s.LastSpeakerId;
            s.LastSpeakerId = speaker.Id;
            s.LastIntent = m.Def.intent;
            s.Turn++;
            s.Newcomers.Remove(speaker.Id);
            float duration = Math.Min(6.5f, 2.2f + text.Length * 0.07f);
            s.NextLineAt = now + duration + Rng.Range(0.35f, 1.1f);
            if (m.Def.ends || s.Turn >= 3 || s.Topic == "monologue")
            {
                s.Ending = true;
            }
            DialogueLine line = new DialogueLine();
            line.Time = now;
            line.SessionId = s.Id;
            line.SpeakerId = speaker.Id;
            line.SpeakerName = speaker.Name(w.Defs.Loc.IsKorean);
            line.Text = text;
            line.Intent = m.Def.intent;
            line.Topic = s.Topic;
            line.MoveId = m.Def.id;
            line.Duration = duration;
            line.Monologue = s.Topic == "monologue";
            Log.Add(line);
            if (Log.Count > LogCapacity)
            {
                Log.RemoveAt(0);
            }
            if (recentSet.Add(text))
            {
                recentTexts.Enqueue(text);
                if (recentTexts.Count > 60) recentSet.Remove(recentTexts.Dequeue());
            }
            LinesSpoken++;
            if (LineSpoken != null)
            {
                LineSpoken(line);
            }
        }

        public void ClearAll()
        {
            Sessions.Clear();
            sessionOf.Clear();
            cooldownUntil.Clear();
            lastTopic = null;
        }
    }
}
