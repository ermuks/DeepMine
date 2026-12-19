using System;
using System.Collections.Generic;

namespace DeepMine
{
    public enum CrewOrder { Down, Ore, Rally }
    public enum CrewTrait { Pick, Climb, Stamina, Unload, Pack }

    [Serializable]
    public sealed class CrewLifeSave
    {
        public int sales, relays, rallies, hatches, hatchProgress, hatchStage;
        public bool preferOre;
        public bool signOwned;
        public int signStage;
        public long signX, signY;
        public int hazardStage;
        public long hazardX, hazardY;
        public bool needsCooling;
        public int[] serials, deliveries;
        public long bulkGrams;
        public string bulkRevenue;
    }

    public sealed partial class GameWorld
    {
        private readonly Dictionary<int, int> crewDeliveries = new Dictionary<int, int>();
        private readonly HashSet<int> porterSerials = new HashSet<int>();
        private int hatchProgress, hatchStage;
        private const int SalesToHatch = 18;
        private int firstSeller, secondSeller;
        private double salesUntil;
        private bool preferOre, aimRally;
        private int hazardStage;
        private long hazardX, hazardY;
        private double avoidHeatUntil;
        private bool needsCooling;
        internal int RallyNx, RallyNy;

        public CrewOrder CrewOrderNow { get; private set; }
        public long CrewRallyX { get; private set; }
        public long CrewRallyY { get; private set; }
        public int CrewSales { get; private set; }
        public int CrewRelayCount { get; private set; }
        public int CrewHatches { get; private set; }
        public int CrewRallies { get; private set; }
        public int RallyCutsLeft { get; private set; }
        public float RallySeconds { get; private set; }
        public float CrewRushSeconds { get; private set; }
        public int CrewCarrierCount => porterSerials.Count;
        public int CrewVeinCuts { get; private set; }
        public long CrewVeinGrams { get; private set; }
        public int CrewCoolingCells { get; private set; }
        public WorkerAgent LastCrewPromotion { get; private set; }
        public int CrewPromotions { get; private set; }

        // Skill indices in ResumeText. Keep the familiar text and bind the
        // benefit to the actual roll. Applicants with the same aptitude can
        // still have completely different base stats.
        public static CrewTrait TraitOf(Resume r)
        {
            switch (r.skill)
            {
                case 0: case 6: case 15: case 18: return CrewTrait.Pick;
                case 2: case 3: case 14: case 16: return CrewTrait.Climb;
                case 7: case 8: case 13: case 17: return CrewTrait.Stamina;
                case 1: case 9: case 11: case 5: return CrewTrait.Pack;
                default: return CrewTrait.Unload;
            }
        }

        public int CrewMastery(Resume r)
        {
            if (r == null || !crewDeliveries.TryGetValue(r.serial, out int n)) return 0;
            return n >= 45 ? 3 : n >= 15 ? 2 : n >= 3 ? 1 : 0;
        }

        private void CreditDelivery(WorkerAgent a)
        {
            int old = CrewMastery(a.Resume);
            if (old == 3) return;
            int serial = a.Resume.serial;
            crewDeliveries.TryGetValue(serial, out int n);
            crewDeliveries[serial] = n + 1;
            if (CrewMastery(a.Resume) == old) return;
            LastCrewPromotion = a;
            CrewPromotions++;
            ApplyWorkerStats(a);
        }

        private void ApplyCrewTraits(Resume r, ref HirePreview s)
        {
            if (!StageRules || r == null) return;
            if (Upgrades.Level("crew.recruit") > 0)
            {
                switch (TraitOf(r))
                {
                    case CrewTrait.Pick: s.MineRate *= 1.18f; break;
                    case CrewTrait.Climb: s.ClimbSpeedMps *= 1.3f; break;
                    case CrewTrait.Stamina: s.MaxStamina *= 1.2f; break;
                    case CrewTrait.Pack: s.BackpackGrams += s.BackpackGrams / 4; break;
                    // Unloading applies at the start of a sale, not to a stat.
                }
            }
            if (porterSerials.Contains(r.serial))
            {
                s.BackpackGrams *= 3;
                s.ClimbSpeedMps *= 1.2f;
            }
            s.MineRate *= 1f + CrewMastery(r) * .08f;
            if (CrewRushSeconds > 0f) s.MineRate *= 1.25f;
        }

