using System.Globalization;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// A partial's LFO 1 or LFO 2 as a graph, like Zenology's LFO page: the waveform over time with delay, fade and offset,
/// and for the STEP waveform its 16 steps with a curve each. Roland doesn't publish how RATE, DELAY TIME and FADE TIME
/// turn into seconds, so the graph is drawn in their raw values: RATE sets how many cycles fit the graph, DELAY and FADE
/// each have a fixed slot (like the envelope times). The shapes are right, the timing is a picture, not a measurement.
/// </summary>
public sealed class LfoShape
{
    public const int MaxSteps = 16;
    public const int CurveCount = 37;

    /// <summary>Width of the DELAY and the FADE slot (0–1 of the graph).</summary>
    public const double SlotWidth = 0.22;
    /// <summary>Where the note is released in the OFF-IN / OFF-OUT fade modes.</summary>
    public const double NoteOff = 0.4;

    public int Number { get; }
    public string Name => $"LFO {Number}";

    public ToneParameter Waveform { get; }
    public ToneParameter TempoSync { get; }
    public ToneParameter RateNote { get; }
    public ToneParameter Rate { get; }
    public ToneParameter Offset { get; }
    public ToneParameter Delay { get; }
    public ToneParameter FadeMode { get; }
    public ToneParameter FadeTime { get; }
    public ToneParameter KeyTrigger { get; }
    public ToneParameter Phase { get; }
    public ToneParameter StepLength { get; }
    public IReadOnlyList<ToneParameter> Steps { get; }
    public IReadOnlyList<ToneParameter> Curves { get; }

    private LfoShape(int n)
    {
        Number = n;
        ToneParameter P(string section, string label) => ToneParameters.All.Single(p => p.Section == section && p.Label == $"LFO {n} {label}");
        Waveform = P("LFO", "WAVEFORM");
        TempoSync = P("LFO", "TEMPO SYNC SW");
        RateNote = P("LFO", "RATE NOTE");
        Rate = P("LFO", "RATE");
        Offset = P("LFO", "OFFSET");
        Delay = P("LFO", "DELAY TIME");
        FadeMode = P("LFO", "FADE MODE");
        FadeTime = P("LFO", "FADE TIME");
        KeyTrigger = P("LFO", "KEY TRIGGER SW");
        Phase = P("LFO", "PHASE POSITION");
        StepLength = P("STEP LFO", "STEP LENGTH");
        Steps = Enumerable.Range(1, MaxSteps).Select(i => P("STEP LFO", $"STEP {i}")).ToList();
        Curves = Enumerable.Range(1, MaxSteps).Select(i => P("STEP LFO", $"STEP {i} CURVE")).ToList();
    }

    public static LfoShape Lfo1 { get; } = new(1);
    public static LfoShape Lfo2 { get; } = new(2);
    public static IReadOnlyList<LfoShape> Both { get; } = [Lfo1, Lfo2];

    /// <summary>The LFO a parameter belongs to (by its "LFO n " label), or null.</summary>
    public static LfoShape? Of(ToneParameter p) =>
        p.Label.StartsWith("LFO 1 ", StringComparison.Ordinal) ? Lfo1 : p.Label.StartsWith("LFO 2 ", StringComparison.Ordinal) ? Lfo2 : null;

    private const int StepWave = 10; // SIN, TRI, SAW-UP, SAW-DW, SQR, RND, TRP, S&H, CHS, VSIN, STEP

    public bool IsStep(ToneData tone, int partial) => Waveform.Get(tone, partial) == StepWave;
    public bool IsSynced(ToneData tone, int partial) => TempoSync.Get(tone, partial) != 0;

    // ---------------- steps ----------------

    /// <summary>Number of steps that loop (STEP LENGTH, 1–16).</summary>
    public int StepCount(ToneData tone, int partial) => Math.Clamp(StepLength.Get(tone, partial) + 1, 1, MaxSteps);

    public void SetStepCount(ToneData tone, int partial, int count) => StepLength.Set(tone, Math.Clamp(count, 1, MaxSteps) - 1, partial);

    /// <summary>Step <paramref name="index"/> (0-based) as −72…+72.</summary>
    public int StepValue(ToneData tone, int partial, int index) => Steps[index].Get(tone, partial) - Steps[index].Center;

    public void SetStepValue(ToneData tone, int partial, int index, int value) =>
        Steps[index].Set(tone, Math.Clamp(value, -72, 72) + Steps[index].Center, partial);

    public int Curve(ToneData tone, int partial, int index) => Curves[index].Get(tone, partial);

