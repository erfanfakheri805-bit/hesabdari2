using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Journals;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Application;

public class ScenarioTests
{
    private static readonly DateOnly Date = new(2026, 11, 24);

    /// <summary>
    /// The reference scenario of the specification: capital 1,000,000; purchase 200,000; sale 350,000;
    /// customer payment 150,000; supplier payment 100,000. Assumption: the whole purchased stock is sold,
    /// so the cost of goods sold is 200,000 and the profit is 150,000.
    /// </summary>
    [Fact]
    public async Task SmallBusinessScenario_BalancesAndReconciles()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        var numbers = new List<long>();

        async Task PostAsync(string description, params JournalLineDraft[] lines)
        {
            var id = await ledger.Journals.CreateDraftAsync(ledger.Command(Date, description, lines));
            numbers.Add(await ledger.Journals.PostAsync(id, LedgerFixture.User));
        }

        await PostAsync(
            "واریز سرمایه به بانک",
            new JournalLineDraft(chart.Bank, 1_000_000m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 1_000_000m));
        await PostAsync(
            "خرید نسیه کالا",
            new JournalLineDraft(chart.Inventory, 200_000m, 0m),
            new JournalLineDraft(chart.Payable, 0m, 200_000m, DetailAccountId: chart.Supplier));
        await PostAsync(
            "فروش نسیه کالا",
            new JournalLineDraft(chart.Receivable, 350_000m, 0m, DetailAccountId: chart.Customer),
            new JournalLineDraft(chart.Sales, 0m, 350_000m));
        await PostAsync(
            "بهای تمام\u200Cشدهٔ کالای فروش\u200Cرفته",
            new JournalLineDraft(chart.Cogs, 200_000m, 0m),
            new JournalLineDraft(chart.Inventory, 0m, 200_000m));
        await PostAsync(
            "دریافت وجه از مشتری",
            new JournalLineDraft(chart.Cash, 150_000m, 0m),
            new JournalLineDraft(chart.Receivable, 0m, 150_000m, DetailAccountId: chart.Customer));
        await PostAsync(
            "پرداخت به تأمین\u200Cکننده از بانک",
            new JournalLineDraft(chart.Payable, 100_000m, 0m, DetailAccountId: chart.Supplier),
            new JournalLineDraft(chart.Bank, 0m, 100_000m));

        // document numbers are contiguous
        Assert.Equal(Enumerable.Range(1, 6).Select(n => (long)n).ToArray(), numbers.ToArray());

        // debit equals credit across the whole ledger
        var report = await ledger.Reports.GetTrialBalanceAsync(ledger.CompanyId, yearId);
        Assert.True(report.IsBalanced);
        Assert.Equal(2_000_000m, report.TotalDebit);
        Assert.Equal(2_000_000m, report.TotalCredit);

        async Task<decimal> NetAsync(Guid account, Guid? detail = null) =>
            (await ledger.Reports.GetBalanceAsync(ledger.CompanyId, yearId, account, detail)).Net;

        // positive = debit balance, negative = credit balance
        var bank = await NetAsync(chart.Bank);
        var cash = await NetAsync(chart.Cash);
        var receivable = await NetAsync(chart.Receivable);
        var inventory = await NetAsync(chart.Inventory);
        var payable = await NetAsync(chart.Payable);
        var capital = await NetAsync(chart.Capital);
        var sales = await NetAsync(chart.Sales);
        var cogs = await NetAsync(chart.Cogs);

        Assert.Equal(900_000m, bank);
        Assert.Equal(150_000m, cash);
        Assert.Equal(200_000m, receivable);
        Assert.Equal(0m, inventory);
        Assert.Equal(-100_000m, payable);
        Assert.Equal(-1_000_000m, capital);
        Assert.Equal(-350_000m, sales);
        Assert.Equal(200_000m, cogs);

        // customer and supplier balances (detail accounts)
        Assert.Equal(200_000m, await NetAsync(chart.Receivable, chart.Customer));
        Assert.Equal(-100_000m, await NetAsync(chart.Payable, chart.Supplier));
        Assert.Equal(0m, await NetAsync(chart.Receivable, Guid.NewGuid()));

