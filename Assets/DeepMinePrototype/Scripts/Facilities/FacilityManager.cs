using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum FacilityKind
    {
        HQ = 0,
        Outpost = 1,
        UpgradeTerminal = 2,
        WorkLamp = 3,
        SupplyCrate = 4
    }

    /// <summary>Facility placed in the world. Facilities are separate from terrain cells and never collide with agents.</summary>
    [Serializable]
    public sealed class Facility
    {
        public int id;
        public FacilityKind kind;
        public double x;
        public double y;
        public double halfWidth;
        public long paidCents;
        /// <summary>Built by the crew automation.</summary>
        public bool auto;
        /// <summary>Game time of the last sale here (set when built; 0 in older saves: unknown).</summary>
        public double lastSaleAt;

        public bool IsSalePoint
        {
            get { return kind == FacilityKind.HQ || kind == FacilityKind.Outpost; }
        }
    }

    public sealed class FacilityManager
    {
        private readonly List<Facility> facilities = new List<Facility>();
        private int nextId = 1;
        public int Version;

        public IList<Facility> All
        {
            get { return facilities; }
        }

        public int NextId
        {
            get { return nextId; }
            set { nextId = value; }
        }

        public Facility Add(FacilityKind kind, double x, double y, double halfWidth, long paid, int forcedId)
        {
            Facility f = new Facility();
            f.id = forcedId > 0 ? forcedId : nextId;
            nextId = Math.Max(nextId, f.id + 1);
            f.kind = kind;
            f.x = x;
            f.y = y;
            f.halfWidth = halfWidth;
            f.paidCents = paid;
            facilities.Add(f);
            Version++;
            return f;
        }

        public void Remove(Facility f)
        {
            facilities.Remove(f);
            Version++;
        }

        public void Clear()
        {
            facilities.Clear();
            nextId = 1;
            Version++;
        }

        public Facility Get(int id)
        {
            for (int i = 0; i < facilities.Count; i++)
            {
                if (facilities[i].id == id)
                { return facilities[i]; }
            }
            return null;
        }

        public Facility HQ
        {
            get
            {
                for (int i = 0; i < facilities.Count; i++)
                {
                    if (facilities[i].kind == FacilityKind.HQ)
                    { return facilities[i]; }
                }
                return null;
            }
        }

        /// <summary>True if a foot position stands inside a sale point's service zone.</summary>
        public Facility SalePointAtFoot(double footX, double footY)
        {
            for (int i = 0; i < facilities.Count; i++)
            {
                Facility f = facilities[i];
                if (!f.IsSalePoint)
                { continue; }
                if (Math.Abs(footX - f.x) <= f.halfWidth && footY >= f.y - 0.35 && footY <= f.y + 0.6)
                { return f; }
            }
            return null;
        }

        public Facility FacilityAtPoint(double x, double y, double heightMeters)
        {
            for (int i = facilities.Count - 1; i >= 0; i--)
            {
                Facility f = facilities[i];
                // The pointer hits what is drawn: the camp's picture reaches further left than its sale zone (office wing),
                // and the terminal is 1.36 m tall.
                double h = f.kind == FacilityKind.HQ ? 2.6 : (f.kind == FacilityKind.Outpost ? 2.2 : (f.kind == FacilityKind.UpgradeTerminal ? 1.36 : heightMeters));
                double left = f.kind == FacilityKind.HQ ? f.halfWidth + 1.4 : f.halfWidth;
                if (x - f.x >= -left && x - f.x <= f.halfWidth && y >= f.y - 0.05 && y <= f.y + h)
                { return f; }
            }
            return null;
        }

        public double DistanceToNearestSalePoint(double x, double y)
        {
            double best = double.MaxValue;
            for (int i = 0; i < facilities.Count; i++)
            {
                Facility f = facilities[i];
                if (!f.IsSalePoint)
                { continue; }
                double dx = Math.Max(0.0, Math.Abs(x - f.x) - f.halfWidth);
                double dy = y - f.y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < best)
                {
                    best = d;
                }
            }
            return best;
        }

        // HQ serves sales too, but only outposts are billed for upkeep.
        internal int OutpostCount => CountSalePoints(includeHQ: false);
        public int SalePointCount => CountSalePoints(includeHQ: true);

        private int CountSalePoints(bool includeHQ)
        {
            int count = 0;
            for (int i = 0; i < facilities.Count; i++)
            {
                Facility f = facilities[i];
                if (includeHQ ? f.IsSalePoint : f.kind == FacilityKind.Outpost) count++;
            }
            return count;
        }
    }
}
