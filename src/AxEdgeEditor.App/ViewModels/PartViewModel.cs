using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>One tone in the part's tone picker; <see cref="Group"/> is "user" or "cat:NN" (preset category).</summary>
public sealed record ToneOption(ToneRef Ref, string Label, string Group)
{
    public override string ToString() => Label;
}

/// <summary>Filter of the tone picker: all tones, user tones, or one preset category.</summary>
public sealed record ToneGroup(string Key, int Count, int Category = -1)
{
    /// <summary>Computed on read, so it follows the UI language.</summary>
    public string Label => Key switch
    {
        "all" => Localization.Format(Strings.ToneGroupAll, Count),
        "user" => Localization.Format(Strings.ToneGroupUser, Count),
        _ => $"Preset · {ToneCategories.Name(Category)} ({Count})",
    };

    public override string ToString() => Label;
}

/// <summary>One of the 4 parts of the edited program: [Program Tone n] + [Program Zone n].</summary>
public sealed partial class PartViewModel : ViewModelBase
{
    private readonly Library _library;

    public PartViewModel(ProgramPart part, Library library, IReadOnlyList<ToneOption> toneOptions, IReadOnlyList<ToneGroup> toneGroups)
    {
        Part = part;
        _library = library;
        ToneOptions = toneOptions;
        ToneGroups = toneGroups;
        SelectedToneGroup = GroupOfCurrentTone();
        Color = PartColors.For(part.Number);
        Brush = new SolidColorBrush(Color);
    }

    public ProgramPart Part { get; }
    public int Number => Part.Number;
    /// <summary>Part 5 is the vocoder's carrier, not a keyboard part.</summary>
    public bool IsCarrier => Part.Number == ProgramData.CarrierPartNumber;
    public string Title => IsCarrier ? Strings.VocCarrierTitle : $"Part {Number}";
    public Color Color { get; }
    public IBrush Brush { get; }
    /// <summary>Every selectable tone (user + preset); the picker shows <see cref="FilteredToneOptions"/>.</summary>
    public IReadOnlyList<ToneOption> ToneOptions { get; }
    public IReadOnlyList<ToneGroup> ToneGroups { get; }

    [ObservableProperty]
    public partial ToneGroup? SelectedToneGroup { get; set; }

    partial void OnSelectedToneGroupChanged(ToneGroup? value)
    {
        _filteredToneOptions = null;
        OnPropertyChanged(nameof(FilteredToneOptions));
        OnPropertyChanged(nameof(SelectedTone));
    }

    private IReadOnlyList<ToneOption>? _filteredToneOptions;

    /// <summary>
    /// Tones of the chosen group; the current tone stays in the list so the picker never shows it empty.
    /// The list is kept while it still holds the current tone: every edit refreshes all bindings, and a new list
    /// instance would reset the tone ComboBox in the middle of its own selection, so the chosen tone did not take.
    /// </summary>
    public IReadOnlyList<ToneOption> FilteredToneOptions
    {
        get
        {
            if (SelectedToneGroup is not { Key: not "all" } group) return ToneOptions;
            if (_filteredToneOptions is null || _filteredToneOptions.All(o => o.Ref != Part.Tone))
                _filteredToneOptions = ToneOptions.Where(o => o.Group == group.Key || o.Ref == Part.Tone).ToList();
            return _filteredToneOptions;
        }
    }

    private ToneGroup? GroupOfCurrentTone()
    {
        var key = ToneOptions.FirstOrDefault(o => o.Ref == Part.Tone)?.Group;
        return ToneGroups.FirstOrDefault(g => g.Key == key) ?? ToneGroups.FirstOrDefault();
    }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    private static readonly IBrush CardBrush = new SolidColorBrush(Avalonia.Media.Color.Parse("#171A1F"));
    private static readonly IBrush CardSelectedBrush = new SolidColorBrush(Avalonia.Media.Color.Parse("#1E232A"));
    private static readonly IBrush CardBorder = new SolidColorBrush(Avalonia.Media.Color.Parse("#262A31"));

