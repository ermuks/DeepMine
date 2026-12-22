using System;
using System.Globalization;
using System.Numerics;

namespace DeepMine
{
    /// <summary>
    /// Dollar amounts use up to two decimals and a common suffix from $1K in every language.
    /// Lengths: metres to one decimal under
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

        private static readonly string[] moneyUnits = { "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc" };

        // Keep hundredths of the displayed unit. Round once, using the highest
        // discarded group only, so $999,994.99 doesn't round twice to $1M.
        private static int MoneyParts(long cents, out int unit)
        {
            ulong amount = cents < 0 ? unchecked((ulong)-cents) : (ulong)cents;
            unit = 0;
            bool roundUp = false;
            while (amount >= 100000)
            {
                roundUp = amount % 1000 >= 500;
                amount /= 1000;
                unit++;
            }
            if (roundUp) amount++;
            if (amount < 100000) return (int)amount;
            unit++;
            return 100;
        }

        // At most three whole digits, two fractional digits and a suffix.
        // The count-up allocates only the finished label on a changed value.
        private static string MoneyText(bool negative, int hundredths, string suffix)
        {
            Span<char> text = stackalloc char[24];
            int i = 0;
            if (negative) text[i++] = '-';
            text[i++] = '$';
            int whole = hundredths / 100;
            if (whole >= 100) text[i++] = (char)('0' + whole / 100);
            if (whole >= 10) text[i++] = (char)('0' + whole / 10 % 10);
            text[i++] = (char)('0' + whole % 10);
            if (hundredths % 100 != 0)
            {
                text[i++] = '.';
                text[i++] = (char)('0' + hundredths / 10 % 10);
                if (hundredths % 10 != 0) text[i++] = (char)('0' + hundredths % 10);
            }
            foreach (char c in suffix) text[i++] = c;
            return new string(text.Slice(0, i));
        }

        public static string Money(long cents)
        {
            int value = MoneyParts(cents, out int unit);
            return MoneyText(cents < 0, value, moneyUnits[unit]);
        }

        public static string Money(BigInteger cents)
        {
            if (cents >= long.MinValue && cents <= long.MaxValue) return Money((long)cents);

            // Beyond Int64, take the exact leading digits rather than rounding
            // the wallet through a double. The last two input digits are cents.
            string digits = BigInteger.Abs(cents).ToString(CultureInfo.InvariantCulture);
            int exponent = digits.Length - 3;
            int unit = exponent / 3;
            bool scientific = unit >= moneyUnits.Length;
            int keep = scientific ? 3 : 3 + exponent % 3;
            int value = 0;
            for (int i = 0; i < keep; i++) value = value * 10 + (digits[i] - '0');
            if (digits[keep] >= '5') value++;
            if (value == (scientific ? 1000 : 100000))
            {
                value = 100;
                unit++;
                exponent++;
            }
            string suffix = unit < moneyUnits.Length ? moneyUnits[unit] : "e" + exponent.ToString(CultureInfo.InvariantCulture);
            return MoneyText(cents.Sign < 0, value, suffix);
        }

        public static string MoneyRough(long cents) => Money(cents);
        public static string MoneyRough(BigInteger cents) => Money(cents);

        /// <summary>The signed, rounded display value and its unit. No allocations on HUD updates.</summary>
        public static long MoneyKey(long cents)
        {
            int value = MoneyParts(cents, out int unit);
            long key = unit * 100000L + value;
            return cents < 0 ? -key : key;
        }

        /// <summary>Cache widths by digit count and decimal point. Measure signs and suffixes directly.</summary>
        public static int MoneyShape(long cents)
        {
            if (cents < 0 || cents >= 100000) return -1;
            int digits = cents < 1000 ? 1 : cents < 10000 ? 2 : 3;
            if (cents % 100 == 0) return digits - 1;
            return digits + (cents % 10 == 0 ? 2 : 3);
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
        public static string PackKilograms(long grams, long capacity, bool cart = false)
        {
            double perKg = 1000.0 * Math.Max(1, Fmt.MassDivisor);
            bool precise = grams < perKg * .01 || Math.Abs(grams - capacity) < perKg * .01 ||
                           (cart && Math.Abs(grams - capacity * .5) < perKg * .01);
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
