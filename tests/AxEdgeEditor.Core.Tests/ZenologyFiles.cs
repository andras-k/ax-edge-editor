using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using AxEdgeEditor.Core.Files;

namespace AxEdgeEditor.Core.Tests;

/// <summary>
/// Synthetic Zenology files for tests (a .svz export, a .bin bank) – never the owner's sounds, the repo is public.
/// Also compiled into the App tests.
/// </summary>
internal static class ZenologyFiles
{
    private static readonly IReadOnlyList<ZenCoreToneField> Fields = ZenologyToneCodec.Fields;


    internal static ZenCoreToneField Field(string block, string name) => Fields.First(f => f.Block == block && f.Name == name);

    internal static void Set(byte[] record, string block, string name, int midiValue)
    {
        var f = Field(block, name);
        Write(record.AsSpan(f.RecordOffset, f.Width), midiValue - f.Center);
    }

    internal static byte[] RandomRecord(Random rng)
    {
        var record = new byte[ZenologyToneCodec.RecordLength];
        foreach (var f in Fields)
            Write(record.AsSpan(f.RecordOffset, f.Width), rng.Next(f.Min, f.Max + 1) - f.Center);
        return Named(record, "Random Tone");
    }

    internal static byte[] Named(byte[] record, string name)
    {
        var bytes = Encoding.ASCII.GetBytes(name.PadRight(16));
        bytes.CopyTo(record, 0);
        return record;
    }

    internal static void Write(Span<byte> s, int value)
    {
        if (s.Length == 1) s[0] = unchecked((byte)value);
        else if (s.Length == 2) BinaryPrimitives.WriteInt16LittleEndian(s, unchecked((short)value));
        else BinaryPrimitives.WriteInt32LittleEndian(s, value);
    }

    internal static byte[] Header(byte version, params (string Tag, int Offset, int Size)[] chunks)
    {
        var h = new byte[0x10 + 16 * chunks.Length];
        "SVZa"u8.CopyTo(h);
        h[4] = version;
        "RC001"u8.CopyTo(h.AsSpan(6));
        for (var i = 0; i < chunks.Length; i++)
        {
            var e = h.AsSpan(0x10 + 16 * i, 16);
            Encoding.ASCII.GetBytes(chunks[i].Tag + "a").CopyTo(e);
            "ZCOR"u8.CopyTo(e[4..]);
            BinaryPrimitives.WriteInt32LittleEndian(e[8..], chunks[i].Offset);
            BinaryPrimitives.WriteInt32LittleEndian(e[12..], chunks[i].Size);
        }
        return h;
    }

    internal static byte[] Svz(params byte[][] records)
    {
        const int size = 8 + ZenologyToneCodec.RecordLength;
        var pat = new byte[16 + records.Length * size];
        BinaryPrimitives.WriteInt32LittleEndian(pat, records.Length);
        BinaryPrimitives.WriteInt32LittleEndian(pat.AsSpan(4), size);
        BinaryPrimitives.WriteInt32LittleEndian(pat.AsSpan(8), 0x18);
        for (var i = 0; i < records.Length; i++) records[i].CopyTo(pat, 16 + i * size + 8);
        var header = Header(3, ("DIF", 0x40, 0), ("PAT", 0x40, pat.Length));
        var file = new byte[0x40 + pat.Length];
        header.CopyTo(file, 0);
        pat.CopyTo(file, 0x40);
        return file;
    }

    internal static byte[] Bank(params byte[][] records)
    {
        const int slot = 0x5A80;
        var raw = new byte[0x20 + records.Length * slot];
        "SVDx"u8.CopyTo(raw);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(4), 0x20);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(8), slot);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(12), records.Length);
        for (var i = 0; i < records.Length; i++) records[i].CopyTo(raw, 0x20 + i * slot + 16);

        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw);
        var ext = new byte[0x40 + packed.Length];
        BinaryPrimitives.WriteInt32LittleEndian(ext.AsSpan(0x28), raw.Length);
        packed.ToArray().CopyTo(ext, 0x40);

        var header = Header(1, ("EXT", 0x20, ext.Length));
        var file = new byte[0x20 + ext.Length];
        header.CopyTo(file, 0);
        ext.CopyTo(file, 0x20);
        return file;
    }
}
