using System.Runtime.CompilerServices;
using AccountingERP.Application.Abstractions;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Companies;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Domain.Banking;
using AccountingERP.Domain.Cheques;
using AccountingERP.Domain.Inventory;
using AccountingERP.Domain.Invoicing;
using AccountingERP.Domain.Journals;
using AccountingERP.Domain.Parties;
using AccountingERP.Domain.Settings;

namespace AccountingERP.UnitTests.TestSupport;

internal sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset now) => UtcNow = now;

    public DateTimeOffset UtcNow { get; set; }
}

/// <summary>Runs the work directly. Real transactional rollback is covered by the SQLite integration tests.</summary>
/// <summary>
/// Runs the work and, when it throws, restores the collections of the in-memory data to what they were before
/// (rows added by the failed operation disappear, like a rolled-back database transaction).
/// Changes made to objects that already existed are not undone; tests rely on the "nothing was added" behaviour.
/// </summary>
internal sealed class InMemoryUnitOfWork : IUnitOfWork
{
    private readonly InMemoryData? _data;

    public InMemoryUnitOfWork(InMemoryData? data = null) => _data = data;

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        var restore = _data?.Snapshot();
        try
        {
            return await work(cancellationToken);
        }
        catch
        {
            restore?.Invoke();
            throw;
        }
    }

    public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

internal sealed class InMemoryData
{
    public List<Company> Companies { get; } = new();

    public Dictionary<Guid, Account> Accounts { get; } = new();

    public Dictionary<Guid, DetailAccount> Details { get; } = new();

    public Dictionary<Guid, FiscalYear> FiscalYears { get; } = new();

    public Dictionary<Guid, JournalEntry> Journals { get; } = new();

    public Dictionary<string, long> Sequences { get; } = new();

    public Dictionary<Guid, Party> Parties { get; } = new();

    public Dictionary<Guid, Warehouse> Warehouses { get; } = new();

    public Dictionary<Guid, Product> Products { get; } = new();

    public List<StockMovement> Movements { get; } = new();

    public Dictionary<Guid, BankAccount> Banks { get; } = new();

    public Dictionary<Guid, CashBox> CashBoxes { get; } = new();

    public Dictionary<Guid, Cheque> Cheques { get; } = new();

    public List<ChequeEvent> ChequeEvents { get; } = new();

    public Dictionary<Guid, ChequeBook> ChequeBooks { get; } = new();

    public Dictionary<Guid, Invoice> Invoices { get; } = new();

    public Dictionary<(Guid Company, string Key), CompanySetting> Settings { get; } = new();

    public List<AuditRecord> Audit { get; } = new();

    /// <summary>Copies every collection now and returns an action that puts the copies back.</summary>
    public Action Snapshot()
    {
        var companies = Companies.ToList();
        var accounts = new Dictionary<Guid, Account>(Accounts);
        var details = new Dictionary<Guid, DetailAccount>(Details);
        var fiscalYears = new Dictionary<Guid, FiscalYear>(FiscalYears);
        var journals = new Dictionary<Guid, JournalEntry>(Journals);
        var sequences = new Dictionary<string, long>(Sequences);
        var parties = new Dictionary<Guid, Party>(Parties);
        var warehouses = new Dictionary<Guid, Warehouse>(Warehouses);
        var products = new Dictionary<Guid, Product>(Products);
        var movements = Movements.ToList();
        var banks = new Dictionary<Guid, BankAccount>(Banks);
        var cashBoxes = new Dictionary<Guid, CashBox>(CashBoxes);
        var cheques = new Dictionary<Guid, Cheque>(Cheques);
        var chequeEvents = ChequeEvents.ToList();
        var chequeBooks = new Dictionary<Guid, ChequeBook>(ChequeBooks);
        var invoices = new Dictionary<Guid, Invoice>(Invoices);
        var settings = new Dictionary<(Guid Company, string Key), CompanySetting>(Settings);
        var audit = Audit.ToList();
        return () =>
        {
            Companies.Clear(); Companies.AddRange(companies);
            Restore(Accounts, accounts);
            Restore(Details, details);
            Restore(FiscalYears, fiscalYears);
            Restore(Journals, journals);
            Restore(Sequences, sequences);
            Restore(Parties, parties);
            Restore(Warehouses, warehouses);
            Restore(Products, products);
            Movements.Clear(); Movements.AddRange(movements);
            Restore(Banks, banks);
            Restore(CashBoxes, cashBoxes);
            Restore(Cheques, cheques);
            ChequeEvents.Clear(); ChequeEvents.AddRange(chequeEvents);
            Restore(ChequeBooks, chequeBooks);
            Restore(Invoices, invoices);
            Restore(Settings, settings);
            Audit.Clear(); Audit.AddRange(audit);
        };
    }

