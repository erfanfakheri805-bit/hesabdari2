# Accounting rules implemented in the core

Where possible every rule is enforced twice: in the domain model (which produces a clear Persian message) and,
for the rules that protect posted data, inside SQLite (`database/sqlite-guards.sql`).

## 1. Chart of accounts

* Hierarchy: group (گروه) → general (کل) → subsidiary (معین). Only **subsidiary** accounts receive journal lines.
* Detail accounts (تفصیلی) are *floating*: they are not part of the tree and are attached to a line next to a subsidiary account.
  A subsidiary account can require a detail account (for example receivables per customer).
* Children inherit nature (asset, liability, equity, revenue, expense, memorandum) and normal balance; a contra account
  (accumulated depreciation, for example) can override the normal balance.
* Codes contain digits only (Persian digits are converted), are unique per company, at most 20 characters.
  Titles are normalized (Arabic Yeh/Kaf U+064A/U+0643 become Persian U+06CC/U+06A9).
* Accounts are deactivated, never deleted. Creating a child under an inactive account is refused.

## 2. Journal entries (سند حسابداری)

A **posted** entry always has: at least two lines; on every line exactly one of debit or credit, greater than zero;
total debit = total credit; a document number; a date inside an open period of an open fiscal year; active subsidiary-level
accounts (and a detail account where the account requires one).

* Precision: the base currency decides the decimals (0 for IRR, at most 2). Amounts with more decimals are **rejected**, never silently rounded.
* Dimensions on a line: cost center, project, branch (ids only for now; their master data comes later).
* Foreign-currency line: 3-letter currency code, foreign amount > 0, rate > 0, and the base amount must equal
  `foreign amount × rate` rounded to the base precision, with a tolerance of one smallest unit (1 rial).
* Drafts may be unbalanced (work in progress); posting requires balance.

## 3. Document states

```
Draft ⇄ Approved → Posted → Reversed
Draft/Approved → Cancelled          Posted ⇄ Locked
```

Reversed and Cancelled are terminal. The table lives in `DocumentStateMachine` and is repeated in the trigger
`trg_journal_entries_state_machine`.

* Only drafts can be edited; an approved entry must return to draft first.
* A posted entry is never edited or deleted. Corrections are made with a **reversal entry**.
* Cancelling needs a reason. A cancelled draft keeps its record but never had a number.
* A locked entry cannot be reversed or cancelled until it is unlocked.

## 4. Document numbers

Gap-free per company, fiscal year and kind (`journal`); numbering restarts at 1 in each fiscal year.
The number is taken inside the same transaction that posts the entry, after all checks passed, so neither a failed check
nor a rollback ever burns a number. Cancelled drafts never receive a number.

## 5. Reversal

`JournalService.ReverseAsync` builds a draft with debit and credit swapped on every line (detail account, dimensions and
foreign-currency data are copied), saves it as a draft, posts it, and marks the original **Reversed** with a link.
The reversal may fall in another fiscal year if its date is in an open period, and it works even if an account was deactivated
after the original was posted. Both documents stay in the books and cancel each other out.

## 6. Fiscal years and periods

A fiscal year is 12 consecutive Jalali months from any first-of-month start (normally 1 Farvardin); the last Esfand has
30 days in leap years. Status: `Draft → Open ⇄ Closed → Locked` (`Locked → Closed` to unlock). Posting needs an **open** year and an
**open** period; periods can be locked and unlocked one by one. Closing a year never deletes data.

## 7. Money

* **Storage**: base-currency amounts are persisted as integer *minor units* (amount × 100, `long`) so that `SUM` in SQL is exact.
  The limit per line is 10^16 base units; totals are computed with overflow checks.
* **Rounding**: half away from zero at the currency precision (`RoundingPolicy`; IRR = 0 decimals).
* **Allocation** (`MoneyAllocator`): largest-remainder method, ties go to the lower index; the parts add up to the total *exactly*.
  Used for installment schedules, tax distribution and cost allocation.
* **Display**: money is always stored in the base currency (IRR). The display unit is configuration (`CurrencyDisplayUnit`):
  rial (×1), everyday toman (÷10), or any unit such as a redenominated currency. The national currency is being redenominated
  (a law removing four zeros was approved in 2025 with a multi-year transition); names and dates are regulatory facts that can
  change, so nothing about them is hard-coded. Display rounding never changes stored values.
* Money never uses `float` or `double` (a static check enforces it in production code).

## 8. Dates

Gregorian `DateOnly` internally; Jalali for display and input. Conversions use .NET's `PersianCalendar` (33-year rule), which agrees
with the official calendar for current business years (the tests pin the official Nowruz dates of 1399–1406 and the leap years 1399, 1403, 1408).
Persian digits and Persian/Arabic separators are accepted on input.

## 9. Reports

Every report is derived from one source: `IJournalRepository.GetLedgerTotalsAsync` (entries in state Posted, Reversed or Locked).
The trial balance rolls subsidiary rows up to general and group rows; its grand totals come from the raw ledger totals, so
a report can never show a total that the ledger does not contain.

## 10. Database guards (`database/sqlite-guards.sql`)

| Guard | Rule |
|---|---|
| `trg_journal_entries_insert_as_draft` | entries are always created as drafts |
| `trg_journal_entries_post_requires_balance` | posting needs a number, ≥ 2 lines and equal debit/credit |
| `trg_journal_entries_state_machine` | only allowed state transitions |
| `trg_journal_entries_header_immutable` | a posted header never changes (reversal link is set once) |
| `trg_journal_entries_no_delete` | only drafts can be deleted |
| `trg_journal_lines_*_only_draft` | lines are added, changed or removed only while the entry is a draft |
| `trg_audit_entries_no_update/delete` | the audit trail is append-only |
| `trg_number_sequences_monotonic` | document numbers never go backwards |
| table `CHECK` constraints | one side per line, non-negative amounts, valid state/type names |

## 11. Audit trail

Creating, approving, posting, reversing and cancelling entries, creating or (de)activating accounts, and every fiscal-year change write an
append-only record: user, UTC time, action, entity, id, old and new summary. Login, export, backup and permission events join it when those features exist.

## 12. Quick vouchers (receipt and payment)

`VoucherService` builds a two-line entry and posts it in one transaction: a **receipt** debits the cash/bank account and credits the counter account,
a **payment** debits the counter account and credits the cash/bank account. The detail account (customer, supplier…) goes on the counter line.
The entry is a normal journal entry; it can be reversed like any other.

## 13. Ledger and statements

* **Ledger** (`LedgerService`): one subsidiary account, optionally one detail account, optionally a date range. The opening balance is the net of everything
  posted before the range; the running balance after each line is the opening balance plus the net of the lines so far (debit positive, credit negative).
  The page window and the streamed export use the same query, so a page never disagrees with the file.
* **Income statement**: revenue minus cost of goods and expenses over the range, from posted entries only.
* **Balance sheet**: assets against liabilities, equity and the period result; a warning is shown if it does not balance.

## 14. Display unit and typed amounts

Amounts are stored in rials. The screens can show tomans (1 toman = 10 rials); the same unit is used when a person types an amount, and the form column titles
name it. The conversion happens in one place (`AmountFormatter.TryParse` for input, `AmountFormatter.Format` for output), so stored data never depends on the display unit.

## 15. Backup and restore

A backup is made with SQLite's online backup API (consistent even while the application is open), verified with `PRAGMA integrity_check` and kept only if it is healthy.
A restore is staged and applied at the next start, after a copy of the current database is saved as "before-restore". Backups are never overwritten.

