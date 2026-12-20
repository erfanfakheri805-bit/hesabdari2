using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Localization;
using AccountingERP.Application.Reports;
using AccountingERP.Domain.Common;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf.ViewModels;

/// <summary>One big number on the dashboard.</summary>
public sealed record KpiItem(string Label, string Value, Geometry? Icon, Brush Tint, Brush TintSoft);

/// <summary>A month of the bar chart: two bars (revenue and expenses) with heights already scaled to whole pixels.</summary>
public sealed record MonthBar(string Title, int RevenueHeight, int ExpenseHeight, string RevenueText, string ExpenseText);

/// <summary>A shortcut tile that opens a menu entry.</summary>
public sealed record QuickAction(string Key, string Title, string Hint, Geometry? Icon);

public sealed record RecentItem(string Number, string Date, string Description, string Amount, string State);

/// <summary>A step of the "getting started" list.</summary>
public sealed record ChecklistItem(string Title, string Detail, bool Done, string ActionKey, string ActionText);

public sealed class DashboardViewModel : ViewModelBase
{
    private const int ChartHeight = 140;

    private readonly ServiceRunner _runner;
    private readonly CurrentContext _context;
    private readonly Action<string> _open;
    private readonly Action<string?> _help;
    private IReadOnlyList<KpiItem> _kpis = Array.Empty<KpiItem>();
    private IReadOnlyList<MonthBar> _bars = Array.Empty<MonthBar>();
    private IReadOnlyList<RecentItem> _recent = Array.Empty<RecentItem>();
    private IReadOnlyList<ChecklistItem> _checklist = Array.Empty<ChecklistItem>();
    private string _progressText = string.Empty;
    private bool _loaded;

    public DashboardViewModel(ServiceRunner runner, CurrentContext context, Action<string> open, Action<string?> help)
    {
        _runner = runner;
        _context = context;
        _open = open;
        _help = help;
        QuickActions = new[]
        {
            new QuickAction("entry.new", "سند حسابداری", "ثبت سند دوطرفه", UiIcons.Find("IconDocument")),
            new QuickAction("voucher.receipt", "دریافت نقدی", "پول دریافتی از شخص", UiIcons.Find("IconCash")),
            new QuickAction("voucher.payment", "پرداخت نقدی", "پول پرداختی به شخص", UiIcons.Find("IconWallet")),
            new QuickAction("voucher.expense", "پرداخت هزینه", "اجاره، حقوق، قبض...", UiIcons.Find("IconWallet")),
            new QuickAction("journals", "لیست اسناد", "جستجو و ثبت قطعی", UiIcons.Find("IconDocument")),
            new QuickAction("view.persons", "حساب اشخاص", "مانده مشتری و تأمین‌کننده", UiIcons.Find("IconPeople")),
            new QuickAction("trial", "تراز آزمایشی", "کنترل درستی دفاتر", UiIcons.Find("IconChart")),
            new QuickAction("backup", "پشتیبان‌گیری", "نسخهٔ امن از اطلاعات", UiIcons.Find("IconStorage"))
        };
        OpenCommand = new RelayCommand<QuickAction>(action =>
        {
            if (action is not null)
            {
                _open(action.Key);
            }
        });
        OpenKeyCommand = new RelayCommand<string>(key =>
        {
            if (!string.IsNullOrEmpty(key))
            {
                _open(key);
            }
        });
        HelpCommand = new RelayCommand(() => _help("start"));
    }

    public override string PageTitle => "داشبورد";

    public override string PageSubtitle => "نمای کلی کسب‌وکار شما در سال مالی جاری.";

    public override string HelpKey => "dashboard";

    public IReadOnlyList<QuickAction> QuickActions { get; }

    public IReadOnlyList<KpiItem> Kpis
    {
        get => _kpis;
        private set => SetProperty(ref _kpis, value);
    }

    public IReadOnlyList<MonthBar> Bars
    {
        get => _bars;
        private set => SetProperty(ref _bars, value);
    }

    public IReadOnlyList<RecentItem> Recent
    {
        get => _recent;
        private set => SetProperty(ref _recent, value);
    }

    public IReadOnlyList<ChecklistItem> Checklist
    {
        get => _checklist;
        private set => SetProperty(ref _checklist, value);
    }

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public bool HasData => _loaded && _recent.Count > 0;

    public string UnitLabel => UiText.Unit.Label;

    public ICommand OpenCommand { get; }

    public ICommand OpenKeyCommand { get; }

    public ICommand HelpCommand { get; }

