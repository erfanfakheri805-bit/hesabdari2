# Database

* The schema is produced by EF Core from the model in `src/AccountingERP.Infrastructure/Persistence`
  (tables `Accounts`, `DetailAccounts`, `FiscalYears`, `FiscalPeriods`, `JournalEntries`, `JournalLines`, `NumberSequences`, `AuditEntries`).
* `sqlite-guards.sql` adds the integrity triggers. It is embedded into the Infrastructure assembly and executed (idempotently) every time the database is initialized.
  Table and column names in it must match the EF model.
* One SQLite file per company (WAL mode, foreign keys on, full synchronous). Aggregates still carry `CompanyId`, so a server database can host many companies later.

Check the guards without .NET, using plain Python 3:

```
python scripts/verify-sqlite-guards.py
```

It builds a schema shaped like the EF model, loads `sqlite-guards.sql` (twice, to prove it is idempotent) and runs 38 checks.
