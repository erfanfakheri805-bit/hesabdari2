using AccountingERP.Application.Journals;
using AccountingERP.Application.Reports;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Journals;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Application;

public class LedgerServiceTests
{
    private static readonly DateOnly Day1 = new(2026, 11, 22);
    private static readonly DateOnly Day2 = new(2026, 11, 24);
    private static readonly DateOnly Day3 = new(2026, 12, 24);

    private static async Task<(LedgerFixture Ledger, TestChart Chart, Guid YearId)> BankLedgerAsync()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        await ledger.PostSimpleAsync(Day1, chart.Bank, chart.Capital, 1000m);
        await ledger.PostSimpleAsync(Day2, chart.Cash, chart.Bank, 200m);
        await ledger.PostSimpleAsync(Day3, chart.Bank, chart.Capital, 500m);
        return (ledger, chart, yearId);
    }

    [Fact]
    public async Task Ledger_ShowsTheRunningBalance()
    {
        var (ledger, chart, yearId) = await BankLedgerAsync();

        var result = await ledger.Ledger.GetAsync(ledger.CompanyId, yearId, chart.Bank, null, null, null, 0, 100);

        Assert.Equal(0m, result.OpeningBalance);
        Assert.Equal(3, result.TotalRowCount);
        Assert.Equal(new[] { 1000m, 800m, 1300m }, result.Rows.Select(row => row.Balance).ToArray());
        Assert.Equal(new[] { 1000m, 0m, 500m }, result.Rows.Select(row => row.Debit).ToArray());
        Assert.Equal(new[] { 0m, 200m, 0m }, result.Rows.Select(row => row.Credit).ToArray());
        Assert.Equal(new long?[] { 1, 2, 3 }, result.Rows.Select(row => row.Number).ToArray());
        Assert.Equal(1500m, result.TotalDebit);
        Assert.Equal(200m, result.TotalCredit);
        Assert.Equal(1300m, result.ClosingBalance);
    }

    [Fact]
    public async Task AFromDate_MovesEarlierLinesIntoTheOpeningBalance()
    {
        var (ledger, chart, yearId) = await BankLedgerAsync();

        var result = await ledger.Ledger.GetAsync(ledger.CompanyId, yearId, chart.Bank, null, Day2, null, 0, 100);

        Assert.Equal(1000m, result.OpeningBalance);
        Assert.Equal(new[] { 800m, 1300m }, result.Rows.Select(row => row.Balance).ToArray());
        Assert.Equal(500m, result.TotalDebit);
        Assert.Equal(200m, result.TotalCredit);
        Assert.Equal(1300m, result.ClosingBalance);
    }

    [Fact]
    public async Task AToDate_StopsTheLedger()
    {
        var (ledger, chart, yearId) = await BankLedgerAsync();

        var result = await ledger.Ledger.GetAsync(ledger.CompanyId, yearId, chart.Bank, null, null, new DateOnly(2026, 11, 30), 0, 100);

        Assert.Equal(new[] { 1000m, 800m }, result.Rows.Select(row => row.Balance).ToArray());
        Assert.Equal(800m, result.ClosingBalance);
    }

    [Fact]
    public async Task Paging_ReturnsAWindow_ButTotalsCoverEveryRow()
    {
        var (ledger, chart, yearId) = await BankLedgerAsync();

        var result = await ledger.Ledger.GetAsync(ledger.CompanyId, yearId, chart.Bank, null, null, null, 1, 1);

        Assert.Single(result.Rows);
        Assert.Equal(800m, result.Rows[0].Balance);
        Assert.Equal(3, result.TotalRowCount);
        Assert.Equal(1, result.Skip);
        Assert.Equal(1500m, result.TotalDebit);
        Assert.Equal(1300m, result.ClosingBalance);
    }

    [Fact]
    public async Task ADetailFilter_ShowsOneCustomerOnly()
    {
        var (ledger, chart, yearId) = await BankLedgerAsync();
        var second = await ledger.Chart.CreateDetailAsync(ledger.CompanyId, "10002", "مشتری دوم", LedgerFixture.User);
        await ledger.Journals.CreatePostedAsync(ledger.Command(
            Day2, "فروش اول", new JournalLineDraft(chart.Receivable, 700m, 0m, DetailAccountId: chart.Customer), new JournalLineDraft(chart.Sales, 0m, 700m)));
        await ledger.Journals.CreatePostedAsync(ledger.Command(
            Day2, "فروش دوم", new JournalLineDraft(chart.Receivable, 300m, 0m, DetailAccountId: second), new JournalLineDraft(chart.Sales, 0m, 300m)));

        var first = await ledger.Ledger.GetAsync(ledger.CompanyId, yearId, chart.Receivable, chart.Customer, null, null, 0, 100);
        var everyone = await ledger.Ledger.GetAsync(ledger.CompanyId, yearId, chart.Receivable, null, null, null, 0, 100);

        Assert.Equal(700m, first.ClosingBalance);
        Assert.Single(first.Rows);
        Assert.Equal(1000m, everyone.ClosingBalance);
        Assert.Equal(2, everyone.Rows.Count);
    }

    [Fact]
    public async Task Drafts_AreNotInTheLedger()
    {
        var (ledger, chart, yearId) = await BankLedgerAsync();
        await ledger.Journals.CreateDraftAsync(ledger.Command(
            Day3, "پیش‌نویس", new JournalLineDraft(chart.Bank, 9999m, 0m), new JournalLineDraft(chart.Capital, 0m, 9999m)));

        var result = await ledger.Ledger.GetAsync(ledger.CompanyId, yearId, chart.Bank, null, null, null, 0, 100);

        Assert.Equal(1300m, result.ClosingBalance);
        Assert.Equal(3, result.TotalRowCount);
    }

    [Fact]
    public async Task AnAccountWithoutLines_HasAnEmptyLedger()
    {
        var (ledger, chart, yearId) = await BankLedgerAsync();

        var result = await ledger.Ledger.GetAsync(ledger.CompanyId, yearId, chart.Cogs, null, null, null, 0, 100);

        Assert.Empty(result.Rows);
        Assert.Equal(0m, result.OpeningBalance);
        Assert.Equal(0m, result.ClosingBalance);
    }
}

