using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Accounting;
using AccountingERP.Application.Auditing;
using AccountingERP.Application.Cheques;
using AccountingERP.Application.Inventory;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Settings;
using AccountingERP.Domain.Banking;
using AccountingERP.Domain.Cheques;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Inventory;
using AccountingERP.Domain.Invoicing;
using AccountingERP.Domain.Journals;
using AccountingERP.Domain.Parties;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Invoicing;

public sealed record InvoiceLineInput(
    Guid ProductId,
    decimal Quantity,
    decimal UnitPrice,
    decimal Discount = 0m,
    Guid? WarehouseId = null,
    string? Description = null,
    decimal? VatRatePercent = null);

/// <summary>The cheque used to pay an invoice. A customer's cheque needs the bank it is drawn on; our own cheque needs our bank account.</summary>
public sealed record InvoiceChequeInput(
    string Number,
    DateOnly DueDate,
    string? BankName = null,
    string? Branch = null,
    string? OwnerName = null,
    string? AccountNumber = null,
    string? SayadId = null,
    Guid? OwnBankAccountId = null,
    Guid? ChequeBookId = null);

public sealed record InvoicePaymentInput(
    PaymentMethod Method,
    decimal Amount,
    Guid? CashBoxId = null,
    Guid? BankAccountId = null,
    InvoiceChequeInput? Cheque = null,
    string? Reference = null);

public sealed record CreateInvoiceCommand(
    Guid CompanyId,
    InvoiceKind Kind,
    DateOnly Date,
    Guid PartyId,
    IReadOnlyList<InvoiceLineInput> Lines,
    decimal HeaderDiscount,
    IReadOnlyList<InvoicePaymentInput> Payments,
    string? Description,
    string? Reference,
    string User,
    bool OverrideCreditLimit = false);

public sealed record InvoiceResult(Guid InvoiceId, long Number, long JournalNumber, InvoiceCalculation Totals);

public sealed record InvoiceFilter(
    InvoiceKind? Kind = null,
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? PartyId = null,
    InvoiceStatus? Status = null,
    string? Search = null);

public sealed record InvoiceListItem(
    Guid Id,
    InvoiceKind Kind,
    long Number,
    DateOnly Date,
    string PartyName,
    decimal Total,
    decimal Paid,
    decimal Remaining,
    InvoiceStatus Status,
    string? Description,
    long? JournalNumber);

