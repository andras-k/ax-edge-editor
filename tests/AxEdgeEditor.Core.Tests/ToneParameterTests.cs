using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class ToneParameterTests
{
    internal static ToneData EmptyTone() => new(AxEdgeLayout.Tone.Select(d => new BlockData(d, new byte[d.Length])));

    private static ToneParameter P(string section, string label) =>
        ToneParameters.All.Single(p => p.Section == section && p.Label == label);

    [Fact]
    public void Catalog_follows_the_pro_edit_sections()
    {
        Assert.Equal(
            ["COMMON", "STRUCTURE", "KEYBOARD", "OSC", "PITCH", "PITCH ENV", "FILTER", "FILTER ENV", "AMP", "AMP ENV", "LFO",
             "STEP LFO", "EQ", "OUTPUT", "CONTROL", "MATRIX CONTROL", "MFX", "AX-EDGE"],
            ToneParameters.Sections);
        Assert.True(ToneParameters.All.Count > 250);
    }

    [Fact]
    public void Every_parameter_fits_its_block()
    {
        var blocks = AxEdgeLayout.Tone.ToDictionary(d => d.Name);
        foreach (var p in ToneParameters.All)
        {
            var name = p.BlockFor(4);
            Assert.True(blocks.ContainsKey(name), $"{p.Label}: no block {name}");
            Assert.True(p.OffsetFor(4) + Math.Max(1, p.Nibbles) <= blocks[name].Length, $"{p.Label}: {p.Offset} outside {name}");
            Assert.True(p.Min <= p.Max, p.Label);
            if (p.Kind == "list") Assert.Equal(p.Max - p.Min + 1, p.Items!.Count);
            if (p.Nibbles == 0) Assert.True(p.Max <= 127, p.Label);
        }
    }

    [Fact]
    public void No_two_parameters_share_an_address()
    {
        var used = ToneParameters.All
            .SelectMany(p => Enumerable.Range(1, p.PerPartial ? 4 : 1).Select(n => (p.BlockFor(n), p.OffsetFor(n))))
            .ToList();
        Assert.Equal(used.Count, used.Distinct().Count());
    }

    [Fact]
    public void Values_round_trip_through_the_tone_blocks()
    {
        var tone = EmptyTone();
        var cutoff = P("FILTER", "CUTOFF");
        Assert.True(cutoff.PerPartial);
        cutoff.Set(tone, 1000, partial: 3);
        Assert.Equal(1000, cutoff.Get(tone, 3));
        Assert.Equal(0, cutoff.Get(tone, 1));

        var sw = P("COMMON", "PARTIAL 3 SW");
        sw.Set(tone, 1);
        Assert.Equal(1, tone.Block("Tone PMT").Get(sw.Offset));
        Assert.Equal(1, sw.Get(tone));

        var lower = P("KEYBOARD", "KEY RANGE LOWER");
        lower.Set(tone, 48, partial: 2);
        Assert.Equal(48, tone.Block("Tone PMT").Get(3 + 9));

        cutoff.Set(tone, 5000, 2); // clamps to max
        Assert.Equal(cutoff.Max, cutoff.Get(tone, 2));
    }

    [Fact]
    public void Values_are_shown_like_zenology()
    {
        var coarse = P("COMMON", "COARSE TUNE");
        Assert.Equal("+12", coarse.Format(76));
        Assert.Equal("-48", coarse.Format(16));
        Assert.Equal(76, coarse.Parse("+12"));
        Assert.Null(coarse.Parse("+60"));

        var gain = P("EQ", "HIGH GAIN");
        Assert.Equal("-6.5 dB", gain.Format(1024 - 65));
        Assert.Equal(1024 - 65, gain.Parse("-6.5 dB"));

        var low = P("KEYBOARD", "KEY RANGE LOWER");
        Assert.Equal("C4", low.Format(60));
        Assert.Equal(61, low.Parse("C#4"));

        var steps = P("STEP LFO", "LFO 1 STEP LENGTH");
        Assert.Equal("1", steps.Format(0));
        Assert.Equal("16", steps.Format(15));

        var pan = ToneParameters.All.First(p => p.Kind == "pan");
        Assert.Equal("L20", pan.Format(44));
        Assert.Equal(84, pan.Parse("20R"));

        Assert.Equal("Synth Lead", P("COMMON", "CATEGORY").Format(34));
        Assert.Equal(1, P("COMMON", "PARTIAL 2 SW").Parse("on"));
    }
}
