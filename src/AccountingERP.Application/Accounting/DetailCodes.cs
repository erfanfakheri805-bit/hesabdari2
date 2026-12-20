using System.Globalization;
using AccountingERP.Domain.Accounts;

namespace AccountingERP.Application.Accounting;

/// <summary>Automatic codes for detail accounts: each kind has its own range so that people, cash boxes and banks are easy to tell apart.</summary>
internal static class DetailCodes
{
    public const long PartyStart = 10001;
    public const long PartyEnd = 29999;
    public const long CashStart = 30001;
    public const long CashEnd = 39999;
    public const long BankStart = 40001;
    public const long BankEnd = 49999;

    /// <summary>The next free code in the range (the highest used code plus one, or the start of the range).</summary>
    public static string Next(IEnumerable<DetailAccount> existing, long start, long end)
    {
        long maxInRange = start - 1;
        long maxOverall = start - 1;
        foreach (var detail in existing)
        {
            if (detail.Code.Length > 15 || !long.TryParse(detail.Code, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                continue;
            }

            if (number > maxOverall)
            {
                maxOverall = number;
            }

            if (number >= start && number <= end && number > maxInRange)
            {
                maxInRange = number;
            }
        }

        var next = maxInRange + 1;
        if (next > end)
        {
            next = maxOverall + 1;
        }

        return next.ToString(CultureInfo.InvariantCulture);
    }
}
