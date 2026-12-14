using System;
using System.Reflection;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// The crew's job search: ray results kept per stand node stay exactly what a new raycast gives while the ground
    /// changes, a reserved tile stays its holder's (W-15), and one search serves the workers waiting for the same search.
    /// </summary>
    [StageRules]
    public class WorkerSearchTests
    {
        private static WorkerAgent WorkerAt(GameWorld w, double x, double y)
        {
            WorkerAgent a = DebugWorldTools.SpawnWorker(w, x, y);
            a.Stamina = a.MaxStamina;
            TestWorlds.PlaceAt(w, a, x, y);
            w.Crew.StageBegin(a);
            return a;
        }

        private static bool TryReserve(GameWorld w, WorkerAgent a, long x, long y)
        {
            MethodInfo m = typeof(CrewManager).GetMethod("TryReserve", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(m);
            return (bool)m.Invoke(w.Crew, new object[] { a, x, y });
        }

        private static ulong Next(ref ulong s)
        {
            s ^= s << 13;
            s ^= s >> 7;
            s ^= s << 17;
            return s;
        }

        /// <summary>Every ray of every cached stand node, compared with a raycast made now from the same origin.</summary>
        private static void AssertRaysExact(GameWorld w, int nx0, int ny0, int nx1, int ny1, int set, string when)
        {
            float[] angles = set == 1 ? JobEvaluator.AnglesFor(WorkOrderMode.Downward) : JobEvaluator.AnglesFor(WorkOrderMode.Auto);
            double origin = w.Defs.Balance.reachOriginHeight;
            double reach = w.Defs.Balance.reachMeters;
            for (int ny = ny0; ny <= ny1; ny++)
            {
                for (int nx = nx0; nx <= nx1; nx++)
                {
                    WorldPoint foot = w.Nav.FootOf(nx, ny);
                    JobRayCache.Rays r = w.JobRays.Get(nx, ny, foot.x, foot.y, angles, set, origin, reach);
                    if (r == null)
                    { continue; }
                    double oy = foot.y + origin;
                    for (int i = 0; i < angles.Length; i++)
                    {
                        double rad = angles[i] * Math.PI / 180.0;
                        long hx;
                        long hy;
                        double dist;
                        bool hit = TerrainQuery.Raycast(w.Terrain, foot.x, oy, foot.x + Math.Cos(rad) * reach, oy + Math.Sin(rad) * reach, reach, out hx, out hy, out dist);
                        string at = when + ": node " + nx + "," + ny + " set " + set + " ray " + i;
                        Assert.AreEqual(hit, r.Hit[i], at);
                        if (hit)
                        {
                            Assert.AreEqual(hx, r.HitX[i], at);
                            Assert.AreEqual(hy, r.HitY[i], at);
                            Assert.AreEqual(dist, r.Dist[i], at);
                        }
                    }
                }
            }
        }

        [Test]
        public void KeptRaysAreWhatANewRaycastGivesWhileGroundGoesAndComes()
        {
            GameWorld w = TestWorlds.New();
            Assert.IsTrue(w.JobRays.Incremental);
            // A room in solid ground under the stage (rays read the ground whatever the stage allows to be dug).
            double floorY = w.StageFloorCellY * 0.01 - 6.0;
            DebugWorldTools.Carve(w, 38.0, floorY, 42.0, floorY + 1.6);
            int nx0;
            int ny0;
            int nx1;
            int ny1;
            w.Nav.NodeOfFoot(38.3, floorY, out nx0, out ny0);
            w.Nav.NodeOfFoot(41.7, floorY + 0.6, out nx1, out ny1);
            long cx0 = DMath.CellOfMeters(36.5);
            long cx1 = DMath.CellOfMeters(43.5);
            long cy0 = DMath.CellOfMeters(floorY - 1.5);
            long cy1 = DMath.CellOfMeters(floorY + 3.0);
            byte rock = 0;
            for (long sx = cx0; sx <= cx1 && rock == 0; sx++)
            {
                rock = w.Terrain.GetMaterial(sx, cy0);
            }
            Assert.AreNotEqual(0, rock);
            AssertRaysExact(w, nx0, ny0, nx1, ny1, 0, "start");
            AssertRaysExact(w, nx0, ny0, nx1, ny1, 1, "start");
            long entries = w.JobRays.Count;
            Assert.Greater(entries, 0);
            ulong seed = 0x9E3779B97F4A7C15UL;
            for (int round = 0; round < 40; round++)
            {
                for (int k = 0; k < 60; k++)
                {
                    long x = cx0 + (long)(Next(ref seed) % (ulong)(cx1 - cx0 + 1));
                    long y = cy0 + (long)(Next(ref seed) % (ulong)(cy1 - cy0 + 1));
                    // Small blobs, so rays lose and gain whole faces and not only single cells.
                    int size = 1 + (int)(Next(ref seed) % 4UL);
                    bool add = (Next(ref seed) & 3UL) == 0UL;
                    for (int dy = 0; dy < size; dy++)
                    {
                        for (int dx = 0; dx < size; dx++)
                        {
                            if (add)
                            {
                                if (!w.Terrain.IsSolid(x + dx, y + dy))
                                {
                                    w.Terrain.SetCell(x + dx, y + dy, rock);
                                }
                            }
                            else if (w.Terrain.IsSolid(x + dx, y + dy))
                            {
                                w.Terrain.RemoveCell(x + dx, y + dy);
                            }
                        }
                    }
                }
                AssertRaysExact(w, nx0, ny0, nx1, ny1, round & 1, "round " + round);
            }
            AssertRaysExact(w, nx0, ny0, nx1, ny1, 0, "end");
            AssertRaysExact(w, nx0, ny0, nx1, ny1, 1, "end");
            Assert.Greater(w.JobRays.RaysResumed, 0, "rays walked on from hit cells that had gone");
            Assert.Greater(w.JobRays.RaysMarked, 0, "added ground marked rays");
            Assert.GreaterOrEqual(w.JobRays.Count, entries, "no entry was dropped by the edits");
        }

        [Test]
        public void AReservedTileStaysItsHoldersAndIsGivenBackOnlyByItsHolder()
        {
            GameWorld w = TestWorlds.New();
            double y = w.Player.Motor.Y;
            WorkerAgent a = WorkerAt(w, w.Player.Motor.X + 2.0, y);
            WorkerAgent b = WorkerAt(w, w.Player.Motor.X + 3.0, y);
            Assert.IsTrue(w.Crew.StrictReserve);
            Assert.IsTrue(TryReserve(w, a, 1000, -500));
            Assert.AreEqual(a.Id, w.Crew.TileOwner(1000, -500));
            Assert.IsTrue(TryReserve(w, b, 2000, -500));
            long bTile = b.ReservedTile;
            Assert.IsFalse(TryReserve(w, b, 1001, -501), "the tile is a's: b is refused");
            Assert.AreEqual(a.Id, w.Crew.TileOwner(1000, -500), "and a still holds it");
            Assert.AreEqual(bTile, b.ReservedTile, "b keeps the tile it had");
            Assert.AreEqual(b.Id, w.Crew.TileOwner(2000, -500));
            Assert.IsTrue(TryReserve(w, a, 1002, -502), "its own tile again");
            Assert.AreEqual(1, CountOwned(w, a));
            w.Crew.ReleaseTile(b);
            Assert.AreEqual(a.Id, w.Crew.TileOwner(1000, -500), "b giving its tile back leaves a's alone");
            Assert.AreEqual(0, w.Crew.TileOwner(2000, -500));
            Assert.IsTrue(TryReserve(w, a, 3000, -500), "taking another tile gives the old one back");
            Assert.AreEqual(0, w.Crew.TileOwner(1000, -500));
            Assert.IsTrue(TryReserve(w, b, 1000, -500), "which another worker may now take");
            string why;
            Assert.IsTrue(w.Crew.ReservationsConsistent(out why), why);
            w.Crew.SetState(a, WorkerState.Mining);
            Assert.AreEqual(a.Id, w.Crew.TileOwner(3000, -500));
            w.Crew.SetState(a, WorkerState.Idle);
            Assert.AreEqual(0, w.Crew.TileOwner(3000, -500), "a worker that stops working gives its tile back");
            Assert.IsTrue(w.Crew.ReservationsConsistent(out why), why);
        }

        private static int CountOwned(GameWorld w, WorkerAgent a)
        {
            return a.ReservedTile == long.MinValue ? 0 : 1;
        }

        [Test]
        public void OneSearchServesTheWorkersWaitingForTheSameSearch()
        {
            GameWorld w = TestWorlds.New();
            w.Player.Stamina = 0f;
            double x = w.Player.Motor.X + 6.0;
            double y = w.Player.Motor.Y;
            const int n = 16;
            WorkerAgent[] crew = new WorkerAgent[n];
            for (int i = 0; i < n; i++)
            {
                crew[i] = WorkerAt(w, x, y);
            }
            JobSearchStats.Reset();
            long before = w.Paths.TotalQueries;
            string why;
            bool all = TestWorlds.RunUntil(w, delegate
            {
                int placed = 0;
                for (int i = 0; i < n; i++)
                {
                    if (crew[i].State == WorkerState.MovingToJob || crew[i].State == WorkerState.Mining)
                    {
                        placed++;
                    }
                }
                return placed == n;
            }, 20f);
            Assert.IsTrue(all, "every worker has a place");
            Assert.Greater(JobSearchStats.SharedHandouts, 0, "workers were served by another worker's search");
            Assert.IsTrue(w.Crew.ReservationsConsistent(out why), why);
            for (int i = 0; i < n; i++)
            {
                Assert.AreNotEqual(long.MinValue, crew[i].ReservedTile, "a worker on its way holds its tile");
                for (int k = 0; k < i; k++)
                {
                    Assert.AreNotEqual(crew[k].ReservedTile, crew[i].ReservedTile, "no two workers were given the same tile");
                }
                Assert.IsTrue(w.Nav.IsValidNode(crew[i].WorkNx, crew[i].WorkNy));
            }
        }

        [Test]
        public void SharedAndSeparateSearchesGiveTheFirstWorkerTheSamePlace()
        {
            int nxShared;
            int nyShared;
            int nxAlone;
            int nyAlone;
            FirstPlace(true, out nxShared, out nyShared);
            FirstPlace(false, out nxAlone, out nyAlone);
            Assert.AreEqual(nxAlone, nxShared);
            Assert.AreEqual(nyAlone, nyShared);
        }

        private static void FirstPlace(bool shared, out int nx, out int ny)
        {
            GameWorld w = TestWorlds.New();
            w.Player.Stamina = 0f;
            w.Crew.SharedSearch = shared;
            WorkerAgent a = WorkerAt(w, w.Player.Motor.X + 6.0, w.Player.Motor.Y);
            Assert.IsTrue(TestWorlds.RunUntil(w, delegate { return a.State == WorkerState.MovingToJob || a.State == WorkerState.Mining; }, 10f));
            nx = a.WorkNx;
            ny = a.WorkNy;
        }

        [Test]
        public void ACrewAtWorkNeverHoldsATileTwiceAndTheTableMatchesTheWorkers()
        {
            GameWorld w = TestWorlds.New();
            w.Player.Stamina = 0f;
            double x = w.Player.Motor.X + 6.0;
            double y = w.Player.Motor.Y;
            for (int i = 0; i < 40; i++)
            {
                WorkerAt(w, x, y);
            }
            JobSearchStats.Reset();
            string why;
            for (int s = 0; s < 45; s++)
            {
                TestWorlds.Run(w, 1f);
                Assert.IsTrue(w.Crew.ReservationsConsistent(out why), "after " + (s + 1) + " s: " + why);
            }
            long mined = 0;
            for (int i = 0; i < w.Crew.Workers.Count; i++)
            {
                mined += w.Crew.Workers[i].LifetimeStrikes;
            }
            Assert.Greater(mined, 0, "the crew dug");
        }
    }
}
