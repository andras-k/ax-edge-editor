using System;
using System.Linq;
using Avalonia.Controls;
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
            if (e.Source is Button { CommandParameter: ConnectionOption }) flyout.Hide();
        });

        ProgramListBox.SelectionChanged += (_, e) =>
        {
            if (DataContext is MainViewModel vm && e.AddedItems.Count > 0 && e.AddedItems[0] is ProgramListItem item)
                _ = vm.OpenProgramAsync(item.Number);
        };
    }

    private bool _keepViewModel;

    /// <summary>Closes this window without disposing the view-model (used when the window is rebuilt for another language).</summary>
    public void CloseKeepingViewModel()
    {
        _keepViewModel = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (!_keepViewModel) (DataContext as IDisposable)?.Dispose();
    }
}
