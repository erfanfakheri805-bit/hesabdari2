using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;

namespace AccountingERP.Presentation.Wpf.Mvvm;

/// <summary>Finds an icon (a vector path) in the application resources. Vector icons work on every Windows version.</summary>
public static class UiIcons
{
    public static Geometry? Find(string key) => System.Windows.Application.Current?.TryFindResource(key) as Geometry;
}

/// <summary>One entry of the big menu: opens a screen in a tab, runs an action (usually a dialog) or is still to be built.</summary>
public sealed class NavItem
{
    public NavItem(string key, string title, string iconKey, Func<ViewModelBase>? createTab, Func<Task>? run, string description, string? tabTitle = null)
    {
        Key = key;
        Title = title;
        TabTitle = tabTitle ?? title;
        Icon = UiIcons.Find(iconKey);
        CreateTab = createTab;
        Run = run;
        Description = description;
    }

    public string Key { get; }

    public string Title { get; }

    /// <summary>The title of the tab (several entries can open the same tab).</summary>
    public string TabTitle { get; }

    public Geometry? Icon { get; }

    /// <summary>Creates the screen shown in a tab; null for actions and for entries that are not built yet.</summary>
    public Func<ViewModelBase>? CreateTab { get; }

    /// <summary>The action to run (for example a dialog); null for tabs and for entries that are not built yet.</summary>
    public Func<Task>? Run { get; }

    /// <summary>What a not-yet-built entry will do, and what to use meanwhile.</summary>
    public string Description { get; }

    public bool IsAvailable => CreateTab is not null || Run is not null;
}

/// <summary>A titled column of the big menu.</summary>
public sealed class NavSection
{
    public NavSection(string title, IReadOnlyList<NavItem> items)
    {
        Title = title;
        Items = items;
    }

    public string Title { get; }

    public IReadOnlyList<NavItem> Items { get; }
}

/// <summary>A button of the top bar and the big menu it opens.</summary>
public sealed class NavGroup : ObservableObject
{
    private bool _isOpen;

    public NavGroup(string key, string title, string iconKey, IReadOnlyList<NavSection> sections)
    {
        Key = key;
        Title = title;
        Icon = UiIcons.Find(iconKey);
        Sections = sections;
    }

    public string Key { get; }

    public string Title { get; }

    public Geometry? Icon { get; }

    public IReadOnlyList<NavSection> Sections { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set => SetProperty(ref _isOpen, value);
    }
}

/// <summary>A screen open in the workspace.</summary>
public sealed class WorkspaceTab : ObservableObject
{
    public WorkspaceTab(string key, string title, Geometry? icon, ViewModelBase content, bool canClose)
    {
        Key = key;
        Title = title;
        Icon = icon;
        Content = content;
        CanClose = canClose;
    }

    public string Key { get; }

    public string Title { get; }

    public Geometry? Icon { get; }

    public ViewModelBase Content { get; }

    public bool CanClose { get; }

    public ICommand? CloseCommand { get; set; }
}
