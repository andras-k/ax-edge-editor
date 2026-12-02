using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using AxEdgeEditor.Core.Files;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class ZenologyTests
{
    private static readonly IReadOnlyList<ZenCoreToneField> Fields = ZenologyToneCodec.Fields;

    [Fact]
    public void Map_covers_every_byte_of_every_tone_block_once()
    {
        foreach (var def in AxEdgeLayout.Tone)
        {
            var hits = new int[def.Length];
            foreach (var f in Fields.Where(f => f.Block == def.Name))
                for (var i = 0; i < Math.Max(1, f.Nibbles); i++) hits[f.MidiOffset + i]++;
            Assert.All(hits, h => Assert.Equal(1, h));
        }
        Assert.Equal(AxEdgeLayout.Tone.Select(d => d.Name).Order(), Fields.Select(f => f.Block).Distinct().Order());
    }

    [Fact]
    public void Map_fields_do_not_overlap_in_the_record()
    {
        var used = new bool[ZenologyToneCodec.RecordLength];
        foreach (var f in Fields)
            for (var i = f.RecordOffset; i < f.RecordOffset + f.Width; i++)
            {
                Assert.False(used[i], $"{f.Block} / {f.Name} overlaps at 0x{i:X3}");
                used[i] = true;
            }
    }

    [Fact]
    public void Random_valid_record_round_trips()
    {
        var rng = new Random(1234);
        for (var n = 0; n < 20; n++)
        {
            var record = RandomRecord(rng);
            var tone = ZenologyToneCodec.Decode(record);
            Assert.Equal(record, ZenologyToneCodec.Encode(tone));
            Assert.True(tone.SameContent(ZenologyToneCodec.Decode(ZenologyToneCodec.Encode(tone))));
        }
    }

    [Fact]
    public void Values_are_stored_without_the_midi_offset_and_nibbles()
    {
        var record = RandomRecord(new Random(7));
        Set(record, "Tone Common", "Pan", 64);              // centre → 0
        Set(record, "Tone Common", "Portamento Time", 60);  // 4 nibbles in MIDI
        Set(record, "Tone Common", "Tone Coarse Tune", 52); // -12 semitones
        var tone = ZenologyToneCodec.Decode(record);
        var common = tone.Block("Tone Common").Data;

        Assert.Equal(0, record[Field("Tone Common", "Pan").RecordOffset]);
        Assert.Equal(64, common[0x16]);
        Assert.Equal(new byte[] { 0, 0, 3, 12 }, common[0x24..0x28]);
        Assert.Equal(unchecked((byte)-12), record[Field("Tone Common", "Tone Coarse Tune").RecordOffset]);
        Assert.Equal(52, common[0x18]);
    }

    [Fact]
    public void Out_of_range_value_is_rejected()
    {
        var record = RandomRecord(new Random(3));
        record[Field("Tone Common", "Category").RecordOffset] = 200;
        var ex = Assert.Throws<InvalidDataException>(() => ZenologyToneCodec.Decode(record));
        Assert.Contains("Category", ex.Message);
    }

    [Fact]
    public void Reads_tones_from_an_svz_export()
    {
        var rng = new Random(11);
        var a = Named(RandomRecord(rng), "Pad One");
        var b = Named(RandomRecord(rng), "Lead Two");
        var tones = ZenologyFile.Read(Svz(a, b));

        Assert.Equal(["Pad One", "Lead Two"], tones.Select(t => t.Name));
        Assert.Equal([1, 2], tones.Select(t => t.Number));
        Assert.Equal(b, tones[1].Record);
        Assert.Equal("Lead Two", tones[1].ToToneData().Name.TrimEnd());
    }

    [Fact]
    public void Reads_a_bank_and_skips_empty_slots()
    {
        var rng = new Random(5);
        var tones = ZenologyFile.Read(Bank(Named(RandomRecord(rng), "Bass"), Named(RandomRecord(rng), "INITIAL TONE"),
            Named(RandomRecord(rng), "Keys")));

        Assert.Equal(["Bass", "Keys"], tones.Select(t => t.Name));
        Assert.Equal([1, 3], tones.Select(t => t.Number));
    }

    [Fact]
    public void Rejects_other_files()
    {
        Assert.Throws<InvalidDataException>(() => ZenologyFile.Read(Encoding.ASCII.GetBytes("not a zenology file at all, sorry")));
    }

    // ---- helpers ----

    private static ZenCoreToneField Field(string block, string name) => Fields.First(f => f.Block == block && f.Name == name);

    private static void Set(byte[] record, string block, string name, int midiValue)
    {
        var f = Field(block, name);
        Write(record.AsSpan(f.RecordOffset, f.Width), midiValue - f.Center);
    }

    private static byte[] RandomRecord(Random rng)
    {
        var record = new byte[ZenologyToneCodec.RecordLength];
        foreach (var f in Fields)
            Write(record.AsSpan(f.RecordOffset, f.Width), rng.Next(f.Min, f.Max + 1) - f.Center);
        return Named(record, "Random Tone");
    }

    private static byte[] Named(byte[] record, string name)
    {
        var bytes = Encoding.ASCII.GetBytes(name.PadRight(16));
        bytes.CopyTo(record, 0);
        return record;
    }

    private static void Write(Span<byte> s, int value)
    {
        if (s.Length == 1) s[0] = unchecked((byte)value);
        else if (s.Length == 2) BinaryPrimitives.WriteInt16LittleEndian(s, unchecked((short)value));
        else BinaryPrimitives.WriteInt32LittleEndian(s, value);
    }

    private static byte[] Header(byte version, params (string Tag, int Offset, int Size)[] chunks)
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

    private static byte[] Svz(params byte[][] records)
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

    private static byte[] Bank(params byte[][] records)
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
