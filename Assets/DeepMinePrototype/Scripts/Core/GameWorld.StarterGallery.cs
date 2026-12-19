namespace DeepMine
{
    public sealed partial class GameWorld
    {
        // Constructed with the first underground post. A carrier can reach the
        // lower chamber by the right shaft before the near shoulder is opened.
        // A 15 cm notch at the left is too narrow for the 20 cm body. The
        // first pick can widen it, leaving actual path choice to the worker.
        // No reseeding on restore, repeat departures, or subsequent posts.
        private void BuildStarterGallery(long centre, long floorY)
        {
            if (StageNumber != 2 || StageFloorCellY > floorY - 100) return;
            ExcavateAndTidy(centre + 20, floorY - 100, centre + 129, floorY - 9);
            ExcavateAndTidy(centre + 90, floorY - 100, centre + 129, floorY - 1);
            ExcavateAndTidy(centre + 20, floorY - 8, centre + 34, floorY - 1);
        }

        // The prompt only identifies a visible, still closed lip, never
        // presumes that a worker will use the shortcut or grants credit.
        public bool AimingAtStarterLip(long x,long y)
        {
            if (StageNumber != 2 || Crew.Count == 0 || PassageCount != 0) return false;
            var post=StageSalePoint;
            if (post == null) return false;
            long left=(long)System.Math.Round(post.x*WorldConstants.CellsPerMeter)+140;
            long top=(long)System.Math.Round(post.y*WorldConstants.CellsPerMeter);
            return x >= left+15 && x < left+28 && y < top && y >= top-8 &&
                   Terrain.IsSolid(x,y) && Terrain.IsRegionAllAir(left,top-100,20,92) &&
                   !Terrain.IsRegionAllAir(left,top-8,20,8);
        }
    }
}
