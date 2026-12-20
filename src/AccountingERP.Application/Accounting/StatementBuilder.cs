using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Parties;
using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Accounting;

public sealed record DetailStatement(
    decimal OpeningBalance,
    IReadOnlyList<PartyStatementRow> Rows,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance);

/// <summary>Builds the running-balance statement of one detail account (a person, a bank account, a cash box) across all accounts.</summary>
internal static class StatementBuilder
{
    public static async Task<DetailStatement> BuildAsync(
        IJournalRepository journals,
        IAccountRepository accounts,
        Guid companyId,
        Guid fiscalYearId,
        Guid detailAccountId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken)
    {
        var all = await accounts.ListAsync(companyId, cancellationToken);
        var labels = all.ToDictionary(account => account.Id, account => PersianText.ToPersianDigits(account.Code) + " - " + account.Title);

        long opening = 0;
        long running = 0;
        long totalDebit = 0;
        long totalCredit = 0;
        var rows = new List<PartyStatementRow>();
        await foreach (var line in journals.StreamDetailLines(companyId, fiscalYearId, detailAccountId, to, cancellationToken))
        {
            if (from.HasValue && line.Date < from.Value)
            {
                opening += line.DebitMinor - line.CreditMinor;
                running = opening;
                continue;
            }

            running += line.DebitMinor - line.CreditMinor;
            totalDebit += line.DebitMinor;
            totalCredit += line.CreditMinor;
            var description = string.IsNullOrWhiteSpace(line.LineDescription) ? line.EntryDescription : line.LineDescription!;
            rows.Add(new PartyStatementRow(
                line.EntryId,
                line.EntryNumber,
                line.Date,
                description,
                labels.GetValueOrDefault(line.AccountId, string.Empty),
                AmountStorage.FromMinor(line.DebitMinor),
                AmountStorage.FromMinor(line.CreditMinor),
                AmountStorage.FromMinor(running)));
        }

        return new DetailStatement(
            AmountStorage.FromMinor(opening),
            rows,
            AmountStorage.FromMinor(totalDebit),
            AmountStorage.FromMinor(totalCredit),
            AmountStorage.FromMinor(running));
    }

    /// <summary>Net balance (debit minus credit) of every detail account, from one ledger query.</summary>
    public static async Task<Dictionary<Guid, long>> BalancesAsync(IJournalRepository journals, Guid companyId, Guid fiscalYearId, CancellationToken cancellationToken)
    {
        var totals = await journals.GetLedgerTotalsAsync(companyId, fiscalYearId, null, null, null, cancellationToken);
        var balances = new Dictionary<Guid, long>();
        foreach (var total in totals)
        {
            if (total.DetailAccountId is { } detailId)
            {
                balances[detailId] = balances.GetValueOrDefault(detailId) + total.DebitMinor - total.CreditMinor;
            }
        }

        return balances;
    }
}
