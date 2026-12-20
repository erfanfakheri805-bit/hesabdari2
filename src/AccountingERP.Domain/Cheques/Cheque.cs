using AccountingERP.Domain.Common;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.Cheques;

public enum ChequeDirection
{
    /// <summary>A cheque somebody gave us (چک دریافتی).</summary>
    Received = 1,

    /// <summary>A cheque we wrote to somebody (چک پرداختی).</summary>
    Issued = 2
}

public enum ChequeStatus
{
    InHand = 1,
    Deposited = 2,
    Collected = 3,
    Bounced = 4,
    Endorsed = 5,
    Cancelled = 9,
    Issued = 11,
    Passed = 12,
    Returned = 13
}

/// <summary>
/// A cheque, received or issued, with its life cycle. Received: in hand, then deposited at the bank, then collected or bounced
/// (or passed on to a supplier). Issued: given to the payee, then passed by the bank or returned.
/// A guarantee cheque (چک تضمینی) is only recorded and never touches the books.
/// </summary>
public sealed class Cheque
{
    private Cheque()
    {
        Number = string.Empty;
        BankName = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public ChequeDirection Direction { get; private set; }

    public string Number { get; private set; }

    public string? SayadId { get; private set; }

    public string BankName { get; private set; }

    public string? Branch { get; private set; }

    public string? AccountNumber { get; private set; }

    public string? OwnerName { get; private set; }

    /// <summary>Who gave us the cheque (received) or who we gave it to (issued).</summary>
    public Guid PartyId { get; private set; }

    public long AmountMinor { get; private set; }

    public DateOnly IssueDate { get; private set; }

    public DateOnly DueDate { get; private set; }

    public ChequeStatus Status { get; private set; }

    /// <summary>Issued: the account the cheque is drawn on. Received: the account it was deposited into.</summary>
    public Guid? BankAccountId { get; private set; }

    public Guid? EndorsedToPartyId { get; private set; }

    public Guid? ChequeBookId { get; private set; }

    /// <summary>Set when the cheque was part of the payment of an invoice (the invoice then owns its accounting document).</summary>
    public Guid? InvoiceId { get; private set; }

    public bool IsGuarantee { get; private set; }

    public string? Description { get; private set; }

    public Guid? JournalEntryId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public long Version { get; private set; }

    public decimal Amount => AmountStorage.FromMinor(AmountMinor);

    public static Cheque CreateReceived(
        Guid companyId,
        string number,
        string bankName,
        Guid partyId,
        decimal amount,
        DateOnly issueDate,
        DateOnly dueDate,
        string user,
        DateTimeOffset now,
        string? branch = null,
        string? ownerName = null,
        string? accountNumber = null,
        string? sayadId = null,
        bool isGuarantee = false,
        string? description = null,
        Guid? invoiceId = null,
        Guid? id = null) =>
        Build(companyId, ChequeDirection.Received, number, bankName, partyId, amount, issueDate, dueDate, user, now, branch, ownerName, accountNumber, sayadId, isGuarantee, description, null, null, invoiceId, id);

    public static Cheque CreateIssued(
        Guid companyId,
        string number,
        string bankName,
        Guid bankAccountId,
        Guid partyId,
        decimal amount,
        DateOnly issueDate,
        DateOnly dueDate,
        string user,
        DateTimeOffset now,
        string? sayadId = null,
        bool isGuarantee = false,
        string? description = null,
        Guid? chequeBookId = null,
        Guid? invoiceId = null,
        Guid? id = null) =>
        Build(companyId, ChequeDirection.Issued, number, bankName, partyId, amount, issueDate, dueDate, user, now, null, null, null, sayadId, isGuarantee, description, bankAccountId, chequeBookId, invoiceId, id);

    public void LinkJournal(Guid journalEntryId) => JournalEntryId = journalEntryId;

    /// <summary>Received cheque goes to the bank for collection.</summary>
    public void Deposit(Guid bankAccountId)
    {
        Require(Direction == ChequeDirection.Received && !IsGuarantee && Status == ChequeStatus.InHand);
        Status = ChequeStatus.Deposited;
        BankAccountId = bankAccountId;
        Version++;
    }

    /// <summary>The money arrived. A cheque collected straight from the hand needs the bank account it was paid into.</summary>
    public void Collect(Guid? bankAccountId)
    {
        Require(Direction == ChequeDirection.Received && !IsGuarantee && Status is ChequeStatus.InHand or ChequeStatus.Deposited);
        var bank = bankAccountId ?? BankAccountId;
        if (bank is null)
        {
            throw new DomainException(ErrorCodes.ChequeBankAccountRequired, "A bank account is required.");
        }

        Status = ChequeStatus.Collected;
        BankAccountId = bank;
        Version++;
    }

    public void Bounce()
    {
        Require(Direction == ChequeDirection.Received && !IsGuarantee && Status is ChequeStatus.InHand or ChequeStatus.Deposited);
        Status = ChequeStatus.Bounced;
        Version++;
    }

    /// <summary>Passes a received cheque to a supplier as payment.</summary>
    public void Endorse(Guid toPartyId)
    {
        Require(Direction == ChequeDirection.Received && !IsGuarantee && Status == ChequeStatus.InHand);
        if (toPartyId == PartyId)
        {
            throw new DomainException(ErrorCodes.ChequeEndorseSameParty, "A cheque cannot be endorsed back to its giver.");
        }

        Status = ChequeStatus.Endorsed;
        EndorsedToPartyId = toPartyId;
        Version++;
    }

    /// <summary>The bank paid an issued cheque.</summary>
    public void Pass()
    {
        Require(Direction == ChequeDirection.Issued && !IsGuarantee && Status == ChequeStatus.Issued);
        Status = ChequeStatus.Passed;
        Version++;
    }

    /// <summary>An issued cheque (or a guarantee cheque of either direction) comes back.</summary>
    public void Return()
    {
        Require(IsGuarantee ? Status is ChequeStatus.InHand or ChequeStatus.Issued : (Direction == ChequeDirection.Issued && Status == ChequeStatus.Issued));
        Status = ChequeStatus.Returned;
        Version++;
    }

    /// <summary>Voids a cheque that has not moved yet.</summary>
    public void Cancel()
    {
        Require(Status is ChequeStatus.InHand or ChequeStatus.Issued);
        Status = ChequeStatus.Cancelled;
        Version++;
    }

    private void Require(bool allowed)
    {
        if (!allowed)
        {
            throw new DomainException(ErrorCodes.ChequeStatusInvalid, "The operation is not allowed in this status.", ("status", Status));
        }
    }

    private static Cheque Build(
        Guid companyId,
        ChequeDirection direction,
        string number,
        string bankName,
        Guid partyId,
        decimal amount,
        DateOnly issueDate,
        DateOnly dueDate,
        string user,
        DateTimeOffset now,
        string? branch,
        string? ownerName,
        string? accountNumber,
        string? sayadId,
        bool isGuarantee,
        string? description,
        Guid? bankAccountId,
        Guid? chequeBookId,
        Guid? invoiceId,
        Guid? id)
    {
        var digits = PersianText.ToLatinDigits(number).Trim();
        if (digits.Length == 0 || digits.Length > 20 || !digits.All(char.IsAsciiDigit))
        {
            throw new DomainException(ErrorCodes.ChequeNumberInvalid, "The cheque number is invalid.");
        }

        var bank = PersianText.NormalizeLetters(bankName).Trim();
        if (bank.Length == 0 || bank.Length > 100)
        {
            throw new DomainException(ErrorCodes.ChequeBankRequired, "The bank name is required.");
        }

        if (amount <= 0m || amount > AmountStorage.MaxAbsAmount || decimal.Round(amount, 0) != amount)
        {
            throw new DomainException(ErrorCodes.ChequeAmountInvalid, "The amount must be positive.");
        }

        var sayad = PersianText.ToLatinDigits(sayadId).Trim();
        if (sayad.Length > 0 && (sayad.Length != 16 || !sayad.All(char.IsAsciiDigit)))
        {
            throw new DomainException(ErrorCodes.ChequeSayadInvalid, "The Sayad id must have 16 digits.");
        }

        return new Cheque
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            Direction = direction,
            Number = digits,
            SayadId = sayad.Length == 0 ? null : sayad,
            BankName = bank,
            Branch = Clean(branch, 100),
            AccountNumber = Clean(PersianText.ToLatinDigits(accountNumber), 30),
            OwnerName = Clean(ownerName, 100),
            PartyId = partyId,
            AmountMinor = AmountStorage.ToMinor(amount),
            IssueDate = issueDate,
            DueDate = dueDate,
            Status = direction == ChequeDirection.Received ? ChequeStatus.InHand : ChequeStatus.Issued,
            BankAccountId = bankAccountId,
            ChequeBookId = chequeBookId,
            InvoiceId = invoiceId,
            IsGuarantee = isGuarantee,
            Description = Clean(description, 500),
            CreatedAt = now,
            CreatedBy = user,
            Version = 1
        };
    }

