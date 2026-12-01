using System.Text.Json;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Backup;

/// <summary>Loads a backup folder written by <see cref="BackupWriter"/>.</summary>
public static class BackupReader
{
    public static bool IsBackupFolder(string folder) => File.Exists(Path.Combine(folder, "manifest.json"));

    /// <summary>
    /// Finds the newest backup folder under <paramref name="root"/> (or <paramref name="root"/> itself); null when there
    /// is none or the folder can't be read (e.g. the system's /private/var/backups, reached by walking up from a macOS
    /// app that Gatekeeper runs from a temporary folder).
    /// </summary>
    public static string? FindLatest(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return null;
            if (IsBackupFolder(root)) return root;
            return Directory.EnumerateDirectories(root)
                .Where(IsBackupFolder)
                .OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d, "manifest.json")))
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public static BackupManifest ReadManifest(string folder) =>
        JsonSerializer.Deserialize<BackupManifestDto>(File.ReadAllText(Path.Combine(folder, "manifest.json")))?.ToManifest()
        ?? throw new InvalidDataException("Empty manifest.json");

    public static Library LoadLibrary(string folder)
    {
        var manifest = ReadManifest(folder);
        var programs = manifest.Programs
            .OrderBy(p => p.Number)
            .Select(p => new ProgramSlot(p.Number, LoadProgram(folder, p.File, p.Number)))
            .ToList();
        var tones = manifest.Tones.OrderBy(t => t.Number).Select(t => new ToneInfo(t.Number, t.Name, t.Category)).ToList();
        return new Library { Programs = programs, Tones = tones, Source = folder, Firmware = manifest.Firmware };
    }

    /// <summary>User Tone <paramref name="number"/> as stored in a backup; null when the backup lacks it.</summary>
    public static ToneData? LoadTone(string folder, BackupManifest manifest, int number)
    {
        var entry = manifest.Tones.FirstOrDefault(t => t.Number == number);
        if (entry is null || !File.Exists(Path.Combine(folder, entry.File))) return null;
        var messages = SysExFile.Read(Path.Combine(folder, entry.File));
        return ToneData.FromMessages(AxEdgeMap.UserTone(number), messages.Select(m => (m.Address, m.Data)));
    }

    public static ProgramData LoadProgram(string folder, string file, int number)
    {
        var messages = SysExFile.Read(Path.Combine(folder, file));
        return ProgramData.FromMessages(AxEdgeMap.UserProgram(number), messages.Select(m => (m.Address, m.Data)));
    }

    /// <summary>All DT1 messages of a backup (system, programs, tones) – the unit's memory image.</summary>
    public static IEnumerable<Dt1Message> ReadAllMessages(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*.syx", SearchOption.AllDirectories))
            foreach (var m in SysExFile.Read(file))
                yield return m;
    }

    // manifest.json is written with PascalCase names by BackupWriter.
    private sealed class BackupManifestDto
    {
        public DateTime CreatedAt { get; set; }
        public string? Firmware { get; set; }
        public string? Source { get; set; }
        public string? SystemFile { get; set; }
        public List<BackupManifest.ProgramEntry> Programs { get; set; } = [];
        public List<BackupManifest.ToneEntry> Tones { get; set; } = [];
        public List<string> Errors { get; set; } = [];

        public BackupManifest ToManifest()
        {
            var m = new BackupManifest { CreatedAt = CreatedAt, Source = Source ?? "", Firmware = Firmware, SystemFile = SystemFile };
            m.Programs.AddRange(Programs);
            m.Tones.AddRange(Tones);
            m.Errors.AddRange(Errors);
            return m;
        }
    }
}
