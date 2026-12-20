using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Auditing;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Domain.Journals;

namespace AccountingERP.Application.Journals;

public sealed record CreateJournalCommand(
    Guid CompanyId,
    DateOnly Date,
    JournalEntryType Type,
    string Description,
    string? Reference,
    IReadOnlyList<JournalLineDraft> Lines,
    string User,
    int AmountDecimals = 0);

public sealed record ReversalResult(Guid ReversalId, long ReversalNumber);

/// <summary>
/// Journal entry use cases. Every method runs inside one unit of work: either everything
/// (entry, number, audit trail) is saved, or nothing is.
/// </summary>
public sealed class JournalService
{
    public const string SequenceKey = "journal";

    private readonly IUnitOfWork _unitOfWork;
    private readonly IJournalRepository _journals;
    private readonly IAccountRepository _accounts;
    private readonly IDetailAccountRepository _details;
    private readonly IFiscalYearRepository _fiscalYears;
    private readonly INumberSequenceRepository _numbers;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public JournalService(
        IUnitOfWork unitOfWork,
        IJournalRepository journals,
        IAccountRepository accounts,
        IDetailAccountRepository details,
        IFiscalYearRepository fiscalYears,
        INumberSequenceRepository numbers,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _journals = journals;
        _accounts = accounts;
        _details = details;
        _fiscalYears = fiscalYears;
        _numbers = numbers;
        _audit = audit;
        _clock = clock;
    }

