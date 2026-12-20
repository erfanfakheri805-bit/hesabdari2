using System;
using System.Collections;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using AccountingERP.Application.Localization;
using AccountingERP.Domain.Accounts;
using AccountingERP.Shared.Calendar;
using AccountingERP.Shared.Finance;
using AccountingERP.Shared.Persian;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf.Services;

/// <summary>Runs every use case in its own dependency-injection scope (one DbContext, one transaction).</summary>
public sealed class ServiceRunner
{
    private readonly IServiceProvider _root;

    public ServiceRunner(IServiceProvider root)
    {
        _root = root;
    }

    public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = _root.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public async Task ExecuteAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = _root.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }
}

/// <summary>The user who is working (recorded in the audit trail).</summary>
public static class AppUser
{
    public static string Name { get; } = Environment.UserName;
}

/// <summary>Persian formatting of what the screens show.</summary>
public static class UiText
{
    /// <summary>The display unit (rial or toman); stored amounts never change.</summary>
    public static CurrencyDisplayUnit Unit { get; set; } = CurrencyDisplayUnit.Rial;

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    public static string Amount(decimal value) => AmountFormatter.Format(value, Unit);

    public static string Number(long value) => PersianText.ToPersianDigits(value.ToString(CultureInfo.InvariantCulture));

    public static string Number(long? value) => value.HasValue ? Number(value.Value) : string.Empty;

    /// <summary>Jalali date with Persian digits, for example ۱۴۰۵/۰۹/۰۵.</summary>
    public static string Date(DateOnly date) =>
        JalaliDate.TryFromDateOnly(date, out var jalali)
            ? jalali.ToString(persianDigits: true)
            : date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Jalali date with ASCII digits, for files that Excel reads.</summary>
    public static string DateAscii(DateOnly date) =>
        JalaliDate.TryFromDateOnly(date, out var jalali)
            ? jalali.ToString(persianDigits: false)
            : date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A running balance: the absolute amount followed by بدهکار or بستانکار.</summary>
    public static string Balance(decimal net)
    {
        if (net == 0m)
        {
            return Amount(0m);
        }

        return Amount(Math.Abs(net)) + " " + FaLabels.Of(net > 0m ? BalanceSide.Debit : BalanceSide.Credit);
    }

    /// <summary>Indents a title by account level (non-breaking spaces survive in grids).</summary>
    public static string Indent(AccountLevel level, string title) =>
        new string('\u00A0', ((int)level - 1) * 4) + title;
}

/// <summary>Shows the opposite of a boolean as visibility (visible when false).</summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool flag && flag ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visible when there is nothing to show: null, empty text, zero or an empty list (for "nothing here yet" panels).</summary>
public sealed class EmptyToVisibleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        EmptyCheck.IsEmpty(value) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visible when there is something to show (the opposite of <see cref="EmptyToVisibleConverter"/>).</summary>
public sealed class NotEmptyToVisibleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        EmptyCheck.IsEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

internal static class EmptyCheck
{
    public static bool IsEmpty(object? value) => value switch
    {
        null => true,
        string text => text.Length == 0,
        int number => number == 0,
        long number => number == 0,
        ICollection items => items.Count == 0,
        _ => false
    };
}

