using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>
/// Editor of one user tone (Detail mode = Zenology's PRO EDIT): sections on the left, one row per parameter with a
/// column per partial. Edits change a copy of the tone; "Play on the AX-Edge" streams them to a Temporary Tone,
/// Save writes the user tone slot (with a safety copy).
/// </summary>
public sealed partial class ToneEditorViewModel : ViewModelBase, IDisposable
{
    private readonly AxEdgeSession? _session;
    private readonly EffectCatalog _catalog;
    private readonly StatusBarViewModel _statusBar;
    private ToneData _saved;
    private ToneAudition? _audition;
    private readonly Dictionary<string, IReadOnlyList<ToneRowViewModel>> _rows = [];

    public ToneEditorViewModel(int number, ToneData tone, AxEdgeSession? session, EffectCatalog catalog, StatusBarViewModel statusBar)
    {
        Number = number;
        Tone = tone;
        _saved = tone.Clone();
        _session = session;
        _catalog = catalog;
        _statusBar = statusBar;
        foreach (var block in tone.Blocks) block.Changed += _ => OnToneChanged();
        Mfx = EffectEditorViewModel.ForMfx("MFX", new MfxBlock(tone.Block("Tone MFX")), catalog,
            new SolidColorBrush(Color.Parse("#FFB86B")));
        WaveLibrary.Changed += OnWaveListChanged;
        if (session is not null) _ = LoadWaveNamesAsync(session);
        Sections = ToneParameters.Sections.Select(s => new ToneSectionItem(s, s == "AX-EDGE" ? Strings.TeSectionAxEdge : s)).ToList();
        SelectedSection = Sections[0];
        IsVisual = _lastVisual;
        UpdateVisualPanels();
        History = new ToneHistory(tone);
        History.StateChanged += () =>
        {
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
        };
    }

    public int Number { get; }
    public ToneData Tone { get; }
    public string NumberLabel => $"T{Number:000}";
    public string Title => $"{NumberLabel} {Tone.Name.Trim()} – {Strings.TeTitle}";

    /// <summary>Saved (or edited) on the unit; the main window refreshes the library from it.</summary>
    public event Action<int, ToneData>? Saved;

    public string Name
    {
        get => Tone.Name.TrimEnd();
        set
        {
            Tone.Block("Tone Common").SetAscii(0, AxEdgeMap.NameLength, value ?? "");
            OnPropertyChanged();
            OnPropertyChanged(nameof(Title));
        }
    }

    public IReadOnlyList<string> Categories { get; } = Enumerable.Range(0, 50).Select(ToneCategories.Name).ToList();

    public int Category
    {
        get => Tone.Category;
        set
        {
            if (value < 0) return;
            Tone.Block("Tone Common").Set(AxEdgeMap.NameLength, value, 0, 49);
            OnPropertyChanged();
        }
    }

    // ---------------- sections ----------------

    public IReadOnlyList<ToneSectionItem> Sections { get; }

    [ObservableProperty]
    public partial ToneSectionItem? SelectedSection { get; set; }

