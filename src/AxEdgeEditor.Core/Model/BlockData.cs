using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Model;

/// <summary>A byte range inside one block that changed (used to build DT1 messages for live edit / save).</summary>
public readonly record struct ByteChange(string Block, int Offset, int Length);

/// <summary>
/// Raw data of one block plus typed accessors. Unknown bytes are kept untouched,
/// so anything we read can be written back byte-for-byte.
/// </summary>
public sealed class BlockData(BlockDef def, byte[] data)
{
    public BlockDef Def { get; } = def;
    public byte[] Data { get; } = data.Length == def.Length
        ? data
        : throw new ArgumentException($"{def.Name}: expected {def.Length} bytes, got {data.Length}.");

    public event Action<ByteChange>? Changed;

    public int Get(int offset) => Data[offset];

    public void Set(int offset, int value, int min = 0, int max = 127)
    {
        var v = (byte)Math.Clamp(value, min, max);
        if (Data[offset] == v) return;
        Data[offset] = v;
        Changed?.Invoke(new ByteChange(Def.Name, offset, 1));
    }

    /// <summary>
    /// "#" fields in the PDF: a value split into 4-bit nibbles, most significant first
    /// (e.g. Program Tempo = 2 nibbles at 00 11, 00 12).
    /// </summary>
    public int GetNibbles(int offset, int count)
    {
        var v = 0;
        for (var i = 0; i < count; i++) v = (v << 4) | (Data[offset + i] & 0x0F);
        return v;
    }

    public void SetNibbles(int offset, int count, int value, int min, int max)
    {
        value = Math.Clamp(value, min, max);
        var changed = false;
        for (var i = count - 1; i >= 0; i--)
        {
            var b = (byte)(value & 0x0F);
            value >>= 4;
            if (Data[offset + i] != b) { Data[offset + i] = b; changed = true; }
        }
        if (changed) Changed?.Invoke(new ByteChange(Def.Name, offset, count));
    }

    public string GetAscii(int offset, int length) => AxEdgeMap.DecodeName(Data.AsSpan(offset, length));

    /// <summary>Writes an ASCII name (32–126), padded with spaces. Non-ASCII characters become '?' like on the unit.</summary>
    public void SetAscii(int offset, int length, string text)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            var c = i < text.Length ? text[i] : ' ';
            bytes[i] = c is >= ' ' and <= '~' ? (byte)c : (byte)'?';
        }
        if (bytes.AsSpan().SequenceEqual(Data.AsSpan(offset, length))) return;
        bytes.CopyTo(Data, offset);
        Changed?.Invoke(new ByteChange(Def.Name, offset, length));
    }

    /// <summary>Overwrites <paramref name="length"/> bytes from <paramref name="source"/>; one change event when anything differs.</summary>
    public void CopyFrom(ReadOnlySpan<byte> source, int offset = 0, int length = -1)
    {
        if (length < 0) length = Data.Length - offset;
        var from = source.Slice(offset, length);
        if (from.SequenceEqual(Data.AsSpan(offset, length))) return;
        from.CopyTo(Data.AsSpan(offset));
        Changed?.Invoke(new ByteChange(Def.Name, offset, length));
    }

    public BlockData Clone() => new(Def, (byte[])Data.Clone());
}
