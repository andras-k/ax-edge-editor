using System.Collections.Concurrent;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Device;

public sealed record NamedSlot(int Number, string Name, byte? Category = null);

/// <summary>Raw data of one block read from the unit, with the absolute address it came from.</summary>
public sealed record ReadBlock(BlockDef Def, RolandAddress Address, byte[] Data);

/// <summary>
/// Read-only client for the AX-Edge. Wraps the transport in <see cref="ReadOnlyTransport"/>,
/// so this class physically cannot send a write.
/// </summary>
public sealed class AxEdgeReader : IDisposable
{
    private readonly IMidiTransport _transport;
    private readonly BlockingCollection<byte[]> _incoming = new();

    public byte DeviceId { get; set; } = RolandSysEx.DefaultDeviceId;
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Raised for every DT1 packet that failed to parse (bad checksum etc.), for diagnostics.</summary>
    public event Action<string>? Warning;

    public AxEdgeReader(IMidiTransport transport)
    {
        _transport = new ReadOnlyTransport(transport);
        _transport.SysExReceived += msg => _incoming.Add(msg);
    }

    public IdentityReply? RequestIdentity()
    {
        Drain();
        _transport.SendSysEx(RolandSysEx.BuildIdentityRequest());
        var deadline = DateTime.UtcNow + Timeout;
        while (TryTake(deadline, out var msg))
        {
            if (RolandSysEx.TryParseIdentityReply(msg, out var reply)) return reply;
        }
        return null;
    }

    /// <summary>
    /// Sends RQ1 and collects DT1 packets until <paramref name="size"/> bytes arrived
    /// (the unit splits replies over 256 bytes into packets ~20 ms apart).
    /// </summary>
    public byte[] Read(RolandAddress address, RolandAddress size)
    {
        Drain();
        _transport.SendSysEx(RolandSysEx.BuildRq1(address, size, DeviceId));

        var buffer = new byte[size.Value];
        var filled = new bool[size.Value];
        var received = 0;
        var deadline = DateTime.UtcNow + Timeout;

        while (received < size.Value && TryTake(deadline, out var msg))
        {
            if (RolandSysEx.GetRolandCommand(msg) != RolandSysEx.CommandDt1) continue;
            if (!RolandSysEx.TryParseDt1(msg, out var dt1, out var error))
            {
                Warning?.Invoke($"Ignored DT1: {error}");
                continue;
            }

            var offset = dt1!.Address.Value - address.Value;
            if (offset < 0 || offset >= size.Value) continue; // not ours
            for (var i = 0; i < dt1.Data.Length && offset + i < size.Value; i++)
            {
                if (filled[offset + i]) continue;
                buffer[offset + i] = dt1.Data[i];
                filled[offset + i] = true;
                received++;
            }
            deadline = DateTime.UtcNow + Timeout; // more packets may follow
        }

        if (received < size.Value)
            throw new TimeoutException(
                $"No complete reply for {address} size {size.Value} (got {received} bytes). " +
                "Check cable/port, Device ID and that 'Receive Exclusive' (SYSTEM: MIDI RX) is ON.");
        return buffer;
    }

