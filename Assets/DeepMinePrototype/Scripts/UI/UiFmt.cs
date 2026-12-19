using System;
using System.Globalization;
using System.Numerics;

namespace DeepMine
{
    /// <summary>
    /// The one way the interface writes a number. Money: whole dollars (cents only under $10, where they are the
    /// whole amount), every digit up to $999,999, then three digits and a unit. Lengths: metres to one decimal under
    /// a kilometre, kilometres after. Weights without trailing zeros. Times as "42초 전", "12분", "1시간 23분".
    /// Every method builds a string: call it when the value changed, never per frame.
    /// </summary>
    public static class UiFmt
    {
        /// <summary>Set by the HUD when it is built: Korean counts past a trillion in 조, 경, 해 (no "Qa").</summary>
        public static bool Korean = true;
        /// <summary>
        /// The no-break space between a number and its unit (critique round 3, E3: "…30.3" and "m" wrapped onto two
        /// lines). Every unit this class writes is glued with it; Glue does the same for sentences put together elsewhere.
        /// </summary>
        public const string Nb = " ";
        private static readonly string[] units = { "m", "km", "cm", "kg", "g", "t", "s", "min", "h", "명", "초", "분", "시간" };

        private static readonly string[] western = { "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc" };
        private static readonly string[] koreanUnits = { "조", "경", "해", "자", "양" };
        private static readonly BigInteger million = new BigInteger(1000000);
        private static readonly BigInteger koreanFrom = BigInteger.Pow(10, 15);
        private static readonly BigInteger jo = BigInteger.Pow(10, 12);
        private static readonly BigInteger tenThousand = new BigInteger(10000);

        /// <summary>An amount of money or a price: "$7.50", "$20", "$1,200", "$999,999", "$1.62M", "$4.61경".</summary>
        public static string Money(BigInteger cents)
        {
            if (cents < 0)
            { return "-" + Money(-cents); }
            if (cents < 1000)
            {
                long c = (long)cents;
                return c % 100 == 0 ? "$" + (c / 100).ToString(CultureInfo.InvariantCulture) : "$" + (c / 100).ToString(CultureInfo.InvariantCulture) + "." + (c % 100).ToString("00", CultureInfo.InvariantCulture);
            }
            BigInteger dollars = cents / 100;
            if (dollars < million)
            { return "$" + ((long)dollars).ToString("N0", CultureInfo.InvariantCulture); }
            return "$" + Big(dollars, 3);
        }

        public static string Money(long cents)
        {
            return Money(new BigInteger(cents));
        }

        /// <summary>
        /// A number that changes when, and only when, Money(cents) would read differently (or, past a million, a little
        /// more often: its four leading digits). No string, no BigInteger: a count-up compares this every frame and
        /// formats only when it moved (critique round 2, P6). For amounts of zero or more.
        /// </summary>
        public static long MoneyKey(long cents)
        {
            if (cents < 1000)
            { return cents; }
            long dollars = cents / 100;
            if (dollars < 1000000)
            { return 1000000 + dollars; }
            int e = 0;
            long lead = dollars;
            while (lead >= 10000)
            {
                lead /= 10;
                e++;
            }
            return 1000000000L + e * 10000L + lead;
        }

        /// <summary>
        /// Which width Money(cents) is drawn in, for amounts under a million dollars (digits share one width in the
        /// interface font, so the width depends on the number of characters only): the same shape is the same width.
        /// -1 from a million on, where the unit and the dropped zeros change it.
        /// </summary>
        public static int MoneyShape(long cents)
        {
            if (cents < 1000)
            { return cents % 100 == 0 ? 0 : 1; }
            long dollars = cents / 100;
            if (dollars >= 1000000)
            { return -1; }
            int digits = 1;
            while (dollars >= 10)
            {
                dollars /= 10;
                digits++;
            }
            return 1 + digits;
        }

        /// <summary>A rate or an estimate, two digits: "$7.50", "$46", "$460", "$4.6K", "$46K", "$1.2M".</summary>
        public static string MoneyRough(BigInteger cents)
        {
            if (cents < 1000)
            { return Money(cents); }
            BigInteger dollars = cents / 100;
            if (dollars < 1000)
            { return "$" + ((long)dollars).ToString(CultureInfo.InvariantCulture); }
            if (dollars < million)
            {
                double k = (double)dollars / 1000.0;
                return "$" + k.ToString(k < 10.0 ? "0.#" : "0", CultureInfo.InvariantCulture) + "K";
            }
            return "$" + Big(dollars, 2);
        }

