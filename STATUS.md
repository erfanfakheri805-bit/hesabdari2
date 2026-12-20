# Project status — v0.3.0 (new look and Navid-style menu; all of the v0.3 code is uncompiled)

Updated 2026-12-03, after the green GitHub Actions run of v0.1.0 + fix 1 and the work that followed.

## In short

This repository holds a first **usable** Persian accounting application for basic bookkeeping on Windows: company setup, chart of accounts,
detail accounts, journal entries (draft, post, reverse, cancel), quick receipts and payments, account ledger, trial balance, income statement,
balance sheet, CSV export, backup and restore, settings, and a performance profile that adapts to the computer.
It does **not** have invoices, inventory, cheques, installments, payroll, tax, users and permissions or printing; the Persian installer is written but has not been built yet.

**Read this before trusting anything:** the foundation (v0.1.0 + fix 1) built green in CI and its tests passed. Everything added after
that — the whole WPF screen layer, company setup, reports, backup, performance tuning, the rial/toman handling of typed amounts —
has been checked by static checks and Python ports, and its library C# has since been through the CI compiler. **The screens' XAML pass, the tests and the installer have not run on it.**
Expect the next CI run to show more compile errors or failing tests.

## What v0.3 adds (all of it never compiled — expect compile errors in the first CI run)

* **New look**: flat navy-and-blue theme (`App.xaml`), vector icons (no icon font, so it also works on Windows 7), cards, restyled tables and inputs, no shadows or animations (fast on weak PCs).
* **Navid-style structure**: top bar with five groups (اسناد، مشاهده حساب‌ها، جدول حساب‌ها، گزارش‌ها، متفرقه) that open one big menu listing ~100 entries (`MainViewModel.Catalog.cs`). About 35 work today (twelve quick-document kinds through `VoucherPresets`, opening/closing/general entries, ledger "views" through `LedgerScope`, reports, backup, settings); the rest are marked "به‌زودی" and open a page that says what they will do.
* **Tabs**: several screens open at once; one page header with title, subtitle and a "help for this page" button.
* **Dashboard**: shortcuts, six key figures, monthly revenue/expense chart, getting-started checklist, latest documents (`DashboardService`, tested with in-memory ports).
* **Help center**: 30 Persian pages as plain text files in `src/AccountingERP.Presentation.Wpf/Help` (embedded in the program, searchable, F1 opens the page for the current screen). `scripts/build-manual.py` turns the same files into `USER-MANUAL-FA.md`.
* New static checks: missing `using`, installer scripts, help files, wildcard resources.
* `docs/NAVID-REFERENCE.md` maps every Navid 3 menu entry to this program; `docs/HANDOFF-PROMPT-FA.md` is a complete brief for continuing the work in another session.

## How it was verified — read this first

The code was written in an environment with **no .NET SDK and no network access for builds**.

| Item | State |
|---|---|
| All C#, XAML and project files compile | **Mostly known.** CI built v0.1.0 + fix 1 green. The CI run of the v0.2 upload compiled Shared, Domain, Application and Infrastructure (about 4,275 more lines than v0.1.0) with **no errors** and reported exactly two mistakes, both a missing `using` (`App.xaml.cs`, one test file). Both are fixed, and `static-checks.py` now looks for that class of mistake (it found exactly those two before the fix and nothing on the green v0.1.0 tree). **Not yet seen by a compiler after the fixes:** the WPF project's XAML pass (it only runs once the C# compiles) and the test projects. |
| 335 test cases (207 `[Fact]` + 23 `[Theory]` with 128 data rows) | **229 ran and passed in the green CI run** (the v0.1.0 suite, by my count, on the v0.1.0 code). **The others are new in this version and have never run, and the older ones now run against changed code.** |
| EF Core mapping (tables, keys, conversions, indexes) | **Compiled and exercised by the integration tests in the green CI run (v0.1.0 model).** The `Companies` table was added afterwards (`database/schema-additions.sql`) and has never run through EF on real SQLite. |
| Python steps on the GitHub Windows runner | **Passed on the first run:** the SQLite guard check and the static checks. |
| SQLite guard triggers (`database/sqlite-guards.sql`, 11 triggers) | **Executed** with Python's `sqlite3` (SQLite 3.45.1) against a schema shaped like the EF model: 38 checks pass, including idempotence. |
| Money allocation algorithm | **Executed** as a Python port: unit-test examples plus 20,000 random cases (exact sum, within one unit of the exact share, deterministic). |
| Jalali dates used in tests | Expected values (Nowruz 1399–1406, leap years, fiscal-year boundaries, 3 Azar 1405 = 2026-11-24) were cross-checked with an independent Python implementation. The C# code uses .NET's `PersianCalendar`, which was **not run**. |
| Static checks (`scripts/static-checks.py`) | **Pass:** balanced brackets in 103 C# files, 1057 `Type.Member` references resolve, all 52 error codes have one Persian message with every placeholder supplied, no Arabic letter variants in 144 text files, no `TODO`, no `float`/`double` in production code, XAML code-behind/handlers/resources/bindings/dialogs line up in 17 files, `InlineData` arity matches, WPF files import `System.IO` where they use it. The checker was mutation-tested (planted mistakes were caught). It is a safety net, **not** a compiler. |
| The screens | **Never opened.** The user ran the green v0.1.0 package only: it started and showed an empty shell. The quoted button and column names of `USER-MANUAL-FA.md` were checked by script against the XAML and view-model strings. |
| Performance tiers | The tier thresholds and the adaptive page size are covered by unit tests (written, not run). **Nothing was measured on a weak computer.** |
| The installer scripts | **Never run through ISCC** (it needs Windows). Checked by `static-checks.py` (ASCII script, BOM-less UTF-8 Persian messages, RTL options, fixed AppId, every `{cm:...}` message defined; six planted mistakes were all caught) and against the Inno Setup documentation (multi-file `MessagesFile`, per-user install, `Check: Is64BitInstallMode`). The CI step is optional, so a mistake in the script cannot turn the portable build red. |
| Windows support | Microsoft's .NET 10 list names Windows 11 and some Windows 10 editions only. A photo from the user shows version 0.1.0 running on a Windows 7 computer, so older systems are best effort. **Nothing was measured on a weak computer.** |

