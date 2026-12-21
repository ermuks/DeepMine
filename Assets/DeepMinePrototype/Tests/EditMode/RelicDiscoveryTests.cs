using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class RelicDiscoveryTests
    {
        private static int Hit(GameWorld w, long x, long y, bool pick = true)
        {
            var one = MiningShape.Make(MiningShapeType.Square, 1, 1, x, y, 1f, 0f);
            var result = new StrikeResult(w.Defs.Materials.Count);
            return w.Mining.Strike(one, w.Player.Gate, w.Player.Backpack, result,
                committed: true, directPickaxe: pick).Removed;
        }

        private static GameWorld Load(GameWorld w, SaveData data)
        {
            var snapshot = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            var loaded = new GameWorld(w.Defs, (ulong)snapshot.seed);
            loaded.Terrain.UseBackgroundThreads = false;
            SaveSystem.Apply(loaded, snapshot);
            return loaded;
        }

        private static GameWorld AtFirstMark(int cm)
        {
            var w = TestWorlds.New();
            var save = SaveSystem.Capture(w,null);
            save.relics[0].FindAtCm = cm;
            var loaded = Load(w,save);
            if (loaded.StagePhase == StagePhase.Hub) loaded.StartStage();
            return loaded;
        }

        [TestCase(611)]
        [TestCase(1318)]
        [TestCase(2165)]
        [TestCase(34265)]
        [TestCase(974316)]
        public void SeededDepthsCoverAllTwentyWindowsWithoutCoordinates(int seed)
        {
            var w = TestWorlds.New((ulong)seed);
            var again = TestWorlds.New((ulong)seed);
            Assert.AreEqual(20,w.Relics.Length);
            var occupied = new bool[20];
            foreach (var r in w.Relics)
            {
                Assert.AreEqual(r.FindAtCm,again.Relics[r.Id].FindAtCm);
                Assert.IsFalse(r.Owned || r.Revealed);
                Assert.IsFalse(w.CollectRelic(r.Id));
                Assert.Zero(r.BuriedX);
                Assert.Zero(r.BuriedY);
                Assert.That(r.FindAtCm,Is.InRange(500,99500));
                Assert.That(r.FindAtCm % 5000,Is.InRange(500,4500));
                int slot = r.FindAtCm / 5000;
                Assert.IsFalse(occupied[slot]);
                occupied[slot] = true;
            }
            CollectionAssert.DoesNotContain(occupied,false);
        }

        [Test]
        public void OrderAndOffsetVaryIndependentlyOfTerrainAndGrade()
        {
            var w = TestWorlds.New();
            var shallow = new int[5];
            var deep = new int[5];
            bool heartFirst = false, seedFirst = false;
            var offsets = new System.Collections.Generic.HashSet<int>();
            for (ulong roll = 100; roll < 124; ++roll)
            {
                var other = new GameWorld(w.Defs,w.Seed);
                other.Terrain.UseBackgroundThreads = false;
                other.NewGame(roll);
                Assert.AreEqual(w.Generator.MaterialAt(600,-136),other.Generator.MaterialAt(600,-136));
                foreach (var r in other.Relics)
                {
                    if (r.FindAtCm < 20000) shallow[RelicCatalog.Grade(r.Id)]++;
                    if (r.FindAtCm > 80000) deep[RelicCatalog.Grade(r.Id)]++;
                    if (r.FindAtCm < 5000) offsets.Add(r.FindAtCm);
                }
                if (other.Relics[RelicCatalog.Heart].FindAtCm < other.Relics[RelicCatalog.Seed].FindAtCm)
                    heartFirst = true;
                else seedFirst = true;
            }
            Assert.IsTrue(heartFirst && seedFirst);
            Assert.Greater(offsets.Count,20);
            for (int i = 0; i < 5; ++i) { Assert.Positive(shallow[i]); Assert.Positive(deep[i]); }
        }

        [TestCase(540,true)]
        [TestCase(-5800,false)]
        [TestCase(7600,true)]
        public void OnlyActualRemovalsAdvanceRegardlessOfPositionOrTool(long x, bool playerPick)
        {
            var w = AtFirstMark(160);
            var r = w.Relics[0];
            Assert.IsFalse(w.CollectRelic(-1));
            Assert.IsFalse(w.CollectRelic(20));
            Assert.AreEqual(1,Hit(w,x,-159,playerPick));
            Assert.AreEqual(1,Hit(w,x+120,-159,playerPick));
            Assert.AreEqual(0,Hit(w,x,-301,playerPick));
            w.Terrain.RemoveCell(x+1,-161);
            Assert.AreEqual(0,Hit(w,x+1,-161,playerPick));
            Assert.IsFalse(r.Revealed);
            Assert.AreEqual(1,Hit(w,x,-160,playerPick));
            Assert.IsTrue(r.Revealed);
            w.Tick(1f / 60f);
            Assert.IsTrue(r.Owned);
            Assert.IsFalse(w.CollectRelic(0));
            Assert.AreEqual(1,Hit(w,x+20,-200,playerPick));
            Assert.AreEqual(-160,r.Y);
            Assert.AreEqual(1,w.RelicCount);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WorkerAndPlayerSwingHaveTheSameThreshold(bool worker)
        {
            var w = AtFirstMark(1);
            Agent a = w.Player;
            if (worker)
            {
                var hired = DebugWorldTools.SpawnWorker(w,5.4,0);
                w.Crew.StageBegin(hired);
                a = hired;
            }
            TestWorlds.PlaceAt(w,a,5.4,0);
            a.BeginSwing(w,540,-1);
            a.UpdateSwing(w,a.SwingDuration);
            Assert.Greater(a.LifetimeCellsMined,0);
            Assert.IsTrue(w.Relics[0].Revealed);
            w.Tick(1f / 60f);
            Assert.IsTrue(w.HasRelic(0));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChunkShortcutDoesNotCreditAnEmptyBottomRow(bool pick)
        {
            var w = AtFirstMark(256);
            for (long x=512; x<768; ++x) w.Terrain.RemoveCell(x,-256);
            var square = MiningShape.Make(MiningShapeType.Square,256,1,640,-128,1f,0f);
            var job = w.Mining.BeginJob(square,w.Player.Gate,w.Player.Backpack,
                new StrikeResult(w.Defs.Materials.Count),committed:true,directPickaxe:pick);
            Assert.IsTrue(w.Mining.StepJob(job,512));
            Assert.AreEqual(256*255,job.Result.Removed);
            Assert.AreEqual(-255,job.Result.MinCellY);
            Assert.IsFalse(w.Relics[0].Revealed);
            Assert.AreEqual(1,Hit(w,900,-256,pick));
            Assert.IsTrue(w.Relics[0].Revealed);
        }

        [Test]
        public void SlicedJobOnlyCountsActualGroundWithinItsBudget()
        {
            var w = AtFirstMark(208);
            // The square starts on its deepest row, which must really contain rock.
            var square = MiningShape.Make(MiningShapeType.Square,160,1,640,-128,1f,0f);
            var job = w.Mining.BeginJob(square,w.Player.Gate,w.Player.Backpack,
                new StrikeResult(w.Defs.Materials.Count),committed:true);
            Assert.IsFalse(w.Relics[0].Revealed);
            Assert.IsFalse(w.Mining.StepJob(job,160));
            Assert.AreEqual(-208,job.Result.MinCellY);
            Assert.IsTrue(w.Relics[0].Revealed);
            Assert.IsTrue(w.Mining.StepJob(job,int.MaxValue));
            Assert.AreEqual(-208,w.Relics[0].Y);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LooseRockOnlyCountsWhenMined(bool miner)
        {
            var w = AtFirstMark(160);
            long x = 650, y = -160;
            w.Terrain.RemoveCell(x-1,y);
            w.Terrain.RemoveCell(x+1,y);
            int removed = w.Mining.Sweep(x,y,x,y,w.Player.Gate,miner ? w.Player.Backpack : null,committed:true);
            Assert.AreEqual(1,removed);
            Assert.IsFalse(w.Terrain.IsSolid(x,y));
            Assert.AreEqual(miner,w.Relics[0].Revealed);
        }

        [Test]
        public void SnapshotBetweenCutAndClaimRestoresTheFindExactlyOnce()
        {
            var w = AtFirstMark(137);
            Assert.AreEqual(1,Hit(w,540,-137));
            var save = SaveSystem.Capture(w,null);
            w.Tick(1f / 60f);
            Assert.IsFalse(save.relics[0].Owned);
            Assert.IsTrue(w.HasRelic(0));
            Array.Reverse(save.relics);
            var restored = Load(w,save);
            Assert.IsTrue(restored.HasRelic(0));
            Assert.IsFalse(restored.CollectRelic(0));
            Assert.AreEqual(1,restored.RelicCount);
            Assert.AreEqual(w.RelicSeed,restored.RelicSeed);
            foreach (var r in w.Relics)
            {
                var copy = restored.Relics[r.Id];
                Assert.AreEqual(r.FindAtCm,copy.FindAtCm);
                Assert.AreEqual(r.Y,copy.Y);
                Assert.AreEqual(r.Owned,copy.Owned);
            }
        }

        [Test]
        public void CrossingADeeperCaveDoesNotMoveTheNextFindWhenReloading()
        {
            var w = AtFirstMark(137);
            Assert.AreEqual(1,Hit(w,540,-136));
            var save = SaveSystem.Capture(w,null);
            Assert.AreEqual(136,save.relicMinedCm);
            save.stageDeepY = -200;
            var loaded = Load(w,save);
            Assert.AreEqual(137,loaded.Relics[0].FindAtCm);
            Assert.IsFalse(loaded.Relics[0].Revealed);
            if (loaded.StagePhase == StagePhase.Hub) loaded.StartStage();
            Assert.AreEqual(1,Hit(loaded,540,-137));
            Assert.IsTrue(loaded.Relics[0].Revealed);
        }

        [TestCase(60000)]
        [TestCase(99900)]
        [TestCase(100000)]
        public void OldPositionsMigrateOnlyRemainingFindsWithoutAnAwardBurst(int depth)
        {
            var w = TestWorlds.New();
            var save = SaveSystem.Capture(w,null);
            save.stageNumber = 14;
            save.stageDeepY = -depth;
            save.stageCleared = save.oilPipeInstalled = depth == 100000;
            save.relicSeed = 0;
            foreach (var r in save.relics)
            {
                r.FindAtCm = 0;
                r.BuriedY = -234;
                r.BuriedX = 548;
            }
            save.relics[8].Revealed = save.relics[8].Owned = true;
            save.relics[13].Revealed = true;
            var loaded = Load(w,save);
            Assert.IsTrue(loaded.HasRelic(8));
            Assert.IsTrue(loaded.HasRelic(13));
            Assert.AreEqual(2,loaded.RelicCount);
            var next = Load(loaded,SaveSystem.Capture(loaded,null));
            Assert.AreEqual(2,next.RelicCount);
            foreach (var r in next.Relics)
            {
                if (r.Owned) continue;
                Assert.Greater(r.FindAtCm,depth);
                Assert.AreEqual(loaded.Relics[r.Id].FindAtCm,r.FindAtCm);
                if (depth == 60000) Assert.Less(r.FindAtCm,100000);
            }
            if (depth == 60000) return;
            if (depth == 99900)
            {
                // Crossing a cave can reach the oil line without any rock at the boundary.
                var cave = SaveSystem.Capture(next,null);
                cave.stageCleared = cave.oilPipeInstalled = true;
                cave.stageDeepY = -100000;
                next = Load(next,cave);
                Assert.AreEqual(99900,SaveSystem.Capture(next,null).relicMinedCm);
                Assert.AreEqual(2,next.RelicCount);
            }
            Assert.IsTrue(next.OilPipeInstalled);
            if (next.StagePhase == StagePhase.Hub) next.StartStage();
            Assert.AreEqual(1,Hit(next,640,-115));
            Assert.AreEqual(2,next.RelicCount);
            var square = MiningShape.Make(MiningShapeType.Square,240,1,1220,-128,1f,0f);
            var taken = next.Mining.Strike(square,next.Player.Gate,next.Player.Backpack,
                new StrikeResult(next.Defs.Materials.Count),committed:true).Removed;
            Assert.GreaterOrEqual(taken,45000);
            next.Tick(1f/60f);
            Assert.Greater(next.RelicCount,2);
            Assert.LessOrEqual(next.RelicCount,4);
            var latest = SaveSystem.Capture(next,null);
            Assert.GreaterOrEqual(latest.relicExtraCells,taken);
            var again = Load(next,latest);
            Assert.AreEqual(next.RelicCount,again.RelicCount);
            Assert.IsTrue(again.OilPipeInstalled);
        }
    }
}
