using AccountingERP.Application.Abstractions;
using System.Runtime.CompilerServices;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Companies;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Domain.Journals;
using AccountingERP.Domain.Numbering;
using Microsoft.EntityFrameworkCore;

namespace AccountingERP.Infrastructure.Persistence;

internal sealed class EfCompanyRepository : ICompanyRepository
{
    private readonly AccountingDbContext _db;

    public EfCompanyRepository(AccountingDbContext db) => _db = db;

    public Task<Company?> GetFirstAsync(CancellationToken cancellationToken = default) =>
        _db.Companies.AsNoTracking().OrderBy(company => company.CreatedAt).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> AnyAsync(CancellationToken cancellationToken = default) =>
        _db.Companies.AnyAsync(cancellationToken);

    public Task AddAsync(Company company, CancellationToken cancellationToken = default)
    {
        _db.Companies.Add(company);
        return Task.CompletedTask;
    }
}

internal sealed class EfAccountRepository : IAccountRepository
{
    private readonly AccountingDbContext _db;

    public EfAccountRepository(AccountingDbContext db) => _db = db;

    public Task<Account?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Account>> GetManyAsync(
        IEnumerable<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        var idList = ids.Distinct().ToList();
        return await _db.Accounts
            .Where(account => idList.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, cancellationToken);
    }

    public Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default) =>
        _db.Accounts.AnyAsync(account => account.CompanyId == companyId && account.Code == code, cancellationToken);

    public async Task<IReadOnlyList<Account>> ListAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        await _db.Accounts
            .AsNoTracking()
            .Where(account => account.CompanyId == companyId)
            .OrderBy(account => account.Code)
            .ToListAsync(cancellationToken);

    public Task AddAsync(Account account, CancellationToken cancellationToken = default)
    {
        _db.Accounts.Add(account);
        return Task.CompletedTask;
    }
}

internal sealed class EfDetailAccountRepository : IDetailAccountRepository
{
    private readonly AccountingDbContext _db;

    public EfDetailAccountRepository(AccountingDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<Guid, DetailAccount>> GetManyAsync(
        IEnumerable<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        var idList = ids.Distinct().ToList();
        return await _db.DetailAccounts
            .Where(detail => idList.Contains(detail.Id))
            .ToDictionaryAsync(detail => detail.Id, cancellationToken);
    }

    public Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default) =>
        _db.DetailAccounts.AnyAsync(detail => detail.CompanyId == companyId && detail.Code == code, cancellationToken);

    public async Task<IReadOnlyList<DetailAccount>> ListAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        await _db.DetailAccounts
            .AsNoTracking()
            .Where(detail => detail.CompanyId == companyId)
            .OrderBy(detail => detail.Code)
            .ToListAsync(cancellationToken);

    public Task AddAsync(DetailAccount detail, CancellationToken cancellationToken = default)
    {
        _db.DetailAccounts.Add(detail);
        return Task.CompletedTask;
    }
}

internal sealed class EfFiscalYearRepository : IFiscalYearRepository
{
    private readonly AccountingDbContext _db;

    public EfFiscalYearRepository(AccountingDbContext db) => _db = db;

    public Task<FiscalYear?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.FiscalYears
            .Include(year => year.Periods)
            .FirstOrDefaultAsync(year => year.Id == id, cancellationToken);

    public Task<FiscalYear?> FindByDateAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken = default) =>
        _db.FiscalYears
            .Include(year => year.Periods)
            .FirstOrDefaultAsync(
                year => year.CompanyId == companyId && year.StartDate <= date && year.EndDate >= date,
                cancellationToken);

    public async Task<IReadOnlyList<FiscalYear>> ListByCompanyAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        await _db.FiscalYears
            .AsNoTracking()
            .Include(year => year.Periods)
            .Where(year => year.CompanyId == companyId)
            .OrderBy(year => year.StartDate)
            .ToListAsync(cancellationToken);

    public Task<bool> OverlapsAsync(Guid companyId, DateOnly start, DateOnly end, CancellationToken cancellationToken = default) =>
        _db.FiscalYears.AnyAsync(
            year => year.CompanyId == companyId && year.StartDate <= end && year.EndDate >= start,
            cancellationToken);

    public Task AddAsync(FiscalYear fiscalYear, CancellationToken cancellationToken = default)
    {
        _db.FiscalYears.Add(fiscalYear);
        return Task.CompletedTask;
    }
}

internal sealed class EfJournalRepository : IJournalRepository
{
    private readonly AccountingDbContext _db;

    public EfJournalRepository(AccountingDbContext db) => _db = db;

