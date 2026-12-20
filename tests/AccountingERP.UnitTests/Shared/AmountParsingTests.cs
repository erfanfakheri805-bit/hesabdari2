using AccountingERP.Shared.Finance;

namespace AccountingERP.UnitTests.Shared;

public class AmountParsingTests
{
    [Theory]
    [InlineData("100", true, 1000L)]
    [InlineData("100", false, 100L)]
    [InlineData("0.5", true, 5L)]
    [InlineData("1,234,567", true, 12345670L)]
    [InlineData("\u06F1\u066C\u06F2\u06F5\u06F0", true, 12500L)]
    [InlineData("\u06F1\u066C\u06F2\u06F5\u06F0", false, 1250L)]
    public void TryParse_ConvertsTheTypedAmountToRials(string text, bool toman, long expectedRials)
    {
        var unit = toman ? CurrencyDisplayUnit.Toman : CurrencyDisplayUnit.Rial;

        Assert.True(AmountFormatter.TryParse(text, unit, out var rials));
        Assert.Equal((decimal)expectedRials, rials);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("12x")]
    [InlineData("1e5")]
    public void TryParse_RejectsBlankAndGarbage(string text)
    {
        Assert.False(AmountFormatter.TryParse(text, CurrencyDisplayUnit.Toman, out var rials));
        Assert.Equal(0m, rials);
    }

    [Theory]
    [InlineData(0L, true)]
    [InlineData(10L, true)]
    [InlineData(12345670L, true)]
    [InlineData(12345670L, false)]
    [InlineData(987654321000L, true)]
    public void Format_ThenTryParse_ReturnsTheSameAmount(long rials, bool toman)
    {
        var unit = toman ? CurrencyDisplayUnit.Toman : CurrencyDisplayUnit.Rial;
        var text = AmountFormatter.Format(rials, unit);

        Assert.True(AmountFormatter.TryParse(text, unit, out var parsed));
        Assert.Equal((decimal)rials, parsed);
    }

    [Fact]
    public void TryParse_RejectsAnAmountThatOverflows()
    {
        var huge = new string('9', 28);

        Assert.False(AmountFormatter.TryParse(huge, CurrencyDisplayUnit.Toman, out var rials));
        Assert.Equal(0m, rials);
    }
}
