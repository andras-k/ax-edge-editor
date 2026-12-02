namespace AxEdgeEditor.Core.Model;

public sealed record ToneInfo(int Number, string Name, int Category)
{
    public bool IsInit => Name.StartsWith("INIT", StringComparison.OrdinalIgnoreCase);
}

public sealed class ProgramSlot(int number, ProgramData data, bool isComplete = true)
{
    public int Number { get; } = number;
    public ProgramData Data { get; set; } = data;
    public string Name => Data.Name;

    /// <summary>
    /// False while only part of the program is known (the library summary: name and the parts' tones/zones);
    /// the other blocks are zeros. The editor always reads a program fresh from the unit before editing it.
    /// </summary>
    public bool IsComplete { get; set; } = isComplete;
}

/// <summary>Everything the editor knows about the unit's user memory.</summary>
public sealed class Library
{
    public required IReadOnlyList<ProgramSlot> Programs { get; init; }
    public required IReadOnlyList<ToneInfo> Tones { get; set; }

    /// <summary>Preset tones 1–1296 (names come from docs/preset-tones.json); empty when unknown.</summary>
    public IReadOnlyList<ToneInfo> PresetTones { get; set; } = [];

    public ToneInfo? PresetTone(int number) =>
        number >= 1 && number <= PresetTones.Count && PresetTones[number - 1].Number == number
            ? PresetTones[number - 1]
            : PresetTones.FirstOrDefault(t => t.Number == number);
    /// <summary>Tones of the installed expansions (read from the unit by the app); empty when unknown.</summary>
    public ExpansionToneList ExpansionTones { get; set; } = ExpansionToneList.Empty;

    public string Source { get; set; } = "";
    public string? Firmware { get; init; }

    public ToneInfo? UserTone(int number) =>
        number >= 1 && number <= Tones.Count ? Tones[number - 1] : null;

    public string ToneDisplayName(ToneRef tone) =>
        tone.UserToneNumber is { } n
            ? UserTone(n)?.Name ?? $"User Tone {n}"
            : tone.PresetToneNumber is { } p ? PresetTone(p)?.Name ?? $"Preset {p:0000}"
            : ExpansionTones.Find(tone)?.Tone.Name ?? tone.ToString();

    /// <summary>Program numbers (1-based) that use User Tone <paramref name="toneNumber"/> in one of their parts or the vocoder carrier.</summary>
    public IReadOnlyList<int> ProgramsUsingTone(int toneNumber) =>
        Programs.Where(p => p.Data.AllParts.Any(part => part.Tone.UserToneNumber == toneNumber))
            .Select(p => p.Number).ToList();
}
