using System;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using AxEdgeEditor.App.ViewModels;

namespace AxEdgeEditor.App.Controls;

/// <summary>Velocity layering: one bar per part over the 1–127 range.</summary>
public sealed class VelocityZoneControl : ZoneControlBase
{
    private const double AxisHeight = 18;

    protected override (int Min, int Max) Limits => (1, 127);

    protected override (int Low, int High) GetRange(PartViewModel part) => (part.VelocityLow, part.VelocityHigh);
    protected override void SetRange(PartViewModel part, int low, int high) => part.SetVelocityRange(Math.Max(low, 1), Math.Max(high, 1));

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width, LanesHeight + AxisHeight);

    private double Step => Bounds.Width / 127.0;

    protected override (double Left, double Right) ValueSpan(int low, int high) => ((low - 1) * Step, high * Step);

    protected override int ValueAt(double x) => Math.Clamp((int)Math.Floor(x / Step) + 1, 1, 127);

    protected override int PlayedValue(int note, int velocity) => velocity;

    public override void Render(DrawingContext ctx)
    {
        RenderLanes(ctx);
        RenderPlayed(ctx);
        var y = LanesHeight + 2;
        foreach (var v in new[] { 1, 32, 64, 96, 127 })
        {
            var t = new FormattedText(v.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, FaintText);
            var x = v == 1 ? 0 : v == 127 ? Bounds.Width - t.Width : v * Step - t.Width / 2;
            ctx.DrawText(t, new Point(x, y));
        }
    }
}
