using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using System.Threading.Tasks;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

public sealed record ToneChip(string Name, IBrush Brush);

/// <summary>A program slot. While rearranging, <see cref="Source"/> is the slot the content comes from.</summary>
public sealed record ProgramRow(int Number, string Name, IReadOnlyList<ToneChip> Tones, int Source = 0)
{
    public string NumberLabel => $"P{Number:000}";
    public bool PresetOnly => Tones.Count == 0;
    public bool IsMoved => Source != 0 && Source != Number;
    public string FromLabel => IsMoved ? $"← P{Source:000}" : "";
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
    private List<ProgramRow> _allPrograms = [];
    private List<ToneRow> _allTones = [];
    private readonly Action<int> _openProgram;

    private readonly Func<AxEdgeSession?> _session;
    private readonly Action<IReadOnlyDictionary<int, ProgramData>> _programsWritten;
    private readonly Library _library;
    private readonly StatusBarViewModel _statusBar;

    public LibraryViewModel(Library library, Action<int> openProgram,
        Func<AxEdgeSession?>? session = null, Action<IReadOnlyDictionary<int, ProgramData>>? programsWritten = null,
        StatusBarViewModel? statusBar = null)
    {
        _statusBar = statusBar ?? new StatusBarViewModel();
        _openProgram = openProgram;
        _library = library;
        _session = session ?? (() => null);
        _programsWritten = programsWritten ?? (_ => { });
        _plan = new ProgramArrangement(library.Programs.Count);
        Build();
        SelectedFilter = Filters[0];
    }

    /// <summary>(Re)builds every row from the library – also after a rearrangement changed the slots.</summary>
    private void Build()
    {
        var library = _library;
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
        if (SelectedFilter is { } current) SelectedFilter = Filters.First(f => f.Key == current.Key);
        OnPropertyChanged(nameof(Filters));
        OnPropertyChanged(nameof(ProgramsSummary));
        OnPropertyChanged(nameof(TonesSummary));
        OnPropertyChanged(nameof(Programs));
        OnPropertyChanged(nameof(Tones));
    }

    private HashSet<int> _initTones = [];

    public IReadOnlyList<LibraryFilter> Filters { get; private set; } = [];
    public string ProgramsSummary { get; private set; } = "";
    public string TonesSummary { get; private set; } = "";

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

    public IReadOnlyList<ProgramRow> Programs => IsArranging
        ? Enumerable.Range(1, _plan.Count).Select(slot => _allPrograms[_plan.SourceOf(slot) - 1] with { Number = slot, Source = _plan.SourceOf(slot) }).ToList()
        : _allPrograms.Where(p => Matches(p.Name) || p.Tones.Any(t => Matches(t.Name))).ToList();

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
    private void OpenProgram(int number)
    {
        if (!IsArranging) _openProgram(number);
    }

    // ---------------- rearranging programs ----------------

    private ProgramArrangement _plan;

    [ObservableProperty]
    public partial bool IsArranging { get; set; }

    partial void OnIsArrangingChanged(bool value)
    {
        IsConfirming = false;
        OnPropertyChanged(nameof(Programs));
    }

    [ObservableProperty]
    public partial ProgramRow? SelectedProgram { get; set; }

    partial void OnSelectedProgramChanged(ProgramRow? value)
    {
        if (value is not null && TargetSlot == 0) TargetSlot = value.Number;
    }

    [ObservableProperty]
    public partial decimal TargetSlot { get; set; }

    [ObservableProperty]
    public partial bool IsConfirming { get; set; }

    [ObservableProperty]
    public partial bool IsWriting { get; set; }

    [ObservableProperty]
    public partial double WriteProgress { get; set; }

    [ObservableProperty]
    public partial string? ArrangeStatus { get; set; }

    public bool CanWrite => _session()?.WritesEnabled == true;
    public bool HasPlanChanges => _plan.HasChanges;

    public string PlanSummary
    {
        get
        {
            var changes = _plan.Changes;
            if (changes.Count == 0) return Strings.ArrNoChanges;
            var text = Localization.Format(Strings.ArrChanges, changes.Count);
            var lost = _plan.Lost;
            if (lost.Count > 0)
                text += " · " + Localization.Format(Strings.ArrLost,
                    string.Join(", ", lost.Take(4).Select(n => $"P{n:000} {_allPrograms[n - 1].Name}")) + (lost.Count > 4 ? "…" : ""));
            return text;
        }
    }

