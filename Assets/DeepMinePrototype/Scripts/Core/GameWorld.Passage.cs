using System;
using System.Collections.Generic;

namespace DeepMine
{
    [Serializable]
    public sealed class ExpressGate
    {
        public bool vertical;
        public double low, high, axis, width, rise, halfBody, along, across;
    }

    // An encounter, not a sale. An ant's load can change hands, so neither
    // buyer, price nor any claims about the time saved belong on this record.
    [Serializable]
    public sealed class PassageVisit
    {
        public int WorkerId;
        public double X, Y;
        public int[] Feet; // pairs of centimetres in travel order, short actual section only

        internal PassageVisit Copy() => new PassageVisit
        {
            WorkerId = WorkerId, X = X, Y = Y, Feet = (int[])Feet.Clone()
        };

        internal bool Valid
        {
            get
            {
                if (Feet == null || Feet.Length < 4 || Feet.Length > 300 || Feet.Length % 2 != 0 ||
                    !(Math.Abs(X) < 20000000 && Math.Abs(Y) < 20000000)) return false;
                // A visit fits in one local 64x64 nav window. Reject corrupt
                // coordinates before a map renderer interpolates its segments.
                for (int i = 0; i < Feet.Length; i += 2)
                {
                    if (Math.Abs(Feet[i] - 100*X) > 800 || Math.Abs(Feet[i+1] - 100*Y) > 800) return false;
                    if (i == 0) continue;
                    double dx = (double)Feet[i] - Feet[i-2], dy = (double)Feet[i+1] - Feet[i-1];
                    if (dx*dx + dy*dy > 155*155) return false;
                }
                return true;
            }
        }
    }

    public sealed partial class GameWorld
    {
        public int PassageCount { get; private set; }
        public int PassageOpenings { get; private set; }
        public PassageVisit LatestPassage { get; private set; }

        private void ResetPassages(ColonySave data)
        {
            PassageCount = Math.Max(0, data?.passageCount ?? 0);
            PassageOpenings = Math.Max(PassageCount, data?.passageOpenings ?? 0);
            LatestPassage = data?.latestPassage?.Valid == true ? data.latestPassage.Copy() : null;
            Mining.Passages = StageRules ? new PassageProbe(this) : null;
        }

        // Positions are body centres in metres. Break this trail on unloading,
        // placement or run changes. Only history since the most recent cut is
        // useful for a new opening.
        private struct VisitPoint
        {
            public double X, Y;
            public int Serial;
        }

        internal sealed class PassageTrail
        {
            private const int Capacity = 144;
            private readonly VisitPoint[] points = new VisitPoint[Capacity];
            private int head;
            internal int Count;
            internal void Reset() { Count = 0; }
            private VisitPoint At(int back) => points[(head - back + Capacity) % Capacity];

            internal void Add(double x, double y, int serial)
            {
                if (Count > 0)
                {
                    var p = points[head];
                    double dx = p.X - x, dy = p.Y - y;
                    if (p.Serial == serial && dx * dx + dy * dy < .0009) return;
                }
                head = (head + 1) % Capacity;
                points[head] = new VisitPoint { X = x, Y = y, Serial = serial };
                Count = Math.Min(Count + 1, Capacity);
            }