        /// <summary>A whole number of a million or more with `digits` significant digits and its unit.</summary>
        private static string Big(BigInteger v, int digits)
        {
            if (Korean && v >= koreanFrom)
            {
                // 조 = 10^12, then a new name every four digits.
                int unit = 0;
                BigInteger div = jo;
                while (unit < koreanUnits.Length - 1 && v >= div * tenThousand)
                {
                    div *= tenThousand;
                    unit++;
                }
                return Lead((double)(v * 100 / div) / 100.0, digits) + koreanUnits[unit];
            }
            int idx = 0;
            BigInteger d = million;
            while (idx < western.Length - 1 && v >= d * 1000)
            {
                d *= 1000;
                idx++;
            }
            return Lead((double)(v * 100 / d) / 100.0, digits) + western[idx];
        }

        /// <summary>1.62, 16.2, 162, 1,620: as many decimals as the digit count leaves.</summary>
        private static string Lead(double x, int digits)
        {
            if (x >= 100.0 || digits <= 1)
            { return Math.Floor(x).ToString("N0", CultureInfo.InvariantCulture); }
            if (x >= 10.0)
            { return (Math.Floor(x * 10.0) / 10.0).ToString(digits >= 3 ? "0.#" : "0", CultureInfo.InvariantCulture); }
            return (Math.Floor(x * 100.0) / 100.0).ToString(digits >= 3 ? "0.##" : "0.#", CultureInfo.InvariantCulture);
        }

        /// <summary>A depth or a length: "0 m", "30.2 m", "999.9 m", "10.24 km", "100.0 km".</summary>
        public static string Length(double meters)
        {
            if (meters < 0.05)
            { return "0" + Nb + "m"; }
            if (meters < 999.95)
            { return meters.ToString("0.#", CultureInfo.InvariantCulture) + Nb + "m"; }
            return (meters / 1000.0).ToString(meters < 100000.0 ? "0.##" : "0.#", CultureInfo.InvariantCulture) + Nb + "km";
        }

        /// <summary>A weight: "150 g", "5 kg", "8.37 kg", "12.5 kg", "1.2 t".</summary>
        public static string Mass(long grams)
        {
            grams /= Math.Max(1, Fmt.MassDivisor);
            if (grams < 1000)
            { return grams.ToString(CultureInfo.InvariantCulture) + Nb + "g"; }
            if (grams < 1000000)
            { return (grams / 1000.0).ToString(grams < 10000 ? "0.##" : "0.#", CultureInfo.InvariantCulture) + Nb + "kg"; }
            double t = grams / 1000000.0;
            if (t < 1000.0)
            { return t.ToString(t < 10.0 ? "0.##" : "0.#", CultureInfo.InvariantCulture) + Nb + "t"; }
            return Big(new BigInteger(t), 3) + Nb + "t";
        }

        // The capsule always uses kg, including at the first strike and above a tonne.
        // Keep the extra precision near zero and the limit so that the last few grams
        // cannot turn an empty, nearly full or overfilled pack into the wrong state.
        public static string PackKilograms(long grams, long capacity)
        {
            double perKg = 1000.0 * Math.Max(1, Fmt.MassDivisor);
            bool precise = grams < perKg * .01 || Math.Abs(grams - capacity) < perKg * .01;
            return (grams / perKg).ToString(precise ? "0.#####" : "0.##", CultureInfo.InvariantCulture);
        }

        public static string PackLimit(long capacity)
        {
            return PackKilograms(capacity, capacity) + Nb + "kg";
        }

