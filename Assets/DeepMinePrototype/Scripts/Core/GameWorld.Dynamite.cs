using System;
using System.Collections.Generic;

namespace DeepMine
{
    /// <summary>A stick in the air: flies on a parabola, goes off where it meets ground or when its fuse is out.</summary>
    public sealed class Dynamite
    {
        public int Id;
        public Agent Thrower;
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public float Fuse;
        /// <summary>Seconds it is still in the thrower's hand (the wind-up): it goes where the hand goes and the fuse waits.</summary>
        public float Held;
        public bool Resting;
    }

    /// <summary>
    /// Automatic mining. Direct pick hits earn a limited burst in a continuous mine.
    /// Previously launched actions keep their normal terrain, hazard and payment rules.
    /// </summary>
    public sealed partial class GameWorld
    {
        public readonly List<Dynamite> Dynamites = new List<Dynamite>();
        private int nextDynamiteId = 1;
        private StrikeResult blastResult;
        /// <summary>A stick went off at (x, y) metres with this radius (m): for the picture and the sound.</summary>
        public event Action<double, double, float> DynamiteBlast;
        public event Action<double, double, SaleReceipt> AutoMiningPaid;
        public int DynamiteBlasts;
        public const float ThrowHoldSeconds = 0.27f;
        private const double ThrowArmMeters = 0.25;
        public const int AutoMiningWindowSeconds = 60;
        public const int AutoMiningChargeHits = 24;
        public int AutoMiningCharge { get; private set; }
        private double dynamiteElapsed, autoMiningWindow;

        public bool AutoDynamiteUnlocked => stage != null && Upgrades.Level("player.dynamite") > 0;
        public float DynamiteIntervalSeconds => EquippedInterval(UpgradeOr("player.dynamiteInterval", 18f));
        public float DynamiteRadiusMeters => EquippedRadius(UpgradeOr("player.dynamiteRadius",
            stage != null ? (float)(stage.dynamiteRadiusCells * WorldConstants.CellSize) : 0f));
        public float AutoMiningTimeLeft => AutoDynamiteUnlocked ? (float)autoMiningWindow : 0f;
        public float DynamiteRemainingSeconds => AutoDynamiteUnlocked
            ? (float)Math.Max(0.0, DynamiteIntervalSeconds - dynamiteElapsed) : 0f;

        private void ResetAutoDynamite(bool departing = false)
        {
            Dynamites.Clear();
            AutoMiningCharge = 0;
            dynamiteElapsed = 0.0;
            autoMiningWindow = departing && !ContinuousMining ? AutoMiningWindowSeconds : 0.0;
        }

        // Only completed hand strikes count. Worker output, bonus cells and
        // automatic payments never feed the next burst or extend a running one.
        private void ChargeAutoMining(Agent a, StrikeResult r)
        {
            if (!ContinuousMining || a != Player || r == null || r.Removed <= 0 ||
                a.ToolId != "pickaxe" || Player.Current?.Automatic == true ||
                StagePhase != StagePhase.Running || a.StageOut || a.StageHidden ||
                autoMiningWindow > 0.0 || !AutoDynamiteUnlocked) return;
            if (++AutoMiningCharge < AutoMiningChargeHits) return;
            AutoMiningCharge = 0;
            dynamiteElapsed = 0.0;
            autoMiningWindow = AutoMiningWindowSeconds;
        }

        internal void RestoreAutoMining(int hits, double seconds, double elapsed)
        {
            if (!ContinuousMining) return;
            autoMiningWindow = !double.IsNaN(seconds) && !double.IsInfinity(seconds)
                ? Math.Max(0.0, Math.Min(AutoMiningWindowSeconds, seconds)) : 0.0;
            AutoMiningCharge = autoMiningWindow > 0.0 ? 0 : Math.Max(0, Math.Min(AutoMiningChargeHits - 1, hits));
            dynamiteElapsed = autoMiningWindow > 0.0 && !double.IsNaN(elapsed) && !double.IsInfinity(elapsed)
                ? Math.Max(0.0, Math.Min(DynamiteIntervalSeconds, elapsed)) : 0.0;
        }

