using System;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Diagnostic tool, not a regression test: loads a save folder (environment variable DM_DIAG_SAVE) and writes a text
    /// report next to it (crew states, sale point paths, a nav map around HQ). Run with -testFilter SaveDiagnosticTests.
    /// </summary>
    public class SaveDiagnosticTests
    {
        [Test, Explicit]
        public void DumpSave()
        {
            string dir = Environment.GetEnvironmentVariable("DM_DIAG_SAVE");
            if (string.IsNullOrEmpty(dir) || !SaveSystem.Exists(dir, "slot0"))
            {
                Assert.Ignore("DM_DIAG_SAVE is not set");
                return;
            }
            SaveData save = SaveSystem.Read(dir, "slot0");
            GameWorld w = new GameWorld(TestWorlds.Load(), (ulong)save.seed);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame();
            SaveSystem.Apply(w, save);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("foundation cells restored on load: " + w.FoundationCellsRestored);
            TestWorlds.Run(w, 2f, 1f / 30f);
            Report(w, sb, "after 2 s");
            TestWorlds.Run(w, 90f, 1f / 30f);
            Report(w, sb, "after 92 s");
            File.WriteAllText(Path.Combine(dir, "diag.txt"), sb.ToString());
        }

        private static void Report(GameWorld w, StringBuilder sb, string title)
        {
            sb.AppendLine("==================== " + title);
            Facility hq = w.Facilities.HQ;
            for (int i = 0; i < w.Facilities.All.Count; i++)
            {
                Facility f = w.Facilities.All[i];
                sb.AppendLine("facility " + f.kind + " x=" + f.x.ToString("0.00") + " y=" + f.y.ToString("0.00") + " half=" + f.halfWidth.ToString("0.00"));
            }
            int pnx;
            int pny;
            w.Nav.NodeOfFoot(w.Player.Motor.X, w.Player.Motor.Y, out pnx, out pny);
            sb.AppendLine("player foot=" + w.Player.Motor.X.ToString("0.00") + "," + w.Player.Motor.Y.ToString("0.00") + " node=" + pnx + "," + pny + " mode=" + w.Player.Motor.Mode);
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                WorkerAgent a = w.Crew.Workers[i];
                int nx;
                int ny;
                w.Nav.NodeOfFoot(a.Motor.X, a.Motor.Y, out nx, out ny);
                PathQuery q = w.NewSalePointQuery(a, null, 7);
                q.MaxNodes = w.Defs.Balance.workerPathMaxNodes;
                w.Paths.Submit(q);
                int guard = 0;
                while (!q.IsDone && guard++ < 2000)
                {
                    w.Tick(1f / 30f);
                }
                sb.AppendLine("worker " + a.Id + " state=" + a.State + " order=" + a.Order + " foot=" + a.Motor.X.ToString("0.00") + "," + a.Motor.Y.ToString("0.00") + " node=" + nx + "," + ny
                    + " flags=" + w.Nav.Flags(nx, ny) + " mode=" + a.Motor.Mode + " isolated=" + a.Motor.Isolated + " failures=" + a.Failures + " bag=" + a.Backpack.MassGrams + " salePath=" + q.Status + " steps=" + (q.Steps != null ? q.Steps.Count : -1));
            }
            if (hq == null)
            { return; }
            int cx = NavGrid.NavOfMeters(hq.x);
            sb.AppendLine("nav map around HQ (x " + (cx - 150) + ".." + (cx + 150) + ", 1 char = 2 nav cells wide; '#' solid, '.' open, 'o' node with floor, 'W' worker, 'P' player, 'L' lift stop)");
            for (int y = 12; y >= -90; y--)
            {
                StringBuilder row = new StringBuilder();
                for (int x = cx - 150; x < cx + 150; x += 2)
                {
                    char c = w.Nav.IsOpenCell(x, y) && w.Nav.IsOpenCell(x + 1, y) ? '.' : '#';
                    if (c == '.' && ((w.Nav.Flags(x, y) & (NavFlags.Fit | NavFlags.Floor)) == (NavFlags.Fit | NavFlags.Floor)))
                    {
                        c = 'o';
                    }
                    for (int i = 0; i < w.Crew.Workers.Count; i++)
                    {
                        int nx;
                        int ny;
                        w.Nav.NodeOfFoot(w.Crew.Workers[i].Motor.X, w.Crew.Workers[i].Motor.Y, out nx, out ny);
                        if (ny == y && (nx == x || nx == x + 1))
                        {
                            c = 'W';
                        }
                    }
                    if (pny == y && (pnx == x || pnx == x + 1))
                    {
                        c = 'P';
                    }
                    row.Append(c);
                }
                sb.AppendLine(y.ToString().PadLeft(4) + " " + row);
            }
        }
    }
}
