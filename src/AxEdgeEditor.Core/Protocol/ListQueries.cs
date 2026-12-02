namespace AxEdgeEditor.Core.Protocol;

/// <summary>
/// The unit's list queries, as Roland's own AX-Edge Editor app uses them: a DT1 to a command address in 0F 00 xx xx
/// asks for a list (installed expansions, wave names) and the unit answers with a stream of DT1 records. Nothing in
/// the unit's memory changes, so <see cref="Device.ReadOnlyTransport"/> lets exactly these messages through.
/// Data values are sent and received one nibble per byte.
/// </summary>
public static class ListQueries
{
    /// <summary>Wave list: data = group (0 internal, 1 expansion), slot (2 nibbles), 4 × 0, count or 0 (4 nibbles).</summary>
    public static readonly RolandAddress WaveQuery = RolandAddress.FromBytes(0x0F, 0x00, 0x01, 0x00);
    public static readonly RolandAddress WaveCountReply = RolandAddress.FromBytes(0x0F, 0x00, 0x01, 0x20);
    public static readonly RolandAddress WaveNameReply = RolandAddress.FromBytes(0x0F, 0x00, 0x01, 0x28);

    /// <summary>
    /// Tone list: data = group (<see cref="UserTones"/>, <see cref="PresetTones"/>, <see cref="ExpansionTones"/>), slot
    /// (2 nibbles), 4 × 0, count or 0 (4 nibbles) – the same shape as the wave list.
    /// </summary>
    public static readonly RolandAddress ToneQuery = RolandAddress.FromBytes(0x0F, 0x00, 0x03, 0x00);
    public static readonly RolandAddress ToneCountReply = RolandAddress.FromBytes(0x0F, 0x00, 0x03, 0x20);
    public static readonly RolandAddress ToneNameReply = RolandAddress.FromBytes(0x0F, 0x00, 0x03, 0x28);

    public const int UserTones = 0;
    public const int PresetTones = 1;
    public const int ExpansionTones = 2;

    /// <summary>Expansion slots: count (data 4 × 0), then names (data 0 0 + count as 2 nibbles).</summary>
    public static readonly RolandAddress SlotCountQuery = RolandAddress.FromBytes(0x0F, 0x00, 0x60, 0x00);
    public static readonly RolandAddress SlotCountReply = RolandAddress.FromBytes(0x0F, 0x00, 0x60, 0x20);
    public static readonly RolandAddress SlotNameQuery = RolandAddress.FromBytes(0x0F, 0x00, 0x61, 0x00);
    public static readonly RolandAddress SlotNameReply = RolandAddress.FromBytes(0x0F, 0x00, 0x61, 0x28);

    /// <summary>Internal wave banks in the order the unit numbers them (slot 0–3).</summary>
    public const int InternalSlots = 4;
    public const int PcmSyncSlot = 3;

    public const int WaveRecordSize = 24;
    public const int SlotRecordSize = 53;
    public const int ToneRecordSize = 24;

    public static byte[] SlotCount() => Dt1(SlotCountQuery, [0, 0, 0, 0]);

    public static byte[] SlotNames(int count) => Dt1(SlotNameQuery, [0, 0, .. Nibbles(count, 2)]);

    public static byte[] WaveCount(bool expansion, int slot) =>
        Dt1(WaveQuery, [(byte)(expansion ? 1 : 0), .. Nibbles(slot, 2), 0, 0, 0, 0, 0, 0, 0, 0]);

    public static byte[] WaveNames(bool expansion, int slot, int count) =>
        Dt1(WaveQuery, [(byte)(expansion ? 1 : 0), .. Nibbles(slot, 2), 0, 0, 0, 0, .. Nibbles(count, 4)]);

    public static byte[] ToneCount(int group, int slot) =>
        Dt1(ToneQuery, [(byte)group, .. Nibbles(slot, 2), 0, 0, 0, 0, 0, 0, 0, 0]);

    public static byte[] ToneNames(int group, int slot, int count) =>
        Dt1(ToneQuery, [(byte)group, .. Nibbles(slot, 2), 0, 0, 0, 0, .. Nibbles(count, 4)]);

