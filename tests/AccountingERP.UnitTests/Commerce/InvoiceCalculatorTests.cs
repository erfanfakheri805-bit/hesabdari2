using AccountingERP.Domain.Common;
using AccountingERP.Domain.Invoicing;

namespace AccountingERP.UnitTests.Commerce;

public class InvoiceCalculatorTests
{
    private static CalcLineInput Line(decimal qty, decimal price, decimal discount = 0m, decimal vat = 10m) => new(qty, price, discount, vat);

    [Fact]
    public void SimpleLine_AddsTenPercent()
    {
        var result = InvoiceCalculator.Calculate(new[] { Line(2m, 1_000m) }, 0m);
        Assert.Equal(2_000m, result.Subtotal);
        Assert.Equal(2_000m, result.Taxable);
        Assert.Equal(200m, result.Tax);
        Assert.Equal(2_200m, result.Total);
    }

    [Fact]
    public void LineAndHeaderDiscounts_ReduceTheTaxBase_AndTheHeaderDiscountIsSpreadExactly()
    {
        var result = InvoiceCalculator.Calculate(new[] { Line(1m, 1_000m), Line(3m, 1_000m) }, 400m);
        Assert.Equal(4_000m, result.Subtotal);
        Assert.Equal(new[] { 100m, 300m }, result.Lines.Select(l => l.HeaderShare).ToArray());
        Assert.Equal(new[] { 900m, 2_700m }, result.Lines.Select(l => l.Base).ToArray());
        Assert.Equal(3_600m, result.Taxable);
        Assert.Equal(360m, result.Tax);
        Assert.Equal(3_960m, result.Total);
    }

    [Fact]
    public void HeaderDiscount_NeverLosesARial()
    {
        var result = InvoiceCalculator.Calculate(new[] { Line(1m, 100m, vat: 0m), Line(1m, 100m, vat: 0m), Line(1m, 100m, vat: 0m) }, 100m);
        Assert.Equal(100m, result.Lines.Sum(l => l.HeaderShare));
        Assert.Equal(200m, result.Total);
        Assert.Equal(new[] { 34m, 33m, 33m }, result.Lines.Select(l => l.HeaderShare).ToArray());
    }

    [Fact]
    public void LineDiscount_ComesOffBeforeTax()
    {
        var result = InvoiceCalculator.Calculate(new[] { Line(5m, 200m, discount: 100m) }, 0m);
        Assert.Equal(1_000m, result.Subtotal);
        Assert.Equal(100m, result.LineDiscount);
        Assert.Equal(900m, result.Taxable);
        Assert.Equal(90m, result.Tax);
        Assert.Equal(990m, result.Total);
    }

    [Fact]
    public void Amounts_AreRoundedToWholeRials_HalfAwayFromZero()
    {
        // 15 x 10% = 1.5 -> 2 ; 2.5 x 1001 = 2502.5 -> 2503
        Assert.Equal(2m, InvoiceCalculator.Calculate(new[] { Line(1m, 15m) }, 0m).Tax);
        Assert.Equal(2_503m, InvoiceCalculator.Calculate(new[] { Line(2.5m, 1_001m, vat: 0m) }, 0m).Subtotal);
    }

    [Fact]
    public void ExemptItems_PayNoTax()
    {
        var result = InvoiceCalculator.Calculate(new[] { Line(1m, 500m, vat: 0m), Line(1m, 500m, vat: 10m) }, 0m);
        Assert.Equal(50m, result.Tax);
        Assert.Equal(1_050m, result.Total);
    }

    [Fact]
    public void TotalIsAlwaysTaxableAndTaxAdded()
    {
        var result = InvoiceCalculator.Calculate(new[] { Line(3m, 333m), Line(7m, 17m, 9m), Line(0.5m, 999m, vat: 9m) }, 123m);
        Assert.Equal(result.Taxable + result.Tax, result.Total);
        Assert.Equal(result.Subtotal - result.LineDiscount - result.HeaderDiscount, result.Taxable);
        Assert.Equal(result.Lines.Sum(l => l.Base), result.Taxable);
    }

    [Theory]
    [InlineData(0, 100, 0, ErrorCodes.InvoiceLineInvalid)]
    [InlineData(1, -1, 0, ErrorCodes.InvoiceLineInvalid)]
    [InlineData(1.0005, 100, 0, ErrorCodes.InvoiceLineInvalid)]
    [InlineData(1, 100, 101, ErrorCodes.InvoiceLineDiscountInvalid)]
    [InlineData(1, 100, -1, ErrorCodes.InvoiceLineDiscountInvalid)]
    public void InvalidLines_AreRefused(double qty, double price, double discount, string code)
    {
        var exception = Assert.Throws<DomainException>(() =>
            InvoiceCalculator.Calculate(new[] { Line((decimal)qty, (decimal)price, (decimal)discount) }, 0m));
        Assert.Equal(code, exception.Code);
    }

    [Fact]
    public void InvalidHeaderDiscount_AndEmptyInvoices_AreRefused()
    {
        Assert.Equal(ErrorCodes.InvoiceHeaderDiscountInvalid, Assert.Throws<DomainException>(() => InvoiceCalculator.Calculate(new[] { Line(1m, 100m) }, 101m)).Code);
        Assert.Equal(ErrorCodes.InvoiceHeaderDiscountInvalid, Assert.Throws<DomainException>(() => InvoiceCalculator.Calculate(new[] { Line(1m, 100m) }, -1m)).Code);
        Assert.Equal(ErrorCodes.InvoiceNoLines, Assert.Throws<DomainException>(() => InvoiceCalculator.Calculate(Array.Empty<CalcLineInput>(), 0m)).Code);
    }
}
