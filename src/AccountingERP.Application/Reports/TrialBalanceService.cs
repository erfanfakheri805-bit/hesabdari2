using AccountingERP.Application.Abstractions;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;

namespace AccountingERP.Application.Reports;

public sealed record TrialBalanceRow(
    Guid AccountId,
    string Code,
    string Title,
    AccountLevel Level,
    AccountNature Nature,
    decimal Debit,
    decimal Credit,
    decimal DebitBalance,
    decimal CreditBalance);

public sealed record TrialBalanceReport(IReadOnlyList<TrialBalanceRow> Rows, decimal TotalDebit, decimal TotalCredit)
{
    public bool IsBalanced => TotalDebit == TotalCredit;
}

public sealed record AccountBalance(decimal Debit, decimal Credit)
{
    /// <summary>Debit minus credit: positive means a debit balance.</summary>
    public decimal Net => Debit - Credit;
}

/// <summary>
/// Trial balance (تراز آزمایشی) and balances, derived only from posted ledger totals
/// (the single source of truth shared by every report).
/// </summary>
public sealed class TrialBalanceService
{
    private readonly IJournalRepository _journals;
    private readonly IAccountRepository _accounts;

    public TrialBalanceService(IJournalRepository journals, IAccountRepository accounts)
    {
        _journals = journals;
        _accounts = accounts;
    }

    /// <summary>Rows for every account with activity; group and general accounts roll up their children.</summary>
    public async Task<TrialBalanceReport> GetTrialBalanceAsync(
        Guid companyId,
        Guid fiscalYearId,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var totals = await _journals.GetLedgerTotalsAsync(companyId, fiscalYearId, from, to, null, cancellationToken);
        var accountList = await _accounts.ListAsync(companyId, cancellationToken);
        var accounts = accountList.ToDictionary(account => account.Id);

        var perAccount = new Dictionary<Guid, (long Debit, long Credit)>();
        long totalDebit = 0;
        long totalCredit = 0;
        foreach (var total in totals)
        {
            totalDebit = checked(totalDebit + total.DebitMinor);
            totalCredit = checked(totalCredit + total.CreditMinor);

            Guid? current = total.AccountId;
            while (current is { } id && accounts.TryGetValue(id, out var account))
            {
                perAccount.TryGetValue(id, out var sums);
                perAccount[id] = (checked(sums.Debit + total.DebitMinor), checked(sums.Credit + total.CreditMinor));
                current = account.ParentId;
            }
        }

        var rows = new List<TrialBalanceRow>();
        foreach (var pair in perAccount)
        {
            var account = accounts[pair.Key];
            var debit = pair.Value.Debit;
            var credit = pair.Value.Credit;
            rows.Add(new TrialBalanceRow(
                account.Id,
                account.Code,
                account.Title,
                account.Level,
                account.Nature,
                AmountStorage.FromMinor(debit),
                AmountStorage.FromMinor(credit),
                AmountStorage.FromMinor(debit > credit ? debit - credit : 0),
                AmountStorage.FromMinor(credit > debit ? credit - debit : 0)));
        }

        rows.Sort((left, right) => string.CompareOrdinal(left.Code, right.Code));
        return new TrialBalanceReport(rows, AmountStorage.FromMinor(totalDebit), AmountStorage.FromMinor(totalCredit));
    }

    /// <summary>
    /// Balance of one subsidiary account, optionally narrowed to one detail account
    /// (for example a customer's receivable balance).
    /// </summary>
    public async Task<AccountBalance> GetBalanceAsync(
        Guid companyId,
        Guid fiscalYearId,
        Guid accountId,
        Guid? detailAccountId = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var totals = await _journals.GetLedgerTotalsAsync(companyId, fiscalYearId, null, to, accountId, cancellationToken);
        long debit = 0;
        long credit = 0;
        foreach (var total in totals)
        {
            if (detailAccountId is null || total.DetailAccountId == detailAccountId)
            {
                debit = checked(debit + total.DebitMinor);
                credit = checked(credit + total.CreditMinor);
            }
        }

        return new AccountBalance(AmountStorage.FromMinor(debit), AmountStorage.FromMinor(credit));
    }
}
