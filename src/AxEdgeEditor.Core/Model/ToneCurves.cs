namespace AxEdgeEditor.Core.Model;

/// <summary>A partial's 3-band EQ (section EQ) as a frequency response, for the EQ graph.</summary>
public sealed class PartialEqResponse(ToneData tone, int partial) : IEqResponse
{
    private static ToneParameter P(string label) => ToneParameters.All.Single(p => p.Section == "EQ" && p.Label == label);

    public static readonly ToneParameter Sw = P("SW");
    public static readonly ToneParameter LowGain = P("LOW GAIN"), MidGain = P("MID GAIN"), HighGain = P("HIGH GAIN");
    public static readonly ToneParameter LowFreq = P("LOW FREQUENCY"), MidFreq = P("MID FREQUENCY"), HighFreq = P("HIGH FREQUENCY");
    public static readonly ToneParameter MidQ = P("MID Q");

    public bool Switch => Sw.Get(tone, partial) != 0;

    private static double Db(ToneParameter p, int raw) => (raw - p.Center) * p.Scale;

    public double ResponseDb(double hz)
    {
        const double fs = 44100;
        return Biquad.ShelfDb(hz, LowFreq.Get(tone, partial), Db(LowGain, LowGain.Get(tone, partial)), fs, low: true)
               + Biquad.PeakDb(hz, MidFreq.Get(tone, partial), Db(MidGain, MidGain.Get(tone, partial)),
                   Math.Max(0.5, MidQ.Get(tone, partial) * MidQ.Scale), fs)
               + Biquad.ShelfDb(hz, Math.Min(HighFreq.Get(tone, partial), 16000), Db(HighGain, HighGain.Get(tone, partial)), fs, low: false);
    }
}

/// <summary>
/// A partial's filter as an approximate frequency response, like Zenology's filter graph: TVF types (LPF, BPF, HPF,
/// PKG, LPF2, LPF3) or the VCF models with their slope and extra HPF. Roland doesn't publish how CUTOFF (0–1023)
/// turns into Hz, so it is spread evenly over 20 Hz – 20 kHz; the shape is right, the exact frequency is not.
/// </summary>
public sealed class FilterResponse(ToneData tone, int partial) : IEqResponse
{
    private static ToneParameter P(string label) => ToneParameters.All.Single(p => p.Section == "FILTER" && p.Label == label);

    public static readonly ToneParameter Kind = P("FILTER TYPE");        // TVF, VCF
    public static readonly ToneParameter TvfType = P("TVF FILTER TYPE"); // OFF, LPF, BPF, HPF, PKG, LPF2, LPF3
    public static readonly ToneParameter VcfType = P("VCF TYPE");
    public static readonly ToneParameter Slope = P("FILTER SLOPE");      // -12, -18, -24
    public static readonly ToneParameter Cutoff = P("CUTOFF");
    public static readonly ToneParameter Resonance = P("RESONANCE");
    public static readonly ToneParameter HpfCutoff = P("HPF CUTOFF");

    public bool IsVcf => Kind.Get(tone, partial) == 1;
    public string TypeName => IsVcf ? $"VCF {VcfType.Format(VcfType.Get(tone, partial))}" : TvfType.Format(TvfType.Get(tone, partial));

    /// <summary>The filter lets everything through (TVF OFF).</summary>
    public bool Switch => IsVcf || TvfType.Get(tone, partial) != 0;

    /// <summary>CUTOFF value → Hz (20 Hz … 20 kHz, logarithmic).</summary>
    public static double CutoffHz(int raw) => 20 * Math.Pow(1000, Math.Clamp(raw, 0, 1023) / 1023.0);

    public static int CutoffRaw(double hz) => (int)Math.Round(Math.Log(Math.Clamp(hz, 20, 20000) / 20) / Math.Log(1000) * 1023);

    /// <summary>RESONANCE value → Q of the resonant stage (0.7 … ~14).</summary>
    public static double ResonanceQ(int raw) => 0.707 * Math.Pow(20, Math.Clamp(raw, 0, 1023) / 1023.0);

    public double CutoffHzValue => CutoffHz(Cutoff.Get(tone, partial));

