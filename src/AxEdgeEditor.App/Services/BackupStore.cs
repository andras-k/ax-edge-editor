using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxEdgeEditor.Core.Backup;

namespace AxEdgeEditor.App.Services;

/// <summary>Where full backups live: next to the newest one found (the repo's backups/ when run from source), else Documents.</summary>
public static class BackupStore
{
    public static string Root =>
        BackupLocator.FindDefault() is { } latest && Path.GetDirectoryName(latest) is { } parent
            ? parent
            : BackupLocator.DocumentsBackups;

    public sealed record FullBackup(string Folder, DateTime CreatedAt, string? Firmware, int Programs, int Tones, int Errors)
    {
        public string Name => Path.GetFileName(Folder);
    }

    public static List<FullBackup> List()
    {
        var list = new List<FullBackup>();
        var root = Root;
        List<string> folders;
        try
        {
            if (!Directory.Exists(root)) return list;
            folders = Directory.EnumerateDirectories(root).Where(BackupReader.IsBackupFolder).ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return list; // a folder we may not read lists no backups instead of taking the page down
        }
        foreach (var dir in folders)
        {
            try
            {
                var m = BackupReader.ReadManifest(dir);
                list.Add(new FullBackup(dir, m.CreatedAt == default ? Directory.GetCreationTime(dir) : m.CreatedAt,
                    m.Firmware, m.Programs.Count, m.Tones.Count, m.Errors.Count));
            }
            catch (Exception)
            {
                // unreadable manifest: not offered
            }
        }
        return list.OrderByDescending(b => b.CreatedAt).ToList();
    }

    public static string NewFolder() => Path.Combine(Root, $"AX-Edge {DateTime.Now:yyyy-MM-dd HHmmss}");
}
