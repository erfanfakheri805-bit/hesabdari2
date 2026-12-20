using AccountingERP.Domain.Common;
using AccountingERP.Shared.Finance;

namespace AccountingERP.Domain.Invoicing;

public sealed record CalcLineInput(decimal Quantity, decimal UnitPrice, decimal Discount, decimal VatRatePercent);

/// <summary>All amounts are whole rials. Base = gross - line discount - share of the invoice discount; tax = base x rate.</summary>
public sealed record CalcLineResult(decimal Gross, decimal Discount, decimal HeaderShare, decimal Base, decimal Tax);

public sealed record InvoiceCalculation(
    IReadOnlyList<CalcLineResult> Lines,
    decimal Subtotal,
    decimal LineDiscount,
    decimal HeaderDiscount,
    decimal Taxable,
    decimal Tax,
    decimal Total);

/// <summary>
/// The arithmetic of an invoice, in one pure place so the screen preview and the posted document can never disagree.
/// The invoice-level discount is spread over the lines in proportion to their net amount (exact to the last rial),
/// and VAT is worked out line by line on what is left.
/// </summary>
public static class InvoiceCalculator
{
    public static InvoiceCalculation Calculate(IReadOnlyList<CalcLineInput> lines, decimal headerDiscount)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            throw new DomainException(ErrorCodes.InvoiceNoLines, "An invoice needs at least one line.");
        }

        var gross = new decimal[lines.Count];
        var net = new decimal[lines.Count];
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var row = index + 1;
            if (line.Quantity <= 0m || !QuantityStorage.IsExact(line.Quantity) || line.Quantity > QuantityStorage.MaxAbsQuantity
                || line.UnitPrice < 0m || line.UnitPrice > AmountStorage.MaxAbsAmount || line.VatRatePercent < 0m || line.VatRatePercent > 100m)
            {
                throw new DomainException(ErrorCodes.InvoiceLineInvalid, "The line is invalid.", ("row", Persian(row)));
            }

            gross[index] = Round(line.Quantity * line.UnitPrice);
            if (line.Discount < 0m || Round(line.Discount) != line.Discount || line.Discount > gross[index])
            {
                throw new DomainException(ErrorCodes.InvoiceLineDiscountInvalid, "The line discount is invalid.", ("row", Persian(row)));
            }

            net[index] = gross[index] - line.Discount;
        }

        var netSum = net.Sum();
        if (headerDiscount < 0m || Round(headerDiscount) != headerDiscount || headerDiscount > netSum)
        {
            throw new DomainException(ErrorCodes.InvoiceHeaderDiscountInvalid, "The invoice discount is invalid.");
        }

        var shares = headerDiscount > 0m
            ? MoneyAllocator.Allocate(headerDiscount, net, 0)
            : new decimal[lines.Count];

        var results = new List<CalcLineResult>(lines.Count);
        for (var index = 0; index < lines.Count; index++)
        {
            var baseAmount = net[index] - shares[index];
            var tax = Round(baseAmount * lines[index].VatRatePercent / 100m);
            results.Add(new CalcLineResult(gross[index], lines[index].Discount, shares[index], baseAmount, tax));
        }

        var taxable = results.Sum(r => r.Base);
        var totalTax = results.Sum(r => r.Tax);
        return new InvoiceCalculation(
            results,
            gross.Sum(),
            lines.Sum(l => l.Discount),
            headerDiscount,
            taxable,
            totalTax,
            taxable + totalTax);
    }

    private static decimal Round(decimal value) => decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    private static string Persian(int number) => AccountingERP.Shared.Persian.PersianText.ToPersianDigits(number.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