    partial void OnSelectedSectionChanged(ToneSectionItem? value)
    {
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(IsMfx));
        OnPropertyChanged(nameof(HasPartialColumns));
        OnPropertyChanged(nameof(PartialHeaders));
        foreach (var row in Rows) row.Refresh();
        if (IsMfx) Mfx.Refresh();
    }

    public bool IsMfx => SelectedSection?.Key == "MFX";

    public EffectEditorViewModel Mfx { get; }

    public IReadOnlyList<ToneRowViewModel> Rows
    {
        get
        {
            if (SelectedSection is not { } section || section.Key == "MFX") return [];
            if (!_rows.TryGetValue(section.Key, out var rows))
                _rows[section.Key] = rows = ToneParameters.InSection(section.Key)
                    .Select(p => new ToneRowViewModel(p, Tone, _catalog, PickWaveAsync)).ToList();
            return rows;
        }
    }

    public bool HasPartialColumns => Rows.Any(r => r.Parameter.PerPartial);

    private static readonly ToneParameter[] PartialSwitches =
        Enumerable.Range(1, 4).Select(n => ToneParameters.All.Single(p => p.Label == $"PARTIAL {n} SW")).ToArray();

    public IReadOnlyList<PartialHeader> PartialHeaders =>
        Enumerable.Range(1, 4).Select(n => new PartialHeader(Localization.Format(Strings.TePartialN, n),
            PartialSwitches[n - 1].Get(Tone) != 0)).ToList();

    // ---------------- Visual mode (Zenology's VISUAL EDIT) ----------------

    private static bool _lastVisual = true; // the mode used last, while the app runs

    /// <summary>Visual: graphs of one partial; otherwise Detail (every parameter, PRO EDIT).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetail))]
    public partial bool IsVisual { get; set; }

    public bool IsDetail => !IsVisual;

    partial void OnIsVisualChanged(bool value)
    {
        _lastVisual = value;
        if (value) RefreshVisual();
        else foreach (var row in Rows) row.Refresh();
    }

    [RelayCommand]
    private void ShowVisual() => IsVisual = true;

    [RelayCommand]
    private void ShowDetail() => IsVisual = false;

    /// <summary>The partial the Visual mode shows (1–4).</summary>
    [ObservableProperty]
    public partial int VisualPartial { get; set; } = 1;

    partial void OnVisualPartialChanged(int value)
    {
        UpdateVisualPanels();
        OnPropertyChanged(nameof(PartialTabs));
        StructurePanel.SelectedPartialChanged();
        RangePanel.SelectedPartialChanged();
    }

    [RelayCommand]
    private void SelectPartial(int partial)
    {
        IsStructure = false;
        VisualPartial = partial;
    }

    /// <summary>Visual shows the STRUCTURE tab (all four partials: structure and ranges) instead of one partial.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPartialView), nameof(PartialTabs))]
    public partial bool IsStructure { get; set; }

    public bool IsPartialView => !IsStructure;

    [RelayCommand]
    private void ShowStructure() => IsStructure = true;

    public IReadOnlyList<PartialTab> PartialTabs => Enumerable.Range(1, 4).Select(n =>
        new PartialTab(n, Localization.Format(Strings.TePartialN, n), PartialSwitches[n - 1].Get(Tone) != 0,
            n == VisualPartial && !IsStructure, SelectPartialCommand)).ToList();

    [ObservableProperty]
    public partial IReadOnlyList<VisualPanel> VisualPanels { get; private set; } = [];

    private static ToneParameter Param(string section, string label) =>
        ToneParameters.All.Single(p => p.Section == section && p.Label == label);

    private static readonly (string Title, EnvelopeShape? Shape, string Color, (string Section, string Label)[] Params)[] PanelDefs =
    [
        ("OSC", null, "#C792EA",
            [("OSC", "OSC TYPE"), ("OSC", "GAIN"), ("OSC", "WAVE L"), ("OSC", "WAVE R"), ("OSC", "VA WAVEFORM"), ("OSC", "VA INVERT SW"),
             ("OSC", "PULSE WIDTH"), ("OSC", "PWM DEPTH"), ("OSC", "PCM SYNC WAVE NAME"), ("OSC", "SUPER SAW DETUNE"), ("OSC", "FAT"),
             ("OSC", "CLICK TYPE")]),
        ("PITCH", EnvelopeShape.Pitch, "#7FB2FF",
            [("PITCH", "COARSE TUNE"), ("PITCH", "FINE TUNE"), ("PITCH", "RANDOM DEPTH"), ("PITCH ENV", "DEPTH"),
             ("LFO", "LFO 1 PITCH DEPTH"), ("LFO", "LFO 2 PITCH DEPTH")]),
        ("LFO 1", null, "#F78C6C", LfoParams(LfoShape.Lfo1)),
        ("LFO 2", null, "#F78C6C", LfoParams(LfoShape.Lfo2)),
        ("FILTER", null, "#FFB86B",
            [("FILTER", "FILTER TYPE"), ("FILTER", "TVF FILTER TYPE"), ("FILTER", "VCF TYPE"), ("FILTER", "FILTER SLOPE"),
             ("FILTER", "CUTOFF"), ("FILTER", "RESONANCE"), ("FILTER", "CUTOFF KEYFOLLOW"), ("FILTER", "CUTOFF VEL SENS"),
             ("FILTER", "HPF CUTOFF")]),
        ("FILTER ENV", EnvelopeShape.Filter, "#FFB86B",
            [("FILTER ENV", "DEPTH"), ("FILTER ENV", "VELOCITY SENS"), ("FILTER ENV", "TIME KEYFOLLOW"),
             ("LFO", "LFO 1 FILTER DEPTH"), ("LFO", "LFO 2 FILTER DEPTH")]),
        ("AMP", EnvelopeShape.Amp, "#6BD38C",
            [("AMP", "LEVEL"), ("AMP", "PAN"), ("AMP", "VELOCITY SENS"), ("AMP ENV", "TIME KEYFOLLOW"),
             ("LFO", "LFO 1 AMP DEPTH"), ("LFO", "LFO 2 AMP DEPTH")]),
        ("EQ", null, "#5FD3D3",
            [("EQ", "SW"), ("EQ", "MID Q"), ("EQ", "LOW GAIN"), ("EQ", "LOW FREQUENCY"), ("EQ", "MID GAIN"), ("EQ", "MID FREQUENCY"),
             ("EQ", "HIGH GAIN"), ("EQ", "HIGH FREQUENCY")]),
    ];

    private static (string Section, string Label)[] LfoParams(LfoShape lfo) =>
        new[] { lfo.Waveform, lfo.TempoSync, lfo.Rate, lfo.RateNote, lfo.Offset, lfo.KeyTrigger, lfo.Phase, lfo.Delay, lfo.FadeMode,
            lfo.FadeTime, lfo.StepLength }.Select(p => (p.Section, p.Label)).ToArray();

    /// <summary>The label inside a panel: "ENV DEPTH" for an envelope value in another panel, "RATE" in the LFO 1 panel.</summary>
    private static string? PanelLabel(string title, string section, string label) =>
        section.EndsWith(" ENV") && section != title ? "ENV " + label
        : title.StartsWith("LFO ", StringComparison.Ordinal) && label.StartsWith(title + " ", StringComparison.Ordinal) ? label[(title.Length + 1)..]
        : null;

    private void UpdateVisualPanels() =>
        VisualPanels = PanelDefs.Select(d => new VisualPanel(d.Title, d.Shape, new SolidColorBrush(Color.Parse(d.Color)), Tone,
            VisualPartial, d.Params.Select(x => new ToneValueViewModel(Param(x.Section, x.Label), Tone, VisualPartial, _catalog,
                WaveFields.IsWave(Param(x.Section, x.Label)) ? PickWaveAsync : null,
                label: PanelLabel(d.Title, x.Section, x.Label))).ToList())).ToList();

    private static readonly (string Section, string Label)[] StructureParams =
    [
        ("STRUCTURE", "STRUCTURE 1-2"), ("STRUCTURE", "STRUCTURE 3-4"),
        ("STRUCTURE", "RING 1-2 LEVEL"), ("STRUCTURE", "RING OSC 1 LEVEL"), ("STRUCTURE", "RING OSC 2 LEVEL"),
        ("STRUCTURE", "XMOD 1-2 DEPTH"), ("STRUCTURE", "XMOD 2 1-2 DEPTH"), ("STRUCTURE", "XMOD OSC 1 LEVEL"), ("STRUCTURE", "XMOD OSC 2 LEVEL"),
        ("STRUCTURE", "RING 3-4 LEVEL"), ("STRUCTURE", "RING OSC 3 LEVEL"), ("STRUCTURE", "RING OSC 4 LEVEL"),
        ("STRUCTURE", "XMOD 3-4 DEPTH"), ("STRUCTURE", "XMOD 2 3-4 DEPTH"), ("STRUCTURE", "XMOD OSC 3 LEVEL"), ("STRUCTURE", "XMOD OSC 4 LEVEL"),
        ("STRUCTURE", "PHASE LOCK"),
    ];

    private VisualPanel CommonPanel(string title, string color, (string Section, string Label)[] parameters, Action<int> select) =>
        new(title, null, new SolidColorBrush(Color.Parse(color)), Tone, 1,
            parameters.Select(x => new ToneValueViewModel(Param(x.Section, x.Label), Tone, 1, _catalog)).ToList())
        {
            GetSelectedPartial = () => VisualPartial,
            SetSelectedPartial = select,
            Effects = _catalog,
        };

    /// <summary>The four partials and how they are paired (the STRUCTURE tab); clicking a partial opens its tab.</summary>
    public VisualPanel StructurePanel => field ??= CommonPanel("STRUCTURE", "#C9CED6", StructureParams, SelectPartial);

    /// <summary>Key and velocity ranges of all four partials.</summary>
    /// <remarks>Clicking or dragging a range only highlights its partial; the STRUCTURE tab stays.</remarks>
    public VisualPanel RangePanel => field ??= CommonPanel("RANGE", "#C792EA",
        [("KEYBOARD", "VELOCITY CONTROL"), ("KEYBOARD", "PMT LEVEL CURVE")], n => VisualPartial = n);

    /// <summary>Where the partials' sound goes: their levels, DRY or MFX, the sends, the MFX and the tone's level.</summary>
    public VisualPanel RoutingPanel => field ??= CommonPanel("ROUTING", "#82AAFF",
        [("COMMON", "LEVEL"), ("MFX", "MFX SW"), ("MFX", "MFX TYPE"), ("MFX", "CHORUS SEND"), ("MFX", "REVERB SEND")], n => VisualPartial = n);

    private void RefreshVisual()
    {
        StructurePanel.Refresh();
        RangePanel.Refresh();
        RoutingPanel.Refresh();
        foreach (var panel in VisualPanels) panel.Refresh();
        OnPropertyChanged(nameof(PartialTabs));
    }

    // ---------------- PCM waves ----------------

    /// <summary>Shows the wave browser and returns the pick (set by the window).</summary>
    public Func<WaveBrowserViewModel, Task<WavePick?>>? ShowWaveBrowser { get; set; }

    /// <summary>
    /// Makes sure the wave names are known: reads them from the unit the first time (once per computer) or when the
    /// installed expansions changed; otherwise only a quick check.
    /// </summary>
    private async Task LoadWaveNamesAsync(AxEdgeSession session)
    {
        var first = WaveLibrary.Current.Count == 0;
        using var op = first ? _statusBar.Begin(Strings.StLoadingWaves) : null;
        try
        {
            await WaveLibrary.EnsureAsync(session, progress: op is null ? null : (done, total) => op.Report(done, total));
            op?.Complete();
        }
        catch (Exception ex)
        {
            Core.Diagnostics.Log.Warn("App", $"reading the wave names failed: {ex.Message}");
            op?.Fail(Localization.Format(Strings.WbReadFailed, ex.Message));
        }
    }

    private void OnWaveListChanged(WaveList _) => Avalonia.Threading.Dispatcher.UIThread.Post(RefreshRows);

    private void RefreshRows()
    {
        foreach (var rows in _rows.Values)
            foreach (var row in rows) row.Refresh();
    }

    /// <summary>
    /// Opens the wave browser for WAVE L or WAVE R of a partial. A wave L from the browser also sets WAVE GROUP and
    /// GROUP ID and puts its stereo partner ("… L" → "… R") into WAVE R, or OFF when it has none; a wave R comes from
    /// the same bank as wave L.
    /// </summary>
    private async Task PickWaveAsync(ToneValueViewModel cell)
    {
        if (ShowWaveBrowser is null) return;
        var isRight = cell.Parameter == WaveFields.Right;
        var partial = cell.Partial;
        var (type, id, number) = WaveFields.Of(Tone, partial, isRight);
        var list = WaveLibrary.Current;
        var session = _session;
        var browser = new WaveBrowserViewModel(list, WaveBank.KeyOf(type, id), number, list.Describe(type, id, number),
            Localization.Format(isRight ? Strings.WbTitleR : Strings.WbTitleL, partial), isRight,
            session is null ? null : (force, progress) => WaveLibrary.EnsureAsync(session, force, progress));
        if (await ShowWaveBrowser(browser) is not { } pick) return;
        WaveFields.Apply(Tone, partial, pick, isRight);
        RefreshRows();
    }

    // ---------------- changes ----------------

    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "";

    private bool _refreshQueued;

    private void OnToneChanged()
    {
        IsDirty = !Tone.SameContent(_saved);
        if (_refreshQueued) return;
        _refreshQueued = true;
        // one value can move others' display (partial switches → headers); refresh once per burst
        Avalonia.Threading.Dispatcher.UIThread.Post(FlushPendingRefresh);
    }

    /// <summary>Applies the refresh queued after a change right away (the UI thread does it on its own; tests call it).</summary>
    public void FlushPendingRefresh()
    {
        if (!_refreshQueued) return;
        _refreshQueued = false;
        // one value can change what others mean (OSC TYPE, FILTER TYPE): refresh the visible section
        if (IsDetail) foreach (var row in Rows) row.Refresh();
        OnPropertyChanged(nameof(PartialHeaders));
        if (IsVisual) RefreshVisual();
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Category));
        OnPropertyChanged(nameof(Title));
    }

    [RelayCommand]
    private void Revert()
    {
        Replace(_saved);
        History.Reset();
        Status = Strings.Reverted;
    }

    // ---------------- undo / redo ----------------

    /// <summary>Every edit of this window, one step per action; Revert starts afresh.</summary>
    public ToneHistory History { get; }

    public bool CanUndo => History.CanUndo;
    public bool CanRedo => History.CanRedo;

    [RelayCommand]
    private void Undo()
    {
        if (History.Undo().Count == 0) return;
        RefreshAll();
        Status = Strings.TeUndone;
    }

    [RelayCommand]
    private void Redo()
    {
        if (History.Redo().Count == 0) return;
        RefreshAll();
        Status = Strings.TeRedone;
    }

    // ---------------- copying and swapping partials ----------------

    public IReadOnlyList<int> PartialNumbers { get; } = [1, 2, 3, 4];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCopyPartial))]
    public partial int PartialSource { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCopyPartial))]
    public partial int PartialTarget { get; set; } = 2;

    public bool CanCopyPartial => PartialSource != PartialTarget;

    /// <summary>Opens the partial tools on the partial shown (Visual) and the next one.</summary>
    public void PreparePartialTools()
    {
        InitPartialNumber = VisualPartial;
        PartialSource = VisualPartial;
        if (PartialTarget == PartialSource) PartialTarget = PartialSource % 4 + 1;
    }

    /// <summary>Copies everything of one partial over another (its switch stays); one undo step.</summary>
    [RelayCommand]
    private void CopyPartial()
    {
        if (!CanCopyPartial) return;
        TonePartials.Copy(Tone, PartialSource, PartialTarget);
        RefreshAll();
        Status = Localization.Format(Strings.TePartialCopied, PartialSource, PartialTarget);
    }

    /// <summary>Exchanges two partials, switches included; one undo step.</summary>
    [RelayCommand]
    private void SwapPartials()
    {
        if (!CanCopyPartial) return;
        TonePartials.Swap(Tone, PartialSource, PartialTarget);
        RefreshAll();
        Status = Localization.Format(Strings.TePartialsSwapped, PartialSource, PartialTarget);
    }

    // ---------------- initializing ----------------

    /// <summary>The partial <see cref="InitPartialCommand"/> resets (the partial shown when the tools open).</summary>
    [ObservableProperty]
    public partial int InitPartialNumber { get; set; } = 1;

    /// <summary>Puts one partial back to the initial values (<see cref="ToneInit"/>), its switch stays; one undo step.</summary>
    [RelayCommand]
    private void InitPartial()
    {
        ToneInit.InitPartial(Tone, InitPartialNumber);
        RefreshAll();
        Status = Localization.Format(Strings.TePartialInitialized, InitPartialNumber);
    }

    /// <summary>Starts the tone from scratch (the initial tone, named INIT TONE); one undo step.</summary>
    [RelayCommand]
    private void InitTone()
    {
        ToneInit.InitTone(Tone);
        RefreshAll();
        Status = Strings.TeToneInitialized;
    }

    /// <summary>Puts every value of <paramref name="source"/> into the edited tone and shows it.</summary>
    private void Replace(ToneData source)
    {
        Tone.CopyFrom(source);
        RefreshAll();
    }

    /// <summary>Shows the tone again after many values changed at once.</summary>
    private void RefreshAll()
    {
        _refreshQueued = false;
        foreach (var rows in _rows.Values)
            foreach (var row in rows) row.Refresh();
        Mfx.Refresh();
        RefreshVisual();
        OnPropertyChanged(string.Empty);
    }

    // ---------------- import from Zenology ----------------

    /// <summary>Asks for a Zenology file (set by the window); null when cancelled.</summary>
    public Func<Task<string?>>? PickZenologyFile { get; set; }

    /// <summary>Shows the tones of a Zenology file and returns the chosen one (set by the window).</summary>
    public Func<ZenologyPickerViewModel, Task<ZenologyToneRow?>>? ShowZenologyPicker { get; set; }

    [RelayCommand]
    private async Task ImportZenologyAsync()
    {
        if (PickZenologyFile is null || await PickZenologyFile() is not { } path) return;
        await ImportZenologyAsync(path);
    }

    /// <summary>
    /// Loads a tone of a Zenology bank or export into the editor (one tone: at once, more: the picker). Nothing is
    /// written to the unit: the imported tone is an unsaved edit until Save (with its safety copy), or Revert.
    /// </summary>
    public async Task ImportZenologyAsync(string path)
    {
        IReadOnlyList<Core.Files.ZenologyTone> tones;
        try { tones = Core.Files.ZenologyFile.Read(path); }
        catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException)
        {
            Status = Localization.Format(Strings.ZpReadFailed, ex.Message);
            return;
        }
        var fileName = System.IO.Path.GetFileName(path);
        if (tones.Count == 0) { Status = Localization.Format(Strings.ZpNoTones, fileName); return; }
        var picker = new ZenologyPickerViewModel(fileName, tones, NumberLabel);
        ZenologyToneRow? chosen;
        if (tones.Count == 1) chosen = picker.Tones[0];
        else if (ShowZenologyPicker is null) return;
        else chosen = await ShowZenologyPicker(picker);
        if (chosen is null) return;
        if (chosen.Data is not { } data)
        {
            Status = Localization.Format(Strings.ZpCannotUse, chosen.Error);
            return;
        }
        Replace(data);
        Status = Localization.Format(Strings.ZpImported, chosen.Name, fileName, NumberLabel);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_session is not { } session) { Status = Strings.NotConnected; return; }
        var snapshot = Tone.Clone();
        var number = Number;
        using var op = _statusBar.Begin(Localization.Format(Strings.Saving, NumberLabel));
        try
        {
            Status = Localization.Format(Strings.Saving, NumberLabel);
            var backup = await Task.Run(() => ToneSaver.Save(session, number, snapshot, (done, total) => op.Report(done, total)));
            _saved = snapshot;
            IsDirty = !Tone.SameContent(_saved);
            Status = backup is null
                ? Localization.Format(Strings.Saved, NumberLabel)
                : Localization.Format(Strings.SavedWithBackup, NumberLabel, backup);
            op.Complete(Localization.Format(Strings.Saved, NumberLabel));
            Saved?.Invoke(number, snapshot.Clone());
        }
        catch (Exception ex)
        {
            Status = Localization.Format(Strings.SaveFailed, ex.Message);
            op.Fail(Status);
        }
    }

    // ---------------- saving a copy into another slot ----------------

    /// <summary>The name of a user tone slot as the library knows it (set by the main window's view-model).</summary>
    public Func<int, string?>? ToneNameOf { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CopyTargetLabel), nameof(CopyTargetName), nameof(CanSaveCopy), nameof(SaveCopyLabel))]
    public partial decimal CopyTarget { get; set; } = 1;

    partial void OnCopyTargetChanged(decimal value) => IsConfirmingCopy = false;

    public int CopyTargetNumber => (int)Math.Clamp(CopyTarget, 1, AxEdgeMap.UserToneCount);
    public string CopyTargetLabel => $"T{CopyTargetNumber:000}";
    public string CopyTargetName => ToneNameOf?.Invoke(CopyTargetNumber)?.Trim() is { Length: > 0 } name ? name : "?";
    public bool CanSaveCopy => CopyTargetNumber != Number && _session is not null;
    public string SaveCopyLabel => Localization.Format(Strings.TeSaveCopyTo, CopyTargetLabel);

    /// <summary>Asked before writing: "… overwrites T012 (name)".</summary>
    [ObservableProperty]
    public partial bool IsConfirmingCopy { get; set; }

    public string SaveCopyConfirm => Localization.Format(Strings.TeSaveCopyConfirm, Name, CopyTargetLabel, CopyTargetName);

    /// <summary>Opens the tools on the next slot after this one.</summary>
    public void PrepareSaveCopy()
    {
        IsConfirmingCopy = false;
        if (CopyTargetNumber == Number) CopyTarget = Number % AxEdgeMap.UserToneCount + 1;
        OnPropertyChanged(nameof(CopyTargetName));
        OnPropertyChanged(nameof(SaveCopyLabel));
    }

    [RelayCommand]
    private void SaveCopy()
    {
        if (!CanSaveCopy) return;
        OnPropertyChanged(nameof(SaveCopyConfirm));
        IsConfirmingCopy = true;
    }

    [RelayCommand]
    private void CancelSaveCopy() => IsConfirmingCopy = false;

    /// <summary>
    /// Writes the edited tone, as it is now, into another user tone slot (with that slot's safety copy). This editor
    /// stays on its own tone; its unsaved edits stay unsaved.
    /// </summary>
    [RelayCommand]
    private async Task ConfirmSaveCopyAsync()
    {
        IsConfirmingCopy = false;
        if (!CanSaveCopy || _session is not { } session) return;
        var snapshot = Tone.Clone();
        var number = CopyTargetNumber;
        var label = CopyTargetLabel;
        using var op = _statusBar.Begin(Localization.Format(Strings.Saving, label));
        try
        {
            Status = Localization.Format(Strings.Saving, label);
            var backup = await Task.Run(() => ToneSaver.Save(session, number, snapshot, (done, total) => op.Report(done, total)));
            Status = backup is null
                ? Localization.Format(Strings.TeCopySaved, label)
                : Localization.Format(Strings.TeCopySavedWithBackup, label, backup);
            op.Complete(Localization.Format(Strings.TeCopySaved, label));
            Saved?.Invoke(number, snapshot.Clone());
            OnPropertyChanged(nameof(CopyTargetName));
        }
        catch (Exception ex)
        {
            Status = Localization.Format(Strings.SaveFailed, ex.Message);
            op.Fail(Status);
        }
    }

    // ---------------- playing the edits on the unit ----------------

    public bool CanAudition => _session is not null;

    [ObservableProperty]
    public partial bool IsAuditioning { get; set; }

    private bool _switching;

    partial void OnIsAuditioningChanged(bool value)
    {
        if (_switching) return;
        _ = value ? StartAuditionAsync() : StopAuditionAsync();
    }

    private async Task StartAuditionAsync()
    {
        if (_session is not { } session) { SetAuditioning(false); return; }
        try
        {
            var audition = await Task.Run(() => new ToneAudition(session, Tone, Number));
            audition.Failed += ex => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                Status = Localization.Format(Strings.LiveSendFailed, ex.Message));
            if (!IsAuditioning) { await Task.Run(audition.Dispose); return; }
            _audition = audition;
            Status = Strings.TeAuditionOn;
        }
        catch (Exception ex)
        {
            Status = Localization.Format(Strings.LiveStartFailed, ex.Message);
            SetAuditioning(false);
        }
    }

    private async Task StopAuditionAsync()
    {
        var audition = _audition;
        _audition = null;
        if (audition is not null) await Task.Run(audition.Dispose);
        Status = "";
    }

    private void SetAuditioning(bool value)
    {
        _switching = true;
        IsAuditioning = value;
        _switching = false;
    }

    public void Dispose()
    {
        WaveLibrary.Changed -= OnWaveListChanged;
        var audition = _audition;
        _audition = null;
        if (audition is not null) Task.Run(audition.Dispose);
    }
}

