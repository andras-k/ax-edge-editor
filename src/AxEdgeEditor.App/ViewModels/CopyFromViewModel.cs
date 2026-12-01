using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>
/// "Copy from another program": a part's sound / zones / EQ / MFX, or program-wide sections (effects, arpeggio,
/// vocoder, controllers), taken over into the open program as ordinary edits – nothing is stored until Save.
/// </summary>
public sealed partial class CopyFromViewModel : ViewModelBase
{
    private readonly ProgramData _target;
    private readonly Library _library;
    private readonly Func<AxEdgeSession?> _session;
    private readonly StatusBarViewModel _status;
    private readonly Action _copied;

    public CopyFromViewModel(int targetNumber, ProgramData target, Library library, Func<AxEdgeSession?> session,
        StatusBarViewModel status, Action copied)
    {
        _target = target;
        _library = library;
        _session = session;
        _status = status;
        _copied = copied;
        Sources = library.Programs.Where(p => p.Number != targetNumber).Select(p => new SourceOption(p.Number, p.Name)).ToList();
        Source = Sources.FirstOrDefault();
    }

    public sealed record SourceOption(int Number, string Name)
    {
        public override string ToString() => $"P{Number:000}  {Name}";
    }

    public IReadOnlyList<SourceOption> Sources { get; }
    public static IReadOnlyList<string> PartOptions { get; } = ["Part 1", "Part 2", "Part 3", "Part 4"];

    [ObservableProperty] public partial SourceOption? Source { get; set; }
    [ObservableProperty] public partial int FromPart { get; set; }   // 0-based index into PartOptions
    [ObservableProperty] public partial int ToPart { get; set; }

    [ObservableProperty] public partial bool ToneAndMix { get; set; }
    [ObservableProperty] public partial bool Zones { get; set; }
    [ObservableProperty] public partial bool Eq { get; set; }
    [ObservableProperty] public partial bool Mfx { get; set; }

    [ObservableProperty] public partial bool Ifx { get; set; }
    [ObservableProperty] public partial bool Chorus { get; set; }
    [ObservableProperty] public partial bool Reverb { get; set; }
    [ObservableProperty] public partial bool Arpeggio { get; set; }
    [ObservableProperty] public partial bool Vocoder { get; set; }
    [ObservableProperty] public partial bool Controllers { get; set; }

    [ObservableProperty] public partial string? Status { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }

    private PartSections PartWhat =>
        (ToneAndMix ? PartSections.ToneAndMix : 0) | (Zones ? PartSections.Zones : 0) | (Eq ? PartSections.Eq : 0) | (Mfx ? PartSections.Mfx : 0);

    private ProgramSections ProgramWhat =>
        (Ifx ? ProgramSections.Ifx : 0) | (Chorus ? ProgramSections.Chorus : 0) | (Reverb ? ProgramSections.Reverb : 0) |
        (Arpeggio ? ProgramSections.Arpeggio : 0) | (Vocoder ? ProgramSections.Vocoder : 0) | (Controllers ? ProgramSections.Controllers : 0);

    [RelayCommand]
    private async Task Copy()
    {
        if (Source is not { } source) return;
        if (PartWhat == PartSections.None && ProgramWhat == ProgramSections.None)
        {
            Status = Strings.CopyNothingChosen;
            return;
        }
        IsBusy = true;
        var label = $"P{source.Number:000}";
        using var op = _status.Begin(Localization.Format(Strings.StLoadingProgram, label));
        try
        {
            // the source fresh from the unit; offline only a program the library knows whole
            var slot = _library.Programs[source.Number - 1];
            ProgramData data;
            if (_session() is { } session) data = await Task.Run(() => session.ReadProgram(source.Number, (d, t) => op.Report(d, t)));
            else if (slot.IsComplete) data = slot.Data.Clone();
            else
            {
                Status = Localization.Format(Strings.CopyNotKnown, label);
                op.Fail(Status);
                return;
            }

            if (PartWhat != PartSections.None) ProgramCopy.CopyPart(data, FromPart + 1, _target, ToPart + 1, PartWhat);
            if (ProgramWhat != ProgramSections.None) ProgramCopy.CopyProgram(data, _target, ProgramWhat);
            _copied();
            Status = Localization.Format(Strings.CopyDone, label, data.Name.Trim());
            op.Complete(Status);
        }
        catch (Exception ex)
        {
            Status = Localization.Format(Strings.ProgramLoadFailed, source.Number, ex.Message);
            op.Fail(Status);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
