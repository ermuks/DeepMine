using System;

namespace DeepMine
{
    /// <summary>
    /// One natural cave in cell units: a union of up to three ellipses (flatter below their centre than above) whose common
    /// radius is wobbled by bounded value noise. Everything a cell test needs is here, so a test touches no other cave.
    /// </summary>
    public struct CaveShape
    {
        public bool Exists;
        /// <summary>Region key (DMath.PackXY of the region coordinates): names the cave.</summary>
        public long Key;
        /// <summary>Bounding box of every cell the cave can contain (inclusive, already includes the wobble).</summary>
        public long MinX;
        public long MinY;
        public long MaxX;
        public long MaxY;
        public int Count;
        public long Cx0;
        public long Cy0;
        public float Ix0;
        public float Iu0;
        public float Id0;
        public long Cx1;
        public long Cy1;
        public float Ix1;
        public float Iu1;
        public float Id1;
        public long Cx2;
        public long Cy2;
        public float Ix2;
        public float Iu2;
        public float Id2;
        /// <summary>A geode: the hollow is lined with crystal and wrapped in a shell, both as fractions of its radius.</summary>
        public bool Geode;
        public float Crystal;
        public float Shell;
        /// <summary>Cells the lining and shell can reach beyond the hollow's bounding box.</summary>
        public long Pad;
    }

    /// <summary>
    /// Natural caves. The underground is split into regions (CaveGenDef.regionWidth x regionHeight); a hash of (seed, region)
    /// decides whether the region holds one cave and its shape. A cave stays inside its own region minus a margin, so caves
    /// never touch each other and a cell can only belong to the cave of its own region: IsCaveCell is one region lookup and
    /// a few multiplications (noise only in the thin band of the outline). No cave is shallower than minDepth or near the camp.
    /// </summary>
    public sealed partial class WorldGenerator
    {
        private const int CacheSlots = 64;

        private sealed class CaveCache
        {
            public WorldGenerator Owner;
            public readonly long[] Keys = new long[CacheSlots];
            public readonly bool[] Valid = new bool[CacheSlots];
            public readonly CaveShape[] Shapes = new CaveShape[CacheSlots];
        }

        [ThreadStatic]
        private static CaveCache caveCache;

        private bool cavesOn;
        private long caveW;
        private long caveH;
        private long caveMargin;
        private long caveMinDepth;
        private long campHalf;
        private long campDepth;
        private float caveChance;
        private float rxMin;
        private float rxMax;
        private float ryMin;
        private float ryMax;
        private float wobble;
        private float inner2;
        private float outer2;
        private ulong caveSeed;
        private ulong wobbleSeedA;
        private ulong wobbleSeedB;
        private bool geodesOn;
        private long geodeMinDepth;
        private long geodeMaxDepth;
        private float geodeChance;
        private float geodeRMin;
        private float geodeRMax;
        private float geodeSquash;
        private float geodeCrystalCells;
        private float geodeShellCells;
        private byte geodeShellMat;
        private byte geodeCrystalMat;
        private ulong geodeSeed;
        /// <summary>The crystal lining is between this and CrystalMax of its nominal thickness (it varies along the wall).</summary>
        private const float CrystalMin = 0.55f;
        private const float CrystalMax = 1.45f;

