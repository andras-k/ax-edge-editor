using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// Keyboard over the whole MIDI range (C-1…G9, what the unit reaches with Octave ±3) with one colored bar per part
/// showing which keys the part plays. White keys never get narrower than <see cref="MinWhiteWidth"/>; when the
/// keyboard doesn't fit, it scrolls sideways (trackpad, Shift+wheel, dragging a bar to an edge) and an overview strip
/// above the lanes shows the whole range with every part's zone, the played notes and the visible window, which can be
/// dragged or clicked to move along. Played notes outside the visible part scroll them into view.
/// </summary>
public sealed class KeyZoneControl : ZoneControlBase
{
    private const int FirstNote = 0;    // C-1
    private const int LastNote = 127;   // G9
    private const double MinWhiteWidth = 18;
    private const double KeyboardTop = 8;
    private const double KeyboardHeight = 96;
    private const double OverviewHeight = 22;
    private const double OverviewGap = 10;
    private const int StartNote = 60;   // C4: the middle of the view when it first opens

    private static readonly int[] WhiteBefore = BuildWhiteBefore(); // white keys below each note (0…128)
    private static readonly int WhiteTotal = WhiteBefore[LastNote + 1];

    private static int[] BuildWhiteBefore()
    {
        var a = new int[LastNote + 2];
        for (var k = FirstNote; k <= LastNote; k++) a[k + 1] = a[k] + (Notes.IsBlack(k) ? 0 : 1);
        return a;
    }

    private static readonly IBrush WhiteKey = new SolidColorBrush(Color.Parse("#E9EBEE"));
    private static readonly IBrush BlackKey = new SolidColorBrush(Color.Parse("#1B1E22"));
    private static readonly IBrush KeyLabel = new SolidColorBrush(Color.Parse("#5A616B"));
    private static readonly IBrush PlayedWhite = new SolidColorBrush(Color.Parse("#F5A35C"));
    private static readonly IBrush PlayedBlack = new SolidColorBrush(Color.Parse("#E07B2E"));
    private static readonly Pen SplitPen = new(new SolidColorBrush(Color.Parse("#6B7380")), 1, new DashStyle([3, 3], 0));
    private static readonly IBrush OverviewTick = new SolidColorBrush(Color.FromArgb(70, 0xC9, 0xCE, 0xD6));
    private static readonly IBrush ViewportFill = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
    private static readonly Pen ViewportPen = new(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 1.2);
    private static readonly Pen PlayedTick = new(new SolidColorBrush(Color.Parse("#F5A35C")), 1.5);

    private double _offset;          // scroll position: content x at the left edge
    private bool _positioned;        // the first layout centers the view on StartNote
    private double? _overviewGrab;   // dragging the overview window: pointer x within it

    public KeyZoneControl()
    {
        ClipToBounds = true;
    }

    // ---- geometry: content coordinates span the whole range, the view shows Bounds.Width of it from _offset ----

    private static double FullWidth => WhiteTotal * MinWhiteWidth;
    private double ExtentWidth => Math.Max(Bounds.Width, FullWidth);
    private double MaxOffset => Math.Max(0, ExtentWidth - Bounds.Width);
    private double WhiteWidth => ExtentWidth / WhiteTotal;

    /// <summary>The overview strip only appears when the keyboard doesn't fit.</summary>
    private bool Scrolls => Bounds.Width > 0 && Bounds.Width < FullWidth;

    protected override double LanesTop => Scrolls ? OverviewHeight + OverviewGap : 0;

