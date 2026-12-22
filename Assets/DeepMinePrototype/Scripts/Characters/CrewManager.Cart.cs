using System;
using System.Collections.Generic;

namespace DeepMine
{
    // A cart has no separate inventory. A crew handoff moves a whole backpack.
    // A player's load can be split to fit the remaining room.
    public sealed partial class CrewManager
    {
        // All carts now belong to workers. Each driver picks their own next load.
        public WorkerAgent CartDriver { get; private set; }
        public int ActiveCarts => drivers.Count;
        public bool HasCarts => drivers.Count != 0;

        private sealed class Haul
        {
            public bool VisitPending;
            public double LookAt, WaitUntil, SearchAt;
            public double StandbyUntil;
            public double FirstLoad = -1;
            public int Visits, Target, Meeting;
            public bool Loading;

            public void Depart()
            {
                VisitPending = false;
                Loading = false;
                FirstLoad = -1;
                Visits = Target = Meeting = 0;
                LookAt = WaitUntil = SearchAt = StandbyUntil = 0;
            }
        }

        private readonly List<WorkerAgent> drivers = new List<WorkerAgent>();
        private readonly Dictionary<WorkerAgent, Haul> haul = new Dictionary<WorkerAgent, Haul>();
        private readonly Dictionary<WorkerAgent, double> cartWaits = new Dictionary<WorkerAgent,double>();
        private readonly List<WorkerAgent> cartNear = new List<WorkerAgent>();
        private int cartShift = -1;

        public int DriverRank(WorkerAgent a)
        {
            if (a == null || !a.IsCartDriver) return 0;
            return w.GearRank(a,StaffGear.Cart);
        }

        internal long CartCapacity(WorkerAgent a, long grams) => grams * (1L + DriverRank(a));

        private void ForgetCart(WorkerAgent a)
        {
            a.IsCartDriver = false;
            a.CartDeparture = -1;
            haul.Remove(a);
        }

        private void DropCart()
        {
            foreach (var a in drivers) a.IsCartDriver = false;
            drivers.Clear();
            haul.Clear();
            cartWaits.Clear();
            CartDriver = null;
            cartShift = -1;
        }

        public void RefreshCartDriver()
        {
            // A parked continuous mine keeps its hauls. Assigning equipment at
            // closing time must also prepare the driver for the next departure.
            bool running = w.StageRules && (w.ContinuousMining || w.MineRunning);
            bool first = cartShift != w.StageRuns;
            if (first)
            {
                cartWaits.Clear();
                cartShift = w.StageRuns;
            }

            CartDriver = null;
            drivers.Clear();
            foreach (var a in Workers)
            {
                int rank = running && !a.Dismissing && !a.Dismissed && !a.StageOut
                    ? w.GearRank(a,StaffGear.Cart) : 0;
                if (rank == 0)
                {
                    if (a.IsCartDriver)
                    {
                        ForgetCart(a);
                        if (!a.Dismissed) w.ApplyWorkerStats(a);
                    }
                    continue;
                }
                if (first || !haul.ContainsKey(a))
                {
                    // A saved, partial load is already cargo. Unload it first,
                    // before automatic collection can take another bag.
                    haul[a] = new Haul { VisitPending = !a.Backpack.IsEmpty };
                    a.CartDeparture = -1;
                }
                a.IsCartDriver = true;
                CartDriver ??= a;
                drivers.Add(a);
                w.ApplyWorkerStats(a);
            }
        }

        private bool CanStop(int nx, int ny, bool allowPost = false)
        {
            if (!w.Nav.IsValidNode(nx, ny)) return false;
            WorldPoint f = w.Nav.FootOf(nx, ny);
            return (!w.SignPlaced || !w.CrewBarrier.Contains(f.x,f.y)) &&
                (allowPost || w.Facilities.SalePointAtFoot(f.x, f.y) == null) &&
                !w.Magma.Reaches(f.x, f.y) && !w.KnownCrewHazard(DMath.CellOfMeters(f.x), DMath.CellOfMeters(f.y));
        }

        private void ResetCartMeetings()
        {
            cartWaits.Clear();
            foreach(var driver in drivers)
            {
                if(!haul.TryGetValue(driver,out var trip)) continue;
                trip.Target=trip.Meeting=0;
                trip.WaitUntil=trip.StandbyUntil=trip.LookAt=trip.SearchAt=0;
                trip.Loading=false;
                trip.VisitPending=!driver.Backpack.IsEmpty;
            }
        }

