using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using AccountingERP.Application.Companies;
using AccountingERP.Infrastructure.Persistence;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Presentation.Wpf.ViewModels;
using AccountingERP.Shared.Calendar;
using AccountingERP.Shared.Finance;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf;

/// <summary>The main window: the big menu, the open tabs and the company the user is working in.</summary>
public sealed partial class MainViewModel : ViewModelBase
{
    private const string DashboardKey = "dashboard";
    private const string HelpTabKey = "help";

    private readonly ServiceRunner _runner;
    private readonly IDialogService _dialogs;
    private readonly SettingsStore _settings;
    private PerformanceInfo _performance;
    private ViewModelBase? _currentView;
    private WorkspaceTab? _selectedTab;
    private IReadOnlyList<NavGroup> _navGroups = Array.Empty<NavGroup>();
    private NavGroup? _openGroup;
    private CurrentContext? _context;
    private bool _isNavigationVisible;
    private string _companyName = string.Empty;
    private string _fiscalYearText = string.Empty;
    private string _statusText = "در حال آماده\u200Cسازی...";

    public MainViewModel(
        ServiceRunner runner,
        IDialogService dialogs,
        SettingsStore settings,
        PerformanceInfo performance,
        string versionText,
        string dataFolder)
    {
        _runner = runner;
        _dialogs = dialogs;
        _settings = settings;
        _performance = performance;
        VersionText = versionText;
        DataFolder = dataFolder;

        OpenSettingsCommand = new RelayCommand(OpenSettings);
        ToggleGroupCommand = new RelayCommand<NavGroup>(ToggleGroup);
        CloseMenuCommand = new RelayCommand(CloseMenu);
        OpenCommand = new RelayCommand<NavItem>(OpenItem);
        OpenHelpCommand = new RelayCommand(() => OpenHelp(_selectedTab?.Content.HelpKey));
        CloseTabCommand = new RelayCommand(() =>
        {
            if (_selectedTab is not null)
            {
                CloseTab(_selectedTab);
            }
        });
        ExitCommand = new RelayCommand(() => System.Windows.Application.Current.MainWindow?.Close());
        AboutCommand = new RelayCommand(ShowAbout);
    }

    public string VersionText { get; }

    public string DataFolder { get; }

    public ICommand OpenSettingsCommand { get; }

    public ICommand ToggleGroupCommand { get; }

    public ICommand CloseMenuCommand { get; }

    public ICommand OpenCommand { get; }

    public ICommand OpenHelpCommand { get; }

    public ICommand CloseTabCommand { get; }

    public ICommand ExitCommand { get; }

    public ICommand AboutCommand { get; }

    public string WindowTitle => _companyName.Length == 0 ? "نرم\u200Cافزار حسابداری" : "نرم\u200Cافزار حسابداری — " + _companyName;

    public string CompanyName
    {
        get => _companyName;
        private set
        {
            if (SetProperty(ref _companyName, value))
            {
                OnPropertyChanged(nameof(WindowTitle));
            }
        }
    }

