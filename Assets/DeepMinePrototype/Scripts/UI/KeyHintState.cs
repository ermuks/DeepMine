namespace DeepMine
{
    /// <summary>
    /// The key notices of a save from before the key change (storyboard S4b): which key caps still stand round my miner,
    /// and the one-off answer to an old habit. Logic only; HudController.Cues draws it, DeviceSettings keeps it.
    /// A, D and Space go when first pressed; F and O when used, or 60 s after the first step with A or D.
    /// An old habit (Space for "find my miner", a tap of A for automation, W to jump) shows the new key for 2 s,
    /// once per habit per session, for three sessions; using F or O ends that for good.
    /// </summary>
    public sealed class KeyHintState
    {
        public const float FocusAutoSeconds = 60f;
        public const float HabitSeconds = 2f;
        public const float TapSeconds = 0.2f;

        private float firstMoveAt = -1f;
        private int habitsShown;
        private float habitLeft;

        /// <summary>KeyHints5 bits of the caps still owed.</summary>
        public int Bits { get; private set; }
        /// <summary>This session still answers old habits.</summary>
        public bool HabitsOn { get; private set; }
        /// <summary>The key being shown in answer to a habit (a KeyHints5 bit), 0 when none.</summary>
        public int HabitKey { get; private set; }
        /// <summary>F or O was used: the stored habit sessions are to be cleared.</summary>
        public bool HabitsEnded { get; private set; }

        public KeyHintState(int bits, bool habitsOn)
        {
            Bits = bits & KeyHints5.All;
            HabitsOn = habitsOn;
        }

        public bool Shows(int bit)
        {
            return (Bits & bit) != 0;
        }

        /// <summary>The key was pressed: its cap goes. Returns true when a bit changed (to be stored).</summary>
        public bool Used(int bit, float now)
        {
            bool changed = (Bits & bit) != 0;
            Bits &= ~bit;
            if ((bit & (KeyHints5.Left | KeyHints5.Right)) != 0 && firstMoveAt < 0f)
            {
                firstMoveAt = now;
            }
            if ((bit & (KeyHints5.Focus | KeyHints5.Automation)) != 0 && HabitsOn)
            {
                HabitsOn = false;
                HabitsEnded = true;
                HabitKey = 0;
                changed = true;
            }
            return changed;
        }

        /// <summary>Time passes: the F and O caps expire, a habit answer runs out. Returns true when a bit changed.</summary>
        public bool Tick(float now, float dt)
        {
            if (HabitKey != 0)
            {
                habitLeft -= dt;
                if (habitLeft <= 0f)
                {
                    HabitKey = 0;
                }
            }
            int late = KeyHints5.Focus | KeyHints5.Automation;
            if (firstMoveAt >= 0f && (Bits & late) != 0 && now - firstMoveAt >= FocusAutoSeconds)
            {
                Bits &= ~late;
                return true;
            }
            return false;
        }

        /// <summary>Space while the view was away from my miner: that used to bring the view back, which is F now.</summary>
        public bool JumpWhileAway()
        {
            return Habit(KeyHints5.Focus);
        }

        /// <summary>A let go after this long with my miner standing still: a tap of A used to open automation, which is O now.</summary>
        public bool LeftTapped(float heldSeconds, bool wasStanding)
        {
            if (heldSeconds >= TapSeconds || !wasStanding)
            { return false; }
            return Habit(KeyHints5.Automation);
        }

        /// <summary>W while walking: jumping is Space.</summary>
        public bool UpWhileWalking()
        {
            return Habit(KeyHints5.Jump);
        }

        private bool Habit(int key)
        {
            if (!HabitsOn || (habitsShown & key) != 0)
            { return false; }
            habitsShown |= key;
            HabitKey = key;
            habitLeft = HabitSeconds;
            return true;
        }
    }
}