        // Cargo cannot jump a sign, even if the miners' reach overlaps.
        private bool SignBetween(Agent a,Agent b)
        {
            if(!w.SignPlaced) return false;
            var barrier=w.CrewBarrier;
            double h=w.Defs.Balance.reachOriginHeight;
            return barrier.Contains(a.Motor.X,a.Motor.Y) || barrier.Contains(b.Motor.X,b.Motor.Y) ||
                barrier.Blocks(a.Motor.X,a.Motor.Y,b.Motor.X,b.Motor.Y) ||
                barrier.Contains(a.Motor.X,a.Motor.Y+h) || barrier.Contains(b.Motor.X,b.Motor.Y+h) ||
                barrier.Blocks(a.Motor.X,a.Motor.Y+h,b.Motor.X,b.Motor.Y+h);
        }

        private static bool ReadyForDuty(WorkerAgent a) => !a.StageOut && !a.Dismissing &&
            !a.OrderStopped && a.HasStaminaForStrike && ColonyDigPlan.Applies(a);

        private void CartRouteFailed(WorkerAgent a)
        {
            var trip = haul[a];
            trip.Target = trip.Meeting = 0;
            trip.SearchAt = trip.LookAt = w.Clock.SimTime + 2;
        }

        private bool StartCartLeg(WorkerAgent a)
        {
            if (w.ReturningToPost || !ReadyForDuty(a)) return false;
            var trip = haul[a];
            trip.Depart();
            return SeekLoadedMiner(a,trip);
        }

        private static bool WorksAtFace(WorkerAgent miner) =>
            !miner.IsCartDriver && !miner.IsPorter && !miner.StageOut && !miner.OrderStopped &&
            !miner.Dismissing && !miner.Dismissed && miner.State == WorkerState.Mining &&
            ColonyDigPlan.Applies(miner);

        // A single legal swing can exceed even a cart's rated load. Transfer
        // all of it onto an empty personal cart, then require unloading.
        private static bool CanTakeBag(WorkerAgent driver, WorkerAgent miner) =>
            driver.Backpack.CanFit(miner.Backpack.MassGrams) ||
            (driver.IsCartDriver && driver.EquippedGear == StaffGear.Cart && driver.Backpack.IsEmpty);

        private static bool CanCollectFrom(WorkerAgent driver, WorkerAgent miner) =>
            WorksAtFace(miner) && !miner.Backpack.IsEmpty && CanTakeBag(driver,miner);

        private bool AlreadyAssigned(Agent miner, WorkerAgent driver)
        {
            foreach (var other in drivers)
            {
                if (other == driver) continue;
                var job = haul[other];
                if ((other.State == WorkerState.ReturningToWork && job.Target == miner.Id) ||
                    (job.Meeting == miner.Id && job.WaitUntil > w.Clock.SimTime)) return true;
            }
            return false;
        }

        // At high power a miner goes straight from an empty bag to an
        // overfilled one. Meet the worker at the planned stand before the
        // strike, otherwise a courier always arrives one swing too late.
        private bool MeetBeforeStrike(WorkerAgent driver, Haul trip, double now)
        {
            WorkerAgent best = null;
            int x = 0, y = 0;
            double top = -1;
            bool preparing = false;
            foreach (var miner in Workers)
            {
                if (miner.IsCartDriver || miner.IsPorter || !ReadyForDuty(miner) ||
                    miner.Dismissed || AlreadyAssigned(miner,driver)) continue;
                bool swinging = miner.State == WorkerState.Mining;
                bool approaching = miner.HasWorkSpot && (miner.State == WorkerState.MovingToJob ||
                    miner.State == WorkerState.ReturningToWork);
                if (!swinging && !approaching)
                {
                    preparing |= miner.State == WorkerState.Idle || miner.State == WorkerState.SearchingJob ||
                        miner.State == WorkerState.Selling || miner.State == WorkerState.ReturningToCamp;
                    continue;
                }
                int nx = approaching ? miner.WorkNx : miner.Motor.Nx;
                int ny = approaching ? miner.WorkNy : miner.Motor.Ny;
                if (!CanStop(nx,ny,allowPost:true)) continue;
                var stand = w.Nav.FootOf(nx,ny);
                double distance = Math.Abs(driver.Motor.X-stand.x)+Math.Abs(driver.Motor.Y-stand.y);
                double score = (swinging ? 2 : 1) / (1 + distance * .1);
                if (driver.Loadout.partnerId == miner.Id) score += 3;
                if (score <= top) continue;
                best = miner;
                x = nx;
                y = ny;
                top = score;
            }
            if (best == null)
            {
                // Let miners choose their jobs first. Empty offices and
                // exhausted or idle faces must still fall back to digging.
                if (!preparing) return false;
                if (trip.StandbyUntil == 0) trip.StandbyUntil = now + 1.25;
                if (now >= trip.StandbyUntil) return false;
                trip.SearchAt = now;
                SetState(driver,WorkerState.Idle);
                driver.DecisionTimer = .1f;
                return true;
            }
            trip.Target = best.Id;
            trip.StandbyUntil = 0;
            SendToWork(driver,x,y);
            return true;
        }

