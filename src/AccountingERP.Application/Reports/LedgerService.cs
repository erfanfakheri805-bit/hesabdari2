using AccountingERP.Application.Abstractions;
using AccountingERP.Domain.Common;

namespace AccountingERP.Application.Reports;

/// <summary>One row of an account ledger (گردش حساب). Balance is the running net: positive = debit, negative = credit.</summary>
public sealed record LedgerRow(
    Guid EntryId,
    long? Number,
    DateOnly Date,
    string Description,
    Guid? DetailAccountId,
    decimal Debit,
    decimal Credit,
    decimal Balance);

public sealed record AccountLedger(
    decimal OpeningBalance,
    IReadOnlyList<LedgerRow> Rows,
    int TotalRowCount,
    int Skip,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance);

/// <summary>
/// Account ledger with running balance. Lines are streamed from the database and only the requested window
/// is kept, so even an account with hundreds of thousands of lines uses a small, fixed amount of memory.
/// </summary>
public sealed class LedgerService
{
    private readonly IJournalRepository _journals;

    public LedgerService(IJournalRepository journals)
    {
        _journals = journals;
    }

    public async Task<AccountLedger> GetAsync(
        Guid companyId,
        Guid fiscalYearId,
        Guid accountId,
        Guid? detailAccountId,
        DateOnly? from,
        DateOnly? to,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 5000);

        long opening = 0;
        long running = 0;
        long totalDebit = 0;
        long totalCredit = 0;
        var index = 0;
        var window = new List<LedgerRow>(Math.Min(take, 512));

        await foreach (var line in _journals.StreamLedgerLines(companyId, fiscalYearId, accountId, detailAccountId, to, cancellationToken))
        {
            var net = checked(line.DebitMinor - line.CreditMinor);
            if (from.HasValue && line.Date < from.Value)
            {
                opening = checked(opening + net);
                running = opening;
                continue;
            }

            running = checked(running + net);
            totalDebit = checked(totalDebit + line.DebitMinor);
            totalCredit = checked(totalCredit + line.CreditMinor);
            if (index >= skip && window.Count < take)
            {
                window.Add(new LedgerRow(
                    line.EntryId,
                    line.EntryNumber,
                    line.Date,
                    string.IsNullOrWhiteSpace(line.LineDescription) ? line.EntryDescription : line.LineDescription,
                    line.DetailAccountId,
                    AmountStorage.FromMinor(line.DebitMinor),
                    AmountStorage.FromMinor(line.CreditMinor),
                    AmountStorage.FromMinor(running)));
            }

            index++;
        }

        return new AccountLedger(
            AmountStorage.FromMinor(opening),
            window,
            index,
            skip,
            AmountStorage.FromMinor(totalDebit),
            AmountStorage.FromMinor(totalCredit),
            AmountStorage.FromMinor(running));
    }
}
