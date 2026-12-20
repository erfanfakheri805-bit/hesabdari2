using AccountingERP.Domain.Common;

namespace AccountingERP.Domain.Accounts;

/// <summary>
/// A chart-of-accounts node. Journal lines may only be posted to subsidiary (معین) accounts.
/// Children inherit nature and (unless overridden for contra accounts) the normal balance of the parent.
/// </summary>
public sealed class Account
{
    private Account()
    {
        Code = string.Empty;
        Title = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public string Code { get; private set; }

    public string Title { get; private set; }

    public AccountLevel Level { get; private set; }

    public Guid? ParentId { get; private set; }

    public AccountNature Nature { get; private set; }

    public BalanceSide NormalBalance { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>When true every journal line on this account must carry a detail (تفصیلی) account.</summary>
    public bool RequiresDetail { get; private set; }

    public string? CurrencyCode { get; private set; }

    public string? Description { get; private set; }

    public long Version { get; private set; }

    public bool IsPostable => Level == AccountLevel.Subsidiary;

    public static BalanceSide DefaultNormalBalance(AccountNature nature) => nature switch
    {
        AccountNature.Asset or AccountNature.Expense or AccountNature.Memorandum => BalanceSide.Debit,
        _ => BalanceSide.Credit
    };

    public static Account CreateGroup(
        Guid companyId,
        string code,
        string title,
        AccountNature nature,
        Guid? id = null)
    {
        return new Account
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            Code = AccountRules.NormalizeCode(code),
            Title = AccountRules.NormalizeTitle(title),
            Level = AccountLevel.Group,
            ParentId = null,
            Nature = nature,
            NormalBalance = DefaultNormalBalance(nature),
            IsActive = true,
            Version = 1
        };
    }

    public static Account CreateChild(
        Account parent,
        string code,
        string title,
        BalanceSide? normalBalance = null,
        bool requiresDetail = false,
        string? currencyCode = null,
        Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (!parent.IsActive)
        {
            throw new DomainException(
                ErrorCodes.AccountInactive,
                $"Parent account {parent.Code} is inactive.",
                ("account", parent.Code + " - " + parent.Title));
        }

        var level = parent.Level switch
        {
            AccountLevel.Group => AccountLevel.General,
            AccountLevel.General => AccountLevel.Subsidiary,
            _ => throw new DomainException(
                ErrorCodes.AccountParentInvalid,
                "Subsidiary accounts cannot have children.",
                ("account", parent.Code + " - " + parent.Title))
        };

        if (requiresDetail && level != AccountLevel.Subsidiary)
        {
            throw new DomainException(
                ErrorCodes.AccountDetailFlagInvalid,
                "Only subsidiary accounts can require a detail account.");
        }

        var cleanCurrency = string.IsNullOrWhiteSpace(currencyCode) ? null : currencyCode.Trim().ToUpperInvariant();

        return new Account
        {
            Id = id ?? Ids.New(),
            CompanyId = parent.CompanyId,
            Code = AccountRules.NormalizeCode(code),
            Title = AccountRules.NormalizeTitle(title),
            Level = level,
            ParentId = parent.Id,
            Nature = parent.Nature,
            NormalBalance = normalBalance ?? parent.NormalBalance,
            IsActive = true,
            RequiresDetail = requiresDetail,
            CurrencyCode = cleanCurrency,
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

    public void SetRequiresDetail(bool value)
    {
        if (value && Level != AccountLevel.Subsidiary)
        {
            throw new DomainException(
                ErrorCodes.AccountDetailFlagInvalid,
                "Only subsidiary accounts can require a detail account.");
        }

        RequiresDetail = value;
        Version++;
    }
}