    private double KeyboardY => LanesTop + LanesHeight + KeyboardTop;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
        var overview = width < FullWidth ? OverviewHeight + OverviewGap : 0;
        return new Size(width, overview + LanesHeight + KeyboardTop + KeyboardHeight);
    }

    /// <summary>A key's left and right edge in content coordinates.</summary>
    private (double Left, double Right) ContentSpan(int note)
    {
        var w = WhiteWidth;
        var x = WhiteBefore[note] * w;
        return Notes.IsBlack(note) ? (x - w * 0.36, x + w * 0.36) : (x, x + w);
    }

    private (double Left, double Right) KeySpan(int note)
    {
        var (l, r) = ContentSpan(note);
        return (l - _offset, r - _offset);
    }

    private int NoteAtContent(double cx)
    {
        if (cx < 0) return FirstNote;
        var w = WhiteWidth;
        var white = Math.Clamp((int)(cx / w), 0, WhiteTotal - 1);
        var note = Array.FindIndex(WhiteBefore, 1, n => n > white) - 1; // the white key with that index
        foreach (var black in new[] { note - 1, note + 1 })               // black keys win where they overlap
        {
            if (black < FirstNote || black > LastNote || !Notes.IsBlack(black)) continue;
            var (l, r) = ContentSpan(black);
            if (cx >= l && cx < r) return black;
        }
        return note;
    }

    protected override (int Min, int Max) Limits =>
        Bounds.Width <= 0 ? (FirstNote, LastNote) : (NoteAtContent(_offset), NoteAtContent(_offset + Bounds.Width - 0.5));

    protected override (int Low, int High) GetRange(PartViewModel part) => (part.KeyLow, part.KeyHigh);
    protected override void SetRange(PartViewModel part, int low, int high) => part.SetKeyRange(low, high);

    protected override (double Left, double Right) ValueSpan(int low, int high) => (KeySpan(low).Left, KeySpan(high).Right);

    protected override int ValueAt(double x) => NoteAtContent(x + _offset);

    protected override int PlayedValue(int note, int velocity) => note;

    // ---- scrolling ----

    private bool SetOffset(double value)
    {
        value = Math.Clamp(value, 0, MaxOffset);
        if (Math.Abs(value - _offset) < 0.01) return false;
        _offset = value;
        InvalidateVisual();
        return true;
    }

    protected override bool ScrollBy(double dx) => SetOffset(_offset + dx);

    private void CenterOn(double contentX) => SetOffset(contentX - Bounds.Width / 2);

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.NewSize.Width <= 0) return;
        if (!_positioned)
        {
            _positioned = true;
            var (l, r) = ContentSpan(StartNote);
            CenterOn((l + r) / 2);
            return;
        }
        // keep the same note in the middle when the window is resized
        var oldExtent = Math.Max(e.PreviousSize.Width, FullWidth);
        var middle = oldExtent > 0 ? (_offset + e.PreviousSize.Width / 2) / oldExtent : 0.5;
        _offset = Math.Clamp(middle * ExtentWidth - e.NewSize.Width / 2, 0, MaxOffset);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        // sideways only (trackpad, tilt wheel, Shift+wheel); a plain wheel keeps scrolling the page
        var dx = e.Delta.X != 0 ? e.Delta.X : e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? e.Delta.Y : 0;
        if (dx != 0 && Scrolls)
        {
            SetOffset(_offset - dx * 50);
            e.Handled = true;
            return;
        }
        base.OnPointerWheelChanged(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PlayedVersionProperty) FollowPlayed();
    }

    /// <summary>Notes played outside the visible part (Octave ±) scroll into view.</summary>
    private void FollowPlayed()
    {
        if (!Scrolls || IsDragging || _overviewGrab is not null || PlayedNotes is not { Count: > 0 } played) return;
        var (left, _) = ContentSpan(played.Keys.Min());
        var (_, right) = ContentSpan(played.Keys.Max());
        var margin = WhiteWidth * 2;
        if (left >= _offset && right <= _offset + Bounds.Width) return;
        if (right - left > Bounds.Width - 2 * margin) CenterOn((left + right) / 2);
        else if (left < _offset) SetOffset(left - margin);
        else SetOffset(right + margin - Bounds.Width);
    }

    // ---- overview strip ----

    private double OverviewScale => Bounds.Width / ExtentWidth;
    private Rect OverviewRect => new(0, 0, Bounds.Width, OverviewHeight);
    private Rect ViewportRect => new(_offset * OverviewScale, 0, Bounds.Width * OverviewScale, OverviewHeight);
    private bool OverOverview(Point p) => Scrolls && p.Y < OverviewHeight + OverviewGap / 2;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var pos = e.GetPosition(this);
        if (!OverOverview(pos) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            base.OnPointerPressed(e);
            return;
        }
        var view = ViewportRect;
        // grab the window where it was hit; a click outside it centers the window there first
        _overviewGrab = view.Contains(pos) ? pos.X - view.X : view.Width / 2;
        MoveOverview(pos.X);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var pos = e.GetPosition(this);
        if (_overviewGrab is not null)
        {
            MoveOverview(pos.X);
            return;
        }
        if (!IsDragging && OverOverview(pos))
        {
            Cursor = new Cursor(StandardCursorType.Hand);
            SetTip(AxEdgeEditor.App.Resources.Strings.KeyOverviewTip);
            return;
        }
        SetTip(null);
        base.OnPointerMoved(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_overviewGrab is not null)
        {
            _overviewGrab = null;
            e.Pointer.Capture(null);
            return;
        }
        base.OnPointerReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _overviewGrab = null;
        base.OnPointerCaptureLost(e);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetTip(null);
    }

    private void SetTip(string? tip)
    {
        if (!Equals(ToolTip.GetTip(this), tip)) ToolTip.SetTip(this, tip);
    }

    private void MoveOverview(double x) => SetOffset((x - _overviewGrab!.Value) / OverviewScale);

    private void RenderOverview(DrawingContext ctx)
    {
        var s = OverviewScale;
        ctx.DrawRectangle(LaneBrush, null, OverviewRect, 4, 4);

        // a faint tick at every C
        for (var k = FirstNote; k <= LastNote; k += 12)
        {
            var x = Math.Round(ContentSpan(k).Left * s) + 0.5;
            ctx.DrawRectangle(OverviewTick, null, new Rect(x, OverviewHeight - 5, 1, 5));
        }

        // one thin line per part: its key zone
        if (Parts is { Count: > 0 } parts)
        {
            const double pad = 4;
            var line = Math.Min(4, (OverviewHeight - 2 * pad - (parts.Count - 1)) / parts.Count);
            for (var i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                var l = ContentSpan(Math.Clamp(p.KeyLow, FirstNote, LastNote)).Left * s;
                var r = ContentSpan(Math.Clamp(p.KeyHigh, FirstNote, LastNote)).Right * s;
                var y = pad + i * (line + 1);
                ctx.DrawRectangle(new SolidColorBrush(p.Color, p.IsOn ? 1.0 : 0.3), null, new Rect(l, y, Math.Max(r - l, 2), line), 1, 1);
            }
        }

        if (PlayedNotes is { Count: > 0 } played)
            foreach (var note in played.Keys)
            {
                var (l, r) = ContentSpan(note);
                var x = (l + r) / 2 * s;
                ctx.DrawLine(PlayedTick, new Point(x, 2), new Point(x, OverviewHeight - 2));
            }

        ctx.DrawRectangle(ViewportFill, ViewportPen, ViewportRect.Deflate(0.6), 3, 3);
    }

    // ---- drawing ----

    public override void Render(DrawingContext ctx)
    {
        if (Scrolls) RenderOverview(ctx);
        RenderLanes(ctx);
        RenderPlayed(ctx);
        var played = PlayedNotes;
        var (first, last) = Limits;

        var top = KeyboardY;
        var w = WhiteWidth;

        for (var k = first; k <= last; k++)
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
        for (var k = Math.Max(first - 1, FirstNote); k <= Math.Min(last + 1, LastNote); k++)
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
                if (a != b && a.IsOn && b.IsOn && a.KeyHigh + 1 == b.KeyLow && b.KeyLow > first && b.KeyLow <= last)
                    splits.Add(b.KeyLow);
        foreach (var note in splits)
        {
            var x = Math.Round(KeySpan(note).Left) + 0.5;
            ctx.DrawLine(SplitPen, new Point(x, LanesTop), new Point(x, top + KeyboardHeight));
        }
    }
}
