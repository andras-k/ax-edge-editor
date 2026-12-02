using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class WaveListTests
{
    public WaveListTests() => Log.Enabled = false;

    [Fact]
    public void Reads_the_wave_list_in_read_only_mode_without_writing()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        var reports = new List<(int Done, int Total)>();

        var list = session.ReadWaveList((d, t) => reports.Add((d, t)));

        Assert.Equal(["INT-A", "INT-B", "INT-C", "EXZ001"], list.Banks.Select(b => b.Label));
        Assert.Equal([10, 8, 11, 1001], list.Banks.Select(b => b.GroupId));
        Assert.Equal(WaveBank.Expansion, list.Banks[3].GroupType);
        Assert.Equal("DemoExp – Demo Expansion", list.Banks[3].Description);
        Assert.Equal(VirtualAxEdge.SampleWaves.Count, list.Count);
        Assert.Equal("EXZ001:DemoExp", list.Signature);
        Assert.Equal("EXZ001:DemoExp", session.ReadExpansionSignature());
        Assert.Equal((list.Count, list.Count), reports[^1]);
        Assert.Empty(unit.Writes);
    }

    [Fact]
    public void Wave_numbers_are_the_values_a_tone_stores()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        var list = session.ReadWaveList();

        Assert.Equal("Saw 1", list.Find(WaveBank.Internal, 10, 1)!.Name);
        Assert.Equal("Piano 1 R", list.Describe(WaveBank.Internal, 8, 2));
        Assert.Equal("OFF", list.Describe(WaveBank.Internal, 8, 0));
        Assert.Equal("EXZ007 #12", list.Describe(WaveBank.Expansion, 1007, 12));
        Assert.Equal("INT-A #99", list.Describe(WaveBank.Internal, 10, 99));
    }

    [Fact]
    public void An_empty_unit_gives_an_empty_list()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero, Waves = WaveList.Empty };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        Assert.Equal(0, session.ReadWaveList().Count);
        Assert.Equal("", session.ReadExpansionSignature());
    }

    [Fact]
    public void Read_only_guard_lets_through_list_queries_only()
    {
        Assert.True(ReadOnlyTransport.IsAllowed(ListQueries.WaveCount(false, 2)));
        Assert.True(ReadOnlyTransport.IsAllowed(ListQueries.WaveNames(true, 1, 196)));
        Assert.True(ReadOnlyTransport.IsAllowed(ListQueries.SlotCount()));
        Assert.True(ReadOnlyTransport.IsAllowed(ListQueries.SlotNames(2)));

        // the same address with other data, other command addresses and ordinary memory writes stay blocked
        Assert.False(ReadOnlyTransport.IsAllowed(SysExFile.BuildDt1(ListQueries.WaveQuery, [0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0])));
        Assert.False(ReadOnlyTransport.IsAllowed(SysExFile.BuildDt1(ListQueries.WaveQuery, [0x7F])));
        Assert.False(ReadOnlyTransport.IsAllowed(SysExFile.BuildDt1(RolandAddress.FromBytes(0x0F, 0, 0x70, 0), [0, 0, 0, 0])));
        Assert.False(ReadOnlyTransport.IsAllowed(SysExFile.BuildDt1(AxEdgeMap.UserTone(1), [0, 0, 0, 0])));
    }

    [Theory]
    [InlineData("MG Saw 1", WaveCategories.Synth)]
    [InlineData("JP-8 Square", WaveCategories.Synth)]
    [InlineData("808 Cowbell", WaveCategories.Drums)]
    [InlineData("626 Cla", WaveCategories.Drums)]
    [InlineData("Clav 3A", WaveCategories.Keys)]
    [InlineData("Clarinet C", WaveCategories.Wind)]
    [InlineData("Ac Piano1 pL", WaveCategories.Piano)]
    [InlineData("Wurly hard A", WaveCategories.EPiano)]
    [InlineData("Cello Vib", WaveCategories.Strings)]
    [InlineData("Vn mp A  L", WaveCategories.Strings)]
    [InlineData("Fretless C", WaveCategories.Bass)]
    [InlineData("Jazz Gtr 1 B", WaveCategories.Guitar)]
    [InlineData("Tpt Sect. A", WaveCategories.Brass)]
    [InlineData("Female Aahs", WaveCategories.Voice)]
    [InlineData("Rtry Org 2 R", WaveCategories.Organ)]
    [InlineData("MMG Pink Nz", WaveCategories.Noise)]
    [InlineData("Pi", WaveCategories.Other)]
    public void Guesses_a_category_from_the_name(string name, string category) =>
        Assert.Equal(category, WaveCategories.Guess(name));
}
