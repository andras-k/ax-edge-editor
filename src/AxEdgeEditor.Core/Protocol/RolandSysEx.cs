namespace AxEdgeEditor.Core.Protocol;

/// <summary>DT1 (Data Set 1) packet received from the instrument.</summary>
public sealed record Dt1Message(byte DeviceId, RolandAddress Address, byte[] Data);

/// <summary>Parsed Universal Non-realtime Identity Reply.</summary>
public sealed record IdentityReply(byte DeviceId, byte ManufacturerId, byte[] FamilyCode, byte[] FamilyNumber, byte[] SoftwareRevision)
{
    /// <summary>AX-Edge reports family code 52 03 (see MIDI Implementation, Identity Reply).</summary>
    public bool IsAxEdge => ManufacturerId == RolandSysEx.RolandId && FamilyCode is [0x52, 0x03];

    public override string ToString() =>
        $"dev={DeviceId:X2} maker={ManufacturerId:X2} family={Convert.ToHexString(FamilyCode)} " +
        $"number={Convert.ToHexString(FamilyNumber)} rev={Convert.ToHexString(SoftwareRevision)}";
}

/// <summary>
/// Roland exclusive message building/parsing for the AX-Edge.
/// All messages here are complete SysEx byte arrays including F0 ... F7.
/// </summary>
public static class RolandSysEx
{
    public const byte SysExStart = 0xF0;
    public const byte SysExEnd = 0xF7;
    public const byte RolandId = 0x41;
    public const byte CommandRq1 = 0x11;
    public const byte CommandDt1 = 0x12;

    /// <summary>Default device ID of the AX-Edge (shown as 17 on the unit).</summary>
    public const byte DefaultDeviceId = 0x10;

    /// <summary>AX-Edge model ID: 00 00 00 52.</summary>
    public static ReadOnlySpan<byte> ModelId => [0x00, 0x00, 0x00, 0x52];

    /// <summary>Roland checksum: 128 minus (sum of address and data/size bytes mod 128), mod 128.</summary>
    public static byte Checksum(ReadOnlySpan<byte> bytes)
    {
        var sum = 0;
        foreach (var b in bytes) sum += b;
        return (byte)((128 - (sum % 128)) % 128);
    }

    /// <summary>Universal Identity Request: F0 7E dev 06 01 F7. dev=7F asks every device.</summary>
    public static byte[] BuildIdentityRequest(byte deviceId = 0x7F) =>
        [SysExStart, 0x7E, deviceId, 0x06, 0x01, SysExEnd];

    /// <summary>Data Request 1: asks the unit to send <paramref name="size"/> bytes starting at <paramref name="address"/>.</summary>
    public static byte[] BuildRq1(RolandAddress address, RolandAddress size, byte deviceId = DefaultDeviceId)
    {
        var payload = new byte[8];
        address.ToBytes().CopyTo(payload, 0);
        size.ToBytes().CopyTo(payload, 4);

        var msg = new List<byte>(18) { SysExStart, RolandId, deviceId };
        msg.AddRange(ModelId.ToArray());
        msg.Add(CommandRq1);
        msg.AddRange(payload);
        msg.Add(Checksum(payload));
        msg.Add(SysExEnd);
        return msg.ToArray();
    }

    /// <summary>
    /// Returns the Roland command byte (RQ1/DT1) if the message is an AX-Edge Roland exclusive, otherwise null.
    /// </summary>
    public static byte? GetRolandCommand(ReadOnlySpan<byte> msg)
    {
        if (msg.Length < 8 || msg[0] != SysExStart || msg[1] != RolandId) return null;
        if (!msg.Slice(3, 4).SequenceEqual(ModelId)) return null;
        return msg[7];
    }

    public static bool TryParseDt1(ReadOnlySpan<byte> msg, out Dt1Message? result, out string? error)
    {
        result = null;
        error = null;
        // F0 41 dev 00 00 00 52 12 a a a a data... sum F7  -> at least 14 bytes with 1 data byte
        if (GetRolandCommand(msg) != CommandDt1) { error = "not an AX-Edge DT1"; return false; }
        if (msg.Length < 14 || msg[^1] != SysExEnd) { error = "DT1 too short or not terminated"; return false; }

        var body = msg[8..^2]; // address + data
        var expected = Checksum(body);
        if (msg[^2] != expected) { error = $"bad checksum {msg[^2]:X2}, expected {expected:X2}"; return false; }

        result = new Dt1Message(msg[2], RolandAddress.FromBytes(body[..4]), body[4..].ToArray());
        return true;
    }

    public static bool TryParseIdentityReply(ReadOnlySpan<byte> msg, out IdentityReply? reply)
    {
        reply = null;
        // F0 7E dev 06 02 mm ff ff nn nn ss ss ss ss F7
        if (msg.Length != 15 || msg[0] != SysExStart || msg[1] != 0x7E || msg[3] != 0x06 || msg[4] != 0x02 || msg[^1] != SysExEnd)
            return false;
        reply = new IdentityReply(msg[2], msg[5], msg[6..8].ToArray(), msg[8..10].ToArray(), msg[10..14].ToArray());
        return true;
    }
}
