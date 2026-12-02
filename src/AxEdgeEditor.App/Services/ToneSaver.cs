using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Services;

/// <summary>The one way the app overwrites a user tone: back the slot up, write, read back and compare.</summary>
public static class ToneSaver
{
    /// <summary>Returns the safety copy of the previous tone (null on the virtual unit, which never touches files).</summary>
    /// <param name="progress">(done, total) over reading the slot for the backup, writing and reading back.</param>
    public static string? Save(AxEdgeSession session, int number, ToneData tone, System.Action<int, int>? progress = null)
    {
        var blocks = tone.Blocks.Count;
        var offset = session.IsVirtual ? 0 : blocks;
        var total = offset + blocks * 2;
        string? backup = null;
        if (!session.IsVirtual)
            backup = SlotBackups.SaveTone(number, session.ReadTone(number, (done, _) => progress?.Invoke(done, total), fromUnit: true));
        session.SaveToneVerified(number, tone, (done, _) => progress?.Invoke(offset + done, total));
        return backup;
    }
}
