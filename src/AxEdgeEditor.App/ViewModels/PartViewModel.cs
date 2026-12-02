using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>One of the 4 parts of the edited program: [Program Tone n] + [Program Zone n].</summary>
public sealed partial class PartViewModel : ViewModelBase
{
    private readonly Library _library;

    private readonly System.Action<int>? _editTone;

    /// <param name="editTone">Opens the tone editor for a user tone number (none: no Edit tone button).</param>
    public PartViewModel(ProgramPart part, Library library, System.Action<int>? editTone = null)
    {
        Part = part;
        _library = library;
        _editTone = editTone;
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
    public string ToneId => _library.ExpansionTones.Find(Part.Tone) is { } exp ? $"{exp.Bank.Id} {exp.Tone.Number:000}" : Part.Tone.ToString();
    public string ToneKind => Part.Tone.UserToneNumber is not null ? "User Tone"
        : Part.Tone.PresetToneNumber is { } p
            ? _library.PresetTone(p) is { } preset ? $"Preset · {ToneCategories.Name(preset.Category)}" : "Preset"
            : _library.ExpansionTones.Find(Part.Tone) is { } e
                ? e.Tone.Category >= 0 ? $"{e.Bank.Title} · {ToneCategories.Name(e.Tone.Category)}" : e.Bank.Title
                : "Tone";

    /// <summary>The part's tone; the tone browser assigns its pick here (one edit for undo and live edit).</summary>
    public ToneRef Tone
    {
        get => Part.Tone;
        set
        {
            if (value == Part.Tone) return;
            Part.Tone = value;
            Refresh();
        }
    }

    /// <summary>The part plays a user tone, which the tone editor can open (preset tones are fixed).</summary>
    public bool IsUserTone => Part.Tone.UserToneNumber is not null;

    public bool CanEditTone => _editTone is not null;
    public bool ShowEditTone => CanEditTone && IsUserTone;
    public bool ShowPresetHint => CanEditTone && !IsUserTone;

    /// <summary>Opens the tone editor for the part's user tone.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void EditTone()
    {
        if (Part.Tone.UserToneNumber is { } n) _editTone?.Invoke(n);
    }

    /// <summary>The tone browser for this part, opened on its current tone.</summary>
    public ToneBrowserViewModel CreateToneBrowser() =>
        new(_library, Part.Tone, Localization.Format(Strings.TbTitle, Title));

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
