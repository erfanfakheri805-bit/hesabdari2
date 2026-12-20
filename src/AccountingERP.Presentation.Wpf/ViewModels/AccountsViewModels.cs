using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using AccountingERP.Application.Accounts;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Localization;
using AccountingERP.Domain.Accounts;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Shared.Persian;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf.ViewModels;

public sealed class AccountRow
{
    public AccountRow(Account account)
    {
        Id = account.Id;
        IsActive = account.IsActive;
        CodeText = PersianText.ToPersianDigits(account.Code);
        Title = UiText.Indent(account.Level, account.Title);
        LevelText = FaLabels.Of(account.Level);
        NatureText = FaLabels.Of(account.Nature);
        NormalBalanceText = FaLabels.Of(account.NormalBalance);
        DetailText = account.RequiresDetail ? "بله" : string.Empty;
        ActiveText = account.IsActive ? "فعال" : "غیرفعال";
    }

    public Guid Id { get; }

    public bool IsActive { get; }

    public string CodeText { get; }

    public string Title { get; }

    public string LevelText { get; }

    public string NatureText { get; }

    public string NormalBalanceText { get; }

    public string DetailText { get; }

    public string ActiveText { get; }
}

public sealed record ParentOption(Guid Id, string Display, AccountLevel Level);

/// <summary>The chart of accounts (سرفصل حساب\u200Cها): list, add a child account, activate or deactivate.</summary>
public sealed class AccountsViewModel : ViewModelBase
{
    public override string PageTitle => "کدینگ دفاتر کل و معین";

    public override string PageSubtitle => "فهرست حساب‌های شما در سه سطح: گروه ← کل ← معین.";

    public override string HelpKey => "accounts";

    private readonly ServiceRunner _runner;
    private readonly IDialogService _dialogs;
    private readonly CurrentContext _context;
    private IReadOnlyList<Account> _accounts = Array.Empty<Account>();
    private ObservableCollection<AccountRow> _rows = new();
    private AccountRow? _selectedRow;
    private string _countText = string.Empty;

    public AccountsViewModel(ServiceRunner runner, IDialogService dialogs, CurrentContext context)
    {
        _runner = runner;
        _dialogs = dialogs;
        _context = context;
        NewCommand = new AsyncRelayCommand(NewAsync);
        ToggleActiveCommand = new AsyncRelayCommand(ToggleActiveAsync, () => SelectedRow is not null);
        RefreshCommand = new AsyncRelayCommand(() => ExecuteAsync(ReloadAsync));
    }

    public ObservableCollection<AccountRow> Rows
    {
        get => _rows;
        private set => SetProperty(ref _rows, value);
    }

    public AccountRow? SelectedRow
    {
        get => _selectedRow;
        set => SetProperty(ref _selectedRow, value);
    }

    public string CountText
    {
        get => _countText;
        private set => SetProperty(ref _countText, value);
    }

    public ICommand NewCommand { get; }

    public ICommand ToggleActiveCommand { get; }

    public ICommand RefreshCommand { get; }

    public override Task LoadAsync() => ExecuteAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        _accounts = await _runner.RunAsync(provider =>
            provider.GetRequiredService<ChartOfAccountsService>().ListAccountsAsync(_context.CompanyId));
        Rows = new ObservableCollection<AccountRow>(_accounts.Select(account => new AccountRow(account)));
        CountText = UiText.Number(_accounts.Count) + " حساب";
    }

    private async Task NewAsync()
    {
        var parents = _accounts
            .Where(account => account.Level != AccountLevel.Subsidiary && account.IsActive)
            .Select(account => new ParentOption(
                account.Id,
                PersianText.ToPersianDigits(account.Code) + " - " + account.Title + " (" + FaLabels.Of(account.Level) + ")",
                account.Level))
            .ToList();
        var dialog = new NewAccountViewModel(_runner, parents);
        if (_dialogs.ShowDialog(dialog) == true)
        {
            await ExecuteAsync(ReloadAsync);
        }
    }

    private Task ToggleActiveAsync() => ExecuteAsync(async () =>
    {
        var row = SelectedRow;
        if (row is null)
        {
            return;
        }

        var activate = !row.IsActive;
        await _runner.ExecuteAsync(provider =>
            provider.GetRequiredService<ChartOfAccountsService>().SetActiveAsync(row.Id, activate, AppUser.Name));
        await ReloadAsync();
    });
}

/// <summary>Adds a general account under a group, or a subsidiary account under a general account.</summary>
public sealed class NewAccountViewModel : DialogViewModelBase
{
    private readonly ServiceRunner _runner;
    private ParentOption? _selectedParent;
    private bool _requiresDetail;

