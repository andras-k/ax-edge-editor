using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// One editable tone parameter, in the order and with the labels of Zenology's PRO EDIT tone screen
/// (see docs/tone-editor-reference.md). Raw values are the MIDI values of the AX-Edge; how they are shown
/// is described by <see cref="Kind"/>:
/// "num" (display = (raw − Center) × Scale), "list" (raw = index into <see cref="Items"/>), "pan" (L64…63R),
/// "note" (C-1…G9), "cat" (tone category), "mfx" (MFX type, named by the effect catalog).
/// </summary>
public sealed class ToneParameter
{
    [JsonPropertyName("s")] public string Section { get; set; } = "";
    [JsonPropertyName("l")] public string Label { get; set; } = "";
    /// <summary>Block name; for per-partial parameters without the partial number ("Tone Partial").</summary>
    [JsonPropertyName("b")] public string Block { get; set; } = "";
    [JsonPropertyName("o")] public int Offset { get; set; }
    /// <summary>One value per partial in blocks "{Block} 1" … "{Block} 4".</summary>
    [JsonPropertyName("p")] public bool InPartialBlocks { get; set; }
    /// <summary>One value per partial in the same block, <see cref="Stride"/> bytes apart (Tone PMT); 0 = not per partial this way.</summary>
    [JsonPropertyName("st")] public int Stride { get; set; }
    [JsonPropertyName("min")] public int Min { get; set; }
    [JsonPropertyName("max")] public int Max { get; set; } = 127;
    /// <summary>Number of 4-bit nibbles ("#" fields); 0 = one byte.</summary>
    [JsonPropertyName("n")] public int Nibbles { get; set; }
    [JsonPropertyName("k")] public string Kind { get; set; } = "num";
    [JsonPropertyName("c")] public int Center { get; set; }
    [JsonPropertyName("sc")] public double Scale { get; set; } = 1;
    [JsonPropertyName("d")] public int Decimals { get; set; }
    [JsonPropertyName("u")] public string Unit { get; set; } = "";
    [JsonPropertyName("items")] public List<string>? Items { get; set; }

    /// <summary>The parameter has a value for each of the 4 partials.</summary>
    public bool PerPartial => InPartialBlocks || Stride > 0;

    /// <summary>Block that holds the value for <paramref name="partial"/> (1–4; ignored for common parameters).</summary>
    public string BlockFor(int partial) => InPartialBlocks ? $"{Block} {partial}" : Block;

    /// <summary>Offset of the value for <paramref name="partial"/> inside <see cref="BlockFor"/>.</summary>
    public int OffsetFor(int partial) => Offset + Stride * (partial - 1);

    public int Get(ToneData tone, int partial = 1)
    {
        var b = tone.Block(BlockFor(partial));
        var o = OffsetFor(partial);
        return Nibbles > 0 ? b.GetNibbles(o, Nibbles) : b.Get(o);
    }

    public void Set(ToneData tone, int value, int partial = 1)
    {
        var b = tone.Block(BlockFor(partial));
        var o = OffsetFor(partial);
        if (Nibbles > 0) b.SetNibbles(o, Nibbles, value, Min, Max);
        else b.Set(o, value, Min, Max);
    }

    /// <summary>Text for a list-like parameter, or null when the parameter is numeric.</summary>
    public IReadOnlyList<string>? Options(EffectCatalog? effects = null) => Kind switch
    {
        "list" => Items,
        "cat" => Enumerable.Range(Min, Max - Min + 1).Select(ToneCategories.Name).ToList(),
        "mfx" => Enumerable.Range(Min, Max - Min + 1).Select(t => (effects ?? EffectCatalog.Empty).MfxName(t)).ToList(),
        _ => null,
    };

    public string Format(int raw, EffectCatalog? effects = null)
    {
        switch (Kind)
        {
            case "pan":
                var p = raw - 64;
                return p == 0 ? "C" : p < 0 ? $"L{-p}" : $"{p}R";
            case "note":
                return raw is >= 0 and <= 127 ? Notes.Name(raw) : raw.ToString(CultureInfo.InvariantCulture);
            case "num":
                var v = (raw - Center) * Scale;
                var s = v.ToString("F" + Decimals, CultureInfo.InvariantCulture);
                if (Center > 0 && v > 0) s = "+" + s;
                return Unit.Length > 0 ? $"{s} {Unit}" : s;
        }
        var options = Options(effects);
        var i = raw - Min;
        if (options is null || i < 0 || i >= options.Count) return raw.ToString(CultureInfo.InvariantCulture);
        return Unit.Length > 0 ? $"{options[i]} {Unit}" : options[i];
    }

    /// <summary>Reads a typed value back ("+12", "-6.5 dB", "C#4", "L20", a list item); null when it doesn't fit.</summary>
    public int? Parse(string? text, EffectCatalog? effects = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        if (Unit.Length > 0 && text.EndsWith(Unit, StringComparison.OrdinalIgnoreCase)) text = text[..^Unit.Length].Trim();
        int? raw = null;
        switch (Kind)
        {
            case "pan":
                if (text.Equals("C", StringComparison.OrdinalIgnoreCase)) raw = 64;
                else if (text.StartsWith('L') && int.TryParse(text[1..], out var l)) raw = 64 - l;
                else if (text.EndsWith('R') && int.TryParse(text[..^1], out var r)) raw = 64 + r;
                else if (int.TryParse(text, out var n)) raw = 64 + n;
                break;
            case "note":
                if (Notes.TryParse(text, out var note)) raw = note;
                break;
            case "num":
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    raw = (int)Math.Round(d / Scale) + Center;
                break;
            default:
                var options = Options(effects);
                var i = options?.ToList().FindIndex(o => o.Equals(text, StringComparison.OrdinalIgnoreCase)) ?? -1;
                if (i >= 0) raw = Min + i;
                else if (int.TryParse(text, out var k)) raw = k;
                break;
        }
        return raw is { } v && v >= Min && v <= Max ? v : null;
    }
}

/// <summary>The tone parameters the editor shows (embedded ToneParameters.json, generated from Zenology's PRO EDIT screen).</summary>
public static class ToneParameters
{
    /// <summary>Section order of the editor (PRO EDIT order, then MFX and the AX-Edge parameters Zenology doesn't show).</summary>
    public static IReadOnlyList<string> Sections { get; }

    public static IReadOnlyList<ToneParameter> All { get; }

    static ToneParameters()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AxEdgeEditor.Core.ToneParameters.json")
                           ?? throw new InvalidOperationException("ToneParameters.json is not embedded.");
        All = JsonSerializer.Deserialize<List<ToneParameter>>(stream) ?? [];
        Sections = All.Select(p => p.Section).Distinct().ToList();
    }

    public static IEnumerable<ToneParameter> InSection(string section) => All.Where(p => p.Section == section);
}
