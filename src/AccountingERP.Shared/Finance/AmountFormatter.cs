using System.Globalization;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Shared.Finance;

/// <summary>
/// How amounts are shown to the user. Money is always stored in the base currency (IRR);
/// the display unit only changes presentation. The unit is configurable because the national
/// currency is being redenominated (see docs/ACCOUNTING-RULES.md).
/// </summary>
public sealed record CurrencyDisplayUnit(string Code, string Label, decimal RialsPerUnit)
{
    public static CurrencyDisplayUnit Rial { get; } = new("IRR", "ریال", 1m);

    /// <summary>The everyday toman: 1 toman = 10 rials.</summary>
    public static CurrencyDisplayUnit Toman { get; } = new("IRT", "تومان", 10m);
}

public static class AmountFormatter
{
    /// <summary>
    /// Formats <paramref name="baseAmount"/> (in base currency) for display. Display rounding never
    /// changes the stored value.
    /// </summary>
    public static string Format(
        decimal baseAmount,
        CurrencyDisplayUnit unit,
        bool persianDigits = true,
        int decimals = 0,
        bool withLabel = false)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.RialsPerUnit <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(unit));
        }

        if (decimals < 0 || decimals > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(decimals));
        }

        var shown = Math.Round(baseAmount / unit.RialsPerUnit, decimals, MidpointRounding.AwayFromZero);
        var text = shown.ToString("N" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        if (persianDigits)
        {
            text = PersianText.ToPersianDigits(text).Replace(',', '\u066C').Replace('.', '\u066B');
        }

        return withLabel ? text + " " + unit.Label : text;
    }

    /// <summary>
    /// Reads an amount that a person typed in the display unit and converts it to the base currency (rials),
    /// the inverse of <see cref="Format"/>. Persian digits and separators are accepted; blank text, other text
    /// and amounts too large for <see cref="decimal"/> are rejected.
    /// </summary>
    public static bool TryParse(string? text, CurrencyDisplayUnit unit, out decimal baseAmount)
    {
        ArgumentNullException.ThrowIfNull(unit);
        baseAmount = 0m;
        if (unit.RialsPerUnit <= 0m || !PersianText.TryParseAmount(text, out var typed))
        {
            return false;
        }

        try
        {
            baseAmount = typed * unit.RialsPerUnit;
        }
        catch (OverflowException)
        {
            baseAmount = 0m;
            return false;
        }

        return true;
    }
}