    public NewAccountViewModel(ServiceRunner runner, IReadOnlyList<ParentOption> parents)
    {
        _runner = runner;
        ParentOptions = parents;
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        CancelCommand = new RelayCommand(() => Close(false));
    }

    public IReadOnlyList<ParentOption> ParentOptions { get; }

    public ParentOption? SelectedParent
    {
        get => _selectedParent;
        set
        {
            if (SetProperty(ref _selectedParent, value))
            {
                OnPropertyChanged(nameof(CanRequireDetail));
                if (!CanRequireDetail)
                {
                    RequiresDetail = false;
                }
            }
        }
    }

    public string Code { get; set; } = string.Empty;

    public string AccountTitle { get; set; } = string.Empty;

    /// <summary>Only a subsidiary account (a child of a general account) can require a detail account.</summary>
    public bool CanRequireDetail => _selectedParent?.Level == AccountLevel.General;

    public bool RequiresDetail
    {
        get => _requiresDetail;
        set => SetProperty(ref _requiresDetail, value);
    }

    public ICommand SaveCommand { get; }

    public ICommand CancelCommand { get; }

    private Task SaveAsync() => ExecuteAsync(async () =>
    {
        var parent = SelectedParent;
        if (parent is null)
        {
            ErrorMessage = "حساب والد را انتخاب کنید.";
            return;
        }

        var code = Code;
        var title = AccountTitle;
        var requiresDetail = RequiresDetail && CanRequireDetail;
        await _runner.RunAsync(provider => provider.GetRequiredService<ChartOfAccountsService>()
            .CreateChildAsync(parent.Id, code, title, AppUser.Name, null, requiresDetail));
        Close(true);
    });
}

public sealed class DetailRow
{
    public DetailRow(DetailAccount detail)
    {
        CodeText = PersianText.ToPersianDigits(detail.Code);
        Title = detail.Title;
        ActiveText = detail.IsActive ? "فعال" : "غیرفعال";
    }

    public string CodeText { get; }

    public string Title { get; }

    public string ActiveText { get; }
}

/// <summary>Floating detail accounts (حساب تفصیلی): customers, suppliers, partners ...</summary>
public sealed class DetailsViewModel : ViewModelBase
{
    public override string PageTitle => "حساب‌های تفصیلی (اشخاص)";

    public override string PageSubtitle => "برای نگه‌داری مانده هر مشتری، تأمین‌کننده یا شریک.";

    public override string HelpKey => "details";

    private readonly ServiceRunner _runner;
    private readonly IDialogService _dialogs;
    private readonly CurrentContext _context;
    private ObservableCollection<DetailRow> _rows = new();
    private string _countText = string.Empty;

    public DetailsViewModel(ServiceRunner runner, IDialogService dialogs, CurrentContext context)
    {
        _runner = runner;
        _dialogs = dialogs;
        _context = context;
        NewCommand = new AsyncRelayCommand(NewAsync);
        RefreshCommand = new AsyncRelayCommand(() => ExecuteAsync(ReloadAsync));
    }

    public ObservableCollection<DetailRow> Rows
    {
        get => _rows;
        private set => SetProperty(ref _rows, value);
    }

    public string CountText
    {
        get => _countText;
        private set => SetProperty(ref _countText, value);
    }

    public ICommand NewCommand { get; }

    public ICommand RefreshCommand { get; }

    public override Task LoadAsync() => ExecuteAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        var details = await _runner.RunAsync(provider =>
            provider.GetRequiredService<ChartOfAccountsService>().ListDetailAccountsAsync(_context.CompanyId));
        Rows = new ObservableCollection<DetailRow>(details.Select(detail => new DetailRow(detail)));
        CountText = UiText.Number(details.Count) + " مورد";
    }

    private async Task NewAsync()
    {
        var dialog = new NewDetailViewModel(_runner, _context);
        if (_dialogs.ShowDialog(dialog) == true)
        {
            await ExecuteAsync(ReloadAsync);
        }
    }
}

public sealed class NewDetailViewModel : DialogViewModelBase
{
    private readonly ServiceRunner _runner;
    private readonly CurrentContext _context;

    public NewDetailViewModel(ServiceRunner runner, CurrentContext context)
    {
        _runner = runner;
        _context = context;
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        CancelCommand = new RelayCommand(() => Close(false));
    }

    public string Code { get; set; } = string.Empty;

    public string DetailTitle { get; set; } = string.Empty;

    public ICommand SaveCommand { get; }

    public ICommand CancelCommand { get; }

    private Task SaveAsync() => ExecuteAsync(async () =>
    {
        var code = Code;
        var title = DetailTitle;
        await _runner.RunAsync(provider => provider.GetRequiredService<ChartOfAccountsService>()
            .CreateDetailAsync(_context.CompanyId, code, title, AppUser.Name));
        Close(true);
    });
}
