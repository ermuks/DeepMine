using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// Workers digging on their own take the face back evenly instead of cutting 1 cm scratches along fixed ray lines.
    /// With a fixed fan of 12 rays the same ray won again once its first cell was gone (the depth bias outweighs the distance
    /// penalty), so a level-1 pick drilled a straight line to the end of its reach (JobEvaluator.SweepOffsetDegrees).
    /// </summary>
    public class WorkingFaceTests
    {
        [Test]
        public void TheSweepOffsetIsAPureFunctionOfCellStrikesAndId()
        {
            // Hand-computed (SplitMix64 Hash3, top 53 bits scaled to [-20, 20) degrees).
            Assert.AreEqual(0.6234555496516592, JobEvaluator.SweepOffsetDegrees(0, 0, 0, 1), 1e-9);
            Assert.AreEqual(14.348765669199564, JobEvaluator.SweepOffsetDegrees(-800, -11, 5, 3), 1e-9);
            Assert.AreEqual(7.177272873389775, JobEvaluator.SweepOffsetDegrees(123, -456, 7, 42), 1e-9);
            Assert.AreEqual(JobEvaluator.SweepOffsetDegrees(-800, -11, 5, 3), JobEvaluator.SweepOffsetDegrees(-800, -11, 5, 3), "same inputs, same turn");
            int[] bins = new int[8];
            for (int k = 0; k < 400; k++)
            {
                double o = JobEvaluator.SweepOffsetDegrees(-800, -11, k, 3);
                Assert.GreaterOrEqual(o, -JobEvaluator.SweepHalfDegrees);
                Assert.Less(o, JobEvaluator.SweepHalfDegrees);
                bins[(int)Math.Floor((o + JobEvaluator.SweepHalfDegrees) / 5.0)]++;
            }
            for (int b = 0; b < bins.Length; b++)
            {
                // 50 expected per 5-degree bin; hand-computed counts are 40..59.
                Assert.GreaterOrEqual(bins[b], 25, "consecutive strikes turn the fan over the whole gap between rays (bin " + b + ")");
            }
        }

        [Test]
        public void ANotchAlongARayIsNotExtendedEveryStrike()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(12345);
            // A flat floor 10 cm below the surface, away from the camp foundation.
            DebugWorldTools.Carve(w, -9.0, -0.10, -7.0, 0.0);
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, -8.0, -0.10);
            Assert.AreEqual(-0.10, a.Motor.Y, 0.005, "the worker stands on the carved floor");
            double ox = a.Motor.X;
            double oy = a.Motor.Y + w.Defs.Balance.reachOriginHeight;
            double reach = w.Defs.Balance.reachMeters;
            double rad = -70.0 * Math.PI / 180.0;
            double tx = ox + Math.Cos(rad) * reach;
            double ty = oy + Math.Sin(rad) * reach;
            long hx;
            long hy;
            double dist;
            // What the fixed fan did: ten strikes down the -70 degree ray leave a 1-cell notch along it.
            for (int k = 0; k < 10; k++)
            {
                Assert.IsTrue(TerrainQuery.Raycast(w.Terrain, ox, oy, tx, ty, reach, out hx, out hy, out dist));
                w.Terrain.RemoveCell(hx, hy);
            }
            long nbx;
            long nby;
            Assert.IsTrue(TerrainQuery.Raycast(w.Terrain, ox, oy, tx, ty, reach, out nbx, out nby, out dist), "the notch ends within reach");
            long fx;
            long fy;
            double fs;
            Assert.IsTrue(JobEvaluator.BestTargetFrom(w, a, a.Motor.X, a.Motor.Y, out fx, out fy, out fs));
            Assert.AreEqual(nbx, fx, "fixed fan: the notch bottom is deeper, so it wins again (the old scratch)");
            Assert.AreEqual(nby, fy);
            int notch = 0;
            HashSet<long> distinct = new HashSet<long>();
            for (int k = 0; k < 64; k++)
            {
                a.LifetimeStrikes = k;
                long bx;
                long by;
                double s;
                Assert.IsTrue(JobEvaluator.BestTargetSwept(w, a, out bx, out by, out s), "decision " + k + " finds ground");
                if (bx == nbx && by == nby)
                {
                    notch++;
                }
                distinct.Add(DMath.PackXY((int)bx, (int)by));
            }
            // Only a ray turned to within about a degree of -70 enters the 1 cm notch: about 1 decision in 10.
            Assert.LessOrEqual(notch, 16, "the swept fan extends the notch in at most a quarter of its decisions");
            Assert.GreaterOrEqual(distinct.Count, 8, "and spreads its strikes over the face");
        }

        [Test]
        public void OneWorkerOnItsOwnDigsAWorkedFaceNotLines()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(12345);
            const long x0 = -2000;
            const long x1 = -1;
            const long y0 = -400;
            const long y1 = -1;
            // Load the box first: an unloaded chunk reads as solid and must not count as dug later.
            for (long cy = y0 >> WorldConstants.ChunkShift; cy <= y1 >> WorldConstants.ChunkShift; cy++)
            {
                for (long cx = x0 >> WorldConstants.ChunkShift; cx <= x1 >> WorldConstants.ChunkShift; cx++)
                {
                    w.Terrain.EnsureLoaded(new ChunkCoord((int)cx, (int)cy));
                }
            }
            int width = (int)(x1 - x0 + 1);
            bool[] before = new bool[width * (int)(y1 - y0 + 1)];
            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    before[(int)(y - y0) * width + (int)(x - x0)] = w.Terrain.IsSolid(x, y);
                }
            }
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, -8.0, 0.0);
            TestWorlds.Run(w, 300f, 1f / 30f);
            int dug = 0;
            int thin = 0;
            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    if (!before[(int)(y - y0) * width + (int)(x - x0)] || w.Terrain.IsSolid(x, y))
                    { continue; }
                    dug++;
                    // A cell of a 1-cell-wide line has solid ground on both sides across it.
                    bool acrossX = w.Terrain.IsSolid(x - 1, y) && w.Terrain.IsSolid(x + 1, y);
                    bool acrossY = w.Terrain.IsSolid(x, y - 1) && w.Terrain.IsSolid(x, y + 1);
                    if (acrossX || acrossY)
                    {
                        thin++;
                    }
                }
            }
            Assert.Greater(a.LifetimeCellsMined, 0, "the worker dug");
            Assert.GreaterOrEqual(dug, 100, "enough ground was dug to judge its shape");
            double share = thin / (double)dug;
            // A 2D sketch of the re-target loop on flat ground: fixed fan 0.68 (three straight scratches), swept fan 0.05.
            Assert.LessOrEqual(share, 0.35, "share of dug cells that are part of a 1-cell-wide line: " + share.ToString("0.00") + " of " + dug);
        }
    }
}
