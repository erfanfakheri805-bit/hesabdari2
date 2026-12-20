using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Reports;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Journals;
using AccountingERP.Shared.Calendar;
using AccountingERP.UnitTests.TestSupport;

namespace AccountingERP.UnitTests.Application;

/// <summary>The dashboard is built from the same posted-ledger totals as every report.</summary>
public class DashboardServiceTests
{
    private sealed class FakeBackups : IBackupService
    {
        public IReadOnlyList<BackupInfo> Items { get; set; } = Array.Empty<BackupInfo>();

        public string BackupDirectory => "backups";

        public Task<BackupInfo> CreateAsync(string label, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> VerifyAsync(string backupPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IReadOnlyList<BackupInfo> List() => Items;

        public Task PrepareRestoreAsync(string backupPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed record TestAccounts(Guid Cash, Guid Receivable, Guid Capital, Guid Sales, Guid Rent, Guid Payable, Guid Customer, Guid Supplier);

    private sealed record Setup(LedgerFixture Fixture, Guid YearId, TestAccounts Accounts, DashboardService Service, FakeBackups Backups);

    private static DateOnly Day(int month, int day) => new JalaliDate(1405, month, day).ToDateOnly();

    /// <summary>A small chart that follows the codes of the standard chart (1101 cash, 1201 receivables, 3101 payables, 6101 sales, 7202 rent).</summary>
    private static async Task<Setup> CreateAsync()
    {
        var fixture = new LedgerFixture();
        var yearId = await fixture.OpenFiscalYearAsync();
        var company = fixture.CompanyId;
        var user = LedgerFixture.User;
        var chart = fixture.Chart;

        var assets = await chart.CreateGroupAsync(company, "1", "دارایی‌ها", AccountNature.Asset, user);
        var cashGroup = await chart.CreateChildAsync(assets, "11", "موجودی نقد", user);
        var cash = await chart.CreateChildAsync(cashGroup, "1101", "صندوق", user);
        var receivableGroup = await chart.CreateChildAsync(assets, "12", "مطالبات", user);
        var receivable = await chart.CreateChildAsync(receivableGroup, "1201", "حساب‌های دریافتنی", user, requiresDetail: true);

        var liabilities = await chart.CreateGroupAsync(company, "3", "بدهی‌ها", AccountNature.Liability, user);
        var payableGroup = await chart.CreateChildAsync(liabilities, "31", "بدهی‌های تجاری", user);
        var payable = await chart.CreateChildAsync(payableGroup, "3101", "حساب‌های پرداختنی", user, requiresDetail: true);

        var equity = await chart.CreateGroupAsync(company, "5", "حقوق صاحبان سرمایه", AccountNature.Equity, user);
        var capitalGroup = await chart.CreateChildAsync(equity, "51", "سرمایه", user);
        var capital = await chart.CreateChildAsync(capitalGroup, "5101", "سرمایه", user);

        var revenue = await chart.CreateGroupAsync(company, "6", "درآمدها", AccountNature.Revenue, user);
        var salesGroup = await chart.CreateChildAsync(revenue, "61", "فروش", user);
        var sales = await chart.CreateChildAsync(salesGroup, "6101", "فروش کالا", user);

        var expenses = await chart.CreateGroupAsync(company, "7", "هزینه‌ها", AccountNature.Expense, user);
        var operating = await chart.CreateChildAsync(expenses, "72", "هزینه‌های عملیاتی", user);
        var rent = await chart.CreateChildAsync(operating, "7202", "اجاره", user);

        var customer = await chart.CreateDetailAsync(company, "10001", "مشتری نمونه", user);
        var supplier = await chart.CreateDetailAsync(company, "20001", "تأمین‌کننده نمونه", user);

        var backups = new FakeBackups();
        var service = new DashboardService(
            fixture.Reports,
            new InMemoryJournalRepository(fixture.Data),
            new InMemoryDetailAccountRepository(fixture.Data),
            new InMemoryFiscalYearRepository(fixture.Data),
            backups);
        var accounts = new TestAccounts(cash, receivable, capital, sales, rent, payable, customer, supplier);

        // 1) capital paid in cash; 2) a sale on credit; 3) rent on credit
        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(1, 10), "سرمایهٔ اولیه",
            new JournalLineDraft(cash, 500_000m, 0m),
            new JournalLineDraft(capital, 0m, 500_000m)));
        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(2, 5), "فروش نسیه",
            new JournalLineDraft(receivable, 350_000m, 0m, DetailAccountId: customer),
            new JournalLineDraft(sales, 0m, 350_000m)));
        await fixture.Journals.CreatePostedAsync(fixture.Command(Day(2, 20), "اجارهٔ نسیه",
            new JournalLineDraft(rent, 120_000m, 0m),
            new JournalLineDraft(payable, 0m, 120_000m, DetailAccountId: supplier)));