        private void InitCaves(CaveGenDef d, ulong seed, MaterialDatabase materials)
        {
            if (d == null)
            {
                d = new CaveGenDef();
            }
            float cpm = WorldConstants.CellsPerMeter;
            cavesOn = d.enabled && d.chance > 0f;
            caveW = Math.Max(400, (long)Math.Round(d.regionWidth * cpm));
            caveH = Math.Max(400, (long)Math.Round(d.regionHeight * cpm));
            caveMargin = Math.Max(10, (long)Math.Round(d.marginMeters * cpm));
            caveMinDepth = Math.Max(1, (long)Math.Round(d.minDepth * cpm));
            campHalf = (long)Math.Round(d.campHalfWidth * cpm);
            campDepth = (long)Math.Round(d.campDepth * cpm);
            caveChance = d.chance;
            rxMin = d.radiusXMin * cpm;
            rxMax = Math.Max(rxMin, d.radiusXMax * cpm);
            ryMin = d.radiusYMin * cpm;
            ryMax = Math.Max(ryMin, d.radiusYMax * cpm);
            wobble = Math.Max(0f, Math.Min(0.45f, d.wobble));
            inner2 = (1f - wobble) * (1f - wobble);
            outer2 = (1f + wobble) * (1f + wobble);
            caveSeed = DMath.Mix(seed ^ 0x5EC0CA7EUL);
            wobbleSeedA = DMath.Mix(seed ^ 0xC0B1E5UL);
            wobbleSeedB = DMath.Mix(seed ^ 0xB0B1E5UL);
            geodeSeed = DMath.Mix(seed ^ 0x6E0DEUL);
            geodeMinDepth = (long)Math.Round(d.geodeMinDepth * cpm);
            geodeMaxDepth = (long)Math.Round(d.geodeMaxDepth * cpm);
            geodeChance = d.geodeChance;
            geodeRMin = d.geodeRadiusMin * cpm;
            geodeRMax = Math.Max(geodeRMin, d.geodeRadiusMax * cpm);
            geodeSquash = Math.Max(0f, Math.Min(0.3f, d.geodeSquash));
            geodeCrystalCells = Math.Max(1f, d.geodeCrystalMeters * cpm);
            geodeShellCells = Math.Max(1f, d.geodeShellMeters * cpm);
            geodesOn = cavesOn && geodeChance > 0f && geodeMaxDepth > geodeMinDepth && geodeRMin > 20f
                && !string.IsNullOrEmpty(d.geodeShell) && !string.IsNullOrEmpty(d.geodeCrystal)
                && materials.TryIdOf(d.geodeShell, out geodeShellMat) && materials.TryIdOf(d.geodeCrystal, out geodeCrystalMat);
        }

        /// <summary>
        /// The rock of a geode at this cell: crystal for the hollow itself (its back wall) and the lining around it, the shell
        /// rock outside that. False for a cell no geode reaches. A geode with its shell lies inside its own cave region.
        /// </summary>
        public bool GeodeAt(long x, long y, out byte mat)
        {
            mat = 0;
            if (!geodesOn || y > -geodeMinDepth + caveH || y < -geodeMaxDepth - caveH)
            { return false; }
            CaveShape c;
            if (!CaveAt(CaveRegionX(x), CaveRegionY(y), out c) || !c.Geode)
            { return false; }
            return GeodeCell(ref c, x, y, out mat);
        }

        private bool GeodeCell(ref CaveShape c, long x, long y, out byte mat)
        {
            mat = 0;
            if (x < c.MinX - c.Pad || x > c.MaxX + c.Pad || y < c.MinY - c.Pad || y > c.MaxY + c.Pad)
            { return false; }
            float t = 1f + WobbleAt(x, y);
            float u = (float)Math.Sqrt(CaveD2(ref c, x, y)) / t;
            float outer = 1f + c.Crystal * CrystalMax + c.Shell;
            if (u > outer)
            { return false; }
            if (u <= 1f + c.Crystal * CrystalMin)
            {
                mat = geodeCrystalMat;
                return true;
            }
            float n = 0.5f + 0.5f * ValueNoise(x, y, 9, 9, geodeSeed);
            mat = u <= 1f + c.Crystal * DMath.Lerp(CrystalMin, CrystalMax, n) ? geodeCrystalMat : geodeShellMat;
            return true;
        }

