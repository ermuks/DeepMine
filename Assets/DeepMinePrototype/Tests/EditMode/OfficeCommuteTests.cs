using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class OfficeCommuteTests
    {
        private static GameWorld Reload(SaveData save)
        {
            var world = TestWorlds.NewWithoutCaves(612);
            SaveSystem.Apply(world, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save)));
            return world;
        }

        private static void ReturnToOffice(GameWorld world)
        {
            world.RequestStageEnd();
            Assert.IsTrue(TestWorlds.RunUntil(world, () => world.StagePhase == StagePhase.Hub, 5));
        }

        [Test]
        public void ReopeningFirstVisitDoesNotUnlockSkipButReturningFromTheSameStageDoes()
        {
            var world = TestWorlds.NewWithoutCaves(612);
            world.StartStage(); // Already mining. This is not an office departure.
            ReturnToOffice(world);
            Assert.IsFalse(world.CanSkipCommute);
            world.SkipCommute = true;
            Assert.IsFalse(world.SkipCommute);
            world = Reload(SaveSystem.Capture(world, null));
            Assert.IsFalse(world.CanSkipCommute);

            world.StartStage();
            ReturnToOffice(world);
            Assert.AreEqual(1, world.StageNumber);
            Assert.IsTrue(world.CanSkipCommute);
            Assert.IsFalse(world.SkipCommute);
            world.SkipCommute = true;
            world = Reload(SaveSystem.Capture(world, null));
            Assert.IsTrue(world.CanSkipCommute);
            Assert.IsTrue(world.SkipCommute);
            world.SkipCommute = false;
            world = Reload(SaveSystem.Capture(world, null));
            Assert.IsTrue(world.CanSkipCommute);
            Assert.IsFalse(world.SkipCommute);
        }

        [Test]
        public void OlderSaveBeyondTheFirstStageIsEligibleWithoutOptingIn()
        {
            var save = SaveSystem.Capture(TestWorlds.NewWithoutCaves(612), null);
            save.stageNumber = save.stageUnlocked = 2;
            var world = Reload(save);
            Assert.AreEqual(StagePhase.Hub, world.StagePhase);
            Assert.IsTrue(world.CanSkipCommute);
            Assert.IsFalse(world.SkipCommute);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OlderInterruptedSaveCountsOnlyActualOfficeDepartures(bool departed)
        {
            var world = TestWorlds.NewWithoutCaves(612);
            if (departed)
            {
                ReturnToOffice(world);
                world.StartStage();
            }
            byte gold = world.Defs.Materials.IdOf("GoldOre");
            world.Player.Backpack.Add(gold, 3, world.Defs.Materials.Get(gold).MassGrams);
            var save = SaveSystem.Capture(world, null);
            save.hasLeftOffice = false; // Before the flag was stored, only the cargo run survived.
            world = Reload(save);
            Assert.AreEqual(StagePhase.Running, world.StagePhase);
            Assert.AreEqual(1, world.LoadedBags);
            ReturnToOffice(world);
            Assert.AreEqual(departed, world.CanSkipCommute);
            Assert.IsFalse(world.SkipCommute);
        }
    }
}
