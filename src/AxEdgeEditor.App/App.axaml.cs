using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using AxEdgeEditor.App.Services;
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
            Localization.Apply(Localization.DefaultFor(AppSettings.Load().Language));
            var vm = new MainViewModel();
            desktop.MainWindow = new MainWindow { DataContext = vm };
            // XAML texts are read when the window is built, so a language change rebuilds the window (same view-model)
            vm.LanguageChanged += () =>
            {
                var old = desktop.MainWindow;
                var window = new MainWindow { DataContext = vm };
                if (old is not null)
                {
                    window.WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.Manual;
                    window.Position = old.Position;
                    window.Width = old.Width;
                    window.Height = old.Height;
                    window.WindowState = old.WindowState;
                }
                desktop.MainWindow = window;
                window.Show();
                if (old is MainWindow oldMain) oldMain.CloseKeepingViewModel();
            };
            // arguments: [backup folder] [--offline]   (--offline = virtual unit only, never touches hardware)
            var args = desktop.Args ?? [];
            var offline = args.Contains("--offline");
            var backup = args.FirstOrDefault(a => !a.StartsWith("--"));
            _ = vm.InitializeAsync(backup, virtualOnly: offline);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