    public double ResponseDb(double hz)
    {
        var w = hz / CutoffHzValue;
        var q = ResonanceQ(Resonance.Get(tone, partial));
        var poles = Slope.Get(tone, partial) switch { 0 => 2, 1 => 3, _ => 4 };
        if (IsVcf)
        {
            var db = LowPassDb(w, q, poles);
            var hpf = HpfCutoff.Get(tone, partial);
            if (hpf > 0) db += 10 * Math.Log10(Sq(hz / CutoffHz(hpf)) / (1 + Sq(hz / CutoffHz(hpf))));
            return db;
        }
        return TvfType.Get(tone, partial) switch
        {
            0 => 0,
            2 => 10 * Math.Log10(Sq(w / q) / Denominator(w, q)),                     // BPF, 0 dB at the cutoff
            3 => LowPassDb(1 / w, q, poles),                                         // HPF
            4 => Biquad.PeakDb(hz, Math.Min(CutoffHzValue, 20000), 18 * Resonance.Get(tone, partial) / 1023.0, 2, 44100), // PKG
            _ => LowPassDb(w, q, poles),                                             // LPF, LPF2, LPF3
        };
    }

    // a resonant 2-pole stage, then a plain 1- or 2-pole one for the steeper slopes
    private static double LowPassDb(double w, double q, int poles)
    {
        var db = -10 * Math.Log10(Denominator(w, q));
        if (poles == 3) db -= 10 * Math.Log10(1 + Sq(w));
        if (poles == 4) db -= 10 * Math.Log10(Denominator(w, 0.707));
        return db;
    }

    private static double Denominator(double w, double q) => Sq(1 - Sq(w)) + Sq(w / q);
    private static double Sq(double x) => x * x;
}

/// <summary>
/// Which parameters mean something for a partial's current settings: e.g. WAVE L only for a PCM oscillator, VCF TYPE
/// only for the VCF filter, the STEP values only for the STEP waveform, RING levels only for the RING structure. The editor dims (Detail) or hides (Visual) the
/// others; their values stay as they are.
/// </summary>
public static class ToneRelevance
{
    private static ToneParameter P(string section, string label) => ToneParameters.All.Single(p => p.Section == section && p.Label == label);

    private static readonly ToneParameter OscType = P("OSC", "OSC TYPE"); // PCM, VA, PCM-Sync, SuperSAW, Noise
    private static readonly ToneParameter DelaySync = P("OSC", "DELAY TIME SYNC");

    private static readonly Dictionary<string, int[]> OscOnly = new()
    {
        ["WAVE GROUP"] = [0], ["WAVE GROUP ID"] = [0], ["WAVE L"] = [0], ["WAVE R"] = [0], ["WAVE TEMPO SYNC"] = [0], ["GAIN"] = [0],
        ["VA WAVEFORM"] = [1], ["VA INVERT SW"] = [1], ["PULSE WIDTH"] = [1], ["PWM DEPTH"] = [1], ["CLICK TYPE"] = [1], ["FAT"] = [1],
        ["PCM SYNC WAVE NAME"] = [2],
        ["SUPER SAW DETUNE"] = [3],
    };

    public static bool Applies(ToneParameter p, ToneData tone, int partial)
    {
        if (p.Section == "STRUCTURE") return ToneStructure.StructureParameterApplies(p, tone);
        if (!p.PerPartial) return true;
        if (!ToneStructure.CountsFor(p, tone, partial)) return false;
        if (p == ToneRouting.ReverbSend || p == ToneRouting.ChorusSend) return ToneRouting.SendsCount(tone, partial);
        if (p.Section == "OSC" && OscOnly.TryGetValue(p.Label, out var types))
            return types.Contains(OscType.Get(tone, partial));
        // partial delay: a note value with DELAY TIME SYNC, otherwise a time
        if (p.Section == "OSC" && p.Label is "DELAY TIME (NOTE)" or "DELAY TIME")
            return DelaySync.Get(tone, partial) != 0 == (p.Label == "DELAY TIME (NOTE)");
        if (p.Section == "FILTER")
        {
            var vcf = FilterResponse.Kind.Get(tone, partial) == 1;
            return p.Label switch
            {
                "TVF FILTER TYPE" => !vcf,
                "VCF TYPE" or "HPF CUTOFF" => vcf,
                "CUTOFF" or "RESONANCE" or "CUTOFF KEYFOLLOW" or "CUTOFF VEL CURVE" or "CUTOFF VEL SENS" or "RESONANCE VEL SENS"
                    => vcf || FilterResponse.TvfType.Get(tone, partial) != 0,
                _ => true,
            };
        }
        if (p.Section is "LFO" or "STEP LFO" && LfoShape.Of(p) is { } lfo)
        {
            if (p.Section == "STEP LFO") return lfo.IsStep(tone, partial);
            if (p == lfo.RateNote) return lfo.IsSynced(tone, partial);
            if (p == lfo.Rate) return !lfo.IsSynced(tone, partial);
            // the start phase only matters when the key restarts the LFO, and not for the random waveforms
            if (p == lfo.Phase) return lfo.KeyTrigger.Get(tone, partial) != 0 && lfo.Waveform.Get(tone, partial) is not (5 or 7 or 8);
        }
        return true;
    }
}
