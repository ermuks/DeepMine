using System;

namespace DeepMine
{
    // All progress follows the same save as the excavated terrain and wallet.
    [Serializable]
    public sealed class WorkshopSave
    {
        public int rank, driver, trips, firstDepth;
        public long cargo, iron, copper, crystal, residue;
        public string firstDriver;
        public bool dispatch, joined;
    }

    public sealed partial class GameWorld
    {
        private WorkshopSave shop = new WorkshopSave();

        // The wheels save effort even when nearby miners only hand off a small load.
        public static int CartDrainDiscount(int rank) => 20 * Math.Min(3,Math.Max(0,rank));
        public int CartTrips => shop.trips;
        public double LastCartDistance { get; private set; }
        public int FirstCartDepth => shop.firstDepth;
        public string FirstCartDriver => shop.firstDriver ?? "";
        private long WorkshopScale => Math.Max(1, stage?.valueDivisor ?? 1);
        public long CartGrams => shop.cargo / WorkshopScale;
        public bool DispatchRun => shop.dispatch && StagePhase == StagePhase.Running;
        public bool DispatchOnly => (ContinuousMining && StagePhase == StagePhase.Hub) || (DispatchRun && !shop.joined);
        private bool AtWorkbench => StageRules && (StagePhase == StagePhase.Hub ||
            (DispatchOnly && !ReturningToPost)) && Crew.ActiveCount > 0;

        // Gear and promotions draw from one stock. The index order is also used by the UI.
        private readonly struct PartCost
        {
            public readonly int Iron, Copper, Crystal;

            public PartCost(int iron, int copper, int crystal)
            {
                Iron = iron;
                Copper = copper;
                Crystal = crystal;
            }

            public int this[int part] => part == 0 ? Iron : part == 1 ? Copper : part == 2 ? Crystal : 0;
        }

        public int GearStock(int part)
        {
            long units = part == 0 ? shop.iron : part == 1 ? shop.copper : part == 2 ? shop.crystal : 0;
            return (int)Math.Min(int.MaxValue, units);
        }

        private bool HasParts(PartCost cost) =>
            GearStock(0) >= cost.Iron && GearStock(1) >= cost.Copper && GearStock(2) >= cost.Crystal;

        private void SpendParts(PartCost cost)
        {
            shop.iron -= cost.Iron;
            shop.copper -= cost.Copper;
            shop.crystal -= cost.Crystal;
        }

        // A legacy shared cart becomes one worker's personal cart exactly once.
        // Keep the entitlement pending if there is nobody to receive it yet.
        private void TransferLegacyCart()
        {
            if (shop.rank < 1) return;
            WorkerAgent owner = null;
            int best = -1;
            foreach (var a in Crew.Workers)
            {
                if (a.Dismissing || a.Dismissed || GearLevel(a,StaffGear.Cart) >= shop.rank) continue;
                int score = (a.EquippedGear == StaffGear.None ? 4 : 0) +
                    (a.Id == shop.driver ? 2 : 0) + (GearLevel(a,StaffGear.Cart) == 0 ? 1 : 0);
                if (score <= best) continue;
                owner = a;
                best = score;
            }
            if (owner == null) return;
            owner.Loadout ??= new StaffLoadout();
            owner.Loadout.level[(int)StaffGear.Cart-1] = shop.rank;
            if (owner.EquippedGear == StaffGear.None) WearGear(owner,StaffGear.Cart);
            shop.rank = shop.driver = 0;
        }

        // Work orders last one real shift. No passive mine, automatic replay,
        // separate clock or office income. A join resumes this exact world.
        public bool StartDispatch()
        {
            if (!StageRules || StagePhase != StagePhase.Hub || Crew.ActiveCount == 0) return false;
            if (ContinuousMining)
            {
                if (TimedShifts && !OnShift && !BeginWorkShift()) return false;
                EnterField(true);
                return DispatchOnly;
            }
            shop.dispatch = true;
            shop.joined = false;
            StartStage();
            return DispatchOnly;
        }

        public bool JoinDispatch()
        {
            if (!DispatchRun || !DispatchOnly || ReturningToPost) return false;
            if (ContinuousMining) PlacePlayerAtPost();
            shop.joined = true;
            Player.StageHidden = Player.StageOut = false;
            Player.Motor.Sinks = true;
            return true;
        }

