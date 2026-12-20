"""Python port of MoneyAllocator.Allocate: checks the examples used in the unit tests and fuzzes the invariants."""
from decimal import Decimal, getcontext, ROUND_FLOOR
import random

getcontext().prec = 28


def allocate(total, weights, decimals):
    total = Decimal(total)
    weights = [Decimal(w) for w in weights]
    if not weights or any(w < 0 for w in weights) or sum(weights) <= 0:
        raise ValueError("invalid weights")
    weight_sum = sum(weights)
    scale = Decimal(10) ** decimals
    sign = Decimal(-1) if total < 0 else Decimal(1)
    total_units = abs(total) * scale
    if total_units != total_units.to_integral_value():
        raise ValueError("too many decimals")
    floors, fractions, floor_sum = [], [], Decimal(0)
    for w in weights:
        exact = total_units * w / weight_sum
        fl = exact.to_integral_value(rounding=ROUND_FLOOR)
        floors.append(fl)
        fractions.append(exact - fl)
        floor_sum += fl
    remainder = int(total_units - floor_sum)
    order = sorted(range(len(weights)), key=lambda i: (-fractions[i], i))
    for k in range(remainder):
        floors[order[k % len(weights)]] += 1
    return [Decimal(0) if f == 0 else sign * f / scale for f in floors], remainder


failures = []
def check(name, cond):
    print(("PASS  " if cond else "FAIL  ") + name)
    if not cond:
        failures.append(name)

# examples from MoneyAllocatorTests
check("100 / [1,1,1] -> [34,33,33]", allocate(100, [1, 1, 1], 0)[0] == [34, 33, 33])
check("10.00 / [1,2] @2 -> [3.33, 6.67]", allocate(Decimal("10.00"), [1, 2], 2)[0] == [Decimal("3.33"), Decimal("6.67")])
check("1 / [7,0,3] -> [1,0,0]", allocate(1, [7, 0, 3], 0)[0] == [1, 0, 0])
check("-100 / [1,1,1] -> [-34,-33,-33]", allocate(-100, [1, 1, 1], 0)[0] == [-34, -33, -33])
parts = allocate(10_000_000, [1] * 12, 0)[0]
check("12 installments add up and differ by at most 1", sum(parts) == 10_000_000 and max(parts) - min(parts) <= 1)

# AlwaysSumsToTheTotal test body
weight_sets = [[1, 1, 1], [1, 2, 3], [Decimal("0.5"), Decimal("0.25"), Decimal("0.25")], [7, 0, 3], [1] * 7]
ok = True
for ws in weight_sets:
    for total in range(0, 1001):
        p, rem = allocate(total, ws, 0)
        ok &= (sum(p) == total) and all(x >= 0 for x in p) and rem < len(ws)
check("sum == total for 5 weight sets x 1001 totals (and remainder < count)", ok)

# fuzz: random decimals, negative totals, zero weights
random.seed(7)
ok = True
for _ in range(20000):
    n = random.randint(1, 9)
    ws = [random.choice([0, 1, 2, 3, 5, 7, 10, Decimal("0.5"), Decimal("1.25")]) for _ in range(n)]
    if sum(ws) <= 0:
        ws[0] = 1
    decimals = random.choice([0, 1, 2])
    total = Decimal(random.randint(-10**9, 10**9)) / (Decimal(10) ** decimals)
    p, rem = allocate(total, ws, decimals)
    exact = [abs(total) * Decimal(w) / sum(Decimal(x) for x in ws) for w in ws]
    unit = Decimal(1) / (Decimal(10) ** decimals)
    ok &= sum(p) == total
    ok &= all(abs(abs(pi) - e) < unit for pi, e in zip(p, exact))           # within one unit of the exact share
    ok &= all(pi == 0 for pi, w in zip(p, ws) if w == 0)                     # zero weight gets nothing
    ok &= all((pi >= 0) == (total >= 0) or pi == 0 for pi in p)             # sign follows the total
    ok &= allocate(total, ws, decimals)[0] == p                              # deterministic
check("20000 random cases: exact sum, within one unit of the exact share, zero weights get nothing, deterministic", ok)

print()
print("FAILED: %s" % failures if failures else "ALL ALLOCATOR CHECKS PASSED")
raise SystemExit(1 if failures else 0)
