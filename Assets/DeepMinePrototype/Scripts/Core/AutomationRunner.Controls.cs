using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DeepMine
{
    /// <summary>
    /// -dmControlShots &lt;outDir&gt;: the mouse-only controls, for review, through injected Input System devices (the
    /// PC's own are switched off): a right click sends my miner, a left click strikes once, a left drag moves the view,
    /// Space held follows my miner (a drag still wins), Q takes a stick of dynamite (its flight drawn) and a left click
    /// throws it. Frames every 0.25 s (fNNN_scene.png), track.csv (time, scene, miner, view focus, follow, aim, sticks),
    /// report.txt (one PASS/FAIL line per check) and probe.log. Uses developer carving. Quits when done.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private StringBuilder ctlTrack;
        private StringBuilder ctlReport;
        private int ctlFrame;
        private int ctlFailed;

        private IEnumerator ControlShots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            host.InitAll(null);
            InputProbe.Open(Path.Combine(outDir, "probe.log"));
            injMouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix + "Mouse");
            injKeyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix + "Keyboard");
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            CameraController cam = host.CameraCtl;
            ctlTrack = new StringBuilder("t,scene,x,y,focusX,focusY,following,aiming,sticks\n");
            ctlReport = new StringBuilder();
            ctlReport.AppendLine("Injected input (InputSystem.QueueStateEvent on devices added for this run), not the OS or a physical device.");
            yield return WaitReal(1.5f);
            // A room 6 m tall and 14 m wide, 3 m under the grass.
            DebugWorldTools.Carve(w, 20.0, -9.0, 34.0, -3.0);
            PlaceAgent(w, p, 22.0, -9.0);
            // One step out from the default: the whole 14 m room and its walls in the picture.
            cam.ZoomIndex = 4;
            cam.LookAt(27.0, -6.0);
            yield return WaitReal(1.0f);
            CtlCheck("the view starts free (no Space held)", !cam.Following, "following " + cam.Following);

            // A. Right click: walk there.
            yield return Click(ScreenOf(32.0, -8.5), true);
            for (int k = 0; k < 40 && p.Motor.X < 31.5; k++)
            {
                yield return CtlShots(outDir, w, p, cam, "A", 1);
            }
            CtlCheck("A right click walked my miner across the room", p.Motor.X > 30.5, "x " + F2(p.Motor.X));
            CtlCheck("A the view did not follow him", !cam.Following, "following " + cam.Following);

            // B. Left click on the rock right of him: one strike.
            // The rock 9 m down wants mining power 3; the stage start has less. Raised by function call for this scene.
            w.StageNumber = Math.Max(w.StageNumber, 2);
            w.ApplyPlayerStats();
            PlaceAgent(w, p, 33.2, -9.0);
            yield return WaitReal(0.5f);
            long gramsBefore = p.Backpack.MassGrams;
            yield return MoveTo(ScreenOf(34.3, -8.2));
            yield return Button(false, true);
            yield return Button(false, false);
            CtlCheck("B one left click on rock in reach is one swing", p.IsSwinging, "swinging " + p.IsSwinging);
            yield return CtlShots(outDir, w, p, cam, "B", 4);
            long gramsOne = p.Backpack.MassGrams;
            CtlCheck("B that one swing broke rock into the bag", gramsOne > gramsBefore, "bag " + gramsBefore + " g -> " + gramsOne + " g");
            // A second click on the same spot, now open: the face behind it is out of his reach, so he steps up and swings.
            double xOne = p.Motor.X;
            yield return MoveTo(ScreenOf(34.3, -8.2));
            yield return Button(false, true);
            yield return Button(false, false);
            yield return CtlShots(outDir, w, p, cam, "B", 10);
            CtlCheck("B a second click out of reach: he stepped up and swung once more", p.Backpack.MassGrams > gramsOne, "x " + F2(xOne) + " -> " + F2(p.Motor.X) + ", bag " + gramsOne + " g -> " + p.Backpack.MassGrams + " g");

            // C. Left drag: the view moves, my miner does not.
            double fx0 = cam.FocusX;
            double px0 = p.Motor.X;
            Vector2 mid = new Vector2(ViewSize.Width * 0.5f, ViewSize.Height * 0.55f);
            yield return MoveTo(mid);
            yield return Button(false, true);
            yield return DragTo(mid + new Vector2(-420f, 0f), 14);
            yield return CtlShots(outDir, w, p, cam, "C", 2);
            yield return Button(false, false);
            yield return CtlShots(outDir, w, p, cam, "C", 2);
            CtlCheck("C a left drag moved the view right (the ground followed the pointer left)", cam.FocusX - fx0 > 2.0, "focusX " + F2(fx0) + " -> " + F2(cam.FocusX));
            CtlCheck("C the drag neither dug nor walked", Math.Abs(p.Motor.X - px0) < 0.2 && p.Current == null, "x " + F2(px0) + " -> " + F2(p.Motor.X));

            // D. Space held: the view follows him; a drag meanwhile wins; let go of Space, the view stays.
            p.IssueMove(w, 21.0, -9.0);
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.Space));
            yield return CtlShots(outDir, w, p, cam, "D", 10);
            CtlCheck("D Space held: the view follows my miner", cam.Following && Math.Abs(cam.FocusX - p.Motor.X) < 2.5, "focusX " + F2(cam.FocusX) + " miner " + F2(p.Motor.X));
            yield return MoveTo(mid);
            yield return Button(false, true);
            yield return DragTo(mid + new Vector2(-380f, 0f), 12);
            double dragged = cam.FocusX;
            yield return CtlShots(outDir, w, p, cam, "D", 2);
            CtlCheck("D a drag with Space still held moves the view away from him", !cam.Following && Math.Abs(dragged - p.Motor.X) > 2.0, "focusX " + F2(dragged) + " miner " + F2(p.Motor.X));
            yield return Button(false, false);
            yield return CtlShots(outDir, w, p, cam, "D", 6);
            CtlCheck("D the drag over, Space still held: following again", cam.Following, "following " + cam.Following);
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
            yield return Frames(3);
            double rest = cam.FocusX;
            p.IssueMove(w, 32.0, -9.0);
            yield return CtlShots(outDir, w, p, cam, "D", 10);
            CtlCheck("D Space let go: the view stays while he walks off", !cam.Following && Math.Abs(cam.FocusX - rest) < 0.05, "focusX " + F2(rest) + " -> " + F2(cam.FocusX) + " miner " + F2(p.Motor.X));

            // E. Q: a stick in hand, its flight drawn to the pointer; a left click throws it.
            PlaceAgent(w, p, 24.0, -9.0);
            cam.LookAt(27.0, -6.0);
            w.PlayerDynamite = Math.Max(w.PlayerDynamite, 2);
            int sticks = w.PlayerDynamite;
            yield return MoveTo(ScreenOf(29.5, -5.0));
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState(Key.Q));
            yield return Frames(2);
            InputSystem.QueueStateEvent(injKeyboard, new KeyboardState());
            yield return Frames(2);
            CtlCheck("E Q takes a stick in hand", host.DynamiteAiming, "aiming " + host.DynamiteAiming);
            // The pointer first out of throwing reach (the drawn flight comes down short), then in reach (through it).
            CtlPointer("E far", ScreenOf(29.5, -5.0));
            yield return CtlShots(outDir, w, p, cam, "E", 2);
            const double AimX = 27.0;
            const double AimY = -7.5;
            yield return MoveTo(ScreenOf(AimX, AimY));
            CtlPointer("E near", ScreenOf(AimX, AimY));
            yield return CtlShots(outDir, w, p, cam, "E", 2);
            yield return Button(false, true);
            yield return Button(false, false);
            CtlCheck("E the left click threw it and put the hand down", !host.DynamiteAiming && w.PlayerDynamite == sticks - 1, "aiming " + host.DynamiteAiming + " sticks " + sticks + " -> " + w.PlayerDynamite);
            // The stick, frame by frame, against the pointer it was thrown at.
            double nearest = double.MaxValue;
            Dynamite stick = w.Dynamites.Count > 0 ? w.Dynamites[w.Dynamites.Count - 1] : null;
            for (int f = 0; f < 150 && stick != null && w.Dynamites.Contains(stick); f++)
            {
                double sx = stick.X;
                double sy = stick.Y;
                yield return null;
                if (stick.Held <= 0f)
                {
                    nearest = Math.Min(nearest, CtlSegment(AimX, AimY, sx, sy, stick.X, stick.Y));
                }
                if (f % 9 == 8)
                {
                    ViewSize.Capture(Path.Combine(outDir, "f" + ctlFrame.ToString("000", CultureInfo.InvariantCulture) + "_E.png"));
                    ctlFrame++;
                }
            }
            CtlCheck("E the stick flew through the pointer", nearest < 0.15, "nearest " + F2(nearest) + " m");
            yield return CtlShots(outDir, w, p, cam, "E", 4);

            // F. A left click far off: the place is reserved and he goes there (up the wall) to dig it; a new left click
            // before he is there replaces it (one reservation at a time) and he digs the new place instead.
            PlaceAgent(w, p, 22.0, -9.0);
            cam.LookAt(27.0, -6.0);
            yield return WaitReal(0.5f);
            long firstX = DMath.CellOfMeters(34.05);
            long firstY = DMath.CellOfMeters(-6.0);
            bool firstSolid = w.Terrain.IsSolid(firstX, firstY);
            long gramsF = p.Backpack.MassGrams;
            yield return Click(ScreenOf(34.3, -6.0), false);
            CtlCheck("F a far left click reserves the place (one Mine order) and does not strike from here", CtlMineOrders(p) == 1 && !p.IsSwinging, "orders " + CtlMineOrders(p) + " swinging " + p.IsSwinging);
            int most = 0;
            for (int k = 0; k < 6; k++)
            {
                yield return CtlShots(outDir, w, p, cam, "F", 1);
                most = Math.Max(most, CtlMineOrders(p));
            }
            double xMid = p.Motor.X;
            CtlCheck("F he set off toward it", xMid > 23.0, "x 22.00 -> " + F2(xMid));
            yield return Click(ScreenOf(19.7, -5.6), false);
            for (int k = 0; k < 60 && p.Backpack.MassGrams == gramsF; k++)
            {
                yield return CtlShots(outDir, w, p, cam, "F", 1);
                most = Math.Max(most, CtlMineOrders(p));
            }
            yield return CtlShots(outDir, w, p, cam, "F", 4);
            CtlCheck("F never more than one reservation", most <= 1, "most " + most);
            CtlCheck("F the second click replaced the first: he dug at the left wall", p.Backpack.MassGrams > gramsF && p.Motor.X < 21.5, "x " + F2(p.Motor.X) + " y " + F2(p.Motor.Y) + ", bag " + gramsF + " g -> " + p.Backpack.MassGrams + " g");
            CtlCheck("F the first place was left alone", !firstSolid || w.Terrain.IsSolid(firstX, firstY), "solid before " + firstSolid + " after " + w.Terrain.IsSolid(firstX, firstY));

            File.WriteAllText(Path.Combine(outDir, "track.csv"), ctlTrack.ToString());
            ctlReport.AppendLine(ctlFailed == 0 ? "ALL PASS" : ctlFailed + " FAILED");
            File.WriteAllText(Path.Combine(outDir, "report.txt"), ctlReport.ToString());
            Debug.Log("[DeepMine] ControlShots done: frames " + ctlFrame + ", failed " + ctlFailed);
            InputProbe.Close();
            yield return WaitReal(0.5f);
            Application.Quit();
        }

        private IEnumerator CtlShots(string outDir, GameWorld w, PlayerAgent p, CameraController cam, string scene, int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return WaitReal(0.25f);
                ViewSize.Capture(Path.Combine(outDir, "f" + ctlFrame.ToString("000", CultureInfo.InvariantCulture) + "_" + scene + ".png"));
                ctlTrack.Append(w.Clock.SimTime.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(scene).Append(',');
                ctlTrack.Append(F2(p.Motor.X)).Append(',').Append(F2(p.Motor.Y)).Append(',');
                ctlTrack.Append(F2(cam.FocusX)).Append(',').Append(F2(cam.FocusY)).Append(',');
                ctlTrack.Append(cam.Following ? 1 : 0).Append(',').Append(host.DynamiteAiming ? 1 : 0).Append(',').Append(w.PlayerDynamite).Append('\n');
                ctlFrame++;
            }
        }

        private void CtlCheck(string what, bool ok, string detail)
        {
            if (!ok)
            {
                ctlFailed++;
            }
            ctlReport.AppendLine((ok ? "PASS " : "FAIL ") + what + " (" + detail + ")");
        }

        private static int CtlMineOrders(PlayerAgent p)
        {
            int n = p.Current != null && p.Current.Type == PlayerCommandType.Mine ? 1 : 0;
            for (int i = 0; i < p.Queue.Count; i++)
            {
                if (p.Queue[i].Type == PlayerCommandType.Mine)
                {
                    n++;
                }
            }
            return n;
        }

        private void CtlPointer(string what, Vector2 screen)
        {
            ctlReport.AppendLine("POINTER " + what + " frame " + ctlFrame + " at " + screen.x.ToString("0", CultureInfo.InvariantCulture) + "," + screen.y.ToString("0", CultureInfo.InvariantCulture));
        }

        private static double CtlSegment(double px, double py, double x0, double y0, double x1, double y1)
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            double l2 = dx * dx + dy * dy;
            double t = l2 < 1e-12 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((px - x0) * dx + (py - y0) * dy) / l2));
            double ex = x0 + dx * t - px;
            double ey = y0 + dy * t - py;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        private static string F2(double v)
        {
            return v.ToString("0.00", CultureInfo.InvariantCulture);
        }
    }
}
