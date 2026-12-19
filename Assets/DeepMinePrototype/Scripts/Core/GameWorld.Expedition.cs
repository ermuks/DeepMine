using System;

namespace DeepMine
{
    public sealed partial class GameWorld
    {
        // Only old saves can have a free attachment. It never purchases a node,
        // doubles a trained bonus, or revives the cart selection.
        private int legacyTool = -1;
        public int LegacyToolId => legacyTool;
        internal void RestoreLegacyTool(int id) => legacyTool = (uint)id < 2 ? id : -1;

        public int WedgeRank => StageRules ? TrainingLevel(PlayerSkill.Range) : 0;
        public int LanternRank => StageRules ? TrainingLevel(PlayerSkill.Capacity) : 0;
        public int WedgeDiameterCm => WedgeDiameter(WedgeRank);
        public int LanternScanPercent => ScanBoost(LanternRank);
        public int LanternSignalMeters => SignalBoost(LanternRank);

        // Supply exactly the same coarse bearing to the HUD and to auto-play.
        // Neither helper moves the find or alters the 10 m exposure rule.
        public bool RelicBearing(out int side, out int vertical) =>
            RelicBearing(out side, out vertical, out _);

        public bool RelicBearing(out int side, out int vertical, out int band) =>
            SenseRelic(out side, out vertical, out band) >= 0;

        // Preserve the four navigation bands. A trained lantern also distinguishes
        // distant signals in 5 m steps, never revealing the buried cell itself.
        public bool RelicBearing(out int side, out int vertical, out int band, out int farRange)
        {
            int site = SenseRelic(out side, out vertical, out band);
            farRange = 0;
            if (site < 0) return false;
            if (band == 4 && LanternSignalMeters > 0)
            {
                double dx = (Relics[site].BuriedX + .5) * WorldConstants.CellSize - Player.Motor.X;
                double dy = (Relics[site].BuriedY + .5) * WorldConstants.CellSize - Player.Motor.Y;
                farRange = 5 * (int)(Math.Sqrt(dx * dx + dy * dy) / 5);
            }
            return true;
        }

        private int SenseRelic(out int side, out int vertical, out int band)
        {
            side = vertical = band = 0;
            if (!StageRules || Player == null || SurveyRadius <= 0) return -1;
            double nearest = SurveyRadius * SurveyRadius;
            int found = -1;
            for (int i = 0; i < Relics.Length; ++i)
            {
                RelicState item = Relics[i];
                if (item == null || item.Revealed || item.Owned || item.BuriedY < StageFloorCellY) continue;
                double dx = (item.BuriedX + .5) * WorldConstants.CellSize - Player.Motor.X;
                double dy = (item.BuriedY + .5) * WorldConstants.CellSize - Player.Motor.Y;
                double d = dx * dx + dy * dy;
                if (d > nearest) continue;
                found = i;
                nearest = d;
                side = Math.Abs(dx) < Math.Max(2, Math.Abs(dy) * .4) ? 0 : Math.Sign(dx);
                vertical = Math.Abs(dy) < Math.Max(2, Math.Abs(dx) * .4) ? 0 : Math.Sign(dy);
                band = d < 8 * 8 ? 1 : d < 15 * 15 ? 2 : d < 25 * 25 ? 3 : 4;
            }
            return found;
        }

        // The normal sale pipeline preserves rounded prices, rare materials
        // and the workshop ledger. Only the next strike waits for unloading.
        internal void SettleFieldBag()
        {
            if(!StageRules || StagePhase!=StagePhase.Running || Player.Backpack.IsEmpty ||
                Player.StageOut || Player.Job!=null || ReturningToPost) return;
            if(SellBackpack(Player,null).CellsSold==0) return;
            double finish=Clock.SimTime+(Player.IsSwinging ? Math.Max(0f,Player.SwingDuration-Player.SwingTime) : 0);
            Player.StrikeLockUntil=Math.Max(Player.StrikeLockUntil,finish+UnloadSeconds);
        }

        public int CartLoads { get; private set; }
        private void SettleShiftBags()
        {
            Facility post = StageSalePoint;
            if (!Player.Backpack.IsEmpty && SellBackpack(Player, post).CellsSold > 0) CartLoads++;
            foreach (var worker in Crew.Workers)
                if (!worker.Backpack.IsEmpty && SellBackpack(worker, post).CellsSold > 0) CartLoads++;
        }

        private void SplitVein(Agent a, MiningShape s, StrikeResult result)
        {
            int diameter = WedgeDiameterCm;
            if (diameter == 0) return;
            // The main strike eventually grows wider than both side cuts.
            // Place their centres on the shoulders to keep both cuts connected
            // and prevent the large pick from swallowing its own upgrade.
            int reach = Math.Max((s.Size + diameter) / 3, s.Size / 2 + diameter / 10);
            int forward = Math.Min(reach / 2, diameter / 3);
            for (int side = -1; side <= 1; side += 2)
            {
                long x = s.CenterX + Step(s.DirX, forward) - Step(s.DirY, reach * side);
                long y = s.CenterY + Step(s.DirY, forward) + Step(s.DirX, reach * side);
                CutBonus(a, x, y, diameter, 3 + side, result);
            }
        }
    }
}