        // profit and the accounting equation: assets = liabilities + equity + profit
        var profit = -sales - cogs;
        Assert.Equal(150_000m, profit);
        var assets = bank + cash + receivable + inventory;
        Assert.Equal(1_250_000m, assets);
        Assert.Equal(assets, -payable + -capital + profit);

        // the group row rolls up its children
        var assetsGroup = report.Rows.Single(row => row.Code == "1");
        Assert.Equal(AccountLevel.Group, assetsGroup.Level);
        Assert.Equal(1_250_000m, assetsGroup.DebitBalance);
        Assert.Equal(0m, assetsGroup.CreditBalance);
    }
}

public class TrialBalanceTests
{
    private static readonly DateOnly Azar = new(2026, 11, 24);
    private static readonly DateOnly Dey = new(2026, 12, 24);

    [Fact]
    public async Task OnlyPostedEntriesCountInTheBooks()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        await ledger.PostSimpleAsync(Azar, chart.Bank, chart.Capital, 1000m);

        var draft = await ledger.Journals.CreateDraftAsync(ledger.Command(
            Azar,
            "پیش\u200Cنویس",
            new JournalLineDraft(chart.Bank, 500m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 500m)));
        var cancelled = await ledger.Journals.CreateDraftAsync(ledger.Command(
            Azar,
            "باطل",
            new JournalLineDraft(chart.Bank, 700m, 0m),
            new JournalLineDraft(chart.Capital, 0m, 700m)));
        await ledger.Journals.CancelAsync(cancelled, "اشتباه", LedgerFixture.User);

        var report = await ledger.Reports.GetTrialBalanceAsync(ledger.CompanyId, yearId);

        Assert.Equal(1000m, report.TotalDebit);
        Assert.Equal(DocumentState.Draft, DocumentStateOf(ledger, draft));
    }

    [Fact]
    public async Task DateFilters_NarrowTheReport()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        await ledger.PostSimpleAsync(Azar, chart.Bank, chart.Capital, 1000m);
        await ledger.PostSimpleAsync(Dey, chart.Bank, chart.Capital, 2000m);

        var all = await ledger.Reports.GetTrialBalanceAsync(ledger.CompanyId, yearId);
        var untilAzarEnd = await ledger.Reports.GetTrialBalanceAsync(ledger.CompanyId, yearId, to: new DateOnly(2026, 12, 21));
        var deyOnly = await ledger.Reports.GetTrialBalanceAsync(ledger.CompanyId, yearId, from: new DateOnly(2026, 12, 22));

        Assert.Equal(3000m, all.TotalDebit);
        Assert.Equal(1000m, untilAzarEnd.TotalDebit);
        Assert.Equal(2000m, deyOnly.TotalDebit);
    }

    [Fact]
    public async Task Rows_RollUpToGeneralAndGroupAccounts_AndAreSortedByCode()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        await ledger.PostSimpleAsync(Azar, chart.Bank, chart.Capital, 1000m);
        await ledger.PostSimpleAsync(Azar, chart.Cash, chart.Capital, 500m);

        var report = await ledger.Reports.GetTrialBalanceAsync(ledger.CompanyId, yearId);

        Assert.Equal(
            new[] { "1", "11", "1101", "1102", "3", "31", "3101" },
            report.Rows.Select(row => row.Code).ToArray());
        Assert.Equal(1500m, report.Rows.Single(row => row.Code == "1").DebitBalance);
        Assert.Equal(1500m, report.Rows.Single(row => row.Code == "11").DebitBalance);
        Assert.Equal(1500m, report.Rows.Single(row => row.Code == "3").CreditBalance);
        Assert.Equal(0m, report.Rows.Single(row => row.Code == "3").DebitBalance);
    }

    [Fact]
    public async Task EmptyLedger_GivesAnEmptyBalancedReport()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        await ledger.BuildChartAsync();

        var report = await ledger.Reports.GetTrialBalanceAsync(ledger.CompanyId, yearId);

        Assert.Empty(report.Rows);
        Assert.True(report.IsBalanced);
        Assert.Equal(0m, report.TotalDebit);
    }

    private static DocumentState DocumentStateOf(LedgerFixture ledger, Guid id) => ledger.Data.Journals[id].State;
}
