using System;

namespace DeepMine
{
    // Names and indices are persistent. None is also used by pre-workshop saves.
    public enum StaffGear { None, Pick, Survey, Cart }

    [Serializable]
    public sealed class StaffLoadout
    {
        public StaffGear equipped;
        public int[] level = new int[3], work = new int[3], field = new int[3];
        public bool relayCargo;
        // Four distinct faces / ore types suffice. Do not add the entire
        // mine to a worker's save for a four-entry certificate.
        public long[] faces, minerals;
        public int deliveredByCrew, fieldDeliveries;
        public int digPlan, orePlan, partnerId;
        public long[] first = new long[3], second = new long[3];
        public int pendingMate;

        internal static void Remember(ref long[] values,long key)
        {
            if (values!=null && (values.Length>=4 || Array.IndexOf(values,key)>=0)) return;
            Array.Resize(ref values,(values?.Length ?? 0)+1);
            values[values.Length-1]=key;
        }

        internal StaffLoadout Copy(bool withCargo)
        {
            var copy = new StaffLoadout();
            int Value(int[] data, int i, int max) =>
                data == null || i >= data.Length ? 0 : Math.Max(0, Math.Min(max,data[i]));
            for (int i=0; i<3; ++i)
            {
                copy.level[i] = Value(level,i,3);
                if (copy.level[i] == 0) continue;
                copy.work[i] = Value(work,i,int.MaxValue);
                if (copy.level[i] >= 2) copy.field[i] = Value(field,i,copy.work[i]);
            }
            int slot = (int)equipped-1;
            if ((uint)slot < 3 && copy.level[slot] > 0) copy.equipped = equipped;
            copy.relayCargo = withCargo && copy.equipped == StaffGear.Cart && relayCargo;
            if (copy.level[0]>=2 && faces!=null)
                foreach (long key in faces) Remember(ref copy.faces,key);
            if (copy.level[1]>=2 && minerals!=null)
                foreach (long key in minerals) Remember(ref copy.minerals,key);
            copy.deliveredByCrew = Math.Max(0,deliveredByCrew);
            copy.fieldDeliveries = Math.Min(copy.deliveredByCrew,Math.Max(0,fieldDeliveries));
            if (copy.level[0]==3 && digPlan>=1 && digPlan<=2) copy.digPlan=digPlan;
            if (copy.level[1]==3 && orePlan>=1 && orePlan<=(copy.minerals?.Length ?? 0)) copy.orePlan=orePlan;
            if (copy.level[2]==3 && partnerId>0) copy.partnerId=partnerId;
            if (copy.relayCargo && copy.level[2]==3) copy.pendingMate=Math.Max(0,pendingMate);
            for (int i=0;i<3;++i)
            {
                if (copy.level[i]<3 || first==null || first.Length<=i || first[i]<=0) continue;
                bool Valid(long key) => i==0 ? key==1 || key==2 : i==1 ?
                    copy.minerals!=null && Array.IndexOf(copy.minerals,key)>=0 : key>0 && key<=int.MaxValue;
                if (!Valid(first[i])) continue;
                copy.first[i]=first[i];
                if (second!=null && second.Length>i && second[i]!=first[i] && Valid(second[i]))
                    copy.second[i]=second[i];
            }
            return copy;
        }
    }

    public sealed partial class GameWorld
    {
        // Material costs support different first choices. The later gates are
        // personal work performed with the tool, never a timer or a cash sink.
        private static readonly int[,,] GearRecipes = {
            { {4,1,0}, {12,4,1}, {20,7,4} },
            { {1,1,1}, {4,3,4}, {8,6,9} },
            { {3,3,0}, {6,9,2}, {14,16,4} }
        };
        private static readonly int[,] GearWork = { {36,90}, {30,75}, {6,12} };
        private static readonly long[,] GearCosts = {
            {30000, 120000, 350000}, {45000, 145000, 400000}, {60000, 160000, 450000}
        };

        private static bool IsTool(StaffGear gear) => (uint)((int)gear-1) < 3;
        public int GearLevel(WorkerAgent a,StaffGear gear) =>
            IsTool(gear) && a?.Loadout != null ? a.Loadout.level[(int)gear-1] : 0;
        public int GearRank(WorkerAgent a,StaffGear gear) =>
            a != null && a.EquippedGear == gear ? GearLevel(a,gear) : 0;
        public int GearMasters(StaffGear gear)
        {
            int count = 0;
            foreach (var worker in Crew.Workers)
                if (!worker.Dismissing && !worker.Dismissed && GearLevel(worker,gear) == 3) count++;
            return count;
        }

