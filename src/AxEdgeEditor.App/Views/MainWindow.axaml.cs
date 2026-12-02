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
                vm.ActivateToneEditor = number =>
                {
                    var open = OwnedWindows.OfType<ToneEditorWindow>()
                        .FirstOrDefault(w => w.DataContext is ToneEditorViewModel t && t.Number == number);
                    open?.Activate();
                    return open is not null;
                };
                vm.ShowToneEditor = editor => new ToneEditorWindow(editor).Show(this);
                AddShortcuts(vm);
            }
        };
    }

    private bool _shortcutsAdded;

    /// <summary>
    /// Keyboard shortcuts with the command key each platform expects: ⌘ on macOS, Ctrl elsewhere. ⌘Z / ⇧⌘Z undo and
    /// redo (Windows also Ctrl+Y), ⌘S saves, ⌘B switches A/B (saved ↔ edited, live edit), ⌘1…4 open Program, Library, Backups and System, PgUp / PgDn (also with ⌘)
    /// step through the programs. The tooltips name the same keys. On macOS the ⌘ shortcuts belong to the menu bar
    /// (<see cref="MacMenu"/>), which shows them; binding them here as well would run them twice.
    /// </summary>
    private void AddShortcuts(MainViewModel vm)
    {
        if (_shortcutsAdded) return;
        _shortcutsAdded = true;
        var mac = OperatingSystem.IsMacOS();
        var command = mac ? KeyModifiers.Meta : KeyModifiers.Control;
        string Keys(string key) => mac ? "⌘" + key : "Ctrl+" + key;
        MacMenu.Attach(this, vm);
        void Bind(Key key, KeyModifiers modifiers, System.Windows.Input.ICommand cmd, string? parameter = null, bool inMacMenu = false)
        {
            if (mac && inMacMenu) return;
            var binding = new KeyBinding { Gesture = new KeyGesture(key, modifiers), Command = cmd };
            if (parameter is not null) binding.CommandParameter = parameter;
            KeyBindings.Add(binding);
        }

        Bind(Key.Z, command, vm.UndoCommand, inMacMenu: true);
        Bind(Key.Z, command | KeyModifiers.Shift, vm.RedoCommand, inMacMenu: true);
        if (!mac) Bind(Key.Y, command, vm.RedoCommand);
        ToolTip.SetTip(UndoButton, Localization.Format(Strings.UndoTip, Keys("Z")));
        ToolTip.SetTip(RedoButton, Localization.Format(Strings.RedoTip, mac ? "⇧⌘Z" : "Ctrl+Y"));

        Bind(Key.S, command, vm.SaveShortcutCommand, inMacMenu: true);
        ToolTip.SetTip(SaveButton, Keys("S"));

        Bind(Key.B, command, vm.CompareShortcutCommand, inMacMenu: true);
        ToolTip.SetTip(CompareButton, Localization.Format(Strings.CompareTip, Keys("B")));

        foreach (var modifiers in new[] { KeyModifiers.None, command })
        {
            Bind(Key.PageUp, modifiers, vm.StepProgramCommand, "previous");
            Bind(Key.PageDown, modifiers, vm.StepProgramCommand, "next");
        }

        var pages = new (Key Key, string Page, Button Button)[]
        {
            (Key.D1, "program", NavProgramButton), (Key.D2, "library", NavLibraryButton),
            (Key.D3, "backups", NavBackupsButton), (Key.D4, "system", NavSystemButton),
        };
        for (var i = 0; i < pages.Length; i++)
        {
            Bind(pages[i].Key, command, vm.NavigateCommand, pages[i].Page, inMacMenu: true);
            ToolTip.SetTip(pages[i].Button, Keys((i + 1).ToString()));
        }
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
