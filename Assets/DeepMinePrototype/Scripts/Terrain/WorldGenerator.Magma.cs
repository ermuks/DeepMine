using System;

namespace DeepMine
{
    /// <summary>One magma body in cell units: an ellipse much wider than high, and the same ellipse grown by the shell.</summary>
    public struct MagmaBody
    {
        public bool Exists;
        public long Cx;
        public long Cy;
        public float Ix;
        public float Iy;
        public float ShellIx;
        public float ShellIy;
        /// <summary>Bounding box of the body with its shell (inclusive, includes the wobble).</summary>
        public long MinX;
        public long MinY;
        public long MaxX;
        public long MaxY;
    }

    /// <summary>
    /// Magma bodies. The deep underground is split into regions of its own; a hash of (seed, region) decides whether the
    /// region holds one body and its shape. A body with its shell stays inside its region minus a margin. It is rock like
    /// any other at generation time (no air), so the cave rules do not know it; a natural cave whose box would meet a body
    /// is left out instead (BuildCave), so no magma touches air until someone digs to it.
    /// </summary>
    public sealed partial class WorldGenerator
    {
        private bool magmaOn;
        private long magW;
        private long magH;
        private long magMargin;
        private long magMinDepth;
        private float magChance;
        private float magRxMin;
        private float magRxMax;
        private float magRyMin;
        private float magRyMax;
        private float magWobble;
        private float magShell;
        private byte magmaMat;
        private byte magmaShellMat;
        private ulong magSeed;
        private ulong magWobbleSeed;

        private void InitMagma(MagmaGenDef d, ulong seed, MaterialDatabase materials)
        {
            magmaOn = false;
            if (d == null || !d.enabled || d.chance <= 0f)
            { return; }
            if (!materials.TryIdOf(d.material, out magmaMat) || !materials.TryIdOf(d.shell, out magmaShellMat))
            { return; }
            float cpm = WorldConstants.CellsPerMeter;
            magW = Math.Max(1000, (long)Math.Round(d.regionWidth * cpm));
            magH = Math.Max(600, (long)Math.Round(d.regionHeight * cpm));
            magMargin = Math.Max(10, (long)Math.Round(d.marginMeters * cpm));
            magMinDepth = Math.Max(1, (long)Math.Round(d.minDepth * cpm));
            magChance = d.chance;
            magRxMin = Math.Max(100f, d.radiusXMin * cpm);
            magRxMax = Math.Max(magRxMin, d.radiusXMax * cpm);
            magRyMin = Math.Max(40f, d.radiusYMin * cpm);
            magRyMax = Math.Max(magRyMin, d.radiusYMax * cpm);
            magWobble = Math.Max(0f, Math.Min(0.4f, d.wobble));
            magShell = Math.Max(2f, d.shellMeters * cpm);
            magSeed = DMath.Mix(seed ^ 0x3A63AUL);
            magWobbleSeed = DMath.Mix(seed ^ 0x3A63BUL);
            magmaOn = true;
        }

        public bool MagmaEnabled
        {
            get { return magmaOn; }
        }

        public byte MagmaMaterial
        {
            get { return magmaMat; }
        }

        public byte MagmaShellMaterial
        {
            get { return magmaShellMat; }
        }

        /// <summary>No magma is generated above this depth (cells).</summary>
        public long MagmaMinDepthCells
        {
            get { return magMinDepth; }
        }

        private sealed class MagmaCache
        {
            public WorldGenerator Owner;
            public long Rx;
            public long Ry;
            public bool Valid;
            public MagmaBody Body;
        }

        [ThreadStatic]
        private static MagmaCache magmaCache;

        private float MagmaRand(long rx, long ry, int i)
        {
            return DMath.HashTo01(DMath.Hash3(rx, ry, i, magSeed));
        }

