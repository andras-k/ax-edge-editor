using System;
using System.IO;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Services;

/// <summary>
/// Copies of a slot taken right before the editor overwrites it on the unit
/// (%LOCALAPPDATA%\AxEdgeEditor\slot-backups\P072 Deep Bass 2026-11-30 152810.syx).
/// </summary>
public static class SlotBackups
{
    public static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxEdgeEditor", "slot-backups");

    public static string Save(int number, ProgramData program)
    {
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, $"P{number:000} {BackupWriter.SafeFileName(program.Name)} {DateTime.Now:yyyy-MM-dd HHmmss}.syx");
        SysExFile.Write(file, program.ToMessages(AxEdgeMap.UserProgram(number)));
        return file;
    }
}
