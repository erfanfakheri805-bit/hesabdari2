using System;
using System.Windows.Input;
using AccountingERP.Presentation.Wpf.Mvvm;

namespace AccountingERP.Presentation.Wpf.ViewModels;

/// <summary>The page of a menu entry that is not built yet: says what it will do and what to use meanwhile.</summary>
public sealed class ComingSoonViewModel : ViewModelBase
{
    private readonly string _title;

    public ComingSoonViewModel(string title, string description, Action openRoadmap)
    {
        _title = title;
        Description = description;
        OpenRoadmapCommand = new RelayCommand(openRoadmap);
    }

    public override string PageTitle => _title;

    public override string PageSubtitle => "این بخش در این نسخه هنوز ساخته نشده است.";

    public override string HelpKey => "roadmap";

    public string Description { get; }

    public ICommand OpenRoadmapCommand { get; }
}
