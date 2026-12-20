using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Reports;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;
using AccountingERP.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.IntegrationTests;

public class SqlitePersistenceTests
{
    private const string User = "tester";
    private static readonly DateOnly Date = new(2026, 11, 24);

    private static async Task<Guid> CreateDraftAsync(
        ServiceProvider provider,
        SeedData seed,
        decimal debit = 1_000_000m,
        decimal credit = 1_000_000m)
    {
        await using var scope = provider.CreateAsyncScope();
        var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
        return await journals.CreateDraftAsync(new CreateJournalCommand(
            seed.CompanyId,
            Date,
            JournalEntryType.General,
            "واریز سرمایه",
            null,
            new[] { new JournalLineDraft(seed.Bank, debit, 0m), new JournalLineDraft(seed.Capital, 0m, credit) },
            User));
    }

    private static async Task<long> PostAsync(ServiceProvider provider, Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<JournalService>().PostAsync(id, User);
    }

    [Fact]
    public async Task Initialize_CreatesTheSchemaAndInstallsEveryGuard_AndCanRunTwice()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        await AccountingDatabaseInitializer.InitializeAsync(db);

        var triggers = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'trg_%'")
            .SingleAsync();
        Assert.Equal(11, triggers);
    }

    [Fact]
    public async Task PostedEntry_IsPersisted_AndTheTrialBalanceBalances()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();

        var entryId = await CreateDraftAsync(provider, seed);
        var number = await PostAsync(provider, entryId);
        Assert.Equal(1, number);

        // a fresh scope (new DbContext) reads what was committed
        await using var scope = provider.CreateAsyncScope();
        var reports = scope.ServiceProvider.GetRequiredService<TrialBalanceService>();
        var report = await reports.GetTrialBalanceAsync(seed.CompanyId, seed.YearId);

        Assert.True(report.IsBalanced);
        Assert.Equal(1_000_000m, report.TotalDebit);
        Assert.Equal(1_000_000m, report.TotalCredit);
        Assert.Equal(new[] { "1", "11", "1102", "3", "31", "3101" }, report.Rows.Select(row => row.Code).ToArray());
        var bank = await reports.GetBalanceAsync(seed.CompanyId, seed.YearId, seed.Bank);
        Assert.Equal(1_000_000m, bank.Net);

        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        var entry = await db.JournalEntries.Include(e => e.Lines).AsNoTracking().SingleAsync(e => e.Id == entryId);
        Assert.Equal(DocumentState.Posted, entry.State);
        Assert.Equal(1, entry.Number);
        Assert.Equal("tester", entry.PostedBy);
        Assert.Equal("واریز سرمایه", entry.Description);
        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(1_000_000m, entry.TotalDebit);
    }

    [Fact]
    public async Task TheAuditTrailIsStored_AndCannotBeChanged()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        var entryId = await CreateDraftAsync(provider, seed);
        await PostAsync(provider, entryId);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var actions = await db.AuditEntries
            .Where(entry => entry.EntityId == entryId.ToString())
            .Select(entry => entry.Action)
            .ToListAsync();
        Assert.Contains("journal.create", actions);
        Assert.Contains("journal.post", actions);

        var update = await Assert.ThrowsAsync<SqliteException>(
            () => db.Database.ExecuteSqlRawAsync("UPDATE AuditEntries SET Action = 'tampered'"));
        Assert.Contains("AERP", update.Message);
        await Assert.ThrowsAsync<SqliteException>(
            () => db.Database.ExecuteSqlRawAsync("DELETE FROM AuditEntries"));
    }

    [Fact]
    public async Task Database_RejectsDirectChangesToPostedData()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        await PostAsync(provider, await CreateDraftAsync(provider, seed));

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var lineUpdate = await Assert.ThrowsAsync<SqliteException>(
            () => db.Database.ExecuteSqlRawAsync("UPDATE JournalLines SET DebitMinor = 1 WHERE DebitMinor > 0"));
        Assert.Contains("AERP", lineUpdate.Message);

        await Assert.ThrowsAsync<SqliteException>(
            () => db.Database.ExecuteSqlRawAsync("DELETE FROM JournalLines"));
        await Assert.ThrowsAsync<SqliteException>(
            () => db.Database.ExecuteSqlRawAsync("DELETE FROM JournalEntries"));
        await Assert.ThrowsAsync<SqliteException>(
            () => db.Database.ExecuteSqlRawAsync("UPDATE JournalEntries SET Description = 'edited'"));
        await Assert.ThrowsAsync<SqliteException>(
            () => db.Database.ExecuteSqlRawAsync("UPDATE JournalEntries SET State = 'Draft'"));
    }

    [Fact]
    public async Task Database_RejectsPostingAnUnbalancedDraft_EvenWithRawSql()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        await CreateDraftAsync(provider, seed, debit: 1_000_000m, credit: 900_000m);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var error = await Assert.ThrowsAsync<SqliteException>(
            () => db.Database.ExecuteSqlRawAsync("UPDATE JournalEntries SET State = 'Posted', Number = 99"));
        Assert.Contains("AERP", error.Message);
    }

    [Fact]
    public async Task Database_RejectsALineWithBothDebitAndCredit()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        await CreateDraftAsync(provider, seed);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var error = await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO JournalLines (Id, JournalEntryId, LineNumber, AccountId, DebitMinor, CreditMinor) " +
            "SELECT 'X-LINE', JournalEntryId, 99, AccountId, 500, 500 FROM JournalLines LIMIT 1"));
        Assert.Contains("CHECK", error.Message);
    }

    [Fact]
    public async Task Database_EnforcesForeignKeys()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        await CreateDraftAsync(provider, seed);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var error = await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO JournalLines (Id, JournalEntryId, LineNumber, AccountId, DebitMinor, CreditMinor) " +
            "SELECT 'FK-LINE', JournalEntryId, 98, 'no-such-account', 5, 0 FROM JournalLines LIMIT 1"));
        Assert.Contains("FOREIGN KEY", error.Message);
    }

    [Fact]
    public async Task Post_UnbalancedDraft_IsRejectedByTheService_AndStaysADraft()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        var draftId = await CreateDraftAsync(provider, seed, debit: 1_000_000m, credit: 900_000m);

        await using (var scope = provider.CreateAsyncScope())
        {
            var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
            var error = await Assert.ThrowsAsync<DomainException>(() => journals.PostAsync(draftId, User));
            Assert.Equal(ErrorCodes.JournalUnbalanced, error.Code);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            var entry = await db.JournalEntries.AsNoTracking().SingleAsync(e => e.Id == draftId);
            Assert.Equal(DocumentState.Draft, entry.State);
            Assert.Null(entry.Number);
            Assert.Equal(0, await db.NumberSequences.CountAsync());
        }
    }

    [Fact]
    public async Task Reverse_RollsBackCompletely_WhenALaterStepFails()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var healthy = host.CreateProvider();
        var seed = await healthy.SeedAsync();
        var entryId = await CreateDraftAsync(healthy, seed);
        await PostAsync(healthy, entryId);

        // "journal.post" of the reversal fails AFTER the reversal draft was already flushed to the database
        var failing = host.CreateProvider(services => services.AddScoped<IAuditLog, FailOnPostAuditLog>());
        await using (var scope = failing.CreateAsyncScope())
        {
            var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => journals.ReverseAsync(entryId, Date, "ابطال سند", User));
        }

        await using (var scope = healthy.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            Assert.Equal(1, await db.JournalEntries.CountAsync());
            Assert.Equal(DocumentState.Posted, (await db.JournalEntries.AsNoTracking().SingleAsync()).State);
            Assert.Equal(1, (await db.NumberSequences.AsNoTracking().SingleAsync()).LastNumber);
            Assert.Equal(0, await db.AuditEntries.CountAsync(entry => entry.Action == "journal.reverse"));

            // the same operation succeeds afterwards and gets the next number: nothing was burned
            var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
            var result = await journals.ReverseAsync(entryId, Date, "ابطال سند", User);
            Assert.Equal(2, result.ReversalNumber);
        }
    }

    [Fact]
    public async Task Reverse_LeavesTheBooksAtZero_AndLinksBothEntries()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        var entryId = await CreateDraftAsync(provider, seed);
        await PostAsync(provider, entryId);

        Guid reversalId;
        await using (var scope = provider.CreateAsyncScope())
        {
            var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
            var result = await journals.ReverseAsync(entryId, Date, "ابطال سند", User);
            reversalId = result.ReversalId;
            Assert.Equal(2, result.ReversalNumber);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            var original = await db.JournalEntries.AsNoTracking().SingleAsync(e => e.Id == entryId);
            var reversal = await db.JournalEntries.AsNoTracking().SingleAsync(e => e.Id == reversalId);
            Assert.Equal(DocumentState.Reversed, original.State);
            Assert.Equal(reversalId, original.ReversedById);
            Assert.Equal(DocumentState.Posted, reversal.State);
            Assert.Equal(entryId, reversal.ReversalOfId);

            var reports = scope.ServiceProvider.GetRequiredService<TrialBalanceService>();
            var report = await reports.GetTrialBalanceAsync(seed.CompanyId, seed.YearId);
            Assert.True(report.IsBalanced);
            Assert.Equal(2_000_000m, report.TotalDebit);
            Assert.All(report.Rows, row => Assert.Equal(0m, row.DebitBalance + row.CreditBalance));
        }
    }

    [Fact]
    public async Task ConcurrentPosts_GetDistinctSequentialNumbers()
    {
        using var host = await SqliteTestHost.CreateAsync();
        var provider = host.CreateProvider();
        var seed = await provider.SeedAsync();
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add(await CreateDraftAsync(provider, seed, 1_000m * (i + 1), 1_000m * (i + 1)));
        }

        var numbers = await Task.WhenAll(ids.Select(id => Task.Run(() => PostAsync(provider, id))));

        Assert.Equal(new long[] { 1, 2, 3, 4, 5 }, numbers.OrderBy(number => number).ToArray());
    }
}

/// <summary>Simulates a crash while the reversal is being posted (after its draft was already flushed).</summary>
internal sealed class FailOnPostAuditLog : IAuditLog
{
    public Task AppendAsync(AuditRecord record, CancellationToken cancellationToken = default) =>
        record.Action == "journal.post"
            ? throw new InvalidOperationException("simulated crash while posting")
            : Task.CompletedTask;
}
