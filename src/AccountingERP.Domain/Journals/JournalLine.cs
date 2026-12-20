using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Journals;

/// <summary>
/// One line of a journal entry. Amounts are kept as integer minor units (see <see cref="AmountStorage"/>).
/// Lines are created only through <see cref="JournalEntry.AddLine"/>.
/// </summary>
public sealed class JournalLine
{
    private JournalLine()
    {
    }

    public Guid Id { get; private set; }

    public Guid JournalEntryId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid? DetailAccountId { get; private set; }

    public long DebitMinor { get; private set; }

    public long CreditMinor { get; private set; }

    public string? Description { get; private set; }

    public Guid? CostCenterId { get; private set; }

    public Guid? ProjectId { get; private set; }

    public Guid? BranchId { get; private set; }

    public string? CurrencyCode { get; private set; }

    public decimal? ForeignAmount { get; private set; }

    public decimal? ExchangeRate { get; private set; }

    public decimal Debit => AmountStorage.FromMinor(DebitMinor);

    public decimal Credit => AmountStorage.FromMinor(CreditMinor);

    internal static JournalLine Create(Guid entryId, int lineNumber, JournalLineDraft draft, int amountDecimals)
    {
        if (draft.AccountId == Guid.Empty)
        {
            throw new DomainException(ErrorCodes.JournalLineAccountRequired, "A line needs an account.", ("line", lineNumber));
        }

        if (draft.Debit < 0m || draft.Credit < 0m)
        {
            throw new DomainException(ErrorCodes.JournalLineNegative, "Amounts cannot be negative.", ("line", lineNumber));
        }

        if (draft.Debit > 0m && draft.Credit > 0m)
        {
            throw new DomainException(ErrorCodes.JournalLineBothSides, "A line cannot have both debit and credit.", ("line", lineNumber));
        }

        if (draft.Debit == 0m && draft.Credit == 0m)
        {
            throw new DomainException(ErrorCodes.JournalLineZero, "A line needs a non-zero amount.", ("line", lineNumber));
        }

        var amount = draft.Debit > 0m ? draft.Debit : draft.Credit;
        if (amount > AmountStorage.MaxAbsAmount)
        {
            throw new DomainException(ErrorCodes.JournalAmountTooLarge, "Amount exceeds the supported range.", ("line", lineNumber));
        }

        if (decimal.Round(amount, amountDecimals, MidpointRounding.AwayFromZero) != amount)
        {
            throw new DomainException(
                ErrorCodes.JournalLinePrecision,
                "Amount has more decimals than the base currency allows.",
                ("line", lineNumber),
                ("decimals", amountDecimals));
        }

        string? currency = null;
        var hasForeignData = !string.IsNullOrWhiteSpace(draft.CurrencyCode)
            || draft.ForeignAmount.HasValue
            || draft.ExchangeRate.HasValue;
        if (hasForeignData)
        {
            currency = draft.CurrencyCode?.Trim().ToUpperInvariant();
            var valid = currency is { Length: 3 }
                && currency.All(char.IsAsciiLetterUpper)
                && draft.ForeignAmount.HasValue && draft.ForeignAmount.Value > 0m
                && draft.ExchangeRate.HasValue && draft.ExchangeRate.Value > 0m;
            if (valid)
            {
                try
                {
                    var converted = decimal.Round(
                        draft.ForeignAmount!.Value * draft.ExchangeRate!.Value,
                        amountDecimals,
                        MidpointRounding.AwayFromZero);
                    valid = Math.Abs(converted - amount) <= AmountStorage.Unit(amountDecimals);
                }
                catch (OverflowException)
                {
                    valid = false;
                }
            }

            if (!valid)
            {
                throw new DomainException(
                    ErrorCodes.JournalLineForeignInvalid,
                    "Foreign currency data is invalid or does not match the base amount.",
                    ("line", lineNumber));
            }
        }

        return new JournalLine
        {
            Id = Ids.New(),
            JournalEntryId = entryId,
            LineNumber = lineNumber,
            AccountId = draft.AccountId,
            DetailAccountId = draft.DetailAccountId,
            DebitMinor = AmountStorage.ToMinor(draft.Debit),
            CreditMinor = AmountStorage.ToMinor(draft.Credit),
            Description = Clean(draft.Description),
            CostCenterId = draft.CostCenterId,
            ProjectId = draft.ProjectId,
            BranchId = draft.BranchId,
            CurrencyCode = currency,
            ForeignAmount = currency is null ? null : draft.ForeignAmount,
            ExchangeRate = currency is null ? null : draft.ExchangeRate
        };
    }

    private static string? Clean(string? text)
    {
        var cleaned = PersianText.NormalizeLetters(text).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
