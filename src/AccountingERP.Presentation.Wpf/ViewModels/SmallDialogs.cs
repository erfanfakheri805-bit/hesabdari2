using System.Linq;
using System.Windows.Input;
using AccountingERP.Presentation.Wpf.Mvvm;

namespace AccountingERP.Presentation.Wpf.ViewModels;

/// <summary>Asks for one line of text (for example the reason for cancelling a document).</summary>
public sealed class PromptViewModel : DialogViewModelBase
{
    public PromptViewModel(string title, string message)
    {
        Title = title;
        Message = message;
        OkCommand = new RelayCommand(Ok);
        CancelCommand = new RelayCommand(() => Close(false));
    }

    public string Title { get; }

    public string Message { get; }

    public string Text { get; set; } = string.Empty;

    public ICommand OkCommand { get; }

    public ICommand CancelCommand { get; }

    private void Ok()
    {
        if (string.IsNullOrWhiteSpace(Text))
        {
            ErrorMessage = "نوشتن این مورد الزامی است.";
            return;
        }

        ErrorMessage = string.Empty;
        Close(true);
    }
}

public sealed record PerformanceChoice(string Key, string Title);

public sealed class SettingsViewModel : DialogViewModelBase
{
    public SettingsViewModel(bool displayInToman, string performanceKey)
    {
        DisplayInToman = displayInToman;
        PerformanceChoices = new[]
        {
            new PerformanceChoice("Auto", "خودکار (پیشنهادی): برنامه خودش سیستم را می\u200Cسنجد"),
            new PerformanceChoice("Low", "سبک: برای کامپیوترهای کم\u200Cتوان و کم\u200Cحافظه"),
            new PerformanceChoice("Normal", "معمولی"),
            new PerformanceChoice("High", "قدرتمند: برای کامپیوترهای قوی")
        };
        SelectedPerformance = PerformanceChoices.FirstOrDefault(choice => choice.Key == performanceKey) ?? PerformanceChoices[0];
        SaveCommand = new RelayCommand(() => Close(true));
        CancelCommand = new RelayCommand(() => Close(false));
    }

    public bool DisplayInToman { get; set; }

    public PerformanceChoice[] PerformanceChoices { get; }

    public PerformanceChoice SelectedPerformance { get; set; }

    public ICommand SaveCommand { get; }

    public ICommand CancelCommand { get; }
}
