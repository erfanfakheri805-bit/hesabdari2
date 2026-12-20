using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Accounting;
using AccountingERP.Application.Auditing;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Parties;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Parties;

/// <summary>What the user types in the person form. A blank code means "give me the next free code".</summary>
public sealed record PartyInput(
    string? Code,
    string Name,
    PartyKind Kind,
    string? Phone = null,
    string? Mobile = null,
    string? Address = null,
    string? NationalId = null,
    string? EconomicCode = null,
    string? PostalCode = null,
    decimal CreditLimit = 0m,
    string? Notes = null);

/// <param name="Balance">Net debit minus credit over every account of the fiscal year: positive means the person owes us.</param>
public sealed record PartyListItem(
    Guid Id,
    Guid DetailAccountId,
    string Code,
    string Name,
    PartyKind Kind,
    string? Phone,
    string? Mobile,
    bool IsActive,
    bool IsMisc,
    decimal CreditLimit,
    decimal Balance);

public sealed record PartyStatementRow(
    Guid EntryId,
    long? EntryNumber,
    DateOnly Date,
    string Description,
    string Account,
    decimal Debit,
    decimal Credit,
    decimal Balance);

public sealed record PartyStatement(
    Party Party,
    decimal OpeningBalance,
    IReadOnlyList<PartyStatementRow> Rows,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance);

/// <summary>
/// People and companies (customers, suppliers ...). Creating a party also creates its detail account in the same transaction,
/// and the one-screen statement of a person walks every account the person appears in.
/// </summary>
public sealed class PartyService
{
    public const string MiscName = "متفرقه";
    public const string MiscCode = "10000";
    public const long FirstAutomaticCode = 10001;

    private readonly IUnitOfWork _unitOfWork;
    private readonly IPartyRepository _parties;
    private readonly IDetailAccountRepository _details;
    private readonly IAccountRepository _accounts;
    private readonly IJournalRepository _journals;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public PartyService(
        IUnitOfWork unitOfWork,
        IPartyRepository parties,
        IDetailAccountRepository details,
        IAccountRepository accounts,
        IJournalRepository journals,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _parties = parties;
        _details = details;
        _accounts = accounts;
        _journals = journals;
        _audit = audit;
        _clock = clock;
    }

    public Task<Guid> CreateAsync(Guid companyId, PartyInput input, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _unitOfWork.ExecuteAsync(ct => CreateInTransactionAsync(companyId, input, user, isMisc: false, ct), cancellationToken);
    }

