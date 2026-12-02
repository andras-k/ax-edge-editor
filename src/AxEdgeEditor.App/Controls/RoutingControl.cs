using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// Where the partials' sound goes (<see cref="ToneRouting"/>), like Zenology's ROUTING view: per partial its LEVEL,
/// DRY or MFX, and its chorus and reverb sends (bars to drag sideways; the DRY/MFX chip switches on a click), then
/// the MFX, the tone's LEVEL and the output.
/// </summary>
public sealed class RoutingControl : Control
{
    public static readonly StyledProperty<ToneData?> ToneProperty =
        AvaloniaProperty.Register<RoutingControl, ToneData?>(nameof(Tone));

    public static readonly StyledProperty<EffectCatalog?> EffectsProperty =
        AvaloniaProperty.Register<RoutingControl, EffectCatalog?>(nameof(Effects));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<RoutingControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<RoutingControl, int>(nameof(Version));

    public ToneData? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public EffectCatalog? Effects { get => GetValue(EffectsProperty); set => SetValue(EffectsProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly IBrush BarBg = new SolidColorBrush(Color.Parse("#1D222A"));
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#C9CED6"));
    private static readonly IBrush OnBrush = new SolidColorBrush(Color.Parse("#6BD38C"));
    private static readonly IBrush OffBrush = new SolidColorBrush(Color.Parse("#4A505A"));
    private static readonly Pen BoxPen = new(new SolidColorBrush(Color.Parse("#343A45")), 1);
    private static readonly Pen WirePen = new(new SolidColorBrush(Color.Parse("#4A505A")), 1.2);
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas, Menlo");

    /// <summary>The bars of a row: LEVEL, CHORUS send, REVERB send.</summary>
    public enum Bar { Level, Chorus, Reverb }

    private const double Pad = 10, Header = 18, RowHeight = 30;

    private (int Partial, Bar Bar)? _drag, _hover;

    static RoutingControl()
    {
        AffectsRender<RoutingControl>(ToneProperty, EffectsProperty, StrokeProperty, VersionProperty);
    }

    public RoutingControl() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, 2 * Pad + Header + 4 * RowHeight);

    private double W => Math.Max(300, Bounds.Width - 2 * Pad);
    private Rect Row(int partial) => new(Pad, Pad + Header + (partial - 1) * RowHeight, W, RowHeight);

    // columns as fractions of the width
    private Rect BarRect(int partial, Bar bar)
    {
        var r = Row(partial);
        var (from, to) = bar switch { Bar.Level => (0.13, 0.24), Bar.Chorus => (0.38, 0.47), _ => (0.52, 0.61) };
        return new Rect(r.X + from * W, r.Center.Y - 5, (to - from) * W, 10);
    }

    private Rect Chip(int partial)
    {
        var r = Row(partial);
        return new Rect(r.X + 0.285 * W, r.Center.Y - 9, 0.065 * W, 18);
    }

    private Rect MfxBox => new(Pad + 0.70 * W, Row(1).Top + 2, 0.13 * W, 2 * RowHeight - 6);
    private Rect DryBox => new(Pad + 0.70 * W, Row(3).Top + 4, 0.13 * W, 2 * RowHeight - 6);
    private Rect ToneBox => new(Pad + 0.87 * W, Row(2).Center.Y - 4, 0.08 * W, RowHeight + 8);

    private static ToneParameter ParamOf(Bar bar) => bar switch
    {
        Bar.Level => ToneRouting.Level,
        Bar.Chorus => ToneRouting.ChorusSend,
        _ => ToneRouting.ReverbSend,
    };

    public override void Render(DrawingContext ctx)
    {
        ctx.DrawRectangle(Bg, null, new Rect(Bounds.Size), 8, 8);
        if (Tone is not { } tone) return;
        var accent = Stroke ?? Brushes.White;
        var color = (accent as ISolidColorBrush)?.Color ?? Colors.White;

        foreach (var (bar, title) in new[] { (Bar.Level, "LEVEL"), (Bar.Chorus, "CHORUS"), (Bar.Reverb, "REVERB") })
            ctx.DrawText(Text(title, LabelBrush, 10), new Point(BarRect(1, bar).X, Pad));
        ctx.DrawText(Text("OUTPUT", LabelBrush, 10), new Point(Chip(1).X, Pad));

        var mfxOn = ToneRouting.MfxSwitch.Get(tone) != 0;
        for (var n = 1; n <= 4; n++)
        {
            var row = Row(n);
            var sounds = ToneStructure.Sounds(tone, n);
            ctx.DrawEllipse(ToneStructure.IsOn(tone, n) ? OnBrush : OffBrush, null, new Point(row.X + 10, row.Center.Y), 5, 5);
            ctx.DrawText(Text($"PARTIAL {n}", sounds ? ValueBrush : LabelBrush, 11), new Point(row.X + 22, row.Center.Y - 7));

            var toMfx = ToneRouting.ToMfx(tone, n);
            foreach (var bar in Enum.GetValues<Bar>())
            {
                var counts = bar == Bar.Level || !toMfx;
                var b = BarRect(n, bar);
                var p = ParamOf(bar);
                var value = p.Get(tone, n);
                var active = _hover == (n, bar) || _drag == (n, bar);
                var alpha = sounds && counts ? 1 : 0.35;
                ctx.DrawRectangle(BarBg, null, b, 3, 3);
                ctx.DrawRectangle(new SolidColorBrush(color, (active ? 0.9 : 0.6) * alpha), null,
                    new Rect(b.X, b.Y, b.Width * value / 127.0, b.Height), 3, 3);
                ctx.DrawText(Text(value.ToString(CultureInfo.InvariantCulture), counts ? ValueBrush : LabelBrush, 10), new Point(b.Right + 5, b.Center.Y - 7));
            }

            var chip = Chip(n);
            ctx.DrawRectangle(toMfx ? new SolidColorBrush(color, 0.25) : BarBg, new Pen(toMfx ? accent : BoxPen.Brush, 1), chip, 9, 9);
            var chipText = Text(toMfx ? "MFX" : "DRY", toMfx ? accent : ValueBrush, 10);
            ctx.DrawText(chipText, new Point(chip.Center.X - chipText.Width / 2, chip.Center.Y - chipText.Height / 2));

            // wire: from the end of the row to the MFX or the DRY box
            var target = toMfx ? MfxBox : DryBox;
            var bendX = Pad + (0.655 + 0.01 * n) * W;
            var start = new Point(Pad + 0.645 * W, row.Center.Y);
            var endY = Math.Clamp(row.Center.Y, target.Top + 6, target.Bottom - 6);
            var wire = sounds ? new Pen(toMfx ? accent : WirePen.Brush, 1.2) : new Pen(WirePen.Brush, 1, new DashStyle([3, 3], 0));
            ctx.DrawLine(wire, start, new Point(bendX, row.Center.Y));
            ctx.DrawLine(wire, new Point(bendX, row.Center.Y), new Point(bendX, endY));
            Arrow(ctx, wire, new Point(bendX, endY), new Point(target.Left - 1, endY));
        }

        // MFX, DRY, TONE, OUT
        var mfx = MfxBox;
        ctx.DrawRectangle(mfxOn ? new SolidColorBrush(color, 0.12) : null, new Pen(mfxOn ? accent : BoxPen.Brush, 1), mfx, 5, 5);
        var type = ToneRouting.MfxType.Format(ToneRouting.MfxType.Get(tone), Effects);
        ctx.DrawText(Text(mfxOn ? "MFX" : "MFX OFF", mfxOn ? accent : LabelBrush, 11), new Point(mfx.X + 6, mfx.Y + 4));
        ctx.DrawText(Text(Trim(type, mfx.Width), ValueBrush, 10), new Point(mfx.X + 6, mfx.Y + 20));
        ctx.DrawText(Text($"CHO {ToneRouting.MfxChorus.Get(tone)}  REV {ToneRouting.MfxReverb.Get(tone)}", LabelBrush, 10),
            new Point(mfx.X + 6, mfx.Y + 34));

        var dry = DryBox;
        ctx.DrawRectangle(null, BoxPen, dry, 5, 5);
        ctx.DrawText(Text("DRY", ValueBrush, 11), new Point(dry.X + 6, dry.Y + 4));
        ctx.DrawText(Text(Strings.TeRoutingDry, LabelBrush, 10), new Point(dry.X + 6, dry.Y + 20));

        var toneBox = ToneBox;
        ctx.DrawRectangle(BarBg, BoxPen, toneBox, 5, 5);
        ctx.DrawText(Text("TONE", ValueBrush, 11), new Point(toneBox.X + 6, toneBox.Y + 4));
        ctx.DrawText(Text($"LV {ToneRouting.ToneLevel.Get(tone)}", LabelBrush, 10), new Point(toneBox.X + 6, toneBox.Y + 20));
        Arrow(ctx, WirePen, new Point(mfx.Right + 1, mfx.Center.Y), new Point(toneBox.Left - 1, toneBox.Top + 10));
        Arrow(ctx, WirePen, new Point(dry.Right + 1, dry.Center.Y), new Point(toneBox.Left - 1, toneBox.Bottom - 10));
        Arrow(ctx, WirePen, new Point(toneBox.Right + 1, toneBox.Center.Y), new Point(Pad + W - 4, toneBox.Center.Y));
        ctx.DrawText(Text("OUT", LabelBrush, 10), new Point(Pad + W - 24, toneBox.Center.Y + 4));

        if ((_drag ?? _hover) is var (partial, shown))
        {
            var p = ParamOf(shown);
            ctx.DrawText(Text($"P{partial} {(shown == Bar.Level ? "LEVEL" : p.Label)} {p.Get(tone, partial)}", ValueBrush, 10),
                new Point(MfxBox.X, Pad));
        }
    }

    private static string Trim(string text, double width)
    {
        var max = Math.Max(4, (int)(width / 6.2));
        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }

    private static void Arrow(DrawingContext ctx, IPen pen, Point from, Point to)
    {
        ctx.DrawLine(pen, from, to);
        var d = to - from;
        var length = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (length < 1) return;
        var u = new Vector(d.X / length, d.Y / length);
        var side = new Vector(-u.Y, u.X);
        ctx.DrawLine(pen, to, to - u * 5 + side * 3);
        ctx.DrawLine(pen, to, to - u * 5 - side * 3);
    }

    private static FormattedText Text(string text, IBrush brush, double size) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, size, brush);

