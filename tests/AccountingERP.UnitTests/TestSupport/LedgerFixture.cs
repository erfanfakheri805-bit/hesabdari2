using AccountingERP.Application.Accounts;
using AccountingERP.Application.Companies;
using AccountingERP.Application.FiscalYears;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Parties;
using AccountingERP.Application.Reports;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Journals;
using AccountingERP.Shared.Calendar;

namespace AccountingERP.UnitTests.TestSupport;

/// <summary>Ids of a small but realistic chart of accounts.</summary>
internal sealed record TestChart(
    Guid CurrentAssetsGeneral,
    Guid Cash,
    Guid Bank,
    Guid Receivable,
    Guid Inventory,
    Guid Payable,
    Guid Capital,
    Guid Sales,
    Guid Cogs,
    Guid Customer,
    Guid Supplier);

/// <summary>All application services wired to in-memory ports, for fast business-rule tests.</summary>
internal sealed class LedgerFixture
{
    public const string User = "tester";

    public LedgerFixture()
    {
        var unitOfWork = new InMemoryUnitOfWork(Data);
        var companies = new InMemoryCompanyRepository(Data);
        var accounts = new InMemoryAccountRepository(Data);
        var details = new InMemoryDetailAccountRepository(Data);
        var fiscalYears = new InMemoryFiscalYearRepository(Data);
        var journals = new InMemoryJournalRepository(Data);
        var numbers = new InMemoryNumberSequenceRepository(Data);
        var audit = new InMemoryAuditLog(Data);
        UnitOfWork = unitOfWork;
        AccountRepository = accounts;
        DetailRepository = details;
        FiscalYearRepository = fiscalYears;
        JournalRepository = journals;
        NumberRepository = numbers;
        AuditLog = audit;

        Chart = new ChartOfAccountsService(unitOfWork, accounts, details, audit, Clock);
        FiscalYears = new FiscalYearService(unitOfWork, fiscalYears, audit, Clock);
        Journals = new JournalService(unitOfWork, journals, accounts, details, fiscalYears, numbers, audit, Clock);
        Reports = new TrialBalanceService(journals, accounts);
        Companies = new CompanyService(unitOfWork, companies, fiscalYears, accounts, audit, Clock);
        Vouchers = new VoucherService(Journals);
        Ledger = new LedgerService(journals);
        Statements = new FinancialStatementsService(Reports);
        Parties = new PartyService(unitOfWork, new InMemoryPartyRepository(Data), details, accounts, journals, audit, Clock);
    }

    public Guid CompanyId { get; } = Guid.NewGuid();

    public InMemoryUnitOfWork UnitOfWork { get; }

    public InMemoryAccountRepository AccountRepository { get; }

    public InMemoryDetailAccountRepository DetailRepository { get; }

    public InMemoryFiscalYearRepository FiscalYearRepository { get; }

    public InMemoryJournalRepository JournalRepository { get; }

    public InMemoryNumberSequenceRepository NumberRepository { get; }

    public InMemoryAuditLog AuditLog { get; }

    public InMemoryData Data { get; } = new();

    public FakeClock Clock { get; } = new(new DateTimeOffset(2026, 11, 24, 8, 0, 0, TimeSpan.Zero));

    public ChartOfAccountsService Chart { get; }

    public FiscalYearService FiscalYears { get; }

    public JournalService Journals { get; }

    public TrialBalanceService Reports { get; }

    public CompanyService Companies { get; }

    public VoucherService Vouchers { get; }

    public LedgerService Ledger { get; }

    public FinancialStatementsService Statements { get; }

    public PartyService Parties { get; }

    public async Task<Guid> OpenFiscalYearAsync(int jalaliYear = 1405)
    {
        var id = await FiscalYears.CreateAsync(CompanyId, new JalaliDate(jalaliYear, 1, 1), User);
        await FiscalYears.OpenAsync(id, User);
        return id;
    }