    public string ConfirmText => Localization.Format(Strings.ArrConfirm, _plan.Changes.Count);

    private void PlanChanged(int? select)
    {
        IsConfirming = false;
        OnPropertyChanged(nameof(Programs));
        OnPropertyChanged(nameof(PlanSummary));
        OnPropertyChanged(nameof(HasPlanChanges));
        OnPropertyChanged(nameof(ConfirmText));
        if (select is { } slot) SelectedProgram = Programs[slot - 1];
    }

    private int? Selected => SelectedProgram?.Number;
    private int Target => Math.Clamp((int)TargetSlot, 1, _plan.Count);

    [RelayCommand]
    private void StartArranging()
    {
        Search = "";
        IsArranging = true;
    }

    [RelayCommand]
    private void StopArranging()
    {
        _plan.Reset();
        IsArranging = false;
        PlanChanged(null);
    }

    [RelayCommand]
    private void MoveUp()
    {
        if (Selected is not { } s || s <= 1) return;
        _plan.Move(s, s - 1);
        PlanChanged(s - 1);
    }

    [RelayCommand]
    private void MoveDown()
    {
        if (Selected is not { } s || s >= _plan.Count) return;
        _plan.Move(s, s + 1);
        PlanChanged(s + 1);
    }

    [RelayCommand]
    private void MoveTo()
    {
        if (Selected is not { } s) return;
        _plan.Move(s, Target);
        PlanChanged(Target);
    }

    [RelayCommand]
    private void SwapWith()
    {
        if (Selected is not { } s) return;
        _plan.Swap(s, Target);
        PlanChanged(Target);
    }

    [RelayCommand]
    private void CopyTo()
    {
        if (Selected is not { } s) return;
        _plan.CopyTo(s, Target);
        PlanChanged(Target);
    }

    [RelayCommand]
    private void ResetPlan()
    {
        _plan.Reset();
        PlanChanged(null);
    }

    [RelayCommand]
    private void Apply()
    {
        if (!_plan.HasChanges) return;
        if (!CanWrite) { ArrangeStatus = Strings.WritesDisabled; return; }
        IsConfirming = true;
    }

    [RelayCommand]
    private void CancelApply() => IsConfirming = false;

    [RelayCommand]
    private async Task ConfirmApply()
    {
        IsConfirming = false;
        if (_session() is not { } session || !_plan.HasChanges) return;
        IsWriting = true;
        WriteProgress = 0;
        using var op = _statusBar.Begin(Strings.StArranging);
        var progress = new Progress<BackupProgress>(p =>
        {
            op.Report((int)Math.Round(p.Phase == "Read" ? 20.0 * p.Done / p.Total : 20 + 80.0 * p.Done / p.Total), 100,
                $"{p.Done}/{p.Total} {p.Item}");
            // reading is quick, writing (+ verify) is most of the time
            WriteProgress = p.Phase == "Read" ? 20.0 * p.Done / p.Total : 20 + 80.0 * p.Done / p.Total;
            ArrangeStatus = Localization.Format(p.Phase == "Read" ? Strings.ArrReading : Strings.ArrWriting, p.Done, p.Total, p.Item);
        });
        try
        {
            var plan = _plan;
            var result = await Task.Run(() => ArrangementWriter.Apply(session, plan,
                (slot, data) => { if (!session.IsVirtual) SlotBackups.Save(slot, data); }, progress));
            _programsWritten(result.NewContent); // updates the shared library first
            Build();
            _plan.Reset();
            ArrangeStatus = Localization.Format(session.IsVirtual ? Strings.ArrDoneVirtual : Strings.ArrDone,
                result.Written.Count, SlotBackups.Folder);
            op.Complete(ArrangeStatus);
            PlanChanged(null);
        }
        catch (Exception ex)
        {
            Log.Error("Library", "rearranging failed", ex);
            ArrangeStatus = Localization.Format(Strings.ArrFailed, ex.Message, SlotBackups.Folder);
            op.Fail(ArrangeStatus);
        }
        finally
        {
            IsWriting = false;
        }
    }


    [RelayCommand]
    private void SelectFilter(LibraryFilter filter) => SelectedFilter = filter;
}
