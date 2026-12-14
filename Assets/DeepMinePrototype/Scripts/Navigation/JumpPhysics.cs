using System;

namespace DeepMine
{
    /// <summary>Load band of a planned AI jump (WP5 cache key). The band multiplier is the lower bound of the band.</summary>
    public enum LoadClass : byte
    {
        Light,
        Medium,
        Heavy
    }

    /// <summary>How take-off speed comes back after full jumps. Both keep the long-run hop average at or below 1.3 x walk.</summary>
    public enum HopRecovery : byte
    {
        /// <summary>Full speed while the hop budget holds one whole full jump, otherwise walking speed (ledger N17 wording).</summary>
        Binary,
        /// <summary>Take-off speed follows the budget between 1.3 x walk and full speed (comparison option).</summary>
        Continuous
    }

    public enum JumpStart : byte
    {
        Started,
        NotGrounded,
        NoFit,
        NoHeadroom
    }

    public enum JumpStatus : byte
    {
        Flying,
        Landed,
        Embedded
    }

    /// <summary>Jump tuning. Build it with TryCreate so the derived empty-bag values are computed once.</summary>
    public struct JumpConfig
    {
        public double ApexMeters;
        public double FlatDistanceMeters;
        public double RiseGravity;
        public double FallGravity;
        public double MaxFallSpeed;
        public HopRecovery Recovery;
        public double HopCapacityJumps;
        public double Vy0;
        public double RiseTime0;
        public double FallTime0;
        public double AirTime0;
        public double AirSpeed;

        /// <summary>riseGravity 0 means "same as fallGravity" (data default). Any other non-positive or non-finite value is rejected.</summary>
        public static bool TryCreate(double apexMeters, double flatDistanceMeters, double riseGravity, double fallGravity, double maxFallSpeed, HopRecovery recovery, double hopCapacityJumps, out JumpConfig cfg, out string error)
        {
            cfg = new JumpConfig();
            error = Validate(apexMeters, flatDistanceMeters, riseGravity, fallGravity, maxFallSpeed, hopCapacityJumps);
            if (error != null)
            { return false; }
            double rise = riseGravity == 0.0 ? fallGravity : riseGravity;
            cfg.ApexMeters = apexMeters;
            cfg.FlatDistanceMeters = flatDistanceMeters;
            cfg.RiseGravity = rise;
            cfg.FallGravity = fallGravity;
            cfg.MaxFallSpeed = maxFallSpeed;
            cfg.Recovery = recovery;
            cfg.HopCapacityJumps = hopCapacityJumps;
            cfg.Vy0 = Math.Sqrt(2.0 * rise * apexMeters);
            cfg.RiseTime0 = cfg.Vy0 / rise;
            cfg.FallTime0 = JumpPhysics.FallTimeForDrop(apexMeters, fallGravity, maxFallSpeed);
            cfg.AirTime0 = cfg.RiseTime0 + cfg.FallTime0;
            cfg.AirSpeed = flatDistanceMeters / cfg.AirTime0;
            return true;
        }

        public static JumpConfig Create(double apexMeters, double flatDistanceMeters, double riseGravity, double fallGravity, double maxFallSpeed, HopRecovery recovery, double hopCapacityJumps)
        {
            JumpConfig cfg;
            string error;
            if (!TryCreate(apexMeters, flatDistanceMeters, riseGravity, fallGravity, maxFallSpeed, recovery, hopCapacityJumps, out cfg, out error))
            {
                throw new ArgumentException(error);
            }
            return cfg;
        }

        private static string Validate(double apex, double distance, double rise, double fall, double maxFall, double capacity)
        {
            if (!Positive(apex))
            { return "jump apex must be a positive finite number of metres"; }
            if (!Positive(distance))
            { return "jump flat distance must be a positive finite number of metres"; }
            if (!Positive(fall))
            { return "fall gravity must be positive and finite"; }
            if (rise != 0.0 && !Positive(rise))
            { return "rise gravity must be 0 (same as fall gravity) or positive and finite"; }
            if (!Positive(maxFall))
            { return "max fall speed must be positive and finite"; }
            if (!(capacity >= 1.0) || double.IsInfinity(capacity))
            { return "hop capacity must be a finite number of full jumps, at least 1"; }
            return null;
        }

        private static bool Positive(double x)
        {
            return x > 0.0 && !double.IsInfinity(x);
        }
    }

    /// <summary>Take-off values, frozen for the whole flight (a capacity upgrade bought mid-air changes nothing until the next take-off).</summary>
    public struct JumpParams
    {
        public int Dir;
        public double LoadMul;
        public double Vx;
        public double Vy;
        public double RiseGravity;
        public double FallGravity;
        public double MaxFall;
        public double ApexTime;
        public double Apex;
        /// <summary>Flat-ground air time and distance (no terrain).</summary>
        public double AirTime;
        public double Distance;
        public bool Full;
        /// <summary>Walking speed with the load applied; 0 for planned jumps, which carry no hop debt.</summary>
        public double WalkEff;
        public double DebtAtTakeoff;
    }

    /// <summary>Grid view the jump needs: the Fit and Floor bits of NavGrid for the agent box (BodyW x BodyH nav cells).</summary>
    public interface IJumpProbe
    {
        int BodyW { get; }
        int BodyH { get; }
        NavFlags Flags(int nx, int ny);
    }

