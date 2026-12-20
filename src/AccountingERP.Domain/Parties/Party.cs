using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Parties;

/// <summary>
/// A customer, supplier or other person the business deals with. Each party owns one floating detail account
/// (<see cref="DetailAccountId"/>), which is how every receivable, payable and cheque is tracked per person.
/// The "miscellaneous" party (متفرقه) is the walk-in cash customer who has no name.
/// </summary>
public sealed class Party
{
    private Party()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid DetailAccountId { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public PartyKind Kind { get; private set; }

    public string? Phone { get; private set; }

    public string? Mobile { get; private set; }

    public string? Address { get; private set; }

    public string? NationalId { get; private set; }

    public string? EconomicCode { get; private set; }

    public string? PostalCode { get; private set; }

    /// <summary>The most this customer may owe (0 = no limit is checked).</summary>
    public decimal CreditLimit { get; private set; }

    public string? Notes { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>True for the built-in walk-in customer (متفرقه), which cannot be renamed, deactivated or retyped.</summary>
    public bool IsMisc { get; private set; }

    public long Version { get; private set; }

    public static Party Create(
        Guid companyId,
        Guid detailAccountId,
        string code,
        string name,
        PartyKind kind,
        string? phone = null,
        string? mobile = null,
        string? address = null,
        string? nationalId = null,
        string? economicCode = null,
        string? postalCode = null,
        decimal creditLimit = 0m,
        string? notes = null,
        bool isMisc = false,
        Guid? id = null)
    {
        var party = new Party
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            DetailAccountId = detailAccountId,
            Code = PersianText.ToLatinDigits(code).Trim(),
            IsActive = true,
            IsMisc = isMisc,
            Version = 1
        };
        party.Apply(name, kind, phone, mobile, address, nationalId, economicCode, postalCode, creditLimit, notes);
        return party;
    }

    public void Update(
        string name,
        PartyKind kind,
        string? phone,
        string? mobile,
        string? address,
        string? nationalId,
        string? economicCode,
        string? postalCode,
        decimal creditLimit,
        string? notes)
    {
        if (IsMisc && (kind != Kind || PartyRules.NormalizeName(name) != Name))
        {
            throw new DomainException(ErrorCodes.PartyMiscProtected, "The miscellaneous party cannot be renamed or retyped.");
        }

        Apply(name, kind, phone, mobile, address, nationalId, economicCode, postalCode, creditLimit, notes);
        Version++;
    }

    public void SetActive(bool active)
    {
        if (IsMisc && !active)
        {
            throw new DomainException(ErrorCodes.PartyMiscProtected, "The miscellaneous party cannot be deactivated.");
        }

        IsActive = active;
        Version++;
    }

    /// <summary>The label shown in pickers and printed on documents: the code and the name.</summary>
    public string Label => PersianText.ToPersianDigits(Code) + " - " + Name;

    private void Apply(
        string name,
        PartyKind kind,
        string? phone,
        string? mobile,
        string? address,
        string? nationalId,
        string? economicCode,
        string? postalCode,
        decimal creditLimit,
        string? notes)
    {
        if (creditLimit < 0m)
        {
            throw new DomainException(ErrorCodes.PartyCreditInvalid, "The credit limit cannot be negative.");
        }

        Name = PartyRules.NormalizeName(name);
        Kind = kind;
        Phone = PartyRules.CleanNumber(phone, 30, "تلفن");
        Mobile = PartyRules.CleanNumber(mobile, 30, "موبایل");
        Address = PartyRules.CleanText(address, 500);
        NationalId = PartyRules.NormalizeNationalId(nationalId);
        EconomicCode = PartyRules.CleanNumber(economicCode, 20, "کد اقتصادی");
        PostalCode = PartyRules.CleanNumber(postalCode, 20, "کد پستی");
        CreditLimit = creditLimit;
        Notes = PartyRules.CleanText(notes, 1000);
    }
}
