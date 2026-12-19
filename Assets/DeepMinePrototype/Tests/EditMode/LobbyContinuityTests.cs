using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public class LobbyContinuityTests
    {
        [Test]
        public void LastDigPositionSurvivesTheHubAndLoadingUntilNextDeparture()
        {
            GameWorld w = TestWorlds.NewWithoutCaves(611);
            var player = w.Player;
            DebugWorldTools.Carve(w, 8, -3, 14, 1);
            TestWorlds.PlaceAt(w, player, 11, -3);
            w.RequestStageEnd();
            w.Tick(GameBootstrap.SimStep);
            Assert.AreEqual(StagePhase.Hub, w.StagePhase);
            Assert.AreSame(player, w.Player);
            Assert.AreEqual(11, player.Motor.X, .1);
            Assert.AreEqual(-3, player.Motor.Y, .1);

            SaveData s = SaveSystem.Capture(w, null);
            s.player.x += .023; // A last step between adjacent navigation nodes.
            GameWorld loaded = TestWorlds.NewWithoutCaves(611);
            var sameMiner = loaded.Player;
            SaveSystem.Apply(loaded, s);
            Assert.AreEqual(StagePhase.Hub, loaded.StagePhase);
            Assert.AreSame(sameMiner, loaded.Player);
            Assert.AreEqual(s.player.x, loaded.Player.Motor.X, .00001);
            Assert.AreEqual(s.player.y, loaded.Player.Motor.Y, .00001);
            loaded.StartStage();
            Assert.AreSame(sameMiner, loaded.Player);
            Assert.AreEqual(0, loaded.Player.Motor.Y, .1);
            Assert.AreEqual(loaded.Player.MaxStamina, loaded.Player.Stamina);
        }

        [TestCase(0, "0")]
        [TestCase(1, "0.001")]
        [TestCase(999, "0.999")]
        [TestCase(1000, "1")]
        [TestCase(1001, "1.001")]
        [TestCase(1330, "1.33")]
        public void GaugeStopsAtFullButTheTextShowsTheExtraLoad(int grams, string kilograms)
        {
            int scale = System.Math.Max(1, Fmt.MassDivisor);
            var bag = new Backpack(3, 1000 * scale);
            bag.Add(1, grams, scale);
            Assert.AreEqual(kilograms, UiFmt.PackKilograms(bag.MassGrams, bag.CapacityGrams));
            Assert.AreEqual("1" + UiFmt.Nb + "kg", UiFmt.PackLimit(bag.CapacityGrams));
            Assert.AreEqual(grams >= 1000, bag.IsFull);
            Assert.AreEqual(System.Math.Min(1f, grams / 1000f), bag.Fill01, .00001f);
        }

        [TestCase(0f, "0")]
        [TestCase(.001f, "<0.01")]
        [TestCase(.25f, "0.25")]
        [TestCase(62.5f, "62.5")]
        [TestCase(318.75f, "318.75")]
        public void OnlyZeroStaminaLooksExhausted(float value, string expected)
        {
            Assert.AreEqual(expected, UiFmt.Stamina(value));
        }
    }
}
