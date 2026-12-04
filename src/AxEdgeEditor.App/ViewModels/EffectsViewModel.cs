using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>Tab "Effects": signal flow per part and an editor for the selected effect.</summary>
public sealed partial class EffectsViewModel : ViewModelBase
{
    private readonly ProgramData _program;
    private readonly EffectCatalog _catalog;

    /// <param name="carrier">Part 5, the vocoder carrier: its own row with Program MFX 5 below the four parts.</param>
    public EffectsViewModel(ProgramData program, IReadOnlyList<PartViewModel> parts, EffectCatalog catalog, PartViewModel? carrier = null)
    {
        _program = program;
        _catalog = catalog;

        Mfx = program.Mfx.Select((m, i) => EffectEditorViewModel.ForMfx(Localization.Format(Strings.EffPartMfx, i + 1), m, catalog, parts[i].Brush)).ToList();
        CarrierMfx = EffectEditorViewModel.ForMfx(Strings.EffCarrierMfx, program.CarrierMfx, catalog, carrier?.Brush);
        Ifx = EffectEditorViewModel.ForMfx(Strings.EffIfxTitle, program.Ifx, catalog, null);
        Chorus = EffectEditorViewModel.ForChorus(program.Chorus, catalog);
        Reverb = EffectEditorViewModel.ForReverb(program.Reverb, catalog);
        Rows = parts.Select((p, i) => new EffectFlowRow(p, Mfx[i], Ifx)).ToList();
        CarrierRow = carrier is null ? null : new EffectFlowRow(carrier, CarrierMfx, Ifx, Strings.VocCarrierTitle);
        Selected = Mfx[0];
    }

    public IReadOnlyList<EffectFlowRow> Rows { get; }
    /// <summary>The vocoder carrier's path (it only sounds while the vocoder is on).</summary>
    public EffectFlowRow? CarrierRow { get; }
    public IReadOnlyList<EffectEditorViewModel> Mfx { get; }
    public EffectEditorViewModel CarrierMfx { get; }
    public EffectEditorViewModel Ifx { get; }
    public EffectEditorViewModel Chorus { get; }
    public EffectEditorViewModel Reverb { get; }

    /// <summary>Every editor in a fixed order (MFX 1–4, carrier MFX, IFX, Chorus, Reverb).</summary>
    public List<EffectEditorViewModel> All => [.. Mfx, CarrierMfx, Ifx, Chorus, Reverb];

    public bool HasCatalog => _catalog.Mfx.Count > 0;

    [ObservableProperty]
    public partial EffectEditorViewModel Selected { get; set; }

    partial void OnSelectedChanged(EffectEditorViewModel oldValue, EffectEditorViewModel newValue)
    {
        // oldValue is null on the very first selection, despite the non-nullable signature
        if (oldValue is not null) oldValue.IsSelected = false;
        newValue.IsSelected = true;
    }

    [RelayCommand]
    private void Select(EffectEditorViewModel effect) => Selected = effect;

    public void Refresh()
    {
        foreach (var e in All) e.Refresh();
        foreach (var r in Rows) r.Refresh();
        CarrierRow?.Refresh();
    }
}

/// <summary>One part's path through the effects: part → MFX → DRY / IFX → sends.</summary>
public sealed partial class EffectFlowRow(PartViewModel part, EffectEditorViewModel mfx, EffectEditorViewModel ifx, string? caption = null) : ViewModelBase
{
    public PartViewModel Part { get; } = part;
    /// <summary>Small label above the tone name ("Carrier"); null for the four parts.</summary>
    public string? Caption { get; } = caption;
    public EffectEditorViewModel Mfx { get; } = mfx;
    public EffectEditorViewModel Ifx { get; } = ifx;

    public bool FollowToneMfx
    {
        get => Part.Part.FollowToneMfx;
        set { Part.Part.FollowToneMfx = value; OnPropertyChanged(string.Empty); }
    }

    public bool ToIfx
    {
        get => Part.Part.OutputAssign == 1;
        set { Part.Part.OutputAssign = value ? 1 : 0; OnPropertyChanged(string.Empty); }
    }

