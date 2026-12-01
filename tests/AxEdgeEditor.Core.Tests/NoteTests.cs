using AxEdgeEditor.Core.Device;

namespace AxEdgeEditor.Core.Tests;

public class NoteTests
{
    [Fact]
    public void Ble_decoder_reports_notes_with_and_without_running_status()
    {
        var decoder = new BleMidiCodec.Decoder();
        var got = new List<MidiChannelMessage>();
        decoder.ChannelMessage += got.Add;

        // header, ts, note on C4 vel 100, ts, (running status) E4 vel 90, then G4 vel 80 without a timestamp
        decoder.Feed([0x80, 0x81, 0x90, 60, 100, 0x82, 64, 90, 67, 80]);
        // note off via velocity 0 and a real note off on channel 2
        decoder.Feed([0x80, 0x83, 0x90, 60, 0, 0x84, 0x81, 64, 40]);

        Assert.Equal(
        [
            new MidiChannelMessage(0x90, 60, 100), new MidiChannelMessage(0x90, 64, 90), new MidiChannelMessage(0x90, 67, 80),
            new MidiChannelMessage(0x90, 60, 0), new MidiChannelMessage(0x81, 64, 40),
        ], got);
        Assert.True(got[3].IsNoteOff);
        Assert.Equal(2, got[4].Channel);
    }

    [Fact]
    public void Held_notes_follow_note_on_and_off_across_channels()
    {
        var held = new HeldNotes();
        Assert.True(held.Apply(new(0x90, 60, 100)));
        Assert.True(held.Apply(new(0x91, 60, 70)));   // the same key on another channel (another part)
        Assert.False(held.Apply(new(0xC0, 5, 0)));    // program change: not a note
        Assert.Equal(100, held.Notes[60]);
        held.Apply(new(0x80, 60, 0));
        Assert.Equal(70, held.Notes[60]);             // still held on channel 2
        held.Apply(new(0x91, 60, 0));
        Assert.Empty(held.Notes);
        held.Apply(new(0x90, 62, 50));
        Assert.True(held.Apply(new(0xB0, 123, 0)));   // all notes off
        Assert.Empty(held.Notes);
    }
}
