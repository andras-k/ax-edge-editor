using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Backup;

/// <summary>
/// Standard .syx file: a plain sequence of SysEx messages. We store each block as one DT1 message
/// with its absolute address, so the file is readable by any SysEx tool and can later be sent back to the unit.
/// </summary>
public static class SysExFile
{
    public static byte[] BuildDt1(RolandAddress address, ReadOnlySpan<byte> data, byte deviceId = RolandSysEx.DefaultDeviceId)
    {
        var body = new byte[4 + data.Length];
        address.ToBytes().CopyTo(body, 0);
        data.CopyTo(body.AsSpan(4));

        var msg = new byte[8 + body.Length + 2];
        msg[0] = RolandSysEx.SysExStart;
        msg[1] = RolandSysEx.RolandId;
        msg[2] = deviceId;
        RolandSysEx.ModelId.CopyTo(msg.AsSpan(3));
        msg[7] = RolandSysEx.CommandDt1;
        body.CopyTo(msg, 8);
        msg[^2] = RolandSysEx.Checksum(body);
        msg[^1] = RolandSysEx.SysExEnd;
        return msg;
    }

    public static void Write(string path, IEnumerable<(RolandAddress Address, byte[] Data)> blocks)
    {
        using var fs = File.Create(path);
        foreach (var (address, data) in blocks) fs.Write(BuildDt1(address, data));
    }

    /// <summary>Splits a .syx file into messages and parses the AX-Edge DT1s (anything else is skipped).</summary>
    public static IReadOnlyList<Dt1Message> Read(string path) => Parse(File.ReadAllBytes(path));

    public static IReadOnlyList<Dt1Message> Parse(ReadOnlySpan<byte> bytes)
    {
        var result = new List<Dt1Message>();
        var start = -1;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == RolandSysEx.SysExStart) start = i;
            else if (bytes[i] == RolandSysEx.SysExEnd && start >= 0)
            {
                if (RolandSysEx.TryParseDt1(bytes[start..(i + 1)], out var dt1, out var error))
                    result.Add(dt1!);
                else if (RolandSysEx.GetRolandCommand(bytes[start..(i + 1)]) == RolandSysEx.CommandDt1)
                    throw new InvalidDataException($"Corrupt DT1 at byte {start}: {error}");
                start = -1;
            }
        }
        return result;
    }
}
