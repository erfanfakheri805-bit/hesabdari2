using AccountingERP.Domain.Common;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Shared.Calendar;

namespace AccountingERP.UnitTests.Domain;

public class FiscalYearTests
{
    private static readonly Guid CompanyId = Guid.NewGuid();

    private static FiscalYear OpenYear()
    {
        var year = FiscalYear.CreateForJalaliYear(CompanyId, 1405);
        year.Open();
        return year;
    }

    private static int Length(FiscalPeriod period) => period.EndDate.DayNumber - period.StartDate.DayNumber + 1;

    [Fact]
    public void CreateForJalaliYear_1405_HasTwelveContiguousMonthlyPeriods()
    {
        var year = FiscalYear.CreateForJalaliYear(CompanyId, 1405);

        Assert.Equal(new DateOnly(2026, 3, 21), year.StartDate);
        Assert.Equal(new DateOnly(2027, 3, 20), year.EndDate);
        Assert.Equal(FiscalYearStatus.Draft, year.Status);
        Assert.Equal(12, year.Periods.Count);
        Assert.Equal(Enumerable.Range(1, 12).ToArray(), year.Periods.Select(period => period.Number).ToArray());
        for (var i = 1; i < year.Periods.Count; i++)
        {
            Assert.Equal(year.Periods[i - 1].EndDate.AddDays(1), year.Periods[i].StartDate);
        }

        Assert.Equal(
            new[] { 31, 31, 31, 31, 31, 31, 30, 30, 30, 30, 30, 29 },
            year.Periods.Select(Length).ToArray());
        Assert.All(year.Periods, period => Assert.Equal(FiscalPeriodStatus.Open, period.Status));
        Assert.Equal("\u0633\u0627\u0644 \u0645\u0627\u0644\u06CC \u06F1\u06F4\u06F0\u06F5", year.Title);
    }

    [Fact]
    public void LeapYear_1403_EndsOnEsfand30()
    {
        var year = FiscalYear.CreateForJalaliYear(CompanyId, 1403);

        Assert.Equal(new DateOnly(2024, 3, 20), year.StartDate);
        Assert.Equal(new DateOnly(2025, 3, 20), year.EndDate);
        Assert.Equal(30, Length(year.Periods[11]));
    }

    [Fact]
    public void CustomStart_FirstOfMehr1405_RunsTwelveMonths()
    {
        var year = FiscalYear.CreateStartingAt(CompanyId, new JalaliDate(1405, 7, 1));

        Assert.Equal(new DateOnly(2026, 9, 23), year.StartDate);
        Assert.Equal(new DateOnly(2027, 9, 22), year.EndDate);
        Assert.Equal(12, year.Periods.Count);
    }

    [Fact]
    public void Start_NotOnTheFirstOfAMonth_IsRejected()
    {
        var error = Assert.Throws<DomainException>(
            () => FiscalYear.CreateStartingAt(CompanyId, new JalaliDate(1405, 1, 2)));

        Assert.Equal(ErrorCodes.FiscalStartInvalid, error.Code);
        Assert.Equal(
            ErrorCodes.FiscalStartInvalid,
            Assert.Throws<DomainException>(() => FiscalYear.CreateStartingAt(CompanyId, default)).Code);
    }

    [Fact]
    public void Status_FollowsDraftOpenClosedLocked()
    {
        var year = FiscalYear.CreateForJalaliYear(CompanyId, 1405);

        year.Open();
        Assert.Equal(FiscalYearStatus.Open, year.Status);
        year.Close();
        Assert.Equal(FiscalYearStatus.Closed, year.Status);
        year.Reopen();
        Assert.Equal(FiscalYearStatus.Open, year.Status);
        year.Close();
        year.Lock();
        Assert.Equal(FiscalYearStatus.Locked, year.Status);
        year.Unlock();
        Assert.Equal(FiscalYearStatus.Closed, year.Status);
    }

