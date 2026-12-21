using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class ExpeditionTests
    {
        private static void TrainBoth(GameWorld w)
        {
            w.Wallet.Earn(1_000_000);
            Assert.IsTrue(w.BuyTraining(PlayerTraining.Nodes(PlayerPage.Pickaxe)[0]));
            var pack = PlayerTraining.Nodes(PlayerPage.Backpack);
            Assert.IsTrue(w.BuyTraining(pack[0]));
            Assert.IsTrue(w.BuyTraining(pack[1]));
        }

        [Test]
        public void PermanentToolsResumeTogetherAndTheLampNeverClaimsARelic()
        {
            var w = TestWorlds.NewWithoutCaves(611);
            Assert.Zero(w.WedgeDiameterCm);
            Assert.Zero(w.LanternSignalMeters);
            // Restoring a stage alone could mean a cave crossing. The forecast
            // starts at the deepest real cut, so mine the boundary before saving.
            if (w.StagePhase == StagePhase.Hub) w.StartStage();
            var cut = MiningShape.Make(MiningShapeType.Square,1,1,540,-300,1f,0f);
            Assert.AreEqual(1,w.Mining.Strike(cut,w.Player.Gate,w.Player.Backpack,
                new StrikeResult(w.Defs.Materials.Count),committed:true,directPickaxe:true).Removed);
            Assert.AreEqual(300,SaveSystem.Capture(w,null).relicMinedCm);
            w.RestoreStage(1, true, 540, -300, 0);
            Assert.IsTrue(w.NextStageUnlocked);
            TrainBoth(w);
            Assert.AreEqual(32, w.WedgeDiameterCm);
            Assert.AreEqual(25, w.LanternSignalMeters);
            var fresh = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(fresh, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(SaveSystem.Capture(w,null))));
            Assert.AreEqual(-1, fresh.LegacyToolId);
            Assert.AreEqual(w.Wallet.BalanceCents, fresh.Wallet.BalanceCents);
            fresh.StartStage();
            Assert.AreEqual(32, fresh.WedgeDiameterCm);
            Assert.AreEqual(25, fresh.LanternSignalMeters);
            Assert.AreEqual(360, fresh.FindRange);
            var site = fresh.Relics[0];
            site.BuriedY = -710;
            site.BuriedX = DMath.CellOfMeters(fresh.Player.Motor.X) + 600;
            Assert.IsFalse(fresh.RelicBearing(out int side, out int down, out int band));
            Assert.Zero(side);
            Assert.Zero(down);
            Assert.Zero(band);
            int first = int.MaxValue;
            foreach (var relic in fresh.Relics) first = System.Math.Min(first,relic.FindAtCm);
            Assert.AreEqual(first <= 2800, fresh.NextRelicSignal(out int metres));
            if (first <= 2800) Assert.AreEqual((first-300+99)/100,metres);
            Assert.IsFalse(site.Revealed);
            Assert.IsFalse(fresh.CollectRelic(0));
        }

        [TestCase(-1,0,0)]
        [TestCase(0,30,0)]
        [TestCase(1,0,25)]
        [TestCase(2,0,0)]
        public void OldToolsNeverGrantFreeLevelsOrStack(int legacy,int wedge,int signal)
        {
            var w = TestWorlds.NewWithoutCaves(611);
            w.RestoreStage(2,true,540,-1000,0);
            var save = SaveSystem.Capture(w,null);
            save.expeditionKit = legacy;
            var loaded = TestWorlds.NewWithoutCaves(611);
            SaveSystem.Apply(loaded, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)));
            Assert.AreEqual(w.Wallet.BalanceCents,loaded.Wallet.BalanceCents);
            Assert.AreEqual(wedge,loaded.WedgeDiameterCm);
            Assert.AreEqual(signal,loaded.LanternSignalMeters);
            Assert.Zero(loaded.WedgeRank);
            Assert.Zero(loaded.LanternRank);
            TrainBoth(loaded);
            Assert.AreEqual(32,loaded.WedgeDiameterCm);
            Assert.AreEqual(25,loaded.LanternSignalMeters);
            Assert.AreEqual(50,loaded.LanternScanPercent);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SealedRoomSettlesBothMinersRegardlessOfUpgrades(bool trained)
        {
            var w = TestWorlds.NewWithoutCaves(511);
            w.RestoreStage(2, true, 540, -1000, 0);
            if (trained) TrainBoth(w);
            w.StartStage();
            Assert.AreEqual(trained,w.WedgeRank > 0 && w.LanternRank > 0);
            var crew = DebugWorldTools.SpawnWorker(w, 6, 0);
            w.Crew.StageBegin(crew);
            DebugWorldTools.Carve(w, 11, -12, 14, -10);
            TestWorlds.PlaceAt(w, w.Player, 12, -12);
            TestWorlds.PlaceAt(w, crew, 13, -12);
            Assert.IsFalse(w.PlayerAtStageSalePoint);
            byte gold = w.Defs.Materials.IdOf("GoldOre");
            long mass = w.Defs.Materials.Get(gold).MassGrams;
            w.Player.Backpack.Add(gold, 3, mass);
            crew.Backpack.Add(gold, 6, mass);
            var earned = w.Wallet.LifetimeEarnedCents;
            var due = w.UnsoldCents;
            long carried = 0;
            w.Sold += (a,b,c) => carried += b.CellsSold;
            Assert.AreEqual(2,w.LoadedBags);
            w.RequestStageEnd();
            w.Tick(1f / 60);
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.IsFalse(w.ReturningToPost);
            Assert.AreEqual(9, carried);
            Assert.AreEqual(2, w.CartLoads);
            Assert.AreEqual(earned+due,w.Wallet.LifetimeEarnedCents);
            Assert.AreEqual(w.Wallet.LifetimeEarnedCents - earned, w.StageEarnedCents);
            Assert.IsTrue(crew.Backpack.IsEmpty);
            Assert.IsTrue(w.Player.Backpack.IsEmpty);
        }
    }
}
