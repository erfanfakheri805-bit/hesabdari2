using AccountingERP.Application.Journals;
using AccountingERP.Shared.Finance;

namespace AccountingERP.UnitTests.Application;

/// <summary>Amounts typed in the form are read in the unit the screens show (rial or toman) and stored as rials.</summary>
public class JournalFormUnitTests
{
    private static readonly Guid Account = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static JournalFormLine Row(Guid account, string? debit, string? credit) =>
        new(account, null, debit, credit, null);

    [Fact]
    public void Totals_ReadTypedAmountsAsTomans_WhenTheScreensShowTomans()
    {
        var totals = JournalForm.Totals(
            new[] { Row(Account, "100", null), Row(Other, null, "100") },
            CurrencyDisplayUnit.Toman);

        Assert.Equal(1000m, totals.Debit);
        Assert.Equal(1000m, totals.Credit);
        Assert.True(totals.IsBalanced);
    }

    [Fact]
    public void Totals_ReadTypedAmountsAsRials_ByDefault()
    {
        var totals = JournalForm.Totals(new[] { Row(Account, "100", null), Row(Other, null, "100") });

        Assert.Equal(100m, totals.Debit);
        Assert.Equal(100m, totals.Credit);
    }

    [Fact]
    public void ToDrafts_StoreRials_WhateverUnitWasTyped()
    {
        var lines = new[] { Row(Account, "25", null), Row(Other, null, "25") };

        var inTomans = JournalForm.ToDrafts(lines, CurrencyDisplayUnit.Toman);
        var inRials = JournalForm.ToDrafts(lines, CurrencyDisplayUnit.Rial);

        Assert.Equal(250m, inTomans[0].Debit);
        Assert.Equal(250m, inTomans[1].Credit);
        Assert.Equal(25m, inRials[0].Debit);
        Assert.Equal(25m, inRials[1].Credit);
    }

    [Fact]
    public void TryParse_ConvertsTomansToRials_AndKeepsBlankAsZero()
    {
        Assert.True(JournalForm.TryParse("\u06F1\u066C\u06F2\u06F5\u06F0", CurrencyDisplayUnit.Toman, out var typed));
        Assert.Equal(12500m, typed);

        Assert.True(JournalForm.TryParse("  ", CurrencyDisplayUnit.Toman, out var blank));
        Assert.Equal(0m, blank);

        Assert.False(JournalForm.TryParse("abc", CurrencyDisplayUnit.Toman, out _));
    }
}
