using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Files;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>Where a drop lands on a row: in front of it (insert), on it (replace / swap), or after the last row.</summary>
public enum DropMode { Before, Onto, End }

/// <summary>Which list a dragged row comes from or is dropped on.</summary>
public enum DragList { Device, Side }

/// <summary>A tone chip on a program row (part colour, tone name).</summary>
public sealed record ToneChip(string Name, IBrush Brush, bool IsPreset)
{
    public IBrush Foreground => IsPreset ? PresetText : DarkText;
    public IBrush Background => IsPreset ? PresetBg : Brush;
    private static readonly IBrush DarkText = new SolidColorBrush(Color.Parse("#0F1114"));
    private static readonly IBrush PresetText = new SolidColorBrush(Color.Parse("#B4BAC4"));
    private static readonly IBrush PresetBg = new SolidColorBrush(Color.Parse("#2E333B"));
}

/// <summary>A row of either list, with the drop indicator the drag puts on it.</summary>
public abstract partial class LibraryRow : ViewModelBase
{
    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<ToneChip> Chips { get; set; } = [];

    [ObservableProperty]
    public partial bool DropBefore { get; set; }

    [ObservableProperty]
    public partial bool DropOnto { get; set; }

    [ObservableProperty]
    public partial bool IsDragged { get; set; }
}

/// <summary>One of the unit's 320 slots, showing what it will hold when the plan is written.</summary>
public sealed partial class DeviceRow(int slot) : LibraryRow
{
    public int Slot { get; } = slot;
    public string SlotLabel => $"P{Slot:000}";

    [ObservableProperty]
    public partial bool IsChanged { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    /// <summary>"← P012" or "from PC · Koncert · 8".</summary>
    [ObservableProperty]
    public partial string Origin { get; set; } = "";
}

/// <summary>A program of the opened PC library or backup.</summary>
public sealed partial class SideRow(int index) : LibraryRow
{
    public int Index { get; set; } = index;
    public string IndexLabel => Index.ToString();
    public void Renumber(int index) { Index = index; OnPropertyChanged(nameof(IndexLabel)); }
}

/// <summary>A .axlib file in the left column.</summary>
public sealed partial class PcLibraryItem(PcLibraryStore.Entry entry) : ViewModelBase
{
    public PcLibraryStore.Entry Entry { get; } = entry;
    public string Name => Entry.Name;
    public string Meta => Localization.Format(Strings.LbLibraryMeta, Entry.Count, Entry.Modified.ToString("d", Strings.Culture));

    [ObservableProperty]
    public partial bool IsOpen { get; set; }
}

/// <summary>A full backup offered as the second library.</summary>
public sealed record BackupChoice(BackupStore.FullBackup Backup)
{
    public string Name => Backup.Name;
}

/// <summary>One line of the write confirmation: slot, what it holds now, what it will hold.</summary>
public sealed record ConfirmRow(string Slot, string Before, string After, string Origin);

/// <summary>
/// Library → Programs: the unit's slots on the left of a second library (a PC library or a backup), drag and drop
/// between them into a plan, and writing the plan to the unit.
/// </summary>
public sealed partial class LibraryProgramsViewModel : ViewModelBase
{
    private readonly Library _library;
    private readonly Func<AxEdgeSession?> _session;
    private readonly Action<IReadOnlyDictionary<int, ProgramData>> _programsWritten;
    private readonly StatusBarViewModel _status;
    private readonly Action<int> _openProgram;
    private readonly ProgramArrangement _plan;

    public LibraryProgramsViewModel(Library library, Func<AxEdgeSession?> session,
        Action<IReadOnlyDictionary<int, ProgramData>> programsWritten, StatusBarViewModel status, Action<int> openProgram)
    {
        _library = library;
        _session = session;
        _programsWritten = programsWritten;
        _status = status;
        _openProgram = openProgram;
        _plan = new ProgramArrangement(library.Programs.Count);
        DeviceRows = new ObservableCollection<DeviceRow>(Enumerable.Range(1, library.Programs.Count).Select(n => new DeviceRow(n)));
        RefreshDevice();
        ReloadLibraries();
        Backups = BackupStore.List().Select(b => new BackupChoice(b)).ToList();
    }

