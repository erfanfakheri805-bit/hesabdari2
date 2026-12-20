using System.Globalization;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Accounting;
using AccountingERP.Application.Auditing;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Localization;
using AccountingERP.Domain.Banking;
using AccountingERP.Domain.Cheques;
using AccountingERP.Domain.Common;
using AccountingERP.Domain.Journals;
using AccountingERP.Domain.Parties;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Application.Cheques;

public sealed record ReceivedChequeInput(
    DateOnly Date,
    string Number,
    string BankName,
    Guid PartyId,
    decimal Amount,
    DateOnly IssueDate,
    DateOnly DueDate,
    string? Branch = null,
    string? OwnerName = null,
    string? AccountNumber = null,
    string? SayadId = null,
    bool IsGuarantee = false,
    string? Description = null);

public sealed record IssuedChequeInput(
    DateOnly Date,
    string Number,
    Guid BankAccountId,
    Guid PartyId,
    decimal Amount,
    DateOnly IssueDate,
    DateOnly DueDate,
    Guid? ChequeBookId = null,
    string? SayadId = null,
    bool IsGuarantee = false,
    string? Description = null);

public sealed record ChequeFilter(
    ChequeDirection? Direction = null,
    ChequeStatus? Status = null,
    bool OpenOnly = false,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    string? Search = null);

public sealed record ChequeListItem(
    Guid Id,
    ChequeDirection Direction,
    string Number,
    string BankName,
    string PartyName,
    string? OwnerName,
    string? SayadId,
    decimal Amount,
    DateOnly IssueDate,
    DateOnly DueDate,
    ChequeStatus Status,
    bool IsGuarantee,
    string? BankAccountTitle,
    int DaysToDue,
    bool IsOverdue);

/// <summary>Totals for the dashboard and the assistant: what is waiting to be collected or paid.</summary>
public sealed record ChequeSummary(
    decimal ReceivedInHand,
    decimal ReceivedAtBank,
    decimal IssuedPending,
    int OverdueCount,
    decimal OverdueAmount,
    int DueWithinWeekCount,
    decimal DueWithinWeekAmount);

public enum LeafState
{
    Free = 1,
    Used = 2,
    Void = 3
}

public sealed record ChequeLeaf(long Number, LeafState State, Guid? ChequeId);

public sealed record ChequeBookListItem(
    Guid Id,
    Guid BankAccountId,
    string BankTitle,
    string? Title,
    long FirstNumber,
    long LastNumber,
    int LeafCount,
    int Used,
    int Voided,
    int Free,
    bool IsActive);

