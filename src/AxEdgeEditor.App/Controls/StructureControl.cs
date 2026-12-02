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
/// The tone's four partials as a block diagram (OSC → FILTER → AMP → EQ), with the STRUCTURE of each pair between
/// them (SYNC, RING, XMOD, XMOD2), like Zenology's STRUCTURE view. Click a row to show that partial below, click its
/// dot to switch the partial on or off.
/// </summary>
public sealed class StructureControl : Control
{
    public static readonly StyledProperty<ToneData?> ToneProperty =
        AvaloniaProperty.Register<StructureControl, ToneData?>(nameof(Tone));

    public static readonly StyledProperty<int> SelectedPartialProperty =
        AvaloniaProperty.Register<StructureControl, int>(nameof(SelectedPartial), 1, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<StructureControl, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<int> VersionProperty =
        AvaloniaProperty.Register<StructureControl, int>(nameof(Version));

    public ToneData? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public int SelectedPartial { get => GetValue(SelectedPartialProperty); set => SetValue(SelectedPartialProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly IBrush BlockBg = new SolidColorBrush(Color.Parse("#1D222A"));
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#C9CED6"));
    private static readonly IBrush OnBrush = new SolidColorBrush(Color.Parse("#6BD38C"));
    private static readonly IBrush OffBrush = new SolidColorBrush(Color.Parse("#4A505A"));
    private static readonly Pen BlockPen = new(new SolidColorBrush(Color.Parse("#343A45")), 1);
    private static readonly Pen UnusedPen = new(new SolidColorBrush(Color.Parse("#343A45")), 1, new DashStyle([3, 3], 0));
    private static readonly Pen WirePen = new(new SolidColorBrush(Color.Parse("#4A505A")), 1.2);
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas, Menlo");

    private static readonly string[] Blocks = ["OSC", "FILTER", "AMP", "EQ"];
    private const double Pad = 10, RowHeight = 28, PairGap = 22, GroupGap = 14, LabelWidth = 96, DotRadius = 5;

    private int _hover;

    static StructureControl()
    {
        AffectsRender<StructureControl>(ToneProperty, SelectedPartialProperty, StrokeProperty, VersionProperty);
    }

    public StructureControl() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, 2 * Pad + 4 * RowHeight + 2 * PairGap + GroupGap);

    private Rect Row(int partial)
    {
        var y = Pad + (partial - 1) * RowHeight + (partial >= 2 ? PairGap : 0) + (partial >= 3 ? GroupGap : 0) + (partial >= 4 ? PairGap : 0);
        return new Rect(Pad, y, Math.Max(1, Bounds.Width - 2 * Pad), RowHeight);
    }

    private Point Dot(int partial) => new(Row(partial).X + 10, Row(partial).Center.Y);

    /// <summary>Block <paramref name="index"/> (0 OSC … 3 EQ) of a partial's row.</summary>
    private Rect Block(int partial, int index)
    {
        var r = Row(partial);
        var left = r.X + LabelWidth;
        var width = (r.Right - left - 26) / Blocks.Length;
        return new Rect(left + index * width, r.Y + 3, width - 18, r.Height - 6);
    }

    private int PartialAt(Point p)
    {
        for (var n = 1; n <= 4; n++)
            if (Row(n).Inflate(new Thickness(0, 4)).Contains(p)) return n;
        return 0;
    }

    public override void Render(DrawingContext ctx)
    {
        ctx.DrawRectangle(Bg, null, new Rect(Bounds.Size), 8, 8);
        if (Tone is not { } tone) return;
        var accent = Stroke ?? Brushes.White;
        var accentColor = (accent as ISolidColorBrush)?.Color ?? Colors.White;

        for (var n = 1; n <= 4; n++)
        {
            var row = Row(n);
            var sounds = ToneStructure.Sounds(tone, n);
            var modOnly = ToneStructure.IsModulatorOnly(tone, n);
            if (n == SelectedPartial)
                ctx.DrawRectangle(new SolidColorBrush(accentColor, 0.12), new Pen(new SolidColorBrush(accentColor, 0.6), 1), row.Inflate(new Thickness(2, 1)), 5, 5);
            else if (n == _hover)
                ctx.DrawRectangle(new SolidColorBrush(accentColor, 0.06), null, row.Inflate(new Thickness(2, 1)), 5, 5);

            ctx.DrawEllipse(ToneStructure.IsOn(tone, n) ? OnBrush : OffBrush, null, Dot(n), DotRadius, DotRadius);
            ctx.DrawText(Text($"PARTIAL {n}", sounds ? ValueBrush : LabelBrush, 11), new Point(row.X + 22, row.Center.Y - 7));

            for (var i = 0; i < Blocks.Length; i++)
            {
                var b = Block(n, i);
                var unused = modOnly && i > 0;
                var opacity = sounds && !unused ? 1 : 0.45;
                ctx.DrawRectangle(unused ? null : BlockBg, unused ? UnusedPen : BlockPen, b, 4, 4);
                var t = Text(Blocks[i], new SolidColorBrush(((ISolidColorBrush)(sounds && !unused ? ValueBrush : LabelBrush)).Color, opacity), 10);
                ctx.DrawText(t, new Point(b.Center.X - t.Width / 2, b.Center.Y - t.Height / 2));
                if (i < Blocks.Length - 1 && !(unused || (modOnly && i == 0)))
                    Arrow(ctx, WirePen, new Point(b.Right + 2, b.Center.Y), new Point(Block(n, i + 1).Left - 2, b.Center.Y));
            }
            var last = Block(n, Blocks.Length - 1);
            if (!modOnly)
                Arrow(ctx, WirePen, new Point(last.Right + 2, last.Center.Y), new Point(row.Right - 4, last.Center.Y));
        }

        // the pairs: modulator (2, 4) → carrier (1, 3)
        foreach (var carrier in new[] { 1, 3 })
        {
            var mode = ToneStructure.Mode(tone, carrier);
            if (mode == ToneStructure.Off) continue;
            var modulator = carrier + 1;
            var from = Block(modulator, 0);
            var to = Block(carrier, 0);
            // RING mixes after the oscillators, the others act on the carrier's oscillator
            var x = mode == ToneStructure.Ring ? to.Right + 9 : to.Center.X;
            var pen = new Pen(accent, 1.6);
            if (mode == ToneStructure.Ring) ctx.DrawLine(pen, new Point(from.Right, from.Center.Y), new Point(x, from.Center.Y));
            Arrow(ctx, pen, new Point(x, mode == ToneStructure.Ring ? from.Center.Y : from.Top), new Point(x, mode == ToneStructure.Ring ? to.Center.Y + 6 : to.Bottom + 1));
            if (mode == ToneStructure.Ring)
            {
                ctx.DrawEllipse(Bg, pen, new Point(x, to.Center.Y), 6, 6);
                ctx.DrawText(Text("×", accent, 11), new Point(x - 3.5, to.Center.Y - 8));
            }
            var label = Text(ToneStructure.Pair12.Format(mode), accent, 10);
            var mid = (to.Bottom + from.Top) / 2;
            var pill = new Rect(x + 8, mid - 8, label.Width + 10, 16);
            ctx.DrawRectangle(Bg, pen, pill, 8, 8);
            ctx.DrawText(label, new Point(pill.X + 5, pill.Center.Y - label.Height / 2));
        }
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

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var hover = PartialAt(e.GetPosition(this));
        if (hover == _hover) return;
        _hover = hover;
        Cursor = new Cursor(hover > 0 ? StandardCursorType.Hand : StandardCursorType.Arrow);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover == 0) return;
        _hover = 0;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Click(e.GetPosition(this));
        e.Handled = true;
    }

    /// <summary>A click at a position in pixels: on a partial's dot it switches the partial, elsewhere in its row it selects it.</summary>
    public void Click(Point position)
    {
        var n = PartialAt(position);
        if (n == 0 || Tone is not { } tone) return;
        if (Point.Distance(Dot(n), position) <= DotRadius + 6)
        {
            var sw = ToneStructure.Switches[n - 1];
            sw.Set(tone, sw.Get(tone) == 0 ? 1 : 0);
        }
        else SelectedPartial = n;
        InvalidateVisual();
    }

    /// <summary>The point of a partial's dot (for tests and the screenshot tool).</summary>
    public Point SwitchPoint(int partial) => Dot(partial);

    /// <summary>A point inside a partial's row, away from its dot.</summary>
    public Point RowPoint(int partial) => Block(partial, 1).Center;
}