    // ---------------- left: libraries on the PC ----------------

    public ObservableCollection<PcLibraryItem> PcLibraries { get; } = [];
    public IReadOnlyList<BackupChoice> Backups { get; }
    public bool HasBackups => Backups.Count > 0;
    public string LibraryFolder => PcLibraryStore.Folder;

    public void ReloadLibraries()
    {
        PcLibraries.Clear();
        foreach (var e in PcLibraryStore.List())
            PcLibraries.Add(new PcLibraryItem(e) { IsOpen = e.Path == _pcPath });
    }

    [RelayCommand]
    private void NewLibrary()
    {
        var name = Localization.Format(Strings.LbNewName, DateTime.Now.ToString("d", Strings.Culture));
        var path = PcLibraryStore.Create(name);
        ReloadLibraries();
        OpenLibrary(path);
    }

    /// <summary>Called by the view with the file the user picked.</summary>
    public void ImportLibrary(string source)
    {
        try
        {
            var path = PcLibraryStore.Import(source);
            ReloadLibraries();
            OpenLibrary(path);
            _status.Begin(Strings.LbImport).Complete(Localization.Format(Strings.LbImported, Path.GetFileName(source)));
        }
        catch (Exception ex)
        {
            _status.Begin(Strings.LbImport).Fail(Localization.Format(Strings.LbImportFailed, ex.Message));
        }
    }

    /// <summary>Called by the view with the target path the user picked.</summary>
    public void ExportLibrary(string target)
    {
        if (_pcPath is null) return;
        try
        {
            File.Copy(_pcPath, target, overwrite: true);
            _status.Begin(Strings.LbExport).Complete(Localization.Format(Strings.LbExported, target));
        }
        catch (Exception ex)
        {
            _status.Begin(Strings.LbExport).Fail(ex.Message);
        }
    }

    [RelayCommand]
    private void OpenPcLibrary(PcLibraryItem item) => OpenLibrary(item.Entry.Path);

    // ---------------- right: the second library ----------------

    private string? _pcPath;
    private ProgramLibraryFile? _pcFile;
    private string? _backupFolder;
    private BackupManifest? _backupManifest;
    private List<LibraryProgram> _sidePrograms = [];

    public ObservableCollection<SideRow> SideRows { get; } = [];

    [ObservableProperty]
    public partial string SideKind { get; set; } = "none";

    public bool HasSide => SideKind != "none";
    public bool IsSideEmpty => SideKind == "none";
    public bool IsSidePc => SideKind == "pc";
    public bool IsSideBackup => SideKind == "backup";

    partial void OnSideKindChanged(string value)
    {
        OnPropertyChanged(nameof(HasSide));
        OnPropertyChanged(nameof(IsSideEmpty));
        OnPropertyChanged(nameof(IsSidePc));
        OnPropertyChanged(nameof(IsSideBackup));
    }

    [ObservableProperty]
    public partial string SideName { get; set; } = "";

    partial void OnSideNameChanged(string value)
    {
        // renaming the opened PC library in its header
        if (_pcFile is null || _pcPath is null || value == _pcFile.Name || string.IsNullOrWhiteSpace(value)) return;
        _pcFile.Name = value.Trim();
        SavePc();
        ReloadLibraries();
    }

    public string SideMeta => SideKind switch
    {
        "pc" => Localization.Format(Strings.LbPrograms, _sidePrograms.Count),
        "backup" => Localization.Format(Strings.LbBackupMeta, _sidePrograms.Count),
        _ => "",
    };

    public void OpenLibrary(string path)
    {
        try
        {
            _pcFile = ProgramLibraryFile.Load(path);
            _pcPath = path;
            _backupFolder = null;
            _sidePrograms = _pcFile.Programs;
            SideName = _pcFile.Name;
            SideKind = "pc";
            RebuildSide();
            foreach (var l in PcLibraries) l.IsOpen = l.Entry.Path == path;
        }
        catch (Exception ex)
        {
            _status.Begin(Strings.LbOpen).Fail(Localization.Format(Strings.LbOpenFailed, Path.GetFileName(path), ex.Message));
        }
    }

