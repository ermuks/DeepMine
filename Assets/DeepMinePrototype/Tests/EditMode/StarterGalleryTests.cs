using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public class StarterGalleryTests
    {
        private static GameWorld OpenPost()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(1,true,550,-300,0);
            w.StartStage();
            Assert.AreEqual(2,w.StageNumber);
            Assert.AreEqual(3,w.StageDeepMeters,.001);
            Assert.AreEqual(0,w.PassageOpenings);
            Assert.AreEqual(0,w.PassageCount);
            return w;
        }

        [Test]
        public void NearLipNeedsAnActualPickAndOpeningAloneGrantsNothing()
        {
            var w = OpenPost();
            Assert.IsTrue(w.Terrain.IsSolid(569,-301),"Keep the foundation intact");
            Assert.IsTrue(w.Terrain.IsRegionAllAir(570,-400,20,92));
            Assert.IsTrue(w.Terrain.IsRegionAllAir(640,-400,40,100),"The long way is already open");
            Assert.IsFalse(w.AimingAtStarterLip(590,-301),"No hired carrier yet");
            DebugWorldTools.SpawnWorker(w,5.9,-3);
            Assert.IsTrue(w.AimingAtStarterLip(590,-301));
            var balance = w.Wallet.BalanceCents;
            var cut = MiningShape.Make(MiningShapeType.Square,20,1,590,-301,0,-1);
            var result = new StrikeResult(w.Defs.Materials.Count);
            w.Mining.Strike(cut,w.Player.Gate,w.Player.Backpack,result,true,true);
            Assert.Positive(result.Removed);
            Assert.IsFalse(w.AimingAtStarterLip(590,-301));
            Assert.AreEqual(1,w.PassageOpenings);
            Assert.Zero(w.PassageCount);
            Assert.AreEqual(balance,w.Wallet.BalanceCents);
        }

        [Test]
        public void ReenteringAnOldMineDoesNotCutAnotherPassage()
        {
            var w = OpenPost();
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w,()=>w.StagePhase==StagePhase.Hub,3));
            w.Terrain.BeginBatch();
            try { w.Terrain.SetCell(606,-341,w.Defs.Materials.IdOf("Stone")); }
            finally { w.Terrain.EndBatch(); }
            var json = JsonUtility.ToJson(SaveSystem.Capture(w,new SettingsSave()));
            var loaded = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(loaded,JsonUtility.FromJson<SaveData>(json));
            loaded.StartStage();
            Assert.AreEqual(2,loaded.StageNumber);
            Assert.IsTrue(loaded.Terrain.IsSolid(606,-341));
            Assert.Zero(loaded.PassageCount);
        }
    }
}
