using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Device;

/// <summary>Thrown when something tries to send a message that could change data on the instrument.</summary>
public sealed class WriteBlockedException(string message) : InvalidOperationException(message);

/// <summary>
/// Safety wrapper: lets through ONLY the Identity Request, Roland RQ1 (data request) and the unit's list queries
/// (<see cref="ListQueries"/>: DT1 to a command address that only makes the unit send a list).
/// Everything else — DT1 writes, Program Change, CCs, any other SysEx — is refused before it reaches the wire.
/// </summary>
public sealed class ReadOnlyTransport(IMidiTransport inner) : IMidiTransport
{
    public string Name => inner.Name + " (read-only)";

    public event Action<byte[]>? SysExReceived
    {
        add => inner.SysExReceived += value;
        remove => inner.SysExReceived -= value;
    }

    public void SendSysEx(byte[] message)
    {
        if (!IsAllowed(message))
            throw new WriteBlockedException(
                $"Blocked outgoing message (read-only mode): {Convert.ToHexString(message)}");
        inner.SendSysEx(message);
    }

    public static bool IsAllowed(ReadOnlySpan<byte> message)
    {
        if (message.SequenceEqual(RolandSysEx.BuildIdentityRequest()) ||
            message.SequenceEqual(RolandSysEx.BuildIdentityRequest(RolandSysEx.DefaultDeviceId)))
            return true;

        if (ListQueries.IsListQuery(message)) return true;

        // RQ1 has a fixed length: F0 41 dev m m m m 11 a a a a s s s s sum F7 = 18 bytes
        return message.Length == 18
               && RolandSysEx.GetRolandCommand(message) == RolandSysEx.CommandRq1
               && message[^1] == RolandSysEx.SysExEnd;
    }

    public void Dispose() => inner.Dispose();
}