    public async Task<TestChart> BuildChartAsync()
    {
        var assets = await Chart.CreateGroupAsync(CompanyId, "1", "دارایی\u200Cها", AccountNature.Asset, User);
        var currentAssets = await Chart.CreateChildAsync(assets, "11", "دارایی\u200Cهای جاری", User);
        var cash = await Chart.CreateChildAsync(currentAssets, "1101", "صندوق", User);
        var bank = await Chart.CreateChildAsync(currentAssets, "1102", "بانک", User);
        var receivable = await Chart.CreateChildAsync(currentAssets, "1103", "حساب\u200Cهای دریافتنی", User, requiresDetail: true);
        var inventory = await Chart.CreateChildAsync(currentAssets, "1104", "موجودی کالا", User);

        var liabilities = await Chart.CreateGroupAsync(CompanyId, "2", "بدهی\u200Cها", AccountNature.Liability, User);
        var currentLiabilities = await Chart.CreateChildAsync(liabilities, "21", "بدهی\u200Cهای جاری", User);
        var payable = await Chart.CreateChildAsync(currentLiabilities, "2101", "حساب\u200Cهای پرداختنی", User, requiresDetail: true);

        var equity = await Chart.CreateGroupAsync(CompanyId, "3", "حقوق صاحبان سرمایه", AccountNature.Equity, User);
        var capitalGeneral = await Chart.CreateChildAsync(equity, "31", "سرمایه", User);
        var capital = await Chart.CreateChildAsync(capitalGeneral, "3101", "سرمایه نقدی", User);

        var revenue = await Chart.CreateGroupAsync(CompanyId, "4", "درآمد\u200Cها", AccountNature.Revenue, User);
        var operatingRevenue = await Chart.CreateChildAsync(revenue, "41", "درآمد عملیاتی", User);
        var sales = await Chart.CreateChildAsync(operatingRevenue, "4101", "فروش کالا", User);

        var expenses = await Chart.CreateGroupAsync(CompanyId, "5", "هزینه\u200Cها", AccountNature.Expense, User);
        var costOfSales = await Chart.CreateChildAsync(expenses, "51", "بهای تمام\u200Cشده", User);
        var cogs = await Chart.CreateChildAsync(costOfSales, "5101", "بهای تمام\u200Cشدهٔ کالای فروش\u200Cرفته", User);

        var customer = await Chart.CreateDetailAsync(CompanyId, "10001", "مشتری نمونه", User);
        var supplier = await Chart.CreateDetailAsync(CompanyId, "20001", "تأمین\u200Cکنندهٔ نمونه", User);

        return new TestChart(currentAssets, cash, bank, receivable, inventory, payable, capital, sales, cogs, customer, supplier);
    }

    public CreateJournalCommand Command(DateOnly date, string description, params JournalLineDraft[] lines) =>
        new(CompanyId, date, JournalEntryType.General, description, null, lines, User);

    /// <summary>
    /// Posts the reference scenario of the specification (capital 1,000,000; purchase 200,000; sale 350,000 with cost 200,000;
    /// customer payment 150,000; supplier payment 100,000) on the given date.
    /// </summary>
    public async Task PostSmallBusinessScenarioAsync(TestChart chart, DateOnly date)
    {
        async Task PostAsync(string description, params JournalLineDraft[] lines) =>
            await Journals.CreatePostedAsync(Command(date, description, lines));

        await PostAsync("واریز سرمایه", new JournalLineDraft(chart.Bank, 1_000_000m, 0m), new JournalLineDraft(chart.Capital, 0m, 1_000_000m));
        await PostAsync("خرید نسیه", new JournalLineDraft(chart.Inventory, 200_000m, 0m), new JournalLineDraft(chart.Payable, 0m, 200_000m, DetailAccountId: chart.Supplier));
        await PostAsync("فروش نسیه", new JournalLineDraft(chart.Receivable, 350_000m, 0m, DetailAccountId: chart.Customer), new JournalLineDraft(chart.Sales, 0m, 350_000m));
        await PostAsync("بهای تمام شده", new JournalLineDraft(chart.Cogs, 200_000m, 0m), new JournalLineDraft(chart.Inventory, 0m, 200_000m));
        await PostAsync("دریافت از مشتری", new JournalLineDraft(chart.Cash, 150_000m, 0m), new JournalLineDraft(chart.Receivable, 0m, 150_000m, DetailAccountId: chart.Customer));
        await PostAsync("پرداخت به تأمین کننده", new JournalLineDraft(chart.Payable, 100_000m, 0m, DetailAccountId: chart.Supplier), new JournalLineDraft(chart.Bank, 0m, 100_000m));
    }

    /// <summary>Creates and posts a two-line entry (debit one account, credit another).</summary>
    public async Task<(Guid Id, long Number)> PostSimpleAsync(DateOnly date, Guid debitAccount, Guid creditAccount, decimal amount)
    {
        var id = await Journals.CreateDraftAsync(Command(
            date,
            "سند آزمایشی",
            new JournalLineDraft(debitAccount, amount, 0m),
            new JournalLineDraft(creditAccount, 0m, amount)));
        var number = await Journals.PostAsync(id, User);
        return (id, number);
    }
}
