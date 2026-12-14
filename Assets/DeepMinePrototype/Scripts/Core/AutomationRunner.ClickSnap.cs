using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepMine
{
    /// <summary>
    /// -dmClickSnap &lt;outDir&gt;: stage rules, loose left clicks around my miner. Three places are set up by function call
    /// (a pit beside the camp's foundation, a pit in open ground, a pit down to the stage's floor, a 12 cm shallow pit); at each, the same
    /// clicks (on the faces, in the pit's air, on the miner himself, inside the walls, in the sky, under the floor) are
    /// queued as Input System mouse events and go through the game's own click path. The ground is put back after each
    /// click. Writes clicksnap.csv and clicksnap.txt: what each click dug, where the ring said it would, and what was
    /// left waiting. Injected input: no person clicked, nobody's gaze was measured.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ClickSnapHook()
        {
            string dir = GameBootstrap.Arg("-dmClickSnap");
            if (dir == null)
            { return; }
            GameBootstrap boot = Object.FindAnyObjectByType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("[DeepMine] -dmClickSnap: no GameBootstrap in the scene");
                Application.Quit(3);
                return;
            }
            AutomationRunner r = boot.GetComponent<AutomationRunner>();
            if (r == null)
            {
                r = boot.gameObject.AddComponent<AutomationRunner>();
            }
            r.host = boot;
            r.StartCoroutine(r.ClickSnapRun(dir));
        }

        private struct SnapClick
        {
            public string Kind;
            public double Dx;
            public double Dy;

            public SnapClick(string kind, double dx, double dy)
            {
                Kind = kind;
                Dx = dx;
                Dy = dy;
            }
        }

        private const double SnapPitHalf = 0.45;

        private static SnapClick[] SnapClicks(double depth)
        {
            return new[]
            {
                new SnapClick("face", -0.47, 0.35),
                new SnapClick("face", 0.47, 0.35),
                new SnapClick("face", 0.0, -0.02),
                new SnapClick("pit_air", -0.25, 0.35),
                new SnapClick("pit_air", 0.25, 0.35),
                new SnapClick("pit_air", -0.3, 0.6),
                new SnapClick("pit_air", 0.3, 0.6),
                new SnapClick("pit_air", -0.15, 0.15),
                new SnapClick("pit_air", 0.2, 0.05),
                new SnapClick("body", 0.0, 0.1),
                new SnapClick("body", 0.0, 0.5),
                new SnapClick("body", -0.06, 0.9),
                new SnapClick("body", 0.05, 1.1),
                new SnapClick("buried", -0.65, 0.3),
                new SnapClick("buried", 0.65, 0.3),
                new SnapClick("buried", 0.0, -0.2),
                new SnapClick("buried", -0.3, -0.12),
                new SnapClick("sky", -0.8, depth + 0.2),
                new SnapClick("sky", 0.8, depth + 0.25),
            };
        }

        private struct SnapResult
        {
            public bool Dug;
            public long Removed;
            public double StruckX;
            public double StruckY;
            public float FirstImpact;
            public int Swings;
        }

        private IEnumerator ClickSnapRun(string outDir)
        {
            Directory.CreateDirectory(outDir);
            while (host.World == null || host.Hud == null || host.CameraCtl == null)
            {
                yield return null;
            }
            host.AutosaveEnabled = false;
            AutomationInput.Isolate("automation");
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            TourCreatePointer();
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            StringBuilder log = new StringBuilder();
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("site,kind,dx,dy,clicked_solid,clicked_protected,clicked_below_floor,ring_shown,ring_dx,ring_dy,dug,removed,struck_dx,struck_dy,click_to_struck_m,ring_to_struck_m,first_impact_s,swings,left_waiting,fail_key");
            log.AppendLine("Click snap run. Every click is a queued Input System mouse event through GameBootstrap.ClickAt; no person clicked,");
            log.AppendLine("no gaze or fatigue was measured. Set up by function call: the pits (carved), the miner's place, full stamina,");
            log.AppendLine("an empty backpack and the ground put back after each click.");
            SetWeather(w, WeatherKind.Clear, 12);
            yield return WaitReal(2.0f);
            if (!w.StageRules || w.StagePhase != StagePhase.Running)
            {
                log.AppendLine("ABORT: not a running stage (" + w.StagePhase + ")");
                File.WriteAllText(Path.Combine(outDir, "clicksnap.txt"), log.ToString());
                Application.Quit(4);
                yield break;
            }
            SnapResult cur = new SnapResult();
            System.Action<Agent, MiningShape, StrikeResult> onStruck = (a, shape, r) =>
            {
                if (a != p)
                { return; }
                cur.Swings++;
                if (r != null && r.Removed > 0 && !cur.Dug)
                {
                    cur.Dug = true;
                    cur.Removed = r.Removed;
                    cur.StruckX = (shape.CenterX + 0.5) * WorldConstants.CellSize;
                    cur.StruckY = (shape.CenterY + 0.5) * WorldConstants.CellSize;
                }
            };
            string failKey = null;
            System.Action<PlayerCommand> onFail = c => { failKey = c.FailKey; };
            w.Struck += onStruck;
            p.CommandFailed += onFail;
            // The camp's foundation: the first unprotected column right of the sale point, 30 cm down.
            Facility camp = w.StageSalePoint;
            double edge = camp != null ? camp.x + camp.halfWidth : p.Motor.X;
            long probeY = DMath.CellOfMeters(-0.3);
            long fe = DMath.CellOfMeters(edge - 1.0);
            long lastProt = long.MinValue;
            for (long x = fe; x < fe + 400; x++)
            {
                if (w.IsProtectedCell(x, probeY))
                {
                    lastProt = x;
                }
            }
            double campWall = lastProt != long.MinValue ? (lastProt + 1) * WorldConstants.CellSize : edge;
            double floorY = w.Rights.FloorCellY != long.MinValue ? w.Rights.FloorCellY * WorldConstants.CellSize : -1.5;
            log.AppendLine("Camp foundation right edge (30 cm down): " + F(campWall) + " m" + (lastProt == long.MinValue ? " (none found: camp edge used)" : "") + "; stage floor " + F(floorY) + " m.");
            string[] names = { "A_camp_edge", "B_open", "C_floor", "D_shallow" };
            double[] centers = { campWall + SnapPitHalf - 0.02, campWall + 3.5, campWall + 7.0, campWall + 10.5 };
            double[] depths = { 0.7, 0.7, -floorY, 0.12 };
            int total = 0;
            int dugNear = 0;
            int refused = 0;
            int waiting = 0;
            int honest = 0;
            Dictionary<string, int[]> byKind = new Dictionary<string, int[]>();
            for (int s = 0; s < names.Length; s++)
            {
                double cx = centers[s];
                double depth = depths[s];
                double footY = -depth;
                DebugWorldTools.Carve(w, cx - SnapPitHalf, footY, cx + SnapPitHalf, 0.5);
                long sx0 = DMath.CellOfMeters(cx - 1.3);
                long sx1 = DMath.CellOfMeters(cx + 1.3);
                long sy0 = DMath.CellOfMeters(footY - 0.6);
                long sy1 = DMath.CellOfMeters(0.6);
                byte[] snap = SnapRegion(w, sx0, sy0, sx1, sy1);
                SnapClick[] clicks = SnapClicks(depth);
                log.AppendLine();
                log.AppendLine(names[s] + ": pit " + F(cx - SnapPitHalf) + ".." + F(cx + SnapPitHalf) + " m, bottom " + F(footY) + " m.");
                for (int i = 0; i < clicks.Length; i++)
                {
                    SnapClick k = clicks[i];
                    RestoreRegion(w, snap, sx0, sy0, sx1, sy1);
                    p.CancelAll(w);
                    int nx;
                    int ny;
                    w.Nav.NodeOfFoot(cx, footY, out nx, out ny);
                    p.Motor.Teleport(w.Nav, nx, ny);
                    p.Stamina = p.MaxStamina;
                    p.Backpack.Clear();
                    host.CameraCtl.LookAt(cx, footY + 0.6);
                    yield return WaitReal(0.6f);
                    double fx = p.Motor.X;
                    double fy = p.Motor.Y;
                    double px = fx + k.Dx;
                    double py = fy + k.Dy;
                    long pcx = DMath.CellOfMeters(px);
                    long pcy = DMath.CellOfMeters(py);
                    bool clickedSolid = w.Terrain.IsSolid(pcx, pcy);
                    bool clickedProt = w.IsProtectedCell(pcx, pcy);
                    bool clickedBelow = w.Rights.FloorCellY != long.MinValue && pcy < w.Rights.FloorCellY;
                    yield return MoveTo(StageScreenOf(px, py));
                    yield return Frames(3);
                    WorldCursor cursor = host.PointerCursor;
                    bool ringShown = cursor != null && cursor.RingVisible;
                    double rx = ringShown ? cursor.RingX : 0;
                    double ry = ringShown ? cursor.RingY : 0;
                    if (s == 0 && (i == 3 || i == 9))
                    {
                        yield return Shot(outDir, names[s] + "_" + i.ToString("00", CultureInfo.InvariantCulture) + "_" + k.Kind + "_hover.png");
                    }
                    cur = new SnapResult();
                    failKey = null;
                    float t0 = Time.realtimeSinceStartup;
                    yield return Button(false, true);
                    yield return Button(false, false);
                    while (Time.realtimeSinceStartup - t0 < 4f && !cur.Dug)
                    {
                        yield return null;
                        if (cur.Swings > 0 && cur.FirstImpact == 0f)
                        {
                            cur.FirstImpact = Time.realtimeSinceStartup - t0;
                        }
                    }
                    if (s == 0 && (i == 3 || i == 9))
                    {
                        yield return Shot(outDir, names[s] + "_" + i.ToString("00", CultureInfo.InvariantCulture) + "_" + k.Kind + "_after.png");
                    }
                    string left = p.Current != null ? p.Current.Type + ":" + p.Current.Phase : "";
                    double clickToStruck = cur.Dug ? Dist(px, py, cur.StruckX, cur.StruckY) : -1;
                    double ringToStruck = cur.Dug && ringShown ? Dist(rx, ry, cur.StruckX, cur.StruckY) : -1;
                    // Near: the dug spot within 0.5 m of the click (a click on the miner counts wherever it dug).
                    bool near = cur.Dug && (k.Kind == "body" || clickToStruck <= 0.5);
                    // Honest preview: a ring where it then dug (within 4 cm), or no ring and nothing dug.
                    bool hon = (ringShown && cur.Dug && ringToStruck <= 0.04) || (!ringShown && !cur.Dug);
                    total++;
                    if (near)
                    {
                        dugNear++;
                    }
                    if (!cur.Dug && left.Length == 0)
                    {
                        refused++;
                    }
                    if (left.Length > 0 && !cur.Dug)
                    {
                        waiting++;
                    }
                    if (hon)
                    {
                        honest++;
                    }
                    int[] kc;
                    if (!byKind.TryGetValue(k.Kind, out kc))
                    {
                        kc = new int[3];
                        byKind[k.Kind] = kc;
                    }
                    kc[0]++;
                    kc[1] += near ? 1 : 0;
                    kc[2] += hon ? 1 : 0;
                    csv.Append(names[s]).Append(',').Append(k.Kind).Append(',').Append(F(k.Dx)).Append(',').Append(F(k.Dy)).Append(',')
                        .Append(clickedSolid ? 1 : 0).Append(',').Append(clickedProt ? 1 : 0).Append(',').Append(clickedBelow ? 1 : 0).Append(',')
                        .Append(ringShown ? 1 : 0).Append(',').Append(ringShown ? F(rx - fx) : "").Append(',').Append(ringShown ? F(ry - fy) : "").Append(',')
                        .Append(cur.Dug ? 1 : 0).Append(',').Append(cur.Removed).Append(',')
                        .Append(cur.Dug ? F(cur.StruckX - fx) : "").Append(',').Append(cur.Dug ? F(cur.StruckY - fy) : "").Append(',')
                        .Append(cur.Dug ? F(clickToStruck) : "").Append(',').Append(ringToStruck >= 0 ? F(ringToStruck) : "").Append(',')
                        .Append(cur.FirstImpact > 0f ? cur.FirstImpact.ToString("0.00", CultureInfo.InvariantCulture) : "").Append(',')
                        .Append(cur.Swings).Append(',').Append(left).Append(',').Append(failKey ?? "").AppendLine();
                    log.AppendLine("  " + k.Kind.PadRight(8) + " (" + F(k.Dx) + "," + F(k.Dy) + ")  " + (cur.Dug ? "dug " + cur.Removed + " cells " + F(clickToStruck) + " m from the click" : "nothing dug") + (left.Length > 0 ? ", still " + left : "") + (failKey != null ? ", " + failKey : "") + (ringShown ? "" : ", no ring") + (hon ? "" : ", ring NOT where it dug"));
                }
                RestoreRegion(w, snap, sx0, sy0, sx1, sy1);
            }
            w.Struck -= onStruck;
            p.CommandFailed -= onFail;
            log.AppendLine();
            log.AppendLine("Clicks " + total + ": dug near the click " + dugNear + " (" + Pct(dugNear, total) + "), nothing and nothing waiting " + refused + ", left waiting " + waiting + ", ring honest " + honest + " (" + Pct(honest, total) + ").");
            foreach (KeyValuePair<string, int[]> e in byKind)
            {
                log.AppendLine("  " + e.Key.PadRight(8) + " dug near " + e.Value[1] + "/" + e.Value[0] + ", ring honest " + e.Value[2] + "/" + e.Value[0]);
            }
            File.WriteAllText(Path.Combine(outDir, "clicksnap.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(outDir, "clicksnap.txt"), log.ToString());
            yield return null;
            Application.Quit(0);
        }

        private static string F(double v)
        {
            return v.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private static string Pct(int a, int b)
        {
            return b == 0 ? "-" : (100.0 * a / b).ToString("0", CultureInfo.InvariantCulture) + "%";
        }

        private static double Dist(double ax, double ay, double bx, double by)
        {
            double dx = ax - bx;
            double dy = ay - by;
            return System.Math.Sqrt(dx * dx + dy * dy);
        }

        private static byte[] SnapRegion(GameWorld w, long x0, long y0, long x1, long y1)
        {
            int nx = (int)(x1 - x0 + 1);
            int ny = (int)(y1 - y0 + 1);
            byte[] s = new byte[nx * ny];
            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    s[(y - y0) * nx + (x - x0)] = w.Terrain.GetMaterial(x, y);
                }
            }
            return s;
        }

        /// <summary>Puts the ground of a SnapRegion back: what a strike took returns, and air stays air.</summary>
        private static void RestoreRegion(GameWorld w, byte[] s, long x0, long y0, long x1, long y1)
        {
            int nx = (int)(x1 - x0 + 1);
            w.Terrain.BeginBatch();
            try
            {
                for (long y = y0; y <= y1; y++)
                {
                    for (long x = x0; x <= x1; x++)
                    {
                        byte want = s[(y - y0) * nx + (x - x0)];
                        bool solid = w.Terrain.IsSolid(x, y);
                        if (want != WorldConstants.Air && !solid)
                        {
                            w.Terrain.SetCell(x, y, want);
                        }
                        else if (want == WorldConstants.Air && solid)
                        {
                            w.Terrain.RemoveCell(x, y);
                        }
                    }
                }
            }
            finally
            {
                w.Terrain.EndBatch();
            }
            w.Paths.ClearCache();
        }
    }
}
