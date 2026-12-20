using AccountingERP.Application.Accounting;
using AccountingERP.Application.Banking;
using AccountingERP.Application.Cheques;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Inventory;
using AccountingERP.Application.Invoicing;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Parties;
using AccountingERP.Application.Settings;
using AccountingERP.Domain.Invoicing;
using AccountingERP.Domain.Journals;
using AccountingERP.Domain.Parties;
using AccountingERP.Shared.Calendar;

namespace AccountingERP.UnitTests.TestSupport;

/// <summary>
/// A company set up exactly like a real one (the standard chart of accounts, an open fiscal year 1405, the walk-in customer
/// and the main warehouse) with all the trade services wired to in-memory storage.
/// </summary>
internal sealed class CommerceFixture
{
    public const string User = LedgerFixture.User;

    private CommerceFixture(LedgerFixture ledger, CurrentContext context)
    {
        Ledger = ledger;
        CompanyId = context.CompanyId;
        FiscalYearId = context.FiscalYearId;

        var data = ledger.Data;
        var unitOfWork = ledger.UnitOfWork;
        var audit = ledger.AuditLog;
        var clock = ledger.Clock;
        var warehouseRepository = new InMemoryWarehouseRepository(data);
        var productRepository = new InMemoryProductRepository(data);
        var stockRepository = new InMemoryStockRepository(data);
        var settingsRepository = new InMemorySettingsRepository(data);

        Journals = ledger.Journals;
        Parties = ledger.Parties;
        Standards = new StandardAccountResolver(ledger.AccountRepository);
        Settings = new SettingsService(unitOfWork, settingsRepository, audit, clock);
        Warehouses = new WarehouseService(unitOfWork, warehouseRepository, stockRepository, audit, clock);
        Products = new ProductService(unitOfWork, productRepository, stockRepository, audit, clock);
        Stock = new StockService(
            unitOfWork, stockRepository, productRepository, warehouseRepository, ledger.NumberRepository, ledger.FiscalYearRepository,
            ledger.JournalRepository, ledger.Journals, Standards, Settings, audit, clock);
        Setup = new CommerceSetupService(unitOfWork, ledger.AccountRepository, Parties, Warehouses, audit, clock);
        var partyRepository = new InMemoryPartyRepository(data);
        var bankRepository = new InMemoryBankAccountRepository(data);
        Banks = new BankAccountService(unitOfWork, bankRepository, ledger.DetailRepository, ledger.AccountRepository, ledger.JournalRepository, audit, clock);
        CashBoxes = new CashBoxService(unitOfWork, new InMemoryCashBoxRepository(data), ledger.DetailRepository, ledger.AccountRepository, ledger.JournalRepository, audit, clock);
        ChequeRepository = new InMemoryChequeRepository(data);
        Cheques = new ChequeService(
            unitOfWork, ChequeRepository, new InMemoryChequeBookRepository(data), partyRepository, bankRepository, ledger.Journals, Standards, audit, clock);
        Invoices = new InvoiceService(
            unitOfWork, new InMemoryInvoiceRepository(data), partyRepository, productRepository, warehouseRepository, bankRepository,
            new InMemoryCashBoxRepository(data), ledger.FiscalYearRepository, ledger.NumberRepository, ledger.JournalRepository,
            ledger.Journals, Stock, Cheques, Standards, Settings, audit, clock);
    }

    public LedgerFixture Ledger { get; }

    public Guid CompanyId { get; }

    public Guid FiscalYearId { get; }

    public Guid MainWarehouseId { get; private set; }

    public Guid MiscPartyId { get; private set; }

    public JournalService Journals { get; }

    public PartyService Parties { get; }

    public StandardAccountResolver Standards { get; }

    public SettingsService Settings { get; }

    public WarehouseService Warehouses { get; }

    public ProductService Products { get; }

    public StockService Stock { get; }

    public CommerceSetupService Setup { get; }

    public BankAccountService Banks { get; }

    public CashBoxService CashBoxes { get; }

    public InMemoryChequeRepository ChequeRepository { get; }

    public ChequeService Cheques { get; }

    public InvoiceService Invoices { get; }

    public static async Task<CommerceFixture> CreateAsync()
    {
        var ledger = new LedgerFixture();
        var context = await ledger.Companies.CreateAsync("شرکت آزمایشی", 1405, User);
        var fixture = new CommerceFixture(ledger, context);
        await fixture.Setup.EnsureAsync(fixture.CompanyId, User);
        fixture.MainWarehouseId = (await fixture.Warehouses.ListAsync(fixture.CompanyId)).Single(w => w.IsDefault).Id;
        fixture.MiscPartyId = (await fixture.Parties.ListAsync(fixture.CompanyId, fixture.FiscalYearId)).Single(p => p.IsMisc).Id;
        return fixture;
    }

    public DateOnly Day(int month, int day) => new JalaliDate(1405, month, day).ToDateOnly();

    public Task<Guid> NewGoodAsync(string name, decimal buy = 0m, decimal sell = 0m, decimal? vat = null, decimal minStock = 0m, string unit = "عدد") =>
        Products.CreateAsync(CompanyId, new ProductInput(null, name, unit, false, buy, sell, vat, minStock), User);

    public Task<Guid> NewServiceAsync(string name, decimal sell = 0m, decimal? vat = null) =>
        Products.CreateAsync(CompanyId, new ProductInput(null, name, "خدمت", true, 0m, sell, vat), User);

