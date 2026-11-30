using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Services;

/// <summary>The one way the app overwrites a program slot: back the slot up, write, read back and compare.</summary>
public static class ProgramSaver
{
    /// <summary>Returns the safety copy of the previous slot content (null on the virtual unit, which never touches files).</summary>
    /// <param name="progress">(done, total) over reading the slot for the backup, writing and reading back.</param>
    public static string? Save(AxEdgeSession session, int number, ProgramData data, System.Action<int, int>? progress = null)
    {
        var blocks = data.Blocks.Count;
        var offset = session.IsVirtual ? 0 : blocks;
        var total = offset + blocks * 2;
        string? backup = null;
        if (!session.IsVirtual)
            backup = SlotBackups.Save(number, session.ReadProgram(number, (done, _) => progress?.Invoke(done, total)));
        session.SaveProgramVerified(number, data, (done, _) => progress?.Invoke(offset + done, total));
        return backup;
    }
}
