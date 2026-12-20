namespace AccountingERP.Domain.Common;

/// <summary>
/// Base-currency amounts are persisted as integer "minor units" (amount x 100) so that database
/// aggregation (SUM) is exact. The domain still works with <see cref="decimal"/>.
/// IRR uses 0 decimals, but the storage scale is fixed at 2 decimals for every base currency.
/// </summary>
public static class AmountStorage
{
    public const int Scale = 100;

    public const int MaxDecimals = 2;

    /// <summary>Largest absolute amount accepted on a single journal line (1e16 base units).</summary>
    public const decimal MaxAbsAmount = 10_000_000_000_000_000m;

    public static long ToMinor(decimal amount) =>
        checked((long)decimal.Round(amount * Scale, 0, MidpointRounding.AwayFromZero));

    public static decimal FromMinor(long minor) => minor / (decimal)Scale;

    /// <summary>The smallest step for the given number of decimals (1, 0.1 or 0.01).</summary>
    public static decimal Unit(int decimals)
    {
        if (decimals < 0 || decimals > MaxDecimals)
        {
            throw new ArgumentOutOfRangeException(nameof(decimals));
        }

        return new decimal(1, 0, 0, false, (byte)decimals);
    }
}
