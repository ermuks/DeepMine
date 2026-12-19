using System;
using System.Collections.Generic;

namespace DeepMine
{
    public sealed partial class CrewManager
    {
        // This is the difference between two plans at the instant of a splice.
        // Only the passage sensor records a completed crossing.
        public double ShortcutMeters { get; private set; }
        public int ShortcutSplices { get; private set; }

        private readonly List<GameWorld.Lane> newLanes = new List<GameWorld.Lane>(12);
        private readonly List<PathStep> splice = new List<PathStep>(96);
        private readonly HashSet<int> considered = new HashSet<int>();
        private double west, east, south, north, expires;
        private int spliceBudget;

        private void ResetShortcuts()
        {
            newLanes.Clear();
            considered.Clear();
            ShortcutMeters = 0;
            ShortcutSplices = 0;
        }

        // Newly submitted paths already see the open terrain. This short-lived
        // notice is for loaded miners whose existing route still goes around it.
        internal void NoteShortcut(double left, double bottom, double right, double top, List<GameWorld.Lane> lanes)
        {
            if (!w.ContinuousMining || lanes.Count == 0) return;
            newLanes.Clear();
            considered.Clear();
            // Sample across the opening, including both edges of a wide cut.
            int count = Math.Min(12, lanes.Count);
            for (int i=0; i<count; i++)
                newLanes.Add(lanes[i * (lanes.Count - 1) / Math.Max(1, count - 1)]);
            west = left - 7;
            east = right + 7;
            south = bottom - 7;
            north = top + 7;
            expires = w.Clock.SimTime + 8;
        }

        private void ShortenHaul(WorkerAgent a)
        {
            AgentMotor m = a.Motor;
            if (newLanes.Count == 0 || spliceBudget <= 0 || w.Clock.SimTime > expires ||
                a.Backpack.IsEmpty || a.Dismissing || a.StageOut || m.Airborne ||
                m.X < west || m.X > east || m.Y < south || m.Y > north ||
                m.Index + 3 >= m.Path.Count || !considered.Add(a.Id)) return;
            --spliceBudget;
            // Preserve the segment already underfoot. Never change a jump,
            // a drop or its approach. A prefix of the remaining path is enough.
            int from = m.Index;
            int limit = Math.Min(from+96, m.Path.Count);
            int end = from;
            while (end < limit && (m.Path[end].Kind == StepKind.Walk || m.Path[end].Kind == StepKind.Climb)) ++end;
            if (end - from < 4) return;
            var barrier = w.CrewBarrier.WithCrewHeat(w);
            foreach (var lane in newLanes)
            {
                if (lane.Vertical)
                {
                    w.Nav.NodeOfFoot(lane.Axis, lane.Low-lane.Rise, out int x, out int y);
                    w.Nav.NodeOfFoot(lane.Axis, lane.High-lane.Rise, out _, out int top);
                    if (TryBridge(a, from, end, x, y, x, top, barrier)) return;
                }
                else
                {
                    w.Nav.NodeOfFoot(lane.Low, lane.Axis-lane.Rise, out int x, out int y);
                    w.Nav.NodeOfFoot(lane.High, lane.Axis-lane.Rise, out int right, out _);
                    if (TryBridge(a, from, end, x, y, right, y, barrier) ||
                        TryBridge(a, from, end, right, y, x, y, barrier)) return;
                }
            }
        }

        private bool TryBridge(WorkerAgent a, int from, int end, int x0, int y0, int x1, int y1, CrewBarrier barrier)
        {
            var path = a.Motor.Path;
            // Attach to the old route on each side of the new link. Prefer
            // points a metre back so even a tight bend can be straightened.
            int start = -1, last = -1, before = 51, after = 51;
            for (int i=from; i<end; ++i)
            {
                PathStep p = path[i];
                if (p.Ny <= y0)
                {
                    int d = Math.Abs(p.Nx-x0)+Math.Abs(p.Ny-y0);
                    if (d < before) { start = i; before = d; }
                }
                if (p.Ny >= y1)
                {
                    int d = Math.Abs(p.Nx-x1)+Math.Abs(p.Ny-y1);
                    if (d <= after) { last = i; after = d; }
                }
            }
            if (start < 0 || last <= start || after > 50) return false;
            start = Math.Max(from, start - 6);
            last = Math.Min(end-1, last + 6);
            var enter = path[start];
            var exit = path[last];
            if (enter.Ny > y0 || exit.Ny < y1 || exit.Ny >= 0 || !w.Nav.IsValidNode(enter.Nx,enter.Ny)) return false;
            splice.Clear();
            if (!AddSpan(enter.Nx, enter.Ny, x0, y0, barrier) ||
                !AddSpan(x0, y0, x1, y1, barrier) ||
                !AddSpan(x1, y1, exit.Nx, exit.Ny, barrier)) return false;
            double oldTime = RouteCost(a, enter, path, start+1, last+1, out double oldLength);
            double newTime = RouteCost(a, enter, splice, 0, splice.Count, out double newLength);
            if (newLength + .1 >= oldLength || newTime >= oldTime) return false;
            path.RemoveRange(start+1,last-start);
            path.InsertRange(start+1,splice);
            ShortcutMeters += oldLength - newLength;
            ++ShortcutSplices;
            return true;
        }

        // Back-wall grips only, at one nav cell per link. Both side footprints
        // of a diagonal must fit so the body cannot cut through a corner.
        private bool AddSpan(int x, int y, int tx, int ty, CrewBarrier barrier)
        {
            int dx = tx - x, dy = ty - y;
            int n = Math.Max(Math.Abs(dx), Math.Abs(dy));
            if (n + splice.Count > 96) return false;
            int px = x, py = y;
            for (int i=1; i<=n; ++i)
            {
                int nx = x + (int)Math.Round((double)i*dx/n);
                int ny = y + (int)Math.Round((double)i*dy/n);
                if (!NavEdges.OnFrame(w.Nav, px, py) || !w.Nav.IsValidNode(nx,ny) ||
                    (px != nx && py != ny && (!w.Nav.IsValidNode(px,ny) || !w.Nav.IsValidNode(nx,py))) ||
                    (barrier.Active && (barrier.ContainsNode(w.Nav,nx,ny) ||
                     barrier.BlocksEdge(w.Nav,px,py,nx,ny,StepKind.Climb)))) return false;
                splice.Add(new PathStep { Nx=nx, Ny=ny, Kind=StepKind.Climb });
                px=nx;
                py=ny;
            }
            return true;
        }

        private double RouteCost(WorkerAgent a, PathStep p, List<PathStep> path, int from, int end, out double length)
        {
            double seconds = 0;
            length = 0;
            for (int i=from; i<end; ++i)
            {
                var next = path[i];
                double dx = next.Nx-p.Nx, dy = next.Ny-p.Ny;
                double metres = Math.Sqrt(dx*dx + dy*dy) * WorldConstants.NavCellMeters;
                float pace = NavEdges.Speed(w.Nav, next.Kind, p.Nx, p.Ny, next.Nx, next.Ny, a.EffectiveWalk, a.EffectiveClimb);
                var foot = w.Nav.FootOf(p.Nx,p.Ny);
                var road = w.ColonyAt((int)Math.Floor(foot.x),(int)Math.Floor(foot.y));
                seconds += metres / (pace * (1 + .01 * w.LoadedSpeedBonus(road)));
                length += metres;
                p = next;
            }
            return seconds;
        }
    }
}
