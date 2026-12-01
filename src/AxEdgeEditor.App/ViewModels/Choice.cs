using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>One button of a segmented choice (a row of toggle buttons that behaves like a radio group).</summary>
public sealed class Choice(int index, string label, string? tip, Action<int> select, Func<int> current) : ObservableObject
{
    public int Index { get; } = index;
    public string Label { get; } = label;
    public string? Tip { get; } = tip;

    public bool IsSelected
    {
        get => current() == Index;
        set
        {
            if (value && current() != Index) select(Index);
            else OnPropertyChanged(); // a click on the selected one keeps it selected
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsSelected));
}