    [Fact]
    public void InvalidStatusChanges_AreRejected()
    {
        var draft = FiscalYear.CreateForJalaliYear(CompanyId, 1405);
        Assert.Equal(ErrorCodes.FiscalInvalidTransition, Assert.Throws<DomainException>(() => draft.Close()).Code);
        Assert.Equal(ErrorCodes.FiscalInvalidTransition, Assert.Throws<DomainException>(() => draft.Lock()).Code);

        var open = OpenYear();
        Assert.Equal(ErrorCodes.FiscalInvalidTransition, Assert.Throws<DomainException>(() => open.Lock()).Code);
        Assert.Equal(ErrorCodes.FiscalInvalidTransition, Assert.Throws<DomainException>(() => open.Open()).Code);

        var locked = OpenYear();
        locked.Close();
        locked.Lock();
        Assert.Equal(ErrorCodes.FiscalInvalidTransition, Assert.Throws<DomainException>(() => locked.Reopen()).Code);
    }

    [Fact]
    public void EnsurePostingAllowed_RequiresAnOpenYear()
    {
        var date = new DateOnly(2026, 11, 24);
        var draft = FiscalYear.CreateForJalaliYear(CompanyId, 1405);
        Assert.Equal(ErrorCodes.FiscalNotOpen, Assert.Throws<DomainException>(() => draft.EnsurePostingAllowed(date)).Code);

        var closed = OpenYear();
        closed.Close();
        Assert.Equal(ErrorCodes.FiscalNotOpen, Assert.Throws<DomainException>(() => closed.EnsurePostingAllowed(date)).Code);

        OpenYear().EnsurePostingAllowed(date);
    }

    [Fact]
    public void EnsurePostingAllowed_AcceptsTheFirstAndLastDayOnly()
    {
        var year = OpenYear();

        year.EnsurePostingAllowed(new DateOnly(2026, 3, 21));
        year.EnsurePostingAllowed(new DateOnly(2027, 3, 20));
        Assert.Equal(
            ErrorCodes.FiscalDateOutOfRange,
            Assert.Throws<DomainException>(() => year.EnsurePostingAllowed(new DateOnly(2026, 3, 20))).Code);
        Assert.Equal(
            ErrorCodes.FiscalDateOutOfRange,
            Assert.Throws<DomainException>(() => year.EnsurePostingAllowed(new DateOnly(2027, 3, 21))).Code);
    }

    [Fact]
    public void LockedPeriod_RejectsPostings_UntilUnlocked()
    {
        var year = OpenYear();
        var inFarvardin = new DateOnly(2026, 4, 1);
        var inOrdibehesht = new DateOnly(2026, 5, 1);

        year.LockPeriod(1);

        var error = Assert.Throws<DomainException>(() => year.EnsurePostingAllowed(inFarvardin));
        Assert.Equal(ErrorCodes.FiscalPeriodLocked, error.Code);
        Assert.Equal(1, error.Args["period"]);
        year.EnsurePostingAllowed(inOrdibehesht);

        year.UnlockPeriod(1);
        year.EnsurePostingAllowed(inFarvardin);
    }

    [Fact]
    public void UnknownPeriod_IsRejected()
    {
        var year = OpenYear();

        Assert.Equal(ErrorCodes.FiscalPeriodNotFound, Assert.Throws<DomainException>(() => year.LockPeriod(13)).Code);
        Assert.Equal(ErrorCodes.FiscalPeriodNotFound, Assert.Throws<DomainException>(() => year.UnlockPeriod(0)).Code);
    }

    [Fact]
    public void FindPeriod_ReturnsTheMonthContainingTheDate()
    {
        var year = OpenYear();

        var azar = year.FindPeriod(new DateOnly(2026, 11, 24));

        Assert.NotNull(azar);
        Assert.Equal(9, azar!.Number);
        Assert.Null(year.FindPeriod(new DateOnly(2030, 1, 1)));
        Assert.True(year.Contains(new DateOnly(2026, 11, 24)));
        Assert.False(year.Contains(new DateOnly(2030, 1, 1)));
    }
}