    /// <summary>Solid-cell predicate on nav cells. Wrap it in CellProbe to jump over any cell map without allocating.</summary>
    public interface ISolidCells
    {
        bool Solid(int nx, int ny);
    }

    /// <summary>Derives Fit and Floor exactly as NavGrid does (Support is never read by jumps and stays unset).</summary>
    public struct CellProbe<TCells> : IJumpProbe where TCells : struct, ISolidCells
    {
        public TCells Cells;
        private readonly int bodyW;
        private readonly int bodyH;

        public CellProbe(TCells cells, int bodyW, int bodyH)
        {
            Cells = cells;
            this.bodyW = bodyW;
            this.bodyH = bodyH;
        }

        public int BodyW
        {
            get { return bodyW; }
        }

        public int BodyH
        {
            get { return bodyH; }
        }

        public NavFlags Flags(int nx, int ny)
        {
            NavFlags f = NavFlags.Fit;
            for (int y = ny; y < ny + bodyH && f != NavFlags.None; y++)
            {
                for (int x = nx; x < nx + bodyW; x++)
                {
                    if (Cells.Solid(x, y))
                    {
                        f = NavFlags.None;
                        break;
                    }
                }
            }
            for (int x = nx; x < nx + bodyW; x++)
            {
                if (Cells.Solid(x, ny - 1))
                {
                    f |= NavFlags.Floor;
                    break;
                }
            }
            return f;
        }
    }

    /// <summary>The game probe: reads the live navigation grid.</summary>
    public struct NavJumpProbe : IJumpProbe
    {
        public readonly NavGrid Nav;

        public NavJumpProbe(NavGrid nav)
        {
            Nav = nav;
        }

        public int BodyW
        {
            get { return Nav.W; }
        }

        public int BodyH
        {
            get { return Nav.H; }
        }

        public NavFlags Flags(int nx, int ny)
        {
            return Nav.Flags(nx, ny);
        }
    }

    /// <summary>Flight state kept by the motor between sub-steps. Positions are always re-derived from the anchors.</summary>
    public struct JumpState
    {
        public JumpParams P;
        public double T;
        public double X;
        public double Y;
        public double StartX;
        public double StartY;
        public bool HitWall;
        public bool HitCeiling;
        public int Slides;
        public int Events;
        public bool Landed;
        public double LandTime;
        public double LandX;
        public double LandY;
        public int LandNx;
        public int LandNy;
        /// <summary>Support under the landing box, metres, capped at one nav cell (0.1 m).</summary>
        public double LandSupport;
        /// <summary>Hop debt right after landing; the motor stores ReadyAt = landing sim time + LandDebt.</summary>
        public double LandDebt;
        /// <summary>Part of the last Advance dt left after the landing instant (0..dt).</summary>
        public double Leftover;
        // Anchors in nav cells. They change only at grid events, never at sub-step boundaries, so results do not depend on dt.
        internal int W;
        internal int H;
        internal double V0;
        internal double Hu;
        internal double Ht;
        internal bool Moving;
        internal bool Blocked;
        internal double Ta;
        internal double Va;
        internal int CLo;
        internal int CHi;
        internal int RLo;
        internal int RHi;
        internal double VxC;
        internal double GuC;
        internal double GdC;
        internal double FC;
    }

    public struct JumpResult
    {
        public JumpStart Start;
        public bool Landed;
        public double LandX;
        public double LandY;
        public int LandNx;
        public int LandNy;
        public double AirTime;
        public double Dx;
        public double Dy;
        public bool HitWall;
        public bool HitCeiling;
        public int Slides;
        public int Events;
        public double LandSupport;
        public double Debt;
    }

    /// <summary>
    /// Pure jump and load model (WP4j, design Logs/Overhaul_v5/design/jump.md). No UnityEngine: the trajectory is analytic,
    /// the body box is swept over the 10 cm nav grid event by event (column/row crossings), and nothing allocates.
    /// </summary>
    public static class JumpPhysics
    {
        public const double LoadPenaltyStart = 0.5;
        public const double LoadPenaltyMax = 0.2;
        public const double HopSpeedCap = 1.3;
        public const double MinSupportMeters = 0.05;
        public const double TouchMeters = 1e-6;
        public const double TieSeconds = 1e-12;
        public const double DefaultApexMeters = 0.5;
        public const double DefaultFlatDistanceMeters = 2.0;
        public const double DefaultHopCapacityJumps = 2.0;
        private const double Cell = WorldConstants.NavCellMeters;
        private const double TouchCells = TouchMeters / Cell;
        private const double MinSupportCells = MinSupportMeters / Cell;
        private const double SupportEps = 1e-9;
        private const double FullEps = 1e-9;
        private const int MaxEventsPerCall = 1 << 16;
        private const int TopEnter = 1;
        private const int BottomLeave = 2;
        private const int BottomEnter = 3;
        private const int TopLeave = 4;
        private const int FrontEnter = 5;
        private const int BackLeave = 6;
        private const int Continue = 0;
        private const int Landing = 1;
        private const int Dropped = 2;

        // ------------------------------------------------------------------ load (spec 7.3)

        /// <summary>r = clamp01(grams / capacity). Empty or negative mass is 0; positive mass in a zero/negative capacity is full (the formula's limit).</summary>
        public static double LoadRatio(long grams, long capacityGrams)
        {
            if (grams <= 0)
            { return 0.0; }
            if (capacityGrams <= 0)
            { return 1.0; }
            return Math.Min(1.0, grams / (double)capacityGrams);
        }