    public IBrush CardBackground => IsSelected ? CardSelectedBrush : CardBrush;
    public IBrush CardBorderBrush => IsSelected ? Brush : CardBorder;

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(CardBackground));
        OnPropertyChanged(nameof(CardBorderBrush));
    }

    // ---- tone ----
    public string ToneName => _library.ToneDisplayName(Part.Tone);
    public string ToneId => Part.Tone.ToString();
    public string ToneKind => Part.Tone.UserToneNumber is not null ? "User Tone"
        : Part.Tone.PresetToneNumber is { } p
            ? _library.PresetTone(p) is { } preset ? $"Preset · {ToneCategories.Name(preset.Category)}" : "Preset"
            : "Tone";

    public ToneOption? SelectedTone
    {
        get => ToneOptions.FirstOrDefault(o => o.Ref == Part.Tone);
        set
        {
            if (value is null || value.Ref == Part.Tone) return;
            Part.Tone = value.Ref;
            Refresh();
        }
    }

    // ---- zone ----
    public bool IsOn
    {
        get => Part.KeyboardSwitch;
        set { Part.KeyboardSwitch = value; Refresh(); }
    }

    public string OnLabel => IsOn ? "ON" : "OFF";

    private static readonly IBrush OnBg = new SolidColorBrush(Avalonia.Media.Color.Parse("#1F3A2C"));
    private static readonly IBrush OnFg = new SolidColorBrush(Avalonia.Media.Color.Parse("#7BE0AE"));
    private static readonly IBrush OffBg = new SolidColorBrush(Avalonia.Media.Color.Parse("#2A2F37"));
    private static readonly IBrush OffFg = new SolidColorBrush(Avalonia.Media.Color.Parse("#8A929E"));
    public IBrush OnBadgeBackground => IsOn ? OnBg : OffBg;
    public IBrush OnBadgeForeground => IsOn ? OnFg : OffFg;

    public int KeyLow { get => Part.KeyLow; set { Part.SetKeyRange(value, Part.KeyHigh); Refresh(); } }
    public int KeyHigh { get => Part.KeyHigh; set { Part.SetKeyRange(Part.KeyLow, value); Refresh(); } }
    public int KeyFadeLow { get => Part.KeyFadeLow; set { Part.KeyFadeLow = value; Refresh(); } }
    public int KeyFadeHigh { get => Part.KeyFadeHigh; set { Part.KeyFadeHigh = value; Refresh(); } }
    public int VelocityLow { get => Part.VelocityLow; set { Part.SetVelocityRange(value, Part.VelocityHigh); Refresh(); } }
    public int VelocityHigh { get => Part.VelocityHigh; set { Part.SetVelocityRange(Part.VelocityLow, value); Refresh(); } }

    public string KeyLowText
    {
        get => Notes.Name(KeyLow);
        set { if (Notes.TryParse(value, out var n)) KeyLow = n; else Refresh(); }
    }

    public string KeyHighText
    {
        get => Notes.Name(KeyHigh);
        set { if (Notes.TryParse(value, out var n)) KeyHigh = n; else Refresh(); }
    }

    public string RangeLabel => $"{Notes.Name(KeyLow)} – {Notes.Name(KeyHigh)}";
    public string VelocityLabel => $"{VelocityLow}–{VelocityHigh}";

    public bool ArpeggioSwitch { get => Part.ArpeggioSwitch; set { Part.ArpeggioSwitch = value; Refresh(); } }

    /// <summary>Sets both ends in one go (used while dragging a bar).</summary>
    public void SetKeyRange(int low, int high) { Part.SetKeyRange(low, high); Refresh(); }
    public void SetVelocityRange(int low, int high) { Part.SetVelocityRange(low, high); Refresh(); }

    // ---- mix & tuning ----
    public int Level { get => Part.Level; set { Part.Level = value; Refresh(); } }
    public int Pan { get => Part.Pan; set { Part.Pan = value; Refresh(); } }
    public int OctaveShift { get => Part.OctaveShift; set { Part.OctaveShift = value; Refresh(); } }
    public int CoarseTune { get => Part.CoarseTune; set { Part.CoarseTune = value; Refresh(); } }
    public int FineTune { get => Part.FineTune; set { Part.FineTune = value; Refresh(); } }
    public int ChorusSend { get => Part.ChorusSend; set { Part.ChorusSend = value; Refresh(); } }
    public int ReverbSend { get => Part.ReverbSend; set { Part.ReverbSend = value; Refresh(); } }

    public string PanLabel => Pan == 0 ? "C" : Pan < 0 ? $"L{-Pan}" : $"R{Pan}";
    public string OctaveLabel => OctaveShift > 0 ? $"+{OctaveShift}" : OctaveShift.ToString();

    // ---- playing ----
    public static IReadOnlyList<string> MonoPolyOptions { get; } = ["Mono", "Poly", "Tone"];
    public static IReadOnlyList<string> OffOnToneOptions { get; } = ["Off", "On", "Tone"];
    public static IReadOnlyList<string> BendRangeOptions =>
        Enumerable.Range(0, 25).Select(i => Localization.Format(Strings.BendSemitones, i)).Append("Tone").ToList();

    public int MonoPoly { get => Part.MonoPoly; set { Part.MonoPoly = value; Refresh(); } }
    public int Legato { get => Part.Legato; set { Part.Legato = value; Refresh(); } }
    public int PortamentoSwitch { get => Part.PortamentoSwitch; set { Part.PortamentoSwitch = value; Refresh(); } }
    public int Unison { get => Part.Unison; set { Part.Unison = value; Refresh(); } }
    public int BendRange { get => Part.BendRange; set { Part.BendRange = value; Refresh(); } }

    /// <summary>Re-reads everything from the model (after an edit, revert or reload).</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}
