namespace AxEdgeEditor.Core.Model;

/// <summary>What can be taken over from another program.</summary>
[Flags]
public enum PartSections
{
    None = 0,
    /// <summary>[Program Tone n]: tone, level, pan, tuning, mono/poly, sends … (everything in the part's mix).</summary>
    ToneAndMix = 1,
    /// <summary>[Program Zone n]: key and velocity ranges, on/off, arpeggio and controller switches.</summary>
    Zones = 2,
    /// <summary>[Program EQ n].</summary>
    Eq = 4,
    /// <summary>[Program MFX n] – the part's effect.</summary>
    Mfx = 8,
}

[Flags]
public enum ProgramSections
{
    None = 0,
    Ifx = 1,
    Chorus = 2,
    Reverb = 4,
    Arpeggio = 8,
    /// <summary>[Program Vocoder] and the carrier (part 5: Tone, Zone, EQ).</summary>
    Vocoder = 16,
    /// <summary>The controller functions and sources of Program Common (00 15 – 00 2D), not the name, level or tempo.</summary>
    Controllers = 32,
}

/// <summary>
/// Copies settings from one program into another (e.g. "the MFX of part 2 from P012 into part 1 of P030"). Writes into
/// <paramref name="target"/>'s blocks with change events, so it shows as normal edits (unsaved, undoable, live).
/// </summary>
public static class ProgramCopy
{
    private const int ControllersStart = 0x15, ControllersEnd = 0x2D;

    /// <summary>Copies parts of part <paramref name="fromPart"/> of <paramref name="source"/> into part <paramref name="toPart"/> of <paramref name="target"/>.</summary>
    public static void CopyPart(ProgramData source, int fromPart, ProgramData target, int toPart, PartSections what)
    {
        if (fromPart is < 1 or > ProgramData.PartCount || toPart is < 1 or > ProgramData.PartCount)
            throw new ArgumentOutOfRangeException(nameof(fromPart), "Parts are 1–4.");
        void Block(string kind, int from, int to) => target.Block($"{kind} {to}").CopyFrom(source.Block($"{kind} {from}").Data);
        if (what.HasFlag(PartSections.ToneAndMix)) Block("Program Tone", fromPart, toPart);
        if (what.HasFlag(PartSections.Zones)) Block("Program Zone", fromPart, toPart);
        if (what.HasFlag(PartSections.Eq)) Block("Program EQ", fromPart, toPart);
        if (what.HasFlag(PartSections.Mfx)) Block("Program MFX", fromPart, toPart);
    }

    public static void CopyProgram(ProgramData source, ProgramData target, ProgramSections what)
    {
        void Block(string name) => target.Block(name).CopyFrom(source.Block(name).Data);
        if (what.HasFlag(ProgramSections.Ifx)) Block("Program IFX");
        if (what.HasFlag(ProgramSections.Chorus)) Block("Program Chorus");
        if (what.HasFlag(ProgramSections.Reverb)) Block("Program Reverb");
        if (what.HasFlag(ProgramSections.Arpeggio)) Block("Program Arpeggio");
        if (what.HasFlag(ProgramSections.Vocoder))
        {
            Block("Program Vocoder");
            Block("Program Tone 5");
            Block("Program Zone 5");
            Block("Program EQ 5");
        }
        if (what.HasFlag(ProgramSections.Controllers))
            target.Common.Block.CopyFrom(source.Common.Block.Data, ControllersStart, ControllersEnd - ControllersStart + 1);
    }
}
