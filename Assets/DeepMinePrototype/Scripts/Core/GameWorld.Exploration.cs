using System;
using System.Collections.Generic;

namespace DeepMine
{
    [Serializable]
    public sealed class ExplorationSave
    {
        public int Finds, Chains, Collapses, OilSamples, Well, OilLayers;
        public int Fossils, Springs, Gardens, Traces, Restored, GuidedReveals, BrushFinds, Crystals;
        public double SpringUntil;
        public List<SurveyPatch> Patches = new List<SurveyPatch>();
        public List<SideTrace> Veins = new List<SideTrace>();
        public int LeftVeins, RightVeins, VeinCells;
        public long NextTraceDepth;
        public long BonusCells;
        public ExplorationSave Copy()
        {
            var copy = (ExplorationSave)MemberwiseClone();
            copy.Patches = Patches == null ? new List<SurveyPatch>() : new List<SurveyPatch>(Patches);
            copy.Veins = Veins == null ? new List<SideTrace>() : new List<SideTrace>(Veins);
            return copy;
        }
    }

    public enum FindKind { None, Seam, Fossil, Spring, Cavern, Crystal, Oil, Vein, Partition }

    public struct DigFind
    {
        public long X, Y;
        public FindKind Kind;
        public SideTrace Side;
        public int Direction, Layer;
        public DigFind(long x, long y, FindKind kind, int direction = 0, int layer = 0)
        {
            X = x;
            Side = default;
            Y = y;
            Kind = kind;
            Direction = direction;
            Layer = layer;
        }
    }

    public sealed partial class GameWorld
    {
        public ExplorationSave Exploration { get; private set; } = new ExplorationSave();
        private readonly List<DigFind> localFinds = new List<DigFind>(24);
        public const int VisibleFinds = 7;
        public IReadOnlyList<DigFind> LocalFinds => localFinds;
        public int FindRange => (Player.Motor.Y > -10 ? 240 : 480) * (HasRelic(RelicCatalog.Compass) ? 3 : 2)
            * (100 + LanternScanPercent) / 200;
        public DigFind LastFind { get; private set; }
        public int LastFindCells { get; private set; }
        public long LastFindGrams { get; private set; }
        public int FindSerial { get; private set; }
        private float scanDelay;
        private long scanX, scanY, plannedX, plannedY;
        private DigFind plannedFind;
        private StrikeResult extraCut;

        public ExplorationSave CaptureExploration() => Exploration.Copy();

        public void RestoreExploration(ExplorationSave data)
        {
            Exploration = data?.Copy() ?? new ExplorationSave();
            Exploration.Well = Exploration.Well == 1 ? 1 : 0;
            Exploration.OilSamples = Math.Max(0, Exploration.OilSamples);
            localFinds.Clear();
            plannedFind = LastFind = default;
            FindSerial = LastFindCells = 0;
            LastFindGrams = 0;
            scanDelay = 0;
            ResetFieldSurvey();
        }

        // First use of a new haul route feeds the steady draw. Pressure rewards
        // successful manual chains. Neither order counts, nor extra openings, nor
        // repeated trips through an existing route can inflate the estimate.
        public const int SurveyLimit = 5;
        public const int OilRouteLimit = 50, OilChainLimit = 180, LitresPerRoute = 7;
        public int OilRoutes => Math.Min(OilRouteLimit, PassageCount);
        public int OilChains => Math.Max(0, Math.Min(OilChainLimit, Exploration.Chains));
        public int OilSamplesUsed => Math.Max(0, Math.Min(SurveyLimit, Exploration.OilSamples));
        public int OilLegacyYield { get; private set; }

        public int FirstOilLitres(int well)
        {
            int sampleYield = OilSamplesUsed * (well == 1 ? 140 : 56);
            int pumpYield = well == 1 ? 420 + OilChains : 720 + LitresPerRoute * OilRoutes;
            return pumpYield + sampleYield + OilLegacyYield;
        }

        public bool SelectWell(int index)
        {
            if (!CanInstallOilPipe || (uint)index > 1) return false;
            Exploration.Well = index;
            return true;
        }

