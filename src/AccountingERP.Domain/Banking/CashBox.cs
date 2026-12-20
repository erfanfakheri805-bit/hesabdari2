using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Banking;

public enum CashBoxKind
{
    CashBox = 1,
    PettyCash = 2
}

/// <summary>A cash box (صندوق) or a petty-cash fund (تنخواه‌گردان), each with its own detail account.</summary>
public sealed class CashBox
{
    private CashBox()
    {
        Code = string.Empty;
        Title = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid DetailAccountId { get; private set; }

    public string Code { get; private set; }

    public string Title { get; private set; }

    public CashBoxKind Kind { get; private set; }

    /// <summary>The person who keeps the money (the cashier or the petty-cash holder).</summary>
    public string? Holder { get; private set; }

    public bool IsActive { get; private set; }

    public long Version { get; private set; }

    public static CashBox Create(Guid companyId, Guid detailAccountId, string code, string title, CashBoxKind kind, string? holder = null, Guid? id = null)
    {
        var box = new CashBox
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            DetailAccountId = detailAccountId,
            Code = PersianText.ToLatinDigits(code).Trim(),
            IsActive = true,
            Version = 1
        };
        box.Apply(title, kind, holder);
        return box;
    }

    public void Update(string title, CashBoxKind kind, string? holder)
    {
        Apply(title, kind, holder);
        Version++;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        Version++;
    }

    private void Apply(string title, CashBoxKind kind, string? holder)
    {
        var cleaned = PersianText.NormalizeLetters(title).Trim();
        if (cleaned.Length == 0 || cleaned.Length > 100)
        {
            throw new DomainException(ErrorCodes.CashBoxTitleRequired, "The title is required.");
        }

        Title = cleaned;
        Kind = kind;
        var person = PersianText.NormalizeLetters(holder).Trim();
        Holder = person.Length == 0 ? null : (person.Length > 100 ? person.Substring(0, 100) : person);
    }
}
