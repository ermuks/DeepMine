using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class ColonyTests
    {
        private static void Sample(GameWorld w, double x)
        {
            w.Player.Motor.X = x;
            w.Player.Motor.Y = 0;
            w.TickColony(1f / 60);
        }

        private static void Haul(GameWorld w, int trips)
        {
            for (int i = 0; i < trips; i++)
            {
                w.Player.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1, 150);
                Sample(w, 2.4);
                Sample(w, 1.4);
                Sample(w, .4);
                w.SellBackpack(w.Player, w.StageSalePoint);
                Sample(w, .4);
            }
        }

        [Test]
        public void LoadedMovementBuildsTheSameRouteRegardlessOfRendering()
        {
            var w = TestWorlds.New();
            var p = w.Player;
            Haul(w, 2);
            Assert.AreEqual(0, w.ColonyRoadCount);
            Haul(w, 1);
            Assert.GreaterOrEqual(w.ColonyRoadCount, 2);
            Assert.AreEqual(3, w.ColonyHauls);
            Assert.AreEqual(1, w.ColonyStationCount);
            Assert.AreEqual(6, w.ColonyMeters, .0001);
            Assert.AreEqual(1f, w.ColonyTravelFactor(p), "Empty miners walk normally");
            p.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1, 150);
            Assert.AreEqual(1.1f, w.ColonyTravelFactor(p), .0001f);
            p.Backpack.Clear();
            Haul(w, 22);
            p.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1, 150);
            Assert.AreEqual(1.1f, w.ColonyTravelFactor(p), .0001f);
            w.StageDeepCellY = -10000;
            Assert.AreEqual(1.2f, w.ColonyTravelFactor(p), .0001f);
            w.StageDeepCellY = -30000;
            Assert.AreEqual(1.3f, w.ColonyTravelFactor(p), .0001f);
            Sample(w, 10.4);
            Assert.AreEqual(1f, w.ColonyTravelFactor(p));
        }

        [Test]
        public void NoRoadFromIdleTimeEmptyPacksTeleportsOrShiftChanges()
        {
            var w = TestWorlds.New();
            for (int i = 0; i < 20; i++) Sample(w, i % 2 + .25);
            w.Player.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1, 100);
            for (int i = 0; i < 200; i++) Sample(w, .25);
            Sample(w, -12.5);
            w.StageRuns++;
            Sample(w, -11.5);
            Assert.AreEqual(0, w.ColonyTileCount);
            Assert.AreEqual(0, w.ColonyMeters);
            w.Player.Backpack.Clear();
            w.SellBackpack(w.Player, w.StageSalePoint);
            Assert.AreEqual(0, w.ColonyStationCount);
            Assert.AreEqual(0, w.ColonyHauls);
            var shape = MiningShape.Make(MiningShapeType.Square, 1, 1, -52, -132, 1, 0);
            var result = new StrikeResult(w.Defs.Materials.Count);
            w.OnColonyStrike(w.Player, shape, result);
            Assert.AreEqual(0, w.ColonyTileCount);
            result.Removed = 1;
            w.OnColonyStrike(w.Player, shape, result);
            Assert.AreEqual(1, w.ColonyTileCount);
            Assert.AreEqual(0, w.ColonyRoadCount);
        }

        [Test]
        public void SavedNetworkRetainsIndependentDepotsAndLegacyTerrainGainsNoInventedSales()
        {
            var w = TestWorlds.New();
            Haul(w, 6);
            var depot = w.Facilities.Add(FacilityKind.Outpost, -3, -5, 1, 0, 0);
            w.Player.Backpack.Add(w.Defs.Materials.IdOf("Soil"), 1, 150);
            w.SellBackpack(w.Player, depot);
            var snapshot = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w, null)));
            var loaded = TestWorlds.New(w.Seed);
            SaveSystem.Apply(loaded, snapshot);
            Assert.AreEqual(2, loaded.ColonyStationCount);
            Assert.AreEqual(7, loaded.ColonyHauls);
            Assert.AreEqual(w.ColonyRoadCount, loaded.ColonyRoadCount);
            Assert.AreEqual(w.ColonyMeters, loaded.ColonyMeters);
            CollectionAssert.AreEqual(w.CaptureColony().trails, loaded.CaptureColony().trails);
            CollectionAssert.AreEqual(w.CaptureColony().depots, loaded.CaptureColony().depots);
            snapshot.colony = null;
            SaveSystem.Apply(loaded, snapshot);
            Assert.AreEqual(0, loaded.ColonyHauls);
            Assert.AreEqual(0, loaded.ColonyTileCount);
            Assert.AreEqual(0, loaded.ColonyRoadCount);
        }
    }
}
