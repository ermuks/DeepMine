using System;

namespace DeepMine
{
    // One display clock per visible miner. Never keep the simulation's reusable
    // StrikeResult or use the 1x-10x simulation clock to time a reaction.
    internal struct MiningExpressions
    {
        private enum Reaction { None, Blocked, Overloaded, Sold, Find, Treasure }
        private Agent owner;
        private int run;
        private Reaction reaction;
        private float elapsed;
        private bool tired, critical;

        internal void Bind(Agent agent, int expedition)
        {
            if (owner == agent && run == expedition) return;
            this = default;
            owner = agent;
            run = expedition;
        }

        private void Start(Reaction next)
        {
            // Several simulation ticks may produce hits before the next frame.
            // A better find can interrupt, but identical hits never restart it.
            if (next <= reaction) return;
            reaction = next;
            elapsed = 0f;
        }

        internal void Strike(GameDefinitions defs, long centerY, StrikeResult hit)
        {
            if (hit.Removed <= 0)
            {
                if (hit.HardBlocked > 0 || hit.LevelBlocked > 0) Start(Reaction.Blocked);
                return;
            }
            if (hit.InstantPaid && hit.InstantCents > 0)
            {
                Start(Reaction.Treasure);
                return;
            }
            if (owner.Backpack.MassGrams > owner.Backpack.CapacityGrams) Start(Reaction.Overloaded);
            var best = defs.Materials.Get(hit.BestMaterial);
            if (best == null || best.IsRock || best.SellCents <= 0) return;

            // Compare price per cell against the local ore table. A large cut
            // of rubble or a higher sale multiplier is not a better discovery.
            long y = hit.MinCellY == long.MaxValue ? centerY : hit.MinCellY;
            double depth = Math.Max(0, -y * WorldConstants.CellSize);
            long peak = 0;
            var deposits = defs.WorldGen?.deposits;
            if (deposits != null)
            {
                foreach (var d in deposits)
                {
                    if (depth < d.minDepth || depth > d.maxDepth) continue;
                    var ore = defs.Materials.Get(defs.Materials.IdOf(d.material));
                    if (!ore.IsRock) peak = Math.Max(peak, ore.SellCents);
                }
            }
            if (peak == 0 ? best.IsRare : best.SellCents >= peak) Start(Reaction.Treasure);
            else if (peak > 0 && best.SellCents >= peak * .5) Start(Reaction.Find);
        }

        internal void Sold() => Start(Reaction.Sold);

        internal MinerExpression Tick(float dt, bool still)
        {
            float stamina = owner.StaminaFraction;
            // Separate entry and recovery thresholds avoid flickering near a boundary.
            tired = stamina <= (tired ? .30f : .25f);
            critical = stamina <= (critical ? .14f : .10f);
            if (owner.StageOut)
            {
                reaction = Reaction.None;
                return MinerExpression.Sleepy;
            }
            if (reaction != Reaction.None)
            {
                float age = elapsed;
                elapsed += dt;
                if (elapsed >= 2.6f) reaction = Reaction.None;
                switch (reaction)
                {
                    case Reaction.Treasure when age < 1.35f:
                        return !still && age < .36f ? MinerExpression.Surprised : MinerExpression.Smile;
                    case Reaction.Find when age < .95f:
                        return MinerExpression.Proud;
                    case Reaction.Sold when age < .85f && !critical:
                        return MinerExpression.Smile;
                    case Reaction.Overloaded when age < .85f && !tired:
                        return MinerExpression.Flustered;
                    case Reaction.Blocked when age < .7f && !tired:
                        return MinerExpression.Angry;
                }
            }
            if (stamina <= 0f || (owner is WorkerAgent worker && worker.State == WorkerState.Resting))
                return MinerExpression.Sleepy;
            if (critical) return MinerExpression.Tears;
            return tired ? MinerExpression.Annoyed : MinerExpression.Normal;
        }
    }
}