        // Only simulation seconds advance this clock. A full bag holds one ready use,
        // never a backlog. A throw in progress still finishes if the last swing filled it.
        private void TickAutoDynamite(float dt)
        {
            if (autoMiningWindow <= 0.0) return;
            // Keep both counters paused off site. Committed actions are
            // advanced separately until their payment has settled.
            if (ContinuousMining && (StagePhase != StagePhase.Running ||
                Player.StageOut || Player.StageHidden || stageEndAsked)) return;
            double activeStep = Math.Min(autoMiningWindow, dt);
            autoMiningWindow = Math.Max(0.0, autoMiningWindow - dt);
            if (stageEndAsked) return;
            if (!AutoDynamiteUnlocked)
            {
                dynamiteElapsed = 0;
                return;
            }
            double period = DynamiteIntervalSeconds;
            // An office upgrade may have shortened the interval while paused.
            // Keep at most one ready use, matching the save/load path.
            double elapsed = Math.Min(dynamiteElapsed, period) + activeStep;
            // Expiry discards both partial and primed throws, including one
            // blocked by a full pack. An existing in-flight action still lands.
            bool ready = elapsed + 1e-6 >= period && Player.CanStartMining && Dynamites.Count == 0;
            if (autoMiningWindow <= 1e-6)
            {
                autoMiningWindow = 0.0;
                dynamiteElapsed = 0.0;
            }
            else dynamiteElapsed = ready ? Math.Max(0.0, elapsed - period) : Math.Min(period, elapsed);
            if (!ready) return;

            // Follow the active dig when possible. Otherwise work the floor just
            // ahead of the player without taking focus or changing movement orders.
            WorldPoint origin = Player.ReachOrigin(this);
            double dx = Player.Motor.Facing;
            double dy = -0.7;
            if (Player.IsSwinging)
            {
                dx = (Player.SwingTargetX + 0.5) * WorldConstants.CellSize - origin.x;
                dy = Math.Min(-0.05, (Player.SwingTargetY + 0.5) * WorldConstants.CellSize - origin.y);
            }
            double len = Math.Sqrt(dx * dx + dy * dy);
            float dirX = (float)(dx / len), dirY = (float)(dy / len);
            var pending = new Dynamite
            {
                Thrower = Player,
                X = origin.x,
                Y = origin.y,
                Vx = dirX * stage.dynamiteThrowSpeed,
                Vy = dirY * stage.dynamiteThrowSpeed,
                Fuse = stage.dynamiteFuseSeconds,
                Held = ThrowHoldSeconds
            };
            // Automation must heed the same warning as a manual pick. Skip
            // this cycle, never bank it or cancel an already committed action.
            if (UnsafeAutoMining(pending, dt)) return;
            pending.Id = nextDynamiteId++;
            Player.Throws++;
            Player.ThrowDirX = dirX;
            Player.ThrowDirY = dirY;
            Dynamites.Add(pending);
        }

        private bool UnsafeAutoMining(Dynamite pending, float dt)
        {
            if (!Generator.MagmaEnabled || dt <= 0f) return false;
            dt = Math.Max(dt, 1f / 240f);
            var probe = new Dynamite { Thrower = pending.Thrower, Held = dt, Fuse = pending.Fuse,
                Vx = pending.Vx, Vy = pending.Vy };
            AdvanceDynamite(probe, dt);
            // Predict using the current pose and terrain only. The world can
            // still change during a committed action.
            while (!probe.Resting && probe.Fuse > 0f) AdvanceDynamite(probe, dt);
            return StageDigAim.OpensMagma(this, AutoMiningShape(probe, out _, out _));
        }

