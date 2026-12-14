using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>What the world-polish pass must not disturb: where things are sold, and what counts as finishing a tutorial step.</summary>
    public class WorldPolishTests
    {
        [Test]
        public void CampPictureIsPointableOverItsOfficeWingButSellingStaysInTheSaleZone()
        {
            GameWorld w = TestWorlds.New();
            Facility hq = w.Facilities.HQ;
            Assert.AreEqual(2.0, hq.halfWidth, 1e-9, "the sale zone of the camp is unchanged");
            Assert.AreSame(hq, w.Facilities.FacilityAtPoint(hq.x - 3.0, 1.0, 1.2), "the office wing drawn left of the sale bay belongs to the camp");
            Assert.AreSame(hq, w.Facilities.FacilityAtPoint(hq.x + 1.9, 1.0, 1.2));
            Assert.IsNull(w.Facilities.FacilityAtPoint(hq.x + 2.3, 1.0, 1.2), "between the camp and the terminal there is nothing to point at");
            Assert.IsNull(w.Facilities.FacilityAtPoint(hq.x - 3.6, 1.0, 1.2));
            Assert.IsNull(w.Facilities.SalePointAtFoot(hq.x - 3.0, 0.0), "standing by the office is not standing at the sale point");
            Assert.AreSame(hq, w.Facilities.SalePointAtFoot(hq.x - 1.9, 0.0));
            Assert.AreSame(hq, w.Facilities.SalePointAtFoot(hq.x + 1.9, 0.0));
        }

        [Test]
        public void CampPictureCoversTheSaleZoneAndStopsBeforeTheTerminal()
        {
            GameWorld w = TestWorlds.New();
            Facility hq = w.Facilities.HQ;
            Facility terminal = null;
            for (int i = 0; i < w.Facilities.All.Count; i++)
            {
                if (w.Facilities.All[i].kind == FacilityKind.UpgradeTerminal)
                {
                    terminal = w.Facilities.All[i];
                }
            }
            Assert.IsNotNull(terminal);
            double left = hq.x + FacilityRenderer.HqVisualOffsetX - FacilityRenderer.HqVisualHalfWidth;
            double right = hq.x + FacilityRenderer.HqVisualOffsetX + FacilityRenderer.HqVisualHalfWidth;
            Assert.LessOrEqual(left, hq.x - hq.halfWidth);
            Assert.GreaterOrEqual(right, hq.x + hq.halfWidth);
            Assert.Less(right, terminal.x - terminal.halfWidth, "the camp's roof must not cover the terminal");
        }

        [Test]
        public void TutorialStepsAreFinishedByResultsNotByOpeningWindows()
        {
            GameWorld w = TestWorlds.New();
            for (int step = 0; step < FrontEnd.TutorialSteps; step++)
            {
                Assert.IsFalse(FrontEnd.StepDone(w, step), "a new game has finished no step (" + step + ")");
            }
            w.Player.LifetimeCellsMined = 5;
            Assert.IsTrue(FrontEnd.StepDone(w, 0));
            Assert.IsFalse(FrontEnd.StepDone(w, 1));
            w.Sales.SalesCount = 1;
            Assert.IsTrue(FrontEnd.StepDone(w, 1));
            Assert.IsFalse(FrontEnd.StepDone(w, 2));
            w.Upgrades.SetLevel("player.backpack", 1);
            Assert.IsTrue(FrontEnd.StepDone(w, 2), "any bought upgrade is the first upgrade");
            Assert.IsFalse(FrontEnd.StepDone(w, 3));
            w.Upgrades.SetLevel("crew.recruit", 1);
            Assert.IsTrue(FrontEnd.StepDone(w, 3));
            Assert.IsFalse(FrontEnd.StepDone(w, 4), "unlocking hiring is not hiring");
            DebugWorldTools.SpawnWorker(w, 1.0, 0.0);
            Assert.IsTrue(FrontEnd.StepDone(w, 4));
        }

        [Test]
        public void SkyObjectsGrowSlowerThanTheView()
        {
            Assert.AreEqual(1f, SkyRenderer.SkyScale(SkyRenderer.ReferenceViewWidth), 1e-5f);
            float near = SkyRenderer.SkyScale(6.4f);
            float far = SkyRenderer.SkyScale(76.8f);
            Assert.Less(near, 1f);
            Assert.Greater(far, 1f);
            Assert.Less(far / near, 76.8f / 6.4f, "zooming out 12x must not make the sun 12x larger in the world");
        }
    }
}