    private static void Restore<TKey, TValue>(Dictionary<TKey, TValue> target, Dictionary<TKey, TValue> copy)
        where TKey : notnull
    {
        target.Clear();
        foreach (var pair in copy)
        {
            target[pair.Key] = pair.Value;
        }
    }
}

internal sealed class InMemoryCompanyRepository : ICompanyRepository
{
    private readonly InMemoryData _data;

    public InMemoryCompanyRepository(InMemoryData data) => _data = data;

    public Task<Company?> GetFirstAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Companies.OrderBy(company => company.CreatedAt).FirstOrDefault());

    public Task<bool> AnyAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Companies.Count > 0);

    public Task AddAsync(Company company, CancellationToken cancellationToken = default)
    {
        _data.Companies.Add(company);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryAccountRepository : IAccountRepository
{
    private readonly InMemoryData _data;

    public InMemoryAccountRepository(InMemoryData data) => _data = data;

    public Task<Account?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<Account?>(_data.Accounts.TryGetValue(id, out var account) ? account : null);

    public Task<IReadOnlyDictionary<Guid, Account>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, Account> result = ids
            .Distinct()
            .Where(id => _data.Accounts.ContainsKey(id))
            .ToDictionary(id => id, id => _data.Accounts[id]);
        return Task.FromResult(result);
    }

    public Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Accounts.Values.Any(account => account.CompanyId == companyId && account.Code == code));

    public Task<IReadOnlyList<Account>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Account> list = _data.Accounts.Values
            .Where(account => account.CompanyId == companyId)
            .OrderBy(account => account.Code, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyDictionary<string, Account>> GetByCodesAsync(Guid companyId, IEnumerable<string> codes, CancellationToken cancellationToken = default)
    {
        var wanted = codes.ToHashSet(StringComparer.Ordinal);
        IReadOnlyDictionary<string, Account> result = _data.Accounts.Values
            .Where(account => account.CompanyId == companyId && wanted.Contains(account.Code))
            .ToDictionary(account => account.Code, account => account, StringComparer.Ordinal);
        return Task.FromResult(result);
    }

    public Task AddAsync(Account account, CancellationToken cancellationToken = default)
    {
        _data.Accounts[account.Id] = account;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryDetailAccountRepository : IDetailAccountRepository
{
    private readonly InMemoryData _data;

    public InMemoryDetailAccountRepository(InMemoryData data) => _data = data;

    public Task<IReadOnlyDictionary<Guid, DetailAccount>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, DetailAccount> result = ids
            .Distinct()
            .Where(id => _data.Details.ContainsKey(id))
            .ToDictionary(id => id, id => _data.Details[id]);
        return Task.FromResult(result);
    }

    public Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Details.Values.Any(detail => detail.CompanyId == companyId && detail.Code == code));

    public Task<IReadOnlyList<DetailAccount>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DetailAccount> list = _data.Details.Values
            .Where(detail => detail.CompanyId == companyId)
            .OrderBy(detail => detail.Code, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(list);
    }

    public Task AddAsync(DetailAccount detail, CancellationToken cancellationToken = default)
    {
        _data.Details[detail.Id] = detail;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryFiscalYearRepository : IFiscalYearRepository
{
    private readonly InMemoryData _data;

    public InMemoryFiscalYearRepository(InMemoryData data) => _data = data;

    public Task<FiscalYear?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<FiscalYear?>(_data.FiscalYears.TryGetValue(id, out var year) ? year : null);

    public Task<FiscalYear?> FindByDateAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.FiscalYears.Values.FirstOrDefault(year => year.CompanyId == companyId && year.Contains(date)));

    public Task<IReadOnlyList<FiscalYear>> ListByCompanyAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<FiscalYear> list = _data.FiscalYears.Values
            .Where(year => year.CompanyId == companyId)
            .OrderBy(year => year.StartDate)
            .ToList();
        return Task.FromResult(list);
    }

    public Task<bool> OverlapsAsync(Guid companyId, DateOnly start, DateOnly end, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.FiscalYears.Values.Any(
            year => year.CompanyId == companyId && year.StartDate <= end && year.EndDate >= start));

    public Task AddAsync(FiscalYear fiscalYear, CancellationToken cancellationToken = default)
    {
        _data.FiscalYears[fiscalYear.Id] = fiscalYear;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryJournalRepository : IJournalRepository
{
    private readonly InMemoryData _data;

    public InMemoryJournalRepository(InMemoryData data) => _data = data;

    public Task<JournalEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<JournalEntry?>(_data.Journals.TryGetValue(id, out var entry) ? entry : null);

    public Task AddAsync(JournalEntry entry, CancellationToken cancellationToken = default)
    {
        _data.Journals[entry.Id] = entry;
        return Task.CompletedTask;
    }

    public Task<JournalPage> ListSummariesAsync(
        Guid companyId,
        Guid fiscalYearId,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var entries = _data.Journals.Values
            .Where(entry => entry.CompanyId == companyId && entry.FiscalYearId == fiscalYearId)
            .ToList();
        IReadOnlyList<JournalSummary> items = entries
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
                entry.TotalDebitMinor,
                entry.TotalCreditMinor,
                entry.Lines.Count,
                entry.ReversalOfId,
                entry.ReversedById))
            .ToList();
        return Task.FromResult(new JournalPage(items, entries.Count));
    }

    public async IAsyncEnumerable<DetailLedgerLine> StreamDetailLines(
        Guid companyId,
        Guid fiscalYearId,
        Guid detailAccountId,
        DateOnly? to,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var rows = _data.Journals.Values
            .Where(entry => entry.CompanyId == companyId && entry.FiscalYearId == fiscalYearId && entry.State.AffectsBooks())
            .Where(entry => !to.HasValue || entry.Date <= to.Value)
            .SelectMany(entry => entry.Lines
                .Where(line => line.DetailAccountId == detailAccountId)
                .Select(line => new DetailLedgerLine(
                    entry.Id,
                    entry.Number,
                    entry.Date,
                    entry.Description,
                    line.LineNumber,
                    line.Description,
                    line.AccountId,
                    line.DebitMinor,
                    line.CreditMinor)))
            .OrderBy(row => row.Date)
            .ThenBy(row => row.EntryNumber)
            .ThenBy(row => row.LineNumber)
            .ToList();

        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask;
    }

    public async IAsyncEnumerable<LedgerLine> StreamLedgerLines(
        Guid companyId,
        Guid fiscalYearId,
        Guid accountId,
        Guid? detailAccountId,
        DateOnly? to,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var rows = _data.Journals.Values
            .Where(entry => entry.CompanyId == companyId && entry.FiscalYearId == fiscalYearId && entry.State.AffectsBooks())
            .Where(entry => !to.HasValue || entry.Date <= to.Value)
            .SelectMany(entry => entry.Lines
                .Where(line => line.AccountId == accountId && (!detailAccountId.HasValue || line.DetailAccountId == detailAccountId))
                .Select(line => new LedgerLine(
                    entry.Id,
                    entry.Number,
                    entry.Date,
                    entry.Description,
                    line.LineNumber,
                    line.Description,
                    line.DetailAccountId,
                    line.DebitMinor,
                    line.CreditMinor)))
            .OrderBy(row => row.Date)
            .ThenBy(row => row.EntryNumber)
            .ThenBy(row => row.LineNumber)
            .ToList();

        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask;
    }

    public Task<IReadOnlyList<LedgerTotal>> GetLedgerTotalsAsync(
        Guid companyId,
        Guid fiscalYearId,
        DateOnly? from,
        DateOnly? to,
        Guid? accountId,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<LedgerTotal> totals = _data.Journals.Values
            .Where(entry => entry.CompanyId == companyId && entry.FiscalYearId == fiscalYearId && entry.State.AffectsBooks())
            .Where(entry => !from.HasValue || entry.Date >= from.Value)
            .Where(entry => !to.HasValue || entry.Date <= to.Value)
            .SelectMany(entry => entry.Lines)
            .Where(line => !accountId.HasValue || line.AccountId == accountId.Value)
            .GroupBy(line => new { line.AccountId, line.DetailAccountId })
            .Select(group => new LedgerTotal(
                group.Key.AccountId,
                group.Key.DetailAccountId,
                group.Sum(line => line.DebitMinor),
                group.Sum(line => line.CreditMinor)))
            .ToList();
        return Task.FromResult(totals);
    }
}

