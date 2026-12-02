using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>
/// Editor of one user tone (Detail mode = Zenology's PRO EDIT): sections on the left, one row per parameter with a
/// column per partial. Edits change a copy of the tone; "Play on the AX-Edge" streams them to a Temporary Tone,
/// Save writes the user tone slot (with a safety copy).
/// </summary>
public sealed partial class ToneEditorViewModel : ViewModelBase, IDisposable
{
    private readonly AxEdgeSession? _session;
    private readonly EffectCatalog _catalog;
    private readonly StatusBarViewModel _statusBar;
    private ToneData _saved;
    private ToneAudition? _audition;
    private readonly Dictionary<string, IReadOnlyList<ToneRowViewModel>> _rows = [];

    public ToneEditorViewModel(int number, ToneData tone, AxEdgeSession? session, EffectCatalog catalog, StatusBarViewModel statusBar)
    {
        Number = number;
        Tone = tone;
        _saved = tone.Clone();
        _session = session;
        _catalog = catalog;
        _statusBar = statusBar;
        foreach (var block in tone.Blocks) block.Changed += _ => OnToneChanged();
        Mfx = EffectEditorViewModel.ForMfx("MFX", new MfxBlock(tone.Block("Tone MFX")), catalog,
            new SolidColorBrush(Color.Parse("#FFB86B")));
        Sections = ToneParameters.Sections.Select(s => new ToneSectionItem(s, s == "AX-EDGE" ? Strings.TeSectionAxEdge : s)).ToList();
        SelectedSection = Sections[0];
    }

    public int Number { get; }
    public ToneData Tone { get; }
    public string NumberLabel => $"T{Number:000}";
    public string Title => $"{NumberLabel} {Tone.Name.Trim()} – {Strings.TeTitle}";

    /// <summary>Saved (or edited) on the unit; the main window refreshes the library from it.</summary>
    public event Action<int, ToneData>? Saved;

    public string Name
    {
        get => Tone.Name.TrimEnd();
        set
        {
            Tone.Block("Tone Common").SetAscii(0, AxEdgeMap.NameLength, value ?? "");
            OnPropertyChanged();
            OnPropertyChanged(nameof(Title));
        }
    }

    public IReadOnlyList<string> Categories { get; } = Enumerable.Range(0, 50).Select(ToneCategories.Name).ToList();

    public int Category
    {
        get => Tone.Category;
        set
        {
            if (value < 0) return;
            Tone.Block("Tone Common").Set(AxEdgeMap.NameLength, value, 0, 49);
            OnPropertyChanged();
        }
    }

    // ---------------- sections ----------------

    public IReadOnlyList<ToneSectionItem> Sections { get; }

    [ObservableProperty]
    public partial ToneSectionItem? SelectedSection { get; set; }

