using System.Globalization;
using AccountingERP.Shared.Finance;

namespace AccountingERP.UnitTests.Shared;

public class RoundingPolicyTests
{
    [Theory]
    [InlineData("2.5", "3")]
    [InlineData("-2.5", "-3")]
    [InlineData("2.4", "2")]
    [InlineData("0.5", "1")]
    [InlineData("1.49", "1")]
    public void RialPolicy_RoundsHalfAwayFromZero(string input, string expected)
    {
        var value = decimal.Parse(input, CultureInfo.InvariantCulture);
        var rounded = RoundingPolicy.Rial.Apply(value);

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), rounded);
    }

    [Fact]
    public void TwoDecimalPolicy_RoundsExactDecimalMidpointsUp()
    {
        Assert.Equal(1.01m, RoundingPolicy.TwoDecimals.Apply(1.005m));
        Assert.Equal(-1.01m, RoundingPolicy.TwoDecimals.Apply(-1.005m));
    }

    [Fact]
    public void IsExact_DetectsExtraPrecision()
    {
        Assert.True(RoundingPolicy.Rial.IsExact(1500m));
        Assert.True(RoundingPolicy.Rial.IsExact(1500.0m));
        Assert.False(RoundingPolicy.Rial.IsExact(1500.5m));
        Assert.True(RoundingPolicy.TwoDecimals.IsExact(1500.25m));
        Assert.False(RoundingPolicy.TwoDecimals.IsExact(1500.255m));
    }
}

public class MoneyAllocatorTests
{
    [Fact]
    public void Allocate_SplitsHundredByThree_GivingTheRemainderToTheFirst()
    {
        var parts = MoneyAllocator.Allocate(100m, new[] { 1m, 1m, 1m }, 0);

        Assert.Equal(new[] { 34m, 33m, 33m }, parts);
    }

    [Fact]
    public void Allocate_UsesLargestRemainder()
    {
        var parts = MoneyAllocator.Allocate(10.00m, new[] { 1m, 2m }, 2);

        Assert.Equal(new[] { 3.33m, 6.67m }, parts);
    }

    [Fact]
    public void Allocate_AlwaysSumsToTheTotal()
    {
        var weightSets = new[]
        {
            new[] { 1m, 1m, 1m },
            new[] { 1m, 2m, 3m },
            new[] { 0.5m, 0.25m, 0.25m },
            new[] { 7m, 0m, 3m },
            new[] { 1m, 1m, 1m, 1m, 1m, 1m, 1m }
        };

        foreach (var weights in weightSets)
        {
            for (var total = 0; total <= 1000; total++)
            {
                var parts = MoneyAllocator.Allocate(total, weights, 0);

                Assert.Equal((decimal)total, parts.Sum());
                Assert.All(parts, part => Assert.True(part >= 0m));
            }
        }
    }

    [Fact]
    public void Allocate_NeverGivesAZeroWeightAnything()
    {
        var parts = MoneyAllocator.Allocate(1m, new[] { 7m, 0m, 3m }, 0);

        Assert.Equal(new[] { 1m, 0m, 0m }, parts);
    }

    [Fact]
    public void Allocate_HandlesNegativeTotals()
    {
        var parts = MoneyAllocator.Allocate(-100m, new[] { 1m, 1m, 1m }, 0);

        Assert.Equal(new[] { -34m, -33m, -33m }, parts);
        Assert.Equal(-100m, parts.Sum());
    }

    [Fact]
    public void Allocate_IsDeterministic()
    {
        var first = MoneyAllocator.Allocate(1_000_001m, new[] { 3m, 3m, 4m }, 0);
        var second = MoneyAllocator.Allocate(1_000_001m, new[] { 3m, 3m, 4m }, 0);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Allocate_BuildsAnInstallmentScheduleThatAddsUp()
    {
        var installments = MoneyAllocator.Allocate(10_000_000m, new decimal[12].Select(_ => 1m).ToArray(), 0);

        Assert.Equal(12, installments.Length);
        Assert.Equal(10_000_000m, installments.Sum());
        Assert.True(installments.Max() - installments.Min() <= 1m);
    }

    [Fact]
    public void Allocate_RejectsInvalidInput()
    {
        Assert.Throws<ArgumentException>(() => MoneyAllocator.Allocate(100m, Array.Empty<decimal>(), 0));
        Assert.Throws<ArgumentException>(() => MoneyAllocator.Allocate(100m, new[] { 0m, 0m }, 0));
        Assert.Throws<ArgumentException>(() => MoneyAllocator.Allocate(100m, new[] { 1m, -1m }, 0));
        Assert.Throws<ArgumentException>(() => MoneyAllocator.Allocate(100.5m, new[] { 1m, 1m }, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MoneyAllocator.Allocate(100m, new[] { 1m }, -1));
    }
}

public class AmountFormatterTests
{
    [Fact]
    public void Format_UsesPersianDigitsAndSeparatorsByDefault()
    {
        Assert.Equal(
            "\u06F1\u066C\u06F2\u06F3\u06F4\u066C\u06F5\u06F6\u06F7",
            AmountFormatter.Format(1234567m, CurrencyDisplayUnit.Rial));
    }

    [Fact]
    public void Format_CanUseAsciiDigitsAndALabel()
    {
        Assert.Equal(
            "1,000 ریال",
            AmountFormatter.Format(1000m, CurrencyDisplayUnit.Rial, persianDigits: false, withLabel: true));
        Assert.Equal("-1,500", AmountFormatter.Format(-1500m, CurrencyDisplayUnit.Rial, persianDigits: false));
    }

    [Fact]
    public void Format_ConvertsToTomanForDisplayOnly()
    {
        Assert.Equal(
            "\u06F1\u06F2\u06F3\u066C\u06F4\u06F5\u06F7",
            AmountFormatter.Format(1234567m, CurrencyDisplayUnit.Toman));
        Assert.Equal(
            "\u06F1\u06F2\u06F3\u066C\u06F4\u06F5\u06F6\u066B\u06F7",
            AmountFormatter.Format(1234567m, CurrencyDisplayUnit.Toman, decimals: 1));
    }

    [Fact]
    public void Format_SupportsAnyConfiguredUnit()
    {
        var redenominated = new CurrencyDisplayUnit("NEW", "واحد جدید", 10_000m);

        Assert.Equal("123", AmountFormatter.Format(1_230_000m, redenominated, persianDigits: false));
    }

    [Fact]
    public void Format_RejectsAnInvalidUnit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AmountFormatter.Format(1m, new CurrencyDisplayUnit("X", "x", 0m)));
    }
}