            internal PassageVisit Traversed(Lane lane, int serial, int id, double x, double y, int sign)
            {
                double exit = sign > 0 ? lane.Low : lane.High;
                double u = lane.Vertical ? y : x, v = lane.Vertical ? x : y;
                bool crossed = false;
                for (int j = 0; j < Count; ++j)
                {
                    var p = At(j);
                    if (p.Serial < serial) return null;
                    double a = lane.Vertical ? p.Y : p.X, b = lane.Vertical ? p.X : p.Y;
                    if (Math.Abs(b - lane.Axis) > lane.Width || sign * (u - a) < -.005) return null;
                    if (sign * (a - lane.Along) <= 0 && sign * (u - lane.Along) >= 0 &&
                        Math.Abs(u - a) > 1e-8)
                    {
                        // At the specific centimetre removed by the player,
                        // the moving body must overlap that exact former solid.
                        double centre = b + (v - b) * (lane.Along - a) / (u - a);
                        if (Math.Abs(centre - lane.Across) < lane.HalfBody) crossed = true;
                    }
                    if (sign * (a - exit) <= .0001)
                    {
                        if (!crossed) return null;
                        int[] feet = new int[(j + 2) * 2];
                        for (int k = 0; k <= j; k++)
                        {
                            var q = At(j-k);
                            feet[2*k] = (int)Math.Round(100 * q.X);
                            feet[2*k+1] = (int)Math.Round(100 * (q.Y - lane.Rise));
                        }
                        feet[feet.Length - 2] = (int)Math.Round(100 * x);
                        feet[feet.Length - 1] = (int)Math.Round(100 * (y - lane.Rise));
                        return new PassageVisit { WorkerId = id, Feet = feet,
                            X = lane.Vertical ? lane.Across : lane.Along,
                            Y = lane.Vertical ? lane.Along : lane.Across };
                    }
                    u = a; v = b;
                }
                return null;
            }
        }

        internal struct Lane
        {
            internal bool Vertical;
            internal double Low, High, Axis, Width, Rise, HalfBody;
            internal double Along, Across;
        }

        // Bounded scratch space at the pick face. Restrict recognition to
        // straight, newly traversable links between two already clear spaces.
        // A dead end, an old lane widened by a sliver, or a gap too short to
        // fit a body is not a new passage. Never bake or query the pathfinder.
        internal sealed class PassageProbe
        {
            private const int N = 64, Keep = 32, Step = WorldConstants.NavCellSize;
            private const double Unit = WorldConstants.NavCellMeters;
            private sealed class Opening
            {
                internal readonly List<Lane> Lanes = new List<Lane>(8);
                internal int Serial;
                internal bool Used;
                internal Lane Proven;
                internal double Left, Right, Bottom, Top;
            }

            private readonly GameWorld world;
            private readonly Opening[] saved = new Opening[Keep];
            private Opening scratch = new Opening();
            private int run = -1, serial, pending, next;
            private int left, bottom, width, height, w, h;
            private bool hit;
            private readonly ulong[] touched = new ulong[N];
            private readonly ulong[] clear = new ulong[N], oldFit = new ulong[N], newFit = new ulong[N];
            private readonly ushort[] witness = new ushort[N * N];
            internal PassageProbe(GameWorld world) { this.world = world; }
            internal bool HasOpenings => world.StageRuns == run && pending > 0;

            internal ExpressGate[] CaptureGates()
            {
                var list = new List<ExpressGate>();
                for (int i=0;i<Keep;++i)
                {
                    var o = saved[(i+next)%Keep];
                    if (o == null || !o.Used || o.Serial <= 0) continue;
                    var l = o.Proven;
                    list.Add(new ExpressGate { vertical=l.Vertical, low=l.Low, high=l.High,
                        axis=l.Axis, width=l.Width, rise=l.Rise, halfBody=l.HalfBody, along=l.Along, across=l.Across });
                }
                return list.ToArray();
            }

            internal void RestoreGates(ExpressGate[] gates)
            {
                if (gates == null || gates.Length == 0 || world.Nav == null) return;
                run = Math.Max(1,world.StageRuns);
                w = world.Nav.W;
                h = world.Nav.H;
                foreach (var g in gates)
                {
                    if (g == null || !(g.high > g.low && g.high-g.low < 7 && Math.Abs(g.axis)<20000000 &&
                        Math.Abs(g.low)<20000000 && Math.Abs(g.along - g.low)<7 && Math.Abs(g.across-g.axis)<2 &&
                        g.halfBody>0 && g.halfBody<2 && g.rise>0 && g.rise<2 && g.width>0 && g.width<2)) continue;
                    var l = new Lane { Vertical=g.vertical, Low=g.low, High=g.high, Axis=g.axis,
                        Width=g.width, Rise=g.rise, HalfBody=g.halfBody, Along=g.along, Across=g.across };
                    var o = new Opening { Serial=++serial, Used=true, Proven=l,
                        Left=(g.vertical ? g.axis-g.width : g.low)-1.5, Right=(g.vertical ? g.axis+g.width : g.high)+1.5,
                        Bottom=(g.vertical ? g.low : g.axis-g.width)-1.5, Top=(g.vertical ? g.high : g.axis+g.width)+1.5 };
                    o.Lanes.Add(l);
                    saved[next]=o;
                    next=(next+1)%Keep;
                    if (++pending>=Keep) break;
                }
            }