        public int GearTotal(WorkerAgent a,StaffGear gear) =>
            GearLevel(a,gear)>0 ? a.Loadout.work[(int)gear-1] : 0;

        public string GearMentor(WorkerAgent a,StaffGear gear)
        {
            foreach (var teacher in Crew.Workers)
                if (teacher!=a && !teacher.Dismissing && !teacher.Dismissed && GearLevel(teacher,gear)==3)
                    return teacher.Name(Defs.Loc.IsKorean);
            return "";
        }

        public int GearProofNeed(StaffGear gear) => gear==StaffGear.Cart ? 3 : IsTool(gear) ? 4 : 0;
        public long GearFirstMark(WorkerAgent a,StaffGear gear) =>
            GearLevel(a,gear)==3 ? a.Loadout.first[(int)gear-1] : 0;

        public int GearMarks(WorkerAgent a,StaffGear gear) =>
            GearFirstMark(a,gear)==0 ? 0 : a.Loadout.second[(int)gear-1]==0 ? 1 : 2;

        private void StampTool(WorkerAgent a,StaffGear gear,long key)
        {
            // A switch, ordinary work, a duplicate choice, or a failed job
            // never earns an engraving. Require two different finished jobs.
            if (key<=0 || GearRank(a,gear)!=3) return;
            var book=a.Loadout;
            int k=(int)gear-1;
            if (book.first[k]==0) book.first[k]=key;
            else if (book.first[k]!=key && book.second[k]==0)
            {
                book.second[k]=key;
                ApplyWorkerStats(a);
                StatsChanged?.Invoke();
            }
        }

        // Master choices are preferences. A missing teammate or an unreachable
        // ore face must not stop a shift. Keep each tool's last choice on swap.
        private static bool CanSupplyCart(WorkerAgent driver,WorkerAgent a) =>
            a!=null && a!=driver && a.EquippedGear!=StaffGear.Cart && !a.Dismissing && !a.Dismissed;

        public WorkerAgent GearPartner(WorkerAgent driver)
        {
            if (GearLevel(driver,StaffGear.Cart)!=3 || driver.Loadout.partnerId<=0) return null;
            var partner=Crew.Get(driver.Loadout.partnerId);
            return CanSupplyCart(driver,partner) ? partner : null;
        }

        public MaterialDef GearPriorityOre(WorkerAgent a)
        {
            if (GearLevel(a,StaffGear.Survey)!=3) return null;
            int idx=a.Loadout.orePlan-1;
            if (idx<0 || idx>=(a.Loadout.minerals?.Length ?? 0)) return null;
            long key=a.Loadout.minerals[idx];
            return key>0 && key<=byte.MaxValue ? Defs.Materials.Get((byte)key) : null;
        }

        public int GearPlan(WorkerAgent a,StaffGear gear)
        {
            if (GearLevel(a,gear)!=3) return 0;
            if (gear==StaffGear.Pick) return a.Loadout.digPlan;
            if (gear==StaffGear.Survey) return GearPriorityOre(a)!=null ? a.Loadout.orePlan : 0;
            return GearPartner(a)?.Id ?? 0;
        }

        public bool CanCycleGearPlan(WorkerAgent a,StaffGear gear)
        {
            if (!AtWorkbench || GearRank(a,gear)!=3 || a.Dismissing || a.Dismissed ||
                Crew.Get(a.Id)!=a || (DispatchOnly && a.StageOut)) return false;
            if (gear==StaffGear.Cart)
            {
                foreach (var other in Crew.Workers)
                    if (CanSupplyCart(a,other) && (!DispatchOnly || (!other.IsCartDriver && !other.IsPorter && !other.StageOut))) return true;
                return GearPartner(a)!=null;
            }
            return gear!=StaffGear.Survey || a.Loadout.minerals?.Length>0;
        }

