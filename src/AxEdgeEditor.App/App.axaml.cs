using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.App.Views;

namespace AxEdgeEditor.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainViewModel();
            desktop.MainWindow = new MainWindow { DataContext = vm };
            var backup = desktop.Args is { Length: > 0 } args ? args[0] : null;
            _ = vm.InitializeAsync(backup);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
