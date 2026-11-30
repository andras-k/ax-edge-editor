using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class PresetToneTests
{
    [Fact]
    public void Temporary_tone_addresses_follow_the_map()
    {
        Assert.Equal(RolandAddress.Parse("01 01 00 00"), AxEdgeMap.TemporaryTone(1));
        Assert.Equal(RolandAddress.Parse("01 03 00 00"), AxEdgeMap.TemporaryTone(2));
        Assert.Equal(RolandAddress.Parse("01 09 00 00"), AxEdgeMap.TemporaryTone(5));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(384)]
    [InlineData(385)]
    [InlineData(459)]
    [InlineData(460)]
    [InlineData(1227)]
    [InlineData(1228)]
    [InlineData(1296)]
    public void Preset_bank_select_round_trips(int number) =>
        Assert.Equal(number, ToneRef.Preset(number).PresetToneNumber);

    [Fact]
    public void Preset_names_are_loaded_and_used_for_display()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """[{"n":2,"name":"AX Jupiter Ld 1","cat":34},{"n":1,"name":"AX Classic Lead","cat":34}]""");
            var presets = PresetTones.Load(file);
            Assert.Equal([1, 2], presets.Select(p => p.Number));

            var library = new Library { Programs = [], Tones = [], PresetTones = presets };
            Assert.Equal("AX Jupiter Ld 1", library.ToneDisplayName(ToneRef.Preset(2)));
            Assert.Equal("Preset 0003", library.ToneDisplayName(ToneRef.Preset(3)));
            Assert.Equal("Synth Lead", ToneCategories.Name(34));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