        public static double LoadMultiplier(long grams, long capacityGrams)
        {
            return MultiplierOfRatio(LoadRatio(grams, capacityGrams));
        }

        /// <summary>m = 1 - 0.2 x clamp01((r - 0.5) / 0.5). NaN reads as an empty bag.</summary>
        public static double MultiplierOfRatio(double r)
        {
            if (!(r > LoadPenaltyStart))
            { return 1.0; }
            double k = (r - LoadPenaltyStart) / (1.0 - LoadPenaltyStart);
            if (k > 1.0)
            {
                k = 1.0;
            }
            return 1.0 - LoadPenaltyMax * k;
        }

        public static LoadClass ClassOf(long grams, long capacityGrams)
        {
            double r = LoadRatio(grams, capacityGrams);
            if (r <= 0.5)
            { return LoadClass.Light; }
            if (r <= 0.75)
            { return LoadClass.Medium; }
            return LoadClass.Heavy;
        }

        /// <summary>Lower bound of the band: 1.0 / 0.9 / 0.8.</summary>
        public static double ClassMultiplier(LoadClass c)
        {
            if (c == LoadClass.Light)
            { return 1.0; }
            if (c == LoadClass.Medium)
            { return MultiplierOfRatio(0.75); }
            return MultiplierOfRatio(1.0);
        }

        // ------------------------------------------------------------------ take-off parameters

        /// <summary>Full-power jump to the right with no hop debt.</summary>
        public static JumpParams Make(double walkBase, double loadMul, in JumpConfig cfg)
        {
            return Make(walkBase, loadMul, 1, true, in cfg);
        }

        /// <summary>
        /// walkBase is the upgraded walking speed before the load penalty; loadMul is applied here exactly once, to vx and vy.
        /// full: vx = m x max(walkBase, AirSpeed). Short: vx = m x walkBase.
        /// </summary>
        public static JumpParams Make(double walkBase, double loadMul, int dir, bool full, in JumpConfig cfg)
        {
            double m = ClampLoad(loadMul);
            double wb = SafeSpeed(walkBase);
            double vx = m * (full ? Math.Max(wb, cfg.AirSpeed) : wb);
            return Build(m, dir, vx, m * wb, full, 0.0, in cfg);
        }

        /// <summary>Take-off under the hop rule; debtSeconds is the agent's hop debt at take-off (max(0, ReadyAt - now)).</summary>
        public static JumpParams MakeForDebt(double walkBase, double loadMul, int dir, double debtSeconds, in JumpConfig cfg)
        {
            return MakeForDebt(walkBase, loadMul, dir, debtSeconds, true, in cfg);
        }

        /// <summary>
        /// loadSlowsWalk false (workers, RC-2): the agent walks at walkBase whatever it carries, so the hop rule's walking
        /// speed is walkBase; the load still shortens the jump itself (vx and vy).
        /// </summary>
        public static JumpParams MakeForDebt(double walkBase, double loadMul, int dir, double debtSeconds, bool loadSlowsWalk, in JumpConfig cfg)
        {
            double m = ClampLoad(loadMul);
            double wb = SafeSpeed(walkBase);
            double w = loadSlowsWalk ? m * wb : wb;
            double vFull = m * Math.Max(wb, cfg.AirSpeed);
            double debt = debtSeconds > 0.0 ? debtSeconds : 0.0;
            double q = BudgetJumps(w, vFull, m, debt, in cfg);
            bool full = q >= 1.0 - FullEps;
            double vx = vFull;
            if (!full)
            {
                vx = cfg.Recovery == HopRecovery.Continuous ? Math.Max(w, HopSpeedCap * w + (vFull - HopSpeedCap * w) * q) : w;
            }
            return Build(m, dir, vx, w, full, debt, in cfg);
        }

        /// <summary>Planned AI jump of a load band: full power at the band's lower bound, independent of walking speed.</summary>
        public static JumpParams MakePlanned(LoadClass c, int dir, in JumpConfig cfg)
        {
            double m = ClassMultiplier(c);
            return Build(m, dir, m * cfg.AirSpeed, 0.0, true, 0.0, in cfg);
        }

        private static JumpParams Build(double m, int dir, double vx, double walkEff, bool full, double debt, in JumpConfig cfg)
        {
            JumpParams p = new JumpParams();
            p.Dir = dir > 0 ? 1 : (dir < 0 ? -1 : 0);
            p.LoadMul = m;
            p.Vx = vx;
            p.Vy = m * cfg.Vy0;
            p.RiseGravity = cfg.RiseGravity;
            p.FallGravity = cfg.FallGravity;
            p.MaxFall = cfg.MaxFallSpeed;
            p.ApexTime = p.Vy / p.RiseGravity;
            p.Apex = p.Vy * p.Vy / (2.0 * p.RiseGravity);
            p.AirTime = p.ApexTime + FallTimeForDrop(p.Apex, p.FallGravity, p.MaxFall);
            p.Distance = vx * p.AirTime;
            p.Full = full;
            p.WalkEff = walkEff;
            p.DebtAtTakeoff = debt;
            return p;
        }

        private static double ClampLoad(double m)
        {
            if (!(m >= 1.0 - LoadPenaltyMax))
            {
                // NaN reads as an empty bag; anything below the 100 % multiplier is the 100 % multiplier.
                return double.IsNaN(m) ? 1.0 : 1.0 - LoadPenaltyMax;
            }
            return m > 1.0 ? 1.0 : m;
        }