    partial void OnSelectedSectionChanged(ToneSectionItem? value)
    {
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(IsMfx));
        OnPropertyChanged(nameof(HasPartialColumns));
        OnPropertyChanged(nameof(PartialHeaders));
        foreach (var row in Rows) row.Refresh();
        if (IsMfx) Mfx.Refresh();
    }

    public bool IsMfx => SelectedSection?.Key == "MFX";

    public EffectEditorViewModel Mfx { get; }

    public IReadOnlyList<ToneRowViewModel> Rows
    {
        get
        {
            if (SelectedSection is not { } section || section.Key == "MFX") return [];
            if (!_rows.TryGetValue(section.Key, out var rows))
                _rows[section.Key] = rows = ToneParameters.InSection(section.Key)
                    .Select(p => new ToneRowViewModel(p, Tone, _catalog)).ToList();
            return rows;
        }
    }

    public bool HasPartialColumns => Rows.Any(r => r.Parameter.PerPartial);

    private static readonly ToneParameter[] PartialSwitches =
        Enumerable.Range(1, 4).Select(n => ToneParameters.All.Single(p => p.Label == $"PARTIAL {n} SW")).ToArray();

    public IReadOnlyList<PartialHeader> PartialHeaders =>
        Enumerable.Range(1, 4).Select(n => new PartialHeader(Localization.Format(Strings.TePartialN, n),
            PartialSwitches[n - 1].Get(Tone) != 0)).ToList();

    // ---------------- changes ----------------

    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "";

    private bool _refreshQueued;

    private void OnToneChanged()
    {
        IsDirty = !Tone.SameContent(_saved);
        if (_refreshQueued) return;
        _refreshQueued = true;
        // one value can move others' display (partial switches → headers); refresh once per burst
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _refreshQueued = false;
            OnPropertyChanged(nameof(PartialHeaders));
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(Category));
            OnPropertyChanged(nameof(Title));
        });
    }

    [RelayCommand]
    private void Revert()
    {
        Tone.CopyFrom(_saved);
        foreach (var rows in _rows.Values)
            foreach (var row in rows) row.Refresh();
        Mfx.Refresh();
        OnPropertyChanged(string.Empty);
        Status = Strings.Reverted;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_session is not { } session) { Status = Strings.NotConnected; return; }
        var snapshot = Tone.Clone();
        var number = Number;
        using var op = _statusBar.Begin(Localization.Format(Strings.Saving, NumberLabel));
        try
        {
            Status = Localization.Format(Strings.Saving, NumberLabel);
            var backup = await Task.Run(() => ToneSaver.Save(session, number, snapshot, (done, total) => op.Report(done, total)));
            _saved = snapshot;
            IsDirty = !Tone.SameContent(_saved);
            Status = backup is null
                ? Localization.Format(Strings.Saved, NumberLabel)
                : Localization.Format(Strings.SavedWithBackup, NumberLabel, backup);
            op.Complete(Localization.Format(Strings.Saved, NumberLabel));
            Saved?.Invoke(number, snapshot.Clone());
        }
        catch (Exception ex)
        {
            Status = Localization.Format(Strings.SaveFailed, ex.Message);
            op.Fail(Status);
        }
    }

    // ---------------- playing the edits on the unit ----------------

    public bool CanAudition => _session is not null;

    [ObservableProperty]
    public partial bool IsAuditioning { get; set; }

    private bool _switching;

    partial void OnIsAuditioningChanged(bool value)
    {
        if (_switching) return;
        _ = value ? StartAuditionAsync() : StopAuditionAsync();
    }

    private async Task StartAuditionAsync()
    {
        if (_session is not { } session) { SetAuditioning(false); return; }
        try
        {
            var audition = await Task.Run(() => new ToneAudition(session, Tone, Number));
            audition.Failed += ex => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                Status = Localization.Format(Strings.LiveSendFailed, ex.Message));
            if (!IsAuditioning) { await Task.Run(audition.Dispose); return; }
            _audition = audition;
            Status = Strings.TeAuditionOn;
        }
        catch (Exception ex)
        {
            Status = Localization.Format(Strings.LiveStartFailed, ex.Message);
            SetAuditioning(false);
        }
    }

    private async Task StopAuditionAsync()
    {
        var audition = _audition;
        _audition = null;
        if (audition is not null) await Task.Run(audition.Dispose);
        Status = "";
    }

    private void SetAuditioning(bool value)
    {
        _switching = true;
        IsAuditioning = value;
        _switching = false;
    }

    public void Dispose()
    {
        var audition = _audition;
        _audition = null;
        if (audition is not null) Task.Run(audition.Dispose);
    }
}

public sealed record ToneSectionItem(string Key, string Label);

public sealed record PartialHeader(string Label, bool IsOn);

/// <summary>One parameter: a label and one value (common) or four (one per partial).</summary>
public sealed class ToneRowViewModel(ToneParameter parameter, ToneData tone, EffectCatalog catalog)
{
    public ToneParameter Parameter { get; } = parameter;
    public string Label => Parameter.Label;

    public IReadOnlyList<ToneValueViewModel> Cells { get; } = Enumerable.Range(1, parameter.PerPartial ? 4 : 1)
        .Select(n => new ToneValueViewModel(parameter, tone, n, catalog)).ToList();

    public void Refresh()
    {
        foreach (var c in Cells) c.Refresh();
    }
}

/// <summary>One value of a parameter: a combo box for lists, otherwise a slider plus a text field ("+12", "C4", "-6.5 dB").</summary>
public sealed class ToneValueViewModel(ToneParameter parameter, ToneData tone, int partial, EffectCatalog catalog) : ViewModelBase
{
    private IReadOnlyList<string>? _options;

    public int Raw
    {
        get => parameter.Get(tone, partial);
        set
        {
            if (value == Raw) return;
            parameter.Set(tone, value, partial);
            Refresh();
        }
    }

    public bool IsList => parameter.Kind is "list" or "cat" or "mfx";
    public bool IsNumber => !IsList;

    public IReadOnlyList<string> Options => _options ??= parameter.Options(catalog) ?? [];

    public int SelectedIndex
    {
        get => Raw - parameter.Min;
        set { if (value >= 0) Raw = value + parameter.Min; }
    }

    public double Minimum => parameter.Min;
    public double Maximum => parameter.Max;

    public double SliderValue
    {
        get => Raw;
        set => Raw = (int)Math.Round(value);
    }

    /// <summary>The value as Zenology shows it; typing a value sets it when it fits the range.</summary>
    public string Text
    {
        get => parameter.Format(Raw, catalog);
        set
        {
            if (parameter.Parse(value, catalog) is { } raw) Raw = raw;
            else OnPropertyChanged();
        }
    }

    public string Tip => $"{parameter.Label} · {parameter.Format(parameter.Min, catalog)} … {parameter.Format(parameter.Max, catalog)}";

    public void Refresh() => OnPropertyChanged(string.Empty);
}
