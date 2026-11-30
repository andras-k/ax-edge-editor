using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Files;

namespace AxEdgeEditor.App.Views;

/// <summary>
/// Library → Programs. Drag and drop is done here with plain pointer events (no OS drag): press on a row, move a few
/// pixels and the row follows the pointer; the view-model says what a drop at the current spot would do and marks
/// the row (line in front of it = insert, frame around it = replace / swap). Esc cancels.
/// </summary>
public partial class LibraryProgramsView : UserControl
{
    private const double DragThreshold = 6;
    private const double EdgeZone = 32;

    private LibraryRow? _pressed;
    private DragList _from;
    private int _fromIndex;
    private Point _pressPoint;
    private bool _dragging;
    private Point _lastPoint;
    private KeyModifiers _lastModifiers;
    private ListBox? _overList;
    private (DragList List, int Index, DropMode Mode)? _target;
    private readonly DispatcherTimer _autoScroll;

    public LibraryProgramsView()
    {
        InitializeComponent();
        _autoScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _autoScroll.Tick += (_, _) => AutoScroll();

        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(drop: false), RoutingStrategies.Direct | RoutingStrategies.Bubble);

        DeviceList.DoubleTapped += (_, _) =>
        {
            if (Vm is { } vm && DeviceList.SelectedItem is DeviceRow row) vm.OpenProgramCommand.Execute(row);
        };
        DeviceList.KeyDown += (_, e) =>
        {
            // keyboard alternative to dragging
            if (Vm is not { } vm || e.KeyModifiers != KeyModifiers.Alt) return;
            if (e.Key == Key.Up) { vm.MoveSelected(-1); e.Handled = true; }
            if (e.Key == Key.Down) { vm.MoveSelected(+1); e.Handled = true; }
        };
        SideList.KeyDown += (_, e) =>
        {
            if (Vm is { } vm && e.Key == Key.Delete && SideList.SelectedItem is SideRow row) vm.RemoveSideRowCommand.Execute(row);
        };
        ImportButton.Click += async (_, _) => await Import();
        ExportButton.Click += async (_, _) => await Export();
    }

    private LibraryProgramsViewModel? Vm => DataContext as LibraryProgramsViewModel;

    // ---------------- import / export ----------------

    private static readonly FilePickerFileType LibraryType = new(Strings.LbFileType) { Patterns = ["*" + ProgramLibraryFile.Extension] };

    private async System.Threading.Tasks.Task Import()
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.LbImportButton, AllowMultiple = false, FileTypeFilter = [LibraryType],
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) vm.ImportLibrary(path);
    }

    private async System.Threading.Tasks.Task Export()
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Strings.LbExportButton, SuggestedFileName = vm.SideName + ProgramLibraryFile.Extension,
            DefaultExtension = ProgramLibraryFile.Extension, FileTypeChoices = [LibraryType],
        });
        if (file?.TryGetLocalPath() is { } path) vm.ExportLibrary(path);
    }

    // ---------------- drag and drop ----------------

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.Source is not Visual source) return;
        if (source.FindAncestorOfType<Button>(includeSelf: true) is not null) return; // the × buttons on rows
        var item = source.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        switch (item?.DataContext)
        {
            case DeviceRow d: _pressed = d; _from = DragList.Device; _fromIndex = d.Slot; break;
            case SideRow s: _pressed = s; _from = DragList.Side; _fromIndex = s.Index; break;
            default: _pressed = null; return;
        }
        _pressPoint = e.GetPosition(this);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is null || Vm is null) return;
        var point = e.GetPosition(this);
        if (!_dragging)
        {
            if (Math.Abs(point.X - _pressPoint.X) < DragThreshold && Math.Abs(point.Y - _pressPoint.Y) < DragThreshold) return;
            _dragging = true;
            e.Pointer.Capture(this);
            DragName.Text = _pressed.Name;
            DragLayer.IsVisible = true;
            _autoScroll.Start();
            if (TopLevel.GetTopLevel(this) is { } top) top.AddHandler(KeyDownEvent, OnEscape, RoutingStrategies.Tunnel);
        }
        _lastPoint = point;
        _lastModifiers = e.KeyModifiers;
        UpdateTarget();
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragging)
        {
            _lastModifiers = e.KeyModifiers;
            UpdateTarget();
            EndDrag(drop: true);
            e.Handled = true;
        }
        _pressed = null;
    }

    private void OnEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !_dragging) return;
        EndDrag(drop: false);
        e.Handled = true;
    }

    /// <summary>Finds the row under the pointer, asks the view-model what a drop there does, moves the ghost.</summary>
    private void UpdateTarget()
    {
        if (Vm is not { } vm) return;
        _target = HitTarget(_lastPoint);
        var copy = _lastModifiers.HasFlag(KeyModifiers.Control);
        var text = _target is { } t ? vm.Preview(_from, _fromIndex, t.List, t.Index, t.Mode, copy) : null;
        if (text is null)
        {
            vm.ClearIndicators();
            (_from == DragList.Device ? (LibraryRow)vm.DeviceRows[_fromIndex - 1] : vm.SideRows[_fromIndex - 1]).IsDragged = true;
            _target = null;
        }
        DragText.Text = text ?? Strings.DdNotHere;
        // keep the ghost inside the view
        var x = Math.Min(_lastPoint.X + 16, Bounds.Width - 350);
        var y = Math.Min(_lastPoint.Y + 12, Bounds.Height - 120);
        Canvas.SetLeft(DragGhost, Math.Max(0, x));
        Canvas.SetTop(DragGhost, Math.Max(0, y));
    }

    private (DragList List, int Index, DropMode Mode)? HitTarget(Point point)
    {
        _overList = null;
        if (this.InputHitTest(point) is not Visual hit) return null;
        var list = hit.FindAncestorOfType<ListBox>(includeSelf: true);
        if (list != DeviceList && list != SideList) return null;
        _overList = list;
        var item = hit.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (item is null)
            return list == SideList ? (DragList.Side, Vm!.SideRows.Count + 1, DropMode.End) : null;

        // top 30 % = in front of this row, bottom 30 % = in front of the next one, middle = onto it
        var y = this.TranslatePoint(point, item)?.Y ?? 0;
        var h = Math.Max(1, item.Bounds.Height);
        var (listKind, index, count) = item.DataContext switch
        {
            DeviceRow d => (DragList.Device, d.Slot, Vm!.DeviceRows.Count),
            SideRow s => (DragList.Side, s.Index, Vm!.SideRows.Count),
            _ => (DragList.Device, 0, 0),
        };
        if (index == 0) return null;
        if (y < h * 0.3) return (listKind, index, DropMode.Before);
        if (y > h * 0.7)
        {
            if (index < count) return (listKind, index + 1, DropMode.Before);
            return listKind == DragList.Side ? (listKind, count + 1, DropMode.End) : (listKind, index, DropMode.Onto);
        }
        return (listKind, index, DropMode.Onto);
    }

    /// <summary>Scrolls the list under the pointer while the pointer rests near its top or bottom edge.</summary>
    private void AutoScroll()
    {
        if (!_dragging || _overList?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is not { } scroller) return;
        var y = this.TranslatePoint(_lastPoint, _overList)?.Y ?? -1;
        var height = _overList.Bounds.Height;
        double delta = y < EdgeZone ? -18 : y > height - EdgeZone ? 18 : 0;
        if (delta == 0) return;
        scroller.Offset = new Vector(scroller.Offset.X, Math.Clamp(scroller.Offset.Y + delta, 0, Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height)));
        UpdateTarget();
    }

    private void EndDrag(bool drop)
    {
        if (!_dragging) return;
        _dragging = false;
        _autoScroll.Stop();
        DragLayer.IsVisible = false;
        if (TopLevel.GetTopLevel(this) is { } top) top.RemoveHandler(KeyDownEvent, OnEscape);
        var target = _target;
        var copy = _lastModifiers.HasFlag(KeyModifiers.Control);
        _target = null;
        _pressed = null;
        if (Vm is not { } vm) return;
        vm.ClearIndicators();
        if (drop && target is { } t) _ = vm.Drop(_from, _fromIndex, t.List, t.Index, t.Mode, copy);
    }
}
