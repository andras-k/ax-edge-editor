namespace AxEdgeEditor.Core.Model;

/// <summary>
/// Undo / redo for an edited program. Watches <see cref="ProgramData.Changed"/> and keeps, per step, the bytes before
/// and after. One user action is one step: changes raised together (e.g. both ends of a key range) and a slider being
/// dragged over the same value are merged into the step before.
/// </summary>
public sealed class ProgramHistory
{
    /// <summary>Changes this close together belong to one action (a setter that writes several bytes).</summary>
    public static readonly TimeSpan SameAction = TimeSpan.FromMilliseconds(80);
    /// <summary>Repeated changes of the same bytes this close together are one gesture (dragging a slider).</summary>
    public static readonly TimeSpan SameGesture = TimeSpan.FromMilliseconds(1000);
    public const int MaxSteps = 200;

    private readonly ProgramData _program;
    private readonly Func<DateTime> _now;
    private readonly Dictionary<string, byte[]> _shadow = [];
    private readonly List<Step> _undo = [];
    private readonly List<Step> _redo = [];
    private DateTime _lastChange = DateTime.MinValue;
    private bool _applying;

    private sealed record Edit(string Block, int Offset, byte[] Before, byte[] After);

    private sealed class Step
    {
        public List<Edit> Edits { get; } = [];
    }

    public ProgramHistory(ProgramData program, Func<DateTime>? now = null)
    {
        _program = program;
        _now = now ?? (() => DateTime.UtcNow);
        Reset();
        program.Changed += OnChanged;
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public int UndoCount => _undo.Count;

    /// <summary>Raised after every recorded change, undo, redo and reset.</summary>
    public event Action? StateChanged;

    /// <summary>Forgets all steps and takes the program as it is now (after a revert or reload).</summary>
    public void Reset()
    {
        _shadow.Clear();
        foreach (var b in _program.Blocks) _shadow[b.Def.Name] = (byte[])b.Data.Clone();
        _undo.Clear();
        _redo.Clear();
        _lastChange = DateTime.MinValue;
        StateChanged?.Invoke();
    }

    private void OnChanged(ByteChange change)
    {
        if (_applying) return;
        var shadow = _shadow[change.Block];
        var data = _program.Block(change.Block).Data;
        var edit = new Edit(change.Block, change.Offset,
            shadow.AsSpan(change.Offset, change.Length).ToArray(), data.AsSpan(change.Offset, change.Length).ToArray());
        data.AsSpan(change.Offset, change.Length).CopyTo(shadow.AsSpan(change.Offset));

        var now = _now();
        var gap = now - _lastChange;
        _lastChange = now;
        var last = _undo.Count > 0 ? _undo[^1] : null;
        if (last is not null && (gap <= SameAction || (gap <= SameGesture && last.Edits.Any(e => e.Block == edit.Block && e.Offset == edit.Offset && e.Before.Length == edit.Before.Length))))
        {
            var same = last.Edits.FindIndex(e => e.Block == edit.Block && e.Offset == edit.Offset && e.Before.Length == edit.Before.Length);
            if (same >= 0) last.Edits[same] = last.Edits[same] with { After = edit.After }; // keep the first "before"
            else last.Edits.Add(edit);
        }
        else
        {
            var step = new Step();
            step.Edits.Add(edit);
            _undo.Add(step);
            if (_undo.Count > MaxSteps) _undo.RemoveAt(0);
        }
        _redo.Clear();
        StateChanged?.Invoke();
    }

    /// <summary>Puts the last step back; returns the byte ranges it changed (to send / redraw), empty when nothing to undo.</summary>
    public IReadOnlyList<ByteChange> Undo() => Move(_undo, _redo, e => e.Before);

    public IReadOnlyList<ByteChange> Redo() => Move(_redo, _undo, e => e.After);

    private IReadOnlyList<ByteChange> Move(List<Step> from, List<Step> to, Func<Edit, byte[]> bytes)
    {
        if (from.Count == 0) return [];
        var step = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(step);
        var changes = new List<ByteChange>();
        _applying = true;
        try
        {
            var edits = from == _undo ? Enumerable.Reverse(step.Edits) : step.Edits;
            foreach (var e in edits)
            {
                var value = bytes(e);
                value.CopyTo(_program.Block(e.Block).Data.AsSpan(e.Offset));
                value.CopyTo(_shadow[e.Block].AsSpan(e.Offset));
                changes.Add(new ByteChange(e.Block, e.Offset, value.Length));
            }
        }
        finally
        {
            _applying = false;
        }
        _lastChange = DateTime.MinValue; // the next edit starts a new step
        StateChanged?.Invoke();
        return changes;
    }
}