        private static double SafeSpeed(double v)
        {
            return v > 0.0 && !double.IsInfinity(v) ? v : 0.0;
        }

        // ------------------------------------------------------------------ free flight

        /// <summary>Free-flight displacement (no terrain), apex form with the fall-speed cap.</summary>
        public static void PositionAt(in JumpParams p, double t, out double dx, out double dy)
        {
            if (!(t > 0.0))
            {
                dx = 0.0;
                dy = 0.0;
                return;
            }
            dx = p.Dir * p.Vx * t;
            if (t <= p.ApexTime)
            {
                double d = p.ApexTime - t;
                dy = p.Apex - 0.5 * p.RiseGravity * d * d;
                return;
            }
            dy = p.Apex - FallDrop(t - p.ApexTime, p.FallGravity, p.MaxFall);
        }

        /// <summary>Rising-branch time at height dy above take-off; +inf when the jump never gets there.</summary>
        public static double RiseTimeTo(in JumpParams p, double dy)
        {
            if (dy > p.Apex || dy < 0.0)
            { return double.PositiveInfinity; }
            return p.ApexTime - Math.Sqrt(2.0 * (p.Apex - dy) / p.RiseGravity);
        }

        /// <summary>Falling-branch time at height dy above take-off (dy may be negative); +inf above the apex.</summary>
        public static double FallTimeTo(in JumpParams p, double dy)
        {
            if (dy > p.Apex)
            { return double.PositiveInfinity; }
            return p.ApexTime + FallTimeForDrop(p.Apex - dy, p.FallGravity, p.MaxFall);
        }

        internal static double FallDrop(double d, double g, double cap)
        {
            double tc = cap / g;
            if (d <= tc)
            { return 0.5 * g * d * d; }
            return 0.5 * cap * tc + cap * (d - tc);
        }

        internal static double FallTimeForDrop(double drop, double g, double cap)
        {
            if (!(drop > 0.0))
            { return 0.0; }
            double dc = 0.5 * cap * cap / g;
            if (drop <= dc)
            { return Math.Sqrt(2.0 * drop / g); }
            return cap / g + (drop - dc) / cap;
        }

        // ------------------------------------------------------------------ hop recovery (ledger N17)

        /// <summary>(|dx| - 1.3 w T) / (0.3 w): walking seconds that pay back a jump's distance above 1.3 x walk. Negative = credit.</summary>
        public static double ExcessSeconds(double dx, double airTime, double walkEff)
        {
            if (!(walkEff > 0.0))
            { return 0.0; }
            return (Math.Abs(dx) - HopSpeedCap * walkEff * airTime) / ((HopSpeedCap - 1.0) * walkEff);
        }

        /// <summary>Debt one jump adds when it starts from zero debt.</summary>
        public static double RecoverySeconds(double dx, double airTime, double walkEff)
        {
            return Math.Max(0.0, ExcessSeconds(dx, airTime, walkEff));
        }

        /// <summary>
        /// Debt right after landing. The flight is already credited at 1.3 x walk inside ExcessSeconds, so the debt must not
        /// also decay during the flight (that would credit flight time twice and break the 1.3 x bound).
        /// </summary>
        public static double DebtAfterLanding(in JumpParams p, double dx, double airTime)
        {
            return Math.Max(0.0, p.DebtAtTakeoff + ExcessSeconds(dx, airTime, p.WalkEff));
        }

        /// <summary>Recovery of one flat full jump for this agent and load (0 when full speed is within 1.3 x walk).</summary>
        public static double FullJumpRecoverySeconds(double walkBase, double loadMul, in JumpConfig cfg)
        {
            double m = ClampLoad(loadMul);
            double wb = SafeSpeed(walkBase);
            return FullRecovery(m * wb, m * Math.Max(wb, cfg.AirSpeed), FlatAirTime(m * cfg.Vy0, in cfg));
        }

        /// <summary>Hop budget in full jumps (capacity minus debt / one full recovery). At or above 1 the next jump is full.</summary>
        public static double HopBudgetJumps(double walkBase, double loadMul, double debtSeconds, in JumpConfig cfg)
        {
            double m = ClampLoad(loadMul);
            double wb = SafeSpeed(walkBase);
            return BudgetJumps(m * wb, m * Math.Max(wb, cfg.AirSpeed), m, debtSeconds > 0.0 ? debtSeconds : 0.0, in cfg);
        }

        private static double BudgetJumps(double w, double vFull, double m, double debt, in JumpConfig cfg)
        {
            double rFull = FullRecovery(w, vFull, FlatAirTime(m * cfg.Vy0, in cfg));
            if (!(rFull > 0.0))
            { return cfg.HopCapacityJumps; }
            return cfg.HopCapacityJumps - debt / rFull;
        }

        private static double FullRecovery(double w, double vFull, double airTime)
        {
            if (!(w > 0.0))
            { return 0.0; }
            return Math.Max(0.0, (vFull - HopSpeedCap * w) * airTime / ((HopSpeedCap - 1.0) * w));
        }

        private static double FlatAirTime(double vy, in JumpConfig cfg)
        {
            return vy / cfg.RiseGravity + FallTimeForDrop(vy * vy / (2.0 * cfg.RiseGravity), cfg.FallGravity, cfg.MaxFallSpeed);
        }

        // ------------------------------------------------------------------ grid sweep

