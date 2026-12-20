# Developer guide

## Architecture

Clean Architecture; dependencies point inward.

```
Presentation.Wpf ──► Infrastructure ──► Application ──► Domain ──► Shared
        └───────────────────────────────►┘
```

| Project | Responsibility | Knows about |
|---|---|---|
| `Shared` | Jalali dates, Persian text, rounding, allocation, amount formatting | nothing |
| `Domain` | accounting rules: accounts, journal entries, fiscal years, numbering, `DomainException` + error codes | Shared |
| `Application` | ports (repository/clock/unit-of-work interfaces), use-case services, Persian messages, reports | Domain, Shared |
| `Infrastructure` | EF Core + SQLite, repositories, transaction handling, database guards, DI registration | Application |
| `Presentation.Wpf` | the Windows app (currently a status window) | everything, only to compose it |

Rules:

1. `Domain` has no I/O, no EF and no UI. Rule violations throw `DomainException(code, englishMessage, args)`.
2. `Application` defines the ports and the use cases. **Every use case that changes data runs inside `IUnitOfWork.ExecuteAsync`**:
   it either commits completely or rolls back completely.
3. The UI never calculates financial truth; it calls services and shows what they return.
4. User-facing text is Persian. Code, identifiers, logs and exception messages are English.
5. New error → new constant in `ErrorCodes` **and** a Persian template in `FaMessages` (a unit test fails otherwise).

## Key decisions

* **Money**: `decimal` everywhere in code; persisted as `long` minor units (×100) so SQL `SUM` is exact. See docs/ACCOUNTING-RULES.md.
* **Errors**: `DomainException` → `ErrorTranslator` → Persian message. Unexpected exceptions get a generic Persian message and must be logged by the caller; technical text never reaches the user.
* **Transactions**: `EfUnitOfWork` opens one transaction per use case and serializes writers in the process with a semaphore. Document numbers are taken inside that transaction.
  `FlushAsync` writes pending changes without committing (used by reversal so that posting is a real Draft → Posted transition).
* **Integrity in depth**: the same invariants exist in the domain and as SQLite triggers/CHECK constraints (`database/sqlite-guards.sql`).
* **Concurrency**: every aggregate has a `Version` token (EF concurrency token). A conflict becomes `ErrorCodes.ConcurrencyConflict` with a Persian message.
  A multi-process or server deployment must replace the in-process write gate with database-level control.
* **Ids**: time-ordered GUIDs (`Guid.CreateVersion7`).
* **Time**: UTC; stored as ticks (`INTEGER`) so it sorts and compares in SQLite.
* **Companies**: one SQLite file per company (isolation, easy backup). Aggregates carry `CompanyId` for a future shared server database.
* **Calendar**: `DateOnly` (Gregorian) internally, `JalaliDate` for people.
* **Persian in source**: use `"\u200C"` for the zero-width non-joiner inside string literals; use the Persian letters Yeh and Kaf (U+06CC, U+06A9), never the Arabic ones (U+064A, U+0643).
  `scripts/static-checks.py` rejects the Arabic variants.

## Adding a feature (example: a new document type)

1. Domain: aggregate + invariants; throw `DomainException` with a new error code.
2. Application: port interfaces next to the existing ones, a service that wraps the work in `IUnitOfWork.ExecuteAsync`, audit records, Persian labels/messages.
3. Infrastructure: `IEntityTypeConfiguration`, repository, registration in `ServiceCollectionExtensions`; extend `sqlite-guards.sql` if the data must be immutable once final.
4. Tests: unit tests with the in-memory ports (`tests/.../TestSupport`) and an integration test on real SQLite.
5. Update `STATUS.md`.

## Tests

* `tests/AccountingERP.UnitTests` — pure rule tests and services on in-memory ports (fast).
* `tests/AccountingERP.IntegrationTests` — real SQLite file: guards, rollback after a flush, concurrent posting.

Helper scripts (plain Python 3, no packages):

| Script | Purpose |
|---|---|
| `scripts/verify-sqlite-guards.py` | runs the database guards against a schema shaped like the EF model (blocking in CI) |
| `scripts/static-checks.py` | stand-in for a compiler while there is none: brackets, `Type.Member` references, error-code coverage, Arabic letters, XAML references, `InlineData` arity (advisory in CI) |
| `scripts/verify-allocator.py` | property checks of the allocation algorithm (Python port) |
| `scripts/verify-calendar-expectations.py` | cross-checks the Jalali dates used in tests with an independent 33-year implementation |

## Dependencies

All versions are pinned centrally in `Directory.Packages.props`. Licenses are as published on nuget.org when this was written; re-check before a commercial release.

| Package | Version | License | Why |
|---|---|---|---|
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.0 | MIT | ORM and SQLite provider (brings Microsoft.Data.Sqlite and SQLitePCLRaw, Apache-2.0) |
| Microsoft.EntityFrameworkCore.Design | 10.0.0 | MIT | design-time only (`dotnet ef migrations`), never shipped |
| Microsoft.Extensions.DependencyInjection | 10.0.0 | MIT | composition root |
| xunit / xunit.runner.visualstudio / Microsoft.NET.Test.Sdk | 2.9.3 / 2.8.2 / 17.12.0 | Apache-2.0 / Apache-2.0 / MIT | tests only |

