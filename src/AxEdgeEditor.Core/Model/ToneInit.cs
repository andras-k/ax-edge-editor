using System.Reflection;
using System.Text.Json;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// The initial tone: ZENOLOGY's "INITIAL TONE" (the empty slot of a current ZENOLOGY bank, the same in every bank),
/// named "INIT TONE" like the AX-Edge's own empty slots. Partial 1 is on and plays INT-B wave 1; partials 2–4 are
/// identical to it and switched off. Kept in ToneInit.json, one hex string per block.
/// </summary>
public static class ToneInit
{
    private static readonly Dictionary<string, byte[]> Blocks = Load();

    /// <summary>A fresh copy of the initial tone.</summary>
    public static ToneData Tone() =>
        new(AxEdgeLayout.Tone.Select(d => new BlockData(d, (byte[])Blocks[d.Name].Clone())));

    /// <summary>Puts the whole tone back to the initial tone (its name becomes "INIT TONE"); one change per block.</summary>
    public static void InitTone(ToneData tone)
    {
        foreach (var def in AxEdgeLayout.Tone) tone.Block(def.Name).CopyFrom(Blocks[def.Name]);
    }

    /// <summary>
    /// Puts one partial back to the initial partial: its own blocks and its key/velocity range and fades. Its switch
    /// (PARTIAL n SW) stays as it is, and so does everything the partials share (structure, MFX, common).
    /// </summary>
    public static void InitPartial(ToneData tone, int partial) => TonePartials.Copy(Tone(), 1, tone, partial);

    private static Dictionary<string, byte[]> Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AxEdgeEditor.Core.ToneInit.json")
            ?? throw new InvalidOperationException("ToneInit.json is missing from the assembly.");
        var hex = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        var blocks = hex.ToDictionary(kv => kv.Key, kv => Convert.FromHexString(kv.Value));
        foreach (var def in AxEdgeLayout.Tone)
            if (!blocks.TryGetValue(def.Name, out var data) || data.Length != def.Length)
                throw new InvalidOperationException($"ToneInit.json: block '{def.Name}' is missing or has the wrong size.");
        return blocks;
    }
}