        // A site's identity is its actual cell. Excavation removes it, so there
        // is no parallel list of collected objects to resurrect on load.
        private void ScanFind(long x, long y, FindKind kind, int direction, int layer = 0, SideTrace side = default)
        {
            if (y < StageFloorCellY || y >= 0) return;
            long dx = x - scanX, dy = y - scanY;
            bool surface = side.Sign != 0 && y >= -16 && StageNumber == 1 && scanY > -80;
            int radius = surface ? Math.Max(FindRange,530) : FindRange;
            if (dx * dx + dy * dy > radius * radius || !Terrain.IsSolid(x, y) ||
                IsProtectedCell(x, y) || Generator.RectMayHaveMagma(x - 3, y - 3, x + 3, y + 3)) return;
            var find = new DigFind(x, y, kind, direction, layer) { Side = side };
            long rank = FindRank(find);
            int index = 0;
            while (index < localFinds.Count && FindRank(localFinds[index]) <= rank) ++index;
            if (localFinds.Count == VisibleFinds)
            {
                if (index >= VisibleFinds && !surface) return;
                int evict = VisibleFinds-1;
                if (surface)
                    while (evict > 0 && localFinds[evict].Side.Sign != 0) evict--;
                localFinds.RemoveAt(evict);
                if (index > evict) index--;
            }
            localFinds.Insert(index, find);
        }

        private long FindRank(DigFind f)
        {
            long dx = f.X - scanX, dy = f.Y - scanY;
            return (dx * dx + dy * dy) / (f.Kind == FindKind.Oil ? 2 : 1);
        }

        // Continuous dipping lenses cross the mine. Only the closest intact
        // outcrop gets a clue, and each geological layer yields one sample.
        private void ScanOilLayer(int depth, int bit)
        {
            if (OilPipeInstalled || Exploration.OilSamples >= SurveyLimit || (Exploration.OilLayers & bit) != 0 ||
                Math.Abs(scanY + depth) > FindRange + 45) return;
            long centre = DMath.FloorDiv(scanX + 55, 110);
            for (int i = 0; i < 9; ++i)
            {
                long col = centre + (i % 2 == 0 ? i / 2 : -(i + 1) / 2);
                long x = col * 110;
                long y = -depth + (long)Math.Round(42 * Math.Sin((col + bit) * .29));
                bool crowded = false;
                foreach (var f in localFinds)
                    if (Math.Abs(f.X - x) < 80 && Math.Abs(f.Y - y) < 80) { crowded = true; break; }
                if (crowded) continue;
                ScanFind(x, y, FindKind.Oil, 0, bit);
                foreach (var f in localFinds) if (f.Layer == bit) return;
            }
        }

        // The same map seed always puts a lens in the same place. These bands
        // are independent of stage unlocks, crew positions and camera movement.
        private void ScanBand(int top, int bottom, int stride)
        {
            int r = FindRange;
            long low = Math.Max(top, -scanY - r), high = Math.Min(bottom - 1, -scanY + r);
            if (low > high) return;
            long left = DMath.FloorDiv(scanX - r, stride), right = DMath.FloorDiv(scanX + r, stride);
            for (long row = (low - top) / stride; row <= (high - top) / stride; ++row)
            for (long col = left; col <= right; ++col)
            {
                ulong h = DMath.Hash2(col, top + row, Seed ^ 0xC012D1EUL);
                long x = col * stride + stride / 5 + (long)(h % (ulong)(stride * 3 / 5));
                long depth = top + row * stride + stride / 5 + (long)((h >> 16) % (ulong)(stride * 3 / 5));
                if (depth >= bottom || (depth < 145 && Math.Abs(x - 556) < 115)) continue;
                int roll = (int)((h >> 36) % 10);
                FindKind kind;
                if (depth >= 60000 && roll < (depth < 80000 ? 1 : depth < 90000 ? 2 : 3) &&
                    !OilPipeInstalled && Exploration.OilSamples < SurveyLimit) kind = FindKind.Oil;
                else if (depth < 300) kind = FindKind.Seam;
                else if (depth < 2500) kind = roll < 5 ? FindKind.Fossil : FindKind.Seam;
                else if (depth < 10000) kind = roll < 4 ? FindKind.Spring : roll < 8 ? FindKind.Fossil : FindKind.Seam;
                else if (depth < 50000) kind = roll < 3 ? FindKind.Spring : roll < 6 ? FindKind.Fossil : FindKind.Seam;
                else kind = roll < 6 ? FindKind.Crystal : roll < 8 ? FindKind.Spring : FindKind.Seam;
                ScanFind(x, -depth, kind, (h & 1) == 0 ? -1 : 1);
            }
        }

