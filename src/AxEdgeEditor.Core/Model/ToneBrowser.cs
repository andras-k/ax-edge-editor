namespace AxEdgeEditor.Core.Model;

/// <summary>A tone library of the tone browser: where the tones live on the unit.</summary>
public enum ToneLibraryKind
{
    /// <summary>User Tones T001–T256.</summary>
    User,
    /// <summary>Preset Tones P0001–P1296 (names only once read from the unit or docs/preset-tones.json).</summary>
    Preset,
    /// <summary>The tones of one installed expansion (EXZ), read from the unit.</summary>
    Expansion,
}

/// <summary>Which library: the kind, and for an expansion its ID ("EXZ009").</summary>
public readonly record struct ToneLibraryId(ToneLibraryKind Kind, string? Expansion = null)
{
    public static implicit operator ToneLibraryId(ToneLibraryKind kind) => new(kind);
    public static ToneLibraryId OfExpansion(string id) => new(ToneLibraryKind.Expansion, id);
}

/// <summary>One tone in the tone browser. <paramref name="Tone"/> is given for expansion tones.</summary>
public sealed record ToneEntry(ToneLibraryKind Library, int Number, string Name, int Category, ToneRef? Tone = null, string? Expansion = null)
{
    public ToneLibraryId LibraryId => new(Library, Expansion);

    public ToneRef Ref => Tone ?? (Library == ToneLibraryKind.User ? ToneRef.User(Number) : ToneRef.Preset(Number));

    public string NumberLabel => Library switch
    {
        ToneLibraryKind.User => $"T{Number:000}",
        ToneLibraryKind.Preset => $"P{Number:0000}",
        _ => $"E{Number:000}",
    };

    public string CategoryName => ToneCategories.Name(Category);
}

/// <summary>
/// The data behind the tone browser (libraries → categories → tones, with a search), kept free of UI so it can be tested.
/// </summary>
public sealed class ToneBrowserCatalog
{
    public const int CategoryCount = 50;

    private readonly Dictionary<ToneLibraryId, IReadOnlyList<ToneEntry>> _tones;

    public ToneBrowserCatalog(Library library)
    {
        _tones = new()
        {
            [ToneLibraryKind.User] = library.Tones.Select(t => new ToneEntry(ToneLibraryKind.User, t.Number, t.Name, t.Category)).ToList(),
            [ToneLibraryKind.Preset] = library.PresetTones.Select(t => new ToneEntry(ToneLibraryKind.Preset, t.Number, t.Name, t.Category)).ToList(),
        };
        Expansions = library.ExpansionTones.Banks.Where(b => b.Tones.Count > 0).ToList();
        foreach (var bank in Expansions)
            _tones[ToneLibraryId.OfExpansion(bank.Id)] = bank.Tones
                .Select(t => new ToneEntry(ToneLibraryKind.Expansion, t.Number, t.Name, t.Category, t.Tone, bank.Id)).ToList();
    }

    /// <summary>The installed expansions that have tones, in slot order.</summary>
    public IReadOnlyList<ExpansionToneBank> Expansions { get; }

    public IReadOnlyList<ToneEntry> Tones(ToneLibraryId library) => _tones.GetValueOrDefault(library) ?? [];

    /// <summary>The library and entry of a part's tone; null for a tone the catalog does not know (e.g. preset names not read).</summary>
    public ToneEntry? Find(ToneRef tone) =>
        tone.UserToneNumber is { } u ? Tones(ToneLibraryKind.User).FirstOrDefault(t => t.Number == u)
        : tone.PresetToneNumber is { } p ? Tones(ToneLibraryKind.Preset).FirstOrDefault(t => t.Number == p)
        : _tones.Values.SelectMany(l => l).FirstOrDefault(t => t.Library == ToneLibraryKind.Expansion && t.Ref == tone);

    /// <summary>Tones per category 0–49 in a library (index = category).</summary>
    public int[] CategoryCounts(ToneLibraryId library)
    {
        var counts = new int[CategoryCount];
        foreach (var t in Tones(library))
            if (t.Category >= 0 && t.Category < CategoryCount) counts[t.Category]++;
        return counts;
    }

    /// <summary>
    /// Tones of a library, optionally of one category, matching <paramref name="search"/>: every word must be found in
    /// the name, the number label ("T012", "P0012") or the category name; a plain number matches the tone number.
    /// </summary>
    public IReadOnlyList<ToneEntry> Filter(ToneLibraryId library, int? category, string? search)
    {
        IEnumerable<ToneEntry> tones = Tones(library);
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
