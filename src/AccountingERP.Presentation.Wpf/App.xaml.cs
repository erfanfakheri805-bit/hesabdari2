using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AccountingERP.Application.Abstractions;
using AccountingERP.Application.Companies;
using AccountingERP.Application.Localization;
using AccountingERP.Infrastructure;
using AccountingERP.Infrastructure.Persistence;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Shared.Finance;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf;

// "System.Windows.Application" is written out because the solution also has an AccountingERP.Application namespace.
public partial class App : System.Windows.Application
{
    private const MessageBoxOptions RtlOptions = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

    private ServiceProvider? _services;
    private Mutex? _instanceMutex;
    private bool _ownsInstanceMutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        try
        {
            var paths = AppPaths.Resolve();
            if (!TryBecomeTheOnlyInstance(paths))
            {
                MessageBox.Show(
                    "برنامه از قبل در حال اجراست. پنجرهٔ باز\u200Cشده را در نوار وظیفه پیدا کنید.",
                    "نرم\u200Cافزار حسابداری",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information,
                    MessageBoxResult.OK,
                    RtlOptions);
                Shutdown();
                return;
            }

            paths.EnsureDirectories();
            AppLog.Initialize(paths.LogDirectory);
            AppLog.Info("startup", "Application starting.");

            // 1. learn about this computer and tune everything before the first window or database connection exists
            var settings = new SettingsStore(Path.Combine(paths.Root, "settings.json"));
            settings.Load();
            var performance = SystemProbe.Detect(settings.Current.Performance);
            ApplyEnvironment(settings, performance);
            AppLog.Info("startup", "Performance tier " + performance.Profile.Tier + ", software rendering: " + performance.UsesSoftwareRendering);

            // 2. a restore staged earlier is applied now, while nothing has the database open
            var backupOptions = new BackupOptions(paths.DatabaseFile, paths.BackupDirectory);
            await ApplyPendingRestoreAsync(backupOptions);

            var services = new ServiceCollection();
            services.AddAccountingPersistence(paths.DatabaseFile, paths.BackupDirectory);
            _services = services.BuildServiceProvider();

            // 3. the window is on screen before any database work starts, so the program never looks frozen
            var viewModel = new MainViewModel(
                new ServiceRunner(_services),
                new DialogService(),
                settings,
                performance,
                GetVersion(),
                paths.Root);
            var window = new MainWindow(viewModel);
            MainWindow = window;
            window.Show();

            await InitializeDatabaseAsync();
            AppLog.Info("database", "Database is ready.");
            await viewModel.StartAsync();
            _ = AutoBackupAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error("startup", "Startup failed.", exception);
            MessageBox.Show(
                "برنامه اجرا نشد. " + ErrorTranslator.Translate(exception).Message,
                "خطا",
                MessageBoxButton.OK,
                MessageBoxImage.Error,
                MessageBoxResult.OK,
                RtlOptions);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        if (_instanceMutex is not null)
        {
            if (_ownsInstanceMutex)
            {
                try
                {
                    _instanceMutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                    // released from another thread: the operating system frees it when the process ends
                }
            }

            _instanceMutex.Dispose();
        }

        base.OnExit(e);
    }

    /// <summary>One copy per data folder: two copies would fight over the same database file and slow each other down.</summary>
    private bool TryBecomeTheOnlyInstance(AppPaths paths)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(paths.Root).ToLowerInvariant())))[..16];
        _instanceMutex = new Mutex(true, "Local\\AccountingERP-" + hash, out var createdNew);
        _ownsInstanceMutex = createdNew;
        return createdNew;
    }

    private static void ApplyEnvironment(SettingsStore settings, PerformanceInfo performance)
    {
        if (performance.UsesSoftwareRendering)
        {
            // no graphics card (or a remote session): skip the GPU path entirely, it is slower and less reliable there
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        }

        SqliteTuning.Configure(performance.Profile);
        UiText.Unit = settings.Current.DisplayInToman ? CurrencyDisplayUnit.Toman : CurrencyDisplayUnit.Rial;
    }

    private static async Task ApplyPendingRestoreAsync(BackupOptions options)
    {
        try
        {
            if (await SqliteBackupService.ApplyPendingRestoreAsync(options))
            {
                AppLog.Info("restore", "A staged backup was restored.");
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("restore", "Restoring the staged backup failed.", exception);
            MessageBox.Show(
                ErrorTranslator.Translate(exception).Message,
                "بازیابی پشتیبان",
                MessageBoxButton.OK,
                MessageBoxImage.Warning,
                MessageBoxResult.OK,
                RtlOptions);
        }
    }

    private async Task InitializeDatabaseAsync()
    {
        if (_services is null)
        {
            return;
        }

        await using var scope = _services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        await AccountingDatabaseInitializer.InitializeAsync(database);
    }

    /// <summary>Best effort: a backup at most once a day, only when there is a company worth backing up.</summary>
    private async Task AutoBackupAsync()
    {
        try
        {
            if (_services is null)
            {
                return;
            }

            await using var scope = _services.CreateAsyncScope();
            var context = await scope.ServiceProvider.GetRequiredService<CompanyService>().GetCurrentAsync();
            if (context is null)
            {
                return;
            }

            var backups = scope.ServiceProvider.GetRequiredService<IBackupService>();
            var last = backups.List().FirstOrDefault();
            if (last is null || DateTimeOffset.UtcNow - last.CreatedAt > TimeSpan.FromHours(24))
            {
                await backups.CreateAsync("auto");
                AppLog.Info("backup", "Automatic backup created.");
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("backup", "Automatic backup failed.", exception);
        }
    }

    private static string GetVersion()
    {
        var assembly = typeof(App).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";
        var plus = version.IndexOf('+');
        return plus > 0 ? version.Substring(0, plus) : version;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Error("ui", "Unhandled UI exception.", e.Exception);
        MessageBox.Show(
            "خطای غیرمنتظره\u200Cای رخ داد. جزئیات فنی در گزارش خطا ثبت شده است.",
            "خطا",
            MessageBoxButton.OK,
            MessageBoxImage.Error,
            MessageBoxResult.OK,
            RtlOptions);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        AppLog.Error("unhandled", "Unhandled exception.", e.ExceptionObject as Exception);
    }
}