        public bool CycleGearPlan(WorkerAgent a,StaffGear gear)
        {
            if (!CanCycleGearPlan(a,gear)) return false;
            var kit=a.Loadout;
            if (gear==StaffGear.Pick) kit.digPlan=(kit.digPlan+1)%3;
            else if (gear==StaffGear.Survey) kit.orePlan=(kit.orePlan+1)%(kit.minerals.Length+1);
            else
            {
                var last=GearPartner(a);
                int from=last==null ? 0 : Crew.Workers.IndexOf(last)+1;
                kit.partnerId=0;
                for (int i=from;i<Crew.Count;i++)
                {
                    var next=Crew.Workers[i];
                    if (!CanSupplyCart(a,next) || (DispatchOnly && (next.IsCartDriver || next.IsPorter || next.StageOut))) continue;
                    kit.partnerId=next.Id;
                    break;
                }
            }
            // Let in-flight swings and deliveries finish. Update the next scan.
            a.GearSweepAtTime=0;
            a.GearSweepAtStrike=-1;
            StatsChanged?.Invoke();
            return true;
        }

        public int GearProof(WorkerAgent a,StaffGear gear)
        {
            if (GearLevel(a,gear)<2) return 0;
            var kit=a.Loadout;
            if (gear==StaffGear.Pick) return kit.faces?.Length ?? 0;
            if (gear==StaffGear.Survey) return kit.minerals?.Length ?? 0;
            return kit.fieldDeliveries;
        }

        public int GearXP(WorkerAgent a,StaffGear gear) =>
            GearLevel(a,gear)==2 ? a.Loadout.field[(int)gear-1] : GearTotal(a,gear);

        public int GearNeed(WorkerAgent a,StaffGear gear)
        {
            int rank = GearLevel(a,gear);
            if (rank==0 || rank==3) return 0;
            int need = GearWork[(int)gear-1,rank-1];
            return rank==1 && GearMasters(gear)>0 ? need/2 : need;
        }

        public long GearPrice(WorkerAgent a,StaffGear gear)
        {
            int rank = GearLevel(a,gear);
            return IsTool(gear) && rank < 3 ? GearCosts[(int)gear-1,rank] : 0;
        }

        public int GearPart(WorkerAgent a,StaffGear gear,int part)
        {
            int rank = GearLevel(a,gear);
            return IsTool(gear) && rank < 3 && (uint)part<3 ? GearRecipes[(int)gear-1,rank,part] : 0;
        }

        public int GearStock(int part)
        {
            long units = part==0 ? shop.iron : part==1 ? shop.copper : part==2 ? shop.crystal : 0;
            return (int)Math.Min(int.MaxValue,units);
        }

        public bool CanEquipGear(WorkerAgent a,StaffGear gear) => InOffice(a) && a.EquippedGear != gear &&
            (gear==StaffGear.None || GearLevel(a,gear)>0);

        private void WearGear(WorkerAgent a,StaffGear gear)
        {
            a.Loadout.equipped = gear;
            a.Loadout.relayCargo = false;
            a.Loadout.pendingMate = 0;
        }

        public bool EquipGear(WorkerAgent a,StaffGear gear)
        {
            if (!CanEquipGear(a,gear)) return false;
            WearGear(a,gear);
            if (ContinuousMining) RefreshEmployeeGear(a);
            StatsChanged?.Invoke();
            return true;
        }

        public bool CanMakeGear(WorkerAgent a,StaffGear gear)
        {
            if (!IsTool(gear) || a == null || !AtWorkbench || a.Dismissing || a.Dismissed ||
                Crew.Get(a.Id)!=a || GearLevel(a,gear)>=3) return false;
            if (DispatchRun && DispatchOnly && (a.StageOut || a.EquippedGear!=gear)) return false;
            if (GearLevel(a,gear)==2 && (!OilPipeInstalled || GearProof(a,gear)<GearProofNeed(gear))) return false;
            if (GearXP(a,gear)<GearNeed(a,gear) || !Wallet.CanAfford(GearPrice(a,gear))) return false;
            for (int part=0;part<3;part++)
                if (GearStock(part)<GearPart(a,gear,part)) return false;
            return true;
        }