    [RelayCommand]
    private async Task OpenBackup(BackupChoice choice)
    {
        var backup = choice.Backup;
        using var op = _status.Begin(Localization.Format(Strings.StLoadingLibrary, backup.Name));
        try
        {
            var (manifest, programs) = await Task.Run(() =>
            {
                var m = BackupReader.ReadManifest(backup.Folder);
                var lib = BackupReader.LoadLibrary(backup.Folder);
                return (m, lib.Programs.Select(p => new LibraryProgram(p.Data, new Dictionary<int, ToneData>())).ToList());
            });
            _pcFile = null;
            _pcPath = null;
            _backupFolder = backup.Folder;
            _backupManifest = manifest;
            _sidePrograms = programs;
            SideName = backup.Name;
            SideKind = "backup";
            RebuildSide();
            foreach (var l in PcLibraries) l.IsOpen = false;
            op.Complete(Localization.Format(Strings.StLibraryLoaded, backup.Name, op.Seconds));
        }
        catch (Exception ex)
        {
            op.Fail(Localization.Format(Strings.LbOpenFailed, backup.Name, ex.Message));
        }
    }

    [RelayCommand]
    private void CloseSide()
    {
        _pcFile = null;
        _pcPath = null;
        _backupFolder = null;
        _sidePrograms = [];
        SideRows.Clear();
        SideKind = "none";
        foreach (var l in PcLibraries) l.IsOpen = false;
    }

    [RelayCommand]
    private void RemoveSideRow(SideRow row)
    {
        if (!IsSidePc || row.Index < 1 || row.Index > _sidePrograms.Count) return;
        _sidePrograms.RemoveAt(row.Index - 1);
        SavePc();
        RebuildSide();
    }

    private void RebuildSide()
    {
        SideRows.Clear();
        for (var i = 0; i < _sidePrograms.Count; i++)
        {
            var p = _sidePrograms[i];
            SideRows.Add(new SideRow(i + 1) { Name = p.Name, Chips = Chips(p.Data, n => p.Tones.TryGetValue(n, out var t) ? t.Name : null) });
        }
        OnPropertyChanged(nameof(SideMeta));
    }

    private void SavePc()
    {
        if (_pcFile is null || _pcPath is null) return;
        try
        {
            _pcFile.Save(_pcPath);
        }
        catch (Exception ex)
        {
            _status.Begin(Strings.LbSave).Fail(Localization.Format(Strings.LbSaveFailed, ex.Message));
        }
    }

    /// <summary>The program behind a side row – for a backup with the user tones the backup holds.</summary>
    private LibraryProgram SideProgram(int index)
    {
        var p = _sidePrograms[index - 1];
        if (_backupFolder is null || _backupManifest is null || p.Tones.Count > 0) return p;
        var tones = new Dictionary<int, ToneData>();
        foreach (var n in LibraryProgram.UserTonesOf(p.Data))
            if (BackupReader.LoadTone(_backupFolder, _backupManifest, n) is { } tone) tones[n] = tone;
        return _sidePrograms[index - 1] = new LibraryProgram(p.Data, tones);
    }

    private string SideOrigin(int index) => $"{SideName} · {index}";

    // ---------------- middle: the unit's slots, as planned ----------------

    public ObservableCollection<DeviceRow> DeviceRows { get; }

    [ObservableProperty]
    public partial DeviceRow? SelectedDevice { get; set; }

    [ObservableProperty]
    public partial SideRow? SelectedSide { get; set; }

    public bool HasPlanChanges => _plan.HasChanges;

    public string PlanSummary
    {
        get
        {
            var changes = _plan.Changes;
            if (changes.Count == 0) return Strings.LbNoChanges;
            var text = Localization.Format(Strings.ArrChanges, changes.Count);
            var lost = _plan.Lost.Where(n => !IsEmptySlot(n)).ToList();
            if (lost.Count > 0)
                text += " · " + Localization.Format(Strings.ArrLost,
                    string.Join(", ", lost.Take(4).Select(n => $"P{n:000} {_library.Programs[n - 1].Name}")) + (lost.Count > 4 ? "…" : ""));
            return text;
        }
    }

