using System;

namespace DeepMine
{
    public enum WeatherKind
    {
        Clear = 0,
        Cloudy = 1,
        Rain = 2,
        Snow = 3,
        Fog = 4
    }

    /// <summary>
    /// Environment-only time and weather. Deterministic from (world seed, game time) so a reload reproduces it exactly.
    /// Nothing here touches production, movement speed or efficiency.
    /// </summary>
    public sealed class EnvironmentState
    {
        public const double SegmentMinutes = 240.0;
        public const double TransitionMinutes = 25.0;

        private readonly ulong seed;
        public double SunriseHour = 6.0;
        public double SunsetHour = 18.0;

        public WeatherKind Current;
        public WeatherKind Previous;
        public float Blend;
        public float RainIntensity;
        public float SnowIntensity;
        public float FogIntensity;
        public float CloudCover;
        public float Daylight;
        public float SunProgress;
        public float MoonProgress;
        public bool IsDay;
        private long lastSegment = long.MinValue;

        public event Action<WeatherKind, WeatherKind> WeatherChanged;

        public EnvironmentState(ulong seed)
        {
            this.seed = seed;
        }

        public bool IsRaining
        {
            get { return RainIntensity > 0.3f; }
        }

        public bool IsSnowing
        {
            get { return SnowIntensity > 0.3f; }
        }

        public WeatherKind WeatherAtSegment(long segment)
        {
            if (segment <= 0)
            { return WeatherKind.Clear; }
            float r = DMath.HashTo01(DMath.Hash2(segment, 77, seed));
            if (r < 0.46f)
            { return WeatherKind.Clear; }
            if (r < 0.70f)
            { return WeatherKind.Cloudy; }
            if (r < 0.88f)
            { return WeatherKind.Rain; }
            if (r < 0.93f)
            { return WeatherKind.Snow; }
            return WeatherKind.Fog;
        }

        public void Update(double gameMinutes)
        {
            long seg = (long)Math.Floor(gameMinutes / SegmentMinutes);
            double into = gameMinutes - seg * SegmentMinutes;
            WeatherKind cur = WeatherAtSegment(seg);
            WeatherKind prev = WeatherAtSegment(seg - 1);
            if (seg != lastSegment)
            {
                bool notify = lastSegment != long.MinValue && cur != Current;
                WeatherKind old = Current;
                lastSegment = seg;
                Current = cur;
                Previous = prev;
                if (notify && WeatherChanged != null)
                {
                    WeatherChanged(old, cur);
                }
            }
            Blend = (float)Math.Min(1.0, into / TransitionMinutes);
            RainIntensity = Mix(prev == WeatherKind.Rain, cur == WeatherKind.Rain);
            SnowIntensity = Mix(prev == WeatherKind.Snow, cur == WeatherKind.Snow);
            FogIntensity = Mix(prev == WeatherKind.Fog, cur == WeatherKind.Fog);
            float cloudPrev = CloudOf(prev);
            float cloudCur = CloudOf(cur);
            CloudCover = cloudPrev + (cloudCur - cloudPrev) * Blend;

            double hour = (gameMinutes - Math.Floor(gameMinutes / 1440.0) * 1440.0) / 60.0;
            double dayLen = SunsetHour - SunriseHour;
            IsDay = hour >= SunriseHour && hour < SunsetHour;
            SunProgress = (float)((hour - SunriseHour) / dayLen);
            double nightLen = 24.0 - dayLen;
            double nightHour = hour >= SunsetHour ? hour - SunsetHour : hour + 24.0 - SunsetHour;
            MoonProgress = (float)(nightHour / nightLen);
            float sunHeight = IsDay ? (float)Math.Sin(Math.PI * SunProgress) : 0f;
            float twilight = 0f;
            double toRise = SunriseHour - hour;
            double sinceSet = hour - SunsetHour;
            if (!IsDay && toRise >= 0 && toRise < 1.0)
            {
                twilight = (float)(1.0 - toRise);
            }
            if (!IsDay && sinceSet >= 0 && sinceSet < 1.0)
            {
                twilight = (float)(1.0 - sinceSet);
            }
            Daylight = Math.Max((float)Math.Sqrt(Math.Max(0f, sunHeight)), twilight * 0.35f);
            Daylight *= 1f - CloudCover * 0.25f;
        }

        private float Mix(bool prev, bool cur)
        {
            float a = prev ? 1f : 0f;
            float b = cur ? 1f : 0f;
            return a + (b - a) * Blend;
        }

        private static float CloudOf(WeatherKind k)
        {
            switch (k)
            {
                case WeatherKind.Cloudy:
                    return 0.7f;
                case WeatherKind.Rain:
                    return 1f;
                case WeatherKind.Snow:
                    return 0.85f;
                case WeatherKind.Fog:
                    return 0.5f;
                default:
                    return 0.15f;
            }
        }
    }
}
