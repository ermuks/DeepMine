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

        private static RelicState Bury(GameWorld w, int id, long x = 650, long y = -160)
        {
            var r = w.Relics[id];
            r.X = r.BuriedX = x;
            r.Y = r.BuriedY = y;
            return r;
        }

        [Test]
        public void AllTwentySitesAreSeededAndDiggableAnywhereInTheMine()
        {
            GameWorld w = TestWorlds.New();
            GameWorld same = TestWorlds.New(w.Seed);
            GameWorld other = TestWorlds.New(w.Seed + 1);
            Assert.AreEqual(20, w.Relics.Length);
            Assert.AreEqual(0, w.RelicCount);
            int different = 0;
            for (int i = 0; i < w.Relics.Length; ++i)
            {
                RelicState r = w.Relics[i];
                Assert.AreEqual(i, r.Id);
                Assert.AreEqual(r.BuriedX, r.X);
                Assert.AreEqual(r.BuriedY, r.Y);
                Assert.AreEqual(same.Relics[i].X, r.X);
                Assert.AreEqual(same.Relics[i].Y, r.Y);
                if (other.Relics[i].X != r.X || other.Relics[i].Y != r.Y) ++different;
                Assert.IsFalse(r.Owned || r.Revealed);
                Assert.IsFalse(w.CollectRelic(i));
                Assert.That(-r.Y, Is.InRange(1L, 100000L));
                Assert.That(r.X, Is.InRange(540L - 2000, 540L + 2000));
                Assert.IsFalse(w.Mining.IsProtected(r.X, r.Y));
                Assert.IsFalse(w.Generator.NextToMelt(r.X, r.Y));
                byte material = w.Generator.MaterialAt(r.X, r.Y);
                Assert.AreNotEqual(WorldConstants.Air, material);
                Assert.Less(w.Defs.Materials.Get(material).Hardness, 99);
                for (int j = 0; j < i; j++)
                {
                    long dx = r.X - w.Relics[j].X, dy = r.Y - w.Relics[j].Y;
                    Assert.Greater(dx * dx + dy * dy, 2000L * 2000, "Overlapping discovery circles");
                }
            }
            Assert.AreEqual(20, different);
        }

        [Test]
        public void ASeparateRollChangesAllGradesWithoutChangingTheTerrainOrAssigningStages()
        {
            var original = TestWorlds.New();
            int[] shallow = new int[5], deep = new int[5];
            bool empty = false, multiple = false, heartBeforeSeed = false;
            for (ulong roll = 100; roll < 116; roll++)
            {
                var w = new GameWorld(original.Defs, original.Seed);
                w.Terrain.UseBackgroundThreads = false;
                w.NewGame(roll);
                var counts = new int[w.FinalStageNumber];
                foreach (var r in w.Relics)
                {
                    Assert.AreNotEqual(original.Relics[r.Id].Y, r.Y);
                    Assert.AreEqual(original.Generator.MaterialAt(r.X, r.Y), w.Generator.MaterialAt(r.X, r.Y));
                    double depth = -r.Y * WorldConstants.CellSize;
                    if (depth < 200) shallow[RelicCatalog.Grade(r.Id)]++;
                    if (depth > 800) deep[RelicCatalog.Grade(r.Id)]++;
                    int i = 0;
                    while (i < counts.Length - 1 && depth > w.StageDepthOf(i + 1)) i++;
                    counts[i]++;
                }
                empty |= Array.Exists(counts, n => n == 0);
                multiple |= Array.Exists(counts, n => n >= 3);
                heartBeforeSeed |= w.Relics[RelicCatalog.Heart].Y > w.Relics[RelicCatalog.Seed].Y;
            }
            Assert.IsTrue(empty && multiple && heartBeforeSeed);
            for (int grade = 0; grade < shallow.Length; grade++)
            {
                Assert.Positive(shallow[grade]);
                Assert.Positive(deep[grade]);
            }
        }

        [Test]
        public void OnlyAnActualRemovalWithinTenMetresFixesTheFirstFindEvenAcrossStageBoundaries()
        {
            GameWorld w = TestWorlds.New();
            RelicState r = Bury(w, 0);
            long x = r.X + 1000, y = r.Y;
            Assert.AreEqual(1, Hit(w, x, y - 1)); // sqrt(1000^2 + 1) > 1000.
            Assert.IsFalse(r.Revealed);
            w.Terrain.RemoveCell(x - 1, y);
            Assert.AreEqual(0, Hit(w, x - 1, y));
            Assert.AreEqual(0, Hit(w, 0, -1), "protected camp foundation");
            Assert.AreEqual(0, Hit(w, r.X, -301), "locked layer");
            Assert.IsFalse(r.Revealed);
            Assert.AreEqual(1, Hit(w, x, y));
            Assert.IsTrue(r.Revealed);
            w.Tick(1f / 60f);
            Assert.IsTrue(r.Owned);
            Assert.AreEqual(1, Hit(w, r.BuriedX, r.BuriedY));
            Assert.AreEqual(x, r.X);
            Assert.AreEqual(y, r.Y);

            RelicState next = Bury(w, RelicCatalog.Heart, 4000, -450);
            Assert.AreEqual(0, Hit(w, next.X, -301));
            Assert.IsFalse(next.Revealed, "The stage floor still blocks the attempted dig.");
            Assert.AreEqual(1, Hit(w, next.X, -300));
            w.Tick(1f / 60f);
            Assert.IsTrue(next.Revealed && next.Owned);
            Assert.AreEqual(-300, next.Y);
            Assert.AreEqual(-450, next.BuriedY);
            w.RestoreStage(2, false, 540, -300, 0);
            w.StartStage();
            Assert.AreEqual(1, Hit(w, next.X, -400));
            Assert.AreEqual(-300, next.Y, "Exposure never follows a later hit.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyThePlayersActualSwingHasTheNearbyBonus(bool worker)
        {
            GameWorld w = TestWorlds.New();
            RelicState r = Bury(w, 0);
            Agent a = w.Player;
            if (worker)
            {
                WorkerAgent hired = DebugWorldTools.SpawnWorker(w, 5.4, 0);
                w.Crew.StageBegin(hired);
                a = hired;
            }
            TestWorlds.PlaceAt(w, a, 5.4, 0);
            a.BeginSwing(w, 540, -1);
            a.UpdateSwing(w, a.SwingDuration);
            Assert.Greater(a.LifetimeCellsMined, 0);
            Assert.AreEqual(!worker, r.Revealed);
            Assert.IsTrue(w.Terrain.IsSolid(r.BuriedX, r.BuriedY));
            if (worker)
            {
                var shape = MiningShape.Make(MiningShapeType.Square, 1, 1, r.X, r.Y, 1f, 0f);
                w.Mining.Strike(shape, a.Gate, a.Backpack, new StrikeResult(w.Defs.Materials.Count), committed: true);
                Assert.IsTrue(r.Revealed);
                Assert.AreEqual(r.BuriedX, r.X);
                Assert.AreEqual(r.BuriedY, r.Y);
            }
            Assert.IsFalse(w.Terrain.IsSolid(r.X, r.Y));
            w.Tick(1f / 60f);
            Assert.IsTrue(r.Owned);
        }

        [Test]
        public void AThrowFromThePlayerOnlyRevealsTheExactCell()
        {
            GameWorld w = TestWorlds.New();
            RelicState r = Bury(w, 0);
            foreach (int offset in new[] { 500, 0 })
            {
                long x = r.X + offset, y = r.Y;
                w.Dynamites.Add(new Dynamite
                {
                    Thrower = w.Player, Resting = true, Fuse = 0f,
                    X = (x + 0.5) * WorldConstants.CellSize, Y = (y + 0.5) * WorldConstants.CellSize
                });
                w.Tick(1f / 60f);
                Assert.IsFalse(w.Terrain.IsSolid(x, y));
                Assert.AreEqual(offset == 0, r.Revealed);
                Assert.AreEqual(offset == 0, r.Owned);
            }
            Assert.AreEqual(r.BuriedX, r.X);
            Assert.AreEqual(r.BuriedY, r.Y);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WholeChunkShortcutSkipsOldAirAndPreservesTheJobSource(bool pick)
        {
            GameWorld w = TestWorlds.New();
            RelicState r = w.Relics[0];
            r.X = r.BuriedX = 680;
            r.Y = r.BuriedY = -170;
            w.Terrain.RemoveCell(512, -256);
            var square = MiningShape.Make(MiningShapeType.Square, 256, 1, 640, -128, 1f, 0f);
            MiningJob job = w.Mining.BeginJob(square, w.Player.Gate, w.Player.Backpack,
                new StrikeResult(w.Defs.Materials.Count), committed: true, directPickaxe: pick);
            Assert.IsFalse(r.Revealed);
            Assert.IsTrue(w.Mining.StepJob(job, 512));
            Assert.AreEqual(256 * 256 - 1, job.Result.Removed);
            Assert.IsTrue(r.Revealed);
            Assert.AreEqual(pick ? 513 : 680, r.X);
            Assert.AreEqual(pick ? -256 : -170, r.Y);
        }

        [Test]
        public void SlicedJobWaitsForTheExactRowAndNeverUsesItsBoundingBoxAsEvidence()
        {
            GameWorld w = TestWorlds.New();
            RelicState r = w.Relics[0];
            r.X = r.BuriedX = 640;
            r.Y = r.BuriedY = -128;
            var square = MiningShape.Make(MiningShapeType.Square, 160, 1, 640, -128, 1f, 0f);
            MiningJob job = w.Mining.BeginJob(square, w.Player.Gate, w.Player.Backpack,
                new StrikeResult(w.Defs.Materials.Count), committed: true);
            Assert.IsFalse(w.Mining.StepJob(job, 80 * 160));
            Assert.IsTrue(w.Terrain.IsSolid(r.X, r.Y));
            Assert.IsFalse(r.Revealed);
            Assert.IsFalse(w.Mining.StepJob(job, 160));
            Assert.IsFalse(w.Terrain.IsSolid(r.X, r.Y));
            Assert.IsTrue(r.Revealed);
            Assert.IsTrue(w.Mining.StepJob(job, int.MaxValue));
            Assert.AreEqual(-128, r.Y);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThinGroundOnlyCountsWhenAMinerActuallyTakesIt(bool miner)
        {
            GameWorld w = TestWorlds.New();
            RelicState r = Bury(w, 0);
            long x = r.X, y = r.Y;
            w.Terrain.RemoveCell(x - 1, y);
            w.Terrain.RemoveCell(x + 1, y);
            Assert.IsFalse(r.Revealed);
            int removed = w.Mining.Sweep(x, y, x, y, w.Player.Gate, miner ? w.Player.Backpack : null, committed: true);
            Assert.AreEqual(1, removed);
            Assert.IsFalse(w.Terrain.IsSolid(x, y));
            Assert.AreEqual(miner, r.Revealed);
        }

        [Test]
        public void SaveSnapshotRetainsBurialAndFindByIdAndOnlyAllowsOneCollection()
        {
            var w = new GameWorld(TestWorlds.Load(), 12345);
            w.Terrain.UseBackgroundThreads = false;
            w.NewGame(0xEC2A73AB89102033UL);
            RelicState first = Bury(w, 0, 5100);
            Assert.IsFalse(w.CollectRelic(-1));
            Assert.IsFalse(w.CollectRelic(20));
            Assert.AreEqual(1, Hit(w, first.X + 100, first.Y));
            SaveData waiting = SaveSystem.Capture(w, null);
            w.Tick(1f / 60f);
            Assert.IsFalse(waiting.relics[0].Owned, "A snapshot must not share mutable state with the mine.");
            Assert.IsFalse(w.CollectRelic(0));
            Assert.IsTrue(w.HasRelic(0));
            Assert.AreEqual(1, w.RelicCount);
            Array.Reverse(waiting.relics);
            GameWorld loaded = Load(w, waiting);
            Assert.AreEqual(w.Seed, loaded.Seed);
            Assert.AreEqual(w.RelicSeed, loaded.RelicSeed);
            Assert.IsTrue(loaded.Relics[0].Revealed);
            Assert.IsTrue(loaded.HasRelic(0));
            Assert.IsFalse(loaded.CollectRelic(0));
            GameWorld owned = Load(loaded, SaveSystem.Capture(loaded, null));
            Assert.IsFalse(owned.CollectRelic(0));
            Assert.IsTrue(owned.HasRelic(0));
            Assert.AreEqual(1, owned.RelicCount);
            for (int i = 0; i < w.Relics.Length; ++i)
            {
                RelicState a = w.Relics[i], b = owned.Relics[i];
                Assert.AreEqual(a.Id, b.Id);
                Assert.AreEqual(a.BuriedX, b.BuriedX);
                Assert.AreEqual(a.BuriedY, b.BuriedY);
                Assert.AreEqual(a.X, b.X);
                Assert.AreEqual(a.Y, b.Y);
                Assert.AreEqual(a.Revealed, b.Revealed);
                Assert.AreEqual(a.Owned, b.Owned);
            }
        }

        [Test]
        public void StageAssignedSaveOnlyRerollsUndiscoveredSitesOnce()
        {
            var w = TestWorlds.New();
            var known = Bury(w, 0, 4000);
            var pending = Bury(w, 1, -4000);
            Assert.AreEqual(1, Hit(w, known.X + 30, known.Y));
            Assert.AreEqual(1, Hit(w, pending.X - 80, pending.Y));
            Assert.IsTrue(w.CollectRelic(0));
            Bury(w, 2, 7500);
            var old = SaveSystem.Capture(w, null);
            old.relicSeed = 0;
            var migrated = Load(w, old);
            Assert.IsTrue(migrated.HasRelic(0));
            Assert.AreEqual(4030, migrated.Relics[0].X);
            Assert.IsTrue(migrated.Relics[1].Revealed);
            Assert.AreEqual(-4080, migrated.Relics[1].X);
            Assert.IsTrue(migrated.HasRelic(1));
            Assert.AreEqual(2, migrated.Relics[1].PendingOrder);
            Assert.AreNotEqual(7500, migrated.Relics[2].X);
            Assert.IsFalse(migrated.Relics[2].Revealed);
            var next = SaveSystem.Capture(migrated, null);
            Assert.AreNotEqual(0, next.relicSeed);
            var again = Load(migrated, next);
            for (int i = 0; i < migrated.Relics.Length; i++)
            {
                Assert.AreEqual(migrated.Relics[i].X, again.Relics[i].X);
                Assert.AreEqual(migrated.Relics[i].Y, again.Relics[i].Y);
            }
        }

        [Test]
        public void OldClearedSaveGetsSolidSitesAndCanStillFindAnEarlierRelicAfterTheEnding()
        {
            GameWorld old = TestWorlds.New();
            RelicState original = old.Relics[0];
            old.Terrain.RemoveCell(original.X, original.Y);
            SaveData legacy = SaveSystem.Capture(old, null);
            legacy.relics = null;
            legacy.stageNumber = 14;
            legacy.stageCleared = true;
            legacy.stageDeepY = -100000L;
            legacy.oilPipeInstalled = true;
            GameWorld loaded = Load(old, legacy);
            Assert.IsTrue(loaded.OilPipeInstalled);
            Assert.AreEqual(0, loaded.RelicCount);
            RelicState r = loaded.Relics[0];
            Assert.IsFalse(r.Revealed);
            Assert.IsTrue(loaded.Terrain.IsSolid(r.X, r.Y));
            Assert.IsFalse(loaded.Terrain.IsSolid(original.X, original.Y));
            loaded.StartStage();
            Assert.AreEqual(1, Hit(loaded, r.X, r.Y));
            loaded.Tick(1f / 60f);
            Assert.IsTrue(loaded.HasRelic(0));
            Assert.IsTrue(loaded.OilPipeInstalled);
        }
    }
}
