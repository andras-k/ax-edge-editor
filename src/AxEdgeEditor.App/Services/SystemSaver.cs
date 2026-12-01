using System;
using System.Collections.Generic;
using System.IO;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Services;

/// <summary>
/// The one way the app overwrites the unit's system settings: save the current settings to a file, write only the
/// changed blocks, read them back and compare. Copies go next to the slot backups
/// (%LOCALAPPDATA%\AxEdgeEditor\slot-backups\System 2026-12-01 101500.syx).
/// </summary>
public static class SystemSaver
{
    /// <summary>Returns the safety copy of the previous settings (null on the virtual unit, which never touches files).</summary>
    public static string? Save(AxEdgeSession session, SystemData data, IReadOnlyCollection<string> changedBlocks, Action<int, int>? progress = null)
    {
        string? backup = null;
        if (!session.IsVirtual)
        {
            var current = session.ReadSystem();
            Directory.CreateDirectory(SlotBackups.Folder);
            backup = Path.Combine(SlotBackups.Folder, $"System {DateTime.Now:yyyy-MM-dd HHmmss}.syx");
            SysExFile.Write(backup, current.ToMessages());
        }
        session.SaveSystemVerified(data, changedBlocks, progress);
        return backup;
    }
}
