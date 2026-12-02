using System.Collections.Generic;
using System.Linq;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>A tone library in the browser's first column.</summary>
public sealed record ToneLibraryRow(ToneLibraryId Id, int Count, string? Title = null)
{
    public ToneLibraryKind Kind => Id.Kind;

    public string Label => Kind switch
    {
        ToneLibraryKind.User => Strings.TbUserTones,
        ToneLibraryKind.Preset => Strings.TbPresetTones,
        _ => Title ?? Id.Expansion ?? "",
    };

    public string Range => Kind switch
    {
        ToneLibraryKind.User => "T001–T256",
        ToneLibraryKind.Preset => "P0001–P1296",
        _ => Localization.Format(Strings.TbExpansionRange, Id.Expansion ?? ""),
    };
}

/// <summary>A category in the browser's second column; <see cref="Category"/> null = all categories.</summary>
public sealed record ToneCategoryRow(int? Category, int Count)
{
    public string Label => Category is { } c ? ToneCategories.Name(c) : Strings.TbAll;
    public bool IsEmpty => Count == 0;
    public double Opacity => IsEmpty ? 0.4 : 1.0;
}

/// <summary>
/// The tone browser (libraries → categories → tones, with a search). It only picks: the caller assigns the result
/// through the part's own setter, so undo and live edit see one ordinary edit.
/// </summary>
public sealed partial class ToneBrowserViewModel : ViewModelBase
{
    // remembered for the next time the browser opens (this run of the app)
    private static ToneLibraryId? _lastLibrary;
    private static int? _lastCategory;
    private static bool _hasLast;

    private readonly ToneBrowserCatalog _catalog;
    private bool _loading;

    public ToneBrowserViewModel(Library library, ToneRef current, string title)
    {
        _catalog = new ToneBrowserCatalog(library);
        Current = current;
        Title = title;
        Libraries =
        [
            new(ToneLibraryKind.User, _catalog.Tones(ToneLibraryKind.User).Count),
            new(ToneLibraryKind.Preset, _catalog.Tones(ToneLibraryKind.Preset).Count),
            .. _catalog.Expansions.Select(b => new ToneLibraryRow(ToneLibraryId.OfExpansion(b.Id), b.Tones.Count, b.Title)),
        ];

        // open where the current tone is, unless it is unknown: then where the browser was left last time
        _loading = true;
        var entry = _catalog.Find(current);
        var id = entry?.LibraryId ?? (current.IsPreset ? ToneLibraryKind.Preset : _hasLast ? _lastLibrary!.Value : ToneLibraryKind.User);
        SelectedLibrary = Libraries.FirstOrDefault(l => l.Id == id) ?? Libraries[0];
        var kind = SelectedLibrary.Id;
        var category = _hasLast && _lastLibrary == kind && (entry is null || _lastCategory is null || _lastCategory == entry.Category)
            ? _lastCategory
            : null;
        SelectedCategory = Categories.FirstOrDefault(c => c.Category == category) ?? Categories[0];
        _loading = false;
        UpdateTones();
        SelectedTone = Tones.FirstOrDefault(t => t.Ref == current);
    }

    /// <summary>The part's tone when the browser opened.</summary>
    public ToneRef Current { get; }
    public string Title { get; }

    public IReadOnlyList<ToneLibraryRow> Libraries { get; }

    [ObservableProperty]
    public partial ToneLibraryRow? SelectedLibrary { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ToneCategoryRow> Categories { get; private set; } = [];

    [ObservableProperty]
    public partial ToneCategoryRow? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<ToneEntry> Tones { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAccept), nameof(SelectionLabel))]
    public partial ToneEntry? SelectedTone { get; set; }

    public bool CanAccept => SelectedTone is not null;

    public string SelectionLabel => SelectedTone is { } t ? $"{t.NumberLabel}  {t.Name}" : "";

    /// <summary>Shown instead of the list when it is empty: no preset names yet, or nothing matches.</summary>
    public string? EmptyMessage => Tones.Count > 0 ? null
        : SelectedLibrary?.Kind == ToneLibraryKind.Preset && SelectedLibrary.Count == 0 ? Strings.TbNoPresets
        : Strings.TbNoMatch;

    public bool IsEmpty => Tones.Count == 0;

    partial void OnSelectedLibraryChanged(ToneLibraryRow? value)
    {
        if (value is null) return;
        var counts = _catalog.CategoryCounts(value.Id);
        var rows = new List<ToneCategoryRow> { new(null, value.Count) };
        rows.AddRange(counts.Select((n, c) => new ToneCategoryRow(c, n)));
        var category = SelectedCategory?.Category;
        Categories = rows;
        SelectedCategory = rows.FirstOrDefault(r => r.Category == category && !r.IsEmpty) ?? rows[0];
        UpdateTones();
    }

    partial void OnSelectedCategoryChanged(ToneCategoryRow? value) => UpdateTones();

    partial void OnSearchChanged(string value) => UpdateTones();

    private void UpdateTones()
    {
        if (_loading || SelectedLibrary is null) return;
        var selected = SelectedTone;
        Tones = _catalog.Filter(SelectedLibrary.Id, SelectedCategory?.Category, Search);
        SelectedTone = selected is not null && Tones.Contains(selected) ? selected : null;
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Forgets where the browser was left (tests).</summary>
    public static void Forget()
    {
        _lastLibrary = null;
        _lastCategory = null;
        _hasLast = false;
    }

    /// <summary>Remembers where the browser was left; called when it closes with a tone picked.</summary>
    public void Remember()
    {
        _lastLibrary = SelectedLibrary?.Id;
        _lastCategory = SelectedCategory?.Category;
        _hasLast = _lastLibrary is not null;
    }
}
