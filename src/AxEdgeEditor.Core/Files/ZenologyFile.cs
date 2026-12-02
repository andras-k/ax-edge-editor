using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Files;

/// <summary>One tone found in a Zenology file: its position (1-based) and the raw ZEN-Core record.</summary>
public sealed record ZenologyTone(int Number, string Name, byte[] Record)
{
    /// <summary>The tone as AX-Edge MIDI blocks (see <see cref="ZenologyToneCodec.Decode"/>).</summary>
    public ToneData ToToneData() => ZenologyToneCodec.Decode(Record);
}

/// <summary>
/// Reads tones from Zenology files: a tone export (.svz, "SVZa" with a PAT chunk) or a library bank
/// (.bin, "SVZa" with a zlib-compressed EXT chunk holding an "SVDx" list of 128 slots).
/// Empty bank slots ("INITIAL TONE") are skipped. See docs/zenology-svz.md.
/// </summary>
public static class ZenologyFile
{
    public static readonly IReadOnlyList<string> Extensions = [".svz", ".bin"];
    private const string EmptySlotName = "INITIAL TONE";

    public static IReadOnlyList<ZenologyTone> Read(string path) => Read(File.ReadAllBytes(path));

    public static IReadOnlyList<ZenologyTone> Read(byte[] file)
    {
        var span = file.AsSpan();
        if (span.Length < 0x20 || !span[..4].SequenceEqual("SVZa"u8))
            throw new InvalidDataException("Not a Zenology file (missing SVZa header).");

        foreach (var (tag, offset, size) in Chunks(span))
        {
            var chunk = Slice(span, offset, size, tag);
            if (tag == "PAT") return ReadPatches(chunk);
            if (tag == "EXT") return ReadBank(Inflate(chunk));
        }
        throw new InvalidDataException("The Zenology file contains no tones (no PAT or EXT chunk).");
    }

    private static IEnumerable<(string Tag, int Offset, int Size)> Chunks(ReadOnlySpan<byte> file)
    {
        var list = new List<(string, int, int)>();
        for (var p = 0x10; p + 16 <= file.Length; p += 16)
        {
            var entry = file.Slice(p, 16);
            if (entry[3] != (byte)'a' || !entry.Slice(4, 4).SequenceEqual("ZCOR"u8)) break;
            list.Add((Encoding.ASCII.GetString(entry[..3]),
                BinaryPrimitives.ReadInt32LittleEndian(entry[8..]), BinaryPrimitives.ReadInt32LittleEndian(entry[12..])));
        }
        return list;
    }

    // PAT: count, record size, 0x18, 0; then per tone 8 bytes (checksum?) + the record.
    private static List<ZenologyTone> ReadPatches(ReadOnlySpan<byte> chunk)
    {
        var count = BinaryPrimitives.ReadInt32LittleEndian(chunk);
        var size = BinaryPrimitives.ReadInt32LittleEndian(chunk[4..]);
        if (size < 8 + ZenologyToneCodec.RecordLength || 16 + (long)count * size > chunk.Length)
            throw new InvalidDataException($"Unexpected tone list in .svz ({count} × {size} bytes).");
        var tones = new List<ZenologyTone>();
        for (var i = 0; i < count; i++)
            tones.Add(Tone(i + 1, chunk.Slice(16 + i * size + 8, ZenologyToneCodec.RecordLength)));
        return tones;
    }

    // SVDx: header size, slot size, slot count; each slot = 16-byte header + the record.
    private static List<ZenologyTone> ReadBank(byte[] data)
    {
        var span = data.AsSpan();
        if (span.Length < 16 || !span[..4].SequenceEqual("SVDx"u8))
            throw new InvalidDataException("Unexpected bank contents (missing SVDx header).");
        var header = BinaryPrimitives.ReadInt32LittleEndian(span[4..]);
        var size = BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
        var count = BinaryPrimitives.ReadInt32LittleEndian(span[12..]);
        if (size < 16 + ZenologyToneCodec.RecordLength || header + (long)count * size > span.Length)
            throw new InvalidDataException($"Unexpected bank layout ({count} × {size} bytes).");
        var tones = new List<ZenologyTone>();
        for (var i = 0; i < count; i++)
        {
            var tone = Tone(i + 1, span.Slice(header + i * size + 16, ZenologyToneCodec.RecordLength));
            if (tone.Name != EmptySlotName) tones.Add(tone);
        }
        return tones;
    }

    // EXT: 0x40-byte header (uncompressed size at +0x28), then a zlib stream.
    private static byte[] Inflate(ReadOnlySpan<byte> chunk)
    {
        if (chunk.Length < 0x42 || chunk[0x40] != 0x78)
            throw new InvalidDataException("Unexpected bank chunk (no zlib data).");
        var expected = BinaryPrimitives.ReadInt32LittleEndian(chunk[0x28..]);
        using var z = new ZLibStream(new MemoryStream(chunk[0x40..].ToArray()), CompressionMode.Decompress);
        using var output = new MemoryStream(Math.Max(expected, 0));
        z.CopyTo(output);
        if (output.Length != expected)
            throw new InvalidDataException($"Bank unpacked to {output.Length} bytes, expected {expected}.");
        return output.ToArray();
    }

    private static ZenologyTone Tone(int number, ReadOnlySpan<byte> record) =>
        new(number, Encoding.ASCII.GetString(record[..16]).TrimEnd(' ', '\0'), record.ToArray());

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> file, int offset, int size, string tag) =>
        offset >= 0 && size >= 0 && (long)offset + size <= file.Length
            ? file.Slice(offset, size)
            : throw new InvalidDataException($"Chunk {tag} points outside the file.");
}
