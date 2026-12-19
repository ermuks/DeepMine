using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public class HandsTests
    {
        [TestCase(573, true)]
        [TestCase(574, false)]
        public void VisibleSeamBoundaryUsesTheActualStrike(int col, bool connected)
        {
            var w = TestWorlds.NewWithoutCaves(20261127);
            for (int i = 0; i < 5; ++i) w.Tick(1f / 60);
            double x = col * WorldConstants.CellSize + .001;
            Assert.IsTrue(StageDigAim.Resolve(w, w.Player, x, -.005,
                out long tx, out long ty, out _, out _, out _));
            var shape = MiningTargeting.BuildShape(w, w.Player, w.Defs.GetTool(w.Player.ToolId), tx, ty);
            var find = w.ExploreAimFind(shape);
            Assert.AreEqual(connected, find.Kind == FindKind.Seam);
            Assert.IsNotNull(w.Player.EnqueueAimedMine(tx, ty, x, -.005));
            Assert.IsTrue(TestWorlds.RunUntil(w, () => w.Player.LifetimeCellsMined > 0, 5));
            Assert.AreEqual(connected ? 1 : 0, w.Exploration.Chains);
            Assert.AreEqual(1, w.Player.LifetimeStrikes);
            if (connected)
            {
                Assert.IsFalse(w.Terrain.IsSolid(find.X, find.Y));
                Assert.AreNotEqual(FindKind.Seam, w.ExploreAimFind(shape).Kind);
            }
        }

        [Test]
        public void StageLearnsDigBeforeWalkAndSkipsLegacyDeployment()
        {
            var t = new TutorialController();
            t.Start();
            var facts = new TutorialFacts { Dug = true };
            Assert.IsTrue(t.Advance(facts, true));
            Assert.AreEqual(TutorialController.Sell, t.Step);
            facts.Sold = true;
            t.Advance(facts, true);
            Assert.AreEqual(TutorialController.Upgrade, t.Step);
            facts.Upgraded = true;
            facts.HireUnlocked = true;
            t.Advance(facts, true);
            Assert.AreEqual(TutorialController.Hire, t.Step);
            facts.Hired = true;
            t.Advance(facts, true);
            Assert.IsFalse(t.Active);
            t.Resume(TutorialController.Deploy);
            t.Advance(facts, true);
            Assert.IsFalse(t.Active);
        }

        [Test]
        public void RepeatUsesASeparateKeyAndLeavesSingleClickAndPanAlone()
        {
            Assert.AreEqual("X", GameKeys.LabelOf(GameAction.DigHold));
            var bindings = GameKeyAudit.EffectiveBindings();
            CollectionAssert.Contains(bindings, "DigHold=<Keyboard>/x");
            CollectionAssert.Contains(bindings, "LeftClick=<Mouse>/leftButton");
            CollectionAssert.Contains(bindings, "FollowHold=<Keyboard>/space");
        }
    }
}
