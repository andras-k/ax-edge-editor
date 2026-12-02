using Avalonia.Controls;
using Avalonia.Interactivity;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Views;

public partial class ProgramEditorView : UserControl
{
    public ProgramEditorView() => InitializeComponent();

    /// <summary>The part's tone button: opens the tone browser and assigns the pick (Cancel leaves the part as it is).</summary>
    private async void OnChooseTone(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not PartViewModel part || TopLevel.GetTopLevel(this) is not Window owner) return;
        var picked = await new ToneBrowserWindow(part.CreateToneBrowser()).ShowDialog<ToneRef?>(owner);
        if (picked is { } tone) part.Tone = tone;
    }
}