public class FinancialStatementsTests
{
    private static async Task<(LedgerFixture Ledger, Guid YearId)> ScenarioAsync()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        var chart = await ledger.BuildChartAsync();
        await ledger.PostSmallBusinessScenarioAsync(chart, new DateOnly(2026, 11, 24));
        return (ledger, yearId);
    }

    [Fact]
    public async Task IncomeStatement_ShowsRevenueCostAndProfit()
    {
        var (ledger, yearId) = await ScenarioAsync();

        var income = await ledger.Statements.GetIncomeStatementAsync(ledger.CompanyId, yearId);

        Assert.Equal(350_000m, income.Revenues.Total);
        Assert.Equal(200_000m, income.Expenses.Total);
        Assert.Equal(150_000m, income.NetProfit);
        Assert.Contains(income.Revenues.Lines, line => line.Code == "4101" && line.Amount == 350_000m);
        Assert.Contains(income.Expenses.Lines, line => line.Code == "5101" && line.Amount == 200_000m);
    }

    [Fact]
    public async Task BalanceSheet_BalancesWithTheProfitOfThePeriod()
    {
        var (ledger, yearId) = await ScenarioAsync();

        var sheet = await ledger.Statements.GetBalanceSheetAsync(ledger.CompanyId, yearId);

        Assert.Equal(1_250_000m, sheet.Assets.Total);
        Assert.Equal(100_000m, sheet.Liabilities.Total);
        Assert.Equal(1_000_000m, sheet.Equity.Total);
        Assert.Equal(150_000m, sheet.CurrentProfit);
        Assert.Equal(1_250_000m, sheet.TotalLiabilitiesAndEquity);
        Assert.True(sheet.IsBalanced);
        Assert.Contains(sheet.Assets.Lines, line => line.Code == "1102" && line.Amount == 900_000m);
        Assert.Contains(sheet.Assets.Lines, line => line.Level == AccountLevel.Group && line.Amount == 1_250_000m);
    }

    [Fact]
    public async Task AnEmptyLedger_GivesEmptyBalancedStatements()
    {
        var ledger = new LedgerFixture();
        var yearId = await ledger.OpenFiscalYearAsync();
        await ledger.BuildChartAsync();

        var income = await ledger.Statements.GetIncomeStatementAsync(ledger.CompanyId, yearId);
        var sheet = await ledger.Statements.GetBalanceSheetAsync(ledger.CompanyId, yearId);

        Assert.Equal(0m, income.NetProfit);
        Assert.Empty(income.Revenues.Lines);
        Assert.True(sheet.IsBalanced);
    }

    [Fact]
    public async Task TheBalanceSheetDate_StopsTheStatement()
    {
        var (ledger, yearId) = await ScenarioAsync();

        var before = await ledger.Statements.GetBalanceSheetAsync(ledger.CompanyId, yearId, new DateOnly(2026, 11, 1));

        Assert.Equal(0m, before.Assets.Total);
        Assert.True(before.IsBalanced);
    }
}

public class CsvExporterTests
{
    [Fact]
    public void ABasicTable_IsWrittenWithCrLf()
    {
        var csv = CsvExporter.ToCsv(new[] { "کد", "عنوان" }, new[] { (IReadOnlyList<string>)new[] { "1101", "صندوق" } });

        Assert.Equal("کد,عنوان\r\n1101,صندوق\r\n", csv);
    }

    [Fact]
    public void FieldsWithCommasQuotesOrNewlines_AreQuoted()
    {
        var csv = CsvExporter.ToCsv(new[] { "a" }, new[]
        {
            (IReadOnlyList<string>)new[] { "x,y" },
            new[] { "say \"hi\"" },
            new[] { "line1\nline2" }
        });

        Assert.Equal("a\r\n\"x,y\"\r\n\"say \"\"hi\"\"\"\r\n\"line1\nline2\"\r\n", csv);
    }

    [Fact]
    public void TextThatASpreadsheetCouldRunAsAFormula_IsNeutralized()
    {
        var csv = CsvExporter.ToCsv(new[] { "a" }, new[]
        {
            (IReadOnlyList<string>)new[] { "=1+1" },
            new[] { "@SUM(A1)" },
            new[] { "+cmd" },
            new[] { "-5" },
            new[] { "-1250.5" }
        });

        Assert.Equal("a\r\n'=1+1\r\n'@SUM(A1)\r\n'+cmd\r\n-5\r\n-1250.5\r\n", csv);
    }

    [Fact]
    public void MissingFields_BecomeEmpty()
    {
        var csv = CsvExporter.ToCsv(new[] { "a", "b" }, new[] { (IReadOnlyList<string>)new string[] { "1", null! } });

        Assert.Equal("a,b\r\n1,\r\n", csv);
    }
}
