using AccountingERP.Domain.Common;
using AccountingERP.Shared.Calendar;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Domain.FiscalYears;

/// <summary>
/// A fiscal year made of 12 consecutive Jalali months. The usual Iranian year starts on 1 Farvardin,
/// but any first-of-month start is supported. Status: Draft → Open ⇄ Closed → Locked.
/// </summary>
public sealed class FiscalYear
{
    private readonly List<FiscalPeriod> _periods = new();

    private FiscalYear()
    {
        Title = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid CompanyId { get; private set; }

    public string Title { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public FiscalYearStatus Status { get; private set; }

    public long Version { get; private set; }

    public IReadOnlyList<FiscalPeriod> Periods => _periods;

    public static FiscalYear CreateForJalaliYear(Guid companyId, int jalaliYear, string? title = null, Guid? id = null) =>
        CreateStartingAt(companyId, new JalaliDate(jalaliYear, 1, 1), title, id);

    public static FiscalYear CreateStartingAt(Guid companyId, JalaliDate firstDay, string? title = null, Guid? id = null)
    {
        if (firstDay.IsDefault || firstDay.Day != 1)
        {
            throw new DomainException(
                ErrorCodes.FiscalStartInvalid,
                "A fiscal year must start on the first day of a Jalali month.");
        }

        var fiscalYear = new FiscalYear
        {
            Id = id ?? Ids.New(),
            CompanyId = companyId,
            Status = FiscalYearStatus.Draft,
            Version = 1
        };

        var year = firstDay.Year;
        var month = firstDay.Month;
        for (var number = 1; number <= 12; number++)
        {
            var start = new JalaliDate(year, month, 1);
            var end = new JalaliDate(year, month, JalaliDate.DaysInMonth(year, month));
            fiscalYear._periods.Add(FiscalPeriod.Create(fiscalYear.Id, number, start.ToDateOnly(), end.ToDateOnly()));
            month++;
            if (month > 12)
            {
                month = 1;
                year++;
            }
        }

        fiscalYear.StartDate = fiscalYear._periods[0].StartDate;
        fiscalYear.EndDate = fiscalYear._periods[fiscalYear._periods.Count - 1].EndDate;
        fiscalYear.Title = string.IsNullOrWhiteSpace(title)
            ? DefaultTitle(firstDay)
            : PersianText.NormalizeLetters(title).Trim();
        return fiscalYear;
    }

    public bool Contains(DateOnly date) => date >= StartDate && date <= EndDate;

    public FiscalPeriod? FindPeriod(DateOnly date)
    {
        foreach (var period in _periods)
        {
            if (period.Contains(date))
            {
                return period;
            }
        }

        return null;
    }

    public void Open() => Transition(FiscalYearStatus.Draft, FiscalYearStatus.Open);

    public void Close() => Transition(FiscalYearStatus.Open, FiscalYearStatus.Closed);

    public void Reopen() => Transition(FiscalYearStatus.Closed, FiscalYearStatus.Open);

    public void Lock() => Transition(FiscalYearStatus.Closed, FiscalYearStatus.Locked);

    public void Unlock() => Transition(FiscalYearStatus.Locked, FiscalYearStatus.Closed);

    public void LockPeriod(int number)
    {
        GetPeriod(number).Lock();
        Version++;
    }

    public void UnlockPeriod(int number)
    {
        GetPeriod(number).Unlock();
        Version++;
    }

    /// <summary>Throws when a journal entry dated <paramref name="date"/> may not be created or posted.</summary>
    public void EnsurePostingAllowed(DateOnly date)
    {
        if (Status != FiscalYearStatus.Open)
        {
            throw new DomainException(
                ErrorCodes.FiscalNotOpen,
                $"The fiscal year is {Status}; posting requires an open fiscal year.",
                ("status", Status));
        }

        var period = FindPeriod(date);
        if (period is null)
        {
            throw new DomainException(
                ErrorCodes.FiscalDateOutOfRange,
                "The date is outside the fiscal year.",
                ("date", date));
        }

        if (period.Status == FiscalPeriodStatus.Locked)
        {
            throw new DomainException(
                ErrorCodes.FiscalPeriodLocked,
                $"Fiscal period {period.Number} is locked.",
                ("period", period.Number));
        }
    }

    private FiscalPeriod GetPeriod(int number)
    {
        foreach (var period in _periods)
        {
            if (period.Number == number)
            {
                return period;
            }
        }

        throw new DomainException(ErrorCodes.FiscalPeriodNotFound, $"Fiscal period {number} does not exist.");
    }

    private void Transition(FiscalYearStatus expectedFrom, FiscalYearStatus to)
    {
        if (Status != expectedFrom)
        {
            throw new DomainException(
                ErrorCodes.FiscalInvalidTransition,
                $"Cannot change the fiscal year from {Status} to {to}.",
                ("from", Status),
                ("to", to));
        }

        Status = to;
        Version++;
    }

    private static string DefaultTitle(JalaliDate firstDay)
    {
        var text = firstDay.Month == 1
            ? $"سال مالی {firstDay.Year}"
            : $"سال مالی {firstDay.Year}-{firstDay.Year + 1}";
        return PersianText.ToPersianDigits(text);
    }
}
