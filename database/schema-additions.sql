-- AccountingERP: additive schema changes for databases that were created by an earlier version.
--
-- While the project has no EF migrations, EnsureCreated() only builds a brand-new database. Tables added in later
-- versions are therefore created here with CREATE TABLE IF NOT EXISTS, which is idempotent: a new database already has
-- them (EF created them), an older one gets them now. Existing data is never touched.
-- The definitions must match the EF model (src/AccountingERP.Infrastructure/Persistence/EntityConfigurations.cs).
-- Once real migrations exist this file is retired.

CREATE TABLE IF NOT EXISTS "Companies" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_Companies" PRIMARY KEY,
    "Name" TEXT NOT NULL,
    "CreatedAt" INTEGER NOT NULL,
    "Version" INTEGER NOT NULL
);
