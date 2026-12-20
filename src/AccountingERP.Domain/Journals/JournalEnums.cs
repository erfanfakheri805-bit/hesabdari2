namespace AccountingERP.Domain.Journals;

public enum DocumentState
{
    Draft = 1,
    Approved = 2,
    Posted = 3,
    Reversed = 4,
    Cancelled = 5,
    Locked = 6
}

public enum JournalEntryType
{
    General = 1,
    Opening = 2,
    Closing = 3,
    Adjustment = 4,
    Automatic = 5,
    Reversal = 6
}
