namespace AxEdgeEditor.Core.Device;

/// <summary>
/// MIDI over Bluetooth LE packet format (MMA/AMEI BLE-MIDI 1.0), only what the editor needs: SysEx out and SysEx in.
/// Packet = header byte (1 0 tttttt: timestamp high bits), then per message a timestamp byte (1 ttttttt) and the MIDI bytes.
/// A SysEx can span packets: continuation packets carry the header and then plain data bytes;
/// the closing F7 is always preceded by its own timestamp byte.
/// </summary>
public static class BleMidiCodec
{
    /// <summary>Splits one complete SysEx (F0 … F7) into BLE-MIDI packets of at most <paramref name="maxPacket"/> bytes.</summary>
    public static List<byte[]> EncodeSysEx(ReadOnlySpan<byte> sysEx, int maxPacket, ushort timestampMs = 0)
    {
        if (sysEx.Length < 2 || sysEx[0] != 0xF0 || sysEx[^1] != 0xF7)
            throw new ArgumentException("Not a complete SysEx message.");
        if (maxPacket < 5) throw new ArgumentOutOfRangeException(nameof(maxPacket));

        var header = (byte)(0x80 | ((timestampMs >> 7) & 0x3F));
        var ts = (byte)(0x80 | (timestampMs & 0x7F));
        var packets = new List<byte[]>();
        var body = sysEx[1..^1]; // data bytes between F0 and F7

        var current = new List<byte>(maxPacket) { header, ts, 0xF0 };
        foreach (var b in body)
        {
            if (current.Count == maxPacket)
            {
                packets.Add(current.ToArray());
                current = new List<byte>(maxPacket) { header }; // continuation packet: header + data
            }
            current.Add(b);
        }

        // the end marker needs its own timestamp: "ts F7"
        if (current.Count + 2 > maxPacket)
        {
            packets.Add(current.ToArray());
            current = new List<byte>(maxPacket) { header };
        }
        current.Add(ts);
        current.Add(0xF7);
        packets.Add(current.ToArray());
        return packets;
    }

    private static int DataLength(byte status) => status switch
    {
        >= 0x80 and < 0xC0 => 2,
        >= 0xC0 and < 0xE0 => 1,
        >= 0xE0 and < 0xF0 => 2,
        0xF1 or 0xF3 => 1,
        0xF2 => 2,
        _ => 0,
    };

    /// <summary>
    /// Stateful decoder: feed packets in order, get complete SysEx messages (F0 … F7).
    /// Other MIDI messages are skipped, except that <see cref="OtherMessage"/> reports their status bytes (diagnostics).
    /// </summary>
    public sealed class Decoder
    {
        private List<byte>? _sysEx;
        private byte _runningStatus;

        public event Action<byte[]>? SysEx;
        public event Action<byte>? OtherMessage;
        /// <summary>Note on/off, control change … (status 80–EF with its data bytes).</summary>
        public event Action<MidiChannelMessage>? ChannelMessage;

        private void Channel(byte status, ReadOnlySpan<byte> packet, int dataStart)
        {
            if (status is < 0x80 or >= 0xF0) return;
            var length = DataLength(status);
            if (dataStart + length > packet.Length) return;
            var d1 = length > 0 ? packet[dataStart] : (byte)0;
            var d2 = length > 1 ? packet[dataStart + 1] : (byte)0;
            if (d1 >= 0x80 || d2 >= 0x80) return;
            ChannelMessage?.Invoke(new MidiChannelMessage(status, d1, d2));
        }

        public void Feed(ReadOnlySpan<byte> packet)
        {
            if (packet.Length < 2 || (packet[0] & 0x80) == 0) return; // not a BLE-MIDI packet
            var i = 1;
            while (i < packet.Length)
            {
                var b = packet[i];
                if (_sysEx is not null)
                {
                    if (b < 0x80) { _sysEx.Add(b); i++; continue; }
                    // a timestamp inside SysEx: next byte is F7 (end), a realtime message, or a new status (abort)
                    i++;
                    if (i >= packet.Length) return;
                    var s = packet[i];
                    if (s == 0xF7)
                    {
                        _sysEx.Add(0xF7);
                        SysEx?.Invoke(_sysEx.ToArray());
                        _sysEx = null;
                        i++;
                    }
                    else if (s >= 0xF8)
                    {
                        OtherMessage?.Invoke(s);
                        i++;
                    }
                    else
                    {
                        _sysEx = null; // aborted; handle s as a normal status below
                    }
                    continue;
                }

                if (b >= 0x80)
                {
                    // timestamp byte; the next one is a status byte, or data for running status
                    i++;
                    if (i >= packet.Length) return;
                    var s = packet[i];
                    if (s == 0xF0)
                    {
                        _sysEx = [0xF0];
                        i++;
                        continue;
                    }
                    if (s >= 0x80)
                    {
                        if (s < 0xF0) _runningStatus = s;
                        OtherMessage?.Invoke(s);
                        Channel(s, packet, i + 1);
                        i += 1 + DataLength(s);
                        continue;
                    }
                    // running status data after a timestamp
                    Channel(_runningStatus, packet, i);
                    i += DataLength(_runningStatus);
                    continue;
                }

                // running status data without timestamp
                Channel(_runningStatus, packet, i);
                i += Math.Max(DataLength(_runningStatus), 1);
            }
        }
    }
}