        // Probe the actual ceiling, floor and side walls of nearby generated
        // chambers. A geode's marker sits in its mineral lining.
        private void ScanCaverns()
        {
            if (!Generator.CavesEnabled || scanY > -100) return;
            int r = FindRange;
            for (int rx = Generator.CaveRegionX(scanX - r); rx <= Generator.CaveRegionX(scanX + r); ++rx)
            for (int ry = Generator.CaveRegionY(scanY - r); ry <= Generator.CaveRegionY(scanY + r); ++ry)
            {
                if (!Generator.CaveAt(rx, ry, out var cave) || cave.MinX > scanX + r || cave.MaxX < scanX - r ||
                    cave.MinY > scanY + r || cave.MaxY < scanY - r) continue;
                for (int i = 0; i < 4; ++i)
                {
                    int dx = i == 0 ? 1 : i == 1 ? -1 : 0;
                    int dy = i == 2 ? 1 : i == 3 ? -1 : 0;
                    long lo = 0, hi = 1 + Math.Max(cave.MaxX - cave.MinX, cave.MaxY - cave.MinY);
                    while (hi - lo > 1)
                    {
                        long mid = (lo + hi) / 2;
                        if (Generator.InCave(ref cave, cave.Cx0 + mid * dx, cave.Cy0 + mid * dy)) lo = mid;
                        else hi = mid;
                    }
                    ScanFind(cave.Cx0 + (hi + 8) * dx, cave.Cy0 + (hi + 8) * dy,
                        cave.Geode ? FindKind.Crystal : FindKind.Cavern, dx);
                }
            }
        }

        public void TickExploration(float dt)
        {
            if (!StageRules || StagePhase != StagePhase.Running || Player == null) return;
            long x = DMath.CellOfMeters(Player.Motor.X), y = DMath.CellOfMeters(Player.Motor.Y);
            scanDelay -= dt;
            if (scanDelay > 0 && Math.Abs(scanX - x) + Math.Abs(scanY - y) < 55) return;
            scanDelay = .32f;
            scanX = x;
            scanY = y;
            UpdateFieldSurvey();
            localFinds.Clear();
            ScanCaverns();
            ScanFind(556, -17, FindKind.Seam, 1);
            // A starter pick is narrow. Use tighter spacing until
            // mid-game so a narrow hand-dug shaft can intersect these lenses.
            ScanBand(0, 300, 104);
            ScanBand(300, 1000, 148);
            ScanBand(1000, 10000, 222);
            ScanBand(10000, 50000, 448);
            ScanBand(50000, 90000, 540);
            ScanBand(90000, 100000, 420);
            ScanOilLayer(63500, 1);
            ScanOilLayer(75500, 2);
            ScanOilLayer(86500, 4);
            // Last so the return walk to the shop cannot displace the
            // other visible surface tip with unexposed, nearer signals.
            ScanSideVeins();
        }

        // Look towards a real signal, but return only the first reachable face
        // on that ray. A pilot cannot select a cell through solid ground.
        public bool TryExploreTarget(out long x, out long y)
        {
            x = y = 0;
            if (!StageRules || StagePhase != StagePhase.Running) return false;
            TickExploration(0);
            foreach (var f in localFinds)
            {
                if (f.Y - scanY > 42 || !Terrain.IsSolid(f.X, f.Y) ||
                    !MiningTargeting.ResolveImpactCell(this, Player, f.X, f.Y, out long hx, out long hy) ||
                    !StageDigAim.Diggable(this, Player, hx, hy) || Generator.NextToMelt(hx, hy)) continue;
                x = hx;
                y = hy;
                return true;
            }
            return false;
        }

        private static long Step(float dir, int cells) => (long)Math.Round(dir * cells);

        // Read only loaded chunks for scenery. The actual pick retains its normal terrain query.
        internal DigFind VeinContinuation(MiningShape s, byte mat, Func<long, long, byte> loaded = null)
        {
            long x = s.CenterX, y = s.CenterY;
            int rim = s.Size / 2;
            for (int i = 0; i < 3; ++i)
            {
                int side = i == 0 ? 0 : (i == 1 ? -1 : 1);
                long tx = x + Step(s.DirX, rim + 6) - Step(s.DirY, side * (rim / 2 + 5));
                long ty = y + Step(s.DirY, rim + 6) + Step(s.DirX, side * (rim / 2 + 5));
                if (ty < StageFloorCellY || Read(tx, ty) != mat) continue;
                if (Read((tx + x) / 2, (ty + y) / 2) == mat)
                    return new DigFind(tx, ty, FindKind.Vein, side);
            }
            return default;

            byte Read(long cx, long cy) => loaded == null ? Terrain.GetMaterial(cx, cy) : loaded(cx, cy);
        }