        /// <summary>Writes the lining and shell of every geode that reaches a generated chunk (before the hollow is carved).</summary>
        private void PaintGeodes(long ox, long oy, byte[] cells)
        {
            long x1 = ox + WorldConstants.ChunkMask;
            long y1 = oy + WorldConstants.ChunkMask;
            if (!geodesOn || oy > -geodeMinDepth + caveH || y1 < -geodeMaxDepth - caveH)
            { return; }
            int rx0 = CaveRegionX(ox);
            int rx1 = CaveRegionX(x1);
            int ry0 = CaveRegionY(oy);
            int ry1 = CaveRegionY(Math.Min(y1, -caveMinDepth));
            for (int ry = ry0; ry <= ry1; ry++)
            {
                for (int rx = rx0; rx <= rx1; rx++)
                {
                    CaveShape c;
                    if (!CaveAt(rx, ry, out c) || !c.Geode)
                    { continue; }
                    long sx0 = Math.Max(ox, c.MinX - c.Pad);
                    long sx1 = Math.Min(x1, c.MaxX + c.Pad);
                    long sy0 = Math.Max(oy, c.MinY - c.Pad);
                    long sy1 = Math.Min(y1, c.MaxY + c.Pad);
                    for (long y = sy0; y <= sy1; y++)
                    {
                        int row = (int)(y - oy) << WorldConstants.ChunkShift;
                        for (long x = sx0; x <= sx1; x++)
                        {
                            byte mat;
                            if (GeodeCell(ref c, x, y, out mat))
                            {
                                cells[row | (int)(x - ox)] = mat;
                            }
                        }
                    }
                }
            }
        }

        public bool CavesEnabled
        {
            get { return cavesOn; }
        }

        public long CaveRegionWidthCells
        {
            get { return caveW; }
        }

        public long CaveRegionHeightCells
        {
            get { return caveH; }
        }

        public int CaveRegionX(long x)
        {
            return (int)DMath.FloorDiv(x, caveW);
        }

        public int CaveRegionY(long y)
        {
            return (int)DMath.FloorDiv(y, caveH);
        }

        /// <summary>The cave of a region (cached per thread). False if the region has none.</summary>
        public bool CaveAt(int rx, int ry, out CaveShape c)
        {
            CaveCache cc = caveCache;
            if (cc == null)
            {
                cc = new CaveCache();
                caveCache = cc;
            }
            if (cc.Owner != this)
            {
                Array.Clear(cc.Valid, 0, CacheSlots);
                cc.Owner = this;
            }
            long key = DMath.PackXY(rx, ry);
            int slot = (int)((uint)(rx * 7 + ry * 13) & (CacheSlots - 1));
            if (cc.Valid[slot] && cc.Keys[slot] == key)
            {
                c = cc.Shapes[slot];
                return c.Exists;
            }
            BuildCave(rx, ry, out c);
            cc.Keys[slot] = key;
            cc.Shapes[slot] = c;
            cc.Valid[slot] = true;
            return c.Exists;
        }

        /// <summary>True if the cell is in a natural cave (air at generation time although below the surface).</summary>
        public bool IsCaveCell(long x, long y)
        {
            if (!cavesOn || y > -caveMinDepth)
            { return false; }
            CaveShape c;
            if (!CaveAt(CaveRegionX(x), CaveRegionY(y), out c))
            { return false; }
            return InCave(ref c, x, y);
        }

        /// <summary>Cell test against one cave.</summary>
        public bool InCave(ref CaveShape c, long x, long y)
        {
            if (!c.Exists || x < c.MinX || x > c.MaxX || y < c.MinY || y > c.MaxY)
            { return false; }
            float d = CaveD2(ref c, x, y);
            if (d <= inner2)
            { return true; }
            if (d >= outer2)
            { return false; }
            float t = 1f + WobbleAt(x, y);
            return d <= t * t;
        }

