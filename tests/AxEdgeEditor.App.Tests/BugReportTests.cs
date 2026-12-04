using AxEdgeEditor.App.Services;

namespace AxEdgeEditor.App.Tests;

public class BugReportTests
{
    [Fact]
    public void The_link_opens_a_new_issue_with_version_system_and_unit()
    {
        var url = BugReport.NewIssueUrl("AX-Edge fw 1.01 via Bluetooth");
        Assert.StartsWith("https://github.com/andras-k/ax-edge-editor/issues/new?body=", url);

        var body = Uri.UnescapeDataString(url[(url.IndexOf("body=", StringComparison.Ordinal) + 5)..]);
        Assert.Contains("**What happened?**", body);
        Assert.Contains($"AX Edge Editor {AppVersion.Label}", body);
        Assert.Contains(BugReport.OperatingSystemLabel, body);
        Assert.Contains("AX-Edge fw 1.01 via Bluetooth", body);
    }

    [Fact]
    public void Nothing_personal_goes_into_the_link()
    {
        var url = Uri.UnescapeDataString(BugReport.NewIssueUrl("not connected"));
        Assert.DoesNotContain(Environment.UserName, url);
        Assert.DoesNotContain(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), url);
        Assert.DoesNotContain(Environment.MachineName, url);
    }
}
