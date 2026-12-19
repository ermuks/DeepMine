using System;
using System.Collections.Generic;

namespace DeepMine
{
    // Old field and room records are import-only. Never create a second world
    // or continue a construction queue when opening an existing mine.
    [Serializable]
    public sealed class BasinSave
    {
        public bool ReserveCuts;
        public int Crosscuts, CutsUsed, CrosscutCells;
        public List<LegacyPost> Regions;
    }

    [Serializable]
    public sealed class LegacyPost
    {
        public int Id, LinkPhase;
        public bool UpperLine;
        public int[] At, State;

        internal bool Earned(int kind) => At?.Length == 12 && State?.Length == 42 * 24 &&
            (uint)At[kind] < State.Length && State[At[kind]] == 3;
    }

    [Serializable]
    public sealed class OldNestSave
    {
        [Serializable]
        public sealed class Site
        {
            public int Deliveries, HeartIndex, Kind;
            public double X, Y;
        }
        public int version;
        public List<Site> rooms, pending;
        public int surveyLines, pumpLines, crosscuts, cutsUsed, crosscutCells;
        public bool reserveCuts;
    }

    [Serializable]
    public sealed class DigProgress
    {
        public int version, cuts, used, cells;
        public bool reserve;
        public int oldGear, oldSurveyRange, oldYield;
        public bool oldWater, oldSurvey;
    }

    public sealed partial class GameWorld
    {
        private int legacyGear, legacyRange;
        private bool legacyWater, legacySurvey;

        public DigProgress CaptureDigProgress() => !StageRules ? null : new DigProgress {
            version = 1, cuts = Crosscuts, used = CutsUsed, cells = CrosscutCells,
            reserve = !CrosscutArmed, oldGear = legacyGear, oldWater = legacyWater,
            oldSurvey = legacySurvey, oldSurveyRange = legacyRange, oldYield = OilLegacyYield
        };

        public void RestoreDigProgress(DigProgress data, OldNestSave old = null, BasinSave first = null)
        {
            if (data == null || data.version == 0)
            {
                data = new DigProgress();
                if (old != null && old.version != 0)
                {
                    data.cuts = old.crosscuts;
                    data.reserve = old.reserveCuts;
                    data.used = old.cutsUsed;
                    data.cells = old.crosscutCells;
                    ImportEarned(data, old.rooms, true);
                    ImportEarned(data, old.pending, false);
                    for (int i=0; i<10; i++)
                        if ((old.surveyLines & (1 << i)) != 0) data.oldSurveyRange += 2;
                        else if ((old.pumpLines & (1 << i)) != 0) data.oldYield += 25;
                }
                else if (first != null)
                {
                    data.cuts = first.Crosscuts;
                    data.reserve = first.ReserveCuts;
                    data.used = first.CutsUsed;
                    data.cells = first.CrosscutCells;
                    var posts = new LegacyPost[20];
                    if (first.Regions != null)
                        foreach (var post in first.Regions)
                        {
                            if (post == null || (uint)post.Id >= posts.Length || posts[post.Id] != null) continue;
                            posts[post.Id] = post;
                            if (post.Earned(11)) data.oldGear |= 1 << post.Id;
                            data.oldWater |= post.Earned(2);
                            data.oldSurvey |= post.Earned(8);
                        }
                    for (int i=0; i<20; i+=2)
                    {
                        if (posts[i]?.LinkPhase != 2 || posts[i+1]?.LinkPhase != 2) continue;
                        if (posts[i].UpperLine) data.oldSurveyRange += 2;
                        else data.oldYield += 25;
                    }
                }
                legacyGear = data.oldGear;
                data.oldYield += 50 * LegacyBonus(9);
            }
            legacyGear = data.oldGear & 0xfffff;
            legacyWater = data.oldWater;
            legacySurvey = data.oldSurvey;
            legacyRange = Math.Min(20,Math.Max(0,data.oldSurveyRange));
            OilLegacyYield = Math.Min(350,Math.Max(0,data.oldYield));
            CrosscutArmed = !data.reserve;
            Crosscuts = Math.Min(3,Math.Max(0,data.cuts));
            CutsUsed = Math.Max(0,data.used);
            CrosscutCells = Math.Max(0,data.cells);
            HaulChargeCount = 0;
        }

        private void ImportEarned(DigProgress data, List<OldNestSave.Site> items, bool positioned)
        {
            if (items == null) return;
            foreach (var site in items)
            {
                if (site == null || site.Deliveries <= 0) continue;
                if (site.Kind == 2) data.oldWater = true;
                if (site.Kind == 8) data.oldSurvey = true;
                if (site.Kind == 11 && (uint)site.HeartIndex < 20) data.oldGear |= 1 << site.HeartIndex;
                if (!positioned || site.Deliveries < ColonyRoadThreshold) continue;
                var tile = ColonyAt((int)Math.Floor(site.X),(int)Math.Floor(site.Y));
                if (tile != null) tile.LegacyBoost = true;
            }
        }

        private int LegacyBonus(int band)
        {
            int pair = (legacyGear >> (band*2)) & 3;
            return (pair & 1) + (pair >> 1);
        }

        private void OutpostGear(PlayerAgent p)
        {
            if (legacyGear == 0) return;
            p.Backpack.CapacityGrams += p.Backpack.CapacityGrams * LegacyBonus(0)/10;
            p.MaxStamina *= 1f+.08f*LegacyBonus(1);
            p.MineRate *= 1f+.06f*LegacyBonus(4);
            p.ClimbSpeed *= 1f+.1f*LegacyBonus(5);
        }

        private void OutpostGear(ref HirePreview s)
        {
            if (legacyGear == 0) return;
            s.WalkSpeedMps *= 1f+.06f*LegacyBonus(2);
            s.MaxStamina *= 1f+.1f*LegacyBonus(3);
            s.BackpackGrams += s.BackpackGrams*LegacyBonus(6)/10;
            s.ClimbSpeedMps *= 1f+.12f*LegacyBonus(7);
            s.MineRate *= 1f+.07f*LegacyBonus(8);
        }
    }
}
