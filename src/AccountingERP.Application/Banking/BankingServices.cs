using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Accounting;
using AccountingERP.Application.Auditing;
using AccountingERP.Application.Parties;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Banking;
using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Banking;

public sealed record BankAccountInput(string BankName, string? Branch = null, string? AccountNumber = null, string? CardNumber = null, string? Iban = null);

public sealed record BankAccountListItem(
    Guid Id,
    Guid DetailAccountId,
    string Code,
    string Title,
    string BankName,
    string? Branch,
    string? AccountNumber,
    string? Iban,
    bool IsActive,
    decimal Balance);

/// <summary>Bank accounts of the business; the balance of each comes straight from the ledger.</summary>
public sealed class BankAccountService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBankAccountRepository _banks;
    private readonly IDetailAccountRepository _details;
    private readonly IAccountRepository _accounts;
    private readonly IJournalRepository _journals;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public BankAccountService(
        IUnitOfWork unitOfWork,
        IBankAccountRepository banks,
        IDetailAccountRepository details,
        IAccountRepository accounts,
        IJournalRepository journals,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _banks = banks;
        _details = details;
        _accounts = accounts;
        _journals = journals;
        _audit = audit;
        _clock = clock;
    }

    public Task<Guid> CreateAsync(Guid companyId, BankAccountInput input, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var code = DetailCodes.Next(await _details.ListAsync(companyId, ct), DetailCodes.BankStart, DetailCodes.BankEnd);
            var detailId = Ids.New();
            var bank = BankAccount.Create(companyId, detailId, code, input.BankName, input.Branch, input.AccountNumber, input.CardNumber, input.Iban);
            var detail = DetailAccount.Create(companyId, code, bank.Title, detailId);
            await _details.AddAsync(detail, ct);
            await _banks.AddAsync(bank, ct);
            await _audit.AppendAsync(AuditFactory.Create(_clock, user, "bank.create", nameof(BankAccount), bank.Id, null, Describe(bank)), ct);
            return bank.Id;
        }, cancellationToken);
    }

    public Task UpdateAsync(Guid bankId, BankAccountInput input, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var bank = await RequireAsync(bankId, ct);
            var before = Describe(bank);
            bank.Update(input.BankName, input.Branch, input.AccountNumber, input.CardNumber, input.Iban);
            var details = await _details.GetManyAsync(new[] { bank.DetailAccountId }, ct);
            if (details.TryGetValue(bank.DetailAccountId, out var detail) && detail.Title != bank.Title)
            {
                detail.Rename(bank.Title);
            }

            await _audit.AppendAsync(AuditFactory.Create(_clock, user, "bank.update", nameof(BankAccount), bank.Id, before, Describe(bank)), ct);
            return true;
        }, cancellationToken);

    public Task SetActiveAsync(Guid bankId, bool active, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var bank = await RequireAsync(bankId, ct);
            var before = Describe(bank);
            bank.SetActive(active);
            var details = await _details.GetManyAsync(new[] { bank.DetailAccountId }, ct);
            if (details.TryGetValue(bank.DetailAccountId, out var detail) && detail.IsActive != active)
            {
                detail.SetActive(active);
            }

            await _audit.AppendAsync(AuditFactory.Create(_clock, user, active ? "bank.activate" : "bank.deactivate", nameof(BankAccount), bank.Id, before, Describe(bank)), ct);
            return true;
        }, cancellationToken);

    public Task<BankAccount> GetAsync(Guid bankId, CancellationToken cancellationToken = default) => RequireAsync(bankId, cancellationToken);

    public async Task<IReadOnlyList<BankAccountListItem>> ListAsync(Guid companyId, Guid fiscalYearId, bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        var banks = await _banks.ListAsync(companyId, cancellationToken);
        var balances = await StatementBuilder.BalancesAsync(_journals, companyId, fiscalYearId, cancellationToken);
        return banks
            .Where(bank => includeInactive || bank.IsActive)
            .OrderBy(bank => bank.Code.Length)
            .ThenBy(bank => bank.Code, StringComparer.Ordinal)
            .Select(bank => new BankAccountListItem(
                bank.Id, bank.DetailAccountId, bank.Code, bank.Title, bank.BankName, bank.Branch, bank.AccountNumber, bank.Iban, bank.IsActive,
                AmountStorage.FromMinor(balances.GetValueOrDefault(bank.DetailAccountId))))
            .ToList();
    }

    public async Task<DetailStatement> GetStatementAsync(Guid companyId, Guid fiscalYearId, Guid bankId, DateOnly? from = null, DateOnly? to = null, CancellationToken cancellationToken = default)
    {
        var bank = await RequireAsync(bankId, cancellationToken);
        return await StatementBuilder.BuildAsync(_journals, _accounts, companyId, fiscalYearId, bank.DetailAccountId, from, to, cancellationToken);
    }

    private async Task<BankAccount> RequireAsync(Guid id, CancellationToken ct) =>
        await _banks.GetAsync(id, ct) ?? throw new DomainException(ErrorCodes.BankNotFound, "Bank account not found.");

    private static string Describe(BankAccount b) =>
        string.Create(CultureInfo.InvariantCulture, $"code={b.Code};title={b.Title};active={b.IsActive}");
}

public sealed record CashBoxInput(string Title, CashBoxKind Kind = CashBoxKind.CashBox, string? Holder = null);

