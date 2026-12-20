using AccountingERP.Shared.Calendar;

namespace AccountingERP.UnitTests.Shared;

public class JalaliDateTests
{
    [Theory]
    [InlineData(1399, 2020, 3, 20)]
    [InlineData(1400, 2021, 3, 21)]
    [InlineData(1401, 2022, 3, 21)]
    [InlineData(1402, 2023, 3, 21)]
    [InlineData(1403, 2024, 3, 20)]
    [InlineData(1404, 2025, 3, 21)]
    [InlineData(1405, 2026, 3, 21)]
    [InlineData(1406, 2027, 3, 21)]
    public void Nowruz_FallsOnTheOfficialGregorianDate(int jalaliYear, int year, int month, int day)
    {
        var nowruz = new JalaliDate(jalaliYear, 1, 1);
        var gregorian = new DateOnly(year, month, day);

        Assert.Equal(gregorian, nowruz.ToDateOnly());
        Assert.Equal(nowruz, JalaliDate.FromDateOnly(gregorian));
    }

    [Theory]
    [InlineData(1399, true)]
    [InlineData(1400, false)]
    [InlineData(1403, true)]
    [InlineData(1404, false)]
    [InlineData(1405, false)]
    [InlineData(1408, true)]
    public void IsLeapYear_MatchesTheOfficialCalendar(int year, bool expected)
    {
        Assert.Equal(expected, JalaliDate.IsLeapYear(year));
    }

    [Fact]
    public void LastDayOfALeapYear_IsEsfand30_AndTheNextDayIsNowruz()
    {
        var lastDay = new JalaliDate(1403, 12, 30);

        Assert.Equal(new DateOnly(2025, 3, 20), lastDay.ToDateOnly());
        Assert.Equal(new JalaliDate(1404, 1, 1), JalaliDate.FromDateOnly(new DateOnly(2025, 3, 21)));
    }

    [Fact]
    public void Esfand30_DoesNotExistInANormalYear()
    {
        Assert.False(JalaliDate.IsValid(1404, 12, 30));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JalaliDate(1404, 12, 30));
    }

    [Theory]
    [InlineData(1405, 13, 1)]
    [InlineData(1405, 0, 1)]
    [InlineData(1405, 7, 31)]
    [InlineData(1405, 1, 32)]
    [InlineData(1405, 1, 0)]
    [InlineData(0, 1, 1)]
    public void InvalidDates_AreRejected(int year, int month, int day)
    {
        Assert.False(JalaliDate.IsValid(year, month, day));
    }

    [Fact]
    public void MonthLengths_AreSix31_FiveOf30_AndEsfand()
    {
        for (var month = 1; month <= 6; month++)
        {
            Assert.Equal(31, JalaliDate.DaysInMonth(1405, month));
        }

        for (var month = 7; month <= 11; month++)
        {
            Assert.Equal(30, JalaliDate.DaysInMonth(1405, month));
        }

        Assert.Equal(29, JalaliDate.DaysInMonth(1405, 12));
        Assert.Equal(30, JalaliDate.DaysInMonth(1403, 12));
    }

    [Fact]
    public void AzarThird1405_IsNovember24_2026_ATuesday()
    {
        var jalali = new JalaliDate(1405, 9, 3);
        var gregorian = new DateOnly(2026, 11, 24);

        Assert.Equal(gregorian, jalali.ToDateOnly());
        Assert.Equal(jalali, JalaliDate.FromDateOnly(gregorian));
        Assert.Equal("آذر", jalali.MonthName);
        Assert.Equal("سه\u200Cشنبه", JalaliDate.GetWeekdayName(gregorian.DayOfWeek));
    }

    [Fact]
    public void FromDateOnly_ThenToDateOnly_RoundTripsEveryDayForSixtyYears()
    {
        var day = new DateOnly(2000, 1, 1);
        var end = new DateOnly(2060, 12, 31);
        while (day <= end)
        {
            var jalali = JalaliDate.FromDateOnly(day);
            Assert.True(JalaliDate.IsValid(jalali.Year, jalali.Month, jalali.Day));
            Assert.Equal(day, jalali.ToDateOnly());
            day = day.AddDays(1);
        }
    }

    [Fact]
    public void TryFromDateOnly_ReturnsFalseBeforeTheCalendarEpoch()
    {
        Assert.False(JalaliDate.TryFromDateOnly(DateOnly.MinValue, out _));
        Assert.True(JalaliDate.TryFromDateOnly(new DateOnly(2026, 11, 24), out var date));
        Assert.Equal(1405, date.Year);
    }

    [Theory]
    [InlineData("1405/09/03")]
    [InlineData("1405/9/3")]
    [InlineData("1405-09-03")]
    [InlineData("\u06F1\u06F4\u06F0\u06F5/\u06F0\u06F9/\u06F0\u06F3")]
    public void Parse_AcceptsCommonFormats(string text)
    {
        Assert.True(JalaliDate.TryParse(text, out var date));
        Assert.Equal(new JalaliDate(1405, 9, 3), date);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1405/13/01")]
    [InlineData("1405/09")]
    [InlineData("1405/09/03/01")]
    [InlineData("1404/12/30")]
    public void Parse_RejectsInvalidText(string text)
    {
        Assert.False(JalaliDate.TryParse(text, out _));
        Assert.Throws<FormatException>(() => JalaliDate.Parse(text));
    }

    [Fact]
    public void Formatting_SupportsAsciiAndPersianDigits()
    {
        var date = new JalaliDate(1405, 9, 3);

        Assert.Equal("1405/09/03", date.ToString());
        Assert.Equal("\u06F1\u06F4\u06F0\u06F5/\u06F0\u06F9/\u06F0\u06F3", date.ToString(true));
        Assert.Equal("\u06F3 آذر \u06F1\u06F4\u06F0\u06F5", date.ToLongString());
    }

    [Fact]
    public void Dates_AreOrderedByYearMonthDay()
    {
        var earlier = new JalaliDate(1405, 9, 3);
        var sameDay = new JalaliDate(1405, 9, 3);
        var later = new JalaliDate(1405, 10, 1);

        Assert.True(earlier < later);
        Assert.True(later > earlier);
        Assert.True(earlier <= sameDay);
        Assert.True(earlier >= sameDay);
        Assert.Equal(-1, Math.Sign(earlier.CompareTo(later)));
    }

    [Fact]
    public void DefaultValue_IsMarkedAndCannotBeConverted()
    {
        var empty = default(JalaliDate);

        Assert.True(empty.IsDefault);
        Assert.Throws<InvalidOperationException>(() => empty.ToDateOnly());
    }
}
