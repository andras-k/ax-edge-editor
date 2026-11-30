using System.Globalization;
using System.Text.Json.Serialization;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// How an effect parameter's raw value maps to what the unit displays (from the Parameter Guide, checked against real data).
/// Kinds: "list" (raw = index into <see cref="Items"/>), "lin" (display = A + raw × Step, raw in RawMin…RawMax),
/// "pan" (L64…63R, raw 64 = center), "bal" (D100:0W … D0:100W, raw 0–100).
/// </summary>
public sealed class ValueSpec
{
    [JsonPropertyName("t")] public string Kind { get; set; } = "";
    [JsonPropertyName("items")] public List<string>? Items { get; set; }
    [JsonPropertyName("unit")] public string Unit { get; set; } = "";
    [JsonPropertyName("a")] public double A { get; set; }
    [JsonPropertyName("step")] public double Step { get; set; } = 1;
    [JsonPropertyName("rmin")] public int RMin { get; set; }
    [JsonPropertyName("rmax")] public int RMax { get; set; } = 127;
    [JsonPropertyName("dec")] public int Decimals { get; set; }
    [JsonPropertyName("sign")] public bool Signed { get; set; }

    public bool IsList => Kind == "list" && Items is { Count: > 0 };

    public int RawMin => Kind switch
    {
        "list" => 0,
        "pan" or "bal" => 0,
        _ => RMin,
    };

    public int RawMax => Kind switch
    {
        "list" => (Items?.Count ?? 1) - 1,
        "pan" => 127,
        "bal" => 100,
        _ => RMax,
    };

    /// <summary>Labels for a list parameter (with unit), index = raw value.</summary>
    public IReadOnlyList<string> Options =>
        Items?.Select(i => Unit.Length > 0 && !i.Equals("BYPASS", StringComparison.OrdinalIgnoreCase) ? $"{i} {Unit}" : i).ToList()
        ?? [];

    public string Format(int raw)
    {
        switch (Kind)
        {
            case "list":
                return raw >= 0 && raw < Options.Count ? Options[raw] : raw.ToString(CultureInfo.InvariantCulture);
            case "pan":
                var p = raw - 64;
                return p == 0 ? "C" : p < 0 ? $"L{-p}" : $"{p}R";
            case "bal":
                var w = Math.Clamp(raw, 0, 100);
                return $"D{100 - w}:{w}W";
            case "lin":
                var v = A + raw * Step;
                var s = v.ToString("F" + Decimals, CultureInfo.InvariantCulture);
                if (Signed && v > 0) s = "+" + s;
                return Unit.Length > 0 ? $"{s} {Unit}" : s;
            default:
                return raw.ToString(CultureInfo.InvariantCulture);
        }
    }
}
