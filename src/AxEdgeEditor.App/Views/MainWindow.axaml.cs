using System;
using Avalonia.Controls;
using AxEdgeEditor.App.ViewModels;

namespace AxEdgeEditor.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ProgramListBox.SelectionChanged += (_, e) =>
        {
            if (DataContext is MainViewModel vm && e.AddedItems.Count > 0 && e.AddedItems[0] is ProgramListItem item)
                _ = vm.OpenProgramAsync(item.Number);
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        (DataContext as IDisposable)?.Dispose();
    }
}