    private (int, Bar)? BarAt(Point p)
    {
        for (var n = 1; n <= 4; n++)
            foreach (var bar in Enum.GetValues<Bar>())
                if (BarRect(n, bar).Inflate(new Thickness(4, 8)).Contains(p)) return (n, bar);
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_drag is var (partial, bar))
        {
            DragTo(partial, bar, p.X);
            return;
        }
        var hover = BarAt(p);
        var onChip = false;
        for (var n = 1; n <= 4; n++) onChip |= Chip(n).Contains(p);
        Cursor = new Cursor(hover is not null ? StandardCursorType.SizeWestEast : onChip ? StandardCursorType.Hand : StandardCursorType.Arrow);
        if (hover == _hover) return;
        _hover = hover;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Tone is not { } tone) return;
        var p = e.GetPosition(this);
        for (var n = 1; n <= 4; n++)
            if (Chip(n).Contains(p))
            {
                ToneRouting.ToggleAssign(tone, n);
                InvalidateVisual();
                e.Handled = true;
                return;
            }
        _drag = BarAt(p);
        if (_drag is not var (partial, bar)) return;
        DragTo(partial, bar, p.X);
        e.Pointer.Capture(this);
        e.Handled = true;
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

    /// <summary>Sets a partial's LEVEL or send from an x position in pixels along its bar.</summary>
    public void DragTo(int partial, Bar bar, double x)
    {
        if (Tone is not { } tone) return;
        var b = BarRect(partial, bar);
        ParamOf(bar).Set(tone, (int)Math.Round(Math.Clamp((x - b.X) / b.Width, 0, 1) * 127), partial);
        _hover = (partial, bar);
        InvalidateVisual();
    }

    /// <summary>The middle of a partial's DRY/MFX chip, in pixels.</summary>
    public Point ChipPoint(int partial) => Chip(partial).Center;

    /// <summary>The x position (pixels) of a value on a partial's bar.</summary>
    public double BarX(int partial, Bar bar, int value) => BarRect(partial, bar).X + BarRect(partial, bar).Width * value / 127.0;
}
