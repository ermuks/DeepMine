using System;

namespace DeepMine
{
    /// <summary>
    /// Integer grams and counts per material. A stage strike may take the pack past capacity.
    /// Sales use the actual contents. Movement and gauges use the capped load.
    /// </summary>
    public sealed class Backpack
    {
        public long CapacityGrams;
        public long MassGrams;
        public readonly long[] Counts;

        public Backpack(int materialCount, long capacityGrams)
        {
            Counts = new long[materialCount];
            CapacityGrams = capacityGrams;
        }

        public long FreeGrams
        {
            get { return Math.Max(0L, CapacityGrams - MassGrams); }
        }

        public bool IsFull
        {
            get { return MassGrams >= CapacityGrams; }
        }

        public bool CanFit(long grams)
        {
            return MassGrams + grams <= CapacityGrams;
        }

        public float Fill01
        {
            get
            {
                if (CapacityGrams <= 0)
                { return 1f; }
                return (float)Math.Min(1.0, MassGrams / (double)CapacityGrams);
            }
        }

        public bool IsEmpty
        {
            get { return MassGrams <= 0; }
        }

        private long memoMass = -1;
        private long memoCapacity = -1;
        private double memoMultiplier = 1.0;

        /// <summary>
        /// Walking / jump speed factor of this load (spec 7.3: 1 up to half full, down to 0.8 when full). Kept per
        /// (mass, capacity) pair: upgrades write CapacityGrams directly, so both are compared.
        /// </summary>
        public double LoadMultiplier
        {
            get
            {
                if (MassGrams != memoMass || CapacityGrams != memoCapacity)
                {
                    memoMass = MassGrams;
                    memoCapacity = CapacityGrams;
                    memoMultiplier = JumpPhysics.LoadMultiplier(MassGrams, CapacityGrams);
                }
                return memoMultiplier;
            }
        }

        public long TotalCells
        {
            get
            {
                long t = 0;
                for (int i = 1; i < Counts.Length; i++)
                {
                    t += Counts[i];
                }
                return t;
            }
        }

        public void Add(byte material, long count, long massEach)
        {
            Counts[material] += count;
            MassGrams += count * massEach;
        }

        public void Remove(byte material, long count, long massEach)
        {
            if (count > Counts[material])
            {
                count = Counts[material];
            }
            Counts[material] -= count;
            MassGrams -= count * massEach;
            if (MassGrams < 0)
            {
                MassGrams = 0;
            }
        }

        public void Clear()
        {
            Array.Clear(Counts, 0, Counts.Length);
            MassGrams = 0;
        }

        public void CopyFrom(long[] counts, MaterialDatabase mats)
        {
            Array.Clear(Counts, 0, Counts.Length);
            MassGrams = 0;
            if (counts == null)
            { return; }
            for (int i = 1; i < counts.Length && i < Counts.Length; i++)
            {
                MaterialDef d = mats.Get((byte)i);
                if (d == null)
                { continue; }
                Counts[i] = Math.Max(0, counts[i]);
                MassGrams += Counts[i] * d.MassGrams;
            }
        }
    }
}
