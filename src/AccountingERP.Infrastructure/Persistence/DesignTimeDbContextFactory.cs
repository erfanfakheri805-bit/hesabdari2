using Microsoft.EntityFrameworkCore.Design;

namespace AccountingERP.Infrastructure.Persistence;

/// <summary>Used only by "dotnet ef" (see scripts/add-migration.ps1).</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AccountingDbContext>
{
    public AccountingDbContext CreateDbContext(string[] args)
    {
        var path = Path.Combine(Path.GetTempPath(), "accountingerp-design-time.db");
        return new AccountingDbContext(AccountingDatabase.CreateOptions(path));
    }
}
