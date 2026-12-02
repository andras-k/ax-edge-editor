using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class ExpansionToneTests
{
    public ExpansionToneTests() => Log.Enabled = false;

    internal static ExpansionToneList SampleList() => new(
    [
        new("EXZ009", "SymphStr", "Symphonique Strings",
        [
            new(1, new ToneRef(93, 0, 0), "Full Strings", 24),
            new(2, new ToneRef(93, 0, 1), "Pizz Section", 24),
            new(3, new ToneRef(93, 0, 2), "Tutti Pad", 36),
        ]),
        new("EXZ013", "GrandPno", "Concert Grand", [new(1, new ToneRef(93, 1, 0), "Concert Grand", 1)]),
    ], "EXZ009:SymphStr|EXZ013:GrandPno");

    [Fact]
    public void Reads_the_expansion_tones_in_read_only_mode_without_writing()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        var reports = new List<(int Done, int Total)>();

        var list = session.ReadExpansionTones((d, t) => reports.Add((d, t)));

        var bank = Assert.Single(list.Banks);
        Assert.Equal(("EXZ001", "DemoExp", "Demo Expansion"), (bank.Id, bank.ShortName, bank.LongName));
        Assert.Equal(VirtualAxEdge.SampleExpansionTones[0].Tones, bank.Tones);
        Assert.Equal("EXZ001:DemoExp", list.Signature);
        Assert.Equal((5, 5), reports[^1]);
        Assert.Empty(unit.Writes);
    }

    [Fact]
    public void A_unit_without_expansions_lists_no_tones()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero, Waves = WaveList.Empty };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        var list = session.ReadExpansionTones();
        Assert.Equal(0, list.Count);
        Assert.Equal("", list.Signature);
    }

    [Fact]
    public void Tone_list_queries_pass_the_read_only_guard()
    {
        Assert.True(ReadOnlyTransport.IsAllowed(ListQueries.ToneCount(ListQueries.ExpansionTones, 1)));
        Assert.True(ReadOnlyTransport.IsAllowed(ListQueries.ToneNames(ListQueries.ExpansionTones, 0, 256)));
        Assert.True(ReadOnlyTransport.IsAllowed(ListQueries.ToneNames(ListQueries.UserTones, 0, 256)));
        Assert.False(ReadOnlyTransport.IsAllowed(SysExFile.BuildDt1(ListQueries.ToneQuery, [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0])));
        Assert.False(ReadOnlyTransport.IsAllowed(SysExFile.BuildDt1(ListQueries.ToneQuery, [2, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0])));
    }

    [Fact]
    public void Parses_a_tone_record()
    {
        // as the unit sent it for EXZ009 tone 1 (slot 1 here)
        byte[] record = [2, 0, 1, 0, 0x5D, 0x03, 0x00, 0x18, .. "Epic Strings    "u8.ToArray()];
        var tone = ListQueries.ParseTone(record)!.Value;
        Assert.Equal((2, 1, 24, new ToneRef(93, 3, 0), "Epic Strings"), (tone.Group, tone.Slot, tone.Category, tone.Tone, tone.Name));
        record[7] = 0x7F;
        Assert.Null(ListQueries.ParseTone(record)!.Value.Category); // not a category: shown without one
        Assert.Null(ListQueries.ParseTone(new byte[ListQueries.ToneRecordSize]));
    }

    [Fact]
    public void A_part_playing_an_expansion_tone_shows_its_name()
    {
        var library = ToneBrowserTests.SampleLibrary();
        Assert.Equal("Bank 93/0 PC 2", library.ToneDisplayName(new ToneRef(93, 0, 1)));
        library.ExpansionTones = SampleList();
        Assert.Equal("Pizz Section", library.ToneDisplayName(new ToneRef(93, 0, 1)));
        Assert.Equal("Concert Grand", library.ExpansionTones.Find(new ToneRef(93, 1, 0))?.Bank.Title);
        Assert.Null(library.ExpansionTones.Find(ToneRef.User(1)));
    }

    [Fact]
    public void The_tone_browser_has_one_library_per_expansion()
    {
        var library = ToneBrowserTests.SampleLibrary();
        library.ExpansionTones = SampleList();
        var catalog = new ToneBrowserCatalog(library);
        var strings = ToneLibraryId.OfExpansion("EXZ009");

        Assert.Equal(["EXZ009", "EXZ013"], catalog.Expansions.Select(b => b.Id));
        Assert.Equal(3, catalog.Tones(strings).Count);
        Assert.Equal(new ToneRef(93, 0, 2), catalog.Tones(strings)[2].Ref);
        Assert.Equal("E003", catalog.Tones(strings)[2].NumberLabel);
        Assert.Equal(2, catalog.CategoryCounts(strings)[24]);
        Assert.Equal(["Pizz Section"], catalog.Filter(strings, null, "pizz").Select(t => t.Name));
        Assert.Equal(strings, catalog.Find(new ToneRef(93, 0, 1))?.LibraryId);
        Assert.Equal(ToneLibraryId.OfExpansion("EXZ013"), catalog.Find(new ToneRef(93, 1, 0))?.LibraryId);
        Assert.Null(catalog.Find(new ToneRef(93, 5, 0)));
    }
}
