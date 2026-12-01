using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>
/// Screen "System": the unit's system settings. Edits stay in the editor until "Write to the unit", which backs the
/// current settings up, writes only the changed blocks and reads them back.
/// </summary>
public sealed partial class SystemViewModel : ViewModelBase
{
    private readonly Func<AxEdgeSession?> _session;
    private readonly StatusBarViewModel _status;
    private readonly EffectCatalog _catalog;
    private SystemData? _original;

    public SystemViewModel(Func<AxEdgeSession?> session, StatusBarViewModel status, EffectCatalog catalog)
    {
        _session = session;
        _status = status;
        _catalog = catalog;
        _ = LoadAsync();
    }

    // ---------------- loading ----------------

    public SystemData? Data { get; private set; }
    public bool IsLoaded => Data is not null;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_session() is not { } session)
        {
            Status = Strings.SysNotConnected;
            return;
        }
        IsLoading = true;
        using var op = _status.Begin(Strings.SysLoading);
        try
        {
            var data = await Task.Run(() => session.ReadSystem((done, total) => op.Report(done, total)));
            SetData(data, data.Clone());
            Status = null;
            op.Complete(Localization.Format(Strings.SysLoaded, op.Seconds));
        }
        catch (Exception ex)
        {
            Log.Error("System", "reading the system settings failed", ex);
            Status = Localization.Format(Strings.SysLoadFailed, ex.Message);
            op.Fail(Status);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void SetData(SystemData data, SystemData original)
    {
        if (Data is not null) Data.Changed -= OnChanged;
        Data = data;
        _original = original;
        data.Changed += OnChanged;
        Build();
    }

    private void OnChanged(ByteChange change)
    {
        OnPropertyChanged(nameof(ChangeCount));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DirtyLabel));
        ConfirmVisible = false;
    }

    /// <summary>(Re)creates the row view-models – after loading, revert and a language change.</summary>
    private void Build()
    {
        if (Data is not { } d) return;
        var c = d.Control;
        Controllers =
        [
            new(Strings.CtrlRibbonPosition, ControllerFunctions.RibbonPosition, () => c.RibbonPositionFunction, v => c.RibbonPositionFunction = v),
            new(Strings.CtrlRibbonPressure, ControllerFunctions.Continuous, () => c.RibbonPressureFunction, v => c.RibbonPressureFunction = v),
            new("Mod bar", ControllerFunctions.Continuous, () => c.ModBarFunction, v => c.ModBarFunction = v),
            new("Knob", ControllerFunctions.Continuous, () => c.KnobFunction, v => c.KnobFunction = v),
            new(Strings.CtrlPedal, ControllerFunctions.Continuous, () => c.PedalFunction, v => c.PedalFunction = v),
            .. Enumerable.Range(1, SystemControl.ButtonCount).Select(b => new SystemControllerRow(
                Localization.Format(Strings.CtrlButton, b), ControllerFunctions.Button,
                () => c.ButtonFunction(b), v => c.SetButtonFunction(b, v),
                () => c.ButtonMode(b), v => c.SetButtonMode(b, v))),
        ];
        ControlSources = Enumerable.Range(1, 4).Select(n => new SystemControllerRow(
            $"System Control {n}", SystemCommon.ControlSourceLabels, () => d.Common.ControlSource(n), v => d.Common.SetControlSource(n, v))).ToList();
        EqBands = Enumerable.Range(0, MasterEq.BandCount).Select(b => new MasterEqBandViewModel(d.MasterEq, b, () => EqVersion++)).ToList();
        CompBands = Enumerable.Range(0, 3).Select(b => new CompBandViewModel(d.MasterComp, b)).ToList();
        Chorus = EffectEditorViewModel.ForChorus(d.Chorus, _catalog);
        Reverb = EffectEditorViewModel.ForReverb(d.Reverb, _catalog);
        TempoSourceChoices = [new(0, "Program", Strings.SysTempoPrgTip, v => TempoSource = v, () => TempoSource),
                              new(1, Strings.NavSystem, Strings.SysTempoSysTip, v => TempoSource = v, () => TempoSource)];
        CurveChoices = new[] { Strings.SysCurveLight, Strings.SysCurveMedium, Strings.SysCurveHeavy }
            .Select((l, i) => new Choice(i, l, null, v => VelocityCurve = v, () => VelocityCurve)).ToList();
        ControlSourceSelectChoices = [new(0, Strings.NavSystem, null, v => ControlSourceSelect = v, () => ControlSourceSelect),
                                      new(1, "Program", null, v => ControlSourceSelect = v, () => ControlSourceSelect)];
        EqVersion++;
        OnPropertyChanged(string.Empty);
    }

    public void Relocalize()
    {
        Build();
        Status = null;
    }

    private void Refresh()
    {
        OnPropertyChanged(string.Empty);
        foreach (var c in TempoSourceChoices.Concat(CurveChoices).Concat(ControlSourceSelectChoices)) c.Refresh();
    }

    // ---------------- sections ----------------

    [ObservableProperty]
    public partial string Tab { get; set; } = "general";

    [RelayCommand]
    private void ShowTab(string tab) => Tab = tab;

    public bool IsGeneralTab => Tab == "general";
    public bool IsControllersTab => Tab == "controllers";
    public bool IsMidiTab => Tab == "midi";
    public bool IsEqTab => Tab == "eq";
    public bool IsCompTab => Tab == "comp";
    public bool IsEffectsTab => Tab == "effects";

    partial void OnTabChanged(string value) => OnPropertyChanged(string.Empty);

    // ---------------- general ----------------

    private SystemCommon Common => Data!.Common;
    private SystemControl Control => Data!.Control;

    /// <summary>Tenths of a cent, −1000…+1000.</summary>
    public int MasterTune { get => Data is null ? 0 : Common.MasterTune; set { if (Data is null) return; Common.MasterTune = value; Refresh(); } }
    public string MasterTuneLabel => Data is null ? "" : $"{(MasterTune > 0 ? "+" : "")}{MasterTune / 10.0:0.0} cent · A4 = {Common.MasterTuneHz:0.00} Hz";
    public int MasterKeyShift { get => Data is null ? 0 : Common.MasterKeyShift; set { if (Data is null) return; Common.MasterKeyShift = value; Refresh(); } }
    public string MasterKeyShiftLabel => MasterKeyShift > 0 ? $"+{MasterKeyShift}" : $"{MasterKeyShift}";
    public bool ScaleTuneSwitch { get => Data is not null && Common.ScaleTuneSwitch; set { if (Data is null) return; Common.ScaleTuneSwitch = value; Refresh(); } }

    public int Tempo { get => Data is null ? 120 : Common.Tempo; set { if (Data is null) return; Common.Tempo = value; Refresh(); } }
    public int TempoSource { get => Data is null ? 0 : Common.TempoSource; set { if (Data is null) return; Common.TempoSource = value; Refresh(); } }
    public IReadOnlyList<Choice> TempoSourceChoices { get; private set; } = [];

    public bool VelocityReal
    {
        get => Data is null || Control.KeyboardVelocity == 0;
        set
        {
            if (Data is null || value == VelocityReal) return;
            Control.KeyboardVelocity = value ? 0 : _lastFixedVelocity;
            Refresh();
        }
    }

    private int _lastFixedVelocity = 100;

    public int VelocityValue
    {
        get => Data is null || Control.KeyboardVelocity == 0 ? _lastFixedVelocity : Control.KeyboardVelocity;
        set
        {
            if (Data is null) return;
            _lastFixedVelocity = Math.Clamp(value, 1, 127);
            if (Control.KeyboardVelocity != 0) Control.KeyboardVelocity = _lastFixedVelocity;
            Refresh();
        }
    }

    public string VelocityLabel => VelocityReal ? "REAL" : $"{VelocityValue}";
    public int VelocityCurve { get => Data is null ? 1 : Control.VelocityCurve; set { if (Data is null) return; Control.VelocityCurve = value; Refresh(); } }
    public IReadOnlyList<Choice> CurveChoices { get; private set; } = [];
    public int VelocityCurveOffset { get => Data is null ? 0 : Control.VelocityCurveOffset; set { if (Data is null) return; Control.VelocityCurveOffset = value; Refresh(); } }
    public string VelocityCurveOffsetLabel => VelocityCurveOffset > 0 ? $"+{VelocityCurveOffset}" : $"{VelocityCurveOffset}";

    public bool NoiseSuppressorSwitch { get => Data is not null && Common.NoiseSuppressorSwitch; set { if (Data is null) return; Common.NoiseSuppressorSwitch = value; Refresh(); } }
    public int NoiseSuppressorThreshold { get => Data is null ? 0 : Common.NoiseSuppressorThreshold; set { if (Data is null) return; Common.NoiseSuppressorThreshold = value; Refresh(); } }
    public int NoiseSuppressorRelease { get => Data is null ? 0 : Common.NoiseSuppressorRelease; set { if (Data is null) return; Common.NoiseSuppressorRelease = value; Refresh(); } }

    // ---------------- controllers ----------------

    public IReadOnlyList<SystemControllerRow> Controllers { get; private set; } = [];
    public static IReadOnlyList<string> PolarityOptions { get; } = ["Standard", "Reverse"];
    public int PedalPolarity { get => Data is null ? 0 : Control.PedalPolarity; set { if (Data is null) return; Control.PedalPolarity = value; Refresh(); } }

    // ---------------- MIDI ----------------

    public static IReadOnlyList<string> ProgramChannelOptions { get; } = Enumerable.Range(1, 16).Select(n => $"{n}").Append("OFF").ToList();
    public static IReadOnlyList<string> BasicChannelOptions { get; } = Enumerable.Range(1, 10).Select(n => $"{n}").ToList();

    public int ProgramControlChannel { get => Data is null ? 0 : Common.ProgramControlChannel; set { if (Data is null) return; Common.ProgramControlChannel = value; Refresh(); } }
    public int BasicChannel { get => Data is null ? 0 : Common.BasicChannel; set { if (Data is null) return; Common.BasicChannel = value; Refresh(); } }
    public bool RemoteKeyboard { get => Data is not null && Common.RemoteKeyboard; set { if (Data is null) return; Common.RemoteKeyboard = value; Refresh(); } }
    public bool ReceiveProgramChange { get => Data is not null && Common.ReceiveProgramChange; set { if (Data is null) return; Common.ReceiveProgramChange = value; Refresh(); } }
    public bool ReceiveBankSelect { get => Data is not null && Common.ReceiveBankSelect; set { if (Data is null) return; Common.ReceiveBankSelect = value; Refresh(); } }
    public bool TransmitProgramChange { get => Data is not null && Control.TransmitProgramChange; set { if (Data is null) return; Control.TransmitProgramChange = value; Refresh(); } }
    public bool TransmitBankSelect { get => Data is not null && Control.TransmitBankSelect; set { if (Data is null) return; Control.TransmitBankSelect = value; Refresh(); } }
    public int ControlSourceSelect { get => Data is null ? 0 : Common.ControlSourceSelect; set { if (Data is null) return; Common.ControlSourceSelect = value; Refresh(); } }
    public IReadOnlyList<Choice> ControlSourceSelectChoices { get; private set; } = [];
    public IReadOnlyList<SystemControllerRow> ControlSources { get; private set; } = [];

    // ---------------- master EQ / comp / effects ----------------

    public MasterEq? MasterEq => Data?.MasterEq;
    public bool EqSwitch { get => Data is not null && Data.MasterEq.Switch; set { if (Data is null) return; Data!.MasterEq.Switch = value; EqVersion++; Refresh(); } }
    public int EqInputGain { get => Data is null ? 0 : Data.MasterEq.InputGain; set { if (Data is null) return; Data!.MasterEq.InputGain = value; EqVersion++; Refresh(); } }
    public string EqInputGainLabel => EqInputGain > 0 ? $"+{EqInputGain} dB" : $"{EqInputGain} dB";
    public IReadOnlyList<MasterEqBandViewModel> EqBands { get; private set; } = [];

    /// <summary>Bumped on every EQ change so the curve redraws.</summary>
    [ObservableProperty]
    public partial int EqVersion { get; set; }

    public bool CompSwitch { get => Data is not null && Data.MasterComp.Switch; set { if (Data is null) return; Data!.MasterComp.Switch = value; Refresh(); } }
    public static IReadOnlyList<string> SplitOptions { get; } = MasterComp.SplitFrequencies.Select(FormatHz).ToList();
    public int SplitLow { get => Data is null ? 0 : Data.MasterComp.SplitLow; set { if (Data is null) return; Data!.MasterComp.SplitLow = value; Refresh(); } }
    public int SplitHigh { get => Data is null ? 0 : Data.MasterComp.SplitHigh; set { if (Data is null) return; Data!.MasterComp.SplitHigh = value; Refresh(); } }
    public IReadOnlyList<CompBandViewModel> CompBands { get; private set; } = [];

    public EffectEditorViewModel? Chorus { get; private set; }
    public EffectEditorViewModel? Reverb { get; private set; }

    internal static string FormatHz(int f) => f >= 1000 ? $"{f / 1000.0:0.##} kHz" : $"{f} Hz";

    // ---------------- changes, revert, write ----------------

    public int ChangeCount => Data is null || _original is null ? 0 : Data.Blocks.Sum(b =>
    {
        var orig = _original.Block(b.Def.Name).Data;
        var n = 0;
        for (var i = 0; i < orig.Length; i++) if (orig[i] != b.Data[i]) n++;
        return n;
    });

    public bool IsDirty => ChangeCount > 0;
    public string DirtyLabel => ChangeCount == 1 ? Strings.DirtyOne
        : Localization.Format(ChangeCount is >= 2 and <= 4 ? Strings.DirtyFew : Strings.DirtyMany, ChangeCount);

    [RelayCommand]
    private void Revert()
    {
        if (Data is null || _original is null) return;
        SetData(_original.Clone(), _original);
        ConfirmVisible = false;
        Status = Strings.Reverted;
    }

    /// <summary>The confirmation under the header before anything is written.</summary>
    [ObservableProperty]
    public partial bool ConfirmVisible { get; set; }

    public string ConfirmText => Data is null || _original is null ? ""
        : Localization.Format(Strings.SysConfirm, string.Join(", ", Data.ChangedBlocks(_original)));

    [RelayCommand]
    private void Save()
    {
        if (_session() is not { WritesEnabled: true })
        {
            Status = Strings.WritesDisabled;
            return;
        }
        if (IsDirty) ConfirmVisible = true;
    }

    [RelayCommand]
    private void CancelSave() => ConfirmVisible = false;

    [RelayCommand]
    private async Task ConfirmSave()
    {
        ConfirmVisible = false;
        if (Data is null || _original is null || _session() is not { } session) return;
        var snapshot = Data.Clone();
        var changed = snapshot.ChangedBlocks(_original);
        using var op = _status.Begin(Strings.SysSaving);
        try
        {
            Status = Strings.SysSaving;
            var backup = await Task.Run(() => SystemSaver.Save(session, snapshot, changed, (done, total) => op.Report(done, total)));
            _original = snapshot;
            OnPropertyChanged(string.Empty);
            Status = backup is null ? Strings.SysSaved : Localization.Format(Strings.SysSavedWithBackup, backup);
            op.Complete(Strings.SysSaved);
            Log.Info("System", $"written: {string.Join(", ", changed)}");
        }
        catch (Exception ex)
        {
            Log.Error("System", "writing the system settings failed", ex);
            Status = Localization.Format(Strings.SaveFailed, ex.Message);
            op.Fail(Status);
        }
    }
}

