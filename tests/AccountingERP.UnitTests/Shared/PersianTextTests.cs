using System.Globalization;
using AccountingERP.Shared.Persian;

namespace AccountingERP.UnitTests.Shared;

public class PersianTextTests
{
    [Fact]
    public void NormalizeLetters_ConvertsArabicYehAndKafToPersian()
    {
        const string input = "\u0639\u0644\u064A \u0643\u0631\u064A\u0645";
        const string expected = "\u0639\u0644\u06CC \u06A9\u0631\u06CC\u0645";
        Assert.Equal(expected, PersianText.NormalizeLetters(input));
    }

    [Fact]
    public void NormalizeLetters_RemovesTatweelAndDiacritics()
    {
        const string input = "\u06A9\u0650\u062A\u0640\u0627\u0628";
        Assert.Equal("\u06A9\u062A\u0627\u0628", PersianText.NormalizeLetters(input));
    }

    [Fact]
    public void NormalizeLetters_HandlesNullAndEmpty()
    {
        Assert.Equal(string.Empty, PersianText.NormalizeLetters(null));
        Assert.Equal(string.Empty, PersianText.NormalizeLetters(string.Empty));
    }

    [Fact]
    public void ToLatinDigits_HandlesPersianAndArabicIndicDigits()
    {
        Assert.Equal("12345", PersianText.ToLatinDigits("\u06F1\u06F2\u06F3\u0664\u0665"));
    }

    [Fact]
    public void ToPersianDigits_ConvertsAsciiDigits()
    {
        Assert.Equal(
            "\u06F1\u06F4\u06F0\u06F5/\u06F0\u06F9/\u06F0\u06F3",
            PersianText.ToPersianDigits("1405/09/03"));
    }

    [Fact]
    public void SearchKey_IgnoresZwnjAndArabicLetterVariants()
    {
        const string typedWithArabicLetters = "\u0645\u064A\u200C\u062E\u0648\u0627\u0647\u0645";
        const string typedPlain = "\u0645\u06CC\u062E\u0648\u0627\u0647\u0645";
        Assert.Equal(PersianText.SearchKey(typedPlain), PersianText.SearchKey(typedWithArabicLetters));
    }

    [Fact]
    public void SearchKey_UnifiesDigitsAndCollapsesWhitespace()
    {
        Assert.Equal("abc 12", PersianText.SearchKey("  ABC \t \u06F1\u06F2 "));
    }

    [Fact]
    public void ContainsNormalized_FindsPartialMatchesAcrossLetterVariants()
    {
        const string stored = "\u0639\u0644\u06CC \u0631\u0636\u0627\u06CC\u06CC";
        Assert.True(PersianText.ContainsNormalized(stored, "\u0639\u0644\u064A"));
        Assert.False(PersianText.ContainsNormalized("\u0639\u0644\u06CC", "\u0645\u0631\u062A\u0636\u06CC"));
        Assert.True(PersianText.ContainsNormalized("anything", string.Empty));
    }

    [Theory]
    [InlineData("1,250,000", "1250000")]
    [InlineData("\u06F1\u066C\u06F2\u06F5\u06F0\u066C\u06F0\u06F0\u06F0", "1250000")]
    [InlineData("12.5", "12.5")]
    [InlineData("\u06F1\u06F2\u066B\u06F5", "12.5")]
    [InlineData("-100", "-100")]
    [InlineData("  42  ", "42")]
    public void TryParseAmount_ParsesSupportedFormats(string input, string expected)
    {
        Assert.True(PersianText.TryParseAmount(input, out var value));
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1e5")]
    [InlineData("12.5.1")]
    [InlineData("1-2")]
    public void TryParseAmount_RejectsInvalidText(string input)
    {
        Assert.False(PersianText.TryParseAmount(input, out _));
    }
}