    private static string? Clean(string? text, int max)
    {
        var cleaned = PersianText.NormalizeLetters(text).Trim();
        return cleaned.Length == 0 ? null : (cleaned.Length > max ? cleaned.Substring(0, max) : cleaned);
    }
}

/// <summary>One step in the life of a cheque (kept for the history screen and the audit trail).</summary>
public sealed class ChequeEvent
{
    private ChequeEvent()
    {
    }

    public Guid Id { get; private set; }

    public Guid ChequeId { get; private set; }

    public DateOnly Date { get; private set; }

    public ChequeStatus? FromStatus { get; private set; }

    public ChequeStatus ToStatus { get; private set; }

    public Guid? JournalEntryId { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public static ChequeEvent Create(
        Guid chequeId,
        DateOnly date,
        ChequeStatus? from,
        ChequeStatus to,
        Guid? journalEntryId,
        string? note,
        string user,
        DateTimeOffset now) =>
        new()
        {
            Id = Ids.New(),
            ChequeId = chequeId,
            Date = date,
            FromStatus = from,
            ToStatus = to,
            JournalEntryId = journalEntryId,
            Note = note,
            CreatedAt = now,
            CreatedBy = user
        };
}

/// <summary>A book of cheque leaves from one bank account: consecutive numbers, some of which may be spoiled.</summary>
public sealed class ChequeBook
{
    private ChequeBook()
    {
        VoidedLeaves = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public Guid BankAccountId { get; private set; }

    public string? Title { get; private set; }

    public long FirstNumber { get; private set; }

    public int LeafCount { get; private set; }

    /// <summary>Numbers of spoiled leaves, comma separated.</summary>
    public string VoidedLeaves { get; private set; }

    public bool IsActive { get; private set; }

    public long Version { get; private set; }

    public long LastNumber => FirstNumber + LeafCount - 1;

    public static ChequeBook Create(Guid companyId, Guid bankAccountId, long firstNumber, int leafCount, string? title = null, Guid? id = null)
    {
        if (firstNumber <= 0 || leafCount < 1 || leafCount > 100)
        {
            throw new DomainException(ErrorCodes.ChequeBookInvalid, "The cheque book is invalid.");
        }

        var cleaned = PersianText.NormalizeLetters(title).Trim();
        return new ChequeBook
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            BankAccountId = bankAccountId,
            FirstNumber = firstNumber,
            LeafCount = leafCount,
            Title = cleaned.Length == 0 ? null : (cleaned.Length > 100 ? cleaned.Substring(0, 100) : cleaned),
            IsActive = true,
            Version = 1
        };
    }

    public bool Contains(long number) => number >= FirstNumber && number <= LastNumber;

    public IReadOnlySet<long> VoidNumbers() =>
        VoidedLeaves.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => long.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1)
            .Where(n => n > 0)
            .ToHashSet();

    public bool IsVoid(long number) => VoidNumbers().Contains(number);

    public void VoidLeaf(long number)
    {
        if (!Contains(number))
        {
            throw new DomainException(ErrorCodes.ChequeLeafOutOfRange, "The leaf is outside the book.", ("number", PersianText.ToPersianDigits(number.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }

        var set = VoidNumbers().ToHashSet();
        set.Add(number);
        VoidedLeaves = string.Join(",", set.OrderBy(n => n));
        Version++;
    }

    public void SetActive(bool active)
    {
        IsActive = active;
        Version++;
    }
}
