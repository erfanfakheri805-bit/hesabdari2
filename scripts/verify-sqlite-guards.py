"""Executes database/sqlite-guards.sql against a schema shaped like the EF Core model and checks every guard."""
import sqlite3, pathlib, sys

GUARDS = (pathlib.Path(__file__).resolve().parents[1] / "database" / "sqlite-guards.sql").read_text(encoding="utf-8")

SCHEMA = """
CREATE TABLE "JournalEntries" (
  "Id" TEXT NOT NULL PRIMARY KEY, "CompanyId" TEXT NOT NULL, "FiscalYearId" TEXT NOT NULL,
  "Number" INTEGER NULL, "Date" TEXT NOT NULL, "Type" TEXT NOT NULL, "Description" TEXT NOT NULL,
  "Reference" TEXT NULL, "State" TEXT NOT NULL, "AmountDecimals" INTEGER NOT NULL,
  "ReversalOfId" TEXT NULL, "ReversedById" TEXT NULL, "CreatedBy" TEXT NOT NULL, "CreatedAt" INTEGER NOT NULL,
  "ApprovedBy" TEXT NULL, "ApprovedAt" INTEGER NULL, "PostedBy" TEXT NULL, "PostedAt" INTEGER NULL,
  "CancelledBy" TEXT NULL, "CancelledAt" INTEGER NULL, "CancelReason" TEXT NULL, "Version" INTEGER NOT NULL);
CREATE TABLE "JournalLines" (
  "Id" TEXT NOT NULL PRIMARY KEY, "JournalEntryId" TEXT NOT NULL REFERENCES "JournalEntries"("Id"),
  "LineNumber" INTEGER NOT NULL, "AccountId" TEXT NOT NULL, "DetailAccountId" TEXT NULL,
  "DebitMinor" INTEGER NOT NULL, "CreditMinor" INTEGER NOT NULL, "Description" TEXT NULL,
  CHECK ("DebitMinor" >= 0 AND "CreditMinor" >= 0 AND (("DebitMinor" = 0 AND "CreditMinor" > 0) OR ("DebitMinor" > 0 AND "CreditMinor" = 0))));
CREATE TABLE "AuditEntries" ("Id" TEXT NOT NULL PRIMARY KEY, "At" INTEGER NOT NULL, "User" TEXT NOT NULL,
  "Action" TEXT NOT NULL, "EntityType" TEXT NOT NULL, "EntityId" TEXT NOT NULL, "OldValue" TEXT NULL, "NewValue" TEXT NULL);
CREATE TABLE "NumberSequences" ("Id" TEXT NOT NULL PRIMARY KEY, "CompanyId" TEXT NOT NULL, "FiscalYearId" TEXT NOT NULL,
  "Key" TEXT NOT NULL, "LastNumber" INTEGER NOT NULL, "Version" INTEGER NOT NULL);
"""

conn = sqlite3.connect(":memory:")
conn.execute("PRAGMA foreign_keys = ON")
conn.executescript(SCHEMA)
conn.executescript(GUARDS)
conn.executescript(GUARDS)  # idempotent: running twice must not fail
print("triggers installed:", conn.execute("select count(*) from sqlite_master where type='trigger'").fetchone()[0])

failures = []
def check(name, ok):
    print(("PASS  " if ok else "FAIL  ") + name)
    if not ok:
        failures.append(name)

def expect_ok(name, sql, *args):
    try:
        conn.execute(sql, args); check(name, True)
    except sqlite3.Error as e:
        print("   unexpected:", e); check(name, False)

def expect_guard(name, sql, *args, marker="AERP"):
    try:
        conn.execute(sql, args)
        check(name + " (should have been blocked)", False)
    except sqlite3.Error as e:
        check(name, marker in str(e))
        if marker not in str(e):
            print("   got:", e)

def entry(eid, state="Draft", number=None):
    conn.execute('INSERT INTO JournalEntries (Id,CompanyId,FiscalYearId,Number,Date,Type,Description,State,AmountDecimals,CreatedBy,CreatedAt,Version) '
                 'VALUES (?,?,?,?,?,?,?,?,?,?,?,?)', (eid, "c", "fy", number, "2026-11-24", "General", "d", state, 0, "u", 0, 1))
def line(lid, eid, no, debit, credit):
    conn.execute('INSERT INTO JournalLines (Id,JournalEntryId,LineNumber,AccountId,DebitMinor,CreditMinor) VALUES (?,?,?,?,?,?)',
                 (lid, eid, no, "a", debit, credit))

