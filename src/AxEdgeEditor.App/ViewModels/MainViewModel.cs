using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Midi;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

public sealed partial class ProgramListItem(int number, string name) : ObservableObject
{
    public int Number { get; } = number;
    public string NumberLabel => $"P{Number:000}";

    [ObservableProperty]
    public partial string Name { get; set; } = name;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}

public sealed partial class MainViewModel : ViewModelBase, IDisposable
{
    private Library? _library;
    private AxEdgeSession? _session;
    private LibraryViewModel? _libraryPage;
    private BackupsViewModel? _backupsPage;
    private EffectCatalog? _catalog;

    public ObservableCollection<ProgramListItem> ProgramList { get; } = [];

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    [ObservableProperty]
    public partial ProgramEditorViewModel? Editor { get; set; }

    partial void OnEditorChanged(ProgramEditorViewModel? value) => OnPropertyChanged(nameof(SaveLabel));

    public string SaveLabel => Editor is null ? Strings.Save : Localization.Format(Strings.SaveTo, Editor.NumberLabel);

    [ObservableProperty]
    public partial string Page { get; set; } = "program";

    [ObservableProperty]
    public partial string ConnectionLabel { get; set; } = Strings.NotConnected;

    /// <summary>Builds <see cref="ConnectionLabel"/> in the current language (re-run when the language changes).</summary>
    private Func<string> _connectionText = () => Strings.NotConnected;

    private void SetConnectionText(Func<string> text)
    {
        _connectionText = text;
        ConnectionLabel = text();
    }

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? Message { get; set; }

    public bool IsProgramPage => Page == "program";
    public bool IsLibraryPage => Page == "library";
    public bool IsBackupsPage => Page == "backups";

    partial void OnPageChanged(string value)
    {
        OnPropertyChanged(nameof(IsProgramPage));
        OnPropertyChanged(nameof(IsLibraryPage));
        OnPropertyChanged(nameof(IsBackupsPage));
        CurrentPage = value switch
        {
            "library" => _libraryPage ??= _library is null ? null : new LibraryViewModel(_library, n => _ = OpenProgramAsync(n),
                () => _session, OnProgramsWritten, StatusBar),
            "program" => Editor,
            "backups" => _backupsPage ??= new BackupsViewModel(() => _session,
                n => _library is { } lib && n <= lib.Programs.Count ? lib.Programs[n - 1].Name : null,
                (n, data) => OnProgramsWritten(new System.Collections.Generic.Dictionary<int, ProgramData> { [n] = data }),
                folder => _ = ReloadLibraryAsync(folder),
                () => _library?.PresetTones ?? [], StatusBar),
            _ => new PlaceholderViewModel(Strings.NavSystem),
        };
    }

    [RelayCommand]
    private void Navigate(string page) => Page = page;

    // ---------------- connection ----------------

    private readonly AppSettings _settings = AppSettings.Load();
    private string? _backupFolder;

    /// <summary>What the user can connect to: found MIDI devices (USB, Bluetooth) and the virtual unit.</summary>
    public ObservableCollection<ConnectionOption> Connections { get; } = [];

    [ObservableProperty]
    public partial ConnectionOption? CurrentConnection { get; set; }

    /// <summary>The bar at the bottom of the window: what is happening right now.</summary>
    public StatusBarViewModel StatusBar { get; } = new();

    [RelayCommand]
    private async Task RefreshDevices()
    {
        using var op = StatusBar.Begin(Strings.StSearching);
        var devices = await MidiDevices.FindAllAsync();
        op.Complete(Localization.Format(Strings.StFound, devices.Count));
        Connections.Clear();
        foreach (var d in devices) Connections.Add(ConnectionOption.ForDevice(d));
        if (_backupFolder is not null) Connections.Add(ConnectionOption.ForVirtual(_backupFolder));
        foreach (var c in Connections) c.IsCurrent = c.Key == CurrentConnection?.Key;
    }

