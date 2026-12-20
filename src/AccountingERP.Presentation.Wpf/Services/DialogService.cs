using System;
using System.Diagnostics;
using System.Windows;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.ViewModels;
using AccountingERP.Presentation.Wpf.Views;
using Microsoft.Win32;

namespace AccountingERP.Presentation.Wpf.Services;

/// <summary>Everything a view model may ask the user without touching WPF itself.</summary>
public interface IDialogService
{
    /// <summary>Shows the window that belongs to the view model; true when it was confirmed.</summary>
    bool? ShowDialog(DialogViewModelBase viewModel);

    bool Confirm(string message, string title);

    void ShowMessage(string message, string title);

    string? PickSaveFile(string suggestedName, string filter);

    void OpenFolder(string path);
}

public sealed class DialogService : IDialogService
{
    private const MessageBoxOptions RtlOptions = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

    public bool? ShowDialog(DialogViewModelBase viewModel)
    {
        Window window = viewModel switch
        {
            NewAccountViewModel => new NewAccountWindow(),
            NewDetailViewModel => new NewDetailWindow(),
            JournalEntryViewModel => new JournalEntryWindow(),
            VoucherViewModel => new VoucherWindow(),
            PromptViewModel => new PromptWindow(),
            SettingsViewModel => new SettingsWindow(),
            _ => throw new InvalidOperationException("No window is registered for " + viewModel.GetType().Name)
        };

        window.DataContext = viewModel;
        window.Owner = Owner;
        viewModel.CloseRequested += result => window.DialogResult = result;
        return window.ShowDialog();
    }

    public bool Confirm(string message, string title) =>
        Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public void ShowMessage(string message, string title) =>
        Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK);

    public string? PickSaveFile(string suggestedName, string filter)
    {
        var dialog = new SaveFileDialog { FileName = suggestedName, Filter = filter, AddExtension = true };
        var owner = Owner;
        var accepted = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return accepted == true ? dialog.FileName : null;
    }

    private static MessageBoxResult Show(
        string message,
        string title,
        MessageBoxButton button,
        MessageBoxImage image,
        MessageBoxResult defaultResult)
    {
        var owner = Owner;
        return owner is null
            ? MessageBox.Show(message, title, button, image, defaultResult, RtlOptions)
            : MessageBox.Show(owner, message, title, button, image, defaultResult, RtlOptions);
    }

    public void OpenFolder(string path)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "\"" + path + "\"",
            UseShellExecute = true
        });
    }

    // "System.Windows.Application" is written out because the solution also has an AccountingERP.Application namespace.
    private static Window? Owner => System.Windows.Application.Current?.MainWindow;
}
