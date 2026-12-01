using System;
using System.Collections.Generic;
using System.Linq;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>Tab "Arpeggio": [Program Arpeggio], the program tempo and which parts the arpeggio plays (Zone arp switch).</summary>
public sealed partial class ArpeggioViewModel : ViewModelBase
{
    /// <summary>The chord the preview plays, in the order it is pressed (E, C, G).</summary>
    public static readonly IReadOnlyList<int> PreviewChord = [64, 60, 67];
    public const double PreviewBeats = 8;

    private readonly ProgramData _program;

    public ArpeggioViewModel(ProgramData program, IReadOnlyList<PartViewModel> parts)
    {
        _program = program;
        Parts = parts;
        MotifChoices = new[] { Strings.ArpMotifUp, Strings.ArpMotifDown, Strings.ArpMotifUpDown, Strings.ArpMotifRandom, Strings.ArpMotifNoteOrder }
            .Select((label, i) => new Choice(i, label, i == ArpeggioBlock.MotifNoteOrder ? Strings.ArpMotifNoteOrderTip : null, v => Motif = v, () => Motif))
            .ToList();
        GridChoices = ArpeggioBlock.GridLabels.Select((label, i) => new Choice(i, label, null, v => Grid = v, () => Grid)).ToList();
        ShuffleResolutionChoices = new[] { "1/16", "1/8" }
            .Select((label, i) => new Choice(i, label, null, v => ShuffleResolution = v, () => ShuffleResolution)).ToList();
    }

    private ArpeggioBlock Arp => _program.Arpeggio;

    public IReadOnlyList<PartViewModel> Parts { get; }
    public IReadOnlyList<Choice> MotifChoices { get; }
    public IReadOnlyList<Choice> GridChoices { get; }
    public IReadOnlyList<Choice> ShuffleResolutionChoices { get; }

    public bool Switch { get => Arp.Switch; set { Arp.Switch = value; Refresh(); } }
    public bool Hold { get => Arp.Hold; set { Arp.Hold = value; Refresh(); } }
    public int Motif { get => Arp.Motif; set { Arp.Motif = value; Refresh(); } }
    public int Grid { get => Arp.Grid; set { Arp.Grid = value; Refresh(); } }
    public int Duration { get => Arp.Duration; set { Arp.Duration = value; Refresh(); } }
    public int OctaveRange { get => Arp.OctaveRange; set { Arp.OctaveRange = value; Refresh(); } }
    public int ShuffleRate { get => Arp.ShuffleRate; set { Arp.ShuffleRate = value; Refresh(); } }
    public int ShuffleResolution { get => Arp.ShuffleResolution; set { Arp.ShuffleResolution = value; Refresh(); } }

    public int Tempo { get => _program.Common.Tempo; set { _program.Common.Tempo = value; Refresh(); } }

    /// <summary>REAL (0) = the velocity you play with.</summary>
    public bool VelocityReal
    {
        get => Arp.Velocity == 0;
        set
        {
            if (value == VelocityReal) return;
            Arp.Velocity = value ? 0 : _lastFixedVelocity;
            Refresh();
        }
    }

    private int _lastFixedVelocity = 100;

    public int VelocityValue
    {
        get => Arp.Velocity == 0 ? _lastFixedVelocity : Arp.Velocity;
        set
        {
            _lastFixedVelocity = Math.Clamp(value, 1, 127);
            if (Arp.Velocity != 0) Arp.Velocity = _lastFixedVelocity;
            Refresh();
        }
    }

    public string DurationLabel => $"{Duration} %";
    public string ShuffleLabel => $"{ShuffleRate} %";
    public string OctaveRangeLabel => OctaveRange > 0 ? $"+{OctaveRange}" : $"{OctaveRange}";
    public string VelocityLabel => VelocityReal ? "REAL" : $"{VelocityValue}";

    public int PartsOn => Parts.Count(p => p.ArpeggioSwitch);
    public string PartsSummary => Localization.Format(Strings.ArpPartsCount, PartsOn);

    /// <summary>What the arpeggio would play for the preview chord.</summary>
    public IReadOnlyList<ArpNote> PreviewNotes => Arp.Preview(PreviewChord, PreviewBeats);

    /// <summary>Why the arpeggio isn't heard, if it isn't.</summary>
    public string? PreviewWarning => !Switch ? Strings.ArpPreviewOff : PartsOn == 0 ? Strings.ArpPreviewNoPart : null;
    public bool PreviewActive => PreviewWarning is null;

    /// <summary>Re-reads everything (after an edit here or elsewhere: top-bar tempo, part inspector, revert).</summary>
    public void Refresh()
    {
        if (Arp.Velocity != 0) _lastFixedVelocity = Arp.Velocity;
        OnPropertyChanged(string.Empty);
        foreach (var c in MotifChoices.Concat(GridChoices).Concat(ShuffleResolutionChoices)) c.Refresh();
    }

    /// <summary>One button of a segmented choice.</summary>
    public sealed class Choice(int index, string label, string? tip, Action<int> select, Func<int> current) : ObservableObject
    {
        public int Index { get; } = index;
        public string Label { get; } = label;
        public string? Tip { get; } = tip;

        public bool IsSelected
        {
            get => current() == Index;
            set
            {
                if (value && current() != Index) select(Index);
                else OnPropertyChanged(); // a click on the selected one keeps it selected
            }
        }

        public void Refresh() => OnPropertyChanged(nameof(IsSelected));
    }
}
