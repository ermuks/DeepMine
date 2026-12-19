using System.Globalization;

namespace DeepMine
{
    /// <summary>What the mine itself says was done (facts of the save): a step whose fact holds is never asked for.</summary>
    public struct TutorialFacts
    {
        public bool Dug;
        public bool Sold;
        public bool Upgraded;
        public bool HireUnlocked;
        public bool Hired;
    }

    /// <summary>
    /// The first-run tutorial as a step machine with no screen of its own (storyboard S6, S6b): eight steps, each begun
    /// and ended by what the player does. Nothing is confirmed, nothing is locked, a step already done is passed over.
    /// Walking and placing are actions of this session (NoteMoved, NoteDeployed); the rest are facts.
    /// The walk counts however the miner was sent (a right click). Nobody jumps any more: the jump step is passed over
    /// at once (its number stays, for saved steps).
    /// </summary>
    public sealed class TutorialController
    {
        public const int Move = 0;
        public const int Jump = 1;
        public const int Dig = 2;
        public const int Sell = 3;
        public const int Upgrade = 4;
        public const int Unlock = 5;
        public const int Hire = 6;
        public const int Deploy = 7;
        public const int Steps = 8;
        /// <summary>Two steps were added in front (walk, jump): a step saved by the old tutorial moves on by this many.</summary>
        public const int LegacyShift = 2;
        public const double MoveMetres = 0.5;
        /// <summary>The last step (drag a worker to a place) is an offer: left alone this long, it goes away by itself.</summary>
        public const float DeployOfferSeconds = 90f;
        private const string Tag = "v2";

        private double movedMetres;
        private bool deployed;
        private float offerTime;

        /// <summary>Current step, -1 when the tutorial is not running.</summary>
        public int Step { get; private set; }

        public bool Active
        {
            get { return Step >= 0; }
        }

        public TutorialController()
        {
            Step = -1;
        }

        /// <summary>From the first step, with nothing done yet.</summary>
        public void Start()
        {
            Resume(0);
        }

        /// <summary>At a saved step (-1: not running). The session's actions start empty: steps before it are behind.</summary>
        public void Resume(int step)
        {
            Step = step < 0 ? -1 : (step >= Steps ? Steps - 1 : step);
            movedMetres = 0.0;
            deployed = false;
            offerTime = 0f;
        }

        public void Skip()
        {
            Step = -1;
        }

        public void NoteMoved(double metres)
        {
            if (metres > 0.0)
            {
                movedMetres += metres;
            }
        }

        public void NoteDeployed()
        {
            deployed = true;
        }

        /// <summary>Time the last step has been on offer; past DeployOfferSeconds it counts as done.</summary>
        public void TickOffer(float dt)
        {
            if (Step == Deploy)
            {
                offerTime += dt;
            }
        }

        public bool Done(int step, TutorialFacts f)
        {
            switch (step)
            {
                case Move: return movedMetres >= MoveMetres;
                case Jump: return true;
                case Dig: return f.Dug;
                case Sell: return f.Sold;
                case Upgrade: return f.Upgraded;
                case Unlock: return f.HireUnlocked;
                case Hire: return f.Hired;
                case Deploy: return deployed || offerTime >= DeployOfferSeconds;
            }
            return true;
        }

        /// <summary>
        /// Passes every step that is done, in one call (so a player ahead of the tutorial is never shown a step for a frame).
        /// Returns true when the step changed; Step is -1 once the last one is done.
        /// </summary>
        public bool Advance(TutorialFacts f, bool stageRules = false)
        {
            if (Step < 0)
            { return false; }
            int next = Step;
            // A stage player may dig before walking. New hires go to work at
            // departure, so the classic crew placement lesson does not apply.
            while (next < Steps && (Done(next, f) ||
                (stageRules && ((next == Move && f.Dug) || next == Deploy))))
            {
                next++;
            }
            if (next == Step)
            { return false; }
            Step = next >= Steps ? -1 : next;
            return true;
        }

        /// <summary>The mine was started over: a tutorial under way begins again, one that is over stays over (code review L5).</summary>
        public static int AfterRestart(int step)
        {
            return step < 0 ? -1 : Move;
        }

        /// <summary>The old tutorial's step k is the new step k + 2; "over" stays over.</summary>
        public static int Migrate(int legacyStep)
        {
            if (legacyStep < 0)
            { return -1; }
            int s = legacyStep + LegacyShift;
            return s >= Steps ? Steps - 1 : s;
        }

        /// <summary>
        /// The progress file: "v2 3" now, a bare number from before the key change (legacy is set and the step migrated).
        /// False when the text is neither.
        /// </summary>
        public static bool Parse(string text, out int step, out bool legacy)
        {
            step = -1;
            legacy = false;
            if (text == null)
            { return false; }
            text = text.Trim();
            int raw;
            if (text.StartsWith(Tag + " ", System.StringComparison.Ordinal))
            {
                if (!int.TryParse(text.Substring(Tag.Length + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out raw))
                { return false; }
                step = raw < 0 ? -1 : (raw >= Steps ? Steps - 1 : raw);
                return true;
            }
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out raw))
            { return false; }
            legacy = true;
            step = Migrate(raw);
            return true;
        }

        public static string Format(int step)
        {
            return Tag + " " + step.ToString(CultureInfo.InvariantCulture);
        }
    }
}
