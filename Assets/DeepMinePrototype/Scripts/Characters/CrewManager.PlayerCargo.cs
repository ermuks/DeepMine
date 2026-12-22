using System;

namespace DeepMine
{
    public sealed partial class CrewManager
    {
        // Empty carts can head for a half-full miner before the next strike.
        // A prediction grants no ore and never reserves the player's controls.
        private const float PlayerCartPickupAt = .5f;

        // The worker's normal backpack remains the sole owner of transferred
        // cells, including across saves, relays and a collapse in the field.
        // This notification is for feedback and measurement, never a receipt.
        public event Action<WorkerAgent, long> PlayerCargoTransferred;

        public WorkerAgent PlayerHandoffTarget() => CanGivePlayerLoad() ? FindRecipient(false) : null;

        public bool TryPlayerHandoff() => GivePlayerLoad(PlayerHandoffTarget());

        public bool TryPlayerCartPickup() =>
            HasCarts && CartLoadReady() && GivePlayerLoad(FindRecipient(true));

        private bool CartLoadReady(bool planning = false) =>
            w.Player.Backpack.Fill01 >= PlayerCartPickupAt &&
            CanGivePlayerLoad(planning);

        private bool CanGivePlayerLoad(bool planning = false)
        {
            var p = w.Player;
            if (!w.ContinuousMining || w.StagePhase != StagePhase.Running || w.DispatchOnly ||
                w.ReturningToPost || p.StageOut || p.StageHidden || p.Backpack.IsEmpty ||
                p.ReturningWithOre || (!planning && (p.IsSwinging || p.Job != null)) || p.UnloadTimer > 0 ||
                p.Motor.Airborne || p.Motor.Isolated || w.PlayerAtStageSalePoint ||
                w.Magma.Reaches(p.Motor.X, p.Motor.Y)) return false;
            if (p.Current?.Type == PlayerCommandType.Sell) return false;
            foreach (var command in p.Queue)
                if (command.Type == PlayerCommandType.Sell) return false;
            return true;
        }

        private bool SeekPlayerLoad(WorkerAgent driver, double bestScore)
        {
            if (!CartLoadReady(planning:true)) return false;
            var p = w.Player;
            if (p.Motor.Mode != MotorMode.Idle) return false;
            double dx = p.Motor.X - driver.Motor.X, dy = p.Motor.Y - driver.Motor.Y;
            if (dx * dx + dy * dy <= 1.5 * 1.5) return false;
            return p.Backpack.Fill01 / (1 + .05 * Math.Sqrt(dx * dx + dy * dy)) > bestScore &&
                !AlreadyAssigned(p, driver) && CanStop(p.Motor.Nx, p.Motor.Ny) &&
                UsefulLoad(driver, PlayerLoad(driver.Backpack, false));
        }

        private WorkerAgent FindRecipient(bool cart)
        {
            WorkerAgent best = null;
            long most = 0;
            double nearest = double.MaxValue;
            foreach (var miner in cart ? drivers : Workers)
            {
                if (!CanReceivePlayerLoad(miner, cart, out double distanceSquared, out long grams)) continue;
                if (grams < most || (grams == most && distanceSquared >= nearest)) continue;
                best = miner;
                most = grams;
                nearest = distanceSquared;
            }
            return best;
        }

