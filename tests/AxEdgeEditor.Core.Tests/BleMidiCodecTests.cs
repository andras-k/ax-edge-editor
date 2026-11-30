using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class BleMidiCodecTests
{
    [Fact]
    public void Short_sysex_fits_one_packet()
    {
        var msg = RolandSysEx.BuildIdentityRequest(); // F0 7E 7F 06 01 F7
        var packets = BleMidiCodec.EncodeSysEx(msg, 20);
        Assert.Single(packets);
        Assert.Equal([0x80, 0x80, 0xF0, 0x7E, 0x7F, 0x06, 0x01, 0x80, 0xF7], packets[0]);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(244)]
    public void Long_sysex_round_trips_through_packets(int maxPacket)
    {
        var data = Enumerable.Range(0, 300).Select(i => (byte)(i % 128)).ToArray();
        var msg = SysExOf(data);
        var packets = BleMidiCodec.EncodeSysEx(msg, maxPacket);

        Assert.All(packets, p => Assert.InRange(p.Length, 2, maxPacket));
        Assert.All(packets, p => Assert.True((p[0] & 0xC0) == 0x80, "header"));

        var decoder = new BleMidiCodec.Decoder();
        byte[]? got = null;
        decoder.SysEx += m => got = m;
        foreach (var p in packets) decoder.Feed(p);
        Assert.Equal(msg, got);
    }

    [Fact]
    public void Decoder_skips_notes_and_active_sensing_around_sysex()
    {
        var decoder = new BleMidiCodec.Decoder();
        var others = new List<byte>();
        var sysex = new List<byte[]>();
        decoder.OtherMessage += others.Add;
        decoder.SysEx += sysex.Add;

        // note on, then active sensing, then a sysex in the same packet
        decoder.Feed([0x80, 0x81, 0x90, 0x3C, 0x64, 0x82, 0xFE, 0x83, 0xF0, 0x41, 0x10, 0x84, 0xF7]);
        // running status note (timestamp + data only)
        decoder.Feed([0x80, 0x85, 0x3E, 0x50]);

        Assert.Equal([0x90, 0xFE], others);
        Assert.Single(sysex);
        Assert.Equal([0xF0, 0x41, 0x10, 0xF7], sysex[0]);
    }

    [Fact]
    public void Realtime_inside_sysex_does_not_break_it()
    {
        var decoder = new BleMidiCodec.Decoder();
        byte[]? got = null;
        decoder.SysEx += m => got = m;
        decoder.Feed([0x80, 0x80, 0xF0, 0x41, 0x42]);
        decoder.Feed([0x80, 0x43, 0x81, 0xF8, 0x44]); // clock inside the sysex
        decoder.Feed([0x80, 0x45, 0x82, 0xF7]);
        Assert.Equal([0xF0, 0x41, 0x42, 0x43, 0x44, 0x45, 0xF7], got);
    }

    private static byte[] SysExOf(byte[] data) => [0xF0, .. data, 0xF7];
}
