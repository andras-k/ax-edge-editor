using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Services;

/// <summary>The one way the app overwrites a program slot: back the slot up, write, read back and compare.</summary>
public static class ProgramSaver
{
    /// <summary>Returns the safety copy of the previous slot content (null on the virtual unit, which never touches files).</summary>
    public static string? Save(AxEdgeSession session, int number, ProgramData data)
    {
        string? backup = null;
        if (!session.IsVirtual) backup = SlotBackups.Save(number, session.ReadProgram(number));
        session.SaveProgramVerified(number, data);
        return backup;
    }
}