    public Task<Guid> NewPartyAsync(string name, PartyKind kind = PartyKind.Customer) =>
        Parties.CreateAsync(CompanyId, new PartyInput(null, name, kind), User);

    public Task<Guid> NewBankAsync(string bankName = "ملی", string accountNumber = "123456") =>
        Banks.CreateAsync(CompanyId, new BankAccountInput(bankName, AccountNumber: accountNumber), User);

    public Task<Guid> NewCashBoxAsync(string title = "صندوق فروشگاه") =>
        CashBoxes.CreateAsync(CompanyId, new CashBoxInput(title), User);

    /// <summary>Posts "customer buys on credit" so the party starts with a debt of the given amount.</summary>
    public async Task OweAsync(Guid partyId, decimal amount, DateOnly? date = null)
    {
        var party = await Parties.GetAsync(partyId);
        var accounts = await Standards.ResolveAsync(CompanyId, new[] { StandardAccounts.Receivable, StandardAccounts.SalesGoods });
        await Journals.CreatePostedAsync(new CreateJournalCommand(
            CompanyId, date ?? Day(1, 2), JournalEntryType.General, "فروش نسیه", null,
            new[]
            {
                new JournalLineDraft(accounts[StandardAccounts.Receivable].Id, amount, 0m, party.DetailAccountId),
                new JournalLineDraft(accounts[StandardAccounts.SalesGoods].Id, 0m, amount)
            },
            User));
    }

    public static InvoiceLineInput Line(Guid productId, decimal quantity, decimal unitPrice, decimal discount = 0m, Guid? warehouseId = null, decimal? vat = null) =>
        new(productId, quantity, unitPrice, discount, warehouseId, null, vat);

    public Task<InvoiceResult> InvoiceAsync(
        InvoiceKind kind,
        Guid partyId,
        IReadOnlyList<InvoiceLineInput> lines,
        IReadOnlyList<InvoicePaymentInput>? payments = null,
        decimal headerDiscount = 0m,
        DateOnly? date = null,
        bool overrideCredit = false) =>
        Invoices.CreateAsync(new CreateInvoiceCommand(
            CompanyId, kind, date ?? Day(2, 1), partyId, lines, headerDiscount, payments ?? Array.Empty<InvoicePaymentInput>(), null, null, User, overrideCredit));

    public Task<InvoiceResult> SaleAsync(Guid partyId, IReadOnlyList<InvoiceLineInput> lines, IReadOnlyList<InvoicePaymentInput>? payments = null, decimal headerDiscount = 0m, DateOnly? date = null) =>
        InvoiceAsync(InvoiceKind.Sale, partyId, lines, payments, headerDiscount, date);

    public Task<InvoiceResult> PurchaseAsync(Guid partyId, IReadOnlyList<InvoiceLineInput> lines, IReadOnlyList<InvoicePaymentInput>? payments = null, decimal headerDiscount = 0m, DateOnly? date = null) =>
        InvoiceAsync(InvoiceKind.Purchase, partyId, lines, payments, headerDiscount, date);

    /// <summary>Total debit equals total credit over every posted document, and every journal line is whole rials.</summary>
    public void AssertBooksBalanced()
    {
        var debit = Ledger.Data.Journals.Values.Where(j => j.State.AffectsBooks()).Sum(j => j.Lines.Sum(l => l.DebitMinor));
        var credit = Ledger.Data.Journals.Values.Where(j => j.State.AffectsBooks()).Sum(j => j.Lines.Sum(l => l.CreditMinor));
        if (debit != credit)
        {
            Xunit.Assert.Fail($"The books are not balanced: debit {debit} credit {credit}");
        }
    }

    public async Task<Guid> NewWarehouseAsync(string name) => await Warehouses.CreateAsync(CompanyId, new WarehouseInput(null, name), User);

    public Task<StockDocumentResult> ReceiveAsync(Guid productId, decimal quantity, decimal unitCost, Guid? warehouseId = null, DateOnly? date = null) =>
        Stock.InOutAsync(
            new StockInOutCommand(CompanyId, date ?? Day(1, 5), true, new[] { new StockLineInput(productId, warehouseId ?? MainWarehouseId, quantity, unitCost) }, null, null, null, User));

    /// <summary>Net balance (debit minus credit) of the account with the given standard code.</summary>
    public async Task<decimal> NetAsync(string accountCode, Guid? detailAccountId = null)
    {
        var account = (await Standards.ResolveAsync(CompanyId, new[] { accountCode })).Values.Single();
        var totals = await Ledger.JournalRepository.GetLedgerTotalsAsync(CompanyId, FiscalYearId, null, null, account.Id);
        var rows = detailAccountId.HasValue ? totals.Where(t => t.DetailAccountId == detailAccountId) : totals;
        return rows.Sum(t => t.DebitMinor - t.CreditMinor) / 100m;
    }

    public decimal Quantity(Guid productId, Guid? warehouseId = null) =>
        Ledger.Data.Movements.Where(m => m.ProductId == productId && (!warehouseId.HasValue || m.WarehouseId == warehouseId)).Sum(m => m.QuantityMilli) / 1000m;

    public decimal StockValue(Guid productId) =>
        Ledger.Data.Movements.Where(m => m.ProductId == productId).Sum(m => m.ValueMinor) / 100m;
}