        /// <summary>Support under a standing box in metres, capped at one nav cell; 0 when the foot is not on a row boundary.</summary>
        public static double GroundSupport<TProbe>(ref TProbe probe, double footX, double footY) where TProbe : struct, IJumpProbe
        {
            int bw = probe.BodyW;
            double v = footY / Cell;
            double rv = Math.Round(v);
            if (!(Math.Abs(v - rv) <= TouchCells))
            { return 0.0; }
            double u = SnapU(footX / Cell - bw * 0.5);
            if (!(Math.Abs(u) < 1e9))
            { return 0.0; }
            int cLo = (int)Math.Floor(u + TouchCells);
            bool two = (int)Math.Ceiling(u + bw - TouchCells) - cLo > bw;
            return Math.Min(1.0, SupportCells(ref probe, u, cLo, (int)rv, two)) * Cell;
        }

        /// <summary>Take-off checks (aligned foot, box fits, support at least 5 cm, row above the head open). The state is valid only when Started.</summary>
        public static JumpStart Begin<TProbe>(ref TProbe probe, double footX, double footY, in JumpParams p, out JumpState s) where TProbe : struct, IJumpProbe
        {
            return Begin(ref probe, footX, footY, in p, out s, false);
        }

        /// <summary>
        /// assumeSupport skips only the 5 cm support check (the player's coyote take-off, WP4a): alignment, fit and the row
        /// above the head are checked as always.
        /// </summary>
        public static JumpStart Begin<TProbe>(ref TProbe probe, double footX, double footY, in JumpParams p, out JumpState s, bool assumeSupport) where TProbe : struct, IJumpProbe
        {
            s = new JumpState();
            int bw = probe.BodyW;
            int bh = probe.BodyH;
            double v = footY / Cell;
            double rv = Math.Round(v);
            if (!(Math.Abs(v - rv) <= TouchCells))
            { return JumpStart.NotGrounded; }
            double u = SnapU(footX / Cell - bw * 0.5);
            if (!(Math.Abs(u) < 1e9) || !(Math.Abs(rv) < 1e9))
            { return JumpStart.NotGrounded; }
            int row = (int)rv;
            int cLo = (int)Math.Floor(u + TouchCells);
            int cHi = (int)Math.Ceiling(u + bw - TouchCells) - 1;
            bool two = cHi - cLo + 1 > bw;
            if (!FitSpan(ref probe, cLo, row, two))
            { return JumpStart.NoFit; }
            if (!assumeSupport && SupportCells(ref probe, u, cLo, row, two) + SupportEps < MinSupportCells)
            { return JumpStart.NotGrounded; }
            if (!FitSpan(ref probe, cLo, row + 1, two))
            { return JumpStart.NoHeadroom; }
            s.P = p;
            s.W = bw;
            s.H = bh;
            s.V0 = rv;
            s.Hu = u;
            s.Ht = 0.0;
            s.Moving = p.Dir != 0 && p.Vx > 0.0;
            s.VxC = p.Vx / Cell;
            s.GuC = p.RiseGravity / Cell;
            s.GdC = p.FallGravity / Cell;
            s.FC = p.MaxFall / Cell;
            double vyC = p.Vy / Cell;
            s.Ta = vyC / s.GuC;
            s.Va = rv + vyC * vyC / (2.0 * s.GuC);
            s.CLo = cLo;
            s.CHi = cHi;
            s.RLo = row;
            s.RHi = row + bh - 1;
            s.X = (u + bw * 0.5) * Cell;
            s.Y = rv * Cell;
            s.StartX = s.X;
            s.StartY = s.Y;
            return JumpStart.Started;
        }

        /// <summary>
        /// Open rows above a standing box, 0..maxRows (WP4a): the ceiling clearance is body height + 0.1 m x this. -1 when the
        /// foot is not on a row boundary or the box does not fit where it stands.
        /// </summary>
        public static int Headroom<TProbe>(ref TProbe probe, double footX, double footY, int maxRows) where TProbe : struct, IJumpProbe
        {
            int bw = probe.BodyW;
            double v = footY / Cell;
            double rv = Math.Round(v);
            if (!(Math.Abs(v - rv) <= TouchCells))
            { return -1; }
            double u = SnapU(footX / Cell - bw * 0.5);
            if (!(Math.Abs(u) < 1e9) || !(Math.Abs(rv) < 1e9))
            { return -1; }
            int row = (int)rv;
            int cLo = (int)Math.Floor(u + TouchCells);
            bool two = (int)Math.Ceiling(u + bw - TouchCells) - cLo > bw;
            if (!FitSpan(ref probe, cLo, row, two))
            { return -1; }
            int n = 0;
            while (n < maxRows && FitSpan(ref probe, cLo, row + n + 1, two))
            {
                n++;
            }
            return n;
        }

        /// <summary>
        /// Low-ceiling hop (WP4a, ledger D11 M6): when the apex would pass headroomMeters, vy and vx shrink by the same
        /// factor so the apex is exactly the headroom; the derived values follow the Build rules. Otherwise p unchanged.
        /// </summary>
        public static JumpParams LimitHeadroom(in JumpParams p, double headroomMeters)
        {
            JumpParams r = p;
            double room = headroomMeters > 0.0 ? headroomMeters : 0.0;
            if (!(p.Apex > room))
            { return r; }
            double k = Math.Sqrt(room / p.Apex);
            r.Vy = p.Vy * k;
            r.Vx = p.Vx * k;
            r.ApexTime = r.Vy / r.RiseGravity;
            r.Apex = r.Vy * r.Vy / (2.0 * r.RiseGravity);
            r.AirTime = r.ApexTime + FallTimeForDrop(r.Apex, r.FallGravity, r.MaxFall);
            r.Distance = r.Vx * r.AirTime;
            return r;
        }

