using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Model;

/// <summary>All 33 blocks of one user tone, as read from the unit, a backup or a library file.</summary>
public sealed class ToneData
{
    private readonly Dictionary<string, BlockData> _blocks;

    public ToneData(IEnumerable<BlockData> blocks)
    {
        _blocks = blocks.ToDictionary(b => b.Def.Name);
        foreach (var def in AxEdgeLayout.Tone)
            if (!_blocks.ContainsKey(def.Name))
                throw new ArgumentException($"Tone is missing block '{def.Name}'.");
    }

    public IReadOnlyCollection<BlockData> Blocks => _blocks.Values;
    public BlockData Block(string name) => _blocks[name];

    public string Name => AxEdgeMap.DecodeName(_blocks["Tone Common"].Data);
    public int Category => _blocks["Tone Common"].Data[AxEdgeMap.NameLength];

    /// <summary>Same bytes in every block.</summary>
    public bool SameContent(ToneData other) =>
        AxEdgeLayout.Tone.All(def => _blocks[def.Name].Data.AsSpan().SequenceEqual(other._blocks[def.Name].Data));

    public static ToneData FromMessages(RolandAddress baseAddress, IEnumerable<(RolandAddress Address, byte[] Data)> messages)
    {
        var byOffset = messages.ToDictionary(m => m.Address.Value - baseAddress.Value, m => m.Data);
        return new ToneData(AxEdgeLayout.Tone.Select(def =>
            byOffset.TryGetValue(def.Offset.Value, out var data)
                ? new BlockData(def, (byte[])data.Clone())
                : throw new InvalidDataException($"Missing tone block {def.Name} at offset {def.Offset}.")));
    }

    public IEnumerable<(RolandAddress Address, byte[] Data)> ToMessages(RolandAddress baseAddress) =>
        AxEdgeLayout.Tone.Select(def => (baseAddress + def.Offset, (byte[])_blocks[def.Name].Data.Clone()));
}