Move to the latest 10.0.x patch of the Microsoft packages (security fixes) as soon as the build is green.

## Conventions

* File-scoped namespaces, nullable reference types on, one public type per file (small related records may share a file).
* `TreatWarningsAsErrors` is off until the first green CI run (see BUILD.md); switch it on afterwards.
* The WPF project does **not** get `System.IO`, `System.Threading` or `System.Net.Http` as implicit usings (they clash with WPF types such as `Path`). Import them explicitly there;
  the first CI build failed on exactly this and `scripts/static-checks.py` now checks it.
* No `TODO`, placeholder buttons or fake data: unfinished things are listed in `STATUS.md`, not hidden in code.

## Performance design (weak computers)

The application measures the computer once at start (`PerformanceInfo`/`SystemProbe` in `Presentation.Wpf/Services/SettingsAndProbe.cs`) and picks a
`PerformanceProfile` (`Shared/Performance`). The user can override the tier in Settings; "automatic" is the default.

| Tier | Detected when | List page | Report page | SQLite cache | mmap | temp store |
|---|---|---|---|---|---|---|
| Low | under 3 GiB of memory or at most 2 cores | 50 | 100 | 2 MB | off | file |
| Normal | under 7 GiB or at most 4 cores | 200 | 400 | 16 MB | 64 MB | file |
| High | otherwise | 500 | 1,000 | 64 MB | 256 MB | memory |

* **Paging everywhere:** lists and the ledger read one page at a time (`Skip/Take`); exports stream the ledger in chunks of 5,000 rows instead of loading it.
* **Adaptive page size** (`AdaptivePageSize`): halves when a page takes more than 400 ms, grows by half when it takes less than 120 ms, always within the tier's limits.
* **SQLite** (`SqliteTuning` + `SqlitePragmaInterceptor`): the tier's cache, mmap and temp-store pragmas are applied to every connection; WAL and `synchronous = FULL` stay on for every tier (safety first).
* **Start-up:** the window is shown before any database work; one instance per data folder (a named mutex derived from the data path); the release is published ReadyToRun.
* **Rendering:** without a graphics card or in a remote session the process uses `RenderMode.SoftwareOnly`; the XAML has no animations.
* **GC:** concurrent garbage collection and tiered PGO are off in the project file (less background work and memory on small machines).

Nothing here has been measured on real weak hardware yet (see STATUS.md); the numbers are conservative starting points, not results.

## Money units on screens

Money is stored in rials (`decimal` in code, `long` minor units in SQLite). `UiText.Unit` is the unit the screens show (rial or toman, from Settings).
Everything the user reads goes through `UiText.Amount` / `AmountFormatter.Format`; everything the user **types** goes through
`JournalForm.*(…, UiText.Unit)` / `AmountFormatter.TryParse(text, unit, …)`, which converts back to rials. Never parse a typed amount with `PersianText.TryParseAmount`
alone in a screen: it knows nothing about the unit. CSV exports (`ReportInput.Plain`) follow the same unit and the column titles name it.

## Installer (Inno Setup)

`installer/AccountingERP.iss` (ASCII only: Inno reads a script without a BOM as ANSI) and `installer/Persian.isl` (UTF-8 without a BOM) are compiled in CI
by Inno Setup 6 (`ISCC /DAppVersion=... [/DHaveX86=1]`) into `artifacts/AccountingERP-Setup-<version>.exe`.

* The wizard is `Default.isl` (English, complete) overlaid with `Persian.isl` (`MessagesFile: "compiler:Default.isl,Persian.isl"`), so a message that is not
  translated stays English instead of missing. Right-to-left, Tahoma.
* Per-user install by default (`PrivilegesRequired=lowest`; `/ALLUSERS` on the command line installs for everybody). User data lives in
  `%LOCALAPPDATA%\AccountingERP` and is never touched by install, upgrade or uninstall.
* It carries the `win-x64` build and, when CI managed to publish it, the `win-x86` build; `Check: Is64BitInstallMode` installs the matching one. Without the
  x86 build the script refuses 32-bit Windows (`ArchitecturesAllowed=x64compatible`). `MinVersion=6.1.7601` (Windows 7 SP1; anything older than Windows 10 only gets a warning).
* `[Code]` reads total memory (`GlobalMemoryStatusEx`) and the core count (`NUMBER_OF_PROCESSORS`), shows them on the welcome page and warns below 1.5 GB.
  It deliberately does **not** write any application setting: the program measures the real machine at every start (see "Performance design"), which stays
  right when memory is added or the data moves to another PC, while an install-time snapshot would go stale.
* The CI step is `continue-on-error`: until the script has been through ISCC once, a mistake in it must not turn the build red. Make it blocking after the
  first successful installer build. `scripts/static-checks.py` (7d) guards the typical slips (ASCII script, BOM-less UTF-8 messages, RTL options, AppId form,
  every `{cm:...}` message defined, no trailing comments in `[Setup]`).
* Build locally on Windows with `scripts/build-installer.ps1` (needs the .NET SDK and Inno Setup 6).