        public bool MakeGear(WorkerAgent a,StaffGear gear)
        {
            if (!CanMakeGear(a,gear) || !Wallet.TrySpend(GearPrice(a,gear),SpendKind.Upgrade)) return false;
            shop.iron -= GearPart(a,gear,0);
            shop.copper -= GearPart(a,gear,1);
            shop.crystal -= GearPart(a,gear,2);
            if (a.Loadout==null) a.Loadout = new StaffLoadout();
            int rank = ++a.Loadout.level[(int)gear-1];
            if (rank==1) WearGear(a,gear);
            if (ContinuousMining) RefreshEmployeeGear(a);
            else if (DispatchOnly && gear==StaffGear.Cart) ApplyWorkerStats(a);
            StatsChanged?.Invoke();
            return true;
        }

        private void AddGearWork(WorkerAgent a,bool specialty)
        {
            var kit = a.Loadout;
            int i = (int)kit.equipped-1;
            int score = specialty ? 3 : 1;
            kit.work[i] = (int)Math.Min(int.MaxValue,(long)kit.work[i]+score);
            if (OilPipeInstalled && kit.level[i]>=2)
                kit.field[i] = (int)Math.Min(int.MaxValue,(long)kit.field[i]+score);
        }

        private void RecordGearStrike(WorkerAgent a,MiningShape shape,StrikeResult hit)
        {
            if (hit.Removed<=0 || !MineRunning) return;
            if (a.EquippedGear == StaffGear.Pick)
            {
                long dx=shape.CenterX-a.GearSwingX;
                if (a.GearTargetKind==StaffGear.Pick &&
                    ((a.GearAim==1 && dx < -10) || (a.GearAim==2 && dx > 10)))
                    StampTool(a,StaffGear.Pick,a.GearAim);
                bool cut = hit.MinCellY < DMath.CellOfMeters(a.Motor.Y) ||
                    (shape.CenterY <= StageFloorCellY+WorldConstants.CellsPerMeter &&
                     Crew.GearTarget(a)==StaffGear.Pick);
                AddGearWork(a,cut);
                if (cut)
                {
                    ++shop.iron;
                    if (OilPipeInstalled && GearRank(a,StaffGear.Pick)>=2)
                    {
                        const double span=4.0*WorldConstants.CellsPerMeter;
                        long x=(long)Math.Floor(shape.CenterX/span), y=(long)Math.Floor(hit.MinCellY/span);
                        StaffLoadout.Remember(ref a.Loadout.faces,(x<<32) | (uint)y);
                    }
                }
            }
            else if (a.EquippedGear == StaffGear.Survey)
            {
                if (a.GearTargetKind==StaffGear.Survey && a.GearAim>0 &&
                    a.GearAim==hit.ImpactMaterial && hit.ByMaterial[a.GearAim]>0)
                    StampTool(a,StaffGear.Survey,a.GearAim);
                bool ore = false;
                for (int i=1; i<hit.ByMaterial.Length; ++i)
                    if (hit.ByMaterial[i]>0 && !Defs.Materials.Get((byte)i).IsRock)
                    {
                        ore=true;
                        if (OilPipeInstalled && GearRank(a,StaffGear.Survey)>=2)
                            StaffLoadout.Remember(ref a.Loadout.minerals,i);
                    }
                AddGearWork(a,ore);
                if (ore) ++shop.crystal;
            }
        }

        // Taking a bag is not a sale. Only remember its provenance until it is
        // unloaded at a post, including an interrupted shift saved en route.
        internal void OnGearTransfer(WorkerAgent miner,WorkerAgent driver)
        {
            if (miner==driver || driver.EquippedGear!=StaffGear.Cart) return;
            driver.Loadout.relayCargo=true;
            if (driver.Loadout.partnerId==miner.Id) driver.Loadout.pendingMate=miner.Id;
        }

        private void RecordGearDelivery(WorkerAgent driver)
        {
            if (driver.EquippedGear!=StaffGear.Cart) return;
            bool team = driver.Loadout.relayCargo;
            AddGearWork(driver,team);
            if (team)
            {
                StampTool(driver,StaffGear.Cart,driver.Loadout.pendingMate);
                ++shop.copper;
                if (driver.Loadout.deliveredByCrew < int.MaxValue) ++driver.Loadout.deliveredByCrew;
                if (OilPipeInstalled && GearRank(driver,StaffGear.Cart)>=2 &&
                    driver.Loadout.fieldDeliveries < int.MaxValue) ++driver.Loadout.fieldDeliveries;
            }
        }
    }
}
