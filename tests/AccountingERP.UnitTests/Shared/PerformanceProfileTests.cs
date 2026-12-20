using AccountingERP.Shared.Performance;

namespace AccountingERP.UnitTests.Shared;

public class PerformanceProfileTests
{
    private const long Gibibyte = 1024L * 1024L * 1024L;

    [Theory]
    [InlineData(2, 4, PerformanceTier.Low)]
    [InlineData(8, 2, PerformanceTier.Low)]
    [InlineData(4, 1, PerformanceTier.Low)]
    [InlineData(3, 4, PerformanceTier.Normal)]
    [InlineData(4, 4, PerformanceTier.Normal)]
    [InlineData(8, 4, PerformanceTier.Normal)]
    [InlineData(6, 8, PerformanceTier.Normal)]
    [InlineData(8, 8, PerformanceTier.High)]
    [InlineData(16, 12, PerformanceTier.High)]
    public void Detect_ChoosesATierFromMemoryAndCores(int gibibytes, int cores, PerformanceTier expected)
    {
        Assert.Equal(expected, PerformanceProfile.Detect(gibibytes * Gibibyte, cores));
    }

    [Fact]
    public void Detect_TreatsJustUnderThreeGibibytesAsLow()
    {
        Assert.Equal(PerformanceTier.Low, PerformanceProfile.Detect((3 * Gibibyte) - 1, 8));
        Assert.Equal(PerformanceTier.Normal, PerformanceProfile.Detect(3 * Gibibyte, 8));
    }

    [Fact]
    public void Profiles_GrowWithTheTier_AndAWeakComputerUsesNoMemoryMapping()
    {
        var low = PerformanceProfile.For(PerformanceTier.Low);
        var normal = PerformanceProfile.For(PerformanceTier.Normal);
        var high = PerformanceProfile.For(PerformanceTier.High);

        Assert.True(low.ListPageSize < normal.ListPageSize && normal.ListPageSize < high.ListPageSize);
        Assert.True(low.ReportPageSize < normal.ReportPageSize && normal.ReportPageSize < high.ReportPageSize);
        Assert.True(low.SqliteCacheKiB < normal.SqliteCacheKiB && normal.SqliteCacheKiB < high.SqliteCacheKiB);
        Assert.Equal(0, low.SqliteMmapBytes);
        Assert.False(low.SqliteTempInMemory);
        Assert.Equal(PerformanceTier.Low, low.Tier);
    }
}

public class AdaptivePageSizeTests
{
    [Fact]
    public void ASlowPage_HalvesTheSize_NeverBelowTheMinimum()
    {
        var size = new AdaptivePageSize(initial: 200, minimum: 50, maximum: 500);

        size.Report(TimeSpan.FromSeconds(1));
        Assert.Equal(100, size.Current);
        size.Report(TimeSpan.FromSeconds(1));
        Assert.Equal(50, size.Current);
        size.Report(TimeSpan.FromSeconds(1));
        Assert.Equal(50, size.Current);
    }

    [Fact]
    public void AFastPage_GrowsTheSize_NeverAboveTheMaximum()
    {
        var size = new AdaptivePageSize(initial: 200, minimum: 50, maximum: 500);

        size.Report(TimeSpan.FromMilliseconds(10));
        Assert.Equal(300, size.Current);
        size.Report(TimeSpan.FromMilliseconds(10));
        Assert.Equal(450, size.Current);
        size.Report(TimeSpan.FromMilliseconds(10));
        Assert.Equal(500, size.Current);
    }

    [Fact]
    public void AModeratePage_LeavesTheSizeAlone()
    {
        var size = new AdaptivePageSize(initial: 200, minimum: 50, maximum: 500);

        size.Report(TimeSpan.FromMilliseconds(250));

        Assert.Equal(200, size.Current);
    }

    [Fact]
    public void TheInitialSize_IsClampedIntoTheRange()
    {
        Assert.Equal(50, new AdaptivePageSize(10, 50, 500).Current);
        Assert.Equal(500, new AdaptivePageSize(9000, 50, 500).Current);
    }

    [Fact]
    public void AnInvalidRange_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AdaptivePageSize(10, 0, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AdaptivePageSize(10, 100, 50));
    }

    [Fact]
    public void ACustomSlowThreshold_IsHonored()
    {
        var size = new AdaptivePageSize(100, 10, 1000, slow: TimeSpan.FromMilliseconds(50), fast: TimeSpan.FromMilliseconds(5));

        size.Report(TimeSpan.FromMilliseconds(60));

        Assert.Equal(50, size.Current);
    }
}