    private bool IsEmptySlot(int slot) => _library.Programs[slot - 1].Name.StartsWith("INIT", StringComparison.OrdinalIgnoreCase);

    private bool IsEmpty(ArrangementEntry e) => e.External is { } x
        ? x.Name.StartsWith("INIT", StringComparison.OrdinalIgnoreCase)
        : IsEmptySlot(e.FromSlot!.Value);

    public void RefreshFromLibrary() => RefreshDevice();

    private void RefreshDevice()
    {
        foreach (var row in DeviceRows)
        {
            var entry = _plan.EntryAt(row.Slot);
            if (entry.External is { } x)
            {
                row.Name = x.Name;
                row.Chips = Chips(x.Data, n => x.Tones.TryGetValue(n, out var t) ? t.Name : null);
                row.Origin = Localization.Format(Strings.LbFrom, entry.Origin ?? "");
            }
            else
            {
                var from = entry.FromSlot!.Value;
                row.Name = _library.Programs[from - 1].Name;
                row.Chips = Chips(_library.Programs[from - 1].Data, _ => null);
                row.Origin = from == row.Slot ? "" : $"← P{from:000}";
            }
            row.IsChanged = _plan.IsChanged(row.Slot);
            row.IsEmpty = IsEmpty(entry);
        }
        OnPropertyChanged(nameof(PlanSummary));
        OnPropertyChanged(nameof(HasPlanChanges));
    }

    [RelayCommand]
    private void RevertAll()
    {
        _plan.Reset();
        RefreshDevice();
    }

    [RelayCommand]
    private void OpenProgram(DeviceRow row) => _openProgram(row.Slot);

    /// <summary>Keyboard alternative to dragging: Alt+↑ / Alt+↓ moves the selected slot.</summary>
    public void MoveSelected(int delta)
    {
        if (SelectedDevice is not { } row) return;
        var to = row.Slot + delta;
        if (to < 1 || to > _plan.Count) return;
        _plan.Move(row.Slot, to);
        RefreshDevice();
        SelectedDevice = DeviceRows[to - 1];
    }

    private IReadOnlyList<ToneChip> Chips(ProgramData data, Func<int, string?> userToneName) =>
        data.Parts.Where(p => p.KeyboardSwitch).Select(p =>
        {
            var name = p.Tone.UserToneNumber is { } n ? userToneName(n) ?? _library.ToneDisplayName(p.Tone) : _library.ToneDisplayName(p.Tone);
            return new ToneChip(name, PartColors.BrushFor(p.Number), p.Tone.UserToneNumber is null);
        }).ToList();

    // ---------------- drag and drop ----------------

    public void ClearIndicators()
    {
        foreach (var r in DeviceRows) { r.DropBefore = false; r.DropOnto = false; r.IsDragged = false; }
        foreach (var r in SideRows) { r.DropBefore = false; r.DropOnto = false; r.IsDragged = false; }
        SideDropEnd = false;
    }

    [ObservableProperty]
    public partial bool SideDropEnd { get; set; }

    /// <summary>What dropping here would do, in words for the bubble next to the pointer; null = not possible here.</summary>
    public string? Preview(DragList from, int index, DragList to, int target, DropMode mode, bool copy)
    {
        ClearIndicators();
        (from == DragList.Device ? (LibraryRow)DeviceRows[index - 1] : SideRows[index - 1]).IsDragged = true;
        var text = Describe(from, index, to, target, mode, copy);
        if (text is null) return null;
        if (to == DragList.Device)
        {
            if (mode == DropMode.Onto) DeviceRows[target - 1].DropOnto = true; else DeviceRows[target - 1].DropBefore = true;
        }
        else if (mode == DropMode.End || target > SideRows.Count) SideDropEnd = true;
        else if (mode == DropMode.Onto) SideRows[target - 1].DropOnto = true;
        else SideRows[target - 1].DropBefore = true;
        return text;
    }

