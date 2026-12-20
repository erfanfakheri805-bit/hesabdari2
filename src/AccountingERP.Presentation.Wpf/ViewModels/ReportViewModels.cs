using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;
using AccountingERP.Application.Accounts;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Reports;
using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Common;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Shared.Calendar;
using AccountingERP.Shared.Performance;
using AccountingERP.Shared.Persian;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf.ViewModels;

/// <summary>Reads the optional date boxes of the reports (blank = no limit).</summary>
public static class ReportInput
{
    public static DateOnly? ParseOptionalDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!JalaliDate.TryParse(text, out var jalali))
        {
            throw new DomainException(ErrorCodes.ReportDateInvalid, "The report date is not a valid Jalali date.");
        }

        return jalali.ToDateOnly();
    }

    /// <summary>An amount for a CSV file: converted to the unit the screens show, plain digits, no separators.</summary>
    public static string Plain(decimal baseAmount) =>
        (baseAmount / UiText.Unit.RialsPerUnit).ToString("0.############", CultureInfo.InvariantCulture);

    public static void SaveCsv(string path, string csv) => File.WriteAllText(path, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
}

// ------------------------------------------------------------------------------------------------ trial balance
public sealed class TrialBalanceItem
{
    public TrialBalanceItem(TrialBalanceRow row)
    {
        Row = row;
        CodeText = PersianText.ToPersianDigits(row.Code);
        Title = UiText.Indent(row.Level, row.Title);
        DebitText = UiText.Amount(row.Debit);
        CreditText = UiText.Amount(row.Credit);
        DebitBalanceText = row.DebitBalance == 0m ? string.Empty : UiText.Amount(row.DebitBalance);
        CreditBalanceText = row.CreditBalance == 0m ? string.Empty : UiText.Amount(row.CreditBalance);
    }

    public TrialBalanceRow Row { get; }

    public string CodeText { get; }

    public string Title { get; }

    public string DebitText { get; }

    public string CreditText { get; }

    public string DebitBalanceText { get; }

    public string CreditBalanceText { get; }
}

/// <summary>Trial balance (تراز آزمایشی) with an optional date range and CSV export.</summary>
public sealed class TrialBalanceViewModel : ViewModelBase
{
    public override string PageTitle => "تراز آزمایشی";

    public override string PageSubtitle => "گردش و مانده همهٔ حساب‌ها؛ جمع بدهکار و بستانکار باید برابر باشد.";

    public override string HelpKey => "trial";

    private readonly ServiceRunner _runner;
    private readonly IDialogService _dialogs;
    private readonly CurrentContext _context;
    private ObservableCollection<TrialBalanceItem> _rows = new();
    private string _totalDebitText = string.Empty;
    private string _totalCreditText = string.Empty;
    private string _statusText = string.Empty;

    public TrialBalanceViewModel(ServiceRunner runner, IDialogService dialogs, CurrentContext context)
    {
        _runner = runner;
        _dialogs = dialogs;
        _context = context;
        ShowCommand = new AsyncRelayCommand(() => ExecuteAsync(ShowAsync));
        ExportCommand = new AsyncRelayCommand(() => ExecuteAsync(ExportAsync));
    }

    public string FromText { get; set; } = string.Empty;

    public string ToText { get; set; } = string.Empty;

    public ObservableCollection<TrialBalanceItem> Rows
    {
        get => _rows;
        private set => SetProperty(ref _rows, value);
    }

    public string TotalDebitText
    {
        get => _totalDebitText;
        private set => SetProperty(ref _totalDebitText, value);
    }

