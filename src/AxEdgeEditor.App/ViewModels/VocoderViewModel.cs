using System.Collections.Generic;
using System.Linq;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>Tab "Vocoder": [Program Vocoder] plus the carrier (part 5) – its keyboard zone and EQ; the rest of the carrier is in the inspector.</summary>
public sealed class VocoderViewModel : ViewModelBase
{
    private readonly ProgramData _program;

    public VocoderViewModel(ProgramData program, PartViewModel carrier)
    {
        _program = program;
        Carrier = carrier;
        CarrierParts = [carrier];
        CarrierEq = new PartEqViewModel(carrier, program.CarrierEq);
        EnvelopeChoices = new[]
            {
                (Strings.VocEnvSharp, Strings.VocEnvSharpTip),
                (Strings.VocEnvSoft, Strings.VocEnvSoftTip),
                (Strings.VocEnvLong, Strings.VocEnvLongTip),
            }
            .Select((x, i) => new Choice(i, x.Item1, x.Item2, v => Envelope = v, () => Envelope))
            .ToList();
    }

    private VocoderBlock Voc => _program.Vocoder;

    public PartViewModel Carrier { get; }
    /// <summary>For the keyboard-zone control, which draws a list of parts.</summary>
    public IReadOnlyList<PartViewModel> CarrierParts { get; }
    public PartEqViewModel CarrierEq { get; }
    public IReadOnlyList<Choice> EnvelopeChoices { get; }

    public static IReadOnlyList<string> MicHpfOptions { get; } = VocoderBlock.MicHpfFrequencies
        .Select(f => f == 0 ? "BYPASS" : f >= 1000 ? $"{f / 1000.0:0.##} kHz" : $"{f} Hz").ToList();

    public bool Switch { get => Voc.Switch; set { Voc.Switch = value; Refresh(); } }
    public int Level { get => Voc.Level; set { Voc.Level = value; Refresh(); } }
    public int Envelope { get => Voc.Envelope; set { Voc.Envelope = value; Refresh(); } }
    public int CarrierLevel { get => Voc.CarrierLevel; set { Voc.CarrierLevel = value; Refresh(); } }
    public int MicSens { get => Voc.MicSens; set { Voc.MicSens = value; Refresh(); } }
    public int MicMixLevel { get => Voc.MicMixLevel; set { Voc.MicMixLevel = value; Refresh(); } }
    public int MicHpf { get => Voc.MicHpf; set { Voc.MicHpf = value; Refresh(); } }

    public string EnvelopeLabel => EnvelopeChoices[Envelope].Label;
    public string MicHpfLabel => MicHpfOptions[MicHpf];

    /// <summary>Why nothing is heard from the vocoder, if that's the case.</summary>
    public string? Warning => !Switch ? Strings.VocWarnOff
        : !Carrier.IsOn ? Strings.VocWarnCarrierOff
        : Level == 0 || CarrierLevel == 0 ? Strings.VocWarnSilent
        : null;

    public void Refresh()
    {
        OnPropertyChanged(string.Empty);
        foreach (var c in EnvelopeChoices) c.Refresh();
        CarrierEq.Refresh();
    }
}