Size: 8,029 lines of production C# in 81 files, 842 lines of XAML, 4,290 lines of tests.

## What to do first

1. Upload the files of this version (the changed-files ZIP) to the repository and let **Actions → build** run.
2. If a step is red, send the log of the **first** failing step. Most likely: compile errors in the WPF project, then test failures
   (a Jalali-date expectation, an EF mapping detail, a database guard, a view-model detail).
3. When it is green, download the `AccountingERP-Windows` artifact, run the installer `AccountingERP-Setup-<version>.exe` (or unzip a portable zip) on a real Windows PC and walk through `USER-MANUAL-FA.md`. If there is no installer, send the log of the Installer step.
   Report what looks wrong, with screenshots if possible.
4. Only then: set `TreatWarningsAsErrors` to `true`, create the first migration (`scripts/add-migration.ps1`), bump the Microsoft packages to the latest 10.0.x patch.

## Known restore warnings (warnings, not errors)

NuGet audit reports these during restore; they do not stop the build:

* `SQLitePCLRaw.lib.e_sqlite3 2.1.11` (high, GHSA-2m69-gcr7-jv3q / CVE-2025-6965): the bundled native SQLite is older than 3.50.2, where the upstream fix landed.
  It needs attacker-controlled SQL to be exploited and this application only runs its own fixed queries. Plan: move to a patched SQLite build as soon as one is available for EF Core 10, and check that the app still starts.
* `System.Security.Cryptography.Xml` / `Pkcs` 9.0.0 (several advisories) reach the Infrastructure project only through `Microsoft.EntityFrameworkCore.Design`, which is design-time tooling and is not shipped.
  Plan: move the design-time tooling into a small project outside the solution so the main build no longer restores it.

## Phases of the build order

"Written" means the code exists and passed the static checks but was never compiled or run.

| # | Phase | State | Notes |
|---|---|---|---|
| 1 | Architecture | Done | layered solution, central packages, CI, docs |
| 2 | Database | Partial | SQLite via the EF model + guards + WAL + per-tier tuning; `Companies` added by `schema-additions.sql`; **no migrations yet**; no PostgreSQL/SQL Server provider |
| 3 | Accounting core | Done for the journal engine | pending: automatic-accounting mappings, cost-center/project/branch master data |
| 4 | Company + fiscal year | Partial (written) | company setup (company + open year + standard chart) and fiscal year; opening/closing entries, closing the year from the screens and carry-forward not started |
| 5 | Accounts + parties | Partial (written) | chart and detail accounts with screens, standard chart template; parties as records not started (detail accounts stand in for customers and suppliers) |
| 6 | Products + inventory | Not started | |
| 7 | Purchases | Not started | |
| 8 | Sales | Not started | |
| 9 | Treasury | Partial (written) | quick receipt and payment vouchers; bank accounts, reconciliation and transfers not started |
| 10 | Cheques | Not started | |
| 11 | Installments | Not started | the exact allocation helper is ready |
| 12 | Reports | Partial (written) | ledger with running balance, trial balance, income statement, balance sheet, CSV export; no printing or PDF, no aging, no comparative periods |
| 13 | Security + permissions | Not started | an append-only audit trail exists; no users or passwords |
| 14 | Backup + restore | Written | online backup API, integrity verification, staged restore at next start, automatic daily backup |
| 15 | Tax | Not started | |
| 16 | Payroll | Not started | |
| 17 | Fixed assets | Not started | |
| 18 | Manufacturing | Not started | |
| 19 | CRM | Not started | |
| 20 | Help + tutorials | Written (uncompiled) | in-app help center with 30 pages, F1 per screen, manual generated from the same files |
| 21 | AI assistant | Not started | |
| 22 | Cloud architecture | Not started | ports separate the use cases from SQLite, which is the groundwork |
| 23 | Installer | Written (never built) | Inno Setup script with a Persian right-to-left wizard, per-user install, automatic 32/64-bit choice, Windows-version gate, memory/core heads-up, uninstaller that keeps user data; built by an optional CI step next to the portable zips |
| 24 | GitHub Actions | Green for v0.1.0 + fix 1 | the v0.2 run stopped at two missing `using`s (fixed); the fixed version has not run yet |
| 25 | Testing | Partial | 229 cases passed in CI (v0.1.0); the rest of the 335 are new and have never run; no UI tests, no crash tests |
| 26 | Final QA | Not started | |
| 27 | Release | Not started | the release quality gate cannot be signed off |

