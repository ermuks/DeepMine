using System;

namespace DeepMine
{
    /// <summary>
    /// Two clocks with one consistent pause policy:
    /// - SimTime: real-second simulation time (movement, mining, stamina, dialogue display, recruitment).
    /// - GameMinutes: accelerated environment time (sun, moon, weather, dialogue topics). 1 real s = 5 game minutes by default.
    /// Pause stops both. The debug speed multiplier scales both equally. No offline progress is ever added.
    /// </summary>
    public sealed class SimulationClock
    {
        public const double MinutesPerDay = 1440.0;
        public const float MaxFrameDelta = 0.1f;

        public double SimTime;
        public double GameMinutes;
        public bool Paused;
        public float SpeedMultiplier = 1f;
        public double EnvironmentMinutesPerRealSecond = 5.0;

        public int Day
        {
            get { return (int)Math.Floor(GameMinutes / MinutesPerDay) + 1; }
        }

        public double MinuteOfDay
        {
            get { return GameMinutes - Math.Floor(GameMinutes / MinutesPerDay) * MinutesPerDay; }
        }

        public double HourOfDay
        {
            get { return MinuteOfDay / 60.0; }
        }

        public double RealSecondsPerGameDay
        {
            get { return MinutesPerDay / EnvironmentMinutesPerRealSecond; }
        }

        /// <summary>Converts an unscaled frame delta into simulation delta and advances both clocks.</summary>
        public float Advance(float unscaledDelta)
        {
            if (Paused)
            { return 0f; }
            float clamped = unscaledDelta;
            if (clamped > MaxFrameDelta)
            {
                clamped = MaxFrameDelta;
            }
            if (clamped < 0f)
            {
                clamped = 0f;
            }
            float dt = clamped * SpeedMultiplier;
            AdvanceExact(dt);
            return dt;
        }

        public void AdvanceExact(double dt)
        {
            SimTime += dt;
            GameMinutes += dt * EnvironmentMinutesPerRealSecond;
        }

        public string FormatGameTime()
        {
            double m = MinuteOfDay;
            int hh = (int)(m / 60.0);
            int mm = (int)(m - hh * 60);
            return string.Format("DAY {0:00}  {1:00}:{2:00}", Day, hh, mm);
        }
    }
}
