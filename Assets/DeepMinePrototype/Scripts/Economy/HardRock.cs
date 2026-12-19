using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>One worker's hard-rock swing account. Not saved: a load loses at most one swing's settlement.</summary>
    public struct HardSwing
    {
        /// <summary>Seconds owed to (+) or by (-) the next swings.</summary>
        public float Debt;
        /// <summary>What the open swing took out of Debt (handed back when it is cancelled before the blow).</summary>
        public float Taken;
        public float Base;
        public int Pred;
        public int LastActual;
        public int SpotX;
        public int SpotY;
        /// <summary>Planned and not settled yet.</summary>
        public bool Open;
    }

    /// <summary>What the crew.power row shows (a value type: read every UI refresh).</summary>
    public struct PowerRow
    {
        public const int Sale = 0;
        public const int Done = 3;
        public const int DepthLocked = 4;
        public const int LevelLocked = 5;
        public const int Marginal = 6;

        /// <summary>Sale (the sheet still decides affordable or not), Done, DepthLocked, LevelLocked or Marginal.</summary>
        public int State;
        /// <summary>Crew mining speed on the recent mix now and with the next level (permille, 1000 = x1).</summary>
        public int SpeedNowPermille;
        public int SpeedNextPermille;
        /// <summary>The ore the row shows (0 = none: never an ore the mine has not reached).</summary>
        public byte Material;
        public int NeedLevel;
        public float NeedDepthMeters;
    }

    /// <summary>
    /// crew.power as an efficiency (WP6u): a cell harder than the crew's power P takes a worker
    /// S = min(cap, 1000 + step x (hardness - P)) permille of a swing. Who may mine a cell is never decided here
    /// (MiningRights does that from the worker's level alone); this only prices cells a strike already removed.
    /// A swing's length is fixed when it starts (predicted S) and settled against what the blow really removed; the
    /// difference rides on the next swings, so time per cell is conserved and the animation never jumps.
    /// It also keeps the crew's recent mining mix and sells crew.power only while the next level would speed that up.
    /// </summary>
    public sealed class HardRockService : IUpgradeGate
    {
        public const string PowerId = "crew.power";
        private const double SnapshotEverySeconds = 60.0;

        /// <summary>Tests only: swings are planned as if no rock were hard (the allocation A/B of U15).</summary>
        public static bool Bypass;

        private readonly GameWorld w;
        private readonly int count;
        private readonly int[] hardness;
        private readonly byte[] tier;
        private readonly float[] firstDepth;
        private readonly int[] table;
        private int tableP = int.MinValue;
        private readonly long[] mined;
        private readonly long[] snap;
        private long minedTotal;
        private long snapTotal;
        private bool hasSnap;
        private double nextSnapAt;
        private readonly Dictionary<int, HardSwing> swings = new Dictionary<int, HardSwing>();
        private bool crewHooked;
        private int step = 500;
        private int cap = 4000;
        private int repay = 500;
        private int debtCap = 4000;
        private int sellMin = 10;
        private int sampleMin = 500;
        private int gateP = int.MinValue;
        private bool gateDirty = true;
        private bool forSale;
        private PowerRow row;
        private double rowCheckAt = double.MinValue;
        private int version;

        /// <summary>Worker swings planned (measurement).</summary>
        public long PlannedSwings;
        /// <summary>Seconds dropped because a worker's account hit the cap (measurement; 0 in a healthy run).</summary>
        public double ClippedSeconds;
        /// <summary>Sim times the sale opened and closed last (-1 = never; measurement).</summary>
        public double LastOpenedAt = -1.0;
        public double LastClosedAt = -1.0;

        public HardRockService(GameWorld world)
        {
            w = world;
            MaterialDatabase mats = w.Defs.Materials;
            count = mats.Count;
            hardness = new int[count];
            tier = new byte[count];
            firstDepth = new float[count];
            table = new int[count];
            mined = new long[count];
            snap = new long[count];
            ProgressionRules rules = w.Defs.Progression;
            for (int m = 0; m < count; m++)
            {
                MaterialDef d = mats.Get((byte)m);
                hardness[m] = d != null && m != WorldConstants.Air ? d.Hardness : 0;
                byte t = m == WorldConstants.Air || rules == null ? ProgressionRules.NeverTier : rules.TierOf((byte)m);
                // Tier 0 and NeverTier: nothing a worker mines (structures), so never part of the sale question.
                tier[m] = t == 0 ? ProgressionRules.NeverTier : t;
                firstDepth[m] = float.PositiveInfinity;
            }
            ReadFirstDepths(w.Defs.WorldGen, mats);
            w.Struck += OnStruck;
        }

        /// <summary>Balance values (BalanceData.workerHard*). The defaults are the same numbers.</summary>
        public void Configure(int stepPermille, int capPermille, int repayPermille, int debtCapPermille, int sellMinPermille, int sampleMinCells)
        {
            step = Math.Max(0, stepPermille);
            cap = Math.Max(1000, capPermille);
            repay = Math.Max(0, Math.Min(1000, repayPermille));
            debtCap = Math.Max(0, debtCapPermille);
            sellMin = Math.Max(1, sellMinPermille);
            sampleMin = Math.Max(1, sampleMinCells);
            tableP = int.MinValue;
            gateDirty = true;
        }

        private void ReadFirstDepths(WorldGenData gen, MaterialDatabase mats)
        {
            if (gen == null)
            { return; }
            byte id;
            if (gen.strata != null)
            {
                float top = 0f;
                for (int i = 0; i < gen.strata.Length; i++)
                {
                    if (mats.TryIdOf(gen.strata[i].material, out id) && id < count && top < firstDepth[id])
                    {
                        firstDepth[id] = top;
                    }
                    top = gen.strata[i].maxDepth;
                }
            }
            if (gen.deposits != null)
            {
                for (int i = 0; i < gen.deposits.Length; i++)
                {
                    if (mats.TryIdOf(gen.deposits[i].material, out id) && id < count && gen.deposits[i].minDepth < firstDepth[id])
                    {
                        firstDepth[id] = gen.deposits[i].minDepth;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ swing time

        /// <summary>Swing-time permille of a cell that is d hardness steps above the crew's power.</summary>
        public int PermilleFor(int d)
        {
            if (d <= 0 || step <= 0)
            { return 1000; }
            long s = 1000L + (long)step * d;
            return s > cap ? cap : (int)s;
        }

        private void EnsureTable(int power)
        {
            if (power == tableP)
            { return; }
            tableP = power;
            for (int m = 0; m < count; m++)
            {
                table[m] = m == WorldConstants.Air ? 1000 : PermilleFor(hardness[m] - power);
            }
        }

        /// <summary>The crew's power now: crew.power plus the crew tool's bonus.</summary>
        public int CrewPower
        {
            get { return w.CrewLegacyPower(); }
        }

        /// <summary>
        /// Swing-time permille of one cell of this material at the crew's power (1000 = x1). For weighting a job's value
        /// by value x 1000 / permille; never a reason to refuse a job (the sale of crew.power needs hard cells mined).
        /// </summary>
        public int PermilleOf(int materialId)
        {
            if (materialId <= 0 || materialId >= count)
            { return 1000; }
            return PermilleFor(hardness[materialId] - CrewPower);
        }

        /// <summary>Cell-weighted mean permille of a strike's removed cells at a power (1000 when nothing was removed).</summary>
        public int MeanPermille(long[] byMaterial, int power)
        {
            long n = 0;
            long sum = 0;
            int len = Math.Min(count, byMaterial.Length);
            for (int m = 1; m < len; m++)
            {
                long c = byMaterial[m];
                if (c > 0)
                {
                    n += c;
                    sum += c * PermilleFor(hardness[m] - power);
                }
            }
            return n > 0 ? (int)((sum + n / 2) / n) : 1000;
        }

        /// <summary>The length of the swing a worker starts now (the player's is returned unchanged).</summary>
        public float PlanSwing(Agent a, float baseDur, long tx, long ty)
        {
            if (w.ContinuousMining && !Bypass)
            {
                byte face = w.Terrain.GetMaterial(tx, ty);
                return w.ContinuousSwingSeconds(a, baseDur, face < count ? hardness[face] : 0);
            }
            if (a.IsPlayer || Bypass)
            { return baseDur; }
            PlannedSwings++;
            EnsureTable(a.Power);
            HardSwing h;
            if (!swings.TryGetValue(a.Id, out h) && !crewHooked && w.Crew != null)
            {
                // The crew is built after this service, so the hook waits for a worker's first swing (never on the hot path).
                crewHooked = true;
                w.Crew.WorkerDismissed += Forget;
            }
            if (h.Open)
            {
                // The last swing never reached a settlement (cancelled before the blow): hand back what it borrowed.
                h.Debt += h.Taken;
                h.Taken = 0f;
            }
            WorkerAgent wa = a as WorkerAgent;
            int pred;
            if (wa != null && h.LastActual > 0 && h.SpotX == wa.WorkNx && h.SpotY == wa.WorkNy)
            {
                // Same work spot: the last blow's real mix predicts better than the one aimed cell.
                pred = h.LastActual;
            }
            else
            {
                byte mat = w.Terrain.GetMaterial(tx, ty);
                pred = mat < count ? table[mat] : 1000;
            }
            float planned = pred == 1000 ? baseDur : baseDur * pred * 0.001f;
            float limit = planned * repay * 0.001f;
            float pay = h.Debt > limit ? limit : (h.Debt < -limit ? -limit : h.Debt);
            h.Debt -= pay;
            h.Taken = pay;
            h.Base = baseDur;
            h.Pred = pred;
            h.Open = true;
            swings[a.Id] = h;
            return pay == 0f ? planned : planned + pay;
        }

        /// <summary>The blow found nothing to hit: settle as soft ground, so the time planned for hard rock comes back.</summary>
        public void SettleNoStrike(Agent a)
        {
            if (a.IsPlayer || Bypass)
            { return; }
            Settle(a, 1000, false);
        }

        /// <summary>Settles the open swing against the permille the blow really cost (the Struck path; public for tests).</summary>
        public void SettleStrike(Agent a, int actualPermille)
        {
            Settle(a, actualPermille, true);
        }

        private void Settle(Agent a, int actual, bool struck)
        {
            HardSwing h;
            if (!swings.TryGetValue(a.Id, out h) || !h.Open)
            { return; }
            float limit = h.Base * debtCap * 0.001f;
            float d = h.Debt + h.Base * (actual - h.Pred) * 0.001f;
            if (d > limit)
            {
                ClippedSeconds += d - limit;
                d = limit;
            }
            else if (d < -limit)
            {
                ClippedSeconds += -limit - d;
                d = -limit;
            }
            h.Debt = d;
            h.Taken = 0f;
            h.Open = false;
            if (struck)
            {
                WorkerAgent wa = a as WorkerAgent;
                h.LastActual = actual;
                h.SpotX = wa != null ? wa.WorkNx : 0;
                h.SpotY = wa != null ? wa.WorkNy : 0;
            }
            swings[a.Id] = h;
        }

        /// <summary>Drops a worker's account once the worker has left the mine (Ids are never reused).</summary>
        public void Forget(WorkerAgent a)
        {
            if (a != null)
            {
                swings.Remove(a.Id);
            }
        }

        /// <summary>Accounts kept now (tests and measurement).</summary>
        public int Accounts
        {
            get { return swings.Count; }
        }

        /// <summary>A worker's account (tests and measurement).</summary>
        public HardSwing StateOf(Agent a)
        {
            HardSwing h;
            swings.TryGetValue(a.Id, out h);
            return h;
        }

        private void OnStruck(Agent a, MiningShape shape, StrikeResult r)
        {
            if (a.IsPlayer || r == null)
            { return; }
            EnsureTable(a.Power);
            long n = 0;
            long sum = 0;
            long[] by = r.ByMaterial;
            int len = Math.Min(count, by.Length);
            for (int m = 1; m < len; m++)
            {
                long c = by[m];
                if (c > 0)
                {
                    n += c;
                    sum += c * table[m];
                    mined[m] += c;
                }
            }
            minedTotal += n;
            if (!Bypass)
            {
                Settle(a, n > 0 ? (int)((sum + n / 2) / n) : 1000, true);
            }
            double now = w.Clock.SimTime;
            if (hasSnap ? now >= nextSnapAt : minedTotal >= sampleMin)
            {
                TakeSnapshot(now);
            }
        }

        // ------------------------------------------------------------------ recent mix and the sale

        /// <summary>Tests and replays: adds removed cells to the crew's recent mix as a strike would.</summary>
        public void AddMined(int materialId, long cells)
        {
            if (materialId <= 0 || materialId >= count || cells <= 0)
            { return; }
            mined[materialId] += cells;
            minedTotal += cells;
        }

        /// <summary>Tests and replays: takes the 60 s snapshot now.</summary>
        public void ForceSnapshot()
        {
            TakeSnapshot(w.Clock.SimTime);
        }

        /// <summary>Tests: forgets the mix. The sale's open or closed state stays until the next snapshot is judged.</summary>
        public void ClearMix()
        {
            Array.Clear(mined, 0, count);
            Array.Clear(snap, 0, count);
            minedTotal = 0;
            snapTotal = 0;
            hasSnap = false;
        }

        private void TakeSnapshot(double now)
        {
            long total = 0;
            long left = 0;
            for (int m = 0; m < count; m++)
            {
                long c = mined[m];
                snap[m] = c;
                total += c;
                // Old digging fades (x0.9 a minute, half-life about 6.6 minutes): the row follows where the crew works now.
                c = c * 9 / 10;
                mined[m] = c;
                left += c;
            }
            snapTotal = total;
            minedTotal = left;
            hasSnap = true;
            nextSnapAt = now + SnapshotEverySeconds;
            gateDirty = true;
        }

        /// <summary>Cells of a material in the last snapshot (tests and logs).</summary>
        public long SnapshotCells(int materialId)
        {
            return materialId > 0 && materialId < count ? snap[materialId] : 0;
        }

        private long MixSum(int power)
        {
            long sum = 0;
            for (int m = 1; m < count; m++)
            {
                if (snap[m] > 0)
                {
                    sum += snap[m] * PermilleFor(hardness[m] - power);
                }
            }
            return sum;
        }

        /// <summary>Mean swing permille of the crew's recent mix at power + extra (1000 while there is no sample).</summary>
        public int MixPermille(int extraPower)
        {
            if (snapTotal <= 0)
            { return 1000; }
            return (int)((MixSum(CrewPower + extraPower) + snapTotal / 2) / snapTotal);
        }

        /// <summary>Share of the recent mining time the next level removes (permille, as a double for the thresholds).</summary>
        public double NextLevelGainPermille
        {
            get
            {
                if (snapTotal <= 0)
                { return 0.0; }
                int p = CrewPower;
                long now = MixSum(p);
                return now > 0 ? 1000.0 * (1.0 - (double)MixSum(p + 1) / now) : 0.0;
            }
        }

        private void Refresh()
        {
            int p = CrewPower;
            if (p != gateP)
            {
                // A new level has to earn its own opening: the hysteresis only steadies one level's row.
                gateP = p;
                forSale = false;
                gateDirty = true;
            }
            if (!gateDirty)
            { return; }
            gateDirty = false;
            double g = NextLevelGainPermille;
            bool was = forSale;
            forSale = forSale ? g >= sellMin * 0.5 : g >= sellMin;
            if (forSale != was)
            {
                if (forSale)
                {
                    LastOpenedAt = w.Clock.SimTime;
                }
                else
                {
                    LastClosedAt = w.Clock.SimTime;
                }
            }
            BuildRow(p);
            version++;
        }

        /// <summary>The next crew.power level speeds up what the crew mines now by at least the sale threshold.</summary>
        public bool PowerForSale
        {
            get
            {
                Refresh();
                return forSale;
            }
        }

        public bool Locked(UpgradeDef d)
        {
            if (d == null || d.id != PowerId)
            { return false; }
            Refresh();
            return !forSale;
        }

        /// <summary>Changes whenever the row would read differently (snapshot, power, state, need): the UI's compare key.</summary>
        public int PowerRowVersion
        {
            get
            {
                GetPowerRow();
                return version;
            }
        }

        public PowerRow GetPowerRow()
        {
            Refresh();
            double now = w.Clock.SimTime;
            if (!forSale && (now >= rowCheckAt || now < rowCheckAt - 1.0))
            {
                // The crew's best tier and the depth reached move without a snapshot: look once a second.
                rowCheckAt = now + 1.0;
                PowerRow before = row;
                BuildRow(gateP);
                if (before.State != row.State || before.Material != row.Material || before.NeedLevel != row.NeedLevel || before.NeedDepthMeters != row.NeedDepthMeters)
                {
                    version++;
                }
            }
            return row;
        }

        private int BestCrewTier()
        {
            int best = 0;
            if (w.Crew == null)
            { return 0; }
            List<WorkerAgent> list = w.Crew.Workers;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].Dismissing && list[i].Tier > best)
                {
                    best = list[i].Tier;
                }
            }
            return best;
        }

        private void BuildRow(int p)
        {
            PowerRow r = new PowerRow();
            long sNow = snapTotal > 0 ? MixSum(p) : 0;
            long sNext = snapTotal > 0 ? MixSum(p + 1) : 0;
            r.SpeedNowPermille = sNow > 0 ? (int)(1000.0 * 1000.0 * snapTotal / sNow + 0.5) : 1000;
            r.SpeedNextPermille = sNext > 0 ? (int)(1000.0 * 1000.0 * snapTotal / sNext + 0.5) : 1000;
            // The hard ore that costs the recent mix the most time.
            long bestTime = 0;
            byte mixOre = 0;
            for (int m = 1; m < count; m++)
            {
                if (snap[m] > 0 && hardness[m] > p)
                {
                    long t = snap[m] * PermilleFor(hardness[m] - p);
                    if (t > bestTime)
                    {
                        bestTime = t;
                        mixOre = (byte)m;
                    }
                }
            }
            if (forSale)
            {
                r.State = PowerRow.Sale;
                r.Material = mixOre;
                row = r;
                return;
            }
            float reached = (float)(w.MaxMinedDepthCells * WorldConstants.CellSize);
            int crewTier = BestCrewTier();
            ProgressionRules rules = w.Defs.Progression;
            bool any = false;
            int soft = -1;
            int lvl = -1;
            float shallowest = float.PositiveInfinity;
            for (int m = 1; m < count; m++)
            {
                if (tier[m] == ProgressionRules.NeverTier || hardness[m] <= p || float.IsPositiveInfinity(firstDepth[m]))
                { continue; }
                any = true;
                if (firstDepth[m] < shallowest)
                {
                    shallowest = firstDepth[m];
                }
                if (firstDepth[m] > reached)
                { continue; }
                if (tier[m] <= crewTier)
                {
                    if (soft < 0 || hardness[m] < hardness[soft])
                    {
                        soft = m;
                    }
                }
                else if (lvl < 0 || tier[m] < tier[lvl] || (tier[m] == tier[lvl] && hardness[m] < hardness[lvl]))
                {
                    lvl = m;
                }
            }
            if (!any)
            {
                r.State = PowerRow.Done;
            }
            else if (soft >= 0)
            {
                // Reachable and allowed, but too little of it mined for the level to matter yet.
                r.State = PowerRow.Marginal;
                r.Material = mixOre != 0 ? mixOre : (byte)soft;
            }
            else if (lvl >= 0)
            {
                r.State = PowerRow.LevelLocked;
                r.Material = (byte)lvl;
                r.NeedLevel = rules != null ? rules.RequiredLevelOfTier(tier[lvl]) : 0;
            }
            else
            {
                // Every harder ore lies deeper than the mine: no icon, an ore not met yet is not shown.
                r.State = PowerRow.DepthLocked;
                r.NeedDepthMeters = shallowest;
            }
            row = r;
        }
    }
}
