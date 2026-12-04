using AxEdgeEditor.Core.Files;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class ToneInitTests
{
    private static readonly string[] PartialBlocks =
        ["Tone Partial", "Partial Pitch Env", "Partial Filter Env", "Partial Amp Env", "Partial LFO", "Partial EQ", "Synth Partial"];

    [Fact]
    public void The_initial_tone_is_a_clean_valid_tone()
    {
        var init = ToneInit.Tone();
        Assert.Equal("INIT TONE", init.Name.Trim());
        Assert.Equal([true, false, false, false], Enumerable.Range(1, 4).Select(n => ToneStructure.IsOn(init, n)));

        // every catalogued value is inside its range, and ZENOLOGY can hold it
        foreach (var p in ToneParameters.All)
            foreach (var n in p.PerPartial ? Enumerable.Range(1, 4) : [1])
                Assert.InRange(p.Get(init, n), p.Min, p.Max);
        Assert.True(init.SameContent(ZenologyToneCodec.Decode(ZenologyToneCodec.Encode(init))));

        // partials 2–4 are the same as partial 1
        foreach (var block in PartialBlocks)
            for (var n = 2; n <= 4; n++)
                Assert.Equal(init.Block($"{block} 1").Data, init.Block($"{block} {n}").Data);

        // a fresh copy each time
        init.Block("Tone Common").Data[0] = (byte)'X';
        Assert.Equal("INIT TONE", ToneInit.Tone().Name.Trim());
    }

    [Fact]
    public void Init_partial_resets_one_partial_and_keeps_its_switch()
    {
        var tone = ZenologyToneCodec.Decode(ZenologyFiles.RandomRecord(new Random(21)));
        var cutoff = ToneParameters.All.Single(p => p.Section == "FILTER" && p.Label == "CUTOFF");
        var keyLow = ToneParameters.All.First(p => p.Stride > 0);
        var init = ToneInit.Tone();
        var on = Enumerable.Range(1, 4).Select(n => ToneStructure.IsOn(tone, n)).ToList();
        var partial2 = tone.Block("Tone Partial 2").Data.ToArray();
        var common = tone.Block("Tone Common").Data.ToArray();

        ToneInit.InitPartial(tone, 3);

        foreach (var block in PartialBlocks) Assert.Equal(init.Block($"{block} 1").Data, tone.Block($"{block} 3").Data);
        Assert.Equal(cutoff.Get(init, 1), cutoff.Get(tone, 3));
        Assert.Equal(keyLow.Get(init, 1), keyLow.Get(tone, 3));
        Assert.Equal(on, Enumerable.Range(1, 4).Select(n => ToneStructure.IsOn(tone, n)));
        Assert.Equal(partial2, tone.Block("Tone Partial 2").Data);
        Assert.Equal(common, tone.Block("Tone Common").Data);
    }

    [Fact]
    public void Init_tone_replaces_everything()
    {
        var tone = ZenologyToneCodec.Decode(ZenologyFiles.RandomRecord(new Random(22)));
        ToneInit.InitTone(tone);
        Assert.True(tone.SameContent(ToneInit.Tone()));
    }
}