        public static string Stamina(float value)
        {
            if (value <= 0f) return "0";
            // Even a sliver of stamina permits another strike.
            return value < .005f ? "<0.01" : value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>A head count on a badge: exact up to 999, then "1.2K", "12K".</summary>
        public static string Count(int n)
        {
            if (n < 1000)
            { return n.ToString(CultureInfo.InvariantCulture); }
            return (Math.Floor(n / 100.0) / 10.0).ToString(n < 10000 ? "0.#" : "0", CultureInfo.InvariantCulture) + "K";
        }

        /// <summary>
        /// What a moment ago looks like in steps coarse enough to hold still: 0 "방금", 1..5 tens of seconds, then
        /// 100 + minutes, then 10000 + hours. A label is rewritten only when this number changes.
        /// </summary>
        public static int AgoStep(double seconds)
        {
            if (seconds < 10.0)
            { return 0; }
            if (seconds < 60.0)
            { return (int)(seconds / 10.0); }
            if (seconds < 3600.0)
            { return 100 + (int)(seconds / 60.0); }
            return 10000 + (int)Math.Min(90000.0, seconds / 3600.0);
        }

        public static string Ago(int step, Localization loc)
        {
            if (step <= 0)
            { return loc.T("fmt.ago_now"); }
            if (step < 100)
            { return Glue(loc.F("fmt.ago_s", step * 10)); }
            if (step < 10000)
            { return Glue(loc.F("fmt.ago_m", step - 100)); }
            return Glue(loc.F("fmt.ago_h", step - 10000));
        }

        /// <summary>How long something took: "45초", "12분", "3시간 20분".</summary>
        public static string Span(double seconds, Localization loc)
        {
            if (seconds < 60.0)
            { return Glue(loc.F("fmt.span_s", (int)seconds)); }
            long minutes = (long)(seconds / 60.0);
            if (minutes < 60)
            { return Glue(loc.F("fmt.span_m", minutes)); }
            return Glue(loc.F("fmt.span_hm", minutes / 60, minutes % 60));
        }

        /// <summary>"04:18".</summary>
        public static string Clock(int seconds)
        {
            return (seconds / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// A sentence the host put together (mode hint, world tooltip) in the interface's number format: ".00" after a
        /// dollar amount goes, and so does a separator left with nothing behind it ("… · $3,000 · ").
        /// </summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s))
            { return s; }
            if (s.IndexOf(".00", StringComparison.Ordinal) >= 0)
            {
                System.Text.StringBuilder b = new System.Text.StringBuilder(s.Length);
                bool money = false;
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    if (c == '$')
                    {
                        money = true;
                    }
                    else if (money && c == '.' && i + 2 < s.Length && s[i + 1] == '0' && s[i + 2] == '0' && (i + 3 >= s.Length || !char.IsDigit(s[i + 3])))
                    {
                        i += 2;
                        money = false;
                        continue;
                    }
                    else if (money && !char.IsDigit(c) && c != ',')
                    {
                        money = false;
                    }
                    b.Append(c);
                }
                s = b.ToString();
            }
            while (s.IndexOf(" ·  · ", StringComparison.Ordinal) >= 0)
            {
                s = s.Replace(" ·  · ", " · ");
            }
            s = s.Trim();
            while (s.EndsWith("·", StringComparison.Ordinal))
            {
                s = s.Substring(0, s.Length - 1).TrimEnd();
            }
            return Glue(s);
        }

        /// <summary>
        /// A sentence with every space between a digit and a unit ("0.20 m", "12 km/h", "45 s") made a no-break space, so
        /// a line never breaks between the two. Returns the same string when there is nothing to change. Builds a
        /// string: call it when the text changed, never per frame.
        /// </summary>
        public static string Glue(string s)
        {
            if (string.IsNullOrEmpty(s))
            { return s; }
            System.Text.StringBuilder b = null;
            for (int i = 1; i < s.Length - 1; i++)
            {
                if (s[i] != ' ' || !char.IsDigit(s[i - 1]) || !UnitAt(s, i + 1))
                { continue; }
                if (b == null)
                {
                    b = new System.Text.StringBuilder(s);
                }
                b[i] = ' ';
            }
            return b != null ? b.ToString() : s;
        }

        /// <summary>A unit's letters start at `at` and end there (a word of its own: "m" but not "mining").</summary>
        private static bool UnitAt(string s, int at)
        {
            int end = at;
            while (end < s.Length && char.IsLetter(s[end]))
            {
                end++;
            }
            int length = end - at;
            if (length == 0)
            { return false; }
            for (int u = 0; u < units.Length; u++)
            {
                if (units[u].Length == length && string.CompareOrdinal(s, at, units[u], 0, length) == 0)
                { return true; }
            }
            return false;
        }
    }
}
