namespace AxEdgeEditor.Core.Protocol;

/// <summary>One readable/writable block of the address map: offset inside its parent and total size.</summary>
public sealed record BlockDef(string Name, RolandAddress Offset, RolandAddress Size)
{
    public int Length => Size.Value;
}

/// <summary>
/// Block layout of System, Program and Tone from the AX-Edge MIDI Implementation v1.01
/// (section 3, Parameter Address Map; sizes from each table's "Total Size" row).
/// </summary>
public static class AxEdgeLayout
{
    // Total sizes (Roland 7-bit packed: "00 00 01 1E" = 128 + 30 = 158 bytes)
    private static readonly RolandAddress ProgramCommonSize = new(0x37);
    private static readonly RolandAddress ProgramToneSize = new(0x37);
    private static readonly RolandAddress ProgramEqSize = new(0x09);
    private static readonly RolandAddress ProgramZoneSize = new(0x22);
    private static readonly RolandAddress ArpeggioSize = new(0x09);
    private static readonly RolandAddress VocoderSize = new(0x08);
    private static readonly RolandAddress MfxSize = RolandAddress.Parse("00 00 01 10");
    private static readonly RolandAddress ChorusSize = new(0x54);
    private static readonly RolandAddress ReverbSize = new(0x53);

    private static readonly RolandAddress ToneCommonSize = new(0x36);
    private static readonly RolandAddress TonePmtSize = new(0x26);
    private static readonly RolandAddress TonePartialSize = RolandAddress.Parse("00 00 01 00");
    // The text of the PDF reads Pitch Env = 2C, Filter Env = 2D, but the unit answers 2D / 2C
    // (verified on hardware: size+1 gets no reply). Use what the unit does.
    private static readonly RolandAddress PitchEnvSize = new(0x2D);
    private static readonly RolandAddress FilterEnvSize = new(0x2C);
    private static readonly RolandAddress AmpEnvSize = new(0x20);
    private static readonly RolandAddress LfoSize = RolandAddress.Parse("00 00 01 1E");
    private static readonly RolandAddress PartialEqSize = new(0x1B);
    private static readonly RolandAddress SynthCommonSize = new(0x09);
    private static readonly RolandAddress SynthPmtSize = new(0x17);
    private static readonly RolandAddress SynthPartialSize = new(0x1D);

    private static RolandAddress Off(int mid, int lo = 0) => RolandAddress.FromBytes(0, 0, (byte)mid, (byte)lo);

    public static readonly IReadOnlyList<BlockDef> System =
    [
        new("System Common", Off(0x00), new RolandAddress(0x16)),
        new("System Control", Off(0x01), new RolandAddress(0x19)),
        new("System Chorus", Off(0x02), ChorusSize),
        new("System Reverb", Off(0x03), ReverbSize),
        new("Master EQ", Off(0x04), new RolandAddress(0x0F)),
        new("Master Comp", Off(0x05), new RolandAddress(0x15)),
    ];

    public static readonly IReadOnlyList<BlockDef> Program = BuildProgram();

    /// <summary>The vocoder carrier's MFX. Backups, safety copies and libraries saved by older versions of the editor don't have it.</summary>
    public const string CarrierMfx = "Program MFX 5";

    /// <summary>
    /// What the library shows about a program: name (Common), for the 4 parts which tone plays and whether the
    /// part is on (Tone 1–4, Zone 1–4), and the vocoder carrier's tone (Tone 5) – 10 of the 26 blocks.
    /// </summary>
    public static readonly IReadOnlyList<string> ProgramSummaryBlocks =
        ["Program Common", .. Enumerable.Range(1, 5).Select(i => $"Program Tone {i}"), .. Enumerable.Range(1, 4).Select(i => $"Program Zone {i}")];
    public static readonly IReadOnlyList<BlockDef> Tone = BuildTone();

