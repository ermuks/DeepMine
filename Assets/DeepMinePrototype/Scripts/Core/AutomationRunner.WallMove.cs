using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// -dmWallMoveShots &lt;outDir&gt;: routes on the back wall of dug space, for review. Carves a room with a deep pit in its
    /// floor, sends my miner across the pit and then from the pit's bottom up to the far floor and back down into the pit (a drop), with three workers set
    /// down at the bottom of the pit (they leave for their work on their own). Takes a frame every 0.25 s and writes the
    /// miner's track (track.csv: time, foot x/y, motor mode, step kind). Uses developer carving (no money). Quits when done.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private IEnumerator WallMoveShots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            yield return WaitReal(1.5f);
            // A room 6 m tall and 14 m wide, 3 m under the grass, with a pit 6 m wide and 7 m deep in its floor.
            DebugWorldTools.Carve(w, 20.0, -9.0, 34.0, -3.0);
            DebugWorldTools.Carve(w, 24.0, -16.0, 30.0, -9.0);
            PlaceAgent(w, p, 21.0, -9.0);
            for (int i = 0; i < 3; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, 25.5 + i * 1.2, -16.0);
                PlaceAgent(w, a, 25.5 + i * 1.2, -16.0);
            }
            host.CameraCtl.ZoomIndex = 3;
            host.CameraCtl.LookAt(27.0, -9.5);
            yield return WaitReal(1.5f);
            StringBuilder track = new StringBuilder("t,x,y,mode,kind,leg\n");
            double t0 = w.Clock.SimTime;
            int frame = 0;
            p.IssueMove(w, 33.0, -9.0);
            for (int k = 0; k < 48; k++)
            {
                WallMoveFrame(outDir, w, p, track, t0, "A", ref frame);
                yield return WaitReal(0.25f);
                if (p.Motor.X > 32.8 && p.Motor.Mode == MotorMode.Idle && k > 4)
                { break; }
            }
            PlaceAgent(w, p, 27.0, -16.0);
            yield return WaitReal(0.5f);
            p.IssueMove(w, 21.0, -9.0);
            for (int k = 0; k < 64; k++)
            {
                WallMoveFrame(outDir, w, p, track, t0, "B", ref frame);
                yield return WaitReal(0.25f);
                if (p.Motor.X < 21.2 && p.Motor.Mode == MotorMode.Idle && k > 4)
                { break; }
            }
            // C. Down into the pit: a drop to its floor, not a climb down the wall.
            yield return WaitReal(0.5f);
            p.IssueMove(w, 27.0, -16.0);
            for (int k = 0; k < 40; k++)
            {
                WallMoveFrame(outDir, w, p, track, t0, "C", ref frame);
                yield return WaitReal(0.25f);
                if (p.Motor.Y < -15.8 && p.Motor.Mode == MotorMode.Idle && k > 2)
                { break; }
            }
            File.WriteAllText(Path.Combine(outDir, "track.csv"), track.ToString());
            Debug.Log("[DeepMine] WallMoveShots done: frames " + frame + " miner at " + p.Motor.X.ToString("0.00", CultureInfo.InvariantCulture) + ", " + p.Motor.Y.ToString("0.00", CultureInfo.InvariantCulture));
            yield return WaitReal(0.5f);
            Application.Quit();
        }

        private static void WallMoveFrame(string outDir, GameWorld w, PlayerAgent p, StringBuilder track, double t0, string leg, ref int frame)
        {
            ViewSize.Capture(Path.Combine(outDir, "f" + frame.ToString("000") + "_" + leg + ".png"));
            track.Append((w.Clock.SimTime - t0).ToString("0.00", CultureInfo.InvariantCulture)).Append(',');
            track.Append(p.Motor.X.ToString("0.000", CultureInfo.InvariantCulture)).Append(',');
            track.Append(p.Motor.Y.ToString("0.000", CultureInfo.InvariantCulture)).Append(',');
            track.Append(p.Motor.Mode).Append(',').Append(p.Motor.CurrentKind).Append(',').Append(leg).Append('\n');
            frame++;
        }
    }
}
