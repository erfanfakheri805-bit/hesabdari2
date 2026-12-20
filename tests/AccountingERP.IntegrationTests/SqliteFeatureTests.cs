using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Accounts;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Reports;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;
using AccountingERP.Infrastructure.Persistence;
using AccountingERP.Shared.Performance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.IntegrationTests;

public class SqliteFeatureTests
{
    private const string User = "tester";
    private static readonly DateOnly Date = new(2026, 11, 24);

    private static async Task<int> CountEntriesAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccountingDbContext>().JournalEntries.CountAsync();
    }

    private static async Task<(CurrentContext Context, Dictionary<string, Guid> Accounts)> SetUpCompanyAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = await scope.ServiceProvider.GetRequiredService<CompanyService>().CreateAsync("شرکت نمونه", 1405, User);
        var accounts = (await scope.ServiceProvider.GetRequiredService<ChartOfAccountsService>().ListAccountsAsync(context.CompanyId))
            .ToDictionary(account => account.Code, account => account.Id);
        return (context, accounts);
    }

    private static Task<(Guid Id, long Number)> PostAsync(
        ServiceProvider provider,
        Guid companyId,
        DateOnly date,
        Guid debitAccount,
        Guid creditAccount,
        decimal amount)
    {
        return RunAsync(provider, journals => journals.CreatePostedAsync(new CreateJournalCommand(
            companyId,
            date,
            JournalEntryType.General,
            "سند آزمایشی",
            null,
            new[] { new JournalLineDraft(debitAccount, amount, 0m), new JournalLineDraft(creditAccount, 0m, amount) },
            User)));
    }

    private static async Task<T> RunAsync<T>(ServiceProvider provider, Func<JournalService, Task<T>> action)
    {
        await using var scope = provider.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<JournalService>());
    }

    [Fact]
    public async Task Initialize_UpgradesADatabaseThatLacksTheCompaniesTable()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            await db.Database.ExecuteSqlRawAsync("DROP TABLE \"Companies\"");
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            await AccountingDatabaseInitializer.InitializeAsync(db);

            var companies = scope.ServiceProvider.GetRequiredService<CompanyService>();
            Assert.Null(await companies.GetCurrentAsync());
            var context = await companies.CreateAsync("شرکت نمونه", 1405, User);
            Assert.Equal("شرکت نمونه", context.CompanyName);
        }
    }

    [Fact]
    public async Task Setup_PersistsTheCompanyFiscalYearAndChart_AndPostingWorks()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var (context, accounts) = await SetUpCompanyAsync(provider);

        Assert.Equal(ChartTemplates.SmallBusiness.Count, accounts.Count);
        var (_, number) = await PostAsync(provider, context.CompanyId, Date, accounts["1101"], accounts["5101"], 2_000_000m);
        Assert.Equal(1, number);

        await using var scope = provider.CreateAsyncScope();
        var again = await scope.ServiceProvider.GetRequiredService<CompanyService>().GetCurrentAsync();
        Assert.Equal(context, again);
        var report = await scope.ServiceProvider.GetRequiredService<TrialBalanceService>().GetTrialBalanceAsync(context.CompanyId, context.FiscalYearId);
        Assert.True(report.IsBalanced);
        Assert.Equal(2_000_000m, report.TotalDebit);

        var second = await Assert.ThrowsAsync<DomainException>(
            () => scope.ServiceProvider.GetRequiredService<CompanyService>().CreateAsync("دوم", 1405, User));
        Assert.Equal(ErrorCodes.CompanyAlreadyExists, second.Code);
    }

    [Fact]
    public async Task CreatePosted_RollsBackCompletely_WhenTheAuditFails()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var healthy = host.CreateProvider();
        var (context, accounts) = await SetUpCompanyAsync(healthy);

        var failing = host.CreateProvider(services => services.AddScoped<IAuditLog, FailOnPostAuditLog>());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => PostAsync(failing, context.CompanyId, Date, accounts["1101"], accounts["5101"], 1000m));

        await using (var scope = healthy.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            Assert.Equal(0, await db.JournalEntries.CountAsync());
            Assert.Equal(0, await db.JournalLines.CountAsync());
            Assert.Equal(0, await db.NumberSequences.CountAsync());
        }

        var (_, number) = await PostAsync(healthy, context.CompanyId, Date, accounts["1101"], accounts["5101"], 1000m);
        Assert.Equal(1, number);
    }

    [Fact]
    public async Task ListSummaries_AreComputedByTheDatabase_AndPaged()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        for (var day = 1; day <= 5; day++)
        {
            await PostAsync(provider, seed.CompanyId, new DateOnly(2026, 11, 22).AddDays(day), seed.Bank, seed.Capital, 100m * day);
        }

        await using var scope = provider.CreateAsyncScope();
        var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
        await journals.CreateDraftAsync(new CreateJournalCommand(
            seed.CompanyId,
            new DateOnly(2026, 11, 30),
            JournalEntryType.General,
            "پیش‌نویس",
            null,
            new[] { new JournalLineDraft(seed.Cash, 70m, 0m), new JournalLineDraft(seed.Capital, 0m, 70m) },
            User));

        var first = await journals.ListAsync(seed.CompanyId, seed.YearId, 0, 4);
        var second = await journals.ListAsync(seed.CompanyId, seed.YearId, 4, 4);

        Assert.Equal(6, first.TotalCount);
        Assert.Equal(4, first.Items.Count);
        Assert.Equal(2, second.Items.Count);
        Assert.Equal(new DateOnly(2026, 11, 30), first.Items[0].Date);
        Assert.Equal(DocumentState.Draft, first.Items[0].State);
        Assert.Null(first.Items[0].Number);
        Assert.Equal(70m, first.Items[0].TotalDebit);
        Assert.All(first.Items.Concat(second.Items), item => Assert.Equal(2, item.LineCount));
        Assert.Equal(100m, second.Items[1].TotalDebit);
        Assert.Equal(1, second.Items[1].Number);
    }

    [Fact]
    public async Task TheLedgerIsStreamedFromTheDatabase_WithARunningBalance()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        await PostAsync(provider, seed.CompanyId, new DateOnly(2026, 11, 22), seed.Bank, seed.Capital, 1000m);
        await PostAsync(provider, seed.CompanyId, new DateOnly(2026, 11, 24), seed.Cash, seed.Bank, 200m);
        await PostAsync(provider, seed.CompanyId, new DateOnly(2026, 12, 24), seed.Bank, seed.Capital, 500m);

        await using var scope = provider.CreateAsyncScope();
        var ledger = scope.ServiceProvider.GetRequiredService<LedgerService>();
        var all = await ledger.GetAsync(seed.CompanyId, seed.YearId, seed.Bank, null, null, null, 0, 100);
        var fromSecond = await ledger.GetAsync(seed.CompanyId, seed.YearId, seed.Bank, null, new DateOnly(2026, 11, 24), null, 0, 100);

        Assert.Equal(new[] { 1000m, 800m, 1300m }, all.Rows.Select(row => row.Balance).ToArray());
        Assert.Equal(new long?[] { 1, 2, 3 }, all.Rows.Select(row => row.Number).ToArray());
        Assert.Equal(1300m, all.ClosingBalance);
        Assert.Equal(1000m, fromSecond.OpeningBalance);
        Assert.Equal(new[] { 800m, 1300m }, fromSecond.Rows.Select(row => row.Balance).ToArray());
    }

    [Fact]
    public async Task Backup_CanBeRestored_AndTheCurrentDataIsKeptSafe()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        await PostAsync(provider, seed.CompanyId, Date, seed.Bank, seed.Capital, 1000m);

        var options = new BackupOptions(host.DatabasePath, host.BackupDirectory);
        var service = new SqliteBackupService(options);
        var backup = await service.CreateAsync("test");
        Assert.True(File.Exists(backup.Path));
        Assert.True(await service.VerifyAsync(backup.Path));
        Assert.Single(service.List());

        await PostAsync(provider, seed.CompanyId, Date, seed.Cash, seed.Capital, 50m);
        Assert.Equal(2, await CountEntriesAsync(provider));

        await service.PrepareRestoreAsync(backup.Path);
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(host.DatabasePath)!, SqliteBackupService.PendingRestoreFileName)));

        host.ReleaseConnections();
        Assert.True(await SqliteBackupService.ApplyPendingRestoreAsync(options));

        var restored = host.CreateProvider();
        Assert.Equal(1, await CountEntriesAsync(restored));
        var backups = service.List();
        Assert.Equal(2, backups.Count);
        Assert.Contains(backups, info => info.FileName.StartsWith("before-restore", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(host.DatabasePath)!, SqliteBackupService.PendingRestoreFileName)));
    }

    [Fact]
    public async Task Backup_RejectsAFileThatIsNotADatabase()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var service = new SqliteBackupService(new BackupOptions(host.DatabasePath, host.BackupDirectory));
        Directory.CreateDirectory(host.BackupDirectory);
        var fake = Path.Combine(host.BackupDirectory, "notes.db");
        await File.WriteAllTextAsync(fake, "this is not a SQLite database");

        Assert.False(await service.VerifyAsync(fake));
        Assert.False(await service.VerifyAsync(Path.Combine(host.BackupDirectory, "missing.db")));
        var error = await Assert.ThrowsAsync<DomainException>(() => service.PrepareRestoreAsync(fake));
        Assert.Equal(ErrorCodes.BackupInvalid, error.Code);
    }

    [Fact]
    public void SqliteTuning_BuildsPragmasFromTheProfile()
    {
        var low = SqliteTuning.Build(PerformanceProfile.For(PerformanceTier.Low));
        var high = SqliteTuning.Build(PerformanceProfile.For(PerformanceTier.High));

        Assert.Contains("cache_size = -2000", low);
        Assert.Contains("mmap_size = 0", low);
        Assert.Contains("temp_store = 0", low);
        Assert.Contains("foreign_keys = ON", low);
        Assert.Contains("cache_size = -65536", high);
        Assert.Contains("temp_store = 2", high);
    }
}