        private bool CanReceivePlayerLoad(WorkerAgent a, bool cart, out double distanceSquared, out long grams)
        {
            var p = w.Player;
            grams = 0;
            double dx = a.Motor.X - p.Motor.X, dy = a.Motor.Y - p.Motor.Y;
            distanceSquared = dx * dx + dy * dy;
            if (distanceSquared > 1.5 * 1.5 || cart != a.IsCartDriver ||
                a.StageHidden || a.Dismissed || !ReadyForDuty(a) || a.Backpack.IsFull ||
                a.Motor.Airborne || a.Motor.Isolated || a.Motor.Broken || a.UnloadTimer > 0 ||
                (a.State != WorkerState.Idle && a.State != WorkerState.Mining &&
                 a.State != WorkerState.SearchingJob && a.State != WorkerState.MovingToJob &&
                 a.State != WorkerState.ReturningToWork && a.State != WorkerState.ReturningToCamp) ||
                a.Job != null ||
                SignBetween(p, a) || w.Magma.Reaches(a.Motor.X, a.Motor.Y)) return false;
            if (cart && (DriverRank(a) <= 0 || !haul.TryGetValue(a, out var trip) ||
                trip.VisitPending)) return false;
            double h = w.Defs.Balance.reachOriginHeight;
            if (TerrainQuery.Raycast(w.Terrain, p.Motor.X, p.Motor.Y + h, a.Motor.X,
                a.Motor.Y + h, Math.Sqrt(distanceSquared), out _, out _, out _)) return false;
            grams = PlayerLoad(a.Backpack, false);
            // Before impact, preserve enough room to start the already reserved
            // strike. During an active job its partial result cannot be touched.
            return UsefulLoad(a, grams) &&
                (!a.IsSwinging || a.ImpactDone || grams < a.Backpack.FreeGrams) &&
                RouteCanCarry(a, grams);
        }

        // Walk or climb past the player without restarting a valid route.
        // A changed load must never invalidate a pending or planned jump.
        private static bool RouteCanCarry(WorkerAgent a, long grams)
        {
            var pack = a.Backpack;
            long after = pack.MassGrams + grams;
            if (a.Query != null && a.Query.AllowJumps &&
                a.Query.JumpClass != JumpPhysics.ClassOf(after, pack.CapacityGrams)) return false;
            var motor = a.Motor;
            if (!motor.HasPath || pack.LoadMultiplier == JumpPhysics.LoadMultiplier(after, pack.CapacityGrams))
                return true;
            for (int i = motor.Index; i < motor.Path.Count; i++)
                if (motor.Path[i].Kind == StepKind.Jump) return false;
            return true;
        }

        // Use the crew's 12% minimum for partial loads. A manual click has
        // to free usable space even after a strike overshot the pack limit.
        private bool UsefulLoad(WorkerAgent recipient, long grams)
        {
            var bag = w.Player.Backpack;
            if (grams <= 0) return false;
            if (grams == bag.MassGrams) return true;
            double minimum = .12 * Math.Min(bag.CapacityGrams, recipient.Backpack.CapacityGrams);
            return grams >= minimum &&
                (recipient.IsCartDriver || bag.CapacityGrams - (bag.MassGrams - grams) >= minimum);
        }

        private bool GivePlayerLoad(WorkerAgent recipient)
        {
            if (recipient == null) return false;
            long grams = PlayerLoad(recipient.Backpack, true);
            if (grams == 0) return false;
            if (recipient.IsCartDriver && recipient.State != WorkerState.ReturningToCamp)
                Collected(recipient, haul[recipient], w.Clock.SimTime);
            // Normal mining decisions send a full bag to the post. Never
            // cancel a committed swing or award a crew relay/partner here.
            if (recipient.Backpack.IsFull || recipient.IsCartDriver) recipient.DecisionTimer = 0;
            PlayerCargoTransferred?.Invoke(recipient, grams);
            return true;
        }

        // A whole cell is indivisible. Preview and commit use the same stable
        // material order so a partial transfer cannot duplicate or lose ore.
        private long PlayerLoad(Backpack target, bool commit)
        {
            var bag = w.Player.Backpack;
            long room = target.FreeGrams, moved = 0;
            for (int i = 1; i < bag.Counts.Length && moved < room; i++)
            {
                if (bag.Counts[i] == 0) continue;
                byte material = (byte)i;
                long unit = w.Defs.Materials.Get(material).MassGrams;
                if (unit <= 0) continue;
                long count = Math.Min(bag.Counts[i], (room - moved) / unit);
                if (count <= 0) continue;
                moved += count * unit;
                if (!commit) continue;
                bag.Remove(material, count, unit);
                target.Add(material, count, unit);
            }
            return moved;
        }
    }
}
