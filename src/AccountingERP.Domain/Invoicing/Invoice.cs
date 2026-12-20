using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Invoicing;

public enum InvoiceKind
{
    Sale = 1,
    Purchase = 2,
    SaleReturn = 3,
    PurchaseReturn = 4
}

public enum InvoiceStatus
{
    Posted = 1,
    Cancelled = 2
}

public enum PaymentMethod
{
    Cash = 1,
    Bank = 2,
    Cheque = 3
}

public static class InvoiceKindExtensions
{
    /// <summary>Sale and purchase-return bring money in; purchase and sale-return pay money out.</summary>
    public static bool IsMoneyIn(this InvoiceKind kind) => kind is InvoiceKind.Sale or InvoiceKind.PurchaseReturn;

    public static bool IsReturn(this InvoiceKind kind) => kind is InvoiceKind.SaleReturn or InvoiceKind.PurchaseReturn;

    public static bool IsSaleSide(this InvoiceKind kind) => kind is InvoiceKind.Sale or InvoiceKind.SaleReturn;

    public static string SequenceKey(this InvoiceKind kind) => kind switch
    {
        InvoiceKind.Sale => "invoice.sale",
        InvoiceKind.Purchase => "invoice.purchase",
        InvoiceKind.SaleReturn => "invoice.sale_return",
        _ => "invoice.purchase_return"
    };
}

public sealed class InvoiceLine
{
    private InvoiceLine()
    {
        ProductName = string.Empty;
        Unit = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid InvoiceId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid ProductId { get; private set; }

    /// <summary>The name and unit as they were when the invoice was written (a later rename must not change old invoices).</summary>
    public string ProductName { get; private set; }

    public string Unit { get; private set; }

    public bool IsService { get; private set; }

    public Guid? WarehouseId { get; private set; }

    public long QuantityMilli { get; private set; }

    public long UnitPriceMinor { get; private set; }

    public long GrossMinor { get; private set; }

    public long DiscountMinor { get; private set; }

    public long HeaderShareMinor { get; private set; }

    public long BaseMinor { get; private set; }

    public decimal VatRatePercent { get; private set; }

    public long TaxMinor { get; private set; }

    /// <summary>The cost of the goods: for a sale the cost of what left the warehouse, for a purchase the cost that entered it.</summary>
    public long CostMinor { get; private set; }

    public string? Description { get; private set; }

    public decimal Quantity => QuantityStorage.FromMilli(QuantityMilli);

    public decimal UnitPrice => AmountStorage.FromMinor(UnitPriceMinor);

    public decimal Gross => AmountStorage.FromMinor(GrossMinor);

    public decimal Discount => AmountStorage.FromMinor(DiscountMinor);

    public decimal Base => AmountStorage.FromMinor(BaseMinor);

    public decimal Tax => AmountStorage.FromMinor(TaxMinor);

    public decimal Cost => AmountStorage.FromMinor(CostMinor);

    internal static InvoiceLine Create(
        Guid invoiceId,
        int lineNumber,
        Guid productId,
        string productName,
        string unit,
        bool isService,
        Guid? warehouseId,
        decimal quantity,
        decimal unitPrice,
        CalcLineResult calc,
        decimal vatRatePercent,
        long costMinor,
        string? description) =>
        new()
        {
            Id = Ids.New(),
            InvoiceId = invoiceId,
            LineNumber = lineNumber,
            ProductId = productId,
            ProductName = productName,
            Unit = unit,
            IsService = isService,
            WarehouseId = warehouseId,
            QuantityMilli = QuantityStorage.ToMilli(quantity),
            UnitPriceMinor = AmountStorage.ToMinor(unitPrice),
            GrossMinor = AmountStorage.ToMinor(calc.Gross),
            DiscountMinor = AmountStorage.ToMinor(calc.Discount),
            HeaderShareMinor = AmountStorage.ToMinor(calc.HeaderShare),
            BaseMinor = AmountStorage.ToMinor(calc.Base),
            VatRatePercent = vatRatePercent,
            TaxMinor = AmountStorage.ToMinor(calc.Tax),
            CostMinor = costMinor,
            Description = string.IsNullOrWhiteSpace(description) ? null : PersianText.NormalizeLetters(description).Trim()
        };
}

public sealed class InvoicePayment
{
    private InvoicePayment()
    {
    }

    public Guid Id { get; private set; }

    public Guid InvoiceId { get; private set; }

    public PaymentMethod Method { get; private set; }

    public long AmountMinor { get; private set; }

    public Guid? CashBoxId { get; private set; }

    public Guid? BankAccountId { get; private set; }

    public Guid? ChequeId { get; private set; }

    public string? Reference { get; private set; }

    public decimal Amount => AmountStorage.FromMinor(AmountMinor);

    internal static InvoicePayment Create(Guid invoiceId, PaymentMethod method, decimal amount, Guid? cashBoxId, Guid? bankAccountId, Guid? chequeId, string? reference) =>
        new()
        {
            Id = Ids.New(),
            InvoiceId = invoiceId,
            Method = method,
            AmountMinor = AmountStorage.ToMinor(amount),
            CashBoxId = cashBoxId,
            BankAccountId = bankAccountId,
            ChequeId = chequeId,
            Reference = string.IsNullOrWhiteSpace(reference) ? null : PersianText.NormalizeLetters(reference).Trim()
        };
}

/// <summary>
/// A sale, purchase or return invoice. Once saved it is final: a mistake is corrected by cancelling it (which reverses the accounting
/// document and the stock movements) and writing a new one.
/// </summary>
public sealed class Invoice
{
    private readonly List<InvoiceLine> _lines = new();
    private readonly List<InvoicePayment> _payments = new();

