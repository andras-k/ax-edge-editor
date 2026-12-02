using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// The 16 steps of a STEP LFO, like Zenology's step editor: drag a step up or down for its value (−72…+72; dragging
/// across steps draws them), click the top strip to set STEP LENGTH, click a step's number to choose its curve.
/// </summary>
public sealed class StepLfoControl : Control
{
    public static readonly StyledProperty<LfoShape?> LfoProperty =
        AvaloniaProperty.Register<StepLfoControl, LfoShape?>(nameof(Lfo));

    public static readonly StyledProperty<ToneData?> ToneProperty =
        AvaloniaProperty.Register<StepLfoControl, ToneData?>(nameof(Tone));

    public static readonly StyledProperty<int> PartialProperty =
        AvaloniaProperty.Register<StepLfoControl, int>(nameof(Partial), 1);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<StepLfoControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<StepLfoControl, int>(nameof(Version));

    public LfoShape? Lfo { get => GetValue(LfoProperty); set => SetValue(LfoProperty, value); }
    public ToneData? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public int Partial { get => GetValue(PartialProperty); set => SetValue(PartialProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly IBrush StripBg = new SolidColorBrush(Color.Parse("#1B1F26"));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#232831")), 1);
    private static readonly Pen ZeroPen = new(new SolidColorBrush(Color.Parse("#3A404A")), 1);
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#C9CED6"));
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas, Menlo");

    private const double PadX = 14, InfoHeight = 18, LengthHeight = 10, NumberHeight = 18, Gap = 4;

    private int _hover = -1;
    private bool _painting, _setting;

    static StepLfoControl()
    {
        AffectsRender<StepLfoControl>(LfoProperty, ToneProperty, PartialProperty, StrokeProperty, VersionProperty);
    }

    public StepLfoControl() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, 170);

    private double ColumnWidth => Math.Max(1, (Bounds.Width - 2 * PadX) / LfoShape.MaxSteps);
    private Rect LengthStrip => new(PadX, InfoHeight, ColumnWidth * LfoShape.MaxSteps, LengthHeight);
    private Rect Steps => new(PadX, InfoHeight + LengthHeight + Gap, ColumnWidth * LfoShape.MaxSteps,
        Math.Max(1, Bounds.Height - InfoHeight - LengthHeight - NumberHeight - 2 * Gap));
    private Rect Numbers => new(PadX, Steps.Bottom + Gap, ColumnWidth * LfoShape.MaxSteps, NumberHeight);
    private double Y(double v) => Steps.Center.Y - v / 72.0 * (Steps.Height / 2 - 2);

    private int Column(Point p) => Math.Clamp((int)((p.X - PadX) / ColumnWidth), 0, LfoShape.MaxSteps - 1);

    public override void Render(DrawingContext ctx)
    {
        ctx.DrawRectangle(Bg, null, new Rect(Bounds.Size), 8, 8);
        if (Lfo is not { } lfo || Tone is not { } tone) return;
        var stroke = Stroke ?? Brushes.White;
        var color = (stroke as ISolidColorBrush)?.Color ?? Colors.White;
        var count = lfo.StepCount(tone, Partial);
        var w = ColumnWidth;
        var s = Steps;

        // STEP LENGTH strip
        ctx.DrawRectangle(StripBg, null, LengthStrip, 3, 3);
        ctx.DrawRectangle(new SolidColorBrush(color, 0.55), null, new Rect(LengthStrip.X, LengthStrip.Y, w * count, LengthStrip.Height), 3, 3);

        ctx.DrawLine(ZeroPen, new Point(s.Left, s.Center.Y), new Point(s.Right, s.Center.Y));
        for (var i = 1; i < LfoShape.MaxSteps; i++)
            ctx.DrawLine(GridPen, new Point(s.X + i * w, s.Top), new Point(s.X + i * w, s.Bottom));

        for (var i = 0; i < LfoShape.MaxSteps; i++)
        {
            var on = i < count;
            var value = lfo.StepValue(tone, Partial, i);
            var curve = lfo.Curve(tone, Partial, i);
            var left = s.X + i * w + 2;
            var width = w - 4;
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(new Point(left, s.Center.Y), true);
                for (var k = 0; k <= 24; k++)
                {
                    var t = k / 24.0;
                    g.LineTo(new Point(left + t * width, Y(value * LfoShape.CurveShape(curve, t))));
                }
                g.LineTo(new Point(left + width, s.Center.Y));
                g.EndFigure(true);
            }
            var active = i == _hover;
            ctx.DrawGeometry(new SolidColorBrush(color, on ? (active ? 0.55 : 0.35) : 0.1),
                new Pen(new SolidColorBrush(color, on ? 1 : 0.3), active ? 2 : 1.4), shape);

            var number = Text((i + 1).ToString(CultureInfo.InvariantCulture), on ? ValueBrush : LabelBrush);
            var cell = new Rect(s.X + i * w + 1, Numbers.Y, w - 2, Numbers.Height);
            ctx.DrawRectangle(active ? new SolidColorBrush(color, 0.25) : StripBg, null, cell, 3, 3);
            ctx.DrawText(number, new Point(cell.Center.X - number.Width / 2, cell.Center.Y - number.Height / 2));
        }

        var info = _hover >= 0
            ? $"STEP {_hover + 1}   {lfo.Steps[_hover].Format(lfo.Steps[_hover].Get(tone, Partial))}   CURVE {lfo.Curve(tone, Partial, _hover)}"
            : $"STEP LENGTH {count}";
        ctx.DrawText(Text(info, ValueBrush), new Point(PadX, 3));
    }

