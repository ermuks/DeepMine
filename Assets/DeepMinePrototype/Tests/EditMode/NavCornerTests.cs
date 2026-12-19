using NUnit.Framework;

namespace DeepMine.Tests
{
    [StageRules]
    public sealed class NavCornerTests
    {
        private struct Probe : INavEdgeSink
        {
            public int X, Y;
            public bool Found;
            public void OnEdge(ref NavEdge edge)
            {
                if (edge.Tx == X && edge.Ty == Y && edge.Kind == StepKind.Climb)
                    Found = true;
            }
        }

        private const int X = 74, Y = -844;

        // The route at 84.4 m in the shaft replay took a double diagonal
        // straight into a pocket. Mirror it to exercise both horizontal signs.
        [TestCase(1, true, true)]
        [TestCase(-1, true, true)]
        [TestCase(1, true, false)]
        [TestCase(-1, true, false)]
        [TestCase(1, false, true)]
        [TestCase(-1, false, true)]
        [TestCase(1, false, false)]
        [TestCase(-1, false, false)]
        public void BothHalvesOfFrameDescentMustFit(int dx, bool blockBelow, bool blockBeside)
        {
            var w = TestWorlds.NewWithoutCaves(611);
            DebugWorldTools.Carve(w, 6, -86, 9, -83);
            int tx = X + 2*dx, ty = Y - 2;
            int front = dx > 0 ? tx + w.Nav.W - 1 : tx;
            int rear = dx > 0 ? tx - 1 : tx + w.Nav.W;
            const int step = WorldConstants.NavCellSize;
            byte rock = w.Defs.Materials.IdOf("Stone");
            void Place(int x, int y) =>
                Assert.IsTrue(w.Terrain.SetCell(x*step + 2, y*step + 2, rock));
            // The landing has a floor. Only obstruct the two positions
            // beside the second half of the move, never the endpoints.
            Place(front, ty - 1);
            if (blockBelow) Place(rear, ty);
            if (blockBeside) Place(front, ty + w.Nav.H);

            Assert.IsTrue((w.Nav.Flags(X,Y) & NavFlags.Wall) != 0);
            Assert.IsTrue(w.Nav.Fits(X + dx, Y - 1));
            Assert.IsTrue(w.Nav.Fits(X, Y - 1));
            Assert.IsTrue(w.Nav.Fits(tx,ty));
            Assert.IsTrue(w.Nav.HasGround(tx,ty));
            Assert.AreEqual(!blockBelow, w.Nav.Fits(tx - dx,ty));
            Assert.AreEqual(!blockBeside, w.Nav.Fits(tx,ty + 1));
            var probe = new Probe { X = tx, Y = ty };
            NavEdges.Ground(w.Nav, w.Engine, X, Y, ref probe);
            Assert.AreEqual(!blockBelow || !blockBeside, probe.Found);
        }
    }
}