        internal float CrewUnloadSeconds(WorkerAgent a)
        {
            float time = StageRules && Upgrades.Level("crew.recruit") > 0 && TraitOf(a.Resume) == CrewTrait.Unload
                ? UnloadSeconds * .4f : UnloadSeconds;
            // The collection bin tips out at the post. A driver selling only
            // their own dig still has to unload their own bag as usual.
            if (a.IsCartDriver && a.EquippedGear==StaffGear.Cart && a.Loadout.relayCargo)
                return time * .3f;
            return time;
        }

        private void BeginCrewLife(bool resuming = false)
        {
            warningUntil = 0;
            if(!resuming)
            {
                BulkSoldGrams=0;
                bulkRevenue=0;
            }
            CrewVeinCuts = 0;
            CrewVeinGrams = 0;
            if (!resuming && !ContinuousMining) CoolLostFooting();
            CrewRushSeconds = 0;
            firstSeller = secondSeller = 0;
            aimRally = false;
            RallyCutsLeft = 0;
            RallySeconds = 0;
            CrewOrderNow = preferOre ? CrewOrder.Ore : CrewOrder.Down;
            if (!resuming && HasRelic(RelicCatalog.Seal) && hatchProgress >= SalesToHatch &&
                hatchStage != StageNumber && Crew.Count > 0 && Crew.Count < MaxWorkers)
            {
                Resume r = Recruitment.Generate(++Recruitment.Serial, 0, Clock.SimTime, 1);
                Recruitment.HiredCount++;
                WorkerAgent hatch = Crew.Spawn(r, 0);
                hatch.LastSurfaceTime = Clock.SimTime;
                Dialogue.InjectEvent("new_hire", hatch);
                CrewHatches++;
                hatchStage = StageNumber;
                hatchProgress = 0;
            }

            RefreshHaulers(resuming);
        }

        private void RefreshHaulers(bool resuming)
        {
            // A quartet has one hauler. Prefer a pack specialist, then a quick
            // climber. Smaller groups keep all their miners. The porter also
            // mines when their team has no load ready.
            porterSerials.Clear();
            for (int i = 0; i < Crew.Count; i++)
            {
                Crew.Workers[i].IsPorter = false;
                if(!resuming) Crew.Workers[i].ShiftMinedGrams=Crew.Workers[i].ShiftSoldGrams=0;
                var gear=Crew.Workers[i].Loadout;
                if (gear!=null && (!resuming || Crew.Workers[i].Backpack.IsEmpty))
                {
                    gear.relayCargo=false;
                    gear.pendingMate=0;
                }
                Crew.Workers[i].GearTargetKind = StaffGear.None;
                Crew.Workers[i].GearSweepAtTime = 0;
                Crew.Workers[i].GearSweepAtStrike = -1;
                Crew.Workers[i].PorterTeamStart = i / 4 * 4;
            }
            for (int start = 0; start + 4 <= Crew.Count; start += 4)
            {
                WorkerAgent porter = null;
                for (int i = start; i < start + 4; i++)
                {
                    WorkerAgent other = Crew.Workers[i];
                    if (other.EquippedGear == StaffGear.Cart) { porter = null; break; }
                    if (other.EquippedGear != StaffGear.None) continue;
                    if (porter == null || HaulScore(other) > HaulScore(porter)) porter = other;
                }
                if (porter == null) continue;
                porter.IsPorter = true;
                porterSerials.Add(porter.Resume.serial);
            }
        }

        private static float HaulScore(WorkerAgent a)
        {
            CrewTrait t = TraitOf(a.Resume);
            return a.Resume.MoveSpeedMps * (t == CrewTrait.Pack ? 1.6f : t == CrewTrait.Climb ? 1.3f : 1f);
        }