    public Task<JournalEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.JournalEntries
            .Include(entry => entry.Lines)
            .FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);

    public Task AddAsync(JournalEntry entry, CancellationToken cancellationToken = default)
    {
        _db.JournalEntries.Add(entry);
        return Task.CompletedTask;
    }

    public async Task<JournalPage> ListSummariesAsync(
        Guid companyId,
        Guid fiscalYearId,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var query = _db.JournalEntries
            .AsNoTracking()
            .Where(entry => entry.CompanyId == companyId && entry.FiscalYearId == fiscalYearId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(entry => entry.Date)
            .ThenByDescending(entry => entry.CreatedAt)
            .Skip(skip)
            .Take(take)
            .Select(entry => new JournalSummary(
                entry.Id,
                entry.Number,
                entry.Date,
                entry.Type,
                entry.Description,
                entry.Reference,
                entry.State,
                entry.Lines.Sum(line => line.DebitMinor),
                entry.Lines.Sum(line => line.CreditMinor),
                entry.Lines.Count(),
                entry.ReversalOfId,
                entry.ReversedById))
            .ToListAsync(cancellationToken);
        return new JournalPage(items, total);
    }

    public async IAsyncEnumerable<LedgerLine> StreamLedgerLines(
        Guid companyId,
        Guid fiscalYearId,
        Guid accountId,
        Guid? detailAccountId,
        DateOnly? to,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var query = _db.JournalLines
            .AsNoTracking()
            .Join(_db.JournalEntries, line => line.JournalEntryId, entry => entry.Id, (line, entry) => new { Line = line, Entry = entry })
            .Where(x => x.Entry.CompanyId == companyId
                && x.Entry.FiscalYearId == fiscalYearId
                && x.Line.AccountId == accountId
                && (x.Entry.State == DocumentState.Posted
                    || x.Entry.State == DocumentState.Reversed
                    || x.Entry.State == DocumentState.Locked));

        if (detailAccountId.HasValue)
        {
            var detail = detailAccountId.Value;
            query = query.Where(x => x.Line.DetailAccountId == detail);
        }

        if (to.HasValue)
        {
            var toDate = to.Value;
            query = query.Where(x => x.Entry.Date <= toDate);
        }

        var rows = query
            .OrderBy(x => x.Entry.Date)
            .ThenBy(x => x.Entry.Number)
            .ThenBy(x => x.Line.LineNumber)
            .Select(x => new LedgerLine(
                x.Entry.Id,
                x.Entry.Number,
                x.Entry.Date,
                x.Entry.Description,
                x.Line.LineNumber,
                x.Line.Description,
                x.Line.DetailAccountId,
                x.Line.DebitMinor,
                x.Line.CreditMinor))
            .AsAsyncEnumerable();

        await foreach (var row in rows.WithCancellation(cancellationToken))
        {
            yield return row;
        }
    }

    public async Task<IReadOnlyList<LedgerTotal>> GetLedgerTotalsAsync(
        Guid companyId,
        Guid fiscalYearId,
        DateOnly? from,
        DateOnly? to,
        Guid? accountId,
        CancellationToken cancellationToken = default)
    {
        var query = _db.JournalLines
            .AsNoTracking()
            .Join(_db.JournalEntries, line => line.JournalEntryId, entry => entry.Id, (line, entry) => new { Line = line, Entry = entry })
            .Where(x => x.Entry.CompanyId == companyId
                && x.Entry.FiscalYearId == fiscalYearId
                && (x.Entry.State == DocumentState.Posted
                    || x.Entry.State == DocumentState.Reversed
                    || x.Entry.State == DocumentState.Locked));

        if (from.HasValue)
        {
            var fromDate = from.Value;
            query = query.Where(x => x.Entry.Date >= fromDate);
        }

        if (to.HasValue)
        {
            var toDate = to.Value;
            query = query.Where(x => x.Entry.Date <= toDate);
        }

        if (accountId.HasValue)
        {
            var account = accountId.Value;
            query = query.Where(x => x.Line.AccountId == account);
        }

        var rows = await query
            .GroupBy(x => new { x.Line.AccountId, x.Line.DetailAccountId })
            .Select(group => new
            {
                group.Key.AccountId,
                group.Key.DetailAccountId,
                Debit = group.Sum(x => x.Line.DebitMinor),
                Credit = group.Sum(x => x.Line.CreditMinor)
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new LedgerTotal(row.AccountId, row.DetailAccountId, row.Debit, row.Credit))
            .ToList();
    }
}

internal sealed class EfNumberSequenceRepository : INumberSequenceRepository
{
    private readonly AccountingDbContext _db;

    public EfNumberSequenceRepository(AccountingDbContext db) => _db = db;

    public async Task<long> NextAsync(
        Guid companyId,
        Guid fiscalYearId,
        string key,
        CancellationToken cancellationToken = default)
    {
        // A sequence created earlier in the same unit of work is tracked but not saved yet.
        var sequence = _db.NumberSequences.Local.FirstOrDefault(
            s => s.CompanyId == companyId && s.FiscalYearId == fiscalYearId && s.Key == key);

        sequence ??= await _db.NumberSequences.FirstOrDefaultAsync(
            s => s.CompanyId == companyId && s.FiscalYearId == fiscalYearId && s.Key == key,
            cancellationToken);

        if (sequence is null)
        {
            sequence = NumberSequence.Create(companyId, fiscalYearId, key);
            _db.NumberSequences.Add(sequence);
        }

        return sequence.Next();
    }
}

internal sealed class EfAuditLog : IAuditLog
{
    private readonly AccountingDbContext _db;

    public EfAuditLog(AccountingDbContext db) => _db = db;

    public Task AppendAsync(AuditRecord record, CancellationToken cancellationToken = default)
    {
        _db.AuditEntries.Add(new AuditEntry
        {
            Id = record.Id,
            At = record.At,
            User = record.User,
            Action = record.Action,
            EntityType = record.EntityType,
            EntityId = record.EntityId,
            OldValue = record.OldValue,
            NewValue = record.NewValue
        });
        return Task.CompletedTask;
    }
}
