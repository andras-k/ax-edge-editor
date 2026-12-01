using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Diagnostics;
using System.Threading.Tasks;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>Editor of one user program. Works on a copy; the original stays for revert and change count.</summary>
public sealed partial class ProgramEditorViewModel : ViewModelBase
{
    private readonly Library _library;
    private readonly AxEdgeSession? _session;
    private ProgramData _original;
    private readonly EffectCatalog _catalog;

    private readonly StatusBarViewModel _statusBar;

    public ProgramEditorViewModel(int number, ProgramData program, Library library, AxEdgeSession? session,
        EffectCatalog? catalog = null, StatusBarViewModel? statusBar = null)
    {
        _statusBar = statusBar ?? new StatusBarViewModel();
        Number = number;
        Program = program;
        _original = program.Clone();
        _library = library;
        _session = session;
        _catalog = catalog ?? EffectCatalog.Empty;

        var toneOptions = BuildToneOptions(library, program);
        var toneGroups = BuildToneGroups(library, toneOptions);
        Parts = new ObservableCollection<PartViewModel>(program.Parts.Select(p => new PartViewModel(p, library, toneOptions, toneGroups)));
        Controllers = new ControllersViewModel(program, Parts);
        Effects = new EffectsViewModel(program, Parts, _catalog);
        Eq = new EqViewModel(program, Parts);
        Arpeggio = new ArpeggioViewModel(program, Parts);
        Carrier = new PartViewModel(program.Carrier, library, toneOptions, toneGroups);
        Vocoder = new VocoderViewModel(program, Carrier);
        SelectedPart = Parts[0];

        Program.Changed += OnProgramChanged;
        History = new ProgramHistory(Program);
        History.StateChanged += () =>
        {
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
        };
        if (session is not null) session.ChannelMessage += OnChannelMessage;
        CopyFrom = new CopyFromViewModel(number, program, library, () => _session, _statusBar, RefreshAll);
    }

    public int Number { get; }
    public ProgramData Program { get; }
    public ObservableCollection<PartViewModel> Parts { get; }
    public ControllersViewModel Controllers { get; private set; }
    public EffectsViewModel Effects { get; private set; }
    public EqViewModel Eq { get; private set; }
    public ArpeggioViewModel Arpeggio { get; private set; }
    /// <summary>Part 5, the vocoder carrier – edited on the Vocoder tab and in the inspector while that tab is open.</summary>
    public PartViewModel Carrier { get; }
    public VocoderViewModel Vocoder { get; private set; }

    /// <summary>What the inspector on the right edits: the carrier on the Vocoder tab, otherwise the selected part.</summary>
    public PartViewModel? InspectorPart => IsVocoderTab ? Carrier : SelectedPart;

    /// <summary>After a language change: rebuilds the tab view-models whose texts are built in code. The program data is untouched.</summary>
    public void Relocalize()
    {
        var selectedEffect = Effects.Selected;
        Controllers = new ControllersViewModel(Program, Parts);
        var effects = new EffectsViewModel(Program, Parts, _catalog);
        var index = Effects.All.IndexOf(selectedEffect);
        if (index >= 0) effects.Selected = effects.All[index];
        Effects = effects;
        Eq = new EqViewModel(Program, Parts);
        Arpeggio = new ArpeggioViewModel(Program, Parts);
        Vocoder = new VocoderViewModel(Program, Carrier);
        _fields = null; // names in the new language
        Status = null;
        OnPropertyChanged(string.Empty);
    }

    public string NumberLabel => $"P{Number:000}";

    [ObservableProperty]
    public partial PartViewModel? SelectedPart { get; set; }

    partial void OnSelectedPartChanged(PartViewModel? oldValue, PartViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        OnPropertyChanged(nameof(InspectorPart));
    }

    [ObservableProperty]
    public partial string Tab { get; set; } = "parts";

    [RelayCommand]
    private void ShowTab(string tab) => Tab = tab;

    public bool IsPartsTab => Tab == "parts";
    public bool IsControllersTab => Tab == "controllers";
    public bool IsEffectsTab => Tab == "effects";
    public bool IsEqTab => Tab == "eq";
    public bool IsArpTab => Tab == "arp";
    public bool IsVocoderTab => Tab == "vocoder";
    public bool IsOtherTab => Tab is not ("parts" or "controllers" or "effects" or "eq" or "arp" or "vocoder");

