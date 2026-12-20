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

namespace AccountingERP.Application.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

/// <summary>
/// Runs a use case atomically: everything the work changes is committed together,
/// or rolled back completely when it throws. Financial operations always go through this.
/// </summary>
public interface IUnitOfWork
{
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);

    /// <summary>Writes pending changes inside the current transaction without committing it.</summary>
    Task FlushAsync(CancellationToken cancellationToken = default);
}

public interface ICompanyRepository
{
    Task<Company?> GetFirstAsync(CancellationToken cancellationToken = default);

    Task<bool> AnyAsync(CancellationToken cancellationToken = default);

    Task AddAsync(Company company, CancellationToken cancellationToken = default);
}

public interface IAccountRepository
{
    Task<Account?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, Account>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Account>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    /// <summary>The accounts with the given codes (codes that do not exist are simply missing from the result).</summary>
    Task<IReadOnlyDictionary<string, Account>> GetByCodesAsync(Guid companyId, IEnumerable<string> codes, CancellationToken cancellationToken = default);

    Task AddAsync(Account account, CancellationToken cancellationToken = default);
}

public interface IDetailAccountRepository
{
    Task<IReadOnlyDictionary<Guid, DetailAccount>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DetailAccount>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task AddAsync(DetailAccount detail, CancellationToken cancellationToken = default);
}

public sealed record InvoiceQuery(
    Guid CompanyId,
    Guid? FiscalYearId = null,
    InvoiceKind? Kind = null,
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? PartyId = null,
    InvoiceStatus? Status = null);

public interface IInvoiceRepository
{
    /// <summary>One invoice with its lines and payments (tracked, so it can be cancelled).</summary>
    Task<Invoice?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Invoices newest first; lines and payments are loaded only when asked for (reports need them, lists do not).</summary>
    Task<IReadOnlyList<Invoice>> ListAsync(InvoiceQuery query, bool includeLines, CancellationToken cancellationToken = default);

    Task AddAsync(Invoice invoice, CancellationToken cancellationToken = default);
}

public interface IChequeRepository
{
    Task<Cheque?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Cheque>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Cheque>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Cheque>> ListByBookAsync(Guid chequeBookId, CancellationToken cancellationToken = default);

    /// <summary>True when a cheque with this number from this bank was already recorded in this direction.</summary>
    Task<bool> ExistsAsync(Guid companyId, ChequeDirection direction, string bankName, string number, CancellationToken cancellationToken = default);

    Task AddAsync(Cheque cheque, CancellationToken cancellationToken = default);

    Task AddEventAsync(ChequeEvent chequeEvent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChequeEvent>> GetEventsAsync(Guid chequeId, CancellationToken cancellationToken = default);
}

public interface IChequeBookRepository
{
    Task<ChequeBook?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChequeBook>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task AddAsync(ChequeBook book, CancellationToken cancellationToken = default);
}

public interface IBankAccountRepository
{
    Task<BankAccount?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, BankAccount>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BankAccount>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task AddAsync(BankAccount account, CancellationToken cancellationToken = default);
}

public interface ICashBoxRepository
{
    Task<CashBox?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, CashBox>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CashBox>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task AddAsync(CashBox box, CancellationToken cancellationToken = default);
}

public interface IWarehouseRepository
{
    Task<Warehouse?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, Warehouse>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Warehouse>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task<Warehouse?> FindDefaultAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default);

    Task AddAsync(Warehouse warehouse, CancellationToken cancellationToken = default);
}

public interface IProductRepository
{
    Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, Product>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Product>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken = default);

    Task AddAsync(Product product, CancellationToken cancellationToken = default);
}

/// <summary>Quantity and value on hand, summed from the movements.</summary>
public sealed record StockBalance(long QuantityMilli, long ValueMinor);

public sealed record StockBalanceRow(Guid ProductId, Guid WarehouseId, long QuantityMilli, long ValueMinor);

public interface IStockRepository
{
    Task AddAsync(StockMovement movement, CancellationToken cancellationToken = default);

    /// <summary>Quantity and value of one product, in one warehouse or (null) in all of them, up to a date (null = today).</summary>
    Task<StockBalance> GetBalanceAsync(Guid companyId, Guid productId, Guid? warehouseId, DateOnly? asOf, CancellationToken cancellationToken = default);

    /// <summary>Balances per product and warehouse; rows whose quantity and value are both zero are omitted.</summary>
    Task<IReadOnlyList<StockBalanceRow>> GetBalancesAsync(Guid companyId, Guid? warehouseId, DateOnly? asOf, CancellationToken cancellationToken = default);

    /// <summary>Movements in date order (then creation order), optionally filtered.</summary>
    Task<IReadOnlyList<StockMovement>> ListMovementsAsync(
        Guid companyId,
        Guid? productId,
        Guid? warehouseId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StockMovement>> GetGroupAsync(Guid groupId, CancellationToken cancellationToken = default);

    Task<bool> IsGroupReversedAsync(Guid groupId, CancellationToken cancellationToken = default);
}

public interface ISettingsRepository
{
    Task<IReadOnlyDictionary<string, CompanySetting>> GetAllAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task AddAsync(CompanySetting setting, CancellationToken cancellationToken = default);
}

public interface IPartyRepository
{
    Task<Party?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, Party>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Party>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);

