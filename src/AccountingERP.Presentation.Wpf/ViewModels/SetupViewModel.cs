using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Input;
using AccountingERP.Application.Companies;
using AccountingERP.Domain.Common;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Shared.Calendar;
using AccountingERP.Shared.Persian;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf.ViewModels;

/// <summary>First run: create the company, its fiscal year and the standard chart of accounts.</summary>
public sealed class SetupViewModel : ViewModelBase
{
    private readonly ServiceRunner _runner;
    private readonly Action<CurrentContext> _completed;

    public SetupViewModel(ServiceRunner runner, Action<CurrentContext> completed)
    {
        _runner = runner;
        _completed = completed;
        var year = JalaliDate.FromDateOnly(UiText.Today).Year;
        YearText = PersianText.ToPersianDigits(year.ToString(CultureInfo.InvariantCulture));
        CreateCommand = new AsyncRelayCommand(CreateAsync);
    }

    public string CompanyName { get; set; } = string.Empty;

    public string YearText { get; set; }

    public ICommand CreateCommand { get; }

    private Task CreateAsync() => ExecuteAsync(async () =>
    {
        if (!int.TryParse(PersianText.ToLatinDigits(YearText).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var year))
        {
            throw new DomainException(
                ErrorCodes.SetupYearInvalid,
                "The fiscal year is not a number.",
                ("min", CompanyService.FirstSupportedYear),
                ("max", CompanyService.LastSupportedYear));
        }

        var name = CompanyName;
        var context = await _runner.RunAsync(provider =>
            provider.GetRequiredService<CompanyService>().CreateAsync(name, year, AppUser.Name));
        _completed(context);
    });
}
