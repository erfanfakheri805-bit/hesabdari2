using AccountingERP.Domain.Common;

namespace AccountingERP.Domain.Inventory;

public enum StockMovementKind
{
    Opening = 1,
    PurchaseReceipt = 2,
    SaleIssue = 3,
    SaleReturnReceipt = 4,
    PurchaseReturnIssue = 5,
    ManualReceipt = 6,
    ManualIssue = 7,
    TransferIn = 8,
    TransferOut = 9,
    CountSurplus = 10,
    CountShortage = 11,
    Waste = 12,
    AssemblyIn = 13,
    AssemblyOut = 14,
    Reversal = 15
}

/// <summary>
/// One line of the stock card (کاردکس): a signed quantity (in milli-units) and a signed value (minor units) in one warehouse.
/// Receipts are positive, issues are negative. Movements are never edited or deleted: a mistake is corrected with a reversal.
/// </summary>
public sealed class StockMovement
{
    private StockMovement()
    {
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public DateOnly Date { get; private set; }

    public StockMovementKind Kind { get; private set; }

    public long QuantityMilli { get; private set; }

    public long ValueMinor { get; private set; }

    /// <summary>All the movements of one document share this id (a transfer has two, an assembly several).</summary>
    public Guid GroupId { get; private set; }

    /// <summary>Number of the stock document (invoices use their own number instead).</summary>
    public long? DocumentNumber { get; private set; }

    public string? SourceType { get; private set; }

    public Guid? SourceId { get; private set; }

    public Guid? JournalEntryId { get; private set; }

    /// <summary>When this movement undoes a document, the group of that document.</summary>
    public Guid? ReversesGroupId { get; private set; }

    public string? Description { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public decimal Quantity => QuantityStorage.FromMilli(QuantityMilli);

    public decimal Value => AmountStorage.FromMinor(ValueMinor);

    public static StockMovement Create(
        Guid companyId,
        Guid productId,
        Guid warehouseId,
        DateOnly date,
        StockMovementKind kind,
        long quantityMilli,
        long valueMinor,
        Guid groupId,
        string user,
        DateTimeOffset now,
        long? documentNumber = null,
        string? sourceType = null,
        Guid? sourceId = null,
        Guid? journalEntryId = null,
        Guid? reversesGroupId = null,
        string? description = null)
    {
        if (quantityMilli == 0)
        {
            throw new DomainException(ErrorCodes.StockQuantityInvalid, "A movement needs a quantity.");
        }

        return new StockMovement
        {
            Id = Ids.New(),
            CompanyId = companyId,
            ProductId = productId,
            WarehouseId = warehouseId,
            Date = date,
            Kind = kind,
            QuantityMilli = quantityMilli,
            ValueMinor = valueMinor,
            GroupId = groupId,
            DocumentNumber = documentNumber,
            SourceType = sourceType,
            SourceId = sourceId,
            JournalEntryId = journalEntryId,
            ReversesGroupId = reversesGroupId,
            Description = description,
            CreatedAt = now,
            CreatedBy = user
        };
    }

    /// <summary>Attaches the accounting document that was created for this movement.</summary>
    public void LinkJournal(Guid journalEntryId) => JournalEntryId = journalEntryId;
}
