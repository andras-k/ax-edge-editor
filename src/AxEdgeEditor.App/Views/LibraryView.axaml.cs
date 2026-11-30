using Avalonia.Controls;
using Avalonia.Input;
using AxEdgeEditor.App.ViewModels;

namespace AxEdgeEditor.App.Views;

public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();
        // double-click a program row opens it in the editor
        ProgramsList.DoubleTapped += (_, _) =>
        {
            if (DataContext is LibraryViewModel vm && ProgramsList.SelectedItem is ProgramRow row)
                vm.OpenProgramCommand.Execute(row.Number);
        };
    }
}