    public void SetCurve(ToneData tone, int partial, int index, int curve) => Curves[index].Set(tone, Math.Clamp(curve, 0, CurveCount - 1), partial);

    /// <summary>
    /// Shape of a step curve (0–36, Zenology's icons) at <paramref name="t"/> (0–1 through the step), 0–1; the step's
    /// value scales it. 0 and 1 hold the value; 2–6 square variations; 7–10 rising and 11–14 falling saws (1–4 per step);
    /// 15 a short spike; 16–19 / 20–23 rising / falling exponential, 24–27 / 28–31 rising / falling charge curves
    /// (1–4 per step); 32 / 33 S-curve up / down; 34 triangle; 35 peak; 36 bump.
    /// </summary>
    public static double CurveShape(int curve, double t)
    {
        t = Math.Clamp(t, 0, 1);
        double Repeat(int k) => k == 1 ? t : t * k - Math.Floor(t * k - 1e-9);
        const double e = 4;
        double ExpUp(double u) => (Math.Exp(e * u) - 1) / (Math.Exp(e) - 1);
        double ChargeUp(double u) => (1 - Math.Exp(-e * u)) / (1 - Math.Exp(-e));
        return Math.Clamp(curve switch
        {
            <= 1 => 1,
            2 => t < 0.5 ? 1 : 0,
            3 => t < 0.5 ? 0 : 1,
            4 => t is < 0.25 or >= 0.75 ? 1 : 0,
            5 => t is >= 0.25 and < 0.75 ? 1 : 0,
            6 => t < 0.15 ? 1 : 0,
            >= 7 and <= 10 => Repeat(curve - 6),
            >= 11 and <= 14 => 1 - Repeat(curve - 10),
            15 => Math.Max(0, 1 - t / 0.12),
            >= 16 and <= 19 => ExpUp(Repeat(curve - 15)),
            >= 20 and <= 23 => ExpUp(1 - Repeat(curve - 19)),
            >= 24 and <= 27 => ChargeUp(Repeat(curve - 23)),
            >= 28 and <= 31 => ChargeUp(1 - Repeat(curve - 27)),
            32 => (1 - Math.Cos(Math.PI * t)) / 2,
            33 => (1 + Math.Cos(Math.PI * t)) / 2,
            34 => 1 - Math.Abs(2 * t - 1),
            35 => Math.Pow(1 - Math.Abs(2 * t - 1), 2.5),
            _ => 1 - Math.Pow(Math.Abs(2 * t - 1), 4),
        }, 0, 1);
    }

    // ---------------- the waveform over time ----------------

    /// <summary>
    /// How many cycles the graph shows: RATE 0–1023 spreads 1–32 cycles evenly on a log scale; with TEMPO SYNC the note
    /// value against two beats (1/4 → 2 cycles, 1/16 → 8, 1 → ½).
    /// </summary>
    public double Cycles(ToneData tone, int partial)
    {
        if (IsSynced(tone, partial))
        {
            var beats = NoteBeats(RateNote.Format(RateNote.Get(tone, partial)));
            return Math.Clamp(2 / beats, 0.25, 32);
        }
        return Math.Pow(2, Rate.Get(tone, partial) / 1023.0 * 5);
    }

    /// <summary>Length of a note value ("1/16T", "1/8.", "2") in beats (quarter notes).</summary>
    public static double NoteBeats(string note)
    {
        var factor = 1.0;
        if (note.EndsWith('T')) { factor = 2.0 / 3; note = note[..^1]; }
        else if (note.EndsWith('.')) { factor = 1.5; note = note[..^1]; }
        var parts = note.Split('/');
        var whole = parts.Length == 2
            ? double.Parse(parts[0], CultureInfo.InvariantCulture) / double.Parse(parts[1], CultureInfo.InvariantCulture)
            : double.Parse(parts[0], CultureInfo.InvariantCulture);
        return whole * 4 * factor;
    }

    /// <summary>Where the fade starts and ends (0–1 of the graph), after DELAY TIME, in the slots of the current fade mode.</summary>
    public (double Start, double DelayEnd, double FadeEnd) Timeline(ToneData tone, int partial)
    {
        var start = FadeMode.Get(tone, partial) >= 2 ? NoteOff : 0;
        var delayEnd = start + Delay.Get(tone, partial) / 1023.0 * SlotWidth;
        return (start, delayEnd, delayEnd + FadeTime.Get(tone, partial) / 1023.0 * SlotWidth);
    }

