using System;

namespace DeepMine
{
    /// <summary>
    /// The screen pixel grid in absolute world pixels (DESIGN.md 3.2). Pure functions: every render snap goes through here so
    /// one rounding rule holds for the camera, the characters and the props.
    /// </summary>
    public static class PixelGrid
    {
        /// <summary>
        /// Render camera bias in screen pixels: world pixel edges land 1/12 px left of (below) a pixel corner, so half-pixel
        /// and third-pixel edges never sit exactly on a pixel centre and always resolve the same way.
        /// </summary>
        public const double Beta = 1.0 / 12.0;

        /// <summary>q(v) = ceil(v - 1/2): nearest whole pixel, an exact half always goes down / left.</summary>
        public static double Round(double v)
        {
            return Math.Ceiling(v - 0.5);
        }

        /// <summary>Screen pixels per metre at a zoom of pixelsPerCell (100 cells per metre).</summary>
        public static double PixelsPerMeter(float pixelsPerCell)
        {
            return pixelsPerCell * (double)WorldConstants.PixelsPerUnit;
        }

        /// <summary>Half a pixel when the view has an odd number of pixels on that axis: the screen centre is then a pixel centre.</summary>
        public static double Phase(int pixels)
        {
            return (pixels & 1) != 0 ? 0.5 : 0.0;
        }

        /// <summary>
        /// Terrain texel size (cells per texel = 1 &lt;&lt; lod) for a zoom and view (DESIGN.md 5.3): close views draw every cell
        /// while the view holds at most budgetTexels terrain texels, else the smallest block that is a whole number of pixels
        /// and fits; wide views use blocks of 2 or 3 whole pixels.
        /// </summary>
        public static int TerrainLod(float pixelsPerCell, int width, int height, double budgetTexels)
        {
            double p = pixelsPerCell;
            double area = (double)Math.Max(1, width) * Math.Max(1, height);
            if (p >= 1.0)
            {
                if (area / (p * p) <= budgetTexels)
                { return 0; }
                for (int lod = 1; lod <= 4; lod++)
                {
                    double pl = p * (1 << lod);
                    if (pl != Math.Floor(pl))
                    { continue; }
                    if (area / (pl * pl) <= budgetTexels)
                    { return lod; }
                }
                return 4;
            }
            for (int lod = 0; lod <= 4; lod++)
            {
                double pl = p * (1 << lod);
                if (pl == 2.0 || pl == 3.0)
                { return lod; }
            }
            return 4;
        }
    }
}
