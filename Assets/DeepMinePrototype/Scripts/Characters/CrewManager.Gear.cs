using System;

namespace DeepMine
{
    public sealed partial class CrewManager
    {
        // The tool that selected the committed target. A command arriving during
        // wind-up must not turn a previous tool's strike into a different job.
        public StaffGear GearTarget(WorkerAgent a) => a?.GearTargetKind ?? StaffGear.None;

        internal static bool CanSurveyFace(WorkerAgent a)
        {
            return (a.EquippedGear == StaffGear.Pick || a.EquippedGear == StaffGear.Survey) &&
                !a.IsCartDriver && ColonyDigPlan.Applies(a);
        }

        internal StaffGear DigRole(WorkerAgent a)
        {
            if (!CanSurveyFace(a) || w.CrewOrderNow == CrewOrder.Rally) return StaffGear.None;
            if (a.EquippedGear == StaffGear.Pick && w.CrewOrderNow == CrewOrder.Ore) return StaffGear.None;
            return a.EquippedGear;
        }

        // Look from reachable stands, never through a wall. Use the normal
        // scheduler so a team cannot start several synchronous floods per frame.
        private bool TryGearSearch(WorkerAgent a)
        {
            StaffGear role = DigRole(a);
            if (role == StaffGear.None || a.LifetimeStrikes < a.GearSweepAtStrike ||
                w.Clock.SimTime < a.GearSweepAtTime) return false;
            int rank = w.GearRank(a, role);
            if (rank < 1) return false;
            // In between sweeps, the normal ray fan strikes the best exposed
            // material here. A fruitless scan must not keep an idle miner busy.
            a.GearSweepAtStrike = a.LifetimeStrikes + 3;
            a.GearSweepAtTime = w.Clock.SimTime + 1;
            StartJobSearch(a, rank);
            return true;
        }

        // Even at the 1 km floor, a low wall at either side is fair game.
        // The usual rights, temperature, protection and reservation checks run
        // before scoring. The lamp compares value per unit of carried weight.
        internal double GearScore(WorkerAgent a, StaffGear role, long x, long y, byte material, int valueRank)
        {
            long offset = Math.Abs(x - DMath.CellOfMeters(a.Motor.X));
            if (role == StaffGear.Pick)
            {
                int plan=a.Loadout.digPlan;
                if (plan!=0)
                {
                    long across=(x-DMath.CellOfMeters(a.Motor.X)) * (plan==1 ? -1 : 1);
                    long rise=Math.Abs(y-DMath.CellOfMeters(a.Motor.Y)-40);
                    if (across>10) return 1_000_000 + across*2.0 - rise;
                }
                return -y * 2.0 - Math.Min(1, offset * .001) + valueRank * .0001;
            }

            long height = Math.Abs(y - DMath.CellOfMeters(a.Motor.Y + w.Defs.Balance.reachOriginHeight));
            bool match = a.Loadout.orePlan>0 && w.GearPriorityOre(a)?.Id==material;
            return (match ? 10000 : 0) + valueRank * 4.0 - Math.Min(1, height * .002 + offset * .0001);
        }
    }
}