/// <summary>One system controller: function (and, for buttons, latch / momentary).</summary>
public sealed partial class SystemControllerRow(string name, IReadOnlyList<string> options, Func<int> get, Action<int> set,
    Func<int>? getMode = null, Action<int>? setMode = null) : ViewModelBase
{
    public string Name { get; } = name;
    public IReadOnlyList<string> Options { get; } = options;
    public int Function { get => get(); set { set(value); OnPropertyChanged(); } }
    public bool HasMode => getMode is not null;
    public static IReadOnlyList<string> ModeOptions { get; } = ["Latch", "Momentary"];
    public int Mode { get => getMode?.Invoke() ?? 0; set { setMode?.Invoke(value); OnPropertyChanged(); } }
}

/// <summary>One band of the master EQ (0 = low, 1–3 = mid, 4 = high).</summary>
public sealed partial class MasterEqBandViewModel(MasterEq eq, int band, Action changed) : ViewModelBase
{
    public string Name { get; } = band switch { 0 => "Low", 4 => "High", _ => $"Mid {band}" };
    public bool HasQ => band is >= 1 and <= 3;
    public static IReadOnlyList<string> FrequencyOptions => PartEqViewModel.FrequencyOptions;
    public static IReadOnlyList<string> QOptions => PartEqViewModel.QOptions;

