using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>
    /// What the open panels tell the follow camera they cover (WP7e to UI-C, storyboard S8b): the left system panel and
    /// the sheet docked right, in screen pixels, at the final width, and only when something changed.
    /// Logic only: no window is built. The numbers reaching CameraController in the running game is a capture-run matter.
    /// </summary>
    public class OcclusionWiringTests
    {
        /// <summary>From the right screen edge to a sheet `width` wide: margin, rail, gap, the sheet.</summary>
        private static float Covered(float width)
        {
            return PanelManager.RightInset + width;
        }

        [Test]
        public void NothingOpenCoversNothing()
        {
            PanelOcclusion o = new PanelOcclusion();
            Assert.IsFalse(o.Sync(false, 0f, 1f), "0 and 0 is where it starts: nothing to write");
            Assert.AreEqual(0f, o.LeftPixels);
            Assert.AreEqual(0f, o.RightPixels);
            Assert.AreEqual(0, o.Writes);
        }

        [Test]
        public void SystemPanelCoversItsWidthOnTheLeftAndNothingWhenClosed()
        {
            PanelOcclusion o = new PanelOcclusion();
            Assert.IsTrue(o.Sync(true, 0f, 1f));
            Assert.AreEqual(FrontEnd.SystemWidth, o.LeftPixels, "1920x1080: one canvas unit is one pixel");
            Assert.AreEqual(520f, o.LeftPixels);
            Assert.AreEqual(0f, o.RightPixels);
            Assert.IsTrue(o.Sync(false, 0f, 1f));
            Assert.AreEqual(0f, o.LeftPixels, "closed: 0 from that call, not after the slide");
        }

        // Hiring with several, one and no applicants (820, 520, 400), and a width of the order of the crew and upgrade sheets.
        [TestCase(820f)]
        [TestCase(520f)]
        [TestCase(400f)]
        [TestCase(640f)]
        public void RightSheetCoversFromTheScreenEdgeToItsLeftEdge(float width)
        {
            PanelOcclusion o = new PanelOcclusion();
            Assert.IsTrue(o.Sync(false, Covered(width), 1f));
            Assert.AreEqual(24f + 56f + 12f + width, o.RightPixels, "safe margin + rail + gap + sheet");
            Assert.AreEqual(0f, o.LeftPixels);
            Assert.IsTrue(o.Sync(false, 0f, 1f));
            Assert.AreEqual(0f, o.RightPixels);
        }

        [Test]
        public void BothPanelsOpenCoverBothSides()
        {
            PanelOcclusion o = new PanelOcclusion();
            o.Sync(false, Covered(640f), 1f);
            Assert.IsTrue(o.Sync(true, Covered(640f), 1f), "F10 over an open sheet");
            Assert.AreEqual(520f, o.LeftPixels);
            Assert.AreEqual(732f, o.RightPixels);
            Assert.IsTrue(o.Sync(false, Covered(640f), 1f));
            Assert.AreEqual(0f, o.LeftPixels);
            Assert.AreEqual(732f, o.RightPixels, "the sheet is still there when the system panel leaves");
        }

        [Test]
        public void PixelsFollowTheCanvasScale()
        {
            PanelOcclusion o = new PanelOcclusion();
            // 1280x720 stops shrinking at 0.8; 2560x1440 scales by 4/3.
            o.Sync(true, Covered(640f), 0.8f);
            Assert.AreEqual(416f, o.LeftPixels);
            Assert.AreEqual(586f, o.RightPixels, "732 x 0.8 = 585.6, whole pixels");
            Assert.IsTrue(o.Sync(true, Covered(640f), 4f / 3f), "the window changed size with the panels open");
            Assert.AreEqual(693f, o.LeftPixels);
            Assert.AreEqual(976f, o.RightPixels);
        }

        [Test]
        public void ValuesAreWrittenOnlyWhenTheyChange()
        {
            PanelOcclusion o = new PanelOcclusion();
            Assert.IsTrue(o.Sync(false, Covered(820f), 1f));
            Assert.AreEqual(1, o.Writes);
            for (int i = 0; i < 100; i++)
            {
                Assert.IsFalse(o.Sync(false, Covered(820f), 1f), "asked again with nothing changed");
            }
            Assert.AreEqual(1, o.Writes);
            // One applicant left: the hiring sheet narrows in place.
            Assert.IsTrue(o.Sync(false, Covered(520f), 1f));
            Assert.AreEqual(2, o.Writes);
            Assert.AreEqual(612f, o.RightPixels);
            Assert.IsTrue(o.Sync(false, 0f, 1f));
            Assert.IsFalse(o.Sync(false, 0f, 1f));
            Assert.AreEqual(3, o.Writes);
        }
    }
}