    /// <summary>Creates a draft. Drafts may be unbalanced; posting requires balance.</summary>
    public Task<Guid> CreateDraftAsync(CreateJournalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var fiscalYear = await RequireFiscalYearForDateAsync(command.CompanyId, command.Date, ct);
            fiscalYear.EnsurePostingAllowed(command.Date);

            var entry = JournalEntry.CreateDraft(
                command.CompanyId,
                fiscalYear.Id,
                command.Date,
                command.Type,
                command.Description,
                command.Reference,
                command.User,
                _clock.UtcNow,
                command.AmountDecimals);
            entry.AddLines(command.Lines);
            await EnsureLineTargetsAsync(entry, ct);

            await _journals.AddAsync(entry, ct);
            await AuditAsync(command.User, "journal.create", entry, null, ct);
            return entry.Id;
        }, cancellationToken);
    }

    public async Task ApproveAsync(Guid entryId, string user, CancellationToken cancellationToken = default)
    {
        await _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var entry = await RequireEntryAsync(entryId, ct);
            var before = Describe(entry);
            await EnsureLineTargetsAsync(entry, ct);
            entry.Approve(user, _clock.UtcNow);
            await AuditAsync(user, "journal.approve", entry, before, ct);
            return true;
        }, cancellationToken);
    }

    /// <summary>Posts the entry and returns its document number.</summary>
    public Task<long> PostAsync(Guid entryId, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var entry = await RequireEntryAsync(entryId, ct);
            var fiscalYear = await RequireFiscalYearAsync(entry.FiscalYearId, ct);
            fiscalYear.EnsurePostingAllowed(entry.Date);
            entry.EnsureCanPost();
            await EnsureLineTargetsAsync(entry, ct);

            var before = Describe(entry);
            var number = await _numbers.NextAsync(entry.CompanyId, entry.FiscalYearId, SequenceKey, ct);
            entry.Post(number, user, _clock.UtcNow);
            await AuditAsync(user, "journal.post", entry, before, ct);
            return number;
        }, cancellationToken);

    /// <summary>
    /// Reverses a posted entry: creates and posts an entry with debit and credit swapped, then marks the
    /// original as reversed. Reversal is allowed even when an account has been deactivated since.
    /// </summary>
    public Task<ReversalResult> ReverseAsync(
        Guid entryId,
        DateOnly reversalDate,
        string description,
        string user,
        CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(ct => ReverseInTransactionAsync(entryId, reversalDate, description, user, ct), cancellationToken);

    /// <summary>The body of <see cref="ReverseAsync"/> for callers that are already inside a unit of work.</summary>
    internal async Task<ReversalResult> ReverseInTransactionAsync(
        Guid entryId,
        DateOnly reversalDate,
        string description,
        string user,
        CancellationToken ct)
    {
        var original = await RequireEntryAsync(entryId, ct);
        var reversalYear = await RequireFiscalYearForDateAsync(original.CompanyId, reversalDate, ct);
        reversalYear.EnsurePostingAllowed(reversalDate);

        var originalBefore = Describe(original);
        var reversal = original.CreateReversal(reversalYear.Id, reversalDate, description, user, _clock.UtcNow);
        await _journals.AddAsync(reversal, ct);

        // Persist the draft first so that posting below is a real Draft -> Posted transition
        // (the database guards verify balance at that moment).
        await _unitOfWork.FlushAsync(ct);

        var number = await _numbers.NextAsync(reversal.CompanyId, reversal.FiscalYearId, SequenceKey, ct);
        reversal.Post(number, user, _clock.UtcNow);
        original.MarkReversed(reversal.Id);

        await AuditAsync(user, "journal.create", reversal, null, ct);
        await AuditAsync(user, "journal.post", reversal, null, ct);
        await AuditAsync(user, "journal.reverse", original, originalBefore, ct);
        return new ReversalResult(reversal.Id, number);
    }

    /// <summary>Cancels a draft or approved entry. Posted entries cannot be cancelled; reverse them instead.</summary>
    public async Task CancelAsync(Guid entryId, string reason, string user, CancellationToken cancellationToken = default)
    {
        await _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var entry = await RequireEntryAsync(entryId, ct);
            var before = Describe(entry);
            entry.Cancel(user, reason, _clock.UtcNow);
            await AuditAsync(user, "journal.cancel", entry, before, ct);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Creates the entry and posts it in a single transaction: if posting fails nothing is left behind.
    /// The draft is saved first so the database guards see a real Draft to Posted transition.
    /// </summary>
    public Task<(Guid Id, long Number)> CreatePostedAsync(CreateJournalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _unitOfWork.ExecuteAsync(ct => CreatePostedInTransactionAsync(command, ct), cancellationToken);
    }

    /// <summary>
    /// The body of <see cref="CreatePostedAsync"/> for callers that are already inside a unit of work
    /// (an invoice creates its accounting document in the same transaction). Never call it outside one.
    /// </summary>
    internal async Task<(Guid Id, long Number)> CreatePostedInTransactionAsync(CreateJournalCommand command, CancellationToken ct)
    {
        var fiscalYear = await RequireFiscalYearForDateAsync(command.CompanyId, command.Date, ct);
        fiscalYear.EnsurePostingAllowed(command.Date);

        var entry = JournalEntry.CreateDraft(
            command.CompanyId,
            fiscalYear.Id,
            command.Date,
            command.Type,
            command.Description,
            command.Reference,
            command.User,
            _clock.UtcNow,
            command.AmountDecimals);
        entry.AddLines(command.Lines);
        entry.EnsureCanPost();
        await EnsureLineTargetsAsync(entry, ct);

        await _journals.AddAsync(entry, ct);
        await _unitOfWork.FlushAsync(ct);
        await AuditAsync(command.User, "journal.create", entry, null, ct);

        var before = Describe(entry);
        var number = await _numbers.NextAsync(entry.CompanyId, entry.FiscalYearId, SequenceKey, ct);
        entry.Post(number, command.User, _clock.UtcNow);
        await AuditAsync(command.User, "journal.post", entry, before, ct);
        return (entry.Id, number);
    }

    /// <summary>One page of the fiscal year's entries, newest first. Only summaries are loaded (totals come from the database).</summary>
    public Task<JournalPage> ListAsync(
        Guid companyId,
        Guid fiscalYearId,
        int skip,
        int take,
        CancellationToken cancellationToken = default) =>
        _journals.ListSummariesAsync(companyId, fiscalYearId, Math.Max(0, skip), Math.Clamp(take, 1, 5000), cancellationToken);

    /// <summary>Loads one entry with its lines (for read-only display).</summary>
    public Task<JournalEntry> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        RequireEntryAsync(id, cancellationToken);

    private async Task<JournalEntry> RequireEntryAsync(Guid id, CancellationToken cancellationToken) =>
        await _journals.GetAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.JournalNotFound, "Journal entry not found.");

    private async Task<FiscalYear> RequireFiscalYearAsync(Guid id, CancellationToken cancellationToken) =>
        await _fiscalYears.GetAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.FiscalNotFound, "Fiscal year not found.");

    private async Task<FiscalYear> RequireFiscalYearForDateAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken) =>
        await _fiscalYears.FindByDateAsync(companyId, date, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.FiscalNoYearForDate,
                "No fiscal year covers the date.",
                ("date", date));

    /// <summary>Every line must point to an active, subsidiary-level account (and an active detail account when used).</summary>
    private async Task EnsureLineTargetsAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        var accountIds = entry.Lines.Select(line => line.AccountId).Distinct().ToList();
        var accounts = await _accounts.GetManyAsync(accountIds, cancellationToken);

        var detailIds = entry.Lines
            .Where(line => line.DetailAccountId.HasValue)
            .Select(line => line.DetailAccountId!.Value)
            .Distinct()
            .ToList();
        IReadOnlyDictionary<Guid, DetailAccount> details = new Dictionary<Guid, DetailAccount>();
        if (detailIds.Count > 0)
        {
            details = await _details.GetManyAsync(detailIds, cancellationToken);
        }

        foreach (var line in entry.Lines)
        {
            if (!accounts.TryGetValue(line.AccountId, out var account) || account.CompanyId != entry.CompanyId)
            {
                throw new DomainException(
                    ErrorCodes.AccountNotFound,
                    $"Account of line {line.LineNumber} was not found.",
                    ("line", line.LineNumber));
            }

            var label = account.Code + " - " + account.Title;
            if (!account.IsActive)
            {
                throw new DomainException(ErrorCodes.AccountInactive, $"Account {account.Code} is inactive.", ("account", label));
            }

            if (!account.IsPostable)
            {
                throw new DomainException(
                    ErrorCodes.AccountNotPostable,
                    $"Account {account.Code} is not a subsidiary account.",
                    ("account", label));
            }

            if (account.RequiresDetail && line.DetailAccountId is null)
            {
                throw new DomainException(
                    ErrorCodes.AccountDetailRequired,
                    $"Account {account.Code} requires a detail account.",
                    ("account", label));
            }

            if (line.DetailAccountId is { } detailId)
            {
                if (!details.TryGetValue(detailId, out var detail) || detail.CompanyId != entry.CompanyId)
                {
                    throw new DomainException(
                        ErrorCodes.DetailNotFound,
                        $"Detail account of line {line.LineNumber} was not found.",
                        ("line", line.LineNumber));
                }

                if (!detail.IsActive)
                {
                    throw new DomainException(
                        ErrorCodes.DetailInactive,
                        $"Detail account {detail.Code} is inactive.",
                        ("detail", detail.Code + " - " + detail.Title));
                }
            }
        }
    }

    private Task AuditAsync(string user, string action, JournalEntry entry, string? oldValue, CancellationToken cancellationToken) =>
        _audit.AppendAsync(
            AuditFactory.Create(_clock, user, action, nameof(JournalEntry), entry.Id, oldValue, Describe(entry)),
            cancellationToken);

    private static string Describe(JournalEntry entry) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"state={entry.State};number={entry.Number};date={entry.Date:yyyy-MM-dd};lines={entry.Lines.Count};debit={entry.TotalDebitMinor};credit={entry.TotalCreditMinor}");
}
