using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Accounts;
using AccountingERP.Application.Companies;
using AccountingERP.Application.FiscalYears;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Reports;
using AccountingERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Infrastructure;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SQLite database, the backup service and every application service. Services are scoped:
    /// create one scope per use case (one DbContext, one transaction).
    /// </summary>
    public static IServiceCollection AddAccountingPersistence(
        this IServiceCollection services,
        string databasePath,
        string? backupDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        var backups = backupDirectory
            ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath))!, "backups");

        services.AddDbContext<AccountingDbContext>(options => AccountingDatabase.Configure(options, databasePath));
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(new BackupOptions(databasePath, backups));
        services.AddSingleton<IBackupService, SqliteBackupService>();

        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<ICompanyRepository, EfCompanyRepository>();
        services.AddScoped<IAccountRepository, EfAccountRepository>();
        services.AddScoped<IDetailAccountRepository, EfDetailAccountRepository>();
        services.AddScoped<IFiscalYearRepository, EfFiscalYearRepository>();
        services.AddScoped<IJournalRepository, EfJournalRepository>();
        services.AddScoped<INumberSequenceRepository, EfNumberSequenceRepository>();
        services.AddScoped<IAuditLog, EfAuditLog>();

        services.AddScoped<CompanyService>();
        services.AddScoped<ChartOfAccountsService>();
        services.AddScoped<FiscalYearService>();
        services.AddScoped<JournalService>();
        services.AddScoped<VoucherService>();
        services.AddScoped<TrialBalanceService>();
        services.AddScoped<LedgerService>();
        services.AddScoped<FinancialStatementsService>();
        services.AddScoped<DashboardService>();
        return services;
    }
}