    private static FormattedText Text(string text, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, brush);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_painting) { SetStep(Column(p), p.Y); return; }
        if (_setting) { SetLength(p.X); return; }
        var hover = p.Y >= LengthStrip.Bottom && p.X >= PadX && p.X < PadX + ColumnWidth * LfoShape.MaxSteps ? Column(p) : -1;
        if (hover == _hover) return;
        _hover = hover;
        Cursor = new Cursor(hover < 0 ? StandardCursorType.Arrow : p.Y >= Numbers.Top ? StandardCursorType.Hand : StandardCursorType.SizeNorthSouth);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        if (p.Y < InfoHeight) return;
        if (p.Y < LengthStrip.Bottom + Gap / 2)
        {
            _setting = true;
            SetLength(p.X);
        }
        else if (p.Y >= Numbers.Top)
        {
            ShowCurves(Column(p));
            e.Handled = true;
            return;
        }
        else
        {
            _painting = true;
            SetStep(Column(p), p.Y);
        }
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_painting && !_setting) return;
        _painting = _setting = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_painting || _setting || _hover < 0) return;
        _hover = -1;
        InvalidateVisual();
    }

    /// <summary>Sets step <paramref name="index"/> (0-based) from a y position in pixels.</summary>
    public void SetStep(int index, double y)
    {
        if (Lfo is not { } lfo || Tone is not { } tone) return;
        _hover = index;
        lfo.SetStepValue(tone, Partial, index, (int)Math.Round((Steps.Center.Y - y) / (Steps.Height / 2 - 2) * 72));
        InvalidateVisual();
    }

    /// <summary>Sets STEP LENGTH so the steps end at the column under <paramref name="x"/> (pixels).</summary>
    public void SetLength(double x)
    {
        if (Lfo is not { } lfo || Tone is not { } tone) return;
        lfo.SetStepCount(tone, Partial, (int)Math.Ceiling((x - PadX) / ColumnWidth));
        InvalidateVisual();
    }

    /// <summary>Gives step <paramref name="index"/> (0-based) curve <paramref name="curve"/> (0–36).</summary>
    public void SetCurve(int index, int curve)
    {
        if (Lfo is not { } lfo || Tone is not { } tone) return;
        lfo.SetCurve(tone, Partial, index, curve);
        InvalidateVisual();
    }

    private void ShowCurves(int index)
    {
        if (Lfo is not { } lfo || Tone is not { } tone) return;
        var current = lfo.Curve(tone, Partial, index);
        var panel = new WrapPanel { Orientation = Orientation.Horizontal, Width = 10 * 38 };
        var flyout = new Flyout { Content = panel, Placement = PlacementMode.Bottom };
        for (var c = 0; c < LfoShape.CurveCount; c++)
        {
            var curve = c;
            var button = new Button
            {
                Width = 36, Height = 30, Margin = new Thickness(1), Padding = new Thickness(3),
                Content = new StepCurveIcon { Curve = curve, Stroke = Stroke, Selected = curve == current },
            };
            ToolTip.SetTip(button, curve.ToString(CultureInfo.InvariantCulture));
            button.Click += (_, _) =>
            {
                SetCurve(index, curve);
                flyout.Hide();
            };
            panel.Children.Add(button);
        }
        flyout.ShowAt(this);
    }
}

/// <summary>A small picture of one step curve (<see cref="LfoShape.CurveShape"/>) for the curve picker.</summary>
public sealed class StepCurveIcon : Control
{
    public int Curve { get; init; }
    public IBrush? Stroke { get; init; }
    public bool Selected { get; init; }

    protected override Size MeasureOverride(Size availableSize) => new(28, 22);

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size).Deflate(2);
        var stroke = Stroke ?? Brushes.White;
        if (Selected) ctx.DrawRectangle(new SolidColorBrush(((stroke as ISolidColorBrush)?.Color ?? Colors.White), 0.25), null, new Rect(Bounds.Size), 3, 3);
        if (Curve == 0)
        {
            var t = new FormattedText("0", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 12, stroke);
            ctx.DrawText(t, new Point(r.Center.X - t.Width / 2, r.Center.Y - t.Height / 2));
            return;
        }
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            for (var k = 0; k <= 40; k++)
            {
                var t = k / 40.0;
                var p = new Point(r.X + t * r.Width, r.Bottom - LfoShape.CurveShape(Curve, t) * r.Height);
                if (k == 0) c.BeginFigure(p, false); else c.LineTo(p);
            }
        }
        ctx.DrawGeometry(null, new Pen(stroke, 1.6), g);
    }
}