    /// <summary>Creates the walk-in customer once (idempotent) and returns its id. Safe to call at every start.</summary>
    public Task<Guid> EnsureMiscPartyAsync(Guid companyId, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var existing = await _parties.FindMiscAsync(companyId, ct);
            if (existing is not null)
            {
                return existing.Id;
            }

            return await CreateInTransactionAsync(
                companyId,
                new PartyInput(MiscCode, MiscName, PartyKind.Customer, Notes: "مشتری نقدی بدون نام"),
                user,
                isMisc: true,
                ct);
        }, cancellationToken);

    public Task UpdateAsync(Guid partyId, PartyInput input, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var party = await RequirePartyAsync(partyId, ct);
            var before = Describe(party);
            party.Update(
                input.Name,
                input.Kind,
                input.Phone,
                input.Mobile,
                input.Address,
                input.NationalId,
                input.EconomicCode,
                input.PostalCode,
                input.CreditLimit,
                input.Notes);

            var details = await _details.GetManyAsync(new[] { party.DetailAccountId }, ct);
            if (details.TryGetValue(party.DetailAccountId, out var detail) && detail.Title != party.Name)
            {
                detail.Rename(party.Name);
            }

            await _audit.AppendAsync(AuditFactory.Create(_clock, user, "party.update", nameof(Party), party.Id, before, Describe(party)), ct);
            return true;
        }, cancellationToken);
    }

    public Task SetActiveAsync(Guid partyId, bool active, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var party = await RequirePartyAsync(partyId, ct);
            var before = Describe(party);
            party.SetActive(active);

            var details = await _details.GetManyAsync(new[] { party.DetailAccountId }, ct);
            if (details.TryGetValue(party.DetailAccountId, out var detail) && detail.IsActive != active)
            {
                detail.SetActive(active);
            }

            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, active ? "party.activate" : "party.deactivate", nameof(Party), party.Id, before, Describe(party)),
                ct);
            return true;
        }, cancellationToken);

    public Task<Party> GetAsync(Guid partyId, CancellationToken cancellationToken = default) => RequirePartyAsync(partyId, cancellationToken);

    /// <summary>The people of the company with their balance in the fiscal year (one database query for all balances).</summary>
    public async Task<IReadOnlyList<PartyListItem>> ListAsync(
        Guid companyId,
        Guid fiscalYearId,
        string? search = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var parties = await _parties.ListAsync(companyId, cancellationToken);
        var balances = await StatementBuilder.BalancesAsync(_journals, companyId, fiscalYearId, cancellationToken);

        return parties
            .Where(party => includeInactive || party.IsActive)
            .Where(party => Matches(party, search))
            .OrderBy(party => party.Code.Length)
            .ThenBy(party => party.Code, StringComparer.Ordinal)
            .Select(party => new PartyListItem(
                party.Id,
                party.DetailAccountId,
                party.Code,
                party.Name,
                party.Kind,
                party.Phone,
                party.Mobile,
                party.IsActive,
                party.IsMisc,
                party.CreditLimit,
                AmountStorage.FromMinor(balances.GetValueOrDefault(party.DetailAccountId))))
            .ToList();
    }

    /// <summary>The person's account across every account of the fiscal year, with a running balance.</summary>
    public async Task<PartyStatement> GetStatementAsync(
        Guid companyId,
        Guid fiscalYearId,
        Guid partyId,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var party = await RequirePartyAsync(partyId, cancellationToken);
        var data = await StatementBuilder.BuildAsync(_journals, _accounts, companyId, fiscalYearId, party.DetailAccountId, from, to, cancellationToken);
        return new PartyStatement(party, data.OpeningBalance, data.Rows, data.TotalDebit, data.TotalCredit, data.ClosingBalance);
    }

    /// <summary>
    /// Creates the party and its detail account inside the caller's transaction (used by the public methods here
    /// and by services that create people as part of a bigger operation).
    /// </summary>
    internal async Task<Guid> CreateInTransactionAsync(Guid companyId, PartyInput input, string user, bool isMisc, CancellationToken cancellationToken)
    {
        var code = PersianText.ToLatinDigits(input.Code).Trim();
        if (code.Length == 0)
        {
            code = await NextCodeAsync(companyId, cancellationToken);
        }

        if (await _details.CodeExistsAsync(companyId, code, cancellationToken))
        {
            throw new DomainException(ErrorCodes.DetailCodeDuplicate, "The code is already used.", ("code", PersianText.ToPersianDigits(code)));
        }

        // The party validates the name first (so the user sees a message about the person); the detail account then validates the code.
        var detailId = Ids.New();
        var party = Party.Create(
            companyId,
            detailId,
            code,
            input.Name,
            input.Kind,
            input.Phone,
            input.Mobile,
            input.Address,
            input.NationalId,
            input.EconomicCode,
            input.PostalCode,
            input.CreditLimit,
            input.Notes,
            isMisc);
        var detail = DetailAccount.Create(companyId, code, party.Name, detailId);

        await _details.AddAsync(detail, cancellationToken);
        await _parties.AddAsync(party, cancellationToken);
        await _audit.AppendAsync(AuditFactory.Create(_clock, user, "party.create", nameof(Party), party.Id, null, Describe(party)), cancellationToken);
        return party.Id;
    }

    private async Task<string> NextCodeAsync(Guid companyId, CancellationToken cancellationToken) =>
        DetailCodes.Next(await _details.ListAsync(companyId, cancellationToken), DetailCodes.PartyStart, DetailCodes.PartyEnd);

    private async Task<Party> RequirePartyAsync(Guid id, CancellationToken cancellationToken) =>
        await _parties.GetAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.PartyNotFound, "Party not found.");

    private static bool Matches(Party party, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        return PersianText.ContainsNormalized(party.Name, search)
            || PersianText.ContainsNormalized(party.Code, search)
            || PersianText.ContainsNormalized(party.Phone, search)
            || PersianText.ContainsNormalized(party.Mobile, search)
            || PersianText.ContainsNormalized(party.NationalId, search);
    }

    private static string Describe(Party party) =>
        string.Create(CultureInfo.InvariantCulture, $"code={party.Code};name={party.Name};kind={party.Kind};active={party.IsActive};credit={party.CreditLimit}");
}
