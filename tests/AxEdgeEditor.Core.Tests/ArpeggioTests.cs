using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class ArpeggioTests
{
    private static ArpeggioBlock Arp()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero }, false);
        var arp = session.ReadProgram(1).Arpeggio;
        arp.Duration = 100;
        arp.ShuffleRate = 50;
        arp.OctaveRange = 0;
        arp.Grid = 3; // 1/16
        arp.Motif = ArpeggioBlock.MotifUp;
        return arp;
    }

    [Fact]
    public void Offsets_and_ranges_follow_the_midi_implementation()
    {
        var arp = Arp();
        Assert.Equal(9, AxEdgeLayout.Program.Single(b => b.Name == "Program Arpeggio").Length);

        arp.Switch = true; arp.Hold = true; arp.Motif = 4; arp.Duration = 80; arp.Velocity = 0;
        arp.OctaveRange = -2; arp.ShuffleRate = 66; arp.ShuffleResolution = 1; arp.Grid = 5;
        Assert.Equal([1, 1, 4, 80, 0, 62, 66, 1, 5], arp.Block.Data);

        arp.OctaveRange = 9;
        Assert.Equal(3, arp.OctaveRange);
        Assert.Equal(67, arp.Block.Data[0x05]);
        arp.Grid = 8;
        Assert.Equal(5, arp.Grid);
    }

    [Fact]
    public void Preview_orders_notes_by_motif()
    {
        var arp = Arp();
        int[] held = [64, 60, 67]; // pressed E, C, G

        IEnumerable<int> First(int motif, int n) { arp.Motif = motif; return arp.Preview(held).Take(n).Select(x => x.Note); }

        Assert.Equal([60, 64, 67, 60], First(ArpeggioBlock.MotifUp, 4));
        Assert.Equal([67, 64, 60, 67], First(ArpeggioBlock.MotifDown, 4));
        Assert.Equal([60, 64, 67, 64, 60], First(ArpeggioBlock.MotifUpDown, 5));
        Assert.Equal([64, 60, 67, 64], First(ArpeggioBlock.MotifNoteOrder, 4));
        Assert.All(First(ArpeggioBlock.MotifRandom, 16), n => Assert.Contains(n, held));
    }

    [Fact]
    public void Preview_follows_grid_duration_octaves_and_shuffle()
    {
        var arp = Arp();
        int[] held = [60, 64, 67];

        var notes = arp.Preview(held, beats: 1);
        Assert.Equal(4, notes.Count); // 1/16 → 4 per beat
        Assert.Equal(0.25, notes[1].Start, 6);

        arp.Duration = 50;
        Assert.Equal(0.125, arp.Preview(held, 1)[0].Length, 6);

        arp.OctaveRange = 1; // second cycle an octave up, third back
        Assert.Equal([60, 64, 67, 72, 76, 79, 60], arp.Preview(held, 2).Take(7).Select(n => n.Note));
        arp.OctaveRange = -1;
        Assert.Equal(48, arp.Preview(held, 2)[3].Note);

        arp.OctaveRange = 0;
        arp.ShuffleResolution = 0; // 16th
        arp.ShuffleRate = 75;      // off-beat 16ths start at 75 % of the pair
        var swung = arp.Preview(held, 1);
        Assert.Equal(0.0, swung[0].Start, 6);
        Assert.Equal(0.375, swung[1].Start, 6);
        Assert.Equal(0.5, swung[2].Start, 6);
    }
}