        // Shared by the reticle and the actual swing. The aim must intersect
        // the signal or its shallow tell. Deep signals take several swings.
        public DigFind ExploreAimFind(MiningShape s)
        {
            long x = s.CenterX, y = s.CenterY;
            var nearest = default(DigFind);
            long best = long.MaxValue;
            int tell = s.Size / 2 + 17;
            foreach (var f in localFinds)
            {
                long dx = f.X - x, dy = f.Y - y, d2 = dx * dx + dy * dy;
                if (f.Side.Sign != 0)
                {
                    // A wide vertical stroke can erase a tip with its rim.
                    // Following the band requires aiming into its wall.
                    double sideways = ((x+.5)*WorldConstants.CellSize-Player.Motor.X) * f.Side.Sign;
                    if (sideways < .14 && !DeliberateSideAim(f)) continue;
                }
                if (d2 >= best || (d2 > tell * tell && !s.Contains(f.X, f.Y)) || !Terrain.IsSolid(f.X, f.Y)) continue;
                nearest = f;
                best = d2;
            }
            if (nearest.Kind != FindKind.None) return nearest;
            byte mat = Terrain.GetMaterial(x, y);
            if (mat == WorldConstants.Air || mat == Generator.MagmaMaterial || Generator.NextToMelt(x, y)) return default;
            int rim = s.Size / 2;
            // Reward following an exposed mineral through the face, rather
            // than touching a single isolated fleck on the side of a cut.
            if (!Defs.Materials.Get(mat).IsRock)
            {
                var vein = VeinContinuation(s, mat);
                if (vein.Kind != FindKind.None) return vein;
            }
            // Detect a second void beyond this swing, not air on the near
            // side of an oblique strike. The awl reaches thicker partitions.
            int max = rim + (HasRelic(RelicCatalog.Awl) ? 52 : 26);
            for (int d = 3; d <= max; d += 3)
            {
                long tx = x + Step(s.DirX, d), ty = y + Step(s.DirY, d);
                if (ty < StageFloorCellY || ty >= 0 || IsProtectedCell(tx, ty)) break;
                if (Terrain.IsSolid(tx, ty)) continue;
                if (d > rim + 3 && !Terrain.IsSolid(x + Step(s.DirX, d + 8), y + Step(s.DirY, d + 8)))
                    return new DigFind(tx, ty, FindKind.Partition);
                break;
            }
            return default;
        }

        public event Action<double, double, SaleReceipt> VeinPaid;

        private bool IsDirectFind(MiningShape shape, Backpack bag) =>
            plannedManual && ReferenceEquals(Player.Backpack,bag) &&
            shape.CenterX == plannedX && shape.CenterY == plannedY &&
            (plannedFind.Kind == FindKind.Seam || plannedFind.Kind == FindKind.Vein);

        public void PlanExploreStrike(Agent a, MiningShape s)
        {
            if (!a.IsPlayer) return;
            plannedFind = default;
            plannedManual = false;
            if (!StageRules || StagePhase != StagePhase.Running || a.ToolId != "pickaxe") return;
            TickExploration(0);
            plannedManual = true;
            plannedRelic = SenseRelic(out _, out _, out _);
            plannedX = s.CenterX;
            plannedY = s.CenterY;
            plannedFind = ExploreAimFind(s);
        }

        private void CutBonus(Agent a, long x, long y, int diameter, int rim, StrikeResult sum)
        {
            var cut = MiningShape.Make(MiningShapeType.Blob, diameter, rim, x, y, 0, -1);
            cut.Bounds(out long x0, out long y0, out long x1, out long y1);
            if (y1 < StageFloorCellY || Generator.RectMayHaveMagma(x0 - 1, y0 - 1, x1 + 1, y1 + 1)) return;
            if (a is WorkerAgent && StageDigAim.OpensMagma(this, a, cut)) return;
            if (extraCut == null) extraCut = new StrikeResult(Defs.Materials.Count);
            // These are secondary breaks, so they only expose relics exactly
            // where rock was removed. Keep the original swing's overfill rule.
            var hit = Mining.Strike(cut, a.Gate, sum.PendingFind ? null : a.Backpack, extraCut, committed: true, directPickaxe: false);
            if (hit.Removed == 0) return;
            sum.Removed += hit.Removed;
            sum.MassAdded += hit.MassAdded;
            sum.MinCellY = Math.Min(sum.MinCellY, hit.MinCellY);
            for (int m = 1; m < sum.ByMaterial.Length; ++m) sum.ByMaterial[m] += hit.ByMaterial[m];
            if (sum.BestMaterial == 0 || Defs.Materials.Get(hit.BestMaterial).SellCents > Defs.Materials.Get(sum.BestMaterial).SellCents)
                sum.BestMaterial = hit.BestMaterial;
        }