        public bool SetCrewOrder(CrewOrder order)
        {
            if (!StageRules || StagePhase != StagePhase.Running || ReturningToPost || Crew.Count == 0 ||
                (order != CrewOrder.Down && order != CrewOrder.Ore && order != CrewOrder.Rally)) return false;
            if (order == CrewOrder.Rally)
            {
                if (Crew.Count < 2 || Player.StageOut || CrewBarrier.Contains(Player.Motor.X,Player.Motor.Y) || !PinRally()) return false;
                CrewRallies++;
                RallyCutsLeft = Math.Min(24, Math.Max(12, Crew.Count * 2));
                RallySeconds = 45;
                CrewRallyX = DMath.CellOfMeters(Player.Motor.X);
                CrewRallyY = DMath.CellOfMeters(Player.Motor.Y);
            }
            else
            {
                if (order == CrewOrderNow) return true;
                preferOre = order == CrewOrder.Ore;
                RallyCutsLeft = 0;
                RallySeconds = 0;
            }
            aimRally = order == CrewOrder.Rally;
            CrewOrderNow = order;
            Crew.SignalOrder();
            return true;
        }

        private bool PinRally()
        {
            Nav.NodeOfFoot(Player.Motor.X, Player.Motor.Y, out int nx, out int ny);
            if (!Nav.FindNearestValid(nx, ny, 20, out int rx, out int ry)) return false;
            if (SignPlaced)
            {
                var target = Nav.FootOf(rx,ry);
                if (CrewBarrier.Contains(target.x,target.y)) return false;
            }
            RallyNx = rx;
            RallyNy = ry;
            return true;
        }

        private void OnCrewStrike(Agent a, MiningShape shape, StrikeResult r)
        {
            if (r == null || r.Removed <= 0) return;
            if (a is WorkerAgent prospector && ColonyDigPlan.Applies(prospector))
            {
                if (CrewOrderNow == CrewOrder.Ore && prospector.Order == WorkOrderMode.Auto &&
                    !prospector.CrewOrderPending) FollowExposedSeam(prospector, shape, r);
            }
            if (CrewOrderNow != CrewOrder.Rally) return;
            if (a is WorkerAgent miner && ColonyDigPlan.Applies(miner))
            {
                long dx = shape.CenterX - CrewRallyX, dy = shape.CenterY - CrewRallyY;
                if (dx * dx + dy * dy <= 300 * 300 && RallyCutsLeft > 0) RallyCutsLeft--;
                return;
            }
            if (!aimRally || a != Player) return;
            int oldX = RallyNx, oldY = RallyNy;
            if (!PinRally()) return;
            aimRally = false;
            CrewRallyX = shape.CenterX;
            CrewRallyY = shape.CenterY;
            // Small aiming adjustments only change the local scoring. Reusing
            // paths is important when a large colony is already marching.
            if (Math.Abs(oldX - RallyNx) + Math.Abs(oldY - RallyNy) > 10) Crew.SignalOrder();
        }

        internal void CreditRelay(WorkerAgent donor)
        {
            CrewRelayCount++;
            CreditDelivery(donor);
        }

