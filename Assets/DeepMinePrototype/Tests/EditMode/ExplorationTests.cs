using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class ExplorationTests
    {
        private static StrikeResult Dig(GameWorld w, Agent a, MiningShape shape)
        {
            w.PlanExploreStrike(a, shape);
            var hit = w.Mining.Strike(shape, a.Gate, a.Backpack,
                new StrikeResult(w.Defs.Materials.Count), committed: true, directPickaxe: a.IsPlayer);
            w.OnStrikeCompleted(a, shape, hit);
            return hit;
        }

        private static void Give(GameWorld w, int id)
        {
            w.Relics[id].Revealed = true;
            Assert.IsTrue(w.CollectRelic(id));
        }

        [Test]
        public void StarterSignalIsReachableAndPaysOnlyForRemovedRock()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var p = w.Player;
            w.Mining.SweepThinCells = 0;
            Assert.IsTrue(w.TryExploreTarget(out long x, out long y));
            var shape = MiningTargeting.BuildShape(w, p, w.Defs.GetTool(p.ToolId), x, y);
            Assert.AreEqual(FindKind.Seam, w.ExploreAimFind(shape).Kind);
            p.Backpack.CapacityGrams = 1;
            var balance = w.Wallet.BalanceCents;
            var hit = Dig(w, p, shape);
            Assert.Greater(w.Exploration.BonusCells, 0);
            Assert.AreEqual(1, w.Exploration.Finds);
            Assert.AreEqual(1, w.Exploration.Chains);
            Assert.AreEqual(hit.Removed, w.Mining.TotalCellsMined);
            Assert.Greater(hit.MassAdded, p.Backpack.CapacityGrams);
            Assert.AreEqual(hit.MinCellY, w.StageDeepCellY);
            Assert.IsTrue(p.Backpack.IsEmpty);
            Assert.IsTrue(p.CanStartMining);
            Assert.IsTrue(hit.InstantPaid);
            Assert.Greater(hit.InstantCents, System.Numerics.BigInteger.Zero);
            Assert.AreEqual(balance + hit.InstantCents, w.Wallet.BalanceCents);
            Assert.IsFalse(w.Terrain.IsSolid(w.LastFind.X, w.LastFind.Y));
            w.TickExploration(1);
            foreach (var marker in w.LocalFinds)
                Assert.IsTrue(marker.X != w.LastFind.X || marker.Y != w.LastFind.Y, "Spent signal returned");
            var copy = w.CaptureExploration();
            w.RestoreExploration(null);
            Assert.AreEqual(0, w.Exploration.Finds);
            Assert.AreEqual(1, copy.Finds, "A snapshot cannot share live state");
        }

        [Test]
        public void CrewCannotTriggerAPlayerChain()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            var worker = DebugWorldTools.SpawnWorker(w, 5.4, 0);
            w.Crew.StageBegin(worker);
            var face = MiningShape.Make(MiningShapeType.Blob, 16, 2, 556, -17, 0, -1);
            w.TickExploration(1);
            Assert.AreEqual(FindKind.Seam, w.ExploreAimFind(face).Kind);
            Assert.Greater(Dig(w, worker, face).Removed, 0);
            Assert.AreEqual(0, w.Exploration.BonusCells);
            Assert.AreEqual(0, w.Exploration.Finds);
            Assert.AreEqual(0, Dig(w, w.Player, face).Removed);
            Assert.AreEqual(0, w.Exploration.Finds);
        }

        [Test]
        public void AwlOpensThickerPartitionsAndCompassExtendsDetection()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            int range = w.FindRange;
            Give(w, RelicCatalog.Compass);
            Assert.AreEqual(range * 5 / 4, w.FindRange);
            DebugWorldTools.Carve(w, 11, -1.8, 13, -1.36);
            var shape = MiningShape.Make(MiningShapeType.Blob, 14, 2, 1200, -100, 0, -1);
            w.Terrain.BeginBatch();
            try { w.Terrain.ReplaceCell(1200, -100, w.Defs.Materials.IdOf("Soil")); }
            finally { w.Terrain.EndBatch(); }
            Assert.AreEqual(FindKind.None, w.ExploreAimFind(shape).Kind);
            Give(w, RelicCatalog.Awl);
            Assert.AreEqual(FindKind.Partition, w.ExploreAimFind(shape).Kind);
            Dig(w, w.Player, shape);
            Assert.AreEqual(1, w.Exploration.Collapses);
            for (long y = -100; y >= -136; --y) Assert.IsFalse(w.Terrain.IsSolid(1200, y));
        }

        [Test]
        public void FollowingOreGivesAnExtraCutWithHammerAndStopsAtStageFloor()
        {
            int[] removed = new int[2];
            for (int i = 0; i < 2; ++i)
            {
                var w = TestWorlds.NewWithoutCaves(611);
                if (i == 1) Give(w, RelicCatalog.Hammer);
                long floor = w.StageFloorCellY;
                byte copper = w.Defs.Materials.IdOf("CopperOre");
                Assert.IsFalse(w.Defs.Materials.Get(copper).IsRock);
                w.Terrain.BeginBatch();
                try
                {
                    for (long y = floor - 1; y <= floor + 88; ++y) w.Terrain.ReplaceCell(1200, y, copper);
                }
                finally { w.Terrain.EndBatch(); }
                Assert.AreEqual(copper, w.Terrain.GetMaterial(1200, floor + 64));
                Assert.AreEqual(copper, w.Terrain.GetMaterial(1200, floor + 49));
                var shape = MiningShape.Make(MiningShapeType.Blob, 18, 2, 1200, floor + 64, 0, -1);
                Assert.AreEqual(FindKind.Vein, w.ExploreAimFind(shape).Kind);
                var before = w.Wallet.BalanceCents;
                var hit = Dig(w, w.Player, shape);
                Assert.IsTrue(hit.InstantPaid && w.Player.Backpack.IsEmpty);
                Assert.Greater(w.Wallet.BalanceCents, before);
                Assert.AreEqual(hit.InstantCents, w.Wallet.BalanceCents - before);
                removed[i] = hit.Removed;
                Assert.AreEqual(1, w.Exploration.Chains);
                Assert.GreaterOrEqual(hit.MinCellY, floor);
                Assert.AreEqual(copper, w.Terrain.GetMaterial(1200, floor - 1));
                if (i == 1) Assert.IsTrue(w.StageCleared, "The bonus cut itself reaches the last row");
            }
            Assert.Greater(removed[1], removed[0]);
        }

        [Test]
        public void SurveyBeforeTheLastBandImprovesBothFinalesAndSurvivesSave()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(11, false, 800, -60000, 0);
            w.StartStage();
            int steady = w.FirstOilLitres(0), burst = w.FirstOilLitres(1);
            Assert.IsFalse(w.SelectWell(1));
            DigFind sample = default;
            for (int depth = 604; depth < 699 && sample.Kind == FindKind.None; depth += 5)
            {
                w.Nav.NodeOfFoot(8, -depth, out int nx, out int ny);
                w.Player.Motor.Teleport(w.Nav, nx, ny);
                w.TickExploration(1);
                foreach (var f in w.LocalFinds)
                    if (f.Kind == FindKind.Oil) { sample = f; break; }
            }
            Assert.AreEqual(FindKind.Oil, sample.Kind);
            var shape = MiningShape.Make(MiningShapeType.Blob, 16, 2, sample.X, sample.Y, 0, -1);
            Dig(w, w.Player, shape);
            Assert.AreEqual(1, w.Exploration.OilSamples);
            Assert.Greater(w.FirstOilLitres(0), steady);
            Assert.Greater(w.FirstOilLitres(1), burst);
            w.RestoreStage(14, true, 800, -100000, 0);
            Assert.IsFalse(w.SelectWell(2));
            Assert.IsTrue(w.SelectWell(1));
            Assert.IsTrue(w.InstallOilPipe());
            Assert.IsFalse(w.SelectWell(0));
            var reloaded = TestWorlds.NewWithoutCaves(611);
            var json = JsonUtility.ToJson(SaveSystem.Capture(w, null));
            SaveSystem.Apply(reloaded, JsonUtility.FromJson<SaveData>(json));
            Assert.AreEqual(1, reloaded.Exploration.OilSamples);
            Assert.AreEqual(1, reloaded.Exploration.Well);
            Assert.IsTrue(reloaded.OilPipeInstalled);
        }
    }
}
