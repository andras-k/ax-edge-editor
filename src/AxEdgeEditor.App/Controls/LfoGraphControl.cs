using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// A partial's LFO (<see cref="LfoShape"/>) over time: the waveform, how DELAY TIME and FADE TIME bring it in or out
/// (dashed outline), OFFSET and the note release for the OFF fade modes. The ends of the delay and the fade can be
/// dragged sideways.
/// </summary>
public sealed class LfoGraphControl : Control
{
    public static readonly StyledProperty<LfoShape?> LfoProperty =
        AvaloniaProperty.Register<LfoGraphControl, LfoShape?>(nameof(Lfo));

    public static readonly StyledProperty<ToneData?> ToneProperty =
        AvaloniaProperty.Register<LfoGraphControl, ToneData?>(nameof(Tone));

    public static readonly StyledProperty<int> PartialProperty =
        AvaloniaProperty.Register<LfoGraphControl, int>(nameof(Partial), 1);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<LfoGraphControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<LfoGraphControl, int>(nameof(Version));

    public LfoShape? Lfo { get => GetValue(LfoProperty); set => SetValue(LfoProperty, value); }
    public ToneData? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public int Partial { get => GetValue(PartialProperty); set => SetValue(PartialProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#232831")), 1);
    private static readonly Pen SlotPen = new(new SolidColorBrush(Color.Parse("#2E3440")), 1, new DashStyle([3, 3], 0));
    private static readonly Pen ZeroPen = new(new SolidColorBrush(Color.Parse("#3A404A")), 1);
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#C9CED6"));
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas, Menlo");

    private const double PadX = 14, PadTop = 22, PadBottom = 20, HandleRadius = 5, HitRadius = 12;

    /// <summary>0 = none, 1 = end of the delay, 2 = end of the fade.</summary>
    private int _hover, _drag;

    static LfoGraphControl()
    {
        AffectsRender<LfoGraphControl>(LfoProperty, ToneProperty, PartialProperty, StrokeProperty, VersionProperty);
    }

    public LfoGraphControl() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, 150);

    private Rect Area => new(PadX, PadTop, Math.Max(1, Bounds.Width - 2 * PadX), Math.Max(1, Bounds.Height - PadTop - PadBottom));
    private double X(double x) => Area.X + x * Area.Width;
    private double Y(double v) => Area.Center.Y - Math.Clamp(v, -1.1, 1.1) * Area.Height / 2;

    /// <summary>The two handles in pixels: end of the delay and end of the fade, on the dashed outline.</summary>
    private (Point Delay, Point Fade)? Handles()
    {
        if (Lfo is not { } lfo || Tone is not { } tone) return null;
        var (_, delayEnd, fadeEnd) = lfo.Timeline(tone, Partial);
        return (new Point(X(delayEnd), Y(lfo.Amount(tone, Partial, delayEnd - 1e-6))),
                new Point(X(fadeEnd), Y(lfo.Amount(tone, Partial, fadeEnd + 1e-6))));
    }

    public override void Render(DrawingContext ctx)
    {
        ctx.DrawRectangle(Bg, null, new Rect(Bounds.Size), 8, 8);
        var a = Area;
        foreach (var v in new[] { 1.0, -1.0 })
            ctx.DrawLine(GridPen, new Point(a.Left, Y(v)), new Point(a.Right, Y(v)));
        ctx.DrawLine(ZeroPen, new Point(a.Left, a.Center.Y), new Point(a.Right, a.Center.Y));
        if (Lfo is not { } lfo || Tone is not { } tone) return;

        var stroke = Stroke ?? Brushes.White;
        var color = (stroke as ISolidColorBrush)?.Color ?? Colors.White;
        var (start, delayEnd, fadeEnd) = lfo.Timeline(tone, Partial);

        if (start > 0)
        {
            ctx.DrawLine(new Pen(LabelBrush, 1), new Point(X(start), a.Top), new Point(X(start), a.Bottom));
            ctx.DrawText(Text("NOTE OFF", LabelBrush), new Point(X(start) + 4, a.Bottom + 4));
        }
        foreach (var x in new[] { delayEnd, fadeEnd })
            ctx.DrawLine(SlotPen, new Point(X(x), a.Top), new Point(X(x), a.Bottom));
        var delayLabel = Text("DELAY", LabelBrush);
        if (X(delayEnd) - X(start) > delayLabel.Width + 6) ctx.DrawText(delayLabel, new Point(X(start) + 4, a.Bottom + 4 - (start > 0 ? 12 : 0)));

        // the outline: how much of the LFO is applied
        var outline = new StreamGeometry();
        using (var g = outline.Open())
        {
            for (var sign = 1; sign >= -1; sign -= 2)
            {
                g.BeginFigure(new Point(a.Left, Y(sign * lfo.Amount(tone, Partial, 0))), false);
                for (var i = 1; i <= 200; i++)
                {
                    var x = i / 200.0;
                    g.LineTo(new Point(X(x), Y(sign * lfo.Amount(tone, Partial, x))));
                }
            }
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.45), 1, new DashStyle([4, 3], 0)), outline);

