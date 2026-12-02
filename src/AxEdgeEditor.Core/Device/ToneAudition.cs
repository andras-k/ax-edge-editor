using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Device;

/// <summary>
/// Lets the unit play a tone that is being edited, without storing anything: User Tone <c>number</c> is put into
/// <c>part</c> of the Temporary Program, then the edited tone is sent to that part's Temporary Tone and every
/// further change follows live. <see cref="Dispose"/> puts the part's previous tone back, which makes the unit
/// reload the stored tone and drop the unsaved edits.
/// </summary>
public sealed class ToneAudition : IDisposable
{
    private readonly AxEdgeSession _session;
    private readonly ProgramData _temporary;
    private readonly ProgramPart _part;
    private readonly ToneRef _original;
    private readonly ByteChange _toneRef;
    private readonly LiveEditSender _sender;
    private readonly ToneData _tone;
    private bool _disposed;

    public int Part { get; }

    /// <summary>Raised when sending fails (e.g. the connection dropped).</summary>
    public event Action<Exception>? Failed;

    public ToneAudition(AxEdgeSession session, ToneData tone, int number, int part = 1)
    {
        _session = session;
        _tone = tone;
        Part = part;
        _temporary = session.ReadTemporaryProgram();
        _part = _temporary.AllParts.ElementAt(part - 1);
        _original = _part.Tone;
        _toneRef = new ByteChange(_part.ToneBlock.Def.Name, 0, 3);
        if (_original != ToneRef.User(number))
        {
            _part.Tone = ToneRef.User(number);
            session.WriteTemporary(_temporary, _toneRef);
        }
        _sender = new LiveEditSender(session, tone, part);
        _sender.Failed += ex => Failed?.Invoke(ex);
        foreach (var block in tone.Blocks) block.Changed += _sender.Enqueue;
        _sender.EnqueueAll();
    }

    /// <summary>Sends the whole tone again (after Revert or an import replaced many values).</summary>
    public void ResendAll() => _sender.EnqueueAll();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var block in _tone.Blocks) block.Changed -= _sender.Enqueue;
        _sender.Dispose();
        _part.Tone = _original;
        try
        {
            _session.WriteTemporary(_temporary, _toneRef);
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error("ToneAudition", $"restoring part {Part} tone failed", ex);
        }
    }
}
