using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Accounting;
using AccountingERP.Application.Auditing;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Settings;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Inventory;
using AccountingERP.Domain.Journals;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Inventory;

public sealed record StockLineInput(Guid ProductId, Guid WarehouseId, decimal Quantity, decimal UnitCost = 0m);

public sealed record CountLineInput(Guid ProductId, Guid WarehouseId, decimal CountedQuantity);

public sealed record OpeningStockCommand(Guid CompanyId, DateOnly Date, IReadOnlyList<StockLineInput> Lines, string User);

/// <summary>A manual stock receipt or issue. With a counter account an accounting document is created too; without one, only the stock card changes.</summary>
public sealed record StockInOutCommand(
    Guid CompanyId,
    DateOnly Date,
    bool IsReceipt,
    IReadOnlyList<StockLineInput> Lines,
    string? Description,
    Guid? CounterAccountId,
    Guid? CounterDetailAccountId,
    string User);

public sealed record TransferCommand(
    Guid CompanyId,
    DateOnly Date,
    Guid FromWarehouseId,
    Guid ToWarehouseId,
    IReadOnlyList<StockLineInput> Lines,
    string? Description,
    string User);

public sealed record WasteCommand(Guid CompanyId, DateOnly Date, IReadOnlyList<StockLineInput> Lines, string? Description, string User);

public sealed record CountCommand(Guid CompanyId, DateOnly Date, IReadOnlyList<CountLineInput> Lines, string? Description, string User);

/// <summary>Builds one finished product out of components; the finished goods cost exactly what the components cost.</summary>
public sealed record AssemblyCommand(
    Guid CompanyId,
    DateOnly Date,
    Guid ProductId,
    Guid WarehouseId,
    decimal Quantity,
    IReadOnlyList<StockLineInput> Components,
    string? Description,
    string User);

public sealed record StockDocumentResult(Guid GroupId, long DocumentNumber, Guid? JournalEntryId, long? JournalNumber, decimal TotalValue);

/// <summary>Where a stock movement came from (an invoice, a count ...), copied onto each movement for traceability.</summary>
public sealed record MovementSource(string? Type = null, Guid? Id = null, long? DocumentNumber = null, string? Description = null, Guid? JournalEntryId = null);

public sealed record StockReportRow(
    Guid ProductId,
    string Code,
    string Name,
    string Unit,
    string? Category,
    decimal Quantity,
    decimal Value,
    decimal UnitCost,
    decimal MinStock,
    bool BelowMinimum);

public sealed record StockReport(IReadOnlyList<StockReportRow> Rows, decimal TotalValue);

public sealed record KardexRow(
    DateOnly Date,
    long? DocumentNumber,
    StockMovementKind Kind,
    string Description,
    string Warehouse,
    decimal InQuantity,
    decimal InValue,
    decimal OutQuantity,
    decimal OutValue,
    decimal BalanceQuantity,
    decimal BalanceValue);

public sealed record Kardex(
    Product Product,
    decimal OpeningQuantity,
    decimal OpeningValue,
    IReadOnlyList<KardexRow> Rows,
    decimal ClosingQuantity,
    decimal ClosingValue);

public sealed record StockReconciliation(decimal StockValue, decimal LedgerValue, decimal Difference);

/// <summary>
/// The stock ledger. Goods are valued at the moving weighted average cost (one cost per item, whichever warehouse holds it);
/// every value is rounded to whole rials so the stock value always matches the accounting document that was posted for it.
/// </summary>
public sealed class StockService
{
    public const string DocumentSequenceKey = "stock.doc";
    public const string InvoiceSourceType = "invoice";

    private readonly IUnitOfWork _unitOfWork;
    private readonly IStockRepository _stock;
    private readonly IProductRepository _products;
    private readonly IWarehouseRepository _warehouses;
    private readonly INumberSequenceRepository _numbers;
    private readonly IFiscalYearRepository _fiscalYears;
    private readonly IJournalRepository _journalRepository;
    private readonly JournalService _journals;
    private readonly StandardAccountResolver _standardAccounts;
    private readonly SettingsService _settings;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public StockService(
        IUnitOfWork unitOfWork,
        IStockRepository stock,
        IProductRepository products,
        IWarehouseRepository warehouses,
        INumberSequenceRepository numbers,
        IFiscalYearRepository fiscalYears,
        IJournalRepository journalRepository,
        JournalService journals,
        StandardAccountResolver standardAccounts,
        SettingsService settings,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _stock = stock;
        _products = products;
        _warehouses = warehouses;
        _numbers = numbers;
        _fiscalYears = fiscalYears;
        _journalRepository = journalRepository;
        _journals = journals;
        _standardAccounts = standardAccounts;
        _settings = settings;
        _audit = audit;
        _clock = clock;
    }

