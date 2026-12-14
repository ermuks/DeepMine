using System;

namespace DeepMine
{
    /// <summary>Kinds of player input the automation verification counts (AUTOMATION_SPEC section 2.5).</summary>
    public enum InterventionKind
    {
        BuildLift,
        ExtendLift,
        BuildOutpost,
        BuildBridge,
        Demolish,
        ZoneSet,
        ZoneClear,
        Order,
        Call,
        Hire,
        Dismiss,
        Upgrade,
        Recall,
        Policy,
        PlayerDig,
        PlayerMove,
        Count
    }

    /// <summary>
    /// Counts player interventions. Only player-input paths call it (through GameWorld.NoteIntervention); automation code
    /// never does, so "interventions before / after automation" compares what the player had to do.
    /// </summary>
    public sealed class InterventionCounter
    {
        public readonly long[] Total = new long[(int)InterventionKind.Count];
        public readonly double[] LastAt = new double[(int)InterventionKind.Count];
        /// <summary>Management interventions: every kind except policy changes and the player's own digging and walking.</summary>
        public long Management;

        public static bool IsManagement(InterventionKind k)
        {
            return k != InterventionKind.Policy && k != InterventionKind.PlayerDig && k != InterventionKind.PlayerMove;
        }

        public void Note(InterventionKind k, double now)
        {
            int i = (int)k;
            if (i < 0 || i >= Total.Length)
            { return; }
            Total[i]++;
            LastAt[i] = now;
            if (IsManagement(k))
            {
                Management++;
            }
        }

        public void Clear()
        {
            Array.Clear(Total, 0, Total.Length);
            Array.Clear(LastAt, 0, LastAt.Length);
            Management = 0;
        }

        /// <summary>Restores the totals from a save (Management is recomputed).</summary>
        public void Restore(long[] totals)
        {
            Clear();
            if (totals == null)
            { return; }
            for (int i = 0; i < totals.Length && i < Total.Length; i++)
            {
                Total[i] = totals[i];
                if (IsManagement((InterventionKind)i))
                {
                    Management += totals[i];
                }
            }
        }
    }
}
