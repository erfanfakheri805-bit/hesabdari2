using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;
using AccountingERP.Shared.Calendar;
using AccountingERP.Shared.Finance;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Journals;

/// <summary>One row of the journal entry form exactly as the user typed it.</summary>
public sealed record JournalFormLine(
    Guid? AccountId,
    Guid? DetailAccountId,
    string? DebitText,
    string? CreditText,
    string? Description);

public sealed record JournalFormTotals(decimal Debit, decimal Credit, bool HasInvalidAmount)
{
    public decimal Difference => Debit - Credit;

    public bool IsBalanced => !HasInvalidAmount && Debit > 0m && Debit == Credit;
}

/// <summary>
/// Turns what the user typed in the journal entry form into domain input. Kept out of the UI so it is testable:
/// Persian digits and separators are accepted, empty rows are recognized, errors carry the row number.
/// </summary>
public static class JournalForm
{
    public static bool IsEmpty(JournalFormLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.AccountId is null
            && line.DetailAccountId is null
            && string.IsNullOrWhiteSpace(line.DebitText)
            && string.IsNullOrWhiteSpace(line.CreditText)
            && string.IsNullOrWhiteSpace(line.Description);
    }

    /// <summary>
    /// Live totals while typing, in the base currency (rials); unreadable amounts count as zero and raise
    /// <see cref="JournalFormTotals.HasInvalidAmount"/>. Amounts are typed in <paramref name="unit"/>, the unit the
    /// screens show (rial when omitted).
    /// </summary>
    public static JournalFormTotals Totals(IEnumerable<JournalFormLine> lines, CurrencyDisplayUnit? unit = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        decimal debit = 0m;
        decimal credit = 0m;
        var invalid = false;
        foreach (var line in lines)
        {
            if (!TryParse(line.DebitText, unit, out var debitAmount))
            {
                invalid = true;
            }
            else
            {
                debit += debitAmount;
            }

            if (!TryParse(line.CreditText, unit, out var creditAmount))
            {
                invalid = true;
            }
            else
            {
                credit += creditAmount;
            }
        }

        return new JournalFormTotals(debit, credit, invalid);
    }

    /// <summary>
    /// Builds the domain lines (amounts in rials). Row numbers in errors are 1-based positions in <paramref name="lines"/>.
    /// Amounts are typed in <paramref name="unit"/>, the unit the screens show (rial when omitted).
    /// </summary>
    public static IReadOnlyList<JournalLineDraft> ToDrafts(IReadOnlyList<JournalFormLine> lines, CurrencyDisplayUnit? unit = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            throw new DomainException(ErrorCodes.JournalFormNoLines, "No lines were entered.");
        }

        var drafts = new List<JournalLineDraft>(lines.Count);
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (!TryParse(line.DebitText, unit, out var debit) || !TryParse(line.CreditText, unit, out var credit))
            {
                throw new DomainException(
                    ErrorCodes.JournalFormAmountInvalid,
                    "An amount could not be read.",
                    ("line", index + 1));
            }

            drafts.Add(new JournalLineDraft(line.AccountId ?? Guid.Empty, debit, credit, line.DetailAccountId, line.Description));
        }

        return drafts;
    }

    /// <summary>Reads a Jalali date typed as yyyy/MM/dd (Persian or ASCII digits).</summary>
    public static DateOnly ParseDate(string? text)
    {
        if (!JalaliDate.TryParse(text, out var jalali))
        {
            throw new DomainException(ErrorCodes.JournalFormDateInvalid, "The date is not a valid Jalali date.");
        }

        return jalali.ToDateOnly();
    }

    /// <summary>Blank means zero; anything else must be a number (Persian digits and separators allowed). Read as rials.</summary>
    public static bool TryParse(string? text, out decimal amount) => TryParse(text, null, out amount);

    /// <summary>
    /// Blank means zero; anything else must be a number typed in <paramref name="unit"/> (rial when null).
    /// The result is in the base currency (rials).
    /// </summary>
    public static bool TryParse(string? text, CurrencyDisplayUnit? unit, out decimal amount)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            amount = 0m;
            return true;
        }

        return AmountFormatter.TryParse(text, unit ?? CurrencyDisplayUnit.Rial, out amount);
    }
}