    /// <summary>The built-in walk-in customer (متفرقه), or null before it has been created.</summary>
    Task<Party?> FindMiscAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task AddAsync(Party party, CancellationToken cancellationToken = default);
}

public interface IFiscalYearRepository
{
    Task<FiscalYear?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FiscalYear?> FindByDateAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FiscalYear>> ListByCompanyAsync(Guid companyId, CancellationToken cancellationToken = default);

    Task<bool> OverlapsAsync(Guid companyId, DateOnly start, DateOnly end, CancellationToken cancellationToken = default);

    Task AddAsync(FiscalYear fiscalYear, CancellationToken cancellationToken = default);
}

public interface IJournalRepository
{
    Task<JournalEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(JournalEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of entry summaries, newest first. Totals and line counts are computed by the database,
    /// so lines are never loaded just to fill a list (keeps memory and time bounded on weak computers).
    /// </summary>
    Task<JournalPage> ListSummariesAsync(Guid companyId, Guid fiscalYearId, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Debit/credit sums per account and detail account over entries that count in the books
    /// (Posted, Reversed, Locked). All reports are built from this single source of truth.
    /// </summary>
    Task<IReadOnlyList<LedgerTotal>> GetLedgerTotalsAsync(
        Guid companyId,
        Guid fiscalYearId,
        DateOnly? from,
        DateOnly? to,
        Guid? accountId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Streams the lines of one account (optionally one detail account) up to <paramref name="to"/>, oldest first
    /// (date, document number, line number), from entries that count in the books. Streaming keeps memory flat.
    /// </summary>
    IAsyncEnumerable<DetailLedgerLine> StreamDetailLines(
        Guid companyId,
        Guid fiscalYearId,
        Guid detailAccountId,
        DateOnly? to,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<LedgerLine> StreamLedgerLines(
        Guid companyId,
        Guid fiscalYearId,
        Guid accountId,
        Guid? detailAccountId,
        DateOnly? to,
        CancellationToken cancellationToken = default);
}

public interface INumberSequenceRepository
{
    /// <summary>Returns the next number; the increment is saved by the surrounding unit of work.</summary>
    Task<long> NextAsync(Guid companyId, Guid fiscalYearId, string key, CancellationToken cancellationToken = default);
}

public interface IAuditLog
{
    Task AppendAsync(AuditRecord record, CancellationToken cancellationToken = default);
}

public sealed record AuditRecord(
    Guid Id,
    DateTimeOffset At,
    string User,
    string Action,
    string EntityType,
    string EntityId,
    string? OldValue,
    string? NewValue);

public sealed record LedgerTotal(Guid AccountId, Guid? DetailAccountId, long DebitMinor, long CreditMinor);

public sealed record LedgerLine(
    Guid EntryId,
    long? EntryNumber,
    DateOnly Date,
    string EntryDescription,
    int LineNumber,
    string? LineDescription,
    Guid? DetailAccountId,
    long DebitMinor,
    long CreditMinor);

/// <summary>One line of a detail account (a person, a bank account ...) across every account it appears in.</summary>
public sealed record DetailLedgerLine(
    Guid EntryId,
    long? EntryNumber,
    DateOnly Date,
    string EntryDescription,
    int LineNumber,
    string? LineDescription,
    Guid AccountId,
    long DebitMinor,
    long CreditMinor);

public sealed record JournalSummary(
    Guid Id,
    long? Number,
    DateOnly Date,
    JournalEntryType Type,
    string Description,
    string? Reference,
    DocumentState State,
    long TotalDebitMinor,
    long TotalCreditMinor,
    int LineCount,
    Guid? ReversalOfId,
    Guid? ReversedById)
{
    public decimal TotalDebit => Domain.Common.AmountStorage.FromMinor(TotalDebitMinor);

    public decimal TotalCredit => Domain.Common.AmountStorage.FromMinor(TotalCreditMinor);
}

public sealed record JournalPage(IReadOnlyList<JournalSummary> Items, int TotalCount);

public sealed record BackupInfo(string Path, string FileName, long SizeBytes, DateTimeOffset CreatedAt);

/// <summary>Verified backups of the company database and staged restore.</summary>
public interface IBackupService
{
    string BackupDirectory { get; }

    /// <summary>Creates a consistent copy of the live database and verifies that the copy is sound. Never overwrites a file.</summary>
    Task<BackupInfo> CreateAsync(string label, CancellationToken cancellationToken = default);

    Task<bool> VerifyAsync(string backupPath, CancellationToken cancellationToken = default);

    /// <summary>Newest first.</summary>
    IReadOnlyList<BackupInfo> List();

    /// <summary>Verifies the backup and stages it; the restore happens the next time the application starts.</summary>
    Task PrepareRestoreAsync(string backupPath, CancellationToken cancellationToken = default);
}
