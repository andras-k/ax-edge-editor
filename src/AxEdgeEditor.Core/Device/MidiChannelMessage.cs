namespace AxEdgeEditor.Core.Device;

/// <summary>A received MIDI channel message (note on/off, control change …) – the editor only listens to these.</summary>
public readonly record struct MidiChannelMessage(byte Status, byte Data1, byte Data2)
{
    public int Channel => (Status & 0x0F) + 1;
    public int Kind => Status & 0xF0;
    public bool IsNoteOn => Kind == 0x90 && Data2 > 0;
    public bool IsNoteOff => Kind == 0x80 || (Kind == 0x90 && Data2 == 0);
    /// <summary>All Sound Off (CC 120) or All Notes Off (CC 123).</summary>
    public bool IsAllNotesOff => Kind == 0xB0 && Data1 is 120 or 123;
}

/// <summary>A transport that also reports incoming channel messages (the AX-Edge sends the notes you play).</summary>
public interface IMidiNoteSource
{
    event Action<MidiChannelMessage>? ChannelMessage;
}

/// <summary>Which notes are held right now and how hard they were struck (from note on / off messages).</summary>
public sealed class HeldNotes
{
    private readonly Dictionary<int, int> _notes = [];
    private readonly Dictionary<(int Channel, int Note), int> _byChannel = [];

    /// <summary>Note number → velocity of the held notes (several channels playing the same key count once, loudest wins).</summary>
    public IReadOnlyDictionary<int, int> Notes => _notes;

    /// <summary>Returns true when the held notes changed.</summary>
    public bool Apply(MidiChannelMessage m)
    {
        if (m.IsNoteOn) _byChannel[(m.Channel, m.Data1)] = m.Data2;
        else if (m.IsNoteOff) { if (!_byChannel.Remove((m.Channel, m.Data1))) return false; }
        else if (m.IsAllNotesOff) { if (_byChannel.Count == 0) return false; _byChannel.Clear(); }
        else return false;
        _notes.Clear();
        foreach (var ((_, note), velocity) in _byChannel)
            _notes[note] = Math.Max(_notes.GetValueOrDefault(note), velocity);
        return true;
    }

    public void Clear()
    {
        _byChannel.Clear();
        _notes.Clear();
    }
}
