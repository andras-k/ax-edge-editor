using System;
using System.Collections.Generic;
using System.Linq;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>Screen "Library" with two tabs: Programs (the unit next to a PC library) and Tones.</summary>
public sealed partial class LibraryViewModel : ViewModelBase
{
    public LibraryViewModel(Library library, Action<int> openProgram, Func<AxEdgeSession?> session,
        Action<IReadOnlyDictionary<int, ProgramData>> programsWritten, StatusBarViewModel status, Action<int> editTone)
    {
        Tones = new LibraryTonesViewModel(library, openProgram, editTone);
        Programs = new LibraryProgramsViewModel(library, session, written =>
        {
            programsWritten(written);
            Tones.Rebuild(); // "used in" follows the new slots
        }, status, openProgram);
    }

    public LibraryProgramsViewModel Programs { get; }
    public LibraryTonesViewModel Tones { get; }

    /// <summary>The library changed underneath (background refresh): re-read rows, keep the plan and the open side.</summary>
    public void Refresh()
    {
        Programs.RefreshFromLibrary();
        Tones.Rebuild();
    }

    [ObservableProperty]
    public partial string Tab { get; set; } = "programs";

    public bool IsProgramsTab => Tab == "programs";
    public bool IsTonesTab => Tab == "tones";

    partial void OnTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsProgramsTab));
        OnPropertyChanged(nameof(IsTonesTab));
    }

    [RelayCommand]
    private void ShowTab(string tab) => Tab = tab;
}

public sealed record ToneRow(int Number, string Name, int Category, IReadOnlyList<int> UsedIn, int SameNameCount)
{
    public string NumberLabel => $"T{Number:000}";
    public string CategoryName => ToneCategories.Name(Category);
    public IReadOnlyList<string> UsedInLabels => UsedIn.Select(n => $"P{n:000}").ToList();
    public bool Unused => UsedIn.Count == 0;
    public bool IsDuplicate => SameNameCount > 1;
    public string DuplicateLabel => Localization.Format(Strings.LibDuplicateLabel, SameNameCount);
}

public sealed record LibraryFilter(string Key, string Label, int Count);

/// <summary>A program that uses the selected tone, with the parts that play it.</summary>
public sealed record ToneUse(int Number, string Name, string Parts)
{
    public string NumberLabel => $"P{Number:000}";
}

/// <summary>Library → Tones: the user tones, what uses them, filters for unused / duplicate / empty.</summary>
public sealed partial class LibraryTonesViewModel : ViewModelBase
{
    private readonly Library _library;
    private readonly Action<int> _openProgram;
    private readonly Action<int> _editTone;
    private List<ToneRow> _allTones = [];
    private HashSet<int> _initTones = [];

    public LibraryTonesViewModel(Library library, Action<int> openProgram, Action<int>? editTone = null)
    {
        _library = library;
        _openProgram = openProgram;
        _editTone = editTone ?? (_ => { });
        Rebuild();
        SelectedFilter = Filters[0];
    }

    /// <summary>(Re)builds the rows from the library – also after programs moved to other slots.</summary>
    public void Rebuild()
    {
        var nameCounts = _library.Tones.Where(t => !t.IsInit).GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.Count());
        _allTones = _library.Tones.Select(t => new ToneRow(t.Number, t.Name, t.Category, _library.ProgramsUsingTone(t.Number),
            t.IsInit ? 1 : nameCounts.GetValueOrDefault(t.Name, 1))).ToList();
        _initTones = _library.Tones.Where(t => t.IsInit).Select(t => t.Number).ToHashSet();
        Filters =
        [
            new("all", Strings.FilterAll, _allTones.Count),
            new("unused", Strings.FilterUnused, _allTones.Count(t => t.Unused && !_initTones.Contains(t.Number))),
            new("dup", Strings.FilterDup, _allTones.Count(t => t.IsDuplicate)),
            new("init", Strings.FilterInit, _initTones.Count),
        ];
        Summary = Localization.Format(Strings.LibTonesSummary, _allTones.Count, _allTones.Count - _initTones.Count, _allTones.Count(t => !t.Unused));
        if (SelectedFilter is { } current) SelectedFilter = Filters.First(f => f.Key == current.Key);
        OnPropertyChanged(nameof(Filters));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Tones));
        if (SelectedTone is { } sel) SelectedTone = _allTones.FirstOrDefault(t => t.Number == sel.Number);
    }

    public IReadOnlyList<LibraryFilter> Filters { get; private set; } = [];
    public string Summary { get; private set; } = "";

    [ObservableProperty]
    public partial LibraryFilter? SelectedFilter { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    partial void OnSelectedFilterChanged(LibraryFilter? value) => OnPropertyChanged(nameof(Tones));
    partial void OnSearchChanged(string value) => OnPropertyChanged(nameof(Tones));

    public IReadOnlyList<ToneRow> Tones => _allTones
        .Where(t => SelectedFilter?.Key switch
        {
            "unused" => t.Unused && !_initTones.Contains(t.Number),
            "dup" => t.IsDuplicate,
            "init" => _initTones.Contains(t.Number),
            _ => true,
        })
        .Where(t => string.IsNullOrWhiteSpace(Search) || t.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase))
        .ToList();

    [RelayCommand]
    private void SelectFilter(LibraryFilter filter) => SelectedFilter = filter;

    [ObservableProperty]
    public partial ToneRow? SelectedTone { get; set; }

    partial void OnSelectedToneChanged(ToneRow? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(Uses));
        OnPropertyChanged(nameof(DuplicateNote));
    }

    public bool HasSelection => SelectedTone is not null;

    public IReadOnlyList<ToneUse> Uses => SelectedTone is not { } tone ? [] : _library.Programs
        .Select(p => (p, parts: p.Data.AllParts.Where(part => part.Tone.UserToneNumber == tone.Number)
            .Select(part => part.Number == ProgramData.CarrierPartNumber ? Strings.VocCarrierShort : $"{part.Number}").ToList()))
        .Where(x => x.parts.Count > 0)
        .Select(x => new ToneUse(x.p.Number, x.p.Name, Localization.Format(Strings.LbParts, string.Join(", ", x.parts))))
        .ToList();

    /// <summary>"Same name as T017" for a duplicate.</summary>
    public string? DuplicateNote => SelectedTone is { IsDuplicate: true } tone
        ? Localization.Format(Strings.LbSameName, string.Join(", ", _allTones
            .Where(t => t.Name == tone.Name && t.Number != tone.Number).Select(t => t.NumberLabel)))
        : null;

    [RelayCommand]
    private void OpenProgram(ToneUse use) => _openProgram(use.Number);

    [RelayCommand]
    private void EditTone()
    {
        if (SelectedTone is { } tone) _editTone(tone.Number);
    }
}