    private string? Describe(DragList from, int index, DragList to, int target, DropMode mode, bool copy)
    {
        var slot = $"P{target:000}";
        if (to == DragList.Device)
        {
            if (from == DragList.Device && !copy)
            {
                if (target == index || (mode == DropMode.Before && target == index + 1)) return null;
                if (mode == DropMode.Onto)
                    return Localization.Format(Strings.DdSwap, DeviceRows[index - 1].Name, slot, DeviceRows[target - 1].Name);
                var final = target > index ? target - 1 : target; // where the moved program ends up
                return Localization.Format(Strings.DdMove, $"P{final:000}", $"P{Math.Min(index, final):000}", $"P{Math.Max(index, final):000}");
            }
            if (from == DragList.Device && mode == DropMode.Onto && target == index) return null;
            if (mode == DropMode.Onto)
                return Localization.Format(Strings.DdReplace, slot, DeviceRows[target - 1].Name);
            var gap = _plan.FindEmptyFrom(target, IsEmpty);
            if (gap is null)
                return target == _plan.Count
                    ? Localization.Format(Strings.DdReplace, slot, DeviceRows[target - 1].Name)
                    : Localization.Format(Strings.DdInsertPush, slot, $"P{target:000}", $"P{_plan.Count - 1:000}",
                        $"P{_plan.Count:000}", DeviceRows[_plan.Count - 1].Name);
            return gap == target
                ? Localization.Format(Strings.DdInsertEmpty, slot)
                : Localization.Format(Strings.DdInsert, slot, $"P{target:000}", $"P{gap - 1:000}", $"P{gap:000}");
        }
        if (IsSideBackup) return null; // a backup is read only
        if (from == DragList.Side)
        {
            if (target == index || (mode == DropMode.Before && target == index + 1)) return null;
            return mode == DropMode.Onto ? Strings.DdSideSwap : Strings.DdSideMove;
        }
        return mode == DropMode.Onto
            ? Localization.Format(Strings.DdSideReplace, SideRows[target - 1].Name)
            : Localization.Format(Strings.DdSideCopy, SideName);
    }

    public async Task Drop(DragList from, int index, DragList to, int target, DropMode mode, bool copy)
    {
        var allowed = Describe(from, index, to, target, mode, copy) is not null;
        ClearIndicators();
        if (!allowed) return;

        if (to == DragList.Device)
        {
            ArrangementEntry entry = from == DragList.Device
                ? _plan.EntryAt(index)
                : ArrangementEntry.From(SideProgram(index), SideOrigin(index));
            if (from == DragList.Device && !copy)
            {
                if (mode == DropMode.Onto) _plan.Swap(index, target);
                else _plan.Move(index, target > index ? target - 1 : target);
            }
            else if (mode == DropMode.Onto) _plan.Replace(target, entry);
            else _plan.Insert(target, entry, IsEmpty);
            RefreshDevice();
            return;
        }

        if (from == DragList.Side)
        {
            var item = _sidePrograms[index - 1];
            if (mode == DropMode.Onto)
            {
                (_sidePrograms[index - 1], _sidePrograms[target - 1]) = (_sidePrograms[target - 1], _sidePrograms[index - 1]);
            }
            else
            {
                _sidePrograms.RemoveAt(index - 1);
                var at = mode == DropMode.End ? _sidePrograms.Count : (target > index ? target - 2 : target - 1);
                _sidePrograms.Insert(Math.Clamp(at, 0, _sidePrograms.Count), item);
            }
        }
        else
        {
            // unit → PC library: always a copy, read fresh from the unit together with its user tones
            var program = await CopyFromDevice(index);
            if (program is null) return;
            if (mode == DropMode.Onto) _sidePrograms[target - 1] = program;
            else _sidePrograms.Insert(mode == DropMode.End ? _sidePrograms.Count : Math.Clamp(target - 1, 0, _sidePrograms.Count), program);
        }
        SavePc();
        RebuildSide();
    }