        public void OnExploreStrike(Agent a, MiningShape s, StrikeResult result)
        {
            if (!a.IsPlayer || !plannedManual) return;
            plannedManual = false;
            var find = plannedFind;
            plannedFind = default;
            if (result == null || result.Removed == 0 || s.CenterX != plannedX || s.CenterY != plannedY) return;
            if (plannedRelic >= 0 && Relics[plannedRelic].Revealed &&
                s.Contains(Relics[plannedRelic].X, Relics[plannedRelic].Y)) ++Exploration.GuidedReveals;
            if (find.Side.Sign != 0)
            {
                FollowSideVein(a,s,result,find);
                return;
            }
            if (HasCrosscut) StrikeWithCrew(a,s,result);
            RevealSideBank(s,result);
            if (find.Kind == FindKind.None)
            {
                SurveyTrace(s.CenterX, s.CenterY);
                return;
            }
            LastWasTrace = false;
            int before = result.Removed;
            long beforeMass = result.MassAdded;
            bool partition = find.Kind == FindKind.Partition;
            bool branching = find.Kind == FindKind.Crystal || find.Kind == FindKind.Fossil || find.Kind == FindKind.Cavern;
            int diameter = partition ? 70 : Math.Min(74, Math.Max(30, s.Size + 16));
            int count = partition ? 1 : branching ? 3 : 2;
            if (!partition && HasRelic(RelicCatalog.Hammer)) ++count;
            if (find.Kind == FindKind.Vein && InGlowGarden) ++count;
            // At most four primary cuts plus a narrow connecting notch. Each
            // individual cut stays well below the synchronous job limit.
            int step = diameter * 2 / 3;
            int start = s.Size / 2 + diameter / 4;
            if (!partition && find.Kind != FindKind.Vein && !s.Contains(find.X, find.Y))
            {
                // Join the break to the impact instead of leaving an air
                // pocket behind a sliver when the mark is at the far edge.
                if (s.Size <= 19)
                    CutBonus(a, (find.X + s.CenterX) / 2, (find.Y + s.CenterY) / 2, 24, 2, result);
                CutBonus(a, find.X, find.Y, diameter, 5, result);
                --count;
            }
            for (int i = 0; i < count; ++i)
            {
                // A fossil opens sideways. Crystal fractures spread forward in
                // a fan. The hammer extends from the middle of either shape.
                int forward = start + (branching ? (i == 3 ? step : 0) : i * step);
                int across = find.Direction * i * step / 3;
                if (branching)
                {
                    across = i == 1 ? step : i == 2 ? -step : 0;
                    if (find.Kind == FindKind.Crystal && across != 0)
                    {
                        forward += step / 2;
                        across = across * 3 / 4;
                    }
                }
                long x = s.CenterX + Step(s.DirX, forward) - Step(s.DirY, across);
                long y = s.CenterY + Step(s.DirY, forward) + Step(s.DirX, across);
                if (partition && HasRelic(RelicCatalog.Awl))
                    CutBonus(a, find.X, find.Y, diameter, 4, result);
                if (i == 0 && find.Kind == FindKind.Vein) { x = find.X; y = find.Y; }
                CutBonus(a, x, y, diameter, 6 + i, result);
            }
            if (!partition) SplitVein(a, s, result);
            int bonus = result.Removed - before;
            Exploration.BonusCells += bonus;
            if (bonus > 0)
            {
                if (partition || find.Kind == FindKind.Cavern) ++Exploration.Collapses;
                else ++Exploration.Chains;
            }
            if (find.Kind != FindKind.Vein && !partition)
            {
                if (Terrain.IsSolid(find.X, find.Y)) return;
                ++Exploration.Finds;
                if (find.Kind == FindKind.Oil && !OilPipeInstalled && Exploration.OilSamples < SurveyLimit)
                {
                    ++Exploration.OilSamples;
                    Exploration.OilLayers |= find.Layer;
                }
                RecordPatch(find, false);
                OnFieldDiscovery(find);
            }
            else if (bonus == 0 && (partition || Terrain.IsSolid(find.X,find.Y))) return;
            scanDelay = 0;
            LastFindCells = bonus;
            LastFindGrams = result.MassAdded - beforeMass;
            LastFind = find;
            ++FindSerial;
        }
    }
}