        // Follow the cross section just uncovered by this swing. The second
        // break has its own terrain gate and cannot award phantom ore or
        // activate the player's relic, spring, oil or exploration bonuses.
        private void FollowExposedSeam(WorkerAgent worker, MiningShape shape, StrikeResult r)
        {
            if (shape.Size < 2 || Terrain.IsSolid(shape.CenterX, shape.CenterY)) return;
            int radius = (shape.Size + 1) / 2;
            int side = (worker.Id & 1) == 0 ? 1 : -1;
            int limit = radius + Math.Min(8, radius / 3 + 1);
            byte best = 0;
            long bx = 0, by = 0;
            // Stay within the opening. The first uninterrupted material on
            // each side must already be in the original receipt.
            for (int k = 0; k < 4; ++k)
            {
                int dir = (k & 1) == 0 ? side : -side;
                for (int d = 1; d <= limit; ++d)
                {
                    long x = shape.CenterX + dir * d;
                    long y = shape.CenterY - (k < 2 ? 0 : d / 2);
                    if (y < StageFloorCellY || y >= 0) break;
                    byte mat = Terrain.GetMaterial(x, y);
                    if (mat == WorldConstants.Air) continue;
                    if (d < radius / 2 || r.ByMaterial[mat] == 0 || !Crew.IsTileFree(x,y,worker.Id) ||
                        IsProtectedCell(x,y) || mat == Generator.MagmaMaterial || KnownCrewHazard(x,y)) break;
                    var def = Defs.Materials.Get(mat);
                    var incumbent = best == 0 ? null : Defs.Materials.Get(best);
                    if (incumbent == null || (decimal)def.SellCents * incumbent.MassGrams >
                        (decimal)incumbent.SellCents * def.MassGrams)
                    {
                        best = mat;
                        bx = x;
                        by = y;
                    }
                    break;
                }
            }
            if (best == 0) return;
            // A mineral vein shears farther than an ordinary bedding plane.
            // The cut radius follows the equipped tool and remains synchronous.
            int diameter = Math.Min(74, shape.Size * (Defs.Materials.Get(best).IsRock ? 3 : 4) / 5);
            if (SignPlaced && (SignOverlaps((bx+.5)*WorldConstants.CellSize,(by+.5)*WorldConstants.CellSize,
                    (diameter*.575+1)*WorldConstants.CellSize) ||
                CrewBarrier.Blocks(worker.Motor.X,worker.Motor.Y,(bx+.5)*WorldConstants.CellSize,(by+.5)*WorldConstants.CellSize))) return;
            var second = MiningShape.Make(MiningShapeType.Blob, diameter, 9, bx, by, 0, -1);
            if (StageDigAim.OpensMagma(this, worker, second)) return;
            int before = r.Removed;
            long grams = r.MassAdded;
            CutBonus(worker, bx, by, diameter, 9, r);
            if (r.Removed == before) return;
            CrewVeinCuts++;
            CrewVeinGrams += r.MassAdded - grams;
            NoteStageStrike(second, r);
            OnColonyStrike(worker, second, r);
        }

        // Record contact, not the position of hidden magma. A worker's
        // report cannot replace an unresolved player accident on hub entry.
        // Keep a short, local warning for the route planner as well as the
        // dig selector. Miners inside it can still leave by any safe edge.
        private double warningUntil;
        private int warningRun;
        private CrewBarrier warningArea;
        internal bool CrewAlert => ContinuousMining && warningRun == StageRuns && Clock.SimTime < warningUntil;
        internal CrewBarrier CrewDangerArea => warningArea;
        internal bool AvoidCrewReturn(double x, double y) => CrewAlert && warningArea.Contains(x,y);

        private void WarnCrewAt(double x, double y)
        {
            warningRun = StageRuns;
            warningUntil = Clock.SimTime + 18;
            warningArea = new CrewBarrier(x,y,.65);
        }

        // The 20x80 cm navigation footprint is tighter than the burn probe.
        // Check the actual in-flight body, including between two valid grips.
        // Only the executing motor samples terrain, never the A* search.
        internal bool UnsafeCrewStep(double x, double y, double ex, double ey, StepKind kind)
        {
            if (CrewBarrier.WithCrewHeat(this).BlocksStep(x,y,ex,ey,kind)) return true;
            if (!ContinuousMining || Magma.ActiveCount == 0 || kind == StepKind.Jump) return false;
            if (kind == StepKind.Fall) ey = y;
            if (!Magma.SweptContact(x,y,ex,ey,out double cx,out double cy)) return false;
            WarnCrewAt(cx,cy);
            return true;
        }

        internal void MarkCrewHazard(Agent a)
        {
            if (!StageRules || !Generator.MagmaEnabled || !MineRunning ||
                !Magma.Reaches(a.Motor.X, a.Motor.Y)) return;
            hazardStage = StageNumber;
            if (ContinuousMining) WarnCrewAt(a.Motor.X,a.Motor.Y);
            hazardX = DMath.CellOfMeters(a.Motor.X);
            hazardY = DMath.CellOfMeters(a.Motor.Y);
            needsCooling = true;
            avoidHeatUntil = Clock.SimTime + 40;
        }

