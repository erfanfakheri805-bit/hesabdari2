using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Application;

public class JournalServiceTests
{
    private static readonly DateOnly Date = new(2026, 11, 24); // 3 Azar 1405, period 9 of fiscal year 1405

    private static async Task<(LedgerFixture Ledger, TestChart Chart, Guid YearId)> SetUpAsync()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        return (ledger, chart, yearId);
    }

    private static Task<Guid> DraftAsync(LedgerFixture ledger, TestChart chart, decimal amount = 1000m, DateOnly? date = null) =>
        ledger.Journals.CreateDraftAsync(ledger.Command(
            date ?? Date,
            "سند آزمایشی",
            new JournalLineDraft(chart.Bank, amount, 0m),
            new JournalLineDraft(chart.Capital, 0m, amount)));

    private static async Task<string> CodeOfAsync(Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<DomainException>(action);
        return error.Code;
    }

    [Fact]
    public async Task CreateDraft_StoresADraftWithoutANumber()
    {
        var (ledger, chart, yearId) = await SetUpAsync();

        var id = await DraftAsync(ledger, chart);

        var entry = ledger.Data.Journals[id];
        Assert.Equal(DocumentState.Draft, entry.State);
        Assert.Null(entry.Number);
        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(yearId, entry.FiscalYearId);
        Assert.Equal(ledger.CompanyId, entry.CompanyId);
    }

    [Fact]
    public async Task CreateDraft_AllowsAnUnbalancedWorkInProgress()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var id = await ledger.Journals.CreateDraftAsync(ledger.Command(
            Date,
            "در حال تکمیل",
            new JournalLineDraft(chart.Bank, 1000m, 0m)));

        Assert.False(ledger.Data.Journals[id].IsBalanced);
    }

    [Fact]
    public async Task CreateDraft_ReceivableWithoutADetailAccount_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var code = await CodeOfAsync(() => ledger.Journals.CreateDraftAsync(ledger.Command(
            Date,
            "فروش",
            new JournalLineDraft(chart.Receivable, 100m, 0m),
            new JournalLineDraft(chart.Sales, 0m, 100m))));

        Assert.Equal(ErrorCodes.AccountDetailRequired, code);
        Assert.Empty(ledger.Data.Journals);
    }

    [Fact]
    public async Task CreateDraft_WithAnUnknownDetailAccount_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var code = await CodeOfAsync(() => ledger.Journals.CreateDraftAsync(ledger.Command(
            Date,
            "فروش",
            new JournalLineDraft(chart.Receivable, 100m, 0m, DetailAccountId: Guid.NewGuid()),
            new JournalLineDraft(chart.Sales, 0m, 100m))));

        Assert.Equal(ErrorCodes.DetailNotFound, code);
    }

    [Fact]
    public async Task CreateDraft_InactiveAccount_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();
        await ledger.Chart.SetActiveAsync(chart.Cash, false, LedgerFixture.User);

        var code = await CodeOfAsync(() => ledger.Journals.CreateDraftAsync(ledger.Command(
            Date,
            "نقدی",
            new JournalLineDraft(chart.Cash, 100m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 100m))));

        Assert.Equal(ErrorCodes.AccountInactive, code);
    }

    [Fact]
    public async Task CreateDraft_GeneralLevelAccount_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var code = await CodeOfAsync(() => ledger.Journals.CreateDraftAsync(ledger.Command(
            Date,
            "حساب کل",
            new JournalLineDraft(chart.CurrentAssetsGeneral, 100m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 100m))));

        Assert.Equal(ErrorCodes.AccountNotPostable, code);
    }

    [Fact]
    public async Task CreateDraft_UnknownAccount_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var code = await CodeOfAsync(() => ledger.Journals.CreateDraftAsync(ledger.Command(
            Date,
            "ناشناخته",
            new JournalLineDraft(Guid.NewGuid(), 100m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 100m))));

        Assert.Equal(ErrorCodes.AccountNotFound, code);
    }

    [Fact]
    public async Task CreateDraft_DateOutsideEveryFiscalYear_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var code = await CodeOfAsync(() => DraftAsync(ledger, chart, date: new DateOnly(2030, 1, 1)));

        Assert.Equal(ErrorCodes.FiscalNoYearForDate, code);
    }

    [Fact]
    public async Task CreateDraft_InAClosedFiscalYear_IsRejected()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        await ledger.FiscalYears.CloseAsync(yearId, LedgerFixture.User);

        var code = await CodeOfAsync(() => DraftAsync(ledger, chart));

        Assert.Equal(ErrorCodes.FiscalNotOpen, code);
    }

    [Fact]
    public async Task CreateDraft_InALockedPeriod_IsRejected()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        await ledger.FiscalYears.LockPeriodAsync(yearId, 9, LedgerFixture.User);

        var code = await CodeOfAsync(() => DraftAsync(ledger, chart));

        Assert.Equal(ErrorCodes.FiscalPeriodLocked, code);
    }

    [Fact]
    public async Task CreateDraft_RejectsInvalidLinesBeforeAnythingIsStored()
    {
        var (ledger, chart, _) = await SetUpAsync();

        var code = await CodeOfAsync(() => ledger.Journals.CreateDraftAsync(ledger.Command(
            Date,
            "نادرست",
            new JournalLineDraft(chart.Bank, 100m, 100m))));

        Assert.Equal(ErrorCodes.JournalLineBothSides, code);
        Assert.Empty(ledger.Data.Journals);
    }

    [Fact]
    public async Task Post_AssignsSequentialNumbers()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var first = await DraftAsync(ledger, chart);
        var second = await DraftAsync(ledger, chart, 2000m);

        var firstNumber = await ledger.Journals.PostAsync(first, LedgerFixture.User);
        var secondNumber = await ledger.Journals.PostAsync(second, LedgerFixture.User);

        Assert.Equal(1, firstNumber);
        Assert.Equal(2, secondNumber);
        Assert.Equal(DocumentState.Posted, ledger.Data.Journals[first].State);
        Assert.Equal(2, ledger.Data.Journals[second].Number);
    }

    [Fact]
    public async Task Post_Twice_IsRejected_AndDoesNotConsumeANumber()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var first = await DraftAsync(ledger, chart);
        var second = await DraftAsync(ledger, chart);
        await ledger.Journals.PostAsync(first, LedgerFixture.User);

        var code = await CodeOfAsync(() => ledger.Journals.PostAsync(first, LedgerFixture.User));
        var nextNumber = await ledger.Journals.PostAsync(second, LedgerFixture.User);

        Assert.Equal(ErrorCodes.JournalInvalidTransition, code);
        Assert.Equal(2, nextNumber);
    }

    [Fact]
    public async Task Post_UnbalancedDraft_IsRejected_KeepsTheDraft_AndDoesNotConsumeANumber()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var unbalanced = await ledger.Journals.CreateDraftAsync(ledger.Command(
            Date,
            "نامتراز",
            new JournalLineDraft(chart.Bank, 1000m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 900m)));
        var good = await DraftAsync(ledger, chart);

        var code = await CodeOfAsync(() => ledger.Journals.PostAsync(unbalanced, LedgerFixture.User));
        var number = await ledger.Journals.PostAsync(good, LedgerFixture.User);

        Assert.Equal(ErrorCodes.JournalUnbalanced, code);
        Assert.Equal(DocumentState.Draft, ledger.Data.Journals[unbalanced].State);
        Assert.Equal(1, number);
    }

    [Fact]
    public async Task Post_AfterThePeriodWasLocked_IsRejected()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        var id = await DraftAsync(ledger, chart);
        await ledger.FiscalYears.LockPeriodAsync(yearId, 9, LedgerFixture.User);

        var code = await CodeOfAsync(() => ledger.Journals.PostAsync(id, LedgerFixture.User));

        Assert.Equal(ErrorCodes.FiscalPeriodLocked, code);
        Assert.Equal(DocumentState.Draft, ledger.Data.Journals[id].State);
    }

    [Fact]
    public async Task Post_AfterAnAccountWasDeactivated_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var id = await DraftAsync(ledger, chart);
        await ledger.Chart.SetActiveAsync(chart.Bank, false, LedgerFixture.User);

        var code = await CodeOfAsync(() => ledger.Journals.PostAsync(id, LedgerFixture.User));

        Assert.Equal(ErrorCodes.AccountInactive, code);
    }

    [Fact]
    public async Task Approve_ThenPost_Works()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var id = await DraftAsync(ledger, chart);

        await ledger.Journals.ApproveAsync(id, "manager");
        Assert.Equal(DocumentState.Approved, ledger.Data.Journals[id].State);

        await ledger.Journals.PostAsync(id, "accountant");
        Assert.Equal(DocumentState.Posted, ledger.Data.Journals[id].State);
        Assert.Equal("accountant", ledger.Data.Journals[id].PostedBy);
    }

    [Fact]
    public async Task Reverse_PostsAnOffsettingEntry_AndMarksTheOriginalReversed()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        var originalId = await DraftAsync(ledger, chart, 5000m);
        await ledger.Journals.PostAsync(originalId, LedgerFixture.User);

        var result = await ledger.Journals.ReverseAsync(originalId, Date, "ابطال سند ۱", LedgerFixture.User);

        var original = ledger.Data.Journals[originalId];
        var reversal = ledger.Data.Journals[result.ReversalId];
        Assert.Equal(2, result.ReversalNumber);
        Assert.Equal(DocumentState.Reversed, original.State);
        Assert.Equal(result.ReversalId, original.ReversedById);
        Assert.Equal(DocumentState.Posted, reversal.State);
        Assert.Equal(JournalEntryType.Reversal, reversal.Type);
        Assert.Equal(originalId, reversal.ReversalOfId);

        // both documents stay in the books and cancel each other out
        var report = await ledger.Reports.GetTrialBalanceAsync(ledger.CompanyId, yearId);
        Assert.True(report.IsBalanced);
        Assert.Equal(10_000m, report.TotalDebit);
        Assert.All(report.Rows, row =>
        {
            Assert.Equal(0m, row.DebitBalance);
            Assert.Equal(0m, row.CreditBalance);
        });
    }

    [Fact]
    public async Task Reverse_OfADraft_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var id = await DraftAsync(ledger, chart);

        var code = await CodeOfAsync(() => ledger.Journals.ReverseAsync(id, Date, "x", LedgerFixture.User));

        Assert.Equal(ErrorCodes.JournalOnlyPostedReversible, code);
        Assert.Single(ledger.Data.Journals);
    }

    [Fact]
    public async Task Reverse_Twice_IsRejected()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var id = (await ledger.PostSimpleAsync(Date, chart.Bank, chart.Capital, 100m)).Id;
        await ledger.Journals.ReverseAsync(id, Date, "اول", LedgerFixture.User);

        var code = await CodeOfAsync(() => ledger.Journals.ReverseAsync(id, Date, "دوم", LedgerFixture.User));

        Assert.Equal(ErrorCodes.JournalOnlyPostedReversible, code);
    }

    [Fact]
    public async Task Reverse_IsStillPossibleAfterAnAccountWasDeactivated()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var id = (await ledger.PostSimpleAsync(Date, chart.Bank, chart.Capital, 100m)).Id;
        await ledger.Chart.SetActiveAsync(chart.Bank, false, LedgerFixture.User);

        var result = await ledger.Journals.ReverseAsync(id, Date, "ابطال", LedgerFixture.User);

        Assert.Equal(DocumentState.Posted, ledger.Data.Journals[result.ReversalId].State);
    }

    [Fact]
    public async Task Reverse_InALockedPeriod_IsRejected()
    {
        var (ledger, chart, yearId) = await SetUpAsync();
        var id = (await ledger.PostSimpleAsync(Date, chart.Bank, chart.Capital, 100m)).Id;
        await ledger.FiscalYears.LockPeriodAsync(yearId, 9, LedgerFixture.User);

        var code = await CodeOfAsync(() => ledger.Journals.ReverseAsync(id, Date, "ابطال", LedgerFixture.User));

        Assert.Equal(ErrorCodes.FiscalPeriodLocked, code);
        Assert.Equal(DocumentState.Posted, ledger.Data.Journals[id].State);
    }

    [Fact]
    public async Task Cancel_Draft_Works_ButAPostedEntryCannotBeCancelled()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var draft = await DraftAsync(ledger, chart);
        var posted = (await ledger.PostSimpleAsync(Date, chart.Bank, chart.Capital, 100m)).Id;

        await ledger.Journals.CancelAsync(draft, "ثبت اشتباه", LedgerFixture.User);
        var code = await CodeOfAsync(() => ledger.Journals.CancelAsync(posted, "تلاش", LedgerFixture.User));

        Assert.Equal(DocumentState.Cancelled, ledger.Data.Journals[draft].State);
        Assert.Equal(ErrorCodes.JournalInvalidTransition, code);
        Assert.Equal(DocumentState.Posted, ledger.Data.Journals[posted].State);
    }

    [Fact]
    public async Task UnknownEntry_IsReportedAsNotFound()
    {
        var (ledger, _, _) = await SetUpAsync();

        var code = await CodeOfAsync(() => ledger.Journals.PostAsync(Guid.NewGuid(), LedgerFixture.User));

        Assert.Equal(ErrorCodes.JournalNotFound, code);
    }

    [Fact]
    public async Task EveryStep_IsWrittenToTheAuditTrail()
    {
        var (ledger, chart, _) = await SetUpAsync();
        var id = await DraftAsync(ledger, chart);
        await ledger.Journals.PostAsync(id, "accountant");
        await ledger.Journals.ReverseAsync(id, Date, "ابطال", "manager");

        var actions = ledger.Data.Audit
            .Where(record => record.Action.StartsWith("journal.", StringComparison.Ordinal))
            .Select(record => record.Action + ":" + record.User)
            .ToArray();

        Assert.Equal(
            new[]
            {
                "journal.create:tester",
                "journal.post:accountant",
                "journal.create:manager",
                "journal.post:manager",
                "journal.reverse:manager"
            },
            actions);
        Assert.All(ledger.Data.Audit, record => Assert.Equal(ledger.Clock.UtcNow, record.At));
        var posted = ledger.Data.Audit.First(record => record.Action == "journal.post");
        Assert.Contains("state=Draft", posted.OldValue);
        Assert.Contains("state=Posted", posted.NewValue);
        Assert.Equal(id.ToString(), posted.EntityId);
    }
}
