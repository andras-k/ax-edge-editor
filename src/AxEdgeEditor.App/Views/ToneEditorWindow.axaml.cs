using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.App.ViewModels;

namespace AxEdgeEditor.App.Views;

/// <summary>Tone editor window (one per user tone). Asks before unsaved edits would be lost.</summary>
public partial class ToneEditorWindow : Window
{
    public static readonly IValueConverter OnOpacity = new FuncValueConverter<bool, double>(on => on ? 1 : 0.45);
    public static readonly IValueConverter OnBrush =
        new FuncValueConverter<bool, IBrush>(on => on ? new SolidColorBrush(Color.Parse("#6BD38C")) : Brushes.Gray);

    private bool _closeConfirmed;

    public ToneEditorWindow()
    {
        InitializeComponent();
        // Enter in a value field applies it at once (otherwise the binding updates when the field loses focus)
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.Source is TextBox { DataContext: ToneValueViewModel value } box && box.Classes.Contains("value"))
            {
                value.Text = box.Text ?? "";
                box.Text = value.Text; // shows the value as stored (or the old one when the text didn't fit)
                box.SelectAll();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        Closing += OnClosing;
        Closed += (_, _) => (DataContext as ToneEditorViewModel)?.Dispose();
    }

    public ToneEditorWindow(ToneEditorViewModel vm) : this()
    {
        DataContext = vm;
        vm.ShowWaveBrowser = browser => new WaveBrowserWindow(browser).ShowDialog<WavePick?>(this);
        vm.PickZenologyFile = PickZenologyFileAsync;
        if (ToolsButton.Flyout is FlyoutBase tools) tools.Opened += (_, _) => { vm.PreparePartialTools(); vm.PrepareSaveCopy(); };
        // ⌘Z / Ctrl+Z undo the tone edits (a text field being typed in handles the keys itself first)
        var mac = System.OperatingSystem.IsMacOS();
        var command = mac ? KeyModifiers.Meta : KeyModifiers.Control;
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Z, command), Command = vm.UndoCommand });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Z, command | KeyModifiers.Shift), Command = vm.RedoCommand });
        if (!mac) KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Y, command), Command = vm.RedoCommand });
        ToolTip.SetTip(UndoButton, Localization.Format(Strings.UndoTip, mac ? "⌘Z" : "Ctrl+Z"));
        ToolTip.SetTip(RedoButton, Localization.Format(Strings.RedoTip, mac ? "⇧⌘Z" : "Ctrl+Y"));
        vm.ShowZenologyPicker = picker => new ZenologyPickerWindow(picker).ShowDialog<ZenologyToneRow?>(this);
    }

    private static readonly FilePickerFileType ZenologyType =
        new(Strings.ZpFileType) { Patterns = [.. Core.Files.ZenologyFile.Extensions.Select(e => "*" + e)] };

    /// <summary>Asks for a Zenology bank or export, starting in Zenology's own folder when it exists.</summary>
    private async Task<string?> PickZenologyFileAsync()
    {
        var folder = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
            "Roland Cloud", "ZENOLOGY");
        var start = System.IO.Directory.Exists(folder) ? await StorageProvider.TryGetFolderFromPathAsync(folder) : null;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.TeImportZenology, AllowMultiple = false, FileTypeFilter = [ZenologyType], SuggestedStartLocation = start,
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || DataContext is not ToneEditorViewModel { IsDirty: true } vm) return;
        e.Cancel = true;
        _ = AskAsync(vm);
    }

    private async Task AskAsync(ToneEditorViewModel vm)
    {
        var choice = await new UnsavedChangesDialog(new UnsavedPrompt(
            Localization.Format(Strings.TeUnsaved, vm.NumberLabel, vm.Name), vm.CanAudition)).ShowDialog<UnsavedChoice>(this);
        if (choice == UnsavedChoice.Stay) return;
        if (choice == UnsavedChoice.Save)
        {
            await vm.SaveCommand.ExecuteAsync(null);
            if (vm.IsDirty) return; // saving failed – the status line says why
        }
        _closeConfirmed = true;
        Close();
    }
}