        internal const int AccidentHalfWidth = 105;
        internal const int AccidentTop = 125;

        internal bool TryCrewAccident(WorldPoint feet, out WorldPoint center)
        {
            center = new WorldPoint((hazardX + .5) * WorldConstants.CellSize, (hazardY + .5) * WorldConstants.CellSize);
            return KnownCrewHazard(DMath.CellOfMeters(feet.x), DMath.CellOfMeters(feet.y));
        }

        public bool KnownCrewHazard(long x, long y)
        {
            return StageRules && hazardStage == StageNumber && Clock.SimTime < avoidHeatUntil &&
                Math.Abs(x - hazardX) <= AccidentHalfWidth && y >= hazardY - 110 && y <= hazardY + AccidentTop;
        }

        // A lost shift is still lost. On the next departure, cool the thin
        // exposed skin at that accident only. No hidden body is scanned to
        // find new routes. Replacing solids preserves geometry and yields no
        // cargo, depth, wallet balance or relics.
        private void CoolLostFooting()
        {
            CrewCoolingCells = 0;
            if (!needsCooling) return;
            needsCooling = false;
            if (hazardStage != StageNumber) return;
            avoidHeatUntil = Clock.SimTime + 24;
            var magma = Generator.MagmaMaterial;
            var crust = Generator.MagmaShellMaterial;
            Terrain.BeginBatch();
            try
            {
                for (long y = Math.Max(StageFloorCellY, hazardY - 75); y <= hazardY + 130; ++y)
                    for (long x = hazardX - 155; x <= hazardX + 155; ++x)
                    {
                        var ch = Terrain.GetChunkOrNull(ChunkCoord.FromCell(x,y));
                        if (ch == null || !ch.Loaded || ch.AllAir || ch.Histogram[magma] == 0 ||
                            Terrain.GetMaterial(x,y) != magma) continue;
                        bool surface = !Terrain.IsSolid(x,y+1);
                        // A sloping vein can already have a single solid
                        // obsidian cell above a hot contact. Give that existing
                        // skin the same minimum thickness as a fresh one.
                        bool thinSkin = !surface && Terrain.GetMaterial(x,y+1) == crust && !Terrain.IsSolid(x,y+2);
                        if (!surface && !thinSkin && Terrain.IsSolid(x-1,y) &&
                            Terrain.IsSolid(x+1,y) && Terrain.IsSolid(x,y-1)) continue;
                        if (Terrain.ReplaceCell(x,y,crust)) CrewCoolingCells++;
                        // The contact probe starts two centimetres below the
                        // feet. A one-cell crust still burns someone standing
                        // on it. Walk bottom-up so this cannot spread downward.
                        if (surface && y > StageFloorCellY && Terrain.GetMaterial(x,y-1) == magma &&
                            Terrain.ReplaceCell(x,y-1,crust)) CrewCoolingCells++;
                    }
            }
            finally { Terrain.EndBatch(); }
        }

        internal void RemoveCrewMember(WorkerAgent a)
        {
            if (a.Resume == null) return;
            porterSerials.Remove(a.Resume.serial);
            crewDeliveries.Remove(a.Resume.serial);
            if (LastCrewPromotion == a) LastCrewPromotion = null;
        }

        private void OnCrewSale(Agent a, SaleReceipt r)
        {
            if (!StageRules || !MineRunning || !(a is WorkerAgent worker) ||
                r == null || r.CellsSold <= 0) return;
            CrewSales++;
            worker.ShiftSoldGrams+=r.GramsSold;
            CreditBulkSale(r);
            CreditDelivery(worker);
            if (HasRelic(RelicCatalog.Seal) && hatchProgress < SalesToHatch) hatchProgress++;
            if (!HasRelic(RelicCatalog.Glass) || CrewRushSeconds > 0f) return;
            if (Clock.SimTime > salesUntil || firstSeller == 0)
            {
                firstSeller = worker.Id;
                secondSeller = 0;
                salesUntil = Clock.SimTime + 8;
            }
            else if (worker.Id != firstSeller && worker.Id != secondSeller)
            {
                if (secondSeller == 0) secondSeller = worker.Id;
                else
                {
                    firstSeller = secondSeller = 0;
                    CrewRushSeconds = 12;
                    RefreshCrewRates();
                }
            }
        }

