namespace AxEdgeEditor.Core.Model;

/// <summary>
/// One point of an envelope graph. <see cref="X"/> and <see cref="Y"/> are 0–1 (left→right, bottom→top);
/// <see cref="Time"/> and <see cref="Level"/> are the parameters a drag changes (null where the point is fixed).
/// </summary>
public sealed record EnvelopePoint(double X, double Y, ToneParameter? Time, ToneParameter? Level, string Label);

/// <summary>
/// A partial's pitch, filter or amp envelope as a graph, like Zenology's VISUAL EDIT: five fixed-width slots for
/// T1, T2, T3, the sustain and T4, so a point moves only with its own time and the graph doesn't rescale while
/// dragging. Times are drawn linearly in their raw value (0–1023); Roland doesn't document milliseconds.
/// </summary>
public sealed class EnvelopeShape
{
    /// <summary>Width of one time slot (T1, T2, T3, T4); the sustain slot is half of it.</summary>
    public const double SlotWidth = 1 / 4.5;
    public const double SustainWidth = SlotWidth / 2;

    public string Name { get; }
    /// <summary>Pitch: the levels go both ways around the middle line.</summary>
    public bool Bipolar { get; }
    /// <summary>Amp: starts at 0 (no L0) and ends at 0 (no L4).</summary>
    public bool StartsAndEndsAtZero { get; }

    private readonly ToneParameter[] _times;
    private readonly ToneParameter?[] _levels; // L0..L4

    private EnvelopeShape(string name, string section, bool bipolar, bool zeroEnds)
    {
        Name = name;
        Bipolar = bipolar;
        StartsAndEndsAtZero = zeroEnds;
        ToneParameter P(string label) => ToneParameters.All.Single(p => p.Section == section && p.Label == label);
        _times = [P("T1/ATTACK"), P("T2"), P("T3/DECAY"), P("T4/RELEASE")];
        _levels = zeroEnds
            ? [null, P("L1"), P("L2"), P("L3/SUSTAIN"), null]
            : [P("L0"), P("L1"), P("L2"), P("L3/SUSTAIN"), P("L4")];
    }

    public static EnvelopeShape Pitch { get; } = new("PITCH ENV", "PITCH ENV", bipolar: true, zeroEnds: false);
    public static EnvelopeShape Filter { get; } = new("FILTER ENV", "FILTER ENV", bipolar: false, zeroEnds: false);
    public static EnvelopeShape Amp { get; } = new("AMP ENV", "AMP ENV", bipolar: false, zeroEnds: true);

    public IReadOnlyList<ToneParameter> Times => _times;

    /// <summary>
    /// The points in drawing order: start (L0), after T1 (L1), after T2 (L2), after T3 (L3), end of sustain (L3 again,
    /// not draggable), after T4 (L4).
    /// </summary>
    public IReadOnlyList<EnvelopePoint> Points(ToneData tone, int partial)
    {
        var t = _times.Select(p => Fraction(p, p.Get(tone, partial))).ToArray();
        double L(int i) => _levels[i] is { } p ? LevelToY(p, p.Get(tone, partial)) : 0;
        var x1 = t[0] * SlotWidth;
        var x2 = SlotWidth + t[1] * SlotWidth;
        var x3 = 2 * SlotWidth + t[2] * SlotWidth;
        var sustainEnd = 3 * SlotWidth + SustainWidth;
        var x4 = sustainEnd + t[3] * SlotWidth;
        return
        [
            new(0, L(0), null, _levels[0], "L0"),
            new(x1, L(1), _times[0], _levels[1], "T1"),
            new(x2, L(2), _times[1], _levels[2], "T2"),
            new(x3, L(3), _times[2], _levels[3], "T3"),
            new(sustainEnd, L(3), null, null, ""),
            new(x4, L(4), _times[3], _levels[4], "T4"),
        ];
    }

    /// <summary>Where the slot of point <paramref name="index"/> starts (its time is measured from there).</summary>
    public static double SlotStart(int index) => index switch
    {
        1 => 0,
        2 => SlotWidth,
        3 => 2 * SlotWidth,
        5 => 3 * SlotWidth + SustainWidth,
        _ => 0,
    };

    /// <summary>
    /// Moves point <paramref name="index"/> to (x, y) in 0–1 coordinates: its time follows x within its slot, its level
    /// follows y. Returns false when the point can't be moved.
    /// </summary>
    public bool Move(ToneData tone, int partial, int index, double x, double y)
    {
        var points = Points(tone, partial);
        if (index < 0 || index >= points.Count) return false;
        var point = points[index];
        if (point.Time is null && point.Level is null) return false;
        if (point.Time is { } time)
        {
            var fraction = Math.Clamp((x - SlotStart(index)) / SlotWidth, 0, 1);
            time.Set(tone, (int)Math.Round(time.Min + fraction * (time.Max - time.Min)), partial);
        }
        if (point.Level is { } level) level.Set(tone, YToLevel(level, y), partial);
        return true;
    }

    private static double Fraction(ToneParameter p, int raw) => p.Max == p.Min ? 0 : (double)(raw - p.Min) / (p.Max - p.Min);

    private double LevelToY(ToneParameter p, int raw) => Math.Clamp(Fraction(p, raw), 0, 1);

    private static int YToLevel(ToneParameter p, double y) =>
        (int)Math.Round(p.Min + Math.Clamp(y, 0, 1) * (p.Max - p.Min));

    /// <summary>The value of a level as Zenology shows it ("+512" for pitch, "800" for the others).</summary>
    public static string FormatLevel(ToneParameter p, int raw) => p.Format(raw);
}
