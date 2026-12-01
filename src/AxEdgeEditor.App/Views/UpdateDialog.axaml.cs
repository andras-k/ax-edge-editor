using Avalonia.Controls;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Updates;

namespace AxEdgeEditor.App.Views;

/// <summary>"A newer version is out" – Close, or open its release page.</summary>
public partial class UpdateDialog : Window
{
    public UpdateDialog() : this(new ReleaseInfo(new System.Version(0, 0, 0), "v0.0.0", ReleaseCheck.ReleasesPage), null) { }

    public UpdateDialog(ReleaseInfo release, System.Action? download)
    {
        InitializeComponent();
        MessageText.Text = Localization.Format(Strings.UpdateMessage, AppVersion.Label, release.Tag.TrimStart('v'));
        CloseButton.Click += (_, _) => Close();
        DownloadButton.Click += (_, _) =>
        {
            download?.Invoke();
            Close();
        };
    }
}
