using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Accounts;

internal static class AccountRules
{
    public static string NormalizeCode(string? code)
    {
        var normalized = PersianText.ToLatinDigits(code).Trim();
        if (normalized.Length == 0 || normalized.Length > 20 || !normalized.All(char.IsAsciiDigit))
        {
            throw new DomainException(
                ErrorCodes.AccountCodeInvalid,
                "Code must contain only digits (1 to 20 characters).",
                ("code", code ?? string.Empty));
        }

        return normalized;
    }

    public static string NormalizeTitle(string? title)
    {
        var normalized = PersianText.NormalizeLetters(title).Trim();
        if (normalized.Length == 0)
        {
            throw new DomainException(ErrorCodes.AccountTitleRequired, "Title is required.");
        }

        return normalized;
    }
}
