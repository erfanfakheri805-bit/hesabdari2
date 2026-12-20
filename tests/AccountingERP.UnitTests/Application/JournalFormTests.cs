using AccountingERP.Application.Journals;
using AccountingERP.Domain.Common;

namespace AccountingERP.UnitTests.Application;

public class JournalFormTests
{
    private static readonly Guid Account = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static JournalFormLine Row(Guid? account, string? debit, string? credit, string? description = null, Guid? detail = null) =>
        new(account, detail, debit, credit, description);

    [Fact]
    public void Totals_AcceptPersianDigitsAndSeparators()
    {
        var totals = JournalForm.Totals(new[]
        {
            Row(Account, "\u06F1\u066C\u06F2\u06F0\u06F0", null),
            Row(Other, null, "1,200")
        });

        Assert.Equal(1200m, totals.Debit);
        Assert.Equal(1200m, totals.Credit);
        Assert.Equal(0m, totals.Difference);
        Assert.True(totals.IsBalanced);
        Assert.False(totals.HasInvalidAmount);
    }

    [Fact]
    public void Totals_ShowTheDifference_WhenNotBalanced()
    {
        var totals = JournalForm.Totals(new[] { Row(Account, "1000", null), Row(Other, null, "900") });

        Assert.Equal(100m, totals.Difference);
        Assert.False(totals.IsBalanced);
    }

    [Fact]
    public void Totals_FlagUnreadableAmounts()
    {
        var totals = JournalForm.Totals(new[] { Row(Account, "12x", null), Row(Other, null, "5") });

        Assert.True(totals.HasInvalidAmount);
        Assert.False(totals.IsBalanced);
        Assert.Equal(5m, totals.Credit);
    }

    [Fact]
    public void AnEmptyForm_IsNotBalanced()
    {
        var totals = JournalForm.Totals(Array.Empty<JournalFormLine>());

        Assert.False(totals.IsBalanced);
        Assert.Equal(0m, totals.Debit);
    }

    [Fact]
    public void IsEmpty_RecognizesUntouchedRows()
    {
        Assert.True(JournalForm.IsEmpty(Row(null, null, null)));
        Assert.True(JournalForm.IsEmpty(Row(null, "  ", "", " ")));
        Assert.False(JournalForm.IsEmpty(Row(Account, null, null)));
        Assert.False(JournalForm.IsEmpty(Row(null, "5", null)));
        Assert.False(JournalForm.IsEmpty(Row(null, null, null, "شرح")));
        Assert.False(JournalForm.IsEmpty(Row(null, null, null, detail: Guid.NewGuid())));
    }

    [Fact]
    public void ToDrafts_BuildsTheDomainLines()
    {
        var detail = Guid.NewGuid();

        var drafts = JournalForm.ToDrafts(new[]
        {
            Row(Account, "\u06F1\u06F5\u06F0\u06F0", null, "بدهکار", detail),
            Row(Other, "", "1500")
        });

        Assert.Equal(2, drafts.Count);
        Assert.Equal(Account, drafts[0].AccountId);
        Assert.Equal(1500m, drafts[0].Debit);
        Assert.Equal(0m, drafts[0].Credit);
        Assert.Equal(detail, drafts[0].DetailAccountId);
        Assert.Equal("بدهکار", drafts[0].Description);
        Assert.Equal(1500m, drafts[1].Credit);
    }

    [Fact]
    public void ToDrafts_NamesTheRowWithAnUnreadableAmount()
    {
        var error = Assert.Throws<DomainException>(() => JournalForm.ToDrafts(new[]
        {
            Row(Account, "100", null),
            Row(Other, null, "abc")
        }));

        Assert.Equal(ErrorCodes.JournalFormAmountInvalid, error.Code);
        Assert.Equal(2, error.Args["line"]);
    }

    [Fact]
    public void ToDrafts_WithoutRows_IsRejected()
    {
        var error = Assert.Throws<DomainException>(() => JournalForm.ToDrafts(Array.Empty<JournalFormLine>()));

        Assert.Equal(ErrorCodes.JournalFormNoLines, error.Code);
    }

    [Fact]
    public void ToDrafts_LeavesAMissingAccountForTheDomainToReport()
    {
        var drafts = JournalForm.ToDrafts(new[] { Row(null, "100", null) });

        Assert.Equal(Guid.Empty, drafts[0].AccountId);
    }

    [Theory]
    [InlineData("1405/09/03")]
    [InlineData("1405-9-3")]
    [InlineData("\u06F1\u06F4\u06F0\u06F5/\u06F0\u06F9/\u06F0\u06F3")]
    public void ParseDate_ReadsJalaliDates(string text)
    {
        Assert.Equal(new DateOnly(2026, 11, 24), JournalForm.ParseDate(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("امروز")]
    [InlineData("1405/13/01")]
    [InlineData("2026-11-24x")]
    public void ParseDate_RejectsAnythingElse(string text)
    {
        var error = Assert.Throws<DomainException>(() => JournalForm.ParseDate(text));

        Assert.Equal(ErrorCodes.JournalFormDateInvalid, error.Code);
    }

    [Fact]
    public void TryParse_TreatsBlankAsZero()
    {
        Assert.True(JournalForm.TryParse(null, out var empty));
        Assert.Equal(0m, empty);
        Assert.True(JournalForm.TryParse("  ", out var blank));
        Assert.Equal(0m, blank);
        Assert.False(JournalForm.TryParse("1e5", out _));
    }
}
