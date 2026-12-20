using AccountingERP.Application.Journals;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Application;

public class JournalQueryTests
{
    private static async Task<(LedgerFixture Ledger, TestChart Chart, Guid YearId)> SetUpAsync()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        return (ledger, chart, yearId);
    }

    [Fact]
    public async Task List_ReturnsNewestFirst_WithTotalsCountsAndNumbers()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        await ledger.PostSimpleAsync(new DateOnly(2026, 11, 22), chart.Bank, chart.Capital, 1000m);
        await ledger.PostSimpleAsync(new DateOnly(2026, 11, 24), chart.Cash, chart.Capital, 250m);
        var draftId = await ledger.Journals.CreateDraftAsync(ledger.Command(
            new DateOnly(2026, 11, 26),
            "پیش‌نویس",
            new JournalLineDraft(chart.Bank, 70m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 70m)));

        var page = await ledger.Journals.ListAsync(ledger.CompanyId, yearId, 0, 10);

        Assert.Equal(3, page.TotalCount);
        Assert.Equal(
            new[] { new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 24), new DateOnly(2026, 11, 22) },
            page.Items.Select(item => item.Date).ToArray());
        var draft = page.Items[0];
        Assert.Equal(draftId, draft.Id);
        Assert.Null(draft.Number);
        Assert.Equal(DocumentState.Draft, draft.State);
        Assert.Equal(70m, draft.TotalDebit);
        Assert.Equal(70m, draft.TotalCredit);
        Assert.Equal(2, draft.LineCount);
        Assert.Equal(2, page.Items[1].Number);
        Assert.Equal(1, page.Items[2].Number);
        Assert.Equal(1000m, page.Items[2].TotalDebit);
    }

    [Fact]
    public async Task List_ReturnsOnePageAndTheFullCount()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        for (var day = 1; day <= 5; day++)
        {
            await ledger.PostSimpleAsync(new DateOnly(2026, 11, 22).AddDays(day), chart.Bank, chart.Capital, 100m * day);
        }

        var page = await ledger.Journals.ListAsync(ledger.CompanyId, yearId, 2, 2);

        Assert.Equal(5, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(
            new[] { new DateOnly(2026, 11, 25), new DateOnly(2026, 11, 24) },
            page.Items.Select(item => item.Date).ToArray());
    }

    [Fact]
    public async Task List_ClampsNegativeSkipAndTinyPages()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        await ledger.PostSimpleAsync(new DateOnly(2026, 11, 24), chart.Bank, chart.Capital, 100m);
        await ledger.PostSimpleAsync(new DateOnly(2026, 11, 25), chart.Bank, chart.Capital, 100m);

        var page = await ledger.Journals.ListAsync(ledger.CompanyId, yearId, -5, 0);

        Assert.Single(page.Items);
        Assert.Equal(2, page.TotalCount);
    }

    [Fact]
    public async Task Get_ReturnsTheEntryWithItsLines_AndRejectsUnknownIds()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var (id, _) = await ledger.PostSimpleAsync(new DateOnly(2026, 11, 24), chart.Bank, chart.Capital, 100m);

        var entry = await ledger.Journals.GetAsync(id);
        var error = await Assert.ThrowsAsync<DomainException>(() => ledger.Journals.GetAsync(Guid.NewGuid()));

        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(ErrorCodes.JournalNotFound, error.Code);
    }

    [Fact]
    public async Task CreatePosted_PostsInOneStep_AndAuditsBothSteps()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var (id, number) = await ledger.Journals.CreatePostedAsync(ledger.Command(
            new DateOnly(2026, 11, 24),
            "ثبت یک‌مرحله‌ای",
            new JournalLineDraft(chart.Bank, 500m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 500m)));

        Assert.Equal(1, number);
        Assert.Equal(DocumentState.Posted, ledger.Data.Journals[id].State);
        Assert.Equal(
            new[] { "journal.create", "journal.post" },
            ledger.Data.Audit.Where(record => record.Action.StartsWith("journal.", StringComparison.Ordinal)).Select(record => record.Action).ToArray());
    }

    [Fact]
    public async Task CreatePosted_RejectsAnUnbalancedEntry_LeavesNothing_AndKeepsTheNumber()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var error = await Assert.ThrowsAsync<DomainException>(() => ledger.Journals.CreatePostedAsync(ledger.Command(
            new DateOnly(2026, 11, 24),
            "نامتراز",
            new JournalLineDraft(chart.Bank, 500m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 400m))));
        var (_, number) = await ledger.PostSimpleAsync(new DateOnly(2026, 11, 24), chart.Bank, chart.Capital, 10m);

        Assert.Equal(ErrorCodes.JournalUnbalanced, error.Code);
        Assert.Single(ledger.Data.Journals);
        Assert.Equal(1, number);
    }

    [Fact]
    public async Task CreatePosted_InALockedPeriod_IsRejected()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        await ledger.FiscalYears.LockPeriodAsync(yearId, 9, LedgerFixture.User);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => ledger.PostSimpleAsync(new DateOnly(2026, 11, 24), chart.Bank, chart.Capital, 10m));

        Assert.Equal(ErrorCodes.FiscalPeriodLocked, error.Code);
        Assert.Empty(ledger.Data.Journals);
    }
}

