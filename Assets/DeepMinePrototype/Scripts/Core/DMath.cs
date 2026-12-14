using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>Integer-safe math helpers. All floor division/modulo are correct for negative inputs.</summary>
    public static class DMath
    {
        /// <summary>k-th smallest (0-based) of a[0..n-1]; reorders a. Hoare quickselect, expected O(n).</summary>
        public static long SelectKth(long[] a, int n, int k)
        {
            int lo = 0;
            int hi = n - 1;
            while (lo < hi)
            {
                long pivot = a[(lo + hi) >> 1];
                int i = lo;
                int j = hi;
                while (i <= j)
                {
                    while (a[i] < pivot)
                    {
                        i++;
                    }
                    while (a[j] > pivot)
                    {
                        j--;
                    }
                    if (i <= j)
                    {
                        long t = a[i];
                        a[i] = a[j];
                        a[j] = t;
                        i++;
                        j--;
                    }
                }
                if (k <= j)
                {
                    hi = j;
                }
                else if (k >= i)
                {
                    lo = i;
                }
                else
                { return a[k]; }
            }
            return a[k];
        }

        public static long FloorDiv(long a, long b)
        {
            long q = a / b;
            long r = a % b;
            if (r != 0 && ((r < 0) != (b < 0)))
            {
                q--;
            }
            return q;
        }

        public static long FloorMod(long a, long b)
        {
            long r = a % b;
            if (r != 0 && ((r < 0) != (b < 0)))
            {
                r += b;
            }
            return r;
        }

        public static int FloorDiv(int a, int b)
        {
            int q = a / b;
            int r = a % b;
            if (r != 0 && ((r < 0) != (b < 0)))
            {
                q--;
            }
            return q;
        }

        public static int FloorMod(int a, int b)
        {
            int r = a % b;
            if (r != 0 && ((r < 0) != (b < 0)))
            {
                r += b;
            }
            return r;
        }

        public static long FloorToLong(double v)
        {
            return (long)Math.Floor(v);
        }

        public static int FloorToInt(double v)
        {
            return (int)Math.Floor(v);
        }

        public static long CellOfMeters(double meters)
        {
            return (long)Math.Floor(meters * WorldConstants.CellsPerMeter + 1e-9);
        }

        public static ulong Mix(ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }

        public static ulong Hash2(long x, long y, ulong seed)
        {
            ulong h = Mix((ulong)x * 0xD6E8FEB86659FD93UL ^ seed);
            return Mix(h ^ ((ulong)y * 0x632BE59BD9B4E019UL));
        }

        public static ulong Hash3(long x, long y, long z, ulong seed)
        {
            return Mix(Hash2(x, y, seed) ^ ((ulong)z * 0x9FB21C651E98DF25UL));
        }

        /// <summary>Maps a hash to [-1, 1].</summary>
        public static float HashToSigned(ulong h)
        {
            return (float)((h >> 40) * (1.0 / (1UL << 24))) * 2f - 1f;
        }

        public static float HashTo01(ulong h)
        {
            return (float)((h >> 40) * (1.0 / (1UL << 24)));
        }

        public static float SmoothStep01(float t)
        {
            return t * t * (3f - 2f * t);
        }

        public static float Clamp01(float v)
        {
            if (v < 0f)
            { return 0f; }
            if (v > 1f)
            { return 1f; }
            return v;
        }

        public static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        public static long SaturatingAdd(long a, long b)
        {
            long r = unchecked(a + b);
            if (((a ^ r) & (b ^ r)) < 0)
            { return a < 0 ? long.MinValue : long.MaxValue; }
            return r;
        }

        public static long SaturatingMul(long a, long b)
        {
            if (a == 0 || b == 0)
            { return 0; }
            long r = unchecked(a * b);
            if (r / b != a || (a == -1 && b == long.MinValue) || (b == -1 && a == long.MinValue))
            { return ((a < 0) ^ (b < 0)) ? long.MinValue : long.MaxValue; }
            return r;
        }

        public static long PackXY(int x, int y)
        {
            return ((long)y << 32) | (uint)x;
        }

        public static int UnpackX(long key)
        {
            return (int)(key & 0xFFFFFFFFL);
        }

        public static int UnpackY(long key)
        {
            return (int)(key >> 32);
        }
    }

    /// <summary>SplitMix64 stream. Serializable state for save/load determinism.</summary>
    public sealed class DeterministicRandom
    {
        private ulong state;

        public DeterministicRandom(ulong seed)
        {
            state = seed ^ 0x5DEECE66DUL;
        }

        public ulong State
        {
            get { return state; }
            set { state = value; }
        }

        public ulong NextULong()
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public double NextDouble()
        {
            return (NextULong() >> 11) * (1.0 / (1UL << 53));
        }

        public float NextFloat()
        {
            return (float)NextDouble();
        }

        public float Range(float min, float max)
        {
            return (float)(min + (max - min) * NextDouble());
        }

        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            { return minInclusive; }
            return minInclusive + (int)(NextULong() % (ulong)(maxExclusive - minInclusive));
        }

        public bool Chance(double probability)
        {
            return NextDouble() < probability;
        }

        public T Pick<T>(IList<T> list)
        {
            if (list == null || list.Count == 0)
            { return default(T); }
            return list[Range(0, list.Count)];
        }
    }

    /// <summary>Absolute world position in meters, double precision, independent from the floating origin.</summary>
    [Serializable]
    public struct WorldPoint
    {
        public double x;
        public double y;

        public WorldPoint(double x, double y)
        {
            this.x = x;
            this.y = y;
        }

        public double DistanceTo(WorldPoint o)
        {
            double dx = o.x - x;
            double dy = o.y - y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public long CellX
        {
            get { return DMath.CellOfMeters(x); }
        }

        public long CellY
        {
            get { return DMath.CellOfMeters(y); }
        }

        public override string ToString()
        {
            return string.Format("({0:0.###}, {1:0.###})", x, y);
        }
    }
}
