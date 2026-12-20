using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Accounts;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Journals;
using AccountingERP.Application.Localization;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Journals;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Shared.Performance;
using AccountingERP.Shared.Persian;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf.ViewModels;

public sealed class JournalListItem
{
    public JournalListItem(JournalSummary summary)
    {
        Summary = summary;
        NumberText = UiText.Number(summary.Number);
        DateText = UiText.Date(summary.Date);
        Description = summary.Description;
        StateText = FaLabels.Of(summary.State);
        DebitText = UiText.Amount(summary.TotalDebit);
        CreditText = UiText.Amount(summary.TotalCredit);
    }

    public JournalSummary Summary { get; }

    public Guid Id => Summary.Id;

    public DocumentState State => Summary.State;

    public string NumberText { get; }

    public string DateText { get; }

    public string Description { get; }

    public string StateText { get; }

    public string DebitText { get; }

    public string CreditText { get; }
}

public sealed class JournalLineItem
{
    public JournalLineItem(string numberText, string accountText, string detailText, string debitText, string creditText, string description)
    {
        NumberText = numberText;
        AccountText = accountText;
        DetailText = detailText;
        DebitText = debitText;
        CreditText = creditText;
        Description = description;
    }

    public string NumberText { get; }

    public string AccountText { get; }

    public string DetailText { get; }

    public string DebitText { get; }

    public string CreditText { get; }

    public string Description { get; }
}

/// <summary>
/// The documents of the fiscal year, one page at a time (the page size adapts to how fast the computer answers),
/// with the lines of the selected document underneath. Posting, reversing and cancelling happen here.
/// </summary>
public sealed class JournalListViewModel : ViewModelBase
{
    public override string PageTitle => "لیست اسناد حسابداری";

    public override string PageSubtitle => "هر رویداد مالی یک سند است؛ جمع بدهکار و بستانکار هر سند باید برابر باشد.";

    public override string HelpKey => "documents";

    private readonly ServiceRunner _runner;
    private readonly IDialogService _dialogs;
    private readonly CurrentContext _context;
    private readonly AdaptivePageSize _pageSize;
    private readonly Stack<int> _history = new();
    private IReadOnlyList<Account> _accountList = Array.Empty<Account>();
    private IReadOnlyList<DetailAccount> _detailList = Array.Empty<DetailAccount>();
    private IReadOnlyDictionary<Guid, Account>? _accountMap;
    private IReadOnlyDictionary<Guid, DetailAccount> _detailMap = new Dictionary<Guid, DetailAccount>();
    private ObservableCollection<JournalListItem> _entries = new();
    private ObservableCollection<JournalLineItem> _lines = new();
    private JournalListItem? _selectedEntry;
    private int _offset;
    private int _shown;
    private int _total;
    private string _pageText = string.Empty;

    public JournalListViewModel(ServiceRunner runner, IDialogService dialogs, CurrentContext context, PerformanceProfile profile)
    {
        _runner = runner;
        _dialogs = dialogs;
        _context = context;
        _pageSize = new AdaptivePageSize(profile.ListPageSize, Math.Max(10, profile.ListPageSize / 4), profile.ListPageSize * 2);

        NewCommand = new AsyncRelayCommand(NewEntryAsync);
        NewReceiptCommand = new AsyncRelayCommand(() => NewVoucherAsync(VoucherKind.Receipt));
        NewPaymentCommand = new AsyncRelayCommand(() => NewVoucherAsync(VoucherKind.Payment));
        PostCommand = new AsyncRelayCommand(PostAsync, () => SelectedEntry is { State: DocumentState.Draft or DocumentState.Approved });
        ReverseCommand = new AsyncRelayCommand(ReverseAsync, () => SelectedEntry is { State: DocumentState.Posted });
        CancelEntryCommand = new AsyncRelayCommand(CancelEntryAsync, () => SelectedEntry is { State: DocumentState.Draft or DocumentState.Approved });
        RefreshCommand = new AsyncRelayCommand(() => ExecuteAsync(() => ReloadAsync(SelectedEntry?.Id)));
        NextPageCommand = new AsyncRelayCommand(() => ExecuteAsync(NextPageAsync), () => _offset + _shown < _total);
        PreviousPageCommand = new AsyncRelayCommand(() => ExecuteAsync(PreviousPageAsync), () => _history.Count > 0);
    }