        /// <summary>Smallest normalised squared distance to the cave's ellipses (1 = on an unwobbled outline).</summary>
        private static float CaveD2(ref CaveShape c, long x, long y)
        {
            float d = EllipseD2(c.Cx0, c.Cy0, c.Ix0, c.Iu0, c.Id0, x, y);
            if (c.Count > 1)
            {
                d = Math.Min(d, EllipseD2(c.Cx1, c.Cy1, c.Ix1, c.Iu1, c.Id1, x, y));
            }
            if (c.Count > 2)
            {
                d = Math.Min(d, EllipseD2(c.Cx2, c.Cy2, c.Ix2, c.Iu2, c.Id2, x, y));
            }
            return d;
        }

        private static float EllipseD2(long cx, long cy, float ix, float iu, float id, long x, long y)
        {
            float dx = (x - cx) * ix;
            long ly = y - cy;
            float dy = ly * (ly >= 0 ? iu : id);
            return dx * dx + dy * dy;
        }

        /// <summary>Organic outline: a broad and a fine noise, together never beyond +-wobble.</summary>
        private float WobbleAt(long x, long y)
        {
            return wobble * (0.72f * ValueNoise(x, y, 110, 70, wobbleSeedA) + 0.28f * ValueNoise(x, y, 23, 17, wobbleSeedB));
        }

