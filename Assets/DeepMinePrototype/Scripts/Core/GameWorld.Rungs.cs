namespace DeepMine
{
    public sealed partial class GameWorld
    {
        /// <summary>The lattice lines of the climbing frame: every 8th column and row of nav cells (80 cm).</summary>
        public const int FrameLineMask = NavGrid.HoldLineMask;

        /// <summary>
        /// The climbing frame stands in all open space below the surface (dug or a cave): nobody puts it up and nothing
        /// is stored. The nav grid reads the holds off its open cells (NavGrid.OpenIsFrame).
        /// </summary>
        public bool InFrame(int nx, int ny)
        {
            return ny < 0 && Nav.OpenIsFrame && Nav.IsOpenCell(nx, ny);
        }

        /// <summary>A bar of the frame: an open cell below the surface on a lattice line. Uprights are climbed, crossbars are walked along.</summary>
        public bool FrameHoldAt(int nx, int ny)
        {
            return ((nx & FrameLineMask) == 0 || (ny & FrameLineMask) == 0) && InFrame(nx, ny);
        }
    }
}