        /// <summary>The body of a magma region. False if the region has none.</summary>
        public bool MagmaBodyAt(long rx, long ry, out MagmaBody b)
        {
            b = new MagmaBody();
            if (!magmaOn)
            { return false; }
            // Cell after cell asks for the same region: the last answer of this thread is kept.
            MagmaCache mc = magmaCache;
            if (mc == null)
            {
                mc = new MagmaCache();
                magmaCache = mc;
            }
            if (mc.Valid && mc.Owner == this && mc.Rx == rx && mc.Ry == ry)
            {
                b = mc.Body;
                return b.Exists;
            }
            BuildMagmaBody(rx, ry, out b);
            mc.Owner = this;
            mc.Rx = rx;
            mc.Ry = ry;
            mc.Body = b;
            mc.Valid = true;
            return b.Exists;
        }

        /// <summary>True if the cell is a side neighbour of melt as the world was made: breaking it would let the melt out.</summary>
        public bool NextToMelt(long x, long y)
        {
            if (!magmaOn || y > -magMinDepth + 1)
            { return false; }
            MagmaBody b;
            if (!MagmaBodyAt(DMath.FloorDiv(x, magW), DMath.FloorDiv(y, magH), out b))
            { return false; }
            if (x < b.MinX - 1 || x > b.MaxX + 1 || y < b.MinY - 1 || y > b.MaxY + 1)
            { return false; }
            byte m;
            return (MagmaCell(ref b, x, y - 1, out m) && m == magmaMat) || (MagmaCell(ref b, x - 1, y, out m) && m == magmaMat)
                || (MagmaCell(ref b, x + 1, y, out m) && m == magmaMat) || (MagmaCell(ref b, x, y + 1, out m) && m == magmaMat);
        }

        private bool BuildMagmaBody(long rx, long ry, out MagmaBody b)
        {
            b = new MagmaBody();
            long y0 = ry * magH;
            // The whole region lies below the least depth.
            if (y0 + magH - 1 > -magMinDepth)
            { return false; }
            if (MagmaRand(rx, ry, 0) >= magChance)
            { return false; }
            long x0 = rx * magW;
            float wmax = 1f + magWobble;
            float radX = DMath.Lerp(magRxMin, magRxMax, MagmaRand(rx, ry, 1));
            float radY = DMath.Lerp(magRyMin, magRyMax, MagmaRand(rx, ry, 2));
            float halfW = (radX + magShell) * wmax + 2f;
            float halfH = (radY + magShell) * wmax + 2f;
            float roomX = magW * 0.5f - magMargin - halfW;
            float roomY = magH * 0.5f - magMargin - halfH;
            if (roomX < 0f)
            {
                // Too long for the region: as long as fits.
                radX = (magW * 0.5f - magMargin - 2f) / wmax - magShell;
                halfW = (radX + magShell) * wmax + 2f;
                roomX = 0f;
            }
            if (roomY < 0f || radX < radY)
            { return false; }
            // Doubles: far down a float has no cell precision left.
            double cx = x0 + magW * 0.5 + (MagmaRand(rx, ry, 3) * 2.0 - 1.0) * roomX;
            double cy = y0 + magH * 0.5 + (MagmaRand(rx, ry, 4) * 2.0 - 1.0) * roomY;
            b.Cx = (long)Math.Round(cx);
            b.Cy = (long)Math.Round(cy);
            b.Ix = 1f / radX;
            b.Iy = 1f / radY;
            b.ShellIx = 1f / (radX + magShell);
            b.ShellIy = 1f / (radY + magShell);
            b.MinX = b.Cx - (long)Math.Ceiling(halfW);
            b.MaxX = b.Cx + (long)Math.Ceiling(halfW);
            b.MinY = b.Cy - (long)Math.Ceiling(halfH);
            b.MaxY = b.Cy + (long)Math.Ceiling(halfH);
            b.Exists = true;
            return true;
        }

