using AccountingERP.Domain.Common;

namespace AccountingERP.Domain.Accounts;

/// <summary>
/// A floating detail account (حساب تفصیلی), e.g. one per customer or supplier.
/// It is attached to journal lines next to a subsidiary account and is not part of the account tree.
/// </summary>
public sealed class DetailAccount
{
    private DetailAccount()
    {
        Code = string.Empty;
        Title = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public string Code { get; private set; }

    public string Title { get; private set; }

    public bool IsActive { get; private set; }

    public long Version { get; private set; }

    public static DetailAccount Create(Guid companyId, string code, string title, Guid? id = null)
    {
        return new DetailAccount
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            Code = AccountRules.NormalizeCode(code),
            Title = AccountRules.NormalizeTitle(title),
            IsActive = true,
            Version = 1
        };
    }

    public void Rename(string title)
    {
        Title = AccountRules.NormalizeTitle(title);
        Version++;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        Version++;
    }
}