        /// <summary>
        /// Processes every grid event in (T, T + dt] in time order, then reports the analytic position at T + dt.
        /// Embedded: terrain filled the box since the last call (foundation repair, bridge deck); the motor snaps as before.
        /// </summary>
        public static JumpStatus Advance<TProbe>(ref TProbe probe, ref JumpState s, double dt) where TProbe : struct, IJumpProbe
        {
            if (s.Landed)
            { return JumpStatus.Landed; }
            if (!(dt > 0.0))
            { return JumpStatus.Flying; }
            if (!FootprintOpen(ref probe, ref s))
            { return JumpStatus.Embedded; }
            return Run(ref probe, ref s, s.T + dt, double.NegativeInfinity, dt);
        }

        /// <summary>Begin + flight to the landing. Gives up (Landed false) once the feet would land more than maxDropMeters below take-off.</summary>
        public static void Trace<TProbe>(ref TProbe probe, double footX, double footY, in JumpParams p, double maxDropMeters, out JumpResult r) where TProbe : struct, IJumpProbe
        {
            r = new JumpResult();
            JumpState s;
            r.Start = Begin(ref probe, footX, footY, in p, out s);
            if (r.Start != JumpStart.Started)
            { return; }
            double drop = maxDropMeters > 0.0 ? maxDropMeters : 0.0;
            JumpStatus st = Run(ref probe, ref s, double.PositiveInfinity, s.V0 - drop / Cell, 0.0);
            r.Landed = st == JumpStatus.Landed;
            r.HitWall = s.HitWall;
            r.HitCeiling = s.HitCeiling;
            r.Slides = s.Slides;
            r.Events = s.Events;
            r.AirTime = s.T;
            r.Dx = s.X - s.StartX;
            r.Dy = s.Y - s.StartY;
            if (!r.Landed)
            { return; }
            r.LandX = s.LandX;
            r.LandY = s.LandY;
            r.LandNx = s.LandNx;
            r.LandNy = s.LandNy;
            r.AirTime = s.LandTime;
            r.LandSupport = s.LandSupport;
            r.Debt = s.LandDebt;
        }

        /// <summary>Every node between the two on row ny fits and has floor, i.e. they are joined by plain Walk moves.</summary>
        public static bool SameRowWalkable<TProbe>(ref TProbe probe, int ny, int nxA, int nxB) where TProbe : struct, IJumpProbe
        {
            int lo = Math.Min(nxA, nxB);
            int hi = Math.Max(nxA, nxB);
            for (int x = lo; x <= hi; x++)
            {
                NavFlags f = probe.Flags(x, ny);
                if ((f & NavFlags.Fit) == 0 || (f & NavFlags.Floor) == 0)
                { return false; }
            }
            return true;
        }

        /// <summary>
        /// Plan = execution check for an AI jump re-traced with the real load before take-off: it lands on the planned node,
        /// or on the same row where plain walking reaches the planned node.
        /// </summary>
        public static bool LandingMatchesPlan<TProbe>(ref TProbe probe, in JumpResult actual, int planNx, int planNy) where TProbe : struct, IJumpProbe
        {
            if (!actual.Landed || actual.LandNy != planNy)
            { return false; }
            if (actual.LandNx == planNx)
            { return true; }
            return SameRowWalkable(ref probe, planNy, actual.LandNx, planNx);
        }

        private static JumpStatus Run<TProbe>(ref TProbe probe, ref JumpState s, double tEnd, double minLandRow, double dt) where TProbe : struct, IJumpProbe
        {
            double now = s.T;
            int guard = 0;
            while (true)
            {
                double tv;
                int kv = NextVertical(ref s, now, out tv);
                double th;
                int kh = NextHorizontal(ref s, now, out th);
                // Simultaneous events resolve vertically first (design 5.3): a corner cell becomes a wall stop, not a refused jump.
                bool vertical = tv <= th + TieSeconds;
                double te = vertical ? tv : th;
                if (te > tEnd)
                { break; }
                if (++guard > MaxEventsPerCall)
                {
                    // Cannot happen with finite speeds; a safety net that hands the agent back to the motor's snap.
                    return JumpStatus.Embedded;
                }
                s.Events++;
                now = te;
                if (!vertical)
                {
                    Horizontal(ref probe, ref s, kh, te);
                    continue;
                }
                int outcome = Vertical(ref probe, ref s, kv, te, minLandRow);
                if (outcome == Landing)
                {
                    s.T = te;
                    double left = tEnd - te;
                    s.Leftover = left < 0.0 ? 0.0 : (left > dt ? dt : left);
                    return JumpStatus.Landed;
                }
                if (outcome == Dropped)
                {
                    s.T = te;
                    SetPosition(ref s, te);
                    return JumpStatus.Flying;
                }
            }
            s.T = tEnd;
            SetPosition(ref s, tEnd);
            return JumpStatus.Flying;
        }

