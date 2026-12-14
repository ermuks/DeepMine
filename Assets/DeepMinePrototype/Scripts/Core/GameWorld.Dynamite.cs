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
    /// Stage rules: dynamite. Costs no stamina and harms nobody; it breaks what its thrower's strength breaks in a ragged
    /// circle, and what fits goes into the thrower's backpack (the rest of the rubble is gone).
    /// </summary>
    public sealed partial class GameWorld
    {
        public readonly List<Dynamite> Dynamites = new List<Dynamite>();
        private int nextDynamiteId = 1;
        private StrikeResult blastResult;
        private Backpack blastSpill;
        /// <summary>A stick went off at (x, y) metres with this radius (m): for the picture and the sound.</summary>
        public event Action<double, double, float> DynamiteBlast;
        public int DynamiteBlasts;
        /// <summary>The wind-up before a stick leaves the hand (seconds).</summary>
        /// <summary>How far ahead of the chest the throwing hand lets go (m).</summary>
        public const double ThrowArmMeters = 0.25;
        public const float ThrowHoldSeconds = 0.27f;

        /// <summary>The player throws one toward a point in the world. False: none left, or the dig is not on.</summary>
        public bool ThrowPlayerDynamite(double aimX, double aimY)
        {
            if (stage == null || StagePhase != StagePhase.Running || PlayerDynamite <= 0 || Player.StageOut)
            { return false; }
            WorldPoint o = Player.ReachOrigin(this);
            double vx;
            double vy;
            SolveThrow(o.x, o.y, aimX, aimY, Player.Motor.Facing, out vx, out vy);
            PlayerDynamite--;
            if (Math.Abs(vx) > 0.01)
            {
                Player.Motor.Facing = vx > 0 ? 1 : -1;
            }
            Launch(Player, vx, vy);
            return true;
        }

        /// <summary>
        /// The launch velocity of a stick thrown from the hand at (hx, hy) so that its flight passes through (aimX, aimY):
        /// the flatter of the two arcs at dynamiteThrowSpeed. A point out of that speed's reach gets the farthest arc toward
        /// it, which comes down short (the drawn flight shows where). The stick leaves from the end of the outstretched
        /// arm along its launch direction, so the arc is solved twice from there. The flight is stepped at 60 Hz with
        /// gravity first (TickDynamite), which runs g·dt·t/2 below the true parabola: the launch makes up for it.
        /// </summary>
        private void SolveThrow(double hx, double hy, double aimX, double aimY, int facing, out double vx, out double vy)
        {
            double v = stage.dynamiteThrowSpeed;
            double g = Defs.Balance.gravity;
            double ux = aimX - hx;
            double uy = aimY - hy;
            double len = Math.Sqrt(ux * ux + uy * uy);
            if (len < 1e-3)
            {
                ux = facing >= 0 ? 1.0 : -1.0;
                uy = 0.0;
            }
            else
            {
                ux /= len;
                uy /= len;
            }
            double side = ux >= 0.0 ? 1.0 : -1.0;
            for (int k = 0; k < 2; k++)
            {
                double rx = aimX - (hx + ux * ThrowArmMeters);
                double ry = aimY - (hy + uy * ThrowArmMeters);
                double ax = Math.Abs(rx);
                double angle;
                if (ax < 0.05)
                {
                    angle = ry >= 0.0 ? Math.PI * 0.5 : -Math.PI * 0.5;
                }
                else
                {
                    side = rx >= 0.0 ? 1.0 : -1.0;
                    double disc = v * v * v * v - g * (g * ax * ax + 2.0 * ry * v * v);
                    angle = disc >= 0.0 ? Math.Atan((v * v - Math.Sqrt(disc)) / (g * ax)) : (Math.Atan2(ry, ax) + Math.PI * 0.5) * 0.5;
                }
                ux = Math.Cos(angle) * side;
                uy = Math.Sin(angle);
            }
            vx = ux * v;
            vy = uy * v + g * PredictDt * 0.5;
        }

        /// <summary>The sim step the flight is solved and drawn for (s).</summary>
        private const double PredictDt = 1.0 / 60.0;

        /// <summary>Time between two points of a predicted flight (s): three sim steps at 60 Hz.</summary>
        public const double PredictStepSeconds = 0.05;

        /// <summary>
        /// Where a stick my miner throws toward (aimX, aimY) would fly, moved as ThrowPlayerDynamite and TickDynamite move
        /// it: from the outstretched hand, a point every PredictStepSeconds, the last one where it first meets ground (or
        /// where it is when the fuse runs out, or when xs is full). Returns the number of points; the world is not changed.
        /// </summary>
        public int PredictPlayerThrow(double aimX, double aimY, double[] xs, double[] ys)
        {
            if (stage == null || xs.Length == 0 || ys.Length < xs.Length)
            { return 0; }
            WorldPoint o = Player.ReachOrigin(this);
            double vx;
            double vy;
            SolveThrow(o.x, o.y, aimX, aimY, Player.Motor.Facing, out vx, out vy);
            double len = Math.Sqrt(vx * vx + vy * vy);
            double ux = vx / len;
            double uy = vy / len;
            double x = o.x;
            double y = o.y;
            long hx;
            long hy;
            double dist;
            double ax = o.x + ux * ThrowArmMeters;
            double ay = o.y + uy * ThrowArmMeters;
            if (!TerrainQuery.Raycast(Terrain, o.x, o.y, ax, ay, ThrowArmMeters + 0.02, out hx, out hy, out dist))
            {
                x = ax;
                y = ay;
            }
            double gravity = Defs.Balance.gravity;
            const double Dt = PredictDt;
            const int StepsPerPoint = 3;
            int steps = (int)(stage.dynamiteFuseSeconds / Dt);
            int n = 0;
            xs[n] = x;
            ys[n] = y;
            n++;
            for (int i = 0; i < steps && n < xs.Length; i++)
            {
                vy -= gravity * Dt;
                double nx = x + vx * Dt;
                double ny = y + vy * Dt;
                double step = Math.Sqrt((nx - x) * (nx - x) + (ny - y) * (ny - y));
                if (step > 1e-6 && TerrainQuery.Raycast(Terrain, x, y, nx, ny, step + 0.01, out hx, out hy, out dist))
                {
                    double t = Math.Max(0.0, (dist - 0.02) / step);
                    xs[n] = x + (nx - x) * t;
                    ys[n] = y + (ny - y) * t;
                    return n + 1;
                }
                x = nx;
                y = ny;
                if (i % StepsPerPoint == StepsPerPoint - 1 || i == steps - 1)
                {
                    xs[n] = x;
                    ys[n] = y;
                    n++;
                }
            }
            return n;
        }

        public void ThrowDynamite(Agent a, float dirX, float dirY)
        {
            if (stage == null)
            { return; }
            double len = Math.Sqrt(dirX * dirX + dirY * dirY);
            if (len < 1e-6)
            {
                dirX = a.Motor.Facing;
                dirY = 0f;
                len = 1.0;
            }
            Launch(a, dirX / len * stage.dynamiteThrowSpeed, dirY / len * stage.dynamiteThrowSpeed);
        }

        private void Launch(Agent a, double vx, double vy)
        {
            WorldPoint o = a.ReachOrigin(this);
            double len = Math.Sqrt(vx * vx + vy * vy);
            Dynamite d = new Dynamite();
            d.Id = nextDynamiteId++;
            d.Thrower = a;
            d.X = o.x;
            d.Y = o.y;
            d.Vx = vx;
            d.Vy = vy;
            d.Fuse = stage.dynamiteFuseSeconds;
            d.Held = ThrowHoldSeconds;
            Dynamites.Add(d);
            a.Throws++;
            a.ThrowDirX = (float)(vx / len);
            a.ThrowDirY = (float)(vy / len);
        }

        private void TickDynamite(float dt)
        {
            if (Dynamites.Count == 0)
            { return; }
            float gravity = Defs.Balance.gravity;
            for (int i = Dynamites.Count - 1; i >= 0; i--)
            {
                Dynamite d = Dynamites[i];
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
                    continue;
                }
                d.Fuse -= dt;
                if (!d.Resting)
                {
                    d.Vy -= gravity * dt;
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
            long cx = DMath.CellOfMeters(d.X);
            long cy = Math.Min(-1L, DMath.CellOfMeters(d.Y));
            int outline = (int)(((ulong)cx * 0x9E3779B97F4A7C15UL ^ (ulong)cy * 0xC2B2AE3D27D4EB4FUL) >> 60) + 1;
            MiningShape shape = MiningShape.Make(MiningShapeType.Blob, stage.dynamiteRadiusCells * 2, outline, cx, cy, 1f, 0f);
            if (blastResult == null)
            {
                blastResult = new StrikeResult(Defs.Materials.Count);
                blastSpill = new Backpack(Defs.Materials.Count, long.MaxValue / 4);
            }
            // First what the thrower can carry, then the rest of the circle as rubble nobody gets.
            StrikeResult r = Mining.Strike(shape, a.Gate, a.Backpack, blastResult);
            long minY = r.MinCellY;
            int removed = r.Removed;
            if (r.CapacityBlocked > 0)
            {
                blastSpill.Clear();
                StrikeResult rest = Mining.Strike(shape, a.Gate, blastSpill, blastResult);
                removed += rest.Removed;
                minY = Math.Min(minY, rest.MinCellY);
            }
            blastResult.Removed = removed;
            blastResult.MinCellY = minY;
            NoteStageStrike(shape, blastResult);
            a.LifetimeCellsMined += removed;
            DynamiteBlasts++;
            if (DynamiteBlast != null)
            {
                DynamiteBlast(d.X, d.Y, (float)(stage.dynamiteRadiusCells * WorldConstants.CellSize));
            }
        }
    }
}
