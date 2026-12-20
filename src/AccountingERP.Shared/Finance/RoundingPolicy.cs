namespace AccountingERP.Shared.Finance;

/// <summary>
/// Deterministic monetary rounding. Default policy: half away from zero at the currency precision
/// (0 decimals for IRR). See docs/ACCOUNTING-RULES.md.
/// </summary>
public readonly record struct RoundingPolicy(int Decimals, MidpointRounding Mode)
{
    public static RoundingPolicy Rial => new(0, MidpointRounding.AwayFromZero);

    public static RoundingPolicy TwoDecimals => new(2, MidpointRounding.AwayFromZero);

    public decimal Apply(decimal value) => Math.Round(value, Decimals, Mode);

    /// <summary>True when the value already has no more precision than the policy allows.</summary>
    public bool IsExact(decimal value) => Apply(value) == value;
}