public class VoucherServiceTests
{
    private static readonly DateOnly Date = new(2026, 11, 24);

    private static async Task<(LedgerFixture Ledger, TestChart Chart, Guid YearId)> SetUpAsync()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        return (ledger, chart, yearId);
    }

    [Fact]
    public async Task Receipt_DebitsCash_AndCreditsTheCustomersReceivable()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        await ledger.Journals.CreatePostedAsync(ledger.Command(
            Date,
            "فروش نسیه",
            new JournalLineDraft(chart.Receivable, 1000m, 0m, DetailAccountId: chart.Customer),
            new JournalLineDraft(chart.Sales, 0m, 1000m)));

        var (id, number) = await ledger.Vouchers.CreateAsync(new VoucherCommand(
            ledger.CompanyId, VoucherKind.Receipt, Date, chart.Cash, chart.Receivable, chart.Customer, 400m, "دریافت از مشتری", LedgerFixture.User));

        var entry = ledger.Data.Journals[id];
        Assert.Equal(2, number);
        Assert.Equal(DocumentState.Posted, entry.State);
        Assert.Equal(chart.Cash, entry.Lines[0].AccountId);
        Assert.Equal(400m, entry.Lines[0].Debit);
        Assert.Equal(chart.Receivable, entry.Lines[1].AccountId);
        Assert.Equal(400m, entry.Lines[1].Credit);
        Assert.Equal(chart.Customer, entry.Lines[1].DetailAccountId);
        Assert.Equal(400m, (await ledger.Reports.GetBalanceAsync(ledger.CompanyId, yearId, chart.Cash)).Net);
        Assert.Equal(600m, (await ledger.Reports.GetBalanceAsync(ledger.CompanyId, yearId, chart.Receivable, chart.Customer)).Net);
    }

    [Fact]
    public async Task Payment_DebitsTheSupplier_AndCreditsTheBank()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        await ledger.Vouchers.CreateAsync(new VoucherCommand(
            ledger.CompanyId, VoucherKind.Receipt, Date, chart.Bank, chart.Capital, null, 1000m, "سرمایه", LedgerFixture.User));

        var (id, _) = await ledger.Vouchers.CreateAsync(new VoucherCommand(
            ledger.CompanyId, VoucherKind.Payment, Date, chart.Bank, chart.Payable, chart.Supplier, 300m, "پرداخت به تأمین‌کننده", LedgerFixture.User));

        var entry = ledger.Data.Journals[id];
        Assert.Equal(chart.Payable, entry.Lines[0].AccountId);
        Assert.Equal(300m, entry.Lines[0].Debit);
        Assert.Equal(chart.Supplier, entry.Lines[0].DetailAccountId);
        Assert.Equal(chart.Bank, entry.Lines[1].AccountId);
        Assert.Equal(300m, entry.Lines[1].Credit);
        Assert.Equal(700m, (await ledger.Reports.GetBalanceAsync(ledger.CompanyId, yearId, chart.Bank)).Net);
        Assert.Equal(300m, (await ledger.Reports.GetBalanceAsync(ledger.CompanyId, yearId, chart.Payable, chart.Supplier)).Net);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task AmountsThatAreNotPositive_AreRejected(int amount)
    {
        var (ledger, chart, _) = await SetUpAsync();

        var error = await Assert.ThrowsAsync<DomainException>(() => ledger.Vouchers.CreateAsync(new VoucherCommand(
            ledger.CompanyId, VoucherKind.Receipt, Date, chart.Cash, chart.Capital, null, amount, "x", LedgerFixture.User)));

        Assert.Equal(ErrorCodes.VoucherAmountInvalid, error.Code);
        Assert.Empty(ledger.Data.Journals);
    }

    [Fact]
    public async Task ACounterAccountThatNeedsADetail_IsRejectedWithoutOne()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var error = await Assert.ThrowsAsync<DomainException>(() => ledger.Vouchers.CreateAsync(new VoucherCommand(
            ledger.CompanyId, VoucherKind.Receipt, Date, chart.Cash, chart.Receivable, null, 100m, "x", LedgerFixture.User)));

        Assert.Equal(ErrorCodes.AccountDetailRequired, error.Code);
        Assert.Empty(ledger.Data.Journals);
    }
}
