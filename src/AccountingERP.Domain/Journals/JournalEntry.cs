using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Journals;

/// <summary>
/// A double-entry accounting document (سند حسابداری). Invariants:
/// a posted entry has at least two lines, total debit equals total credit, a document number, and is never edited;
/// corrections are made with a reversal entry.
/// </summary>
public sealed class JournalEntry
{
    private readonly List<JournalLine> _lines = new();

    private JournalEntry()
    {
        Description = string.Empty;
        CreatedBy = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid FiscalYearId { get; private set; }

    /// <summary>Sequential document number, assigned when the entry is posted.</summary>
    public long? Number { get; private set; }

    public DateOnly Date { get; private set; }

    public JournalEntryType Type { get; private set; }

    public string Description { get; private set; }

    public string? Reference { get; private set; }

    public DocumentState State { get; private set; }

    /// <summary>Decimals allowed by the base currency (0 for IRR); max 2.</summary>
    public int AmountDecimals { get; private set; }

    public Guid? ReversalOfId { get; private set; }

    public Guid? ReversedById { get; private set; }

    public string CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public string? PostedBy { get; private set; }

    public DateTimeOffset? PostedAt { get; private set; }

    public string? CancelledBy { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public string? CancelReason { get; private set; }

    /// <summary>Optimistic concurrency token, incremented on every change.</summary>
    public long Version { get; private set; }

    public IReadOnlyList<JournalLine> Lines => _lines;

    public long TotalDebitMinor => SumMinor(line => line.DebitMinor);

    public long TotalCreditMinor => SumMinor(line => line.CreditMinor);

    public decimal TotalDebit => AmountStorage.FromMinor(TotalDebitMinor);

    public decimal TotalCredit => AmountStorage.FromMinor(TotalCreditMinor);

    public bool IsBalanced => _lines.Count > 0 && TotalDebitMinor == TotalCreditMinor;

    public static JournalEntry CreateDraft(
        Guid companyId,
        Guid fiscalYearId,
        DateOnly date,
        JournalEntryType type,
        string description,
        string? reference,
        string createdBy,
        DateTimeOffset now,
        int amountDecimals = 0,
        Guid? id = null)
    {
        if (amountDecimals < 0 || amountDecimals > AmountStorage.MaxDecimals)
        {
            throw new ArgumentOutOfRangeException(nameof(amountDecimals));
        }

        if (string.IsNullOrWhiteSpace(createdBy))
        {
            throw new ArgumentException("createdBy is required.", nameof(createdBy));
        }

        return new JournalEntry
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            FiscalYearId = fiscalYearId,
            Date = date,
            Type = type,
            Description = NormalizeDescription(description),
            Reference = CleanReference(reference),
            State = DocumentState.Draft,
            AmountDecimals = amountDecimals,
            CreatedBy = createdBy.Trim(),
            CreatedAt = now,
            Version = 1
        };
    }

    public void UpdateHeader(DateOnly date, string description, string? reference)
    {
        EnsureEditable();
        Description = NormalizeDescription(description);
        Date = date;
        Reference = CleanReference(reference);
        Touch();
    }

    public JournalLine AddLine(JournalLineDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureEditable();
        var line = JournalLine.Create(Id, _lines.Count + 1, draft, AmountDecimals);
        _lines.Add(line);
        Touch();
        return line;
    }

    /// <summary>Adds lines one by one; if one is invalid the lines before it stay (use inside a transaction).</summary>
    public void AddLines(IEnumerable<JournalLineDraft> drafts)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        foreach (var draft in drafts)
        {
            AddLine(draft);
        }
    }

    /// <summary>Throws a <see cref="DomainException"/> when the entry cannot be posted as it is.</summary>
    public void ValidateForPosting()
    {
        if (_lines.Count < 2)
        {
            throw new DomainException(ErrorCodes.JournalMinLines, "A journal entry needs at least two lines.");
        }

        var debit = TotalDebitMinor;
        var credit = TotalCreditMinor;
        if (debit != credit)
        {
            throw new DomainException(
                ErrorCodes.JournalUnbalanced,
                $"Unbalanced entry: debit {debit} credit {credit} (minor units).",
                ("debit", AmountStorage.FromMinor(debit)),
                ("credit", AmountStorage.FromMinor(credit)));
        }
    }

    public void Approve(string approvedBy, DateTimeOffset now)
    {
        ValidateForPosting();
        TransitionTo(DocumentState.Approved);
        ApprovedBy = approvedBy;
        ApprovedAt = now;
        Touch();
    }

    public void ReturnToDraft()
    {
        TransitionTo(DocumentState.Draft);
        ApprovedBy = null;
        ApprovedAt = null;
        Touch();
    }