    public string OutputLabel => ToIfx ? "→ IFX" : "→ DRY";
    public string SendsLabel => $"Cho {Part.ChorusSend} · Rev {Part.ReverbSend}";

    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed partial class EffectParameterViewModel(string name, Func<int> get, Action<int> set, ValueSpec? spec) : ViewModelBase
{
    public string Name { get; } = name;
    public ValueSpec? Spec { get; } = spec;

    /// <summary>Raw value as stored in the unit.</summary>
    public int Value
    {
        get => get();
        set { set(value); OnPropertyChanged(string.Empty); }
    }

    // list parameters → combo box
    public bool IsList => Spec?.IsList == true;
    public bool IsNumber => !IsList;
    public IReadOnlyList<string> Options => Spec?.Options ?? [];

    public int SelectedIndex
    {
        get => Value;
        set { if (value >= 0) Value = value; }
    }

    // numeric parameters → raw up/down + readable value
    public decimal Minimum => Spec?.RawMin ?? -20000;
    public decimal Maximum => Spec?.RawMax ?? 20000;
    public string Display => Spec?.Format(Value) ?? "";
    /// <summary>Show the readable value only when it differs from the raw number (not for plain "1200 msec").</summary>
    public bool HasDisplay => Spec is { Kind: not "list" } s && !(s.Kind == "lin" && s.A == 0 && s.Step == 1);

    /// <summary>Unit next to a plain number ("msec") so the field still says what it is.</summary>
    public string UnitHint => Spec is { Kind: "lin", A: 0, Step: 1, Unit.Length: > 0 } s ? s.Unit : "";

    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed partial class EffectControlViewModel(MfxBlock mfx, int n) : ViewModelBase
{
    public string Name { get; } = Localization.Format(Strings.EffControlN, n);

    public int Source { get => mfx.ControlSource(n); set { mfx.SetControlSource(n, value); OnPropertyChanged(); } }
    public int Sens { get => mfx.ControlSens(n); set { mfx.SetControlSens(n, value); OnPropertyChanged(); } }
    public int Assign { get => mfx.ControlAssign(n); set { mfx.SetControlAssign(n, value); OnPropertyChanged(); } }

    /// <summary>0 OFF, 1–31 CC1–31, 32–94 CC33–95 (CC32 is skipped), 95 BEND, 96 AFT, 97–100 SYS-CTRL1–4.</summary>
    public static IReadOnlyList<string> SourceOptions { get; } = new[] { "OFF" }
        .Concat(Enumerable.Range(1, 31).Select(cc => $"CC{cc:00}"))
        .Concat(Enumerable.Range(33, 63).Select(cc => $"CC{cc:00}"))
        .Concat(["BEND", "AFTERTOUCH", "SYS-CTRL1", "SYS-CTRL2", "SYS-CTRL3", "SYS-CTRL4"])
        .ToList();

    public static IReadOnlyList<string> AssignOptions =>
        new[] { "OFF" }.Concat(Enumerable.Range(1, 11).Select(i => Localization.Format(Strings.EffTarget, i))).ToList();

    public void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>Editor for one MFX/IFX, the chorus or the reverb.</summary>
public sealed partial class EffectEditorViewModel : ViewModelBase
{
    private readonly Func<bool> _getSwitch;
    private readonly Action<bool> _setSwitch;
    private readonly Func<int> _getType;
    private readonly Action<int> _setType;
    private readonly Func<int, string> _typeName;
    private readonly Func<int, int, string> _paramName;
    private readonly Func<int, int> _getParam;
    private readonly Action<int, int> _setParam;
    private readonly int _paramCount;

    private EffectEditorViewModel(string title, string kind, IBrush? accent, int typeCount,
        Func<bool> getSwitch, Action<bool> setSwitch, Func<int> getType, Action<int> setType,
        Func<int, string> typeName, Func<int, int, string> paramName,
        Func<int, int> getParam, Action<int, int> setParam, int paramCount)
    {
        Title = title;
        Kind = kind;
        Accent = accent ?? new SolidColorBrush(Color.Parse("#6B7380"));
        _getSwitch = getSwitch; _setSwitch = setSwitch;
        _getType = getType; _setType = setType;
        _typeName = typeName; _paramName = paramName;
        _getParam = getParam; _setParam = setParam;
        _paramCount = paramCount;
        TypeOptions = Enumerable.Range(0, typeCount).Select(t => $"{t:00}  {typeName(t)}").ToList();
    }

    public string Title { get; }
    public string Kind { get; }
    public IBrush Accent { get; }
    public IReadOnlyList<string> TypeOptions { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    private static readonly IBrush BoxBrush = new SolidColorBrush(Color.Parse("#1A1E24"));
    private static readonly IBrush BoxSelectedBrush = new SolidColorBrush(Color.Parse("#232831"));
    private static readonly IBrush BorderNormal = new SolidColorBrush(Color.Parse("#2E333B"));
    public IBrush BoxBackground => IsSelected ? BoxSelectedBrush : BoxBrush;
    public IBrush BoxBorder => IsSelected ? Brushes.White : BorderNormal;

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(BoxBackground));
        OnPropertyChanged(nameof(BoxBorder));
    }

    public bool Switch
    {
        get => _getSwitch();
        set { _setSwitch(value); OnPropertyChanged(string.Empty); }
    }

    public int Type
    {
        get => _getType();
        set
        {
            if (value < 0 || value == _getType()) return;
            _setType(value);
            RebuildParameters();
            OnPropertyChanged(string.Empty);
        }
    }

    public string TypeName => _typeName(Type);
    public string Summary => Switch ? TypeName : Localization.Format(Strings.EffOffSuffix, TypeName);

    // ---- optional parts (MFX: sends + controls, chorus/reverb: level) ----
    public bool HasSends => GetChorusSend is not null;
    public bool HasLevel => GetLevel is not null;
    public bool HasControls => Controls.Count > 0;

    internal Func<int>? GetChorusSend, GetReverbSend, GetLevel;
    internal Action<int>? SetChorusSend, SetReverbSend, SetLevel;

    public int ChorusSend { get => GetChorusSend?.Invoke() ?? 0; set { SetChorusSend?.Invoke(value); OnPropertyChanged(); } }
    public int ReverbSend { get => GetReverbSend?.Invoke() ?? 0; set { SetReverbSend?.Invoke(value); OnPropertyChanged(); } }
    public int Level { get => GetLevel?.Invoke() ?? 0; set { SetLevel?.Invoke(value); OnPropertyChanged(); } }

    public IReadOnlyList<EffectControlViewModel> Controls { get; private init; } = [];

    private readonly ObservableCollection<EffectParameterViewModel> _parameters = [];
    private bool _built;

    /// <summary>Built on first use, so the catalog set in the factory's initializer is already in place.</summary>
    public ObservableCollection<EffectParameterViewModel> Parameters
    {
        get
        {
            if (!_built) RebuildParameters();
            return _parameters;
        }
    }

    /// <summary>How many parameters the current type uses (from the catalog); all of them when unknown.</summary>
    internal Func<int, int?> KnownCount = _ => null;

    /// <summary>Value format of parameter n of a type (from the catalog).</summary>
    internal Func<int, int, ValueSpec?> SpecFor = (_, _) => null;

    public bool HasNoParameters => Parameters.Count == 0;

    private void RebuildParameters()
    {
        _built = true;
        var Parameters = _parameters;
        Parameters.Clear();
        var type = _getType();
        var count = Math.Min(KnownCount(type) ?? _paramCount, _paramCount);
        for (var n = 1; n <= count; n++)
        {
            var i = n;
            Parameters.Add(new EffectParameterViewModel(_paramName(type, i), () => _getParam(i), v => _setParam(i, v), SpecFor(type, i)));
        }
    }

    public void Refresh()
    {
        RebuildParameters();
        foreach (var c in Controls) c.Refresh();
        OnPropertyChanged(string.Empty);
    }

    public static EffectEditorViewModel ForMfx(string title, MfxBlock m, EffectCatalog cat, IBrush? accent) =>
        new(title, "MFX", accent, MfxBlock.TypeCount,
            () => m.Switch, v => m.Switch = v, () => m.Type, v => m.Type = v,
            cat.MfxName, (t, n) => EffectCatalog.ParameterName(cat.Mfx, t, n),
            m.Parameter, m.SetParameter, MfxBlock.ParameterCount)
        {
            KnownCount = t => EffectCatalog.KnownParameterCount(cat.Mfx, t),
            SpecFor = (t, n) => EffectCatalog.ValueSpecFor(cat.Mfx, t, n),
            GetChorusSend = () => m.ChorusSend, SetChorusSend = v => m.ChorusSend = v,
            GetReverbSend = () => m.ReverbSend, SetReverbSend = v => m.ReverbSend = v,
            Controls = Enumerable.Range(1, 4).Select(n => new EffectControlViewModel(m, n)).ToList(),
        };

    public static EffectEditorViewModel ForChorus(ChorusBlock c, EffectCatalog cat) =>
        new("Chorus", "Chorus", new SolidColorBrush(Color.Parse("#7FB6FF")), ChorusBlock.TypeCount,
            () => c.Switch, v => c.Switch = v, () => c.Type, v => c.Type = v,
            cat.ChorusName, (t, n) => EffectCatalog.ParameterName(cat.Chorus, t, n),
            c.Parameter, c.SetParameter, ChorusBlock.ParameterCount)
        {
            KnownCount = t => EffectCatalog.KnownParameterCount(cat.Chorus, t),
            SpecFor = (t, n) => EffectCatalog.ValueSpecFor(cat.Chorus, t, n),
            GetLevel = () => c.Level, SetLevel = v => c.Level = v,
            GetReverbSend = () => c.ReverbSend, SetReverbSend = v => c.ReverbSend = v,
        };

    public static EffectEditorViewModel ForReverb(ReverbBlock r, EffectCatalog cat) =>
        new("Reverb", "Reverb", new SolidColorBrush(Color.Parse("#C9A3FF")), ReverbBlock.TypeCount,
            () => r.Switch, v => r.Switch = v, () => r.Type, v => r.Type = v,
            cat.ReverbName, (t, n) => EffectCatalog.ParameterName(cat.Reverb, t, n),
            r.Parameter, r.SetParameter, ReverbBlock.ParameterCount)
        {
            KnownCount = t => EffectCatalog.KnownParameterCount(cat.Reverb, t),
            SpecFor = (t, n) => EffectCatalog.ValueSpecFor(cat.Reverb, t, n),
            GetLevel = () => r.Level, SetLevel = v => r.Level = v,
        };
}
