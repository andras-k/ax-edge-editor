using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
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

    /// <summary>Startup: load the newest backup as the offline library, then connect to a real or virtual unit.</summary>
    public async Task InitializeAsync(string? backupFolder = null)
    {
        IsBusy = true;
        try
        {
            backupFolder ??= BackupLocator.FindDefault();
            var port = DryWetMidiTransport.FindAxEdge();

            if (port is { } p)
            {
                // Real unit: read-only until writing has been tested on hardware.
                _session = new AxEdgeSession(new DryWetMidiTransport(p.Input, p.Output), writesEnabled: false);
                var id = await Task.Run(() => _session.Identify());
                ConnectionLabel = id is null ? $"{p.Input} · neodpovídá" : $"AX-Edge · USB · fw {FormatFirmware(id.SoftwareRevision)} · jen čtení";
            }
            else if (backupFolder is not null)
            {
                _session = new AxEdgeSession(VirtualAxEdge.FromBackup(backupFolder), writesEnabled: true);
                ConnectionLabel = $"Virtuální AX-Edge · záloha {Path.GetFileName(backupFolder)}";
            }
            IsConnected = _session is not null;

            if (backupFolder is not null)
                _library = await Task.Run(() => BackupReader.LoadLibrary(backupFolder));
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
            Editor = editor;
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

public sealed class PlaceholderViewModel(string title) : ViewModelBase
{
    public string Title { get; } = title;
}