        // First seek ready loads. Chain several faces, but never send
        // cargo away from the sale point.
        private bool SeekLoadedMiner(WorkerAgent a, Haul trip)
        {
            double now = w.Clock.SimTime;
            if (now < trip.SearchAt || w.CrewOrderNow == CrewOrder.Rally) return false;
            trip.SearchAt = now + .65;
            bool loaded = !a.Backpack.IsEmpty;
            Agent best = null;
            double top = -1;
            foreach (var miner in Workers)
            {
                if (!CanCollectFrom(a,miner) || miner.Backpack.Fill01 <= .12f) continue;
                double dx = miner.Motor.X - a.Motor.X, dy = miner.Motor.Y - a.Motor.Y;
                double distance = Math.Sqrt(dx*dx + dy*dy);
                if (loaded)
                {
                    if (distance < 1.5 || distance > 6) continue;
                    var post = w.StageSalePoint;
                    if (post != null && (Math.Abs(miner.Motor.X-post.x) + Math.Abs(miner.Motor.Y-post.y) >
                        Math.Abs(a.Motor.X-post.x) + Math.Abs(a.Motor.Y-post.y))) continue;
                }
                double score = miner.Backpack.Fill01 / (1 + .05*distance);
                if (a.Loadout.partnerId == miner.Id) score += 3;
                if (score <= top || AlreadyAssigned(miner,a) || !CanStop(miner.Motor.Nx, miner.Motor.Ny)) continue;
                best = miner;
                top = score;
            }
            // Only empty carts can divert. Keep the existing partner priority.
            if (!loaded && SeekPlayerLoad(a, top)) best = w.Player;
            if (best == null) return !loaded && MeetBeforeStrike(a,trip,now);
            trip.Target = best.Id;
            trip.Loading = false;
            trip.WaitUntil = 0;
            SendToWork(a, best.Motor.Nx, best.Motor.Ny);
            return true;
        }

        private void Collected(WorkerAgent driver, Haul trip, double now)
        {
            if (trip.Loading) return;
            trip.Loading = true;
            trip.Visits++;
            if (trip.FirstLoad < 0) trip.FirstLoad = now;
            // A single, bounded loading window per face. Other miners can
            // finish their swings, but arriving bags never extend the clock.
            // Only wait for the next swing when there is space to receive
            // another miner's bag. A large load should take the fast path.
            trip.WaitUntil = driver.EquippedGear == StaffGear.Cart
                ? now + (driver.Backpack.Fill01 >= .5f ? .12 : .5) : 0;
            trip.SearchAt = trip.WaitUntil; // the approach cooldown ends with loading
            trip.LookAt = now + .12;
        }

        private bool SendCartHome(WorkerAgent driver)
        {
            RememberWorkSpot(driver);
            BeginReturnToCamp(driver);
            return true;
        }

