namespace AxEdgeEditor.Core.Model;

/// <summary>A tone library of the tone browser: where the tones live on the unit.</summary>
public enum ToneLibraryKind
{
    /// <summary>User Tones T001–T256.</summary>
    User,
    /// <summary>Preset Tones P0001–P1296 (names only once read from the unit or docs/preset-tones.json).</summary>
    Preset,
}

/// <summary>One tone in the tone browser.</summary>
public sealed record ToneEntry(ToneLibraryKind Library, int Number, string Name, int Category)
{
    public ToneRef Ref => Library == ToneLibraryKind.User ? ToneRef.User(Number) : ToneRef.Preset(Number);
    public string NumberLabel => Library == ToneLibraryKind.User ? $"T{Number:000}" : $"P{Number:0000}";
    public string CategoryName => ToneCategories.Name(Category);
}

/// <summary>
/// The data behind the tone browser (libraries → categories → tones, with a search), kept free of UI so it can be tested.
/// </summary>
public sealed class ToneBrowserCatalog
{
    public const int CategoryCount = 50;

    private readonly Dictionary<ToneLibraryKind, IReadOnlyList<ToneEntry>> _tones;

    public ToneBrowserCatalog(Library library)
    {
        _tones = new()
        {
            [ToneLibraryKind.User] = library.Tones.Select(t => new ToneEntry(ToneLibraryKind.User, t.Number, t.Name, t.Category)).ToList(),
            [ToneLibraryKind.Preset] = library.PresetTones.Select(t => new ToneEntry(ToneLibraryKind.Preset, t.Number, t.Name, t.Category)).ToList(),
        };
    }

    public IReadOnlyList<ToneEntry> Tones(ToneLibraryKind library) => _tones[library];

    /// <summary>The library and entry of a part's tone; null for a tone the catalog does not know (e.g. preset names not read).</summary>
    public ToneEntry? Find(ToneRef tone) =>
        tone.UserToneNumber is { } u ? _tones[ToneLibraryKind.User].FirstOrDefault(t => t.Number == u)
        : tone.PresetToneNumber is { } p ? _tones[ToneLibraryKind.Preset].FirstOrDefault(t => t.Number == p)
        : null;

    /// <summary>Tones per category 0–49 in a library (index = category).</summary>
    public int[] CategoryCounts(ToneLibraryKind library)
    {
        var counts = new int[CategoryCount];
        foreach (var t in _tones[library])
            if (t.Category >= 0 && t.Category < CategoryCount) counts[t.Category]++;
        return counts;
    }

    /// <summary>
    /// Tones of a library, optionally of one category, matching <paramref name="search"/>: every word must be found in
    /// the name, the number label ("T012", "P0012") or the category name; a plain number matches the tone number.
    /// </summary>
    public IReadOnlyList<ToneEntry> Filter(ToneLibraryKind library, int? category, string? search)
    {
        IEnumerable<ToneEntry> tones = _tones[library];
        if (category is { } c) tones = tones.Where(t => t.Category == c);
        var words = (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length > 0) tones = tones.Where(t => words.All(w => Matches(t, w)));
        return tones.ToList();
    }

    private static bool Matches(ToneEntry tone, string word) =>
        (int.TryParse(word, out var n) && tone.Number == n)
        || tone.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
        || tone.NumberLabel.Equals(word, StringComparison.OrdinalIgnoreCase)
        || tone.CategoryName.Contains(word, StringComparison.OrdinalIgnoreCase);
}