        private void RefreshCrewRates()
        {
            foreach (WorkerAgent worker in Crew.Workers) ApplyWorkerStats(worker);
        }

        private void TickCrewLife(float dt)
        {
            if (!MineRunning) return;
            if (CrewOrderNow == CrewOrder.Rally)
            {
                // Resume the prior order once the pocket is open, or when the
                // terrain changes and no reachable stands are left near it.
                RallySeconds = Math.Max(0, RallySeconds - dt);
                if (Crew.Count < 2 || RallyCutsLeft == 0 || RallySeconds <= 0)
                    SetCrewOrder(preferOre ? CrewOrder.Ore : CrewOrder.Down);
            }
            if (CrewRushSeconds <= 0f) return;
            CrewRushSeconds = Math.Max(0f, CrewRushSeconds - dt);
            if (CrewRushSeconds <= 0f) RefreshCrewRates();
        }

        public CrewLifeSave CaptureCrewLife()
        {
            var data = new CrewLifeSave
            {
                bulkGrams=BulkSoldGrams,bulkRevenue=bulkRevenue.ToString(System.Globalization.CultureInfo.InvariantCulture),
                sales = CrewSales, relays = CrewRelayCount, rallies = CrewRallies,
                hatches = CrewHatches, hatchStage = hatchStage, hatchProgress = hatchProgress,
                signOwned = SignOwned, signStage = signStage, signX = SignX, signY = SignY,
                hazardStage = hazardStage, hazardX = hazardX, hazardY = hazardY, needsCooling = needsCooling,
                preferOre = preferOre, serials = new int[Crew.Count], deliveries = new int[Crew.Count]
            };
            for (int i = 0; i < Crew.Count; i++)
            {
                int s = Crew.Workers[i].Resume.serial;
                data.serials[i] = s;
                crewDeliveries.TryGetValue(s, out data.deliveries[i]);
            }
            return data;
        }

        public void RestoreCrewLife(CrewLifeSave data)
        {
            crewDeliveries.Clear();
            porterSerials.Clear();
            CrewPromotions = 0;
            SignOwned = data?.signOwned ?? false;
            signStage = data?.signStage ?? 0;
            SignX = data?.signX ?? 0;
            SignY = data?.signY ?? 0;
            hazardStage = data?.hazardStage ?? 0;
            hazardX = data?.hazardX ?? 0;
            hazardY = data?.hazardY ?? 0;
            needsCooling = data?.needsCooling ?? false;
            CrewVeinCuts = CrewCoolingCells = 0;
            CrewVeinGrams = 0;
            avoidHeatUntil = 0;
            LastCrewPromotion = null;
            CrewRushSeconds = 0f;
            RallyCutsLeft = 0;
            RallySeconds = 0;
            aimRally = false;
            preferOre = data?.preferOre ?? false;
            CrewOrderNow = preferOre ? CrewOrder.Ore : CrewOrder.Down;
            CrewSales = data?.sales ?? 0;
            BulkSoldGrams=Math.Max(0,data?.bulkGrams ?? 0);
            if(!System.Numerics.BigInteger.TryParse(data?.bulkRevenue,out bulkRevenue) || bulkRevenue<0 || BulkSoldGrams==0)
                bulkRevenue=0;
            CrewRelayCount = data?.relays ?? 0;
            CrewRallies = data?.rallies ?? 0;
            CrewHatches = data?.hatches ?? 0;
            hatchProgress = data?.hatchProgress ?? 0;
            hatchStage = data?.hatchStage ?? 0;
            if (data?.serials == null || data.deliveries == null) return;
            for (int i = 0; i < Math.Min(data.serials.Length, data.deliveries.Length); i++)
                if (data.deliveries[i] > 0) crewDeliveries[data.serials[i]] = data.deliveries[i];
        }
    }
}