        private void BeginCart()
        {
            TransferLegacyCart();
            LastCartDistance = 0;
            if (DispatchOnly)
            {
                Player.StageHidden = Player.StageOut = true;
                Player.Motor.Sinks = false;
                ResetAutoDynamite();
            }
            Crew.RefreshCartDriver();
        }

        private void FinishCart()
        {
            shop.dispatch = shop.joined = false;
            Player.StageHidden = false;
            Player.Motor.Sinks = true;
            Crew.RefreshCartDriver();
        }

        // Only real bag sales count. Moving ore between miners and the cart is
        // not a sale. Keep fractions across shifts and save/load in storage units.
        private void RecoverParts(Agent a, SaleReceipt receipt)
        {
            if (!MineRunning || receipt.GramsSold <= 0) return;
            long kg = WorkshopScale * 1000L;
            long before = shop.residue;
            long after = before + receipt.GramsSold;
            shop.iron += after / (2*kg) - before / (2*kg);
            shop.copper += after / (6*kg) - before / (6*kg);
            shop.crystal += after / (12*kg) - before / (12*kg);
            shop.residue = after % (12*kg);
            // One crystal per rare consignment, regardless of the number of
            // material types in the bag. Ordinary shifts still earn all parts.
            foreach (var line in receipt.Lines)
                if (Defs.Materials.Get(line.Key).IsRare) { ++shop.crystal; break; }
            if (Crew.HasCarts && a is WorkerAgent driver && driver.IsCartDriver)
            {
                // A remote end-of-shift settlement should pay for the ore but
                // must not earn credit for a physical delivery.
                bool atPost = Facilities.SalePointAtFoot(driver.Motor.X,driver.Motor.Y) != null;
                if (atPost)
                {
                    ++shop.copper;
                    RecordCartHaul(driver,receipt.GramsSold);
                    RecordGearDelivery(driver);
                }
                if (driver.Loadout != null)
                {
                    driver.Loadout.relayCargo=false;
                    driver.Loadout.pendingMate=0;
                }
                driver.CartDeparture = -1;
            }
        }

        private void RecordCartHaul(WorkerAgent driver, long grams)
        {
            if (shop.trips == 0)
            {
                shop.firstDriver = driver.Name(Defs.Loc.IsKorean);
                shop.firstDepth = (int)Math.Round(Math.Max(0, -driver.Motor.Y));
            }
            ++shop.trips;
            shop.cargo += grams;
            ++driver.CartHauls;
            long stored = driver.CartGramRemainder + grams;
            driver.CartHaulGrams += stored / WorkshopScale;
            driver.CartGramRemainder = stored % WorkshopScale;
            if (driver.CartDeparture >= 0)
                LastCartDistance = Math.Max(0,driver.Motor.DistanceTravelled - driver.CartDeparture);
        }

        internal WorkshopSave CaptureWorkshop()
        {
            return new WorkshopSave {
                rank=shop.rank, driver=shop.driver, iron=shop.iron, copper=shop.copper,
                crystal=shop.crystal, residue=shop.residue, trips=CartTrips, cargo=shop.cargo,
                firstDepth=FirstCartDepth, firstDriver=shop.firstDriver,
                dispatch=DispatchRun, joined=DispatchRun && shop.joined
            };
        }

        internal void RestoreWorkshop(WorkshopSave save, bool running)
        {
            shop = new WorkshopSave();
            if (save == null || !StageRules) return;
            shop.rank = Math.Max(0,Math.Min(3,save.rank));
            shop.driver = save.driver > 0 && Crew.Get(save.driver) != null ? save.driver : 0;
            shop.trips = Math.Max(0,save.trips);
            shop.firstDepth = Math.Max(0,save.firstDepth);
            shop.firstDriver = save.firstDriver;
            shop.cargo = Math.Max(0,save.cargo);
            shop.iron = Math.Max(0, Math.Min(int.MaxValue,save.iron));
            shop.copper = Math.Max(0, Math.Min(int.MaxValue,save.copper));
            shop.crystal = Math.Max(0, Math.Min(int.MaxValue,save.crystal));
            shop.residue = Math.Max(0,save.residue) % (12000L*WorkshopScale);
            shop.dispatch = running && save.dispatch;
            shop.joined = shop.dispatch && save.joined;
            TransferLegacyCart();
        }
    }
}
