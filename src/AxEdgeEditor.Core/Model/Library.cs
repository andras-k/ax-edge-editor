namespace AxEdgeEditor.Core.Model;

public sealed record ToneInfo(int Number, string Name, int Category)
{
    public bool IsInit => Name.StartsWith("INIT", StringComparison.OrdinalIgnoreCase);
}

public sealed class ProgramSlot(int number, ProgramData data)
{
    public int Number { get; } = number;
    public ProgramData Data { get; set; } = data;
    public string Name => Data.Name;
}

/// <summary>Everything the editor knows about the unit's user memory.</summary>
public sealed class Library
{
    public required IReadOnlyList<ProgramSlot> Programs { get; init; }
    public required IReadOnlyList<ToneInfo> Tones { get; init; }

    /// <summary>Preset tones 1–1296 (names come from docs/preset-tones.json); empty when unknown.</summary>
    public IReadOnlyList<ToneInfo> PresetTones { get; set; } = [];

    public ToneInfo? PresetTone(int number) =>
        number >= 1 && number <= PresetTones.Count && PresetTones[number - 1].Number == number
            ? PresetTones[number - 1]
            : PresetTones.FirstOrDefault(t => t.Number == number);
    public string Source { get; init; } = "";
    public string? Firmware { get; init; }

    public ToneInfo? UserTone(int number) =>
        number >= 1 && number <= Tones.Count ? Tones[number - 1] : null;

    public string ToneDisplayName(ToneRef tone) =>
        tone.UserToneNumber is { } n
            ? UserTone(n)?.Name ?? $"User Tone {n}"
            : tone.PresetToneNumber is { } p ? PresetTone(p)?.Name ?? $"Preset {p:0000}" : tone.ToString();

    /// <summary>Program numbers (1-based) that use User Tone <paramref name="toneNumber"/> in one of their 4 parts.</summary>
    public IReadOnlyList<int> ProgramsUsingTone(int toneNumber) =>
        Programs.Where(p => p.Data.Parts.Any(part => part.Tone.UserToneNumber == toneNumber))
            .Select(p => p.Number).ToList();
}
