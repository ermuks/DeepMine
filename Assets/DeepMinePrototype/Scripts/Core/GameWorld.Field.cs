using System;

namespace DeepMine
{
    public sealed partial class GameWorld
    {
        public int Crosscuts { get; private set; }
        public int CutsUsed { get; private set; }
        public int CrosscutCells { get; private set; }
        public bool CrosscutArmed { get; private set; }=true;
        public void ArmCrosscut(bool use) => CrosscutArmed=use;
        public bool HasCrosscut => Crosscuts>0 && CrosscutArmed && Crew.Count>0;

        private void OnFieldDiscovery(DigFind find)
        {
            if(!legacyWater || find.Kind==FindKind.Spring)return;
            // Water is available at the opened face, not to remote workers.
            foreach(var a in Crew.Workers)
            {
                if(a.StageOut || a.StageHidden || !a.HasStaminaForStrike)continue;
                double dx=a.Motor.X-(find.X+.5)*WorldConstants.CellSize;
                double dy=a.Motor.Y-(find.Y+.5)*WorldConstants.CellSize;
                if(dx*dx+dy*dy>9 || a.Stamina>=a.MaxStamina)continue;
                a.Stamina=Math.Min(a.MaxStamina,a.Stamina+a.MaxStamina*.20f);
                Exploration.Restored++;
            }
        }

        public int HaulChargeCount { get; private set; }
        private void SupplyFromBranch()
        {
            if(Crosscuts<3) { Crosscuts++; HaulChargeCount++; }
        }

        // The first loaded crossing of a hand-dug opening earns one cut.
        // Direction comes from the next pick stroke. Stop at a void, a
        // protected wall, magma or a failed cut, never jump a sealed barrier.
        private void StrikeWithCrew(Agent a,MiningShape s,StrikeResult result)
        {
            int diameter=Math.Min(94,Math.Max(26,s.Size+10));
            bool forward=Math.Abs(s.DirY)>=Math.Abs(s.DirX);
            int first=s.Size/2 + 1;
            int start=result.Removed;
            for(int n=0;n<(forward?4:2);n++)
            {
                int d=first+n*(diameter/2);
                long x=s.CenterX+Step(s.DirX,d),y=s.CenterY+Step(s.DirY,d);
                if(y<StageFloorCellY || y>=0 || IsProtectedCell(x,y) ||
                    !Terrain.IsSolid(x,y) || Generator.NextToMelt(x,y))break;
                int before=result.Removed;
                CutBonus(a,x,y,diameter,n+3,result);
                if(result.Removed==before)break;
                if(!forward)
                {
                    CutBonus(a,x,y+diameter/2,diameter,6,result);
                    CutBonus(a,x,y-diameter/2,diameter,7,result);
                }
            }
            if(start==result.Removed)return;
            --Crosscuts;
            CutsUsed++;
            CrosscutCells+=result.Removed-start;
            Exploration.BonusCells+=result.Removed-start;
        }

    }
}