public sealed record ToneSectionItem(string Key, string Label);

public sealed record PartialTab(int Number, string Label, bool IsOn, bool IsSelected, System.Windows.Input.ICommand Select);

/// <summary>A panel of the Visual mode: a graph (envelope) of one partial and the main values below it.</summary>
public sealed partial class VisualPanel(string title, EnvelopeShape? shape, IBrush accent, ToneData tone, int partial,
    IReadOnlyList<ToneValueViewModel> values) : ViewModelBase
{
    public string Title { get; } = title;
    public EnvelopeShape? Shape { get; } = shape;
    public bool HasEnvelope => Shape is not null;
    public bool HasFilterCurve => Title == "FILTER";
    public bool HasEqCurve => Title == "EQ";
    public LfoShape? Lfo { get; } = title switch { "LFO 1" => LfoShape.Lfo1, "LFO 2" => LfoShape.Lfo2, _ => null };
    public bool HasLfo => Lfo is not null;
    /// <summary>The LFO plays its steps (waveform STEP): the step editor shows under its graph.</summary>
    public bool IsStepLfo => Lfo?.IsStep(Tone, Partial) == true;
    /// <summary>The OSC panel draws the oscillator (VA, SuperSAW, Noise; a PCM wave has no picture).</summary>
    public bool HasOscShape => Title == "OSC" && OscillatorShape.HasShape(Tone, Partial);
    public bool HasStructure => Title == "STRUCTURE";
    public bool HasRanges => Title == "RANGE";
    public bool HasRouting => Title == "ROUTING";
    public bool HasGraph => HasEnvelope || HasFilterCurve || HasEqCurve || HasLfo || HasOscShape || HasStructure || HasRanges || HasRouting;

    /// <summary>Names the MFX type in the ROUTING graph.</summary>
    public EffectCatalog? Effects { get; init; }

    /// <summary>The partial the editor shows below (STRUCTURE and RANGE select it); set by the editor.</summary>
    public Func<int>? GetSelectedPartial { get; init; }
    public Action<int>? SetSelectedPartial { get; init; }

    public int SelectedPartial
    {
        get => GetSelectedPartial?.Invoke() ?? Partial;
        set
        {
            if (value == SelectedPartial) return;
            SetSelectedPartial?.Invoke(value);
            OnPropertyChanged();
        }
    }

    public void SelectedPartialChanged() => OnPropertyChanged(nameof(SelectedPartial));
    public PartialEqResponse Eq { get; } = new(tone, partial);
    public IBrush Accent { get; } = accent;
    public ToneData Tone { get; } = tone;
    public int Partial { get; } = partial;
    public IReadOnlyList<ToneValueViewModel> Values { get; } = values;

    /// <summary>Bumped after every change, so the graph redraws.</summary>
    [ObservableProperty]
    public partial int Version { get; private set; }

    public void Refresh()
    {
        Version++;
        OnPropertyChanged(nameof(IsStepLfo));
        OnPropertyChanged(nameof(HasOscShape));
        OnPropertyChanged(nameof(HasGraph));
        foreach (var v in Values) v.Refresh();
    }
}

