namespace DeepMine
{
    /// <summary>
    /// Fixed world scale rules. 1 terrain cell = 1 cm, 1 Unity unit = 1 m, the surface is y = 0 and depth grows downward.
    /// </summary>
    public static class WorldConstants
    {
        public const double CellSize = 0.01;
        public const int CellsPerMeter = 100;
        public const int PixelsPerUnit = 100;

        public const int ChunkShift = 8;
        public const int ChunkSize = 1 << ChunkShift;
        public const int ChunkMask = ChunkSize - 1;
        public const int ChunkCellCount = ChunkSize * ChunkSize;
        public const double ChunkMeters = ChunkSize * CellSize;

        public const int BlockShift = 4;
        public const int BlockSize = 1 << BlockShift;
        public const int BlocksPerChunkSide = ChunkSize / BlockSize;

        public const int NavCellSize = 10;
        public const double NavCellMeters = NavCellSize * CellSize;
        public const int NavChunkShift = 5;
        public const int NavChunkSize = 1 << NavChunkShift;
        public const int NavChunkMask = NavChunkSize - 1;

        public const double TargetDepthMeters = 100000.0;
        public const long TargetDepthCells = 10000000L;

        public const byte Air = 0;
        public const int MaxMaterials = 256;

        public static double DepthMetersOfFootY(double footY)
        {
            return footY < 0.0 ? -footY : 0.0;
        }
    }
}
