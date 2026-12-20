using System.Data.Common;
using System.Globalization;
using System.Text;
using AccountingERP.Shared.Performance;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AccountingERP.Infrastructure.Persistence;

/// <summary>
/// SQLite memory settings tuned to the computer the application runs on (see <see cref="PerformanceProfile"/>).
/// Applied to every new connection, so a weak computer gets a small page cache and no memory mapping,
/// a strong one gets a large cache.
/// </summary>
public static class SqliteTuning
{
    private static volatile string _pragmas = Build(PerformanceProfile.For(PerformanceTier.Normal));

    internal static string Pragmas => _pragmas;

    public static void Configure(PerformanceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _pragmas = Build(profile);
    }

    public static string Build(PerformanceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 10000; PRAGMA synchronous = FULL; PRAGMA cache_size = -{profile.SqliteCacheKiB}; PRAGMA mmap_size = {profile.SqliteMmapBytes}; PRAGMA temp_store = {(profile.SqliteTempInMemory ? 2 : 0)};");
    }
}

/// <summary>Per-connection SQLite settings: foreign keys, busy timeout, full durability and the tuning above.</summary>
internal sealed class SqlitePragmaInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = SqliteTuning.Pragmas;
        command.ExecuteNonQuery();
        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = SqliteTuning.Pragmas;
        await command.ExecuteNonQueryAsync(cancellationToken);
        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }
}

public static class AccountingDatabase
{
    // One shared instance: a new interceptor per DbContext would make EF Core build a new internal
    // service provider every time (slow, and EF eventually refuses with ManyServiceProvidersCreatedWarning).
    private static readonly SqlitePragmaInterceptor PragmaInterceptor = new();

    public static string BuildConnectionString(string databasePath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true
        };
        return builder.ToString();
    }

    public static void Configure(DbContextOptionsBuilder options, string databasePath)
    {
        options.UseSqlite(BuildConnectionString(databasePath));
        options.AddInterceptors(PragmaInterceptor);
    }

    public static DbContextOptions<AccountingDbContext> CreateOptions(string databasePath)
    {
        var builder = new DbContextOptionsBuilder<AccountingDbContext>();
        Configure(builder, databasePath);
        return builder.Options;
    }
}

/// <summary>
/// Creates or upgrades the database and installs the integrity guards.
/// While the project has no EF migrations the schema is created from the model; tables added later are created by
/// <c>schema-additions.sql</c> (idempotent) so databases of earlier versions keep working with their data.
/// As soon as the first migration exists (scripts/add-migration.ps1) <c>Migrate()</c> is used instead.
/// </summary>
public static class AccountingDatabaseInitializer
{
    public static async Task InitializeAsync(AccountingDbContext db, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (db.Database.GetMigrations().Any())
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        else
        {
            await db.Database.EnsureCreatedAsync(cancellationToken);
        }

        await ExecuteScriptAsync(db, LoadResource("schema-additions.sql"), cancellationToken);
        await ExecuteScriptAsync(db, "PRAGMA journal_mode = WAL;", cancellationToken);
        await ExecuteScriptAsync(db, LoadResource("sqlite-guards.sql"), cancellationToken);
    }

    private static string LoadResource(string name)
    {
        var assembly = typeof(AccountingDatabaseInitializer).Assembly;
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("The embedded resource '" + name + "' was not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static async Task ExecuteScriptAsync(AccountingDbContext db, string sql, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        var wasClosed = connection.State != System.Data.ConnectionState.Open;
        if (wasClosed)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            if (wasClosed)
            {
                await connection.CloseAsync();
            }
        }
    }
}
