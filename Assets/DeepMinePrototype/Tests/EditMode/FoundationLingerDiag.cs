using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Diagnostic (explicit only): free-work crews around the surface camp, with and without a cavity dug under the camp's
    /// foundation. Writes every stretch of 20 s or more in which a worker neither mined a cell nor moved 0.3 m to
    /// Logs/UiRedesign/foundation_linger.txt, with where it stood and what it was doing.
    /// </summary>
    public class FoundationLingerDiag
    {
        private sealed class Watch
        {
            public long Cells;
            public double X;
            public double Y;
            public double Since;
            public bool Open;
        }

        private static void Observe(GameWorld w, List<WorkerAgent> crew, float seconds, StringBuilder log, string label)
        {
            List<Watch> watch = new List<Watch>();
            for (int i = 0; i < crew.Count; i++)
            {
                Watch s = new Watch();
                s.Cells = crew[i].LifetimeCellsMined;
                s.X = crew[i].Motor.X;
                s.Y = crew[i].Motor.Y;
                s.Since = w.Clock.SimTime;
                watch.Add(s);
            }
            Facility hq = w.Facilities.HQ;
            long fx0;
            long fy0;
            long fx1;
            long fy1;
            w.FoundationRect(hq.kind, hq.x, hq.y, hq.halfWidth, out fx0, out fy0, out fx1, out fy1);
            double total = 0;
            int episodes = 0;
            for (float t = 0f; t < seconds; t += 1f)
            {
                TestWorlds.Run(w, 1f, 1f / 30f);
                double now = w.Clock.SimTime;
                for (int i = 0; i < crew.Count; i++)
                {
                    WorkerAgent a = crew[i];
                    Watch s = watch[i];
                    bool moved = System.Math.Abs(a.Motor.X - s.X) > 0.3 || System.Math.Abs(a.Motor.Y - s.Y) > 0.3;
                    if (a.LifetimeCellsMined != s.Cells || moved)
                    {
                        if (s.Open)
                        {
                            double len = now - s.Since;
                            total += len;
                            log.AppendLine("    ended after " + len.ToString("0", CultureInfo.InvariantCulture) + " s");
                        }
                        s.Cells = a.LifetimeCellsMined;
                        s.X = a.Motor.X;
                        s.Y = a.Motor.Y;
                        s.Since = now;
                        s.Open = false;
                        continue;
                    }
                    if (!s.Open && now - s.Since >= 20.0)
                    {
                        s.Open = true;
                        episodes++;
                        long cx = DMath.CellOfMeters(a.Motor.X);
                        bool under = cx >= fx0 && cx <= fx1 && a.Motor.Y < fy0 * WorldConstants.CellSize;
                        log.AppendLine("  " + label + " t=" + now.ToString("0", CultureInfo.InvariantCulture) + " worker " + i + " at " + a.Motor.X.ToString("0.00", CultureInfo.InvariantCulture) + "," + a.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture)
                            + (under ? " UNDER CAMP FOUNDATION" : "") + " state " + a.State + " motor " + a.Motor.Mode + " workSpot " + a.HasWorkSpot + " noWork " + a.NoWorkStreak
                            + " zone " + a.HasZone + " pack " + a.Backpack.Fill01.ToString("0.00", CultureInfo.InvariantCulture) + " power " + a.Power);
                    }
                }
            }
            for (int i = 0; i < crew.Count; i++)
            {
                if (watch[i].Open)
                {
                    total += w.Clock.SimTime - watch[i].Since;
                    log.AppendLine("    worker " + i + " still standing at the end");
                }
            }
            log.AppendLine(label + ": " + episodes + " stretches of >= 20 s without mining or moving, " + total.ToString("0", CultureInfo.InvariantCulture) + " worker-seconds; foundation cells " + fx0 + ".." + fx1 + " x " + fy0 + ".." + fy1 + "; deepest " + w.MaxMinedDepthCells + " cells");
        }

        [Test, Explicit]
        public void UserSave()
        {
            string dir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Logs", "UiRedesign", "diag"));
            SaveData d = SaveSystem.Read(dir, "user_slot0");
            Assert.IsNotNull(d, "save copy");
            GameWorld w = TestWorlds.New((ulong)d.seed);
            SaveSystem.Apply(w, d);
            StringBuilder log = new StringBuilder();
            PlayerAgent p = w.Player;
            log.AppendLine("player at " + p.Motor.X.ToString("0.00", CultureInfo.InvariantCulture) + "," + p.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture) + " mode " + p.Motor.Mode + " pending " + p.PendingCount + " crew " + w.Crew.Count);
            // My miner gets no order here: does it stay where the save left it, and can it walk to the camp at all?
            p.IssueSell(w, w.Facilities.HQ);
            TestWorlds.Run(w, 30f, 1f / 30f);
            log.AppendLine("after a sell order and 30 s: player at " + p.Motor.X.ToString("0.00", CultureInfo.InvariantCulture) + "," + p.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture) + " mode " + p.Motor.Mode + " pending " + p.PendingCount + " fail " + p.LastFailKey);
            List<WorkerAgent> crew = new List<WorkerAgent>(w.Crew.Workers);
            for (int i = 0; i < crew.Count; i++)
            {
                WorkerAgent a = crew[i];
                log.AppendLine("  worker " + i + " at " + a.Motor.X.ToString("0.00", CultureInfo.InvariantCulture) + "," + a.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture) + " state " + a.State + " motor " + a.Motor.Mode + " zone " + a.HasZone + " order " + a.Order + " pack " + a.Backpack.Fill01.ToString("0.00", CultureInfo.InvariantCulture));
            }
            Observe(w, crew, 120f, log, "user save");
            // What a standing worker is trying to do: its path, and the nav cells around it, every 0.1 s for 3 s.
            WorkerAgent s2 = crew[2];
            for (int k = 0; k < 30; k++)
            {
                TestWorlds.Run(w, 0.1f, 1f / 30f);
                StringBuilder ps = new StringBuilder();
                for (int j = s2.Motor.Index; j < s2.Motor.Path.Count && j < s2.Motor.Index + 6; j++)
                {
                    PathStep st = s2.Motor.Path[j];
                    ps.Append(st.Kind).Append('(').Append(st.Nx).Append(',').Append(st.Ny).Append(") ");
                }
                log.AppendLine("  w2 " + s2.Motor.X.ToString("0.00", CultureInfo.InvariantCulture) + "," + s2.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture) + " n " + s2.Motor.Nx + "," + s2.Motor.Ny + " " + s2.State + "/" + s2.Motor.Mode
                    + " here " + w.Nav.Flags(s2.Motor.Nx, s2.Motor.Ny) + " below " + w.Nav.Flags(s2.Motor.Nx, s2.Motor.Ny - 1) + " path[" + s2.Motor.Path.Count + "] " + ps
                    + " spot " + s2.WorkNx + "," + s2.WorkNy + " broken " + s2.Motor.Broken);
            }
            log.AppendLine("player at the end " + p.Motor.X.ToString("0.00", CultureInfo.InvariantCulture) + "," + p.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture) + " mode " + p.Motor.Mode);
            File.WriteAllText(Path.Combine(dir, "user_save_linger.txt"), log.ToString());
        }

        [Test, Explicit]
        public void CrewAroundTheCamp()
        {
            StringBuilder log = new StringBuilder();
            GameWorld w = TestWorlds.New();
            List<WorkerAgent> crew = new List<WorkerAgent>();
            for (int i = 0; i < 4; i++)
            {
                crew.Add(DebugWorldTools.SpawnWorker(w, 4.0 + i * 0.4, 0.0));
            }
            Observe(w, crew, 900f, log, "plain");
            GameWorld w2 = TestWorlds.New();
            Facility hq = w2.Facilities.HQ;
            // A cavity under the camp's foundation, reached by a shaft beside it: what a player digging under the camp leaves.
            DebugWorldTools.Carve(w2, hq.x - hq.halfWidth, -2.6, hq.x + hq.halfWidth + 1.6, -0.6);
            DebugWorldTools.Carve(w2, hq.x + hq.halfWidth + 0.6, -2.6, hq.x + hq.halfWidth + 1.6, 0.0);
            List<WorkerAgent> crew2 = new List<WorkerAgent>();
            for (int i = 0; i < 4; i++)
            {
                crew2.Add(DebugWorldTools.SpawnWorker(w2, 4.0 + i * 0.4, 0.0));
            }
            Observe(w2, crew2, 900f, log, "cavity");
            string dir = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "Logs", "UiRedesign"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "foundation_linger.txt"), log.ToString());
            UnityEngine.Debug.Log(log.ToString());
        }
    }
}
