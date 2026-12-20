namespace AccountingERP.Shared.Performance;

public enum PerformanceTier
{
    Low = 1,
    Normal = 2,
    High = 3
}

/// <summary>
/// Everything the application tunes to the computer it runs on: list page sizes and SQLite memory settings.
/// The tier is detected from memory and processor count (and can be overridden by the user).
/// </summary>
public sealed record PerformanceProfile(
    PerformanceTier Tier,
    int ListPageSize,
    int ReportPageSize,
    int SqliteCacheKiB,
    long SqliteMmapBytes,
    bool SqliteTempInMemory)
{
    public static PerformanceProfile For(PerformanceTier tier) => tier switch
    {
        PerformanceTier.Low => new PerformanceProfile(PerformanceTier.Low, 50, 100, 2_000, 0, false),
        PerformanceTier.High => new PerformanceProfile(PerformanceTier.High, 500, 1_000, 65_536, 268_435_456, true),
        _ => new PerformanceProfile(PerformanceTier.Normal, 200, 400, 16_384, 67_108_864, false)
    };

    /// <summary>Low: under 3 GiB of memory or at most 2 cores. Normal: under 7 GiB or at most 4 cores. Otherwise High.</summary>
    public static PerformanceTier Detect(long totalMemoryBytes, int processorCount)
    {
        const long gibibyte = 1024L * 1024L * 1024L;
        if (totalMemoryBytes < 3 * gibibyte || processorCount <= 2)
        {
            return PerformanceTier.Low;
        }

        if (totalMemoryBytes < 7 * gibibyte || processorCount <= 4)
        {
            return PerformanceTier.Normal;
        }

        return PerformanceTier.High;
    }
}

/// <summary>
/// Self-tuning page size: halves when a page loads slowly, grows by half when it loads fast,
/// always staying between the minimum and the maximum of the profile.
/// </summary>
public sealed class AdaptivePageSize
{
    private readonly int _minimum;
    private readonly int _maximum;
    private readonly TimeSpan _slow;
    private readonly TimeSpan _fast;

    public AdaptivePageSize(int initial, int minimum, int maximum, TimeSpan? slow = null, TimeSpan? fast = null)
    {
        if (minimum < 1 || maximum < minimum)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum));
        }

        _minimum = minimum;
        _maximum = maximum;
        _slow = slow ?? TimeSpan.FromMilliseconds(400);
        _fast = fast ?? TimeSpan.FromMilliseconds(120);
        Current = Math.Clamp(initial, minimum, maximum);
    }

    public int Current { get; private set; }

    /// <summary>Tell it how long the last page took to load.</summary>
    public void Report(TimeSpan loadTime)
    {
        if (loadTime > _slow)
        {
            Current = Math.Max(_minimum, Current / 2);
        }
        else if (loadTime < _fast)
        {
            Current = Math.Min(_maximum, Current + Math.Max(1, Current / 2));
        }
    }
}
