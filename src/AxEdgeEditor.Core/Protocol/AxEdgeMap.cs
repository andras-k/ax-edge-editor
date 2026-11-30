using System.Text;

namespace AxEdgeEditor.Core.Protocol;

/// <summary>
/// Addresses from the AX-Edge MIDI Implementation v1.01, section 3 "Parameter Address Map".
/// Only what the read-only prototype needs; extend as the editor grows.
/// </summary>
public static class AxEdgeMap
{
    public const int UserProgramCount = 320;
    public const int UserToneCount = 256;
    public const int NameLength = 16;

    public static readonly RolandAddress System = RolandAddress.Parse("00 00 00 00");
    public static readonly RolandAddress TemporaryProgram = RolandAddress.Parse("01 00 00 00");
    public static readonly RolandAddress Setup = RolandAddress.Parse("02 00 00 00");
    public static readonly RolandAddress UserProgramBase = RolandAddress.Parse("10 00 00 00");
    public static readonly RolandAddress UserToneBase = RolandAddress.Parse("20 00 00 00");

    /// <summary>[Program Common] block: offset 00 00 00, total size 00 00 00 37. Name is bytes 00-0F.</summary>
    public static readonly RolandAddress ProgramCommonSize = new(0x37);

    /// <summary>[Setup] block total size 00 00 00 03 (Program BS MSB, BS LSB, PC).</summary>
    public static readonly RolandAddress SetupSize = new(0x03);

    /// <summary>[Tone Common] Name is bytes 00-0F, Category at 00 10.</summary>
    public static readonly RolandAddress ToneNameAndCategorySize = new(0x11);

    /// <summary>User Program 1..320 → 10 00 00 00, 10 01 00 00, ... 12 3F 00 00.</summary>
    public static RolandAddress UserProgram(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, UserProgramCount);
        return UserProgramBase + ((number - 1) << 14);
    }

    /// <summary>User Tone 1..256 → 20 00 00 00, 20 02 00 00, ... 23 7E 00 00.</summary>
    /// <summary>Temporary Tone of program part 1–5 (01 01 00 00, 01 03 00 00, …): the tone the part plays right now.</summary>
    public static RolandAddress TemporaryTone(int part) => TemporaryProgram + ((1 + (part - 1) * 2) << 14);

    public static RolandAddress UserTone(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, UserToneCount);
        return UserToneBase + (((number - 1) * 2) << 14);
    }

    /// <summary>Decodes a 16-byte ASCII name (32-127), trimming trailing spaces.</summary>
    public static string DecodeName(ReadOnlySpan<byte> data)
    {
        var len = Math.Min(NameLength, data.Length);
        var sb = new StringBuilder(len);
        foreach (var b in data[..len]) sb.Append(b is >= 32 and < 127 ? (char)b : '?');
        return sb.ToString().TrimEnd();
    }
}
