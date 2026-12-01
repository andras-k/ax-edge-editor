using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>Draws the (approximate) frequency response of an EQ (a part's or the master EQ), 20 Hz – 20 kHz, ±24 dB.</summary>
public sealed class EqCurveControl : Control
{
    public static readonly StyledProperty<IEqResponse?> EqProperty =
        AvaloniaProperty.Register<EqCurveControl, IEqResponse?>(nameof(Eq));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<EqCurveControl, IBrush?>(nameof(Stroke));

    /// <summary>Change this (bind to a counter) to force a redraw after an edit.</summary>
    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<EqCurveControl, int>(nameof(Version));

    public IEqResponse? Eq { get => GetValue(EqProperty); set => SetValue(EqProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly Pen Grid = new(new SolidColorBrush(Color.Parse("#232831")), 1);
    private static readonly Pen Zero = new(new SolidColorBrush(Color.Parse("#3A404A")), 1);
    private static readonly IBrush Label = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas");
    private const double MaxDb = 24;

    static EqCurveControl()
    {
        AffectsRender<EqCurveControl>(EqProperty, StrokeProperty, VersionProperty);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width, 130);

    private double X(double hz) => Math.Log10(hz / 20) / 3 * Bounds.Width;     // 20 Hz … 20 kHz
    private double Y(double db) => Bounds.Height / 2 - db / MaxDb * (Bounds.Height / 2 - 6);

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        ctx.DrawRectangle(Bg, null, r, 8, 8);

        foreach (var hz in new[] { 100, 1000, 10000 })
        {
            var x = X(hz);
            ctx.DrawLine(Grid, new Point(x, 0), new Point(x, r.Height));
            var t = new FormattedText(hz >= 1000 ? $"{hz / 1000}k" : $"{hz}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9, Label);
            ctx.DrawText(t, new Point(x + 3, r.Height - t.Height - 2));
        }
        foreach (var db in new[] { -12, 12 })
            ctx.DrawLine(Grid, new Point(0, Y(db)), new Point(r.Width, Y(db)));
        ctx.DrawLine(Zero, new Point(0, Y(0)), new Point(r.Width, Y(0)));

        if (Eq is not { } eq) return;
        var pen = new Pen(Stroke ?? Brushes.White, 2) { LineJoin = PenLineJoin.Round };
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            for (var i = 0; i <= 120; i++)
            {
                var hz = 20 * Math.Pow(1000, i / 120.0);
                var db = Math.Clamp(eq.ResponseDb(hz), -MaxDb, MaxDb);
                var p = new Point(X(hz), Y(db));
                if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
            }
        }
        ctx.DrawGeometry(null, eq.Switch ? pen : new Pen(Label, 1.5, new DashStyle([4, 3], 0)), geo);
    }
}