    public override Task LoadAsync() => ExecuteAsync(async () =>
    {
        var data = await _runner.RunAsync(provider =>
            provider.GetRequiredService<DashboardService>().GetAsync(_context.CompanyId, _context.FiscalYearId, UiText.Today));
        Apply(data);
    });

    private void Apply(DashboardData data)
    {
        var accent = Brush("AccentBrush");
        var accentSoft = Brush("AccentSoftBrush");
        var success = Brush("SuccessBrush");
        var successSoft = Brush("SuccessSoftBrush");
        var warning = Brush("WarningBrush");
        var warningSoft = Brush("WarningSoftBrush");
        var danger = Brush("DangerBrush");
        var dangerSoft = Brush("DangerSoftBrush");
        var unit = " (" + UiText.Unit.Label + ")";
        var totals = data.Totals;
        var profitIsLoss = totals.Profit < 0;

        Kpis = new[]
        {
            new KpiItem("موجودی نقد و بانک" + unit, UiText.Amount(totals.CashAndBank), UiIcons.Find("IconBank"), accent, accentSoft),
            new KpiItem("مطالبات از مشتریان" + unit, UiText.Amount(totals.Receivables), UiIcons.Find("IconPeople"), success, successSoft),
            new KpiItem("بدهی به تأمین‌کنندگان" + unit, UiText.Amount(totals.Payables), UiIcons.Find("IconWallet"), warning, warningSoft),
            new KpiItem("درآمد و فروش (از ابتدای سال)" + unit, UiText.Amount(totals.Revenue), UiIcons.Find("IconTrend"), success, successSoft),
            new KpiItem("هزینه‌ها (از ابتدای سال)" + unit, UiText.Amount(totals.Expenses), UiIcons.Find("IconCart"), warning, warningSoft),
            new KpiItem(profitIsLoss ? "زیان خالص" + unit : "سود خالص" + unit, UiText.Amount(Math.Abs(totals.Profit)), UiIcons.Find("IconChart"), profitIsLoss ? danger : success, profitIsLoss ? dangerSoft : successSoft)
        };

        var peak = data.Months.Select(month => Math.Max(month.Revenue, month.Expenses)).DefaultIfEmpty(0m).Max();
        Bars = data.Months
            .Select(month => new MonthBar(
                month.Title,
                Height(month.Revenue, peak),
                Height(month.Expenses, peak),
                UiText.Amount(month.Revenue),
                UiText.Amount(month.Expenses)))
            .ToList();

        Recent = data.RecentEntries
            .Select(entry => new RecentItem(
                entry.Number is { } number ? UiText.Number(number) : "پیش‌نویس",
                UiText.Date(entry.Date),
                entry.Description,
                UiText.Amount(AmountStorage.FromMinor(entry.TotalDebitMinor)),
                FaLabels.Of(entry.State)))
            .ToList();

        Checklist = new[]
        {
            new ChecklistItem("شرکت و سال مالی ساخته شد", "حساب‌های استاندارد هم آماده است.", true, string.Empty, string.Empty),
            new ChecklistItem("اشخاص را تعریف کنید", "مشتری‌ها و تأمین‌کننده‌های خود را به‌عنوان حساب تفصیلی اضافه کنید.", data.DetailAccountCount > 0, "details", "تعریف اشخاص"),
            new ChecklistItem("اولین سند را ثبت کنید", "مثلاً یک دریافت نقدی یا یک سند حسابداری.", data.EntryCount > 0, "voucher.receipt", "ثبت دریافت"),
            new ChecklistItem("از اطلاعات نسخهٔ پشتیبان بگیرید", "پشتیبان را گاهی روی یک فلش یا رایانهٔ دیگر هم نگه دارید.", data.HasBackup, "backup", "پشتیبان‌گیری"),
            new ChecklistItem("آموزش کار با برنامه را بخوانید", "ده دقیقه وقت بگذارید؛ بعدش همه‌چیز ساده است.", false, "help.start", "شروع آموزش")
        };
        var done = Checklist.Count(item => item.Done);
        ProgressText = UiText.Number(done) + " از " + UiText.Number(Checklist.Count) + " مرحله انجام شده است";

        _loaded = true;
        OnPropertyChanged(nameof(HasData));
        OnPropertyChanged(nameof(UnitLabel));
    }

    /// <summary>Bar height in whole pixels; money never goes through floating point.</summary>
    private static int Height(decimal value, decimal peak) =>
        peak <= 0m || value <= 0m ? 2 : Math.Max(4, (int)(value / peak * ChartHeight));

    private static Brush Brush(string key) =>
        System.Windows.Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
}