/// <summary>
/// Cheques and cheque books. Every step of a cheque's life posts its own accounting document in the same transaction
/// (guarantee cheques only change status). Amounts of the cheque never change after it is recorded.
/// </summary>
public sealed class ChequeService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IChequeRepository _cheques;
    private readonly IChequeBookRepository _books;
    private readonly IPartyRepository _parties;
    private readonly IBankAccountRepository _banks;
    private readonly JournalService _journals;
    private readonly StandardAccountResolver _standard;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;

    public ChequeService(
        IUnitOfWork unitOfWork,
        IChequeRepository cheques,
        IChequeBookRepository books,
        IPartyRepository parties,
        IBankAccountRepository banks,
        JournalService journals,
        StandardAccountResolver standard,
        IAuditLog audit,
        IClock clock)
    {
        _unitOfWork = unitOfWork;
        _cheques = cheques;
        _books = books;
        _parties = parties;
        _banks = banks;
        _journals = journals;
        _standard = standard;
        _audit = audit;
        _clock = clock;
    }

    // ------------------------------------------------------------------ recording

    /// <summary>Records a cheque a customer gave us: it moves the debt of the customer into "notes receivable".</summary>
    public Task<Guid> ReceiveAsync(Guid companyId, ReceivedChequeInput input, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var party = await RequireActivePartyAsync(companyId, input.PartyId, ct);
            var cheque = Cheque.CreateReceived(
                companyId, input.Number, input.BankName, party.Id, input.Amount, input.IssueDate, input.DueDate, user, _clock.UtcNow,
                input.Branch, input.OwnerName, input.AccountNumber, input.SayadId, input.IsGuarantee, input.Description);
            await EnsureUniqueAsync(cheque, ct);

            Guid? journalId = null;
            if (!cheque.IsGuarantee)
            {
                var accounts = await _standard.ResolveAsync(companyId, new[] { StandardAccounts.NotesReceivable, StandardAccounts.Receivable }, ct);
                var amount = cheque.Amount;
                journalId = (await PostAsync(
                    companyId, input.Date, "دریافت چک شمارهٔ " + Digits(cheque.Number) + " از " + party.Name, user,
                    new JournalLineDraft(accounts[StandardAccounts.NotesReceivable].Id, amount, 0m, party.DetailAccountId),
                    new JournalLineDraft(accounts[StandardAccounts.Receivable].Id, 0m, amount, party.DetailAccountId)))
                    .Id;
                cheque.LinkJournal(journalId.Value);
            }

            await _cheques.AddAsync(cheque, ct);
            await AddEventAsync(cheque, input.Date, null, journalId, "ثبت چک دریافتی", user, ct);
            await AuditAsync(user, "cheque.receive", cheque, ct);
            return cheque.Id;
        }, cancellationToken);
    }

    /// <summary>Writes a cheque to a supplier: the debt to the supplier moves into "notes payable".</summary>
    public Task<Guid> IssueAsync(Guid companyId, IssuedChequeInput input, string user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return _unitOfWork.ExecuteAsync(async ct =>
        {
            var party = await RequireActivePartyAsync(companyId, input.PartyId, ct);
            var bank = await RequireActiveBankAsync(companyId, input.BankAccountId, ct);
            var cheque = Cheque.CreateIssued(
                companyId, input.Number, bank.BankName, bank.Id, party.Id, input.Amount, input.IssueDate, input.DueDate, user, _clock.UtcNow,
                input.SayadId, input.IsGuarantee, input.Description, input.ChequeBookId);
            await EnsureLeafAvailableAsync(cheque, bank, ct);
            await EnsureUniqueAsync(cheque, ct);

            Guid? journalId = null;
            if (!cheque.IsGuarantee)
            {
                var accounts = await _standard.ResolveAsync(companyId, new[] { StandardAccounts.Payable, StandardAccounts.NotesPayable }, ct);
                var amount = cheque.Amount;
                journalId = (await PostAsync(
                    companyId, input.Date, "صدور چک شمارهٔ " + Digits(cheque.Number) + " به " + party.Name, user,
                    new JournalLineDraft(accounts[StandardAccounts.Payable].Id, amount, 0m, party.DetailAccountId),
                    new JournalLineDraft(accounts[StandardAccounts.NotesPayable].Id, 0m, amount, party.DetailAccountId)))
                    .Id;
                cheque.LinkJournal(journalId.Value);
            }

            await _cheques.AddAsync(cheque, ct);
            await AddEventAsync(cheque, input.Date, null, journalId, "صدور چک پرداختی", user, ct);
            await AuditAsync(user, "cheque.issue", cheque, ct);
            return cheque.Id;
        }, cancellationToken);
    }

    // ------------------------------------------------------------------ life cycle

    /// <summary>Hands a received cheque to the bank for collection.</summary>
    public Task DepositAsync(Guid chequeId, DateOnly date, Guid bankAccountId, string user, CancellationToken cancellationToken = default) =>
        StepAsync(chequeId, user, cancellationToken, async (cheque, ct) =>
        {
            var bank = await RequireActiveBankAsync(cheque.CompanyId, bankAccountId, ct);
            var from = cheque.Status;
            cheque.Deposit(bank.Id);
            var party = await RequirePartyAsync(cheque.PartyId, ct);
            var accounts = await _standard.ResolveAsync(cheque.CompanyId, new[] { StandardAccounts.NotesAtBank, StandardAccounts.NotesReceivable }, ct);
            var posted = await PostAsync(
                cheque.CompanyId, date, "خواباندن چک شمارهٔ " + Digits(cheque.Number) + " در " + bank.Title, user,
                new JournalLineDraft(accounts[StandardAccounts.NotesAtBank].Id, cheque.Amount, 0m),
                new JournalLineDraft(accounts[StandardAccounts.NotesReceivable].Id, 0m, cheque.Amount, party.DetailAccountId));
            await AddEventAsync(cheque, date, from, posted.Id, "ارسال به بانک برای وصول", user, ct);
        });

    /// <summary>The money of a received cheque arrived in the bank account.</summary>
    public Task CollectAsync(Guid chequeId, DateOnly date, Guid? bankAccountId, string user, CancellationToken cancellationToken = default) =>
        StepAsync(chequeId, user, cancellationToken, async (cheque, ct) =>
        {
            var from = cheque.Status;
            var wasAtBank = from == ChequeStatus.Deposited;
            cheque.Collect(bankAccountId);
            var bank = await RequireActiveBankAsync(cheque.CompanyId, cheque.BankAccountId!.Value, ct);
            var party = await RequirePartyAsync(cheque.PartyId, ct);
            var accounts = await _standard.ResolveAsync(cheque.CompanyId, new[] { StandardAccounts.Bank, StandardAccounts.NotesAtBank, StandardAccounts.NotesReceivable }, ct);
            var credit = wasAtBank
                ? new JournalLineDraft(accounts[StandardAccounts.NotesAtBank].Id, 0m, cheque.Amount)
                : new JournalLineDraft(accounts[StandardAccounts.NotesReceivable].Id, 0m, cheque.Amount, party.DetailAccountId);
            var posted = await PostAsync(
                cheque.CompanyId, date, "وصول چک شمارهٔ " + Digits(cheque.Number) + " به حساب " + bank.Title, user,
                new JournalLineDraft(accounts[StandardAccounts.Bank].Id, cheque.Amount, 0m, bank.DetailAccountId),
                credit);
            await AddEventAsync(cheque, date, from, posted.Id, "وصول شد", user, ct);
        });

    /// <summary>The bank returned a received cheque unpaid: the customer owes the money again.</summary>
    public Task BounceAsync(Guid chequeId, DateOnly date, string user, CancellationToken cancellationToken = default) =>
        StepAsync(chequeId, user, cancellationToken, async (cheque, ct) =>
        {
            var from = cheque.Status;
            var wasAtBank = from == ChequeStatus.Deposited;
            cheque.Bounce();
            var party = await RequirePartyAsync(cheque.PartyId, ct);
            var accounts = await _standard.ResolveAsync(cheque.CompanyId, new[] { StandardAccounts.Receivable, StandardAccounts.NotesAtBank, StandardAccounts.NotesReceivable }, ct);
            var credit = wasAtBank
                ? new JournalLineDraft(accounts[StandardAccounts.NotesAtBank].Id, 0m, cheque.Amount)
                : new JournalLineDraft(accounts[StandardAccounts.NotesReceivable].Id, 0m, cheque.Amount, party.DetailAccountId);
            var posted = await PostAsync(
                cheque.CompanyId, date, "برگشت چک شمارهٔ " + Digits(cheque.Number) + " از " + party.Name, user,
                new JournalLineDraft(accounts[StandardAccounts.Receivable].Id, cheque.Amount, 0m, party.DetailAccountId),
                credit);
            await AddEventAsync(cheque, date, from, posted.Id, "برگشت خورد", user, ct);
        });

    /// <summary>Passes a received cheque on to a supplier as payment of what we owe him.</summary>
    public Task EndorseAsync(Guid chequeId, DateOnly date, Guid toPartyId, string user, CancellationToken cancellationToken = default) =>
        StepAsync(chequeId, user, cancellationToken, async (cheque, ct) =>
        {
            var from = cheque.Status;
            var target = await RequireActivePartyAsync(cheque.CompanyId, toPartyId, ct);
            cheque.Endorse(target.Id);
            var giver = await RequirePartyAsync(cheque.PartyId, ct);
            var accounts = await _standard.ResolveAsync(cheque.CompanyId, new[] { StandardAccounts.Payable, StandardAccounts.NotesReceivable }, ct);
            var posted = await PostAsync(
                cheque.CompanyId, date, "خرج چک شمارهٔ " + Digits(cheque.Number) + " به " + target.Name, user,
                new JournalLineDraft(accounts[StandardAccounts.Payable].Id, cheque.Amount, 0m, target.DetailAccountId),
                new JournalLineDraft(accounts[StandardAccounts.NotesReceivable].Id, 0m, cheque.Amount, giver.DetailAccountId));
            await AddEventAsync(cheque, date, from, posted.Id, "خرج شد به " + target.Name, user, ct);
        });

    /// <summary>The bank paid a cheque we wrote.</summary>
    public Task PassAsync(Guid chequeId, DateOnly date, string user, CancellationToken cancellationToken = default) =>
        StepAsync(chequeId, user, cancellationToken, async (cheque, ct) =>
        {
            var from = cheque.Status;
            cheque.Pass();
            var party = await RequirePartyAsync(cheque.PartyId, ct);
            var bank = await RequireBankAsync(cheque.BankAccountId!.Value, ct);
            var accounts = await _standard.ResolveAsync(cheque.CompanyId, new[] { StandardAccounts.NotesPayable, StandardAccounts.Bank }, ct);
            var posted = await PostAsync(
                cheque.CompanyId, date, "پاس شدن چک شمارهٔ " + Digits(cheque.Number) + " از حساب " + bank.Title, user,
                new JournalLineDraft(accounts[StandardAccounts.NotesPayable].Id, cheque.Amount, 0m, party.DetailAccountId),
                new JournalLineDraft(accounts[StandardAccounts.Bank].Id, 0m, cheque.Amount, bank.DetailAccountId));
            await AddEventAsync(cheque, date, from, posted.Id, "پاس شد", user, ct);
        });

    /// <summary>An issued cheque comes back (the debt to the supplier returns), or a guarantee cheque is handed back.</summary>
    public Task ReturnAsync(Guid chequeId, DateOnly date, string user, CancellationToken cancellationToken = default) =>
        StepAsync(chequeId, user, cancellationToken, async (cheque, ct) =>
        {
            var from = cheque.Status;
            var guarantee = cheque.IsGuarantee;
            cheque.Return();
            Guid? journalId = null;
            if (!guarantee)
            {
                var party = await RequirePartyAsync(cheque.PartyId, ct);
                var accounts = await _standard.ResolveAsync(cheque.CompanyId, new[] { StandardAccounts.NotesPayable, StandardAccounts.Payable }, ct);
                journalId = (await PostAsync(
                    cheque.CompanyId, date, "برگشت چک پرداختی شمارهٔ " + Digits(cheque.Number), user,
                    new JournalLineDraft(accounts[StandardAccounts.NotesPayable].Id, cheque.Amount, 0m, party.DetailAccountId),
                    new JournalLineDraft(accounts[StandardAccounts.Payable].Id, 0m, cheque.Amount, party.DetailAccountId)))
                    .Id;
            }

            await AddEventAsync(cheque, date, from, journalId, guarantee ? "چک تضمینی برگردانده شد" : "برگشت خورد", user, ct);
        });

    /// <summary>Voids a cheque that has not moved yet and reverses the document that recorded it.</summary>
    public Task CancelAsync(Guid chequeId, DateOnly date, string user, CancellationToken cancellationToken = default) =>
        StepAsync(chequeId, user, cancellationToken, async (cheque, ct) =>
        {
            if (cheque.InvoiceId.HasValue)
            {
                throw new DomainException(ErrorCodes.ChequePartOfInvoice, "The cheque belongs to an invoice.");
            }

            var from = cheque.Status;
            cheque.Cancel();
            Guid? reversalId = null;
            if (cheque.JournalEntryId.HasValue)
            {
                reversalId = (await _journals.ReverseInTransactionAsync(
                    cheque.JournalEntryId.Value, date, "ابطال چک شمارهٔ " + Digits(cheque.Number), user, ct)).ReversalId;
            }

            await AddEventAsync(cheque, date, from, reversalId, "باطل شد", user, ct);
        });

    // ------------------------------------------------------------------ queries

    public async Task<IReadOnlyList<ChequeListItem>> ListAsync(Guid companyId, DateOnly today, ChequeFilter? filter = null, CancellationToken cancellationToken = default)
    {
        filter ??= new ChequeFilter();
        var cheques = await _cheques.ListAsync(companyId, cancellationToken);
        var parties = await _parties.GetManyAsync(cheques.Select(c => c.PartyId).Distinct(), cancellationToken);
        var banks = await _banks.GetManyAsync(cheques.Where(c => c.BankAccountId.HasValue).Select(c => c.BankAccountId!.Value).Distinct(), cancellationToken);

        return cheques
            .Where(c => filter.Direction is null || c.Direction == filter.Direction)
            .Where(c => filter.Status is null || c.Status == filter.Status)
            .Where(c => !filter.OpenOnly || IsOpen(c))
            .Where(c => filter.DueFrom is null || c.DueDate >= filter.DueFrom)
            .Where(c => filter.DueTo is null || c.DueDate <= filter.DueTo)
            .Where(c => string.IsNullOrWhiteSpace(filter.Search)
                || c.Number.Contains(PersianText.ToLatinDigits(filter.Search).Trim(), StringComparison.Ordinal)
                || PersianText.ContainsNormalized(c.BankName, filter.Search)
                || PersianText.ContainsNormalized(c.OwnerName, filter.Search)
                || (parties.TryGetValue(c.PartyId, out var p) && PersianText.ContainsNormalized(p.Name, filter.Search)))
            .OrderBy(c => c.DueDate)
            .ThenBy(c => c.Number, StringComparer.Ordinal)
            .Select(c =>
            {
                var days = c.DueDate.DayNumber - today.DayNumber;
                return new ChequeListItem(
                    c.Id, c.Direction, c.Number, c.BankName,
                    parties.TryGetValue(c.PartyId, out var party) ? party.Name : string.Empty,
                    c.OwnerName, c.SayadId, c.Amount, c.IssueDate, c.DueDate, c.Status, c.IsGuarantee,
                    c.BankAccountId.HasValue && banks.TryGetValue(c.BankAccountId.Value, out var bank) ? bank.Title : null,
                    days, IsOpen(c) && !c.IsGuarantee && days < 0);
            })
            .ToList();
    }

    public async Task<ChequeSummary> GetSummaryAsync(Guid companyId, DateOnly today, CancellationToken cancellationToken = default)
    {
        var cheques = (await _cheques.ListAsync(companyId, cancellationToken)).Where(c => !c.IsGuarantee).ToList();
        decimal Sum(IEnumerable<Cheque> items) => items.Sum(c => c.Amount);
        var open = cheques.Where(IsOpen).ToList();
        var overdue = open.Where(c => c.DueDate < today).ToList();
        var soon = open.Where(c => c.DueDate >= today && c.DueDate <= today.AddDays(7)).ToList();
        return new ChequeSummary(
            Sum(cheques.Where(c => c.Status == ChequeStatus.InHand)),
            Sum(cheques.Where(c => c.Status == ChequeStatus.Deposited)),
            Sum(cheques.Where(c => c.Status == ChequeStatus.Issued)),
            overdue.Count, Sum(overdue), soon.Count, Sum(soon));
    }

    public Task<IReadOnlyList<ChequeEvent>> GetHistoryAsync(Guid chequeId, CancellationToken cancellationToken = default) =>
        _cheques.GetEventsAsync(chequeId, cancellationToken);

    public async Task<Cheque> GetAsync(Guid chequeId, CancellationToken cancellationToken = default) =>
        await _cheques.GetAsync(chequeId, cancellationToken) ?? throw new DomainException(ErrorCodes.ChequeNotFound, "Cheque not found.");

    // ------------------------------------------------------------------ cheque books

    public Task<Guid> CreateBookAsync(Guid companyId, Guid bankAccountId, long firstNumber, int leafCount, string? title, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync(async ct =>
        {
            var bank = await RequireActiveBankAsync(companyId, bankAccountId, ct);
            var book = ChequeBook.Create(companyId, bank.Id, firstNumber, leafCount, title);
            await _books.AddAsync(book, ct);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, "chequebook.create", nameof(ChequeBook), book.Id, null, string.Create(CultureInfo.InvariantCulture, $"bank={bank.Title};from={firstNumber};count={leafCount}")),
                ct);
            return book.Id;
        }, cancellationToken);

    public Task VoidLeafAsync(Guid bookId, long number, string user, CancellationToken cancellationToken = default) =>
        _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var book = await RequireBookAsync(bookId, ct);
            var used = (await _cheques.ListByBookAsync(bookId, ct)).Any(c => long.Parse(c.Number, CultureInfo.InvariantCulture) == number);
            if (used)
            {
                throw new DomainException(ErrorCodes.ChequeLeafUsed, "The leaf is already used.", ("number", Digits(number.ToString(CultureInfo.InvariantCulture))));
            }

            book.VoidLeaf(number);
            await _audit.AppendAsync(
                AuditFactory.Create(_clock, user, "chequebook.void_leaf", nameof(ChequeBook), book.Id, null, "leaf=" + number.ToString(CultureInfo.InvariantCulture)),
                ct);
            return true;
        }, cancellationToken);

    public async Task<IReadOnlyList<ChequeBookListItem>> ListBooksAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        var books = await _books.ListAsync(companyId, cancellationToken);
        var banks = await _banks.GetManyAsync(books.Select(b => b.BankAccountId).Distinct(), cancellationToken);
        var result = new List<ChequeBookListItem>();
        foreach (var book in books.OrderBy(b => b.FirstNumber))
        {
            var leaves = await GetLeavesAsync(book, cancellationToken);
            result.Add(new ChequeBookListItem(
                book.Id, book.BankAccountId, banks.TryGetValue(book.BankAccountId, out var bank) ? bank.Title : string.Empty, book.Title,
                book.FirstNumber, book.LastNumber, book.LeafCount,
                leaves.Count(l => l.State == LeafState.Used), leaves.Count(l => l.State == LeafState.Void), leaves.Count(l => l.State == LeafState.Free), book.IsActive));
        }

        return result;
    }

    public async Task<IReadOnlyList<ChequeLeaf>> GetLeavesAsync(Guid bookId, CancellationToken cancellationToken = default) =>
        await GetLeavesAsync(await RequireBookAsync(bookId, cancellationToken), cancellationToken);

    // ------------------------------------------------------------------ used by the invoice service

    /// <summary>Checks a cheque that will be recorded as part of an invoice payment (the invoice posts the accounting document itself).</summary>
    internal async Task PrepareForInvoiceAsync(Cheque cheque, CancellationToken cancellationToken)
    {
        if (cheque.Direction == ChequeDirection.Issued && cheque.BankAccountId.HasValue)
        {
            var bank = await RequireBankAsync(cheque.BankAccountId.Value, cancellationToken);
            await EnsureLeafAvailableAsync(cheque, bank, cancellationToken);
        }

        await EnsureUniqueAsync(cheque, cancellationToken);
    }

    internal async Task RegisterForInvoiceAsync(Cheque cheque, DateOnly date, Guid journalEntryId, string user, CancellationToken cancellationToken)
    {
        cheque.LinkJournal(journalEntryId);
        await _cheques.AddAsync(cheque, cancellationToken);
        await AddEventAsync(cheque, date, null, journalEntryId, "ثبت همراه فاکتور", user, cancellationToken);
        await AuditAsync(user, cheque.Direction == ChequeDirection.Received ? "cheque.receive" : "cheque.issue", cheque, cancellationToken);
    }

    /// <summary>Voids the cheques of a cancelled invoice (its journal is reversed by the invoice itself). Refuses when one has already moved on.</summary>
    internal async Task CancelForInvoiceAsync(Guid invoiceId, DateOnly date, string user, CancellationToken cancellationToken)
    {
        var cheques = await _cheques.ListByInvoiceAsync(invoiceId, cancellationToken);
        foreach (var cheque in cheques)
        {
            if (cheque.Status is not (ChequeStatus.InHand or ChequeStatus.Issued))
            {
                throw new DomainException(
                    ErrorCodes.InvoiceChequeInUse,
                    "A cheque of the invoice is no longer in its initial status.",
                    ("number", Digits(cheque.Number)));
            }
        }

        foreach (var cheque in cheques)
        {
            var from = cheque.Status;
            cheque.Cancel();
            await AddEventAsync(cheque, date, from, null, "باطل شد (ابطال فاکتور)", user, cancellationToken);
        }
    }

    // ------------------------------------------------------------------ helpers

    private async Task StepAsync(Guid chequeId, string user, CancellationToken cancellationToken, Func<Cheque, CancellationToken, Task> step) =>
        await _unitOfWork.ExecuteAsync<bool>(async ct =>
        {
            var cheque = await _cheques.GetAsync(chequeId, ct) ?? throw new DomainException(ErrorCodes.ChequeNotFound, "Cheque not found.");
            await step(cheque, ct);
            await AuditAsync(user, "cheque." + cheque.Status.ToString().ToLowerInvariant(), cheque, ct);
            return true;
        }, cancellationToken);

    private Task<(Guid Id, long Number)> PostAsync(Guid companyId, DateOnly date, string description, string user, params JournalLineDraft[] lines) =>
        _journals.CreatePostedInTransactionAsync(
            new CreateJournalCommand(companyId, date, JournalEntryType.Automatic, description, null, lines, user),
            CancellationToken.None);

    private async Task AddEventAsync(Cheque cheque, DateOnly date, ChequeStatus? from, Guid? journalId, string note, string user, CancellationToken ct) =>
        await _cheques.AddEventAsync(ChequeEvent.Create(cheque.Id, date, from, cheque.Status, journalId, note, user, _clock.UtcNow), ct);

    private async Task AuditAsync(string user, string action, Cheque cheque, CancellationToken ct) =>
        await _audit.AppendAsync(
            AuditFactory.Create(_clock, user, action, nameof(Cheque), cheque.Id, null,
                string.Create(CultureInfo.InvariantCulture, $"number={cheque.Number};amount={cheque.AmountMinor};status={cheque.Status}")),
            ct);

    private async Task EnsureUniqueAsync(Cheque cheque, CancellationToken ct)
    {
        if (await _cheques.ExistsAsync(cheque.CompanyId, cheque.Direction, cheque.BankName, cheque.Number, ct))
        {
            throw new DomainException(ErrorCodes.ChequeDuplicate, "The cheque is already recorded.", ("number", Digits(cheque.Number)));
        }
    }

    private async Task EnsureLeafAvailableAsync(Cheque cheque, BankAccount bank, CancellationToken ct)
    {
        if (cheque.ChequeBookId is not { } bookId)
        {
            return;
        }

        var book = await RequireBookAsync(bookId, ct);
        var number = long.Parse(cheque.Number, CultureInfo.InvariantCulture);
        if (book.BankAccountId != bank.Id || !book.Contains(number))
        {
            throw new DomainException(ErrorCodes.ChequeLeafOutOfRange, "The number is outside the book.", ("number", Digits(cheque.Number)));
        }

        if (book.IsVoid(number) || (await _cheques.ListByBookAsync(bookId, ct)).Any(c => c.Number == cheque.Number))
        {
            throw new DomainException(ErrorCodes.ChequeLeafUsed, "The leaf is already used.", ("number", Digits(cheque.Number)));
        }
    }

    private async Task<IReadOnlyList<ChequeLeaf>> GetLeavesAsync(ChequeBook book, CancellationToken ct)
    {
        var used = (await _cheques.ListByBookAsync(book.Id, ct)).ToDictionary(c => long.Parse(c.Number, CultureInfo.InvariantCulture), c => c.Id);
        var voided = book.VoidNumbers();
        var leaves = new List<ChequeLeaf>();
        for (var number = book.FirstNumber; number <= book.LastNumber; number++)
        {
            if (used.TryGetValue(number, out var chequeId))
            {
                leaves.Add(new ChequeLeaf(number, LeafState.Used, chequeId));
            }
            else
            {
                leaves.Add(new ChequeLeaf(number, voided.Contains(number) ? LeafState.Void : LeafState.Free, null));
            }
        }

        return leaves;
    }

    private async Task<ChequeBook> RequireBookAsync(Guid id, CancellationToken ct) =>
        await _books.GetAsync(id, ct) ?? throw new DomainException(ErrorCodes.ChequeBookNotFound, "Cheque book not found.");

    private async Task<Party> RequirePartyAsync(Guid id, CancellationToken ct) =>
        await _parties.GetAsync(id, ct) ?? throw new DomainException(ErrorCodes.PartyNotFound, "Party not found.");

    private async Task<Party> RequireActivePartyAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        var party = await RequirePartyAsync(id, ct);
        if (party.CompanyId != companyId)
        {
            throw new DomainException(ErrorCodes.PartyNotFound, "Party not found.");
        }

        if (!party.IsActive)
        {
            throw new DomainException(ErrorCodes.PartyInactive, "The party is inactive.", ("party", party.Name));
        }

        return party;
    }

    private async Task<BankAccount> RequireBankAsync(Guid id, CancellationToken ct) =>
        await _banks.GetAsync(id, ct) ?? throw new DomainException(ErrorCodes.BankNotFound, "Bank account not found.");

    private async Task<BankAccount> RequireActiveBankAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        var bank = await RequireBankAsync(id, ct);
        if (bank.CompanyId != companyId)
        {
            throw new DomainException(ErrorCodes.BankNotFound, "Bank account not found.");
        }

        if (!bank.IsActive)
        {
            throw new DomainException(ErrorCodes.BankInactive, "The bank account is inactive.", ("bank", bank.Title));
        }

        return bank;
    }

    private static bool IsOpen(Cheque cheque) => cheque.Status is ChequeStatus.InHand or ChequeStatus.Deposited or ChequeStatus.Issued;

    private static string Digits(string text) => PersianText.ToPersianDigits(text);
}
