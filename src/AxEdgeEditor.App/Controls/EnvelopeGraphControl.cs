using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// A partial's pitch, filter or amp envelope (<see cref="EnvelopeShape"/>) with points to drag, like Zenology's
/// VISUAL EDIT: sideways changes the time (T1–T4), up and down the level (L0–L4). The change goes straight into the
/// tone, so it plays live and makes the editor dirty like any other edit.
/// </summary>
public sealed class EnvelopeGraphControl : Control
{
    public static readonly StyledProperty<EnvelopeShape?> ShapeProperty =
        AvaloniaProperty.Register<EnvelopeGraphControl, EnvelopeShape?>(nameof(Shape));

    public static readonly StyledProperty<ToneData?> ToneProperty =
        AvaloniaProperty.Register<EnvelopeGraphControl, ToneData?>(nameof(Tone));

    public static readonly StyledProperty<int> PartialProperty =
        AvaloniaProperty.Register<EnvelopeGraphControl, int>(nameof(Partial), 1);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<EnvelopeGraphControl, IBrush?>(nameof(Stroke));

    /// <summary>Change this (bind to a counter) to redraw after the tone changed elsewhere.</summary>
    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<EnvelopeGraphControl, int>(nameof(Version));

    public EnvelopeShape? Shape { get => GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    public ToneData? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public int Partial { get => GetValue(PartialProperty); set => SetValue(PartialProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#232831")), 1);
    private static readonly Pen SustainPen = new(new SolidColorBrush(Color.Parse("#2E3440")), 1, new DashStyle([3, 3], 0));
    private static readonly Pen ZeroPen = new(new SolidColorBrush(Color.Parse("#3A404A")), 1);
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#C9CED6"));
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas, Menlo");

    private const double PadX = 14, PadTop = 22, PadBottom = 20, HandleRadius = 5, HitRadius = 12;

    private int _hover = -1;
    private int _drag = -1;

    static EnvelopeGraphControl()
    {
        AffectsRender<EnvelopeGraphControl>(ShapeProperty, ToneProperty, PartialProperty, StrokeProperty, VersionProperty);
    }

    public EnvelopeGraphControl()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, 170);

    private Rect Area => new(PadX, PadTop, Math.Max(1, Bounds.Width - 2 * PadX), Math.Max(1, Bounds.Height - PadTop - PadBottom));

    private Point ToScreen(EnvelopePoint p)
    {
        var a = Area;
        return new Point(a.X + p.X * a.Width, a.Bottom - p.Y * a.Height);
    }

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.DrawRectangle(Bg, null, bounds, 8, 8);
        var a = Area;

        // slots T1 | T2 | T3 | sustain | T4
        double[] edges = [EnvelopeShape.SlotWidth, 2 * EnvelopeShape.SlotWidth, 3 * EnvelopeShape.SlotWidth,
            3 * EnvelopeShape.SlotWidth + EnvelopeShape.SustainWidth];
        for (var i = 0; i < edges.Length; i++)
        {
            var x = a.X + edges[i] * a.Width;
            ctx.DrawLine(i == 2 || i == 3 ? SustainPen : GridPen, new Point(x, a.Top), new Point(x, a.Bottom));
        }
        string[] slotNames = ["T1", "T2", "T3", "", "T4"];
        double[] slotStarts = [0, EnvelopeShape.SlotWidth, 2 * EnvelopeShape.SlotWidth, 3 * EnvelopeShape.SlotWidth,
            3 * EnvelopeShape.SlotWidth + EnvelopeShape.SustainWidth];
        for (var i = 0; i < slotNames.Length; i++)
        {
            if (slotNames[i].Length == 0) continue;
            var t = Text(slotNames[i], LabelBrush);
            ctx.DrawText(t, new Point(a.X + slotStarts[i] * a.Width + 4, a.Bottom + 4));
        }
        var sustain = Text("SUSTAIN", LabelBrush);
        ctx.DrawText(sustain, new Point(a.X + (slotStarts[3] + EnvelopeShape.SustainWidth / 2) * a.Width - sustain.Width / 2, a.Bottom + 4));

        if (Shape is not { } shape || Tone is not { } tone) return;
        ctx.DrawLine(shape.Bipolar ? ZeroPen : GridPen, new Point(a.X, shape.Bipolar ? a.Center.Y : a.Bottom),
            new Point(a.Right, shape.Bipolar ? a.Center.Y : a.Bottom));

        var points = shape.Points(tone, Partial);
        var stroke = Stroke ?? Brushes.White;
        var baseY = shape.Bipolar ? a.Center.Y : a.Bottom;

        var fill = new StreamGeometry();
        using (var g = fill.Open())
        {
            g.BeginFigure(new Point(ToScreen(points[0]).X, baseY), true);
            foreach (var p in points) g.LineTo(ToScreen(p));
            g.LineTo(new Point(ToScreen(points[^1]).X, baseY));
            g.EndFigure(true);
        }
        var color = (stroke as ISolidColorBrush)?.Color ?? Colors.White;
        ctx.DrawGeometry(new SolidColorBrush(color, 0.16), null, fill);

        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(ToScreen(points[0]), false);
            foreach (var p in points.Skip(1)) g.LineTo(ToScreen(p));
        }
        ctx.DrawGeometry(null, new Pen(stroke, 2) { LineJoin = PenLineJoin.Round }, line);

        for (var i = 0; i < points.Count; i++)
        {
            if (!IsHandle(points[i])) continue;
            var active = i == _drag || i == _hover;
            ctx.DrawEllipse(active ? stroke : Bg, new Pen(stroke, 2), ToScreen(points[i]),
                active ? HandleRadius + 1.5 : HandleRadius, active ? HandleRadius + 1.5 : HandleRadius);
        }

        // values of the point under the mouse (or being dragged), top left
        var shown = _drag >= 0 ? _drag : _hover;
        if (shown >= 0 && shown < points.Count)
        {
            var p = points[shown];
            var parts = new[]
            {
                p.Time is { } time ? $"{p.Label} {time.Format(time.Get(tone, Partial))}" : null,
                p.Level is { } level ? $"{LevelName(p.Level)} {level.Format(level.Get(tone, Partial))}" : null,
            }.Where(s => s is not null);
            ctx.DrawText(Text(string.Join("   ", parts), ValueBrush), new Point(a.X, 4));
        }
    }

