using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Auditing;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;

namespace AccountingERP.Application.Accounts;

public sealed class ChartOfAccountsService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAccountRepository _accounts;
    private readonly IDetailAccountRepository _details;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public ChartOfAccountsService(
        IUnitOfWork unitOfWork,
        IAccountRepository accounts,
        IDetailAccountRepository details,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _accounts = accounts;
        _details = details;
        _audit = audit;
        _clock = clock;
    }

    public Task<Guid> CreateGroupAsync(
        Guid companyId,
        string code,
        string title,
        AccountNature nature,
        string user,
        CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var account = Account.CreateGroup(companyId, code, title, nature);
            await EnsureCodeFreeAsync(account, ct);
            await _accounts.AddAsync(account, ct);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, "account.create", nameof(Account), account.Id, null, Describe(account)),
                ct);
            return account.Id;
        }, cancellationToken);

    public Task<Guid> CreateChildAsync(
        Guid parentId,
        string code,
        string title,
        string user,
        BalanceSide? normalBalance = null,
        bool requiresDetail = false,
        CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var parent = await _accounts.GetAsync(parentId, ct)
                ?? throw new DomainException(ErrorCodes.AccountNotFound, "Parent account not found.");
            var account = Account.CreateChild(parent, code, title, normalBalance, requiresDetail);
            await EnsureCodeFreeAsync(account, ct);
            await _accounts.AddAsync(account, ct);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, "account.create", nameof(Account), account.Id, null, Describe(account)),
                ct);
            return account.Id;
        }, cancellationToken);

    public Task<Guid> CreateDetailAsync(
        Guid companyId,
        string code,
        string title,
        string user,
        CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var detail = DetailAccount.Create(companyId, code, title);
            if (await _details.CodeExistsAsync(companyId, detail.Code, ct))
            {
                throw new DomainException(
                    ErrorCodes.DetailCodeDuplicate,
                    $"Detail account code {detail.Code} already exists.",
                    ("code", detail.Code));
            }

            await _details.AddAsync(detail, ct);
            await _audit.AppendAsync(
                AuditFactory.Create(
                    _clock,
                    user,
                    "detail.create",
                    nameof(DetailAccount),
                    detail.Id,
                    null,
                    string.Create(CultureInfo.InvariantCulture, $"{detail.Code}|{detail.Title}")),
                ct);
            return detail.Id;
        }, cancellationToken);

    public async Task SetActiveAsync(
        Guid accountId,
        bool active,
        string user,
        CancellationToken cancellationToken = default)
    {
        await _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var accounts = await _accounts.GetManyAsync(new[] { accountId }, ct);
            if (!accounts.TryGetValue(accountId, out var account))
            {
                throw new DomainException(ErrorCodes.AccountNotFound, "Account not found.");
            }

            var before = Describe(account);
            account.SetActive(active);
            await _audit.AppendAsync(
                AuditFactory.Create(
                    _clock,
                    user,
                    active ? "account.activate" : "account.deactivate",
                    nameof(Account),
                    account.Id,
                    before,
                    Describe(account)),
                ct);
            return true;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<Account>> ListAccountsAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        _accounts.ListAsync(companyId, cancellationToken);

    public Task<IReadOnlyList<DetailAccount>> ListDetailAccountsAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        _details.ListAsync(companyId, cancellationToken);

    private async Task EnsureCodeFreeAsync(Account account, CancellationToken cancellationToken)
    {
        if (await _accounts.CodeExistsAsync(account.CompanyId, account.Code, cancellationToken))
        {
            throw new DomainException(
                ErrorCodes.AccountCodeDuplicate,
                $"Account code {account.Code} already exists.",
                ("code", account.Code));
        }
    }

    private static string Describe(Account account) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{account.Code}|{account.Title}|{account.Level}|{account.Nature}|{account.NormalBalance}|active={account.IsActive}");
}