    public string TotalCreditText
    {
        get => _totalCreditText;
        private set => SetProperty(ref _totalCreditText, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public ICommand ShowCommand { get; }

    public ICommand ExportCommand { get; }

    public override Task LoadAsync() => ExecuteAsync(ShowAsync);

    private async Task<TrialBalanceReport> FetchAsync()
    {
        var from = ReportInput.ParseOptionalDate(FromText);
        var to = ReportInput.ParseOptionalDate(ToText);
        return await _runner.RunAsync(provider => provider.GetRequiredService<TrialBalanceService>()
            .GetTrialBalanceAsync(_context.CompanyId, _context.FiscalYearId, from, to));
    }

    private async Task ShowAsync()
    {
        var report = await FetchAsync();
        Rows = new ObservableCollection<TrialBalanceItem>(report.Rows.Select(row => new TrialBalanceItem(row)));
        TotalDebitText = UiText.Amount(report.TotalDebit);
        TotalCreditText = UiText.Amount(report.TotalCredit);
        StatusText = report.Rows.Count == 0
            ? "هنوز سند ثبت\u200Cشده\u200Cای در این بازه وجود ندارد."
            : report.IsBalanced ? "تراز است: جمع بدهکار با جمع بستانکار برابر است." : "هشدار: جمع بدهکار و بستانکار برابر نیست.";
    }

    private async Task ExportAsync()
    {
        var report = await FetchAsync();
        var path = _dialogs.PickSaveFile("trial-balance.csv", "CSV|*.csv");
        if (path is null)
        {
            return;
        }

        var unit = UiText.Unit.Label;
        var header = new[]
        {
            "کد", "عنوان حساب",
            "گردش بدهکار (" + unit + ")", "گردش بستانکار (" + unit + ")",
            "مانده بدهکار (" + unit + ")", "مانده بستانکار (" + unit + ")"
        };
        var rows = report.Rows.Select(row => (IReadOnlyList<string>)new[]
        {
            row.Code,
            row.Title,
            ReportInput.Plain(row.Debit),
            ReportInput.Plain(row.Credit),
            ReportInput.Plain(row.DebitBalance),
            ReportInput.Plain(row.CreditBalance)
        });
        ReportInput.SaveCsv(path, CsvExporter.ToCsv(header, rows));
        _dialogs.ShowMessage("فایل ذخیره شد:" + Environment.NewLine + path, "خروجی");
    }
}

// ------------------------------------------------------------------------------------------------ ledger
public sealed class LedgerRowItem
{
    public LedgerRowItem(LedgerRow row, string detailText)
    {
        Row = row;
        NumberText = UiText.Number(row.Number);
        DateText = UiText.Date(row.Date);
        Description = row.Description;
        DetailText = detailText;
        DebitText = row.Debit == 0m ? string.Empty : UiText.Amount(row.Debit);
        CreditText = row.Credit == 0m ? string.Empty : UiText.Amount(row.Credit);
        BalanceText = UiText.Balance(row.Balance);
    }

    public LedgerRow Row { get; }

    public string NumberText { get; }

    public string DateText { get; }

    public string Description { get; }

    public string DetailText { get; }

    public string DebitText { get; }

    public string CreditText { get; }

    public string BalanceText { get; }
}

/// <summary>Account turnover (گردش حساب): one account, optionally one detail account, with a running balance.</summary>
/// <summary>A ready-made way to look at the ledger: only some accounts, with their own wording ("Banks", "Expenses"...).</summary>
/// <param name="Prefixes">Account-code prefixes to offer (empty = every account).</param>
public sealed record LedgerScope(string Title, string Subtitle, string AccountLabel, string DetailLabel, string[] Prefixes, string HelpKey = "ledger")
{
    public static readonly LedgerScope All = new(
        "دفاتر حسابداری (گردش حساب)",
        "همهٔ تراکنش‌های یک حساب با مانده پس از هر سند.",
        "حساب (معین)",
        "حساب تفصیلی",
        Array.Empty<string>());

    public bool Matches(string code) =>
        Prefixes.Length == 0 || Prefixes.Any(prefix => code.StartsWith(prefix, StringComparison.Ordinal));
}

public sealed class LedgerViewModel : ViewModelBase
{
    private static readonly DetailOption AllDetails = new(null, "همهٔ تفصیلی\u200Cها");

    private readonly ServiceRunner _runner;
    private readonly IDialogService _dialogs;
    private readonly CurrentContext _context;
    private readonly LedgerScope _scope;
    private readonly AdaptivePageSize _pageSize;
    private readonly Stack<int> _history = new();
    private IReadOnlyDictionary<Guid, DetailAccount> _detailMap = new Dictionary<Guid, DetailAccount>();
    private ObservableCollection<LedgerRowItem> _rows = new();
    private int _offset;
    private int _shown;
    private int _totalRows;
    private string _openingText = string.Empty;
    private string _closingText = string.Empty;
    private string _totalDebitText = string.Empty;
    private string _totalCreditText = string.Empty;
    private string _pageText = string.Empty;

    public LedgerViewModel(ServiceRunner runner, IDialogService dialogs, CurrentContext context, PerformanceProfile profile, LedgerScope? scope = null)
    {
        _runner = runner;
        _dialogs = dialogs;
        _context = context;
        _scope = scope ?? LedgerScope.All;
        _pageSize = new AdaptivePageSize(profile.ReportPageSize, Math.Max(25, profile.ReportPageSize / 4), profile.ReportPageSize * 2);
        AccountOptions = Array.Empty<AccountOption>();
        DetailOptions = new[] { AllDetails };
        SelectedDetail = AllDetails;
        ShowCommand = new AsyncRelayCommand(() => ExecuteAsync(() => LoadPageAsync(reset: true)));
        NextPageCommand = new AsyncRelayCommand(() => ExecuteAsync(NextAsync), () => _offset + _shown < _totalRows);
        PreviousPageCommand = new AsyncRelayCommand(() => ExecuteAsync(PreviousAsync), () => _history.Count > 0);
        ExportCommand = new AsyncRelayCommand(() => ExecuteAsync(ExportAsync));
    }

    public override string PageTitle => _scope.Title;

    public override string PageSubtitle => _scope.Subtitle;

    public override string HelpKey => _scope.HelpKey;

    public string AccountLabel => _scope.AccountLabel;

    public string DetailLabel => _scope.DetailLabel;

    public IReadOnlyList<AccountOption> AccountOptions { get; private set; }

    public IReadOnlyList<DetailOption> DetailOptions { get; private set; }

    public AccountOption? SelectedAccount { get; set; }

    public DetailOption SelectedDetail { get; set; }

    public string FromText { get; set; } = string.Empty;

    public string ToText { get; set; } = string.Empty;

    public ObservableCollection<LedgerRowItem> Rows
    {
        get => _rows;
        private set => SetProperty(ref _rows, value);
    }

    public string OpeningText
    {
        get => _openingText;
        private set => SetProperty(ref _openingText, value);
    }

    public string ClosingText
    {
        get => _closingText;
        private set => SetProperty(ref _closingText, value);
    }

    public string TotalDebitText
    {
        get => _totalDebitText;
        private set => SetProperty(ref _totalDebitText, value);
    }

    public string TotalCreditText
    {
        get => _totalCreditText;
        private set => SetProperty(ref _totalCreditText, value);
    }

    public string PageText
    {
        get => _pageText;
        private set => SetProperty(ref _pageText, value);
    }

    public ICommand ShowCommand { get; }

    public ICommand NextPageCommand { get; }

    public ICommand PreviousPageCommand { get; }

    public ICommand ExportCommand { get; }

    public override Task LoadAsync() => ExecuteAsync(async () =>
    {
        var accounts = await _runner.RunAsync(provider =>
            provider.GetRequiredService<ChartOfAccountsService>().ListAccountsAsync(_context.CompanyId));
        var details = await _runner.RunAsync(provider =>
            provider.GetRequiredService<ChartOfAccountsService>().ListDetailAccountsAsync(_context.CompanyId));
        _detailMap = details.ToDictionary(detail => detail.Id);
        AccountOptions = accounts
            .Where(account => account.IsPostable && _scope.Matches(account.Code))
            .OrderBy(account => account.Code, StringComparer.Ordinal)
            .Select(account => new AccountOption(account.Id, PersianText.ToPersianDigits(account.Code) + " - " + account.Title))
            .ToList();
        DetailOptions = new[] { AllDetails }
            .Concat(details.Select(detail => new DetailOption(detail.Id, PersianText.ToPersianDigits(detail.Code) + " - " + detail.Title)))
            .ToList();
        SelectedDetail = AllDetails;
        if (AccountOptions.Count == 1 && SelectedAccount is null)
        {
            SelectedAccount = AccountOptions[0];
            OnPropertyChanged(nameof(SelectedAccount));
        }

        OnPropertyChanged(nameof(AccountOptions));
        OnPropertyChanged(nameof(DetailOptions));
        OnPropertyChanged(nameof(SelectedDetail));
    });

    private async Task<AccountLedger> FetchAsync(int skip, int take)
    {
        var account = SelectedAccount ?? throw new DomainException(ErrorCodes.ReportAccountRequired, "No account was selected.");
        var from = ReportInput.ParseOptionalDate(FromText);
        var to = ReportInput.ParseOptionalDate(ToText);
        var detailId = SelectedDetail.Id;
        return await _runner.RunAsync(provider => provider.GetRequiredService<LedgerService>()
            .GetAsync(_context.CompanyId, _context.FiscalYearId, account.Id, detailId, from, to, skip, take));
    }

    private async Task LoadPageAsync(bool reset)
    {
        if (reset)
        {
            _offset = 0;
            _history.Clear();
        }

        var watch = Stopwatch.StartNew();
        var ledger = await FetchAsync(_offset, _pageSize.Current);
        watch.Stop();
        _pageSize.Report(watch.Elapsed);

        _shown = ledger.Rows.Count;
        _totalRows = ledger.TotalRowCount;
        Rows = new ObservableCollection<LedgerRowItem>(ledger.Rows.Select(row => new LedgerRowItem(row, DetailText(row.DetailAccountId))));
        OpeningText = UiText.Balance(ledger.OpeningBalance);
        ClosingText = UiText.Balance(ledger.ClosingBalance);
        TotalDebitText = UiText.Amount(ledger.TotalDebit);
        TotalCreditText = UiText.Amount(ledger.TotalCredit);
        PageText = _totalRows == 0
            ? "در این بازه گردشی وجود ندارد"
            : "نمایش " + UiText.Number(_offset + 1) + " تا " + UiText.Number(_offset + _shown) + " از " + UiText.Number(_totalRows) + " ردیف";
    }

    private string DetailText(Guid? id) =>
        id.HasValue && _detailMap.TryGetValue(id.Value, out var detail)
            ? PersianText.ToPersianDigits(detail.Code) + " - " + detail.Title
            : string.Empty;

    private async Task NextAsync()
    {
        _history.Push(_offset);
        _offset += _shown;
        await LoadPageAsync(reset: false);
    }

    private async Task PreviousAsync()
    {
        _offset = _history.Count > 0 ? _history.Pop() : 0;
        await LoadPageAsync(reset: false);
    }

    private async Task ExportAsync()
    {
        _ = SelectedAccount ?? throw new DomainException(ErrorCodes.ReportAccountRequired, "No account was selected.");
        var path = _dialogs.PickSaveFile("account-ledger.csv", "CSV|*.csv");
        if (path is null)
        {
            return;
        }

        var rows = new List<IReadOnlyList<string>>();
        var skip = 0;
        while (true)
        {
            var chunk = await FetchAsync(skip, 5000);
            foreach (var row in chunk.Rows)
            {
                rows.Add(new[]
                {
                    UiText.DateAscii(row.Date),
                    row.Number?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    row.Description,
                    row.DetailAccountId.HasValue && _detailMap.TryGetValue(row.DetailAccountId.Value, out var detail) ? detail.Code : string.Empty,
                    ReportInput.Plain(row.Debit),
                    ReportInput.Plain(row.Credit),
                    ReportInput.Plain(row.Balance)
                });
            }

            skip += chunk.Rows.Count;
            if (chunk.Rows.Count == 0 || skip >= chunk.TotalRowCount)
            {
                break;
            }
        }

        var csvUnit = UiText.Unit.Label;
        var csvHeader = new[]
        {
            "تاریخ", "شماره سند", "شرح", "کد تفصیلی",
            "بدهکار (" + csvUnit + ")", "بستانکار (" + csvUnit + ")",
            "مانده (" + csvUnit + "؛ بدهکار مثبت، بستانکار منفی)"
        };
        ReportInput.SaveCsv(path, CsvExporter.ToCsv(csvHeader, rows));
        _dialogs.ShowMessage("فایل ذخیره شد:" + Environment.NewLine + path, "خروجی");
    }
}

// ------------------------------------------------------------------------------------------------ statements
public sealed class StatementLineItem
{
    public StatementLineItem(string title, string amountText, bool isHeader, bool isTotal)
    {
        Title = title;
        AmountText = amountText;
        IsHeader = isHeader;
        IsTotal = isTotal;
    }

    public string Title { get; }

    public string AmountText { get; }

    public bool IsHeader { get; }

    public bool IsTotal { get; }
}

/// <summary>Income statement (صورت سود و زیان) and balance sheet (ترازنامه).</summary>
public sealed class StatementsViewModel : ViewModelBase
{
    public override string PageTitle => "صورت‌های مالی";

    public override string PageSubtitle => "سود و زیان و ترازنامه از روی اسناد ثبت‌شده.";

    public override string HelpKey => "statements";

    private readonly ServiceRunner _runner;
    private readonly CurrentContext _context;
    private ObservableCollection<StatementLineItem> _incomeLines = new();
    private ObservableCollection<StatementLineItem> _balanceLines = new();
    private string _balanceStatus = string.Empty;

    public StatementsViewModel(ServiceRunner runner, CurrentContext context)
    {
        _runner = runner;
        _context = context;
        ShowCommand = new AsyncRelayCommand(() => ExecuteAsync(ShowAsync));
    }

    public string FromText { get; set; } = string.Empty;

    public string ToText { get; set; } = string.Empty;

    public ObservableCollection<StatementLineItem> IncomeLines
    {
        get => _incomeLines;
        private set => SetProperty(ref _incomeLines, value);
    }

    public ObservableCollection<StatementLineItem> BalanceLines
    {
        get => _balanceLines;
        private set => SetProperty(ref _balanceLines, value);
    }

    public string BalanceStatus
    {
        get => _balanceStatus;
        private set => SetProperty(ref _balanceStatus, value);
    }

    public ICommand ShowCommand { get; }

    public override Task LoadAsync() => ExecuteAsync(ShowAsync);

    private async Task ShowAsync()
    {
        var from = ReportInput.ParseOptionalDate(FromText);
        var to = ReportInput.ParseOptionalDate(ToText);
        var income = await _runner.RunAsync(provider => provider.GetRequiredService<FinancialStatementsService>()
            .GetIncomeStatementAsync(_context.CompanyId, _context.FiscalYearId, from, to));
        var sheet = await _runner.RunAsync(provider => provider.GetRequiredService<FinancialStatementsService>()
            .GetBalanceSheetAsync(_context.CompanyId, _context.FiscalYearId, to));

        var incomeLines = new List<StatementLineItem>();
        AddSection(incomeLines, income.Revenues);
        AddSection(incomeLines, income.Expenses);
        incomeLines.Add(new StatementLineItem("سود (زیان) خالص دوره", UiText.Amount(income.NetProfit), false, true));
        IncomeLines = new ObservableCollection<StatementLineItem>(incomeLines);

        var balanceLines = new List<StatementLineItem>();
        AddSection(balanceLines, sheet.Assets);
        AddSection(balanceLines, sheet.Liabilities);
        AddSection(balanceLines, sheet.Equity);
        balanceLines.Add(new StatementLineItem("سود (زیان) دوره", UiText.Amount(sheet.CurrentProfit), false, false));
        balanceLines.Add(new StatementLineItem("جمع بدهی\u200Cها و حقوق صاحبان سرمایه", UiText.Amount(sheet.TotalLiabilitiesAndEquity), false, true));
        BalanceLines = new ObservableCollection<StatementLineItem>(balanceLines);
        BalanceStatus = sheet.IsBalanced
            ? "ترازنامه تراز است: دارایی\u200Cها با بدهی\u200Cها و حقوق صاحبان سرمایه برابر است."
            : "هشدار: ترازنامه تراز نیست.";
    }

    private static void AddSection(List<StatementLineItem> target, StatementSection section)
    {
        target.Add(new StatementLineItem(section.Title, string.Empty, true, false));
        foreach (var line in section.Lines)
        {
            target.Add(new StatementLineItem(
                PersianText.ToPersianDigits(line.Code) + "  " + UiText.Indent(line.Level, line.Title),
                UiText.Amount(line.Amount),
                false,
                false));
        }

        target.Add(new StatementLineItem("جمع " + section.Title, UiText.Amount(section.Total), false, true));
    }
}