        /// <summary>Conservative: false guarantees no cave cell in the rectangle (inclusive cells).</summary>
        public bool RectMayHaveCave(long x0, long y0, long x1, long y1)
        {
            if (!cavesOn || y0 > -caveMinDepth)
            { return false; }
            int rx0 = CaveRegionX(x0);
            int rx1 = CaveRegionX(x1);
            int ry0 = CaveRegionY(y0);
            int ry1 = CaveRegionY(Math.Min(y1, -caveMinDepth));
            for (int ry = ry0; ry <= ry1; ry++)
            {
                for (int rx = rx0; rx <= rx1; rx++)
                {
                    CaveShape c;
                    if (!CaveAt(rx, ry, out c))
                    { continue; }
                    if (c.MaxX >= x0 && c.MinX <= x1 && c.MaxY >= y0 && c.MinY <= y1)
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>Caves whose bounding box meets the rectangle, up to dst.Length of them. Returns the count.</summary>
        public int CavesInRect(long x0, long y0, long x1, long y1, CaveShape[] dst)
        {
            if (!cavesOn || y0 > -caveMinDepth)
            { return 0; }
            int n = 0;
            int rx0 = CaveRegionX(x0);
            int rx1 = CaveRegionX(x1);
            int ry0 = CaveRegionY(y0);
            int ry1 = CaveRegionY(Math.Min(y1, -caveMinDepth));
            for (int ry = ry0; ry <= ry1; ry++)
            {
                for (int rx = rx0; rx <= rx1; rx++)
                {
                    CaveShape c;
                    if (!CaveAt(rx, ry, out c))
                    { continue; }
                    if (c.MaxX < x0 || c.MinX > x1 || c.MaxY < y0 || c.MinY > y1)
                    { continue; }
                    if (n >= dst.Length)
                    { return n; }
                    dst[n++] = c;
                }
            }
            return n;
        }

        /// <summary>
        /// True if every cell of the rectangle is cave (the analytic open test of a nav cell in an unmodified chunk). A rectangle
        /// inside the shrunken outline of one convex ellipse is answered from its corners; only outline cells need the noise.
        /// </summary>
        public bool IsRectAllCave(long x0, long y0, long x1, long y1)
        {
            if (!cavesOn || y1 > -caveMinDepth)
            { return false; }
            int rx = CaveRegionX(x0);
            int ry = CaveRegionY(y0);
            if (CaveRegionX(x1) != rx || CaveRegionY(y1) != ry)
            { return false; }
            CaveShape c;
            if (!CaveAt(rx, ry, out c))
            { return false; }
            if (x0 < c.MinX || x1 > c.MaxX || y0 < c.MinY || y1 > c.MaxY)
            { return false; }
            if (CornersInside(c.Cx0, c.Cy0, c.Ix0, c.Iu0, c.Id0, x0, y0, x1, y1)
                || (c.Count > 1 && CornersInside(c.Cx1, c.Cy1, c.Ix1, c.Iu1, c.Id1, x0, y0, x1, y1))
                || (c.Count > 2 && CornersInside(c.Cx2, c.Cy2, c.Ix2, c.Iu2, c.Id2, x0, y0, x1, y1)))
            { return true; }
            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    if (!InCave(ref c, x, y))
                    { return false; }
                }
            }
            return true;
        }

        private bool CornersInside(long cx, long cy, float ix, float iu, float id, long x0, long y0, long x1, long y1)
        {
            return EllipseD2(cx, cy, ix, iu, id, x0, y0) <= inner2 && EllipseD2(cx, cy, ix, iu, id, x1, y0) <= inner2
                && EllipseD2(cx, cy, ix, iu, id, x0, y1) <= inner2 && EllipseD2(cx, cy, ix, iu, id, x1, y1) <= inner2;
        }

        /// <summary>Turns the cave cells of a generated chunk into air.</summary>
        private void CarveCaves(long ox, long oy, byte[] cells)
        {
            if (!cavesOn || oy > -caveMinDepth)
            { return; }
            long x1 = ox + WorldConstants.ChunkMask;
            long y1 = oy + WorldConstants.ChunkMask;
            int rx0 = CaveRegionX(ox);
            int rx1 = CaveRegionX(x1);
            int ry0 = CaveRegionY(oy);
            int ry1 = CaveRegionY(Math.Min(y1, -caveMinDepth));
            for (int ry = ry0; ry <= ry1; ry++)
            {
                for (int rx = rx0; rx <= rx1; rx++)
                {
                    CaveShape c;
                    if (!CaveAt(rx, ry, out c))
                    { continue; }
                    long sx0 = Math.Max(ox, c.MinX);
                    long sx1 = Math.Min(x1, c.MaxX);
                    long sy0 = Math.Max(oy, c.MinY);
                    long sy1 = Math.Min(y1, c.MaxY);
                    for (long y = sy0; y <= sy1; y++)
                    {
                        int row = (int)(y - oy) << WorldConstants.ChunkShift;
                        for (long x = sx0; x <= sx1; x++)
                        {
                            if (InCave(ref c, x, y))
                            {
                                cells[row | (int)(x - ox)] = WorldConstants.Air;
                            }
                        }
                    }
                }
            }
        }

        private float CaveRand(int rx, int ry, int i)
        {
            return DMath.HashTo01(DMath.Hash3(rx, ry, i, caveSeed));
        }

        private struct Ellipse
        {
            public float Ox;
            public float Oy;
            public float Rx;
            public float Ru;
            public float Rd;
        }

        /// <summary>
        /// The cave of a region: a main chamber (1.5-5 m x 1-2.5 m), and in some regions a second overlapping chamber or a
        /// low tunnel leading sideways (sometimes ending in a small chamber). Floors are flatter than ceilings. The whole shape
        /// is placed at a hashed spot inside the region minus the margin, so its rock shell is at least two margins thick.
        /// </summary>
        private void BuildCave(int rx, int ry, out CaveShape c)
        {
            c = new CaveShape();
            c.Key = DMath.PackXY(rx, ry);
            if (!cavesOn || CaveRand(rx, ry, 0) >= caveChance)
            { return; }
            long rx0 = rx * caveW;
            long ry0 = ry * caveH;
            long ax0 = rx0 + caveMargin;
            long ax1 = rx0 + caveW - 1 - caveMargin;
            long ay0 = ry0 + caveMargin;
            long ay1 = Math.Min(ry0 + caveH - 1 - caveMargin, -caveMinDepth - 1);
            if (ax1 - ax0 < 100 || ay1 - ay0 < 100)
            { return; }
            Ellipse e0 = new Ellipse();
            Ellipse e1 = new Ellipse();
            Ellipse e2 = new Ellipse();
            e0.Rx = DMath.Lerp(rxMin, rxMax, CaveRand(rx, ry, 1));
            e0.Ru = DMath.Lerp(ryMin, Math.Max(ryMin, Math.Min(ryMax, e0.Rx * 0.8f)), CaveRand(rx, ry, 2));
            e0.Rd = e0.Ru * 0.7f;
            int count = 1;
            float kind = CaveRand(rx, ry, 3);
            float side = CaveRand(rx, ry, 4) < 0.5f ? -1f : 1f;
            // A geode: the whole region lies in the geode depths and the draw says so. One near-round hollow, a little
            // wider or taller than a circle and a little flatter below, with room kept around it for lining and shell.
            bool geode = geodesOn && ry0 + caveH - 1 <= -geodeMinDepth && ry0 >= -geodeMaxDepth && CaveRand(rx, ry, 20) < geodeChance;
            float pad = 0f;
            if (geode)
            {
                float r = DMath.Lerp(geodeRMin, geodeRMax, CaveRand(rx, ry, 21));
                float s = geodeSquash * (CaveRand(rx, ry, 22) * 2f - 1f);
                e0.Rx = r * (1f + s);
                e0.Ru = r * (1f - s);
                e0.Rd = e0.Ru * 0.92f;
                c.Crystal = geodeCrystalCells / r;
                c.Shell = geodeShellCells / r;
                pad = (float)Math.Ceiling((geodeCrystalCells * CrystalMax + geodeShellCells) * (1f + wobble) * (1f + geodeSquash)) + 2f;
                c.Pad = (long)pad;
            }
            else if (kind >= 0.4f && kind < 0.72f)
            {
                e1.Rx = e0.Rx * DMath.Lerp(0.5f, 0.8f, CaveRand(rx, ry, 5));
                e1.Ru = e0.Ru * DMath.Lerp(0.6f, 0.95f, CaveRand(rx, ry, 6));
                e1.Rd = e1.Ru * 0.7f;
                e1.Ox = side * e0.Rx * DMath.Lerp(0.55f, 0.95f, CaveRand(rx, ry, 7));
                e1.Oy = (CaveRand(rx, ry, 8) - 0.5f) * e0.Ru * 0.8f;
                count = 2;
            }
            else if (kind >= 0.72f)
            {
                e1.Rx = DMath.Lerp(300f, 600f, CaveRand(rx, ry, 5));
                e1.Ru = DMath.Lerp(75f, 100f, CaveRand(rx, ry, 6));
                e1.Rd = e1.Ru * 0.75f;
                e1.Ox = side * (e0.Rx + e1.Rx * 0.7f);
                // The tunnel floor sits near the chamber floor, a little above or below it.
                e1.Oy = -e0.Rd + e1.Rd * DMath.Lerp(0.8f, 1.4f, CaveRand(rx, ry, 7));
                count = 2;
                if (CaveRand(rx, ry, 8) < 0.5f)
                {
                    e2.Rx = DMath.Lerp(100f, 170f, CaveRand(rx, ry, 9));
                    e2.Ru = DMath.Lerp(80f, 130f, CaveRand(rx, ry, 10));
                    e2.Rd = e2.Ru * 0.7f;
                    e2.Ox = e1.Ox + side * e1.Rx * 0.9f;
                    e2.Oy = e1.Oy - e1.Rd + e2.Rd + (CaveRand(rx, ry, 11) - 0.5f) * 40f;
                    count = 3;
                }
            }
            float wmax = 1f + wobble;
            float minX;
            float maxX;
            float minY;
            float maxY;
            Extent(e0, e1, e2, count, wmax, out minX, out maxX, out minY, out maxY);
            while (count > 1 && (maxX - minX + 2f > ax1 - ax0 || maxY - minY + 2f > ay1 - ay0))
            {
                count--;
                Extent(e0, e1, e2, count, wmax, out minX, out maxX, out minY, out maxY);
            }
            if (geode)
            {
                // The shell keeps to the region too (it may use the margin's inner half: shells never meet).
                float room = pad - caveMargin * 0.5f;
                if (room > 0f)
                {
                    minX -= room;
                    maxX += room;
                    minY -= room;
                    maxY += room;
                }
                else
                {
                    pad = 0f;
                }
            }
            if (maxX - minX + 2f > ax1 - ax0 || maxY - minY + 2f > ay1 - ay0)
            { return; }
            // Doubles: 100 km down a float has no cell precision left.
            double cx = ax0 + 1.0 - minX + CaveRand(rx, ry, 12) * (ax1 - ax0 - 2.0 - (maxX - minX));
            double cy = ay0 + 1.0 - minY + CaveRand(rx, ry, 13) * (ay1 - ay0 - 2.0 - (maxY - minY));
            if (geode && pad > 0f)
            {
                // Back to the hollow's own extent for the cave box.
                float room = pad - caveMargin * 0.5f;
                minX += room;
                maxX -= room;
                minY += room;
                maxY -= room;
            }
            c.Geode = geode;
            c.Count = count;
            c.Cx0 = (long)Math.Round(cx + e0.Ox);
            c.Cy0 = (long)Math.Round(cy + e0.Oy);
            c.Ix0 = 1f / e0.Rx;
            c.Iu0 = 1f / e0.Ru;
            c.Id0 = 1f / e0.Rd;
            c.Cx1 = (long)Math.Round(cx + e1.Ox);
            c.Cy1 = (long)Math.Round(cy + e1.Oy);
            c.Ix1 = count > 1 ? 1f / e1.Rx : 0f;
            c.Iu1 = count > 1 ? 1f / e1.Ru : 0f;
            c.Id1 = count > 1 ? 1f / e1.Rd : 0f;
            c.Cx2 = (long)Math.Round(cx + e2.Ox);
            c.Cy2 = (long)Math.Round(cy + e2.Oy);
            c.Ix2 = count > 2 ? 1f / e2.Rx : 0f;
            c.Iu2 = count > 2 ? 1f / e2.Ru : 0f;
            c.Id2 = count > 2 ? 1f / e2.Rd : 0f;
            // One extra cell each way covers rounding of the centres.
            c.MinX = (long)Math.Floor(cx + minX) - 1;
            c.MaxX = (long)Math.Ceiling(cx + maxX) + 1;
            c.MinY = (long)Math.Floor(cy + minY) - 1;
            c.MaxY = (long)Math.Ceiling(cy + maxY) + 1;
            if (c.MaxX >= -campHalf && c.MinX <= campHalf && c.MaxY >= -campDepth)
            { return; }
            // Magma is sealed: a cave (with a geode's shell) that would meet a magma body or its shell is not there.
            if (RectMayHaveMagma(c.MinX - c.Pad, c.MinY - c.Pad, c.MaxX + c.Pad, c.MaxY + c.Pad))
            { return; }
            c.Exists = true;
        }

        private static void Extent(Ellipse e0, Ellipse e1, Ellipse e2, int count, float wmax, out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = e0.Ox - e0.Rx * wmax;
            maxX = e0.Ox + e0.Rx * wmax;
            minY = e0.Oy - e0.Rd * wmax;
            maxY = e0.Oy + e0.Ru * wmax;
            if (count > 1)
            {
                minX = Math.Min(minX, e1.Ox - e1.Rx * wmax);
                maxX = Math.Max(maxX, e1.Ox + e1.Rx * wmax);
                minY = Math.Min(minY, e1.Oy - e1.Rd * wmax);
                maxY = Math.Max(maxY, e1.Oy + e1.Ru * wmax);
            }
            if (count > 2)
            {
                minX = Math.Min(minX, e2.Ox - e2.Rx * wmax);
                maxX = Math.Max(maxX, e2.Ox + e2.Rx * wmax);
                minY = Math.Min(minY, e2.Oy - e2.Rd * wmax);
                maxY = Math.Max(maxY, e2.Oy + e2.Ru * wmax);
            }
        }
    }
}
