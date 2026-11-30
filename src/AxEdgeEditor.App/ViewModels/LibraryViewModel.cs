using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

public sealed record ToneChip(string Name, IBrush Brush);

public sealed record ProgramRow(int Number, string Name, IReadOnlyList<ToneChip> Tones)
{
    public string NumberLabel => $"P{Number:000}";
    public bool PresetOnly => Tones.Count == 0;
}

public sealed record ToneRow(int Number, string Name, int Category, IReadOnlyList<int> UsedIn, int SameNameCount)
{
    public string NumberLabel => $"T{Number:000}";
    public IReadOnlyList<string> UsedInLabels => UsedIn.Select(n => $"P{n:000}").ToList();
    public bool Unused => UsedIn.Count == 0;
    public bool IsDuplicate => SameNameCount > 1;
    public string DuplicateLabel => Localization.Format(Strings.LibDuplicateLabel, SameNameCount);
}

public sealed record LibraryFilter(string Key, string Label, int Count);

public sealed partial class LibraryViewModel : ViewModelBase
{
    private readonly List<ProgramRow> _allPrograms;
    private readonly List<ToneRow> _allTones;
    private readonly Action<int> _openProgram;

    public LibraryViewModel(Library library, Action<int> openProgram)
    {
        _openProgram = openProgram;

        _allPrograms = library.Programs.Select(p => new ProgramRow(
                p.Number, p.Name,
                p.Data.Parts
                    .Where(part => part.KeyboardSwitch && part.Tone.UserToneNumber is not null)
                    .Select(part => new ToneChip(library.ToneDisplayName(part.Tone), PartColors.BrushFor(part.Number)))
                    .ToList()))
            .ToList();

        var nameCounts = library.Tones.Where(t => !t.IsInit)
            .GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.Count());
        _allTones = library.Tones.Select(t => new ToneRow(
                t.Number, t.Name, t.Category,
                library.ProgramsUsingTone(t.Number),
                t.IsInit ? 1 : nameCounts.GetValueOrDefault(t.Name, 1)))
            .ToList();

        var initTones = library.Tones.Where(t => t.IsInit).Select(t => t.Number).ToHashSet();
        Filters =
        [
            new("all", Strings.FilterAll, _allTones.Count),
            new("unused", Strings.FilterUnused, _allTones.Count(t => t.Unused && !initTones.Contains(t.Number))),
            new("dup", Strings.FilterDup, _allTones.Count(t => t.IsDuplicate)),
            new("init", Strings.FilterInit, initTones.Count),
        ];
        _initTones = initTones;

        ProgramsSummary = Localization.Format(Strings.LibProgramsSummary, _allPrograms.Count, _allPrograms.Count(p => !p.PresetOnly));
        TonesSummary = Localization.Format(Strings.LibTonesSummary, _allTones.Count, _allTones.Count - initTones.Count,
            _allTones.Count(t => !t.Unused));
        SelectedFilter = Filters[0];
    }

    private readonly HashSet<int> _initTones;

    public IReadOnlyList<LibraryFilter> Filters { get; }
    public string ProgramsSummary { get; }
    public string TonesSummary { get; }

    [ObservableProperty]
    public partial LibraryFilter SelectedFilter { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    partial void OnSelectedFilterChanged(LibraryFilter value) => Notify();
    partial void OnSearchChanged(string value) => Notify();

    private void Notify()
    {
        OnPropertyChanged(nameof(Programs));
        OnPropertyChanged(nameof(Tones));
    }

    public IReadOnlyList<ProgramRow> Programs => _allPrograms
        .Where(p => Matches(p.Name) || p.Tones.Any(t => Matches(t.Name)))
        .ToList();

    public IReadOnlyList<ToneRow> Tones => _allTones
        .Where(t => SelectedFilter.Key switch
        {
            "unused" => t.Unused && !_initTones.Contains(t.Number),
            "dup" => t.IsDuplicate,
            "init" => _initTones.Contains(t.Number),
            _ => true,
        })
        .Where(t => Matches(t.Name))
        .ToList();

    private bool Matches(string name) =>
        string.IsNullOrWhiteSpace(Search) || name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    private void OpenProgram(int number) => _openProgram(number);

    [RelayCommand]
    private void SelectFilter(LibraryFilter filter) => SelectedFilter = filter;
}
