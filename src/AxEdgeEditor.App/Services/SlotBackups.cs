using System;
using System.IO;
using System.Linq;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Services;

/// <summary>
/// Copies of a slot taken right before the editor overwrites it on the unit
/// (%LOCALAPPDATA%\AxEdgeEditor\slot-backups\P072 Deep Bass 2026-11-30 152810.syx; user tones as T###).
/// </summary>
public static class SlotBackups
{
    /// <summary>Where the copies are kept (tests point it at a temporary folder).</summary>
    public static string Folder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxEdgeEditor", "slot-backups");

    /// <summary>One safety copy: slot number, program or tone name and when it was taken (from the file name).</summary>
    public sealed record Entry(string File, int Number, string Name, DateTime TakenAt, bool IsTone = false);

    private static readonly System.Text.RegularExpressions.Regex FilePattern =
        new(@"^(?<kind>[PT])(?<n>\d{3}) (?<name>.*) (?<date>\d{4}-\d{2}-\d{2} \d{6})$");

    public static System.Collections.Generic.List<Entry> List()
    {
        var list = new System.Collections.Generic.List<Entry>();
        if (!Directory.Exists(Folder)) return list;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.syx"))
        {
            var m = FilePattern.Match(Path.GetFileNameWithoutExtension(file));
            if (!m.Success) continue;
            var taken = DateTime.TryParseExact(m.Groups["date"].Value, "yyyy-MM-dd HHmmss",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
                ? d : File.GetLastWriteTime(file);
            list.Add(new Entry(file, int.Parse(m.Groups["n"].Value), m.Groups["name"].Value, taken, m.Groups["kind"].Value == "T"));
        }
        list.Sort((a, b) => b.TakenAt.CompareTo(a.TakenAt));
        return list;
    }

    public static ToneData LoadTone(Entry entry) =>
        ToneData.FromMessages(AxEdgeMap.UserTone(entry.Number), SysExFile.Read(entry.File).Select(m => (m.Address, m.Data)));

    public static ProgramData Load(Entry entry) =>
        ProgramData.FromMessages(AxEdgeMap.UserProgram(entry.Number), SysExFile.Read(entry.File).Select(m => (m.Address, m.Data)));

    public static string Save(int number, ProgramData program)
    {
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, $"P{number:000} {BackupWriter.SafeFileName(program.Name)} {DateTime.Now:yyyy-MM-dd HHmmss}.syx");
        SysExFile.Write(file, program.ToMessages(AxEdgeMap.UserProgram(number)));
        return file;
    }

    public static string SaveTone(int number, ToneData tone)
    {
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, $"T{number:000} {BackupWriter.SafeFileName(tone.Name)} {DateTime.Now:yyyy-MM-dd HHmmss}.syx");
        SysExFile.Write(file, tone.ToMessages(AxEdgeMap.UserTone(number)));
        return file;
    }
}
