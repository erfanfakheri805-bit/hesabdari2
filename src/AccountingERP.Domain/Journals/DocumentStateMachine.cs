namespace AccountingERP.Domain.Journals;

/// <summary>
/// Allowed document state changes. The same table is enforced inside SQLite by
/// database/sqlite-guards.sql (trigger trg_journal_entries_state_machine).
/// </summary>
public static class DocumentStateMachine
{
    private static readonly Dictionary<DocumentState, DocumentState[]> Allowed = new()
    {
        [DocumentState.Draft] = new[] { DocumentState.Approved, DocumentState.Posted, DocumentState.Cancelled },
        [DocumentState.Approved] = new[] { DocumentState.Draft, DocumentState.Posted, DocumentState.Cancelled },
        [DocumentState.Posted] = new[] { DocumentState.Reversed, DocumentState.Locked },
        [DocumentState.Locked] = new[] { DocumentState.Posted },
        [DocumentState.Reversed] = Array.Empty<DocumentState>(),
        [DocumentState.Cancelled] = Array.Empty<DocumentState>()
    };

    public static bool CanTransition(DocumentState from, DocumentState to) =>
        Allowed.TryGetValue(from, out var targets) && Array.IndexOf(targets, to) >= 0;

    /// <summary>True for states whose lines count in ledgers and reports.</summary>
    public static bool AffectsBooks(this DocumentState state) =>
        state is DocumentState.Posted or DocumentState.Reversed or DocumentState.Locked;
}
