using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>Tab "EQ": one 3-band EQ per part.</summary>
public sealed class EqViewModel(ProgramData program, IReadOnlyList<PartViewModel> parts) : ViewModelBase
{
    public IReadOnlyList<PartEqViewModel> Parts { get; } =
        parts.Select((p, i) => new PartEqViewModel(p, program.Eq[i])).ToList();

    public void Refresh()
    {
        foreach (var p in Parts) p.Refresh();
    }
}

public sealed partial class PartEqViewModel(PartViewModel part, PartEq eq) : ViewModelBase
{
    public PartViewModel Part { get; } = part;
    public PartEq Eq { get; } = eq;
    public IBrush Brush => Part.Brush;
    public string Title => $"Part {Part.Number} · {Part.ToneName}";

    public static IReadOnlyList<string> FrequencyOptions { get; } =
        PartEq.Frequencies.Select(f => f >= 1000 ? $"{f / 1000.0:0.##} kHz" : $"{f} Hz").ToList();

    public static IReadOnlyList<string> QOptions { get; } = PartEq.QValues.Select(q => $"Q {q:0.0}").ToList();

    public bool Switch { get => Eq.Switch; set { Eq.Switch = value; Changed(); } }
    public int InputGain { get => Eq.InputGain; set { Eq.InputGain = value; Changed(); } }
    public int LowGain { get => Eq.LowGain; set { Eq.LowGain = value; Changed(); } }
    public int MidGain { get => Eq.MidGain; set { Eq.MidGain = value; Changed(); } }
    public int HighGain { get => Eq.HighGain; set { Eq.HighGain = value; Changed(); } }
    public int LowFrequency { get => Eq.LowFrequency; set { Eq.LowFrequency = value; Changed(); } }
    public int MidFrequency { get => Eq.MidFrequency; set { Eq.MidFrequency = value; Changed(); } }
    public int HighFrequency { get => Eq.HighFrequency; set { Eq.HighFrequency = value; Changed(); } }
    public int MidQ { get => Eq.MidQ; set { Eq.MidQ = value; Changed(); } }

    public string InputGainLabel => Db(InputGain);
    public string LowGainLabel => Db(LowGain);
    public string MidGainLabel => Db(MidGain);
    public string HighGainLabel => Db(HighGain);

    private static string Db(int v) => v > 0 ? $"+{v} dB" : $"{v} dB";

    /// <summary>Bumped on every change so the curve control redraws.</summary>
    [ObservableProperty]
    public partial int Version { get; set; }

    private void Changed()
    {
        OnPropertyChanged(string.Empty);
        Version++;
    }

    public void Refresh() => Changed();
}
