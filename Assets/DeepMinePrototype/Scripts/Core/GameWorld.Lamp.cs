using System;
using System.Numerics;

namespace DeepMine
{
    // Only the small imprint survives renovation. A new selection overwrites
    // the previous imprint, never the historical result or the mine itself.
    [Serializable]
    public sealed class MineLampSave
    {
        public int centerX, centerY, pitch;
        public string stencil;
        public int well, litres, steadyLitres, crew, opened, restored, lines;
        public bool pressureLamp;
        public string lifetimeIncome;
        public MineLampSave Copy() => (MineLampSave)MemberwiseClone();
    }

    public sealed partial class GameWorld
    {
        public const int LampWidth = 40, LampHeight = 28;
        private const int LampBytes = LampWidth * LampHeight / 8;
        private MineLampSave mineLamp;
        public bool HasOilRecord => mineLamp != null && mineLamp.litres > 0;
        public bool HasLamp => mineLamp != null && mineLamp.pitch != 0;
        public bool PressureLamp => HasOilRecord && mineLamp.well == 1 && mineLamp.pressureLamp;
        public MineLampSave CaptureMineLamp() => mineLamp?.Copy();

        private void RememberFirstOil()
        {
            if (HasOilRecord) return;
            mineLamp = new MineLampSave {
                well = Exploration.Well, litres = FirstOilLitres(Exploration.Well),
                // Previous lamps retain their original brass finish, including
                // earlier geyser saves which had no choice of finish.
                pressureLamp = Exploration.Well == 1,
                steadyLitres = FirstOilLitres(0), crew = Crew.ActiveCount,
                lifetimeIncome = Wallet.LifetimeEarnedCents.ToString(System.Globalization.CultureInfo.InvariantCulture)
            };
        }

        private static bool LampPitch(int step) => step >= 4 && step <= 128 && (step & (step - 1)) == 0;

        public void RestoreMineLamp(MineLampSave saved)
        {
            mineLamp = null;
            if (!OilPipeInstalled || saved == null) return;
            // Legacy saves have no first-draw record. Do not manufacture one
            // from stats earned after installation, even when choosing a lamp.
            bool hasRecord = saved.litres > 0 && saved.steadyLitres > 0 && (uint)saved.well < 2 &&
                saved.crew >= 0 && (uint)saved.opened <= 20 && (uint)saved.restored <= saved.opened &&
                (uint)saved.lines <= 10 && BigInteger.TryParse(saved.lifetimeIncome, out var money) && money >= 0;
            if (hasRecord) mineLamp = saved.Copy();
            if (LampPitch(saved.pitch) && saved.stencil != null && saved.stencil.Length == (LampBytes + 2) / 3 * 4 &&
                saved.centerY <= 0 && saved.centerY >= -StageGoalDepth * WorldConstants.CellsPerMeter)
            {
                try
                {
                    var mask = Convert.FromBase64String(saved.stencil);
                    if (mask.Length == LampBytes && LampReadable(mask))
                    {
                        if (mineLamp == null) mineLamp = new MineLampSave();
                        mineLamp.centerX = saved.centerX;
                        mineLamp.centerY = saved.centerY;
                        mineLamp.pitch = saved.pitch;
                        mineLamp.stencil = saved.stencil;
                        return;
                    }
                }
                catch (FormatException) { /* Bad decoration cannot invalidate a save. */ }
            }
            if (mineLamp == null) return;
            mineLamp.pitch = 0;
            mineLamp.stencil = null;
            mineLamp.centerX = mineLamp.centerY = 0;
        }

        // A hole is sampled only at its real world position. Never interpolate
        // between road markers or paint unexplored air from the cave generator.
        internal bool LampAir(long x, long y)
        {
            if (y >= 0 || y < -StageGoalDepth * WorldConstants.CellsPerMeter) return false;
            var chunk = Terrain.GetChunkOrNull(ChunkCoord.FromCell(x, y));
            if (chunk != null && chunk.Loaded && !chunk.AllAir &&
                chunk.Cells[(int)((y & WorldConstants.ChunkMask) << WorldConstants.ChunkShift) |
                    (int)(x & WorldConstants.ChunkMask)] != WorldConstants.Air) return false;
            if (Generator.CavesEnabled && Generator.CaveAt(Generator.CaveRegionX(x), Generator.CaveRegionY(y), out var cave)
                && Generator.InCave(ref cave, x, y)) return Terrain.IsCaveOpened(cave.Key);
            return chunk != null && chunk.Loaded && chunk.Modified;
        }

        public static bool LampBit(byte[] mask, int x, int y)
        {
            if (mask == null || mask.Length != LampBytes || (uint)x >= LampWidth || (uint)y >= LampHeight) return false;
            int bit = y * LampWidth + x;
            return (mask[bit >> 3] & (1 << (bit & 7))) != 0;
        }

        public static bool LampReadable(byte[] mask)
        {
            if (mask == null || mask.Length != LampBytes) return false;
            int n = 0;
            foreach (int b in mask)
                for (int bits = b; bits != 0; bits &= bits - 1) ++n;
            // Reject a completely blank face or a crop wholly inside one room.
            return n >= 6 && n <= LampWidth * LampHeight - 6;
        }

        public byte[] PreviewLamp(int centerX, int centerY, int step)
        {
            if (!OilPipeInstalled || StagePhase != StagePhase.Hub || !LampPitch(step) ||
                centerY > 0 || centerY < -StageGoalDepth * WorldConstants.CellsPerMeter) return null;
            var mask = new byte[LampBytes];
            for (int y = 0; y < LampHeight; ++y)
                for (int x = 0; x < LampWidth; ++x)
                {
                    long cx = (long)centerX + (x - LampWidth / 2) * step + step / 2;
                    long cy = (long)centerY + (y - LampHeight / 2) * step + step / 2;
                    if (!LampAir(cx, cy)) continue;
                    int bit = y * LampWidth + x;
                    mask[bit >> 3] |= (byte)(1 << (bit & 7));
                }
            return mask;
        }

        public bool EngraveLamp(int centerX, int centerY, int step)
        {
            var mask = PreviewLamp(centerX, centerY, step);
            if (!LampReadable(mask)) return false;
            if (mineLamp == null) mineLamp = new MineLampSave();
            mineLamp.centerX = centerX;
            mineLamp.centerY = centerY;
            mineLamp.pitch = step;
            mineLamp.stencil = Convert.ToBase64String(mask);
            return true;
        }

        public void RemoveLamp()
        {
            if (!HasLamp || StagePhase != StagePhase.Hub) return;
            if (!HasOilRecord) { mineLamp = null; return; }
            mineLamp.pitch = mineLamp.centerX = mineLamp.centerY = 0;
            mineLamp.stencil = null;
        }
    }
}