    [RelayCommand]
    private async Task Connect(ConnectionOption option)
    {
        await ConnectAsync(option);
        if (Editor is not null) await OpenProgramAsync(Editor.Number);
    }

    private async Task ConnectAsync(ConnectionOption option)
    {
        IsBusy = true;
        using var op = StatusBar.Begin(Localization.Format(Strings.StConnecting, option.Name));
        try
        {
            _session?.Dispose();
            _session = null;
            IsConnected = false;

            if (option.Device is { } device)
            {
                // Writing verified on hardware (rename survives a power cycle). Saves back up the slot first.
                // open on the thread pool: WinRT Bluetooth objects set up on the UI thread delivered data late
                var transport = await Task.Run(() => device.OpenAsync(step => op.Step(step switch
                {
                    ConnectStep.RemovingOldPairing => Strings.StStepUnpair,
                    ConnectStep.Connecting => Strings.StStepConnect,
                    ConnectStep.Pairing => Strings.StStepPair,
                    _ => Strings.StStepMidi,
                })));
                _session = new AxEdgeSession(transport, writesEnabled: true);
                op.Step(Strings.StStepIdentify);
                var id = await Task.Run(() => _session.Identify());
                var kind = device.Kind == MidiConnectionKind.Bluetooth ? "Bluetooth" : "USB";
                SetConnectionText(() => id is null
                    ? $"{device.Name} · {kind} · {Strings.ConnNoResponse}"
                    : $"{device.Name} · {kind} · fw {FormatFirmware(id.SoftwareRevision)}");
                if (id is null)
                    Message = Localization.Format(Strings.ConnNoIdentity, device.Name);
            }
            else if (option.BackupFolder is { } folder)
            {
                _session = new AxEdgeSession(VirtualAxEdge.FromBackup(folder), writesEnabled: true);
                SetConnectionText(() => Localization.Format(Strings.ConnVirtualLabel, Path.GetFileName(folder)));
            }

            IsConnected = _session is not null;
            Log.Info("App", $"connected: {ConnectionLabel}");
            CurrentConnection = option;
            foreach (var c in Connections) c.IsCurrent = c.Key == option.Key;
            _settings.LastConnection = option.Key;
            _settings.Save();
            op.Complete(Localization.Format(Strings.StConnected, ConnectionLabel, op.Seconds));
        }
        catch (Exception ex)
        {
            op.Fail(Localization.Format(Strings.ConnFailed, option.Name, ex.Message));
            SetConnectionText(() => Strings.NotConnected);
            Message = Localization.Format(Strings.ConnFailed, option.Name, ex.Message);
            Log.Error("App", $"connect to {option.Name} failed", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Startup: load the newest backup as the offline library, then connect to the last used connection,
    /// else to an AX-Edge found over USB/Bluetooth, else to the virtual unit.
    /// </summary>
    public async Task InitializeAsync(string? backupFolder = null, bool virtualOnly = false)
    {
        IsBusy = true;
        try
        {
            _backupFolder = backupFolder ?? BackupLocator.FindDefault();
            if (virtualOnly)
            {
                // tests/screenshots: never touch real hardware
                Connections.Clear();
                if (_backupFolder is not null) Connections.Add(ConnectionOption.ForVirtual(_backupFolder));
            }
            else
            {
                await RefreshDevices();
            }

            // A connected AX-Edge always wins (the last choice only decides USB vs. Bluetooth);
            // otherwise the last used connection, otherwise the virtual unit.
            var axEdge = Connections.Where(c => c.Device?.LooksLikeAxEdge == true).ToList();
            var choice = axEdge.FirstOrDefault(c => c.Key == _settings.LastConnection)
                         ?? axEdge.FirstOrDefault()
                         ?? Connections.FirstOrDefault(c => c.Key == _settings.LastConnection)
                         ?? Connections.FirstOrDefault(c => c.IsVirtual);
            if (choice is not null) await ConnectAsync(choice);
            IsBusy = true;

            if (_backupFolder is not null)
            {
                var name = Path.GetFileName(_backupFolder);
                using var op = StatusBar.Begin(Localization.Format(Strings.StLoadingLibrary, name));
                _library = await Task.Run(() => BackupReader.LoadLibrary(_backupFolder));
                op.Complete(Localization.Format(Strings.StLibraryLoaded, name, op.Seconds));
            }
            else if (_session is not null)
            {
                using var op = StatusBar.Begin(Strings.StReadingLibrary);
                var progress = new Progress<BackupProgress>(p => op.Report(p.Done, p.Total, $"{p.Done}/{p.Total} {p.Item}"));
                _library = await Task.Run(() => _session.ReadLibrary(progress));
                op.Complete();
            }

            if (_library is not null && BackupLocator.FindPresetTones() is { } presetFile)
            {
                try { _library.PresetTones = PresetTones.Load(presetFile); }
                catch (Exception ex) { Log.Error("App", $"loading {presetFile} failed", ex); }
            }

            if (_library is null)
            {
                Message = Strings.NoUnitNoBackup;
                return;
            }

            ProgramList.Clear();
            foreach (var slot in _library.Programs) ProgramList.Add(new ProgramListItem(slot.Number, slot.Name));
            await OpenProgramAsync(1);
        }
        catch (Exception ex)
        {
            Message = Localization.Format(Strings.StartupFailed, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string FormatFirmware(byte[] rev) => rev.Length == 4 ? $"{rev[1]}.{rev[3]:00}" : Convert.ToHexString(rev);

    [RelayCommand]
    private Task OpenProgram(int number) => OpenProgramAsync(number);

    [RelayCommand]
    private Task PreviousProgram() => Editor is null ? Task.CompletedTask : OpenProgramAsync(Editor.Number == 1 ? 320 : Editor.Number - 1);

    [RelayCommand]
    private Task NextProgram() => Editor is null ? Task.CompletedTask : OpenProgramAsync(Editor.Number == 320 ? 1 : Editor.Number + 1);

    public async Task OpenProgramAsync(int number)
    {
        if (_library is null) return;
        IsBusy = true;
        var label = $"P{number:000}";
        using var op = StatusBar.Begin(Localization.Format(Strings.StLoadingProgram, label));
        try
        {
            // Fresh from the unit when connected; otherwise from the library snapshot.
            var session = _session;
            var data = session is not null
                ? await Task.Run(() => session.ReadProgram(number, (done, total) => op.Report(done, total)))
                : _library.Programs[number - 1].Data.Clone();

            _catalog ??= BackupLocator.FindEffectCatalog() is { } path ? EffectCatalog.Load(path) : EffectCatalog.Empty;
            var editor = new ProgramEditorViewModel(number, data, _library, _session, _catalog, StatusBar)
            {
                Tab = Editor?.Tab ?? "parts", // stay on the same tab when switching programs
            };
            editor.Saved += OnProgramSaved;
            var wasLive = Editor?.LiveEdit == true;
            Editor?.Close();
            Editor = editor;
            if (wasLive) editor.LiveEdit = true; // live edit follows to the next program, like the mobile editor
            foreach (var item in ProgramList) item.IsCurrent = item.Number == number;
            Page = "program";
            CurrentPage = editor;
            op.Complete(Localization.Format(Strings.StProgramLoaded, label, data.Name, op.Seconds));
        }
        catch (Exception ex)
        {
            op.Fail(Localization.Format(Strings.ProgramLoadFailed, number, ex.Message));
            Message = Localization.Format(Strings.ProgramLoadFailed, number, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Slots were overwritten on the unit (restore, rearrangement): update library, sidebar and the open program.</summary>
    private void OnProgramsWritten(System.Collections.Generic.IReadOnlyDictionary<int, ProgramData> written)
    {
        if (_library is null) return;
        foreach (var (number, data) in written)
        {
            _library.Programs[number - 1].Data = data.Clone();
            ProgramList[number - 1].Name = data.Name;
        }
        if (Page != "library") _libraryPage = null; // the library page refreshes itself after a rearrangement
        if (Editor is { } editor && written.ContainsKey(editor.Number))
        {
            if (editor.IsDirty) Message = Localization.Format(Strings.OpenProgramOverwritten, editor.NumberLabel);
            else _ = ReopenEditorAsync(editor.Number);
        }
    }

    private async Task ReopenEditorAsync(int number)
    {
        var page = Page;
        await OpenProgramAsync(number);
        if (page != "program") Page = page;
    }

    /// <summary>After a new full backup: it becomes the library (names, tones used, the virtual unit's image).</summary>
    private async Task ReloadLibraryAsync(string folder)
    {
        try
        {
            var library = await Task.Run(() => BackupReader.LoadLibrary(folder));
            library.PresetTones = _library?.PresetTones ?? [];
            _library = library;
            _backupFolder = folder;
            for (var i = 0; i < ProgramList.Count && i < library.Programs.Count; i++) ProgramList[i].Name = library.Programs[i].Name;
            _libraryPage = null;
        }
        catch (Exception ex)
        {
            Log.Error("App", $"loading {folder} failed", ex);
        }
    }

    private void OnProgramSaved(int number, ProgramData data)
    {
        if (_library is null) return;
        _library.Programs[number - 1].Data = data;
        ProgramList[number - 1].Name = data.Name;
        _libraryPage = null; // rebuilt on next visit
    }

    // ---------------- language ----------------

    public Localization.Language Language
    {
        get => Localization.Languages.First(l => l.Code == Localization.Current);
        set
        {
            if (value is null || value.Code == Localization.Current) return;
            Localization.Apply(value.Code);
            _settings.Language = value.Code;
            _settings.Save();
            Relocalize();
            LanguageChanged?.Invoke();
        }
    }

    /// <summary>Raised after the language changed; the app then rebuilds the window (texts in XAML are read once).</summary>
    public event Action? LanguageChanged;

    /// <summary>Re-creates every text built in code; edits, live edit and the connection stay as they are.</summary>
    private void Relocalize()
    {
        ConnectionLabel = _connectionText();
        Message = null;
        _libraryPage = null;
        Editor?.Relocalize();
        OnPageChanged(Page);
        OnPropertyChanged(string.Empty);
    }

    public void Dispose() => _session?.Dispose();
}

/// <summary>One entry of the connection menu.</summary>
public sealed partial class ConnectionOption : ObservableObject
{
    public required string Key { get; init; }
    public MidiDeviceInfo? Device { get; init; }

    // texts are computed on read, so they follow the UI language
    public string Name => Device?.Name ?? Strings.VirtualName;
    public string Kind => Device is null ? "Offline" : Device.Kind == MidiConnectionKind.Bluetooth ? "Bluetooth" : "USB";
    public string Detail => Device is { } d
        ? d.Kind == MidiConnectionKind.Bluetooth ? Strings.ConnBluetoothDetail : d.LooksLikeAxEdge ? "AX-Edge" : Strings.ConnOtherDevice
        : Localization.Format(Strings.VirtualDetail, Path.GetFileName(BackupFolder));
    public string? BackupFolder { get; init; }
    public bool IsVirtual => BackupFolder is not null;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    public static ConnectionOption ForDevice(MidiDeviceInfo d) => new()
    {
        Key = d.Key,
        Device = d,
    };

    public static ConnectionOption ForVirtual(string folder) => new()
    {
        Key = "Virtual",
        BackupFolder = folder,
    };
}

public sealed class PlaceholderViewModel(string title) : ViewModelBase
{
    public string Title { get; } = title;
}
