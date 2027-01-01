using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>The patterns of the files and folders a link leaves out (ADR 0069).</summary>
public sealed partial class FilterListViewModel : ObservableObject
{
    private readonly IReadOnlyList<ExclusionFilter> _before;
    private readonly LocalNames _names;
    private readonly Action _onChange;

    /// <summary>Shows the filters of a link.</summary>
    /// <param name="before">Those it has.</param>
    /// <param name="names">What the names may be on this computer.</param>
    /// <param name="onChange">Told once one was added or removed.</param>
    /// <param name="proposed">Those proposed to a link that has none yet.</param>
    internal FilterListViewModel(IReadOnlyList<ExclusionFilter> before, LocalNames names, Action onChange, IReadOnlyList<ExclusionFilter> proposed)
    {
        (_before, _names, _onChange, IsProposed) = (before, names, onChange, proposed.Count > 0);
        foreach (var filter in before.Concat(proposed))
        {
            Rows.Add(new FilterRow(filter));
        }
    }

    public ObservableCollection<FilterRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    /// <summary>Whether the list began with the filters of the main folder, which the user did not type for this one.</summary>
    public bool IsProposed { get; }

    /// <summary>Files, then folders.</summary>
    public IReadOnlyList<string> Kinds { get; } = [UserText.Of("folders.filterFiles"), UserText.Of("folders.filterFolders")];

    /// <summary>Place in <see cref="Kinds"/> of what the next filter is about.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint))]
    public partial int Kind { get; set; }

    /// <summary>An example of that kind.</summary>
    public string Hint => UserText.Of(Kind == 1 ? "folders.filterHintFolders" : "folders.filterHintFiles");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string Text { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    public bool HasNotice => Notice.Length > 0;

    internal IReadOnlyList<ExclusionFilter> Read() => [.. Rows.Select(row => row.Filter)];

    /// <summary>Adds the filters of another computer to the list.</summary>
    internal void Add(IReadOnlyList<ExclusionFilter> filters)
    {
        foreach (var filter in filters.Except(Read()).ToList())
        {
            Rows.Add(new FilterRow(filter));
        }

        TellChange();
    }

    internal void Remove(IReadOnlyList<ExclusionFilter> filters)
    {
        foreach (var row in Rows.Where(row => filters.Contains(row.Filter)).ToList())
        {
            Rows.Remove(row);
        }

        TellChange();
    }

    /// <summary>What to save, or null when the user changed nothing.</summary>
    internal FilterChange? ReadChange() => Read().SequenceEqual(_before) ? null : new FilterChange([.. Read().Except(_before)], [.. _before.Except(Read())]);

    /// <summary>
    /// Whether the list may be saved. What is written but not added is added first, and shown: a folder name taken for files
    /// would leave nothing out.
    /// </summary>
    internal bool IsReady()
    {
        if (!CanAdd)
        {
            Notice = string.Empty;
            return true;
        }

        Notice = TryTakeText() ? UserText.Of("folders.filterTaken") : Notice;
        return false;
    }

    private bool CanAdd => !string.IsNullOrWhiteSpace(Text);

    /// <summary>Takes what is written, if anything. False when it is no pattern: saved without a word, it would leave nothing out.</summary>
    private bool TryTakeText()
    {
        Notice = string.Empty;
        if (ExclusionFilter.Read(Text, isFolder: Kind == 1, _names) is not { } filter)
        {
            Notice = UserText.Of("folders.filterNotValid", Text.Trim());
            return false;
        }

        Text = string.Empty;
        if (!Read().Contains(filter))
        {
            Rows.Add(new FilterRow(filter));
            TellChange();
        }

        return true;
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add() => TryTakeText();

    [RelayCommand]
    private void Remove(FilterRow row)
    {
        Rows.Remove(row);
        TellChange();
    }

    private void TellChange()
    {
        OnPropertyChanged(nameof(HasRows));
        _onChange();
    }
}
