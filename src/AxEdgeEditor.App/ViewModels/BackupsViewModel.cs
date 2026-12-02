using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>A backup in the list: a full backup folder, or all safety copies of single slots.</summary>
public sealed record BackupSource(string Key, BackupStore.FullBackup? Full, int SafetyCount)
{
    public bool IsSafety => Full is null;
    public string Title => Full?.Name ?? Strings.BkSafetyTitle;
    public string Subtitle => Full is { } f
        ? Localization.Format(Strings.BkFullSubtitle, f.CreatedAt.ToString("g", Strings.Culture), f.Programs, f.Tones)
          + (f.Errors > 0 ? Localization.Format(Strings.BkErrors, f.Errors) : "")
        : Localization.Format(Strings.BkSafetySubtitle, SafetyCount);
}

/// <summary>One program or user tone inside a backup, restorable into any slot of its kind.</summary>
public sealed record BackupEntry(int Number, string Name, string Detail, Func<ProgramData>? Load, Func<ToneData>? LoadTone = null)
{
    public bool IsTone => LoadTone is not null;
    public string NumberLabel => SlotLabel(IsTone, Number);
    public static string SlotLabel(bool tone, int number) => tone ? $"T{number:000}" : $"P{number:000}";
}

/// <summary>Screen "Backups": full backups of the unit, safety copies of slots, restoring a program or a user tone.</summary>
public sealed partial class BackupsViewModel : ViewModelBase
{
    private readonly Func<AxEdgeSession?> _session;
    private readonly Func<int, string?> _currentName;
    private readonly Action<int, ProgramData> _programWritten;
    private readonly Action<string> _backupCreated;
    private readonly Func<IReadOnlyList<ToneInfo>> _presetTones;
    private readonly Func<int, string?> _currentToneName;
    private readonly Action<int, ToneData> _toneWritten;
    private readonly StatusBarViewModel _statusBar;
    private CancellationTokenSource? _backupCts;

    public BackupsViewModel(Func<AxEdgeSession?> session, Func<int, string?> currentName,
        Action<int, ProgramData> programWritten, Action<string> backupCreated, Func<IReadOnlyList<ToneInfo>>? presetTones = null,
        StatusBarViewModel? statusBar = null, Func<int, string?>? currentToneName = null, Action<int, ToneData>? toneWritten = null)
    {
        _currentToneName = currentToneName ?? (_ => null);
        _toneWritten = toneWritten ?? ((_, _) => { });
        _statusBar = statusBar ?? new StatusBarViewModel();
        _presetTones = presetTones ?? (() => []);
        _session = session;
        _currentName = currentName;
        _programWritten = programWritten;
        _backupCreated = backupCreated;
        Reload();
    }

    public ObservableCollection<BackupSource> Sources { get; } = [];

    public string Root => BackupStore.Root;

    [ObservableProperty]
    public partial BackupSource? SelectedSource { get; set; }

