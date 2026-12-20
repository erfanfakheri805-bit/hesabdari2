using AccountingERP.Application.Abstractions;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.Shared.Calendar;

namespace AccountingERP.Application.Reports;

/// <summary>The big numbers of the dashboard. Receivables and payables are shown as positive amounts.</summary>
public sealed record DashboardTotals(decimal CashAndBank, decimal Receivables, decimal Payables, decimal Revenue, decimal Expenses)
{
    public decimal Profit => Revenue - Expenses;
}

/// <summary>Revenue and expenses of one fiscal period (month).</summary>
public sealed record MonthlyFigure(int Number, string Title, decimal Revenue, decimal Expenses);

public sealed record DashboardData(
    DashboardTotals Totals,
    IReadOnlyList<MonthlyFigure> Months,
    IReadOnlyList<JournalSummary> RecentEntries,
    int EntryCount,
    int DetailAccountCount,
    bool HasBackup);

/// <summary>
/// Builds the home screen from the same posted-ledger totals that every report uses,
/// so the dashboard can never disagree with the trial balance.
/// </summary>
public sealed class DashboardService
{
    private static readonly string[] CashCodes = { "1101", "1102", "1103" };
    private static readonly string[] ReceivableCodes = { "1201", "1202", "1203" };
    private static readonly string[] PayableCodes = { "3101", "3102", "3103" };

    private readonly TrialBalanceService _trialBalance;
    private readonly IJournalRepository _journals;
    private readonly IDetailAccountRepository _details;
    private readonly IFiscalYearRepository _fiscalYears;
    private readonly IBackupService _backups;

    public DashboardService(
        TrialBalanceService trialBalance,
        IJournalRepository journals,
        IDetailAccountRepository details,
        IFiscalYearRepository fiscalYears,
        IBackupService backups)
    {
        _trialBalance = trialBalance;
        _journals = journals;
        _details = details;
        _fiscalYears = fiscalYears;
        _backups = backups;
    }

    public async Task<DashboardData> GetAsync(Guid companyId, Guid fiscalYearId, DateOnly today, CancellationToken cancellationToken = default)
    {
        var year = await _fiscalYears.GetAsync(fiscalYearId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.FiscalNotFound, "The fiscal year was not found.");

        var whole = await _trialBalance.GetTrialBalanceAsync(companyId, fiscalYearId, null, null, cancellationToken);
        var totals = Summarize(whole);

        var months = new List<MonthlyFigure>();
        foreach (var period in year.Periods.OrderBy(period => period.Number))
        {
            var title = JalaliDate.FromDateOnly(period.StartDate).MonthName;
            if (period.StartDate > today)
            {
                months.Add(new MonthlyFigure(period.Number, title, 0m, 0m));
                continue;
            }

            var report = await _trialBalance.GetTrialBalanceAsync(companyId, fiscalYearId, period.StartDate, period.EndDate, cancellationToken);
            var (revenue, expenses) = RevenueAndExpenses(report);
            months.Add(new MonthlyFigure(period.Number, title, revenue, expenses));
        }

        var recent = await _journals.ListSummariesAsync(companyId, fiscalYearId, 0, 8, cancellationToken);
        var details = await _details.ListAsync(companyId, cancellationToken);
        var backups = _backups.List();

        return new DashboardData(totals, months, recent.Items, recent.TotalCount, details.Count, backups.Count > 0);
    }

    internal static DashboardTotals Summarize(TrialBalanceReport report)
    {
        var (revenue, expenses) = RevenueAndExpenses(report);
        return new DashboardTotals(
            Balance(report, CashCodes, debitNature: true),
            Balance(report, ReceivableCodes, debitNature: true),
            Balance(report, PayableCodes, debitNature: false),
            revenue,
            expenses);
    }

    private static decimal Balance(TrialBalanceReport report, string[] prefixes, bool debitNature) =>
        report.Rows
            .Where(row => row.Level == AccountLevel.Subsidiary && prefixes.Any(prefix => row.Code.StartsWith(prefix, StringComparison.Ordinal)))
            .Sum(row => debitNature ? row.DebitBalance - row.CreditBalance : row.CreditBalance - row.DebitBalance);

    private static (decimal Revenue, decimal Expenses) RevenueAndExpenses(TrialBalanceReport report)
    {
        var postable = report.Rows.Where(row => row.Level == AccountLevel.Subsidiary).ToList();
        var revenue = postable.Where(row => row.Nature == AccountNature.Revenue).Sum(row => row.CreditBalance - row.DebitBalance);
        var expenses = postable.Where(row => row.Nature == AccountNature.Expense).Sum(row => row.DebitBalance - row.CreditBalance);
        return (revenue, expenses);
    }
}
