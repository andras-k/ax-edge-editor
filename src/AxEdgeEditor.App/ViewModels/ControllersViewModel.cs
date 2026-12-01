using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>Tab "Controllers": controller functions and the controller × part matrix.</summary>
public sealed partial class ControllersViewModel : ViewModelBase
{
    private readonly ProgramData _program;

    public ControllersViewModel(ProgramData program, IReadOnlyList<PartViewModel> parts)
    {
        _program = program;
        Parts = parts;
        Rows = new ObservableCollection<ControllerRowViewModel>(
            RowNames().Select((name, i) => new ControllerRowViewModel(name, i, parts)));
    }

    /// <summary>Zone controller switches in map order (<see cref="ProgramPart.ControllerNames"/>), in the UI language.</summary>
    internal static IReadOnlyList<string> RowNames() =>
        new[] { Strings.CtrlRibbonPosition, Strings.CtrlRibbonPressure, "Mod bar", Strings.CtrlPedal, "Knob", "Aftertouch", "Volume knob" }
            .Concat(Enumerable.Range(1, 7).Select(b => Localization.Format(Strings.CtrlButton, b))).ToList();

    public IReadOnlyList<PartViewModel> Parts { get; }
    public ObservableCollection<ControllerRowViewModel> Rows { get; }

    /// <summary>True when the program takes its button functions from the system settings.</summary>
    public bool UsesSystemControllers => _program.Common.ButtonSource == 1 && _program.Common.KnobSource == 1;

    public IReadOnlyList<ControllerFunctionViewModel> Functions => _functions ??= BuildFunctions();
    private IReadOnlyList<ControllerFunctionViewModel>? _functions;

    private List<ControllerFunctionViewModel> BuildFunctions()
    {
        var c = _program.Common;
        var list = new List<ControllerFunctionViewModel>
        {
            new(Strings.CtrlRibbonPosition, () => c.RibbonPositionFunction, v => c.RibbonPositionFunction = v, ControllerFunctions.RibbonPosition, () => c.RibbonSource, v => c.RibbonSource = v, null),
            new(Strings.CtrlRibbonPressure, () => c.RibbonPressureFunction, v => c.RibbonPressureFunction = v, ControllerFunctions.Continuous, () => c.RibbonSource, v => c.RibbonSource = v, null),
            new("Mod bar", () => c.ModBarFunction, v => c.ModBarFunction = v, ControllerFunctions.Continuous, () => c.ModBarSource, v => c.ModBarSource = v, null),
            new("Knob", () => c.KnobFunction, v => c.KnobFunction = v, ControllerFunctions.Continuous, () => c.KnobSource, v => c.KnobSource = v, null),
            new(Strings.CtrlPedal, () => c.PedalFunction, v => c.PedalFunction = v, ControllerFunctions.Continuous, () => c.PedalSource, v => c.PedalSource = v, null),
        };
        for (var b = 1; b <= 7; b++)
        {
            var button = b;
            list.Add(new(Localization.Format(Strings.CtrlButton, b), () => c.ButtonFunction(button), v => c.SetButtonFunction(button, v),
                ControllerFunctions.Button, () => c.ButtonSource, v => c.ButtonSource = v,
                () => c.ButtonMode(button)));
        }
        return list;
    }

    public void Refresh()
    {
        foreach (var r in Rows) r.Refresh();
        if (_functions is not null) foreach (var f in _functions) f.Refresh();
        OnPropertyChanged(string.Empty);
    }
}

public sealed partial class ControllerRowViewModel(string name, int index, IReadOnlyList<PartViewModel> parts) : ViewModelBase
{
    public string Name { get; } = name;
    public IReadOnlyList<ControllerCellViewModel> Cells { get; } =
        parts.Select(p => new ControllerCellViewModel(p, index)).ToList();

    public void Refresh()
    {
        foreach (var c in Cells) c.Refresh();
    }
}

public sealed partial class ControllerCellViewModel(PartViewModel part, int index) : ViewModelBase
{
    public IBrush Brush => part.Brush;