    /// <summary>
    /// Checks that the entry can be posted right now (state and balance) without changing it.
    /// Services call this before consuming a document number.
    /// </summary>
    public void EnsureCanPost()
    {
        if (State == DocumentState.Locked)
        {
            throw new DomainException(ErrorCodes.JournalLocked, "The journal entry is locked.");
        }

        if (State is not (DocumentState.Draft or DocumentState.Approved))
        {
            throw new DomainException(
                ErrorCodes.JournalInvalidTransition,
                $"Cannot change state from {State} to {DocumentState.Posted}.",
                ("from", State),
                ("to", DocumentState.Posted));
        }

        ValidateForPosting();
    }

    public void Post(long number, string postedBy, DateTimeOffset now)
    {
        if (number <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(number));
        }

        EnsureCanPost();
        TransitionTo(DocumentState.Posted);
        Number = number;
        PostedBy = postedBy;
        PostedAt = now;
        Touch();
    }

    /// <summary>
    /// Builds the draft of a reversing entry (debit and credit swapped on every line).
    /// The service posts it and then calls <see cref="MarkReversed"/> on this entry.
    /// </summary>
    public JournalEntry CreateReversal(
        Guid reversalFiscalYearId,
        DateOnly date,
        string description,
        string createdBy,
        DateTimeOffset now,
        Guid? id = null)
    {
        if (State == DocumentState.Locked)
        {
            throw new DomainException(ErrorCodes.JournalLocked, "The journal entry is locked.");
        }

        if (State != DocumentState.Posted)
        {
            throw new DomainException(
                ErrorCodes.JournalOnlyPostedReversible,
                "Only posted journal entries can be reversed.",
                ("state", State));
        }

        var reversal = CreateDraft(
            CompanyId,
            reversalFiscalYearId,
            date,
            JournalEntryType.Reversal,
            description,
            Reference,
            createdBy,
            now,
            AmountDecimals,
            id);
        reversal.ReversalOfId = Id;
        foreach (var line in _lines)
        {
            reversal.AddLine(new JournalLineDraft(
                line.AccountId,
                line.Credit,
                line.Debit,
                line.DetailAccountId,
                line.Description,
                line.CostCenterId,
                line.ProjectId,
                line.BranchId,
                line.CurrencyCode,
                line.ForeignAmount,
                line.ExchangeRate));
        }

        return reversal;
    }

    public void MarkReversed(Guid reversalEntryId)
    {
        TransitionTo(DocumentState.Reversed);
        ReversedById = reversalEntryId;
        Touch();
    }

    public void Cancel(string cancelledBy, string reason, DateTimeOffset now)
    {
        var cleanReason = PersianText.NormalizeLetters(reason).Trim();
        if (cleanReason.Length == 0)
        {
            throw new DomainException(ErrorCodes.JournalCancelReasonRequired, "A cancellation reason is required.");
        }

        TransitionTo(DocumentState.Cancelled);
        CancelledBy = cancelledBy;
        CancelledAt = now;
        CancelReason = cleanReason;
        Touch();
    }

    public void Lock()
    {
        TransitionTo(DocumentState.Locked);
        Touch();
    }

    public void Unlock()
    {
        if (State != DocumentState.Locked)
        {
            throw new DomainException(
                ErrorCodes.JournalInvalidTransition,
                $"Only a locked entry can be unlocked (state is {State}).",
                ("from", State),
                ("to", DocumentState.Posted));
        }

        TransitionTo(DocumentState.Posted);
        Touch();
    }

    private void TransitionTo(DocumentState target)
    {
        if (State == DocumentState.Locked && target != DocumentState.Posted)
        {
            throw new DomainException(ErrorCodes.JournalLocked, "The journal entry is locked.");
        }

        if (!DocumentStateMachine.CanTransition(State, target))
        {
            throw new DomainException(
                ErrorCodes.JournalInvalidTransition,
                $"Cannot change state from {State} to {target}.",
                ("from", State),
                ("to", target));
        }

        State = target;
    }

    private void EnsureEditable()
    {
        if (State != DocumentState.Draft)
        {
            throw new DomainException(
                ErrorCodes.JournalNotEditable,
                $"A journal entry in state {State} cannot be edited.",
                ("state", State));
        }
    }

    private void Touch() => Version++;

    private long SumMinor(Func<JournalLine, long> selector)
    {
        try
        {
            long total = 0;
            foreach (var line in _lines)
            {
                total = checked(total + selector(line));
            }

            return total;
        }
        catch (OverflowException)
        {
            throw new DomainException(ErrorCodes.JournalAmountTooLarge, "Journal totals exceed the supported range.");
        }
    }

    private static string NormalizeDescription(string? description)
    {
        var cleaned = PersianText.NormalizeLetters(description).Trim();
        if (cleaned.Length == 0)
        {
            throw new DomainException(ErrorCodes.JournalDescriptionRequired, "Journal description is required.");
        }

        return cleaned;
    }

    private static string? CleanReference(string? reference)
    {
        var cleaned = PersianText.NormalizeLetters(reference).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