        private static int NextVertical(ref JumpState s, double now, out double t)
        {
            if (now < s.Ta)
            {
                // Rising: the head enters a row only if the apex clears it by more than the touch tolerance.
                double topTarget = s.RHi + 1 - s.H;
                double tTop = double.PositiveInfinity;
                if (s.Va > topTarget + TouchCells)
                {
                    tTop = RiseTimeCells(ref s, topTarget);
                }
                double bottomTarget = s.RLo + 1;
                double tBottom = double.PositiveInfinity;
                if (s.Va >= bottomTarget - TouchCells)
                {
                    tBottom = s.Va >= bottomTarget ? RiseTimeCells(ref s, bottomTarget) : s.Ta;
                }
                if (tTop <= tBottom + TieSeconds && tTop < double.PositiveInfinity)
                {
                    t = Math.Max(now, tTop);
                    return TopEnter;
                }
                if (tBottom < double.PositiveInfinity)
                {
                    t = Math.Max(now, tBottom);
                    return BottomLeave;
                }
            }
            double tB = FallTimeCells(ref s, s.RLo);
            double tT = FallTimeCells(ref s, s.RHi - s.H);
            if (tB <= tT + TieSeconds)
            {
                t = Math.Max(now, tB);
                return BottomEnter;
            }
            t = Math.Max(now, tT);
            return TopLeave;
        }

        private static int NextHorizontal(ref JumpState s, double now, out double t)
        {
            t = double.PositiveInfinity;
            if (!s.Moving)
            { return 0; }
            double enter = s.P.Dir > 0 ? s.CHi + 1 - s.W : s.CLo;
            double leave = s.P.Dir > 0 ? s.CLo + 1 : s.CHi - s.W;
            double te = HorizontalTime(ref s, enter);
            double tl = HorizontalTime(ref s, leave);
            // Leaving first keeps the footprint at most W + 1 columns when the front enters a new one.
            if (tl <= te + TieSeconds)
            {
                t = Math.Max(now, tl);
                return BackLeave;
            }
            t = Math.Max(now, te);
            return FrontEnter;
        }

        private static double HorizontalTime(ref JumpState s, double targetU)
        {
            double dist = (targetU - s.Hu) * s.P.Dir;
            return s.Ht + (dist > 0.0 ? dist : 0.0) / s.VxC;
        }

        private static int Vertical<TProbe>(ref TProbe probe, ref JumpState s, int kind, double t, double minLandRow) where TProbe : struct, IJumpProbe
        {
            bool twoCols = s.CHi - s.CLo + 1 > s.W;
            if (kind == TopEnter)
            {
                int r = s.RHi + 1;
                if (FitSpan(ref probe, s.CLo, r - s.H + 1, twoCols))
                {
                    s.RHi = r;
                    return Continue;
                }
                // Head contact at the exact boundary: the fall restarts from rest there (vy = 0), horizontal motion untouched.
                s.HitCeiling = true;
                s.Ta = t;
                s.Va = r - s.H;
                return Continue;
            }
            if (kind == BottomLeave)
            {
                s.RLo++;
                TryResume(ref probe, ref s, t);
                return Continue;
            }
            if (kind == TopLeave)
            {
                s.RHi--;
                TryResume(ref probe, ref s, t);
                return Continue;
            }
            int b = s.RLo;
            if (b < minLandRow - 1e-9)
            { return Dropped; }
            bool left = (probe.Flags(s.CLo, b) & NavFlags.Floor) != 0;
            bool right = twoCols && (probe.Flags(s.CLo + 1, b) & NavFlags.Floor) != 0;
            if (!left && !right)
            {
                s.RLo = b - 1;
                return Continue;
            }
            double u = UAt(ref s, t);
            double support = SupportOf(u, s.CLo, twoCols, left, right);
            if (support + SupportEps >= MinSupportCells)
            {
                Land(ref s, t, u, b, twoCols, left, right, support);
                return Landing;
            }
            // Less than 5 cm over a ledge: only one end column is solid. Push off it and keep falling.
            Slide(ref s, t, left);
            s.RLo = b - 1;
            return Continue;
        }

        private static void Horizontal<TProbe>(ref TProbe probe, ref JumpState s, int kind, double t) where TProbe : struct, IJumpProbe
        {
            if (kind == BackLeave)
            {
                if (s.P.Dir > 0)
                {
                    s.CLo++;
                }
                else
                {
                    s.CHi--;
                }
                return;
            }
            bool twoRows = s.RHi - s.RLo + 1 > s.H;
            int node = s.P.Dir > 0 ? s.CHi + 2 - s.W : s.CLo - 1;
            if (FitRows(ref probe, node, s.RLo, twoRows))
            {
                if (s.P.Dir > 0)
                {
                    s.CHi++;
                }
                else
                {
                    s.CLo--;
                }
                return;
            }
            // Wall: stop at the boundary and keep falling; never hang on it in the air (N4).
            s.HitWall = true;
            s.Moving = false;
            s.Blocked = true;
            s.Hu = s.P.Dir > 0 ? s.CHi + 1 - s.W : s.CLo;
            s.Ht = t;
        }

        /// <summary>After a wall stop, every row the box leaves may uncover the column ahead (stepping up onto a ledge).</summary>
        private static void TryResume<TProbe>(ref TProbe probe, ref JumpState s, double t) where TProbe : struct, IJumpProbe
        {
            if (!s.Blocked)
            { return; }
            bool twoRows = s.RHi - s.RLo + 1 > s.H;
            int node = s.P.Dir > 0 ? s.CHi + 2 - s.W : s.CLo - 1;
            if (!FitRows(ref probe, node, s.RLo, twoRows))
            { return; }
            s.Blocked = false;
            s.Moving = true;
            s.Ht = t;
        }