        var curve = new StreamGeometry();
        var fill = new StreamGeometry();
        const int samples = 700;
        using (var g = curve.Open())
        using (var f = fill.Open())
        {
            f.BeginFigure(new Point(a.Left, a.Center.Y), true);
            for (var i = 0; i <= samples; i++)
            {
                var x = i / (double)samples;
                var p = new Point(X(x), Y(lfo.ValueAt(tone, Partial, x)));
                if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                f.LineTo(p);
            }
            f.LineTo(new Point(a.Right, a.Center.Y));
            f.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(color, 0.12), null, fill);
        ctx.DrawGeometry(null, new Pen(stroke, 1.8) { LineJoin = PenLineJoin.Round }, curve);

        if (Handles() is var (delay, fade))
        {
            DrawHandle(ctx, stroke, delay, _hover == 1 || _drag == 1);
            DrawHandle(ctx, stroke, fade, _hover == 2 || _drag == 2);
        }

        var shown = _drag != 0 ? _drag : _hover;
        var info = shown switch
        {
            1 => $"DELAY TIME {lfo.Delay.Get(tone, Partial)}",
            2 => $"FADE TIME {lfo.FadeTime.Get(tone, Partial)}   {lfo.FadeMode.Format(lfo.FadeMode.Get(tone, Partial))}",
            _ => $"{lfo.Waveform.Format(lfo.Waveform.Get(tone, Partial))}   RATE " + (lfo.IsSynced(tone, Partial)
                ? lfo.RateNote.Format(lfo.RateNote.Get(tone, Partial))
                : lfo.Rate.Get(tone, Partial).ToString(CultureInfo.InvariantCulture)),
        };
        ctx.DrawText(Text(info, ValueBrush), new Point(a.X, 4));
    }

    private static void DrawHandle(DrawingContext ctx, IBrush stroke, Point p, bool active)
    {
        var r = active ? HandleRadius + 1.5 : HandleRadius;
        ctx.DrawEllipse(active ? stroke : Bg, new Pen(stroke, 2), p, r, r);
    }

    private static FormattedText Text(string text, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, brush);

    private int HitTest(Point position)
    {
        if (Handles() is not var (delay, fade)) return 0;
        // the fade handle wins when both sit on the same spot (fade time 0), so the fade can be pulled out
        if (Point.Distance(fade, position) <= HitRadius) return 2;
        return Point.Distance(delay, position) <= HitRadius ? 1 : 0;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (_drag != 0)
        {
            DragTo(_drag, position);
            return;
        }
        var hover = HitTest(position);
        if (hover == _hover) return;
        _hover = hover;
        Cursor = new Cursor(hover != 0 ? StandardCursorType.SizeWestEast : StandardCursorType.Arrow);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _drag = HitTest(e.GetPosition(this));
        if (_drag == 0) return;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag == 0) return;
        _drag = 0;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_drag != 0 || _hover == 0) return;
        _hover = 0;
        InvalidateVisual();
    }

    /// <summary>Drags the end of the delay (1) or of the fade (2) to a position in pixels.</summary>
    public void DragTo(int handle, Point position)
    {
        if (Lfo is not { } lfo || Tone is not { } tone) return;
        var x = (position.X - Area.X) / Area.Width;
        if (handle == 1) lfo.DragDelay(tone, Partial, x);
        else if (handle == 2) lfo.DragFade(tone, Partial, x);
        InvalidateVisual();
    }
}
