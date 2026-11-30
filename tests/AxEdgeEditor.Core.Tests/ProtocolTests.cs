using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class ProtocolTests
{
    [Fact]
    public void Checksum_matches_pdf_example()
    {
        // PDF: setting program level to 74 -> address 01 00 00 10, data 4A
        Assert.Equal(0x25, RolandSysEx.Checksum([0x01, 0x00, 0x00, 0x10, 0x4A]));
    }

    [Theory]
    [InlineData(1, "10 00 00 00")]
    [InlineData(2, "10 01 00 00")]
    [InlineData(320, "12 3F 00 00")]
    public void UserProgram_addresses_match_map(int number, string expected) =>
        Assert.Equal(expected, AxEdgeMap.UserProgram(number).ToString());

    [Theory]
    [InlineData(1, "20 00 00 00")]
    [InlineData(2, "20 02 00 00")]
    [InlineData(256, "23 7E 00 00")]
    public void UserTone_addresses_match_map(int number, string expected) =>
        Assert.Equal(expected, AxEdgeMap.UserTone(number).ToString());

    [Fact]
    public void Address_addition_carries_in_7_bits()
    {
        Assert.Equal("00 00 01 00", (RolandAddress.Parse("00 00 00 7F") + 1).ToString());
    }

    [Fact]
    public void Rq1_is_built_correctly()
    {
        var msg = RolandSysEx.BuildRq1(RolandAddress.Parse("10 00 00 00"), new RolandAddress(0x37));
        byte[] expected = [0xF0, 0x41, 0x10, 0x00, 0x00, 0x00, 0x52, 0x11, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x37, 0x39, 0xF7];
        // sum = 0x10 + 0x37 = 0x47 (71) -> 128 - 71 = 57 = 0x39
        Assert.Equal(expected, msg);
    }

    [Fact]
    public void Dt1_parses_and_validates_checksum()
    {
        var msg = Dt1(RolandAddress.Parse("01 00 00 10"), [0x4A]);
        Assert.True(RolandSysEx.TryParseDt1(msg, out var dt1, out _));
        Assert.Equal("01 00 00 10", dt1!.Address.ToString());
        Assert.Equal([0x4A], dt1.Data);

        msg[^2] ^= 0x01;
        Assert.False(RolandSysEx.TryParseDt1(msg, out _, out var error));
        Assert.Contains("checksum", error);
    }

    [Fact]
    public void Identity_reply_from_pdf_is_recognised()
    {
        byte[] msg = [0xF0, 0x7E, 0x10, 0x06, 0x02, 0x41, 0x52, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0xF7];
        Assert.True(RolandSysEx.TryParseIdentityReply(msg, out var reply));
        Assert.True(reply!.IsAxEdge);
    }

    [Fact]
    public void ReadOnly_guard_allows_only_identity_and_rq1()
    {
        Assert.True(ReadOnlyTransport.IsAllowed(RolandSysEx.BuildIdentityRequest()));
        Assert.True(ReadOnlyTransport.IsAllowed(RolandSysEx.BuildRq1(AxEdgeMap.UserProgram(1), AxEdgeMap.ProgramCommonSize)));

        Assert.False(ReadOnlyTransport.IsAllowed(Dt1(AxEdgeMap.TemporaryProgram + 0x10, [0x4A])));
        Assert.False(ReadOnlyTransport.IsAllowed([0xC0, 0x05]));              // Program Change
        Assert.False(ReadOnlyTransport.IsAllowed([0xF0, 0x7E, 0x7F, 0x09, 0x01, 0xF7])); // GM System On
    }

    [Fact]
    public void ReadOnly_transport_throws_on_write_and_does_not_forward()
    {
        var fake = new FakeTransport();
        var guarded = new ReadOnlyTransport(fake);
        Assert.Throws<WriteBlockedException>(() => guarded.SendSysEx(Dt1(AxEdgeMap.UserProgram(1), [0x41])));
        Assert.Empty(fake.Sent);
    }

    [Fact]
    public void Reader_assembles_multi_packet_reply()
    {
        var start = AxEdgeMap.UserProgram(5);
        var payload = Enumerable.Range(0, 300).Select(i => (byte)(i % 128)).ToArray();
        var fake = new FakeTransport
        {
            // Unit splits >256 bytes into packets; answer with two DT1s.
            OnSend = (t, _) =>
            {
                t.Reply(Dt1(start, payload[..256]));
                t.Reply(Dt1(start + 256, payload[256..]));
            },
        };
        using var reader = new AxEdgeReader(fake) { Timeout = TimeSpan.FromMilliseconds(500) };

        var data = reader.Read(start, new RolandAddress(300));

        Assert.Equal(payload, data);
        Assert.Single(fake.Sent);
        Assert.Equal(RolandSysEx.CommandRq1, RolandSysEx.GetRolandCommand(fake.Sent[0]));
    }

    [Fact]
    public void Reader_decodes_program_name()
    {
        var name = "Edge Lead       "u8.ToArray();
        var block = name.Concat(new byte[0x37 - 16]).ToArray();
        var fake = new FakeTransport { OnSend = (t, _) => t.Reply(Dt1(AxEdgeMap.UserProgram(1), block)) };
        using var reader = new AxEdgeReader(fake) { Timeout = TimeSpan.FromMilliseconds(500) };

        Assert.Equal("Edge Lead", reader.ReadUserProgramName(1).Name);
    }

    [Fact]
    public void Reader_times_out_without_reply()
    {
        using var reader = new AxEdgeReader(new FakeTransport()) { Timeout = TimeSpan.FromMilliseconds(100) };
        Assert.Throws<TimeoutException>(() => reader.Read(AxEdgeMap.Setup, AxEdgeMap.SetupSize));
    }

    private static byte[] Dt1(RolandAddress address, byte[] data)
    {
        var body = address.ToBytes().Concat(data).ToArray();
        return [0xF0, 0x41, 0x10, 0x00, 0x00, 0x00, 0x52, 0x12, .. body, RolandSysEx.Checksum(body), 0xF7];
    }

    private sealed class FakeTransport : IMidiTransport
    {
        public List<byte[]> Sent { get; } = [];
        public Action<FakeTransport, byte[]>? OnSend { get; init; }
        public string Name => "fake";
        public event Action<byte[]>? SysExReceived;

        public void SendSysEx(byte[] message)
        {
            Sent.Add(message);
            OnSend?.Invoke(this, message);
        }

        public void Reply(byte[] message) => SysExReceived?.Invoke(message);
        public void Dispose() { }
    }
}
