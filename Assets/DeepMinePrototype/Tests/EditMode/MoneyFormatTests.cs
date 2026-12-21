using System;
using System.Globalization;
using System.Numerics;
using NUnit.Framework;

namespace DeepMine.Tests
{
    public class MoneyFormatTests
    {
        [TestCase(0L, "$0")]
        [TestCase(1L, "$0.01")]
        [TestCase(-9L, "-$0.09")]
        [TestCase(750L, "$7.5")]
        [TestCase(1001L, "$10.01")]
        [TestCase(12300L, "$123")]
        [TestCase(99999L, "$999.99")]
        [TestCase(100000L, "$1K")]
        [TestCase(150000L, "$1.5K")]
        [TestCase(150499L, "$1.5K")]
        [TestCase(-150500L, "-$1.51K")]
        [TestCase(99999499L, "$999.99K")]
        [TestCase(99999500L, "$1M")]
        [TestCase(123000000L, "$1.23M")]
        [TestCase(123499999L, "$1.23M")]
        [TestCase(123500000L, "$1.24M")]
        [TestCase(99999499999L, "$999.99M")]
        [TestCase(99999500000L, "$1B")]
        [TestCase(100000000000000L, "$1T")]
        [TestCase(long.MaxValue, "$92.23Qa")]
        [TestCase(long.MinValue, "-$92.23Qa")]
        public void CountsQuotesAndRatesUseTheSameCents(long cents, string expected)
        {
            Assert.AreEqual(expected, UiFmt.Money(cents));
            Assert.AreEqual(expected, UiFmt.MoneyRough(cents));
            Assert.AreEqual(expected, UiFmt.Money(new BigInteger(cents)));
            Assert.AreEqual(expected, UiFmt.MoneyRough(new BigInteger(cents)));
        }

        [Test]
        public void WalletRoundsAcrossEverySuffixIncludingTheLast()
        {
            string[] suffixes = { "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc", "e36" };
            BigInteger boundary = 100000;
            for (int i = 0; i < suffixes.Length; ++i, boundary *= 1000)
            {
                Assert.AreEqual("$1" + suffixes[i], UiFmt.Money(boundary));
                Assert.AreEqual("-$1" + suffixes[i], UiFmt.Money(-boundary));
                if (i == 0) continue;
                BigInteger carry = boundary - boundary / 200000;
                Assert.AreEqual("$999.99" + suffixes[i - 1], UiFmt.Money(carry - 1));
                Assert.AreEqual("$1" + suffixes[i], UiFmt.Money(carry));
                Assert.AreEqual("-$1" + suffixes[i], UiFmt.MoneyRough(-carry));
            }
        }

        [Test]
        public void ScientificNotationKeepsTheDollarExponentBeyondDoubleRange()
        {
            BigInteger scale = BigInteger.Pow(10, 399);
            Assert.AreEqual("$1.23e400", UiFmt.Money(1235 * scale - 1));
            Assert.AreEqual("-$1.24e400", UiFmt.Money(-1235 * scale));
            Assert.AreEqual("$1e401", UiFmt.Money(9995 * scale));
        }

        [TestCase("ko-KR", true)]
        [TestCase("ja-JP", false)]
        [TestCase("en-US", false)]
        [TestCase("fr-FR", false)]
        public void LanguageDoesNotChangeMoneyOrTurnOtherCountsIntoPrices(string culture, bool korean)
        {
            var oldCulture = CultureInfo.CurrentCulture;
            bool oldKorean = UiFmt.Korean;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                UiFmt.Korean = korean;
                Assert.AreEqual("$12.35K", UiFmt.Money(1234500));
                Assert.AreEqual("$1.23Qi", UiFmt.Money(123 * BigInteger.Pow(10, 18)));
                Assert.AreEqual("1.2K", UiFmt.Count(1299));
            }
            finally
            {
                UiFmt.Korean = oldKorean;
                CultureInfo.CurrentCulture = oldCulture;
            }
        }

        [Test]
        public void HudKeyTracksRoundedValueAndSuffix()
        {
            Assert.AreNotEqual(UiFmt.MoneyKey(1000), UiFmt.MoneyKey(1001));
            Assert.AreNotEqual(UiFmt.MoneyKey(100), UiFmt.MoneyKey(100000));
            Assert.AreNotEqual(UiFmt.MoneyKey(99999499), UiFmt.MoneyKey(99999500));
            Assert.AreEqual(UiFmt.MoneyKey(99999500), UiFmt.MoneyKey(100000000));
            Assert.AreEqual(UiFmt.MoneyKey(123000000), UiFmt.MoneyKey(123499999));
            Assert.AreNotEqual(UiFmt.MoneyKey(123499999), UiFmt.MoneyKey(123500000));
            Assert.AreEqual(-UiFmt.MoneyKey(long.MaxValue), UiFmt.MoneyKey(long.MinValue));
        }

        [Test]
        public void HudWidthCacheGroupsOnlyLabelsOfTheSameShape()
        {
            var shapes = new string[8];
            foreach (long amount in new long[] { 0, 1000, 10000, 10, 1010, 10010, 1, 1001, 10001, 99999 })
            {
                int id = UiFmt.MoneyShape(amount);
                Assert.That(id, Is.InRange(0, shapes.Length - 1));
                string value = UiFmt.Money(amount);
                string shape = value.Length + (value.Contains(".") ? "dot" : "whole");
                if (shapes[id] == null) shapes[id] = shape;
                else Assert.AreEqual(shapes[id], shape);
            }
            Assert.AreEqual(-1, UiFmt.MoneyShape(-1));
            Assert.AreEqual(-1, UiFmt.MoneyShape(100000));
            Assert.AreEqual(-1, UiFmt.MoneyShape(long.MaxValue));
        }

        [Test]
        public void HudPollingDoesNotAllocate()
        {
            long sum = UiFmt.MoneyKey(0) + UiFmt.MoneyShape(0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; ++i)
                sum += UiFmt.MoneyKey(long.MaxValue - i) + UiFmt.MoneyShape(i);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreNotEqual(0, sum);
            Assert.AreEqual(0L, allocated);
        }
    }
}
