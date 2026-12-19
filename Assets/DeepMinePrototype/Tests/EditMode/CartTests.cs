using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class CartTests
    {
        private static GameWorld Office()
        {
            var w = TestWorlds.NewWithoutCaves(771);
            w.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.StagePhase == StagePhase.Hub, 5));
            w.Wallet.Earn(1000000);
            return w;
        }

        private static GameWorld Reload(GameWorld source)
        {
            var copy = TestWorlds.NewWithoutCaves(771);
            string json = JsonUtility.ToJson(SaveSystem.Capture(source,null));
            SaveSystem.Apply(copy,JsonUtility.FromJson<SaveData>(json));
            return copy;
        }

        [Test]
        public void NewAndLegacyOfficesNeedARealWorker()
        {
            var w = Office();
            var old = SaveSystem.Capture(w,null);
            old.workshop = null;
            SaveSystem.Apply(w,old);
            Assert.IsFalse(w.StartDispatch());
            Assert.IsFalse(w.Crew.HasCarts);
            Assert.IsFalse(w.JoinDispatch());
        }

        [Test]
        public void EmptyCartReopensOnSameShiftAndJoiningCannotRefillAnything()
        {
            var w = Office();
            var driver = DebugWorldTools.SpawnWorker(w,6,0);
            w.Upgrades.SetLevel("player.dynamite",1);
            var previous = SaveSystem.Capture(w,null);
            previous.workshop.rank = 1;
            previous.workshop.driver = driver.Id;
            SaveSystem.Apply(w,previous);
            driver = w.Crew.Get(driver.Id);
            Assert.AreEqual(1,w.GearRank(driver,StaffGear.Cart));
            Assert.AreEqual(0,SaveSystem.Capture(w,null).workshop.rank);
            var cash = w.Wallet.BalanceCents;
            Assert.IsTrue(w.StartDispatch());
            Assert.IsFalse(w.StartDispatch());
            Assert.IsTrue(w.DispatchOnly);
            Assert.IsTrue(w.Player.StageHidden);
            Assert.AreEqual(cash,w.Wallet.BalanceCents);
            Assert.AreEqual(1,w.Crew.ActiveCarts);
            driver.Stamina *= .4f;
            var other = Reload(w);
            Assert.IsTrue(other.DispatchOnly);
            Assert.AreEqual(w.StageRuns,other.StageRuns);
            Assert.AreEqual(w.Wallet.BalanceCents,other.Wallet.BalanceCents);
            Assert.AreEqual(1,other.GearRank(other.Crew.CartDriver,StaffGear.Cart));
            Assert.AreEqual(w.GearStock(0),other.GearStock(0));
            Assert.AreEqual(driver.Id,other.Crew.CartDriver.Id);
            Assert.IsTrue(other.JoinDispatch());
            Assert.IsFalse(other.JoinDispatch());
            Assert.IsFalse(other.Player.StageHidden);
            Assert.AreEqual(0,other.AutoMiningTimeLeft);
            Assert.AreEqual(driver.Stamina,other.Crew.CartDriver.Stamina,.001f);
            Assert.AreEqual(w.StageRuns,other.StageRuns);
            var again = Reload(other);
            Assert.IsFalse(again.DispatchOnly);
            Assert.IsTrue(again.DispatchRun);
            Assert.IsFalse(again.JoinDispatch());
            Assert.AreEqual(0,again.AutoMiningTimeLeft);
            again.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(again, () => again.StagePhase == StagePhase.Hub, 8));
            Assert.IsFalse(again.DispatchRun);
            again.StartStage();
            Assert.IsTrue(again.Crew.HasCarts);
            Assert.IsTrue(again.AutoMiningTimeLeft > 59);
        }
    }
}