internal sealed class InMemoryNumberSequenceRepository : INumberSequenceRepository
{
    private readonly InMemoryData _data;

    public InMemoryNumberSequenceRepository(InMemoryData data) => _data = data;

    public Task<long> NextAsync(Guid companyId, Guid fiscalYearId, string key, CancellationToken cancellationToken = default)
    {
        var sequenceKey = companyId + "|" + fiscalYearId + "|" + key;
        _data.Sequences.TryGetValue(sequenceKey, out var last);
        _data.Sequences[sequenceKey] = last + 1;
        return Task.FromResult(last + 1);
    }
}

internal sealed class InMemoryPartyRepository : IPartyRepository
{
    private readonly InMemoryData _data;

    public InMemoryPartyRepository(InMemoryData data) => _data = data;

    public Task<Party?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<Party?>(_data.Parties.TryGetValue(id, out var party) ? party : null);

    public Task<IReadOnlyDictionary<Guid, Party>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, Party> result = ids
            .Distinct()
            .Where(id => _data.Parties.ContainsKey(id))
            .ToDictionary(id => id, id => _data.Parties[id]);
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Party>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Party> list = _data.Parties.Values.Where(party => party.CompanyId == companyId).ToList();
        return Task.FromResult(list);
    }

    public Task<Party?> FindMiscAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Parties.Values.FirstOrDefault(party => party.CompanyId == companyId && party.IsMisc));

    public Task AddAsync(Party party, CancellationToken cancellationToken = default)
    {
        _data.Parties[party.Id] = party;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryWarehouseRepository : IWarehouseRepository
{
    private readonly InMemoryData _data;

    public InMemoryWarehouseRepository(InMemoryData data) => _data = data;

    public Task<Warehouse?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<Warehouse?>(_data.Warehouses.TryGetValue(id, out var warehouse) ? warehouse : null);

    public Task<IReadOnlyDictionary<Guid, Warehouse>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, Warehouse> result = ids.Distinct().Where(id => _data.Warehouses.ContainsKey(id)).ToDictionary(id => id, id => _data.Warehouses[id]);
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Warehouse>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Warehouse> list = _data.Warehouses.Values.Where(w => w.CompanyId == companyId).ToList();
        return Task.FromResult(list);
    }

    public Task<Warehouse?> FindDefaultAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Warehouses.Values.FirstOrDefault(w => w.CompanyId == companyId && w.IsDefault));

    public Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Warehouses.Values.Any(w => w.CompanyId == companyId && w.Code == code));

    public Task AddAsync(Warehouse warehouse, CancellationToken cancellationToken = default)
    {
        _data.Warehouses[warehouse.Id] = warehouse;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryProductRepository : IProductRepository
{
    private readonly InMemoryData _data;

    public InMemoryProductRepository(InMemoryData data) => _data = data;

    public Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<Product?>(_data.Products.TryGetValue(id, out var product) ? product : null);

    public Task<IReadOnlyDictionary<Guid, Product>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, Product> result = ids.Distinct().Where(id => _data.Products.ContainsKey(id)).ToDictionary(id => id, id => _data.Products[id]);
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Product>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Product> list = _data.Products.Values.Where(p => p.CompanyId == companyId).ToList();
        return Task.FromResult(list);
    }

    public Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Products.Values.Any(p => p.CompanyId == companyId && p.Code == code));

    public Task AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        _data.Products[product.Id] = product;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryStockRepository : IStockRepository
{
    private readonly InMemoryData _data;

    public InMemoryStockRepository(InMemoryData data) => _data = data;

    public Task AddAsync(StockMovement movement, CancellationToken cancellationToken = default)
    {
        _data.Movements.Add(movement);
        return Task.CompletedTask;
    }

    public Task<StockBalance> GetBalanceAsync(Guid companyId, Guid productId, Guid? warehouseId, DateOnly? asOf, CancellationToken cancellationToken = default)
    {
        var rows = _data.Movements.Where(m => m.CompanyId == companyId && m.ProductId == productId
            && (!warehouseId.HasValue || m.WarehouseId == warehouseId.Value)
            && (!asOf.HasValue || m.Date <= asOf.Value)).ToList();
        return Task.FromResult(new StockBalance(rows.Sum(m => m.QuantityMilli), rows.Sum(m => m.ValueMinor)));
    }

    public Task<IReadOnlyList<StockBalanceRow>> GetBalancesAsync(Guid companyId, Guid? warehouseId, DateOnly? asOf, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<StockBalanceRow> rows = _data.Movements
            .Where(m => m.CompanyId == companyId && (!warehouseId.HasValue || m.WarehouseId == warehouseId.Value) && (!asOf.HasValue || m.Date <= asOf.Value))
            .GroupBy(m => (m.ProductId, m.WarehouseId))
            .Select(g => new StockBalanceRow(g.Key.ProductId, g.Key.WarehouseId, g.Sum(m => m.QuantityMilli), g.Sum(m => m.ValueMinor)))
            .Where(r => r.QuantityMilli != 0 || r.ValueMinor != 0)
            .ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<StockMovement>> ListMovementsAsync(Guid companyId, Guid? productId, Guid? warehouseId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<StockMovement> rows = _data.Movements
            .Where(m => m.CompanyId == companyId
                && (!productId.HasValue || m.ProductId == productId.Value)
                && (!warehouseId.HasValue || m.WarehouseId == warehouseId.Value)
                && (!from.HasValue || m.Date >= from.Value)
                && (!to.HasValue || m.Date <= to.Value))
            .OrderBy(m => m.Date)
            .ThenBy(m => _data.Movements.IndexOf(m))
            .ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<StockMovement>> GetGroupAsync(Guid groupId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<StockMovement> rows = _data.Movements.Where(m => m.GroupId == groupId).ToList();
        return Task.FromResult(rows);
    }

    public Task<bool> IsGroupReversedAsync(Guid groupId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Movements.Any(m => m.ReversesGroupId == groupId));
}

internal sealed class InMemorySettingsRepository : ISettingsRepository
{
    private readonly InMemoryData _data;

    public InMemorySettingsRepository(InMemoryData data) => _data = data;

    public Task<IReadOnlyDictionary<string, CompanySetting>> GetAllAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<string, CompanySetting> all = _data.Settings
            .Where(pair => pair.Key.Company == companyId)
            .ToDictionary(pair => pair.Key.Key, pair => pair.Value, StringComparer.Ordinal);
        return Task.FromResult(all);
    }

    public Task AddAsync(CompanySetting setting, CancellationToken cancellationToken = default)
    {
        _data.Settings[(setting.CompanyId, setting.Key)] = setting;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryBankAccountRepository : IBankAccountRepository
{
    private readonly InMemoryData _data;

    public InMemoryBankAccountRepository(InMemoryData data) => _data = data;

    public Task<BankAccount?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<BankAccount?>(_data.Banks.TryGetValue(id, out var bank) ? bank : null);

    public Task<IReadOnlyDictionary<Guid, BankAccount>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, BankAccount> result = ids.Distinct().Where(id => _data.Banks.ContainsKey(id)).ToDictionary(id => id, id => _data.Banks[id]);
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<BankAccount>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<BankAccount> list = _data.Banks.Values.Where(b => b.CompanyId == companyId).ToList();
        return Task.FromResult(list);
    }

    public Task AddAsync(BankAccount account, CancellationToken cancellationToken = default)
    {
        _data.Banks[account.Id] = account;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryCashBoxRepository : ICashBoxRepository
{
    private readonly InMemoryData _data;

    public InMemoryCashBoxRepository(InMemoryData data) => _data = data;

    public Task<CashBox?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<CashBox?>(_data.CashBoxes.TryGetValue(id, out var box) ? box : null);

    public Task<IReadOnlyDictionary<Guid, CashBox>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, CashBox> result = ids.Distinct().Where(id => _data.CashBoxes.ContainsKey(id)).ToDictionary(id => id, id => _data.CashBoxes[id]);
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<CashBox>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CashBox> list = _data.CashBoxes.Values.Where(b => b.CompanyId == companyId).ToList();
        return Task.FromResult(list);
    }

    public Task AddAsync(CashBox box, CancellationToken cancellationToken = default)
    {
        _data.CashBoxes[box.Id] = box;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryChequeRepository : IChequeRepository
{
    private readonly InMemoryData _data;

    public InMemoryChequeRepository(InMemoryData data) => _data = data;

    public Task<Cheque?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<Cheque?>(_data.Cheques.TryGetValue(id, out var cheque) ? cheque : null);

    public Task<IReadOnlyList<Cheque>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Cheque> list = _data.Cheques.Values.Where(c => c.CompanyId == companyId).ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyList<Cheque>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Cheque> list = _data.Cheques.Values.Where(c => c.InvoiceId == invoiceId).ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyList<Cheque>> ListByBookAsync(Guid chequeBookId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Cheque> list = _data.Cheques.Values.Where(c => c.ChequeBookId == chequeBookId && c.Status != ChequeStatus.Cancelled).ToList();
        return Task.FromResult(list);
    }

    public Task<bool> ExistsAsync(Guid companyId, ChequeDirection direction, string bankName, string number, CancellationToken cancellationToken = default) =>
        Task.FromResult(_data.Cheques.Values.Any(c => c.CompanyId == companyId && c.Direction == direction && c.BankName == bankName && c.Number == number && c.Status != ChequeStatus.Cancelled));

    public Task AddAsync(Cheque cheque, CancellationToken cancellationToken = default)
    {
        _data.Cheques[cheque.Id] = cheque;
        return Task.CompletedTask;
    }

    public Task AddEventAsync(ChequeEvent chequeEvent, CancellationToken cancellationToken = default)
    {
        _data.ChequeEvents.Add(chequeEvent);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ChequeEvent>> GetEventsAsync(Guid chequeId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ChequeEvent> list = _data.ChequeEvents.Where(e => e.ChequeId == chequeId).ToList();
        return Task.FromResult(list);
    }
}

internal sealed class InMemoryChequeBookRepository : IChequeBookRepository
{
    private readonly InMemoryData _data;

    public InMemoryChequeBookRepository(InMemoryData data) => _data = data;

    public Task<ChequeBook?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<ChequeBook?>(_data.ChequeBooks.TryGetValue(id, out var book) ? book : null);

    public Task<IReadOnlyList<ChequeBook>> ListAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ChequeBook> list = _data.ChequeBooks.Values.Where(b => b.CompanyId == companyId).ToList();
        return Task.FromResult(list);
    }

    public Task AddAsync(ChequeBook book, CancellationToken cancellationToken = default)
    {
        _data.ChequeBooks[book.Id] = book;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryInvoiceRepository : IInvoiceRepository
{
    private readonly InMemoryData _data;

    public InMemoryInvoiceRepository(InMemoryData data) => _data = data;

    public Task<Invoice?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<Invoice?>(_data.Invoices.TryGetValue(id, out var invoice) ? invoice : null);

    public Task<IReadOnlyList<Invoice>> ListAsync(InvoiceQuery query, bool includeLines, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Invoice> list = _data.Invoices.Values
            .Where(i => i.CompanyId == query.CompanyId
                && (!query.FiscalYearId.HasValue || i.FiscalYearId == query.FiscalYearId.Value)
                && (!query.Kind.HasValue || i.Kind == query.Kind.Value)
                && (!query.From.HasValue || i.Date >= query.From.Value)
                && (!query.To.HasValue || i.Date <= query.To.Value)
                && (!query.PartyId.HasValue || i.PartyId == query.PartyId.Value)
                && (!query.Status.HasValue || i.Status == query.Status.Value))
            .OrderByDescending(i => i.Date)
            .ThenByDescending(i => i.Number)
            .ToList();
        return Task.FromResult(list);
    }

    public Task AddAsync(Invoice invoice, CancellationToken cancellationToken = default)
    {
        _data.Invoices[invoice.Id] = invoice;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryAuditLog : IAuditLog
{
    private readonly InMemoryData _data;

    public InMemoryAuditLog(InMemoryData data) => _data = data;

    public Task AppendAsync(AuditRecord record, CancellationToken cancellationToken = default)
    {
        _data.Audit.Add(record);
        return Task.CompletedTask;
    }
}
