using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>Keyboard with one colored bar per part showing which keys the part plays.</summary>
public sealed class KeyZoneControl : ZoneControlBase
{
    public static readonly StyledProperty<int> LowNoteProperty =
        AvaloniaProperty.Register<KeyZoneControl, int>(nameof(LowNote), 24);   // C1

    public static readonly StyledProperty<int> HighNoteProperty =
        AvaloniaProperty.Register<KeyZoneControl, int>(nameof(HighNote), 96);  // C7

    public int LowNote { get => GetValue(LowNoteProperty); set => SetValue(LowNoteProperty, value); }
    public int HighNote { get => GetValue(HighNoteProperty); set => SetValue(HighNoteProperty, value); }

    private const double KeyboardTop = 8;
    private const double KeyboardHeight = 96;

    private static readonly IBrush WhiteKey = new SolidColorBrush(Color.Parse("#E9EBEE"));
    private static readonly IBrush BlackKey = new SolidColorBrush(Color.Parse("#1B1E22"));
    private static readonly IBrush KeyLabel = new SolidColorBrush(Color.Parse("#5A616B"));
    private static readonly IBrush PlayedWhite = new SolidColorBrush(Color.Parse("#F5A35C"));
    private static readonly IBrush PlayedBlack = new SolidColorBrush(Color.Parse("#E07B2E"));
    private static readonly Pen SplitPen = new(new SolidColorBrush(Color.Parse("#6B7380")), 1, new DashStyle([3, 3], 0));

    static KeyZoneControl()
    {
        AffectsRender<KeyZoneControl>(LowNoteProperty, HighNoteProperty);
    }

    protected override (int Min, int Max) Limits => (LowNote, HighNote);

    protected override (int Low, int High) GetRange(PartViewModel part) => (part.KeyLow, part.KeyHigh);
    protected override void SetRange(PartViewModel part, int low, int high) => part.SetKeyRange(low, high);

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width, LanesHeight + KeyboardTop + KeyboardHeight);

    private int WhiteCount
    {
        get
        {
            var n = 0;
            for (var k = LowNote; k <= HighNote; k++) if (!Notes.IsBlack(k)) n++;
            return n;
        }
    }

    private double WhiteWidth => Bounds.Width / Math.Max(WhiteCount, 1);

    private int WhiteIndex(int note)
    {
        var n = 0;
        for (var k = LowNote; k < note; k++) if (!Notes.IsBlack(k)) n++;
        return n;
    }

    private (double Left, double Right) KeySpan(int note)
    {
        var w = WhiteWidth;
        if (Notes.IsBlack(note))
        {
            var x = WhiteIndex(note) * w - w * 0.36;
            return (x, x + w * 0.72);
        }
        var l = WhiteIndex(note) * w;
        return (l, l + w);
    }

    protected override (double Left, double Right) ValueSpan(int low, int high) => (KeySpan(low).Left, KeySpan(high).Right);

    protected override int ValueAt(double x)
    {
        var w = WhiteWidth;
        if (x < 0) return Math.Max(0, LowNote - (int)Math.Ceiling(-x / (w * 7 / 12)));
        if (x > Bounds.Width) return Math.Min(127, HighNote + (int)Math.Ceiling((x - Bounds.Width) / (w * 7 / 12)));
        for (var k = LowNote; k <= HighNote; k++)
        {
            var (l, r) = KeySpan(k);
            if (x >= l && x < r && Notes.IsBlack(k)) return k; // black keys win where they overlap
        }
        var white = (int)(x / w);
        var count = 0;
        for (var k = LowNote; k <= HighNote; k++)
        {
            if (Notes.IsBlack(k)) continue;
            if (count++ == white) return k;
        }
        return HighNote;
    }

    protected override int PlayedValue(int note, int velocity) => note;

    public override void Render(DrawingContext ctx)
    {
        RenderLanes(ctx);
        RenderPlayed(ctx);
        var played = PlayedNotes;

        var top = LanesHeight + KeyboardTop;
        var w = WhiteWidth;

        for (var k = LowNote; k <= HighNote; k++)
        {
            if (Notes.IsBlack(k)) continue;
            var (l, _) = KeySpan(k);
            var rect = new Rect(l, top, w - 1, KeyboardHeight);
            ctx.DrawRectangle(played?.ContainsKey(k) == true ? PlayedWhite : WhiteKey, null, rect, 0, 0);
            if (k % 12 == 0)
            {
                var t = new FormattedText(Notes.Name(k), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9, KeyLabel);
                ctx.DrawText(t, new Point(l + (w - 1 - t.Width) / 2, top + KeyboardHeight - t.Height - 4));
            }
        }
        for (var k = LowNote; k <= HighNote; k++)
        {
            if (!Notes.IsBlack(k)) continue;
            var (l, r) = KeySpan(k);
            ctx.DrawRectangle(played?.ContainsKey(k) == true ? PlayedBlack : BlackKey, null, new Rect(l, top, r - l, KeyboardHeight * 0.6), 0, 0);
        }

        // split markers: where an active part's zone starts right after another one ends
        if (Parts is null) return;
        var splits = new HashSet<int>();
        foreach (var a in Parts)
            foreach (var b in Parts)
                if (a != b && a.IsOn && b.IsOn && a.KeyHigh + 1 == b.KeyLow && b.KeyLow > LowNote && b.KeyLow <= HighNote)
                    splits.Add(b.KeyLow);
        foreach (var note in splits)
        {
            var x = Math.Round(KeySpan(note).Left) + 0.5;
            ctx.DrawLine(SplitPen, new Point(x, 0), new Point(x, top + KeyboardHeight));
        }
    }
}
