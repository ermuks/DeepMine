using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// The crew list's order (storyboard S1): one int key per worker and the worker's id as tie-break, so equal keys always
    /// come out in the same order and a re-sort never shuffles workers of one level. Reuses its buffer: sorting 5,000
    /// workers allocates nothing once the buffer has grown.
    /// </summary>
    public sealed class CrewSorter
    {
        public const int Name = 0;
        public const int Rate = 1;
        public const int Speed = 2;
        public const int State = 3;
        /// <summary>The default (S1 2): the strongest worker is the first row.</summary>
        public const int LevelDesc = 4;
        public const int LevelAsc = 5;
        public const int LevelUpSoon = 6;
        public const int Hired = 7;
        /// <summary>Least XP left to TargetLevel first; whoever is there already comes last (S5 4, the ladder's tiles).</summary>
        public const int TowardLevel = 8;
        public const int Count = 9;

        /// <summary>The level TowardLevel sorts toward.</summary>
        public int TargetLevel;

        private struct Entry
        {
            public int Key;
            public int Id;
            public string Name;
            public WorkerAgent Agent;
        }

        private sealed class Order : IComparer<Entry>
        {
            public bool ByName;

            public int Compare(Entry a, Entry b)
            {
                int c = ByName ? string.CompareOrdinal(a.Name, b.Name) : a.Key.CompareTo(b.Key);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            }
        }

        private Entry[] entries = new Entry[64];
        private readonly Order order = new Order();

        /// <summary>True for the sorts a level-up (4, 5) or a sale (6) can make stale.</summary>
        public static bool FollowsLevel(int mode)
        {
            return mode == LevelDesc || mode == LevelAsc || mode == LevelUpSoon || mode == TowardLevel;
        }

        /// <summary>The int the order is sorted by (smaller comes first).</summary>
        public static int Key(int mode, WorkerAgent a, ProgressionRules rules)
        {
            switch (mode)
            {
                case Rate:
                    return -(int)Math.Round(a.Resume.mineRate * 1000f);
                case Speed:
                    return -(int)Math.Round(a.Resume.moveKmh * 100f);
                case State:
                    return (int)a.State;
                case LevelDesc:
                    return -a.Level;
                case LevelAsc:
                    return a.Level;
                case LevelUpSoon:
                    if (a.Level >= rules.MaxLevel)
                    {
                        // Nothing left to reach: after everyone who still levels.
                        return int.MaxValue;
                    }
                    long left = rules.RequiredXpMilli(a.Level) - a.XpMilli;
                    return left <= 0 ? 0 : (left >= int.MaxValue ? int.MaxValue - 1 : (int)left);
                default:
                    // Name (compared as text) and hiring order (the id alone).
                    return 0;
            }
        }

        /// <summary>Whole XP left to `target` (smaller comes first); a worker already there sorts after everyone who is not.</summary>
        public static int TowardKey(WorkerAgent a, ProgressionRules rules, int target)
        {
            if (a.Level >= target)
            { return int.MaxValue; }
            long left = (rules.CumulativeXpMilli(target) - rules.CumulativeXpMilli(a.Level) - a.XpMilli) / 1000;
            return left <= 0 ? 0 : (left >= int.MaxValue ? int.MaxValue - 1 : (int)left);
        }

        /// <summary>Writes the crew into `into` in the order of `mode`.</summary>
        public void Sort(List<WorkerAgent> crew, int mode, bool korean, ProgressionRules rules, List<WorkerAgent> into)
        {
            int n = crew.Count;
            if (entries.Length < n)
            {
                int size = entries.Length;
                while (size < n)
                {
                    size *= 2;
                }
                entries = new Entry[size];
            }
            for (int i = 0; i < n; i++)
            {
                WorkerAgent a = crew[i];
                entries[i].Agent = a;
                entries[i].Id = a.Id;
                entries[i].Name = mode == Name ? a.Name(korean) : null;
                entries[i].Key = mode == TowardLevel ? TowardKey(a, rules, TargetLevel) : Key(mode, a, rules);
            }
            order.ByName = mode == Name;
            Array.Sort(entries, 0, n, order);
            into.Clear();
            for (int i = 0; i < n; i++)
            {
                into.Add(entries[i].Agent);
                entries[i].Agent = null;
                entries[i].Name = null;
            }
        }
    }

    /// <summary>
    /// A row that took a new place after a re-sort settles into it: it starts 16 px towards where it came from and is in
    /// place 0.18 s later (storyboard S1 frame 4; short, so no row crosses another). Not at all with motion reduced.
    /// </summary>
    public static class CrewRowSlide
    {
        public const float Seconds = 0.18f;
        public const float Pixels = 16f;

        /// <summary>-1: the worker went up the list (he comes from below), +1: he went down, 0: he kept his place.</summary>
        public static int Direction(int oldIndex, int newIndex)
        {
            return newIndex < oldIndex ? -1 : (newIndex > oldIndex ? 1 : 0);
        }

        /// <summary>Canvas units from the row's place, on whole pixels; 0 once it has arrived.</summary>
        public static float Offset(int direction, float age, bool reduceMotion)
        {
            if (direction == 0 || reduceMotion || age >= Seconds)
            { return 0f; }
            float k = 1f - Mathf.Clamp01(age / Seconds);
            return Mathf.Round(direction * Pixels * k * k * k);
        }
    }

    /// <summary>
    /// "A worker reached a new ore stage for the first time" (storyboard S1b frame 2): said once per stage, never for a
    /// stage somebody in the crew already had (a hired Lv 20 worker is not growth). Nothing is saved for it: what the
    /// crew has reached is read from the crew itself when the mine is loaded.
    /// </summary>
    public sealed class CrewTierFirst
    {
        /// <summary>The highest ore stage anybody in the crew has (or had when it was last looked at).</summary>
        public int Best { get; private set; }

        public void Reset(int bestOfCrew)
        {
            Best = bestOfCrew;
        }

        /// <summary>Cheap test on every level-up: only a level-up into a stage above Best needs the crew looked at.</summary>
        public bool Candidate(int tierBefore, int tierAfter)
        {
            return tierAfter > tierBefore && tierAfter > Best;
        }

        /// <summary>bestOfOthers: the highest stage among the rest of the crew now. True: this is the first, say it.</summary>
        public bool Reached(int tierAfter, int bestOfOthers)
        {
            bool first = tierAfter > bestOfOthers && tierAfter > Best;
            Best = Mathf.Max(Best, Mathf.Max(tierAfter, bestOfOthers));
            return first;
        }
    }

    [Flags]
    public enum CrewRowChange
    {
        None = 0,
        Level = 1,
        /// <summary>The same worker went up while the row showed him: the number is lit for a moment.</summary>
        LevelUp = 2,
        Xp = 4,
        Tier = 8,
        TierUp = 16
    }

    /// <summary>What a row last wrote of its worker's progress. Reset when the row takes another worker.</summary>
    public struct CrewRowShown
    {
        public int Level;
        public int XpStep;
        public int Tier;

        public void Reset()
        {
            Level = -1;
            XpStep = -1;
            Tier = -1;
        }
    }

    /// <summary>
    /// Decides what of a row has to be written again (level number, XP bar, best ore). Unchanged data answers None and
    /// touches nothing: no string, no mesh, no allocation (the list is bound ten times a second).
    /// </summary>
    public static class CrewRowModel
    {
        /// <summary>The XP bar is 36 px wide: a change under one of its pixels is not written.</summary>
        public const int XpSteps = 36;
        private static readonly string[] levelTexts = new string[257];

        public static int XpStep(WorkerAgent a, ProgressionRules rules)
        {
            if (a.Level >= rules.MaxLevel)
            { return XpSteps; }
            long need = rules.RequiredXpMilli(a.Level);
            if (need <= 0)
            { return XpSteps; }
            long step = a.XpMilli * XpSteps / need;
            return step < 0 ? 0 : (step > XpSteps ? XpSteps : (int)step);
        }

        public static CrewRowChange Update(ref CrewRowShown shown, WorkerAgent a, ProgressionRules rules)
        {
            CrewRowChange c = CrewRowChange.None;
            if (a.Level != shown.Level)
            {
                c |= CrewRowChange.Level;
                if (shown.Level > 0 && a.Level > shown.Level)
                {
                    c |= CrewRowChange.LevelUp;
                }
                shown.Level = a.Level;
            }
            int step = XpStep(a, rules);
            if (step != shown.XpStep)
            {
                c |= CrewRowChange.Xp;
                shown.XpStep = step;
            }
            if (a.Tier != shown.Tier)
            {
                c |= CrewRowChange.Tier;
                if (shown.Tier > 0 && a.Tier > shown.Tier)
                {
                    c |= CrewRowChange.TierUp;
                }
                shown.Tier = a.Tier;
            }
            return c;
        }

        /// <summary>The level as text, made once per level.</summary>
        public static string LevelText(int level)
        {
            if (level < 0 || level >= levelTexts.Length)
            { return level.ToString(CultureInfo.InvariantCulture); }
            if (levelTexts[level] == null)
            {
                levelTexts[level] = level.ToString(CultureInfo.InvariantCulture);
            }
            return levelTexts[level];
        }
    }
}
