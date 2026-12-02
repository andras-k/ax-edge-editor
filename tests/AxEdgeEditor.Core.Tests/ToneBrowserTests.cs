using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class ToneBrowserTests
{
    internal static Library SampleLibrary() => new()
    {
        Programs = [],
        Tones =
        [
            new(1, "Big Lead", 34), new(2, "Warm Pad", 36), new(3, "INIT TONE", 0), new(4, "Lead 2", 34),
        ],
        PresetTones = [new(1, "AX Classic Lead", 34), new(2, "Stack Pad", 36), new(3, "Jazz Organ", 6)],
    };

    [Fact]
    public void Libraries_hold_user_and_preset_tones_with_their_refs()
    {
        var catalog = new ToneBrowserCatalog(SampleLibrary());

        Assert.Equal(4, catalog.Tones(ToneLibraryKind.User).Count);
        Assert.Equal(3, catalog.Tones(ToneLibraryKind.Preset).Count);
        Assert.Equal(ToneRef.User(2), catalog.Tones(ToneLibraryKind.User)[1].Ref);
        Assert.Equal(ToneRef.Preset(3), catalog.Tones(ToneLibraryKind.Preset)[2].Ref);
        Assert.Equal("P0003", catalog.Tones(ToneLibraryKind.Preset)[2].NumberLabel);
    }

    [Fact]
    public void Category_counts_are_per_library()
    {
        var catalog = new ToneBrowserCatalog(SampleLibrary());

        var user = catalog.CategoryCounts(ToneLibraryKind.User);
        Assert.Equal(ToneBrowserCatalog.CategoryCount, user.Length);
        Assert.Equal(2, user[34]);
        Assert.Equal(1, user[0]);
        Assert.Equal(0, user[6]);
        Assert.Equal(1, catalog.CategoryCounts(ToneLibraryKind.Preset)[6]);
    }

    [Theory]
    [InlineData(null, "", 4)]
    [InlineData(34, "", 2)]
    [InlineData(null, "lead", 2)]       // name, any case
    [InlineData(34, "big", 1)]
    [InlineData(null, "T004", 1)]       // number label
    [InlineData(null, "2", 2)]          // plain number: T002, and "Lead 2" by name
    [InlineData(null, "pad lead", 0)]   // every word must match
    [InlineData(null, "synth lead", 2)] // category name
    [InlineData(36, "lead", 0)]
    public void Filter_by_category_and_search(int? category, string search, int expected)
    {
        var catalog = new ToneBrowserCatalog(SampleLibrary());

        Assert.Equal(expected, catalog.Filter(ToneLibraryKind.User, category, search).Count);
    }

    [Fact]
    public void Find_locates_a_parts_tone()
    {
        var catalog = new ToneBrowserCatalog(SampleLibrary());

        Assert.Equal("Warm Pad", catalog.Find(ToneRef.User(2))?.Name);
        Assert.Equal(ToneLibraryKind.Preset, catalog.Find(ToneRef.Preset(3))?.Library);
        Assert.Null(catalog.Find(ToneRef.Preset(900))); // preset names not known
    }
}
