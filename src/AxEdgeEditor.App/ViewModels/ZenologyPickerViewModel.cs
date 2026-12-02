using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Files;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>One tone of a Zenology file in the picker: decoded once, or the reason it can't be used.</summary>
public sealed class ZenologyToneRow
{
    public ZenologyToneRow(ZenologyTone tone)
    {
        Source = tone;
        try { Data = tone.ToToneData(); }
        catch (InvalidDataException ex) { Error = ex.Message; }
    }

    public ZenologyTone Source { get; }
    public ToneData? Data { get; }
    public string? Error { get; }
    public bool IsValid => Data is not null;
    public string NumberLabel => $"{Source.Number:000}";
    public string Name => Source.Name.Trim();
    public string Category => Data is { } d ? ToneCategories.Name(d.Category) : Strings.ZpUnreadable;
    public double Opacity => IsValid ? 1 : 0.45;
}

/// <summary>Picks one tone of a Zenology bank (.bin) or export (.svz) to load into the tone editor.</summary>
public sealed partial class ZenologyPickerViewModel : ViewModelBase
{
    private readonly IReadOnlyList<ZenologyToneRow> _all;

    public ZenologyPickerViewModel(string fileName, IReadOnlyList<ZenologyTone> tones, string target)
    {
        FileName = fileName;
        Target = target;
        _all = tones.Select(t => new ZenologyToneRow(t)).ToList();
        Tones = _all;
        SelectedTone = _all.FirstOrDefault(t => t.IsValid);
    }

    public string FileName { get; }
    public string Target { get; }
    public string Title => Localization.Format(Strings.ZpTitle, FileName);
    public string Hint => Localization.Format(Strings.ZpHint, Target);

    [ObservableProperty]
    public partial IReadOnlyList<ZenologyToneRow> Tones { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAccept))]
    public partial ZenologyToneRow? SelectedTone { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    partial void OnSearchChanged(string value)
    {
        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Tones = _all.Where(t => words.All(w => t.Name.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                                               t.Category.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        if (SelectedTone is null || !Tones.Contains(SelectedTone)) SelectedTone = Tones.FirstOrDefault(t => t.IsValid);
    }

    public bool CanAccept => SelectedTone?.IsValid == true;

    /// <summary>The selected tone when it can be used, otherwise null.</summary>
    public ZenologyToneRow? Result => CanAccept ? SelectedTone : null;

    public string Status => SelectedTone is { Error: { } error } ? Localization.Format(Strings.ZpCannotUse, error) : "";

    partial void OnSelectedToneChanged(ZenologyToneRow? value) => OnPropertyChanged(nameof(Status));
}