    public string FiscalYearText
    {
        get => _fiscalYearText;
        private set => SetProperty(ref _fiscalYearText, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string PerformanceText => _performance.Describe();

    public string UserName => "کاربر: " + AppUser.Name;

    public string TodayText => JalaliDate.FromDateOnly(UiText.Today).ToLongString();

    public bool IsNavigationVisible
    {
        get => _isNavigationVisible;
        private set
        {
            if (SetProperty(ref _isNavigationVisible, value))
            {
                OnPropertyChanged(nameof(IsLoading));
            }
        }
    }

    public bool IsLoading => _currentView is null && !_isNavigationVisible;

    /// <summary>The first-run screen (company setup); the normal work happens in <see cref="Tabs"/>.</summary>
    public ViewModelBase? CurrentView
    {
        get => _currentView;
        private set
        {
            if (SetProperty(ref _currentView, value))
            {
                OnPropertyChanged(nameof(IsLoading));
            }
        }
    }

    public ObservableCollection<WorkspaceTab> Tabs { get; } = new();

    public WorkspaceTab? SelectedTab
    {
        get => _selectedTab;
        set => SetProperty(ref _selectedTab, value);
    }

    public IReadOnlyList<NavGroup> NavGroups
    {
        get => _navGroups;
        private set => SetProperty(ref _navGroups, value);
    }

    public NavGroup? OpenGroup => _openGroup;

    public bool IsMenuOpen => _openGroup is not null;

    /// <summary>Decides between the first-run setup and the normal screens.</summary>
    public async Task StartAsync()
    {
        await ExecuteAsync(async () =>
        {
            var context = await _runner.RunAsync(provider => provider.GetRequiredService<CompanyService>().GetCurrentAsync());
            if (context is null)
            {
                ShowSetup();
            }
            else
            {
                EnterCompany(context);
            }
        });

        if (HasError)
        {
            StatusText = "خطا";
        }
    }

    private void ShowSetup()
    {
        IsNavigationVisible = false;
        StatusText = "راه\u200Cاندازی اولیه";
        CurrentView = new SetupViewModel(_runner, EnterCompany);
    }

    private void EnterCompany(CurrentContext context)
    {
        _context = context;
        CompanyName = context.CompanyName;
        FiscalYearText = context.FiscalYearTitle + " — " + UiText.Date(context.FiscalYearStart) + " تا " + UiText.Date(context.FiscalYearEnd);
        NavGroups = BuildCatalog(context);
        Tabs.Clear();
        CurrentView = null;
        IsNavigationVisible = true;
        StatusText = "آماده";
        OpenTab(DashboardKey, "داشبورد", UiIcons.Find("IconHome"), () => new DashboardViewModel(_runner, context, OpenByKey, OpenHelp));
    }

    private void ToggleGroup(NavGroup? group)
    {
        if (group is null)
        {
            return;
        }

        var wasOpen = ReferenceEquals(_openGroup, group);
        CloseMenu();
        if (!wasOpen)
        {
            _openGroup = group;
            group.IsOpen = true;
            OnPropertyChanged(nameof(OpenGroup));
            OnPropertyChanged(nameof(IsMenuOpen));
        }
    }

    private void CloseMenu()
    {
        if (_openGroup is null)
        {
            return;
        }

        _openGroup.IsOpen = false;
        _openGroup = null;
        OnPropertyChanged(nameof(OpenGroup));
        OnPropertyChanged(nameof(IsMenuOpen));
    }

    private void OpenItem(NavItem? item)
    {
        if (item is null)
        {
            return;
        }

        CloseMenu();
        if (item.CreateTab is not null)
        {
            OpenTab(item.Key, item.TabTitle, item.Icon, item.CreateTab);
        }
        else if (item.Run is not null)
        {
            _ = ExecuteAsync(item.Run);
        }
        else
        {
            OpenTab("soon:" + item.Key, item.Title, item.Icon, () => new ComingSoonViewModel(item.Title, item.Description, () => OpenHelp("roadmap")));
        }
    }

    /// <summary>Opens a menu entry by its key (used by the dashboard shortcuts); keys that start with "help." open a help topic.</summary>
    private void OpenByKey(string key)
    {
        if (key.StartsWith("help.", StringComparison.Ordinal))
        {
            OpenHelp(key.Substring(5));
            return;
        }

        var item = NavGroups.SelectMany(group => group.Sections).SelectMany(section => section.Items).FirstOrDefault(entry => entry.Key == key);
        if (item is not null)
        {
            OpenItem(item);
        }
    }

    private void OpenTab(string key, string title, Geometry? icon, Func<ViewModelBase> create)
    {
        var existing = Tabs.FirstOrDefault(tab => tab.Key == key);
        if (existing is not null)
        {
            SelectedTab = existing;
            return;
        }

        var content = create();
        var tab = new WorkspaceTab(key, title, icon, content, canClose: key != DashboardKey);
        tab.CloseCommand = new RelayCommand(() => CloseTab(tab));
        Tabs.Add(tab);
        SelectedTab = tab;
        _ = content.LoadAsync();
    }

    private void CloseTab(WorkspaceTab tab)
    {
        if (!tab.CanClose)
        {
            return;
        }

        var index = Tabs.IndexOf(tab);
        Tabs.Remove(tab);
        if (Tabs.Count == 0)
        {
            SelectedTab = null;
        }
        else if (_selectedTab is null || ReferenceEquals(_selectedTab, tab) || !Tabs.Contains(_selectedTab))
        {
            SelectedTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }

    private void OpenHelp(string? topic)
    {
        CloseMenu();
        var existing = Tabs.FirstOrDefault(tab => tab.Content is HelpViewModel);
        if (existing is not null)
        {
            ((HelpViewModel)existing.Content).Select(topic);
            SelectedTab = existing;
            return;
        }

        var help = new HelpViewModel(topic);
        OpenTab(HelpTabKey, "راهنما و آموزش", UiIcons.Find("IconBook"), () => help);
    }

    /// <summary>Reloads the screens whose data a document may have changed.</summary>
    private void RefreshTabs()
    {
        foreach (var tab in Tabs.ToList())
        {
            if (tab.Content is JournalListViewModel or DashboardViewModel)
            {
                _ = tab.Content.LoadAsync();
            }
        }
    }

    private void OpenSettings()
    {
        var dialog = new SettingsViewModel(_settings.Current.DisplayInToman, _settings.Current.Performance);
        if (_dialogs.ShowDialog(dialog) != true)
        {
            return;
        }

        _settings.Current.DisplayInToman = dialog.DisplayInToman;
        _settings.Current.Performance = dialog.SelectedPerformance.Key;
        _settings.Save();
        ApplySettings();
        foreach (var tab in Tabs.ToList())
        {
            _ = tab.Content.LoadAsync();
        }

        _dialogs.ShowMessage(
            "تنظیمات ذخیره شد. نمایش مبالغ و اندازهٔ صفحه\u200Cها همین حالا اعمال شد؛ تغییر حالت نمایش گرافیکی از اجرای بعدی برنامه اعمال می\u200Cشود.",
            "تنظیمات");
    }

    private void ApplySettings()
    {
        UiText.Unit = _settings.Current.DisplayInToman ? CurrencyDisplayUnit.Toman : CurrencyDisplayUnit.Rial;
        _performance = SystemProbe.Detect(_settings.Current.Performance);
        SqliteTuning.Configure(_performance.Profile);
        OnPropertyChanged(nameof(PerformanceText));
    }

    private void ShowAbout()
    {
        var message = "نرم\u200Cافزار حسابداری فارسی" + Environment.NewLine +
                      "نسخهٔ " + VersionText + Environment.NewLine + Environment.NewLine +
                      "پوشهٔ داده\u200Cها:" + Environment.NewLine + DataFolder + Environment.NewLine + Environment.NewLine +
                      "مجوز: هنوز انتخاب نشده است (فایل LICENSE).";
        _dialogs.ShowMessage(message, "درباره\u200Cی نرم\u200Cافزار");
    }
}