        return new Setup(fixture, yearId, accounts, service, backups);
    }

    [Fact]
    public async Task Totals_AreBuiltFromPostedEntries()
    {
        var setup = await CreateAsync();

        var data = await setup.Service.GetAsync(setup.Fixture.CompanyId, setup.YearId, Day(12, 29));

        Assert.Equal(500_000m, data.Totals.CashAndBank);
        Assert.Equal(350_000m, data.Totals.Receivables);
        Assert.Equal(120_000m, data.Totals.Payables);
        Assert.Equal(350_000m, data.Totals.Revenue);
        Assert.Equal(120_000m, data.Totals.Expenses);
        Assert.Equal(230_000m, data.Totals.Profit);
    }

    [Fact]
    public async Task Months_SplitRevenueAndExpensesByFiscalPeriod()
    {
        var setup = await CreateAsync();

        var data = await setup.Service.GetAsync(setup.Fixture.CompanyId, setup.YearId, Day(12, 29));

        Assert.Equal(12, data.Months.Count);
        Assert.Equal("فروردین", data.Months[0].Title);
        Assert.Equal(0m, data.Months[0].Revenue);
        Assert.Equal("اردیبهشت", data.Months[1].Title);
        Assert.Equal(350_000m, data.Months[1].Revenue);
        Assert.Equal(120_000m, data.Months[1].Expenses);
        Assert.Equal(0m, data.Months[2].Revenue);
    }

    [Fact]
    public async Task MonthsThatHaveNotStartedYet_AreZero_ButTheYearTotalsStayWhole()
    {
        var setup = await CreateAsync();

        var data = await setup.Service.GetAsync(setup.Fixture.CompanyId, setup.YearId, Day(1, 20));

        Assert.Equal(0m, data.Months[1].Revenue);
        Assert.Equal(0m, data.Months[1].Expenses);
        Assert.Equal(350_000m, data.Totals.Revenue);
    }

    [Fact]
    public async Task Counts_AndTheBackupFlag_AreReported()
    {
        var setup = await CreateAsync();

        var without = await setup.Service.GetAsync(setup.Fixture.CompanyId, setup.YearId, Day(12, 29));
        setup.Backups.Items = new[] { new BackupInfo("backups/one.db", "one.db", 1024, DateTimeOffset.UtcNow) };
        var with = await setup.Service.GetAsync(setup.Fixture.CompanyId, setup.YearId, Day(12, 29));

        Assert.Equal(3, without.EntryCount);
        Assert.Equal(3, without.RecentEntries.Count);
        Assert.Equal(2, without.DetailAccountCount);
        Assert.False(without.HasBackup);
        Assert.True(with.HasBackup);
    }

    [Fact]
    public async Task AnUnknownFiscalYear_IsRejected()
    {
        var setup = await CreateAsync();

        await Assert.ThrowsAsync<AccountingERP.Domain.Common.DomainException>(
            () => setup.Service.GetAsync(setup.Fixture.CompanyId, Guid.NewGuid(), Day(12, 29)));
    }
}
