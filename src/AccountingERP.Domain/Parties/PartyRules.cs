using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Parties;

public static class PartyRules
{
    public const int MaxNameLength = 200;

    /// <summary>
    /// Validates an Iranian national code: ten digits whose last digit is a check digit
    /// (the weighted sum of the first nine digits, weights 10 down to 2, taken modulo 11).
    /// </summary>
    public static bool IsValidNationalCode(string? code)
    {
        var digits = PersianText.ToLatinDigits(code).Trim();
        if (digits.Length != 10 || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        if (digits.All(ch => ch == digits[0]))
        {
            return false;
        }

        var sum = 0;
        for (var index = 0; index < 9; index++)
        {
            sum += (digits[index] - '0') * (10 - index);
        }

        var remainder = sum % 11;
        var check = remainder < 2 ? remainder : 11 - remainder;
        return check == digits[9] - '0';
    }

    /// <summary>A national id of a legal entity (شناسهٔ ملی) has eleven digits.</summary>
    public static bool IsValidLegalId(string? code)
    {
        var digits = PersianText.ToLatinDigits(code).Trim();
        return digits.Length == 11 && digits.All(char.IsAsciiDigit);
    }

    internal static string? CleanText(string? text, int maxLength)
    {
        var cleaned = PersianText.NormalizeLetters(text).Trim();
        if (cleaned.Length == 0)
        {
            return null;
        }

        return cleaned.Length > maxLength ? cleaned.Substring(0, maxLength) : cleaned;
    }

    internal static string? CleanNumber(string? text, int maxLength, string field)
    {
        var cleaned = PersianText.ToLatinDigits(text).Trim();
        if (cleaned.Length == 0)
        {
            return null;
        }

        if (cleaned.Length > maxLength || !cleaned.All(ch => char.IsAsciiDigit(ch) || ch is '+' or '-' or ' ' or '(' or ')'))
        {
            throw new DomainException(ErrorCodes.PartyNumberInvalid, "The field may contain only digits.", ("field", field));
        }

        return cleaned;
    }

    internal static string NormalizeName(string? name)
    {
        var cleaned = PersianText.NormalizeLetters(name).Trim();
        if (cleaned.Length == 0 || cleaned.Length > MaxNameLength)
        {
            throw new DomainException(ErrorCodes.PartyNameRequired, "The name is required and may have at most 200 characters.");
        }

        return cleaned;
    }

    internal static string? NormalizeNationalId(string? value)
    {
        var cleaned = PersianText.ToLatinDigits(value).Trim();
        if (cleaned.Length == 0)
        {
            return null;
        }

        if (!IsValidNationalCode(cleaned) && !IsValidLegalId(cleaned))
        {
            throw new DomainException(ErrorCodes.PartyNationalIdInvalid, "The national code or legal id is not valid.");
        }

        return cleaned;
    }
}