    public ObservableCollection<JournalListItem> Entries
    {
        get => _entries;
        private set => SetProperty(ref _entries, value);
    }

    public ObservableCollection<JournalLineItem> Lines
    {
        get => _lines;
        private set => SetProperty(ref _lines, value);
    }

    public JournalListItem? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetProperty(ref _selectedEntry, value))
            {
                _ = LoadLinesAsync();
            }
        }
    }

    public string PageText
    {
        get => _pageText;
        private set => SetProperty(ref _pageText, value);
    }

    public ICommand NewCommand { get; }

    public ICommand NewReceiptCommand { get; }

    public ICommand NewPaymentCommand { get; }

    public ICommand PostCommand { get; }

    public ICommand ReverseCommand { get; }

    public ICommand CancelEntryCommand { get; }

    public ICommand RefreshCommand { get; }

    public ICommand NextPageCommand { get; }

    public ICommand PreviousPageCommand { get; }

    public override Task LoadAsync() => ExecuteAsync(() => ReloadAsync(null));

    private async Task EnsureLookupsAsync()
    {
        if (_accountMap is not null)
        {
            return;
        }

        var accounts = await _runner.RunAsync(provider =>
            provider.GetRequiredService<ChartOfAccountsService>().ListAccountsAsync(_context.CompanyId));
        var details = await _runner.RunAsync(provider =>
            provider.GetRequiredService<ChartOfAccountsService>().ListDetailAccountsAsync(_context.CompanyId));
        _accountList = accounts;
        _detailList = details;
        _detailMap = details.ToDictionary(detail => detail.Id);
        _accountMap = accounts.ToDictionary(account => account.Id);
    }

    private async Task ReloadAsync(Guid? select)
    {
        await EnsureLookupsAsync();
        var watch = Stopwatch.StartNew();
        var take = _pageSize.Current;
        var offset = _offset;
        var page = await _runner.RunAsync(provider =>
            provider.GetRequiredService<JournalService>().ListAsync(_context.CompanyId, _context.FiscalYearId, offset, take));
        watch.Stop();
        _pageSize.Report(watch.Elapsed);

        _total = page.TotalCount;
        _shown = page.Items.Count;
        Entries = new ObservableCollection<JournalListItem>(page.Items.Select(summary => new JournalListItem(summary)));
        SelectedEntry = select.HasValue
            ? Entries.FirstOrDefault(entry => entry.Id == select.Value) ?? Entries.FirstOrDefault()
            : Entries.FirstOrDefault();
        PageText = _total == 0
            ? "هنوز سندی ثبت نشده است"
            : "نمایش " + UiText.Number(_offset + 1) + " تا " + UiText.Number(_offset + _shown) + " از " + UiText.Number(_total) + " سند";
    }

    private async Task NextPageAsync()
    {
        _history.Push(_offset);
        _offset += _shown;
        await ReloadAsync(null);
    }

    private async Task PreviousPageAsync()
    {
        _offset = _history.Count > 0 ? _history.Pop() : 0;
        await ReloadAsync(null);
    }

    private async Task LoadLinesAsync()
    {
        var selected = SelectedEntry;
        if (selected is null || _accountMap is null)
        {
            Lines = new ObservableCollection<JournalLineItem>();
            return;
        }

        try
        {
            var entry = await _runner.RunAsync(provider => provider.GetRequiredService<JournalService>().GetAsync(selected.Id));
            if (SelectedEntry?.Id != selected.Id)
            {
                return;
            }

            Lines = new ObservableCollection<JournalLineItem>(entry.Lines.Select(ToLineItem));
        }
        catch (Exception exception)
        {
            ErrorMessage = Describe(exception);
        }
    }

    private JournalLineItem ToLineItem(JournalLine line)
    {
        var account = _accountMap is not null && _accountMap.TryGetValue(line.AccountId, out var found)
            ? PersianText.ToPersianDigits(found.Code) + " - " + found.Title
            : string.Empty;
        var detail = line.DetailAccountId.HasValue && _detailMap.TryGetValue(line.DetailAccountId.Value, out var detailAccount)
            ? PersianText.ToPersianDigits(detailAccount.Code) + " - " + detailAccount.Title
            : string.Empty;
        return new JournalLineItem(
            UiText.Number(line.LineNumber),
            account,
            detail,
            line.DebitMinor == 0 ? string.Empty : UiText.Amount(line.Debit),
            line.CreditMinor == 0 ? string.Empty : UiText.Amount(line.Credit),
            line.Description ?? string.Empty);
    }

    private List<AccountOption> PostableAccountOptions() =>
        _accountList
            .Where(account => account.IsActive && account.IsPostable)
            .OrderBy(account => account.Code, StringComparer.Ordinal)
            .Select(account => new AccountOption(account.Id, PersianText.ToPersianDigits(account.Code) + " - " + account.Title))
            .ToList();

    private List<DetailOption> DetailOptions() =>
        _detailList
            .Where(detail => detail.IsActive)
            .Select(detail => new DetailOption(detail.Id, PersianText.ToPersianDigits(detail.Code) + " - " + detail.Title))
            .ToList();

    private async Task NewEntryAsync()
    {
        await ExecuteAsync(EnsureLookupsAsync);
        if (HasError)
        {
            return;
        }

        var dialog = new JournalEntryViewModel(_runner, _context, PostableAccountOptions(), DetailOptions());
        if (_dialogs.ShowDialog(dialog) == true)
        {
            _offset = 0;
            _history.Clear();
            await ExecuteAsync(() => ReloadAsync(dialog.CreatedEntryId));
        }
    }

    private async Task NewVoucherAsync(VoucherKind kind)
    {
        await ExecuteAsync(EnsureLookupsAsync);
        if (HasError)
        {
            return;
        }

        var dialog = new VoucherViewModel(kind, _runner, _context, PostableAccountOptions(), DetailOptions());
        if (_dialogs.ShowDialog(dialog) == true)
        {
            _offset = 0;
            _history.Clear();
            await ExecuteAsync(() => ReloadAsync(null));
        }
    }

    private async Task PostAsync()
    {
        var entry = SelectedEntry;
        if (entry is null || !_dialogs.Confirm("سند ثبت قطعی شود؟ پس از ثبت قطعی، سند قابل ویرایش نیست و اصلاح آن فقط با سند معکوس ممکن است.", "ثبت قطعی"))
        {
            return;
        }

        await ExecuteAsync(async () =>
        {
            await _runner.RunAsync(provider => provider.GetRequiredService<JournalService>().PostAsync(entry.Id, AppUser.Name));
            await ReloadAsync(entry.Id);
        });
    }

    private async Task ReverseAsync()
    {
        var entry = SelectedEntry;
        if (entry is null || !_dialogs.Confirm("یک سند معکوس صادر می\u200Cشود و اثر سند شمارهٔ " + entry.NumberText + " را خنثی می\u200Cکند. ادامه می\u200Cدهید؟", "برگشت سند"))
        {
            return;
        }

        var today = UiText.Today;
        var date = today >= _context.FiscalYearStart && today <= _context.FiscalYearEnd ? today : entry.Summary.Date;
        var description = "برگشت سند شمارهٔ " + entry.NumberText;
        await ExecuteAsync(async () =>
        {
            await _runner.RunAsync(provider =>
                provider.GetRequiredService<JournalService>().ReverseAsync(entry.Id, date, description, AppUser.Name));
            _offset = 0;
            _history.Clear();
            await ReloadAsync(null);
        });
    }

    private async Task CancelEntryAsync()
    {
        var entry = SelectedEntry;
        if (entry is null)
        {
            return;
        }

        var prompt = new PromptViewModel("ابطال سند", "دلیل ابطال سند را بنویسید:");
        if (_dialogs.ShowDialog(prompt) != true)
        {
            return;
        }

        var reason = prompt.Text;
        await ExecuteAsync(async () =>
        {
            await _runner.ExecuteAsync(provider =>
                provider.GetRequiredService<JournalService>().CancelAsync(entry.Id, reason, AppUser.Name));
            await ReloadAsync(entry.Id);
        });
    }
}