# --- posting a balanced draft
entry("E1"); line("L1", "E1", 1, 10000, 0); line("L2", "E1", 2, 0, 10000)
expect_ok("balanced draft posts", "UPDATE JournalEntries SET State='Posted', Number=1, Version=2 WHERE Id='E1'")
# --- immutability of posted data
expect_guard("posted line cannot be updated", "UPDATE JournalLines SET DebitMinor=5 WHERE Id='L1'")
expect_guard("posted line cannot be deleted", "DELETE FROM JournalLines WHERE Id='L1'")
expect_guard("line cannot be added to posted entry", "INSERT INTO JournalLines (Id,JournalEntryId,LineNumber,AccountId,DebitMinor,CreditMinor) VALUES ('L9','E1',3,'a',5,0)")
expect_guard("posted entry cannot be deleted", "DELETE FROM JournalEntries WHERE Id='E1'")
expect_guard("posted header cannot change (description)", "UPDATE JournalEntries SET Description='x' WHERE Id='E1'")
expect_guard("posted header cannot change (number)", "UPDATE JournalEntries SET Number=7 WHERE Id='E1'")
expect_guard("posted header cannot change (date)", "UPDATE JournalEntries SET Date='2026-01-01' WHERE Id='E1'")
expect_guard("posted entry cannot go back to draft", "UPDATE JournalEntries SET State='Draft' WHERE Id='E1'")
expect_guard("posted entry cannot be cancelled", "UPDATE JournalEntries SET State='Cancelled' WHERE Id='E1'")
expect_ok("version bump on posted entry is allowed", "UPDATE JournalEntries SET Version=3 WHERE Id='E1'")
# --- lock / unlock / reverse
expect_ok("posted -> locked", "UPDATE JournalEntries SET State='Locked' WHERE Id='E1'")
expect_guard("locked -> draft blocked", "UPDATE JournalEntries SET State='Draft' WHERE Id='E1'")
expect_ok("locked -> posted (unlock)", "UPDATE JournalEntries SET State='Posted' WHERE Id='E1'")
expect_ok("posted -> reversed with reversal link", "UPDATE JournalEntries SET State='Reversed', ReversedById='E7' WHERE Id='E1'")
expect_guard("reversed is terminal", "UPDATE JournalEntries SET State='Posted' WHERE Id='E1'")
expect_guard("reversal link cannot be changed", "UPDATE JournalEntries SET ReversedById='E8' WHERE Id='E1'")
# --- posting guards
entry("E2"); line("M1", "E2", 1, 10000, 0); line("M2", "E2", 2, 0, 9000)
expect_guard("unbalanced draft cannot be posted", "UPDATE JournalEntries SET State='Posted', Number=2 WHERE Id='E2'")
entry("E3"); line("N1", "E3", 1, 10000, 0)
expect_guard("single-line draft cannot be posted", "UPDATE JournalEntries SET State='Posted', Number=3 WHERE Id='E3'")
entry("E4"); line("O1", "E4", 1, 100, 0); line("O2", "E4", 2, 0, 100)
expect_guard("posting without a number is blocked", "UPDATE JournalEntries SET State='Posted' WHERE Id='E4'")
expect_guard("entries cannot be inserted already posted",
    "INSERT INTO JournalEntries (Id,CompanyId,FiscalYearId,Number,Date,Type,Description,State,AmountDecimals,CreatedBy,CreatedAt,Version) VALUES ('E5','c','fy',5,'2026-11-24','General','d','Posted',0,'u',0,1)")
expect_ok("draft -> approved", "UPDATE JournalEntries SET State='Approved' WHERE Id='E4'")
expect_guard("approved entry rejects new lines", "INSERT INTO JournalLines (Id,JournalEntryId,LineNumber,AccountId,DebitMinor,CreditMinor) VALUES ('O9','E4',3,'a',5,0)")
expect_ok("approved -> posted", "UPDATE JournalEntries SET State='Posted', Number=4 WHERE Id='E4'")
# --- draft editing and cancelling
entry("E6")
expect_ok("lines can be added to a draft", "INSERT INTO JournalLines (Id,JournalEntryId,LineNumber,AccountId,DebitMinor,CreditMinor) VALUES ('P1','E6',1,'a',5,0)")
expect_ok("draft lines can be updated", "UPDATE JournalLines SET DebitMinor=6 WHERE Id='P1'")
expect_ok("draft lines can be deleted", "DELETE FROM JournalLines WHERE Id='P1'")
expect_ok("draft can be deleted", "DELETE FROM JournalEntries WHERE Id='E6'")
entry("E8"); expect_ok("draft -> cancelled", "UPDATE JournalEntries SET State='Cancelled' WHERE Id='E8'")
expect_guard("cancelled is terminal", "UPDATE JournalEntries SET State='Draft' WHERE Id='E8'")
expect_guard("cancelled entry cannot be deleted", "DELETE FROM JournalEntries WHERE Id='E8'")
entry("E9"); expect_guard("draft cannot jump to reversed", "UPDATE JournalEntries SET State='Reversed' WHERE Id='E9'")
# --- table constraints still work with the triggers present
entry("E10")
try:
    conn.execute("INSERT INTO JournalLines (Id,JournalEntryId,LineNumber,AccountId,DebitMinor,CreditMinor) VALUES ('Q1','E10',1,'a',5,5)")
    check("CHECK constraint rejects debit+credit on one line", False)
except sqlite3.IntegrityError:
    check("CHECK constraint rejects debit+credit on one line", True)
# --- audit & sequences
expect_ok("audit rows can be appended", "INSERT INTO AuditEntries (Id,At,User,Action,EntityType,EntityId) VALUES ('A1',1,'u','x','e','1')")
expect_guard("audit rows cannot be updated", "UPDATE AuditEntries SET Action='y' WHERE Id='A1'")
expect_guard("audit rows cannot be deleted", "DELETE FROM AuditEntries WHERE Id='A1'")
conn.execute("INSERT INTO NumberSequences (Id,CompanyId,FiscalYearId,Key,LastNumber,Version) VALUES ('S1','c','fy','journal',5,1)")
expect_ok("sequence can increase", "UPDATE NumberSequences SET LastNumber=6 WHERE Id='S1'")
expect_guard("sequence cannot decrease", "UPDATE NumberSequences SET LastNumber=2 WHERE Id='S1'")

print()
print("FAILED:" if failures else "ALL GUARD CHECKS PASSED", failures if failures else "")
sys.exit(1 if failures else 0)
