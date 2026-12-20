using System.Globalization;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Shared.Calendar;

/// <summary>
/// A date in the Jalali (Solar Hijri) calendar. Conversions use the .NET PersianCalendar
/// (33-year arithmetic rule), which matches the official Iranian calendar for current business years.
/// Gregorian dates stay the internal representation everywhere else (DateOnly).
/// </summary>
public readonly record struct JalaliDate : IComparable<JalaliDate>
{
    private const int MaxYear = 9377;

    private static readonly PersianCalendar SolarCalendar = new();

    private static readonly string[] MonthNames =
    {
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    };

    private static readonly char[] DateSeparators = { '/', '-', '.', '\u066B' };

    public JalaliDate(int year, int month, int day)
    {
        if (!IsValid(year, month, day))
        {
            throw new ArgumentOutOfRangeException(
                nameof(day),
                string.Create(CultureInfo.InvariantCulture, $"Invalid Jalali date {year}/{month}/{day}."));
        }

        Year = year;
        Month = month;
        Day = day;
    }

    public int Year { get; }

    public int Month { get; }

    public int Day { get; }

    /// <summary>True for <c>default(JalaliDate)</c>, which is not a real date.</summary>
    public bool IsDefault => Year == 0;

    public string MonthName => GetMonthName(Month);

    public static bool IsValid(int year, int month, int day)
    {
        if (year < 1 || year > MaxYear || month < 1 || month > 12 || day < 1)
        {
            return false;
        }

        return day <= SolarCalendar.GetDaysInMonth(year, month);
    }

    public static bool IsLeapYear(int year) =>
        year >= 1 && year <= MaxYear && SolarCalendar.IsLeapYear(year);

    public static int DaysInMonth(int year, int month)
    {
        if (year < 1 || year > MaxYear || month < 1 || month > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month));
        }

        return SolarCalendar.GetDaysInMonth(year, month);
    }

    public static string GetMonthName(int month)
    {
        if (month < 1 || month > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month));
        }

        return MonthNames[month - 1];
    }

    /// <summary>Persian weekday name (the week starts on Saturday).</summary>
    public static string GetWeekdayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Saturday => "شنبه",
        DayOfWeek.Sunday => "یکشنبه",
        DayOfWeek.Monday => "دوشنبه",
        DayOfWeek.Tuesday => "سه\u200Cشنبه",
        DayOfWeek.Wednesday => "چهارشنبه",
        DayOfWeek.Thursday => "پنجشنبه",
        _ => "جمعه"
    };

    public static JalaliDate FromDateOnly(DateOnly date)
    {
        var dateTime = date.ToDateTime(TimeOnly.MinValue);
        return new JalaliDate(
            SolarCalendar.GetYear(dateTime),
            SolarCalendar.GetMonth(dateTime),
            SolarCalendar.GetDayOfMonth(dateTime));
    }

    public static bool TryFromDateOnly(DateOnly date, out JalaliDate result)
    {
        try
        {
            result = FromDateOnly(date);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            result = default;
            return false;
        }
    }

    public DateOnly ToDateOnly()
    {
        if (IsDefault)
        {
            throw new InvalidOperationException("A default JalaliDate has no value.");
        }

        return DateOnly.FromDateTime(SolarCalendar.ToDateTime(Year, Month, Day, 0, 0, 0, 0));
    }

    /// <summary>Parses yyyy/MM/dd (also '-', '.'), with Persian or ASCII digits.</summary>
    public static bool TryParse(string? text, out JalaliDate date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = PersianText.ToLatinDigits(text).Trim().Split(DateSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3)
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var month) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var day))
        {
            return false;
        }

        if (!IsValid(year, month, day))
        {
            return false;
        }

        date = new JalaliDate(year, month, day);
        return true;
    }

    public static JalaliDate Parse(string text)
    {
        if (!TryParse(text, out var date))
        {
            throw new FormatException("The text is not a valid Jalali date (expected yyyy/MM/dd).");
        }

        return date;
    }

    public int CompareTo(JalaliDate other)
    {
        if (Year != other.Year)
        {
            return Year.CompareTo(other.Year);
        }

        if (Month != other.Month)
        {
            return Month.CompareTo(other.Month);
        }

        return Day.CompareTo(other.Day);
    }

    public static bool operator <(JalaliDate left, JalaliDate right) => left.CompareTo(right) < 0;

    public static bool operator >(JalaliDate left, JalaliDate right) => left.CompareTo(right) > 0;

    public static bool operator <=(JalaliDate left, JalaliDate right) => left.CompareTo(right) <= 0;

    public static bool operator >=(JalaliDate left, JalaliDate right) => left.CompareTo(right) >= 0;

    /// <summary>yyyy/MM/dd with ASCII digits.</summary>
    public override string ToString() => ToString(false);

    public string ToString(bool persianDigits)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{Year:0000}/{Month:00}/{Day:00}");
        return persianDigits ? PersianText.ToPersianDigits(text) : text;
    }

    /// <summary>Long form such as «۳ آذر ۱۴۰۵».</summary>
    public string ToLongString()
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{Day} {MonthName} {Year}");
        return PersianText.ToPersianDigits(text);
    }
}
