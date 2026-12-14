using System;

namespace DeepMine
{
    /// <summary>Absolute terrain cell coordinate (1 cell = 1 cm). Long so that 100 km and beyond stay exact.</summary>
    [Serializable]
    public struct CellCoord : IEquatable<CellCoord>
    {
        public long x;
        public long y;

        public CellCoord(long x, long y)
        {
            this.x = x;
            this.y = y;
        }

        public ChunkCoord Chunk
        {
            get { return ChunkCoord.FromCell(x, y); }
        }

        public int LocalX
        {
            get { return (int)(x & WorldConstants.ChunkMask); }
        }

        public int LocalY
        {
            get { return (int)(y & WorldConstants.ChunkMask); }
        }

        public double CenterX
        {
            get { return (x + 0.5) * WorldConstants.CellSize; }
        }

        public double CenterY
        {
            get { return (y + 0.5) * WorldConstants.CellSize; }
        }

        public bool Equals(CellCoord other)
        {
            return x == other.x && y == other.y;
        }

        public override bool Equals(object obj)
        {
            return obj is CellCoord && Equals((CellCoord)obj);
        }

        public override int GetHashCode()
        {
            return (int)DMath.Hash2(x, y, 17);
        }

        public static bool operator ==(CellCoord a, CellCoord b)
        {
            return a.Equals(b);
        }

        public static bool operator !=(CellCoord a, CellCoord b)
        {
            return !a.Equals(b);
        }

        public override string ToString()
        {
            return "Cell(" + x + "," + y + ")";
        }
    }

    /// <summary>Terrain chunk coordinate. One chunk = 256 x 256 cells = 2.56 m.</summary>
    [Serializable]
    public struct ChunkCoord : IEquatable<ChunkCoord>
    {
        public int x;
        public int y;

        public ChunkCoord(int x, int y)
        {
            this.x = x;
            this.y = y;
        }

        /// <summary>Arithmetic shift is floor division for negative values too.</summary>
        public static ChunkCoord FromCell(long cellX, long cellY)
        {
            return new ChunkCoord((int)(cellX >> WorldConstants.ChunkShift), (int)(cellY >> WorldConstants.ChunkShift));
        }

        public long Key
        {
            get { return DMath.PackXY(x, y); }
        }

        public static ChunkCoord FromKey(long key)
        {
            return new ChunkCoord(DMath.UnpackX(key), DMath.UnpackY(key));
        }

        public long OriginCellX
        {
            get { return (long)x << WorldConstants.ChunkShift; }
        }

        public long OriginCellY
        {
            get { return (long)y << WorldConstants.ChunkShift; }
        }

        public bool Equals(ChunkCoord other)
        {
            return x == other.x && y == other.y;
        }

        public override bool Equals(object obj)
        {
            return obj is ChunkCoord && Equals((ChunkCoord)obj);
        }

        public override int GetHashCode()
        {
            return x * 73856093 ^ y * 19349663;
        }

        public override string ToString()
        {
            return "Chunk(" + x + "," + y + ")";
        }
    }

    /// <summary>Rectangle of cells, inclusive bounds.</summary>
    public struct CellRect
    {
        public long minX;
        public long minY;
        public long maxX;
        public long maxY;
        public bool valid;

        public static CellRect Empty
        {
            get { return new CellRect { valid = false }; }
        }

        public void Encapsulate(long x, long y)
        {
            if (!valid)
            {
                minX = maxX = x;
                minY = maxY = y;
                valid = true;
                return;
            }
            if (x < minX)
            {
                minX = x;
            }
            if (x > maxX)
            {
                maxX = x;
            }
            if (y < minY)
            {
                minY = y;
            }
            if (y > maxY)
            {
                maxY = y;
            }
        }
    }
}