    /// <summary>What slot <paramref name="slot"/> will hold, as a library program (unit data read fresh, with its user tones).</summary>
    private async Task<LibraryProgram?> CopyFromDevice(int slot)
    {
        var entry = _plan.EntryAt(slot);
        if (entry.External is { } external) return external.Clone();
        if (_session() is not { } session) return null;
        var from = entry.FromSlot!.Value;
        using var op = _status.Begin(Localization.Format(Strings.LbCopying, $"P{from:000}"));
        try
        {
            var program = await Task.Run(() =>
            {
                var data = session.ReadProgram(from, (d, t) => op.Report(d, t));
                var tones = new Dictionary<int, ToneData>();
                foreach (var n in LibraryProgram.UserTonesOf(data))
                {
                    op.Step($"T{n:000}");
                    tones[n] = session.ReadTone(n);
                }
                return new LibraryProgram(data, tones);
            });
            op.Complete(Localization.Format(Strings.LbCopied, $"P{from:000}", program.Name, SideName, op.Seconds));
            return program;
        }
        catch (Exception ex)
        {
            Log.Error("Library", $"copying P{from:000} failed", ex);
            op.Fail(Localization.Format(Strings.ProgramLoadFailed, from, ex.Message));
            return null;
        }
    }

    // ---------------- save the whole unit as a PC library ----------------

    [ObservableProperty]
    public partial bool IsSavingUnit { get; set; }

    [ObservableProperty]
    public partial double SaveUnitProgress { get; set; }

    private CancellationTokenSource? _saveCts;

    [RelayCommand]
    private Task SaveUnit() => SaveUnitAsLibrary(Localization.Format(Strings.LbUnitName, DateTime.Now.ToString("g", Strings.Culture)));

    [RelayCommand]
    private void CancelSaveUnit() => _saveCts?.Cancel();