    public bool IsEnabled
    {
        get => part.Part.ControllerEnabled(index);
        set { part.Part.SetControllerEnabled(index, value); OnPropertyChanged(); }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsEnabled));
}

public sealed partial class ControllerFunctionViewModel(
    string name,
    System.Func<int> get, System.Action<int> set, IReadOnlyList<string> options,
    System.Func<int> getSource, System.Action<int> setSource,
    System.Func<int>? getMode) : ViewModelBase
{
    public string Name { get; } = name;
    public IReadOnlyList<string> Options { get; } = options;

    public int Function
    {
        get => get();
        set { set(value); OnPropertyChanged(); }
    }

    public bool IsSystem
    {
        get => getSource() == 1;
        set { setSource(value ? 1 : 0); OnPropertyChanged(string.Empty); }
    }

    public string SourceLabel => IsSystem ? Strings.NavSystem : "Program";

    public string Mode => getMode is null ? "" : getMode() == 0 ? "Latch" : "Momentary";

    public void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>
/// Function lists of the controllers (MIDI Implementation: Assignable Button Function 0–115, Ribbon Position 0–99, the
/// others 0–100). 0 = OFF, 1–95 = CC, then the special functions – the ends of the lists checked on the unit's display.
/// </summary>
public static class ControllerFunctions
{
    private static readonly Dictionary<int, string> CcNames = new()
    {
        [1] = "MOD", [2] = "BREATH", [4] = "FOOT", [5] = "PORTA TIME", [6] = "DATA ENTRY", [7] = "VOLUME", [8] = "BALANCE",
        [10] = "PAN", [11] = "EXPRESSION", [16] = "GEN-1", [17] = "GEN-2", [18] = "GEN-3", [19] = "GEN-4", [38] = "DATA ENTRY LSB",
        [64] = "HOLD1", [65] = "PORTA", [66] = "SOSTENUTO", [67] = "SOFT", [68] = "LEGATO", [69] = "HOLD2", [71] = "RESONANCE",
        [72] = "RELEASE", [73] = "ATTACK", [74] = "CUTOFF", [75] = "DECAY", [76] = "VIB RATE", [77] = "VIB DEPTH", [78] = "VIB DELAY",
        [80] = "GEN-5", [81] = "GEN-6", [82] = "GEN-7", [83] = "GEN-8", [84] = "PORTA CTRL", [91] = "REVERB", [92] = "TREMOLO",
        [93] = "CHORUS", [94] = "CELESTE", [95] = "PHASER",
    };

    private static IEnumerable<string> CcList() => Enumerable.Range(1, 95)
        .Select(cc => CcNames.TryGetValue(cc, out var n) ? $"{n} · CC{cc:00}" : $"CC{cc:00}");

    public static IReadOnlyList<string> Button { get; } = new[] { "OFF" }.Concat(CcList()).Concat(
    [
        "AFTERTOUCH", "MONO/POLY", "PROGRAM DOWN", "PROGRAM UP", "OCTAVE DOWN", "OCTAVE UP", "TRANSPOSE DOWN",
        "TRANSPOSE UP", "CHORUS SW", "REVERB SW", "EQ SW", "COMP SW", "IFX SW", "ARP SW", "ARP HOLD", "VOCODER SW",
        "UNISON SW", "BEND MODE", "START/STOP", "TAP TEMPO",
    ]).ToList();

    /// <summary>Mod bar, ribbon pressure, knob, pedal (0–100).</summary>
    public static IReadOnlyList<string> Continuous { get; } = new[] { "OFF" }.Concat(CcList()).Concat(
    [
        "AFTERTOUCH", "BEND DOWN", "BEND UP", "PART FADE1", "PART FADE2",
    ]).ToList();

    /// <summary>Ribbon position (0–99).</summary>
    public static IReadOnlyList<string> RibbonPosition { get; } = new[] { "OFF" }.Concat(CcList()).Concat(
    [
        "AFTERTOUCH", "PITCH BEND", "PART FADE1", "PART FADE2",
    ]).ToList();
}
