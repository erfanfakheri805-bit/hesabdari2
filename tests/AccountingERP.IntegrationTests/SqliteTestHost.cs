using AccountingERP.Application.Accounts;
using AccountingERP.Application.FiscalYears;
using AccountingERP.Domain.Accounts;
using AccountingERP.Infrastructure;
using AccountingERP.Infrastructure.Persistence;
using AccountingERP.Shared.Calendar;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.IntegrationTests;

/// <summary>A throw-away SQLite database file in the temp folder, created through the real initializer.</summary>
internal sealed class SqliteTestHost : IDisposable
{
    private readonly string _directory;
    private readonly List<ServiceProvider> _providers = new();

    private SqliteTestHost()
    {
        _directory = Path.Combine(Path.GetTempPath(), "accountingerp-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        DatabasePath = Path.Combine(_directory, "test.db");
    }

    public string DatabasePath { get; }

    public string BackupDirectory => Path.Combine(_directory, "backups");

    public static async Task<SqliteTestHost> CreateAsync()
    {
        var host = new SqliteTestHost();
        var provider = host.CreateProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        await AccountingDatabaseInitializer.InitializeAsync(db);
        return host;
    }

    /// <summary>A new service provider on the same database file, optionally with replaced services.</summary>
    public ServiceProvider CreateProvider(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddAccountingPersistence(DatabasePath, BackupDirectory);
        configure?.Invoke(services);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }

    /// <summary>Closes every connection (and clears the pools) so that database files can be replaced.</summary>
    public void ReleaseConnections()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }

        _providers.Clear();
        SqliteConnection.ClearAllPools();
    }

    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }

        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // a leftover temp folder is harmless
        }
        catch (UnauthorizedAccessException)
        {
            // a leftover temp folder is harmless
        }
    }
}

internal sealed record SeedData(Guid CompanyId, Guid YearId, Guid Cash, Guid Bank, Guid Receivable, Guid Capital, Guid Customer);

internal static class SeedExtensions
{
    private const string User = "tester";

    /// <summary>Creates an open fiscal year 1405 and a small chart of accounts, each step in its own transaction.</summary>
    public static async Task<SeedData> SeedAsync(this ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var chart = scope.ServiceProvider.GetRequiredService<ChartOfAccountsService>();
        var years = scope.ServiceProvider.GetRequiredService<FiscalYearService>();

        var companyId = Guid.NewGuid();
        var yearId = await years.CreateAsync(companyId, new JalaliDate(1405, 1, 1), User);
        await years.OpenAsync(yearId, User);

        var assets = await chart.CreateGroupAsync(companyId, "1", "دارایی\u200Cها", AccountNature.Asset, User);
        var current = await chart.CreateChildAsync(assets, "11", "دارایی\u200Cهای جاری", User);
        var cash = await chart.CreateChildAsync(current, "1101", "صندوق", User);
        var bank = await chart.CreateChildAsync(current, "1102", "بانک", User);
        var receivable = await chart.CreateChildAsync(current, "1103", "حساب\u200Cهای دریافتنی", User, requiresDetail: true);

        var equity = await chart.CreateGroupAsync(companyId, "3", "حقوق صاحبان سرمایه", AccountNature.Equity, User);
        var equityGeneral = await chart.CreateChildAsync(equity, "31", "سرمایه", User);
        var capital = await chart.CreateChildAsync(equityGeneral, "3101", "سرمایه نقدی", User);

        var customer = await chart.CreateDetailAsync(companyId, "10001", "مشتری نمونه", User);

        return new SeedData(companyId, yearId, cash, bank, receivable, capital, customer);
    }
}
