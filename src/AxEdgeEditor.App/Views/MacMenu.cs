using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.App.ViewModels;

namespace AxEdgeEditor.App.Views;

/// <summary>
/// The macOS menu bar. The app menu ("AX Edge Editor") gets About instead of Avalonia's "About Avalonia"; Avalonia adds
/// Services, Hide, Hide Others, Show All and Quit below it, named after Application.Name. The window adds Program, Edit,
/// View, Window and Help. Built with the window, so a language change (which rebuilds the window) rebuilds the menus too.
/// The ⌘ shortcuts shown here are handled by the menu, so MainWindow binds them as keys only on Windows.
/// </summary>
public static class MacMenu
{
    private static NativeMenuItem? _about;

    public static void Attach(MainWindow window, MainViewModel vm)
    {
        if (!OperatingSystem.IsMacOS() || Application.Current is not { } app) return;

        // Avalonia sets up its default app menu at start ("About Avalonia", then Services, Hide…, Quit in the same menu)
        // and keeps watching that instance only: swap just the About item (Avalonia's, or ours in the previous language)
        var appMenu = NativeMenu.GetMenu(app);
        if (appMenu is null) NativeMenu.SetMenu(app, appMenu = []);
        var index = _about is not null ? appMenu.Items.IndexOf(_about) : -1;
        if (index < 0 && appMenu.Items.Count > 0 && appMenu.Items[0] is NativeMenuItem { Header: "About Avalonia" }) index = 0;
        if (index >= 0) appMenu.Items.RemoveAt(index);
        _about = Item(Strings.MenuAbout, () => new AboutDialog().ShowDialog(window));
        appMenu.Items.Insert(Math.Max(index, 0), _about);

        var program = Menu(Strings.NavProgram,
            Item(Strings.Save, vm.SaveShortcutCommand, Key.S),
            Item(Strings.MenuCompare, vm.CompareShortcutCommand, Key.B),
            new NativeMenuItemSeparator(),
            Item(Strings.PrevProgram, vm.StepProgramCommand, parameter: "previous"),
            Item(Strings.NextProgram, vm.StepProgramCommand, parameter: "next"));

        // ⌘Z in a text field (program name, tempo) undoes the typing there, as the key did before the menu had it
        var edit = Menu(Strings.MenuEdit,
            Item(Strings.MenuUndo, () => { if (FocusedTextBox(window) is { } box) box.Undo(); else vm.UndoCommand.Execute(null); }, Key.Z),
            Item(Strings.MenuRedo, () => { if (FocusedTextBox(window) is { } box) box.Redo(); else vm.RedoCommand.Execute(null); },
                Key.Z, KeyModifiers.Shift));

        var view = Menu(Strings.MenuView,
            Item(Strings.NavProgram, vm.NavigateCommand, Key.D1, parameter: "program"),
            Item(Strings.NavLibrary, vm.NavigateCommand, Key.D2, parameter: "library"),
            Item(Strings.NavBackups, vm.NavigateCommand, Key.D3, parameter: "backups"),
            Item(Strings.NavSystem, vm.NavigateCommand, Key.D4, parameter: "system"));

        var windowMenu = Menu(Strings.MenuWindow,
            Item(Strings.MenuMinimize, () => window.WindowState = WindowState.Minimized, Key.M),
            Item(Strings.MenuZoom, () => window.WindowState =
                window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));

        var help = Menu(Strings.MenuHelp,
            Item(Strings.MenuGuide, () => Links.Open(Links.Guide)),
            Item(Strings.MenuReportProblem, () => Links.Open(Links.Issues)));

        NativeMenu.SetMenu(window, [program, edit, view, windowMenu, help]);
    }

    private static TextBox? FocusedTextBox(Window window) =>
        window.FocusManager?.GetFocusedElement() as TextBox;

    private static NativeMenuItem Menu(string header, params NativeMenuItemBase[] items)
    {
        var menu = new NativeMenu();
        foreach (var item in items) menu.Add(item);
        return new NativeMenuItem(header) { Menu = menu };
    }

    private static NativeMenuItem Item(string header, System.Windows.Input.ICommand command, Key? key = null,
        KeyModifiers modifiers = KeyModifiers.None, string? parameter = null) =>
        new(header)
        {
            Command = command,
            CommandParameter = parameter,
            Gesture = key is { } k ? new KeyGesture(k, KeyModifiers.Meta | modifiers) : null,
        };

    private static NativeMenuItem Item(string header, Action click, Key? key = null, KeyModifiers modifiers = KeyModifiers.None)
    {
        var item = new NativeMenuItem(header) { Gesture = key is { } k ? new KeyGesture(k, KeyModifiers.Meta | modifiers) : null };
        item.Click += (_, _) => click();
        return item;
    }
}