        private void AdvanceDynamite(Dynamite d, float dt)
        {
            if (d.Held > 0f)
            {
                d.Held -= dt;
                WorldPoint hand = d.Thrower.ReachOrigin(this);
                d.X = hand.x;
                d.Y = hand.y;
                if (d.Held <= 0f)
                {
                    // It leaves from the outstretched hand, not from the chest, unless a wall is that close.
                    double len = Math.Sqrt(d.Vx * d.Vx + d.Vy * d.Vy);
                    long wx;
                    long wy;
                    double wd;
                    if (len > 1e-6)
                    {
                        double ax = hand.x + d.Vx / len * ThrowArmMeters;
                        double ay = hand.y + d.Vy / len * ThrowArmMeters;
                        if (!TerrainQuery.Raycast(Terrain, hand.x, hand.y, ax, ay, ThrowArmMeters + 0.02, out wx, out wy, out wd))
                        {
                            d.X = ax;
                            d.Y = ay;
                        }
                    }
                }
                return;
            }
            d.Fuse -= dt;
            if (!d.Resting)
            {
                d.Vy -= Defs.Balance.gravity * dt;
                double nx = d.X + d.Vx * dt;
                double ny = d.Y + d.Vy * dt;
                long hx;
                long hy;
                double dist;
                double step = Math.Sqrt((nx - d.X) * (nx - d.X) + (ny - d.Y) * (ny - d.Y));
                if (step > 1e-6 && TerrainQuery.Raycast(Terrain, d.X, d.Y, nx, ny, step + 0.01, out hx, out hy, out dist))
                {
                    // It lies where it hit and goes off a moment later.
                    double t = Math.Max(0.0, (dist - 0.02) / step);
                    d.X += (nx - d.X) * t;
                    d.Y += (ny - d.Y) * t;
                    d.Resting = true;
                    d.Fuse = Math.Min(d.Fuse, 0.35f);
                }
                else
                {
                    d.X = nx;
                    d.Y = ny;
                }
            }
        }

        private MiningShape AutoMiningShape(Dynamite d, out long cx, out int radius)
        {
            cx = DMath.CellOfMeters(d.X);
            long cy = Math.Min(-1L, DMath.CellOfMeters(d.Y));
            int outline = (int)(((ulong)cx * 0x9E3779B97F4A7C15UL ^ (ulong)cy * 0xC2B2AE3D27D4EB4FUL) >> 60) + 1;
            radius = Math.Max(1, (int)Math.Round(DynamiteRadiusMeters * WorldConstants.CellsPerMeter));
            return MiningShape.Make(MiningShapeType.Blob, radius * 2, outline, cx, cy, 1f, 0f);
        }

        private void TickDynamite(float dt)
        {
            int live = Dynamites.Count;
            TickAutoDynamite(dt);
            // A new activation starts at the player's current pose on this tick.
            if (live == 0) return;
            for (int i = live - 1; i >= 0; i--)
            {
                Dynamite d = Dynamites[i];
                AdvanceDynamite(d, dt);
                if (d.Fuse <= 0f)
                {
                    Dynamites.RemoveAt(i);
                    Blast(d);
                }
            }
        }

        private void Blast(Dynamite d)
        {
            Agent a = d.Thrower;
            var shape = AutoMiningShape(d, out long cx, out int radius);
            if (blastResult == null)
            {
                blastResult = new StrikeResult(Defs.Materials.Count);
            }
            if (Mining.NeedsJob(shape))
            {
                // Scan upgraded footprints by chunk instead of sorting and caching every
                // cell of every irregular outline. Settle the whole impact in the same tick.
                MiningJob job = Mining.BeginJob(shape, a.Gate, null, blastResult, committed: true);
                Mining.StepJob(job, int.MaxValue);
            }
            else Mining.Strike(shape, a.Gate, null, blastResult, committed: true);
            if (blastResult.Removed > 0) RecordMiningDepth(cx, blastResult.MinCellY);
            NoteStageStrike(shape, blastResult);
            if (StageRules && blastResult.Removed > 0) OnColonyStrike(a, shape, blastResult);
            a.LifetimeCellsMined += blastResult.Removed;
            DynamiteBlasts++;
            if (blastResult.Removed > 0)
            {
                var paid = Sales.PayImpact(blastResult, SellMultiplierPermille);
                RecordMiningIncome(paid);
                AutoMiningPaid?.Invoke(d.X, d.Y, paid);
            }
            if (DynamiteBlast != null)
            {
                DynamiteBlast(d.X, d.Y, (float)(radius * WorldConstants.CellSize));
            }
        }
    }
}
