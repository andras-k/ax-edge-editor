using System;
using System.Diagnostics;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Updates;

namespace AxEdgeEditor.App.Services;

/// <summary>Web pages the app links to, opened in the default browser.</summary>
public static class Links
{
    public static readonly string Project = $"https://github.com/{ReleaseCheck.Repository}";
    public static readonly string Guide = $"{Project}/wiki";
    public static readonly string Issues = $"{Project}/issues";

    /// <summary>Opens <paramref name="url"/>; false (logged) when no browser could be started.</summary>
    public static bool Open(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("App", $"opening {url} failed", ex);
            return false;
        }
    }
}
