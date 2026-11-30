namespace AxEdgeEditor.Core.Protocol;

/// <summary>
/// Roland 4-byte address (or size). Each byte carries 7 bits, so the whole value is a 28-bit number.
/// Arithmetic is done on the packed number, which matches how Roland adds offsets in the address map.
/// </summary>
public readonly record struct RolandAddress(int Value)
{
    public const int MaxValue = (1 << 28) - 1;

    public static RolandAddress FromBytes(byte a, byte b, byte c, byte d)
    {
        if ((a | b | c | d) > 0x7F)
            throw new ArgumentException("Roland address bytes must be 7-bit (00-7F).");
        return new RolandAddress((a << 21) | (b << 14) | (c << 7) | d);
    }

    public static RolandAddress FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 4) throw new ArgumentException("Roland address has exactly 4 bytes.", nameof(bytes));
        return FromBytes(bytes[0], bytes[1], bytes[2], bytes[3]);
    }

    /// <summary>Parses "10 00 00 00", "10000000" or "0x10000000"-style hex (bytes as written in the PDF).</summary>
    public static RolandAddress Parse(string text)
    {
        var hex = text.Replace(" ", "").Replace("0x", "", StringComparison.OrdinalIgnoreCase);
        if (hex.Length != 8) throw new FormatException($"Expected 4 hex bytes, got '{text}'.");
        var bytes = Convert.FromHexString(hex);
        return FromBytes(bytes);
    }

    public byte[] ToBytes() =>
    [
        (byte)((Value >> 21) & 0x7F),
        (byte)((Value >> 14) & 0x7F),
        (byte)((Value >> 7) & 0x7F),
        (byte)(Value & 0x7F),
    ];

    public static RolandAddress operator +(RolandAddress a, RolandAddress b)
    {
        var sum = a.Value + b.Value;
        if (sum > MaxValue) throw new OverflowException("Roland address overflow.");
        return new RolandAddress(sum);
    }

    public static RolandAddress operator +(RolandAddress a, int offset) => a + new RolandAddress(offset);

    public override string ToString() => Convert.ToHexString(ToBytes()) is var h
        ? $"{h[..2]} {h[2..4]} {h[4..6]} {h[6..8]}"
        : "";
}
