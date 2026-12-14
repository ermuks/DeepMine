using System.Collections;
using System.IO;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// -dmCaveShots &lt;outDir&gt;: natural caves and the back wall of dug space, for review. Finds a cave 25-60 m down, takes a
    /// picture while it is closed (it must stay dark), digs a shaft that stops just above it (only the part within reveal
    /// distance may show), digs into it (the whole cave shows, with its back wall), puts the miner and three workers in it
    /// and takes pictures at four zoom levels; then a dug room in the soil next to the camp and a cave opened 1 km down.
    /// Uses developer carving (no money). Quits when done.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private IEnumerator CaveShots(string outDir)
        {
            Directory.CreateDirectory(outDir);
            host.InitAll(null);
            GameWorld w = host.World;
            PlayerAgent p = w.Player;
            yield return WaitReal(1.5f);
            CaveShape cave;
            if (!FindReviewCave(w.Generator, 2500, 300f, 2, out cave))
            {
                Debug.LogError("[DeepMine] CaveShots: no cave found");
                Application.Quit();
                yield break;
            }
            double cx = cave.Cx0 / 100.0;
            double cy = cave.Cy0 / 100.0;
            double top = cave.MaxY / 100.0;
            Debug.Log("[DeepMine] CaveShots: cave " + cave.Key + " at x " + cx.ToString("0.0") + " y " + cy.ToString("0.0") + " box " + cave.MinX + ".." + cave.MaxX + " x " + cave.MinY + ".." + cave.MaxY);
            host.CameraCtl.ZoomIndex = 4;
            host.CameraCtl.LookAt(cx, cy);
            yield return WaitReal(1.5f);
            CaveShot(outDir, "1_cave_closed.png");
            yield return WaitReal(0.3f);
            DebugWorldTools.Carve(w, cx - 0.6, top + 0.5, cx + 0.6, 0.0);
            DebugWorldTools.Carve(w, cx - 1.6, top + 0.5, cx + 1.6, top + 2.2);
            host.CameraCtl.LookAt(cx, top);
            yield return WaitReal(1.5f);
            CaveShot(outDir, "2_shaft_above_closed_cave.png");
            yield return WaitReal(0.3f);
            DebugWorldTools.Carve(w, cx - 0.6, cy, cx + 0.6, top + 0.6);
            Debug.Log("[DeepMine] CaveShots: opened " + w.Terrain.IsCaveOpened(cave.Key));
            PlaceAgent(w, p, cx + 1.5, cy);
            for (int i = 0; i < 3; i++)
            {
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, cx - 1.0 + i * 0.8, cy);
                PlaceAgent(w, a, cx - 1.5 - i * 0.9, cy);
            }
            host.CameraCtl.ZoomIndex = 4;
            host.CameraCtl.LookAt(cx, cy);
            yield return WaitReal(2.0f);
            CaveShot(outDir, "3_cave_opened.png");
            yield return WaitReal(0.3f);
            host.CameraCtl.ZoomIndex = 2;
            host.CameraCtl.LookAt(cx, cy);
            yield return WaitReal(1.5f);
            CaveShot(outDir, "4_cave_opened_close.png");
            yield return WaitReal(0.3f);
            host.CameraCtl.ZoomIndex = 7;
            host.CameraCtl.LookAt(cx, cy + 5.0);
            yield return WaitReal(2.0f);
            CaveShot(outDir, "5_cave_far_lod1.png");
            yield return WaitReal(0.3f);
            host.CameraCtl.ZoomIndex = 9;
            host.CameraCtl.LookAt(cx, cy + 8.0);
            yield return WaitReal(2.5f);
            CaveShot(outDir, "6_cave_farthest_lod2.png");
            yield return WaitReal(0.3f);
            // Dug space in the shallow soil next to the camp: the back wall in soil, gravel and sand.
            double rx = p.Motor.X;
            DebugWorldTools.Carve(w, 7.0, -3.2, 13.0, -1.0);
            DebugWorldTools.Carve(w, 9.4, -1.0, 10.6, 0.0);
            host.CameraCtl.ZoomIndex = 3;
            host.CameraCtl.LookAt(10.0, -1.6);
            yield return WaitReal(1.5f);
            CaveShot(outDir, "7_dug_room_soil.png");
            yield return WaitReal(0.3f);
            // A cave 1 km down, opened by a small dug room beside it (rock colours of the deep, ambient light only).
            CaveShape deep;
            if (FindReviewCave(w.Generator, 100000, 250f, 2, out deep))
            {
                double dx = deep.Cx0 / 100.0;
                double dy = deep.Cy0 / 100.0;
                DebugWorldTools.Carve(w, dx - 0.6, dy, dx + 0.6, deep.MaxY / 100.0 + 1.5);
                DebugWorldTools.Carve(w, dx - 2.0, deep.MaxY / 100.0 + 0.4, dx + 2.0, deep.MaxY / 100.0 + 1.5);
                WorkerAgent a = DebugWorldTools.SpawnWorker(w, dx + 1.0, dy);
                PlaceAgent(w, a, dx + 1.0, dy);
                host.CameraCtl.ZoomIndex = 4;
                host.CameraCtl.LookAt(dx, dy + 0.5);
                yield return WaitReal(2.0f);
                CaveShot(outDir, "8_deep_cave_1km.png");
                yield return WaitReal(0.3f);
            }
            Debug.Log("[DeepMine] CaveShots done: opened caves " + w.Terrain.OpenedCaveCount + " back wall layers " + host.TerrainView.BaseRequests + " player at " + rx.ToString("0.0"));
            yield return WaitReal(0.5f);
            Application.Quit();
        }

        private static void CaveShot(string dir, string name)
        {
            ViewSize.Capture(Path.Combine(dir, name));
        }

        /// <summary>Puts an agent on the floor below a point (an agent placed in mid-air would hang until its next move).</summary>
        private static void PlaceAgent(GameWorld w, Agent a, double footX, double footY)
        {
            long cx = DMath.CellOfMeters(footX);
            long cy = DMath.CellOfMeters(footY);
            for (int i = 0; i < 2000 && !w.Terrain.IsSolid(cx, cy - 1); i++)
            {
                cy--;
            }
            footY = cy / 100.0;
            int nx;
            int ny;
            w.Nav.NodeOfFoot(footX, footY, out nx, out ny);
            int rx;
            int ry;
            if (!w.Nav.FindNearestValid(nx, ny, 30, out rx, out ry))
            { return; }
            a.Motor.PlaceAt(w.Nav, rx, ry);
        }

        /// <summary>A cave at least minDepthCells down, x from 40 m outward, whose main chamber is at least minRadius cells wide.</summary>
        private static bool FindReviewCave(WorldGenerator g, long minDepthCells, float minRadius, int minCount, out CaveShape found)
        {
            int ry0 = g.CaveRegionY(-minDepthCells);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int ry = ry0; ry > ry0 - 40; ry--)
                {
                    for (int rx = 2; rx < 14; rx++)
                    {
                        CaveShape c;
                        if (g.CaveAt(rx, ry, out c) && 1f / c.Ix0 >= minRadius && (pass == 1 || c.Count >= minCount))
                        {
                            found = c;
                            return true;
                        }
                    }
                }
            }
            found = new CaveShape();
            return false;
        }
    }
}
