using AccountingERP.Domain.Accounts;

namespace AccountingERP.Application.Reports;

public sealed record StatementLine(string Code, string Title, AccountLevel Level, decimal Amount);

public sealed record StatementSection(string Title, IReadOnlyList<StatementLine> Lines, decimal Total);

public sealed record IncomeStatement(StatementSection Revenues, StatementSection Expenses, decimal NetProfit);

public sealed record BalanceSheet(
    StatementSection Assets,
    StatementSection Liabilities,
    StatementSection Equity,
    decimal CurrentProfit,
    decimal TotalLiabilitiesAndEquity)
{
    /// <summary>Assets = liabilities + equity + profit of the period.</summary>
    public bool IsBalanced => Assets.Total == TotalLiabilitiesAndEquity;
}

/// <summary>
/// Income statement (صورت سود و زیان) and balance sheet (ترازنامه), derived from the same trial balance
/// every other report uses, grouped by account nature. Memorandum accounts are left out.
/// </summary>
public sealed class FinancialStatementsService
{
    private readonly TrialBalanceService _trialBalance;

    public FinancialStatementsService(TrialBalanceService trialBalance)
    {
        _trialBalance = trialBalance;
    }

    public async Task<IncomeStatement> GetIncomeStatementAsync(
        Guid companyId,
        Guid fiscalYearId,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var report = await _trialBalance.GetTrialBalanceAsync(companyId, fiscalYearId, from, to, cancellationToken);
        return BuildIncome(report.Rows);
    }

    public async Task<BalanceSheet> GetBalanceSheetAsync(
        Guid companyId,
        Guid fiscalYearId,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var report = await _trialBalance.GetTrialBalanceAsync(companyId, fiscalYearId, null, to, cancellationToken);
        var income = BuildIncome(report.Rows);
        var assets = Section("دارایی\u200Cها", report.Rows, AccountNature.Asset, creditNormal: false);
        var liabilities = Section("بدهی\u200Cها", report.Rows, AccountNature.Liability, creditNormal: true);
        var equity = Section("حقوق صاحبان سرمایه", report.Rows, AccountNature.Equity, creditNormal: true);
        return new BalanceSheet(assets, liabilities, equity, income.NetProfit, liabilities.Total + equity.Total + income.NetProfit);
    }

    private static IncomeStatement BuildIncome(IReadOnlyList<TrialBalanceRow> rows)
    {
        var revenues = Section("درآمد\u200Cها", rows, AccountNature.Revenue, creditNormal: true);
        var expenses = Section("بهای تمام\u200Cشده و هزینه\u200Cها", rows, AccountNature.Expense, creditNormal: false);
        return new IncomeStatement(revenues, expenses, revenues.Total - expenses.Total);
    }

    private static StatementSection Section(string title, IReadOnlyList<TrialBalanceRow> rows, AccountNature nature, bool creditNormal)
    {
        var lines = rows
            .Where(row => row.Nature == nature)
            .Select(row => new StatementLine(row.Code, row.Title, row.Level, creditNormal ? row.Credit - row.Debit : row.Debit - row.Credit))
            .ToList();
        var total = lines.Where(line => line.Level == AccountLevel.Group).Sum(line => line.Amount);
        return new StatementSection(title, lines, total);
    }
}
