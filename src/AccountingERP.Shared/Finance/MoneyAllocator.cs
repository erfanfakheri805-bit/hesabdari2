namespace AccountingERP.Shared.Finance;

/// <summary>
/// Splits an amount across weights so that the parts add up to the total exactly
/// (largest-remainder method; ties go to the lower index, so results are deterministic).
/// Used for installment schedules, tax distribution and cost allocation.
/// </summary>
public static class MoneyAllocator
{
    public static decimal[] Allocate(decimal total, IReadOnlyList<decimal> weights, int decimals)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (weights.Count == 0)
        {
            throw new ArgumentException("At least one weight is required.", nameof(weights));
        }

        if (decimals < 0 || decimals > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(decimals));
        }

        decimal weightSum = 0m;
        foreach (var weight in weights)
        {
            if (weight < 0m)
            {
                throw new ArgumentException("Weights must not be negative.", nameof(weights));
            }

            weightSum += weight;
        }

        if (weightSum <= 0m)
        {
            throw new ArgumentException("The sum of the weights must be positive.", nameof(weights));
        }

        decimal scale = 1m;
        for (var i = 0; i < decimals; i++)
        {
            scale *= 10m;
        }

        var sign = total < 0m ? -1m : 1m;
        var totalUnits = Math.Abs(total) * scale;
        if (decimal.Truncate(totalUnits) != totalUnits)
        {
            throw new ArgumentException("The total has more decimal places than allowed.", nameof(total));
        }

        var count = weights.Count;
        var floors = new decimal[count];
        var fractions = new decimal[count];
        decimal floorSum = 0m;
        for (var i = 0; i < count; i++)
        {
            var exactUnits = totalUnits * weights[i] / weightSum;
            var floorUnits = decimal.Floor(exactUnits);
            floors[i] = floorUnits;
            fractions[i] = exactUnits - floorUnits;
            floorSum += floorUnits;
        }

        var remainder = (long)(totalUnits - floorSum);
        var order = Enumerable.Range(0, count)
            .OrderByDescending(index => fractions[index])
            .ThenBy(index => index)
            .ToArray();
        for (var k = 0; k < remainder; k++)
        {
            floors[order[k % count]] += 1m;
        }

        var result = new decimal[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = floors[i] == 0m ? 0m : sign * floors[i] / scale;
        }

        return result;
    }
}