public sealed record CashBoxListItem(Guid Id, Guid DetailAccountId, string Code, string Title, CashBoxKind Kind, string? Holder, bool IsActive, decimal Balance);

/// <summary>Cash boxes and petty-cash funds.</summary>
public sealed class CashBoxService
{
    public const string DefaultTitle = "صندوق اصلی";

    private readonly IUnitOfWork _unitOfWork;
    private readonly ICashBoxRepository _boxes;
    private readonly IDetailAccountRepository _details;
    private readonly IAccountRepository _accounts;
    private readonly IJournalRepository _journals;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public CashBoxService(
        IUnitOfWork unitOfWork,
        ICashBoxRepository boxes,
        IDetailAccountRepository details,
        IAccountRepository accounts,
        IJournalRepository journals,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _boxes = boxes;
        _details = details;
        _accounts = accounts;
        _journals = journals;
        _audit = audit;
        _clock = clock;
    }

    public Task<Guid> CreateAsync(Guid companyId, CashBoxInput input, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _unitOfWork.ExecuteAsync(ct => CreateCoreAsync(companyId, input, user, ct), cancellationToken);
    }

    /// <summary>Creates "صندوق اصلی" when the company has no cash box at all (idempotent).</summary>
    public Task<Guid> EnsureDefaultAsync(Guid companyId, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var existing = await _boxes.ListAsync(companyId, ct);
            if (existing.Count > 0)
            {
                return existing.OrderBy(box => box.Code.Length).ThenBy(box => box.Code, StringComparer.Ordinal).First().Id;
            }

            return await CreateCoreAsync(companyId, new CashBoxInput(DefaultTitle), user, ct);
        }, cancellationToken);

    public Task UpdateAsync(Guid boxId, CashBoxInput input, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var box = await RequireAsync(boxId, ct);
            var before = Describe(box);
            box.Update(input.Title, input.Kind, input.Holder);
            var details = await _details.GetManyAsync(new[] { box.DetailAccountId }, ct);
            if (details.TryGetValue(box.DetailAccountId, out var detail) && detail.Title != box.Title)
            {
                detail.Rename(box.Title);
            }

            await _audit.AppendAsync(AuditFactory.Create(_clock, user, "cashbox.update", nameof(CashBox), box.Id, before, Describe(box)), ct);
            return true;
        }, cancellationToken);

    public Task SetActiveAsync(Guid boxId, bool active, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var box = await RequireAsync(boxId, ct);
            var before = Describe(box);
            box.SetActive(active);
            var details = await _details.GetManyAsync(new[] { box.DetailAccountId }, ct);
            if (details.TryGetValue(box.DetailAccountId, out var detail) && detail.IsActive != active)
            {
                detail.SetActive(active);
            }

            await _audit.AppendAsync(AuditFactory.Create(_clock, user, active ? "cashbox.activate" : "cashbox.deactivate", nameof(CashBox), box.Id, before, Describe(box)), ct);
            return true;
        }, cancellationToken);

    public Task<CashBox> GetAsync(Guid boxId, CancellationToken cancellationToken = default) => RequireAsync(boxId, cancellationToken);

    public async Task<IReadOnlyList<CashBoxListItem>> ListAsync(Guid companyId, Guid fiscalYearId, bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        var boxes = await _boxes.ListAsync(companyId, cancellationToken);
        var balances = await StatementBuilder.BalancesAsync(_journals, companyId, fiscalYearId, cancellationToken);
        return boxes
            .Where(box => includeInactive || box.IsActive)
            .OrderBy(box => box.Code.Length)
            .ThenBy(box => box.Code, StringComparer.Ordinal)
            .Select(box => new CashBoxListItem(
                box.Id, box.DetailAccountId, box.Code, box.Title, box.Kind, box.Holder, box.IsActive,
                AmountStorage.FromMinor(balances.GetValueOrDefault(box.DetailAccountId))))
            .ToList();
    }

    public async Task<DetailStatement> GetStatementAsync(Guid companyId, Guid fiscalYearId, Guid boxId, DateOnly? from = null, DateOnly? to = null, CancellationToken cancellationToken = default)
    {
        var box = await RequireAsync(boxId, cancellationToken);
        return await StatementBuilder.BuildAsync(_journals, _accounts, companyId, fiscalYearId, box.DetailAccountId, from, to, cancellationToken);
    }

    private async Task<Guid> CreateCoreAsync(Guid companyId, CashBoxInput input, string user, CancellationToken ct)
    {
        var code = DetailCodes.Next(await _details.ListAsync(companyId, ct), DetailCodes.CashStart, DetailCodes.CashEnd);
        var detailId = Ids.New();
        var box = CashBox.Create(companyId, detailId, code, input.Title, input.Kind, input.Holder);
        var detail = DetailAccount.Create(companyId, code, box.Title, detailId);
        await _details.AddAsync(detail, ct);
        await _boxes.AddAsync(box, ct);
        await _audit.AppendAsync(AuditFactory.Create(_clock, user, "cashbox.create", nameof(CashBox), box.Id, null, Describe(box)), ct);
        return box.Id;
    }

    private async Task<CashBox> RequireAsync(Guid id, CancellationToken ct) =>
        await _boxes.GetAsync(id, ct) ?? throw new DomainException(ErrorCodes.CashBoxNotFound, "Cash box not found.");

    private static string Describe(CashBox b) =>
        string.Create(CultureInfo.InvariantCulture, $"code={b.Code};title={b.Title};kind={b.Kind};active={b.IsActive}");
}
