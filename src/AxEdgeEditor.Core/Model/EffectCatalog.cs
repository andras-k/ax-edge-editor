using System.Text.Json;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// Names for effect types and their parameters. The MIDI Implementation only gives numbers;
/// names come from Roland's Parameter Guide and are loaded from effects.json when present.
/// Without it everything is shown by number ("MFX type 40", "Parameter 3").
/// </summary>
public sealed class EffectCatalog
{
    public sealed class TypeInfo
    {
        public string Name { get; set; } = "";
        /// <summary>Parameter names by index (0 = parameter 1). Shorter than the parameter count is fine.</summary>
        public List<string> Parameters { get; set; } = [];

        /// <summary>Value format per parameter (same index as <see cref="Parameters"/>); null = show the raw number.</summary>
        public List<ValueSpec?> Values { get; set; } = [];
    }

    public static ValueSpec? ValueSpecFor(Dictionary<int, TypeInfo> table, int type, int n) =>
        table.TryGetValue(type, out var t) && n - 1 < t.Values.Count ? t.Values[n - 1] : null;

    public Dictionary<int, TypeInfo> Mfx { get; set; } = [];
    public Dictionary<int, TypeInfo> Chorus { get; set; } = [];
    public Dictionary<int, TypeInfo> Reverb { get; set; } = [];

    public static EffectCatalog Empty { get; } = new();

    public static EffectCatalog Load(string path) => File.Exists(path) ? Parse(File.ReadAllText(path)) : new();

    public static EffectCatalog Parse(string json) =>
        JsonSerializer.Deserialize<EffectCatalog>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();

    public string MfxName(int type) => Mfx.TryGetValue(type, out var t) && t.Name.Length > 0 ? t.Name : $"MFX type {type}";
    public string ChorusName(int type) => Chorus.TryGetValue(type, out var t) && t.Name.Length > 0 ? t.Name : $"Chorus type {type}";
    public string ReverbName(int type) => Reverb.TryGetValue(type, out var t) && t.Name.Length > 0 ? t.Name : $"Reverb type {type}";

    public static string ParameterName(Dictionary<int, TypeInfo> table, int type, int n) =>
        table.TryGetValue(type, out var t) && n - 1 < t.Parameters.Count && t.Parameters[n - 1].Length > 0
            ? t.Parameters[n - 1]
            : $"Parameter {n}";

    /// <summary>Number of parameters the type actually uses, when the catalog knows the type (null otherwise).</summary>
    public static int? KnownParameterCount(Dictionary<int, TypeInfo> table, int type) =>
        table.TryGetValue(type, out var t) ? t.Parameters.Count : null;
}