    // ---------------------------------------------------------------- documents

    /// <summary>Opening stock fills the stock card only. The value is entered in the opening journal entry on account 1301 by the accountant.</summary>
    public Task<StockDocumentResult> OpeningAsync(OpeningStockCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var set = await LoadAsync(command.CompanyId, command.Lines.Select(l => (l.ProductId, l.WarehouseId)), ct);
            var number = await NextDocumentNumberAsync(command.CompanyId, command.Date, ct);
            var group = Ids.New();
            long total = 0;
            foreach (var line in RequireLines(command.Lines))
            {
                var qty = ToMilli(line.Quantity);
                var value = LineValue(line.UnitCost, line.Quantity);
                await ReceiveCoreAsync(set.Product(line.ProductId), set.Warehouse(line.WarehouseId), qty, value, command.Date,
                    StockMovementKind.Opening, group, command.User, new MovementSource("opening", null, number, "موجودی اول دوره"), ct);
                total += value;
            }

            await AuditAsync(command.User, "stock.opening", group, total, ct);
            return new StockDocumentResult(group, number, null, null, AmountStorage.FromMinor(total));
        }, cancellationToken);
    }

    public Task<StockDocumentResult> InOutAsync(StockInOutCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var set = await LoadAsync(command.CompanyId, command.Lines.Select(l => (l.ProductId, l.WarehouseId)), ct);
            var allowNegative = (await _settings.GetAsync(command.CompanyId, ct)).AllowNegativeStock;
            var number = await NextDocumentNumberAsync(command.CompanyId, command.Date, ct);
            var group = Ids.New();
            var description = string.IsNullOrWhiteSpace(command.Description) ? (command.IsReceipt ? "ورود کالا" : "خروج کالا") : command.Description!.Trim();
            var source = new MovementSource("inout", null, number, description);
            long total = 0;
            foreach (var line in RequireLines(command.Lines))
            {
                var product = set.Product(line.ProductId);
                var warehouse = set.Warehouse(line.WarehouseId);
                var qty = ToMilli(line.Quantity);
                if (command.IsReceipt)
                {
                    var value = LineValue(line.UnitCost, line.Quantity);
                    await ReceiveCoreAsync(product, warehouse, qty, value, command.Date, StockMovementKind.ManualReceipt, group, command.User, source, ct);
                    total += value;
                }
                else
                {
                    total += await IssueCoreAsync(product, warehouse, qty, command.Date, StockMovementKind.ManualIssue, group, command.User, source, allowNegative, ct);
                }
            }

            var journal = await PostJournalAsync(
                command.CompanyId, command.Date, number, description, total, command.User, group,
                debit: command.IsReceipt ? (StandardAccounts.Inventory, null) : (null, command.CounterAccountId),
                credit: command.IsReceipt ? (null, command.CounterAccountId) : (StandardAccounts.Inventory, null),
                command.CounterDetailAccountId, requireCounter: true, ct);
            await AuditAsync(command.User, command.IsReceipt ? "stock.receipt" : "stock.issue", group, total, ct);
            return new StockDocumentResult(group, number, journal?.Id, journal?.Number, AmountStorage.FromMinor(total));
        }, cancellationToken);
    }

    public Task<StockDocumentResult> TransferAsync(TransferCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FromWarehouseId == command.ToWarehouseId)
        {
            throw new DomainException(ErrorCodes.StockTransferSameWarehouse, "Source and destination must differ.");
        }

        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var pairs = command.Lines.SelectMany(l => new[] { (l.ProductId, command.FromWarehouseId), (l.ProductId, command.ToWarehouseId) });
            var set = await LoadAsync(command.CompanyId, pairs, ct);
            var allowNegative = (await _settings.GetAsync(command.CompanyId, ct)).AllowNegativeStock;
            var number = await NextDocumentNumberAsync(command.CompanyId, command.Date, ct);
            var group = Ids.New();
            var description = string.IsNullOrWhiteSpace(command.Description) ? "انتقال بین انبارها" : command.Description!.Trim();
            var source = new MovementSource("transfer", null, number, description);
            long total = 0;
            foreach (var line in RequireLines(command.Lines))
            {
                var product = set.Product(line.ProductId);
                var qty = ToMilli(line.Quantity);
                var value = await IssueCoreAsync(product, set.Warehouse(command.FromWarehouseId), qty, command.Date, StockMovementKind.TransferOut, group, command.User, source, allowNegative, ct);
                await ReceiveCoreAsync(product, set.Warehouse(command.ToWarehouseId), qty, value, command.Date, StockMovementKind.TransferIn, group, command.User, source, ct);
                total += value;
            }

            await AuditAsync(command.User, "stock.transfer", group, total, ct);
            return new StockDocumentResult(group, number, null, null, AmountStorage.FromMinor(total));
        }, cancellationToken);
    }

    /// <summary>Goods spoiled or used up: issues them at cost and charges the cost to the waste expense account.</summary>
    public Task<StockDocumentResult> WasteAsync(WasteCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var set = await LoadAsync(command.CompanyId, command.Lines.Select(l => (l.ProductId, l.WarehouseId)), ct);
            var allowNegative = (await _settings.GetAsync(command.CompanyId, ct)).AllowNegativeStock;
            var number = await NextDocumentNumberAsync(command.CompanyId, command.Date, ct);
            var group = Ids.New();
            var description = string.IsNullOrWhiteSpace(command.Description) ? "ضایعات و مصرف کالا" : command.Description!.Trim();
            var source = new MovementSource("waste", null, number, description);
            long total = 0;
            foreach (var line in RequireLines(command.Lines))
            {
                total += await IssueCoreAsync(set.Product(line.ProductId), set.Warehouse(line.WarehouseId), ToMilli(line.Quantity),
                    command.Date, StockMovementKind.Waste, group, command.User, source, allowNegative, ct);
            }

            var journal = await PostJournalAsync(
                command.CompanyId, command.Date, number, description, total, command.User, group,
                debit: (StandardAccounts.StockWaste, null), credit: (StandardAccounts.Inventory, null), null, requireCounter: false, ct);
            await AuditAsync(command.User, "stock.waste", group, total, ct);
            return new StockDocumentResult(group, number, journal?.Id, journal?.Number, AmountStorage.FromMinor(total));
        }, cancellationToken);
    }

    /// <summary>
    /// A physical count: for each counted item the difference with the book quantity becomes a surplus (income) or a shortage (expense)
    /// valued at the average cost.
    /// </summary>
    public Task<StockDocumentResult> CountAsync(CountCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var set = await LoadAsync(command.CompanyId, command.Lines.Select(l => (l.ProductId, l.WarehouseId)), ct);
            if (command.Lines.Count == 0)
            {
                throw new DomainException(ErrorCodes.StockNoLines, "No lines.");
            }

            var number = await NextDocumentNumberAsync(command.CompanyId, command.Date, ct);
            var group = Ids.New();
            var description = string.IsNullOrWhiteSpace(command.Description) ? "شمارش و تعدیل موجودی انبار" : command.Description!.Trim();
            var source = new MovementSource("count", null, number, description);
            long surplus = 0;
            long shortage = 0;
            var changed = 0;
            foreach (var line in command.Lines)
            {
                if (line.CountedQuantity < 0m || !QuantityStorage.IsExact(line.CountedQuantity))
                {
                    throw new DomainException(ErrorCodes.StockCountInvalid, "Invalid counted quantity.");
                }

                var product = set.Product(line.ProductId);
                var warehouse = set.Warehouse(line.WarehouseId);
                var book = await _stock.GetBalanceAsync(command.CompanyId, product.Id, warehouse.Id, null, ct);
                var difference = QuantityStorage.ToMilli(line.CountedQuantity) - book.QuantityMilli;
                if (difference == 0)
                {
                    continue;
                }

                changed++;
                if (difference > 0)
                {
                    var total = await _stock.GetBalanceAsync(command.CompanyId, product.Id, null, null, ct);
                    var value = CostOfQuantity(product, total, difference);
                    await ReceiveCoreAsync(product, warehouse, difference, value, command.Date, StockMovementKind.CountSurplus, group, command.User, source, ct);
                    surplus += value;
                }
                else
                {
                    shortage += await IssueCoreAsync(product, warehouse, -difference, command.Date, StockMovementKind.CountShortage, group, command.User, source, true, ct);
                }
            }

            if (changed == 0)
            {
                throw new DomainException(ErrorCodes.StockNoDifference, "The count equals the book stock.");
            }

            var accounts = await _standardAccounts.ResolveAsync(
                command.CompanyId,
                new[] { StandardAccounts.Inventory }.Concat(surplus > 0 ? new[] { StandardAccounts.StockSurplus } : Array.Empty<string>())
                    .Concat(shortage > 0 ? new[] { StandardAccounts.StockShortage } : Array.Empty<string>()),
                ct);
            var lines = new List<JournalLineDraft>();
            if (surplus > 0)
            {
                lines.Add(new JournalLineDraft(accounts[StandardAccounts.Inventory].Id, AmountStorage.FromMinor(surplus), 0m));
                lines.Add(new JournalLineDraft(accounts[StandardAccounts.StockSurplus].Id, 0m, AmountStorage.FromMinor(surplus)));
            }

            if (shortage > 0)
            {
                lines.Add(new JournalLineDraft(accounts[StandardAccounts.StockShortage].Id, AmountStorage.FromMinor(shortage), 0m));
                lines.Add(new JournalLineDraft(accounts[StandardAccounts.Inventory].Id, 0m, AmountStorage.FromMinor(shortage)));
            }

            Guid? journalId = null;
            long? journalNumber = null;
            if (lines.Count > 0)
            {
                var posted = await _journals.CreatePostedInTransactionAsync(
                    new CreateJournalCommand(command.CompanyId, command.Date, JournalEntryType.Automatic, description, "انبار " + PersianText.ToPersianDigits(number.ToString(CultureInfo.InvariantCulture)), lines, command.User),
                    ct);
                journalId = posted.Id;
                journalNumber = posted.Number;
                await LinkJournalAsync(group, posted.Id, ct);
            }

            await AuditAsync(command.User, "stock.count", group, surplus + shortage, ct);
            return new StockDocumentResult(group, number, journalId, journalNumber, AmountStorage.FromMinor(surplus + shortage));
        }, cancellationToken);
    }

    public Task<StockDocumentResult> AssembleAsync(AssemblyCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var pairs = command.Components.Select(l => (l.ProductId, l.WarehouseId)).Append((command.ProductId, command.WarehouseId));
            var set = await LoadAsync(command.CompanyId, pairs, ct);
            var allowNegative = (await _settings.GetAsync(command.CompanyId, ct)).AllowNegativeStock;
            var number = await NextDocumentNumberAsync(command.CompanyId, command.Date, ct);
            var group = Ids.New();
            var description = string.IsNullOrWhiteSpace(command.Description) ? "تولید یا مونتاژ کالا" : command.Description!.Trim();
            var source = new MovementSource("assembly", null, number, description);
            long total = 0;
            foreach (var line in RequireLines(command.Components))
            {
                total += await IssueCoreAsync(set.Product(line.ProductId), set.Warehouse(line.WarehouseId), ToMilli(line.Quantity),
                    command.Date, StockMovementKind.AssemblyOut, group, command.User, source, allowNegative, ct);
            }

            await ReceiveCoreAsync(set.Product(command.ProductId), set.Warehouse(command.WarehouseId), ToMilli(command.Quantity), total,
                command.Date, StockMovementKind.AssemblyIn, group, command.User, source, ct);
            await AuditAsync(command.User, "stock.assembly", group, total, ct);
            return new StockDocumentResult(group, number, null, null, AmountStorage.FromMinor(total));
        }, cancellationToken);
    }

    /// <summary>Undoes a stock document (and its accounting document, when it has one). Documents made by an invoice are undone by cancelling the invoice.</summary>
    public Task<StockDocumentResult> ReverseDocumentAsync(Guid groupId, DateOnly date, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var movements = await _stock.GetGroupAsync(groupId, ct);
            if (movements.Count == 0)
            {
                throw new DomainException(ErrorCodes.StockDocumentNotFound, "Stock document not found.");
            }

            if (movements.Any(m => m.SourceType == InvoiceSourceType))
            {
                throw new DomainException(ErrorCodes.StockDocumentLinked, "The document belongs to an invoice.");
            }

            var companyId = movements[0].CompanyId;
            var allowNegative = (await _settings.GetAsync(companyId, ct)).AllowNegativeStock;
            var number = await NextDocumentNumberAsync(companyId, date, ct);
            var reversalGroup = await ReverseGroupCoreAsync(groupId, date, user, allowNegative, new MovementSource("reversal", null, number, "برگشت سند انبار"), ct);

            Guid? journalId = null;
            long? journalNumber = null;
            var linked = movements.FirstOrDefault(m => m.JournalEntryId.HasValue)?.JournalEntryId;
            if (linked.HasValue)
            {
                var reversal = await _journals.ReverseInTransactionAsync(linked.Value, date, "برگشت سند انبار شمارهٔ " + PersianText.ToPersianDigits((movements[0].DocumentNumber ?? 0).ToString(CultureInfo.InvariantCulture)), user, ct);
                journalId = reversal.ReversalId;
                journalNumber = reversal.ReversalNumber;
            }

            await AuditAsync(user, "stock.reverse", reversalGroup, 0, ct);
            return new StockDocumentResult(reversalGroup, number, journalId, journalNumber, 0m);
        }, cancellationToken);

    // ---------------------------------------------------------------- reports

    public async Task<StockReport> GetStockReportAsync(
        Guid companyId,
        Guid? warehouseId,
        DateOnly? asOf,
        string? search,
        bool includeZero,
        CancellationToken cancellationToken = default)
    {
        var products = await _products.ListAsync(companyId, cancellationToken);
        var balances = await _stock.GetBalancesAsync(companyId, warehouseId, asOf, cancellationToken);
        var sums = balances.GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => (Qty: g.Sum(r => r.QuantityMilli), Value: g.Sum(r => r.ValueMinor)));
        var rows = new List<StockReportRow>();
        foreach (var product in products.Where(p => p.TracksStock).OrderBy(p => p.Code.Length).ThenBy(p => p.Code, StringComparer.Ordinal))
        {
            if (!string.IsNullOrWhiteSpace(search)
                && !PersianText.ContainsNormalized(product.Name, search)
                && !PersianText.ContainsNormalized(product.Code, search)
                && !PersianText.ContainsNormalized(product.Category, search))
            {
                continue;
            }

            var sum = sums.GetValueOrDefault(product.Id);
            if (!includeZero && sum.Qty == 0 && sum.Value == 0)
            {
                continue;
            }

            var unitCost = sum.Qty != 0 ? AmountStorage.FromMinor(sum.Value) / QuantityStorage.FromMilli(sum.Qty) : 0m;
            rows.Add(new StockReportRow(
                product.Id, product.Code, product.Name, product.Unit, product.Category,
                QuantityStorage.FromMilli(sum.Qty), AmountStorage.FromMinor(sum.Value), decimal.Round(unitCost, 2),
                product.MinStock, product.MinStockMilli > 0 && sum.Qty <= product.MinStockMilli));
        }

        return new StockReport(rows, rows.Sum(r => r.Value));
    }

    public async Task<Kardex> GetKardexAsync(
        Guid companyId,
        Guid productId,
        Guid? warehouseId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var product = await _products.GetAsync(productId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.ProductNotFound, "Product not found.");
        var warehouses = await _warehouses.ListAsync(companyId, cancellationToken);
        var names = warehouses.ToDictionary(w => w.Id, w => w.Name);
        var movements = await _stock.ListMovementsAsync(companyId, productId, warehouseId, null, to, cancellationToken);

        long openQty = 0;
        long openValue = 0;
        long qty = 0;
        long value = 0;
        var rows = new List<KardexRow>();
        foreach (var movement in movements)
        {
            qty += movement.QuantityMilli;
            value += movement.ValueMinor;
            if (from.HasValue && movement.Date < from.Value)
            {
                openQty = qty;
                openValue = value;
                continue;
            }

            rows.Add(new KardexRow(
                movement.Date,
                movement.DocumentNumber,
                movement.Kind,
                movement.Description ?? string.Empty,
                names.GetValueOrDefault(movement.WarehouseId, string.Empty),
                movement.QuantityMilli > 0 ? QuantityStorage.FromMilli(movement.QuantityMilli) : 0m,
                movement.QuantityMilli > 0 ? AmountStorage.FromMinor(movement.ValueMinor) : 0m,
                movement.QuantityMilli < 0 ? QuantityStorage.FromMilli(-movement.QuantityMilli) : 0m,
                movement.QuantityMilli < 0 ? AmountStorage.FromMinor(-movement.ValueMinor) : 0m,
                QuantityStorage.FromMilli(qty),
                AmountStorage.FromMinor(value)));
        }

        return new Kardex(product, QuantityStorage.FromMilli(openQty), AmountStorage.FromMinor(openValue), rows, QuantityStorage.FromMilli(qty), AmountStorage.FromMinor(value));
    }

    /// <summary>Compares the value of the stock card with the balance of account 1301 in the ledger.</summary>
    public async Task<StockReconciliation> GetReconciliationAsync(Guid companyId, Guid fiscalYearId, CancellationToken cancellationToken = default)
    {
        var balances = await _stock.GetBalancesAsync(companyId, null, null, cancellationToken);
        var stockValue = balances.Sum(r => r.ValueMinor);
        var accounts = await _standardAccounts.ResolveAsync(companyId, new[] { StandardAccounts.Inventory }, cancellationToken);
        var totals = await _journalRepository.GetLedgerTotalsAsync(companyId, fiscalYearId, null, null, accounts[StandardAccounts.Inventory].Id, cancellationToken);
        var ledger = totals.Sum(t => t.DebitMinor - t.CreditMinor);
        return new StockReconciliation(AmountStorage.FromMinor(stockValue), AmountStorage.FromMinor(ledger), AmountStorage.FromMinor(stockValue - ledger));
    }

    // ---------------------------------------------------------------- primitives shared with the invoice service

    internal async Task<long> IssueCoreAsync(
        Product product,
        Warehouse warehouse,
        long quantityMilli,
        DateOnly date,
        StockMovementKind kind,
        Guid groupId,
        string user,
        MovementSource source,
        bool allowNegative,
        CancellationToken cancellationToken)
    {
        if (quantityMilli <= 0)
        {
            throw new DomainException(ErrorCodes.StockQuantityInvalid, "The quantity must be positive.");
        }

        if (!product.TracksStock)
        {
            throw new DomainException(ErrorCodes.StockServiceItem, "A service has no stock.", ("product", product.Name));
        }

        var inWarehouse = await _stock.GetBalanceAsync(product.CompanyId, product.Id, warehouse.Id, null, cancellationToken);
        if (!allowNegative && inWarehouse.QuantityMilli < quantityMilli)
        {
            throw new DomainException(
                ErrorCodes.StockInsufficient,
                "Not enough stock.",
                ("product", product.Name),
                ("warehouse", warehouse.Name),
                ("available", PersianText.ToPersianDigits(QuantityStorage.FromMilli(Math.Max(0, inWarehouse.QuantityMilli)).ToString("0.###", CultureInfo.InvariantCulture))),
                ("needed", PersianText.ToPersianDigits(QuantityStorage.FromMilli(quantityMilli).ToString("0.###", CultureInfo.InvariantCulture))));
        }

        var total = await _stock.GetBalanceAsync(product.CompanyId, product.Id, null, null, cancellationToken);
        var value = CostOfQuantity(product, total, quantityMilli);
        await AppendAsync(product, warehouse, date, kind, -quantityMilli, -value, groupId, user, source, null, cancellationToken);
        return value;
    }

    internal async Task ReceiveCoreAsync(
        Product product,
        Warehouse warehouse,
        long quantityMilli,
        long valueMinor,
        DateOnly date,
        StockMovementKind kind,
        Guid groupId,
        string user,
        MovementSource source,
        CancellationToken cancellationToken)
    {
        if (quantityMilli <= 0)
        {
            throw new DomainException(ErrorCodes.StockQuantityInvalid, "The quantity must be positive.");
        }

        if (!product.TracksStock)
        {
            throw new DomainException(ErrorCodes.StockServiceItem, "A service has no stock.", ("product", product.Name));
        }

        await AppendAsync(product, warehouse, date, kind, quantityMilli, RoundToRial(valueMinor), groupId, user, source, null, cancellationToken);
    }

    /// <summary>Writes the opposite of every movement of a document (same quantities and values), new group id returned.</summary>
    internal async Task<Guid> ReverseGroupCoreAsync(Guid groupId, DateOnly date, string user, bool allowNegative, MovementSource source, CancellationToken cancellationToken)
    {
        var movements = await _stock.GetGroupAsync(groupId, cancellationToken);
        if (movements.Count == 0)
        {
            throw new DomainException(ErrorCodes.StockDocumentNotFound, "Stock document not found.");
        }

        if (await _stock.IsGroupReversedAsync(groupId, cancellationToken))
        {
            throw new DomainException(ErrorCodes.StockAlreadyReversed, "The stock document is already reversed.");
        }

        var products = await _products.GetManyAsync(movements.Select(m => m.ProductId), cancellationToken);
        var warehouses = await _warehouses.GetManyAsync(movements.Select(m => m.WarehouseId), cancellationToken);
        var reversalGroup = Ids.New();

        // Add stock back first, remove stock afterwards, so a document that moved goods around never looks short half-way.
        foreach (var movement in movements.OrderBy(m => m.QuantityMilli))
        {
            var product = products[movement.ProductId];
            var warehouse = warehouses[movement.WarehouseId];
            var quantity = -movement.QuantityMilli;
            if (quantity < 0 && !allowNegative)
            {
                var onHand = await _stock.GetBalanceAsync(movement.CompanyId, product.Id, warehouse.Id, null, cancellationToken);
                if (onHand.QuantityMilli < -quantity)
                {
                    throw new DomainException(
                        ErrorCodes.StockInsufficient,
                        "Not enough stock to undo the document.",
                        ("product", product.Name),
                        ("warehouse", warehouse.Name),
                        ("available", PersianText.ToPersianDigits(QuantityStorage.FromMilli(Math.Max(0, onHand.QuantityMilli)).ToString("0.###", CultureInfo.InvariantCulture))),
                        ("needed", PersianText.ToPersianDigits(QuantityStorage.FromMilli(-quantity).ToString("0.###", CultureInfo.InvariantCulture))));
                }
            }

            await AppendAsync(product, warehouse, date, StockMovementKind.Reversal, quantity, -movement.ValueMinor, reversalGroup, user, source, groupId, cancellationToken);
        }

        return reversalGroup;
    }

    internal async Task LinkJournalAsync(Guid groupId, Guid journalEntryId, CancellationToken cancellationToken)
    {
        foreach (var movement in await _stock.GetGroupAsync(groupId, cancellationToken))
        {
            movement.LinkJournal(journalEntryId);
        }
    }

    internal async Task<long> NextDocumentNumberAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken)
    {
        var year = await _fiscalYears.FindByDateAsync(companyId, date, cancellationToken)
            ?? throw new DomainException(ErrorCodes.FiscalNoYearForDate, "No fiscal year covers the date.", ("date", date));
        return await _numbers.NextAsync(companyId, year.Id, DocumentSequenceKey, cancellationToken);
    }

    /// <summary>Average-cost value of a quantity leaving stock: the proportional share of the total value; everything when the last unit leaves.</summary>
    internal static long CostOfQuantity(Product product, StockBalance total, long quantityMilli)
    {
        if (total.QuantityMilli <= 0)
        {
            return RoundToRial((decimal)product.PurchasePriceMinor * quantityMilli / QuantityStorage.Scale);
        }

        if (quantityMilli == total.QuantityMilli)
        {
            return total.ValueMinor;
        }

        if (quantityMilli > total.QuantityMilli)
        {
            var beyond = RoundToRial((decimal)product.PurchasePriceMinor * (quantityMilli - total.QuantityMilli) / QuantityStorage.Scale);
            return total.ValueMinor + beyond;
        }

        return RoundToRial((decimal)total.ValueMinor * quantityMilli / total.QuantityMilli);
    }

    /// <summary>The value of goods coming back into stock: the current average cost (the purchase price when nothing is in stock).</summary>
    internal async Task<long> ValueAtAverageCostAsync(Product product, long quantityMilli, CancellationToken cancellationToken)
    {
        var total = await _stock.GetBalanceAsync(product.CompanyId, product.Id, null, null, cancellationToken);
        if (total.QuantityMilli > 0)
        {
            return RoundToRial((decimal)total.ValueMinor * quantityMilli / total.QuantityMilli);
        }

        return RoundToRial((decimal)product.PurchasePriceMinor * quantityMilli / QuantityStorage.Scale);
    }

    internal static long RoundToRial(decimal minor) =>
        (long)(decimal.Round(minor / AmountStorage.Scale, 0, MidpointRounding.AwayFromZero) * AmountStorage.Scale);

    internal static long ToMilli(decimal quantity)
    {
        if (quantity <= 0m || !QuantityStorage.IsExact(quantity) || quantity > QuantityStorage.MaxAbsQuantity)
        {
            throw new DomainException(ErrorCodes.StockQuantityInvalid, "Invalid quantity.");
        }

        return QuantityStorage.ToMilli(quantity);
    }

    internal static long LineValue(decimal unitCost, decimal quantity)
    {
        if (unitCost < 0m)
        {
            throw new DomainException(ErrorCodes.StockCostInvalid, "The unit cost cannot be negative.");
        }

        return RoundToRial(AmountStorage.ToMinor(decimal.Round(unitCost * quantity, 0, MidpointRounding.AwayFromZero)));
    }

    // ---------------------------------------------------------------- private helpers

    private async Task AppendAsync(
        Product product,
        Warehouse warehouse,
        DateOnly date,
        StockMovementKind kind,
        long quantityMilli,
        long valueMinor,
        Guid groupId,
        string user,
        MovementSource source,
        Guid? reversesGroupId,
        CancellationToken cancellationToken)
    {
        var movement = StockMovement.Create(
            product.CompanyId,
            product.Id,
            warehouse.Id,
            date,
            kind,
            quantityMilli,
            valueMinor,
            groupId,
            user,
            _clock.UtcNow,
            source.DocumentNumber,
            source.Type,
            source.Id,
            source.JournalEntryId,
            reversesGroupId,
            source.Description);
        await _stock.AddAsync(movement, cancellationToken);

        // Later lines of the same document (and the next costing) must see this movement.
        await _unitOfWork.FlushAsync(cancellationToken);
    }

    private async Task<(Guid Id, long Number)?> PostJournalAsync(
        Guid companyId,
        DateOnly date,
        long documentNumber,
        string description,
        long totalMinor,
        string user,
        Guid group,
        (string? Code, Guid? Id) debit,
        (string? Code, Guid? Id) credit,
        Guid? counterDetailId,
        bool requireCounter,
        CancellationToken ct)
    {
        if (totalMinor <= 0)
        {
            return null;
        }

        if (requireCounter && debit.Id is null && credit.Id is null)
        {
            return null; // no counter account chosen: the document only changes the stock card
        }

        var codes = new[] { debit.Code, credit.Code }.Where(code => code is not null).Select(code => code!).ToList();
        var accounts = await _standardAccounts.ResolveAsync(companyId, codes, ct);
        var amount = AmountStorage.FromMinor(totalMinor);
        var debitId = debit.Id ?? accounts[debit.Code!].Id;
        var creditId = credit.Id ?? accounts[credit.Code!].Id;
        var lines = new List<JournalLineDraft>
        {
            new(debitId, amount, 0m, debit.Id is not null ? counterDetailId : null),
            new(creditId, 0m, amount, credit.Id is not null ? counterDetailId : null)
        };
        var posted = await _journals.CreatePostedInTransactionAsync(
            new CreateJournalCommand(companyId, date, JournalEntryType.Automatic, description, "انبار " + PersianText.ToPersianDigits(documentNumber.ToString(CultureInfo.InvariantCulture)), lines, user),
            ct);
        await LinkJournalAsync(group, posted.Id, ct);
        return posted;
    }

    private async Task AuditAsync(string user, string action, Guid group, long totalMinor, CancellationToken ct) =>
        await _audit.AppendAsync(AuditFactory.Create(_clock, user, action, "StockDocument", group, null, "value=" + totalMinor.ToString(CultureInfo.InvariantCulture)), ct);

    private static IReadOnlyList<StockLineInput> RequireLines(IReadOnlyList<StockLineInput> lines)
    {
        if (lines.Count == 0)
        {
            throw new DomainException(ErrorCodes.StockNoLines, "No lines.");
        }

        return lines;
    }

    private async Task<LoadedSet> LoadAsync(Guid companyId, IEnumerable<(Guid ProductId, Guid WarehouseId)> pairs, CancellationToken ct)
    {
        var list = pairs.ToList();
        if (list.Count == 0)
        {
            throw new DomainException(ErrorCodes.StockNoLines, "No lines.");
        }

        var products = await _products.GetManyAsync(list.Select(p => p.ProductId), ct);
        var warehouses = await _warehouses.GetManyAsync(list.Select(p => p.WarehouseId), ct);
        foreach (var (productId, warehouseId) in list)
        {
            if (!products.TryGetValue(productId, out var product) || product.CompanyId != companyId)
            {
                throw new DomainException(ErrorCodes.ProductNotFound, "Product not found.");
            }

            if (!product.IsActive)
            {
                throw new DomainException(ErrorCodes.ProductInactive, "The product is inactive.", ("product", product.Name));
            }

            if (!warehouses.TryGetValue(warehouseId, out var warehouse) || warehouse.CompanyId != companyId)
            {
                throw new DomainException(ErrorCodes.WarehouseNotFound, "Warehouse not found.");
            }

            if (!warehouse.IsActive)
            {
                throw new DomainException(ErrorCodes.WarehouseInactive, "The warehouse is inactive.", ("warehouse", warehouse.Name));
            }
        }

        return new LoadedSet(products, warehouses);
    }

    private sealed class LoadedSet
    {
        private readonly IReadOnlyDictionary<Guid, Product> _products;
        private readonly IReadOnlyDictionary<Guid, Warehouse> _warehouses;

        public LoadedSet(IReadOnlyDictionary<Guid, Product> products, IReadOnlyDictionary<Guid, Warehouse> warehouses)
        {
            _products = products;
            _warehouses = warehouses;
        }

        public Product Product(Guid id) => _products[id];

        public Warehouse Warehouse(Guid id) => _warehouses[id];
    }
}