public sealed record PartialHeader(string Label, bool IsOn);

/// <summary>One parameter: a label and one value (common) or four (one per partial).</summary>
public sealed class ToneRowViewModel(ToneParameter parameter, ToneData tone, EffectCatalog catalog,
    Func<ToneValueViewModel, Task>? pickWave = null)
{
    public ToneParameter Parameter { get; } = parameter;
    public string Label => Parameter.Label;

    public IReadOnlyList<ToneValueViewModel> Cells { get; } = Enumerable.Range(1, parameter.PerPartial ? 4 : 1)
        .Select(n => new ToneValueViewModel(parameter, tone, n, catalog, pickWave)).ToList();

    public void Refresh()
    {
        foreach (var c in Cells) c.Refresh();
    }
}

/// <summary>One value of a parameter: a combo box for lists, otherwise a slider plus a text field ("+12", "C4", "-6.5 dB").</summary>
public sealed partial class ToneValueViewModel(ToneParameter parameter, ToneData tone, int partial, EffectCatalog catalog,
    Func<ToneValueViewModel, Task>? pickWave = null, string? label = null) : ViewModelBase
{
    private IReadOnlyList<string>? _options;

    public ToneParameter Parameter => parameter;
    public int Partial => partial;

    /// <summary>WAVE L / WAVE R: shown as the wave's name with a button that opens the wave browser.</summary>
    public bool IsWave => pickWave is not null && WaveFields.IsWave(parameter);

    /// <summary>The partial plays a PCM wave (OSC TYPE PCM); otherwise WAVE L/R are not used.</summary>
    public bool IsPcm => WaveFields.IsPcm(tone, partial);

    public string WaveName
    {
        get
        {
            var (type, id, number) = WaveFields.Of(tone, partial, parameter == WaveFields.Right);
            return WaveLibrary.Current.Describe(type, id, number);
        }
    }

    [RelayCommand]
    private Task PickWave() => pickWave?.Invoke(this) ?? Task.CompletedTask;

    public int Raw
    {
        get => parameter.Get(tone, partial);
        set
        {
            if (value == Raw) return;
            parameter.Set(tone, value, partial);
            Refresh();
        }
    }

    public bool IsList => parameter.Kind is "list" or "cat" or "mfx";
    public bool IsNumber => !IsList && !IsWave;

    public IReadOnlyList<string> Options => _options ??= parameter.Options(catalog) ?? [];

    public int SelectedIndex
    {
        get => Raw - parameter.Min;
        set { if (value >= 0) Raw = value + parameter.Min; }
    }

    public double Minimum => parameter.Min;
    public double Maximum => parameter.Max;

    public double SliderValue
    {
        get => Raw;
        set => Raw = (int)Math.Round(value);
    }

    /// <summary>The value as Zenology shows it; typing a value sets it when it fits the range.</summary>
    public string Text
    {
        get => parameter.Format(Raw, catalog);
        set
        {
            if (parameter.Parse(value, catalog) is { } raw) Raw = raw;
            else OnPropertyChanged();
        }
    }

    public string Label => label ?? parameter.Label;

    /// <summary>The parameter means something for the partial's current settings (see <see cref="ToneRelevance"/>).</summary>
    public bool IsApplicable => ToneRelevance.Applies(parameter, tone, partial);
    public double Opacity => IsApplicable ? 1 : 0.35;

    public string Tip => IsWave ? $"{parameter.Label} · {Raw} · {Strings.WbButtonTip}" : $"{parameter.Label} · {parameter.Format(parameter.Min, catalog)} … {parameter.Format(parameter.Max, catalog)}";

    public void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>The OSC fields that say which PCM wave a partial plays.</summary>
public static class WaveFields
{
    private static ToneParameter Osc(string label) => ToneParameters.All.Single(p => p.Section == "OSC" && p.Label == label);

    public static readonly ToneParameter Type = Osc("OSC TYPE");
    public static readonly ToneParameter Group = Osc("WAVE GROUP");
    public static readonly ToneParameter GroupId = Osc("WAVE GROUP ID");
    public static readonly ToneParameter Left = Osc("WAVE L");
    public static readonly ToneParameter Right = Osc("WAVE R");

    public static bool IsWave(ToneParameter p) => p == Left || p == Right;

    public static bool IsPcm(ToneData tone, int partial) => Type.Get(tone, partial) == 0;

    public static (int Type, int Id, int Number) Of(ToneData tone, int partial, bool right) =>
        (Group.Get(tone, partial), GroupId.Get(tone, partial), (right ? Right : Left).Get(tone, partial));

    public static void Apply(ToneData tone, int partial, WavePick pick, bool right)
    {
        if (right)
        {
            Right.Set(tone, pick.Wave.Number, partial);
            return;
        }
        Group.Set(tone, pick.Bank.GroupType, partial);
        GroupId.Set(tone, pick.Bank.GroupId, partial);
        Left.Set(tone, pick.Wave.Number, partial);
        Right.Set(tone, StereoPartner(pick.Bank, pick.Wave)?.Number ?? 0, partial);
    }

    /// <summary>The R wave of an L wave: the same name with one "L" turned into "R" ("Piano 1 L", "Grand1 L p A", "pL").</summary>
    public static WaveEntry? StereoPartner(WaveBank bank, WaveEntry left)
    {
        static bool Pair(string l, string r)
        {
            if (l.Length != r.Length) return false;
            var diff = 0;
            for (var i = 0; i < l.Length; i++)
            {
                if (l[i] == r[i]) continue;
                if (l[i] != 'L' || r[i] != 'R' || ++diff > 1) return false;
            }
            return diff == 1;
        }
        return bank.Find(left.Number + 1) is { } next && Pair(left.Name, next.Name) ? next
            : bank.Waves.FirstOrDefault(w => Pair(left.Name, w.Name));
    }
}
