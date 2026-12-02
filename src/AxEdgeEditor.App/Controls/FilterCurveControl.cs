using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// A partial's filter (<see cref="FilterResponse"/>) as an approximate curve, 20 Hz – 20 kHz, +24 … −48 dB. The point
/// at the cutoff can be dragged: sideways = CUTOFF, up and down = RESONANCE (like Zenology's filter graph).
/// </summary>
public sealed class FilterCurveControl : Control
{
    public static readonly StyledProperty<ToneData?> ToneProperty =
        AvaloniaProperty.Register<FilterCurveControl, ToneData?>(nameof(Tone));

    public static readonly StyledProperty<int> PartialProperty =
        AvaloniaProperty.Register<FilterCurveControl, int>(nameof(Partial), 1);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<FilterCurveControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<FilterCurveControl, int>(nameof(Version));

    public ToneData? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public int Partial { get => GetValue(PartialProperty); set => SetValue(PartialProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#232831")), 1);
    private static readonly Pen ZeroPen = new(new SolidColorBrush(Color.Parse("#3A404A")), 1);
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#C9CED6"));
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas, Menlo");

    private const double MaxDb = 24, MinDb = -48, PadTop = 22, PadBottom = 18, HandleRadius = 6, HitRadius = 14;

    private bool _hover, _drag;

    static FilterCurveControl()
    {
        AffectsRender<FilterCurveControl>(ToneProperty, PartialProperty, StrokeProperty, VersionProperty);
    }

    public FilterCurveControl() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, 170);

    private Rect Area => new(0, PadTop, Math.Max(1, Bounds.Width), Math.Max(1, Bounds.Height - PadTop - PadBottom));
    private double X(double hz) => Area.X + Math.Log10(hz / 20) / 3 * Area.Width;
    private double Hz(double x) => 20 * Math.Pow(1000, Math.Clamp((x - Area.X) / Area.Width, 0, 1));
    private double Y(double db) => Area.Top + (MaxDb - Math.Clamp(db, MinDb, MaxDb)) / (MaxDb - MinDb) * Area.Height;

    private Point? Handle()
    {
        if (Tone is not { } tone) return null;
        var filter = new FilterResponse(tone, Partial);
        if (!filter.Switch) return null;
        // height above 0 dB = resonance, the same scale a drag uses
        return new Point(X(filter.CutoffHzValue), Y(FilterResponse.Resonance.Get(tone, Partial) / 1023.0 * MaxDb));
    }

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.DrawRectangle(Bg, null, bounds, 8, 8);
        var a = Area;
        foreach (var hz in new[] { 100, 1000, 10000 })
        {
            var x = X(hz);
            ctx.DrawLine(GridPen, new Point(x, a.Top), new Point(x, a.Bottom));
            ctx.DrawText(Text(hz >= 1000 ? $"{hz / 1000}k" : $"{hz}", LabelBrush), new Point(x + 3, a.Bottom + 3));
        }
        foreach (var db in new[] { 12, -12, -24, -36 })
            ctx.DrawLine(GridPen, new Point(a.Left, Y(db)), new Point(a.Right, Y(db)));
        ctx.DrawLine(ZeroPen, new Point(a.Left, Y(0)), new Point(a.Right, Y(0)));

        if (Tone is not { } tone) return;
        var filter = new FilterResponse(tone, Partial);
        var stroke = Stroke ?? Brushes.White;
        var color = (stroke as ISolidColorBrush)?.Color ?? Colors.White;

        var curve = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var g = curve.Open())
        using (var f = fill.Open())
        {
            f.BeginFigure(new Point(a.Left, a.Bottom), true);
            for (var i = 0; i <= 160; i++)
            {
                var hz = 20 * Math.Pow(1000, i / 160.0);
                var p = new Point(X(hz), Y(filter.ResponseDb(hz)));
                if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                f.LineTo(p);
            }
            f.LineTo(new Point(a.Right, a.Bottom));
            f.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(color, 0.14), null, fill);
        ctx.DrawGeometry(null, filter.Switch ? new Pen(stroke, 2) { LineJoin = PenLineJoin.Round } : new Pen(LabelBrush, 1.5, new DashStyle([4, 3], 0)), curve);

        if (Handle() is { } h)
        {
            var active = _hover || _drag;
            var r = active ? HandleRadius + 1.5 : HandleRadius;
            ctx.DrawEllipse(active ? stroke : Bg, new Pen(stroke, 2), h, r, r);
        }

        var info = filter.Switch
            ? $"{filter.TypeName}   CUTOFF {FilterResponse.Cutoff.Get(tone, Partial)}   RESONANCE {FilterResponse.Resonance.Get(tone, Partial)}"
            : filter.TypeName;
        ctx.DrawText(Text(info, ValueBrush), new Point(8, 4));
    }

    private static FormattedText Text(string text, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, brush);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (_drag)
        {
            DragTo(position);
            return;
        }
        var hover = Handle() is { } h && Point.Distance(h, position) <= HitRadius;
        if (hover == _hover) return;
        _hover = hover;
        Cursor = new Cursor(hover ? StandardCursorType.Hand : StandardCursorType.Arrow);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (Handle() is not { } h || Point.Distance(h, e.GetPosition(this)) > HitRadius) return;
        _drag = true;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_drag) return;
        _drag = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_drag || !_hover) return;
        _hover = false;
        InvalidateVisual();
    }

    /// <summary>Moves the cutoff point to a position in pixels: x = cutoff, height above 0 dB = resonance.</summary>
    public void DragTo(Point position)
    {
        if (Tone is not { } tone) return;
        FilterResponse.Cutoff.Set(tone, FilterResponse.CutoffRaw(Hz(position.X)), Partial);
        var above = Math.Clamp((Y(0) - position.Y) / (Y(0) - Y(MaxDb)), 0, 1);
        FilterResponse.Resonance.Set(tone, (int)Math.Round(above * 1023), Partial);
        InvalidateVisual();
    }
}
