using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Files;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class VocoderTests
{
    private static ProgramData Program(int number = 1)
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero }, false);
        return session.ReadProgram(number);
    }

    [Fact]
    public void Offsets_and_ranges_follow_the_midi_implementation()
    {
        var voc = Program().Vocoder;
        Assert.Equal(8, AxEdgeLayout.Program.Single(b => b.Name == "Program Vocoder").Length);

        voc.Block.Data[0x02] = 55; // reserved byte stays as the unit sent it
        voc.Switch = true; voc.Level = 100; voc.Envelope = 2; voc.CarrierLevel = 90;
        voc.MicSens = 80; voc.MicMixLevel = 10; voc.MicHpf = 6;
        Assert.Equal([1, 100, 55, 2, 90, 80, 10, 6], voc.Block.Data);
        Assert.Equal(3150, VocoderBlock.MicHpfFrequencies[voc.MicHpf]);

        voc.Envelope = 7;
        voc.MicHpf = 20;
        Assert.Equal(2, voc.Envelope);
        Assert.Equal(13, voc.MicHpf);
    }

    [Fact]
    public void Carrier_is_the_fifth_part()
    {
        var program = Program();
        Assert.Equal(5, program.Carrier.Number);
        Assert.Same(program.Block("Program Tone 5"), program.Carrier.ToneBlock);
        Assert.Same(program.Block("Program Zone 5"), program.Carrier.ZoneBlock);
        Assert.Same(program.Block("Program EQ 5"), program.CarrierEq.Block);
        Assert.Equal(5, program.AllParts.Count());

        var changes = new List<ByteChange>();
        program.Changed += changes.Add;
        program.Carrier.Level = 50;
        Assert.Equal("Program Tone 5", Assert.Single(changes).Block);
    }

    [Fact]
    public void Carrier_tone_counts_as_used()
    {
        var program = Program();
        foreach (var part in program.Parts) part.Tone = ToneRef.User(1);
        program.Carrier.Tone = ToneRef.User(42);

        Assert.Equal([1, 42], LibraryProgram.UserTonesOf(program));
        var library = new Library { Programs = [new ProgramSlot(7, program)], Tones = [] };
        Assert.Equal([7], library.ProgramsUsingTone(42));
        Assert.Contains("Program Tone 5", AxEdgeLayout.ProgramSummaryBlocks);
    }
}
