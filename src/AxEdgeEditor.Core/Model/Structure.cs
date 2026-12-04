using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// How the four partials work together (STRUCTURE): partials 1+2 and 3+4 can be paired, the second one (modulator)
/// then changes the first (carrier) – SYNC resets its oscillator, RING multiplies the two, XMOD / XMOD2 feed the
/// modulator into the carrier's pitch. From the Parameter Guide: in a pair only the carrier's key and velocity ranges,
/// partial switch, partial delay and a few control settings count.
/// </summary>
public static class ToneStructure
{
    private static ToneParameter P(string section, string label) => ToneParameters.All.Single(p => p.Section == section && p.Label == label);

    public static readonly ToneParameter Pair12 = P("STRUCTURE", "STRUCTURE 1-2");
    public static readonly ToneParameter Pair34 = P("STRUCTURE", "STRUCTURE 3-4");

    public const int Off = 0, Sync = 1, Ring = 2, XMod = 3, XMod2 = 4;

    public static IReadOnlyList<ToneParameter> Switches { get; } =
        Enumerable.Range(1, 4).Select(n => P("COMMON", $"PARTIAL {n} SW")).ToList();

    public static bool IsOn(ToneData tone, int partial) => Switches[partial - 1].Get(tone) != 0;

    /// <summary>The STRUCTURE parameter of the pair a partial belongs to.</summary>
    public static ToneParameter PairOf(int partial) => partial <= 2 ? Pair12 : Pair34;

    public static int Mode(ToneData tone, int partial) => PairOf(partial).Get(tone);

    /// <summary>Partial 2 or 4 in a pair: it modulates partial 1 or 3.</summary>
    public static bool IsModulator(ToneData tone, int partial) => partial is 2 or 4 && Mode(tone, partial) != Off;

    /// <summary>The modulator only feeds the carrier, its own filter and amp aren't heard (XMOD, XMOD2).</summary>
    public static bool IsModulatorOnly(ToneData tone, int partial) => IsModulator(tone, partial) && Mode(tone, partial) is XMod or XMod2;

    /// <summary>The partial is heard: it is switched on, or it is a modulator whose carrier is on.</summary>
    public static bool Sounds(ToneData tone, int partial) =>
        IsModulator(tone, partial) ? IsOn(tone, partial - 1) : IsOn(tone, partial);

    // parameters where only the carrier's setting counts in a pair (Parameter Guide, STRUCTURE)
    private static readonly HashSet<(string Section, string Label)> CarrierOnly =
    [
        ("KEYBOARD", "KEY RANGE LOWER"), ("KEYBOARD", "KEY RANGE UPPER"), ("KEYBOARD", "KEY FADE LOWER"), ("KEYBOARD", "KEY FADE UPPER"),
        ("KEYBOARD", "VEL RANGE LOWER"), ("KEYBOARD", "VEL RANGE UPPER"), ("KEYBOARD", "VEL FADE LOWER"), ("KEYBOARD", "VEL FADE UPPER"),
        ("OSC", "DELAY MODE"), ("OSC", "DELAY TIME SYNC"), ("OSC", "DELAY TIME (NOTE)"), ("OSC", "DELAY TIME"),
        ("CONTROL", "ENV MODE"), ("CONTROL", "RECEIVE HOLD-1"), ("CONTROL", "REDAMP SW"), ("CONTROL", "DAMPER FREE NOTE"),
    ];

    /// <summary>False when the parameter is ignored because the partial is a modulator (see <see cref="CarrierOnly"/>).</summary>
    public static bool CountsFor(ToneParameter p, ToneData tone, int partial) =>
        !(IsModulator(tone, partial) && CarrierOnly.Contains((p.Section, p.Label)));

