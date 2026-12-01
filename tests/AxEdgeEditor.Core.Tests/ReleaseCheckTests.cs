using AxEdgeEditor.Core.Updates;

namespace AxEdgeEditor.Core.Tests;

public class ReleaseCheckTests
{
    [Theory]
    [InlineData("v0.5.0", "0.5.0")]
    [InlineData("0.6.1+3a5b9c", "0.6.1")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("v2.0.0-beta.1", "2.0.0")]
    public void Parses_tags_and_informational_versions(string text, string expected) =>
        Assert.Equal(Version.Parse(expected), ReleaseCheck.ParseVersion(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    public void Rejects_what_is_not_a_version(string? text) => Assert.Null(ReleaseCheck.ParseVersion(text));

    [Fact]
    public void Reads_the_latest_release_json()
    {
        var json = """{"tag_name":"v0.6.0","html_url":"https://github.com/andras-k/ax-edge-editor/releases/tag/v0.6.0","draft":false,"prerelease":false,"name":"v0.6.0"}""";
        var release = ReleaseCheck.ParseLatest(json)!;
        Assert.Equal(new Version(0, 6, 0), release.Version);
        Assert.Equal("https://github.com/andras-k/ax-edge-editor/releases/tag/v0.6.0", release.Url);

        Assert.Null(ReleaseCheck.ParseLatest("""{"tag_name":"v0.7.0","prerelease":true}"""));
        Assert.Null(ReleaseCheck.ParseLatest("""{"message":"API rate limit exceeded"}"""));
        Assert.Null(ReleaseCheck.ParseLatest("not json"));
        // only GitHub pages are opened
        Assert.Equal(ReleaseCheck.ReleasesPage, ReleaseCheck.ParseLatest("""{"tag_name":"v0.6.0","html_url":"https://evil.example/x"}""")!.Url);
    }

    [Fact]
    public void Newer_only_when_the_release_is_ahead()
    {
        var latest = new ReleaseInfo(new Version(0, 6, 0), "v0.6.0", ReleaseCheck.ReleasesPage);
        Assert.Same(latest, ReleaseCheck.NewerThan(new Version(0, 5, 0), latest));
        Assert.Null(ReleaseCheck.NewerThan(new Version(0, 6, 0), latest));
        Assert.Null(ReleaseCheck.NewerThan(new Version(0, 7, 0), latest));
        Assert.Null(ReleaseCheck.NewerThan(null, latest));
    }
}
