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
        public readonly List<KeyValuePair<string, WorkerAgent>> PendingEvents = new List<KeyValuePair<string, WorkerAgent>>();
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
    /// Offline, event/intent based conversation engine (no network, no LLM).
    /// Moves are data (Dialogue.json): an intent that can follow given intents, speaker conditions that are re-checked
    /// against live state at every line, memory writes ("food=$food"), and ko/en templates with Korean particles.
    /// Groups of 2-4 nearby workers are found with the crew spatial hash. Joiners only use memory they actually heard.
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

        private sealed class Move
        {
            public DialogueMoveDef Def;
            public Cond[] Conds;
            public HashSet<string> After;
            public string[] MemoryRefs;
        }

        private readonly GameWorld w;
        private readonly List<Move> moves = new List<Move>();
        private readonly Dictionary<string, float> topicWeights = new Dictionary<string, float>();
        private readonly List<DialogueTopicDef> topics = new List<DialogueTopicDef>();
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
            DialogueData d = world.Defs.Dialogue;
            if (d != null && d.moves != null)
            {
                for (int i = 0; i < d.moves.Length; i++)
                {
                    moves.Add(Compile(d.moves[i]));
                }
            }
            if (d != null && d.topics != null)
            {
                for (int i = 0; i < d.topics.Length; i++)
                {
                    topics.Add(d.topics[i]);
                    topicWeights[d.topics[i].id] = d.topics[i].baseWeight;
                }
            }
        }

        public int MoveCount
        {
            get { return moves.Count; }
        }

        private static Move Compile(DialogueMoveDef def)
        {
            Move m = new Move();
            m.Def = def;
            m.After = new HashSet<string>(def.after ?? new string[0]);
            List<Cond> conds = new List<Cond>();
            if (def.cond != null)
            {
                for (int i = 0; i < def.cond.Length; i++)
                {
                    conds.Add(ParseCond(def.cond[i]));
                }
            }
            m.Conds = conds.ToArray();
            HashSet<string> refs = new HashSet<string>();
            CollectRefs(def.ko, refs);
            CollectRefs(def.en, refs);
            m.MemoryRefs = new string[refs.Count];
            refs.CopyTo(m.MemoryRefs);
            return m;
        }

        private static readonly HashSet<string> MemoryKeys = new HashSet<string> { "food", "food2", "drink", "game", "plan", "material" };

        private static void CollectRefs(string[] templates, HashSet<string> refs)
        {
            if (templates == null)
            { return; }
            for (int t = 0; t < templates.Length; t++)
            {
                string s = templates[t];
                int i = 0;
                while ((i = s.IndexOf('{', i)) >= 0)
                {
                    int j = s.IndexOf('}', i);
                    if (j < 0)
                    { break; }
                    string token = s.Substring(i + 1, j - i - 1);
                    int bar = token.IndexOf('|');
                    string key = bar >= 0 ? token.Substring(0, bar) : token;
                    if (MemoryKeys.Contains(key))
                    {
                        refs.Add(key);
                    }
                    i = j + 1;
                }
            }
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
            if (!Enabled || actor == null)
            { return; }
            DialogueSession s = SessionOf(actor);
            if (s == null && (trigger == "arrival" || trigger == "rare_find" || trigger == "new_hire"))
            {
                nearScratch.Clear();
                w.Crew.QueryNear(actor.Motor.X, actor.Motor.Y, GroupRadius + 1f, nearScratch);
                for (int i = 0; i < nearScratch.Count; i++)
                {
                    DialogueSession other = SessionOf(nearScratch[i]);
                    if (other != null && !other.Ending && other.Participants.Count < 5)
                    {
                        s = other;
                        Join(s, actor);
                        break;
                    }
                }
                if (s == null)
                {
                    List<WorkerAgent> group = new List<WorkerAgent>();
                    group.Add(actor);
                    for (int i = 0; i < nearScratch.Count && group.Count < 4; i++)
                    {
                        WorkerAgent n = nearScratch[i];
                        if (n != actor && SessionOf(n) == null)
                        {
                            group.Add(n);
                        }
                    }
                    if (group.Count < 2 || Sessions.Count >= MaxSessions)
                    { return; }
                    s = StartSession(group, trigger == "rare_find" ? "mining" : "greeting");
                }
            }
            if (s == null)
            { return; }
            s.PendingEvents.Add(new KeyValuePair<string, WorkerAgent>(trigger, actor));
            if (s.NextLineAt > w.Clock.SimTime + 0.8)
            {
                s.NextLineAt = w.Clock.SimTime + 0.8;
            }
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
                if (s.Participants.Count == 0 || (s.Participants.Count < 2 && s.PendingEvents.Count == 0 && !s.Ending && s.Turn > 0 && s.Topic != "monologue"))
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
                if (a.State == WorkerState.ReturningToCamp && s.LastSpeakerId != a.Id && s.PendingEvents.Count == 0 && s.Participants.Count > 1)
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
                List<WorkerAgent> group = new List<WorkerAgent>();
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
            if (topics.Count == 0)
            { return "smalltalk"; }
            float total = 0f;
            weightScratch.Clear();
            for (int i = 0; i < topics.Count; i++)
            {
                DialogueTopicDef t = topics[i];
                if (t.id == "monologue" || t.id == "greeting" || group.Count < t.minParticipants)
                {
                    weightScratch.Add(0f);
                    continue;
                }
                float wgt = t.baseWeight;
                if (t.boost != null)
                {
                    for (int b = 0; b < t.boost.Length; b++)
                    {
                        Cond c = ParseCond(t.boost[b]);
                        for (int g = 0; g < group.Count; g++)
                        {
                            if (Check(c, group[g], null, null))
                            {
                                wgt += t.baseWeight;
                                break;
                            }
                        }
                    }
                }
                weightScratch.Add(wgt);
                total += wgt;
            }
            double r = Rng.NextDouble() * total;
            for (int i = 0; i < topics.Count; i++)
            {
                r -= weightScratch[i];
                if (r <= 0 && weightScratch[i] > 0f)
                { return topics[i].id; }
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

        private bool MoveAllowed(Move m, DialogueSession s, string trigger)
        {
            DialogueMoveDef d = m.Def;
            if (trigger != null)
            { return d.trigger == trigger; }
            if (!string.IsNullOrEmpty(d.trigger))
            { return false; }
            if (s.UsedMoves.Contains(d.id))
            { return false; }
            string last = s.LastIntent ?? "start";
            if (!m.After.Contains(last) && !(last != "start" && m.After.Contains("any")))
            { return false; }
            if (!string.IsNullOrEmpty(d.topic) && d.topic != "any" && d.topic != s.Topic)
            { return false; }
            return true;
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
                case "notActor":
                    if (speaker == actor)
                    { return false; }
                    other = actor;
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
            for (int i = 0; i < m.MemoryRefs.Length; i++)
            {
                string key = m.MemoryRefs[i];
                bool willSet = false;
                if (d.set != null)
                {
                    for (int k = 0; k < d.set.Length; k++)
                    {
                        if (d.set[k].StartsWith(key + "=", StringComparison.Ordinal))
                        {
                            willSet = true;
                        }
                    }
                }
                if (!willSet && !s.Heard(speaker.Id, key))
                { return false; }
            }
            for (int i = 0; i < m.Conds.Length; i++)
            {
                if (!Check(m.Conds[i], speaker, other, s))
                { return false; }
            }
            return true;
        }

        private bool SpeakNext(DialogueSession s, double now)
        {
            string trigger = null;
            WorkerAgent actor = null;
            while (s.PendingEvents.Count > 0)
            {
                KeyValuePair<string, WorkerAgent> ev = s.PendingEvents[0];
                s.PendingEvents.RemoveAt(0);
                if (ev.Value.Dismissed || !s.Contains(ev.Value))
                { continue; }
                trigger = ev.Key;
                actor = ev.Value;
                break;
            }
            if (TrySpeak(s, now, trigger, actor))
            { return true; }
            if (trigger != null)
            { return TrySpeak(s, now, null, null) || s.Turn > 0; }
            if (s.Turn > 0 && TryClose(s, now))
            { return true; }
            return false;
        }

        private bool TryClose(DialogueSession s, double now)
        {
            string saved = s.LastIntent;
            s.LastIntent = "close";
            bool ok = TrySpeak(s, now, null, null);
            if (ok)
            {
                s.Ending = true;
                return true;
            }
            s.LastIntent = saved;
            return false;
        }

        private bool TrySpeak(DialogueSession s, double now, string trigger, WorkerAgent actor)
        {
            candScratch.Clear();
            weightScratch.Clear();
            float total = 0f;
            for (int i = 0; i < moves.Count; i++)
            {
                Move m = moves[i];
                if (!MoveAllowed(m, s, trigger))
                { continue; }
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
                Dictionary<string, string> pendingSets = new Dictionary<string, string>();
                ResolveSets(m, s, pendingSets);
                string text = Render(m, s, speaker, actor, pendingSets);
                if (text == null)
                { continue; }
                if (recentSet.Contains(text) && attempt < 3)
                {
                    RepeatsAvoided++;
                    continue;
                }
                Commit(s, m, speaker, actor, text, pendingSets, now);
                return true;
            }
            return false;
        }

        private void ResolveSets(Move m, DialogueSession s, Dictionary<string, string> output)
        {
            if (m.Def.set == null)
            { return; }
            bool ko = w.Defs.Loc.IsKorean;
            ResumeTextData t = w.Defs.ResumeText;
            for (int i = 0; i < m.Def.set.Length; i++)
            {
                string entry = m.Def.set[i];
                int eq = entry.IndexOf('=');
                if (eq <= 0)
                { continue; }
                string key = entry.Substring(0, eq);
                string val = entry.Substring(eq + 1);
                if (val == "$food")
                {
                    val = PickDifferent(t.foods, ko, s, "food");
                }
                else if (val == "$drink")
                {
                    val = PickDifferent(t.drinks, ko, s, "drink");
                }
                else if (val == "$game")
                {
                    val = PickDifferent(t.games, ko, s, "game");
                }
                output[key] = val;
            }
        }

        private string PickDifferent(LocList list, bool ko, DialogueSession s, string avoidKey)
        {
            if (list == null || list.Count == 0)
            { return "?"; }
            string avoid;
            s.Memory.TryGetValue(avoidKey, out avoid);
            for (int k = 0; k < 6; k++)
            {
                string v = list.Get(Rng.Range(0, list.Count), ko);
                if (v != avoid)
                { return v; }
            }
            return list.Get(0, ko);
        }

        private string Render(Move m, DialogueSession s, WorkerAgent speaker, WorkerAgent actor, Dictionary<string, string> sets)
        {
            bool ko = w.Defs.Loc.IsKorean;
            string[] arr = ko ? m.Def.ko : m.Def.en;
            if (arr == null || arr.Length == 0)
            {
                arr = ko ? m.Def.en : m.Def.ko;
            }
            if (arr == null || arr.Length == 0)
            { return null; }
            string template = arr[Rng.Range(0, arr.Length)];
            WorkerAgent other = FindById(s, s.LastSpeakerId);
            if (other == null || other == speaker)
            {
                other = actor != null && actor != speaker ? actor : FindById(s, s.PrevSpeakerId);
            }
            StringBuilder sb = new StringBuilder();
            int i = 0;
            while (i < template.Length)
            {
                char c = template[i];
                if (c != '{')
                {
                    sb.Append(c);
                    i++;
                    continue;
                }
                int j = template.IndexOf('}', i);
                if (j < 0)
                {
                    sb.Append(template.Substring(i));
                    break;
                }
                string token = template.Substring(i + 1, j - i - 1);
                string particle = null;
                int bar = token.IndexOf('|');
                if (bar >= 0)
                {
                    particle = token.Substring(bar + 1);
                    token = token.Substring(0, bar);
                }
                string value = Resolve(token, s, speaker, other, sets, ko);
                if (value == null)
                { return null; }
                sb.Append(ko && particle != null ? KoreanText.Attach(value, particle) : value);
                i = j + 1;
            }
            return sb.ToString();
        }

        private string Resolve(string token, DialogueSession s, WorkerAgent self, WorkerAgent other, Dictionary<string, string> sets, bool ko)
        {
            string v;
            if (sets.TryGetValue(token, out v))
            { return v; }
            if (s.Memory.TryGetValue(token, out v))
            { return v; }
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

        private void Commit(DialogueSession s, Move m, WorkerAgent speaker, WorkerAgent actor, string text, Dictionary<string, string> sets, double now)
        {
            foreach (KeyValuePair<string, string> kv in sets)
            {
                s.Memory[kv.Key] = kv.Value;
                s.HeardBy[kv.Key] = new HashSet<int>();
            }
            for (int i = 0; i < m.MemoryRefs.Length; i++)
            {
                HashSet<int> set;
                if (!s.HeardBy.TryGetValue(m.MemoryRefs[i], out set))
                { continue; }
                for (int p = 0; p < s.Participants.Count; p++)
                {
                    set.Add(s.Participants[p].Id);
                }
            }
            foreach (KeyValuePair<string, string> kv in sets)
            {
                HashSet<int> set = s.HeardBy[kv.Key];
                for (int p = 0; p < s.Participants.Count; p++)
                {
                    set.Add(s.Participants[p].Id);
                }
            }
            if (s.LastSpeakerId >= 0 && s.LastSpeakerId != speaker.Id)
            {
                AddIntimacy(s.LastSpeakerId, speaker.Id, 0.8f);
            }
            s.UsedMoves.Add(m.Def.id);
            s.AddresseeId = m.Def.speaker == "notActor" && actor != null ? actor.Id : s.LastSpeakerId;
            s.PrevSpeakerId = s.LastSpeakerId;
            s.LastSpeakerId = speaker.Id;
            s.LastIntent = m.Def.intent;
            s.Turn++;
            s.Newcomers.Remove(speaker.Id);
            float duration = Math.Min(6.5f, 2.2f + text.Length * 0.07f);
            s.NextLineAt = now + duration + Rng.Range(0.35f, 1.1f);
            if (m.Def.ends)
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
            recentTexts.Enqueue(text);
            recentSet.Add(text);
            while (recentTexts.Count > 60)
            {
                recentSet.Remove(recentTexts.Dequeue());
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
        }
    }
}