            internal PassageProbe Begin(long x0, long y0, long x1, long y1)
            {
                if (world.Crew.Count == 0 || !world.MineRunning) return null;
                if (run != world.StageRuns)
                {
                    run = world.StageRuns;
                    Array.Clear(saved, 0, Keep);
                    pending = next = serial = 0;
                }
                w = world.Nav.W;
                h = world.Nav.H;
                left = NavGrid.NavOfCell(x0) - w - 1;
                bottom = NavGrid.NavOfCell(y0) - h - 1;
                width = NavGrid.NavOfCell(x1) - left + w + 2;
                height = NavGrid.NavOfCell(y1) - bottom + h + 2;
                if (width > N || height > N || width < w || height < h) return null;
                Array.Clear(touched, 0, height);
                hit = false;
                return this;
            }

            // Called only for successful, direct pick removals, never for a
            // whole shape's bounding box, a secondary chain or a blast.
            internal void Removed(long x, long y)
            {
                int dx = (int)(x - (long)left*Step), dy = (int)(y - (long)bottom*Step);
                int i = dx/Step, j = dy/Step;
                ulong bit = 1UL << i;
                if ((touched[j] & bit) != 0) return;
                touched[j] |= bit;
                witness[N*j+i] = (ushort)((dy%Step)*Step + dx%Step);
                hit = true;
            }

            internal void Finish()
            {
                if (!hit) return;
                // NavGrid uses a conservative 10x10 cm air test. The same
                // test AND the actual removals recover pre/post clearance
                // for this atomic operation without touching nav caches.
                for (int j = 0; j < height; j++)
                {
                    ulong row = 0;
                    for (int i = 0; i < width; i++)
                        if (world.Terrain.IsRegionAllAir((long)(left+i)*Step,(long)(bottom+j)*Step,Step,Step))
                            row |= 1UL << i;
                    clear[j] = row;
                }
                int nx = width - w + 1, ny = height - h + 1;
                bool changed = false;
                for (int j=0; j<ny; j++)
                {
                    ulong before = ulong.MaxValue, after = ulong.MaxValue;
                    for (int k=0; k<h; k++)
                    {
                        after &= clear[j+k];
                        before &= clear[j+k] & ~touched[j+k];
                    }
                    for (int k=1; k<w; k++) { after &= after >> 1; before &= before >> 1; }
                    oldFit[j] = before;
                    newFit[j] = after;
                    changed |= before != after;
                }
                if (!changed) return;
                scratch.Lanes.Clear();
                for (int y = 0; y < ny; y++) Scan(false, y, nx);
                for (int x = 0; x < nx; x++) Scan(true, x, ny);
                if (scratch.Lanes.Count == 0) return;
                scratch.Left = left * Unit; scratch.Right = (left + width) * Unit;
                scratch.Bottom = bottom * Unit; scratch.Top = (bottom + height) * Unit;
                scratch.Serial = ++serial;
                var old = saved[next];
                if (old == null || old.Serial == 0) pending++;
                scratch.Used = false;
                if (world.ContinuousMining)
                    world.Crew.NoteShortcut(scratch.Left, scratch.Bottom, scratch.Right, scratch.Top, scratch.Lanes);
                saved[next] = scratch;
                scratch = old ?? new Opening();
                next = (next + 1) % Keep;
                world.RememberCut(saved[(next+Keep-1)%Keep].Lanes);
                world.PassageOpenings++;
            }