    /// <summary>
    /// Several reads at once: sends all RQ1 back to back, then collects the DT1 replies (the AX-Edge answers them in
    /// order). Over Bluetooth this takes ~20 ms per small request instead of ~80 ms when waiting for each reply.
    /// Anything that did not arrive is read again the normal way, so the result is always complete.
    /// </summary>
    public byte[][] ReadMany(IReadOnlyList<(RolandAddress Address, RolandAddress Size)> requests)
    {
        Drain();
        foreach (var (address, size) in requests) _transport.SendSysEx(RolandSysEx.BuildRq1(address, size, DeviceId));

        var buffers = requests.Select(r => new byte[r.Size.Value]).ToArray();
        var filled = requests.Select(r => new bool[r.Size.Value]).ToArray();
        var missing = requests.Sum(r => r.Size.Value);
        var deadline = DateTime.UtcNow + Timeout;
        while (missing > 0 && TryTake(deadline, out var msg))
        {
            if (RolandSysEx.GetRolandCommand(msg) != RolandSysEx.CommandDt1) continue;
            if (!RolandSysEx.TryParseDt1(msg, out var dt1, out var error))
            {
                Warning?.Invoke($"Ignored DT1: {error}");
                continue;
            }
            for (var r = 0; r < requests.Count; r++)
            {
                var offset = dt1!.Address.Value - requests[r].Address.Value;
                if (offset < 0 || offset >= requests[r].Size.Value) continue;
                for (var i = 0; i < dt1.Data.Length && offset + i < buffers[r].Length; i++)
                {
                    if (filled[r][offset + i]) continue;
                    buffers[r][offset + i] = dt1.Data[i];
                    filled[r][offset + i] = true;
                    missing--;
                }
                break;
            }
            deadline = DateTime.UtcNow + Timeout; // more replies follow
        }

        for (var r = 0; r < requests.Count; r++)
        {
            if (filled[r].All(f => f)) continue;
            Warning?.Invoke($"Pipelined read of {requests[r].Address} incomplete – reading it again");
            buffers[r] = Read(requests[r].Address, requests[r].Size);
        }
        return buffers;
    }

    /// <summary>
    /// Sends one of the unit's <see cref="ListQueries"/> and collects the DT1 records it answers with at
    /// <paramref name="replyAddress"/>, until <paramref name="isLast"/> says so or the unit stays silent for
    /// <see cref="Timeout"/>. An empty list means no answer.
    /// </summary>
    public List<byte[]> Query(byte[] query, RolandAddress replyAddress, Func<byte[], List<byte[]>, bool> isLast)
    {
        Drain();
        _transport.SendSysEx(query);
        var records = new List<byte[]>();
        var deadline = DateTime.UtcNow + Timeout;
        while (TryTake(deadline, out var msg))
        {
            if (RolandSysEx.GetRolandCommand(msg) != RolandSysEx.CommandDt1) continue;
            if (!RolandSysEx.TryParseDt1(msg, out var dt1, out var error))
            {
                Warning?.Invoke($"Ignored DT1: {error}");
                continue;
            }
            if (dt1!.Address != replyAddress) continue;
            records.Add(dt1.Data);
            if (isLast(dt1.Data, records)) break;
            deadline = DateTime.UtcNow + Timeout; // more records follow
        }
        return records;
    }

    /// <summary>Reads every block of a layout under <paramref name="baseAddress"/>, in order.</summary>
    public IReadOnlyList<ReadBlock> ReadBlocks(RolandAddress baseAddress, IEnumerable<BlockDef> layout) =>
        layout.Select(def => new ReadBlock(def, baseAddress + def.Offset, Read(baseAddress + def.Offset, def.Size))).ToList();

    public string ReadTemporaryProgramName() =>
        AxEdgeMap.DecodeName(Read(AxEdgeMap.TemporaryProgram, AxEdgeMap.ProgramCommonSize));

    public byte[] ReadSetup() => Read(AxEdgeMap.Setup, AxEdgeMap.SetupSize);

    public NamedSlot ReadUserProgramName(int number) =>
        new(number, AxEdgeMap.DecodeName(Read(AxEdgeMap.UserProgram(number), AxEdgeMap.ProgramCommonSize)));

    public NamedSlot ReadUserToneName(int number)
    {
        var data = Read(AxEdgeMap.UserTone(number), AxEdgeMap.ToneNameAndCategorySize);
        return new(number, AxEdgeMap.DecodeName(data), data[AxEdgeMap.NameLength]);
    }

    private bool TryTake(DateTime deadline, out byte[] msg)
    {
        var remaining = deadline - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero) { msg = []; return false; }
        return _incoming.TryTake(out msg!, remaining);
    }

    private void Drain()
    {
        while (_incoming.TryTake(out _)) { }
    }

    public void Dispose()
    {
        _transport.Dispose();
        _incoming.Dispose();
    }
}