    private async Task<bool> SaveUnitAsLibrary(string name)
    {
        if (_session() is not { } session || IsSavingUnit) return false;
        IsSavingUnit = true;
        SaveUnitProgress = 0;
        var cts = _saveCts = new CancellationTokenSource();
        using var op = _status.Begin(Strings.LbSavingUnit);
        try
        {
            var count = _library.Programs.Count;
            var file = await Task.Run(() =>
            {
                var lib = new ProgramLibraryFile { Name = name };
                var programs = new List<ProgramData>();
                for (var n = 1; n <= count; n++)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    var data = session.ReadProgram(n);
                    programs.Add(data);
                    var done = n;
                    op.Report(done, count, $"P{n:000} {data.Name}");
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => SaveUnitProgress = 80.0 * done / count);
                }
                var toneSlots = programs.SelectMany(LibraryProgram.UserTonesOf).Distinct().Order().ToList();
                var tones = new Dictionary<int, ToneData>();
                for (var i = 0; i < toneSlots.Count; i++)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    tones[toneSlots[i]] = session.ReadTone(toneSlots[i]);
                    var done = i + 1;
                    op.Report(done, toneSlots.Count, $"T{toneSlots[i]:000} {tones[toneSlots[i]].Name}");
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => SaveUnitProgress = 80 + 20.0 * done / toneSlots.Count);
                }
                foreach (var data in programs)
                    lib.Programs.Add(new LibraryProgram(data, LibraryProgram.UserTonesOf(data).ToDictionary(t => t, t => tones[t])));
                return lib;
            });
            var path = PcLibraryStore.NewPath(name);
            file.Save(path);
            ReloadLibraries();
            op.Complete(Localization.Format(Strings.LbUnitSaved, name, op.Seconds));
            return true;
        }
        catch (OperationCanceledException)
        {
            op.Complete(Strings.LbUnitCancelled);
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("Library", "saving the unit as a library failed", ex);
            op.Fail(Localization.Format(Strings.LbSaveFailed, ex.Message));
            return false;
        }
        finally
        {
            IsSavingUnit = false;
            _saveCts = null;
            cts.Dispose();
        }
    }

    // ---------------- writing the plan ----------------

    public bool CanWrite => _session()?.WritesEnabled == true;

    [ObservableProperty]
    public partial bool IsConfirming { get; set; }

    [ObservableProperty]
    public partial bool IsWriting { get; set; }

    [ObservableProperty]
    public partial bool IsCheckingTones { get; set; }

    [ObservableProperty]
    public partial bool SaveUnitFirst { get; set; }

    public ObservableCollection<ConfirmRow> ConfirmRows { get; } = [];
    public ObservableCollection<string> ToneWarnings { get; } = [];

    public string ConfirmTitle => Localization.Format(Strings.LbConfirmText, _plan.Changes.Count)
        + " " + Localization.Format(Strings.LbEstimate, Math.Max(1, (int)Math.Round(_plan.Changes.Count * 7 / 60.0)));
    public string ConfirmButton => Localization.Format(Strings.LbConfirmWrite, _plan.Changes.Count);
    public bool HasToneWarnings => ToneWarnings.Count > 0;

    [RelayCommand]
    private async Task Apply()
    {
        if (!_plan.HasChanges) return;
        if (!CanWrite)
        {
            _status.Begin(Strings.LbWrite).Fail(Strings.WritesDisabled);
            return;
        }
        ConfirmRows.Clear();
        foreach (var (slot, entry) in _plan.Changes)
            ConfirmRows.Add(new ConfirmRow($"P{slot:000}", _library.Programs[slot - 1].Name, DeviceRows[slot - 1].Name, DeviceRows[slot - 1].Origin));
        ToneWarnings.Clear();
        OnPropertyChanged(nameof(ConfirmTitle));
        OnPropertyChanged(nameof(ConfirmButton));
        OnPropertyChanged(nameof(HasToneWarnings));
        IsConfirming = true;
        await CheckTones();
    }

    /// <summary>External programs bring their user tones: compare them with what those slots hold in the unit now.</summary>
    private async Task CheckTones()
    {
        if (_session() is not { } session) return;
        var wanted = _plan.Changes
            .Where(c => c.Entry.External is not null)
            .SelectMany(c => c.Entry.External!.Tones)
            .GroupBy(t => t.Key).Select(g => g.First()).ToList();
        if (wanted.Count == 0) return;
        IsCheckingTones = true;
        using var op = _status.Begin(Strings.LbCheckingTones);
        try
        {
            var warnings = await Task.Run(() =>
            {
                var list = new List<string>();
                for (var i = 0; i < wanted.Count; i++)
                {
                    var (n, tone) = wanted[i];
                    op.Report(i + 1, wanted.Count, $"T{n:000}");
                    var unit = session.ReadTone(n);
                    if (unit.SameContent(tone)) continue;
                    list.Add(unit.Name == tone.Name
                        ? Localization.Format(Strings.LbToneEdited, $"T{n:000}", tone.Name)
                        : Localization.Format(Strings.LbToneDiffers, $"T{n:000}", unit.Name, tone.Name));
                }
                return list;
            });
            foreach (var w in warnings) ToneWarnings.Add(w);
            OnPropertyChanged(nameof(HasToneWarnings));
            op.Complete();
        }
        catch (Exception ex)
        {
            op.Fail(ex.Message);
        }
        finally
        {
            IsCheckingTones = false;
        }
    }

    [RelayCommand]
    private void CancelApply() => IsConfirming = false;

    [RelayCommand]
    private async Task ConfirmApply()
    {
        IsConfirming = false;
        if (_session() is not { } session || !_plan.HasChanges) return;
        if (SaveUnitFirst && !await SaveUnitAsLibrary(Localization.Format(Strings.LbBeforeWriteName, DateTime.Now.ToString("g", Strings.Culture))))
            return;
        IsWriting = true;
        using var op = _status.Begin(Strings.StArranging);
        var progress = new Progress<BackupProgress>(p =>
            op.Report((int)Math.Round(p.Phase == "Read" ? 20.0 * p.Done / p.Total : 20 + 80.0 * p.Done / p.Total), 100, $"{p.Done}/{p.Total} {p.Item}"));
        try
        {
            var plan = _plan;
            var result = await Task.Run(() => ArrangementWriter.Apply(session, plan,
                (slot, data) => { if (!session.IsVirtual) SlotBackups.Save(slot, data); }, progress));
            _programsWritten(result.NewContent); // updates the shared library first
            _plan.Reset();
            RefreshDevice();
            op.Complete(Localization.Format(session.IsVirtual ? Strings.ArrDoneVirtual : Strings.ArrDone, result.Written.Count, SlotBackups.Folder));
        }
        catch (Exception ex)
        {
            Log.Error("Library", "writing the plan failed", ex);
            op.Fail(Localization.Format(Strings.ArrFailed, ex.Message, SlotBackups.Folder));
        }
        finally
        {
            IsWriting = false;
        }
    }
}