    public int Gain { get => eq.Gain(band); set { eq.SetGain(band, value); Changed(); } }
    public string GainLabel => Gain > 0 ? $"+{Gain} dB" : $"{Gain} dB";
    public int Frequency { get => eq.Frequency(band); set { eq.SetFrequency(band, value); Changed(); } }
    public int Q { get => HasQ ? eq.MidQ(band) : 0; set { if (HasQ) eq.SetMidQ(band, value); Changed(); } }

    private void Changed()
    {
        OnPropertyChanged(string.Empty);
        changed();
    }
}

/// <summary>One band of the master compressor (0 = low, 1 = mid, 2 = high).</summary>
public sealed partial class CompBandViewModel(MasterComp comp, int band) : ViewModelBase
{
    private CompBand B => comp.Band(band);
    public string Name { get; } = band switch { 0 => "Low", 1 => "Mid", _ => "High" };
    public static IReadOnlyList<string> RatioOptions { get; } = MasterComp.RatioLabels;

    public int Attack { get => B.Attack; set { var b = B; b.Attack = value; OnPropertyChanged(string.Empty); } }
    public string AttackLabel => CompBand.AttackLabel(Attack);
    public int Release { get => B.Release; set { var b = B; b.Release = value; OnPropertyChanged(string.Empty); } }
    public string ReleaseLabel => CompBand.ReleaseLabel(Release);
    public int Threshold { get => B.Threshold; set { var b = B; b.Threshold = value; OnPropertyChanged(string.Empty); } }
    public string ThresholdLabel => $"{Threshold} dB";
    public int Ratio { get => B.Ratio; set { var b = B; b.Ratio = value; OnPropertyChanged(string.Empty); } }
    public int Knee { get => B.Knee; set { var b = B; b.Knee = value; OnPropertyChanged(string.Empty); } }
    public string KneeLabel => $"{Knee} dB";
    public int GainHalfDb { get => B.GainHalfDb; set { var b = B; b.GainHalfDb = value; OnPropertyChanged(string.Empty); } }
    public string GainLabel => $"{(GainHalfDb > 0 ? "+" : "")}{GainHalfDb / 2.0:0.0} dB";
}
