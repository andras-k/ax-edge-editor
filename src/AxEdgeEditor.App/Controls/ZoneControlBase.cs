using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AxEdgeEditor.App.ViewModels;

namespace AxEdgeEditor.App.Controls;

/// <summary>
/// Shared logic for the key-zone and velocity-zone editors: one lane per part with a colored bar
/// whose ends can be dragged (or the whole bar moved), click selects the part.
/// </summary>
public abstract class ZoneControlBase : Control
{
    public static readonly StyledProperty<IReadOnlyList<PartViewModel>?> PartsProperty =
        AvaloniaProperty.Register<ZoneControlBase, IReadOnlyList<PartViewModel>?>(nameof(Parts));

    public static readonly StyledProperty<PartViewModel?> SelectedPartProperty =
        AvaloniaProperty.Register<ZoneControlBase, PartViewModel?>(nameof(SelectedPart), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public IReadOnlyList<PartViewModel>? Parts { get => GetValue(PartsProperty); set => SetValue(PartsProperty, value); }
    public PartViewModel? SelectedPart { get => GetValue(SelectedPartProperty); set => SetValue(SelectedPartProperty, value); }

    protected const double LaneHeight = 22;
    protected const double LaneGap = 4;
    protected const double HandleWidth = 7;

    protected static readonly IBrush LaneBrush = new SolidColorBrush(Color.Parse("#1A1E24"));
    protected static readonly IBrush TextOnBar = new SolidColorBrush(Color.Parse("#0F1114"));
    protected static readonly IBrush HandleBrush = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0));
    protected static readonly IBrush FaintText = new SolidColorBrush(Color.Parse("#8A929E"));
    protected static readonly Typeface Ui = new("Inter");
    protected static readonly Typeface Mono = new("Cascadia Mono, Consolas");

    private enum DragMode { None, Low, High, Move }
    private DragMode _drag;
    private PartViewModel? _dragPart;
    private int _dragStartValue, _dragStartLow, _dragStartHigh;

    static ZoneControlBase()
    {
        AffectsRender<ZoneControlBase>(PartsProperty, SelectedPartProperty);
        AffectsMeasure<ZoneControlBase>(PartsProperty);
    }

    protected ZoneControlBase()
    {
        ClipToBounds = false;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PartsProperty)
        {
            if (change.OldValue is IReadOnlyList<PartViewModel> old)
                foreach (var p in old) p.PropertyChanged -= OnPartChanged;
            if (change.NewValue is IReadOnlyList<PartViewModel> parts)
                foreach (var p in parts) p.PropertyChanged += OnPartChanged;
        }
    }

    private void OnPartChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    // ---- what a concrete control provides ----

    /// <summary>Total height of the lanes block (before any extra content such as the keyboard).</summary>
    protected double LanesHeight => (Parts?.Count ?? 0) * (LaneHeight + LaneGap);

    protected abstract (int Low, int High) GetRange(PartViewModel part);
    protected abstract void SetRange(PartViewModel part, int low, int high);
    protected abstract (double Left, double Right) ValueSpan(int low, int high);
    protected abstract int ValueAt(double x);
    protected abstract (int Min, int Max) Limits { get; }
    protected virtual bool IsActive(PartViewModel part) => part.IsOn;

    protected Rect LaneRect(int index) => new(0, index * (LaneHeight + LaneGap), Bounds.Width, LaneHeight);

    protected Rect BarRect(int index, PartViewModel part)
    {
        var (low, high) = GetRange(part);
        var (min, max) = Limits;
        var (l, r) = ValueSpan(Math.Max(low, min), Math.Min(high, max));
        var lane = LaneRect(index);
        return new Rect(l, lane.Y, Math.Max(r - l, 4), LaneHeight);
    }

    protected void RenderLanes(DrawingContext ctx)
    {
        if (Parts is null) return;
        var (min, max) = Limits;
        for (var i = 0; i < Parts.Count; i++)
        {
            var part = Parts[i];
            var lane = LaneRect(i);
            ctx.DrawRectangle(LaneBrush, null, lane, 4, 4);

            var bar = BarRect(i, part);
            var active = IsActive(part);
            var color = part.Color;
            var fill = new SolidColorBrush(color, active ? 1.0 : 0.3);
            var pen = part.IsSelected ? new Pen(Brushes.White, 2) : null;
            ctx.DrawRectangle(fill, pen, bar.Deflate(part.IsSelected ? 1 : 0), 4, 4);

            // handles
            ctx.DrawRectangle(HandleBrush, null, new Rect(bar.X, bar.Y, HandleWidth, bar.Height), 4, 4);
            ctx.DrawRectangle(HandleBrush, null, new Rect(bar.Right - HandleWidth, bar.Y, HandleWidth, bar.Height), 4, 4);

            var (low, high) = GetRange(part);
            var label = $"{part.Number} · {part.ToneName}{(active ? "" : "  " + AxEdgeEditor.App.Resources.Strings.ZoneOff)}";
            var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Ui, 11,
                active ? TextOnBar : Brushes.White) { MaxTextWidth = Math.Max(bar.Width - 2 * HandleWidth - 24, 1), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            var textX = bar.X + HandleWidth + 6 + (low < min ? 14 : 0);
            ctx.DrawText(text, new Point(textX, bar.Y + (LaneHeight - text.Height) / 2));

            if (low < min) DrawArrow(ctx, "⟵", bar.X + HandleWidth + 2, bar.Y, active);
            if (high > max) DrawArrow(ctx, "⟶", bar.Right - HandleWidth - 16, bar.Y, active);
        }
    }

    private static void DrawArrow(DrawingContext ctx, string arrow, double x, double y, bool active)
    {
        var t = new FormattedText(arrow, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Ui, 12, active ? TextOnBar : Brushes.White);
        ctx.DrawText(t, new Point(x, y + (LaneHeight - t.Height) / 2));
    }

    // ---- interaction ----

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Parts is null) return;
        var pos = e.GetPosition(this);
        for (var i = 0; i < Parts.Count; i++)
        {
            if (!LaneRect(i).Contains(pos)) continue;
            var part = Parts[i];
            SelectedPart = part;
            var bar = BarRect(i, part);
            var (low, high) = GetRange(part);
            _dragPart = part;
            _dragStartValue = ValueAt(pos.X);
            (_dragStartLow, _dragStartHigh) = (low, high);
            _drag = Math.Abs(pos.X - bar.X) <= HandleWidth + 3 ? DragMode.Low
                : Math.Abs(pos.X - bar.Right) <= HandleWidth + 3 ? DragMode.High
                : bar.Contains(pos) ? DragMode.Move
                : pos.X < bar.X ? DragMode.Low : DragMode.High;
            if (_drag is DragMode.Low or DragMode.High) Apply(pos.X);
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        if (_drag != DragMode.None) { Apply(pos.X); return; }
        Cursor = new Cursor(HitsHandle(pos) ? StandardCursorType.SizeWestEast : StandardCursorType.Arrow);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = DragMode.None;
        _dragPart = null;
        e.Pointer.Capture(null);
    }

    private bool HitsHandle(Point pos)
    {
        if (Parts is null) return false;
        for (var i = 0; i < Parts.Count; i++)
        {
            if (!LaneRect(i).Contains(pos)) continue;
            var bar = BarRect(i, Parts[i]);
            return Math.Abs(pos.X - bar.X) <= HandleWidth + 3 || Math.Abs(pos.X - bar.Right) <= HandleWidth + 3;
        }
        return false;
    }

    private void Apply(double x)
    {
        if (_dragPart is null) return;
        var v = ValueAt(x);
        var (min, max) = (0, 127);
        switch (_drag)
        {
            case DragMode.Low:
                SetRange(_dragPart, Math.Min(v, _dragStartHigh), _dragStartHigh);
                break;
            case DragMode.High:
                SetRange(_dragPart, _dragStartLow, Math.Max(v, _dragStartLow));
                break;
            case DragMode.Move:
                var delta = v - _dragStartValue;
                delta = Math.Clamp(delta, min - _dragStartLow, max - _dragStartHigh);
                SetRange(_dragPart, _dragStartLow + delta, _dragStartHigh + delta);
                break;
        }
    }
}
