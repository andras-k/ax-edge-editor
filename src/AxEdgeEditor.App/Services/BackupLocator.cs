using System;
using System.IO;
using AxEdgeEditor.Core.Backup;

namespace AxEdgeEditor.App.Services;

/// <summary>Finds the backup folder the editor works from when no unit is connected.</summary>
public static class BackupLocator
{
    /// <summary>
    /// Order: AXEDGE_BACKUP environment variable, then the newest backup in a "backups" folder
    /// next to the app or in any parent folder (so it works when run from the repo).
    /// </summary>
    public static string DocumentsBackups =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AX Edge Editor", "Backups");

    public static string? FindDefault()
    {
        var env = Environment.GetEnvironmentVariable("AXEDGE_BACKUP");
        if (!string.IsNullOrWhiteSpace(env) && BackupReader.FindLatest(env) is { } fromEnv) return fromEnv;

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "backups");
            if (BackupReader.FindLatest(candidate) is { } found) return found;
        }
        // where the app puts backups when it doesn't run from the repository
        return BackupReader.FindLatest(DocumentsBackups);
    }

    /// <summary>A data file next to the app, or in a docs folder above it (the repository when run from source).</summary>
    public static string? FindDataFile(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            foreach (var candidate in new[] { Path.Combine(dir.FullName, name), Path.Combine(dir.FullName, "docs", name) })
                if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