    /// <summary>True for exactly the messages built here (any slot and count); everything else is not a list query.</summary>
    public static bool IsListQuery(ReadOnlySpan<byte> message)
    {
        if (!RolandSysEx.TryParseDt1(message, out var dt1, out _) || dt1!.DeviceId != RolandSysEx.DefaultDeviceId)
            return false;
        var data = dt1.Data;
        if (data.Any(b => b > 0x0F)) return false;
        if (dt1.Address == WaveQuery) return data.Length == 11 && data[0] <= 1 && data[3..7].All(b => b == 0);
        if (dt1.Address == ToneQuery) return data.Length == 11 && data[0] <= ExpansionTones && data[3..7].All(b => b == 0);
        if (dt1.Address == SlotCountQuery) return data.Length == 4 && data.All(b => b == 0);
        if (dt1.Address == SlotNameQuery) return data.Length == 4 && data[0] == 0 && data[1] == 0;
        return false;
    }

    /// <summary>Count from a <see cref="WaveCountReply"/> (4 nibbles at byte 3).</summary>
    public static int ParseWaveCount(byte[] data) => data.Length >= 7 ? FromNibbles(data, 3, 4) : 0;

    /// <summary>Count from a <see cref="ToneCountReply"/> (same layout as the wave count).</summary>
    public static int ParseToneCount(byte[] data) => ParseWaveCount(data);

    /// <summary>Count from a <see cref="SlotCountReply"/>.</summary>
    public static int ParseSlotCount(byte[] data) => data.Length >= 2 ? FromNibbles(data, 0, 2) : 0;

    public static bool IsEndRecord(byte[] data) => data.All(b => b == 0);

    /// <summary>One wave: group, slot, group ID, number (0-based on the wire), 12-character name.</summary>
    public static (int Group, int Slot, int GroupId, int Index, string Name)? ParseWave(byte[] data)
    {
        if (data.Length < WaveRecordSize || IsEndRecord(data)) return null;
        return (data[0], FromNibbles(data, 1, 2), FromNibbles(data, 4, 4), FromNibbles(data, 8, 4), Ascii(data, 12, 12));
    }

    /// <summary>
    /// One tone: group, slot, Bank Select MSB/LSB and Program Change as plain bytes, the category (byte 7; null when it
    /// can't be one), 16-character name. Checked on the unit: EXZ009 "Epic Strings" = 5D 03 00, category 24.
    /// </summary>
    public static (int Group, int Slot, int? Category, Model.ToneRef Tone, string Name)? ParseTone(byte[] data)
    {
        if (data.Length < ToneRecordSize || IsEndRecord(data)) return null;
        int? category = data[7] < 50 ? data[7] : null;
        return (data[0], FromNibbles(data, 1, 2), category, new Model.ToneRef(data[4], data[5], data[6]), Ascii(data, 8, 16));
    }

    /// <summary>One expansion slot: slot, ID ("EXZ009"), short name ("SymphStr"), long name.</summary>
    public static (int Slot, string Id, string ShortName, string LongName)? ParseSlot(byte[] data)
    {
        if (data.Length < 27 || IsEndRecord(data)) return null;
        return (FromNibbles(data, 0, 2), Ascii(data, 7, 6), Ascii(data, 13, 8), Ascii(data, 21, Math.Min(24, data.Length - 21)));
    }

    private static byte[] Dt1(RolandAddress address, byte[] data) => Backup.SysExFile.BuildDt1(address, data);

    public static byte[] Nibbles(int value, int count)
    {
        var result = new byte[count];
        for (var i = 0; i < count; i++) result[i] = (byte)(value >> (4 * (count - 1 - i)) & 0x0F);
        return result;
    }

    public static int FromNibbles(byte[] data, int at, int count)
    {
        var value = 0;
        for (var i = 0; i < count; i++) value = value << 4 | data[at + i] & 0x0F;
        return value;
    }

    private static string Ascii(byte[] data, int at, int length)
    {
        var chars = data.Skip(at).Take(length).Select(b => b is >= 0x20 and < 0x7F ? (char)b : ' ').ToArray();
        return new string(chars).Trim();
    }
}
