-- AccountingERP: SQLite integrity guards.
--
-- Applied idempotently after the schema exists (AccountingDatabaseInitializer embeds this file).
-- They enforce inside the database what the domain model already enforces in code, so that a bug,
-- a manual SQL edit or an import script cannot corrupt posted financial data.
-- Every message starts with "AERP:" so that logs and tests can recognise a guard violation.
-- Table and column names must match the EF Core model (src/AccountingERP.Infrastructure/Persistence).

-- 1. Journal entries are always created as drafts, so every posted entry has passed the balance check (2).
CREATE TRIGGER IF NOT EXISTS trg_journal_entries_insert_as_draft
BEFORE INSERT ON JournalEntries
WHEN NEW.State <> 'Draft'
BEGIN
    SELECT RAISE(ABORT, 'AERP: journal entries must be created as drafts.');
END;

-- 2. Posting needs a document number, at least two lines and equal debit and credit totals.
CREATE TRIGGER IF NOT EXISTS trg_journal_entries_post_requires_balance
BEFORE UPDATE OF State ON JournalEntries
WHEN NEW.State = 'Posted' AND OLD.State IN ('Draft', 'Approved')
BEGIN
    SELECT RAISE(ABORT, 'AERP: posting needs a document number, at least two lines and equal debit and credit totals.')
    WHERE NEW.Number IS NULL
       OR (SELECT COUNT(*) FROM JournalLines WHERE JournalEntryId = NEW.Id) < 2
       OR (SELECT COALESCE(SUM(DebitMinor), 0) FROM JournalLines WHERE JournalEntryId = NEW.Id)
          <> (SELECT COALESCE(SUM(CreditMinor), 0) FROM JournalLines WHERE JournalEntryId = NEW.Id);
END;

-- 3. Only the state transitions of the document state machine are possible.
CREATE TRIGGER IF NOT EXISTS trg_journal_entries_state_machine
BEFORE UPDATE OF State ON JournalEntries
WHEN (OLD.State = 'Posted' AND NEW.State NOT IN ('Posted', 'Reversed', 'Locked'))
  OR (OLD.State = 'Locked' AND NEW.State NOT IN ('Locked', 'Posted'))
  OR (OLD.State IN ('Reversed', 'Cancelled') AND NEW.State <> OLD.State)
  OR (OLD.State IN ('Draft', 'Approved') AND NEW.State NOT IN ('Draft', 'Approved', 'Posted', 'Cancelled'))
BEGIN
    SELECT RAISE(ABORT, 'AERP: invalid journal state transition.');
END;

-- 4. After posting, the header never changes (only state, version and the one-time reversal link may change).
CREATE TRIGGER IF NOT EXISTS trg_journal_entries_header_immutable
BEFORE UPDATE ON JournalEntries
WHEN OLD.State IN ('Posted', 'Reversed', 'Locked')
 AND (NEW.CompanyId IS NOT OLD.CompanyId
   OR NEW.FiscalYearId IS NOT OLD.FiscalYearId
   OR NEW.Number IS NOT OLD.Number
   OR NEW.Date IS NOT OLD.Date
   OR NEW.Type IS NOT OLD.Type
   OR NEW.Description IS NOT OLD.Description
   OR NEW.Reference IS NOT OLD.Reference
   OR NEW.AmountDecimals IS NOT OLD.AmountDecimals
   OR NEW.ReversalOfId IS NOT OLD.ReversalOfId
   OR (OLD.ReversedById IS NOT NULL AND NEW.ReversedById IS NOT OLD.ReversedById))
BEGIN
    SELECT RAISE(ABORT, 'AERP: a posted journal entry cannot be edited; reverse it instead.');
END;

-- 5. Only drafts can be deleted (cancelled, posted, reversed and locked entries stay forever).
CREATE TRIGGER IF NOT EXISTS trg_journal_entries_no_delete
BEFORE DELETE ON JournalEntries
WHEN OLD.State <> 'Draft'
BEGIN
    SELECT RAISE(ABORT, 'AERP: only draft journal entries can be deleted.');
END;

-- 6. Lines can be added, changed or removed only while their entry is a draft.
CREATE TRIGGER IF NOT EXISTS trg_journal_lines_insert_only_draft
BEFORE INSERT ON JournalLines
WHEN (SELECT State FROM JournalEntries WHERE Id = NEW.JournalEntryId) IS NOT 'Draft'
BEGIN
    SELECT RAISE(ABORT, 'AERP: lines can only be added to a draft journal entry.');
END;

CREATE TRIGGER IF NOT EXISTS trg_journal_lines_update_only_draft
BEFORE UPDATE ON JournalLines
WHEN (SELECT State FROM JournalEntries WHERE Id = OLD.JournalEntryId) IS NOT 'Draft'
BEGIN
    SELECT RAISE(ABORT, 'AERP: lines of a posted journal entry are immutable.');
END;

CREATE TRIGGER IF NOT EXISTS trg_journal_lines_delete_only_draft
BEFORE DELETE ON JournalLines
WHEN (SELECT State FROM JournalEntries WHERE Id = OLD.JournalEntryId) IS NOT 'Draft'
BEGIN
    SELECT RAISE(ABORT, 'AERP: lines of a posted journal entry are immutable.');
END;

-- 7. The audit trail is append-only.
CREATE TRIGGER IF NOT EXISTS trg_audit_entries_no_update
BEFORE UPDATE ON AuditEntries
BEGIN
    SELECT RAISE(ABORT, 'AERP: the audit trail is append-only.');
END;

CREATE TRIGGER IF NOT EXISTS trg_audit_entries_no_delete
BEFORE DELETE ON AuditEntries
BEGIN
    SELECT RAISE(ABORT, 'AERP: the audit trail is append-only.');
END;

-- 8. Document numbers never go backwards.
CREATE TRIGGER IF NOT EXISTS trg_number_sequences_monotonic
BEFORE UPDATE OF LastNumber ON NumberSequences
WHEN NEW.LastNumber < OLD.LastNumber
BEGIN
    SELECT RAISE(ABORT, 'AERP: document numbers cannot go backwards.');
END;