        /// <summary>The rock of a magma body at this cell: the melt, or its shell. False outside every body.</summary>
        public bool MagmaAt(long x, long y, out byte mat)
        {
            mat = 0;
            if (!magmaOn || y > -magMinDepth)
            { return false; }
            MagmaBody b;
            if (!MagmaBodyAt(DMath.FloorDiv(x, magW), DMath.FloorDiv(y, magH), out b))
            { return false; }
            return MagmaCell(ref b, x, y, out mat);
        }

        private bool MagmaCell(ref MagmaBody b, long x, long y, out byte mat)
        {
            mat = 0;
            if (x < b.MinX || x > b.MaxX || y < b.MinY || y > b.MaxY)
            { return false; }
            float dx = x - b.Cx;
            float dy = y - b.Cy;
            float sx = dx * b.ShellIx;
            float sy = dy * b.ShellIy;
            float outer = sx * sx + sy * sy;
            float wmax = 1f + magWobble;
            if (outer >= wmax * wmax)
            { return false; }
            // A long slow wave along the body and a finer one: the lens bulges and pinches.
            float t = 1f + magWobble * (0.7f * ValueNoise(x, y, 260, 90, magWobbleSeed) + 0.3f * ValueNoise(x, y, 37, 23, magWobbleSeed ^ 0x51UL));
            float t2 = t * t;
            if (outer > t2)
            { return false; }
            float ix = dx * b.Ix;
            float iy = dy * b.Iy;
            mat = ix * ix + iy * iy <= t2 ? magmaMat : magmaShellMat;
            return true;
        }

        /// <summary>True if a magma body (with its shell) may reach into the rectangle (inclusive cells).</summary>
        public bool RectMayHaveMagma(long x0, long y0, long x1, long y1)
        {
            if (!magmaOn || y0 > -magMinDepth)
            { return false; }
            long rx0 = DMath.FloorDiv(x0, magW);
            long rx1 = DMath.FloorDiv(x1, magW);
            long ry0 = DMath.FloorDiv(y0, magH);
            long ry1 = DMath.FloorDiv(Math.Min(y1, -magMinDepth), magH);
            for (long ry = ry0; ry <= ry1; ry++)
            {
                for (long rx = rx0; rx <= rx1; rx++)
                {
                    MagmaBody b;
                    if (!MagmaBodyAt(rx, ry, out b))
                    { continue; }
                    if (b.MaxX >= x0 && b.MinX <= x1 && b.MaxY >= y0 && b.MinY <= y1)
                    { return true; }
                }
            }
            return false;
        }

        /// <summary>Writes every magma body that reaches a generated chunk, shell included.</summary>
        private void PaintMagma(long ox, long oy, byte[] cells)
        {
            if (!magmaOn || oy > -magMinDepth)
            { return; }
            long x1 = ox + WorldConstants.ChunkMask;
            long y1 = oy + WorldConstants.ChunkMask;
            long rx0 = DMath.FloorDiv(ox, magW);
            long rx1 = DMath.FloorDiv(x1, magW);
            long ry0 = DMath.FloorDiv(oy, magH);
            long ry1 = DMath.FloorDiv(Math.Min(y1, -magMinDepth), magH);
            for (long ry = ry0; ry <= ry1; ry++)
            {
                for (long rx = rx0; rx <= rx1; rx++)
                {
                    MagmaBody b;
                    if (!MagmaBodyAt(rx, ry, out b))
                    { continue; }
                    long sx0 = Math.Max(ox, b.MinX);
                    long sx1 = Math.Min(x1, b.MaxX);
                    long sy0 = Math.Max(oy, b.MinY);
                    long sy1 = Math.Min(y1, b.MaxY);
                    for (long y = sy0; y <= sy1; y++)
                    {
                        int row = (int)(y - oy) << WorldConstants.ChunkShift;
                        for (long x = sx0; x <= sx1; x++)
                        {
                            byte mat;
                            if (MagmaCell(ref b, x, y, out mat))
                            {
                                cells[row | (int)(x - ox)] = mat;
                            }
                        }
                    }
                }
            }
        }
    }
}
