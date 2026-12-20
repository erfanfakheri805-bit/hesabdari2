# Building AccountingERP

## Prerequisites

| Need | Why |
|---|---|
| Windows 10/11 x64 | the WPF app only runs on Windows |
| [.NET 10 SDK](https://dotnet.microsoft.com/download) (LTS) | `global.json` pins 10.0.x; .NET 8 and 9 reached end of support in November 2026 |
| Git | clone and CI |
| Python 3 (optional) | `scripts/verify-sqlite-guards.py` checks the database guards without .NET |

## Everyday commands

```powershell
dotnet restore AccountingERP.sln
dotnet build   AccountingERP.sln -c Release
dotnet test    AccountingERP.sln -c Release
dotnet run --project src/AccountingERP.Presentation.Wpf -c Release
```

`scripts/build.ps1` runs restore, build and test in one go.

On Linux or macOS the class libraries and both test projects build and run (`dotnet test tests/AccountingERP.UnitTests`),
but the WPF project can only be compiled (`EnableWindowsTargeting` is on), not run. Build the individual projects instead of the solution there.

## Tests

| Project | What it covers | Needs |
|---|---|---|
| `tests/AccountingERP.UnitTests` | Persian text, Jalali dates, rounding/allocation, journal rules, fiscal years, services with in-memory ports, Persian messages | nothing |
| `tests/AccountingERP.IntegrationTests` | real SQLite file: persistence, database guards, rollback after a flush, concurrent posting | write access to the temp folder |

## Release files (installer + portable zips)

```powershell
./scripts/build-installer.ps1   # installer + portable zips + SHA256SUMS (needs the .NET SDK and Inno Setup 6, Windows)
./scripts/publish.ps1           # the portable x64 zip only
```

CI (`.github/workflows/build.yml`) does the same on `windows-latest` and uploads one artifact, **AccountingERP-Windows**, holding:

* `AccountingERP-Setup-<version>.exe`: the Persian installer. Per-user install without administrator rights, picks the 32-bit or the 64-bit build
  by itself, Start-menu and optional desktop shortcuts, uninstaller, never touches the user's data. It is an **optional** step: if it fails, the
  portable files are still produced and the log of the "Installer" step says why.
* `AccountingERP-Portable-x64.zip` and, when the optional 32-bit publish worked, `AccountingERP-Portable-x86.zip`: unzip and run `AccountingERP.exe`.
* `SHA256SUMS.txt`: checksums of the files above.

Steps: restore, guard check, build, test (the workflow fails if a test fails), publish x64, publish x86 (optional), installer (optional), package, checksums, upload.

Every build is self-contained and **ReadyToRun** (pre-compiled, so the program starts quickly on weak computers) without debug symbols with
`assets/START-HERE-FA.txt` next to the program. If ReadyToRun fails, the workflow publishes once more without it and prints a warning.
Targets: Windows 11 and Windows 10. Windows 7 SP1 is not officially supported by .NET 10, but version 0.1.0 was seen running on a Windows 7 PC, so the installer warns instead of blocking.

A single-file EXE is intentionally not produced (SQLite ships a native library; reliability wins over a single file).
The installer script is described in DEVELOPER.md ("Installer"); it has not been through Inno Setup yet (see STATUS.md).

## Database migrations

The project has no EF migrations yet; until the first one exists the schema is created from the model and the guards from
`database/sqlite-guards.sql` are installed on start-up. To create the first migration (on a machine with the .NET SDK):

```powershell
./scripts/add-migration.ps1 -Name InitialCreate
```

Once a migration exists, start-up uses `Migrate()` automatically. Databases created before the first migration must be re-created
(there are no production databases at version 0.1.0).

## Versioning

Semantic versioning `MAJOR.MINOR.PATCH`; the version lives in `Directory.Build.props` (`<Version>`) and is shown in the app.
Tag releases as `v0.2.0`.

## Warnings

`TreatWarningsAsErrors` is `false` in `Directory.Build.props` because most of the code has not been compiled by its author.
Turn it on after the first green CI run of the current version and fix whatever the compiler reports.

## Troubleshooting

* `The current .NET SDK does not support targeting .NET 10` — install the .NET 10 SDK.
* Tests fail with a locked database file on Windows — close other tools that opened the temp database; tests clear SQLite connection pools on exit.
* The app does not start — read `%LOCALAPPDATA%\AccountingERP\Logs\app-YYYYMMDD.log`.
