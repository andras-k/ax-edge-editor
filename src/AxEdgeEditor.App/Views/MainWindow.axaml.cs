using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.App.ViewModels;

namespace AxEdgeEditor.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // the release build gets -p:Version=x.y.z; local builds stay "AX Edge Editor"
        var version = typeof(MainWindow).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0];
        if (version is not null && version != "1.0.0") Title = $"AX Edge Editor {version}";
        // refresh the device list whenever the connection menu opens; close it after picking a connection
        var flyout = (Avalonia.Controls.Primitives.PopupFlyoutBase)ConnectionButton.Flyout!;
        flyout.Opening += (_, _) => (DataContext as MainViewModel)?.RefreshDevicesCommand.Execute(null);
        ConnectionPanel.AddHandler(Button.ClickEvent, (_, e) =>
        {
            // Click is raised before the button runs its Command: hiding right away detaches the button (on macOS at
            // once), its $parent binding loses the command and the click does nothing. Hide once the command started.
            if (e.Source is Button { CommandParameter: ConnectionOption }) Avalonia.Threading.Dispatcher.UIThread.Post(flyout.Hide);
        });

        ProgramListBox.SelectionChanged += async (_, e) =>
        {
            if (_restoringSelection || DataContext is not MainViewModel vm || e.AddedItems.Count == 0 || e.AddedItems[0] is not ProgramListItem item)
                return;
            await vm.OpenProgramAsync(item.Number);
            // "Stay" (or a failed save): the list goes back to the program that is still open
            if (vm.Editor is { } editor && editor.Number != item.Number)
            {
                _restoringSelection = true;
                ProgramListBox.SelectedItem = vm.ProgramList.FirstOrDefault(p => p.Number == editor.Number);
                _restoringSelection = false;
            }
        };

        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel vm)
            {
                vm.ConfirmUnsaved = prompt => new UnsavedChangesDialog(prompt).ShowDialog<UnsavedChoice>(this);
                AddUndoShortcuts(vm);
            }
        };
    }

    private bool _undoShortcutsAdded;

    /// <summary>
    /// Undo / redo shortcuts as each platform expects them: ⌘Z and ⇧⌘Z on macOS; Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z elsewhere.
    /// The tooltips name the same keys.
    /// </summary>
    private void AddUndoShortcuts(MainViewModel vm)
    {
        if (_undoShortcutsAdded) return;
        _undoShortcutsAdded = true;
        var mac = OperatingSystem.IsMacOS();
        var command = mac ? KeyModifiers.Meta : KeyModifiers.Control;
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Z, command), Command = vm.UndoCommand });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Z, command | KeyModifiers.Shift), Command = vm.RedoCommand });
        if (!mac) KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Y, command), Command = vm.RedoCommand });
        ToolTip.SetTip(UndoButton, Localization.Format(Strings.UndoTip, mac ? "⌘Z" : "Ctrl+Z"));
        ToolTip.SetTip(RedoButton, Localization.Format(Strings.RedoTip, mac ? "⇧⌘Z" : "Ctrl+Y"));
    }

    private bool _restoringSelection;
    private bool _closeConfirmed;

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_keepViewModel || _closeConfirmed || DataContext is not MainViewModel vm) return;
        e.Cancel = true; // ask first; close again once the edits are saved or discarded
        if (!await vm.ConfirmCloseAsync()) return;
        _closeConfirmed = true;
        Close();
    }

    private bool _keepViewModel;
    private MainViewModel? _subscribed;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is not null) _subscribed.UpdateFound -= OnUpdateFound;
        _subscribed = DataContext as MainViewModel;
        if (_subscribed is not null) _subscribed.UpdateFound += OnUpdateFound;
    }

    private void OnUpdateFound(AxEdgeEditor.Core.Updates.ReleaseInfo release) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!IsVisible || DataContext is not MainViewModel vm) return;
            _ = new UpdateDialog(release, () => vm.OpenReleaseCommand.Execute(null)).ShowDialog(this);
        });

    /// <summary>Closes this window without disposing the view-model (used when the window is rebuilt for another language).</summary>
    public void CloseKeepingViewModel()
    {
        _keepViewModel = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (_subscribed is not null) _subscribed.UpdateFound -= OnUpdateFound;
        if (!_keepViewModel) (DataContext as IDisposable)?.Dispose();
    }
}