    partial void OnTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsPartsTab));
        OnPropertyChanged(nameof(IsControllersTab));
        OnPropertyChanged(nameof(IsEffectsTab));
        OnPropertyChanged(nameof(IsEqTab));
        OnPropertyChanged(nameof(IsArpTab));
        OnPropertyChanged(nameof(IsVocoderTab));
        OnPropertyChanged(nameof(InspectorPart));
        OnPropertyChanged(nameof(IsOtherTab));
    }

    [RelayCommand]
    private void SelectPart(PartViewModel part) => SelectedPart = part;

    public string Name
    {
        get => Program.Name;
        set { Program.Name = value; OnPropertyChanged(); }
    }

    public int Tempo
    {
        get => Program.Common.Tempo;
        set { Program.Common.Tempo = value; OnPropertyChanged(); }
    }

    public int Level
    {
        get => Program.Common.Level;
        set { Program.Common.Level = value; OnPropertyChanged(); }
    }

    // ---- change tracking ----

    /// <summary>The edits – the program itself, or the copy put aside while A/B shows the saved version.</summary>
    private ProgramData Edited => _edits ?? Program;

    /// <summary>True when any byte differs from the saved version (counted on the edits even while A/B shows the saved one).</summary>
    public bool IsDirty => Edited.Blocks.Any(b => !b.Data.AsSpan().SequenceEqual(_original.Block(b.Def.Name).Data));

    /// <summary>Changed parameters – the lines of the change list (at least 1 while anything differs).</summary>
    public int ChangeCount => IsDirty ? Math.Max(1, Changes.Count) : 0;

    private IReadOnlyList<ParameterField>? _fields;
    private IReadOnlyList<ParameterField> Fields => _fields ??= ProgramFields.Build(_library, _catalog);

    /// <summary>What differs from the saved version, parameter by parameter, read the way the editor shows it.</summary>
    public IReadOnlyList<ParameterChange> Changes =>
        ProgramChanges.Compare(_original, Edited, Fields, n => Localization.Format(Strings.ChgOther, n));

    /// <summary>The change list grouped like the tabs (parts, effects, EQ …) for the popup behind the "Unsaved" badge.</summary>
    public IReadOnlyList<ChangeGroup> ChangeGroups =>
        Changes.GroupBy(c => c.Section).Select(g => new ChangeGroup(g.Key, g.ToList())).ToList();
    public string DirtyLabel => ChangeCount == 1 ? Strings.DirtyOne
        : Localization.Format(ChangeCount is >= 2 and <= 4 ? Strings.DirtyFew : Strings.DirtyMany, ChangeCount);

    /// <summary>Sends every edit to the unit's Temporary Program, so you hear it immediately.</summary>
    [ObservableProperty]
    public partial bool LiveEdit { get; set; }

    public bool CanWrite => _session?.WritesEnabled == true && !IsVerifying;

    /// <summary>
    /// Shown from the library cache while the program is read from the unit to make sure it is still the same –
    /// visible at once, editable only after that check (see MainViewModel.OpenProgramAsync).
    /// </summary>
    [ObservableProperty]
    public partial bool IsVerifying { get; set; }

    /// <summary>Not while the program is being verified, nor while the saved version is playing (A/B).</summary>
    public bool IsEditable => !IsVerifying && !IsPlayingSaved;

    partial void OnIsVerifyingChanged(bool value) => OnEditableChanged();

    private void OnEditableChanged()
    {
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(CanWrite));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    // ---- A/B: hear the saved version against the edits ----

    /// <summary>
    /// A/B comparison while live edit is on: the editor shows and the unit plays the saved version of the program
    /// instead of the edits, which are put aside until it is switched off. Only the bytes that differ are sent, so
    /// switching is instant. Editing is paused meanwhile; the undo history is untouched (the bytes come back exactly).
    /// </summary>
    [ObservableProperty]
    public partial bool IsPlayingSaved { get; set; }

    /// <summary>A/B needs live edit and something to compare (unsaved edits).</summary>
    public bool CanCompare => _live is not null && IsDirty && !IsVerifying;

    partial void OnIsPlayingSavedChanged(bool value)
    {
        if (value && !CanCompare)
        {
            IsPlayingSaved = false;
            return;
        }
        if (value)
        {
            _edits = Program.Clone();
            ShowVersion(_original);
        }
        else if (_edits is { } edits)
        {
            _edits = null;
            ShowVersion(edits);
        }
        Log.Info("LiveEdit", $"{NumberLabel}: playing the {(value ? "saved" : "edited")} version");
        OnEditableChanged();
    }

    /// <summary>The edits while A/B shows the saved version; null otherwise.</summary>
    private ProgramData? _edits;

    /// <summary>
    /// Puts another version's bytes into the edited program without making them an edit (no undo step): the tabs
    /// show them and live edit sends just the bytes that differ.
    /// </summary>
    private void ShowVersion(ProgramData version)
    {
        foreach (var change in LiveEditSender.Differences(Program, version).ToList())
        {
            Array.Copy(version.Block(change.Block).Data, change.Offset, Program.Block(change.Block).Data, change.Offset, change.Length);
            OnProgramChanged(change); // change count, live edit
        }
        RefreshAll();
    }

    [RelayCommand]
    private void ToggleCompare()
    {
        if (IsPlayingSaved || CanCompare) IsPlayingSaved = !IsPlayingSaved;
    }

    /// <summary>Back to the edits (before saving, reverting or when live edit goes off).</summary>
    private void StopComparing()
    {
        if (IsPlayingSaved) IsPlayingSaved = false;
    }

    [ObservableProperty]
    public partial string? Status { get; set; }

    private LiveEditSender? _live;

    private void OnProgramChanged(ByteChange change)
    {
        OnPropertyChanged(nameof(ChangeCount));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DirtyLabel));
        OnPropertyChanged(nameof(ChangeGroups));
        OnPropertyChanged(nameof(CanCompare));
        // the tempo and the parts' arpeggio switches are edited in more than one place
        if (change.Block == "Program Common") OnPropertyChanged(nameof(Tempo));
        if (change.Block is "Program Common" or "Program Arpeggio" || change.Block.StartsWith("Program Zone", StringComparison.Ordinal))
            Arpeggio?.Refresh();
        // the carrier is edited both on the Vocoder tab and in the inspector
        if (change.Block is "Program Vocoder" or "Program Tone 5" or "Program Zone 5" or "Program EQ 5")
            Vocoder?.Refresh();
        _live?.Enqueue(change);
    }

    partial void OnLiveEditChanged(bool value)
    {
        _live?.Dispose();
        _live = null;
        StopComparing(); // after the sender is gone: the edits are shown again, the unit keeps playing what it plays
        OnPropertyChanged(nameof(CanCompare));
        if (!value || !CanWrite) return;

        var session = _session!;
        var number = Number;
        var sender = new LiveEditSender(session, Program);
        sender.Failed += ex => Status = Localization.Format(Strings.LiveSendFailed, ex.Message);
        _live = sender;
        OnPropertyChanged(nameof(CanCompare));
        Log.Info("LiveEdit", $"on for P{number:000}");
        var op = _statusBar.Begin(Localization.Format(Strings.StLiveStarting, NumberLabel));
        var label = NumberLabel;
        Task.Run(() =>
        {
            try
            {
                session.SelectProgram(number);
                // push the current (possibly edited) state so the unit plays what the editor shows
                sender.EnqueueAll();
                op.Complete(Localization.Format(Strings.StLiveOn, label));
            }
            catch (Exception ex)
            {
                Log.Error("LiveEdit", "switching the unit to the program failed", ex);
                Status = Localization.Format(Strings.LiveStartFailed, ex.Message);
                op.Fail(Status);
            }
        });
    }

    // ---- what is being played on the unit (read-only) ----

    private readonly HeldNotes _held = new();

    /// <summary>Notes held on the unit right now: note → velocity. The zone controls mark which parts sound.</summary>
    public IReadOnlyDictionary<int, int> PlayedNotes => _held.Notes;

    [ObservableProperty]
    public partial int PlayedVersion { get; set; }

    private void OnChannelMessage(MidiChannelMessage message) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_held.Apply(message)) PlayedVersion++;
        });

    /// <summary>Stops live edit (when another program is opened).</summary>
    public void Close()
    {
        if (_session is not null) _session.ChannelMessage -= OnChannelMessage;
        _live?.Dispose();
        _live = null;
        StopComparing(); // the program holds the edits again, nothing is sent
    }

    /// <summary>The "Copy from another program" panel.</summary>
    public CopyFromViewModel CopyFrom { get; }

    [ObservableProperty]
    public partial bool IsCopyOpen { get; set; }

    [RelayCommand]
    private void ToggleCopy() => IsCopyOpen = !IsCopyOpen;

    /// <summary>Undo / redo of edits (each step one action; a slider drag is one step).</summary>
    public ProgramHistory History { get; }
    public bool CanUndo => History.CanUndo && IsEditable;
    public bool CanRedo => History.CanRedo && IsEditable;

    [RelayCommand]
    private void Undo()
    {
        if (IsEditable) ApplyHistory(History.Undo());
    }

    [RelayCommand]
    private void Redo()
    {
        if (IsEditable) ApplyHistory(History.Redo());
    }

    private void ApplyHistory(IReadOnlyList<ByteChange> changes)
    {
        if (changes.Count == 0) return;
        foreach (var change in changes) OnProgramChanged(change); // change count, live edit
        RefreshAll();
    }

    [RelayCommand]
    private void Revert()
    {
        StopComparing();
        foreach (var block in Program.Blocks)
        {
            var orig = _original.Block(block.Def.Name).Data;
            if (orig.AsSpan().SequenceEqual(block.Data)) continue;
            orig.CopyTo(block.Data, 0);
            OnProgramChanged(new ByteChange(block.Def.Name, 0, block.Def.Length));
        }
        History.Reset();
        RefreshAll();
        Status = Strings.Reverted;
    }

    /// <summary>Re-reads every tab after the bytes changed underneath (revert, undo, redo).</summary>
    private void RefreshAll()
    {
        foreach (var p in Parts) p.Refresh();
        Controllers.Refresh();
        Effects.Refresh();
        Eq.Refresh();
        Arpeggio.Refresh();
        Carrier.Refresh();
        Vocoder.Refresh();
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Raised after a successful save so the library and sidebar can refresh.</summary>
    public event Action<int, ProgramData>? Saved;

    [RelayCommand]
    private async Task Save()
    {
        if (!CanWrite)
        {
            Status = Strings.WritesDisabled;
            return;
        }
        StopComparing();
        var snapshot = Program.Clone();
        var session = _session!;
        var number = Number;
        using var op = _statusBar.Begin(Localization.Format(Strings.Saving, NumberLabel));
        try
        {
            Status = Localization.Format(Strings.Saving, NumberLabel);
            var backupFile = await Task.Run(() => ProgramSaver.Save(session, number, snapshot, (done, total) => op.Report(done, total)));
            _original = snapshot;
            OnPropertyChanged(string.Empty);
            Status = backupFile is null
                ? Localization.Format(Strings.Saved, NumberLabel)
                : Localization.Format(Strings.SavedWithBackup, NumberLabel, backupFile);
            op.Complete(Localization.Format(Strings.Saved, NumberLabel));
            Saved?.Invoke(number, snapshot.Clone());
        }
        catch (Exception ex)
        {
            Status = Localization.Format(Strings.SaveFailed, ex.Message);
            op.Fail(Status);
        }
    }

    private static List<ToneOption> BuildToneOptions(Library library, ProgramData program)
    {
        var options = library.Tones
            .Where(t => !t.IsInit)
            .Select(t => new ToneOption(ToneRef.User(t.Number), $"T{t.Number:000}  {t.Name}", "user"))
            .Concat(library.PresetTones.Select(t =>
                new ToneOption(ToneRef.Preset(t.Number), $"P{t.Number:0000}  {t.Name}", $"cat:{t.Category:00}")))
            .ToList();
        // keep whatever the program currently uses selectable (INIT slots, presets without a known name)
        foreach (var part in program.AllParts)
            if (options.All(o => o.Ref != part.Tone))
                options.Add(new ToneOption(part.Tone, $"{part.Tone}  {library.ToneDisplayName(part.Tone)}",
                    part.Tone.UserToneNumber is not null ? "user" : "other"));
        return options;
    }

    private static List<ToneGroup> BuildToneGroups(Library library, List<ToneOption> options)
    {
        var groups = new List<ToneGroup>
        {
            new("all", options.Count),
            new("user", options.Count(o => o.Group == "user")),
        };
        groups.AddRange(library.PresetTones
            .GroupBy(t => t.Category)
            .OrderBy(g => g.Key)
            .Select(g => new ToneGroup($"cat:{g.Key:00}", g.Count(), g.Key)));
        return groups;
    }
}

/// <summary>One section of the change list (a part, an effect, the arpeggio …) with its changed parameters.</summary>
public sealed record ChangeGroup(string Section, IReadOnlyList<ParameterChange> Rows);