/// <summary>
/// Sale, purchase and return invoices. Saving an invoice is one transaction that writes the invoice, the stock movements,
/// the accounting document and the cheques together; if any part fails, nothing is saved.
/// </summary>
public sealed class InvoiceService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IInvoiceRepository _invoices;
    private readonly IPartyRepository _parties;
    private readonly IProductRepository _products;
    private readonly IWarehouseRepository _warehouses;
    private readonly IBankAccountRepository _banks;
    private readonly ICashBoxRepository _cashBoxes;
    private readonly IFiscalYearRepository _fiscalYears;
    private readonly INumberSequenceRepository _numbers;
    private readonly IJournalRepository _journalRepository;
    private readonly JournalService _journals;
    private readonly StockService _stock;
    private readonly ChequeService _cheques;
    private readonly StandardAccountResolver _standard;
    private readonly SettingsService _settings;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public InvoiceService(
        IUnitOfWork unitOfWork,
        IInvoiceRepository invoices,
        IPartyRepository parties,
        IProductRepository products,
        IWarehouseRepository warehouses,
        IBankAccountRepository banks,
        ICashBoxRepository cashBoxes,
        IFiscalYearRepository fiscalYears,
        INumberSequenceRepository numbers,
        IJournalRepository journalRepository,
        JournalService journals,
        StockService stock,
        ChequeService cheques,
        StandardAccountResolver standard,
        SettingsService settings,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _invoices = invoices;
        _parties = parties;
        _products = products;
        _warehouses = warehouses;
        _banks = banks;
        _cashBoxes = cashBoxes;
        _fiscalYears = fiscalYears;
        _numbers = numbers;
        _journalRepository = journalRepository;
        _journals = journals;
        _stock = stock;
        _cheques = cheques;
        _standard = standard;
        _settings = settings;
        _audit = audit;
        _clock = clock;
    }

    /// <summary>The totals of the lines as the invoice would have them (for the live totals on the screen). Nothing is saved.</summary>
    public async Task<InvoiceCalculation> CalculateAsync(
        Guid companyId,
        IReadOnlyList<InvoiceLineInput> lines,
        decimal headerDiscount,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var settings = await _settings.GetAsync(companyId, cancellationToken);
        var products = await _products.GetManyAsync(lines.Select(l => l.ProductId).Distinct(), cancellationToken);
        return InvoiceCalculator.Calculate(
            lines.Select(line => new CalcLineInput(line.Quantity, line.UnitPrice, line.Discount, VatOf(line, products, settings))).ToList(),
            headerDiscount);
    }

    public Task<InvoiceResult> CreateAsync(CreateInvoiceCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _unitOfWork.ExecuteAsync(ct => CreateCoreAsync(command, ct), cancellationToken);
    }

    /// <summary>
    /// Cancels an invoice: reverses its accounting document and its stock movements and voids its cheques.
    /// Refused when a cheque of the invoice has already been deposited, endorsed or passed.
    /// </summary>
    public Task CancelAsync(Guid invoiceId, DateOnly date, string? reason, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var invoice = await _invoices.GetAsync(invoiceId, ct) ?? throw new DomainException(ErrorCodes.InvoiceNotFound, "Invoice not found.");
            if (invoice.Status == InvoiceStatus.Cancelled)
            {
                throw new DomainException(ErrorCodes.InvoiceAlreadyCancelled, "The invoice is already cancelled.");
            }

            var title = Title(invoice.Kind, invoice.Number);
            await _cheques.CancelForInvoiceAsync(invoice.Id, date, user, ct);

            if (invoice.StockGroupId is { } group)
            {
                var allowNegative = (await _settings.GetAsync(invoice.CompanyId, ct)).AllowNegativeStock;
                await _stock.ReverseGroupCoreAsync(group, date, user, allowNegative, new MovementSource(StockService.InvoiceSourceType, invoice.Id, invoice.Number, "ابطال " + title), ct);
            }

            var reversal = await _journals.ReverseInTransactionAsync(invoice.JournalEntryId!.Value, date, "ابطال " + title, user, ct);
            invoice.Cancel(date, reason, reversal.ReversalId);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, "invoice.cancel", nameof(Invoice), invoice.Id, null, "number=" + invoice.Number.ToString(CultureInfo.InvariantCulture)),
                ct);
            return true;
        }, cancellationToken);

    public async Task<Invoice> GetAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        await _invoices.GetAsync(invoiceId, cancellationToken) ?? throw new DomainException(ErrorCodes.InvoiceNotFound, "Invoice not found.");

    public async Task<IReadOnlyList<InvoiceListItem>> ListAsync(Guid companyId, Guid fiscalYearId, InvoiceFilter? filter = null, CancellationToken cancellationToken = default)
    {
        filter ??= new InvoiceFilter();
        var query = new InvoiceQuery(companyId, fiscalYearId, filter.Kind, filter.From, filter.To, filter.PartyId, filter.Status);
        var rows = await _invoices.ListAsync(query, includeLines: false, cancellationToken);
        var search = filter.Search;
        return rows
            .Where(i => string.IsNullOrWhiteSpace(search)
                || PersianText.ContainsNormalized(i.PartyName, search)
                || i.Number.ToString(CultureInfo.InvariantCulture) == PersianText.ToLatinDigits(search).Trim()
                || PersianText.ContainsNormalized(i.Description, search)
                || PersianText.ContainsNormalized(i.Reference, search))
            .OrderByDescending(i => i.Date)
            .ThenByDescending(i => i.Number)
            .Select(i => new InvoiceListItem(i.Id, i.Kind, i.Number, i.Date, i.PartyName, i.Total, i.Paid, i.Remaining, i.Status, i.Description, i.JournalNumber))
            .ToList();
    }

    public static string Title(InvoiceKind kind, long number) =>
        Name(kind) + " شمارهٔ " + PersianText.ToPersianDigits(number.ToString(CultureInfo.InvariantCulture));

    public static string Name(InvoiceKind kind) => kind switch
    {
        InvoiceKind.Sale => "فاکتور فروش",
        InvoiceKind.Purchase => "فاکتور خرید",
        InvoiceKind.SaleReturn => "برگشت از فروش",
        _ => "برگشت از خرید"
    };

    // ------------------------------------------------------------------------------------------------ creation

    private async Task<InvoiceResult> CreateCoreAsync(CreateInvoiceCommand command, CancellationToken ct)
    {
        var companyId = command.CompanyId;
        var kind = command.Kind;
        if (command.Lines.Count == 0)
        {
            throw new DomainException(ErrorCodes.InvoiceNoLines, "An invoice needs at least one line.");
        }

        var party = await _parties.GetAsync(command.PartyId, ct);
        if (party is null || party.CompanyId != companyId)
        {
            throw new DomainException(ErrorCodes.PartyNotFound, "Party not found.");
        }

        if (!party.IsActive)
        {
            throw new DomainException(ErrorCodes.PartyInactive, "The party is inactive.", ("party", party.Name));
        }

        var settings = await _settings.GetAsync(companyId, ct);
        var products = await _products.GetManyAsync(command.Lines.Select(l => l.ProductId).Distinct(), ct);
        foreach (var line in command.Lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product) || product.CompanyId != companyId)
            {
                throw new DomainException(ErrorCodes.ProductNotFound, "Product not found.");
            }

            if (!product.IsActive)
            {
                throw new DomainException(ErrorCodes.ProductInactive, "The product is inactive.", ("product", product.Name));
            }
        }

        var calc = InvoiceCalculator.Calculate(
            command.Lines.Select(line => new CalcLineInput(line.Quantity, line.UnitPrice, line.Discount, VatOf(line, products, settings))).ToList(),
            command.HeaderDiscount);

        var fiscalYear = await _fiscalYears.FindByDateAsync(companyId, command.Date, ct)
            ?? throw new DomainException(ErrorCodes.FiscalNoYearForDate, "No fiscal year covers the date.", ("date", command.Date));
        var warehouses = await LoadWarehousesAsync(companyId, command.Lines, products, ct);
        var invoiceId = Ids.New();
        var payments = await ValidatePaymentsAsync(command, calc, party, invoiceId, ct);

        if (kind == InvoiceKind.Sale && party.CreditLimit > 0m && !command.OverrideCreditLimit)
        {
            var balances = await StatementBuilder.BalancesAsync(_journalRepository, companyId, fiscalYear.Id, ct);
            var current = AmountStorage.FromMinor(balances.GetValueOrDefault(party.DetailAccountId));
            var after = current + calc.Total - payments.Sum(p => p.Input.Amount);
            if (after > party.CreditLimit)
            {
                throw new DomainException(
                    ErrorCodes.PartyCreditExceeded,
                    "The credit limit would be exceeded.",
                    ("party", party.Name),
                    ("balance", PersianText.ToPersianDigits(after.ToString("N0", CultureInfo.InvariantCulture))),
                    ("limit", PersianText.ToPersianDigits(party.CreditLimit.ToString("N0", CultureInfo.InvariantCulture))));
            }
        }

        var number = await _numbers.NextAsync(companyId, fiscalYear.Id, kind.SequenceKey(), ct);
        var title = Title(kind, number);

        // ---- stock
        var costs = new long[command.Lines.Count];
        Guid? stockGroup = null;
        var goodsIndexes = Enumerable.Range(0, command.Lines.Count).Where(i => products[command.Lines[i].ProductId].TracksStock).ToList();
        if (goodsIndexes.Count > 0)
        {
            stockGroup = Ids.New();
            var source = new MovementSource(StockService.InvoiceSourceType, invoiceId, number, title);
            foreach (var index in goodsIndexes)
            {
                var input = command.Lines[index];
                var product = products[input.ProductId];
                var warehouse = warehouses[index]!;
                var quantity = StockService.ToMilli(input.Quantity);
                switch (kind)
                {
                    case InvoiceKind.Sale:
                        costs[index] = await _stock.IssueCoreAsync(product, warehouse, quantity, command.Date, StockMovementKind.SaleIssue, stockGroup.Value, command.User, source, settings.AllowNegativeStock, ct);
                        break;
                    case InvoiceKind.PurchaseReturn:
                        costs[index] = await _stock.IssueCoreAsync(product, warehouse, quantity, command.Date, StockMovementKind.PurchaseReturnIssue, stockGroup.Value, command.User, source, settings.AllowNegativeStock, ct);
                        break;
                    case InvoiceKind.Purchase:
                        costs[index] = AmountStorage.ToMinor(calc.Lines[index].Base);
                        await _stock.ReceiveCoreAsync(product, warehouse, quantity, costs[index], command.Date, StockMovementKind.PurchaseReceipt, stockGroup.Value, command.User, source, ct);
                        break;
                    default:
                        costs[index] = await _stock.ValueAtAverageCostAsync(product, quantity, ct);
                        await _stock.ReceiveCoreAsync(product, warehouse, quantity, costs[index], command.Date, StockMovementKind.SaleReturnReceipt, stockGroup.Value, command.User, source, ct);
                        break;
                }
            }
        }

        // ---- accounting document
        var entries = BuildJournalEntries(kind, calc, command.Lines, products, costs, party, payments, title);
        var accounts = await _standard.ResolveAsync(companyId, entries.Select(e => e.Code).Distinct(), ct);
        var drafts = entries
            .Select(e => new JournalLineDraft(accounts[e.Code].Id, e.Debit, e.Credit, e.Detail, e.Description))
            .ToList();
        var posted = await _journals.CreatePostedInTransactionAsync(
            new CreateJournalCommand(
                companyId,
                command.Date,
                JournalEntryType.Automatic,
                title + " - " + party.Name,
                PersianText.ToPersianDigits(number.ToString(CultureInfo.InvariantCulture)),
                drafts,
                command.User),
            ct);

        // ---- the invoice itself
        var invoice = Invoice.Create(invoiceId, companyId, fiscalYear.Id, kind, number, command.Date, party.Id, party.Name, calc, command.Description, command.Reference, command.User, _clock.UtcNow);
        for (var index = 0; index < command.Lines.Count; index++)
        {
            var input = command.Lines[index];
            var product = products[input.ProductId];
            invoice.AddLine(
                product.Id, product.Name, product.Unit, product.IsService, product.TracksStock ? warehouses[index]!.Id : null,
                input.Quantity, input.UnitPrice, calc.Lines[index], VatOf(input, products, settings), costs[index], input.Description);
        }

        foreach (var payment in payments)
        {
            invoice.AddPayment(payment.Input.Method, payment.Input.Amount, payment.CashBox?.Id, payment.Bank?.Id, payment.Cheque?.Id, payment.Input.Reference);
            if (payment.Cheque is not null)
            {
                await _cheques.RegisterForInvoiceAsync(payment.Cheque, command.Date, posted.Id, command.User, ct);
            }
        }

        invoice.LinkAccounting(posted.Id, posted.Number, stockGroup);
        await _invoices.AddAsync(invoice, ct);
        if (stockGroup.HasValue)
        {
            await _stock.LinkJournalAsync(stockGroup.Value, posted.Id, ct);
        }

        await _audit.AppendAsync(
            AuditFactory.Create(_clock, command.User, "invoice.create", nameof(Invoice), invoice.Id, null,
                string.Create(CultureInfo.InvariantCulture, $"kind={kind};number={number};total={invoice.TotalMinor};paid={invoice.PaidMinor}")),
            ct);
        return new InvoiceResult(invoice.Id, number, posted.Number, calc);
    }

    private static decimal VatOf(InvoiceLineInput line, IReadOnlyDictionary<Guid, Product> products, BusinessSettings settings)
    {
        if (line.VatRatePercent.HasValue)
        {
            return line.VatRatePercent.Value;
        }

        return products.TryGetValue(line.ProductId, out var product) && product.VatRatePercent.HasValue
            ? product.VatRatePercent.Value
            : settings.VatRatePercent;
    }

    private async Task<Warehouse?[]> LoadWarehousesAsync(Guid companyId, IReadOnlyList<InvoiceLineInput> lines, IReadOnlyDictionary<Guid, Product> products, CancellationToken ct)
    {
        var result = new Warehouse?[lines.Count];
        var wanted = lines.Where(l => l.WarehouseId.HasValue).Select(l => l.WarehouseId!.Value).Distinct().ToList();
        var loaded = await _warehouses.GetManyAsync(wanted, ct);
        Warehouse? fallback = null;
        for (var index = 0; index < lines.Count; index++)
        {
            if (!products[lines[index].ProductId].TracksStock)
            {
                continue;
            }

            Warehouse? warehouse;
            if (lines[index].WarehouseId is { } id)
            {
                loaded.TryGetValue(id, out warehouse);
            }
            else
            {
                fallback ??= await _warehouses.FindDefaultAsync(companyId, ct);
                warehouse = fallback;
            }

            if (warehouse is null || warehouse.CompanyId != companyId)
            {
                throw new DomainException(ErrorCodes.WarehouseNotFound, "Warehouse not found.");
            }

            if (!warehouse.IsActive)
            {
                throw new DomainException(ErrorCodes.WarehouseInactive, "The warehouse is inactive.", ("warehouse", warehouse.Name));
            }

            result[index] = warehouse;
        }

        return result;
    }

    private sealed record CheckedPayment(InvoicePaymentInput Input, CashBox? CashBox, BankAccount? Bank, Cheque? Cheque);

    private async Task<List<CheckedPayment>> ValidatePaymentsAsync(CreateInvoiceCommand command, InvoiceCalculation calc, Party party, Guid invoiceId, CancellationToken ct)
    {
        var result = new List<CheckedPayment>();
        decimal sum = 0m;
        foreach (var input in command.Payments)
        {
            if (input.Amount <= 0m || decimal.Round(input.Amount, 0) != input.Amount)
            {
                throw new DomainException(ErrorCodes.InvoicePaymentInvalid, "A payment amount is invalid.");
            }

            sum += input.Amount;
            if (command.Kind.IsReturn() && input.Method == PaymentMethod.Cheque)
            {
                throw new DomainException(ErrorCodes.InvoiceReturnMethodInvalid, "A return can only be refunded in cash or by bank.");
            }

            CashBox? box = null;
            BankAccount? bank = null;
            Cheque? cheque = null;
            switch (input.Method)
            {
                case PaymentMethod.Cash:
                    box = input.CashBoxId is { } boxId ? await _cashBoxes.GetAsync(boxId, ct) : null;
                    if (box is null || box.CompanyId != command.CompanyId)
                    {
                        throw new DomainException(ErrorCodes.InvoicePaymentTargetMissing, "A cash box is required.", ("method", "نقدی"), ("target", "صندوق"));
                    }

                    if (!box.IsActive)
                    {
                        throw new DomainException(ErrorCodes.CashBoxInactive, "The cash box is inactive.", ("cashbox", box.Title));
                    }

                    break;
                case PaymentMethod.Bank:
                    bank = input.BankAccountId is { } bankId ? await _banks.GetAsync(bankId, ct) : null;
                    if (bank is null || bank.CompanyId != command.CompanyId)
                    {
                        throw new DomainException(ErrorCodes.InvoicePaymentTargetMissing, "A bank account is required.", ("method", "بانکی"), ("target", "حساب بانکی"));
                    }

                    if (!bank.IsActive)
                    {
                        throw new DomainException(ErrorCodes.BankInactive, "The bank account is inactive.", ("bank", bank.Title));
                    }

                    break;
                default:
                    cheque = await BuildChequeAsync(command, input, party, invoiceId, ct);
                    break;
            }

            result.Add(new CheckedPayment(input, box, bank, cheque));
        }

        if (sum > calc.Total)
        {
            throw new DomainException(ErrorCodes.InvoicePaymentInvalid, "The payments exceed the invoice total.");
        }

        return result;
    }

    private async Task<Cheque> BuildChequeAsync(CreateInvoiceCommand command, InvoicePaymentInput input, Party party, Guid invoiceId, CancellationToken ct)
    {
        var details = input.Cheque ?? throw new DomainException(ErrorCodes.InvoicePaymentTargetMissing, "Cheque details are required.", ("method", "چک"), ("target", "مشخصات چک"));
        Cheque cheque;
        if (command.Kind == InvoiceKind.Sale)
        {
            cheque = Cheque.CreateReceived(
                command.CompanyId, details.Number, details.BankName ?? string.Empty, party.Id, input.Amount, command.Date, details.DueDate, command.User, _clock.UtcNow,
                details.Branch, details.OwnerName, details.AccountNumber, details.SayadId, false, null, invoiceId);
        }
        else
        {
            var bankId = details.OwnBankAccountId ?? throw new DomainException(ErrorCodes.InvoicePaymentTargetMissing, "A bank account is required.", ("method", "چک"), ("target", "حساب بانکی صادرکنندهٔ چک"));
            var bank = await _banks.GetAsync(bankId, ct);
            if (bank is null || bank.CompanyId != command.CompanyId)
            {
                throw new DomainException(ErrorCodes.BankNotFound, "Bank account not found.");
            }

            if (!bank.IsActive)
            {
                throw new DomainException(ErrorCodes.BankInactive, "The bank account is inactive.", ("bank", bank.Title));
            }

            cheque = Cheque.CreateIssued(
                command.CompanyId, details.Number, bank.BankName, bank.Id, party.Id, input.Amount, command.Date, details.DueDate, command.User, _clock.UtcNow,
                details.SayadId, false, null, details.ChequeBookId, invoiceId);
        }

        await _cheques.PrepareForInvoiceAsync(cheque, ct);
        return cheque;
    }

    private sealed record Entry(string Code, decimal Debit, decimal Credit, Guid? Detail, string? Description);

    /// <summary>The lines of the accounting document, by standard account code (see the specification of each kind in the help center).</summary>
    private static List<Entry> BuildJournalEntries(
        InvoiceKind kind,
        InvoiceCalculation calc,
        IReadOnlyList<InvoiceLineInput> lines,
        IReadOnlyDictionary<Guid, Product> products,
        long[] costs,
        Party party,
        List<CheckedPayment> payments,
        string title)
    {
        var list = new List<Entry>();
        void Dr(string code, decimal amount, Guid? detail = null, string? description = null)
        {
            if (amount > 0m)
            {
                list.Add(new Entry(code, amount, 0m, detail, description));
            }
        }

        void Cr(string code, decimal amount, Guid? detail = null, string? description = null)
        {
            if (amount > 0m)
            {
                list.Add(new Entry(code, 0m, amount, detail, description));
            }
        }

        decimal GoodsGross = 0m, ServiceGross = 0m, GoodsBase = 0m, ServiceBase = 0m, CostTotal = 0m;
        for (var index = 0; index < lines.Count; index++)
        {
            var isGoods = products[lines[index].ProductId].TracksStock;
            var line = calc.Lines[index];
            if (isGoods)
            {
                GoodsGross += line.Gross;
                GoodsBase += line.Base;
                CostTotal += AmountStorage.FromMinor(costs[index]);
            }
            else
            {
                ServiceGross += line.Gross;
                ServiceBase += line.Base;
            }
        }

        var discounts = calc.LineDiscount + calc.HeaderDiscount;
        var partyDetail = party.DetailAccountId;
        switch (kind)
        {
            case InvoiceKind.Sale:
                Dr(StandardAccounts.Receivable, calc.Total, partyDetail, title);
                Dr(StandardAccounts.SalesReturns, discounts, null, "تخفیف فروش");
                Cr(StandardAccounts.SalesGoods, GoodsGross);
                Cr(StandardAccounts.SalesServices, ServiceGross);
                Cr(StandardAccounts.VatSale, calc.Tax);
                Dr(StandardAccounts.Cogs, CostTotal, null, "بهای تمام‌شدهٔ کالای فروخته‌شده");
                Cr(StandardAccounts.Inventory, CostTotal);
                break;
            case InvoiceKind.SaleReturn:
                Cr(StandardAccounts.Receivable, calc.Total, partyDetail, title);
                Dr(StandardAccounts.SalesReturns, calc.Taxable, null, "برگشت از فروش");
                Dr(StandardAccounts.VatSale, calc.Tax);
                Dr(StandardAccounts.Inventory, CostTotal, null, "بازگشت کالا به انبار");
                Cr(StandardAccounts.Cogs, CostTotal);
                break;
            case InvoiceKind.Purchase:
                Cr(StandardAccounts.Payable, calc.Total, partyDetail, title);
                Dr(StandardAccounts.Inventory, GoodsBase);
                Dr(StandardAccounts.OtherExpense, ServiceBase, null, "خرید خدمات");
                Dr(StandardAccounts.VatPurchase, calc.Tax);
                break;
            default:
                Dr(StandardAccounts.Payable, calc.Total, partyDetail, title);
                Cr(StandardAccounts.Inventory, CostTotal);
                Cr(StandardAccounts.OtherExpense, ServiceBase, null, "برگشت خرید خدمات");
                Cr(StandardAccounts.VatPurchase, calc.Tax);
                var difference = GoodsBase - CostTotal;
                Cr(StandardAccounts.OtherIncome, difference, null, "اختلاف قیمت برگشت از خرید با بهای انبار");
                Dr(StandardAccounts.OtherExpense, -difference, null, "اختلاف قیمت برگشت از خرید با بهای انبار");
                break;
        }

        // the settlement lines
        foreach (var payment in payments)
        {
            var amount = payment.Input.Amount;
            var partyAccount = kind.IsSaleSide() ? StandardAccounts.Receivable : StandardAccounts.Payable;
            if (payment.Input.Method == PaymentMethod.Cheque)
            {
                if (kind == InvoiceKind.Sale)
                {
                    Dr(StandardAccounts.NotesReceivable, amount, partyDetail, "چک شمارهٔ " + PersianText.ToPersianDigits(payment.Cheque!.Number));
                    Cr(StandardAccounts.Receivable, amount, partyDetail);
                }
                else
                {
                    Dr(StandardAccounts.Payable, amount, partyDetail);
                    Cr(StandardAccounts.NotesPayable, amount, partyDetail, "چک شمارهٔ " + PersianText.ToPersianDigits(payment.Cheque!.Number));
                }

                continue;
            }

            var fundCode = payment.Input.Method == PaymentMethod.Bank
                ? StandardAccounts.Bank
                : (payment.CashBox!.Kind == CashBoxKind.PettyCash ? StandardAccounts.PettyCash : StandardAccounts.Cash);
            var fundDetail = payment.Input.Method == PaymentMethod.Bank ? payment.Bank!.DetailAccountId : payment.CashBox!.DetailAccountId;
            var note = payment.Input.Reference;
            if (kind.IsMoneyIn())
            {
                Dr(fundCode, amount, fundDetail, note);
                Cr(partyAccount, amount, partyDetail, note);
            }
            else
            {
                Dr(partyAccount, amount, partyDetail, note);
                Cr(fundCode, amount, fundDetail, note);
            }
        }

        return list;
    }
}
