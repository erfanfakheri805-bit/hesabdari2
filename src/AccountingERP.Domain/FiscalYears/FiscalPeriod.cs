namespace AccountingERP.Domain.FiscalYears;

/// <summary>One month of a fiscal year (aligned with Jalali months). A locked period rejects postings.</summary>
public sealed class FiscalPeriod
{
    private FiscalPeriod()
    {
    }

    public Guid Id { get; private set; }

    public Guid FiscalYearId { get; private set; }

    public int Number { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public FiscalPeriodStatus Status { get; private set; }

    public long Version { get; private set; }

    public bool Contains(DateOnly date) => date >= StartDate && date <= EndDate;

    internal static FiscalPeriod Create(Guid fiscalYearId, int number, DateOnly start, DateOnly end)
    {
        return new FiscalPeriod
        {
            Id = Common.Ids.New(),
            FiscalYearId = fiscalYearId,
            Number = number,
            StartDate = start,
            EndDate = end,
            Status = FiscalPeriodStatus.Open,
            Version = 1
        };
    }

    internal void Lock()
    {
        Status = FiscalPeriodStatus.Locked;
        Version++;
    }

    internal void Unlock()
    {
        Status = FiscalPeriodStatus.Open;
        Version++;
    }
}