    /// <summary>Whether a STRUCTURE parameter does something with the current pair modes (RING levels only for RING …).</summary>
    public static bool StructureParameterApplies(ToneParameter p, ToneData tone)
    {
        var pair = p.Label.Contains("3-4", StringComparison.Ordinal) || p.Label.Contains("OSC 3", StringComparison.Ordinal) ||
                   p.Label.Contains("OSC 4", StringComparison.Ordinal) ? Pair34 : Pair12;
        var mode = pair.Get(tone);
        if (p.Label.StartsWith("RING", StringComparison.Ordinal)) return mode == Ring;
        if (p.Label.StartsWith("XMOD 2 ", StringComparison.Ordinal)) return mode == XMod2;
        if (p.Label.StartsWith("XMOD OSC", StringComparison.Ordinal)) return mode is XMod or XMod2;
        if (p.Label.StartsWith("XMOD", StringComparison.Ordinal)) return mode == XMod;
        return true;
    }
}

/// <summary>
/// A partial's key or velocity range with its fades, for the RANGE graph: the partial sounds fully between LOWER and
/// UPPER and fades out over FADE LOWER / FADE UPPER values beyond them (0 = cut off).
/// </summary>
public sealed class PartialRange
{
    public string Name { get; }
    public ToneParameter Lower { get; }
    public ToneParameter Upper { get; }
    public ToneParameter FadeLower { get; }
    public ToneParameter FadeUpper { get; }
    public int Min => Lower.Min;
    public const int Max = 127;

    private PartialRange(string name, string prefix, string fadePrefix)
    {
        Name = name;
        ToneParameter P(string label) => ToneParameters.All.Single(p => p.Section == "KEYBOARD" && p.Label == label);
        Lower = P($"{prefix} RANGE LOWER");
        Upper = P($"{prefix} RANGE UPPER");
        FadeLower = P($"{fadePrefix} FADE LOWER");
        FadeUpper = P($"{fadePrefix} FADE UPPER");
    }

    public static PartialRange Key { get; } = new("KEY", "KEY", "KEY");
    public static PartialRange Velocity { get; } = new("VELOCITY", "VEL", "VEL");

    public (int Lower, int Upper, int FadeLower, int FadeUpper) Get(ToneData tone, int partial) =>
        (Lower.Get(tone, partial), Upper.Get(tone, partial), FadeLower.Get(tone, partial), FadeUpper.Get(tone, partial));

    /// <summary>How loud the partial is at key or velocity <paramref name="value"/>, 0–1.</summary>
    public double Level(ToneData tone, int partial, double value)
    {
        var (lower, upper, fadeLower, fadeUpper) = Get(tone, partial);
        if (value < lower) return fadeLower == 0 ? 0 : Math.Max(0, 1 - (lower - value) / fadeLower);
        if (value > upper) return fadeUpper == 0 ? 0 : Math.Max(0, 1 - (value - upper) / fadeUpper);
        return 1;
    }

    public enum Handle { Lower, Upper, FadeLower, FadeUpper }

    /// <summary>Moves one edge to <paramref name="value"/>: LOWER stays at or below UPPER, a fade is the distance from its edge.</summary>
    public void Move(ToneData tone, int partial, Handle handle, int value)
    {
        var (lower, upper, _, _) = Get(tone, partial);
        value = Math.Clamp(value, Min, Max);
        switch (handle)
        {
            case Handle.Lower: Lower.Set(tone, Math.Min(value, upper), partial); break;
            case Handle.Upper: Upper.Set(tone, Math.Max(value, lower), partial); break;
            case Handle.FadeLower: FadeLower.Set(tone, Math.Max(0, lower - value), partial); break;
            case Handle.FadeUpper: FadeUpper.Set(tone, Math.Max(0, value - upper), partial); break;
        }
    }
}

/// <summary>
/// Where the partials' sound goes (Zenology's ROUTING, AX-Edge Parameter Guide p. 5): each partial at its LEVEL either
/// DRY – with its own chorus and reverb send – or through the tone's MFX, whose own sends then count; both meet at the
/// tone's LEVEL. Chorus and reverb are the program's effects.
/// </summary>
public static class ToneRouting
{
    private static ToneParameter P(string section, string label) => ToneParameters.All.Single(p => p.Section == section && p.Label == label);

