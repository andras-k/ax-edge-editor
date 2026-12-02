using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// The key or velocity range (<see cref="PartialRange"/>) of all four partials, one lane each, like Zenology's RANGE
/// page: full height between LOWER and UPPER, sloping over the fades. Drag an edge sideways for LOWER / UPPER, the
/// end of a slope for the fade. A partial that is a modulator in a STRUCTURE pair follows its carrier's range.
/// </summary>
public sealed class RangeControl : Control
{
    public static readonly StyledProperty<PartialRange?> RangeProperty =
        AvaloniaProperty.Register<RangeControl, PartialRange?>(nameof(Range));

    public static readonly StyledProperty<ToneData?> ToneProperty =
        AvaloniaProperty.Register<RangeControl, ToneData?>(nameof(Tone));

    public static readonly StyledProperty<int> SelectedPartialProperty =
        AvaloniaProperty.Register<RangeControl, int>(nameof(SelectedPartial), 1, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<RangeControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<RangeControl, int>(nameof(Version));

    public PartialRange? Range { get => GetValue(RangeProperty); set => SetValue(RangeProperty, value); }
    public ToneData? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public int SelectedPartial { get => GetValue(SelectedPartialProperty); set => SetValue(SelectedPartialProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly IBrush LaneBg = new SolidColorBrush(Color.Parse("#181C22"));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#232831")), 1);
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#C9CED6"));
    private static readonly IBrush WhiteKey = new SolidColorBrush(Color.Parse("#AEB4BD"));
    private static readonly IBrush BlackKey = new SolidColorBrush(Color.Parse("#1D222A"));
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas, Menlo");

    private const double PadLeft = 30, PadRight = 10, Top = 20, Lane = 18, LaneGap = 3, HitRadius = 8;

    private (int Partial, PartialRange.Handle Handle)? _hover, _drag;

    static RangeControl()
    {
        AffectsRender<RangeControl>(RangeProperty, ToneProperty, SelectedPartialProperty, StrokeProperty, VersionProperty);
    }

    public RangeControl() => ClipToBounds = true;

    private bool IsKey => Range == PartialRange.Key;
    private double Bottom => Top + 4 * (Lane + LaneGap);

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, Bottom + (IsKey ? 22 : 16));

    private double LaneWidth => Math.Max(1, Bounds.Width - PadLeft - PadRight);
    private double X(double value) => PadLeft + (value - (Range?.Min ?? 0) + 0.5) / (PartialRange.Max - (Range?.Min ?? 0) + 1) * LaneWidth;
    private int ValueAt(double x) => (int)Math.Round((x - PadLeft) / LaneWidth * (PartialRange.Max - (Range?.Min ?? 0) + 1) - 0.5 + (Range?.Min ?? 0));
    private Rect LaneRect(int partial) => new(PadLeft, Top + (partial - 1) * (Lane + LaneGap), LaneWidth, Lane);

    /// <summary>The partial whose range counts for <paramref name="partial"/> (its carrier when it is a modulator).</summary>
    private int Source(ToneData tone, int partial) => ToneStructure.IsModulator(tone, partial) ? partial - 1 : partial;

    private Point HandlePoint(ToneData tone, int partial, PartialRange.Handle handle)
    {
        var (lower, upper, fadeLower, fadeUpper) = Range!.Get(tone, partial);
        var lane = LaneRect(partial);
        return handle switch
        {
            PartialRange.Handle.Lower => new Point(X(lower) - 0.5 * Step, lane.Top + 4),
            PartialRange.Handle.Upper => new Point(X(upper) + 0.5 * Step, lane.Top + 4),
            PartialRange.Handle.FadeLower => new Point(X(lower - fadeLower) - 0.5 * Step, lane.Bottom - 2),
            _ => new Point(X(upper + fadeUpper) + 0.5 * Step, lane.Bottom - 2),
        };
    }

    private double Step => LaneWidth / (PartialRange.Max - (Range?.Min ?? 0) + 1);

    public override void Render(DrawingContext ctx)
    {
        ctx.DrawRectangle(Bg, null, new Rect(Bounds.Size), 8, 8);
        if (Range is not { } range || Tone is not { } tone) return;
        var accent = Stroke ?? Brushes.White;
        var color = (accent as ISolidColorBrush)?.Color ?? Colors.White;

        // grid: octaves (C) or velocity steps of 16
        var marks = IsKey ? new[] { 24, 36, 48, 60, 72, 84, 96, 108 } : new[] { 16, 32, 48, 64, 80, 96, 112 };
        foreach (var m in marks)
            ctx.DrawLine(GridPen, new Point(X(m) - 0.5 * Step, Top - 2), new Point(X(m) - 0.5 * Step, Bottom));

        for (var n = 1; n <= 4; n++)
        {
            var lane = LaneRect(n);
            ctx.DrawRectangle(n == SelectedPartial ? new SolidColorBrush(color, 0.08) : LaneBg, null, lane, 3, 3);
            ctx.DrawText(Text($"P{n}", n == SelectedPartial ? accent : LabelBrush), new Point(6, lane.Center.Y - 6));
            var source = Source(tone, n);
            var sounds = ToneStructure.Sounds(tone, n);
            var follows = source != n;
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(new Point(lane.Left, lane.Bottom), true);
                for (var v = range.Min; v <= PartialRange.Max; v++)
                {
                    var y = lane.Bottom - range.Level(tone, source, v) * (lane.Height - 3);
                    g.LineTo(new Point(X(v) - 0.5 * Step, y));
                    g.LineTo(new Point(X(v) + 0.5 * Step, y));
                }
                g.LineTo(new Point(lane.Right, lane.Bottom));
                g.EndFigure(true);
            }
            var alpha = sounds ? 1 : 0.35;
            ctx.DrawGeometry(new SolidColorBrush(color, 0.35 * alpha), follows
                ? new Pen(new SolidColorBrush(color, 0.7 * alpha), 1, new DashStyle([3, 3], 0))
                : new Pen(new SolidColorBrush(color, alpha), 1.4), shape);
            if (follows)
                ctx.DrawText(Text($"= P{source}", LabelBrush), new Point(lane.Right - 34, lane.Center.Y - 6));
            else if (sounds)
                foreach (var h in Enum.GetValues<PartialRange.Handle>())
                {
                    var active = _hover == (n, h) || _drag == (n, h);
                    var p = HandlePoint(tone, n, h);
                    if (h is PartialRange.Handle.Lower or PartialRange.Handle.Upper)
                        ctx.DrawRectangle(active ? accent : Bg, new Pen(accent, 1.5), new Rect(p.X - 3, lane.Top + 1, 6, lane.Height - 2), 2, 2);
                    else
                        ctx.DrawEllipse(active ? accent : Bg, new Pen(accent, 1.3), p, active ? 4 : 3, active ? 4 : 3);
                }
        }

        if (IsKey) DrawKeyboard(ctx);
        else
            foreach (var m in new[] { 1, 64, 127 })
                ctx.DrawText(Text(m.ToString(CultureInfo.InvariantCulture), LabelBrush), new Point(X(m) - 6, Bottom + 2));

        var shown = _drag ?? _hover;
        var info = range.Name;
        if (shown is var (partial, _))
        {
            var (lower, upper, fadeLower, fadeUpper) = range.Get(tone, partial);
            info = $"{range.Name}  P{partial}  {range.Lower.Format(lower)}–{range.Upper.Format(upper)}   FADE {fadeLower} / {fadeUpper}";
        }
        ctx.DrawText(Text(info, ValueBrush), new Point(PadLeft, 3));
    }

    private void DrawKeyboard(DrawingContext ctx)
    {
        var y = Bottom + 2;
        for (var k = 0; k <= 127; k++)
        {
            var black = (k % 12) is 1 or 3 or 6 or 8 or 10;
            ctx.DrawRectangle(black ? BlackKey : WhiteKey, null, new Rect(X(k) - 0.5 * Step, y, Math.Max(1, Step - 0.3), black ? 6 : 9));
        }
        foreach (var c in new[] { 24, 48, 72, 96 })
            ctx.DrawText(Text(Notes.Name(c), LabelBrush), new Point(X(c) - 0.5 * Step + 1, y + 9));
    }

    private static FormattedText Text(string text, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, brush);

    private (int, PartialRange.Handle)? HitTest(Point position)
    {
        if (Range is null || Tone is not { } tone) return null;
        (int, PartialRange.Handle)? best = null;
        var bestDistance = HitRadius;
        for (var n = 1; n <= 4; n++)
        {
            if (!LaneRect(n).Inflate(2).Contains(position) || Source(tone, n) != n) continue;
            foreach (var h in Enum.GetValues<PartialRange.Handle>())
            {
                var p = HandlePoint(tone, n, h);
                // the edges are bars over the whole lane: only the distance sideways counts
                var d = h is PartialRange.Handle.Lower or PartialRange.Handle.Upper ? Math.Abs(p.X - position.X) : Point.Distance(p, position);
                if (d <= bestDistance) { best = (n, h); bestDistance = d; }
            }
        }
        return best;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (_drag is var (partial, handle))
        {
            DragTo(partial, handle, position.X);
            return;
        }
        var hover = HitTest(position);
        if (hover == _hover) return;
        _hover = hover;
        Cursor = new Cursor(hover is null ? StandardCursorType.Arrow : StandardCursorType.SizeWestEast);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var position = e.GetPosition(this);
        _drag = HitTest(position);
        if (_drag is var (partial, _))
        {
            SelectedPartial = partial;
            e.Pointer.Capture(this);
        }
        else
            for (var n = 1; n <= 4; n++)
                if (LaneRect(n).Contains(position)) SelectedPartial = n;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag is null) return;
        _drag = null;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_drag is not null || _hover is null) return;
        _hover = null;
        InvalidateVisual();
    }

    /// <summary>Moves one edge of a partial's range to the key or velocity under <paramref name="x"/> (pixels).</summary>
    public void DragTo(int partial, PartialRange.Handle handle, double x)
    {
        if (Range is not { } range || Tone is not { } tone) return;
        _hover = (partial, handle);
        range.Move(tone, partial, handle, ValueAt(x));
        InvalidateVisual();
    }

    /// <summary>The x position (pixels) of a key or velocity value.</summary>
    public double XOf(int value) => X(value);
}
