using System;

namespace DeepMine
{
    // A loaded crossing starts winch-assisted travel. Other carriers can use
    // the same track, but only on stretches actually travelled under load.
    public sealed partial class GameWorld
    {
        public int ExpressTrips { get; private set; }
        public int ExpressCartTrips { get; private set; }
        public int ExpressWorkerId { get; private set; }
        public double ExpressX { get; private set; }
        public double ExpressY { get; private set; }
        public double ExpressAt { get; private set; } = -1000;
        public double ExpressSecondsSaved { get; private set; }
        public double ExpressMeters { get; private set; }
        public double ExpressTravelSeconds { get; private set; }
        public double ExpressCartMeters { get; private set; }
        public double ExpressCartSecondsSaved { get; private set; }
        public int ExpressDeliveries { get; private set; }
        private int expressLayer, expressLoads;

        // Local haul deliveries and arriving cable sleds share one cap.
        public int ExpressDigPercent => !ContinuousMining || StageBaseDepth < 300 ||
            expressLayer != StageNumber || expressLoads == 0 ? 0 : 25 * (1 + expressLoads);

        public bool IsExpressDigging(WorkerAgent a) => ExpressDigPercent > 0 &&
            a != null && !a.StageOut && !a.StageHidden && a.Motor.Y <= -StageBaseDepth + .1;

        private void CompleteExpressDelivery(ColonyTrack track, Facility sale)
        {
            if (sale == null || !ContinuousMining) return;
            ExpressDeliveries++;
            if (StageBaseDepth < 300 || track.GateLayer != StageNumber ||
                sale.id != StagePostId || StagePostId == 0 || StageCleared) return;
            InstallWinch();
        }

        private void InstallWinch()
        {
            if (expressLayer != StageNumber)
            {
                expressLayer = StageNumber;
                expressLoads = 0;
            }
            if (expressLoads < 3)
            {
                ++expressLoads;
                ColonyRevision++;
            }
        }

        private void RestoreExpress(ColonySave data)
        {
            expressLayer = data?.expressLayer ?? 0;
            expressLoads = Math.Min(3, Math.Max(0, data?.expressLoads ?? 0));
            ExpressTrips = Math.Max(0, data?.expressTrips ?? 0);
            ExpressCartTrips = Math.Min(ExpressTrips, Math.Max(0, data?.expressCarts ?? 0));
            ExpressWorkerId = 0;
            ExpressAt = -1000;
            ExpressX = ExpressY = 0;
            ExpressMeters = ValidMeasure(data?.expressMeters ?? 0);
            ExpressSecondsSaved = ValidMeasure(data?.expressSaved ?? 0);
            ExpressTravelSeconds = ValidMeasure(data?.expressTravel ?? 0);
            ExpressCartMeters = ValidMeasure(data?.expressCartMeters ?? 0);
            ExpressCartSecondsSaved = ValidMeasure(data?.expressCartSaved ?? 0);
            ExpressDeliveries = Math.Max(0, data?.expressDeliveries ?? 0);
        }

        private static double ValidMeasure(double x) => x > 0 && !double.IsInfinity(x) ? x : 0;

        private void StartExpress(Agent a, PassageVisit visit)
        {
            if (!(a is WorkerAgent worker) || !ContinuousMining ||
                !colonyTracks.TryGetValue(a, out var track) || track.Express) return;
            // Once per uninterrupted load. No payment, new goods or XP here.
            track.Express = true;
            track.GateLayer = visit.Y <= -StageBaseDepth + .1 ? StageNumber : 0;
            track.WinchStart = a.Motor.DistanceTravelled;
            ExpressTrips++;
            if (worker.IsCartDriver) ExpressCartTrips++;
            ExpressWorkerId = a.Id;
            ExpressAt = Clock.SimTime;
            ExpressX = visit.X;
            ExpressY = visit.Y;
            ColonyRevision++;
        }

        private bool OnHaulRail(WorkerAgent a)
        {
            var motor = a.Motor;
            var tile = ColonyAt((int)Math.Floor(motor.X), (int)Math.Floor(motor.Y));
            return tile != null && tile.Winch && Math.Abs(motor.X - tile.Mx) < .32 &&
                Math.Abs(motor.Y - tile.My) < .32;
        }

        public bool IsExpress(WorkerAgent a)
        {
            if (!ContinuousMining || a == null || a.StageOut || a.StageHidden || a.Backpack.IsEmpty ||
                !colonyTracks.TryGetValue(a, out var t) || !t.Loaded || t.Placement != a.Motor.PlacementSerial)
                return false;
            return t.Express || OnHaulRail(a);
        }

        internal float HaulPace(Agent actor)
        {
            if (!(actor is WorkerAgent a) || !IsExpress(a)) return 1f;
            // The cable carries a larger fraction of the uphill journey as
            // shafts deepen. Empty movement, falls and jumps get no assistance.
            float grade = (float)Math.Min(1.0, Math.Max(0.0, -a.Motor.Y / 300.0));
            return (a.IsCartDriver ? 1.85f : 1.55f) + (a.IsCartDriver ? 1.15f : .85f) * grade;
        }

        internal void RecordExpressMotion(Agent actor, double distance, float normalSpeed, float factor)
        {
            if (distance <= 0 || normalSpeed <= 0 || factor <= 1) return;
            double reference = distance / normalSpeed;
            double actual = reference / factor;
            ExpressMeters += distance;
            ExpressSecondsSaved += reference - actual;
            ExpressTravelSeconds += actual;
            if (actor is WorkerAgent a && a.IsCartDriver)
            {
                ExpressCartMeters += distance;
                ExpressCartSecondsSaved += reference - actual;
            }
        }
    }
}