    public static readonly ToneParameter Level = P("AMP", "LEVEL");
    public static readonly ToneParameter Assign = P("OUTPUT", "OUTPUT ASSIGN"); // DRY, MFX
    public static readonly ToneParameter ReverbSend = P("OUTPUT", "REVERB SEND");
    public static readonly ToneParameter ChorusSend = P("AX-EDGE", "CHORUS SEND");
    public static readonly ToneParameter MfxSwitch = P("MFX", "MFX SW");
    public static readonly ToneParameter MfxType = P("MFX", "MFX TYPE");
    public static readonly ToneParameter MfxChorus = P("MFX", "CHORUS SEND");
    public static readonly ToneParameter MfxReverb = P("MFX", "REVERB SEND");
    public static readonly ToneParameter ToneLevel = P("COMMON", "LEVEL");

    public static bool ToMfx(ToneData tone, int partial) => Assign.Get(tone, partial) == 1;

    public static void ToggleAssign(ToneData tone, int partial) => Assign.Set(tone, ToMfx(tone, partial) ? 0 : 1, partial);

    /// <summary>A partial's own sends only count on the DRY path; through the MFX the MFX's sends do.</summary>
    public static bool SendsCount(ToneData tone, int partial) => !ToMfx(tone, partial);
}

/// <summary>
/// Copying and swapping whole partials, like Zenology's partial COPY / EXCHANGE: every block of the partial (OSC,
/// filter, amp, envelopes, LFOs, EQ, AX-Edge settings) plus its key and velocity ranges in Tone PMT.
/// </summary>
public static class TonePartials
{
    private static readonly string[] BlockNames = AxEdgeLayout.Tone
        .Where(d => d.Name.EndsWith(" 1", StringComparison.Ordinal))
        .Select(d => d.Name[..^2])
        .ToArray();

    // KEY/VEL RANGE and FADE (strided per partial in Tone PMT)
    private static readonly ToneParameter[] PmtValues = ToneParameters.All.Where(p => p.Stride > 0).ToArray();

    /// <summary>The partial's switch (PARTIAL n SW) is left alone: a copy into a switched-off partial stays silent.</summary>
    public static void Copy(ToneData tone, int from, int to)
    {
        if (from == to) return;
        Copy(tone, from, tone, to);
    }

    /// <summary>Partial <paramref name="from"/> of <paramref name="source"/> into partial <paramref name="to"/> of
    /// <paramref name="target"/>; the target's switch is left alone, as in <see cref="Copy(ToneData, int, int)"/>.</summary>
    public static void Copy(ToneData source, int from, ToneData target, int to)
    {
        foreach (var name in BlockNames)
            target.Block($"{name} {to}").CopyFrom(source.Block($"{name} {from}").Data);
        foreach (var p in PmtValues) p.Set(target, p.Get(source, from), to);
    }

    /// <summary>Exchanges two partials, their switches included, so the tone sounds the same with the partials renumbered
    /// (unless a STRUCTURE pair changes who modulates whom).</summary>
    public static void Swap(ToneData tone, int a, int b)
    {
        if (a == b) return;
        foreach (var name in BlockNames)
        {
            var first = (byte[])tone.Block($"{name} {a}").Data.Clone();
            tone.Block($"{name} {a}").CopyFrom(tone.Block($"{name} {b}").Data);
            tone.Block($"{name} {b}").CopyFrom(first);
        }
        foreach (var p in PmtValues)
        {
            var va = p.Get(tone, a);
            p.Set(tone, p.Get(tone, b), a);
            p.Set(tone, va, b);
        }
        var sa = ToneStructure.Switches[a - 1];
        var sb = ToneStructure.Switches[b - 1];
        var on = sa.Get(tone);
        sa.Set(tone, sb.Get(tone));
        sb.Set(tone, on);
    }
}