        private bool TryCartDuty(WorkerAgent driver)
        {
            if (w.ReturningToPost || !ReadyForDuty(driver)) return false;
            var trip = haul[driver];
            int personalRank = w.GearRank(driver,StaffGear.Cart);
            if (personalRank == 0) return false;
            double now = w.Clock.SimTime;
            if (trip.VisitPending)
            {
                if (!driver.Backpack.IsEmpty) return SendCartHome(driver);
                if (StartCartLeg(driver)) return true;
            }
            if (trip.Target == w.Player.Id && trip.Loading) trip.Target = 0;
            if (trip.Target != 0)
            {
                trip.Meeting = trip.Target;
                trip.Target = 0;
                trip.LookAt = now;
                trip.WaitUntil = now + 2;
                trip.SearchAt = trip.WaitUntil;
            }
            if (trip.Meeting == w.Player.Id)
            {
                // Wait at one fixed stand. Never chase a moving player or
                // restart the wait when each successive strike lands.
                if (trip.Loading || now >= trip.WaitUntil || !CartLoadReady(planning:true) ||
                    !CanReceivePlayerLoad(driver, true, out _, out _))
                {
                    trip.Meeting = 0;
                    if (!trip.Loading)
                    {
                        trip.WaitUntil = 0;
                        trip.SearchAt = now + .65;
                    }
                }
                else if (CartLoadReady()) GivePlayerLoad(driver);
            }
            bool waiting = now < trip.WaitUntil;
            if (now >= trip.LookAt)
            {
                trip.LookAt = now + (waiting ? .12 : .35);
                bool large = Workers.Count > 48;
                if (large) QueryNear(driver.Motor.X, driver.Motor.Y, waiting ? 3.0 : 2.0, cartNear);
                WorkerAgent meet = null;
                bool workingNearby = false;
                foreach (var miner in large ? cartNear : Workers)
                {
                    if (!WorksAtFace(miner) || SignBetween(driver,miner)) continue;
                    double dx = driver.Motor.X-miner.Motor.X, dy = driver.Motor.Y-miner.Motor.Y;
                    double sq = dx*dx + dy*dy;
                    if (sq > 9) continue;
                    if (waiting)
                    {
                        workingNearby = true;
                        if (sq > 2.25 && driver.Backpack.IsEmpty && CanCollectFrom(driver,miner) &&
                            !AlreadyAssigned(miner,driver) && CanStop(miner.Motor.Nx,miner.Motor.Ny) &&
                            (meet == null || miner.Backpack.MassGrams > meet.Backpack.MassGrams)) meet = miner;
                    }
                    const float threshold = .12f;
                    if (sq > 2.25 || miner.Backpack.IsEmpty ||
                        (miner.Backpack.Fill01 < threshold && (!waiting || trip.WaitUntil - now > .5))) continue;
                    if (HandOff(miner, driver)) Collected(driver, trip, now);
                }
                cartNear.Clear();
                if (meet != null && driver.Backpack.IsEmpty)
                {
                    // One nearby rendezvous per stop. Never chase the face
                    // indefinitely as the crew removes the floor.
                    trip.WaitUntil = 0;
                    SendToWork(driver,meet.Motor.Nx,meet.Motor.Ny);
                    return true;
                }
                if (!workingNearby && !trip.Loading && trip.Meeting == 0) trip.WaitUntil = 0;
            }
            if (driver.Backpack.IsEmpty)
            {
                trip.FirstLoad = -1;
                if (now < trip.WaitUntil) return true;
                return SeekLoadedMiner(driver,trip);
            }

            if (trip.FirstLoad < 0) trip.FirstLoad = now;
            if (driver.Backpack.Fill01 >= .85f || now - trip.FirstLoad >= 5) return SendCartHome(driver);
            if (trip.Visits != 0)
            {
                if (now < trip.WaitUntil) return true;
                if (trip.Visits < personalRank && SeekLoadedMiner(driver,trip)) return true;
                return SendCartHome(driver);
            }
            // Personal drivers also mine when nobody has cargo ready. They
            // can still collect from others on the way back with their own ore.
            if (SeekLoadedMiner(driver,trip)) return true;
            if (driver.State == WorkerState.Idle)
                return SendCartHome(driver);
            return false;
        }

        private bool TryLoadCartBeforeReturn(WorkerAgent miner)
        {
            if (!HasCarts || w.ReturningToPost || miner.IsCartDriver || miner.IsPorter ||
                miner.Dismissing || miner.OrderStopped || miner.Backpack.IsEmpty ||
                miner.Motor.Mode != MotorMode.Idle ||
                (miner.State != WorkerState.Idle && miner.State != WorkerState.Mining)) return false;
            foreach (var driver in drivers)
            {
                var trip = haul[driver];
                if (driver.OrderStopped || driver.Dismissing || trip.VisitPending || !HandOff(miner, driver)) continue;
                Collected(driver,trip,w.Clock.SimTime);
                if (driver.EquippedGear != StaffGear.Cart || driver.Backpack.IsFull) SendCartHome(driver);
                SetState(miner, WorkerState.Idle);
                miner.DecisionTimer = 0;
                return true;
            }
            // Only a miner with an approaching, reserved cart waits. A
            // broken route or a new assignment releases the miner at once.
            if (miner.HasStaminaForStrike && miner.Backpack.IsFull)
            foreach (var driver in drivers)
            {
                if (driver.EquippedGear != StaffGear.Cart || !ReadyForDuty(driver) ||
                    driver.State != WorkerState.ReturningToWork || haul[driver].Target != miner.Id ||
                    !CanTakeBag(driver,miner) || SignBetween(driver,miner)) continue;
                double x = driver.Motor.X - miner.Motor.X, y = driver.Motor.Y - miner.Motor.Y;
                if (x*x+y*y > 25) continue;
                if (!cartWaits.TryGetValue(miner,out double until))
                    cartWaits[miner] = until = w.Clock.SimTime + 1.25;
                if (w.Clock.SimTime < until) return true;
            }
            cartWaits.Remove(miner);
            return false;
        }
    }
}
