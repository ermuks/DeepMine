using System;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// Floating origin. Simulation keeps absolute long cells / double meters. Unity transforms are positioned relative to
    /// a chunk-aligned origin cell so float precision stays sub-millimetre even at 100 km depth.
    /// Rebasing only changes render/local coordinates; saved positions, lifts, paths and reservations are absolute.
    /// </summary>
    public sealed class WorldOrigin
    {
        public long OriginCellX;
        public long OriginCellY;
        public double RebaseDistanceMeters = 500.0;
        public int RebaseCount;

        public event Action Rebased;

        public double OriginMetersX
        {
            get { return OriginCellX * WorldConstants.CellSize; }
        }

        public double OriginMetersY
        {
            get { return OriginCellY * WorldConstants.CellSize; }
        }

        public Vector3 ToUnity(double x, double y, float z)
        {
            return new Vector3((float)(x - OriginMetersX), (float)(y - OriginMetersY), z);
        }

        public Vector3 ToUnity(WorldPoint p, float z)
        {
            return ToUnity(p.x, p.y, z);
        }

        public Vector3 CellToUnity(long cellX, long cellY, float z)
        {
            return new Vector3((float)((cellX - OriginCellX) * WorldConstants.CellSize), (float)((cellY - OriginCellY) * WorldConstants.CellSize), z);
        }

        public WorldPoint ToWorld(Vector3 unity)
        {
            return new WorldPoint(unity.x + OriginMetersX, unity.y + OriginMetersY);
        }

        public bool NeedsRebase(double focusX, double focusY)
        {
            return Math.Abs(focusX - OriginMetersX) > RebaseDistanceMeters || Math.Abs(focusY - OriginMetersY) > RebaseDistanceMeters;
        }

        /// <summary>Moves the origin to the chunk containing the focus. Returns true if it moved.</summary>
        public bool RebaseTo(double focusX, double focusY)
        {
            long cx = DMath.CellOfMeters(focusX) >> WorldConstants.ChunkShift;
            long cy = DMath.CellOfMeters(focusY) >> WorldConstants.ChunkShift;
            long nx = cx << WorldConstants.ChunkShift;
            long ny = cy << WorldConstants.ChunkShift;
            if (nx == OriginCellX && ny == OriginCellY)
            { return false; }
            OriginCellX = nx;
            OriginCellY = ny;
            RebaseCount++;
            if (Rebased != null)
            {
                Rebased();
            }
            return true;
        }
    }
}
