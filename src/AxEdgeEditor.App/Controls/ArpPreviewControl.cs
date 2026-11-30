using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>A small piano roll of the arpeggio preview: beats left to right, pitch bottom to top.</summary>
public sealed class ArpPreviewControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<ArpNote>?> NotesProperty =
        AvaloniaProperty.Register<ArpPreviewControl, IReadOnlyList<ArpNote>?>(nameof(Notes));

    public static readonly StyledProperty<double> BeatsProperty =
        AvaloniaProperty.Register<ArpPreviewControl, double>(nameof(Beats), 8);

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<ArpPreviewControl, bool>(nameof(IsActive), true);

    public IReadOnlyList<ArpNote>? Notes { get => GetValue(NotesProperty); set => SetValue(NotesProperty, value); }
    public double Beats { get => GetValue(BeatsProperty); set => SetValue(BeatsProperty, value); }
    /// <summary>Drawn dimmed when false (arpeggio off / no part).</summary>
    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

    private static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#12151A"));
    private static readonly IBrush BlackKeyRow = new SolidColorBrush(Color.Parse("#0E1014"));
    private static readonly Pen BeatPen = new(new SolidColorBrush(Color.Parse("#232831")), 1);
    private static readonly Pen BarPen = new(new SolidColorBrush(Color.Parse("#3A404A")), 1);
    private static readonly IBrush Label = new SolidColorBrush(Color.Parse("#6B7380"));
    private static readonly IBrush NoteBrush = new SolidColorBrush(Color.Parse("#F08A3C"));
    private static readonly IBrush NoteDimBrush = new SolidColorBrush(Color.Parse("#4A4F58"));
    private static readonly Typeface Mono = new("Cascadia Mono, Consolas");
    private static readonly string[] NoteNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private const double LabelWidth = 34;

    static ArpPreviewControl()
    {
        AffectsRender<ArpPreviewControl>(NotesProperty, BeatsProperty, IsActiveProperty);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 480 : availableSize.Width, 170);

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        ctx.DrawRectangle(Bg, null, r, 8, 8);
        var notes = Notes ?? [];
        if (notes.Count == 0 || Beats <= 0) return;

        var low = notes.Min(n => n.Note);
        var high = notes.Max(n => n.Note);
        // pad to whole octaves around the used notes, at least one octave tall
        low = low / 12 * 12;
        high = Math.Max(high / 12 * 12 + 11, low + 11);
        var rows = high - low + 1;
        var top = 6.0;
        var bottom = r.Height - 18;
        var rowH = (bottom - top) / rows;
        var left = LabelWidth;
        var width = r.Width - left - 8;
        double X(double beat) => left + beat / Beats * width;
        double Y(int note) => top + (high - note) * rowH;

        for (var n = low; n <= high; n++)
        {
            if (NoteNames[n % 12].Length == 2)
                ctx.FillRectangle(BlackKeyRow, new Rect(left, Y(n), width, rowH));
            if (n % 12 == 0)
            {
                var t = new FormattedText($"C{n / 12 - 1}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9, Label);
                ctx.DrawText(t, new Point(4, Y(n) + rowH / 2 - t.Height / 2));
            }
        }
        for (var b = 0; b <= (int)Beats; b++)
        {
            var isBar = b % 4 == 0;
            ctx.DrawLine(isBar ? BarPen : BeatPen, new Point(X(b), top), new Point(X(b), bottom));
            if (isBar && b < Beats)
            {
                var t = new FormattedText($"{b / 4 + 1}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9, Label);
                ctx.DrawText(t, new Point(X(b) + 3, bottom + 3));
            }
        }

        var fill = IsActive ? NoteBrush : NoteDimBrush;
        foreach (var n in notes)
        {
            var x = X(n.Start);
            var w = Math.Max(2, X(Math.Min(n.Start + n.Length, Beats)) - x - 1);
            ctx.DrawRectangle(fill, null, new Rect(x, Y(n.Note) + 1, w, Math.Max(2, rowH - 2)), 2, 2);
        }
    }
}
