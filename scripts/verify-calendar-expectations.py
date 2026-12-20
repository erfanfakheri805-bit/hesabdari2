"""
Independent cross-check of the Jalali expectations used in the tests.
Uses the 33-year arithmetic rule (leap iff (25*y + 11) % 33 < 8) anchored at the official
1 Farvardin 1405 = 2026-03-21 (vernal equinox 2026-03-20 14:46 UTC = 18:16 Tehran, after noon -> next day).
The expected Nowruz list below is the official one (equinox-based), so agreement shows the rule is safe for 1399-1410.
"""
import datetime as dt

def is_leap(y):
    return (25 * y + 11) % 33 < 8

ANCHOR_Y, ANCHOR_G = 1405, dt.date(2026, 3, 21)

def nowruz(y):
    d = ANCHOR_G
    if y >= ANCHOR_Y:
        for yy in range(ANCHOR_Y, y):
            d += dt.timedelta(days=366 if is_leap(yy) else 365)
    else:
        for yy in range(y, ANCHOR_Y):
            d -= dt.timedelta(days=366 if is_leap(yy) else 365)
    return d

def month_len(y, m):
    return 31 if m <= 6 else 30 if m <= 11 else (30 if is_leap(y) else 29)

def to_greg(y, m, d):
    base = nowruz(y)
    days = sum(month_len(y, k) for k in range(1, m)) + d - 1
    return base + dt.timedelta(days=days)

failures = []
def check(name, cond):
    print(("PASS  " if cond else "FAIL  ") + name)
    if not cond:
        failures.append(name)

official_nowruz = {1399: (2020, 3, 20), 1400: (2021, 3, 21), 1401: (2022, 3, 21), 1402: (2023, 3, 21),
                   1403: (2024, 3, 20), 1404: (2025, 3, 21), 1405: (2026, 3, 21), 1406: (2027, 3, 21)}
for y, ymd in official_nowruz.items():
    check("Nowruz %d = %s" % (y, dt.date(*ymd)), nowruz(y) == dt.date(*ymd))

check("official leap years 1399, 1403, 1408", [y for y in range(1398, 1411) if is_leap(y)] == [1399, 1403, 1408])
check("1403 leap, 1404/1405 not", is_leap(1403) and not is_leap(1404) and not is_leap(1405))
check("1403/12/30 = 2025-03-20 (day before Nowruz 1404)", to_greg(1403, 12, 30) == dt.date(2025, 3, 20))
check("1405/09/03 = 2026-11-24", to_greg(1405, 9, 3) == dt.date(2026, 11, 24))
check("2026-11-24 is a Tuesday", dt.date(2026, 11, 24).weekday() == 1)

# fiscal-year expectations
lengths_1405 = [month_len(1405, m) for m in range(1, 13)]
check("1405 month lengths", lengths_1405 == [31, 31, 31, 31, 31, 31, 30, 30, 30, 30, 30, 29])
check("FY 1405 = 2026-03-21 .. 2027-03-20", nowruz(1405) == dt.date(2026, 3, 21) and nowruz(1406) - dt.timedelta(days=1) == dt.date(2027, 3, 20))
check("FY 1403 = 2024-03-20 .. 2025-03-20 with Esfand of 30 days",
      nowruz(1403) == dt.date(2024, 3, 20) and nowruz(1404) - dt.timedelta(days=1) == dt.date(2025, 3, 20) and month_len(1403, 12) == 30)
check("FY starting 1405/7/1 = 2026-09-23 .. 2027-09-22",
      to_greg(1405, 7, 1) == dt.date(2026, 9, 23) and to_greg(1406, 7, 1) - dt.timedelta(days=1) == dt.date(2027, 9, 22))
check("Azar 1405 period (period 9) holds 2026-11-24; Dey starts 2026-12-22",
      to_greg(1405, 9, 1) == dt.date(2026, 11, 22) and to_greg(1405, 10, 1) == dt.date(2026, 12, 22))
check("2026-12-24 is 1405/10/03 and 2026-12-21 is the last day of Azar", to_greg(1405, 10, 3) == dt.date(2026, 12, 24) and to_greg(1405, 9, 30) == dt.date(2026, 12, 21))
check("Farvardin 1405 contains 2026-04-01; Ordibehesht 1405 contains 2026-05-01",
      to_greg(1405, 1, 1) <= dt.date(2026, 4, 1) <= to_greg(1405, 1, 31) and to_greg(1405, 2, 1) <= dt.date(2026, 5, 1) <= to_greg(1405, 2, 31))

# round trip over 60 years (self-consistency of the model)
def from_greg(d):
    y = 1378
    while nowruz(y + 1) <= d:
        y += 1
    off = (d - nowruz(y)).days
    m = 1
    while off >= month_len(y, m):
        off -= month_len(y, m); m += 1
    return y, m, off + 1
ok, d = True, dt.date(2000, 1, 1)
while d <= dt.date(2060, 12, 31):
    y, m, dd = from_greg(d)
    ok &= to_greg(y, m, dd) == d and 1 <= m <= 12 and 1 <= dd <= month_len(y, m)
    d += dt.timedelta(days=1)
check("round trip of every day 2000-01-01..2060-12-31 in the model", ok)

print()
print("FAILED: %s" % failures if failures else "ALL CALENDAR CHECKS PASSED")
raise SystemExit(1 if failures else 0)
