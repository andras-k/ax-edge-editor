using Avalonia.Controls;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;

namespace AxEdgeEditor.App.Views;

/// <summary>"About AX Edge Editor" (the macOS app menu): version, what the app is, links to the guide and the project.</summary>
public partial class AboutDialog : Window
{
    public AboutDialog()
    {
        InitializeComponent();
        VersionText.Text = AppVersion.Current is null
            ? Strings.AboutDevBuild
            : Localization.Format(Strings.AboutVersion, AppVersion.Label);
        CopyrightText.Text = "© 2026 Kryštof Andráš · MIT License";
        GuideButton.Click += (_, _) => Links.Open(Links.Guide);
        ProjectButton.Click += (_, _) => Links.Open(Links.Project);
        CloseButton.Click += (_, _) => Close();
    }
}
