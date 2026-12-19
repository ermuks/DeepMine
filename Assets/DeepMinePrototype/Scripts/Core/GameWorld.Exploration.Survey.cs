using System;
using System.Collections.Generic;

namespace DeepMine
{
    [Serializable]
    public struct SurveyPatch
    {
        public long X, Y;
        public FindKind Kind;
        public bool Trace;
    }

    public sealed partial class GameWorld
    {
        // An old loaded game can have thousands of surveyed cells. Only inspect
        // patches from the nearest nine 8 m buckets on each ordinary scan.
        private readonly Dictionary<long, List<int>> fieldBuckets = new Dictionary<long, List<int>>();
        private readonly HashSet<long> patchNodes = new HashSet<long>();
        private readonly List<int> localPatches = new List<int>();
        private bool plannedManual;
        private int plannedRelic;
        public bool InGlowGarden { get; private set; }
        public bool LastWasTrace { get; private set; }
        public IReadOnlyList<int> LocalPatches => localPatches;

        // The first fossil teaches reading traces. A crystal can be read as a
        // stronger resonance, and a lantern always gives an independent lead.
        public int SurveyRadius => LanternSignalMeters +
            (Exploration.Fossils > 0 ? 22 : 0) + (legacySurvey ? 18 : 0) + (Exploration.Crystals > 0 ? 9 : 0) + legacyRange;
        private const int FieldWidth = 8 * WorldConstants.CellsPerMeter;

        private static long FieldKey(long x, long y) => DMath.PackXY((int)x, (int)y);
        private static long FieldCol(long x) => DMath.FloorDiv(x, FieldWidth);
        private static bool IsSpecimen(FindKind k) => k == FindKind.Fossil || k == FindKind.Spring ||
            k == FindKind.Cavern || k == FindKind.Crystal;

        private void ResetFieldSurvey()
        {
            double remaining = Exploration.SpringUntil - Clock.SimTime;
            Exploration.SpringUntil = remaining > 0 ? Clock.SimTime + Math.Min(remaining, 30) : 0;
            plannedManual = InGlowGarden = LastWasTrace = false;
            plannedRelic = -1;
            patchNodes.Clear();
            fieldBuckets.Clear();
            localPatches.Clear();
            for (int i = 0; i < Exploration.Patches.Count; i++)
                IndexPatch(i);
        }

        private void IndexPatch(int index)
        {
            var patch = Exploration.Patches[index];
            patchNodes.Add(FieldKey(patch.X, patch.Y));
            long bucket = FieldKey(FieldCol(patch.X), FieldCol(patch.Y));
            if (!fieldBuckets.TryGetValue(bucket, out var indices))
                fieldBuckets.Add(bucket, indices = new List<int>());
            indices.Add(index);
        }

        private void UpdateFieldSurvey()
        {
            // Keep an imprint when a visible specimen was removed by a worker,
            // an automatic shot or another seam's spillover before the manual hit.
            foreach (var f in localFinds)
            {
                if (IsSpecimen(f.Kind) && !Terrain.IsSolid(f.X, f.Y) &&
                    !patchNodes.Contains(FieldKey(f.X, f.Y)))
                {
                    var patch = new SurveyPatch { X = f.X, Y = f.Y, Kind = f.Kind, Trace = true };
                    Exploration.Patches.Add(patch);
                    IndexPatch(Exploration.Patches.Count - 1);
                    ++Exploration.Traces;
                }
            }
            long col = FieldCol(scanX), row = FieldCol(scanY);
            InGlowGarden = false;
            localPatches.Clear();
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                if (!fieldBuckets.TryGetValue(FieldKey(col + i, row + j), out var indices)) continue;
                foreach (int index in indices)
                {
                    var patch = Exploration.Patches[index];
                    long dx = patch.X - scanX, dy = patch.Y - scanY;
                    long d2 = dx * dx + dy * dy;
                    if (d2 > FieldWidth * FieldWidth) continue;
                    localPatches.Add(index);
                    if (!patch.Trace && (patch.Kind == FindKind.Crystal || patch.Kind == FindKind.Cavern)
                        && d2 <= 400 * 400) InGlowGarden = true;
                }
            }
        }

        private void SurveyTrace(long x, long y)
        {
            // Still requires a successful direct hit on real ground. The imprint
            // radius of 1.8 m does not apply to buried relics, oil or ore.
            int best = -1;
            long limit = legacySurvey ? 360 * 360 : 180 * 180;
            foreach (int i in localPatches)
            {
                var s = Exploration.Patches[i];
                if (!s.Trace) continue;
                long dx = x - s.X, dy = y - s.Y;
                long distance = dx * dx + dy * dy;
                if (distance > limit) continue;
                limit = distance;
                best = i;
            }
            if (best < 0) return;
            SurveyPatch patch = Exploration.Patches[best];
            patch.Trace = false;
            Exploration.Patches[best] = patch;
            ++Exploration.BrushFinds;
            LastFind = new DigFind(patch.X, patch.Y, patch.Kind);
            LastFindCells = 0;
            LastFindGrams = 0;
            LastWasTrace = true;
            RecordPatch(LastFind, true);
            ++FindSerial;
            scanDelay = 0;
        }

        private void RecordPatch(DigFind find, bool trace)
        {
            if (!IsSpecimen(find.Kind)) return;
            if (!trace)
            {
                if (patchNodes.Contains(FieldKey(find.X, find.Y))) return;
                Exploration.Patches.Add(new SurveyPatch { X = find.X, Y = find.Y, Kind = find.Kind });
                IndexPatch(Exploration.Patches.Count - 1);
            }
            if (find.Kind == FindKind.Fossil) ++Exploration.Fossils;
            else if (find.Kind == FindKind.Spring)
            {
                ++Exploration.Springs;
                if (ContinuousMining)
                {
                    // A second spring refreshes the effect, never stacks it.
                    Exploration.SpringUntil = Clock.SimTime + 30;
                    return;
                }
                // The player opens the spring and shares it only with nearby
                // active workers. It cannot revive a worker out for the shift.
                Player.Stamina = Math.Min(Player.MaxStamina, Player.Stamina + Player.MaxStamina * .3f);
                foreach (var worker in Crew.Workers)
                {
                    if (worker.StageOut || worker.StageHidden || worker.Stamina <= 0 || worker.Stamina >= worker.MaxStamina) continue;
                    double dx = worker.Motor.X - (find.X + .5) * WorldConstants.CellSize;
                    double dy = worker.Motor.Y - (find.Y + .5) * WorldConstants.CellSize;
                    if (dx * dx + dy * dy > 9) continue;
                    worker.Stamina = Math.Min(worker.MaxStamina, worker.Stamina + worker.MaxStamina * .3f);
                    ++Exploration.Restored;
                }
            }
            else
            {
                if (find.Kind == FindKind.Crystal) ++Exploration.Crystals;
                ++Exploration.Gardens;
            }
        }
    }
}
