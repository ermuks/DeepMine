using System.Collections;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// -dmPixelShots &lt;outDir&gt; -dmPixelSet chars: the character art in the running game. Six workers of the six variants
    /// (levels 1, 10, 30 and 50: shovel, pickaxe, drill and power drill) beside my miner at every zoom, by day and by night;
    /// a pit with a climbing frame that my miner climbs out of, frame by frame; workers hanging still on the frame and
    /// digging at its foot with their lamps lit; my miner walking, frame by frame, at the two closest zooms.
    /// Every scene waits a fixed number of frames, so one build gives the same pictures each run.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private IEnumerator PixelCharsSet(string outDir)
        {
            GameWorld w = host.World;
            CameraController cam = host.CameraCtl;
            SetWeather(w, WeatherKind.Clear, 12);
            yield return PixelFrames(outDir, "settle", 0, 150);
            host.Hud.SetChromeVisible(false);
            cam.Following = false;
            w.Wallet.Earn(50000000);
            DebugWorldTools.BuyWithChain(w, "crew.recruit");
            const double pitX = 22.0;
            const double pitDepth = 4.0;
            DebugWorldTools.Carve(w, pitX - 1.2, -pitDepth, pitX + 1.2, 0.0);
            int ny0 = NavOf(-pitDepth);
            int[] levels = { 1, 10, 30, 50, 20, 40 };
            WorkerAgent[] crew = new WorkerAgent[6];
            for (int i = 0; i < 6; i++)
            {
                crew[i] = DebugWorldTools.SpawnWorker(w, 14.0 + i * 0.9, 0.0, levels[i]);
                crew[i].Variant = 1 + i;
                // Stopped for the line-up: nobody walks off to work, and everyone stands as an idle worker does.
                w.Crew.StopWork(crew[i]);
            }
            PixelPlacePlayer(w, 13.0, 0.0);
            yield return PixelFrames(outDir, "settle", 0, 90);
            // The line-up at every zoom, by day; then at the closest three by night.
            for (int z = 0; z < cam.ZoomPixelsPerCell.Length; z++)
            {
                cam.ZoomIndex = z;
                cam.LookAt(16.0, 0.7);
                yield return PixelFrames(outDir, "lineup_day_z" + ZoomName(cam, z), 1, 3);
            }
            SetWeather(w, WeatherKind.Clear, 23);
            for (int z = 0; z < 3; z++)
            {
                cam.ZoomIndex = z;
                cam.LookAt(16.0, 0.7);
                yield return PixelFrames(outDir, "lineup_night_z" + ZoomName(cam, z), 1, 6);
            }
            SetWeather(w, WeatherKind.Clear, 12);
            // My miner walks past the line: every frame at the closest zoom, then at the default one.
            cam.ZoomIndex = 0;
            cam.Following = true;
            yield return PixelFrames(outDir, "settle", 0, 60);
            w.Player.IssueMove(w, w.Player.Motor.X + 2.5, w.Player.Motor.Y + 0.5);
            yield return PixelFrames(outDir, "walk_z" + ZoomName(cam, 0), 40, 1);
            yield return PixelUntilStanding(600);
            cam.ZoomIndex = 3;
            yield return PixelFrames(outDir, "settle", 0, 30);
            w.Player.IssueMove(w, w.Player.Motor.X - 2.5, w.Player.Motor.Y + 0.5);
            yield return PixelFrames(outDir, "walk_z" + ZoomName(cam, 3), 40, 1);
            yield return PixelUntilStanding(600);
            // The pit: two workers put on the frame (they hang still), two digging at its foot, my miner climbing out.
            cam.Following = false;
            int midX = NavOf(pitX);
            int footY = ny0;
            crew[0].Motor.PlaceAt(w.Nav, midX - 8, footY + 16);
            crew[1].Motor.PlaceAt(w.Nav, midX + 8, footY + 24);
            crew[2].Motor.PlaceAt(w.Nav, midX - 9, footY);
            crew[3].Motor.PlaceAt(w.Nav, midX + 9, footY);
            w.Crew.ResumeWork(crew[2]);
            w.Crew.ResumeWork(crew[3]);
            w.Player.Motor.PlaceAt(w.Nav, midX, footY);
            yield return PixelFrames(outDir, "settle", 0, 40);
            for (int z = 0; z < 4; z++)
            {
                cam.ZoomIndex = z;
                cam.LookAt(pitX, -pitDepth * 0.5 + 0.2);
                yield return PixelFrames(outDir, "pit_z" + ZoomName(cam, z), 1, 3);
            }
            cam.ZoomIndex = 0;
            cam.LookAt(pitX, -pitDepth + 1.2);
            yield return PixelFrames(outDir, "pit_dig_z" + ZoomName(cam, 0), 40, 2);
            cam.ZoomIndex = 1;
            cam.LookAt(pitX, -pitDepth * 0.5 + 0.2);
            w.Player.IssueMove(w, pitX + 3.0, 0.5);
            yield return PixelFrames(outDir, "climb_z" + ZoomName(cam, 1), 90, 2);
            yield return PixelUntilStanding(900);
            // Stopped half-way up: the hang must be still, frame after frame.
            w.Player.Motor.PlaceAt(w.Nav, midX, footY + 20);
            cam.ZoomIndex = 0;
            cam.LookAt(pitX, -pitDepth + 2.4);
            yield return PixelFrames(outDir, "hang_z" + ZoomName(cam, 0), 12, 20);
            // Off the frame again: the front view, the tool and the pack must be back.
            PixelPlacePlayer(w, 18.0, 0.0);
            cam.LookAt(18.0, 0.7);
            yield return PixelFrames(outDir, "after_frame_z" + ZoomName(cam, 0), 1, 20);
        }

        /// <summary>Metres to a nav cell index.</summary>
        private static int NavOf(double metres)
        {
            return Mathf.RoundToInt((float)(metres * WorldConstants.CellsPerMeter / WorldConstants.NavCellSize));
        }
    }
}