    partial void OnSelectedSourceChanged(BackupSource? value)
    {
        _entries = value is null ? [] : LoadEntries(value);
        SelectedEntry = null;
        // safety copies may hold only tones (or only programs): show the kind that is there
        if (_entries.Count > 0 && _entries.All(e => e.IsTone != ShowingTones)) ShowingTones = !ShowingTones;
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(ProgramsTab));
        OnPropertyChanged(nameof(TonesTab));
    }

    private List<BackupEntry> _entries = [];

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    partial void OnSearchChanged(string value) => OnPropertyChanged(nameof(Entries));

    /// <summary>The list shows the backup's user tones instead of its programs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowingPrograms), nameof(Entries), nameof(TargetMax), nameof(RestoreLabel))]
    public partial bool ShowingTones { get; set; }

    public bool ShowingPrograms => !ShowingTones;

    partial void OnShowingTonesChanged(bool value)
    {
        SelectedEntry = null;
        if (TargetSlot > TargetMax) TargetSlot = TargetMax;
    }

    [RelayCommand]
    private void ShowPrograms() => ShowingTones = false;

    [RelayCommand]
    private void ShowTones() => ShowingTones = true;

    public string ProgramsTab => Localization.Format(Strings.BkTabPrograms, _entries.Count(e => !e.IsTone));
    public string TonesTab => Localization.Format(Strings.BkTabTones, _entries.Count(e => e.IsTone));

    public IReadOnlyList<BackupEntry> Entries => _entries
        .Where(e => e.IsTone == ShowingTones)
        .Where(e => string.IsNullOrWhiteSpace(Search)
                    || e.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)
                    || e.NumberLabel.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase))
        .ToList();

    [ObservableProperty]
    public partial BackupEntry? SelectedEntry { get; set; }

    partial void OnSelectedEntryChanged(BackupEntry? value)
    {
        IsConfirming = false;
        if (value is not null) TargetSlot = value.Number;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(RestoreLabel));
    }

    public bool HasSelection => SelectedEntry is not null;

    [ObservableProperty]
    public partial decimal TargetSlot { get; set; } = 1;

    partial void OnTargetSlotChanged(decimal value)
    {
        IsConfirming = false;
        OnPropertyChanged(nameof(RestoreLabel));
    }

    public string RestoreLabel => Localization.Format(Strings.BkRestoreTo, BackupEntry.SlotLabel(ShowingTones, (int)TargetSlot));

    /// <summary>The last slot of the kind shown: 320 programs, 256 user tones.</summary>
    public decimal TargetMax => ShowingTones ? AxEdgeMap.UserToneCount : AxEdgeMap.UserProgramCount;

    [ObservableProperty]
    public partial bool IsConfirming { get; set; }

    [ObservableProperty]
    public partial string? ConfirmText { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    public bool CanWrite => _session()?.WritesEnabled == true;

    // ---- list ----

    [RelayCommand]
    private void Reload()
    {
        var key = SelectedSource?.Key;
        Sources.Clear();
        foreach (var b in BackupStore.List()) Sources.Add(new BackupSource(b.Folder, b, 0));
        var safety = SlotBackups.List();
        if (safety.Count > 0) Sources.Add(new BackupSource("safety", null, safety.Count));
        SelectedSource = Sources.FirstOrDefault(s => s.Key == key) ?? Sources.FirstOrDefault();
        OnPropertyChanged(nameof(HasNoBackups));
    }

    public bool HasNoBackups => Sources.Count == 0;

    private List<BackupEntry> LoadEntries(BackupSource source)
    {
        try
        {
            if (source.Full is { } full)
            {
                // tone names as the backup knows them (user tones) + preset names
                var library = BackupReader.LoadLibrary(full.Folder);
                library.PresetTones = _presetTones();
                library.ExpansionTones = ExpansionToneLibrary.Cached;
                var manifest = BackupReader.ReadManifest(full.Folder);
                return library.Programs
                    .Select(p => new BackupEntry(p.Number, p.Name,
                        string.Join(" · ", p.Data.Parts.Where(part => part.KeyboardSwitch).Select(part => library.ToneDisplayName(part.Tone))),
                        () => p.Data.Clone()))
                    .Concat(library.Tones.Select(t => new BackupEntry(t.Number, t.Name, ToneCategories.Name(t.Category), null,
                        () => BackupReader.LoadTone(full.Folder, manifest, t.Number)
                              ?? throw new FileNotFoundException(Localization.Format(Strings.BkToneMissing, $"T{t.Number:000}")))))
                    .ToList();
            }
            return SlotBackups.List()
                .Select(e => e.IsTone
                    ? new BackupEntry(e.Number, e.Name, e.TakenAt.ToString("g", Strings.Culture), null, () => SlotBackups.LoadTone(e))
                    : new BackupEntry(e.Number, e.Name, e.TakenAt.ToString("g", Strings.Culture), () => SlotBackups.Load(e)))
                .ToList();
        }
        catch (Exception ex)
        {
            Log.Error("Backups", $"reading {source.Key} failed", ex);
            return [];
        }
    }

    [RelayCommand]
    private void OpenFolder()
    {
        var folder = SelectedSource?.Full?.Folder ?? (SelectedSource?.IsSafety == true ? SlotBackups.Folder : Root);
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Status = ex.Message;
        }
    }

    // ---- restore ----

    [RelayCommand]
    private void Restore()
    {
        if (SelectedEntry is not { } entry) return;
        if (!CanWrite) { Status = Strings.WritesDisabled; return; }
        var slot = (int)TargetSlot;
        ConfirmText = Localization.Format(entry.IsTone ? Strings.BkConfirmRestoreTone : Strings.BkConfirmRestore, entry.NumberLabel,
            entry.Name, BackupEntry.SlotLabel(entry.IsTone, slot), (entry.IsTone ? _currentToneName(slot) : _currentName(slot)) ?? "?");
        IsConfirming = true;
    }

    [RelayCommand]
    private void CancelRestore() => IsConfirming = false;

    [RelayCommand]
    private async Task ConfirmRestore()
    {
        IsConfirming = false;
        if (SelectedEntry is not { } entry || _session() is not { } session) return;
        var slot = (int)TargetSlot;
        var target = BackupEntry.SlotLabel(entry.IsTone, slot);
        IsWorking = true;
        using var op = _statusBar.Begin(Localization.Format(Strings.StRestoring, entry.NumberLabel, target));
        try
        {
            Status = Localization.Format(Strings.Saving, target);
            string? backup;
            if (entry.LoadTone is { } loadTone)
            {
                var tone = await Task.Run(loadTone);
                backup = await Task.Run(() => ToneSaver.Save(session, slot, tone, (done, total) => op.Report(done, total)));
                _toneWritten(slot, tone);
            }
            else
            {
                var data = entry.Load!();
                backup = await Task.Run(() => ProgramSaver.Save(session, slot, data, (done, total) => op.Report(done, total)));
                _programWritten(slot, data);
            }
            Status = backup is null
                ? Localization.Format(Strings.BkRestored, entry.Name, target)
                : Localization.Format(Strings.BkRestoredWithBackup, entry.Name, target, backup);
            if (backup is not null) Reload();
            op.Complete(Localization.Format(Strings.BkRestored, entry.Name, target));
        }
        catch (Exception ex)
        {
            Log.Error("Backups", $"restoring {entry.NumberLabel} to {target} failed", ex);
            Status = Localization.Format(Strings.SaveFailed, ex.Message);
            op.Fail(Status);
        }
        finally
        {
            IsWorking = false;
        }
    }

    // ---- full backup ----

    [ObservableProperty]
    public partial bool IsWorking { get; set; }

    [ObservableProperty]
    public partial bool IsBackingUp { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string? ProgressText { get; set; }

    public bool IsConnected => _session() is not null;

    [RelayCommand]
    private async Task CreateBackup()
    {
        if (_session() is not { } session || IsBackingUp) return;
        var folder = BackupStore.NewFolder();
        var cts = _backupCts = new CancellationTokenSource();
        IsBackingUp = true;
        Progress = 0;
        Status = null;
        const int total = AxEdgeMap.UserProgramCount + AxEdgeMap.UserToneCount + 1;
        using var op = _statusBar.Begin(Strings.StBackup);
        var progress = new Progress<BackupProgress>(p =>
        {
            var done = p.Phase switch { "System" => p.Done, "Programs" => 1 + p.Done, _ => 1 + AxEdgeMap.UserProgramCount + p.Done };
            Progress = 100.0 * done / total;
            ProgressText = Localization.Format(Strings.BkProgress, done, total, p.Item);
            op.Report(done, total, ProgressText);
        });
        try
        {
            var sw = Stopwatch.StartNew();
            var manifest = await Task.Run(() => session.Backup(folder, progress, cts.Token));
            Log.Info("Backups", $"backup {folder} done in {sw.Elapsed.TotalSeconds:0} s, {manifest.Errors.Count} errors");
            Status = manifest.Errors.Count == 0
                ? Localization.Format(Strings.BkDone, Path.GetFileName(folder))
                : Localization.Format(Strings.BkDoneWithErrors, Path.GetFileName(folder), manifest.Errors.Count);
            op.Complete(Status);
            Reload();
            SelectedSource = Sources.FirstOrDefault(s => s.Key == folder) ?? SelectedSource;
            _backupCreated(folder);
        }
        catch (OperationCanceledException)
        {
            Status = Strings.BkCancelled;
            op.Complete(Status);
            TryDelete(folder);
        }
        catch (Exception ex)
        {
            Log.Error("Backups", "backup failed", ex);
            Status = Localization.Format(Strings.BkFailed, ex.Message);
            op.Fail(Status);
            TryDelete(folder);
        }
        finally
        {
            IsBackingUp = false;
            ProgressText = null;
            _backupCts = null;
            cts.Dispose();
        }
    }

    [RelayCommand]
    private void CancelBackup() => _backupCts?.Cancel();

    /// <summary>An unfinished backup has no manifest.json; remove it so it is never mistaken for a backup.</summary>
    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !BackupReader.IsBackupFolder(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex)
        {
            Log.Warn("Backups", $"could not remove the unfinished backup {folder}: {ex.Message}");
        }
    }
}
