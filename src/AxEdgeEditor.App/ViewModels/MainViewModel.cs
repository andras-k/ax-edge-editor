using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
    private EffectCatalog? _catalog;

    public ObservableCollection<ProgramListItem> ProgramList { get; } = [];

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    [ObservableProperty]
    public partial ProgramEditorViewModel? Editor { get; set; }

    [ObservableProperty]
    public partial string Page { get; set; } = "program";

    [ObservableProperty]
    public partial string ConnectionLabel { get; set; } = "Nepřipojeno";

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? Message { get; set; }

    public bool IsProgramPage => Page == "program";
    public bool IsLibraryPage => Page == "library";

    partial void OnPageChanged(string value)
    {
        OnPropertyChanged(nameof(IsProgramPage));
        OnPropertyChanged(nameof(IsLibraryPage));
        CurrentPage = value switch
        {
            "library" => _libraryPage ??= _library is null ? null : new LibraryViewModel(_library, n => _ = OpenProgramAsync(n)),
            "program" => Editor,
            _ => new PlaceholderViewModel(value == "backups" ? "Zálohy" : "Systém"),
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

    [RelayCommand]
    private async Task RefreshDevices()
    {
        var devices = await MidiDevices.FindAllAsync();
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
        try
        {
            _session?.Dispose();
            _session = null;
            IsConnected = false;

            if (option.Device is { } device)
            {
                // Writing verified on hardware (rename survives a power cycle). Saves back up the slot first.
                // open on the thread pool: WinRT Bluetooth objects set up on the UI thread delivered data late
                var transport = await Task.Run(() => device.OpenAsync());
                _session = new AxEdgeSession(transport, writesEnabled: true);
                var id = await Task.Run(() => _session.Identify());
                var kind = device.Kind == MidiConnectionKind.Bluetooth ? "Bluetooth" : "USB";
                ConnectionLabel = id is null
                    ? $"{device.Name} · {kind} · neodpovídá"
                    : $"{device.Name} · {kind} · fw {FormatFirmware(id.SoftwareRevision)}";
                if (id is null)
                    Message = $"{device.Name} neodpověděl na Identity Request. Je to AX-Edge a je zapnutý příjem SysEx (SYSTEM: MIDI RX → Receive Exclusive)?";
            }
            else if (option.BackupFolder is { } folder)
            {
                _session = new AxEdgeSession(VirtualAxEdge.FromBackup(folder), writesEnabled: true);
                ConnectionLabel = $"Virtuální AX-Edge · záloha {Path.GetFileName(folder)}";
            }

            IsConnected = _session is not null;
            Log.Info("App", $"connected: {ConnectionLabel}");
            CurrentConnection = option;
            foreach (var c in Connections) c.IsCurrent = c.Key == option.Key;
            _settings.LastConnection = option.Key;
            _settings.Save();
        }
        catch (Exception ex)
        {
            ConnectionLabel = "Nepřipojeno";
            Message = $"Připojení k „{option.Name}“ selhalo: {ex.Message}";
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
                _library = await Task.Run(() => BackupReader.LoadLibrary(_backupFolder));
            else if (_session is not null)
                _library = await Task.Run(() => _session.ReadLibrary());

            if (_library is null)
            {
                Message = "Nenašel jsem AX-Edge ani zálohu. Připoj nástroj, nebo nastav AXEDGE_BACKUP na složku se zálohou.";
                return;
            }

            ProgramList.Clear();
            foreach (var slot in _library.Programs) ProgramList.Add(new ProgramListItem(slot.Number, slot.Name));
            await OpenProgramAsync(1);
        }
        catch (Exception ex)
        {
            Message = $"Spuštění selhalo: {ex.Message}";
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
        try
        {
            // Fresh from the unit when connected; otherwise from the library snapshot.
            var data = _session is not null
                ? await Task.Run(() => _session.ReadProgram(number))
                : _library.Programs[number - 1].Data.Clone();

            _catalog ??= BackupLocator.FindEffectCatalog() is { } path ? EffectCatalog.Load(path) : EffectCatalog.Empty;
            var editor = new ProgramEditorViewModel(number, data, _library, _session, _catalog)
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
        }
        catch (Exception ex)
        {
            Message = $"Program {number} se nepodařilo načíst: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnProgramSaved(int number, ProgramData data)
    {
        if (_library is null) return;
        _library.Programs[number - 1].Data = data;
        ProgramList[number - 1].Name = data.Name;
        _libraryPage = null; // rebuilt on next visit
    }

    public void Dispose() => _session?.Dispose();
}

/// <summary>One entry of the connection menu.</summary>
public sealed partial class ConnectionOption : ObservableObject
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public string Detail { get; init; } = "";
    public MidiDeviceInfo? Device { get; init; }
    public string? BackupFolder { get; init; }
    public bool IsVirtual => BackupFolder is not null;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    public static ConnectionOption ForDevice(MidiDeviceInfo d) => new()
    {
        Key = d.Key,
        Name = d.Name,
        Kind = d.Kind == MidiConnectionKind.Bluetooth ? "Bluetooth" : "USB",
        Detail = d.Kind == MidiConnectionKind.Bluetooth
            ? "Bluetooth LE MIDI · při připojení se spáruje (cca 5 s)"
            : d.LooksLikeAxEdge ? "AX-Edge" : "jiné MIDI zařízení",
        Device = d,
    };

    public static ConnectionOption ForVirtual(string folder) => new()
    {
        Key = "Virtual",
        Name = "Virtuální AX-Edge",
        Kind = "Offline",
        Detail = $"záloha {Path.GetFileName(folder)} · změny jen v paměti",
        BackupFolder = folder,
    };
}

public sealed class PlaceholderViewModel(string title) : ViewModelBase
{
    public string Title { get; } = title;
}