    private Invoice()
    {
        PartyName = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid FiscalYearId { get; private set; }

    public InvoiceKind Kind { get; private set; }

    public long Number { get; private set; }

    public DateOnly Date { get; private set; }

    public Guid PartyId { get; private set; }

    public string PartyName { get; private set; }

    public string? Description { get; private set; }

    public string? Reference { get; private set; }

    public long SubtotalMinor { get; private set; }

    public long LineDiscountMinor { get; private set; }

    public long HeaderDiscountMinor { get; private set; }

    public long TaxableMinor { get; private set; }

    public long TaxMinor { get; private set; }

    public long TotalMinor { get; private set; }

    public long PaidMinor { get; private set; }

    public Guid? JournalEntryId { get; private set; }

    public long? JournalNumber { get; private set; }

    /// <summary>All the stock movements of the invoice share this group id (null when it has only services).</summary>
    public Guid? StockGroupId { get; private set; }

    public InvoiceStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateOnly? CancelledOn { get; private set; }

    public string? CancelReason { get; private set; }

    public Guid? ReversalJournalId { get; private set; }

    public long Version { get; private set; }

    public IReadOnlyList<InvoiceLine> Lines => _lines;

    public IReadOnlyList<InvoicePayment> Payments => _payments;

    public decimal Subtotal => AmountStorage.FromMinor(SubtotalMinor);

    public decimal Taxable => AmountStorage.FromMinor(TaxableMinor);

    public decimal Tax => AmountStorage.FromMinor(TaxMinor);

    public decimal Total => AmountStorage.FromMinor(TotalMinor);

    public decimal Paid => AmountStorage.FromMinor(PaidMinor);

    public decimal Remaining => AmountStorage.FromMinor(TotalMinor - PaidMinor);

    public static Invoice Create(
        Guid id,
        Guid companyId,
        Guid fiscalYearId,
        InvoiceKind kind,
        long number,
        DateOnly date,
        Guid partyId,
        string partyName,
        InvoiceCalculation calculation,
        string? description,
        string? reference,
        string user,
        DateTimeOffset now)
    {
        var invoice = new Invoice
        {
            Id = id,
            CompanyId = companyId,
            FiscalYearId = fiscalYearId,
            Kind = kind,
            Number = number,
            Date = date,
            PartyId = partyId,
            PartyName = partyName,
            Description = string.IsNullOrWhiteSpace(description) ? null : PersianText.NormalizeLetters(description).Trim(),
            Reference = string.IsNullOrWhiteSpace(reference) ? null : PersianText.NormalizeLetters(reference).Trim(),
            SubtotalMinor = AmountStorage.ToMinor(calculation.Subtotal),
            LineDiscountMinor = AmountStorage.ToMinor(calculation.LineDiscount),
            HeaderDiscountMinor = AmountStorage.ToMinor(calculation.HeaderDiscount),
            TaxableMinor = AmountStorage.ToMinor(calculation.Taxable),
            TaxMinor = AmountStorage.ToMinor(calculation.Tax),
            TotalMinor = AmountStorage.ToMinor(calculation.Total),
            Status = InvoiceStatus.Posted,
            CreatedAt = now,
            CreatedBy = user,
            Version = 1
        };
        return invoice;
    }

    public InvoiceLine AddLine(
        Guid productId,
        string productName,
        string unit,
        bool isService,
        Guid? warehouseId,
        decimal quantity,
        decimal unitPrice,
        CalcLineResult calc,
        decimal vatRatePercent,
        long costMinor,
        string? description)
    {
        var line = InvoiceLine.Create(Id, _lines.Count + 1, productId, productName, unit, isService, warehouseId, quantity, unitPrice, calc, vatRatePercent, costMinor, description);
        _lines.Add(line);
        return line;
    }

    public InvoicePayment AddPayment(PaymentMethod method, decimal amount, Guid? cashBoxId, Guid? bankAccountId, Guid? chequeId, string? reference)
    {
        var payment = InvoicePayment.Create(Id, method, amount, cashBoxId, bankAccountId, chequeId, reference);
        _payments.Add(payment);
        PaidMinor += payment.AmountMinor;
        return payment;
    }

    public void LinkAccounting(Guid journalEntryId, long journalNumber, Guid? stockGroupId)
    {
        JournalEntryId = journalEntryId;
        JournalNumber = journalNumber;
        StockGroupId = stockGroupId;
    }

    public void Cancel(DateOnly date, string? reason, Guid reversalJournalId)
    {
        if (Status == InvoiceStatus.Cancelled)
        {
            throw new DomainException(ErrorCodes.InvoiceAlreadyCancelled, "The invoice is already cancelled.");
        }

        Status = InvoiceStatus.Cancelled;
        CancelledOn = date;
        CancelReason = string.IsNullOrWhiteSpace(reason) ? null : PersianText.NormalizeLetters(reason).Trim();
        ReversalJournalId = reversalJournalId;
        Version++;
    }
}