            private bool Fits(ulong[] rows, bool vertical, int fixedIndex, int along)
            {
                int x = vertical ? fixedIndex : along;
                int y = vertical ? along : fixedIndex;
                return (rows[y] & (1UL << x)) != 0;
            }

            private void Scan(bool vertical, int line, int count)
            {
                int last = -1;
                for (int i=0; i<count; i++)
                {
                    if (!Fits(newFit, vertical, line, i)) { last = -1; continue; }
                    if (!Fits(oldFit, vertical, line, i)) continue;
                    if (last >= 0 && i > last + 1) Connect(vertical, line, last, i);
                    last = i;
                }
            }

            private void Connect(bool vertical, int line, int from, int to)
            {
                // A neighbouring open line through the same gate is a
                // widened hallway. Do not assign another first visit there.
                int across = vertical ? w : h;
                int limit = vertical ? width - w : height - h;
                for (int side = Math.Max(0, line-across); side <= Math.Min(limit, line+across); ++side)
                {
                    if (side == line) continue;
                    int k = from;
                    while (k <= to && Fits(oldFit, vertical, side, k)) k++;
                    if (k > to) return;
                }

                int mid = (from + to) / 2;
                int mx = vertical ? line : mid, my = vertical ? mid : line;
                for (int j = my; j < my + h; ++j)
                {
                    ulong row = touched[j] >> mx;
                    if (row == 0) continue;
                    for (int i = mx; i < mx + w; ++i)
                    {
                        if ((row & (1UL << (i-mx))) == 0) continue;
                        ushort point = witness[N*j+i];
                        double x = (left+i)*Unit + (point%Step + .5)*WorldConstants.CellSize;
                        double y = (bottom+j)*Unit + (point/Step + .5)*WorldConstants.CellSize;
                        double a = vertical ? bottom + h*.5 : left + w*.5;
                        scratch.Lanes.Add(new Lane
                        {
                            Vertical = vertical,
                            Low = (a+from)*Unit, High = (a+to)*Unit,
                            Along = vertical ? y : x, Across = vertical ? x : y,
                            Axis = ((vertical ? left : bottom) + line + across*.5)*Unit,
                            Width = across * Unit * .5 + .001, HalfBody = across*Unit*.5,
                            Rise = h*Unit*.5
                        });
                        return;
                    }
                }
            }

            internal void Move(Agent actor, PassageTrail trail, double ax, double ay, double bx, double by)
            {
                double rise = h * Unit * .5;
                ay += rise; by += rise;
                trail.Add(ax, ay, serial);
                for (int i = 0; i < Keep; i++)
                {
                    Opening o = saved[i];
                    if (o == null || o.Serial == 0 || bx < o.Left || bx > o.Right || by < o.Bottom || by > o.Top) continue;
                    foreach (var lane in o.Lanes)
                    {
                        double a = lane.Vertical ? ay : ax, b = lane.Vertical ? by : bx;
                        if (Math.Abs((lane.Vertical ? bx : by) - lane.Axis) > lane.Width) continue;
                        int sign = b >= lane.High && a < lane.High ? 1 : b <= lane.Low && a > lane.Low ? -1 : 0;
                        if (sign == 0) continue;
                        var visit = trail.Traversed(lane, o.Serial, actor.Id, bx, by, sign);
                        if (visit == null) continue;
                        if (world.ContinuousMining)
                        {
                            world.StartExpress(actor, visit);
                            if (o.Used) break;
                            o.Used = true;
                            o.Proven = lane;
                        }
                        else
                        {
                            o.Serial = 0;
                            pending--;
                        }
                        world.LatestPassage = visit;
                        world.PassageCount++;
                        world.SupplyFromBranch();
                        world.ColonyRevision++;
                        break;
                    }
                }
            }
        }
    }
}
