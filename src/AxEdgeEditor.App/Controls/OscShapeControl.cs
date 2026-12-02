using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// Two cycles of a partial's oscillator (<see cref="OscillatorShape"/>): the VA waveform with its pulse width (the point
/// in the middle of the first cycle can be dragged sideways) and the range PWM moves it through (dashed), the detuned
/// saws of a SuperSAW, or noise.
/// </summary>
public sealed class OscShapeControl : Control
{
    public static readonly StyledProperty<ToneData?> ToneProperty =
        AvaloniaProperty.Register<OscShapeControl, ToneData?>(nameof(Tone));

    public static readonly StyledProperty<int> PartialProperty =
        AvaloniaProperty.Register<OscShapeControl, int>(nameof(Partial), 1);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<OscShapeControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<OscShapeControl, int>(nameof(Version));

    public ToneData? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public int Partial { get => GetValue(PartialProperty); set => SetValue(PartialProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#232831")), 1);
    private static readonly Pen ZeroPen = new(new SolidColorBrush(Color.Parse("#3A404A")), 1);
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#C9CED6"));
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas, Menlo");

    private const double PadX = 14, PadTop = 22, PadBottom = 12, HandleRadius = 5, HitRadius = 12, Cycles = 2;

    private bool _hover, _drag;

    static OscShapeControl()
    {
        AffectsRender<OscShapeControl>(ToneProperty, PartialProperty, StrokeProperty, VersionProperty);
    }

    public OscShapeControl() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, 130);

    private Rect Area => new(PadX, PadTop, Math.Max(1, Bounds.Width - 2 * PadX), Math.Max(1, Bounds.Height - PadTop - PadBottom));
    private double Y(double v) => Area.Center.Y - Math.Clamp(v, -1.05, 1.05) * Area.Height / 2;
    private double PhaseAt(double x) => (x - Area.X) / Area.Width * Cycles;

    private bool IsVa => Tone is { } tone && OscillatorShape.Type.Get(tone, Partial) == OscillatorShape.Va;

    /// <summary>The pulse-width point: where the first half of the first cycle ends.</summary>
    private Point? Handle() => IsVa && Tone is { } tone
        ? new Point(Area.X + OscillatorShape.Duty(OscillatorShape.PulseWidth.Get(tone, Partial)) / Cycles * Area.Width, Area.Center.Y)
        : null;

    public override void Render(DrawingContext ctx)
    {
        ctx.DrawRectangle(Bg, null, new Rect(Bounds.Size), 8, 8);
        var a = Area;
        ctx.DrawLine(GridPen, new Point(a.X + a.Width / 2, a.Top), new Point(a.X + a.Width / 2, a.Bottom));
        ctx.DrawLine(ZeroPen, new Point(a.Left, a.Center.Y), new Point(a.Right, a.Center.Y));
        if (Tone is not { } tone || !OscillatorShape.HasShape(tone, Partial)) return;
        var stroke = Stroke ?? Brushes.White;
        var color = (stroke as ISolidColorBrush)?.Color ?? Colors.White;
        var type = OscillatorShape.Type.Get(tone, Partial);
        string info;

        if (type == OscillatorShape.Va)
        {
            var (low, high) = OscillatorShape.PwmRange(tone, Partial);
            var pw = OscillatorShape.PulseWidth.Get(tone, Partial);
            if (low != high)
            {
                var ghost = new Pen(new SolidColorBrush(color, 0.4), 1, new DashStyle([3, 3], 0));
                foreach (var w in new[] { low, high })
                    ctx.DrawGeometry(null, ghost, Curve(x => OscillatorShape.VaAt(tone, Partial, PhaseAt(x), w), 400));
            }
            DrawMain(ctx, stroke, color, Curve(x => OscillatorShape.VaAt(tone, Partial, PhaseAt(x)), 600));
            if (Handle() is { } h)
            {
                var r = _hover || _drag ? HandleRadius + 1.5 : HandleRadius;
                ctx.DrawEllipse(_hover || _drag ? stroke : Bg, new Pen(stroke, 2), h, r, r);
            }
            info = $"{OscillatorShape.Name(tone, Partial)}   PW {pw} ({OscillatorShape.Duty(pw) * 100:0}%)" +
                   (low != high ? $"   PWM {low}–{high}" : "");
        }
        else if (type == OscillatorShape.SuperSaw)
        {
            var thin = new Pen(new SolidColorBrush(color, 0.3), 1);
            for (var v = 0; v < OscillatorShape.SuperSawVoices; v++)
            {
                var voice = v;
                ctx.DrawGeometry(null, thin, Curve(x => OscillatorShape.SuperSawAt(tone, Partial, voice, PhaseAt(x)), 500));
            }
            DrawMain(ctx, stroke, color, Curve(x => OscillatorShape.SuperSawMix(tone, Partial, PhaseAt(x)), 600));
            info = $"SuperSAW   DETUNE {OscillatorShape.Detune.Get(tone, Partial)}";
        }
        else
        {
            DrawMain(ctx, stroke, color, Curve(x => OscillatorShape.NoiseAt(PhaseAt(x)), 400));
            info = "Noise";
        }
        ctx.DrawText(new FormattedText(info, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, ValueBrush), new Point(a.X, 4));
    }

    private static void DrawMain(DrawingContext ctx, IBrush stroke, Color color, StreamGeometry curve) =>
        ctx.DrawGeometry(null, new Pen(stroke, 1.8) { LineJoin = PenLineJoin.Round }, curve);

    private StreamGeometry Curve(Func<double, double> valueAtX, int samples)
    {
        var a = Area;
        var g = new StreamGeometry();
        using var c = g.Open();
        for (var i = 0; i <= samples; i++)
        {
            var x = a.X + i / (double)samples * a.Width;
            var p = new Point(x, Y(valueAtX(x)));
            if (i == 0) c.BeginFigure(p, false); else c.LineTo(p);
        }
        return g;
    }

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
        Cursor = new Cursor(hover ? StandardCursorType.SizeWestEast : StandardCursorType.Arrow);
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

    /// <summary>Sets PULSE WIDTH from the pulse-width point's x position in pixels (VA only).</summary>
    public void DragTo(Point position)
    {
        if (!IsVa || Tone is not { } tone) return;
        var duty = Math.Clamp((position.X - Area.X) / Area.Width * Cycles, 0, 1);
        OscillatorShape.PulseWidth.Set(tone, (int)Math.Round(duty * 128), Partial);
        InvalidateVisual();
    }
}
