using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Banking;

/// <summary>A bank account of the business. Like a party, it owns a detail account so that its balance and statement come from the ledger.</summary>
public sealed class BankAccount
{
    private BankAccount()
    {
        Code = string.Empty;
        Title = string.Empty;
        BankName = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid DetailAccountId { get; private set; }

    public string Code { get; private set; }

    /// <summary>The name shown in pickers, for example "ملی - ۱۲۳۴".</summary>
    public string Title { get; private set; }

    public string BankName { get; private set; }

    public string? Branch { get; private set; }

    public string? AccountNumber { get; private set; }

    public string? CardNumber { get; private set; }

    public string? Iban { get; private set; }

    public bool IsActive { get; private set; }

    public long Version { get; private set; }

    public static BankAccount Create(
        Guid companyId,
        Guid detailAccountId,
        string code,
        string bankName,
        string? branch = null,
        string? accountNumber = null,
        string? cardNumber = null,
        string? iban = null,
        Guid? id = null)
    {
        var account = new BankAccount
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            DetailAccountId = detailAccountId,
            Code = PersianText.ToLatinDigits(code).Trim(),
            IsActive = true,
            Version = 1
        };
        account.Apply(bankName, branch, accountNumber, cardNumber, iban);
        return account;
    }

    public void Update(string bankName, string? branch, string? accountNumber, string? cardNumber, string? iban)
    {
        Apply(bankName, branch, accountNumber, cardNumber, iban);
        Version++;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        Version++;
    }

    private void Apply(string bankName, string? branch, string? accountNumber, string? cardNumber, string? iban)
    {
        var name = PersianText.NormalizeLetters(bankName).Trim();
        if (name.Length == 0 || name.Length > 100)
        {
            throw new DomainException(ErrorCodes.BankNameRequired, "The bank name is required.");
        }

        var number = PersianText.ToLatinDigits(accountNumber).Trim();
        if (number.Length > 30 || !number.All(ch => char.IsAsciiDigit(ch) || ch is '-' or '.' or '/'))
        {
            throw new DomainException(ErrorCodes.BankNumberInvalid, "The account number is invalid.");
        }

        var card = PersianText.ToLatinDigits(cardNumber).Replace("-", string.Empty).Replace(" ", string.Empty);
        if (card.Length > 0 && (card.Length != 16 || !card.All(char.IsAsciiDigit)))
        {
            throw new DomainException(ErrorCodes.BankCardInvalid, "The card number must have 16 digits.");
        }

        var shaba = PersianText.ToLatinDigits(iban).Replace(" ", string.Empty).ToUpperInvariant();
        if (shaba.Length > 0 && (shaba.Length != 26 || !shaba.StartsWith("IR", StringComparison.Ordinal) || !shaba.Skip(2).All(char.IsAsciiDigit)))
        {
            throw new DomainException(ErrorCodes.BankIbanInvalid, "The IBAN is invalid.");
        }

        BankName = name;
        Branch = Clean(branch, 100);
        AccountNumber = number.Length == 0 ? null : number;
        CardNumber = card.Length == 0 ? null : card;
        Iban = shaba.Length == 0 ? null : shaba;
        var tail = AccountNumber is null ? (CardNumber is null ? string.Empty : CardNumber.Substring(CardNumber.Length - 4)) : AccountNumber;
        Title = tail.Length == 0 ? name : name + " - " + PersianText.ToPersianDigits(tail);
    }

    private static string? Clean(string? text, int max)
    {
        var cleaned = PersianText.NormalizeLetters(text).Trim();
        return cleaned.Length == 0 ? null : (cleaned.Length > max ? cleaned.Substring(0, max) : cleaned);
    }
}
