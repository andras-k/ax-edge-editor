using System.Text.Json;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// Preset tone names. The unit has no address for them in the SysEx map, so they are read once through the
/// Temporary Program (<c>Probe preset-tones</c>, <see cref="Device.AxEdgeSession.ReadPresetTones"/>) and kept
/// in docs/preset-tones.json: <c>[{"n":1,"name":"AX Classic Lead","cat":34}, …]</c>.
/// </summary>
public static class PresetTones
{
    private sealed record Entry(int n, string name, int cat);

    public static List<ToneInfo> Load(string path) => Parse(File.ReadAllText(path));

    public static List<ToneInfo> Parse(string json) =>
        (JsonSerializer.Deserialize<List<Entry>>(json) ?? [])
            .Select(e => new ToneInfo(e.n, e.name, e.cat))
            .OrderBy(t => t.Number)
            .ToList();
}

/// <summary>Tone Category 0–49 (ZEN-Core list, [Tone Common] 00 10).</summary>
public static class ToneCategories
{
    private static readonly string[] Names =
    [
        "No Assign", "Ac.Piano", "Pop Piano", "E.Grand Piano", "E.Piano 1", "E.Piano 2", "E.Organ", "Pipe Organ",
        "Reed Organ", "Harpsichord", "Clav", "Celesta", "Accordion", "Harmonica", "Bell", "Mallet", "Ac.Guitar",
        "E.Guitar", "Dist.Guitar", "Ac.Bass", "E.Bass", "Synth Bass", "Plucked/Stroke", "Solo Strings",
        "Ensemble Strings", "Orchestral", "Solo Brass", "Ensemble Brass", "Wind", "Flute", "Sax", "Recorder",
        "Vox/Choir", "Scat", "Synth Lead", "Synth Brass", "Synth Pad/Strings", "Synth Bellpad", "Synth PolyKey",
        "FX", "Synth Seq/Pop", "Phrase", "Pulsating", "Beat&Groove", "Hit", "Sound FX", "Drums", "Percussion",
        "Combination", "Vocoder",
    ];

    public static string Name(int category) =>
        category < 0 ? "" : category < Names.Length ? Names[category] : $"Category {category}";
}