    private static string LevelName(ToneParameter level) => level.Label.Split('/')[0];

    private static bool IsHandle(EnvelopePoint p) => p.Time is not null || p.Level is not null;

    private static FormattedText Text(string text, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, brush);

    private int HitTest(Point position)
    {
        if (Shape is not { } shape || Tone is not { } tone) return -1;
        var points = shape.Points(tone, Partial);
        var best = -1;
        var bestDistance = HitRadius;
        for (var i = 0; i < points.Count; i++)
        {
            if (!IsHandle(points[i])) continue;
            var d = Point.Distance(ToScreen(points[i]), position);
            if (d <= bestDistance) { best = i; bestDistance = d; }
        }
        return best;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (_drag >= 0)
        {
            MoveTo(position);
            return;
        }
        var hover = HitTest(position);
        if (hover == _hover) return;
        _hover = hover;
        Cursor = new Cursor(hover >= 0 ? StandardCursorType.Hand : StandardCursorType.Arrow);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _drag = HitTest(e.GetPosition(this));
        if (_drag < 0) return;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag < 0) return;
        _drag = -1;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_drag >= 0 || _hover < 0) return;
        _hover = -1;
        InvalidateVisual();
    }

    /// <summary>Drags point <paramref name="index"/> to a position in pixels (also used by the screenshot tool).</summary>
    public void Drag(int index, Point position)
    {
        _drag = index;
        MoveTo(position);
        _drag = -1;
    }

    private void MoveTo(Point position)
    {
        if (Shape is not { } shape || Tone is not { } tone) return;
        var a = Area;
        shape.Move(tone, Partial, _drag, (position.X - a.X) / a.Width, (a.Bottom - position.Y) / a.Height);
        InvalidateVisual();
    }
}
