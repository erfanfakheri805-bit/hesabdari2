namespace AccountingERP.Domain.Common;

/// <summary>
/// Stock quantities are persisted as integer "milli-units" (quantity x 1000), so that database aggregation (SUM) is exact
/// and fractional quantities (kilograms, metres) work. At most three decimals are kept.
/// </summary>
public static class QuantityStorage
{
    public const int Scale = 1000;

    public const int MaxDecimals = 3;

    /// <summary>Largest absolute quantity accepted on one movement (one trillion units).</summary>
    public const decimal MaxAbsQuantity = 1_000_000_000_000m;

    public static long ToMilli(decimal quantity) =>
        checked((long)decimal.Round(quantity * Scale, 0, MidpointRounding.AwayFromZero));

    public static decimal FromMilli(long milli) => milli / (decimal)Scale;

    /// <summary>True when the quantity has no more than three decimals.</summary>
    public static bool IsExact(decimal quantity) => decimal.Round(quantity, MaxDecimals, MidpointRounding.AwayFromZero) == quantity;
}