    private static List<BlockDef> BuildProgram()
    {
        var list = new List<BlockDef> { new("Program Common", Off(0x00), ProgramCommonSize) };
        for (var i = 0; i < 5; i++) list.Add(new($"Program Tone {i + 1}", Off(0x10 + i), ProgramToneSize));
        for (var i = 0; i < 5; i++) list.Add(new($"Program EQ {i + 1}", Off(0x20 + i), ProgramEqSize));
        // MFX blocks are 144 bytes, so they take two 128-byte slots: 30, 32, 34, 36.
        // The PDF lists MFX (04) at 00 37 00; the unit answers at 00 36 00 and not at 37 (verified on hardware).
        for (var i = 0; i < 4; i++) list.Add(new($"Program MFX {i + 1}", Off(0x30 + 2 * i), MfxSize));
        // MFX 5 is the vocoder carrier's (part 5). The PDF doesn't list it; the unit answers at 00 38 00 and Roland's
        // own editor reads and writes it with every program.
        list.Add(new(CarrierMfx, Off(0x38), MfxSize));
        for (var i = 0; i < 5; i++) list.Add(new($"Program Zone {i + 1}", Off(0x40 + i), ProgramZoneSize));
        list.Add(new("Program IFX", Off(0x50), MfxSize));
        list.Add(new("Program Chorus", Off(0x52), ChorusSize));
        list.Add(new("Program Reverb", Off(0x53), ReverbSize));
        list.Add(new("Program Arpeggio", Off(0x54), ArpeggioSize));
        list.Add(new("Program Vocoder", Off(0x55), VocoderSize));
        return list;
    }

    private static List<BlockDef> BuildTone()
    {
        var list = new List<BlockDef>
        {
            new("Tone Common", Off(0x00), ToneCommonSize),
            new("Tone MFX", Off(0x01), MfxSize),
            new("Tone PMT", Off(0x10), TonePmtSize),
        };
        for (var i = 0; i < 4; i++) list.Add(new($"Tone Partial {i + 1}", Off(0x20 + i), TonePartialSize));
        for (var i = 0; i < 4; i++) list.Add(new($"Partial Pitch Env {i + 1}", Off(0x24 + i), PitchEnvSize));
        for (var i = 0; i < 4; i++) list.Add(new($"Partial Filter Env {i + 1}", Off(0x28 + i), FilterEnvSize));
        for (var i = 0; i < 4; i++) list.Add(new($"Partial Amp Env {i + 1}", Off(0x2C + i), AmpEnvSize));
        for (var i = 0; i < 4; i++) list.Add(new($"Partial LFO {i + 1}", Off(0x30 + 2 * i), LfoSize));
        for (var i = 0; i < 4; i++) list.Add(new($"Partial EQ {i + 1}", Off(0x38 + i), PartialEqSize));
        list.Add(new("Synth Common", Off(0x3C), SynthCommonSize));
        list.Add(new("Synth PMT", Off(0x3D), SynthPmtSize));
        for (var i = 0; i < 4; i++) list.Add(new($"Synth Partial {i + 1}", Off(0x3E + i), SynthPartialSize));
        return list;
    }

    /// <summary>Program Tone block: Tone Bank Select MSB (00 00), LSB (00 01), Program Change (00 02).</summary>
    public static string DescribeToneReference(ReadOnlySpan<byte> programTone)
    {
        int msb = programTone[0], lsb = programTone[1], pc = programTone[2];
        if (msb == 87 && lsb is 0 or 1) return $"User Tone {lsb * 128 + pc + 1:0000}";
        if (msb == 87 && lsb >= 64) return $"Preset Tone (bank {lsb}, PC {pc + 1})";
        return $"Bank {msb}/{lsb} PC {pc + 1}";
    }

    public static int? UserToneNumber(ReadOnlySpan<byte> programTone) =>
        programTone[0] == 87 && programTone[1] is 0 or 1 ? programTone[1] * 128 + programTone[2] + 1 : null;
}
