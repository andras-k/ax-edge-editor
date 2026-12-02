using System.Buffers.Binary;
using System.Reflection;
using System.Text.Json;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Files;

/// <summary>
/// Where one MIDI tone parameter lives in a Zenology tone record. MIDI keeps the value in one 7-bit byte or in
/// <see cref="Nibbles"/> 4-bit bytes (most significant first); the record keeps it as a little-endian integer of
/// <see cref="Width"/> bytes, minus <see cref="Center"/> (e.g. Pan 64 is stored as 0).
/// <see cref="Confirmed"/> is false where every sample had the centre value, so the exact byte isn't proven yet.
/// </summary>
public sealed record ZenCoreToneField(
    string Block, string Name, int MidiOffset, int Nibbles, int Min, int Max,
    int RecordOffset, int Width, bool Signed, int Center, bool Confirmed);

/// <summary>
/// Converts the 1624-byte ZEN-Core tone record used by Zenology (.svz exports, .bin banks) to and from the
/// 33 MIDI blocks of an AX-Edge user tone. See docs/zenology-svz.md.
/// </summary>
public static class ZenologyToneCodec
{
    public const int RecordLength = 1624;

    public static IReadOnlyList<ZenCoreToneField> Fields { get; } = LoadFields();

    /// <summary>Record → tone. Throws <see cref="InvalidDataException"/> if a value is outside its MIDI range,
    /// so a damaged or unknown record never reaches the unit.</summary>
    public static ToneData Decode(ReadOnlySpan<byte> record)
    {
        if (record.Length < RecordLength)
            throw new InvalidDataException($"Tone record is {record.Length} bytes, expected {RecordLength}.");
        var blocks = AxEdgeLayout.Tone.ToDictionary(d => d.Name, d => new byte[d.Length]);
        foreach (var f in Fields)
        {
            var value = ReadInt(record.Slice(f.RecordOffset, f.Width), f.Signed) + f.Center;
            if (value < f.Min || value > f.Max)
                throw new InvalidDataException(
                    $"{f.Block} / {f.Name}: value {value} is outside {f.Min}–{f.Max} (record offset 0x{f.RecordOffset:X3}).");
            WriteMidi(blocks[f.Block], f, value);
        }
        return new ToneData(AxEdgeLayout.Tone.Select(d => new BlockData(d, blocks[d.Name])));
    }

    /// <summary>Tone → record. Bytes the map doesn't cover (padding) stay zero.</summary>
    public static byte[] Encode(ToneData tone)
    {
        var record = new byte[RecordLength];
        foreach (var f in Fields)
        {
            var value = ReadMidi(tone.Block(f.Block).Data, f);
            WriteInt(record.AsSpan(f.RecordOffset, f.Width), value - f.Center);
        }
        return record;
    }

    private static int ReadInt(ReadOnlySpan<byte> s, bool signed) => s.Length switch
    {
        1 => signed ? (sbyte)s[0] : s[0],
        2 => signed ? BinaryPrimitives.ReadInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16LittleEndian(s),
        4 => BinaryPrimitives.ReadInt32LittleEndian(s),
        _ => throw new InvalidOperationException($"Unsupported width {s.Length}."),
    };

    private static void WriteInt(Span<byte> s, int value)
    {
        switch (s.Length)
        {
            case 1: s[0] = unchecked((byte)value); break;
            case 2: BinaryPrimitives.WriteInt16LittleEndian(s, unchecked((short)value)); break;
            case 4: BinaryPrimitives.WriteInt32LittleEndian(s, value); break;
            default: throw new InvalidOperationException($"Unsupported width {s.Length}.");
        }
    }

    private static int ReadMidi(byte[] block, ZenCoreToneField f)
    {
        if (f.Nibbles == 0) return block[f.MidiOffset];
        var value = 0;
        for (var i = 0; i < f.Nibbles; i++) value = (value << 4) | (block[f.MidiOffset + i] & 0x0F);
        return value;
    }

    private static void WriteMidi(byte[] block, ZenCoreToneField f, int value)
    {
        if (f.Nibbles == 0) { block[f.MidiOffset] = (byte)value; return; }
        for (var i = f.Nibbles - 1; i >= 0; i--, value >>= 4) block[f.MidiOffset + i] = (byte)(value & 0x0F);
    }

    private static List<ZenCoreToneField> LoadFields()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AxEdgeEditor.Core.ZenCoreToneMap.json")
                           ?? throw new InvalidOperationException("ZenCoreToneMap.json resource is missing.");
        var rows = JsonSerializer.Deserialize<List<MapRow>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        return rows.Select(r => new ZenCoreToneField(r.Block, r.Name, r.Midi, r.Nibbles, r.Min, r.Max,
            r.Svz, r.Width, r.Signed, r.Center, r.Confirmed)).ToList();
    }

    private sealed record MapRow(string Block, string Name, int Midi, int Nibbles, int Min, int Max,
        int Svz, int Width, bool Signed, int Center, bool Confirmed);
}
