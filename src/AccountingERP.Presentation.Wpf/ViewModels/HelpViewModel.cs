using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using AccountingERP.Presentation.Wpf.Mvvm;
using AccountingERP.Presentation.Wpf.Services;
using AccountingERP.Shared.Help;
using AccountingERP.Shared.Persian;

namespace AccountingERP.Presentation.Wpf.ViewModels;

/// <summary>The help and training center: topics on one side, the selected page on the other, with search.</summary>
public sealed class HelpViewModel : ViewModelBase
{
    private readonly List<HelpTopic> _all;
    private HelpTopic? _selected;
    private string _searchText = string.Empty;
    private IReadOnlyList<HelpBlock> _blocks = Array.Empty<HelpBlock>();

    public HelpViewModel(string? topicKey)
    {
        _all = HelpLibrary.Topics.ToList();
        TopicsView = new ListCollectionView(_all) { Filter = Matches };
        TopicsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(HelpTopic.Group)));
        NextCommand = new RelayCommand(() => Move(1), () => CanMove(1));
        PreviousCommand = new RelayCommand(() => Move(-1), () => CanMove(-1));
        Select(topicKey);
    }

    public override string PageTitle => "راهنما و آموزش";

    public override string PageSubtitle => "آموزش گام‌به‌گام کار با برنامه؛ حتی اگر حسابداری نمی‌دانید.";

    public override string HelpKey => "tour";

    public ListCollectionView TopicsView { get; }

    public HelpTopic? SelectedTopic
    {
        get => _selected;
        set
        {
            if (value is null || ReferenceEquals(value, _selected))
            {
                return;
            }

            _selected = value;
            _blocks = HelpParser.ParseBody(value.Body);
            OnPropertyChanged(nameof(SelectedTopic));
            OnPropertyChanged(nameof(Blocks));
            OnPropertyChanged(nameof(TopicTitle));
            OnPropertyChanged(nameof(TopicGroup));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public IReadOnlyList<HelpBlock> Blocks => _blocks;

    public string TopicTitle => _selected?.Title ?? string.Empty;

    public string TopicGroup => _selected?.Group ?? string.Empty;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                TopicsView.Refresh();
            }
        }
    }

    public ICommand NextCommand { get; }

    public ICommand PreviousCommand { get; }

    /// <summary>Opens a topic by its key (the first topic when the key is unknown or empty).</summary>
    public void Select(string? key)
    {
        if (_searchText.Length > 0)
        {
            SearchText = string.Empty;
        }

        var topic = _all.FirstOrDefault(item => item.Key == key)
            ?? _all.FirstOrDefault(item => item.Key == "start")
            ?? _all.FirstOrDefault();
        if (topic is not null)
        {
            SelectedTopic = topic;
        }
    }

    private bool Matches(object item) =>
        item is HelpTopic topic
        && (string.IsNullOrWhiteSpace(_searchText)
            || PersianText.ContainsNormalized(topic.Title, _searchText)
            || PersianText.ContainsNormalized(topic.Body, _searchText));

    private int IndexOfSelected() => _selected is null ? -1 : _all.IndexOf(_selected);

    private bool CanMove(int step)
    {
        var target = IndexOfSelected() + step;
        return _selected is not null && target >= 0 && target < _all.Count;
    }

    private void Move(int step)
    {
        if (CanMove(step))
        {
            SelectedTopic = _all[IndexOfSelected() + step];
        }
    }
}
