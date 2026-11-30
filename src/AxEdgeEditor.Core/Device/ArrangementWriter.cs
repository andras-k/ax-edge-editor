using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Device;

public sealed record ArrangementResult(IReadOnlyList<int> Written, IReadOnlyDictionary<int, ProgramData> NewContent);

/// <summary>
/// Writes a <see cref="ProgramArrangement"/> to the unit: reads every slot involved fresh from the unit (the library
/// may be older), hands each one to <paramref name="backupSlot"/> before anything is written, then writes and
/// verifies only the slots whose content really changes.
/// </summary>
public static class ArrangementWriter
{
    public static ArrangementResult Apply(AxEdgeSession session, ProgramArrangement plan,
        Action<int, ProgramData> backupSlot, IProgress<BackupProgress>? progress = null, CancellationToken ct = default)
    {
        var changes = plan.Changes;
        // every slot that is overwritten, and every slot whose current program moves somewhere else
        var involved = changes.SelectMany(c => c.Entry.FromSlot is { } from ? new[] { c.Slot, from } : [c.Slot])
            .Distinct().Order().ToList();

        // 1) read everything that is moved or overwritten, as it is on the unit right now
        var current = new Dictionary<int, ProgramData>();
        for (var i = 0; i < involved.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            current[involved[i]] = session.ReadProgram(involved[i]);
            progress?.Report(new BackupProgress("Read", i + 1, involved.Count, $"P{involved[i]:000} {current[involved[i]].Name}"));
        }

        // 2) safety copies of every slot that will be overwritten
        foreach (var (slot, _) in changes) backupSlot(slot, current[slot]);

        // 3) write (skipping slots that already hold identical data) and verify
        var written = new List<int>();
        var result = new Dictionary<int, ProgramData>();
        for (var i = 0; i < changes.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var (slot, entry) = changes[i];
            var data = entry.External?.Data.Clone() ?? current[entry.FromSlot!.Value].Clone();
            result[slot] = data;
            if (!SameContent(data, current[slot]))
            {
                session.SaveProgramVerified(slot, data);
                written.Add(slot);
            }
            progress?.Report(new BackupProgress("Write", i + 1, changes.Count, $"P{slot:000} {data.Name}"));
        }
        return new ArrangementResult(written, result);
    }

    private static bool SameContent(ProgramData a, ProgramData b) =>
        a.Blocks.All(block => block.Data.AsSpan().SequenceEqual(b.Block(block.Def.Name).Data));
}
