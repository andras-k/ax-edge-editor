using System.Net.Http.Headers;
using System.Text.Json;

namespace AxEdgeEditor.Core.Updates;

/// <summary>The newest published release: its version and the page to download it from.</summary>
public sealed record ReleaseInfo(Version Version, string Tag, string Url);

/// <summary>
/// Asks GitHub for the newest release of the editor (public API, no account, nothing about the user is sent) and
/// compares it with the running version.
/// </summary>
public static class ReleaseCheck
{
    public const string Repository = "andras-k/ax-edge-editor";
    public static readonly string LatestApi = $"https://api.github.com/repos/{Repository}/releases/latest";
    public static readonly string ReleasesPage = $"https://github.com/{Repository}/releases/latest";

    /// <summary>"v0.5.0", "0.5.0", "0.5.0+abc" or "0.5.0-beta" → 0.5.0; null when it isn't a version.</summary>
    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim().TrimStart('v', 'V');
        var end = t.IndexOfAny(['+', '-', ' ']);
        if (end >= 0) t = t[..end];
        if (!Version.TryParse(t, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0)); // compare major.minor.patch only
    }

    /// <summary>The release from GitHub's "latest release" JSON; null for drafts, pre-releases or anything unexpected.</summary>
    public static ReleaseInfo? ParseLatest(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("draft", out var draft) && draft.GetBoolean()) return null;
            if (root.TryGetProperty("prerelease", out var pre) && pre.GetBoolean()) return null;
            var tag = root.GetProperty("tag_name").GetString();
            var url = root.TryGetProperty("html_url", out var u) ? u.GetString() : null;
            return ParseVersion(tag) is { } version && tag is not null
                ? new ReleaseInfo(version, tag, url is { Length: > 0 } && url.StartsWith("https://github.com/", StringComparison.Ordinal) ? url : ReleasesPage)
                : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The newer release, or null when <paramref name="current"/> is up to date (or unknown).</summary>
    public static ReleaseInfo? NewerThan(Version? current, ReleaseInfo? latest) =>
        current is not null && latest is not null && latest.Version > current ? latest : null;

    /// <summary>Fetches the newest release; null when offline, rate-limited or anything else goes wrong.</summary>
    public static async Task<ReleaseInfo?> FetchLatestAsync(HttpClient http, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestApi);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("AxEdgeEditor", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return null;
        return ParseLatest(await response.Content.ReadAsStringAsync(ct));
    }
}