## What exists, by area

* **Journal entries**: balance rule, one side per line, precision, foreign-currency consistency, state machine, approve/post/cancel/reverse, dimensions, detail accounts, optimistic version; form parsing with Persian digits; quick receipt and payment vouchers.
* **Chart of accounts**: group → general → subsidiary, floating detail accounts, nature and normal balance, contra accounts, code/title normalization, (de)activation, standard small-business template.
* **Company and fiscal years**: company setup, any first-of-month start, 12 Jalali periods, open/close/reopen/lock, period locks, overlap check.
* **Numbering**: gap-free per fiscal year, consumed inside the posting transaction.
* **Reports**: ledger (running balance, paged, streamed for export), trial balance, income statement, balance sheet — all from the posted ledger; CSV with a UTF-8 BOM and formula neutralization.
* **Persian**: error catalog (52 codes), enum labels, Jalali dates, digit and letter normalization, amount parsing and display in rial or toman.
* **Database**: guards, CHECK constraints, unique indexes, foreign keys, WAL, append-only audit trail, per-tier cache/mmap/temp-store tuning, online backup and verified restore.
* **App**: right-to-left shell, setup screen, 14 further views and dialogs, per-monitor DPI manifest, data folder separate from the program, one instance per data folder, window shown before database work, hardware probe (memory and cores → Low/Normal/High), software rendering without a GPU, structured JSON-lines log, Persian crash message.
* **Installer (written, never built)**: Inno Setup script with a Persian right-to-left wizard, per-user install without administrator rights, automatic 32/64-bit build choice, Windows-version gate, memory/core heads-up, Start-menu and optional desktop shortcuts, an uninstaller that keeps the user's data; built by an optional CI step.

## Known limitations and decisions

* **Windows 7 SP1 is not officially supported** by .NET 10, but version 0.1.0 was seen running on a Windows 7 PC (the user's photo), so the installer warns instead of blocking. Windows 8 is untested. 32-bit Windows is served by an optional `win-x86` build that CI tries to produce and the installer picks by itself; it has never been run on real 32-bit hardware.
* The in-process write gate serializes writers inside one process only; a server needs row-level control.
* No authentication or permissions: the user name is the Windows user name. One company per data folder.
* A draft cannot be edited yet (cancel it and enter it again). The fiscal year cannot be closed from the screens yet.
* Typed amounts are read in the unit the screens show (rial or toman) and always stored in rials; CSV files follow the same unit and say so in the column titles.
* No printing, no PDF export.
* Dates use .NET's `PersianCalendar`; if it ever disagrees with the official calendar, swap the implementation behind `JalaliDate`.
* `TreatWarningsAsErrors` is off until the first green build.
* The NAVID 3 screenshots mentioned in the specification never arrived (only the text). The screens were designed from the text, so the layout may differ from what the user expects.
* Researched so far: the .NET support lifecycle (.NET 10 LTS; .NET 8 and 9 ended support in November 2026), the .NET 10 supported-OS list, and the rial redenomination (display unit kept configurable).
  Not yet researched: e-invoicing, VAT, payroll and insurance rules (their phases have not started; they must be configurable and versioned).

## Suggested next steps

1. Get CI green (compile fixes, if any), then check the screens by hand and fix what the first real use shows.
2. Users, roles and the login screen; editing drafts; closing the fiscal year; printing.
3. Parties, products, warehouses, purchases, sales, bank accounts, cheques and installments.
