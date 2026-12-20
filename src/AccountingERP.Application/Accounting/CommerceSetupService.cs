using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Auditing;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Inventory;
using AccountingERP.Application.Parties;
using AccountingERP.Domain.Accounts;

namespace AccountingERP.Application.Accounting;

/// <summary>
/// Makes sure a company has everything the trade modules need: the extra standard accounts (added after the first release),
/// the walk-in customer and the main warehouse. It is idempotent and cheap, so it runs every time a company is opened.
/// </summary>
public sealed class CommerceSetupService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAccountRepository _accounts;
    private readonly PartyService _parties;
    private readonly WarehouseService _warehouses;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public CommerceSetupService(
        IUnitOfWork unitOfWork,
        IAccountRepository accounts,
        PartyService parties,
        WarehouseService warehouses,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _accounts = accounts;
        _parties = parties;
        _warehouses = warehouses;
        _audit = audit;
        _clock = clock;
    }

    public async Task EnsureAsync(Guid companyId, string user, CancellationToken cancellationToken = default)
    {
        await EnsureAccountsAsync(companyId, user, cancellationToken);
        await _parties.EnsureMiscPartyAsync(companyId, user, cancellationToken);
        await _warehouses.EnsureDefaultAsync(companyId, user, cancellationToken);
    }

    private Task EnsureAccountsAsync(Guid companyId, string user, CancellationToken cancellationToken) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var existing = (await _accounts.ListAsync(companyId, ct)).ToDictionary(a => a.Code, a => a, StringComparer.Ordinal);
            var added = 0;
            foreach (var item in ChartTemplates.SmallBusiness.Where(a => ChartTemplates.CommerceCodes.Contains(a.Code)))
            {
                if (existing.ContainsKey(item.Code) || item.ParentCode is null || !existing.TryGetValue(item.ParentCode, out var parent))
                {
                    continue;
                }

                var account = Account.CreateChild(parent, item.Code, item.Title, item.NormalBalance, item.RequiresDetail);
                await _accounts.AddAsync(account, ct);
                existing[item.Code] = account;
                added++;
            }

            if (added > 0)
            {
                await _audit.AppendAsync(
                    AuditFactory.Create(_clock, user, "company.commerce_accounts", "Company", companyId, null, "added=" + added),
                    ct);
            }

            return true;
        }, cancellationToken);
}
