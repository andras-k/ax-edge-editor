using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using AxEdgeEditor.Core.Files;
using AxEdgeEditor.Core.Protocol;

using static AxEdgeEditor.Core.Tests.ZenologyFiles;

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
}