    /// <summary>How much of the LFO is applied at <paramref name="x"/> (0–1), from FADE MODE, DELAY TIME and FADE TIME.</summary>
    public double Amount(ToneData tone, int partial, double x)
    {
        var (_, delayEnd, fadeEnd) = Timeline(tone, partial);
        var fading = x < delayEnd ? 0 : x >= fadeEnd ? 1 : (x - delayEnd) / (fadeEnd - delayEnd);
        return FadeMode.Get(tone, partial) switch
        {
            0 => fading,                          // ON-IN: after the delay, fade in
            1 => 1 - fading,                      // ON-OUT: full at once, after the delay fade out
            2 => x < NoteOff ? 0 : fading,        // OFF-IN: nothing while held, fade in after the release
            _ => x < NoteOff ? 1 : 1 - fading,    // OFF-OUT: full while held, fade out after the release
        };
    }

    /// <summary>The LFO's value at <paramref name="x"/> (0–1 across the graph), −1…+1.</summary>
    public double ValueAt(ToneData tone, int partial, double x)
    {
        var start = KeyTrigger.Get(tone, partial) != 0 ? Phase.Get(tone, partial) / 4.0 : 0;
        var phase = start + x * Cycles(tone, partial);
        var o = (Offset.Get(tone, partial) - Offset.Center) / 100.0;
        var wave = WaveAt(tone, partial, phase);
        return Amount(tone, partial, x) * (wave + o) / (1 + Math.Abs(o));
    }

    /// <summary>The bare waveform at <paramref name="phase"/> (in cycles; 0–1 is the first cycle), −1…+1.</summary>
    public double WaveAt(ToneData tone, int partial, double phase)
    {
        var cycle = (int)Math.Floor(phase);
        var p = phase - cycle;
        return Waveform.Get(tone, partial) switch
        {
            0 => Math.Sin(2 * Math.PI * p),
            1 => Triangle(p),
            2 => 2 * p - 1,
            3 => 1 - 2 * p,
            4 => p < 0.5 ? 1 : -1,
            5 => Smooth(Random(2 * cycle + (p < 0.5 ? 0 : 1)), Random(2 * cycle + (p < 0.5 ? 1 : 2)), p < 0.5 ? 2 * p : 2 * p - 1), // RND
            6 => Math.Clamp(2 * Triangle(p), -1, 1),                                    // TRP
            7 => Random(cycle),                                                         // S&H
            8 => Chaos(phase),                                                          // CHS
            9 => Math.Sign(Math.Sin(2 * Math.PI * p)) * Math.Sqrt(Math.Abs(Math.Sin(2 * Math.PI * p))), // VSIN
            _ => StepAt(tone, partial, p),
        };
    }

    /// <summary>The STEP waveform at <paramref name="p"/> (0–1 through one cycle of all steps), −1…+1.</summary>
    public double StepAt(ToneData tone, int partial, double p)
    {
        var n = StepCount(tone, partial);
        var i = Math.Min((int)(p * n), n - 1);
        return StepValue(tone, partial, i) / 72.0 * CurveShape(Curve(tone, partial, i), p * n - i);
    }

    private static double Triangle(double p) => p < 0.25 ? 4 * p : p < 0.75 ? 2 - 4 * p : 4 * p - 4;

    private static double Smooth(double a, double b, double t) => a + (b - a) * (1 - Math.Cos(Math.PI * t)) / 2;

    // the same "random" values every time, so the picture doesn't flicker
    private static double Random(int n)
    {
        var h = (uint)(n * 374761393 + 668265263);
        h = (h ^ (h >> 13)) * 1274126177;
        return (h ^ (h >> 16)) / (double)uint.MaxValue * 2 - 1;
    }

    // two smooth random walks at uneven speeds, added
    private static double Chaos(double phase) => 0.6 * Walk(phase * 1.7) + 0.4 * Walk(phase * 4.3 + 50);

    private static double Walk(double x)
    {
        var k = (int)Math.Floor(x);
        return Smooth(Random(k), Random(k + 1), x - k);
    }

    // ---------------- dragging ----------------

    /// <summary>Sets DELAY TIME so the delay ends at <paramref name="x"/> (0–1 of the graph).</summary>
    public void DragDelay(ToneData tone, int partial, double x)
    {
        var (start, _, _) = Timeline(tone, partial);
        Delay.Set(tone, (int)Math.Round(Math.Clamp((x - start) / SlotWidth, 0, 1) * 1023), partial);
    }

    /// <summary>Sets FADE TIME so the fade ends at <paramref name="x"/> (0–1 of the graph).</summary>
    public void DragFade(ToneData tone, int partial, double x)
    {
        var (_, delayEnd, _) = Timeline(tone, partial);
        FadeTime.Set(tone, (int)Math.Round(Math.Clamp((x - delayEnd) / SlotWidth, 0, 1) * 1023), partial);
    }
}
