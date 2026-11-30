namespace AxEdgeEditor.Core.Device;

/// <summary>
/// Raw SysEx pipe to the instrument (USB MIDI now, Bluetooth MIDI later).
/// Messages are complete SysEx arrays including F0 ... F7.
/// </summary>
public interface IMidiTransport : IDisposable
{
    string Name { get; }
    void SendSysEx(byte[] message);
    event Action<byte[]>? SysExReceived;
}