        private static void Slide(ref JumpState s, double t, bool solidLeft)
        {
            double nu;
            if (solidLeft)
            {
                nu = s.CLo + 1;
                s.CLo++;
            }
            else
            {
                nu = s.CHi - s.W;
                s.CHi--;
            }
            s.Slides++;
            s.Hu = nu;
            s.Ht = t;
            bool front = (s.P.Dir > 0 && !solidLeft) || (s.P.Dir < 0 && solidLeft);
            if (front && s.Moving)
            {
                s.Moving = false;
                s.Blocked = true;
                s.HitWall = true;
            }
        }

        private static void Land(ref JumpState s, double t, double u, int b, bool twoCols, bool left, bool right, double support)
        {
            s.Landed = true;
            s.LandTime = t;
            s.LandNy = b;
            s.LandNx = twoCols ? PickNode(u, s.CLo, left, right, s.P.Dir) : s.CLo;
            s.LandX = (u + s.W * 0.5) * Cell;
            s.LandY = b * Cell;
            s.LandSupport = Math.Min(1.0, support) * Cell;
            s.LandDebt = DebtAfterLanding(in s.P, s.LandX - s.StartX, t);
            s.X = s.LandX;
            s.Y = s.LandY;
        }

        /// <summary>Of the two nodes under a misaligned box, the floored one nearest the box; ties go to the travel side. X is not snapped (N4).</summary>
        private static int PickNode(double u, int cLo, bool left, bool right, int dir)
        {
            if (!right)
            { return cLo; }
            if (!left)
            { return cLo + 1; }
            double dl = u - cLo;
            double dr = cLo + 1 - u;
            if (dl < dr)
            { return cLo; }
            if (dr < dl)
            { return cLo + 1; }
            return dir > 0 ? cLo + 1 : cLo;
        }

        private static void SetPosition(ref JumpState s, double t)
        {
            s.X = (UAt(ref s, t) + s.W * 0.5) * Cell;
            s.Y = VAt(ref s, t) * Cell;
        }

        private static double UAt(ref JumpState s, double t)
        {
            if (!s.Moving)
            { return s.Hu; }
            double d = t - s.Ht;
            return s.Hu + s.P.Dir * s.VxC * (d > 0.0 ? d : 0.0);
        }

        private static double VAt(ref JumpState s, double t)
        {
            if (t <= s.Ta)
            {
                double d = s.Ta - t;
                return s.Va - 0.5 * s.GuC * d * d;
            }
            return s.Va - FallDrop(t - s.Ta, s.GdC, s.FC);
        }

        private static double RiseTimeCells(ref JumpState s, double target)
        {
            double drop = s.Va - target;
            return s.Ta - Math.Sqrt(2.0 * (drop > 0.0 ? drop : 0.0) / s.GuC);
        }

        private static double FallTimeCells(ref JumpState s, double target)
        {
            return s.Ta + FallTimeForDrop(s.Va - target, s.GdC, s.FC);
        }

        private static double SnapU(double u)
        {
            double r = Math.Round(u);
            return Math.Abs(u - r) <= TouchCells ? r : u;
        }

        private static bool FitSpan<TProbe>(ref TProbe probe, int cLo, int row, bool twoCols) where TProbe : struct, IJumpProbe
        {
            if ((probe.Flags(cLo, row) & NavFlags.Fit) == 0)
            { return false; }
            return !twoCols || (probe.Flags(cLo + 1, row) & NavFlags.Fit) != 0;
        }

        private static bool FitRows<TProbe>(ref TProbe probe, int node, int rLo, bool twoRows) where TProbe : struct, IJumpProbe
        {
            if ((probe.Flags(node, rLo) & NavFlags.Fit) == 0)
            { return false; }
            return !twoRows || (probe.Flags(node, rLo + 1) & NavFlags.Fit) != 0;
        }

        private static bool FootprintOpen<TProbe>(ref TProbe probe, ref JumpState s) where TProbe : struct, IJumpProbe
        {
            bool twoCols = s.CHi - s.CLo + 1 > s.W;
            bool twoRows = s.RHi - s.RLo + 1 > s.H;
            if (!FitSpan(ref probe, s.CLo, s.RLo, twoCols))
            { return false; }
            return !twoRows || FitSpan(ref probe, s.CLo, s.RLo + 1, twoCols);
        }

        private static double SupportCells<TProbe>(ref TProbe probe, double u, int cLo, int row, bool twoCols) where TProbe : struct, IJumpProbe
        {
            bool left = (probe.Flags(cLo, row) & NavFlags.Floor) != 0;
            bool right = twoCols && (probe.Flags(cLo + 1, row) & NavFlags.Floor) != 0;
            return SupportOf(u, cLo, twoCols, left, right);
        }

        /// <summary>
        /// Support in cells from the two Floor bits (design 5.4), capped at 1: both bits mean an inner column or both ends are
        /// solid (at least one cell); one bit on a misaligned box means only that end column is solid.
        /// </summary>
        private static double SupportOf(double u, int cLo, bool twoCols, bool left, bool right)
        {
            if (!twoCols)
            { return left ? 1.0 : 0.0; }
            if (left && right)
            { return 1.0; }
            if (left)
            { return cLo + 1 - u; }
            if (right)
            { return u - cLo; }
            return 0.0;
        }
    }
}
