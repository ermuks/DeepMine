using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    /// <summary>
    /// WP5 QA picture run: a worker and my miner (right-click order) take a natural jump edge of the cave map, frame by
    /// frame into Logs/Overhaul_v5/after/wl1b/wp5. Runs only with -dmWp5Capture and -dmOffscreen WxH on the command line
    /// (ignored in ordinary PlayMode runs). Nothing is carved: the edge is one the generated caves offer.
    /// </summary>
    public class AiJumpCapturePlayTests
    {
        // Standable nodes in a row from (x,y) in direction d, at most max.
        private static int Runway(NavGrid nav, int x, int y, int d, int max)
        {
            int n = 0;
            for (int k = 1; k <= max; k++)
            {
                NavFlags f = nav.Flags(x + d * k, y);
                if ((f & NavFlags.Fit) == 0 || (f & NavFlags.Floor) == 0)
                { return n; }
                n++;
            }
            return n;
        }

        [UnityTest]
        public IEnumerator WorkerAndMyMinerTakeANaturalCaveJump()
        {
            if (!GameBootstrap.HasArg("-dmWp5Capture"))
            {
                Assert.Ignore("picture run: needs -dmWp5Capture and -dmOffscreen WxH");
            }
            GameBootstrap.TestMode = true;
            SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }
            GameBootstrap host = GameBootstrap.Instance;
            GameWorld w = host.World;
            if (!ViewSize.Offscreen)
            {
                GameBootstrap.TestMode = false;
                Assert.Ignore("picture run: no offscreen view");
            }
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs/Overhaul_v5/after/wl1b/wp5");
            Directory.CreateDirectory(dir);
            NavGrid nav = w.Nav;
            Assert.IsNotNull(nav.Jumps, "jump rules are on");
            // The best natural gap edge near the camp: every load band lands it, the longest flight, 1.2 m of floor before
            // the rim and 0.8 m after the landing on the same rows.
            int hq = (int)System.Math.Round(w.Facilities.HQ.x * 10.0);
            int bx = 0;
            int by = 0;
            int bd = 0;
            int btx = 0;
            int bty = 0;
            int best = 0;
            int found = 0;
            int bBefore = 0;
            int bAfter = 0;
            for (int ny = -1400; ny <= -20; ny++)
            {
                for (int nx = hq - 900; nx <= hq + 900; nx++)
                {
                    NavFlags f = nav.Flags(nx, ny);
                    if ((f & NavFlags.Fit) == 0 || (f & NavFlags.Floor) == 0)
                    { continue; }
                    for (int d = -1; d <= 1; d += 2)
                    {
                        if (!nav.Fits(nx + d, ny))
                        { continue; }
                        int tx;
                        int ty;
                        byte mask = NavJumps.EdgeMask(nav, w.Engine, nx, ny, d, out tx, out ty);
                        if ((mask & 1) == 0)
                        { continue; }
                        found++;
                        int before = Runway(nav, nx, ny, -d, 12);
                        int after = Runway(nav, tx, ty, d, 8);
                        // A step before the rim and one after the landing; then the longest walk plus flight.
                        int len = System.Math.Abs(tx - nx) + before + after;
                        if (before < 2 || after < 1 || len <= best)
                        { continue; }
                        best = len;
                        bBefore = before;
                        bAfter = after;
                        bx = nx;
                        by = ny;
                        bd = d;
                        btx = tx;
                        bty = ty;
                    }
                }
                if ((ny & 63) == 0)
                {
                    yield return null;
                }
            }
            StringBuilder note = new StringBuilder();
            note.AppendLine("seed " + w.Seed + ", natural jump edges an empty-handed body can take in the scan: " + found);
            if (best == 0)
            {
                File.WriteAllText(Path.Combine(dir, "capture.txt"), note + "no natural edge with a runway found: NOT RUN\n");
                GameBootstrap.TestMode = false;
                Assert.Inconclusive("BLOCKED: no natural jump edge with a runway in the scanned caves (" + found + " edges seen)");
            }
            WorldPoint from = nav.FootOf(bx, by);
            WorldPoint land = nav.FootOf(btx, bty);
            note.AppendLine("edge: node (" + bx + "," + by + ") foot " + from.x.ToString("F2", CultureInfo.InvariantCulture) + "," + from.y.ToString("F2", CultureInfo.InvariantCulture) + " dir " + bd + " -> node (" + btx + "," + bty + ") foot " + land.x.ToString("F2", CultureInfo.InvariantCulture) + "," + land.y.ToString("F2", CultureInfo.InvariantCulture) + ", runway before " + bBefore + " after " + bAfter + ", devtools used " + w.DevToolsUsed);
            PlayerAgent p = w.Player;
            p.CancelAll(w);
            p.Motor.Teleport(nav, bx - bd * bBefore, by);
            WorldPoint ws = nav.FootOf(bx - bd * (bBefore / 2), by);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, ws.x, ws.y);
            w.Crew.StopWork(a, true);
            a.Motor.Teleport(nav, bx - bd * (bBefore / 2), by);
            CameraController cam = host.CameraCtl;
            cam.ZoomIndex = 3;
            cam.LookAt((from.x + land.x) * 0.5, System.Math.Max(from.y, land.y) + 1.2);
            for (int i = 0; i < 90; i++)
            {
                yield return null;
            }
            WorldPoint goal = nav.FootOf(btx + bd * bAfter, bty);
            PathQuery q = w.NewQuery(a, 0);
            q.Mode = GoalMode.Node;
            q.GoalNx = btx + bd * (bAfter - 1);
            q.GoalNy = bty;
            w.Paths.RunImmediate(q);
            Assert.AreEqual(QueryStatus.Succeeded, q.Status, "worker route");
            a.Motor.SetPath(w, a, q.Steps);
            // The game's own right-button order (open space = walk there).
            host.RightClickAt(goal.x, goal.y + 0.5);
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("frame,sim,file,minerX,minerY,minerMode,minerPlanned,workerX,workerY,workerMode,workerWaiting");
            int saved = 0;
            int quiet = 0;
            for (int frame = 0; frame < 1500 && quiet < 45; frame++)
            {
                yield return null;
                bool busy = p.Motor.Mode != MotorMode.Idle || a.Motor.Mode != MotorMode.Idle;
                quiet = busy ? 0 : quiet + 1;
                bool near = System.Math.Abs(p.Motor.X - from.x) < 3.2 || System.Math.Abs(a.Motor.X - from.x) < 3.2;
                bool air = p.Motor.Airborne || a.Motor.Airborne;
                string file = "";
                if (near && (air || frame % 3 == 0) && saved < 400)
                {
                    Texture2D tex = ViewSize.Grab();
                    file = "f" + saved.ToString("0000", CultureInfo.InvariantCulture) + ".png";
                    File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
                    Object.Destroy(tex);
                    saved++;
                }
                csv.Append(frame).Append(',').Append(w.Clock.SimTime.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(file).Append(',')
                    .Append(p.Motor.X.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(p.Motor.Y.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(p.Motor.Mode).Append(',').Append(p.Motor.PlannedJumpActive ? 1 : 0).Append(',')
                    .Append(a.Motor.X.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(a.Motor.Y.ToString("F4", CultureInfo.InvariantCulture)).Append(',').Append(a.Motor.Mode).Append(',').Append(a.Motor.JumpWaiting ? 1 : 0).AppendLine();
            }
            note.AppendLine("view " + ViewSize.Width + "x" + ViewSize.Height + ", zoom index " + cam.ZoomIndex + ", fixed step " + GameBootstrap.FixedStep + ", frames saved " + saved);
            note.AppendLine("my miner: take-offs " + p.Motor.Takeoffs + ", landings " + p.Motor.Landings + ", planned-jump failures " + p.Motor.PlannedJumpFails + ", jump " + p.Motor.Jump.StartX.ToString("F3", CultureInfo.InvariantCulture) + " -> " + p.Motor.Jump.LandX.ToString("F3", CultureInfo.InvariantCulture) + "," + p.Motor.Jump.LandY.ToString("F3", CultureInfo.InvariantCulture) + ", ends at " + p.Motor.X.ToString("F3", CultureInfo.InvariantCulture) + "," + p.Motor.Y.ToString("F3", CultureInfo.InvariantCulture) + " " + p.Motor.Mode);
            note.AppendLine("worker: take-offs " + a.Motor.Takeoffs + ", landings " + a.Motor.Landings + ", planned-jump failures " + a.Motor.PlannedJumpFails + ", jump " + a.Motor.Jump.StartX.ToString("F3", CultureInfo.InvariantCulture) + " -> " + a.Motor.Jump.LandX.ToString("F3", CultureInfo.InvariantCulture) + "," + a.Motor.Jump.LandY.ToString("F3", CultureInfo.InvariantCulture) + ", ends at " + a.Motor.X.ToString("F3", CultureInfo.InvariantCulture) + "," + a.Motor.Y.ToString("F3", CultureInfo.InvariantCulture) + " " + a.Motor.Mode);
            File.WriteAllText(Path.Combine(dir, "capture.txt"), note.ToString());
            File.WriteAllText(Path.Combine(dir, "telemetry.csv"), csv.ToString());
            GameBootstrap.TestMode = false;
            Assert.AreEqual(1, a.Motor.Takeoffs, "the worker jumped once");
            Assert.AreEqual(1, a.Motor.Landings);
            Assert.AreEqual(1, p.Motor.Takeoffs, "my miner jumped once");
            Assert.AreEqual(1, p.Motor.Landings);
            Assert.AreEqual(0, a.Motor.PlannedJumpFails + p.Motor.PlannedJumpFails);
            Assert.Greater(saved, 20, "frames were written");
        }
    }
}
