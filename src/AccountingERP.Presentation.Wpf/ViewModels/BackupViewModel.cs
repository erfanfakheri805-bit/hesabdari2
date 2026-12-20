using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using AccountingERP.Application.Abstractions;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Shared.Persian;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingERP.Presentation.Wpf.ViewModels;

public sealed class BackupItem
{
    public BackupItem(BackupInfo info)
    {
        Info = info;
        FileName = info.FileName;
        var local = info.CreatedAt.ToLocalTime();
        DateText = UiText.Date(DateOnly.FromDateTime(local.DateTime)) + " " + PersianText.ToPersianDigits(local.ToString("HH:mm", CultureInfo.InvariantCulture));
        var megabytes = info.SizeBytes / 1048576m;
        SizeText = megabytes >= 1m
            ? PersianText.ToPersianDigits(megabytes.ToString("0.0", CultureInfo.InvariantCulture)) + " مگابایت"
            : UiText.Number(Math.Max(1L, info.SizeBytes / 1024)) + " کیلوبایت";
    }

    public BackupInfo Info { get; }

    public string FileName { get; }

    public string DateText { get; }

    public string SizeText { get; }
}

/// <summary>Verified backups and staged restore.</summary>
public sealed class BackupViewModel : ViewModelBase
{
    public override string PageTitle => "پشتیبان‌گیری و بازیابی";

    public override string PageSubtitle => "از اطلاعات خود نسخهٔ امن نگه دارید و در صورت نیاز برگردانید.";

    public override string HelpKey => "backup";

    private readonly ServiceRunner _runner;
    private readonly IDialogService _dialogs;
    private ObservableCollection<BackupItem> _backups = new();
    private BackupItem? _selectedBackup;
    private string _resultMessage = string.Empty;
    private string _folderText = string.Empty;

    public BackupViewModel(ServiceRunner runner, IDialogService dialogs)
    {
        _runner = runner;
        _dialogs = dialogs;
        CreateCommand = new AsyncRelayCommand(() => ExecuteAsync(CreateAsync));
        RestoreCommand = new AsyncRelayCommand(RestoreAsync, () => SelectedBackup is not null);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        RefreshCommand = new AsyncRelayCommand(() => ExecuteAsync(ReloadAsync));
    }

    public ObservableCollection<BackupItem> Backups
    {
        get => _backups;
        private set => SetProperty(ref _backups, value);
    }

    public BackupItem? SelectedBackup
    {
        get => _selectedBackup;
        set => SetProperty(ref _selectedBackup, value);
    }

    public string ResultMessage
    {
        get => _resultMessage;
        private set => SetProperty(ref _resultMessage, value);
    }

    public string FolderText
    {
        get => _folderText;
        private set => SetProperty(ref _folderText, value);
    }

    public ICommand CreateCommand { get; }

    public ICommand RestoreCommand { get; }

    public ICommand OpenFolderCommand { get; }

    public ICommand RefreshCommand { get; }

    public override Task LoadAsync() => ExecuteAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        var list = await _runner.RunAsync(provider =>
        {
            var service = provider.GetRequiredService<IBackupService>();
            FolderText = service.BackupDirectory;
            return Task.FromResult(service.List());
        });
        Backups = new ObservableCollection<BackupItem>(list.Select(info => new BackupItem(info)));
    }

    private async Task CreateAsync()
    {
        ResultMessage = string.Empty;
        var info = await _runner.RunAsync(provider => provider.GetRequiredService<IBackupService>().CreateAsync("manual"));
        await ReloadAsync();
        ResultMessage = "پشتیبان ساخته شد و سلامت آن بررسی شد: " + info.FileName;
    }

    private async Task RestoreAsync()
    {
        var selected = SelectedBackup;
        if (selected is null)
        {
            return;
        }

        if (!_dialogs.Confirm(
            "اطلاعات فعلی با پشتیبان «" + selected.FileName + "» جایگزین می\u200Cشود. پیش از جایگزینی، یک نسخهٔ پشتیبان از اطلاعات فعلی گرفته می\u200Cشود. ادامه می\u200Cدهید؟",
            "بازیابی پشتیبان"))
        {
            return;
        }

        await ExecuteAsync(async () =>
        {
            var path = selected.Info.Path;
            await _runner.ExecuteAsync(provider => provider.GetRequiredService<IBackupService>().PrepareRestoreAsync(path));
            ResultMessage = "بازیابی آماده شد. برنامه را کاملاً ببندید و دوباره باز کنید تا اجرا شود.";
        });
    }

    private void OpenFolder()
    {
        if (FolderText.Length == 0)
        {
            return;
        }

        Directory.CreateDirectory(FolderText);
        _dialogs.OpenFolder(FolderText);
    }
}
